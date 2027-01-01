using JackBean.Services.Updates;

namespace JackBean.Services.Tests;

public sealed class UpdateScheduleTests
{
    [Fact]
    public async Task KeepsCheckingEvenAfterAFailure()
    {
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var calls = 0;
        await UpdateSchedule.RunAsync(() =>
        {
            if (++calls == 3) stop.Cancel();
            return calls == 1 ? throw new InvalidOperationException() : Task.CompletedTask;
        }, TimeSpan.Zero, TimeSpan.FromMilliseconds(1), stop.Token);
        Assert.Equal(3, calls);
    }

    /// <summary>하루 1회 제한(<see cref="UpdatePolicy"/>)이 지나면 늦지 않게 알아차릴 만큼 자주 본다.</summary>
    [Fact]
    public void LooksMoreOftenThanOnceADay() => Assert.True(UpdateSchedule.Interval < TimeSpan.FromHours(24));
}
