using CDSE.Core.Saves;

namespace CDSE.Tests;

[TestClass]
public sealed class FieldTimeTests
{
    [TestMethod]
    [TestCategory("Unit")]
    public void FieldClockReadsAsTheGameShowsIt()
    {
        // A 2.04.08 save's clock, day 148 at 11:56:35. A save (13714949388) and the same save moved forward (13752906888) showed
        // 10:17 and 20:50 in the game, a few minutes after loading.
        var sample = new FieldClock(11226395028);
        Assert.AreEqual((148UL, new TimeSpan(11, 56, 35)), (sample.Days, sample.TimeOfDay));
        Assert.AreEqual((new TimeSpan(10, 12, 29), new TimeSpan(20, 45, 6)), (new FieldClock(13714949388).TimeOfDay, new FieldClock(13752906888).TimeOfDay));
        for (ulong s = 0; s < 86400; s += 1799) Assert.AreEqual(s, FieldClock.FromSeconds(181 * 86400 + s).SecondOfDay, "Shown seconds and raw values convert both ways.");
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void ATimeOfDayKeepsItsSecondsAndStaysInsideTheDay()
    {
        var clock = new FieldClock(11226395028);
        Assert.AreEqual(new TimeSpan(23, 59, 35), clock.At(clock.Days, 23, 59).TimeOfDay);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => clock.At(0, 24, 0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => clock.At(0, 0, 60));
    }
}
