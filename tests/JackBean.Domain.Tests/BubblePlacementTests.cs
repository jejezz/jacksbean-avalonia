using JackBean.Domain.Window;

namespace JackBean.Domain.Tests;

public class BubblePlacementTests
{
    private static readonly RectD Work = new(0, 0, 1000, 800);

    [Fact]
    public void SitsCenteredAboveTheTarget() =>
        Assert.Equal(new BubblePlacement(400, 350, true, 150), BubblePlacement.Near(new RectD(500, 400, 100, 100), Work, 300, 50, 30));

    [Fact]
    public void GoesBelowWhenThereIsNoRoomAbove() =>
        Assert.Equal(new BubblePlacement(400, 120, false, 150), BubblePlacement.Near(new RectD(500, 20, 100, 100), Work, 300, 50, 30));

    [Theory]
    [InlineData(0, 0, 50)]        // 왼쪽 끝: 꼬리는 대상의 가운데
    [InlineData(-40, 0, 30)]      // 모서리보다 바깥이면 모서리 안쪽까지만
    [InlineData(900, 700, 250)]
    public void StaysOnScreenAndKeepsPointingAtTheTarget(double left, double x, double tail)
    {
        var p = BubblePlacement.Near(new RectD(left, 400, 100, 100), Work, 300, 50, 30);
        Assert.Equal((x, tail), (p.X, p.TailX));
    }

    [Fact]
    public void UsesTheMonitorTheTargetIsOn() =>
        Assert.Equal(-1000, BubblePlacement.Near(new RectD(-1000, 400, 100, 100), new RectD(-1000, 0, 1000, 800), 300, 50, 30).X);
}
