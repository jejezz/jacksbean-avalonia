using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using JackBean.Domain.Pet;

namespace JackBean.App.Pet;

/// <summary>
/// 펫(새싹이 난 콩·고양이·강아지)을 벡터로 그린다(이미지 파일 없음). 색은 앱 아이콘과 같은 그림 고유의 색이라 테마 리소스를 따르지 않는다.
/// 좌표는 <see cref="Canvas"/> 크기의 정사각형 안, 발바닥은 <see cref="FootY"/> — 그 아래 여백은 창 가장자리에 앉아 늘어뜨린 다리의 자리.
/// </summary>
internal sealed class PetSprite : Control
{
    public const double Canvas = 96, FootY = 78;

    /// <summary>종류마다 다른 색. <c>Mark</c> 는 무늬(고양이 줄무늬·강아지 귀와 얼룩).</summary>
    private sealed record Coat(IBrush Body, IBrush Hot, IBrush Tired, IBrush Mark, IBrush Shine, IBrush Outline)
    {
        public Pen Line { get; } = new(Outline, 2.2, lineJoin: PenLineJoin.Round);
        public Pen Leg { get; } = Round(Outline, 5);
        public Pen LegEdge { get; } = Round(Outline, 8.4);
        public Pen FarLeg { get; } = Round(Mark, 4.6);
        public Pen TailEdge { get; } = Round(Outline, 9);
        public Pen Stripe { get; } = Round(Mark, 2.6);
    }

    private static readonly Coat BeanCoat = new(Brush("#C68642"), Brush("#D9623B"), Brush("#A98D6C"), Brush("#C68642"), Brush("#F3D3A6"), Brush("#6B3F1D")),
        CatCoat = new(Brush("#A9B4C4"), Brush("#E08A78"), Brush("#9A9CA3"), Brush("#74809A"), Brush("#DCE4EE"), Brush("#454C5E")),
        DogCoat = new(Brush("#F6E3C3"), Brush("#F0A184"), Brush("#CFC3AE"), Brush("#A8683A"), Brush("#FFF8EA"), Brush("#6B4326"));
    private static readonly IBrush Ink = Brush("#3B2412"), White = Brush("#FFFFFF"), Blush = Brush("#80F07F6A"),
        LeafDark = Brush("#2E8B47"), LeafLight = Brush("#56C15B"), LeafDry = Brush("#A9A557"), Mouth = Brush("#8C2F2A"), Tongue = Brush("#F08A8A"),
        Sweat = Brush("#5BB8F5"), Heart = Brush("#F0567A"), Bolt = Brush("#FFC93C"), Sleepy = Brush("#7C8DB5"),
        InnerEar = Brush("#F2A7A7"), CatPaw = Brush("#5C6270"), DogPaw = Brush("#7F4A25");
    private static readonly Pen InkLine = Round(Ink, 2.2), Whisker = Round(Ink, 1.1), Halo = Round(White, 4.5);

    public PetKind Kind { get; set; }
    private Coat Look => Kind switch { PetKind.Cat => CatCoat, PetKind.Dog => DogCoat, _ => BeanCoat };

    private PetAction _action = PetAction.Sit;
    private PetMood _mood;
    private int _facing = 1;
    private bool _onWindow;
    private double _time;

    /// <summary>발의 색(고양이 진한 회색·강아지 진한 갈색). 기분에 따라 바뀌지 않는다.</summary>
    private IBrush Paw => Kind == PetKind.Dog ? DogPaw : CatPaw;
    private IBrush Fur => _mood switch { PetMood.Hot => Look.Hot, PetMood.Tired => Look.Tired, _ => Look.Body };

    private static IBrush Brush(string color) => new SolidColorBrush(Color.Parse(color)).ToImmutable();
    private static Pen Round(IBrush brush, double width) => new(brush, width, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);

    protected override Size MeasureOverride(Size availableSize) => new(Canvas, Canvas);

    public void Show(PetAction action, PetMood mood, int facing, bool onWindow, double time)
    {
        (_action, _mood, _facing, _onWindow, _time) = (action, mood, facing, onWindow, time);
        InvalidateVisual();
    }

