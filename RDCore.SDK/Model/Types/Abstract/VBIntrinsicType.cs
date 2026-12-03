namespace RDCore.SDK.Model.Types.Abstract;

/// <summary>
/// Represents any data type mentioned in the <strong>MS-VBAL</strong> language specifications, regardless of semantics.
/// </summary>
/// <param name="Name">The name (token) of the data type.</param>
public abstract record class VBIntrinsicType(string Name) : VBType(Name) { }
