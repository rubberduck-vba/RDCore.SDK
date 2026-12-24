using MediatR;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OmniSharp.Extensions.LanguageServer.Client;
using OmniSharp.Extensions.LanguageServer.Protocol;
using OmniSharp.Extensions.LanguageServer.Protocol.Client;
using OmniSharp.Extensions.LanguageServer.Protocol.Client.Capabilities;
using OmniSharp.Extensions.LanguageServer.Protocol.Models;
using OmniSharp.Extensions.LanguageServer.Protocol.Window;
using RDCore.SDK.Client.Connection;
using RDCore.SDK.Client.Progress;
using RDCore.SDK.Extensibility;
using RDCore.SDK.Platform;
using RDCore.SDK.Platform.Protocol;
using RDCore.SDK.Server;
using RDCore.SDK.Server.Configuration;
using RDCore.SDK.Server.Handlers.Lifecycle;
using RDCore.SDK.Server.Handlers.Platform;
using RDCore.SDK.Workspace;
using System.IO.Abstractions;
using System.Reflection;
namespace RDCore.SDK.Client;

/// <summary>
/// A client-side (LSP) RDCore app.
/// </summary>
public interface IRDCoreClientApp : IRDCoreApp
{
    Task<TResult> SendRequestAsync<TParams, TResult>(TParams request, CancellationToken token) where TParams : IRequest<TResult>;
    Task SendNotificationAsync<TParams>(TParams notification, CancellationToken token) where TParams : IRequest;

    /// <summary>
    /// The connection to the server as a channel of the platform protocol: what <see cref="RDCorePlatformClient"/> speaks through, as any client of the platform does.
    /// Throws until the connection is ready.
    /// </summary>
    IRDCorePlatformChannel Channel { get; }

    /// <summary>
    /// Says to the server that the live settings changed (<c>workspace/didChangeConfiguration</c>): it asks for them (<c>workspace/configuration</c>), and is
    /// answered with what this component hands down (<see cref="ILiveSettings.Current"/>).
    /// </summary>
    /// <param name="token">A token that cancels the notification.</param>
    Task NotifyLiveSettingsChangedAsync(CancellationToken token);
    /// <summary>
    /// Completes once the connection to the child server is <see cref="ConnectionStateValue.Ready"/>;
    /// faults if the connection reaches a terminal state first.
    /// </summary>
    Task WaitForReadyAsync(CancellationToken token);
    /// <summary>
    /// Completes once the connection is terminally lost: the child exited and restart-with-backoff was exhausted.
    /// </summary>
    Task WaitForTerminalAsync();
    /// <summary>
    /// Gracefully tears down the child connection: LSP <c>shutdown</c> request, <c>exit</c> notification, then a kill fallback.
    /// </summary>
    Task ShutdownAsync();
    /// <summary>
    /// The result of the <c>rdcore/platform/initialize</c> handshake; <c>null</c> until the connection is Ready.
    /// </summary>
    PlatformInitializeResult? PlatformInfo { get; }
    /// <summary>
    /// The extension manifest when this client connects to a <see cref="CoreServerComponent.Extension"/>; <c>null</c> otherwise.
    /// </summary>
    ExtensionInfo? ExtensionInfo { get; }

    /// <summary>
    /// The work the server reports the progress of to this client (<strong>LSP 3.17</strong> §Work Done Progress): the work it begins of its own, and the work
    /// it does for a request given a token by <see cref="TrackWorkDone"/>. Nothing is ever tracked for a client that does not support progress
    /// (<see cref="RDCoreClientApp.SupportsWorkDoneProgress"/>).
    /// </summary>
    WorkProgressTracker WorkProgress { get; }

    /// <summary>
    /// A token to give a request for the progress of the work done for it (<see cref="IWorkDoneProgressParams.WorkDoneToken"/>), which
    /// <see cref="WorkProgress"/> tracks while the tracking is not disposed.
    /// </summary>
    /// <returns>The tracking; its <see cref="WorkDoneTracking.Token"/> is <see langword="null"/> when the client cannot be reported progress to.</returns>
    WorkDoneTracking TrackWorkDone();
}