    public override void Render(DrawingContext g)
    {
        const double cx = Canvas / 2;
        // 몸이 있는 곳만 마우스를 받는다(창의 빈 모서리는 받지 않는다).
        g.DrawEllipse(Brushes.Transparent, null, new Point(cx, 56), 30, 32);

        var pace = _mood == PetMood.Hot ? 22 : _mood == PetMood.Tired ? 5 : 10;
        var swing = Math.Sin(_time * pace);
        var resting = _action is PetAction.Sit or PetAction.Sleep;
        var airborne = _action is PetAction.Jump or PetAction.Fall or PetAction.Held;
        var breath = Math.Sin(_time * (_action == PetAction.Sleep ? 1.6 : 3));

        double rx = 23, ry = 17, lift = 0, tilt = 0;
        switch (_action)
        {
            case PetAction.Walk: lift = Math.Abs(swing) * 2.5; tilt = _facing * (_mood == PetMood.Hot ? 8 : 3); break;
            case PetAction.Happy: lift = Math.Abs(Math.Sin(_time * 9)) * 9; break;
            case PetAction.Held: tilt = Math.Sin(_time * 7) * 7; break;
            case PetAction.Jump or PetAction.Fall: rx = 21; ry = 19; tilt = _facing * 6; break;
            case PetAction.Sleep: rx = 24 + breath * 0.8; ry = 15 + breath; break;
            default: ry = 17 + breath * 0.4; break;
        }
        var legRoom = resting ? 0 : 7;
        var cy = FootY - legRoom - ry - lift;

        if (Kind == PetKind.Bean) DrawLegs(g, cx, cy + ry - 3, lift, swing, resting, airborne);
        else DrawFourLegs(g, cx, cy + ry * 0.5, lift, pace, resting, airborne);
        using (g.PushTransform(Matrix.CreateTranslation(-cx, -cy) * Matrix.CreateRotation(tilt * Math.PI / 180) * Matrix.CreateTranslation(cx, cy)))
        {
            if (Kind == PetKind.Bean) DrawSprout(g, cx, cy - ry + 2, airborne);
            else DrawTail(g, cx - _facing * (rx - 4), cy + ry * 0.35, airborne);
            if (Kind == PetKind.Cat) DrawCatEars(g, cx + _facing * 3, cy - ry);
            g.DrawEllipse(Fur, Look.Line, new Point(cx, cy), rx, ry);
            if (Kind == PetKind.Cat) DrawStripes(g, cx, cy, ry);
            if (Kind == PetKind.Dog)
            {
                g.DrawEllipse(Look.Mark, null, new Point(cx + _facing * 12.5, cy - 3.5), 6.5, 7.5);   // 눈가의 얼룩
                DrawDogEars(g, cx + _facing * 3, cy - ry);
            }
            else g.DrawEllipse(Look.Shine, null, new Point(cx - _facing * 11, cy - ry * 0.5), 5, 2.6);
            DrawFace(g, cx + _facing * 5, cy);
        }
        DrawMarks(g, cx, cy - ry);
    }

    private void DrawLegs(DrawingContext g, double cx, double hip, double lift, double swing, bool resting, bool airborne)
    {
        if (resting)
        {
            if (!_onWindow) return;                       // 바닥에서는 다리를 깔고 앉는다
            var kick = _action == PetAction.Sleep ? 0 : Math.Sin(_time * 2.4) * 2.5;
            g.DrawLine(Look.Leg, new Point(cx - 8, hip), new Point(cx - 8 + kick, FootY + 10));
            g.DrawLine(Look.Leg, new Point(cx + 8, hip), new Point(cx + 8 - kick, FootY + 10));
            return;
        }
        var stride = _action == PetAction.Walk ? swing * 6 : airborne ? Math.Sin(_time * 16) * 3 : 0;
        var foot = FootY - 2.5 - (_action == PetAction.Happy ? lift : 0) + (airborne ? 4 : 0);
        var raise = _action == PetAction.Walk ? Math.Max(0, Math.Cos(_time * 10)) * 2 : 0;
        g.DrawLine(Look.Leg, new Point(cx - 8, hip), new Point(cx - 8 + stride, foot - raise));
        g.DrawLine(Look.Leg, new Point(cx + 8, hip), new Point(cx + 8 - stride, foot));
    }

