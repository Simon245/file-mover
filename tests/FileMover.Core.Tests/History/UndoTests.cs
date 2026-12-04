using FileMover.Core.Cleanup;
using FileMover.Core.History;
using FileMover.Core.Scanning;
using FileMover.Core.Tests.TestSupport;

namespace FileMover.Core.Tests.History;

// FR-UNDO-1 to FR-UNDO-3, D16
public sealed class UndoTests : IDisposable
{
    private readonly TempTree _tree = new();
    private readonly ManualClock _clock = new();

    public void Dispose() => _tree.Dispose();

    private void BuildTypicalFolder()
    {
        _tree.AddFile("Existing.mkv", seed: 1);
        _tree.AddFile(@"Movie\Movie.mkv", size: 64, seed: 2);
        _tree.AddFile(@"Movie\Subs\English.srt", seed: 3);
        _tree.AddFile(@"Movie\Movie.nfo", seed: 4);
        _tree.AddFile(@"Show\Ep01.mkv", seed: 5);
        _tree.AddFile(@"Show\Ep01.en.srt", seed: 6);
        _tree.AddFile(@"Other\Existing.mkv", seed: 7);
    }

    private UndoResult Undo() => UndoService.UndoLatest(_tree.Storage(_clock));

    [Fact]
    public void Undo_PutsTheTreeBackExactly()
    {
        BuildTypicalFolder();
        var before = _tree.Snapshot();
        var run = Workflow.Move(_tree, clock: _clock);
        Assert.NotEqual(before, _tree.Snapshot());

        var undo = Undo();

        Assert.Equal(before, _tree.Snapshot());
        Assert.Equal(run.RunId, undo.RunId);
        Assert.All(undo.Items, i => Assert.Equal(UndoStatus.Restored, i.Status));
        Assert.Equal(5, undo.Count(UndoStatus.Restored));
    }

    [Fact]
    public void Undo_AfterCleanup_RecreatesFoldersAndRestoresVideos()
    {
        BuildTypicalFolder();
        _ = Workflow.Move(_tree, clock: _clock);
        var cleanup = CleanupPlanner.CreatePlan(_tree.Root, ScanOptions.Default);
        _ = CleanupExecutor.Execute(cleanup, cleanup.Folders, _tree.RecycleBin(), _tree.Storage(_clock));
        Assert.False(Directory.Exists(_tree.PathOf("Movie")));

        var undo = Undo();

        Assert.All(undo.Items, i => Assert.Equal(UndoStatus.Restored, i.Status));
        Assert.True(File.Exists(_tree.PathOf(@"Movie\Movie.mkv")));
        Assert.True(File.Exists(_tree.PathOf(@"Movie\Subs\English.srt")));
        Assert.False(File.Exists(_tree.PathOf(@"Movie\Movie.nfo")), "Other files stay in the Recycle Bin (D16)");
    }

    [Fact]
    public void Undo_SkipsFilesThatChangedDisappearedOrWhoseOriginalPlaceIsTaken()
    {
        _tree.AddFile(@"A\Changed.mkv");
        _tree.AddFile(@"B\Gone.mkv");
        _tree.AddFile(@"C\Blocked.mkv");
        _tree.AddFile(@"D\Fine.mkv");
        _ = Workflow.Move(_tree, clock: _clock);

        File.AppendAllText(_tree.PathOf("Changed.mkv"), "edited");
        File.Delete(_tree.PathOf("Gone.mkv"));
        _tree.AddFile(@"C\Blocked.mkv", seed: 99);

        var undo = Undo();

        string? ReasonFor(string name) => Assert.Single(undo.Items, i => i.Move.Destination.EndsWith(name, StringComparison.Ordinal)).Reason;
        Assert.Equal("It has changed since it was moved", ReasonFor("Changed.mkv"));
        Assert.Equal("It is no longer in the folder", ReasonFor("Gone.mkv"));
        Assert.Equal("Something else is now at its original location", ReasonFor("Blocked.mkv"));
        Assert.Equal(3, undo.Count(UndoStatus.Skipped));
        Assert.Equal(1, undo.Count(UndoStatus.Restored));
        Assert.True(File.Exists(_tree.PathOf("Changed.mkv")), "A changed file is left where it is");
        Assert.True(File.Exists(_tree.PathOf("Blocked.mkv")), "Nothing is overwritten");
        Assert.True(File.Exists(_tree.PathOf(@"D\Fine.mkv")));
    }

    [Fact]
    public void Undo_OnlyOnce()
    {
        _tree.AddFile(@"A\A.mkv");
        _ = Workflow.Move(_tree, clock: _clock);

        _ = Undo();

        Assert.False(RunHistory.GetLatest(_tree.Storage())!.CanUndo);
        Assert.Throws<InvalidOperationException>(Undo);
    }

    [Fact]
    public void Undo_OnlyTheMostRecentRun()
    {
        _tree.AddFile(@"A\First.mkv");
        _ = Workflow.Move(_tree, clock: _clock);
        _clock.Advance(TimeSpan.FromMinutes(1));
        _tree.AddFile(@"B\Second.mkv");
        _ = Workflow.Move(_tree, clock: _clock);

        _ = Undo();

        Assert.True(File.Exists(_tree.PathOf(@"B\Second.mkv")));
        Assert.True(File.Exists(_tree.PathOf("First.mkv")), "The older run is not undone");
        Assert.Throws<InvalidOperationException>(Undo);
    }

    [Fact]
    public void Undo_RunsInSameMillisecond_LatestIsStillTheNewest()
    {
        _tree.AddFile(@"A\First.mkv");
        _ = Workflow.Move(_tree, clock: _clock);
        _tree.AddFile(@"B\Second.mkv");
        var second = Workflow.Move(_tree, clock: _clock);

        Assert.Equal(second.RunId, RunHistory.GetLatest(_tree.Storage())!.Id);
    }

    [Fact]
    public void Undo_NothingToUndo_Throws()
    {
        Assert.Throws<InvalidOperationException>(Undo);
    }

    [Fact]
    public void Undo_WritesLog()
    {
        _tree.AddFile(@"A\A.mkv");
        _ = Workflow.Move(_tree, clock: _clock);

        var undo = Undo();

        Assert.NotNull(undo.LogPath);
        Assert.Contains("[Restored]", File.ReadAllText(undo.LogPath), StringComparison.Ordinal);
    }

    [Fact]
    public void RunRecord_SurvivesHalfWrittenLastLine()
    {
        _tree.AddFile(@"A\A.mkv");
        _ = Workflow.Move(_tree, clock: _clock);
        var record = RunHistory.GetLatest(_tree.Storage())!;
        File.AppendAllText(record.FilePath, "{\"kind\":\"mo");

        var reread = RunHistory.GetLatest(_tree.Storage());

        Assert.NotNull(reread);
        Assert.Single(reread.Moves);
        Assert.True(reread.CanUndo);
    }
}
