using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.IO.Abstractions;

namespace RDCore.SDK.Runtime.Libraries;

/// <summary>
/// Where the descriptions of libraries are found: by the name of the library, or by the identity of the type library a reference means
/// (<see cref="LibraryIdentity"/>).
/// </summary>
public interface ILibrarySource
{
    /// <summary>
    /// Gets the description of the library of a name: the one a reference that gives no identifier finds.
    /// </summary>
    /// <param name="name">The name of the library; the case of it does not matter, as it does not in VBA.</param>
    /// <param name="description">The description.</param>
    /// <returns><see langword="false"/> when the source has no library of the name.</returns>
    /// <exception cref="InvalidDataException">The source has one, and it cannot be read.</exception>
    bool TryGet(string name, [NotNullWhen(true)] out LibraryDescription? description);

    /// <summary>
    /// The names of the libraries the source has descriptions of, each once; none for a source that cannot say.
    /// </summary>
    IEnumerable<string> Names => [];

    /// <summary>
    /// The descriptions the source has of libraries of a name: the library of the name (<see cref="TryGet(string, out LibraryDescription?)"/>) and every other
    /// type library of that name it describes.
    /// </summary>
    /// <param name="name">The name of the libraries.</param>
    /// <exception cref="InvalidDataException">The source has one, and it cannot be read.</exception>
    IEnumerable<LibraryDescription> DescriptionsOf(string name) => TryGet(name, out var description) ? [description] : [];

    /// <summary>
    /// Gets the description of the library an identity means: the library of the name when it gives no identifier, and otherwise, of the descriptions of the
    /// name, the one made from a type library of that identifier and a version it accepts (<see cref="LibraryIdentity.Choose"/>).
    /// </summary>
    /// <param name="identity">The library, as a reference or a dependency asks for it.</param>
    /// <param name="description">The description.</param>
    /// <returns><see langword="false"/> when the source has no description the identity means.</returns>
    /// <exception cref="InvalidDataException">The source has one of the name, and it cannot be read.</exception>
    bool TryGet(LibraryIdentity identity, [NotNullWhen(true)] out LibraryDescription? description)
    {
        if (identity.Guid is null)
        {
            return TryGet(identity.Name, out description);
        }

        description = identity.Choose(DescriptionsOf(identity.Name));
        return description is not null;
    }

    /// <summary>
    /// Gets the description of the library a type library's identifier names: the library a <c>.vbp</c> references by its <c>{GUID}</c>.
    /// </summary>
    /// <param name="guid">The identifier the machine gave the library (<see cref="LibraryOrigin.Guid"/>).</param>
    /// <param name="description">The description; of the highest version, when the source describes several.</param>
    /// <returns><see langword="false"/> when no description of the source was made from a library of that identifier.</returns>
    bool TryGetByGuid(Guid guid, [NotNullWhen(true)] out LibraryDescription? description)
    {
        foreach (var name in Names)
        {
            if (new LibraryIdentity(name, guid).Choose(DescriptionsOf(name)) is { } candidate)
            {
                description = candidate;
                return true;
            }
        }

        description = null;
        return false;
    }

    /// <summary>
    /// Gets the class a programmatic identifier names (<see cref="ProgIds.Matches"/>), and the library that describes it: first in the library the
    /// identifier's first part names (<c>Scripting</c>, for <c>Scripting.Dictionary</c>), then in every other library of the source, for a library whose name
    /// is not the first part of the identifiers of its classes (<c>VBScript_RegExp_55</c>, for <c>VBScript.RegExp</c>).
    /// </summary>
    /// <param name="progId">The identifier, as code writes it.</param>
    /// <param name="library">The description of the library; the first of its descriptions that has the class.</param>
    /// <param name="described">The class.</param>
    /// <returns><see langword="false"/> when no description of the source has a class of that identifier.</returns>
    /// <exception cref="InvalidDataException">A description whose text may hold the identifier cannot be read.</exception>
    bool TryGetByProgId(string progId, [NotNullWhen(true)] out LibraryDescription? library, [NotNullWhen(true)] out ClassDescription? described)
    {
        foreach (var name in Names.Prepend(progId.Split('.')[0]).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (!TryGetCandidates(name, progId, out var candidates))
            {
                continue;
            }

            foreach (var description in candidates)
            {
                if (description.Classes.FirstOrDefault(each => each.ProgId is { } id && ProgIds.Matches(id, progId)) is { } found)
                {
                    library = description;
                    described = found;
                    return true;
                }
            }
        }

        library = null;
        described = null;
        return false;
    }

