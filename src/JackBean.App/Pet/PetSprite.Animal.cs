using Avalonia;
using Avalonia.Media;
using JackBean.Domain.Pet;

namespace JackBean.App.Pet;

// 고양이·강아지: 큰 머리에 몸통·꼬리·네 다리가 따로 있다. 좌표는 모두 오른쪽을 볼 때의 것이고, 왼쪽을 볼 때는 그림 전체를 뒤집는다.
internal sealed partial class PetSprite
{
    /// <summary>머리 타원의 반지름. 얼굴이 작은 크기에서도 보이도록 몸보다 크다.</summary>
    private const double HeadX = 23, HeadY = 17;

    /// <summary>몸의 한 부분. <c>Width</c> 가 있으면 그 굵기의 선(다리·꼬리·몸통), 0 이면 채운 모양.</summary>
    private readonly record struct Part(Geometry Shape, double Width = 0);

    private bool IsCat => Kind == PetKind.Cat;
    private double LegWidth => IsCat ? 6.8 : 7.2;
    private double BodyWidth => IsCat ? 19 : 20.5;
    private bool Droops => _mood == PetMood.Tired || _action == PetAction.Sleep;

    private static Part Dot(double x, double y, double rx, double ry) => new(new EllipseGeometry(new Rect(x - rx, y - ry, rx * 2, ry * 2)));
    private static Part Bar(Point from, Point to, double width) => new(new LineGeometry(from, to), width);

    /// <summary>겹친 부분들을 한 덩어리로 그린다: 테두리를 모두 먼저, 채움을 그 위에 — 이음매에 테두리가 남지 않는다.</summary>
    private void Join(DrawingContext g, IBrush fill, params ReadOnlySpan<Part> parts)
    {
        foreach (var p in parts) g.DrawGeometry(p.Width == 0 ? Look.Outline : null, Round(Look.Outline, p.Width + 3.8), p.Shape);
        foreach (var p in parts) g.DrawGeometry(p.Width == 0 ? fill : null, p.Width == 0 ? null : Round(fill, p.Width), p.Shape);
    }

    private void DrawAnimal(DrawingContext g)
    {
        var breath = Math.Sin(_time * (_action == PetAction.Sleep ? 1.6 : 3));
        var head = _action switch
        {
            PetAction.Sit when _onWindow => new Point(62, 57 + breath * 0.4),
            PetAction.Sit => new Point(56, 38 + breath * 0.4),
            PetAction.Sleep => new Point(62, 60 + breath * 0.5),
            PetAction.Held => new Point(48, 32),
            PetAction.Jump => new Point(60, 36),
            PetAction.Fall => new Point(61, 42),
            PetAction.Walk => new Point(62, 40),
            _ => new Point(62, 41 + breath * 0.4),
        };
        // 강아지의 펄럭이는 귀가 창 밖으로 잘리지 않게 머리를 조금 안쪽에 둔다.
        if (!IsCat && _action is not (PetAction.Sit or PetAction.Sleep or PetAction.Held)) head = head.WithX(head.X - 4);
        using (g.PushTransform(_facing < 0 ? Matrix.CreateScale(-1, 1) * Matrix.CreateTranslation(Canvas, 0) : Matrix.Identity))
            switch (_action)
            {
                case PetAction.Sit when _onWindow: LieOnEdge(g, head); break;
                case PetAction.Sit: SitUp(g, head); break;
                case PetAction.Sleep: CurlUp(g, head, breath); break;
                case PetAction.Held: Dangle(g, head); break;
                case PetAction.Jump or PetAction.Fall: Leap(g, head); break;
                default: StandOrWalk(g, head); break;
            }
        // 글자(Z)가 뒤집히지 않게 몸 밖의 표시는 따로. 잘 때는 귀 위에서 나온다.
        DrawMarks(g, Canvas / 2 + _facing * (head.X - Canvas / 2), head.Y - HeadY - (_action == PetAction.Sleep ? 10 : 0));
    }

    // ── 자세 ────────────────────────────────────────────────────────────────────────

