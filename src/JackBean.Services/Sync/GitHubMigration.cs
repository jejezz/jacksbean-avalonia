using System.Text;
using System.Text.Json.Nodes;
using JackBean.Domain.Policy;
using JackBean.Services.GitHub;

namespace JackBean.Services.Sync;

/// <summary>
/// GitHub 저장소와 맞추던 정책(v0.5.0 까지)을 Google Drive 로 옮긴다. 한 방향이고 PC 마다 한 번이다.
/// <para>
/// 첫 PC: GitHub 의 최신 것을 이 PC 에 합치고 → Drive 와 맞추고 → GitHub 의 파일에 "옮겼다"는 표시를 남기고 → 이 PC 를 Drive 로 바꾼다.
/// 표시는 읽을 때의 sha 로 쓰므로 그사이 다른 PC 가 올렸으면 처음부터 다시 한다. 어디서 멈춰도 GitHub 설정이 남아 있어 다시 하면 된다.
/// </para>
/// <para>
/// 표시는 `schema` 를 <see cref="MovedSchema"/> 로 바꾸는 것이다. 옛 앱은 모르는 schema 를 만나면 읽지도 쓰지도 않으므로 표시를 덮어쓰지 못한다.
/// 내용은 옮긴 때 그대로 남긴다 — 다음 PC 가 이것을 기준으로 합쳐서, 옮긴 뒤 Drive 에서 지운 규칙을 되살리지 않는다.
/// </para>
/// </summary>
public sealed class GitHubMigration
{
    internal const int MovedSchema = 1000;
    private const string MovedKey = "moved_to";

    private readonly SettingsController _settings;
    private readonly ITokenStore _tokens;
    private readonly PolicyStore _store;
    private readonly string _workDirectory;
    private readonly string _appVersion;
    private readonly DriveSyncService _drive;
    private readonly Func<string, GitHubApi> _apiFactory;

    public GitHubMigration(SettingsController settings, ITokenStore tokens, PolicyStore store, string workDirectory, string appVersion, DriveSyncService drive, Func<string, GitHubApi>? apiFactory = null)
    {
        _settings = settings;
        _tokens = tokens;
        _store = store;
        _workDirectory = workDirectory;
        _appVersion = appVersion;
        _drive = drive;
        _apiFactory = apiFactory ?? (token => new GitHubApi(token));
    }

    /// <summary>옮길 저장소(`소유자/이름`). 없으면 옮길 것이 없다.</summary>
    public string? Repo => _settings.Value.SyncRepo;

    /// <summary>GitHub 로그인이 남아 있다. 토큰이 거절됐으면 <see cref="MoveAsync"/> 가 지워서 false 가 된다.</summary>
    public bool LoggedIn => _tokens.Read() != null;

    /// <summary>GitHub 토큰으로 로그인한다. 사용자를 확인한 뒤에야 저장한다.</summary>
    public async Task SignInAsync(string token, CancellationToken ct = default)
    {
        token = token.Trim();
        if (token.Length == 0) throw new GitHubException("토큰이 비어 있습니다");
        using var api = _apiFactory(token);
        await api.UserAsync(ct);
        _tokens.Write(token);
    }

    /// <summary>GitHub 의 것을 받지 않고 이 PC 의 규칙만으로 Drive 를 쓴다. GitHub 의 저장소는 그대로 둔다.</summary>
    public void Skip() => Finish();

