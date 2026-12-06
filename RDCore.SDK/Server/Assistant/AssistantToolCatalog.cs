using OmniSharp.Extensions.JsonRpc;
using OmniSharp.Extensions.JsonRpc.Server;
using RDCore.SDK.Assistant;
using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace RDCore.SDK.Server.Assistant;

/// <summary>
/// The tools a server serves an assistant, by name: what <c>rdcore/tools/list</c> lists and <c>rdcore/tools/call</c> calls. They are the server's own tools,
/// and the tools of its sources: the catalogs of the components that serve tools of their own, such as an extension.
/// </summary>
/// <remarks>
/// <para>
/// A call is answered with what the tool answers, its text cut at <see cref="ToolResultLimits.TextLength"/> characters. A tool that refuses the call, by
/// throwing an <see cref="AssistantToolRefusedException"/> or an <see cref="RpcErrorException"/>, is answered with a refusal
/// (<see cref="ToolCallResult.Refusal"/>): the call did nothing, and the assistant reads why. A call of a tool the catalog does not have is a JSON-RPC
/// error (<c>-32602</c>), as the <strong>Model Context Protocol</strong> answers it.
/// </para>
/// <para>
/// The tools of a source are listed after the server's own, source by source, as the source lists them. A tool of a source named as a tool listed before it
/// is left out, and so is every tool of a source that fails to list them: one component that is down, and fails at once, takes no other tool with it. A
/// source that does not answer holds the listing, and the call of a tool the catalog has not listed, until the token is cancelled: a source sets a time
/// limit on its own requests. A call of a tool of a source is passed to the source that listed it at the latest listing, and its answer is cut as the
/// answer of one of the server's own tools is.
/// </para>
/// </remarks>
public sealed partial class AssistantToolCatalog
{
    /// <summary>
    /// JSON-RPC "Invalid params": the code a call of a tool the catalog does not have is refused with.
    /// </summary>
    public const int UnknownToolCode = -32602;

    private readonly Dictionary<string, IAssistantTool> _tools;
    private readonly IReadOnlyList<IAssistantToolSource> _sources;

    // the source of each tool of the sources, as they were last listed: a new map at each listing, so a tool a source no longer lists is not called.
    private volatile IReadOnlyDictionary<string, IAssistantToolSource> _sourced = new Dictionary<string, IAssistantToolSource>(StringComparer.Ordinal);

    /// <summary>
    /// A catalog of tools.
    /// </summary>
    /// <param name="tools">The server's own tools, in the order the catalog lists them.</param>
    /// <param name="sources">
    /// The components whose tools the catalog lists after its own, in that order; none when <see langword="null"/>. The catalog does not wait for them to be
    /// ready (<see cref="IAssistantToolSource.WaitForReadyAsync"/>): one that is not ready is listed and called as it is.
    /// </param>
    /// <exception cref="ArgumentException">Two tools have the same name, or a name is not one a tool can have (<see cref="IAssistantTool.Name"/>).</exception>
    public AssistantToolCatalog(IEnumerable<IAssistantTool> tools, IEnumerable<IAssistantToolSource>? sources = null)
    {
        ArgumentNullException.ThrowIfNull(tools);
        Tools = [.. tools];
        _sources = [.. sources ?? []];
        _tools = new(StringComparer.Ordinal);
        foreach (var tool in Tools)
        {
            if (!ToolName().IsMatch(tool.Name))
            {
                throw new ArgumentException($"'{tool.Name}' is not the name of a tool: letters, digits, '_' and '-', at most 64 characters.", nameof(tools));
            }

            if (!_tools.TryAdd(tool.Name, tool))
            {
                throw new ArgumentException($"Two tools are named '{tool.Name}'.", nameof(tools));
            }
        }
    }

    [GeneratedRegex("^[A-Za-z0-9_-]{1,64}$")]
    private static partial Regex ToolName();

    /// <summary>
    /// The server's own tools, in the order the catalog lists them.
    /// </summary>
    public IReadOnlyList<IAssistantTool> Tools { get; }

    /// <summary>
    /// Lists the tools (<c>rdcore/tools/list</c>): the server's own, then those of its sources.
    /// </summary>
    /// <param name="culture">The language of the client's user interface, which the server's own tools are described in.</param>
    /// <param name="token">Cancels the listing.</param>
    /// <returns>The descriptor of each tool.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="token"/> was cancelled.</exception>
    public async Task<ToolsListResult> ListAsync(CultureInfo culture, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(culture);
        var listed = Tools.Select(tool => tool.Describe(culture)).ToList();
        var names = new HashSet<string>(_tools.Keys, StringComparer.Ordinal);
        var sourced = new Dictionary<string, IAssistantToolSource>(StringComparer.Ordinal);
        foreach (var source in _sources)
        {
            ToolsListResult tools;
            try
            {
                tools = await source.ListAsync(token);
            }
            catch (Exception) when (!token.IsCancellationRequested)
            {
                continue;
            }

            foreach (var tool in tools.Tools.Where(tool => names.Add(tool.Name)))
            {
                sourced[tool.Name] = source;
                listed.Add(tool);
            }
        }

        _sourced = sourced;
        return new() { Tools = listed };
    }

    /// <summary>
    /// Calls a tool (<c>rdcore/tools/call</c>): one of the server's own, or one of a source, which the source calls.
    /// </summary>
    /// <param name="call">The tool, and its arguments.</param>
    /// <param name="token">Cancels the call.</param>
    /// <returns>What the tool answers, or why it refuses the call.</returns>
    /// <exception cref="RpcErrorException">The catalog has no tool by the name the call gives (<see cref="UnknownToolCode"/>).</exception>
    /// <exception cref="OperationCanceledException"><paramref name="token"/> was cancelled.</exception>
    public async Task<ToolCallResult> CallAsync(ToolCallParams call, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(call);
        var tool = _tools.GetValueOrDefault(call.Name);
        var source = tool is null ? await SourceOfAsync(call.Name, token) : null;
        if (tool is null && source is null)
        {
            throw new RpcErrorException(UnknownToolCode, null!, string.Format(CultureInfo.CurrentUICulture, AssistantMessages.UnknownTool, call.Name));
        }

        ToolCallResult result;
        try
        {
            result = tool is not null ? await tool.CallAsync(call.Arguments ?? [], token) : await source!.CallAsync(call, token);
        }
        catch (AssistantToolRefusedException refused)
        {
            return ToolCallResult.Refusal(refused.Message);
        }
        catch (RpcErrorException refused) when (!token.IsCancellationRequested)
        {
            return ToolCallResult.Refusal(refused.Message);
        }

        return result with { Content = [.. result.Content.Select(content => content with { Text = ToolResultLimits.CapText(content.Text, CultureInfo.CurrentUICulture) })] };
    }

    // a tool of a source the catalog has not listed yet is looked for by listing the sources.
    private async Task<IAssistantToolSource?> SourceOfAsync(string name, CancellationToken token)
    {
        if (_sources.Count == 0)
        {
            return null;
        }

        if (!_sourced.ContainsKey(name))
        {
            await ListAsync(CultureInfo.CurrentUICulture, token);
        }

        return _sourced.GetValueOrDefault(name);
    }
}
