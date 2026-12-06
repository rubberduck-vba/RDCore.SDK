using RDCore.SDK.Runtime.Abstract.Execution;

namespace RDCore.Tests.Runtime;

/// <summary>
/// A run's running time leaves out the time it waited on the person, measured by a clock the test moves by hand.
/// </summary>
[TestClass]
public sealed class RunningClockTests
{
    private readonly ManualClock _time = new();

    [TestMethod]
    public void TheTimeAWaitIsOpen_IsWaitingTime_NotRunningTime()
    {
        _time.Advance(Seconds(10));
        var clock = new RunningClock(_time);

        _time.Advance(Seconds(3));
        using (clock.WaitingOnUser())
        {
            _time.Advance(Seconds(5));
            Assert.AreEqual((Seconds(3), Seconds(5)), (clock.Running, clock.WaitedOnUser));
        }

        _time.Advance(Seconds(2));

        Assert.AreEqual((Seconds(5), Seconds(5)), (clock.Running, clock.WaitedOnUser));
    }

    // a MsgBox shown by the handler of a modal form's event: the clock runs again once the last wait is closed, and a wait closed twice is closed once.
    [TestMethod]
    public void OverlappingWaits_HoldTheClockUntilTheLastIsClosed()
    {
        var clock = new RunningClock(_time);

        var form = clock.WaitingOnUser();
        _time.Advance(Seconds(1));
        var dialog = clock.WaitingOnUser();
        _time.Advance(Seconds(1));
        form.Dispose();
        form.Dispose();
        _time.Advance(Seconds(1));
        var held = clock.Running;
        dialog.Dispose();
        _time.Advance(Seconds(2));

        Assert.AreEqual(TimeSpan.Zero, held);
        Assert.AreEqual((Seconds(2), Seconds(3)), (clock.Running, clock.WaitedOnUser));
    }

    // an expression evaluated at a stop runs on its own clock: it meets a time limit while the stop's wait is open, and the program's times are kept.
    [TestMethod]
    public void CodeRunAtAStop_CountsItsOwnRunningTime_AndKeepsTheProgramsTimes()
    {
        var program = new RunningClock(_time);
        _time.Advance(Seconds(4));
        var stop = program.WaitingOnUser();
        _time.Advance(Seconds(6));

        var evaluation = new RunningClock(_time);
        _time.Advance(Seconds(31));
        var evaluated = (evaluation.Running, evaluation.WaitedOnUser);
        stop.Dispose();
        _time.Advance(Seconds(2));

        Assert.AreEqual((Seconds(31), TimeSpan.Zero), evaluated);
        Assert.AreEqual((Seconds(6), Seconds(37)), (program.Running, program.WaitedOnUser));
    }

    private static TimeSpan Seconds(int seconds) => TimeSpan.FromSeconds(seconds);
}
