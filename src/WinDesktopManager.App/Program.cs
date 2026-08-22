using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.Windows.AppLifecycle;

namespace WinDesktopManager.App;

public static class Program
{
    private static App? _application;
    [STAThread]
    public static async Task Main(string[] args)
    {
        WinRT.ComWrappersSupport.InitializeComWrappers();
        AppInstance? main = null;
        if (!string.Equals(Environment.GetEnvironmentVariable("WDM_DISABLE_SINGLE_INSTANCE"), "1", StringComparison.Ordinal))
        {
            var current = AppInstance.GetCurrent();
            main = AppInstance.FindOrRegisterForKey("WinDesktopManager.Main");
            if (!main.IsCurrent)
            {
                await main.RedirectActivationToAsync(current.GetActivatedEventArgs());
                return;
            }

            main.Activated += (_, _) => App.RequestActivation();
        }
        Application.Start(callbackParameters =>
        {
            var context = new DispatcherQueueSynchronizationContext(DispatcherQueue.GetForCurrentThread());
            SynchronizationContext.SetSynchronizationContext(context);
            GC.KeepAlive(callbackParameters);
            _application = new App();
        });
    }
}
