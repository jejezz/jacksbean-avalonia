namespace JackBean.Domain.Pet;

public enum PetAction { Walk, Sit, Sleep, Jump, Fall, Held, Happy, Eat, Stand }

/// <summary>
/// 펫의 움직임. 화면도 시계도 모르고, <see cref="Step"/> 에 흐른 시간을 넣으면 한 걸음 나아간다(시험은 씨앗을 정한 <see cref="Random"/> 으로).
/// <see cref="X"/> 는 몸의 가로 가운데, <see cref="Y"/> 는 발바닥. 단위는 데스크톱 좌표이고 속도·크기에는 <see cref="Scale"/> 을 곱한다.
/// </summary>
public sealed class PetBrain(Random random)
{
    private const double WalkSpeed = 36, RunSpeed = 130, TiredSpeed = 16, Gravity = 1500, MaxFall = 1400, MaxThrow = 1200;
    private const double HappySeconds = 1.3;

    private IReadOnlyList<Ledge> _ledges = [];
    private Ledge? _ground;
    private double _left;                 // 지금 행동의 남은 시간
    private double _vx, _vy;
    private (double X, double Y) _from;
    private Ledge _target;
    private double _targetOffset, _jumpTime, _jumpLength;

    public double X { get; private set; }
    public double Y { get; private set; }
    public double Scale { get; set; } = 1;
    public PetAction Action { get; private set; } = PetAction.Fall;
    public PetMood Mood { get; private set; }
    /// <summary>바꿔도 있던 자리에서 하던 일을 이어서 한다 — 다음에 할 일부터 새 성격을 따른다.</summary>
    public PetKind Kind { get; set; }
    /// <summary>바라보는 쪽: 오른쪽 1, 왼쪽 -1.</summary>
    public int Facing { get; private set; } = 1;
    /// <summary>놓인 자리에 가만히 있는다: 걷기·뛰기·떨어지기 없이 앉았다 섰다 하고 가끔 잔다. 공중이어도 머물고 창이 움직여도 따라가지 않는다. <see cref="Pin"/>.</summary>
    public bool Pinned { get; private set; }
    /// <summary>창 가장자리에 있다(바닥이 아니다) — 앉을 때 다리를 아래로 늘어뜨린다.</summary>
    public bool OnWindow => _ground is { IsFloor: false };
    /// <summary>자주 그려야 하는가. 앉거나 자는 동안은 천천히 그려서 이 앱이 배터리를 쓰지 않게 한다.</summary>
    public bool IsLively => Action is not (PetAction.Sit or PetAction.Stand or PetAction.Sleep);

    public void PlaceAt(double x, double y)
    {
        X = x; Y = y;
        if (!Pinned) Drop(0, 0);
    }

    /// <summary>지금 자리에 멈추거나(true) 다시 돌아다닌다(false — 공중이면 떨어진다).</summary>
    public void Pin(bool pinned)
    {
        if (Pinned == pinned) return;
        Pinned = pinned;
        _ground = null;
        if (Action is PetAction.Held or PetAction.Eat) return;   // 놓거나 파일을 거둘 때 이어진다
        if (!pinned) { if (Action != PetAction.Happy) Drop(0, 0); }   // 좋아하는 중이면 마저 하고 내려간다(Step)
        else if (Action is PetAction.Walk or PetAction.Jump or PetAction.Fall) Decide();
    }

    public void Observe(PetVitals vitals)
    {
        var mood = PetMoods.Next(Mood, vitals);
        if (mood == Mood) return;
        Mood = mood;
        if (Action is PetAction.Walk or PetAction.Sit or PetAction.Stand or PetAction.Sleep) Decide();   // 바뀐 기분이 바로 보이게
    }

    /// <summary>창과 화면이 바뀌었다. 서 있던 창이 옮겨졌으면 타고 가고, 닫히거나 가려졌으면 떨어진다.</summary>
    public void SetLedges(IReadOnlyList<Ledge> ledges)
    {
        _ledges = ledges;
        if (_ground is not { } old) return;
        var moved = X;
        foreach (var l in ledges)
            if (l.Owner == old.Owner) { moved = X + l.Origin - old.Origin; break; }
        foreach (var l in ledges)
            if (l.Owner == old.Owner && l.Spans(moved)) { X = moved; Y = l.Y; _ground = l; return; }
        _ground = null;
        if (Action is not (PetAction.Held or PetAction.Jump)) Drop(0, 0);
    }