    /// <summary>몸 뒤쪽의 꼬리. 고양이는 길게 말아 올려 천천히, 강아지는 짧고 빠르게 흔든다. 지치면 늘어뜨린다.</summary>
    private void DrawTail(DrawingContext g, double x, double y, bool airborne)
    {
        var back = -_facing;
        var tired = _mood == PetMood.Tired;
        var tail = new StreamGeometry();
        using (var c = tail.Open())
        {
            c.BeginFigure(new Point(x, y), false);
            if (Kind == PetKind.Cat)
            {
                var sway = Math.Sin(_time * 2.4) * 3;
                if (tired || _action == PetAction.Sleep) c.QuadraticBezierTo(new Point(x + back * 13, y + 7), new Point(x + back * 17, y - 1));
                else c.CubicBezierTo(new Point(x + back * 16, y + 4), new Point(x + back * (9 + sway), y - 14), new Point(x + back * (17 + sway), y - (airborne ? 27 : 22)));
            }
            else
            {
                var wag = _action == PetAction.Sleep || tired ? 0 : Math.Sin(_time * (_action is PetAction.Happy or PetAction.Eat ? 24 : 11)) * 4;
                c.QuadraticBezierTo(new Point(x + back * 10, y - 1), tired ? new Point(x + back * 12, y + 6) : new Point(x + back * (11 + wag), y - 13));
            }
            c.EndFigure(false);
        }
        g.DrawGeometry(null, Look.TailEdge, tail);
        g.DrawGeometry(null, Round(Kind == PetKind.Dog ? Look.Mark : Fur, 5), tail);
    }

    private void DrawCatEars(DrawingContext g, double x, double top)
    {
        var droop = _mood == PetMood.Tired ? 24 : _action is PetAction.Fall or PetAction.Held ? 14 : 0;
        foreach (var side in new[] { -1, 1 })
        {
            var twitch = side == 1 && _time % 5.1 < 0.2 ? 8 : 0;
            using (g.PushTransform(Matrix.CreateScale(side, 1) * Matrix.CreateRotation(side * (droop + twitch + 8) * Math.PI / 180) * Matrix.CreateTranslation(x + side * 10.5, top + 6)))
            {
                g.DrawGeometry(Fur, Look.Line, CatEar);
                g.DrawGeometry(InnerEar, null, CatInnerEar);
            }
        }
    }

    private void DrawStripes(DrawingContext g, double cx, double cy, double ry)
    {
        var x = cx + _facing * 5;
        for (var i = -1; i <= 1; i++)
            g.DrawLine(Look.Stripe, new Point(x + i * 4.6, cy - ry + (i == 0 ? 2.5 : 3)), new Point(x + i * 4.2, cy - ry + (i == 0 ? 8 : 6.5)));
        for (var i = 0; i < 2; i++)
            g.DrawLine(Look.Stripe, new Point(cx - _facing * (20.5 - i), cy - 2 + i * 6), new Point(cx - _facing * (14.5 - i), cy - 1 + i * 5));
    }

    /// <summary>머리 양옆으로 늘어진 귀. 뛰거나 떨어질 때 펄럭인다.</summary>
    private void DrawDogEars(DrawingContext g, double x, double top)
    {
        var flap = _action switch
        {
            PetAction.Fall or PetAction.Jump => 60 + Math.Sin(_time * 18) * 10,
            PetAction.Walk or PetAction.Happy => 14 + Math.Abs(Math.Sin(_time * 10)) * 14,
            _ => _mood == PetMood.Tired ? 0 : 10,
        };
        foreach (var side in new[] { -1, 1 })
            using (g.PushTransform(Matrix.CreateScale(side, 1) * Matrix.CreateRotation(-side * flap * Math.PI / 180) * Matrix.CreateTranslation(x + side * 15, top + 4)))
                g.DrawGeometry(Look.Mark, Look.Line, DogEar);
    }

