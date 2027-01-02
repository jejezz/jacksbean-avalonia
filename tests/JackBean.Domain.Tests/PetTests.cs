using JackBean.Domain.Pet;
using JackBean.Domain.Window;

namespace JackBean.Domain.Tests;

public class PetTests
{
    private static readonly RectD Screen = new(0, 0, 1000, 800);
    private const double Size = 80;

    private static IReadOnlyList<Ledge> Terrain(params DesktopWindow[] windows) => PetTerrain.Build(windows, [Screen], Size);
    private static DesktopWindow Win(long id, double x, double y, double w, double h) => new(id, new RectD(x, y, w, h));

    private static void Run(PetBrain pet, double seconds, Action? each = null)
    {
        for (var t = 0.0; t < seconds; t += 1 / 30.0) { pet.Step(1 / 30.0); each?.Invoke(); }
    }

    /// <summary>x=500 에서 떨어뜨려 첫 착지까지.</summary>
    private static PetBrain Landed(IReadOnlyList<Ledge> ledges, int seed = 1)
    {
        var pet = new PetBrain(new Random(seed));
        pet.SetLedges(ledges);
        pet.PlaceAt(500, 100);
        for (var i = 0; i < 300 && pet.Action == PetAction.Fall; i++) pet.Step(1 / 30.0);
        Assert.Equal(PetAction.Sit, pet.Action);
        return pet;
    }

    [Fact]
    public void 창의_위쪽과_화면_바닥에_설_수_있다()
    {
        var ledges = Terrain(Win(7, 200, 300, 400, 300));
        Assert.Contains(new Ledge(-1, 0, 1000, 800, 0), ledges);
        Assert.Contains(new Ledge(7, 200, 600, 300, 200), ledges);
    }

    [Fact]
    public void 앞_창에_가려진_부분은_빠지고_뒤_창은_가리지_않는다()
    {
        var ledges = Terrain(Win(1, 350, 200, 100, 300), Win(2, 200, 300, 400, 300));   // 1 이 앞
        Assert.Equal([(200d, 350d), (450d, 600d)], ledges.Where(l => l.Owner == 2).Select(l => (l.Left, l.Right)));
        Assert.Equal((350d, 450d), ledges.Where(l => l.Owner == 1).Select(l => (l.Left, l.Right)).Single());
    }

    [Fact]
    public void 최대화한_창과_너무_좁은_자리는_버린다() =>
        Assert.All(Terrain(Win(1, 0, 0, 1000, 800), Win(2, 100, 300, 50, 100)), l => Assert.True(l.IsFloor));

    [Fact]
    public void 떨어지면_아래의_첫_가장자리에_앉는다()
    {
        Assert.Equal(300, Landed(Terrain(Win(7, 200, 300, 600, 300))).Y);
        Assert.Equal(800, Landed(Terrain()).Y);
    }

    [Fact]
    public void 창을_옮기면_타고_가고_닫으면_바닥으로_떨어진다()
    {
        var pet = Landed(Terrain(Win(7, 200, 300, 600, 300)));
        var x = pet.X;
        pet.SetLedges(Terrain(Win(7, 260, 350, 600, 300)));
        Assert.Equal((x + 60, 350d), (pet.X, pet.Y));
        pet.SetLedges(Terrain());
        Assert.Equal(PetAction.Fall, pet.Action);
        for (var i = 0; i < 300 && pet.Action == PetAction.Fall; i++) pet.Step(1 / 30.0);
        Assert.Equal(800, pet.Y);
    }

    [Theory]
    [InlineData(5000, -3000)]
    [InlineData(-9999, 200)]
    public void 화면_밖으로_던져도_화면_안에_떨어진다(double vx, double vy)
    {
        var pet = Landed(Terrain());
        pet.Grab();
        pet.MoveTo(500, 400);
        pet.Release(vx, vy);
        for (var i = 0; i < 600 && pet.Action == PetAction.Fall; i++) pet.Step(1 / 30.0);
        Assert.InRange(pet.X, 0, 1000);
        Assert.Equal(800, pet.Y);
    }

    [Fact]
    public void 오래_놔두어도_화면을_벗어나지_않고_창에도_올라간다()
    {
        for (var seed = 0; seed < 10; seed++)
        {
            var pet = Landed(Terrain(Win(7, 600, 400, 300, 200)), seed);
            var climbed = false;
            Run(pet, 900, () =>
            {
                climbed |= pet.OnWindow;
                Assert.InRange(pet.X, 0, 1000);
                Assert.True(pet.Y <= 800);
            });
            Assert.True(climbed);
        }
    }

