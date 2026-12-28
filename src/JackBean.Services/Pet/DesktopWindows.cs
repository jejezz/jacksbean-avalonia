using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using JackBean.Domain.Pet;
using JackBean.Domain.Window;

namespace JackBean.Services.Pet;

/// <summary>화면에 보이는 창의 자리를 **앞에 있는 것부터** 읽는다. 제목이나 내용은 읽지 않는다. 아무 스레드에서나 불러도 된다.</summary>
public interface IDesktopWindows
{
    IReadOnlyList<DesktopWindow> Read();
}

public static class DesktopWindowSources
{
    public static IDesktopWindows Create() =>
        OperatingSystem.IsWindows() ? new WindowsDesktopWindows()
        : OperatingSystem.IsMacOS() ? new MacDesktopWindows()
        : new NoDesktopWindows();
}

/// <summary>Linux: Wayland 는 다른 창의 자리를 알려 주지 않는다. 펫은 화면 바닥에서만 논다.</summary>
internal sealed class NoDesktopWindows : IDesktopWindows
{
    public IReadOnlyList<DesktopWindow> Read() => [];
}

[SupportedOSPlatform("macos")]
internal sealed class MacDesktopWindows : IDesktopWindows
{
    private const uint OnScreenOnly = 1, ExcludeDesktop = 16;
    private readonly nint _bounds = MacNative.Key("kCGWindowBounds"), _layer = MacNative.Key("kCGWindowLayer"),
        _alpha = MacNative.Key("kCGWindowAlpha"), _number = MacNative.Key("kCGWindowNumber");

    public IReadOnlyList<DesktopWindow> Read()
    {
        var list = MacNative.CGWindowListCopyWindowInfo(OnScreenOnly | ExcludeDesktop, 0);
        if (list == 0) return [];
        try
        {
            var result = new List<DesktopWindow>();
            var count = MacNative.CFArrayGetCount(list);
            for (nint i = 0; i < count; i++)
            {
                var info = MacNative.CFArrayGetValueAtIndex(list, i);
                // 0 층이 보통 창이다. 메뉴 막대·Dock·늘 위에 뜨는 창(펫 자신 포함)은 다른 층이다.
                if (MacNative.Long(info, _layer) != 0 || MacNative.Double(info, _alpha) is not > 0.05) continue;
                if (MacNative.Long(info, _number) is not { } id) continue;
                var bounds = MacNative.CFDictionaryGetValue(info, _bounds);
                if (bounds == 0 || MacNative.CGRectMakeWithDictionaryRepresentation(bounds, out var r) == 0) continue;
                result.Add(new DesktopWindow(id, new RectD(r.X, r.Y, r.Width, r.Height)));
            }
            return result;
        }
        finally { MacNative.CFRelease(list); }
    }
}

[SupportedOSPlatform("windows")]
internal sealed partial class WindowsDesktopWindows : IDesktopWindows
{
    private const int GWL_EXSTYLE = -20;
    private const nint WS_EX_TOOLWINDOW = 0x80, WS_EX_TRANSPARENT = 0x20, WS_EX_TOPMOST = 0x8;
    private const uint DWMWA_EXTENDED_FRAME_BOUNDS = 9, DWMWA_CLOAKED = 14;

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    [LibraryImport("user32.dll")]
    private static unsafe partial int EnumWindows(delegate* unmanaged<nint, nint, int> callback, nint param);
    [LibraryImport("user32.dll")] private static partial int IsWindowVisible(nint hWnd);
    [LibraryImport("user32.dll")] private static partial int IsIconic(nint hWnd);
    [LibraryImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static partial nint GetWindowLongPtr(nint hWnd, int index);
    [LibraryImport("user32.dll")] private static partial nint GetShellWindow();
    [LibraryImport("dwmapi.dll")] private static partial int DwmGetWindowAttribute(nint hWnd, uint attribute, out RECT value, int size);
    [LibraryImport("dwmapi.dll", EntryPoint = "DwmGetWindowAttribute")] private static partial int DwmGetInt(nint hWnd, uint attribute, out int value, int size);

    public unsafe IReadOnlyList<DesktopWindow> Read()
    {
        var handles = new List<nint>();
        var pin = GCHandle.Alloc(handles);
        try { EnumWindows(&Collect, GCHandle.ToIntPtr(pin)); }   // 위에 있는 창부터 준다
        finally { pin.Free(); }

        var shell = GetShellWindow();
        var result = new List<DesktopWindow>();
        foreach (var h in handles)
        {
            if (h == shell || IsWindowVisible(h) == 0 || IsIconic(h) != 0) continue;
            // 도구 창·클릭이 통과하는 덮개·늘 위에 뜨는 창(작업 표시줄, 펫 자신)은 앉을 곳이 아니다.
            if ((GetWindowLongPtr(h, GWL_EXSTYLE) & (WS_EX_TOOLWINDOW | WS_EX_TRANSPARENT | WS_EX_TOPMOST)) != 0) continue;
            if (DwmGetInt(h, DWMWA_CLOAKED, out var cloaked, sizeof(int)) == 0 && cloaked != 0) continue;   // 다른 가상 데스크톱·멈춘 스토어 앱
            // 그림자 여백을 뺀 눈에 보이는 테두리(물리 픽셀)
            if (DwmGetWindowAttribute(h, DWMWA_EXTENDED_FRAME_BOUNDS, out var r, sizeof(RECT)) != 0) continue;
            if (r.Right > r.Left && r.Bottom > r.Top) result.Add(new DesktopWindow(h, new RectD(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top)));
        }
        return result;
    }

    [UnmanagedCallersOnly]
    private static int Collect(nint hWnd, nint param)
    {
        ((List<nint>)GCHandle.FromIntPtr(param).Target!).Add(hWnd);
        return 1;
    }
}
