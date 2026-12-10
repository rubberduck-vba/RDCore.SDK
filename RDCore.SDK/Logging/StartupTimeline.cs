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

    private static readonly string? _folder = Environment.GetEnvironmentVariable(Variable) is { Length: > 0 } folder ? folder : null;
    private static readonly Lock _gate = new();
    private static StreamWriter? _writer;
    private static long _processStart;
    private static bool _failed;

    /// <summary>
    /// Whether the start of this process is measured: <see cref="Variable"/> names a folder.
    /// </summary>
    public static bool IsEnabled => _folder is not null;

    /// <summary>
    /// Writes a milestone of this process's start, when the start is measured (<see cref="IsEnabled"/>).
    /// </summary>
    /// <remarks>
    /// Safe on any thread. A file that cannot be written ends the measurement of this process, and nothing is thrown: the measurement never stops what it
    /// measures.
    /// </remarks>
    /// <param name="milestone">What the process has reached, as the timeline shows it: <c>host built</c>, <c>child ParseServer: Ready</c>.</param>
    public static void Mark(string milestone)
    {
        if (_folder is null)
        {
            return;
        }

        Write(milestone, Stopwatch.GetTimestamp());
    }

    private static void Write(string milestone, long now)
    {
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

    private static StreamWriter Open(long now)
    {
        using var process = Process.GetCurrentProcess();
        // the two clocks are read back to back: the process start, on the wall clock, is as far before now on the monotonic clock.
        var sinceStart = DateTime.UtcNow - process.StartTime.ToUniversalTime();
        _processStart = now - (long)(sinceStart.TotalSeconds * Stopwatch.Frequency);

        _ = Directory.CreateDirectory(_folder!);
        var name = process.ProcessName;
        var writer = new StreamWriter(Path.Combine(_folder!, $"{name}-{Environment.ProcessId}.tsv"), append: false) { AutoFlush = true };
        writer.WriteLine(string.Join('\t',
            "#",
            name,
            Environment.ProcessId.ToString(CultureInfo.InvariantCulture),
            _processStart.ToString(CultureInfo.InvariantCulture),
            Stopwatch.Frequency.ToString(CultureInfo.InvariantCulture),
            Environment.CommandLine.Replace('\t', ' ')));
        return writer;
    }
}
