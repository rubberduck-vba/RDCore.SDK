using Microsoft.Extensions.DependencyInjection;
using OmniSharp.Extensions.JsonRpc;
using OmniSharp.Extensions.LanguageServer.Protocol.Server;
using RDCore.SDK.Platform.Commands;
using System.Runtime.CompilerServices;
using System.Text;

namespace RDCore.SDK.Extensibility.Commands;

// the verbs the extension's assembly declares, with the types that run them.
internal sealed record class ExtensionCliVerbs(IReadOnlyList<IProvidedCliVerb> Verbs)
{
    public IProvidedCliVerb? Find(string spelling)
        => Verbs.FirstOrDefault(verb => string.Equals(verb.Name, spelling, StringComparison.OrdinalIgnoreCase)
            || verb.Aliases.Contains(spelling, StringComparer.OrdinalIgnoreCase));
}

// rdcore/cli/execute, in the extension's process: the verb is made with the services of the connection, and what it writes goes back as it is written.
internal sealed class CliExecuteHandler(IServiceProvider services, ILanguageServerFacade server, ExtensionCliVerbs verbs)
    : IJsonRpcRequestHandler<CliExecuteParams, CliExecuteResult>
{
    // LSP "RequestFailed": a refusal whose message reaches the requester as it is, where JSON-RPC's own codes are answered with their own.
    private const int RequestFailedCode = -32803;

    public async Task<CliExecuteResult> Handle(CliExecuteParams request, CancellationToken cancellationToken)
    {
        var provided = verbs.Find(request.Verb)
            ?? throw new RpcErrorException(RequestFailedCode, error: null!, $"The extension has no verb '{request.Verb}'.");
        var verb = (ICliVerb)ActivatorUtilities.CreateInstance(services, provided.VerbType);
        var sent = new StrongBox<int>();
        using var output = new CliOutputWriter(server, request.RunId, isError: false, sent);
        using var error = new CliOutputWriter(server, request.RunId, isError: true, sent);
        int exitCode;
        try
        {
            var run = new CliVerbRun(request.Arguments, output, error) { Workspace = request.Workspace, WorkingFolder = request.WorkingFolder };
            exitCode = await verb.ExecuteAsync(run, cancellationToken);
        }
        finally
        {
            // what the verb wrote last, without a line break, comes before the answer.
            output.Flush();
            error.Flush();
        }

        return new CliExecuteResult { ExitCode = exitCode, Outputs = Volatile.Read(ref sent.Value) };
    }
}

// sends what the verb writes a line at a time, and what is left of a line when it is flushed; and counts what it sent, with the run's other writer.
internal sealed class CliOutputWriter(ILanguageServerFacade server, string runId, bool isError, StrongBox<int> sent) : TextWriter
{
    private readonly Lock _gate = new();
    private readonly StringBuilder _pending = new();

    public override Encoding Encoding => Encoding.UTF8;

    public override void Write(char value)
    {
        string? line = null;
        lock (_gate)
        {
            _ = _pending.Append(value);
            if (value == '\n')
            {
                line = Take();
            }
        }

        Send(line);
    }

    public override void Write(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return;
        }

        string? lines = null;
        lock (_gate)
        {
            var end = value.LastIndexOf('\n');
            if (end < 0)
            {
                _ = _pending.Append(value);
            }
            else
            {
                _ = _pending.Append(value, 0, end + 1);
                lines = Take();
                _ = _pending.Append(value, end + 1, value.Length - end - 1);
            }
        }

        Send(lines);
    }

    public override void Flush()
    {
        string? rest;
        lock (_gate)
        {
            rest = _pending.Length == 0 ? null : Take();
        }

        Send(rest);
    }

    private string Take()
    {
        var text = _pending.ToString();
        _ = _pending.Clear();
        return text;
    }

    private void Send(string? text)
    {
        if (text is not null)
        {
            server.SendNotification(new CliOutputParams { RunId = runId, Text = text, IsError = isError });
            _ = Interlocked.Increment(ref sent.Value);
        }
    }
}
