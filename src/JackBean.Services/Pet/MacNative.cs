using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace JackBean.Services.Pet;

/// <summary>펫이 쓰는 macOS C API. 창 이름은 읽지 않으므로 화면 기록 권한이 필요 없다(위치·크기·층은 권한 없이 준다).</summary>
[SupportedOSPlatform("macos")]
internal static partial class MacNative
{
    private const string CF = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
    private const string CG = "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics";
    private const string IOKit = "/System/Library/Frameworks/IOKit.framework/IOKit";
    private const string LibSystem = "/usr/lib/libSystem.dylib";
    private const uint Utf8 = 0x08000100;
    private const nint NumberSInt64 = 4, NumberDouble = 13;

    [StructLayout(LayoutKind.Sequential)]
    public struct CGRect { public double X, Y, Width, Height; }

    [LibraryImport(CF)] public static partial void CFRelease(nint obj);
    [LibraryImport(CF)] public static partial nint CFArrayGetCount(nint array);
    [LibraryImport(CF)] public static partial nint CFArrayGetValueAtIndex(nint array, nint index);
    [LibraryImport(CF)] public static partial nint CFDictionaryGetValue(nint dictionary, nint key);
    [LibraryImport(CF)] private static partial byte CFBooleanGetValue(nint value);
    [LibraryImport(CF)] private static partial byte CFNumberGetValue(nint number, nint type, out long value);
    [LibraryImport(CF, EntryPoint = "CFNumberGetValue")] private static partial byte CFNumberGetDouble(nint number, nint type, out double value);
    [LibraryImport(CF, StringMarshalling = StringMarshalling.Utf8)] private static partial nint CFStringCreateWithCString(nint allocator, string text, uint encoding);
    [LibraryImport(CG)] public static partial nint CGWindowListCopyWindowInfo(uint option, uint relativeTo);
    [LibraryImport(CG)] public static partial byte CGRectMakeWithDictionaryRepresentation(nint dictionary, out CGRect rect);
    [LibraryImport(IOKit)] public static partial nint IOPSCopyPowerSourcesInfo();
    [LibraryImport(IOKit)] public static partial nint IOPSCopyPowerSourcesList(nint blob);
    [LibraryImport(IOKit)] public static partial nint IOPSGetPowerSourceDescription(nint blob, nint source);
    [LibraryImport(LibSystem)] public static partial uint mach_host_self();
    [LibraryImport(LibSystem)] public static unsafe partial int host_statistics(uint host, int flavor, uint* info, ref uint count);

    /// <summary>사전 키로 쓸 문자열. 정해진 몇 개만 만들어 앱이 끝날 때까지 쓴다(놓아주지 않는다).</summary>
    public static nint Key(string text) => CFStringCreateWithCString(0, text, Utf8);

    public static long? Long(nint dictionary, nint key) =>
        CFDictionaryGetValue(dictionary, key) is var v and not 0 && CFNumberGetValue(v, NumberSInt64, out var n) != 0 ? n : null;

    public static double? Double(nint dictionary, nint key) =>
        CFDictionaryGetValue(dictionary, key) is var v and not 0 && CFNumberGetDouble(v, NumberDouble, out var n) != 0 ? n : null;

    public static bool Bool(nint dictionary, nint key) => CFDictionaryGetValue(dictionary, key) is var v and not 0 && CFBooleanGetValue(v) != 0;
}