    private void StandOrWalk(DrawingContext g, Point head)
    {
        var walking = _action == PetAction.Walk;
        var pace = _mood == PetMood.Hot ? 22 : _mood == PetMood.Tired ? 5 : 10;
        var bob = walking ? Math.Abs(Math.Sin(_time * pace)) * 1.6 : 0;
        var lift = _action == PetAction.Happy ? Math.Abs(Math.Sin(_time * 9)) * 9 : 0;

        // 걸을 때는 대각선끼리 함께 움직이고, 앞으로 나갈 때 발을 든다.
        (Point, Point) Leg(double x, double phase, double foot)
        {
            var (dx, up) = walking ? (Math.Sin(_time * pace + phase) * 5.5, Math.Max(0, Math.Cos(_time * pace + phase)) * 3) : (0, 0);
            return (new Point(x, 64 - bob), new Point(x + dx, foot - up));
        }

        using (g.PushTransform(Matrix.CreateTranslation(0, -lift)))
        {
            DrawTail(g, 23, 57 - bob);
            // 먼 쪽 다리도 걸을 때는 털색이다(색이 번갈아 보이면 게처럼 옆으로 걷는 것 같다).
            foreach (var (hip, foot) in new[] { Leg(36, Math.PI, 73), Leg(59, 0, 73) }) DrawLeg(g, hip, foot, far: !walking);
            DrawTrunk(g, new Point(28, 59.5 - bob), new Point(53, 59.5 - bob), Leg(28, 0, 74.4), Leg(51, Math.PI, 74.4));
            DrawHead(g, head.WithY(head.Y - bob), walking ? _mood == PetMood.Hot ? 7 : 3 : 0);
        }
    }

    /// <summary>뛰어오를 때는 앞뒤로 쭉 뻗고, 떨어질 때는 네 다리를 벌리고 버둥거린다.</summary>
    private void Leap(DrawingContext g, Point head)
    {
        if (_action == PetAction.Jump)
        {
            DrawTail(g, 24, 54);
            DrawLeg(g, new Point(34, 60), new Point(25, 71), far: true);
            DrawLeg(g, new Point(58, 56), new Point(73, 61), far: true);
            DrawTrunk(g, new Point(29, 56), new Point(52, 50), (new Point(28, 60), new Point(17, 69)), (new Point(52, 56), new Point(66, 65)));
            DrawHead(g, head, -6);
            return;
        }
        var flail = Math.Sin(_time * 16) * 2.5;
        DrawTail(g, 23, 56);
        DrawLeg(g, new Point(36, 62), new Point(33 - flail, 73), far: true);
        DrawLeg(g, new Point(58, 61), new Point(70 + flail, 70), far: true);
        DrawTrunk(g, new Point(28, 58), new Point(53, 58), (new Point(28, 62), new Point(19 + flail, 72)), (new Point(51, 62), new Point(60 - flail, 73)));
        DrawHead(g, head, 5);
    }

    /// <summary>집어 들면 몸이 아래로 축 늘어져 머리를 중심으로 흔들린다.</summary>
    private void Dangle(DrawingContext g, Point head)
    {
        var kick = Math.Sin(_time * 14) * 1.8;
        using (g.PushTransform(Turn(Math.Sin(_time * 7) * 6, new Point(48, 20))))
        {
            var tail = IsCat ? Curve(new Point(41, 68), new Point(33, 74), new Point(36 + kick, 82), new Point(29 + kick, 88))
                : Curve(new Point(40, 68), new Point(34, 71), new Point(30 + kick, 74), new Point(30 + kick, 81));
            Join(g, IsCat ? Fur : Look.Mark, new Part(tail, 5.4));
            Join(g, Fur, Bar(new Point(48, 50), new Point(48, 66), BodyWidth),
                Bar(new Point(43, 70), new Point(42 + kick, 83), LegWidth), Bar(new Point(53, 70), new Point(54 + kick, 83), LegWidth));
            DrawPaw(g, 41.5 + kick, 84.5);
            DrawPaw(g, 54.5 + kick, 84.5);
            foreach (var side in new[] { -1, 1 })
            {
                Join(g, Fur, Bar(new Point(48 + side * 8, 54), new Point(48 + side * 15, 64 + side * kick), LegWidth));
                DrawPaw(g, 48 + side * 15.5, 64.6 + side * kick);
            }
            DrawHead(g, head, 0);
        }
    }

