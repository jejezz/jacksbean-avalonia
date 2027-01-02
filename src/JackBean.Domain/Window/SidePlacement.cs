namespace JackBean.Domain.Window;

/// <summary>대상(펫·독) 옆에 붙는 창의 자리(물리 픽셀).</summary>
public static class SidePlacement
{
    /// <summary>
    /// 화면 가운데 쪽 옆에, 아래 끝을 맞춰 놓는다. 그쪽에 자리가 없으면 반대쪽, 둘 다 없으면 작업 영역 안으로 민다.
    /// </summary>
    public static (double X, double Y) Beside(RectD target, RectD work, double width, double height)
    {
        var (left, right) = (target.Left - width, target.Right);
        var (fitsLeft, fitsRight) = (left >= work.Left, right + width <= work.Right);
        var preferLeft = target.Left + target.Width / 2 >= work.Left + work.Width / 2;
        var x = (preferLeft ? fitsLeft : !fitsRight && fitsLeft) ? left : fitsRight ? right : left;
        return (Math.Clamp(x, work.Left, Math.Max(work.Left, work.Right - width)),
            Math.Clamp(target.Bottom - height, work.Top, Math.Max(work.Top, work.Bottom - height)));
    }
}
