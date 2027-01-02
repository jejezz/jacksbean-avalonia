using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using JackBean.App.Localization;
using JackBean.Services;
using JackBean.Services.Sync;

namespace JackBean.App.Dialogs;

/// <summary>Google 로그인 창. 열자마자 브라우저에서 승인 페이지를 띄우고, 승인하면 스스로 닫힌다.</summary>
public sealed class GoogleLoginDialog : DialogBase
{
    private readonly TaskCompletionSource<bool> _result = new();
    private readonly CancellationTokenSource _cts = new();
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap };
    private readonly Button _open;
    private string? _url;
    private bool _done;

    private readonly Func<Action<string>, string, CancellationToken, Task> _signIn;

    /// <summary>정책 동기화의 로그인. 성공하면 true, 취소하거나 창을 닫으면 false.</summary>
    public static Task<bool> ShowAsync(Window owner) => ShowAsync(owner, App.Drive.Configured, App.Drive.SignInAsync, null);

    /// <summary>메모의 로그인. 폰 앱의 클라이언트라 Google 화면에 그 앱의 이름이 보인다 — 놀라지 않게 미리 알린다.</summary>
    /// <param name="start">false 면 브라우저를 열지 않는다(--snapshot).</param>
    public static Task<bool> ShowForMemosAsync(Window owner, bool start = true) => ShowAsync(owner, start && App.NotesCloud.Configured, App.NotesCloud.SignInAsync, Strings.Current.MemoSyncConsentName);

    private static Task<bool> ShowAsync(Window owner, bool configured, Func<Action<string>, string, CancellationToken, Task> signIn, string? note)
    {
        var dialog = new GoogleLoginDialog(configured, signIn, note);
        _ = dialog.ShowDialog(owner);
        return dialog._result.Task;
    }

    private GoogleLoginDialog(bool configured, Func<Action<string>, string, CancellationToken, Task> signIn, string? note)
    {
        _signIn = signIn;
        var s = Strings.Current;
        Title = WindowTitle.Of(s.SyncSignIn);
        MinWidth = 440;
        MaxWidth = 520;
        var heading = new TextBlock { Text = s.SyncSignIn, FontWeight = FontWeight.Bold };
        heading.Bind(TextBlock.FontSizeProperty, this.GetResourceObservable("FsTitle"));
        _status.Text = s.GitHubLoginWaiting;
        _status.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("AppTextMid"));
        _open = new Button { Content = s.SyncOpenAgain, IsEnabled = false };
        _open.Click += (_, _) => { if (_url != null) OpenUrl(_url); else _ = SignInAsync(); };
        var close = new Button { Content = s.CommonCancel };
        close.Click += (_, _) => Finish(false);
        Content = new StackPanel
        {
            Margin = new Thickness(24), Spacing = 12,
            Children =
            {
                heading, new TextBlock { Text = note == null ? s.SyncLoginWait : s.SyncLoginWait + "\n" + note, TextWrapping = TextWrapping.Wrap }, _status,
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Children = { _open, close } },
            },
        };
        Dismissed += () => { _cts.Cancel(); _result.TrySetResult(false); };
        KeyDown += (_, e) => { if (e.Key == Key.Escape) { Finish(false); e.Handled = true; } };
        Opened += (_, _) => { if (configured) _ = SignInAsync(); };   // 값이 없는 빌드에서는 창 사진(--snapshot)으로만 열린다
    }

    private void Finish(bool ok)
    {
        if (_done) return;
        _done = true;
        _cts.Cancel();
        _result.TrySetResult(ok);
        CloseFromState();
    }

    private async Task SignInAsync()
    {
        var s = Strings.Current;
        _status.Classes.Remove("failed");
        _status.Text = s.GitHubLoginWaiting;
        try
        {
            await _signIn(url => { _url = url; _open.IsEnabled = true; OpenUrl(url); }, s.SyncLoginDone, _cts.Token);
            Finish(true);
        }
        catch (OperationCanceledException) { /* 취소했다 */ }
        catch (Exception e) when (e is RemoteException or IOException or System.ComponentModel.Win32Exception or System.Net.Sockets.SocketException)
        {
            ShowError(e.Message);
            _url = null;   // 이 주소는 끝났다 — 버튼을 누르면 새로 시작한다
            _open.IsEnabled = true;
        }
    }

    private void ShowError(string message)
    {
        _status.Classes.Add("failed");
        _status.Text = Strings.Current.GitHubLoginFailed(message);
    }

    private void OpenUrl(string url)
    {
        try { new OpenWithDefaultApp().Open(url); }
        catch (FileOperationException e) { ShowError(e.Message); }
    }
}