    /// <summary>바닥에 엉덩이를 붙이고 앞다리를 세운다.</summary>
    private void SitUp(DrawingContext g, Point head)
    {
        var sway = TailSway();
        var tail = IsCat ? Curve(new Point(28, 71), new Point(10, 78), new Point(6, 66), new Point(13 + (Droops ? -4 : sway), Droops ? 70 : 58))
            : Curve(new Point(27, 68), new Point(19, 68), new Point(14, 65), new Point(13 + (Droops ? -2 : sway), Droops ? 72 : 57));
        Join(g, IsCat ? Fur : Look.Mark, new Part(tail, 5.4));
        DrawLeg(g, new Point(57, 60), new Point(59, 73), far: true);
        Join(g, Fur, Bar(new Point(38, 64), new Point(50, 54), 20), Dot(35, 65, 12, 11.5), Bar(new Point(51, 60), new Point(52, 73), LegWidth));
        DrawPaw(g, 43, 75.4);
        DrawPaw(g, 53.5, 75);
        g.DrawGeometry(null, Look.Fold, Curve(new Point(41, 59), new Point(45, 62.3), new Point(46, 66), new Point(44, 70)));
        if (IsCat)
        {
            g.DrawLine(Look.Stripe, new Point(27, 59.5), new Point(31, 62.5));
            g.DrawLine(Look.Stripe, new Point(24.8, 65.5), new Point(29.8, 66.5));
        }
        else g.DrawEllipse(Look.Mark, null, new Point(31, 62), 5, 4.6);
        DrawHead(g, head, 0);
    }

    /// <summary>창 가장자리에서는 엎드려 앞발과 꼬리를 아래로 늘어뜨린다.</summary>
    private void LieOnEdge(DrawingContext g, Point head)
    {
        var sway = _mood == PetMood.Tired ? 0 : Math.Sin(_time * 2.4) * 2;
        var tail = IsCat ? Curve(new Point(22, 68), new Point(10, 68), new Point(14 + sway, 85), new Point(8 + sway, 90))
            : Curve(new Point(22, 67), new Point(15, 69), new Point(11 + sway, 74), new Point(11 + sway, 87));
        Join(g, IsCat ? Fur : Look.Mark, new Part(tail, 5.4));
        Join(g, Fur, Bar(new Point(30, 66.5), new Point(54, 66.5), 19), Dot(29, 67, 11, 10));
        DrawPaw(g, 38, 75.4);
        DrawCoatMark(g, 25, 59);
        DrawLeg(g, new Point(66, 72), new Point(67 - sway * 0.7, 87), far: true);
        DrawLeg(g, new Point(57, 72), new Point(57 + sway * 0.7, 88.5), far: false);
        DrawHead(g, head, 0);
    }

    /// <summary>배를 깔고 머리를 내린 채 꼬리로 몸을 감는다.</summary>
    private void CurlUp(DrawingContext g, Point head, double breath)
    {
        Join(g, Fur, Dot(39, 65 - breath * 0.4, 25, 12.4 + breath * 0.4));
        DrawCoatMark(g, 26, 56.5 - breath * 0.6);
        DrawHead(g, head, 0);
        var tail = IsCat ? Curve(new Point(16, 69), new Point(19, 79), new Point(32, 76), new Point(41, 74.8))
            : Curve(new Point(16, 68), new Point(18, 73.3), new Point(22.7, 75.5), new Point(30, 74.8));
        Join(g, IsCat ? Fur : Look.Mark, new Part(tail, 5.4));
    }

    // ── 부분 ────────────────────────────────────────────────────────────────────────

    /// <summary>몸통과 가까운 쪽 두 다리(한 덩어리), 그 위의 발과 무늬.</summary>
    private void DrawTrunk(DrawingContext g, Point rump, Point chest, (Point Hip, Point Foot) hind, (Point Hip, Point Foot) fore)
    {
        Join(g, Fur, Bar(rump, chest, BodyWidth), Bar(hind.Hip, hind.Foot, LegWidth), Bar(fore.Hip, fore.Foot, LegWidth));
        DrawPaw(g, hind.Foot.X + 1.3, hind.Foot.Y + 0.6);
        DrawPaw(g, fore.Foot.X + 1.3, fore.Foot.Y + 0.6);
        DrawCoatMark(g, rump.X - 1, rump.Y - BodyWidth / 2 + 1.6);
    }

