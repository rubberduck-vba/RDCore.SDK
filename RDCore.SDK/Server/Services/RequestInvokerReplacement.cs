using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OmniSharp.Extensions.JsonRpc;
using System.Reactive.Concurrency;
using System.Reactive.Disposables;
using System.Reflection;

namespace RDCore.SDK.Server.Services;

/// <summary>
/// Puts <see cref="RDCoreRequestInvoker"/> in the place of the invoker OmniSharp made for a server or a client, before it is started.
/// </summary>
/// <remarks>
/// <para>
/// Written against OmniSharp 0.19.9, whose own invoker keeps the requests it answered. OmniSharp has an extension point for this, a registered
/// <see cref="RequestInvoker"/>, and ignores it: its container picks the obsolete constructor of <see cref="Connection"/>, which makes an invoker of its own. No
/// registration changes that choice, so the invoker is written to the private field that holds it.
/// </para>
/// <para>
/// Everything written to is checked first: the version of the library, and the name and the type of each field. If anything differs, nothing is changed, an
/// error is logged, and the server or the client runs with OmniSharp's invoker.
/// </para>
/// <para>
/// This class goes away with an OmniSharp release that lets go of the requests it answered, or that uses the invoker registered.
/// </para>
/// </remarks>
internal static class RequestInvokerReplacement
{
    /// <summary>
    /// A private field of OmniSharp's.
    /// </summary>
    /// <param name="DeclaringType">The type that declares the field.</param>
    /// <param name="Name">The name of the field.</param>
    /// <param name="FieldType">The declared type of the field.</param>
    internal sealed record class LibraryField(Type DeclaringType, string Name, Type FieldType);

    /// <summary>
    /// What the replacement relies on: the file version of OmniSharp's JSON-RPC assembly, and the fields it reads or writes.
    /// </summary>
    /// <param name="Version">The file version of the assembly.</param>
    /// <param name="Input">The field of the connection that holds its input handler.</param>
    /// <param name="Invoker">The field of the input handler that holds its invoker.</param>
    /// <param name="Disposables">The field of the input handler that holds what it disposes.</param>
    internal sealed record class Library(string Version, LibraryField Input, LibraryField Invoker, LibraryField Disposables)
    {
        public static readonly Library Known = new("0.19.9.0",
            new(typeof(Connection), "_inputHandler", typeof(InputHandler)),
            new(typeof(InputHandler), "_requestInvoker", typeof(RequestInvoker)),
            new(typeof(InputHandler), "_disposable", typeof(CompositeDisposable)));
    }

    /// <summary>
    /// Replaces the invoker of a server or a client that is created and not started.
    /// </summary>
    /// <remarks>
    /// OmniSharp disposes its invoker with the connection. The replacement takes its place there as well, so it ends with the connection, and the requests in
    /// progress are cancelled as they were. The invoker replaced has scheduled nothing, and is disposed here.
    /// </remarks>
    /// <param name="created">The server or the client.</param>
    /// <param name="defaultScheduler">The default scheduler of its options, which OmniSharp gives its own invoker.</param>
    /// <param name="logger">Is told when the invoker is not replaced.</param>
    /// <param name="library">What is relied on; <see cref="Library.Known"/> unless a test says otherwise.</param>
    public static void Replace(IServiceProvider created, IScheduler defaultScheduler, ILogger logger, Library? library = null)
    {
        library ??= Library.Known;
        RDCoreRequestInvoker? invoker = null;
        try
        {
            var version = typeof(InputHandler).Assembly.GetCustomAttribute<AssemblyFileVersionAttribute>()?.Version;
            if (version != library.Version)
            {
                throw new NotSupportedException($"its version is {version}, not {library.Version}");
            }

            var (inputField, invokerField, disposablesField) = (Find(library.Input), Find(library.Invoker), Find(library.Disposables));
            var connection = created.GetRequiredService<Connection>();
            var input = inputField.GetValue(connection);
            if (connection.IsOpen
                || invokerField.GetValue(input) is not RequestInvoker replaced || replaced.GetType() != typeof(DefaultRequestInvoker)
                || disposablesField.GetValue(input) is not CompositeDisposable disposables || !disposables.Contains(replaced))
            {
                throw new NotSupportedException("the connection is started, or does not hold the invoker expected");
            }

            invoker = new RDCoreRequestInvoker(
                created.GetRequiredService<IRequestRouter<IHandlerDescriptor?>>(),
                created.GetRequiredService<IOutputHandler>(),
                created.GetRequiredService<IRequestProcessIdentifier>(),
                created.GetRequiredService<RequestInvokerOptions>(),
                created.GetRequiredService<ILoggerFactory>(),
                defaultScheduler);

            invokerField.SetValue(input, invoker);
            disposables.Add(invoker);

            // disposes it, too.
            _ = disposables.Remove(replaced);
        }
        catch (Exception exception)
        {
            // the write is the last step that can fail: when it does, nothing was changed.
            invoker?.Dispose();
            logger.LogError(exception,
                "❌ OmniSharp is not as RDCore knows it, and is left as it is: the messages it handles can stay in memory until the connection closes.");
        }
    }

    private static FieldInfo Find(LibraryField field)
        => field.DeclaringType.GetField(field.Name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly) is { } found
            && found.FieldType == field.FieldType
            ? found
            : throw new NotSupportedException($"{field.DeclaringType.Name} has no field {field.Name} of type {field.FieldType.Name}");
}
