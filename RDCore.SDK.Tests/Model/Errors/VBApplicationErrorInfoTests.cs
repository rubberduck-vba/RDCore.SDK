using System.Globalization;
using RDCore.SDK.Model.Errors;

namespace RDCore.Tests.Model.Errors;

/// <summary>
/// The application error (<strong>MS-VBAL §6.1.3.2.1.2</strong>) and <c>vbObjectError</c>, the base of the numbers a project raises (<strong>MS-VBAL §6.1.2.4.1.7</strong>).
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
}
