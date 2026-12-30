using Avalonia;
using Avalonia.Media;
using JackBean.Domain.Pet;

namespace JackBean.App.Pet;

// 고양이·강아지: 원본 그림(PetArt)의 부위를 돌리고 옮겨 자세를 만든다.
// 좌표는 모두 원본 그림의 것(오른쪽을 볼 때)이고, 왼쪽을 볼 때는 그림 전체를 뒤집는다.
internal sealed partial class PetSprite
{
    /// <summary>원본은 창에 꽉 차서, 뛰거나 고개를 기울여도 잘리지 않게 발바닥을 중심으로 줄인다.</summary>
    private const double ArtScale = 0.88;

    /// <summary>원본은 머리가 가슴을 덮어 앞다리가 턱에서 나오는 것처럼 보인다. 머리를 들어 어깨를 드러낸다.</summary>
    private const double HeadLift = -4;

    private bool IsCat => Kind is PetKind.Cat or PetKind.Bicolor;
    private bool Droops => _mood == PetMood.Tired || _action == PetAction.Sleep;

    /// <summary>부위 하나를 놓는 법: 회전 중심(pivot)에서 줄이고 돌린 뒤 옮긴다.</summary>
    private readonly record struct Place(double Turn = 0, double X = 0, double Y = 0, double ScaleX = 1, double ScaleY = 1)
    {
        /// <summary>원본 그대로(<c>default</c> 는 크기가 0 이라 쓰지 않는다).</summary>
        public static readonly Place Rest = new(0);
    }

    private void DrawAnimal(DrawingContext g)
    {
        var art = PetArt.Of(Kind);
        var fit = Matrix.CreateScale(ArtScale, ArtScale) * Matrix.CreateTranslation(Canvas / 2 * (1 - ArtScale), FootY * (1 - ArtScale));
        if (_facing < 0) fit *= Matrix.CreateScale(-1, 1) * Matrix.CreateTranslation(Canvas, 0);
        Point head;
        using (g.PushTransform(fit))
            head = _action switch
            {
                PetAction.Sit when _onWindow => LieOnEdge(g, art),
                PetAction.Sit => SitUp(g, art),
                PetAction.Sleep => CurlUp(g, art),
                PetAction.Held => Dangle(g, art),
                PetAction.Jump or PetAction.Fall => Leap(g, art),
                _ => StandOrWalk(g, art),
            };
        // 글자(Z)가 뒤집히지 않게 몸 밖의 표시는 따로.
        head = head.Transform(fit);
        DrawMarks(g, head.X, head.Y - (_action == PetAction.Sleep ? 26 : 19));
    }

    // ── 자세 (돌려주는 것은 머리 가운데) ─────────────────────────────────────────────

    private Point StandOrWalk(DrawingContext g, PetArt art)
    {
        var walking = _action == PetAction.Walk;
        var pace = _mood == PetMood.Hot ? 22 : _mood == PetMood.Tired ? 5 : 10;
        var bob = walking ? -Math.Abs(Math.Sin(_time * pace)) * 1.6 : 0;
        var lift = _action == PetAction.Happy ? -Math.Abs(Math.Sin(_time * 9)) * 9 : 0;

        // 걸을 때는 대각선끼리 함께 움직이고, 앞으로 나갈 때 발을 든다.
        Place Leg(double phase) => walking
            ? new(-Math.Sin(_time * pace + phase) * 17, 0, lift - Math.Max(0, Math.Cos(_time * pace + phase)) * 3)
            : new(0, 0, lift);

        Draw(g, art["tail"], Tail(0, lift + bob));
        Draw(g, art["leg_back_far"], Leg(Math.PI));
        Draw(g, art["leg_front_far"], Leg(0));
        Draw(g, art["torso"], new(0, 0, lift + bob));
        Draw(g, art["leg_back_near"], Leg(0));
        Draw(g, art["leg_front_near"], Leg(Math.PI));
        return DrawHead(g, art, new(walking ? _mood == PetMood.Hot ? 6 : 2 : 0, 0, HeadLift + lift + bob + (walking ? 0 : Breath() * 0.4)));
    }

    /// <summary>뛰어오를 때는 앞뒤로 쭉 뻗고, 떨어질 때는 네 다리를 벌리고 버둥거린다.</summary>
    private Point Leap(DrawingContext g, PetArt art)
    {
        var jump = _action == PetAction.Jump;
        var flail = jump ? 0 : Math.Sin(_time * 16) * 7;
        using (g.PushTransform(Around(new Point(41, 57), jump ? -10 : 4)))
        {
            Draw(g, art["tail"], Tail(0, 0));
            Draw(g, art["leg_back_far"], new(jump ? 42 : 12 + flail, 0, -1));
            Draw(g, art["leg_front_far"], new(jump ? -52 : -34 - flail, -2, -1));
            Draw(g, art["torso"], Place.Rest);
            Draw(g, art["leg_back_near"], new(jump ? 50 : 30 - flail, 1, -1));
            Draw(g, art["leg_front_near"], new(jump ? -42 : -14 + flail, 1, -1));
        }
        return DrawHead(g, art, jump ? new(-5, -2, -5) : new(5, -2, HeadLift));
    }

