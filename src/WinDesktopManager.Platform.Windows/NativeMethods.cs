using System.Runtime.InteropServices;
using System.Text;

namespace WinDesktopManager.Platform.Windows;

internal static partial class NativeMethods
{
    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)] internal static partial bool RegisterHotKey(nint window, int id, uint modifiers, uint key);
    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)] internal static partial bool UnregisterHotKey(nint window, int id);
#pragma warning disable CA1838
    [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)] internal static extern bool SystemParametersInfoGet(uint action, uint parameter, StringBuilder value, uint flags);
#pragma warning restore CA1838
    [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)] internal static extern bool SystemParametersInfoSet(uint action, uint parameter, string value, uint flags);
}
