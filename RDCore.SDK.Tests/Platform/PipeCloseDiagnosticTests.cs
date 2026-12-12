using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text;

namespace RDCore.SDK.Tests.Platform;

// TEMPORARY diagnostic for the macOS close of a pipe whose write waits: it always fails, and its message is the log. Not for merging.
[TestClass]
public sealed class PipeCloseDiagnosticTests
{
    [DllImport("libc", SetLastError = true)]
    private static extern int fcntl(int fd, int cmd);

    private static string Flags(PipeStream pipe)
    {
        if (OperatingSystem.IsWindows())
        {
            return "n/a";
        }

        try
        {
            var fd = (int)pipe.SafePipeHandle.DangerousGetHandle();
            var flags = fcntl(fd, 3);
            var nonBlocking = OperatingSystem.IsMacOS() ? 0x0004 : 0x0800;
            return $"fd={fd} nonblock={(flags & nonBlocking) != 0}";
        }
        catch (Exception e)
        {
            return e.GetType().Name;
        }
    }

    private static Thread Run(Action action, Action<string> done)
    {
        var thread = new Thread(() =>
        {
            var watch = Stopwatch.StartNew();
            try
            {
                action();
                done($"returned after {watch.ElapsedMilliseconds} ms");
            }
            catch (Exception e)
            {
                done($"{e.GetType().Name} after {watch.ElapsedMilliseconds} ms: {e.Message}");
            }
        }) { IsBackground = true };
        thread.Start();
        return thread;
    }

    private static void Case(StringBuilder log, string name, PipeStream waiting, PipeStream other, bool write)
    {
        log.AppendLine($"[{name}] after connect: {Flags(waiting)}");
        string? ended = null;
        var io = Run(() =>
        {
            if (write)
            {
                waiting.Write(new byte[4 * 1024 * 1024]);
            }
            else
            {
                _ = waiting.Read(new byte[16]);
            }
        }, result => ended = result);
        Thread.Sleep(500);
        log.AppendLine($"[{name}] waiting after 500 ms: {io.IsAlive} ({ended}); {Flags(waiting)}");
        string? disposed = null;
        var disposing = Run(waiting.Dispose, result => disposed = result);
        log.AppendLine($"[{name}] Dispose ended within 2 s: {disposing.Join(2000)} ({disposed})");
        log.AppendLine($"[{name}] I/O ended within 2 s of Dispose: {io.Join(2000)} ({ended})");
        other.Dispose();
        log.AppendLine($"[{name}] I/O ended within 2 s of the other end's Dispose: {io.Join(2000)} ({ended}); Dispose: {disposing.Join(2000)} ({disposed})");
    }

    [TestMethod]
    [Timeout(120_000)]
    public void PipeClose_Diagnostic()
    {
        var log = new StringBuilder($"{RuntimeInformation.OSDescription} {RuntimeInformation.FrameworkDescription}\n");
        Cases(log, "sync", PipeOptions.CurrentUserOnly);
        Cases(log, "async", PipeOptions.CurrentUserOnly | PipeOptions.Asynchronous);
        Assert.Fail("DIAG\n" + log);
    }

    private static void Cases(StringBuilder log, string kind, PipeOptions options)
    {
        var name = "rdc-diag-" + Guid.NewGuid().ToString("N")[..8];

        // as CallChannel.ListenAsync and CallChannel.Connect open them.
        var serverIn = new NamedPipeServerStream(name + ".In", PipeDirection.In, 1, PipeTransmissionMode.Byte, options, 64 * 1024, 0);
        var serverOut = new NamedPipeServerStream(name + ".Out", PipeDirection.Out, 1, PipeTransmissionMode.Byte, options, 0, 64 * 1024);
        var clientOut = new NamedPipeClientStream(".", name + ".In", PipeDirection.Out, options);
        var clientIn = new NamedPipeClientStream(".", name + ".Out", PipeDirection.In, options);
        var accepted = Run(() =>
        {
            serverIn.WaitForConnection();
            serverOut.WaitForConnection();
        }, _ => { });
        clientOut.Connect(5000);
        clientIn.Connect(5000);
        log.AppendLine($"accepted: {accepted.Join(5000)}");

        // the calling end writes to a serving end that never reads; the serving end answers a calling end that never reads; the calling end reads
        // from a serving end that never writes.
        Case(log, kind + " client write", clientOut, serverIn, write: true);
        Case(log, kind + " server write", serverOut, clientIn, write: true);

        var name2 = "rdc-diag-" + Guid.NewGuid().ToString("N")[..8];
        var serverOut2 = new NamedPipeServerStream(name2 + ".Out", PipeDirection.Out, 1, PipeTransmissionMode.Byte, options, 0, 64 * 1024);
        var clientIn2 = new NamedPipeClientStream(".", name2 + ".Out", PipeDirection.In, options);
        var accepted2 = Run(serverOut2.WaitForConnection, _ => { });
        clientIn2.Connect(5000);
        log.AppendLine($"accepted 2: {accepted2.Join(5000)}");
        Case(log, kind + " client read", clientIn2, serverOut2, write: false);

    }
}