    /// <summary>집어 들면 몸이 아래로 축 늘어져 머리를 중심으로 흔들린다.</summary>
    private Point Dangle(DrawingContext g, PetArt art)
    {
        var kick = Math.Sin(_time * 14) * 6;
        const double center = 48;
        using (g.PushTransform(Around(new Point(center, 8), Math.Sin(_time * 7) * 5)))
        {
            Draw(g, art["tail"], new(-104 + kick, center - 30, 19, 0.8, 0.8));
            Draw(g, art["torso"], new(-90, center - 39.5, 5, 0.68, 0.85), art["torso"].Shapes.Take(1));   // 배 쪽이라 등의 무늬는 뺀다
            // 정면이라 가까운 쪽 다리를 좌우로 뒤집어 쓴다.
            foreach (var side in new[] { -1, 1 })
            {
                Draw(g, art["leg_back_near"], new(-side * 6 + kick, center + side * 5.5 - 22, 11.5, side * 0.8, 0.95));
                Draw(g, art["leg_front_near"], new(-side * 38 + kick, center + side * 6.5 - 53, -2, side * 0.75, 0.92));
            }
            return DrawHead(g, art, new(0, center - 61, 1));
        }
    }

    /// <summary>바닥에 엉덩이를 붙이고 뒷다리를 접은 채 앞다리를 세운다. 머리를 들어 가슴과 어깨가 보이게 한다. 선 자세의 부위로는 이 모양이 안 나와 따로 그린 부위(sit_*)를 쓴다.</summary>
    private Point SitUp(DrawingContext g, PetArt art)
    {
        // 지치면 꼬리를 바닥에 뉘어 둔다(늘어뜨리면 바닥 아래로 내려간다).
        Draw(g, art["tail"], Droops ? new(-62, 0, 17, 0.8, 0.8) : Tail(-24, 15, 1));
        Draw(g, art["sit_leg_front_far"], Place.Rest);
        Draw(g, art["sit_torso"], Place.Rest);
        Draw(g, art["sit_leg_front_near"], Place.Rest);
        Draw(g, art["sit_leg_back"], Place.Rest);
        return DrawHead(g, art, new(0, -3, -9 + Breath() * 0.4));
    }

    /// <summary>창 가장자리에서는 엎드려 앞발과 꼬리를 아래로 늘어뜨린다.</summary>
    private Point LieOnEdge(DrawingContext g, PetArt art)
    {
        var sway = _mood == PetMood.Tired ? 0 : Math.Sin(_time * 2.4) * 5;
        Draw(g, art["tail"], new(-128 + sway, 0, 10, 0.9, 0.9));
        Draw(g, art["leg_front_far"], new(-sway, -2, 11));
        Draw(g, art["torso"], new(0, 0, 8));
        Draw(g, art["sit_leg_back"], new(0, -5, 1));
        Draw(g, art["leg_front_near"], new(sway, 0, 11));
        return DrawHead(g, art, new(0, 0, 4 + Breath() * 0.4));
    }

    /// <summary>배를 깔고 머리를 내린다. 고양이는 꼬리로 몸을 감는다.</summary>
    private Point CurlUp(DrawingContext g, PetArt art)
    {
        var breath = Breath() * 0.5;
        if (!IsCat) Draw(g, art["tail"], new(-70, -1, 14, 0.8, 0.8));
        Draw(g, art["torso"], new(0, 0, 8.5 - breath, 1, 1 + breath * 0.03));
        var head = DrawHead(g, art, new(0, 0, 20 + breath));
        if (IsCat) Draw(g, art["tail"], new(115, 0, 18, 0.9, 0.9));
        return head;
    }

    // ── 부위 ────────────────────────────────────────────────────────────────────────

    private double Breath() => Math.Sin(_time * (_action == PetAction.Sleep ? 1.6 : 3));

    /// <summary>고양이는 천천히, 강아지는 빠르게 흔든다. 지치면 늘어뜨린 채 흔들지 않는다.</summary>
    private Place Tail(double turn, double y, double x = 0) => Droops
        ? new(-118, x, y + 2, 0.8, 0.8)
        : new(turn + (IsCat ? Math.Sin(_time * 2.4) * 6 : Math.Sin(_time * (_action is PetAction.Happy or PetAction.Eat ? 24 : 11)) * 9), x, y);

    private void Draw(DrawingContext g, PetArt.Part part, Place at) => Draw(g, part, at, part.Shapes);