    // ── 사용자가 하는 일 ────────────────────────────────────────────────────────────

    public void Grab() { _ground = null; Action = PetAction.Held; }

    public void MoveTo(double x, double y)
    {
        if (Action != PetAction.Held) return;
        if (Math.Abs(x - X) > 1) Facing = x > X ? 1 : -1;
        X = x; Y = y;
    }

    /// <summary>놓았다 — 던진 속도(초당 데스크톱 좌표)로 날아가다 떨어진다. 가만히 있기면 놓은 자리에 머문다.</summary>
    public void Release(double vx, double vy)
    {
        if (Action != PetAction.Held) return;
        if (Pinned) Decide(); else Drop(vx, vy);
    }

    /// <summary>쓰다듬었다(누르거나 커서로 문지르기, <see cref="PetRub"/>).</summary>
    public void Pet()
    {
        if (_ground == null && !Pinned) return;
        Action = PetAction.Happy;
        _left = HappySeconds;
    }

    /// <summary>파일을 끌고 왔다: 멈춰서 입을 벌리고, 가면 하던 대로 돌아간다. 떨어지는 중이어도 그 자리에 멈춰 놓기 쉽게 한다.</summary>
    public void OfferFood(bool offered)
    {
        if (offered) { if (Action != PetAction.Held) Action = PetAction.Eat; }
        else if (Action == PetAction.Eat) Decide();
    }

    // ── 시간 ────────────────────────────────────────────────────────────────────────

    public void Step(double dt)
    {
        switch (Action)
        {
            case PetAction.Walk: Walk(dt); break;
            case PetAction.Jump: Fly(dt); break;
            case PetAction.Fall: FallDown(dt); break;
            case PetAction.Sit or PetAction.Stand or PetAction.Sleep or PetAction.Happy:
                if ((_left -= dt) > 0) break;
                if (_ground == null && !Pinned) Drop(0, 0); else Decide();
                break;
        }
    }

    private PetNature Nature => PetNature.Of(Kind);
    private double Speed => Scale * Nature.Pace * Mood switch { PetMood.Hot => RunSpeed, PetMood.Tired => TiredSpeed, PetMood.Charging => WalkSpeed * 1.5, _ => WalkSpeed };

    private void Walk(double dt)
    {
        if (_ground is not { } g) { Drop(0, 0); return; }
        X += Facing * Speed * dt;
        if (!g.Spans(X))
        {
            // 창 끝이면 가끔 그대로 뛰어내리고, 바닥 끝(화면 가장자리)이면 늘 돌아선다.
            if (!g.IsFloor && random.NextDouble() < 0.35) { Drop(Facing * Speed, 0); return; }
            X = Math.Clamp(X, g.Left, g.Right);
            Facing = -Facing;
        }
        if ((_left -= dt) <= 0) Decide();
    }

    private void Fly(double dt)
    {
        _jumpTime += dt;
        // 뛰는 사이 목표 창이 움직이면 따라가고, 사라지면 떨어진다.
        var found = false;
        foreach (var l in _ledges)
            if (l.Owner == _target.Owner && l.Spans(l.Origin + _targetOffset)) { _target = l; found = true; break; }
        if (!found) { Drop(0, 0); return; }
        var t = Math.Min(1, _jumpTime / _jumpLength);
        var (tx, ty) = (_target.Origin + _targetOffset, _target.Y);
        X = _from.X + (tx - _from.X) * t;
        Y = _from.Y + (ty - _from.Y) * t - 4 * t * (1 - t) * (60 * Scale + Math.Abs(ty - _from.Y) * 0.25);
        if (t >= 1) Land(_target);
    }

