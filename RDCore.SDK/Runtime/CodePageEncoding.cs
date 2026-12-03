using System.Text;

namespace RDCore.SDK.Runtime;

/// <summary>
/// The <see cref="Encoding"/> of a code page an environment is configured with (<see cref="RuntimeEnvironmentProfile.AnsiCodePage"/>): the one place a
/// code page becomes an encoding, for the session's files, the standard library's character codes and the module files of a workspace alike.
/// </summary>
/// <remarks>
/// A Windows code page (1252, 1251, 932...) is the encoding <see cref="CodePagesEncodingProvider"/> has for it; a code page .NET builds in (UTF-8, 65001;
/// US-ASCII, 20127; Latin-1, 28591) is .NET's own. UTF-8 writes no byte order mark, as no ANSI code page does. A code page no encoding has is refused: an
/// environment never reads or writes text in an encoding nobody configured. So are 0, the machine's own code page, and UTF-16 and UTF-32, which no ANSI
/// code page is.
/// </remarks>
public static class CodePageEncoding
{
    /// <summary>
    /// The encoding of a code page, which replaces a character or a byte it has no code for.
    /// </summary>
    /// <param name="codePage">The code page.</param>
    /// <returns>Its encoding.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="codePage"/> is not the code page of any encoding; the message names it.</exception>
    public static Encoding Of(int codePage)
    {
        if (codePage == 65001)
        {
            return UTF8;
        }

        if (codePage <= 0)
        {
            // 0 is the machine's own code page, which an environment never follows.
            throw new ArgumentOutOfRangeException(nameof(codePage), codePage, "A code page is a positive number; 0 would be the machine's own.");
        }

        Encoding encoding;
        try
        {
            encoding = CodePagesEncodingProvider.Instance.GetEncoding(codePage) ?? Encoding.GetEncoding(codePage);
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException)
        {
            throw new ArgumentOutOfRangeException(nameof(codePage), codePage, exception.Message);
        }

        // UTF-16 and UTF-32 (1200, 1201, 12000, 12001) write a byte order mark, which no ANSI code page does.
        return encoding.GetPreamble().Length == 0
            ? encoding
            : throw new ArgumentOutOfRangeException(nameof(codePage), codePage, $"{encoding.WebName} is not an ANSI code page.");
    }

    private static readonly UTF8Encoding UTF8 = new(encoderShouldEmitUTF8Identifier: false);

    /// <summary>
    /// The encoding of a code page, which refuses a character or a byte it has no code for (<see cref="EncoderFallback.ExceptionFallback"/>,
    /// <see cref="DecoderFallback.ExceptionFallback"/>): what tells a text that reads back as it was written from one that does not.
    /// </summary>
    /// <param name="codePage">The code page.</param>
    /// <returns>Its encoding.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="codePage"/> is not the code page of any encoding; the message names it.</exception>
    public static Encoding Strict(int codePage)
    {
        var encoding = (Encoding)Of(codePage).Clone();
        encoding.EncoderFallback = EncoderFallback.ExceptionFallback;
        encoding.DecoderFallback = DecoderFallback.ExceptionFallback;
        return encoding;
    }
}
