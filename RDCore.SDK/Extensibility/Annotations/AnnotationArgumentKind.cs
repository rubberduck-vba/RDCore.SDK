using System.Text.Json.Serialization;

namespace RDCore.SDK.Extensibility.Annotations;

/// <summary>
/// What an annotation's parameter takes (<see cref="AnnotationParameter.Takes"/>), which says how its argument is read and what completion offers for it.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<AnnotationArgumentKind>))]
public enum AnnotationArgumentKind
{
    /// <summary>
    /// A text: a string literal, or a name, which is the same argument (<c>'@HttpGet orders</c> is <c>'@HttpGet("orders")</c>):
    /// <c>'@Description("Adds two numbers.")</c>.
    /// </summary>
    Text,

    /// <summary>
    /// A numeric literal, with or without a minus sign: <c>42</c>, <c>-4</c>.
    /// </summary>
    Number,

    /// <summary>
    /// A name: <c>'@MemberAttribute VB_UserMemId, 0</c>. A string literal that writes it is the same argument (<c>"VB_UserMemId"</c>).
    /// </summary>
    Identifier,

    /// <summary>
    /// The code of a diagnostic: <c>'@Ignore RDC01001</c>. A string literal that writes it is the same argument (<c>'@Ignore "RDC01001"</c>).
    /// </summary>
    DiagnosticCode,

    /// <summary>
    /// Any literal (<strong>MS-VBAL §3.3</strong>), a number with a minus sign included: <c>-4</c>, <c>"text"</c>, <c>True</c>.
    /// </summary>
    Literal,

    /// <summary>
    /// A run-time error: the diagnostic code of a run-time error, written without quotes, whose digits are the error's number (<c>'@ExpectedError VBR00013</c>
    /// is error 13), or a number or a constant expression (<strong>MS-VBAL §5.6.16.1</strong>) for an error the project raises itself
    /// (<c>'@ExpectedError 13</c>, <c>'@ExpectedError vbObjectError + 513</c>).
    /// </summary>
    ErrorNumber,
}
