using JackBean.Services.GitHub;
using JackBean.Services.Google;

namespace JackBean.Services.Sync;

/// <summary>
/// Google 로그인과 정책 동기화를 한곳에서 관리한다. 갱신 토큰은 OS 보안 저장소(<see cref="ITokenStore"/>)에만 있고 설정 파일에는
/// 계정 이름(`sync_account`)만 남는다. GitHub 에서 옮겨 오는 것은 <see cref="GitHubMigration"/>.
/// </summary>
public sealed class DriveSyncService : IDisposable
{
    private readonly SettingsController _settings;
    private readonly ITokenStore _tokens;
    private readonly GoogleClient _client;
    private readonly GoogleAuth _auth;
    private readonly DriveApi _api;
    private readonly PolicySync _sync;
    private readonly DrivePolicyRemote _remote;

    /// <param name="workDirectory">마지막으로 맞춘 모습을 둘 폴더(보통 데이터 폴더 아래 `sync`).</param>
    /// <param name="handler">시험에서 가짜 서버를 끼워 넣는다.</param>
    public DriveSyncService(SettingsController settings, ITokenStore tokens, PolicyStore store, string workDirectory, GoogleClient client, string appVersion, HttpMessageHandler? handler = null)
    {
        _settings = settings;
        _tokens = tokens;
        _client = client;
        _auth = new GoogleAuth(client, tokens, handler);
        _api = new DriveApi(_auth, handler);
        _remote = new DrivePolicyRemote(_api, Path.GetFileName(store.FilePath), appVersion);
        _sync = new PolicySync(store, workDirectory, _remote);
    }

    public void Dispose()
    {
        _api.Dispose();
        _auth.Dispose();
    }

    /// <summary>이 빌드에 Google 로그인 값이 들어 있다. 없으면 동기화를 쓸 수 없다.</summary>
    public bool Configured => _client.Configured;

    public string? Account => _settings.Value.SyncAccount;
    public bool LoggedIn => Configured && _auth.SignedIn && Account != null;

    /// <summary>v0.5.0 까지 GitHub 와 맞추던 PC 다 — 먼저 옮기거나 그만두기로 정해야 한다.</summary>
    public bool NeedsMove => !string.IsNullOrWhiteSpace(_settings.Value.SyncRepo);

    public bool CanSync => LoggedIn && !NeedsMove;

    /// <summary>로그인이 거절되어 다시 로그인해야 한다.</summary>
    public bool NeedsReauth { get; private set; }

    /// <summary>로그인이 다음 실행에도 남는다(OS 보안 저장소). false 면 이번 실행에서만 로그인 상태다.</summary>
    public bool TokenPersistent => _tokens.IsPersistent;

    /// <summary>브라우저로 로그인한다. 실패하면 <see cref="RemoteException"/>, 취소하면 <see cref="OperationCanceledException"/>.</summary>
    public async Task SignInAsync(Action<string> openBrowser, string donePage, CancellationToken ct = default)
    {
        await _auth.SignInAsync(openBrowser, donePage, ct);
        string account;
        try { account = await _api.AccountAsync(ct); }
        catch { SignOut(); throw; }   // 반쯤 로그인된 채로 두지 않는다
        NeedsReauth = false;
        _settings.Update(s => s with { SyncAccount = account });
    }

    /// <summary>이 PC 에서만 로그아웃한다. Drive 의 파일과 다른 PC 의 로그인은 그대로다.</summary>
    public void SignOut()
    {
        _auth.SignOut();
        NeedsReauth = false;
        _settings.Update(s => s with { SyncAccount = null });
    }

    public Task<SyncResult> SyncAsync(CancellationToken ct = default) =>
        NeedsMove ? Task.FromResult(new SyncResult(false, "먼저 GitHub 에서 Google Drive 로 옮겨 주세요")) : SyncCoreAsync(ct);

    /// <summary>옮기는 중에도 부를 수 있는 동기화.</summary>
    internal async Task<SyncResult> SyncCoreAsync(CancellationToken ct)
    {
        if (!LoggedIn) return new SyncResult(false, "Google 에 로그인하지 않았습니다", AuthFailed: true);
        var result = await _sync.SyncAsync(ct);
        NeedsReauth = result.AuthFailed;
        return result;
    }

    /// <summary>이 계정의 Drive 에 그 정책 파일이 보이는가(다른 계정이거나 지웠으면 false).</summary>
    internal async Task<bool> HasFileAsync(string id, CancellationToken ct) => await _api.GetAsync(id, ct) is { Trashed: false };

    internal string BaseFile(string remoteId) => _sync.BaseFile(remoteId);
}
