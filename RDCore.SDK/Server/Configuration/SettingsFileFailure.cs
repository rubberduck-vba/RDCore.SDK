using System.Text.Json;
using Microsoft.Extensions.Configuration;

namespace RDCore.SDK.Server.Configuration;

// an application's settings file that cannot be loaded, said in one line that names it.
internal static class SettingsFileFailure
{
    // what an application exits with for one: rdc's code for a command line or a project it cannot use.
    public const int ExitCode = 2;

    private const string Marker = "RDCore.SettingsFile";

    // the load exception handler of the files that set none of their own: the framework's exception is replaced by one of the same type.
    public static void Refuse(FileLoadExceptionContext context)
    {
        var source = context.Provider.Source;
        var path = source.Path is { } relative ? source.FileProvider?.GetFileInfo(relative).PhysicalPath ?? relative : string.Empty;
        if (Of(path, context.Exception) is { } failure)
        {
            throw failure;
        }
    }

    // null for what is not a failure to open or parse the file, which is left as it is.
    public static Exception? Of(string path, Exception exception)
    {
        Exception? failure = exception switch
        {
            InvalidDataException => new InvalidDataException(NotLoaded(path, exception), exception),
            UnauthorizedAccessException => new UnauthorizedAccessException(string.Format(Exceptions.SettingsFile_NotAllowed, path), exception),
            IOException => new IOException(string.Format(Exceptions.SettingsFile_CannotOpen, path), exception),
            _ => null,
        };
        if (failure is not null)
        {
            failure.Data[Marker] = true;
        }

        return failure;
    }

    public static bool Is(Exception exception) => exception.Data.Contains(Marker);

    // the reader's own exception is inside the provider's; without one, the file is JSON that cannot be settings.
    private static string NotLoaded(string path, Exception exception)
    {
        for (var inner = exception.InnerException; inner is not null; inner = inner.InnerException)
        {
            if (inner is JsonException json)
            {
                return json.LineNumber is { } line
                    ? string.Format(Exceptions.SettingsFile_NotJsonAtLine, path, line + 1)
                    : string.Format(Exceptions.SettingsFile_NotJson, path);
            }
        }

        return string.Format(Exceptions.SettingsFile_NotLoaded, path);
    }
}
