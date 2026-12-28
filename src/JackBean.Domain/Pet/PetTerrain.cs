using JackBean.Domain.Window;

namespace JackBean.Domain.Pet;

/// <summary>화면에 보이는 다른 앱의 창 하나. 좌표는 창 위치와 같은 데스크톱 좌표(Windows 는 물리 픽셀, macOS 는 포인트).</summary>
public readonly record struct DesktopWindow(long Id, RectD Bounds);

/// <summary>
/// 펫이 설 수 있는 가로선. 창의 위쪽 가장자리(<see cref="Owner"/> = 창 ID)이거나 화면 바닥(<see cref="Owner"/> 가 음수).
/// <see cref="Origin"/> 은 주인의 왼쪽 끝 — 창이 옮겨지면 그만큼 펫을 태우고 간다.
/// </summary>
public readonly record struct Ledge(long Owner, double Left, double Right, double Y, double Origin)
{
    public bool IsFloor => Owner < 0;
    public bool Spans(double x) => x >= Left && x <= Right;
}

public static class PetTerrain
{
    /// <summary>
    /// 창 목록(**앞에 있는 것부터**)과 모니터들의 작업 영역으로 설 수 있는 선을 만든다. 앞 창에 가려진 부분은 빼고,
    /// 펫 키만큼의 자리가 위에 없는 선(최대화한 창)과 너무 짧은 선(<paramref name="petSize"/> 미만)은 버린다.
    /// </summary>
    public static IReadOnlyList<Ledge> Build(IReadOnlyList<DesktopWindow> windows, IReadOnlyList<RectD> workAreas, double petSize)
    {
        var ledges = new List<Ledge>();
        for (var s = 0; s < workAreas.Count; s++)
        {
            var work = workAreas[s];
            ledges.Add(new Ledge(-(s + 1), work.Left, work.Right, work.Bottom, work.Left));
            for (var i = 0; i < windows.Count; i++)
            {
                var (id, r) = windows[i];
                if (r.Top - petSize < work.Top || r.Top > work.Bottom - petSize / 2) continue;
                var open = new List<(double L, double R)> { (Math.Max(r.Left, work.Left), Math.Min(r.Right, work.Right)) };
                for (var j = 0; j < i; j++)
                {
                    var front = windows[j].Bounds;
                    if (front.Top <= r.Top && front.Bottom > r.Top) open = Cut(open, front.Left, front.Right);
                }
                ledges.AddRange(open.Where(o => o.R - o.L >= petSize).Select(o => new Ledge(id, o.L, o.R, r.Top, r.Left)));
            }
        }
        return ledges;
    }

    private static List<(double L, double R)> Cut(List<(double L, double R)> spans, double left, double right)
    {
        var result = new List<(double, double)>();
        foreach (var (l, r) in spans)
        {
            if (right <= l || left >= r) { result.Add((l, r)); continue; }
            if (left > l) result.Add((l, left));
            if (right < r) result.Add((right, r));
        }
        return result;
    }
}
