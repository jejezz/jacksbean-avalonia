using JackBean.Services.Pet;

namespace JackBean.Services.Tests;

public class PetSourcesTests
{
    [Fact]
    public void CPU_비율은_두_번_읽은_사이로_센다()
    {
        Assert.Equal(0.25, new CpuTimes(150, 1200).Since(new CpuTimes(100, 1000)));
        Assert.Equal(0, new CpuTimes(100, 1000).Since(new CpuTimes(100, 1000)));
        Assert.Equal(0, new CpuTimes(5, 10).Since(new CpuTimes(100, 1000)));   // 카운터가 되돌아갔다
    }

    [Fact]
    public void proc_stat_첫_줄을_읽는다()
    {
        Assert.Equal(new CpuTimes(60, 1000), CpuTimes.ParseProcStat("cpu  30 10 20 900 40 0 0 0 7 0"));
        Assert.Null(CpuTimes.ParseProcStat("cpu0 1 2 3 4 5"));
        Assert.Null(CpuTimes.ParseProcStat(""));
    }

    [Fact]
    public void 이_PC_의_값을_범위_안으로_읽는다()
    {
        var vitals = new SystemVitals();
        vitals.Read();
        Thread.Sleep(200);
        var v = vitals.Read();
        Assert.InRange(v.Cpu, 0, 1);
        if (v.Battery is { } b) Assert.InRange(b, 0, 1);
        Assert.All(DesktopWindowSources.Create().Read(), w => Assert.True(w.Bounds.Width >= 0 && w.Bounds.Height >= 0));
    }
}
