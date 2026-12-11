using RDCore.SDK.Logging;
using System.Diagnostics;
using System.Globalization;

namespace RDCore.Tests.Logging;

[TestClass]
public sealed class StartupTimelineFileTests
{
    private string _folder = default!;

    [TestInitialize]
    public void CreateFolder() => _folder = Path.Combine(Path.GetTempPath(), $"rdcore-timeline-{Guid.NewGuid():N}");

    [TestCleanup]
    public void DeleteFolder()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    [TestMethod]
    public void Mark_WritesTheProcessThenEachMilestoneInOrder_OnTheMonotonicClock()
    {
        string[] lines;
        using (var file = new StartupTimelineFile(_folder))
        {
            file.Mark("first");
            file.Mark("second\twith a tab");
            // read while the file is still open for writing, as a running platform's timeline is read.
            using var reader = new StreamReader(new FileStream(file.FilePath!, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
            lines = reader.ReadToEnd().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
        }

        Assert.HasCount(3, lines);

        // the process: its id, its start on the monotonic clock, and the clock's frequency.
        var process = lines[0].Split('\t');
        Assert.AreEqual("#", process[0]);
        Assert.AreEqual(Environment.ProcessId.ToString(CultureInfo.InvariantCulture), process[2]);
        Assert.AreEqual(Stopwatch.Frequency.ToString(CultureInfo.InvariantCulture), process[4]);
        var start = long.Parse(process[3], CultureInfo.InvariantCulture);

        var first = lines[1].Split('\t');
        var second = lines[2].Split('\t');
        Assert.HasCount(8, first);
        Assert.HasCount(8, second);
        Assert.AreEqual("first", first[2]);
        Assert.AreEqual("second with a tab", second[2]);

        // each milestone is after the process started, and after the one marked before it.
        var firstAt = long.Parse(first[0], CultureInfo.InvariantCulture);
        var secondAt = long.Parse(second[0], CultureInfo.InvariantCulture);
        Assert.IsGreaterThan(start, firstAt);
        Assert.IsGreaterThanOrEqualTo(firstAt, secondAt);
        Assert.IsGreaterThan(0.0, double.Parse(first[1], CultureInfo.InvariantCulture));
    }

    [TestMethod]
    public void Mark_IntoAFolderThatCannotBeMade_ThrowsNothingAndWritesNothing()
    {
        // a file where the folder would be: the folder cannot be made.
        File.WriteAllText(_folder, string.Empty);
        try
        {
            using var file = new StartupTimelineFile(_folder);
            file.Mark("first");
            file.Mark("second");

            // the file is named once the folder is made: none was opened.
            Assert.IsNull(file.FilePath);
        }
        finally
        {
            File.Delete(_folder);
        }
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow("   ")]
    public void For_NoFolderOrABlankOne_IsNoFile(string? folder)
    {
        // a blank folder is a valid path on Linux: taken as one, it would write the timeline into a folder named by spaces.
        Assert.IsNull(StartupTimelineFile.For(folder));
    }
}
