using System.Runtime.InteropServices;

namespace WinDesktopManager.Platform.Windows;

public static partial class FlyoutWindowStyle
{
    private const int ExtendedStyleIndex = -20;
    private const int StyleIndex = -16;
    private const nint AppWindowStyle = 0x00040000;
    private const nint ToolWindowStyle = 0x00000080;
    private const uint CornerPreferenceAttribute = 33;
    private const uint BorderColorAttribute = 34;
    private const uint ColorNone = 0xFFFFFFFE;
    private const int RoundCornerPreference = 2;
    private const nint CaptionStyle = 0x00C00000;
    private const nint ThickFrameStyle = 0x00040000;
    private const nint BorderStyle = 0x00800000;
    private const uint NoSize = 0x0001;
    private const uint NoMove = 0x0002;
    private const uint NoZOrder = 0x0004;
    private const uint NoActivate = 0x0010;
    private const uint FrameChanged = 0x0020;

    public static void Apply(nint windowHandle)
    {
        var style = GetWindowLong(windowHandle, ExtendedStyleIndex);
        style = (style & ~AppWindowStyle) | ToolWindowStyle;
        SetWindowLong(windowHandle, ExtendedStyleIndex, style);
        var cornerPreference = RoundCornerPreference;
        DwmSetWindowAttribute(windowHandle, CornerPreferenceAttribute, ref cornerPreference, sizeof(int));
    }

    public static void ApplyVisualChrome(nint windowHandle)
    {
        var style = GetWindowLong(windowHandle, StyleIndex);
        style &= ~(CaptionStyle | ThickFrameStyle | BorderStyle);
        SetWindowLong(windowHandle, StyleIndex, style);
        SetWindowPos(windowHandle, 0, 0, 0, 0, 0, NoSize | NoMove | NoZOrder | NoActivate | FrameChanged);
        var cornerPreference = RoundCornerPreference;
        DwmSetWindowAttribute(windowHandle, CornerPreferenceAttribute, ref cornerPreference, sizeof(int));
        var borderColor = ColorNone;
        DwmSetWindowAttributeColor(windowHandle, BorderColorAttribute, ref borderColor, sizeof(uint));
    }

    [LibraryImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static partial nint GetWindowLong(nint windowHandle, int index);

    [LibraryImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    private static partial nint SetWindowLong(nint windowHandle, int index, nint value);

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmSetWindowAttribute(nint windowHandle, uint attribute, ref int value, int size);

    [LibraryImport("dwmapi.dll", EntryPoint = "DwmSetWindowAttribute")]
    private static partial int DwmSetWindowAttributeColor(nint windowHandle, uint attribute, ref uint value, int size);

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetWindowPos(nint windowHandle, nint insertAfter, int x, int y, int width, int height, uint flags);
}
