namespace WinDesktopManager.App;

internal static class RuntimeTrace
{
    private static readonly object Gate = new();
    private static string LogPath => Path.Combine(
        Windows.Storage.ApplicationData.Current.LocalFolder.Path,
        "WinDesktopManager-runtime.log");

    public static void Write(string message)
    {
        try
        {
            lock (Gate)
            {
                File.AppendAllText(LogPath,
                    $"{DateTimeOffset.Now:O} [T{Environment.CurrentManagedThreadId}] {message}{Environment.NewLine}");
            }
        }
        catch
        {
            // Runtime diagnostics must not affect the application.
        }
    }
}
