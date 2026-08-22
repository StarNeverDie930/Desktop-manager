using Microsoft.VisualStudio.TestTools.UnitTesting;
using WinDesktopManager.Platform.Windows;

namespace WinDesktopManager.IntegrationTests;

[TestClass]
public sealed class PlatformSmokeTests
{
    [TestMethod]
    public void HotkeyRegistrationRequiresAttachedWindow()
    {
        using var service = new HotkeyService();
        var result = service.Register(new HotkeyGesture(HotkeyModifiers.Win, (uint)'K'));
        Assert.IsFalse(result.Succeeded);
        StringAssert.Contains(result.Error, "not attached");
    }

    [TestMethod]
    public async Task WallpaperServiceCanReadCurrentValue()
    {
        var platform = new WindowsPluginPlatform();
        _ = await platform.Wallpapers.GetCurrentAsync();
    }

    [TestMethod]
    public void HotkeyServiceReceivesRegisteredShortcut()
    {
        using var service = new HotkeyService();
        var activated = false;
        service.Activated += (_, _) => activated = true;
        service.Attach(nint.Zero);
        var registration = service.Register(new HotkeyGesture(HotkeyModifiers.Control | HotkeyModifiers.Shift, (uint)'K'));
        Assert.IsTrue(registration.Succeeded, registration.Error);

        System.Windows.Forms.SendKeys.SendWait("^+k");
        var deadline = DateTime.UtcNow.AddSeconds(2);
        while (!activated && DateTime.UtcNow < deadline)
        {
            System.Windows.Forms.Application.DoEvents();
            Thread.Sleep(10);
        }

        Assert.IsTrue(activated, "The registered shortcut did not reach the message host.");
    }
}
