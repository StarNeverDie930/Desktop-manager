using Microsoft.VisualStudio.TestTools.UnitTesting;
using WinDesktopManager.Kernel;
using WinDesktopManager.Plugin.Abstractions;

namespace WinDesktopManager.UnitTests;

[TestClass]
public sealed class GridLayoutEngineTests
{
    [TestMethod]
    public void NormalizeClampsWidthAndMovesOverlappingCards()
    {
        var first = new CardInstance(Guid.NewGuid(), "plugin", "first", 0, 0, new CardSize(4, 1));
        var second = new CardInstance(Guid.NewGuid(), "plugin", "second", 0, 0, CardSize.Small);

        var result = GridLayoutEngine.Normalize([first, second], 2);

        Assert.AreEqual(new CardSize(2, 1), result[0].Size);
        Assert.AreEqual(0, result[0].Row);
        Assert.AreEqual(1, result[1].Row);
    }

    [TestMethod]
    public void NormalizePreservesDormantFlag()
    {
        var card = new CardInstance(Guid.NewGuid(), "plugin", "card", 1, 2, CardSize.Small, true);
        var result = GridLayoutEngine.Normalize([card], 2);
        Assert.IsTrue(result[0].IsDormant);
    }
}