    /// <summary>
    /// Gets the descriptions of the libraries of a name that may have a class of a programmatic identifier: those <see cref="DescriptionsOf(string)"/> gives,
    /// less the ones the source can tell have no such class without reading them. Whether a description has the class is
    /// <see cref="ProgIds.Matches"/>'s to say; this only spares reading the ones that cannot.
    /// </summary>
    /// <param name="name">The name of the libraries.</param>
    /// <param name="progId">The identifier, as code writes it.</param>
    /// <param name="candidates">The descriptions that may have the class; none when the source has libraries of the name and can tell that none has it.</param>
    /// <returns>
    /// <see langword="false"/> when the source has no library of the name, and so leaves the name to another source (<see cref="CompositeLibrarySource"/>);
    /// <see langword="true"/> when it has one, even when it can tell that none has the class.
    /// </returns>
    /// <exception cref="InvalidDataException">A description that may have the class cannot be read.</exception>
    internal bool TryGetCandidates(string name, string progId, out IReadOnlyList<LibraryDescription> candidates)
    {
        candidates = [.. DescriptionsOf(name)];
        return candidates.Count > 0;
    }
}

/// <summary>
/// A source of library descriptions that is a folder of files: <c>Scripting.json</c> describes the library <c>Scripting</c>.
/// </summary>
/// <remarks>
/// <para>
/// It is the <c>Symbols</c> folder of the platform (<see cref="Platform.IPlatformEnvironment.Resolve"/>), where the descriptions that ship with it are deployed.
/// A folder that is not there has no libraries, and is not an error: a platform with none to ship is a platform whose projects reference none.
/// </para>
/// <para>
/// <c>&lt;Name&gt;.json</c> is the library of the name. Another type library of the name is <c>&lt;Name&gt;.&lt;qualifier&gt;.json</c>, the qualifier the
/// stem of its file (<c>DAO.dao2535.json</c>): a library's name is an identifier, so the first <c>.</c> of a file's name ends it, and the qualifier only keeps
/// the files apart. Which of them a reference means is what their content says they were made from (<see cref="LibraryOrigin"/>).
/// </para>
/// <para>
/// A file is read and parsed the first time its library is asked for, and read again only when its last write time or its length has changed since: one
/// instance serves every lookup of a library from that one reading, and a library regenerated while the platform runs is read again.
/// </para>
/// </remarks>
/// <param name="fileSystem">The file system the folder is read from.</param>
/// <param name="directory">The folder.</param>
public sealed class DirectoryLibrarySource(IFileSystem fileSystem, string directory) : ILibrarySource
{
    /// <summary>
    /// The extension of a description file.
    /// </summary>
    public const string Extension = ".json";

    /// <summary>
    /// The name of the library a file describes, by its name: <c>DAO</c> for <c>DAO.json</c> and for <c>DAO.dao2535.json</c>.
    /// </summary>
    /// <param name="fileName">The name of the file, with or without its folder.</param>
    public static string LibraryNameOf(string fileName)
    {
        var stem = Path.GetFileNameWithoutExtension(Path.GetFileName(fileName));
        var dot = stem.IndexOf('.');
        return dot < 0 ? stem : stem[..dot];
    }

    /// <inheritdoc/>
    public IEnumerable<string> Names => Files().Select(LibraryNameOf).Distinct(StringComparer.OrdinalIgnoreCase);

    /// <inheritdoc/>
    public bool TryGet(string name, [NotNullWhen(true)] out LibraryDescription? description)
    {
        // a name with a "." in it is a file's stem with its qualifier, which is not the name of a library.
        description = null;
        if (string.IsNullOrWhiteSpace(name) || name.Contains('.'))
        {
            return false;
        }

        var file = Files().FirstOrDefault(path => string.Equals(fileSystem.Path.GetFileNameWithoutExtension(path), name, StringComparison.OrdinalIgnoreCase));
        if (file is null)
        {
            return false;
        }

        description = Read(file, name);
        return true;
    }

    /// <inheritdoc/>
    public IEnumerable<LibraryDescription> DescriptionsOf(string name)
        => string.IsNullOrWhiteSpace(name)
            ? []
            : [.. Files().Where(path => string.Equals(LibraryNameOf(path), name, StringComparison.OrdinalIgnoreCase)).Select(path => Read(path, name))];

