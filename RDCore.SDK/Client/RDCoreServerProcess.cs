using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RDCore.SDK.Model;
using RDCore.SDK.Platform;
using RDCore.SDK.Server.Configuration;
using System.Diagnostics;
using System.IO.Abstractions;

namespace RDCore.SDK.Client;

/// <summary>
/// Decouples the startup sequence from an actual <c>Process</c> boundary.
/// </summary>
public interface IRDCoreServerProcess : IDisposable
{
    /// <summary>
    /// Runs a server executable with command-line arguments mapping the specified <c>LanguageClientSettings</c>.
    /// </summary>
    /// <remarks>
    /// The child's environment names the platform root this process resolved, as <c>RDCORE_PLATFORM_ROOT</c>
    /// (<see cref="RDCoreLanguageServerLaunch.PlatformRootEnvironmentVariable"/>), so that every process of the platform has the same root
    /// (<see cref="Platform.IPlatformEnvironment.Root"/>), wherever its own folder is.
    /// </remarks>
    /// <param name="relativePath">
    /// The path of the server executable, relative to the platform root, with or without <c>.exe</c>: a manifest written on Windows names
    /// <c>RDCore.ParseServer.exe</c>, which is <c>RDCore.ParseServer</c> elsewhere. The executable is started as named when it is there, and in the other
    /// spelling otherwise. When neither is there, the start fails for the path as named.
    /// </param>
    /// <param name="pipeName">The name of the named pipe, passed to the server as <c>-n</c>.</param>
    /// <param name="tokenSource">The caller's cancellation token source.</param>
    /// <param name="mode">
    /// The mode <c>rdc.exe</c> runs in, set as <c>RDCORE_MODE</c> in the child environment: <see cref="RDCoreServerProcess.HostMode"/> for the environment host,
    /// <see cref="RDCoreServerProcess.ExternalMode"/> for the external host; <see langword="null"/> for a server that is not <c>rdc.exe</c>.
    /// </param>
    Task StartAsync(string relativePath, string pipeName, CancellationTokenSource tokenSource, string? mode = null);
    /// <summary>
    /// Stops awaiting LSP server process exit to restart it.
    /// </summary>
    /// <remarks>
    /// This method should be invoked during the <c>Shutdown</c> LSP <em>server lifecycle</em> handler.
    /// </remarks>
    void Shutdown();

    /// <summary>
    /// The operating-system identifier of the server process.
    /// </summary>
    int ProcessId { get; }

    /// <summary>
    /// Whether the server process has exited (or was never started).
    /// </summary>
    bool HasExited { get; }

    /// <summary>
    /// The exit code of the process once it has exited; <c>0</c> otherwise.
    /// </summary>
    int ExitCode { get; }

    /// <summary>
    /// Completes when the server process exits.
    /// </summary>
    Task WaitForExitAsync();
}