/// <summary>
/// The progress of the work done for one request, tracked (<see cref="IRDCoreClientApp.TrackWorkDone"/>): its token, and what stops the tracking.
/// </summary>
/// <param name="Token">The token to give the request; <see langword="null"/> when the client cannot be reported progress to.</param>
/// <param name="Tracking">What stops the tracking.</param>
public sealed record class WorkDoneTracking(ProgressToken? Token, IDisposable? Tracking) : IDisposable
{
    /// <summary>Stops the tracking: the request is answered, and its work is done, whether it was reported as ended or not.</summary>
    public void Dispose() => Tracking?.Dispose();
}

/// <summary>
/// A client-side (LSP) RDCore app.
/// </summary>
/// <remarks>
/// 🧩 Most RDCore apps are server-side, but if you were making an IDE or a CLI app, this would be your LSP app.
/// </remarks>
public abstract class RDCoreClientApp : IRDCoreClientApp
{
    private readonly IOptions<SdkAppOptions> _options;
    private readonly IChildConnectionFactory _connectionFactory;
    private readonly ILogger<RDCoreClientApp> _logger;

    private readonly TaskCompletionSource _started = new(TaskCreationOptions.RunContinuationsAsynchronously);

    private ChildConnection? _connection;
    private IServiceProvider? _hostServices;
    private WorkspaceFolderList? _workspaceFolders;
    private bool _disposed;

    /// <summary>
    /// Creates the app.
    /// </summary>
    /// <param name="options">The options of the application.</param>
    /// <param name="connectionFactory">Creates the <see cref="ChildConnection"/> to the child server.</param>
    /// <param name="logger">A standard logger.</param>
    protected RDCoreClientApp(
        IOptions<SdkAppOptions> options,
        IChildConnectionFactory connectionFactory,
        ILogger<RDCoreClientApp> logger)
    {
        _options = options;
        _connectionFactory = connectionFactory;
        _logger = logger;
    }

    /// <summary>
    /// The type of platform client.
    /// </summary>
    /// <remarks>
    /// If <see cref="CoreServerComponent.Extension"/>, <see cref="ExtensionInfo"/> should not be <c>null</c>.
    /// </remarks>
    /// <value>
    /// <see cref="CoreServerComponent.ClientApp"/>, the standalone client that connects to the language server. A proxy to another component overrides
    /// it with that component's.
    /// </value>
    public virtual CoreServerComponent PlatformComponent => CoreServerComponent.ClientApp;
    /// <summary>
    /// The extension manifest for this <see cref="CoreServerComponent.Extension"/> component.
    /// </summary>
    public ExtensionInfo? ExtensionInfo { get; init; }

    /// <summary>
    /// The connection to the child server. Throws before <see cref="RunAsync"/>.
    /// </summary>
    protected ChildConnection Connection => _connection ?? throw new InvalidOperationException("The client has not started.");

    public async Task<TResult> SendRequestAsync<TParams, TResult>(TParams request, CancellationToken token) where TParams : IRequest<TResult>
        => await Connection.SendRequestAsync<TParams, TResult>(request, token);

    public Task SendNotificationAsync<TParams>(TParams notification, CancellationToken token) where TParams : IRequest
        => Connection.SendNotificationAsync(notification, token);

    /// <inheritdoc/>
    public IRDCorePlatformChannel Channel => Connection.Channel;

    // the server asks for the section it wants (LSP's pull model).
    public Task NotifyLiveSettingsChangedAsync(CancellationToken token) => SendNotificationAsync(LiveSettingsProtocol.Changed, token);

    // what this component hands down to its server, when it asks: what its own client said, or what its user set.
    private OmniSharp.Extensions.LanguageServer.Protocol.Models.Container<Newtonsoft.Json.Linq.JToken> AnswerConfiguration(ConfigurationParams request)
        => LiveSettingsProtocol.Answer(request, _hostServices?.GetService<ILiveSettings>()?.Current ?? new Dictionary<string, string>());

    /// <inheritdoc/>
    public async Task WaitForReadyAsync(CancellationToken token)
    {
        // the connection object only exists once RunAsync has started the child. A caller can
        // legitimately ask for readiness before that - a client request racing platform bring-up, say -
        // and "not started yet" is a stage on the way to ready, not a reason to fault.
        await _started.Task.WaitAsync(token);
        await Connection.WaitForReadyAsync(token);
    }

    public Task WaitForTerminalAsync() => Connection.WaitForTerminalAsync();

#pragma warning disable VSTHRD110 // Observe result of async calls
    public Task ShutdownAsync() => _connection?.ShutdownAsync() ?? Task.CompletedTask;
#pragma warning restore VSTHRD110 // Observe result of async calls