    [Fact]
    public void 모니터를_빼도_남은_화면으로_돌아온다()
    {
        var pet = new PetBrain(new Random(1));
        pet.SetLedges(PetTerrain.Build([], [Screen, new RectD(1000, 0, 1000, 1200)], Size));
        pet.PlaceAt(1500, 1100);
        Run(pet, 0.5);
        pet.SetLedges(Terrain());
        Run(pet, 0.2);
        Assert.InRange(pet.X, 0, 1000);
        Assert.Equal(800, pet.Y);
    }

    [Fact]
    public void 파일을_내밀면_멈춰서_기다리고_거두면_움직인다()
    {
        var pet = Landed(Terrain());
        pet.OfferFood(true);
        var x = pet.X;
        Run(pet, 20, () => Assert.Equal(PetAction.Eat, pet.Action));
        Assert.Equal(x, pet.X);
        pet.OfferFood(false);
        Assert.NotEqual(PetAction.Eat, pet.Action);
    }

    [Fact]
    public void 쓰다듬으면_잠깐_기뻐하고_공중에서는_무시한다()
    {
        var pet = Landed(Terrain());
        pet.Pet();
        Assert.Equal(PetAction.Happy, pet.Action);
        Run(pet, 1.5);
        Assert.NotEqual(PetAction.Happy, pet.Action);
        pet.PlaceAt(500, 100);
        pet.Pet();
        Assert.Equal(PetAction.Fall, pet.Action);
    }

    [Theory]
    [InlineData(PetKind.Bean)]
    [InlineData(PetKind.Cat)]
    [InlineData(PetKind.Dog)]
    [InlineData(PetKind.Bicolor)]
    [InlineData(PetKind.Poodle)]
    public void 가만히_있기면_공중이어도_그_자리에서_앉았다_섰다만_한다(PetKind kind)
    {
        var pet = new PetBrain(new Random(2)) { Kind = kind };
        pet.SetLedges(Terrain());
        pet.PlaceAt(500, 100);
        pet.Pin(true);
        var seen = new HashSet<PetAction>();
        Run(pet, 1200, () => { seen.Add(pet.Action); Assert.Equal((500d, 100d), (pet.X, pet.Y)); });
        Assert.Equal([PetAction.Sit, PetAction.Sleep, PetAction.Stand], seen.Order());
        pet.Observe(new PetVitals(0.9, 0.8, false));   // CPU 가 바빠도 뛰지 않는다
        Run(pet, 600, () => Assert.Equal((500d, 100d), (pet.X, pet.Y)));
    }

    [Fact]
    public void 가만히_있기면_끌어다_놓은_곳에_머물고_던져지지_않는다()
    {
        var pet = Landed(Terrain());
        pet.Pin(true);
        pet.Grab();
        pet.MoveTo(300, 250);
        pet.Release(900, -900);
        Run(pet, 30, () => Assert.Equal((300d, 250d), (pet.X, pet.Y)));
        pet.Pet();
        Assert.Equal(PetAction.Happy, pet.Action);
        pet.OfferFood(true);
        Assert.Equal(PetAction.Eat, pet.Action);
        pet.OfferFood(false);
        Run(pet, 30, () => Assert.Equal((300d, 250d), (pet.X, pet.Y)));
    }

    [Fact]
    public void 가만히_있기면_창이_움직여도_따라가지_않고_풀면_떨어져_다시_돌아다닌다()
    {
        var pet = Landed(Terrain(Win(7, 200, 300, 600, 300)));
        var at = (pet.X, pet.Y);
        pet.Pin(true);
        pet.SetLedges(Terrain(Win(7, 260, 350, 600, 300)));
        Run(pet, 5);
        Assert.Equal(at, (pet.X, pet.Y));
        pet.SetLedges(Terrain());
        pet.Pin(false);
        Assert.Equal(PetAction.Fall, pet.Action);
        var walked = false;
        Run(pet, 300, () => walked |= pet.Action == PetAction.Walk);
        Assert.True(walked);
        Assert.Equal(800, pet.Y);
    }

    [Fact]
    public void 좋아하는_중에_말풍선이_닫혀도_마저_좋아하고_내려간다()
    {
        var pet = Landed(Terrain(Win(7, 200, 300, 600, 300)));
        pet.Pin(true);
        pet.Pet();
        pet.Pin(false);
        Assert.Equal(PetAction.Happy, pet.Action);
        Run(pet, 1);
        Assert.Equal(PetAction.Happy, pet.Action);
        var fell = false;
        Run(pet, 1, () => fell |= pet.Action == PetAction.Fall);
        Assert.True(fell);
        Assert.NotEqual(PetAction.Happy, pet.Action);
    }

