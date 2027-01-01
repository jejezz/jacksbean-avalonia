namespace JackBean.Services.Updates;

/// <summary>
/// 자동 확인을 앱이 켜져 있는 동안 되풀이한다. 얼마나 자주 <b>서버에 묻는지</b>는 <see cref="UpdatePolicy"/>(하루 1회)가 정하고,
/// 여기는 그때가 됐는지 자주 들여다볼 뿐이다 — 하루짜리 타이머 하나로는 절전에서 깨어난 뒤나 실패한 뒤에 너무 늦어진다.
/// </summary>
public static class UpdateSchedule
{
    public static readonly TimeSpan FirstDelay = TimeSpan.FromSeconds(5);
    public static readonly TimeSpan Interval = TimeSpan.FromHours(1);

    /// <summary><paramref name="check"/> 가 끝난 뒤부터 다음 간격을 잰다(겹쳐 돌지 않는다). 한 번 실패해도 멈추지 않는다.</summary>
    public static async Task RunAsync(Func<Task> check, TimeSpan firstDelay, TimeSpan interval, CancellationToken ct = default)
    {
        try
        {
            await Task.Delay(firstDelay, ct);
            while (true)
            {
                try { await check(); }
                catch (Exception) { /* 업데이트 확인이 앱을 방해하면 안 된다. 다음 차례에 다시. */ }
                await Task.Delay(interval, ct);
            }
        }
        catch (OperationCanceledException) { }
    }
}
