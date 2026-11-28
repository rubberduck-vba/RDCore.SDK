namespace RDCore.SDK.Runtime.Libraries;

/// <summary>
/// Programmatic identifiers: the names objects are created by from a string (<c>CreateObject("Scripting.Dictionary")</c>), and that a library states for
/// its classes (<see cref="ClassDescription.ProgId"/>).
/// </summary>
public static class ProgIds
{
    /// <summary>
    /// Whether an identifier, as code writes it, names the class a library describes with another: the same identifier without regard to case, or one that
    /// names no version, of a class whose identifier names one (<c>DAO.DBEngine</c>, for <c>DAO.DBEngine.120</c>). Which version a machine has is its own
    /// to say, and the class is the same one.
    /// </summary>
    /// <param name="described">The identifier the library describes the class with.</param>
    /// <param name="written">The identifier the code gives.</param>
    public static bool Matches(string described, string written)
        => string.Equals(described, written, StringComparison.OrdinalIgnoreCase)
        || described.Length > written.Length + 1 && described.StartsWith(written, StringComparison.OrdinalIgnoreCase) && described[written.Length] == '.'
            && described[(written.Length + 1)..].All(character => char.IsAsciiDigit(character) || character == '.');
}