    /// <summary>
    /// Gets the descriptions of the libraries of a name that may have a class of a programmatic identifier: every file of the name is one, unless its text
    /// shows that it cannot be: that the identifier, or an escape of one of its characters, is not in it. The text is scanned, not read as a description.
    /// </summary>
    /// <param name="name">The name of the libraries.</param>
    /// <param name="progId">The identifier, as code writes it.</param>
    /// <param name="candidates">The descriptions that may have the class.</param>
    /// <returns><see langword="false"/> when the folder has no file of the name.</returns>
    /// <exception cref="InvalidDataException">A file that may have the class cannot be read.</exception>
    bool ILibrarySource.TryGetCandidates(string name, string progId, out IReadOnlyList<LibraryDescription> candidates)
    {
        string[] files = string.IsNullOrWhiteSpace(name)
            ? []
            : [.. Files().Where(path => string.Equals(LibraryNameOf(path), name, StringComparison.OrdinalIgnoreCase))];
        // lowered only when it is ASCII: lowering maps a character outside ASCII to an ASCII one (the Kelvin sign to 'k'), which its file does not write.
        var identifier = progId.All(char.IsAscii) ? progId.ToLowerInvariant() : progId;
        candidates = [.. files.Where(file => MayHave(file, identifier)).Select(file => Read(file, name))];
        return files.Length > 0;
    }

    // each file's description as last read, with the write time and length the file had then.
    private readonly ConcurrentDictionary<string, (DateTime WrittenUtc, long Length, LibraryDescription Description)> _read = new(StringComparer.Ordinal);

    // whether a file's text may hold an identifier, as last scanned, with the write time and length the file had then; the identifier in lower case.
    private readonly ConcurrentDictionary<(string File, string ProgId), (DateTime WrittenUtc, long Length, bool May)> _scanned = new();

    /// <summary>
    /// The size of the buffer a file is scanned through, a part at a time.
    /// </summary>
    internal const int ScanBufferSize = 1 << 16;

    /// <summary>
    /// The longest identifier a text is scanned for: longer than a programmatic identifier is (a COM one is 39 characters at most), and short enough to be
    /// held on the stack.
    /// </summary>
    internal const int MaxScannedLength = 255;

    // a file may have a class of the identifier unless its text cannot hold the identifier: a class's identifier is a JSON string in the file, and one that
    // matches starts with the identifier the code writes (ProgIds.Matches), so its bytes are in the file, ignoring the case of ASCII letters, or one of its
    // characters is written as an escape (\uXXXX). An identifier of other characters than ASCII letters, digits, '.', '_' and '-' is not scanned for: a
    // JSON short escape (\/) could write one; nor is one longer than a programmatic identifier is (a COM one is 39 characters at most). A file already read is
    // not scanned: its description says.
    private bool MayHave(string file, string identifier)
    {
        if (identifier.Length is 0 or > MaxScannedLength
            || !identifier.All(character => char.IsAsciiLetterOrDigit(character) || character is '.' or '_' or '-'))
        {
            return true;
        }

        var info = fileSystem.FileInfo.New(file);
        var (writtenUtc, length) = (info.LastWriteTimeUtc, info.Length);
        if (_read.TryGetValue(file, out var read) && read.WrittenUtc == writtenUtc && read.Length == length)
        {
            return true;
        }

        var key = (file, identifier);
        if (_scanned.TryGetValue(key, out var scanned) && scanned.WrittenUtc == writtenUtc && scanned.Length == length)
        {
            return scanned.May;
        }

        var may = MayHold(fileSystem.File.OpenRead(file), key.Item2);
        _scanned[key] = (writtenUtc, length, may);
        return may;
    }

