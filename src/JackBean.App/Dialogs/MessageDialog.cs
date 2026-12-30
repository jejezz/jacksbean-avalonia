using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Threading;

namespace JackBean.App.Dialogs;

/// <summary>
/// 버튼 여러 개 중 하나를 고르는 짧은 질문 창 (저장 여부, 덮어쓰기 확인 등). 결과는 고른 버튼의 번호이고,
/// 창을 그냥 닫으면(X, Esc) <c>cancelIndex</c>번을 고른 것으로 본다.
/// </summary>
public sealed class MessageDialog : DialogBase
{
    readonly TaskCompletionSource<int> _result = new();

    /// <param name="side">본문 아래의 글자 단추 (예: 릴리스 노트 보기). 눌러도 창은 닫히지 않는다.</param>
    /// <param name="activate">거짓이면 쓰던 앱의 포커스를 가져가지 않고 뜬다(사용자가 부르지 않은 알림).</param>
    /// <param name="buttons">왼쪽에서 오른쪽 순서. 기본 버튼은 주색이고 처음에 초점을 받는다.</param>
    public static Task<int> ShowAsync(Window owner, string title, string message, string[] buttons, int defaultIndex, int cancelIndex,
        (string Label, Action Run)? side = null, bool activate = true)
    {
        var dialog = new MessageDialog(title, message, buttons, defaultIndex, cancelIndex, side) { ShowActivated = activate };
        _ = dialog.ShowDialog(owner);
        return dialog._result.Task;
    }

    /// <summary>고른 버튼의 번호를 이벤트로 알리는 형태 (홈 상태가 대화상자를 관리할 때). 창을 그냥 닫으면 <see cref="DialogBase.Dismissed"/>.</summary>
    public static MessageDialog Create(string title, string message, string[] buttons, int defaultIndex, int cancelIndex) =>
        new(title, message, buttons, defaultIndex, cancelIndex);

    public event Action<int>? Chosen;

    MessageDialog(string title, string message, string[] buttons, int defaultIndex, int cancelIndex, (string Label, Action Run)? side = null)
    {
        Title = WindowTitle.Of(title);
        MinWidth = 440;
        MaxWidth = 440;   // WINDOW_CHROME.md §3

        var heading = new TextBlock { Text = title, FontWeight = Avalonia.Media.FontWeight.Bold, Margin = new Thickness(0, 0, 0, 4) };
        heading.Bind(TextBlock.FontSizeProperty, this.GetResourceObservable("FsTitle"));
        var body = new TextBlock { Text = message, TextWrapping = Avalonia.Media.TextWrapping.Wrap };

        // 너비가 440 으로 정해져 있어 한 줄에 안 들어가면(글자 크기·언어) 다음 줄로 넘긴다 — 잘리지 않게.
        var row = new WrapPanel { ItemsAlignment = WrapPanelItemsAlignment.End, ItemSpacing = 8, LineSpacing = 4, Margin = new Thickness(0, 12, 0, 0) };
        Button? focus = null;
        for (var i = 0; i < buttons.Length; i++)
        {
            var index = i;
            var button = new Button { Content = buttons[i] };
            if (i == defaultIndex) { button.Classes.Add("accent"); focus = button; }
            button.Click += (_, _) =>
            {
                _result.TrySetResult(index);
                Chosen?.Invoke(index);
                CloseFromState();
            };
            row.Children.Add(button);
        }

        var panel = new StackPanel { Margin = new Thickness(24), Spacing = 8, Children = { heading, body } };
        if (side is { } extra)
        {
            // 본문에 딸린 링크라 단추 줄이 아니라 본문 바로 아래에, 글자가 본문 왼쪽 줄에 맞게 둔다.
            var sideButton = new Button { Content = extra.Label, Padding = new Thickness(12, 6), Margin = new Thickness(-12, 0, 0, 0) };
            sideButton.Click += (_, _) => extra.Run();
            panel.Children.Add(sideButton);
        }
        panel.Children.Add(row);

        Content = panel;
        Dismissed += () => _result.TrySetResult(cancelIndex);
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) { Close(); e.Handled = true; }
        };
        Opened += (_, _) => Dispatcher.UIThread.Post(() => focus?.Focus());
    }
}
