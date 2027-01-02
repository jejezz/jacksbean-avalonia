// 펫(또는 독) 머리 위의 말풍선: 새 버전 알림, 메모 알람, 메모를 넣어 뒀다는 한마디. 대화상자를 펫에 붙이면 펫을 덮어 버려서 짧은 알림은 이것으로 한다.
// 단추가 있는 말풍선은 저절로 닫히지 않고(놓치지 않게) 다른 알림에 밀려나지도 않는다. 포커스는 가져가지 않는다.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using JackBean.App.Icons;
using JackBean.Domain.Window;
using Path = Avalonia.Controls.Shapes.Path;

namespace JackBean.App.Pet;

internal sealed class PetBubble : Window
{
    /// <summary>답하기 전에 펫이 사라졌거나(숨김·독으로 바뀜·파일을 받음) 물을 일이 없어졌다.</summary>
    public const int Interrupted = -1;

    /// <summary>그림자가 잘리지 않을 여백(DIP). 꼬리도 이 안에 그린다.</summary>
    private const double Shadow = 12;
    private const double TailWidth = 16, TailHeight = 8;

    private readonly Window _anchor;
    private readonly TaskCompletionSource<int> _answer = new();
    private readonly Path _tail = new() { Data = Geometry.Parse("M0,0 L8,8 L16,0"), StrokeThickness = 1, Width = TailWidth, Height = TailHeight, HorizontalAlignment = HorizontalAlignment.Left };

    /// <summary>한 번에 하나만 뜬다.</summary>
    public static bool IsShowing { get; private set; }

    /// <param name="actions">글자 단추들. 답은 누른 단추의 번호.</param>
    /// <param name="close">있으면 맨 끝에 X 를 두고 이 글을 툴팁으로 보인다. 답은 단추 수와 같은 번호.</param>
    public PetBubble(Window anchor, string? icon, string message, string[] actions, string? close = null)
    {
        _anchor = anchor;
        Title = WindowTitle.Of(message);
        SizeToContent = SizeToContent.WidthAndHeight;
        CanResize = false;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        Focusable = false;
        WindowDecorations = WindowDecorations.None;
        Background = Brushes.Transparent;
        TransparencyLevelHint = [WindowTransparencyLevel.Transparent];
        Opacity = 0; // 자리를 잡은 뒤에 보인다

        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        if (icon != null) row.Children.Add(new DuoIcon { Icon = icon, ColorKey = "AppPrimary", VerticalAlignment = VerticalAlignment.Center });
        var text = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, MaxWidth = 300, VerticalAlignment = VerticalAlignment.Center };
        text.Bind(TextBlock.FontSizeProperty, this.GetResourceObservable("FsBody"));
        text.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("AppTextHi"));
        row.Children.Add(text);
        for (var i = 0; i < actions.Length; i++)
        {
            var index = i;
            var button = new Button { Content = actions[i], VerticalAlignment = VerticalAlignment.Center };
            button.Click += (_, _) => Finish(index);
            row.Children.Add(button);
        }
        if (close != null)
        {
            var x = new Button { Classes = { "tool" }, Content = new DuoIcon { Icon = "x" }, VerticalAlignment = VerticalAlignment.Center };
            ToolTip.SetTip(x, close);
            x.Click += (_, _) => Finish(actions.Length);
            row.Children.Add(x);
        }

        var padding = actions.Length > 0 || close != null ? new Thickness(14, 8, 8, 8) : new Thickness(14, 8);
        var card = new Border { Padding = padding, CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1), BoxShadow = BoxShadows.Parse("0 2 10 0 #40000000"), Child = row };
        card.Bind(Border.BackgroundProperty, this.GetResourceObservable("AppSurface"));
        card.Bind(Border.BorderBrushProperty, this.GetResourceObservable("AppStroke"));
        _tail.Bind(Shape.FillProperty, this.GetResourceObservable("AppSurface"));
        _tail.Bind(Shape.StrokeProperty, this.GetResourceObservable("AppStroke"));
        Content = new Grid { Margin = new Thickness(Shadow), Children = { card, _tail } };

        SizeChanged += (_, _) => Place();
        ScalingChanged += (_, _) => Place();
        Closed += (_, _) =>
        {
            IsShowing = false;
            _anchor.PositionChanged -= OnAnchorMoved;
            _anchor.PropertyChanged -= OnAnchorChanged;
            (_anchor as PetWindow)?.Talk(false);
            _answer.TrySetResult(Interrupted);
        };
    }

    /// <summary>띄우고 답을 기다린다. 그동안 펫은 제자리에 머물고, 손으로 옮기면 말풍선이 따라간다.</summary>
    public Task<int> AskAsync()
    {
        IsShowing = true;
        (_anchor as PetWindow)?.Talk(true);
        _anchor.PositionChanged += OnAnchorMoved;
        _anchor.PropertyChanged += OnAnchorChanged;
        Show();
        Dispatcher.UIThread.Post(() => { Place(); Opacity = 1; }, DispatcherPriority.Loaded);   // 크기는 첫 배치가 끝나야 안다
        return _answer.Task;
    }

    /// <summary>단추 없이 한마디 하고 잠시 뒤 사라진다. 다른 말풍선이 떠 있으면 하지 않는다.</summary>
    public static void Say(Window anchor, string message)
    {
        if (IsShowing || !anchor.IsVisible) return;
        var bubble = new PetBubble(anchor, null, message, []);
        _ = bubble.AskAsync();
        DispatcherTimer.RunOnce(() => bubble.Finish(Interrupted), TimeSpan.FromSeconds(2.5));
    }

    public void Finish(int answer)
    {
        if (_answer.TrySetResult(answer)) Close();
    }

    private void OnAnchorMoved(object? sender, PixelPointEventArgs e) => Place();

    private void OnAnchorChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == IsVisibleProperty && !_anchor.IsVisible) Finish(Interrupted);
    }

    private void Place()
    {
        if ((_anchor.Screens.ScreenFromWindow(_anchor) ?? _anchor.Screens.Primary) is not { } screen || Bounds.Width <= 0) return;
        var (at, scale, work) = (_anchor.DesktopScaling, DesktopScaling, screen.WorkingArea);
        // 펫 창의 위쪽 빈자리와 말풍선의 그림자 여백을 겹쳐서 꼬리가 머리 가까이 온다.
        var target = _anchor is PetWindow
            ? new RectD(_anchor.Position.X, _anchor.Position.Y + 6 * at, PetSprite.Canvas * at, (PetSprite.Canvas - 11) * at)
            : new RectD(_anchor.Position.X, _anchor.Position.Y, _anchor.Bounds.Width * at, _anchor.Bounds.Height * at);
        var p = BubblePlacement.Near(target, new RectD(work.X, work.Y, work.Width, work.Height),
            Math.Ceiling(Bounds.Width * scale), Math.Ceiling(Bounds.Height * scale), (Shadow + 12 + TailWidth / 2) * scale);
        var left = p.TailX / scale - Shadow - TailWidth / 2;
        // 1 만큼 카드와 겹쳐 그 자리의 테두리를 지운다.
        _tail.VerticalAlignment = p.Above ? VerticalAlignment.Bottom : VerticalAlignment.Top;
        _tail.Margin = p.Above ? new Thickness(left, 0, 0, 1 - TailHeight) : new Thickness(left, 1 - TailHeight, 0, 0);
        _tail.RenderTransform = p.Above ? null : new ScaleTransform(1, -1);
        var position = new PixelPoint((int)Math.Round(p.X), (int)Math.Round(p.Y));
        if (Position != position) Position = position;
    }
}
