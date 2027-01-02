using Avalonia.Threading;
using JackBean.App.Notifications;
using JackBean.Services;
using JackBean.Services.Notes;

namespace JackBean.App.Notes;

/// <summary>
/// 메모 동기화를 언제 하고 어떻게 알리는가. 단추로 하거나, 설정에서 켰으면 저절로 한다: 시작하고 5초 뒤 · 고치고 30초 뒤(폰 앱과 같다) · 10분마다.
/// 저절로 할 때는 조용하다 — 로그인이 풀렸거나, 앱이 오래됐거나, 충돌 사본이 생겼을 때만 알린다.
/// </summary>
internal sealed class MemoSync
{
    private readonly NotesCloud _cloud;
    private readonly DispatcherTimer _look = new() { Interval = TimeSpan.FromMilliseconds(300) };
    private readonly DispatcherTimer _soon = new() { Interval = TimeSpan.FromSeconds(30) };
    private readonly DispatcherTimer _often = new() { Interval = TimeSpan.FromMinutes(10) };
    private string? _told;   // 저절로 하다가 이미 알린 문제. 같은 것을 10분마다 알리지 않는다

    public MemoSync(NotesCloud cloud, NoteBook book, SettingsController settings)
    {
        _cloud = cloud;
        book.Changed += () => { _look.Stop(); _look.Start(); };
        _look.Tick += async (_, _) => { _look.Stop(); await LookAsync(); };
        _soon.Tick += async (_, _) => { _soon.Stop(); await AutoAsync(); };
        _often.Tick += async (_, _) => await AutoAsync();
        _often.Start();
        var on = settings.Value.MemoAutoSync;
        settings.Changed += s => Dispatcher.UIThread.Post(() =>
        {
            if (s.MemoAutoSync && !on) _ = AutoAsync();
            on = s.MemoAutoSync;
        });
        DispatcherTimer.RunOnce(() => _ = AutoAsync(), TimeSpan.FromSeconds(5));
    }

    public bool Running { get; private set; }

    /// <summary>아직 올리지 않은 메모와 그림의 수.</summary>
    public int Pending { get; private set; }

    /// <summary>마지막 결과. 이번 실행에서 한 적이 없으면 null.</summary>
    public string? Summary { get; private set; }

    /// <summary>마지막 동기화가 실패했다.</summary>
    public bool Failed { get; private set; }

    public event Action? Changed;

    /// <summary>보드에 보일 한 마디.</summary>
    public string Status
    {
        get
        {
            var s = Strings.Current;
            return !_cloud.LoggedIn ? s.BoardThisPcOnly : Running ? s.SyncRunning : _cloud.NeedsReauth ? s.MemoSyncSignInAgain : Failed ? s.MemoSyncFailedShort
                : Pending > 0 ? s.MemoSyncPending(Pending) : App.Settings.Value.MemoSyncLastAt is { } at ? s.MemoSyncUpToDate(s.NoteWhen(at, App.Notes.Now)) : s.MemoSyncNotYet;
        }
    }

    public Task NowAsync() => RunAsync(quiet: false);

    private Task AutoAsync() => App.Settings.Value.MemoAutoSync && !_cloud.NeedsReauth ? RunAsync(quiet: true) : Task.CompletedTask;

    private async Task LookAsync()
    {
        try { Pending = await _cloud.PendingAsync(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return; }   // 동기화할 때 이유를 알린다
        if (Pending > 0 && App.Settings.Value.MemoAutoSync) { _soon.Stop(); _soon.Start(); }
        Changed?.Invoke();
    }

    private async Task RunAsync(bool quiet)
    {
        if (Running || !_cloud.LoggedIn) return;
        _soon.Stop();
        Running = true;
        Changed?.Invoke();
        try
        {
            var s = Strings.Current;
            var r = await _cloud.SyncAsync();
            Failed = !r.Ok;
            Summary = r.AuthFailed ? s.SyncReauth : r.UpdateRequired is { } version ? s.MemoSyncUpdateRequired(version) : !r.Ok ? s.SyncFailed(r.Error!) : s.SyncDone(r.ChangedLocal, r.Uploaded > 0);
            if (r.ConflictCopies > 0) Summary += " " + s.MemoSyncConflicts(r.ConflictCopies);
            if (!r.Ok)
            {
                var worth = !quiet || ((r.AuthFailed || r.UpdateRequired != null) && _told != Summary);
                if (quiet) _told = Summary;
                if (worth) Snackbar.Error(Summary);
            }
            else
            {
                _told = null;
                if (!quiet || r.ConflictCopies > 0) Snackbar.Info(Summary);
            }
        }
        finally
        {
            Running = false;
            await LookAsync();
            Changed?.Invoke();
        }
    }

    /// <summary>로그인하거나 로그아웃했다.</summary>
    public void Reset()
    {
        (Summary, Failed, _told) = (null, false, null);
        _ = LookAsync();
        Changed?.Invoke();
    }
}