    [Theory]
    [InlineData(500, 400, 500, 400)]
    [InlineData(-50, 10, 0, 80)]          // 왼쪽 위 밖 — 키만큼 띄운다
    [InlineData(5000, 5000, 2000, 1200)]  // 가까운 모니터로
    public void 가만히_있는_자리는_화면_안으로_끌어들인다(double x, double y, double fitX, double fitY) =>
        Assert.Equal(new PetSpot(fitX, fitY), new PetSpot(x, y).Fit([Screen, new RectD(1000, 0, 1000, 1200)], Size));

    [Fact]
    public void 고양이는_더_자고_강아지는_더_걷는다()
    {
        (double Walk, double Sleep) Life(PetKind kind)
        {
            var pet = new PetBrain(new Random(3)) { Kind = kind };
            pet.SetLedges(Terrain());
            pet.PlaceAt(500, 100);
            int walk = 0, sleep = 0, all = 0;
            Run(pet, 20000, () =>
            {
                all++;
                if (pet.Action == PetAction.Walk) walk++;
                if (pet.Action == PetAction.Sleep) sleep++;
                Assert.InRange(pet.X, 0, 1000);
            });
            return ((double)walk / all, (double)sleep / all);
        }
        var (bean, cat, dog) = (Life(PetKind.Bean), Life(PetKind.Cat), Life(PetKind.Dog));
        Assert.True(cat.Sleep > bean.Sleep && cat.Sleep > dog.Sleep);
        Assert.True(dog.Walk > bean.Walk && bean.Walk > cat.Walk);
    }

    [Fact]
    public void 모습을_바꿔도_있던_자리에_그대로_있다()
    {
        var pet = Landed(Terrain(Win(7, 200, 300, 600, 300)));
        var before = (pet.X, pet.Y, pet.Action, pet.OnWindow);
        pet.Kind = PetKind.Cat;
        Assert.Equal(before, (pet.X, pet.Y, pet.Action, pet.OnWindow));
    }

    [Theory]
    [InlineData(PetKind.Bean)]
    [InlineData(PetKind.Cat)]
    [InlineData(PetKind.Dog)]
    [InlineData(PetKind.Bicolor)]
    [InlineData(PetKind.Poodle)]
    public void 성격의_확률은_합쳐서_1_을_넘지_않는다(PetKind kind)
    {
        var n = PetNature.Of(kind);
        Assert.InRange(n.Walk + n.Jump + n.Sit, 0.5, 0.99);   // 나머지는 자기
        Assert.True(n.Pace > 0);
    }

    [Theory]
    [InlineData(PetMood.Normal, 0.60, null, false, PetMood.Normal)]
    [InlineData(PetMood.Normal, 0.75, null, false, PetMood.Hot)]
    [InlineData(PetMood.Hot, 0.60, null, false, PetMood.Hot)]          // 꺼지는 값은 더 낮다
    [InlineData(PetMood.Hot, 0.40, null, false, PetMood.Normal)]
    [InlineData(PetMood.Normal, 0.95, 0.10, false, PetMood.Tired)]     // 배터리가 먼저
    [InlineData(PetMood.Tired, 0.10, 0.23, false, PetMood.Tired)]
    [InlineData(PetMood.Tired, 0.10, 0.10, true, PetMood.Charging)]
    [InlineData(PetMood.Charging, 0.10, 0.90, false, PetMood.Normal)]
    public void 기분은_CPU_와_배터리를_따른다(PetMood now, double cpu, double? battery, bool charging, PetMood expected) =>
        Assert.Equal(expected, PetMoods.Next(now, new PetVitals(cpu, battery, charging)));

    [Fact]
    public void 배터리가_없을수록_더_자고_CPU_가_바쁘면_자지_않는다()
    {
        double Asleep(PetVitals v)
        {
            var pet = Landed(Terrain());
            pet.Observe(v);
            int asleep = 0, all = 0;
            Run(pet, 1800, () => { all++; if (pet.Action == PetAction.Sleep) asleep++; });
            return (double)asleep / all;
        }
        var normal = Asleep(new PetVitals(0.1, 0.8, false));
        Assert.True(Asleep(new PetVitals(0.1, 0.1, false)) > normal);
        Assert.Equal(0, Asleep(new PetVitals(0.9, 0.8, false)));
    }
}
