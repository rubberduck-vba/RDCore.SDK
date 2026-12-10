using System.Diagnostics.CodeAnalysis;
using NSubstitute;
using RDCore.SDK.Model.Symbols;
using RDCore.SDK.Runtime;
using RDCore.SDK.Runtime.Abstract.Execution;

namespace RDCore.Tests.Runtime;

/// <summary>
/// The directives the code that runs is executed under (<see cref="ICallStack.Directives"/>): its current frame's, unless the stack runs an activation
/// without a frame; and the comparison mode of the session (<strong>MS-VBAL §5.2.1.1</strong>), read from them.
/// </summary>
[TestClass]
public sealed class CallStackDirectivesTests
{
    // a call stack of frames, the current one pushed last, which says nothing of its directives.
    private class FrameStack : ICallStack
    {
        private readonly List<ICallStackFrame> _frames = [];

        public int Depth => _frames.Count;

        public ICallStackFrame? Current => _frames.Count > 0 ? _frames[^1] : null;

        public IEnumerable<ICallStackFrame> Frames => Enumerable.Reverse(_frames);

        public bool TryPush(ICallStackFrame frame)
        {
            _frames.Add(frame);
            return true;
        }

        public bool TryPop([NotNullWhen(true)] out ICallStackFrame? frame)
        {
            frame = Current;
            if (frame is null)
            {
                return false;
            }

            _frames.RemoveAt(_frames.Count - 1);
            return true;
        }
    }

    // a call stack running, above its frames, an activation without a frame, whose directives it knows.
    private sealed class RunningStack(ModuleDirectives running) : FrameStack, ICallStack
    {
        ModuleDirectives? ICallStack.Directives => running;
    }

    private static ICallStackFrame FrameIn(OptionCompare compare)
    {
        var frame = Substitute.For<ICallStackFrame>();
        frame.Directives.Returns(new ModuleDirectives(Compare: compare));
        return frame;
    }

    private static IRuntimeSession SessionOf(ICallStack stack)
    {
        var session = Substitute.For<IRuntimeSession>();
        session.CallStack.Returns(stack);
        return session;
    }

    [TestMethod]
    public void TheDirectives_AreTheCurrentFramesByDefault()
    {
        ICallStack stack = new FrameStack();
        Assert.IsNull(stack.Directives, "nothing is executing");

        _ = stack.TryPush(FrameIn(OptionCompare.Binary));
        _ = stack.TryPush(FrameIn(OptionCompare.Text));
        Assert.AreEqual(OptionCompare.Text, stack.Directives?.Compare);
    }

    // the activation the stack runs without a frame is the innermost: its module's comparison mode is the session's, whatever the current frame's is.
    [TestMethod]
    [DataRow(OptionCompare.Binary, OptionCompare.Text)]
    [DataRow(OptionCompare.Text, OptionCompare.Binary)]
    public void TheCompareMode_IsTheModeOfTheActivationTheStackRuns(OptionCompare framed, OptionCompare running)
    {
        ICallStack stack = new RunningStack(new ModuleDirectives(Compare: running));
        _ = stack.TryPush(FrameIn(framed));

        Assert.AreEqual(running, SessionOf(stack).CurrentCompareMode());
    }

    [TestMethod]
    public void TheCompareMode_WithNothingExecuting_IsBinary()
        => Assert.AreEqual(OptionCompare.Binary, SessionOf(new FrameStack()).CurrentCompareMode());
}