    /// <summary>
    /// Whether a JSON text may hold an identifier of ASCII letters, digits, <c>.</c>, <c>_</c> and <c>-</c> in a string: it holds its bytes, ignoring the case
    /// of ASCII letters, or an escape (<c>\uXXXX</c>) of one of its characters. The text is read through a pooled buffer, and is not decoded. A text that
    /// starts with the byte order mark of UTF-16 or UTF-32 may hold it: a description is read in the encoding its mark says, and its bytes are not the
    /// identifier's.
    /// </summary>
    /// <param name="text">The text, as UTF-8 bytes; disposed of.</param>
    /// <param name="identifier">The identifier, in lower case; one longer than <see cref="MaxScannedLength"/> may be in any text.</param>
    internal static bool MayHold(Stream text, string identifier)
    {
        if (identifier.Length > MaxScannedLength)
        {
            text.Dispose();
            return true;
        }

        Span<byte> wanted = stackalloc byte[identifier.Length];
        for (var index = 0; index < identifier.Length; index++)
        {
            wanted[index] = (byte)identifier[index];
        }

        // a part keeps the end of the one before, so that an identifier or an escape that a part's end cuts is whole in the next.
        var keep = Math.Max(wanted.Length, 6) - 1;
        var buffer = System.Buffers.ArrayPool<byte>.Shared.Rent(ScanBufferSize);
        try
        {
            using (text)
            {
                var kept = 0;
                var start = true;
                int count;
                // the first part is at least the longest byte order mark, unless the text is shorter.
                while ((count = text.ReadAtLeast(buffer.AsSpan(kept, ScanBufferSize - kept), start ? 4 : 1, throwOnEndOfStream: false)) > 0)
                {
                    var part = buffer.AsSpan(0, kept + count);
                    if (start && (part.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xFE]) || part.StartsWith((ReadOnlySpan<byte>)[0xFE, 0xFF])
                        || part.StartsWith((ReadOnlySpan<byte>)[0x00, 0x00, 0xFE, 0xFF])))
                    {
                        return true;
                    }

                    start = false;
                    foreach (ref var each in part[kept..])
                    {
                        each = each is >= (byte)'A' and <= (byte)'Z' ? (byte)(each | 0x20) : each;
                    }

                    if (part.IndexOf(wanted) >= 0 || EscapesOneOf(part, wanted))
                    {
                        return true;
                    }

                    kept = Math.Min(keep, part.Length);
                    part[^kept..].CopyTo(buffer);
                }
            }

            return false;
        }
        finally
        {
            System.Buffers.ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    // whether a part of a JSON text, its ASCII letters in lower case, has an escape (\uXXXX) of a character of the identifier.
    private static bool EscapesOneOf(ReadOnlySpan<byte> part, ReadOnlySpan<byte> identifier)
    {
        for (var from = 0; ;)
        {
            var found = part[from..].IndexOf("\\u"u8);
            if (found < 0 || from + found + 6 > part.Length)
            {
                return false;
            }

            var at = from + found;
            from = at + 2;
            var code = 0;
            foreach (var digit in part.Slice(at + 2, 4))
            {
                code = (code << 4) | digit switch
                {
                    >= (byte)'0' and <= (byte)'9' => digit - '0',
                    >= (byte)'a' and <= (byte)'f' => digit - 'a' + 10,
                    _ => -1,
                };
                if (code < 0)
                {
                    break;
                }
            }

            if (code is > 0 and < 128 && identifier.Contains((byte)char.ToLowerInvariant((char)code)))
            {
                return true;
            }
        }
    }

    private IEnumerable<string> Files() => fileSystem.Directory.Exists(directory) ? fileSystem.Directory.EnumerateFiles(directory, "*" + Extension) : [];

    private LibraryDescription Read(string file, string name)
    {
        // a description is read once, and again only when its file was written since (a library regenerated while the platform runs); a file that cannot
        // be read is read again each time it is asked for.
        var info = fileSystem.FileInfo.New(file);
        var (writtenUtc, length) = (info.LastWriteTimeUtc, info.Length);
        LibraryDescription description;
        if (_read.TryGetValue(file, out var read) && read.WrittenUtc == writtenUtc && read.Length == length)
        {
            description = read.Description;
        }
        else
        {
            try
            {
                description = LibraryJson.Read(fileSystem.File.ReadAllText(file));
            }
            catch (InvalidDataException exception)
            {
                throw new InvalidDataException($"{fileSystem.Path.GetFileName(file)}: {exception.Message}", exception);
            }

            _read[file] = (writtenUtc, length, description);
        }

        // a file is the library its content says it is: one that is named for another is a copy that was not renamed, and is not either.
        return string.Equals(description.Name, name, StringComparison.OrdinalIgnoreCase)
            ? description
            : throw new InvalidDataException($"{fileSystem.Path.GetFileName(file)}: the file describes the library '{description.Name}'.");
    }
}
