using Microsoft.VisualStudio.TestTools.UnitTesting;
using OpenQA.Selenium;
using OpenQA.Selenium.Appium;
using OpenQA.Selenium.Appium.Windows;

namespace WinDesktopManager.UiTests;

[TestClass]
[DoNotParallelize]
public sealed class DashboardSmokeTests : IDisposable
{
    private WindowsDriver? _driver;

    [TestInitialize]
    public void Start()
    {
        var appId = Environment.GetEnvironmentVariable("WDM_APP_ID");
        var topLevelWindow = Environment.GetEnvironmentVariable("WDM_TOP_LEVEL_WINDOW");
        if (string.IsNullOrWhiteSpace(appId) && string.IsNullOrWhiteSpace(topLevelWindow))
            Assert.Inconclusive("Set WDM_APP_ID or WDM_TOP_LEVEL_WINDOW and start Appium to run interactive UI tests.");
        var options = new AppiumOptions
        {
            PlatformName = "Windows",
            AutomationName = "Windows"
        };
        if (!string.IsNullOrWhiteSpace(topLevelWindow))
            options.AddAdditionalAppiumOption("appTopLevelWindow", topLevelWindow);
        else
            options.App = appId;
        options.AddAdditionalAppiumOption("noReset", true);
        _driver = new WindowsDriver(new Uri("http://127.0.0.1:4723"), options, TimeSpan.FromSeconds(60));
    }

    [TestCleanup]
    public void Stop() => _driver?.Quit();

    [TestMethod]
    public void DashboardExposesStableAutomationSurface()
    {
        Assert.IsNotNull(_driver);
        if (string.Equals(Environment.GetEnvironmentVariable("WDM_CLICK_EDIT"), "1", StringComparison.Ordinal))
        {
            try { _driver.FindElement(MobileBy.AccessibilityId("EditModeButton")).Click(); }
            catch (NoSuchElementException) { _driver.FindElement(By.Name("编辑")).Click(); }
        }
        var screenshot = _driver.GetScreenshot();
        var screenshotPath = Environment.GetEnvironmentVariable("WDM_SCREENSHOT_PATH");
        if (!string.IsNullOrWhiteSpace(screenshotPath))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(screenshotPath)!);
            screenshot.SaveAsFile(screenshotPath);
        }

        Assert.IsGreaterThan(100, screenshot.AsByteArray.Length);
    }

    public void Dispose()
    {
        _driver?.Dispose();
        GC.SuppressFinalize(this);
    }
}
