using JackBean.Services.GitHub;
using JackBean.Services.Google;
using JackBean.Services.Sync;

namespace JackBean.Services.Notes;

/// <summary>
/// 메모의 Google 로그인과 동기화. 폰 앱 Notes2Hub 의 클라이언트로 로그인해야 같은 메모가 보이므로 정책 동기화(<see cref="DriveSyncService"/>)와 로그인이 따로다.
/// 갱신 토큰은 OS 보안 저장소에만, 설정 파일에는 계정 이름만 둔다. <see cref="NoteBook"/> 과 같은 스레드(UI)에서 부른다.
/// </summary>
public sealed class NotesCloud : IDisposable
{
    private readonly SettingsController _settings;
    private readonly ITokenStore _tokens;
    private readonly GoogleClient _client;
    private readonly NotesPaths _paths;
    private readonly NoteGate _gate;
    private readonly NoteBook _book;
    private readonly GoogleAuth _auth;
    private readonly DriveApi _account;
    private readonly NotesDriveApi _api;
    private readonly NotesSync _sync;
    private bool _connected;

    /// <param name="gate"><paramref name="book"/> 의 저장소와 같은 것이어야 한다.</param>
    /// <param name="handler">시험에서 가짜 서버를 끼워 넣는다.</param>
    public NotesCloud(SettingsController settings, ITokenStore tokens, NotesPaths paths, NoteGate gate, NoteBook book, GoogleClient client, string appVersion, HttpMessageHandler? handler = null)
    {
        (_settings, _tokens, _client, _paths, _gate, _book) = (settings, tokens, client, paths, gate, book);
        _auth = new GoogleAuth(client, tokens, handler);
        _account = new DriveApi(_auth, handler);
        _api = new NotesDriveApi(_auth, handler);
        _sync = new NotesSync(paths, gate, _api, appVersion, Environment.MachineName);
    }

    public void Dispose()
    {
        _api.Dispose();
        _account.Dispose();
        _auth.Dispose();
    }

    /// <summary>이 빌드에 메모용 Google 로그인 값이 들어 있다.</summary>
    public bool Configured => _client.Configured;

    public string? Account => _settings.Value.MemoSyncAccount;
    public bool LoggedIn => Configured && _auth.SignedIn && Account != null;

    /// <summary>로그인이 거절되어 다시 로그인해야 한다.</summary>
    public bool NeedsReauth { get; private set; }

    public bool TokenPersistent => _tokens.IsPersistent;

    /// <summary>브라우저로 로그인한다. 실패하면 <see cref="RemoteException"/>, 취소하면 <see cref="OperationCanceledException"/>.</summary>
    public async Task SignInAsync(Action<string> openBrowser, string donePage, CancellationToken ct = default)
    {
        await _auth.SignInAsync(openBrowser, donePage, ct);
        string account;
        try { account = await _account.AccountAsync(ct); }
        catch { SignOut(); throw; }   // 반쯤 로그인된 채로 두지 않는다
        NeedsReauth = _connected = false;
        _settings.Update(s => s with { MemoSyncAccount = account });
    }

    /// <summary>이 PC 에서만 로그아웃한다. 메모는 이 PC 와 Drive 에 그대로 있다.</summary>
    public void SignOut()
    {
        _auth.SignOut();
        NeedsReauth = _connected = false;
        _settings.Update(s => s with { MemoSyncAccount = null });
    }

    /// <summary>받고 올린다. 도중에 실패해도 받은 데까지는 메모 목록에 보인다.</summary>
    public async Task<NotesSyncResult> SyncAsync(CancellationToken ct = default)
    {
        if (!LoggedIn) return new NotesSyncResult("Google 에 로그인하지 않았습니다", AuthFailed: true);
        var result = new NotesSyncResult();
        if (!_connected)
        {
            // 실행마다, 로그인할 때마다 한 번: 지난번과 다른 계정이면 기준을 버려야 이 PC 의 메모를 지우지 않는다.
            result = await Task.Run(() => _sync.ConnectAsync(ct), ct);
            _connected = result.Ok;
        }
        if (result.Ok) result = await Task.Run(() => _sync.SyncAsync(ct), ct);
        if (result.ChangedLocal || result.ConflictCopies > 0)
        {
            try { await _book.LoadAsync(); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { result = result with { Error = e.Message }; }
        }
        NeedsReauth = result.AuthFailed;
        if (result.Ok) _settings.Update(s => s with { MemoSyncLastAt = DateTimeOffset.Now });
        return result;
    }

    /// <summary>아직 올리지 않은 파일의 수. 네트워크를 쓰지 않는다.</summary>
    public async Task<int> PendingAsync() => LoggedIn ? (await Task.Run(() => _sync.PendingAsync())).Count : 0;

    /// <summary>이 PC 의 데스크톱 Notes2Hub 에 메모가 있고 이 앱에는 아직 아무것도 없다.</summary>
    public bool CanImport
    {
        get
        {
            try { return Notes2HubImport.CanImport(Source, _paths); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
        }
    }

    public async Task<Notes2HubImportResult> ImportAsync()
    {
        var result = await _gate.RunAsync(() => Notes2HubImport.RunAsync(Source, _paths));
        await _book.LoadAsync();
        return result;
    }

    private string Source => Notes2HubImport.SourceBeside(Path.GetDirectoryName(Path.GetFullPath(_paths.Root))!);
}