    private void FallDown(double dt)
    {
        var before = Y;
        _vy = Math.Min(_vy + Gravity * Scale * dt, MaxFall * Scale);
        X += _vx * dt;
        Y += _vy * dt;
        KeepOnScreen();
        Ledge? hit = null;
        if (_vy >= 0)
            foreach (var l in _ledges)
                if (l.Spans(X) && l.Y >= before - 0.5 && l.Y <= Y && (hit is null || l.Y < hit.Value.Y)) hit = l;
        // 이미 모든 바닥보다 아래다(모니터를 뺐다): 그 자리의 바닥으로 올린다.
        if (hit is null)
        {
            Ledge? lowest = null;
            foreach (var l in _ledges)
                if (l.IsFloor && l.Spans(X) && (lowest is null || l.Y > lowest.Value.Y)) lowest = l;
            if (lowest is { } floor && Y > floor.Y) hit = floor;
        }
        if (hit is { } ground) Land(ground);
    }

    /// <summary>화면 밖으로 던져도 가장 가까운 화면의 가장자리에 부딪혀 떨어진다.</summary>
    private void KeepOnScreen()
    {
        double? best = null;
        foreach (var l in _ledges)
        {
            if (!l.IsFloor) continue;
            if (l.Spans(X)) return;
            var x = Math.Clamp(X, l.Left, l.Right);
            if (best is null || Math.Abs(x - X) < Math.Abs(best.Value - X)) best = x;
        }
        if (best is { } b) { X = b; _vx = 0; }
    }

    private void Drop(double vx, double vy)
    {
        _ground = null;
        _vx = Math.Clamp(vx, -MaxThrow * Scale, MaxThrow * Scale);
        _vy = Math.Clamp(vy, -MaxThrow * Scale, MaxThrow * Scale);
        Action = PetAction.Fall;
    }

    private void Land(Ledge ground)
    {
        _ground = ground;
        Y = ground.Y;
        Action = PetAction.Sit;            // 내려앉아 잠깐 숨을 고른다
        _left = 0.4 + random.NextDouble();
    }

    private void Decide()
    {
        if (Pinned) { Rest(); return; }
        if (_ground is null) { Drop(0, 0); return; }
        // 걷기·뛰어오르기·앉기, 나머지는 자기.
        var (walk, jump, sit) = Mood switch
        {
            PetMood.Hot => (0.75, 0.20, 0.05),
            PetMood.Tired => (0.15, 0.00, 0.25),
            PetMood.Charging => (0.45, 0.35, 0.20),
            _ => (Nature.Walk, Nature.Jump, Nature.Sit),
        };
        var roll = random.NextDouble();
        if (roll < walk) StartWalk();
        else if (roll < walk + jump) { if (!StartJump()) StartWalk(); }
        else if (roll < walk + jump + sit) SitDown();
        else FallAsleep();
    }

    /// <summary>제자리에서 할 일: 서 있었으면 앉거나 자고, 아니면 일어선다.</summary>
    private void Rest()
    {
        if (Action != PetAction.Stand) { Action = PetAction.Stand; _left = 4 + random.NextDouble() * 8; return; }
        var asleep = 1 - Nature.Walk - Nature.Jump - Nature.Sit;
        var sleep = Mood switch { PetMood.Hot => 0, PetMood.Tired => 0.75, _ => asleep / (asleep + Nature.Sit) };
        if (random.NextDouble() < sleep) FallAsleep(); else SitDown();
    }

    private void SitDown() { Action = PetAction.Sit; _left = 4 + random.NextDouble() * 8; }

    private void FallAsleep() { Action = PetAction.Sleep; _left = 15 + random.NextDouble() * 25; }

    private void StartWalk()
    {
        Action = PetAction.Walk;
        Facing = random.Next(2) == 0 ? -1 : 1;
        _left = 3 + random.NextDouble() * 6;
    }

    private bool StartJump()
    {
        var options = _ledges.Where(l => l.Owner != _ground!.Value.Owner).ToList();
        if (options.Count == 0) return false;
        _target = options[random.Next(options.Count)];
        var x = _target.Left + (_target.Right - _target.Left) * (0.1 + 0.8 * random.NextDouble());
        _targetOffset = x - _target.Origin;
        _from = (X, Y);
        _jumpTime = 0;
        _jumpLength = Math.Clamp(Math.Sqrt(Math.Pow(x - X, 2) + Math.Pow(_target.Y - Y, 2)) / (900 * Scale), 0.5, 1.4);
        Facing = x >= X ? 1 : -1;
        _ground = null;
        Action = PetAction.Jump;
        return true;
    }
}
