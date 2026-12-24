using System.Globalization;
using RDCore.SDK.Model.Errors;
using RDCore.SDK.Model.Errors.Abstract;

namespace RDCore.Tests.Model.Errors;

/// <summary>
/// The application error (<strong>MS-VBAL §6.1.3.2.1.2</strong>) and <c>vbObjectError</c>, the base of the numbers a project raises
/// (<strong>MS-VBAL §6.1.2.2</strong>).
/// </summary>
[TestClass]
public sealed class VBApplicationErrorInfoTests
{
    [TestMethod]
    public void VbObjectError_IsTheLongOfItsHexLiteral()
    {
        // &H80040000 is a Long (§3.3.2): the hexadecimal digits of its 32 bits, two's complement.
        Assert.AreEqual(Convert.ToInt32("80040000", 16), VBApplicationErrorInfo.VbObjectError);
        Assert.AreEqual(int.Parse("-2147221504", CultureInfo.InvariantCulture), VBApplicationErrorInfo.VbObjectError);
    }

    // the error is its own AsErrorInfo, which its text must not follow. On a small stack, a text that has no end runs out of it at once.
    [TestMethod]
    [DataRow(false, "Division by zero", "IsDecidedByTypes = True", DisplayName = "a run-time error")]
    [DataRow(true, "No such ship", "CustomErrorCode = 513", "HelpContext = 42", "Source = Fleet", DisplayName = "an application error")]
    public void TheTextOfARaisableError_Ends_AndSaysWhatTheErrorHas(bool isApplicationError, params string[] expected)
    {
        VBErrorInfo error = isApplicationError
            ? new VBApplicationErrorInfo(513, default, "No such ship", string.Empty) { Source = "Fleet", HelpContext = 42 }
            : new VBRuntimeErrorInfo(11, default, "Division by zero", string.Empty) { IsDecidedByTypes = true };
        string? text = null;
        var thread = new Thread(() =>
        {
            try
            {
                text = error.ToString();
            }
            catch (InsufficientExecutionStackException)
            {
                // no text: the assertion below says so.
            }
        }, maxStackSize: 256 * 1024);
        thread.Start();
        thread.Join();

        Assert.IsNotNull(text, "the text has no end");
        foreach (var part in expected)
        {
            StringAssert.Contains(text, part);
        }
    }
}