    public PlatformInitializeResult? PlatformInfo => _connection?.PlatformInfo;

    /// <inheritdoc/>
    public WorkProgressTracker WorkProgress { get; } = new();

    /// <summary>
    /// Whether this client shows the progress of the server's work (<c>window.workDoneProgress</c>): a client that does says so in its capabilities, tracks the
    /// work the server begins of its own (<c>window/workDoneProgress/create</c>), and gives a token to the requests it makes the progress of tracked
    /// (<see cref="TrackWorkDone"/>). The base implementation does not.
    /// </summary>
    protected virtual bool SupportsWorkDoneProgress => false;

    /// <inheritdoc/>
    public WorkDoneTracking TrackWorkDone()
    {
        if (!SupportsWorkDoneProgress || _connection?.State.Value is not ConnectionStateValue.Ready || !Connection.Client.WorkDoneManager.IsSupported)
        {
            return new WorkDoneTracking(null, null);
        }

        ProgressToken token = Guid.NewGuid().ToString("N");
        return new WorkDoneTracking(token, WorkProgress.Track(token, Connection.Client.WorkDoneManager.Monitor(token)));
    }

    /// <summary>
    /// The platform capabilities this app expects the child to provide (sent in the platform handshake).
    /// The base implementation expects nothing; a server proxy overrides this with the LS's expectations.
    /// </summary>
    protected virtual CorePlatformClientCapabilities GetExpectedCapabilities() => new();

    protected async virtual Task BeforeRunAsync(string[] args) { }

    /// <summary>
    /// Bootstraps and starts the application.
    /// </summary>
    /// <param name="provider">An <see cref="IServiceProvider"/> to configure the application.</param>
    /// <param name="args">The command-line arguments of the application, given to <see cref="BeforeRunAsync"/>.</param>
    public async Task RunAsync(IServiceProvider provider, string[] args)
    {
        _hostServices = provider;
        LogIfEnabled(LogLevel.Information, TraceMessages.LanguageClientStarting);
        await BeforeRunAsync(args);

        _workspaceFolders = ReadWorkspaceFolders(provider.GetService<IFileSystem>() ?? new FileSystem());
        foreach (var refused in _workspaceFolders?.Refused ?? [])
        {
            OnWorkspaceFolderRefused(refused, _workspaceFolders!.WorkspaceFilePath);
        }

        // the workspace of a .rdworkspace that names its primary project is that project's folder, the rootUri the server is sent: its settings are this
        // app's, and the server is started on it, as it would take it.
        if (PrimaryFolderOf(_workspaceFolders, _options.Value.Workspace.WorkspaceUri) is { } primary)
        {
            _ = provider.GetService<WorkspaceSettingsFolder>()?.MoveTo(primary);
            _options.Value.Workspace.WorkspaceUri = primary;
        }

        await StartLanguageClientAsync(provider.GetRequiredService<IPlatformCompositionService>());
    }

    /// <summary>
    /// The workspace the app opens on its workspace folder (<see cref="SdkWorkspaceOptions.WorkspaceUri"/>), when a <c>.rdworkspace</c> lists it or is in it
    /// (<see cref="WorkspaceFolderList.Read"/>, <strong>RD-VBAL §2.2.2</strong>): its folders are the <c>workspaceFolders</c> of the <c>initialize</c>
    /// request, in the file's order, and its primary folder is the request's <c>rootUri</c>.
    /// </summary>
    /// <remarks>
    /// The base implementation reads it for the platform's client app (<see cref="CoreServerComponent.ClientApp"/>), the app a user opens a folder with,
    /// and gives <see langword="null"/> for any other component: a component a platform server runs as the client of its own child is told its workspace
    /// by that server. It gives <see langword="null"/> as well for a workspace folder that is neither a path nor a <c>file</c> URI.
    /// </remarks>
    /// <param name="fileSystem">The file system the workspace is on: the host's <see cref="IFileSystem"/>, or the machine's.</param>
    /// <returns>The workspace; <see langword="null"/> when the folder is opened on its own.</returns>
    /// <exception cref="ProjectFileRefusedException">The <c>.rdworkspace</c> is a link to another machine: the folder is not opened as if it had none.</exception>
    protected virtual WorkspaceFolderList? ReadWorkspaceFolders(IFileSystem fileSystem)
    {
        if (PlatformComponent is not CoreServerComponent.ClientApp)
        {
            return null;
        }

        var folder = FolderOf(fileSystem, _options.Value.Workspace.WorkspaceUri);
        try
        {
            return folder is null ? null : WorkspaceFolderList.Read(fileSystem, folder);
        }
        catch (Exception exception) when (exception is (IOException or UnauthorizedAccessException) and not ProjectFileRefusedException)
        {
            LogIfEnabled(LogLevel.Warning, $"The workspace file of '{folder}' could not be read; the folder is opened on its own: {exception.Message}");
            return null;
        }
    }