    private void DrawLeg(DrawingContext g, Point hip, Point foot, bool far)
    {
        Join(g, far ? Look.Mark : Fur, Bar(hip, foot, LegWidth));
        DrawPaw(g, foot.X + 1.3, foot.Y + 0.6);
    }

    private void DrawPaw(DrawingContext g, double x, double y) => Join(g, Paw, Dot(x, y, 4.2, 2.5));

    /// <summary>등의 무늬: 고양이는 줄 둘, 강아지는 얼룩 하나.</summary>
    private void DrawCoatMark(DrawingContext g, double x, double y)
    {
        if (!IsCat) { g.DrawEllipse(Look.Mark, null, new Point(x + 3, y + 3), 6, 4); return; }
        g.DrawLine(Look.Stripe, new Point(x, y), new Point(x - 1, y + 6));
        g.DrawLine(Look.Stripe, new Point(x + 6, y - 0.3), new Point(x + 5.6, y + 5.7));
    }

    /// <summary>고양이는 천천히, 강아지는 빠르게 흔든다. 지치거나 자면 흔들지 않는다.</summary>
    private double TailSway() => Droops ? 0 : IsCat ? Math.Sin(_time * 2.4) * 3 : Math.Sin(_time * (_action is PetAction.Happy or PetAction.Eat ? 24 : 11)) * 3;

    /// <summary>선 자세의 꼬리: 위로 세우고, 지치면 늘어뜨린다.</summary>
    private void DrawTail(DrawingContext g, double x, double y)
    {
        var sway = TailSway();
        var tail = (IsCat, Droops) switch
        {
            (true, false) => Curve(new Point(x, y), new Point(x - 14, y), new Point(x - 5 + sway, y - 16), new Point(x - 14 + sway, y - 25)),
            (true, true) => Curve(new Point(x, y), new Point(x - 11, y + 1), new Point(x - 8, y + 12), new Point(x - 15, y + 15)),
            (false, false) => Curve(new Point(x, y), new Point(x - 7, y - 3), new Point(x - 11, y - 8), new Point(x - 11 + sway, y - 16)),
            (false, true) => Curve(new Point(x, y), new Point(x - 6, y + 1), new Point(x - 9, y + 6), new Point(x - 10, y + 13)),
        };
        Join(g, IsCat ? Fur : Look.Mark, new Part(tail, 5.4));
    }

    private void DrawHead(DrawingContext g, Point at, double tilt)
    {
        var (x, y) = at;
        using (g.PushTransform(Turn(tilt, at)))
        {
            if (IsCat) DrawCatEars(g, x + 3, y - HeadY);
            g.DrawEllipse(Fur, Look.Line, at, HeadX, HeadY);
            if (IsCat)
            {
                for (var i = -1; i <= 1; i++)
                    g.DrawLine(Look.Stripe, new Point(x + 5 + i * 4.6, y - HeadY + (i == 0 ? 2.5 : 3)), new Point(x + 5 + i * 4.2, y - HeadY + (i == 0 ? 8 : 6.5)));
                g.DrawEllipse(Look.Shine, null, new Point(x - 11, y - HeadY * 0.5), 5, 2.6);
            }
            else
            {
                g.DrawEllipse(Look.Mark, null, new Point(x + 12.5, y - 3.5), 6.5, 7.5);   // 눈가의 얼룩
                DrawDogEars(g, x + 3, y - HeadY);
            }
            DrawFace(g, x + 5, y);
        }
    }

    private static Matrix Turn(double degrees, Point around) =>
        Matrix.CreateTranslation(-around.X, -around.Y) * Matrix.CreateRotation(degrees * Math.PI / 180) * Matrix.CreateTranslation(around.X, around.Y);

    private static StreamGeometry Curve(Point from, Point c1, Point c2, Point to)
    {
        var curve = new StreamGeometry();
        using var c = curve.Open();
        c.BeginFigure(from, false);
        c.CubicBezierTo(c1, c2, to);
        c.EndFigure(false);
        return curve;
    }
}
