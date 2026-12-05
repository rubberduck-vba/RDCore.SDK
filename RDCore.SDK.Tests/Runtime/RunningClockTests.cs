using RDCore.SDK.Runtime.Abstract.Execution;

namespace RDCore.Tests.Runtime;

/// <summary>
/// A run's running time leaves out the time it waited on the person, measured by a clock the test moves by hand.
/// </summary>
[TestClass]
public sealed class RunningClockTests
{
    private readonly ManualTime _time = new();

    [TestMethod]
    public void TheTimeAWaitIsOpen_IsWaitingTime_NotRunningTime()
    {
        var clock = new RunningClock(_time);
        _time.Advance(10);
        clock.Start();

        _time.Advance(3);
        using (clock.WaitingOnUser())
        {
            _time.Advance(5);
            Assert.AreEqual((Seconds(3), Seconds(5)), (clock.Running, clock.WaitedOnUser));
        }

        _time.Advance(2);

        Assert.AreEqual((Seconds(5), Seconds(5)), (clock.Running, clock.WaitedOnUser));
    }

    // a MsgBox shown by the handler of a modal form's event: the clock runs again once the last wait is closed, and a wait closed twice is closed once.
    [TestMethod]
    public void OverlappingWaits_HoldTheClockUntilTheLastIsClosed()
    {
        var clock = new RunningClock(_time);
        clock.Start();

        var form = clock.WaitingOnUser();
        _time.Advance(1);
        var dialog = clock.WaitingOnUser();
        _time.Advance(1);
        form.Dispose();
        form.Dispose();
        _time.Advance(1);
        var held = clock.Running;
        dialog.Dispose();
        _time.Advance(2);

        Assert.AreEqual(TimeSpan.Zero, held);
        Assert.AreEqual((Seconds(2), Seconds(3)), (clock.Running, clock.WaitedOnUser));
    }

    // a run started while a wait is open (a statement run at a stop) measures both times from its start.
    [TestMethod]
    public void ARunStartedDuringAWait_CountsTheWaitFromItsStart()
    {
        var clock = new RunningClock(_time);
        clock.Start();
        _time.Advance(4);
        var stop = clock.WaitingOnUser();
        _time.Advance(6);

        clock.Start();
        _time.Advance(1);
        stop.Dispose();
        _time.Advance(2);

        Assert.AreEqual((Seconds(2), Seconds(1)), (clock.Running, clock.WaitedOnUser));
    }

    private static TimeSpan Seconds(int seconds) => TimeSpan.FromSeconds(seconds);

    private sealed class ManualTime : TimeProvider
    {
        private long _now;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => _now;

        public void Advance(int seconds) => _now += TimeSpan.FromSeconds(seconds).Ticks;
    }
}
