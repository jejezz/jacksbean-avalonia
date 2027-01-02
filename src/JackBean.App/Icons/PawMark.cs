using System.Globalization;
using Avalonia.Controls;
using Avalonia.Media;
using Path = Avalonia.Controls.Shapes.Path;

namespace JackBean.App.Icons;

/// <summary>메모의 나이 색 발자국. 작은 크기에서 색이 또렷해야 해서 Duotone 이 아니라 꽉 찬 그림이다(이 앱 한정 예외).</summary>
internal sealed class PawMark : Path
{
    internal static readonly Geometry Shape = Geometry.Parse(
        "F1 " + Toe(5.5, 14, 3, 4, -20) + Toe(12, 7.5, 3.2, 4.4, -6) + Toe(20, 7.5, 3.2, 4.4, 6) + Toe(26.5, 14, 3, 4, 20)
        + "M16 14.5c-4.6 0-8.5 5-8.5 9 0 3 2.2 4.6 4.6 4.6 1.6 0 2.5-.8 3.9-.8s2.3.8 3.9.8c2.4 0 4.6-1.6 4.6-4.6 0-4-3.9-9-8.5-9z");

    protected override Type StyleKeyOverride => typeof(Path);

    /// <param name="age"><see cref="Domain.Notes.NoteBoard.AgeOf"/></param>
    public PawMark(int age, double size = 26)
    {
        Data = Shape;
        Stretch = Stretch.Uniform;
        Width = Height = size;
        UiScale.Enable(this);
        Bind(FillProperty, this.GetResourceObservable($"AppPaw{age}"));
    }

    private static string Toe(double x, double y, double rx, double ry, double turn)
    {
        var (dx, dy) = (rx * Math.Cos(turn * Math.PI / 180), rx * Math.Sin(turn * Math.PI / 180));
        return string.Create(CultureInfo.InvariantCulture, $"M{x - dx:0.###} {y - dy:0.###}A{rx} {ry} {turn} 1 1 {x + dx:0.###} {y + dy:0.###}A{rx} {ry} {turn} 1 1 {x - dx:0.###} {y - dy:0.###}Z");
    }
}