    /// <summary>
    /// An entry of the <c>.rdworkspace</c>'s folders is refused (<see cref="RefusedWorkspaceFolder"/>): the server is given the other folders only.
    /// </summary>
    /// <remarks>
    /// The base implementation logs it as a warning. An app that shows its user what it loads overrides this to tell them too.
    /// </remarks>
    /// <param name="refused">The entry and why it is not loaded.</param>
    /// <param name="workspaceFile">The path of the <c>.rdworkspace</c> that lists it.</param>
    protected virtual void OnWorkspaceFolderRefused(RefusedWorkspaceFolder refused, string workspaceFile)
        => LogIfEnabled(LogLevel.Warning, refused.ToMessage(workspaceFile));

    // the folder a workspace folder setting is: a path as it is written, absolute or relative to the current directory, or the path of a file URI; a URI of
    // another scheme is no folder.
    internal static string? FolderOf(IFileSystem fileSystem, string? workspace)
        => workspace is not { Length: > 0 } ? null
            : fileSystem.Path.IsPathFullyQualified(workspace) || !Uri.TryCreate(workspace, UriKind.Absolute, out var uri) ? workspace
            : uri.IsFile ? DocumentUri.From(uri).GetFileSystemPath()
            : null;

    // the folder of the primary project of a workspace its .rdworkspace describes, when it is not the workspace folder the app was opened on: the rootUri the
    // server is sent (InitializeWorkspaceOf), and the folder it is to be started on.
    internal static string? PrimaryFolderOf(WorkspaceFolderList? workspace, string workspaceUri)
        => workspace?.Primary is { } primary
            && !(WorkspaceSettingsStore.FolderOf(workspaceUri) is { } opened && WorkspacePaths.Same(opened, primary.Path))
            ? primary.Path
            : null;

    // the root and the folders of the initialize request: the primary project of a workspace its .rdworkspace describes, and every folder of it in the file's
    // order; otherwise the workspace folder alone, and no folders.
    internal static (DocumentUri RootUri, Container<WorkspaceFolder>? Folders) InitializeWorkspaceOf(WorkspaceFolderList? workspace, string workspaceUri)
        => workspace?.Primary is { } primary
            ? (DocumentUri.From(primary.Uri),
                new Container<WorkspaceFolder>(workspace.Folders.Select(folder =>
                    new WorkspaceFolder { Uri = DocumentUri.From(folder.Uri), Name = folder.Name })))
            : (workspaceUri, null);

    /// <summary>
    /// Gets information about this LSP client application and its configuration.
    /// </summary>
    /// <remarks>
    /// 🧩 The base implementation returns the <c>Name</c> of the entry <see cref="Assembly"/> and its <see cref="AssemblyDisplayVersion"/>
    /// (the informational version, prerelease suffix and <c>+commit</c> build metadata included), which is everything <see cref="ClientInfo"/> needs.
    /// </remarks>
    protected virtual ClientInfo GetClientInfo()
    {
        var assembly = Assembly.GetEntryAssembly();
        return new()
        {
            Name = assembly?.GetName().Name ?? "RDCore.CustomLanguageClientApp",
            Version = AssemblyDisplayVersion.Get(assembly),
        };
    }

