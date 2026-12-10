using System.Diagnostics;
using System.Globalization;
using System.Runtime;

namespace RDCore.SDK.Logging;

/// <summary>
/// The milestones a process of the platform passes as it starts, written to a file when the start of the platform is measured.
/// </summary>
/// <remarks>
/// <para>
/// A start is measured when the <see cref="Variable"/> environment variable names a folder. Each process then writes its milestones to a file of its own in
/// that folder, <c>&lt;process name&gt;-&lt;process id&gt;.tsv</c>, and the processes it starts inherit the variable. With the variable unset,
/// <see cref="Mark"/> writes nothing and costs one field read.
/// </para>
/// <para>
/// The file opens with one line that starts with <c>#</c> and names the process, its id, its command line, and when it started on the monotonic clock
/// (<see cref="Stopwatch.GetTimestamp"/>, in ticks of <see cref="Stopwatch.Frequency"/>). That clock is the same in every process of the machine, so the
/// files of a chain of processes lay out on one axis. Each line after it is one milestone, tab-separated:
/// </para>
/// <list type="table">
/// <listheader><term>Column</term><description>Value</description></listheader>
/// <item><term>timestamp</term><description>The monotonic clock, in ticks of <see cref="Stopwatch.Frequency"/>.</description></item>
/// <item><term>ms</term><description>Milliseconds since the process started.</description></item>
/// <item><term>milestone</term><description>What <see cref="Mark"/> was given.</description></item>
/// <item><term>jitMethods</term><description>Methods the process has compiled just in time (<see cref="System.Runtime.JitInfo.GetCompiledMethodCount"/>).</description></item>
/// <item><term>jitMs</term><description>Milliseconds the process has spent compiling them (<see cref="System.Runtime.JitInfo.GetCompilationTime"/>).</description></item>
/// <item><term>allocatedKB</term><description>Kilobytes the process has allocated (<see cref="GC.GetTotalAllocatedBytes"/>).</description></item>
/// <item><term>assemblies</term><description>Assemblies loaded in the process.</description></item>
/// <item><term>thread</term><description>The managed id of the thread that marked it.</description></item>
/// </list>
/// <para>
/// The process start is read from the operating system (<see cref="Process.StartTime"/>), on the wall clock, and placed on the monotonic clock by the
/// distance between the two clocks when the first milestone is marked.
/// </para>
/// </remarks>
public static class StartupTimeline
{
    /// <summary>
    /// The environment variable that names the folder the milestones are written to: <c>RDCORE_STARTUP_TIMELINE</c>.
    /// </summary>
    public const string Variable = "RDCORE_STARTUP_TIMELINE";

    private static readonly StartupTimelineFile? _file = Environment.GetEnvironmentVariable(Variable) is { Length: > 0 } folder ? new(folder) : null;

    /// <summary>
    /// Whether the start of this process is measured: <see cref="Variable"/> names a folder.
    /// </summary>
    public static bool IsEnabled => _file is not null;

    /// <summary>
    /// Writes a milestone of this process's start, when the start is measured (<see cref="IsEnabled"/>).
    /// </summary>
    /// <remarks>
    /// Safe on any thread. A file that cannot be written ends the measurement of this process, and nothing is thrown: the measurement never stops what it
    /// measures.
    /// </remarks>
    /// <param name="milestone">What the process has reached, as the timeline shows it: <c>host built</c>, <c>child ParseServer: Ready</c>.</param>
    public static void Mark(string milestone) => _file?.Mark(milestone);
}

// the file one process writes its milestones to, opened as the first one is marked.
internal sealed class StartupTimelineFile(string folder) : IDisposable
{
    private readonly Lock _gate = new();
    private StreamWriter? _writer;
    private long _processStart;
    private bool _failed;

    /// <summary>
    /// The file: <c>&lt;process name&gt;-&lt;process id&gt;.tsv</c> in the folder.
    /// </summary>
    public string FilePath { get; } = Path.Combine(folder, $"{ProcessName()}-{Environment.ProcessId}.tsv");

    private static string ProcessName()
    {
        using var process = Process.GetCurrentProcess();
        return process.ProcessName;
    }

    public void Mark(string milestone)
    {
        var now = Stopwatch.GetTimestamp();
        lock (_gate)
        {
            if (_failed)
            {
                return;
            }

            try
            {
                _writer ??= Open(now);
                var ms = (now - _processStart) * 1000.0 / Stopwatch.Frequency;
                _writer.WriteLine(string.Join('\t',
                    now.ToString(CultureInfo.InvariantCulture),
                    ms.ToString("F1", CultureInfo.InvariantCulture),
                    milestone.Replace('\t', ' '),
                    JitInfo.GetCompiledMethodCount().ToString(CultureInfo.InvariantCulture),
                    JitInfo.GetCompilationTime().TotalMilliseconds.ToString("F1", CultureInfo.InvariantCulture),
                    (GC.GetTotalAllocatedBytes() / 1024).ToString(CultureInfo.InvariantCulture),
                    AppDomain.CurrentDomain.GetAssemblies().Length.ToString(CultureInfo.InvariantCulture),
                    Environment.CurrentManagedThreadId.ToString(CultureInfo.InvariantCulture)));
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException or NotSupportedException)
            {
                _failed = true;
            }
        }
    }

    private StreamWriter Open(long now)
    {
        using var process = Process.GetCurrentProcess();
        // the two clocks are read back to back: the process start, on the wall clock, is as far before now on the monotonic clock.
        var sinceStart = DateTime.UtcNow - process.StartTime.ToUniversalTime();
        _processStart = now - (long)(sinceStart.TotalSeconds * Stopwatch.Frequency);

        _ = Directory.CreateDirectory(folder);
        // shared for reading: a timeline is read while the platform that writes it is still running.
        var stream = new FileStream(FilePath, FileMode.Create, FileAccess.Write, FileShare.Read | FileShare.Delete);
        var writer = new StreamWriter(stream) { AutoFlush = true };
        writer.WriteLine(string.Join('\t',
            "#",
            process.ProcessName,
            Environment.ProcessId.ToString(CultureInfo.InvariantCulture),
            _processStart.ToString(CultureInfo.InvariantCulture),
            Stopwatch.Frequency.ToString(CultureInfo.InvariantCulture),
            Environment.CommandLine.Replace('\t', ' ')));
        return writer;
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _writer?.Dispose();
            _writer = null;
            _failed = true;
        }
    }
}
