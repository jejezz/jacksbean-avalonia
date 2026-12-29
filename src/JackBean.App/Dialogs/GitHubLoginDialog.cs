using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using JackBean.App.Localization;
using JackBean.Domain;
using JackBean.Services;
using JackBean.Services.GitHub;

namespace JackBean.App.Dialogs;

/// <summary>
/// GitHub 로그인 창. Google Drive 로 옮길 때 GitHub 로그인이 남아 있지 않으면 쓴다. 브라우저 로그인(Device Flow)이 기본이다 — 코드를 보여 주고 브라우저를 열면 사용자가 승인하고, 그동안 앱이 기다린다.
/// 이 빌드에 Client ID 가 없으면(<see cref="AppIdentity.GitHubClientId"/>) 토큰 입력만 보인다. 토큰은 OS 보안 저장소에만 보관한다.
/// </summary>
public sealed class GitHubLoginDialog : DialogBase
{
    private readonly TaskCompletionSource<bool> _result = new();
    private readonly CancellationTokenSource _cts = new();
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap };
    private bool _done;

    /// <summary>로그인에 성공하면 true, 취소하거나 창을 닫으면 false.</summary>
    public static Task<bool> ShowAsync(Window owner)
    {
        var dialog = new GitHubLoginDialog();
        _ = dialog.ShowDialog(owner);
        return dialog._result.Task;
    }

    private GitHubLoginDialog()
    {
        var s = Strings.Current;
        Title = WindowTitle.Of(s.GitHubLoginTitle);
        MinWidth = 480;
        MaxWidth = 560;
        var panel = new StackPanel { Margin = new Thickness(24), Spacing = 12 };
        var heading = new TextBlock { Text = s.GitHubLoginTitle, FontWeight = FontWeight.Bold };
        heading.Bind(TextBlock.FontSizeProperty, this.GetResourceObservable("FsTitle"));
        panel.Children.Add(heading);

        if (AppIdentity.GitHubClientId.Length > 0) panel.Children.Add(DeviceFlowPart(s));
        else
        {
            var note = new TextBlock { Text = s.GitHubNoClientId, TextWrapping = TextWrapping.Wrap };
            note.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("AppTextMid"));
            panel.Children.Add(note);
        }

        panel.Children.Add(TokenPart(s, expanded: AppIdentity.GitHubClientId.Length == 0));
        _status.Classes.Add("failed");
        _status.IsVisible = false;
        panel.Children.Add(_status);

        var close = new Button { Content = s.CommonCancel, HorizontalAlignment = HorizontalAlignment.Right };
        close.Click += (_, _) => Finish(false);
        panel.Children.Add(close);
        Content = panel;

        Dismissed += () => { _cts.Cancel(); _result.TrySetResult(false); };
        KeyDown += (_, e) => { if (e.Key == Key.Escape) { Finish(false); e.Handled = true; } };
    }

    private void Finish(bool ok)
    {
        if (_done) return;
        _done = true;
        _cts.Cancel();
        _result.TrySetResult(ok);
        CloseFromState();
    }

    private void ShowError(string message)
    {
        _status.Text = message;
        _status.IsVisible = true;
    }

    // --- 브라우저 로그인 ---

    private Control DeviceFlowPart(IAppStrings s)
    {
        var info = new TextBlock { Text = s.GitHubLoginWait, TextWrapping = TextWrapping.Wrap };
        var code = new TextBlock { FontWeight = FontWeight.Bold, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 8) };
        code.Classes.Add("mono");
        code.Bind(TextBlock.FontSizeProperty, this.GetResourceObservable("FsTitle"));
        var waiting = new TextBlock { Text = s.GitHubLoginWaiting };
        waiting.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("AppTextMid"));
        var open = new Button { Content = s.GitHubOpenBrowser, IsEnabled = false };
        var copy = new Button { Content = s.GitHubCopyCode, IsEnabled = false };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Center, Children = { open, copy } };
        var part = new StackPanel { Spacing = 6, Children = { info, code, buttons, waiting } };

        _ = RunDeviceFlowAsync(code, open, copy, waiting);
        return part;
    }

    private async Task RunDeviceFlowAsync(TextBlock codeText, Button open, Button copy, TextBlock waiting)
    {
        try
        {
            using var flow = new DeviceFlow(AppIdentity.GitHubClientId);
            var code = await flow.StartAsync(ct: _cts.Token);
            codeText.Text = code.UserCode;
            open.IsEnabled = copy.IsEnabled = true;
            open.Click += (_, _) => OpenUrl(code.VerificationUri);
            copy.Click += async (_, _) => { if (GetTopLevel(this)?.Clipboard is { } c) await Avalonia.Input.Platform.ClipboardExtensions.SetTextAsync(c, code.UserCode); };
            OpenUrl(code.VerificationUri);   // 바로 열어 준다 — 사용자는 코드를 입력하고 승인만 한다

            var token = await flow.AwaitTokenAsync(code, _cts.Token);
            waiting.Text = "…";
            await App.Migration.SignInAsync(token, _cts.Token);
            Dispatcher.UIThread.Post(() => Finish(true));
        }
        catch (OperationCanceledException) { /* 취소했다 */ }
        catch (Exception e) when (e is DeviceFlowException or GitHubException)
        {
            Dispatcher.UIThread.Post(() => { ShowError(Strings.Current.GitHubLoginFailed(e.Message)); waiting.IsVisible = false; });
        }
    }

    private void OpenUrl(string url)
    {
        try { new OpenWithDefaultApp().Open(url); }
        catch (FileOperationException e) { ShowError(Strings.Current.GitHubLoginFailed(e.Message)); }
    }

    // --- 토큰으로 로그인(고급) ---

    private Control TokenPart(IAppStrings s, bool expanded)
    {
        var box = new TextBox { PasswordChar = '•', PlaceholderText = "ghp_…" };
        var hint = new TextBlock { Text = s.GitHubTokenHint, TextWrapping = TextWrapping.Wrap };
        hint.Classes.Add("small");
        hint.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("AppTextMid"));
        var tokenPage = new Button { Content = "github.com/settings/tokens", HorizontalAlignment = HorizontalAlignment.Left };
        tokenPage.Click += (_, _) => OpenUrl("https://github.com/settings/tokens/new?scopes=repo&description=Jack%E2%80%99s%20Bean");
        var signIn = new Button { Content = s.GitHubSignInButton, HorizontalAlignment = HorizontalAlignment.Left };
        signIn.Classes.Add("accent");
        async Task SignInAsync()
        {
            signIn.IsEnabled = false;
            try
            {
                await App.Migration.SignInAsync(box.Text ?? "", _cts.Token);
                Finish(true);
            }
            catch (GitHubException e) { ShowError(Strings.Current.GitHubLoginFailed(e.Message)); }
            catch (OperationCanceledException) { }
            finally { signIn.IsEnabled = true; }
        }
        signIn.Click += async (_, _) => await SignInAsync();
        box.KeyDown += async (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; await SignInAsync(); } };

        var body = new StackPanel { Spacing = 6, Children = { hint, tokenPage, box, signIn } };
        return new Expander { Header = s.GitHubTokenAdvanced, IsExpanded = expanded, Content = body, HorizontalAlignment = HorizontalAlignment.Stretch };
    }
}
