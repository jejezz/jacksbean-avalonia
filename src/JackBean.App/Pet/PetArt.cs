using System.Globalization;
using System.Xml.Linq;
using Avalonia;
using Avalonia.Media;
using Avalonia.Platform;
using JackBean.Domain.Pet;

namespace JackBean.App.Pet;

/// <summary>
/// 고양이·강아지의 원본 그림(<c>Assets/Pets/*.svg</c>, 서 있는 자세 하나)을 부위별로 읽는다. 자세는 <see cref="PetSprite"/> 가 부위를 돌리고 옮겨 만든다.
/// 읽는 것은 이 그림들이 쓰는 만큼뿐이다: <c>g</c> 의 id·data-pivot, <c>path</c>, <c>ellipse</c>, 단색 fill·stroke.
/// 부위 이름은 네 그림이 같아야 한다: tail, leg_{back,front}_{far,near}, torso, ear_{left,right}, head 와 그 안의 eyes, mouth.
/// </summary>
internal sealed class PetArt
{
    /// <param name="Group">가장 안쪽 묶음의 이름(머리 안의 눈·입은 따로 그린다).</param>
    internal sealed record Shape(string Group, Geometry Geometry, Color? Fill, Color? Stroke, double Width)
    {
        private readonly (IBrush? Fill, Pen? Pen)[] _paints = [.. Enum.GetValues<PetMood>().Select(m => (
            Fill is { } f ? Solid(Tint(Group, f, m)) : null,
            Stroke is { } s ? new Pen(Solid(Tint(Group, s, m)), Width, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round) : null))];

        public (IBrush? Fill, Pen? Pen) Paint(PetMood mood) => _paints[(int)mood];
    }

    internal sealed record Part(string Id, Point Pivot, IReadOnlyList<Shape> Shapes);

    private static readonly Dictionary<PetKind, PetArt> Loaded = [];

    private readonly Dictionary<string, Part> _parts;

    /// <summary>머리에 딸린 부위를 그리는 순서(귀가 머리 뒤인 고양이와 앞인 강아지가 다르다).</summary>
    public IReadOnlyList<Part> HeadParts { get; }
    public IReadOnlyList<Point> Eyes { get; }
    public Point Mouth { get; }
    public IBrush Ink { get; }
    public Part this[string id] => _parts[id];

    /// <summary>처음 쓸 때 한 번만 읽는다.</summary>
    public static PetArt Of(PetKind kind)
    {
        if (!Loaded.TryGetValue(kind, out var art))
        {
            using var svg = AssetLoader.Open(new Uri($"avares://JacksBean/Assets/Pets/{kind.ToString().ToLowerInvariant()}.svg"));
            Loaded[kind] = art = new PetArt(XDocument.Load(svg).Root!);
        }
        return art;
    }

    private PetArt(XElement svg)
    {
        var parts = svg.Elements().Select(g => new Part(Id(g), Pivot(g), [.. Read(g)])).ToList();
        _parts = parts.ToDictionary(p => p.Id);
        HeadParts = [.. parts.Where(p => p.Id == "head" || p.Id.StartsWith("ear_", StringComparison.Ordinal))];
        // 눈은 눈동자·반짝임 순으로 두 쌍이다.
        var eyes = _parts["head"].Shapes.Where(s => s.Group == "eyes").ToList();
        Eyes = [eyes[0].Geometry.Bounds.Center, eyes[2].Geometry.Bounds.Center];
        Ink = Solid(eyes[0].Fill!.Value);
        Mouth = Pivot(svg.Descendants().Single(g => Id(g) == "mouth"));
    }

    private static string Id(XElement e) => (string?)e.Attribute("id") ?? "";
    private static double Number(XElement e, string name) => double.Parse((string)e.Attribute(name)!, CultureInfo.InvariantCulture);
    private static Color? Paint(XElement e, string name) => (string?)e.Attribute(name) is { } v and not "none" ? Color.Parse(v) : null;
    private static IBrush Solid(Color color) => new SolidColorBrush(color).ToImmutable();

    private static Point Pivot(XElement e)
    {
        var xy = ((string)e.Attribute("data-pivot")!).Split(' ');
        return new Point(double.Parse(xy[0], CultureInfo.InvariantCulture), double.Parse(xy[1], CultureInfo.InvariantCulture));
    }

    private static IEnumerable<Shape> Read(XElement group)
    {
        foreach (var e in group.Elements())
        {
            if (e.Name.LocalName == "g") { foreach (var s in Read(e)) yield return s; continue; }
            Geometry geometry;
            if (e.Name.LocalName == "ellipse")
            {
                var (rx, ry) = (Number(e, "rx"), Number(e, "ry"));
                geometry = new EllipseGeometry(new Rect(Number(e, "cx") - rx, Number(e, "cy") - ry, rx * 2, ry * 2));
            }
            else geometry = StreamGeometry.Parse((string)e.Attribute("d")!);
            var stroke = Paint(e, "stroke");
            yield return new Shape(Id(group), geometry, Paint(e, "fill"), stroke, stroke is null ? 0 : Number(e, "stroke-width"));
        }
    }

    /// <summary>기분에 따라 털색만 붉게·칙칙하게. 눈·입과 어두운 외곽선은 그대로 둔다.</summary>
    private static Color Tint(string group, Color color, PetMood mood)
    {
        var (to, amount) = mood switch
        {
            PetMood.Hot => (Color.Parse("#E4593C"), 0.42),
            PetMood.Tired => (Color.Parse("#8C8A86"), 0.45),
            _ => (color, 0),
        };
        if (amount == 0 || group is "eyes" or "mouth" || Math.Max(color.R, Math.Max(color.G, color.B)) < 0x60) return color;
        byte Mix(byte a, byte b) => (byte)Math.Round(a + (b - a) * amount);
        return Color.FromRgb(Mix(color.R, to.R), Mix(color.G, to.G), Mix(color.B, to.B));
    }
}