    private async Task StartLanguageClientAsync(IPlatformCompositionService platform)
    {
        var manifest = platform.GetManifest();
        var path = PlatformComponent switch
        {
            // the client app (rdc.exe) launches and connects to the language server;
            CoreServerComponent.ClientApp => manifest.LangService,
            // a server proxy owned by the language server launches and connects to a child component:
            CoreServerComponent.ParsingServer => manifest.ParseServer,
            CoreServerComponent.EnvironmentHost => manifest.HostService,
            // an extension lives in <ExtensionsDirectory>/<Title>/<Name>, platform-root-relative;
            // RDCoreServerProcess.StartAsync resolves it against the platform root, and refuses it if that is not under the root.
            CoreServerComponent.Extension => $"{manifest.ExtensionsDirectory}/{ExtensionInfo!.Title}/{ExtensionInfo!.Name}",
            _ => throw new NotSupportedException($"Cannot resolve a server executable for platform component '{PlatformComponent}'.")
        };

        // the component this connects to: a proxy's PlatformComponent is the child's, and the standalone client connects to the
        // language server.
        var child = PlatformComponent == CoreServerComponent.ClientApp ? CoreServerComponent.LanguageServer : PlatformComponent;

        _connection = _connectionFactory.Create();
        _started.TrySetResult();
        var startupToken = _hostServices?.GetService<IHostApplicationLifetime>()?.ApplicationStopping ?? CancellationToken.None;

        var server = _options.Value.Server;
        await _connection.ConnectAsync(new ChildConnectionRequest
        {
            ServerExecutablePath = path,
            // the child's own name for it: an extension's title would make it too long to be a pipe on macOS.
            PipeName = PlatformPipeName.New(child),
            // the environment host is rdc.exe itself, run in host mode:
            Mode = PlatformComponent == CoreServerComponent.EnvironmentHost ? RDCoreServerProcess.HostMode : null,
            ExpectedComponent = child,
            ExpectedCapabilities = GetExpectedCapabilities(),
            ConnectTimeoutSeconds = server.ConnectTimeoutSeconds,
            InitializeTimeoutSeconds = server.InitializeTimeoutSeconds,
            MaxRestartAttempts = server.MaxRestartAttempts,
            RestartBackoffBaseMs = server.RestartBackoffBaseMs,
            RestartBackoffMaxMs = server.RestartBackoffMaxMs,
            ShutdownTimeoutSeconds = server.ShutdownTimeoutSeconds,
            ConfigureClient = ConfigureClient,
            BeforeInitialize = BeforeInitializeAsync,
            OnPeerExited = OnConnectionTerminated,
        }, startupToken);
    }

    /// <summary>
    /// The child server was lost and restart-with-backoff is exhausted. The base implementation stops
    /// the host application, which is correct for a standalone client (e.g. <c>rdc.exe</c>). A server
    /// that supervises the child (the language server) overrides this and escalates through its own
    /// shutdown path instead.
    /// </summary>
    protected virtual void OnConnectionTerminated()
    {
        LogIfEnabled(LogLevel.Warning, "Child server could not be restarted; stopping the client application.");
        _hostServices?.GetService<IHostApplicationLifetime>()?.StopApplication();
    }

    /// <summary>
    /// Override to release what a derived app owns, once; the connection to the child server is already disposed. Called from <see cref="Dispose()"/>
    /// the first time only. The base implementation does nothing.
    /// </summary>
    /// <param name="disposing"><see langword="true"/>: called from <see cref="Dispose()"/>.</param>
    protected virtual void Dispose(bool disposing)
    {
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }
        _disposed = true;

        // anyone parked in WaitForReadyAsync before the child was ever started never will be.
        _started.TrySetCanceled();
        _connection?.Dispose();