    public async Task<SyncResult> MoveAsync(CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(Repo)) return new SyncResult(false, "옮길 GitHub 저장소가 없습니다");
        if (_tokens.Read() is not { } token) return new SyncResult(false, "GitHub 에 로그인하지 않았습니다");
        if (!_drive.LoggedIn) return new SyncResult(false, "Google 에 로그인하지 않았습니다", AuthFailed: true);
        using var api = _apiFactory(token);
        try
        {
            for (var attempt = 1; ; attempt++)
            {
                try
                {
                    var result = await TryOnceAsync(api, ct);
                    if (result.Ok) Finish();
                    return result;
                }
                catch (GitHubConflictException) when (attempt < 3) { /* 그사이 다른 PC 가 올렸다 — 처음부터 다시 */ }
            }
        }
        catch (GitHubException e)
        {
            if (e.Unauthorized) _tokens.Delete();   // 다음에 로그인 창이 나온다
            return new SyncResult(false, e.Message, Offline: e.Offline);
        }
        catch (RemoteException e) { return new SyncResult(false, e.Message, AuthFailed: e.Unauthorized, Offline: e.Offline); }
        catch (OperationCanceledException) { return new SyncResult(false, "옮기기가 취소되었습니다"); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or FormatException) { return new SyncResult(false, e.Message); }
    }

    private async Task<SyncResult> TryOnceAsync(GitHubApi api, CancellationToken ct)
    {
        var name = Path.GetFileName(_store.FilePath);
        var file = await api.GetFileAsync(Repo!, name, ct);
        var (text, movedTo) = file == null ? (null, null) : Unwrap(file.Text);

        // 다른 PC 가 이미 옮겼으면 같은 Google 계정이어야 한다. 다르면 규칙이 두 갈래로 갈라진다.
        if (movedTo != null && !await _drive.HasFileAsync(movedTo, ct))
            return new SyncResult(false, "다른 PC 가 옮긴 정책 파일이 이 Google 계정에 없습니다. 옮길 때 쓴 계정으로 로그인해 주세요");

        // 1) GitHub 의 최신 것을 이 PC 에 합친다.
        var pulled = await new PolicySync(_store, _workDirectory, new Snapshot(text)).SyncAsync(ct, pullOnly: true);
        if (!pulled.Ok) return pulled;
        // 옮긴 때의 모습이 곧 그때 Drive 의 모습이다 — Drive 와 처음 맞출 때 기준으로 쓴다.
        if (movedTo != null && !File.Exists(_drive.BaseFile(movedTo)))
            await File.WriteAllTextAsync(_drive.BaseFile(movedTo), text, new UTF8Encoding(false), ct);

        // 2) Drive 와 맞춘다.
        var synced = await _drive.SyncCoreAsync(ct);
        if (!synced.Ok) return synced;

        // 3) GitHub 에 표시를 남긴다(이미 있으면 그대로).
        if (movedTo == null) await api.PutFileAsync(Repo!, name, Wrap(synced.Merged!, synced.RemoteId!), file?.Sha, "policy: moved to Google Drive", ct);
        return synced with { ChangedLocal = pulled.ChangedLocal || synced.ChangedLocal, Notes = [.. pulled.MergeNotes, .. synced.MergeNotes] };
    }

    private void Finish()
    {
        _settings.Update(s => s with { SyncRepo = null, SyncLogin = null });
        _tokens.Delete();
        try { File.Delete(_drive.BaseFile("")); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* 남아도 쓰지 않는다 */ }
    }

    private string Wrap(JsonObject policy, string driveFile)
    {
        var marked = (JsonObject)policy.DeepClone();
        marked[MovedKey] = new JsonObject { ["service"] = "google-drive", ["file"] = driveFile, ["schema"] = marked["schema"]?.DeepClone(), ["app"] = _appVersion };
        marked["schema"] = MovedSchema;
        return PolicyStore.SerializePolicy(marked);
    }

    /// <summary>표시가 있으면 떼어 낸 정책과 Drive 의 파일 ID. 없으면 글 그대로.</summary>
    private static (string Text, string? DriveFile) Unwrap(string text)
    {
        if (PolicySync.ParseOrNull(text) is not { } json || json[MovedKey] is not JsonObject moved || (string?)moved["file"] is not { } file) return (text, null);
        json["schema"] = moved["schema"]?.DeepClone();
        json.Remove(MovedKey);
        return (PolicyStore.SerializePolicy(json), file);
    }

    /// <summary>이미 받아 둔 GitHub 의 파일. 받기 전용이다. ID 가 비어 있어 옛 base 와 비교한다.</summary>
    private sealed class Snapshot(string? text) : IPolicyRemote
    {
        public Task<RemotePolicy?> GetAsync(CancellationToken ct) => Task.FromResult(text == null ? null : new RemotePolicy("", "", text));
        public Task<RemoteWrite> PutAsync(string t, RemotePolicy? read, CancellationToken ct) => throw new NotSupportedException();
        public Task DiscardAsync(string id, CancellationToken ct) => throw new NotSupportedException();
    }
}
