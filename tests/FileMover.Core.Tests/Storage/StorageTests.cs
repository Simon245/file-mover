using FileMover.Core.Storage;
using FileMover.Core.Tests.TestSupport;

namespace FileMover.Core.Tests.Storage;

// FR-SET-4, D8
public sealed class StorageTests : IDisposable
{
    private readonly TempTree _tree = new();

    public void Dispose() => _tree.Dispose();

    [Fact]
    public void Logs_OnlyTheNewest50AreKept()
    {
        var clock = new ManualClock();
        var storage = _tree.Storage(clock);
        var paths = new List<string>();

        for (var i = 0; i < 55; i++)
        {
            paths.Add(OperationLog.Write(storage, "run", [$"log {i}"])!);
            clock.Advance(TimeSpan.FromSeconds(1));
        }

        var remaining = Directory.GetFiles(storage.LogsFolder).Order(StringComparer.Ordinal).ToList();
        Assert.Equal(AppStorage.MaxLogs, remaining.Count);
        Assert.Equal(paths.Skip(5), remaining);
    }

    [Fact]
    public void Logs_SameMoment_GetDistinctNames()
    {
        var storage = _tree.Storage(new ManualClock());

        var first = OperationLog.Write(storage, "run", ["a"]);
        var second = OperationLog.Write(storage, "run", ["b"]);

        Assert.NotEqual(first, second);
        Assert.Equal("a", File.ReadAllText(first!).Trim());
    }

    [Fact]
    public void RunRecords_OnlyTheNewest50AreKept()
    {
        var clock = new ManualClock();
        for (var i = 0; i < 52; i++)
        {
            _tree.AddFile($@"F{i}\v{i}.mkv");
            _ = Workflow.Move(_tree, clock: clock);
            clock.Advance(TimeSpan.FromSeconds(1));
        }

        Assert.Equal(AppStorage.MaxRunRecords, Directory.GetFiles(_tree.Storage().RunsFolder).Length);
    }

    [Fact]
    public void ForCurrentUser_IsInAppData()
    {
        var expected = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "FileMover");

        Assert.Equal(expected, AppStorage.ForCurrentUser().Folder);
    }
}