    /// <summary>네 다리: 먼 쪽 둘은 무늬색으로 뒤에, 가까운 쪽 둘은 털색으로 앞에. 걸을 때는 대각선끼리 함께 움직이고 넷 다 털색이다(색이 번갈아 보이면 게처럼 옆으로 걷는 것 같다).</summary>
    private void DrawFourLegs(DrawingContext g, double cx, double hip, double lift, double pace, bool resting, bool airborne)
    {
        if (resting && !_onWindow)
        {
            // 바닥에서는 배를 깔고 앞발만 내민다.
            foreach (var x in new[] { 8, 17 })
                g.DrawEllipse(Paw, Look.Line, new Point(cx + _facing * x, FootY - 2.5), 5, 3);
            return;
        }
        ReadOnlySpan<(double X, bool Far, double Phase)> legs = [(-10, true, Math.PI), (16, true, 0), (-16, false, 0), (9, false, Math.PI)];
        foreach (var (x, far, phase) in legs)
        {
            double dx = 0, foot = FootY - 4 - (far ? 1.5 : 0);
            if (resting)
            {
                foot = FootY + (far ? 6 : 8);
                if (_action != PetAction.Sleep) dx = Math.Sin(_time * 2.4 + phase + (far ? 1 : 0)) * 1.8;
            }
            else if (_action == PetAction.Walk)
            {
                dx = _facing * Math.Sin(_time * pace + phase) * 4.5;
                foot -= Math.Max(0, Math.Cos(_time * pace + phase)) * 3;
            }
            else if (_action is PetAction.Jump or PetAction.Fall) (dx, foot) = (_facing * Math.Sign(x) * 5, foot + 2);   // 앞뒤로 쭉 뻗는다
            else if (airborne) (dx, foot) = (Math.Sin(_time * 14 + phase) * 2.5, foot + 4);
            else if (_action == PetAction.Happy) foot -= lift;
            var from = new Point(cx + _facing * x, hip);
            var to = new Point(cx + _facing * x + dx, foot);
            g.DrawLine(Look.LegEdge, from, to);
            g.DrawLine(far && _action != PetAction.Walk ? Look.FarLeg : Round(Fur, 4.6), from, to);
            g.DrawEllipse(Paw, Look.Line, new Point(to.X + _facing * 1.2, to.Y + 0.4), 4.4, 2.8);   // 앞으로 조금 나온 발
        }
    }

    private void DrawSprout(DrawingContext g, double x, double y, bool airborne)
    {
        var tired = _mood == PetMood.Tired;
        var sway = Math.Sin(_time * 2.2) * 2 + (_action == PetAction.Walk ? -_facing * 3 : 0);
        var tip = tired ? new Point(x + _facing * 12, y - 8) : new Point(x + sway, y - (airborne ? 18 : 15));
        var stem = new StreamGeometry();
        using (var c = stem.Open())
        {
            c.BeginFigure(new Point(x, y), false);
            c.QuadraticBezierTo(new Point(x + (tired ? 2 : 3), y - (tired ? 14 : 8)), tip);
            c.EndFigure(false);
        }
        g.DrawGeometry(null, Round(tired ? LeafDry : LeafDark, 3), stem);
        var droop = tired ? 65 : _action == PetAction.Fall ? -35 : 0;
        Leaf(g, tip, 180 + 25 - droop, tired ? LeafDry : LeafDark);
        Leaf(g, tip, -25 + droop, tired ? LeafDry : LeafLight);
    }

    /// <summary>tip 에서 angle(도, 오른쪽이 0, 시계 방향) 쪽으로 뻗은 잎.</summary>
    private static void Leaf(DrawingContext g, Point tip, double angle, IBrush fill)
    {
        var leaf = new StreamGeometry();
        using (var c = leaf.Open())
        {
            c.BeginFigure(new Point(0, 0), true);
            c.QuadraticBezierTo(new Point(6, -9), new Point(16, 0));
            c.QuadraticBezierTo(new Point(7, 6), new Point(0, 0));
            c.EndFigure(true);
        }
        using (g.PushTransform(Matrix.CreateRotation(angle * Math.PI / 180) * Matrix.CreateTranslation(tip.X, tip.Y)))
            g.DrawGeometry(fill, null, leaf);
    }

