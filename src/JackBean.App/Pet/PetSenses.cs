using System.Diagnostics;
using JackBean.Domain.Pet;
using JackBean.Services.Pet;

namespace JackBean.App.Pet;

/// <summary>
/// 펫들이 함께 쓰는 눈과 귀: 창의 자리와 CPU·배터리. 여럿이 나와 있어도 OS 에는 한 번만 묻는다. UI 스레드에서만 부른다.
/// </summary>
internal sealed class PetSenses
{
    private static readonly TimeSpan WindowsEvery = TimeSpan.FromMilliseconds(250), VitalsEvery = TimeSpan.FromSeconds(2);

    private readonly IDesktopWindows _source = DesktopWindowSources.Create();
    private readonly SystemVitals _reader = new();
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private TimeSpan? _windowsAt, _vitalsAt;
    private bool _reading;

    /// <summary>읽을 때마다 오른다 — 펫은 이것이 바뀌었을 때만 다시 본다.</summary>
    public int Version { get; private set; }
    public IReadOnlyList<DesktopWindow> Windows { get; private set; } = [];
    public PetVitals? Vitals { get; private set; }

    /// <summary>때가 되었으면 UI 스레드 밖에서 새로 읽는다. 앞의 읽기가 끝나기 전에는 또 읽지 않는다.</summary>
    public async void Refresh()
    {
        var now = _clock.Elapsed;
        if (_reading || now - _windowsAt < WindowsEvery) return;
        _reading = true;
        _windowsAt = now;
        var readVitals = !(now - _vitalsAt < VitalsEvery);
        if (readVitals) _vitalsAt = now;
        try
        {
            var (windows, vitals) = await Task.Run(() => (_source.Read(), readVitals ? _reader.Read() : (PetVitals?)null));
            Windows = windows;
            Vitals = vitals ?? Vitals;
            Version++;
        }
        finally { _reading = false; }
    }
}
