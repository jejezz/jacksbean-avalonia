using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using JackBean.Domain.Pet;

namespace JackBean.Services.Pet;

/// <summary>부팅 뒤로 쌓인 CPU 시간(단위는 OS 마다 다르고, 비율만 쓴다).</summary>
public readonly record struct CpuTimes(ulong Busy, ulong Total)
{
    /// <summary>앞서 읽은 값과의 사이에 바빴던 비율(0~1). 시간이 흐르지 않았거나 값이 되돌아갔으면 0.</summary>
    public double Since(CpuTimes before) =>
        Total <= before.Total || Busy < before.Busy ? 0 : Math.Clamp((double)(Busy - before.Busy) / (Total - before.Total), 0, 1);

    /// <summary>Linux `/proc/stat` 의 첫 줄: `cpu user nice system idle iowait irq softirq steal …`.</summary>
    public static CpuTimes? ParseProcStat(string line)
    {
        var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 6 || parts[0] != "cpu") return null;
        ulong total = 0, idle = 0;
        for (var i = 1; i < Math.Min(parts.Length, 9); i++)
        {
            if (!ulong.TryParse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture, out var n)) return null;
            total += n;
            if (i is 4 or 5) idle += n;
        }
        return new CpuTimes(total - idle, total);
    }
}

/// <summary>CPU 사용률과 배터리를 읽는다. 못 읽는 값은 "한가함"·"배터리 없음"으로 본다.</summary>
public sealed class SystemVitals
{
    private CpuTimes? _last;
    private double _cpu;

    public PetVitals Read()
    {
        CpuTimes? now;
        (double? Level, bool Charging) battery;
        try
        {
            now = OperatingSystem.IsWindows() ? WindowsVitals.Cpu() : OperatingSystem.IsMacOS() ? MacVitals.Cpu() : LinuxVitals.Cpu();
            battery = OperatingSystem.IsWindows() ? WindowsVitals.Battery() : OperatingSystem.IsMacOS() ? MacVitals.Battery() : LinuxVitals.Battery();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or DllNotFoundException or EntryPointNotFoundException)
        {
            return new PetVitals(0, null, false);
        }
        if (now is { } n)
        {
            // 순간의 튐에 반응하지 않게 앞 값과 섞는다.
            if (_last is { } before) _cpu = _cpu * 0.5 + n.Since(before) * 0.5;
            _last = n;
        }
        return new PetVitals(_cpu, battery.Level, battery.Charging);
    }
}

[SupportedOSPlatform("macos")]
internal static class MacVitals
{
    private const int HOST_CPU_LOAD_INFO = 3;
    private static readonly uint Host = MacNative.mach_host_self();   // 부를 때마다 참조가 쌓이므로 한 번만
    private static readonly nint Current = MacNative.Key("Current Capacity"), Max = MacNative.Key("Max Capacity"), IsCharging = MacNative.Key("Is Charging");

    public static unsafe CpuTimes? Cpu()
    {
        var ticks = stackalloc uint[4];   // user, system, idle, nice
        uint count = 4;
        if (MacNative.host_statistics(Host, HOST_CPU_LOAD_INFO, ticks, ref count) != 0) return null;
        var busy = (ulong)ticks[0] + ticks[1] + ticks[3];
        return new CpuTimes(busy, busy + ticks[2]);
    }

    public static (double?, bool) Battery()
    {
        var blob = MacNative.IOPSCopyPowerSourcesInfo();
        if (blob == 0) return (null, false);
        var list = MacNative.IOPSCopyPowerSourcesList(blob);
        try
        {
            if (list == 0 || MacNative.CFArrayGetCount(list) == 0) return (null, false);
            var info = MacNative.IOPSGetPowerSourceDescription(blob, MacNative.CFArrayGetValueAtIndex(list, 0));
            if (info == 0 || MacNative.Double(info, Current) is not { } now || MacNative.Double(info, Max) is not { } max || max <= 0) return (null, false);
            return (now / max, MacNative.Bool(info, IsCharging));
        }
        finally
        {
            if (list != 0) MacNative.CFRelease(list);
            MacNative.CFRelease(blob);
        }
    }
}

[SupportedOSPlatform("windows")]
internal static partial class WindowsVitals
{
    [StructLayout(LayoutKind.Sequential)]
    private struct SYSTEM_POWER_STATUS { public byte ACLineStatus, BatteryFlag, BatteryLifePercent, SystemStatusFlag; public int BatteryLifeTime, BatteryFullLifeTime; }

    [LibraryImport("kernel32.dll")] private static partial int GetSystemTimes(out ulong idle, out ulong kernel, out ulong user);
    [LibraryImport("kernel32.dll")] private static partial int GetSystemPowerStatus(out SYSTEM_POWER_STATUS status);

    public static CpuTimes? Cpu() =>
        GetSystemTimes(out var idle, out var kernel, out var user) == 0 ? null : new CpuTimes(kernel + user - idle, kernel + user);   // kernel 에 idle 이 들어 있다

    public static (double?, bool) Battery()
    {
        if (GetSystemPowerStatus(out var s) == 0 || s.BatteryFlag == 255 || (s.BatteryFlag & 128) != 0 || s.BatteryLifePercent > 100) return (null, false);
        return (s.BatteryLifePercent / 100.0, (s.BatteryFlag & 8) != 0);
    }
}

internal static class LinuxVitals
{
    public static CpuTimes? Cpu()
    {
        using var reader = new StreamReader("/proc/stat");
        return reader.ReadLine() is { } line ? CpuTimes.ParseProcStat(line) : null;
    }

    public static (double?, bool) Battery()
    {
        const string root = "/sys/class/power_supply";
        if (!Directory.Exists(root)) return (null, false);
        foreach (var dir in Directory.EnumerateDirectories(root, "BAT*"))
        {
            var capacity = Path.Combine(dir, "capacity");
            if (!File.Exists(capacity) || !double.TryParse(File.ReadAllText(capacity), CultureInfo.InvariantCulture, out var percent)) continue;
            var status = Path.Combine(dir, "status");
            return (Math.Clamp(percent / 100, 0, 1), File.Exists(status) && File.ReadAllText(status).Trim() == "Charging");
        }
        return (null, false);
    }
}
