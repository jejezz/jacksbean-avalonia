using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.VisualTree;
using Path = Avalonia.Controls.Shapes.Path;

namespace JackBean.App.Icons;

/// <summary>
/// 단추를 누르면 누른 자리에 발자국이 살짝 찍혔다가 사라진다. 앱의 모든 단추에 한 번에 건다 — 단추마다 할 일은 없다.
/// 단추 위에 겹쳐 그리기만 하고(장식 층) 누르기를 가로채지 않는다. 스크롤 막대의 화살표처럼 컨트롤 속에 든 단추에는 찍지 않는다.
/// </summary>
internal static class PawPrint
{
    private static readonly TimeSpan Length = TimeSpan.FromMilliseconds(600);

    public static void Enable() => InputElement.PointerPressedEvent.AddClassHandler<Button>((b, e) =>
    {
        if (b.TemplatedParent == null && b.IsEffectivelyEnabled && e.GetCurrentPoint(b).Properties.IsLeftButtonPressed) Stamp(b, e.GetPosition(b));
    }, RoutingStrategies.Tunnel, handledEventsToo: true);

    private static async void Stamp(Button button, Point at)
    {
        if (AdornerLayer.GetAdornerLayer(button) is not { } layer) return;
        var size = Math.Clamp(button.Bounds.Height * 0.62, 14, 24);
        var paw = new Path
        {
            Data = PawMark.Shape, Stretch = Stretch.Uniform, Width = size, Height = size, Fill = button.Foreground, Opacity = 0,
            RenderTransform = new RotateTransform(at.X < button.Bounds.Width / 2 ? -14 : 14),
        };
        // 작은 단추에서는 가운데로 당겨 발자국이 잘리지 않게 한다.
        Canvas.SetLeft(paw, Inside(at.X, size, button.Bounds.Width));
        Canvas.SetTop(paw, Inside(at.Y, size, button.Bounds.Height));
        var print = new Border { CornerRadius = button.CornerRadius, ClipToBounds = true, IsHitTestVisible = false, Child = new Canvas { Children = { paw } } };
        AdornerLayer.SetAdornedElement(print, button);
        layer.Children.Add(print);
        void Gone(object? sender, VisualTreeAttachmentEventArgs e) => layer.Children.Remove(print);   // 누르자마자 목록을 새로 그리는 단추
        button.DetachedFromVisualTree += Gone;
        try { await Fade().RunAsync(paw); }
        finally
        {
            button.DetachedFromVisualTree -= Gone;
            layer.Children.Remove(print);
        }
    }

    private static double Inside(double at, double size, double room) => Math.Clamp(at - size / 2, Math.Min(2, (room - size) / 2), Math.Max(room - size - 2, (room - size) / 2));

    private static Animation Fade() => new()
    {
        Duration = Length, Easing = new LinearEasing(),
        Children =
        {
            Frame(0, 0.15), Frame(0.12, 0.3), Frame(0.45, 0.26), Frame(1, 0),
        },
    };

    private static KeyFrame Frame(double cue, double opacity) => new() { Cue = new Cue(cue), Setters = { new Setter(Visual.OpacityProperty, opacity) } };
}
