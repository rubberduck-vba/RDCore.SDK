namespace RDCore.SDK.Semantics;

/// <summary>
/// Why a <c>Declare</c> of a library the execution policy trusts (<see cref="SDK.Runtime.ExecutionPolicy.Trusts"/>) is called in the external host where the
/// program could otherwise call it in its own process (<strong>MS-VBAL §5.2.3.5</strong>).
/// </summary>
public enum TrustedDeclareHostReason
{
    /// <summary>
    /// The program's profile is 32-bit and the process 64-bit, or the reverse: a program written for the other bitness declares its handles another width.
    /// </summary>
    OtherBitness = 0,

    /// <summary>
    /// The project's code gives an address in its own memory (<c>VarPtr</c>, <c>StrPtr</c>, <c>ObjPtr</c>, <c>AddressOf</c>, or an <c>LSet</c> of a record
    /// that holds an object), which native code in the program's process cannot read unless the host gives it memory the process owns.
    /// A host that gives those addresses from memory the process owns reports no fact with this reason.
    /// The value stays so that a fact from a host that does not still reads.
    /// </summary>
    GivesAnAddress,

    /// <summary>
    /// The project also declares a library the settings do not trust, a function of a trusted one whose trust they withdraw, or a function the policy
    /// refuses: a handle one library gives out is valid only in the process that loaded it, and the program may give it to another library.
    /// </summary>
    UntrustedLibraryDeclared,
}

/// <summary>
/// A <c>Declare</c> of a library the execution policy trusts whose calls the program makes in the external host all the same, and why, as the host that
/// loads the module reads the project and its policy.
/// </summary>
/// <param name="Declare">The address of the <c>Declare</c> statement's procedure.</param>
/// <param name="Library">The library it declares a function of, by its file name.</param>
/// <param name="Reason">Why its calls are made in the external host.</param>
/// <param name="Detail">
/// What the reason names: the function that gives an address (<c>VarPtr</c>, <c>AddressOf</c>, <c>LSet</c>) for
/// <see cref="TrustedDeclareHostReason.GivesAnAddress"/>, what the settings do not trust, or a function the policy refuses, for
/// <see cref="TrustedDeclareHostReason.UntrustedLibraryDeclared"/>;
/// <see langword="null"/> for <see cref="TrustedDeclareHostReason.OtherBitness"/>.
/// </param>
public sealed record class TrustedDeclareFact(Uri Declare, string Library, TrustedDeclareHostReason Reason, string? Detail = null);