        Dispose(true);
        GC.SuppressFinalize(this);
    }

    /// <summary>
    /// The capabilities this client says it has, in the <c>initialize</c> request (<see cref="CreateInitializationParams"/>): work done progress as
    /// <see cref="SupportsWorkDoneProgress"/> says, <c>workspace/configuration</c> and <c>workspace/didChangeConfiguration</c>, and edits as
    /// <c>documentChanges</c>. An app that applies the server's edits (<c>workspace/applyEdit</c>) overrides it to say so.
    /// </summary>
    /// <returns>The capabilities to send.</returns>
    protected virtual ClientCapabilities GetClientCapabilities() => new()
    {
        // said either way: the language client says it supports progress unless it is told otherwise, and a server would create tokens for nothing.
        Window = new WindowClientCapabilities { WorkDoneProgress = SupportsWorkDoneProgress },
        // the server asks for the live settings, and is told when they change; an edit it sends as documentChanges names the version of each document it edits,
        // which a client checks against the text it has (the shell's DUCKY does) - an edit sent as changes names none.
        Workspace = new WorkspaceClientCapabilities
        {
            Configuration = true,
            DidChangeConfiguration = new DidChangeConfigurationCapability(),
            WorkspaceEdit = new WorkspaceEditCapability { DocumentChanges = true },
        },
    };

    protected virtual InitializeParams CreateInitializationParams() => new()
    {
        ClientInfo = GetClientInfo(),
        Capabilities = GetClientCapabilities(),
        RootUri = InitializeWorkspaceOf(_workspaceFolders, _options.Value.Workspace.WorkspaceUri).RootUri,
        WorkspaceFolders = InitializeWorkspaceOf(_workspaceFolders, _options.Value.Workspace.WorkspaceUri).Folders,
        ProcessId = Environment.ProcessId,
        Locale = Thread.CurrentThread.CurrentUICulture.Name,
        Trace = _options.Value.Server.TraceLevel == LogLevel.None ? InitializeTrace.Off
            : _options.Value.Server.Verbose ? InitializeTrace.Verbose : InitializeTrace.Messages,
        InitializationOptions = CreateInitializationOptions(),
    };

    /// <summary>
    /// What this client says of itself in the <c>initializationOptions</c> of the <c>initialize</c> request: the language the workspace is
    /// written in, which the server needs to know before it builds anything; whether it runs unattended, as it says in the platform handshake that follows
    /// (<see cref="RDCoreInitializationOptions.Unattended"/>); and whether it answers what the server asks before that (<see cref="AnswersDuringInitialize"/>).
    /// </summary>
    /// <remarks>
    /// The platform's client app (<see cref="CoreServerComponent.ClientApp"/>) names the language only when the user gave one (a setting, an argument or an
    /// environment variable), so that the language server takes the language of the project file (a project imported from a <c>.vbp</c> is Visual Basic
    /// 6.0) or its own setting. A component that starts another names the language its own workspace is written in, whichever way it was settled: its
    /// child serves the same workspace.
    /// </remarks>
    protected virtual RDCoreInitializationOptions CreateInitializationOptions()
        => InitializationOptionsOf(
            LanguageToName(PlatformComponent, _hostServices?.GetService<IConfiguration>(), _options.Value.Workspace),
            Thread.CurrentThread.CurrentUICulture,
            GetExpectedCapabilities(),
            AnswersDuringInitialize);

    // the language a client names: the one the user gave, for the platform's client app; the workspace's, for a component that starts another.
    internal static string? LanguageToName(CoreServerComponent component, IConfiguration? configuration, SdkWorkspaceOptions workspace)
        => component is CoreServerComponent.ClientApp ? GivenLanguage(configuration, workspace) : workspace.Language;

    // the key of the language in the configuration (SdkWorkspaceOptions.Language).
    private const string LanguageKey = $"{SettingsSchema.Root}:Workspace:{nameof(SdkWorkspaceOptions.Language)}";

    // the language the user gave (a setting, an argument, an environment variable), and none when nobody did: the default is not named, so that the server
    // takes the project file's.
    internal static string? GivenLanguage(IConfiguration? configuration, SdkWorkspaceOptions workspace)
        => string.IsNullOrEmpty(configuration?[LanguageKey]) ? null : workspace.Language;

    /// <summary>
    /// Whether this client answers what the language server asks its user before <c>initialize</c> is answered (<c>window/showMessageRequest</c>), with a
    /// choice or with none (<see cref="RDCoreInitializationOptions.AnswersDuringInitialize"/>).
    /// </summary>
    /// <remarks>
    /// 🧩 The base implementation says it does not, and the server does not ask: a client that has no handler for the request answers it with an error, and
    /// its user is asked nothing. A client that answers, and is there to, overrides this; one that runs unattended says it does not, whatever this says. An
    /// error it answers with, when its handler fails, reaches the server as any answer does (<see cref="ClientAnswers.WithErrorAnswersDuringInitialize"/>).
    /// </remarks>
    protected virtual bool AnswersDuringInitialize => false;

    // what a client says in its initializationOptions, from what it is: whether it runs unattended is what it expects of the language server in the handshake,
    // and a client that runs unattended answers nothing.
    internal static RDCoreInitializationOptions InitializationOptionsOf(
        string? language, System.Globalization.CultureInfo culture, CorePlatformClientCapabilities expected, bool answersDuringInitialize = false)
    {
        var unattended = expected.LanguageServer?.Unattended?.IsSupported == true;
        return new()
        {
            Language = language,
            Locale = Server.ClientLocale.TagOf(culture),
            Unattended = unattended,
            AnswersDuringInitialize = answersDuringInitialize && !unattended,
        };
    }

    /// <summary>
    /// Applies the app-specific parts of the language client configuration. The transport (input/output)
    /// and the <c>ILanguageClientFacade</c> registration are owned by <see cref="ChildConnection"/>.
    /// </summary>
    private void ConfigureClient(LanguageClientOptions options)
    {
        var initialization = CreateInitializationParams();

        options
            // basic client app information:
            .WithClientInfo(initialization.ClientInfo ?? GetClientInfo())
            .WithClientCapabilities(GetClientCapabilities())
            .WithTrace(initialization.Trace)
            .WithInitializationOptions(initialization.InitializationOptions!)
            // wire-up lifecycle delegates:
            .OnStarted(OnLanguageClientStartedAsync)
            .OnInitialize(HandleLanguageClientInitializeAsync)
            .OnInitialized(HandleLanguageClientInitializedAsync);

        // a request the server makes runs to its end and is answered, as a server's does (ServerRequestScheduling.WithEveryRequestAnswered): by default a
        // window/showMessageRequest that waits for the user is abandoned when a $/progress or a window/workDoneProgress/create arrives, and OmniSharp 0.19.9
        // then answers the server nothing.
        options.WithContentModifiedSupport(false);

        // nor is a request of the server given up on because it runs long (a MsgBox the program waits at, which waits for the user) and answered
        // RequestCancelled after five minutes (ServerRequestScheduling.NoRequestBudget).
        options.WithNoRequestBudget();

        // what the server asks while it answers initialize is answered, with an error as well: OmniSharp 0.19.9 would hold that one for good.
        options.WithErrorAnswersDuringInitialize();

        // the server asks for the live settings (workspace/configuration).
        OmniSharp.Extensions.LanguageServer.Protocol.Workspace.ConfigurationExtensions.OnConfiguration(options, (request, _) => Task.FromResult(AnswerConfiguration(request)));

        // the workspace root the server loads its project from — OmniSharp does not set it itself,
        // so an absent RootUri here is why a server never loads a workspace.
        if (initialization.RootUri is { } rootUri)
        {
            options.WithRootUri(rootUri);
        }

        // nor does it send workspaceFolders unless it is given them.
        foreach (var folder in initialization.WorkspaceFolders ?? [])
        {
            options.WithWorkspaceFolder(folder);
        }

        // the work the server begins of its own is tracked from the token it creates for it.
        if (SupportsWorkDoneProgress)
        {
            options.OnWorkDoneProgressCreate((request, _) =>
            {
                WorkProgress.Track(request.Token!, Connection.Client.WorkDoneManager.Monitor(request.Token!), WorkProgressOrigin.Server);
                return Task.CompletedTask;
            });
        }

        // everything else the app wants to do:
        ConfigureServices(options.Services);
        ConfigureHandlers(new RDCoreLanguageClientHandlersConfigurationBuilder(options));
        LogIfEnabled(LogLevel.Information, TraceMessages.LanguageClientConfigurationCompleted);
    }

    /// <summary>
    /// Configures services with the OmniSharp service collection.
    /// </summary>
    /// <param name="services">The OmniSharp internal service collection.</param>
    protected abstract void ConfigureServices(IServiceCollection services);

    /// <summary>
    /// Configures <c>OmniSharp</c> LSP-compliant JSON-RPC handlers for any <strong>LSP 3.17</strong> specified protocol event.
    /// </summary>
    /// <param name="builder">A <em>builder</em> that lets you fluently chain repetitive calls.</param>
    /// <remarks>
    /// 🧩 This method is invoked immediately after configuring <see cref="ClientInfo"/> and the client/server lifecycle protocol handlers:
    /// <list type="bullet">
    /// <item><see cref="ShutdownHandler"/></item>
    /// <item><see cref="ExitHandler"/></item>
    /// <item><see cref="SetTraceHandler"/></item>
    /// <item><see cref="PlatformInitializeHandler"/></item>
    /// </list>
    /// </remarks>
    protected abstract void ConfigureHandlers(IRDCoreLSPHandlerConfigurationBuilder builder);

    /// <summary>
    /// Gives your class or handler an opportunity to interact with the <see cref="ILanguageClient" /> after the connection has been established.
    /// </summary>
    /// <remarks>
    /// 🧩 The base implementation simply logs handler completion at <c>Trace</c> level.
    /// </remarks>
    protected async virtual Task OnLanguageClientStartedAsync(ILanguageClient client, CancellationToken token)
        => LogIfEnabled(LogLevel.Information, TraceMessages.LanguageClientStarted_HandlerCompleted);

    /// <summary>
    /// Waits for what the <c>initialize</c> request this client sends its child depends on, before the request is made: the child process is started and
    /// connected first, and is sent the request once the wait ends (<see cref="ChildConnectionRequest.BeforeInitialize"/>).
    /// </summary>
    /// <param name="token">Cancels the wait: the connection is shut down, or its first connect is given up.</param>
    /// <returns>A task that completes when the request can be made; one that faults or is cancelled fails the connection.</returns>
    /// <remarks>
    /// 🧩 The base implementation waits for nothing. A component that starts its children before its own workspace and language are settled overrides
    /// this with what settles them: the request (<see cref="CreateInitializationParams"/>) is made once it completes, so its root and
    /// <c>initializationOptions</c> are the settled ones.
    /// </remarks>
    protected virtual Task BeforeInitializeAsync(CancellationToken token) => Task.CompletedTask;

    /// <summary>
    /// Signals the completion of the <c>Initialize</c> request handler.
    /// <br/>👉 <em>Gives your class or handler an opportunity to interact with the <see cref="InitializeParams" /> before it is sent to the server</em>.
    /// </summary>
    /// <param name="client">The LSP <em>language client</em>.</param>
    /// <param name="request">The <c>Initialize</c> request payload.</param>
    /// <param name="token">A <see cref="CancellationToken"/> for cooperative cancellation.</param>
    /// <remarks>
    /// 🧩 This method is invoked as the request is about to be sent, before the server answers it;
    /// the base implementation logs handler completion at <c>Information</c> level.
    /// </remarks>
    protected async virtual Task OnLanguageClientInitializeAsync(ILanguageClient client, InitializeParams request, CancellationToken token)
        => LogIfEnabled(LogLevel.Information, TraceMessages.LanguageClientInitialize_HandlerCompleted);

    /// <summary>
    /// Gives your class or handler an opportunity to interact with the <see cref="InitializeParams" /> before it is sent to the server.
    /// </summary>
    /// <param name="client">The LSP <em>language client</em>.</param>
    /// <param name="request">The <c>Initialize</c> request payload.</param>
    /// <param name="cancellationToken">A <see cref="CancellationToken"/> for cooperative cancellation.</param>
    protected async Task HandleLanguageClientInitializeAsync(ILanguageClient client, InitializeParams request, CancellationToken cancellationToken)
        => await OnLanguageClientInitializeAsync(client, request, cancellationToken);

    /// <summary>
    /// Signals the completion of the <c>Initialized</c> notification handler.
    /// <br/>👉 <em>Gives your class or handler an opportunity to interact with the <see cref="InitializeParams" /> and <see cref="InitializeResult" /> before it is processed by the client</em>.
    /// </summary>
    /// <remarks>
    /// 🧩 The base implementation logs handler completion at <c>Trace</c> level.
    /// </remarks>
    protected async virtual Task OnLanguageClientInitializedAsync(ILanguageClient client, InitializeParams request, InitializeResult response, CancellationToken cancellationToken)
        => LogIfEnabled(LogLevel.Information, TraceMessages.LanguageClientInitialized_HandlerCompleted);

    /// <summary>
    /// Gives your class or handler an opportunity to interact with the <see cref="InitializeParams" /> and <see cref="InitializeResult" /> before it is processed by the client.
    /// </summary>
    protected async Task HandleLanguageClientInitializedAsync(ILanguageClient client, InitializeParams request, InitializeResult response, CancellationToken cancellationToken)
        => await OnLanguageClientInitializedAsync(client, request, response, cancellationToken);

    /// <summary>
    /// Logs the specified message at the specified level, if logging is enabled at that level.
    /// </summary>
    /// <param name="logLevel">The <see cref="LogLevel"/> for this message.</param>
    /// <param name="message">The log <c>message</c>.</param>
    public void LogIfEnabled(LogLevel logLevel, string message)
    {
        if (_logger.IsEnabled(logLevel))
        {
            _logger.Log(logLevel, "{message}", message);
        }
    }
}
