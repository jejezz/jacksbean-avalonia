namespace JackBean.Domain.Window;

/// <summary>말풍선 창의 자리(물리 픽셀). <paramref name="TailX"/> 는 창 왼쪽에서 꼬리 끝까지, <paramref name="Above"/> 가 거짓이면 대상 아래에 놓여 꼬리가 위를 향한다.</summary>
public readonly record struct BubblePlacement(double X, double Y, bool Above, double TailX)
{
    /// <summary>
    /// <paramref name="target"/> 위 가운데에 놓는다. 위에 자리가 없으면 아래로, 옆으로 넘치면 작업 영역 안으로 밀되 꼬리는 대상을 가리킨다
    /// (양 끝의 둥근 모서리 <paramref name="tailInset"/> 안쪽까지만).
    /// </summary>
    public static BubblePlacement Near(RectD target, RectD work, double width, double height, double tailInset)
    {
        var center = target.Left + target.Width / 2;
        var x = Math.Clamp(center - width / 2, work.Left, Math.Max(work.Left, work.Right - width));
        var above = target.Top - height >= work.Top;
        var y = above ? target.Top - height : target.Bottom;
        y = Math.Clamp(y, work.Top, Math.Max(work.Top, work.Bottom - height));
        return new BubblePlacement(x, y, above, Math.Clamp(center - x, tailInset, Math.Max(tailInset, width - tailInset)));
    }
}
