using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using WinDesktopManager.Plugin.Abstractions;

namespace WinDesktopManager.Platform.Windows;

public sealed class WindowsPluginPlatform : IPluginPlatform
{
    public IShortcutPlatform Shortcuts { get; } = new ShortcutPlatform();
    public IWallpaperPlatform Wallpapers { get; } = new WallpaperPlatform();

    private sealed class ShortcutPlatform : IShortcutPlatform
    {
        public ValueTask LaunchAsync(string target, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
            return ValueTask.CompletedTask;
        }
    }

    private sealed class WallpaperPlatform : IWallpaperPlatform
    {
        public ValueTask<string?> GetCurrentAsync(CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var value = new StringBuilder(32768);
            var succeeded = NativeMethods.SystemParametersInfoGet(0x0073, (uint)value.Capacity, value, 0);
            return ValueTask.FromResult<string?>(succeeded ? value.ToString() : null);
        }
        public ValueTask SetAsync(string path, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!File.Exists(path)) throw new FileNotFoundException("Wallpaper does not exist.", path);
            if (!NativeMethods.SystemParametersInfoSet(0x0014, 0, path, 0x0001 | 0x0002))
                throw new InvalidOperationException($"Could not set wallpaper (Win32 error {Marshal.GetLastWin32Error()}).");
            return ValueTask.CompletedTask;
        }
    }
}