    private void Draw(DrawingContext g, PetArt.Part part, Place at, IEnumerable<PetArt.Shape> shapes)
    {
        var (x, y) = part.Pivot;
        var scaled = at.ScaleX != 1 || at.ScaleY != 1;
        using (g.PushTransform(Around(part.Pivot, at.Turn) * Matrix.CreateTranslation(at.X, at.Y)))
            foreach (var shape in shapes)
            {
                var geometry = shape.Geometry;
                if (scaled)   // 모양만 줄이고 선 굵기는 그대로 둔다
                {
                    geometry = geometry.Clone();
                    geometry.Transform = new MatrixTransform(Matrix.CreateTranslation(-x, -y) * Matrix.CreateScale(at.ScaleX, at.ScaleY) * Matrix.CreateTranslation(x, y));
                }
                var (fill, pen) = shape.Paint(_mood);
                g.DrawGeometry(fill, pen, geometry);
            }
    }

    private Point DrawHead(DrawingContext g, PetArt art, Place at)
    {
        var head = art["head"];
        var place = Around(head.Pivot, at.Turn) * Matrix.CreateTranslation(at.X, at.Y);
        using (g.PushTransform(place))
            foreach (var part in art.HeadParts)
                if (part != head) Draw(g, part, new(EarTurn(part.Id == "ear_left" ? -1 : 1)));
                else
                {
                    Draw(g, head, Place.Rest, head.Shapes.Where(s => s.Group is not ("eyes" or "mouth")));
                    DrawEyes(g, art);
                    DrawMouth(g, art);
                }
        return head.Pivot.Transform(place);
    }

    /// <summary>귀의 기울기(side: 왼쪽 -1, 오른쪽 1). 고양이는 가끔 쫑긋하고, 강아지는 뛸 때 펄럭인다.</summary>
    private double EarTurn(int side) => IsCat
        ? side * (_mood == PetMood.Tired ? 16 : _action is PetAction.Fall or PetAction.Held ? 9 : side == 1 && _time % 5.1 < 0.2 ? 6 : 0)
        : -side * _action switch
        {
            PetAction.Fall or PetAction.Jump => 34 + Math.Sin(_time * 18) * 8,
            PetAction.Walk or PetAction.Happy => Math.Abs(Math.Sin(_time * 10)) * 12,
            _ => 0,
        };

    private void DrawEyes(DrawingContext g, PetArt art)
    {
        var line = Round(art.Ink, 2.4);
        var closed = _action == PetAction.Sleep || _time % 3.7 < 0.13;
        if (_action == PetAction.Happy || closed)
        {
            foreach (var eye in art.Eyes)
                if (_action == PetAction.Happy) Arc(g, line, eye.X, eye.Y + 1.5, 4.4, -6); else Arc(g, line, eye.X, eye.Y, 4.4, 4);
            return;
        }
        var wide = _action is PetAction.Fall or PetAction.Held or PetAction.Eat ? 1.15 : 1;
        var shapes = art["head"].Shapes.Where(s => s.Group == "eyes").ToArray();
        for (var i = 0; i < shapes.Length; i++)
        {
            var (x, y) = art.Eyes[i / 2];
            using (g.PushTransform(Matrix.CreateTranslation(-x, -y) * Matrix.CreateScale(wide, _mood == PetMood.Tired ? wide * 0.55 : wide) * Matrix.CreateTranslation(x, y)))
                g.DrawGeometry(shapes[i].Paint(_mood).Fill, null, shapes[i].Geometry);
        }
    }

    private void DrawMouth(DrawingContext g, PetArt art)
    {
        var (x, y) = art.Mouth;
        if (_action == PetAction.Eat)
        {
            var open = 5.2 + Math.Sin(_time * 6);
            g.DrawEllipse(Mouth, Round(art.Ink, 2), new Point(x, y + 2), 5.6, open);
            g.DrawEllipse(Tongue, null, new Point(x, y + 2 + open * 0.5), 3.3, open * 0.4);
        }
        else if (_action is PetAction.Fall or PetAction.Held || (_mood == PetMood.Hot && _action is not (PetAction.Happy or PetAction.Sleep)))
            g.DrawEllipse(Mouth, Round(art.Ink, 1.2), new Point(x, y + 1), 3, 3.6);
        else if (_action == PetAction.Sleep || _mood == PetMood.Tired) Arc(g, Round(art.Ink, 1.9), x, y + (_mood == PetMood.Tired ? 2 : 0), 3.6, _mood == PetMood.Tired ? -2.5 : 3);
        else Draw(g, art["head"], Place.Rest, art["head"].Shapes.Where(s => s.Group == "mouth"));
    }

    private static Matrix Around(Point pivot, double degrees) =>
        Matrix.CreateTranslation(-pivot.X, -pivot.Y) * Matrix.CreateRotation(degrees * Math.PI / 180) * Matrix.CreateTranslation(pivot.X, pivot.Y);
}