    private void DrawFace(DrawingContext g, double x, double y)
    {
        const double gap = 7.5;
        var eyeY = y - 3;
        g.DrawEllipse(Blush, null, new Point(x - gap - 4, y + 4), 3.4, 2);
        g.DrawEllipse(Blush, null, new Point(x + gap + 4, y + 4), 3.4, 2);

        if (Kind == PetKind.Dog) g.DrawEllipse(Look.Shine, null, new Point(x, y + 5), 7.5, 5.2);   // 주둥이
        var blink = _time % 3.7 < 0.13;
        foreach (var ex in new[] { x - gap, x + gap })
        {
            if (_action == PetAction.Happy) Arc(g, ex, eyeY + 1, 3.4, -4);
            else if (_action == PetAction.Sleep || blink) Arc(g, ex, eyeY, 3.4, 3);
            else
            {
                var big = _action is PetAction.Fall or PetAction.Held or PetAction.Eat ? 4.2 : 3.3;
                g.DrawEllipse(Ink, null, new Point(ex, eyeY), big * 0.85, _mood == PetMood.Tired ? big * 0.5 : big);
                g.DrawEllipse(White, null, new Point(ex + 1, eyeY - 1.2), 1.1, 1.1);
            }
        }

        if (Kind == PetKind.Cat)
            foreach (var side in new[] { -1, 1 })
                for (var i = 0; i < 2; i++)
                    g.DrawLine(Whisker, new Point(x + side * 11, y + 3 + i * 2.6), new Point(x + side * 19, y + 1.6 + i * 4.4));

        if (_action == PetAction.Eat)
        {
            var open = 5 + Math.Sin(_time * 6);
            g.DrawEllipse(Mouth, InkLine, new Point(x, y + 7), 5.5, open);
            g.DrawEllipse(Tongue, null, new Point(x, y + 7 + open * 0.5), 3.2, open * 0.4);
        }
        else if (_action is PetAction.Fall or PetAction.Held || (_mood == PetMood.Hot && _action != PetAction.Happy))
            g.DrawEllipse(Mouth, null, new Point(x, y + 5), 2.6, 3.2);
        else if (_mood == PetMood.Tired) Arc(g, x, y + 6, 3, -2);
        else if (Kind == PetKind.Cat) { Arc(g, x - 2.4, y + 4, 2.4, 3); Arc(g, x + 2.4, y + 4, 2.4, 3); }
        else if (Kind == PetKind.Dog)
        {
            if (_action is PetAction.Walk or PetAction.Happy) g.DrawEllipse(Tongue, null, new Point(x + 0.5, y + 8.5), 2.4, 3.4);
            Arc(g, x, y + 5, 3.6, 4);
        }
        else Arc(g, x, y + 3.5, 3.4, _action == PetAction.Happy ? 5 : 3);

        if (Kind == PetKind.Cat) g.DrawEllipse(InnerEar, null, new Point(x, y + 2), 2, 1.4);
        else if (Kind == PetKind.Dog) g.DrawEllipse(Ink, null, new Point(x, y + 1.8), 3, 2.1);
    }

    private static readonly Geometry CatEar = StreamGeometry.Parse("M-8,4 L1,-14 Q3,-16 4,-13 L6.5,9 Z");
    private static readonly Geometry CatInnerEar = StreamGeometry.Parse("M-3,2 L2,-9 L5.5,3 Z");
    private static readonly Geometry DogEar = StreamGeometry.Parse("M-4,-2 C4,-5 11,1 11,10 C11,17 4,18 1,12 C-1,8 -4,4 -4,-2 Z");

    /// <summary>가로 반지름 r 의 짧은 곡선. depth 가 양수면 아래로 볼록(웃는 입·감은 눈), 음수면 위로.</summary>
    private static void Arc(DrawingContext g, double x, double y, double r, double depth)
    {
        var arc = new StreamGeometry();
        using (var c = arc.Open())
        {
            c.BeginFigure(new Point(x - r, y), false);
            c.QuadraticBezierTo(new Point(x, y + depth), new Point(x + r, y));
            c.EndFigure(false);
        }
        g.DrawGeometry(null, InkLine, arc);
    }