/// <summary>
/// Represents a <c>RDCore.SDK</c> <em> server application</em>.
/// </summary>
/// <remarks>
/// A <em>language server application</em> is any <c>RDCore.SDK</c> server platform application that can run a sidecar LSP server.
/// </remarks>
/// <param name="FileSystem">Provides an abstraction over the file system.</param>
/// <param name="PlatformEnvironment">The platform environment that resolves a server's path against the platform root.</param>
/// <param name="Options">The application options that supply the workspace, the language, and the server settings.</param>
/// <param name="Logger">A standard <see cref="ILogger"/>.</param>
public class RDCoreServerProcess(
    IFileSystem FileSystem,
    IPlatformEnvironment PlatformEnvironment,
    IOptions<SdkAppOptions> Options,
    ILogger<RDCoreServerProcess> Logger) : IRDCoreServerProcess
{
    private readonly CancellationTokenSource _tokenSource = new();
    private Process? _serverProcess = default;
    private Task? _waitForExit = default;
    private bool _disposed;

    public int ProcessId => _serverProcess?.Id ?? 0;
    public bool HasExited => _serverProcess?.HasExited ?? true;
    public int ExitCode => _serverProcess is { HasExited: true } process ? process.ExitCode : 0;
    public Task WaitForExitAsync() => _waitForExit ?? Task.CompletedTask;

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }
        _disposed = true;

        // completes the WaitForExitAsync task so nothing is left awaiting a dead process.
        if (!_tokenSource.IsCancellationRequested)
        {
            _tokenSource.Cancel();
        }
        _tokenSource.Dispose();

        // a Task is not disposed — that throws while it is still running and buys nothing.
        _waitForExit = default;

        // a child that is still running when its owner lets go of it is stopped: one that was never shut down (its connection failed, or was abandoned before
        // the handshake) would otherwise outlive its owner, holding what it inherited from it - the console a test run's output is read from among it.
        StopIfRunning(_serverProcess);
        _serverProcess?.Dispose();
        _serverProcess = default;

        Dispose(true);
        GC.SuppressFinalize(this);
    }

    protected virtual void Dispose(bool disposing) { }

    private void StopIfRunning(Process? process)
    {
        if (process is null)
        {
            return;
        }

        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
        catch (Exception exception) when (exception is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException)
        {
            // it exited meanwhile, or is not ours to stop: either way there is nothing left to do.
            Logger.LogDebug("The server process could not be stopped: {message}", exception.Message);
        }
    }

    public void Shutdown() => _serverProcess?.Kill();

    public const string ModeEnvironmentVariable = "RDCORE_MODE";

    /// <summary>
    /// The mode <c>rdc.exe</c> runs as the environment host in: the process that owns the runtime session.
    /// </summary>
    public const string HostMode = "host";

    /// <summary>
    /// The mode <c>rdc.exe</c> runs as the external host in: the process that makes the calls a program makes to the outside world - the objects of automation
    /// servers, the functions of native libraries - so that a failure of the outside world takes down that process, and not the one that owns the session.
    /// </summary>
    public const string ExternalMode = "external";

    public Task StartAsync(string relativePath, string pipeName, CancellationTokenSource tokenSource, string? mode = null)
    {
        if (_serverProcess is Process running && !running.HasExited)
        {
            throw new ServerAlreadyRunningException(running.Id);
        }
        // a previous run has ended; allow a restart (see ChildConnection restart-with-backoff).
        _serverProcess?.Dispose();
        _serverProcess = null;

        // the path is the platform manifest's, or an extension's that its manifest names: a platform starts only what is under its root, and starts it where the
        // check found it. What is in this process's own folder is its own (rdc starting rdc, its external host), whatever the root is said to be.
        var fullPath = PlatformRootConfinement.Confined(PlatformEnvironment.Root, ExecutableOf(PlatformEnvironment.Resolve(relativePath)), AppContext.BaseDirectory);
        var workspace = Options.Value.Workspace.WorkspaceUri;
        var trace = LogLevel.Trace; // Options.Value.Server.TraceLevel;
        var verbose = true; //Options.Value.Server.Verbose;

        var arguments = ServerArguments(
            Environment.ProcessId, pipeName, workspace, trace, verbose, Options.Value.Workspace.Language, Options.Value.Workspace.Defines,
            Options.Value.Workspace.FileLevelStatements);
        var info = CreateProcessStartInfo(fullPath, arguments, mode);

        // the child is told the root this process resolved, so it never derives one again from its own folder: an extension is two folders below the root.
        info.Environment[RDCoreLanguageServerLaunch.PlatformRootEnvironmentVariable] = PlatformEnvironment.Root;
        if (mode is not null)
        {
            info.Environment[ModeEnvironmentVariable] = mode;
        }
        if (Logger.IsEnabled(LogLevel.Debug))
        {
            Logger.LogDebug("[ProcessStartInfo]\n\tPath:'{path}'\n\tWorkingDirectory:'{workdir}'\n\tArguments:'{args}'", fullPath, info.WorkingDirectory, info.Arguments);
        }

        _serverProcess = Process.Start(info) ?? throw new ServerNotFoundException(fullPath);
        _waitForExit = _serverProcess.WaitForExitAsync(_tokenSource.Token);
        if (Options.Value.Server.CaptureChildOutput)
        {
            Capture(_serverProcess, System.IO.Path.GetFileName(fullPath));
        }

        // no fixed start-up delay: the caller races the transport connect against WaitForExitAsync().
        // only guard against a process that fails before it is even scheduled.
        if (_serverProcess.HasExited)
        {
            throw new ServerProtocolSdkException($"Server process exited immediately with code {_serverProcess.ExitCode}.");
        }

        return Task.CompletedTask;
    }

    // the executable as named, or else in the other spelling: a manifest written on Windows names an .exe, and an apphost elsewhere has no extension; a
    // manifest written elsewhere names none. Left as named when neither is there, so that the system reports the path the manifest names as not found.
    private string ExecutableOf(string named)
    {
        if (FileSystem.File.Exists(named))
        {
            return named;
        }

        var other = named.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? named[..^4] : named + ".exe";
        return FileSystem.File.Exists(other) ? other : named;
    }

    /// <summary>
    /// The command line a server process is started with.
    /// </summary>
    /// <remarks>
    /// The language a client serves is its own to say of the server it starts: an interactive shell is a BASIC, and says so
    /// here, because the servers have to agree on it. It is left out when it is the default, so that a server's own
    /// settings win. The constants the client's own command line defines (<see cref="SdkWorkspaceOptions.Defines"/>) are passed on as
    /// <c>--define</c>, so that every component reads the same project-level constants, including the servers that a server starts in turn. A workspace whose
    /// files may have statements outside procedures (<see cref="SdkWorkspaceOptions.FileLevelStatements"/>) says so with
    /// <c>--file-level-statements</c>, so that the parser reads them.
    /// <para>
    /// 👉 <c>-v</c> goes last. It is a switch the argument parser only reads as one at the end of a command line; with
    /// anything after it, it takes the next argument for its value and the server never starts.
    /// </para>
    /// </remarks>
    /// <param name="clientProcessId">The process identifier of the client that starts the server.</param>
    /// <param name="pipeName">The name of the pipe the server connects to.</param>
    /// <param name="workspace">The root folder of the workspace, as a path or a URI; passed on as written, a trailing separator included.</param>
    /// <param name="trace">The minimum level the server logs at.</param>
    /// <param name="verbose">Whether the server logs verbosely.</param>
    /// <param name="language">The identifier of the language the client serves; <see langword="null"/> for the default.</param>
    /// <param name="defines">The project-level constants the client's command line defines, by name; <see langword="null"/> or empty for none.</param>
    /// <param name="fileLevelStatements">Whether the workspace's files may have statements outside procedures.</param>
    internal static string ServerArguments(
        int clientProcessId, string pipeName, string workspace, LogLevel trace, bool verbose, string? language = null,
        IReadOnlyDictionary<string, string>? defines = null, bool fileLevelStatements = false)
    {
        var languageArgument = language is null || string.Equals(language, Workspace.SupportedLanguages.RDVBA.Id, StringComparison.OrdinalIgnoreCase)
            ? null
            : $"--language {language} ";

        // the parser takes the switch once, with every value after it.
        var definesArgument = defines is { Count: > 0 }
            ? $"--define {string.Join(" ", defines.Select(define => Quoted($"{define.Key}={define.Value}")))} "
            : null;

        // the workspace is quoted as a --define value is: a folder's path that ends with its separator would otherwise escape the closing quote, and the
        // rest of the command line would be read as the workspace.
        var statementsArgument = fileLevelStatements ? "--file-level-statements " : null;
        return $"-p {clientProcessId} -n {pipeName} -w {Quoted(workspace)} {languageArgument}{statementsArgument}{definesArgument}"
            + $"-t {trace} {(verbose ? "-v" : null)}";
    }

    // one argument, quoted so the process reads it back as written: a backslash stands for itself, except before a quote, where the backslashes are
    // doubled and one more escapes the quote, and before the closing quote, where they are doubled.
    private static string Quoted(string argument)
    {
        var quoted = new System.Text.StringBuilder("\"");
        var backslashes = 0;
        foreach (var character in argument)
        {
            if (character == '\\')
            {
                backslashes++;
                continue;
            }

            quoted.Append('\\', character == '"' ? backslashes * 2 + 1 : backslashes).Append(character);
            backslashes = 0;
        }

        return quoted.Append('\\', backslashes * 2).Append('"').ToString();
    }

    // the child's input is closed (nothing it reads is the owner's) and what it writes is logged, so that none of it reaches a stream of ours.
    private void Capture(Process process, string name)
    {
        process.StandardInput.Close();
        process.OutputDataReceived += (_, line) => LogChildOutput(name, line.Data);
        process.ErrorDataReceived += (_, line) => LogChildOutput(name, line.Data);
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
    }

    private void LogChildOutput(string name, string? line)
    {
        if (line is not null && Logger.IsEnabled(LogLevel.Trace))
        {
            Logger.LogTrace("[{child}] {line}", name, line);
        }
    }

    // the start of a child process in the given mode: its environment is this process's, with dynamic PGO as the mode wants it (DynamicPgoFor).
    internal ProcessStartInfo CreateProcessStartInfo(string validPath, string args, string? mode)
    {
        var capture = Options.Value.Server.CaptureChildOutput;
        var info = new ProcessStartInfo
        {
            FileName = validPath,
            WorkingDirectory = FileSystem.Path.GetDirectoryName(validPath),
            Arguments = args,
            CreateNoWindow = true,
            UseShellExecute = false,

            RedirectStandardInput = capture,
            RedirectStandardOutput = capture,
            RedirectStandardError = capture,
        };
        DynamicPgoFor(info.Environment, mode);
        return info;
    }

    // the runtime setting that turns dynamic PGO on (1) or off (0) for a .NET process; COMPlus_TieredPGO is its older name.
    internal const string TieredPgoEnvironmentVariable = "DOTNET_TieredPGO";

    // says that the TieredPGO value in an environment is the platform's, set by DynamicPgoFor, and not the user's.
    internal const string PlatformTieredPgoEnvironmentVariable = "RDCORE_TIEREDPGO";

    // dynamic PGO recompiles a process's hot code at tier 1, instrumented first, on the runtime's own threads. That buys speed for code that runs long, but a
    // server of the platform spends its first seconds starting, and there the recompilation of its start-up code is the largest CPU cost: on two cores, first
    // diagnostics arrive seconds later with it on. So a server (no mode) starts with it off, and so do the servers it starts. The environment host and the
    // external host run a program's code for as long as it runs, and keep it on: they drop the platform's value they would inherit. A value the user set is
    // kept as it is.
    internal static void DynamicPgoFor(IDictionary<string, string?> environment, string? mode)
    {
        var platforms = environment.ContainsKey(PlatformTieredPgoEnvironmentVariable);
        if (!platforms && (environment.ContainsKey(TieredPgoEnvironmentVariable) || environment.ContainsKey("COMPlus_TieredPGO")))
        {
            return;
        }

        if (mode is null)
        {
            environment[TieredPgoEnvironmentVariable] = "0";
            environment[PlatformTieredPgoEnvironmentVariable] = "1";
        }
        else
        {
            environment.Remove(TieredPgoEnvironmentVariable);
            environment.Remove(PlatformTieredPgoEnvironmentVariable);
        }
    }
}
