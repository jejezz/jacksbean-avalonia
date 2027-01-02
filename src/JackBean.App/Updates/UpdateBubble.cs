// 펫 머리 위의 "새 버전" 말풍선. 대화상자를 펫에 붙이면 펫을 덮어 버려서, 부르지 않은 알림은 이것으로 짧게 알리고 [자세히]에서 대화상자를 연다.
// 스낵바와 달리 저절로 닫히지 않고(놓치지 않게) 다른 알림에 밀려나지도 않는다. 포커스는 가져가지 않는다.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using JackBean.App.Icons;
using JackBean.App.Pet;
using JackBean.Domain.Window;
using Path = Avalonia.Controls.Shapes.Path;

namespace JackBean.App.Updates;

/// <summary>Interrupted: 사용자가 답하기 전에 펫이 사라졌다(숨김·독으로 바뀜·파일을 받음) — 나중에 다시 알려야 한다.</summary>
internal enum BubbleAnswer { Later, Details, Interrupted }

internal sealed class UpdateBubble : Window
{
    /// <summary>그림자가 잘리지 않을 여백(DIP). 꼬리도 이 안에 그린다.</summary>
    private const double Shadow = 12;
    private const double TailWidth = 16, TailHeight = 8;

    private readonly PetWindow _pet;
    private readonly TaskCompletionSource<BubbleAnswer> _answer = new();
    private readonly Path _tail = new() { Data = Geometry.Parse("M0,0 L8,8 L16,0"), StrokeThickness = 1, Width = TailWidth, Height = TailHeight, HorizontalAlignment = HorizontalAlignment.Left };

    public UpdateBubble(PetWindow pet, string message)
    {
        _pet = pet;
        Title = WindowTitle.Of(Strings.Current.UpdateAvailableTitle);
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

        var text = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, MaxWidth = 300, VerticalAlignment = VerticalAlignment.Center };
        text.Bind(TextBlock.FontSizeProperty, this.GetResourceObservable("FsBody"));
        text.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("AppTextHi"));
        var details = new Button { Content = Strings.Current.UpdateDetails, VerticalAlignment = VerticalAlignment.Center };
        details.Click += (_, _) => Finish(BubbleAnswer.Details);
        var close = new Button { Classes = { "tool" }, Content = new DuoIcon { Icon = "x" }, VerticalAlignment = VerticalAlignment.Center };
        ToolTip.SetTip(close, Strings.Current.UpdateLater);
        close.Click += (_, _) => Finish(BubbleAnswer.Later);

        var row = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            Children = { new DuoIcon { Icon = "download", ColorKey = "AppPrimary", VerticalAlignment = VerticalAlignment.Center }, text, details, close },
        };
        var card = new Border { Padding = new Thickness(14, 8, 8, 8), CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1), BoxShadow = BoxShadows.Parse("0 2 10 0 #40000000"), Child = row };
        card.Bind(Border.BackgroundProperty, this.GetResourceObservable("AppSurface"));
        card.Bind(Border.BorderBrushProperty, this.GetResourceObservable("AppStroke"));
        _tail.Bind(Shape.FillProperty, this.GetResourceObservable("AppSurface"));
        _tail.Bind(Shape.StrokeProperty, this.GetResourceObservable("AppStroke"));
        Content = new Grid { Margin = new Thickness(Shadow), Children = { card, _tail } };

        SizeChanged += (_, _) => Place();
        ScalingChanged += (_, _) => Place();
        Closed += (_, _) =>
        {
            _pet.PositionChanged -= OnPetMoved;
            _pet.PropertyChanged -= OnPetChanged;
            _pet.Talk(false);
            _answer.TrySetResult(BubbleAnswer.Later);
        };
    }

    /// <summary>띄우고 답을 기다린다. 그동안 펫은 제자리에 머물고, 손으로 옮기면 말풍선이 따라간다.</summary>
    public Task<BubbleAnswer> AskAsync()
    {
        _pet.Talk(true);
        _pet.PositionChanged += OnPetMoved;
        _pet.PropertyChanged += OnPetChanged;
        Show();
        Dispatcher.UIThread.Post(() => { Place(); Opacity = 1; }, DispatcherPriority.Loaded);   // 크기는 첫 배치가 끝나야 안다
        return _answer.Task;
    }

    public void Finish(BubbleAnswer answer)
    {
        _answer.TrySetResult(answer);
        Close();
    }

    private void OnPetMoved(object? sender, PixelPointEventArgs e) => Place();

    private void OnPetChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == IsVisibleProperty && !_pet.IsVisible) Finish(BubbleAnswer.Interrupted);
    }

    private void Place()
    {
        if ((_pet.Screens.ScreenFromWindow(_pet) ?? _pet.Screens.Primary) is not { } screen || Bounds.Width <= 0) return;
        var (petScale, scale, work) = (_pet.DesktopScaling, DesktopScaling, screen.WorkingArea);
        // 펫 창의 위쪽 빈자리와 말풍선의 그림자 여백을 겹쳐서 꼬리가 머리 가까이 온다.
        var target = new RectD(_pet.Position.X, _pet.Position.Y + 6 * petScale, PetSprite.Canvas * petScale, (PetSprite.Canvas - 11) * petScale);
        var p = BubblePlacement.Near(target, new RectD(work.X, work.Y, work.Width, work.Height),
            Math.Ceiling(Bounds.Width * scale), Math.Ceiling(Bounds.Height * scale), (Shadow + 12 + TailWidth / 2) * scale);
        var left = p.TailX / scale - Shadow - TailWidth / 2;
        // 1 만큼 카드와 겹쳐 그 자리의 테두리를 지운다.
        _tail.VerticalAlignment = p.Above ? VerticalAlignment.Bottom : VerticalAlignment.Top;
        _tail.Margin = p.Above ? new Thickness(left, 0, 0, 1 - TailHeight) : new Thickness(left, 1 - TailHeight, 0, 0);
        _tail.RenderTransform = p.Above ? null : new ScaleTransform(1, -1);
        var at = new PixelPoint((int)Math.Round(p.X), (int)Math.Round(p.Y));
        if (Position != at) Position = at;
    }
}