    /// <summary>몸 밖의 표시: 하트·Z·땀·번개.</summary>
    private void DrawMarks(DrawingContext g, double cx, double top)
    {
        if (_action == PetAction.Happy)
        {
            var t = _time * 1.2 % 1;
            using (g.PushOpacity(1 - t * 0.8)) DrawShape(g, HeartShape, Heart, cx + 24, top + 4 - t * 16, 1);
            return;
        }
        if (_action == PetAction.Sleep)
        {
            for (var i = 0; i < 2; i++)
            {
                var t = (_time * 0.35 + i * 0.5) % 1;
                using (g.PushOpacity(Math.Sin(t * Math.PI)))
                using (g.PushTransform(Matrix.CreateScale(0.7 + t * 0.6, 0.7 + t * 0.6) * Matrix.CreateTranslation(cx + 18 + t * 12, top + 4 - t * 24)))
                {
                    g.DrawGeometry(null, Halo, ZShape);   // 어두운 배경에서도 밝은 배경에서도 보이게
                    g.DrawGeometry(null, Round(Sleepy, 2.2), ZShape);
                }
            }
            return;
        }
        if (_mood == PetMood.Hot)
            for (var i = 0; i < 2; i++)
            {
                var t = (_time * 1.6 + i * 0.5) % 1;
                using (g.PushOpacity(1 - t)) DrawShape(g, DropShape, Sweat, cx + (i == 0 ? -1 : 1) * (22 + t * 10), top + 2 - t * 8 + t * t * 14, 1);
            }
        else if (_mood == PetMood.Charging) DrawShape(g, BoltShape, Bolt, cx - _facing * 28, top - 2 + Math.Sin(_time * 4) * 2, 1);
    }

    private static readonly Geometry HeartShape = StreamGeometry.Parse("M0,5 C-9,-1 -5,-8 0,-3 C5,-8 9,-1 0,5 Z");
    private static readonly Geometry DropShape = StreamGeometry.Parse("M0,-5 C4,0 3,4 0,4 C-3,4 -4,0 0,-5 Z");
    private static readonly Geometry BoltShape = StreamGeometry.Parse("M2,-9 L-5,1 L-1,1 L-2,9 L5,-2 L1,-2 Z");
    private static readonly Geometry ZShape = StreamGeometry.Parse("M0,0 L6,0 L0,7 L6,7");

    private static void DrawShape(DrawingContext g, Geometry shape, IBrush fill, double x, double y, double size)
    {
        using (g.PushTransform(Matrix.CreateScale(size, size) * Matrix.CreateTranslation(x, y))) g.DrawGeometry(fill, null, shape);
    }

    /// <summary>확인용(`--snapshot`): 기분(줄)마다 모든 동작(칸)을 한 장에. 왼쪽 절반은 밝은 배경, 오른쪽 절반은 어두운 배경.</summary>
    internal static void SavePoses(PetKind kind, string path)
    {
        var actions = Enum.GetValues<PetAction>();
        var moods = Enum.GetValues<PetMood>();
        var grid = new Avalonia.Controls.Canvas { Width = actions.Length * Canvas, Height = moods.Length * Canvas };
        for (var m = 0; m < moods.Length; m++)
            for (var a = 0; a < actions.Length; a++)
            {
                var sprite = new PetSprite { Kind = kind };
                sprite.Show(actions[a], moods[m], a % 2 == 0 ? 1 : -1, m % 2 == 0, 1.4 + m * 0.2);
                var cell = new Border { Width = Canvas, Height = Canvas, Child = sprite, Background = a < actions.Length / 2 ? Brushes.White : Brush("#202226") };
                Avalonia.Controls.Canvas.SetLeft(cell, a * Canvas);
                Avalonia.Controls.Canvas.SetTop(cell, m * Canvas);
                grid.Children.Add(cell);
            }
        var size = new Size(grid.Width, grid.Height);
        grid.Measure(size);
        grid.Arrange(new Rect(size));
        using var bmp = new RenderTargetBitmap(new PixelSize((int)size.Width * 2, (int)size.Height * 2), new Vector(192, 192));
        bmp.Render(grid);
        bmp.Save(path);
    }
}
