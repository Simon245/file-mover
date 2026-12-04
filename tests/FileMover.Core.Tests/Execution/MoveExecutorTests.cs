using FileMover.Core.Execution;
using FileMover.Core.History;
using FileMover.Core.Planning;
using FileMover.Core.Tests.TestSupport;

namespace FileMover.Core.Tests.Execution;

// FR-MOVE-1 to FR-MOVE-3, FR-MOVE-5, FR-MOVE-6, FR-SUB-6, FR-UNDO-1, NFR-1
public sealed class MoveExecutorTests : IDisposable
{
    private readonly TempTree _tree = new();

    public void Dispose() => _tree.Dispose();

    private RunResult Execute(MovePlan plan, IProgress<MoveProgress>? progress = null, CancellationToken token = default) =>
        MoveExecutor.Execute(plan, _tree.Storage(), progress, token);

    private static ItemResult ResultFor(RunResult run, string sourceEnding) =>
        Assert.Single(run.Items, i => i.Item.SourcePath.EndsWith(sourceEnding, StringComparison.OrdinalIgnoreCase));

    [Fact]
    public void Execute_MovesVideosAndSubtitlesIntoRoot()
    {
        var video = _tree.AddFile(@"Movie\Movie.mkv", size: 100, seed: 3);
        _tree.AddFile(@"Movie\Subs\English.srt");

        var run = Execute(Workflow.Plan(_tree));

        Assert.False(File.Exists(video));
        Assert.False(File.Exists(_tree.PathOf(@"Movie\Subs\English.srt")));
        Assert.True(File.Exists(_tree.PathOf("Movie.mkv")));
        Assert.True(File.Exists(_tree.PathOf("Movie.srt")));
        Assert.Equal(100, new FileInfo(_tree.PathOf("Movie.mkv")).Length);
        Assert.Equal([ItemStatus.Moved, ItemStatus.MovedRenamed], run.Items.Select(i => i.Status));
        Assert.False(run.WasCancelled);
        Assert.Empty(run.Problems);
    }

    [Fact]
    public void Execute_ReportsPlannedSkipsAndExclusions()
    {
        _tree.AddFile("Dup.mkv", seed: 5);
        _tree.AddFile(@"Dup\Dup.mkv", seed: 5);
        _tree.AddFile(@"Movie\Sample\sample.mkv");

        var run = Execute(Workflow.Plan(_tree));

        Assert.Equal(ItemStatus.Skipped, ResultFor(run, @"Dup\Dup.mkv").Status);
        Assert.Equal("An identical file is already in the folder", ResultFor(run, @"Dup\Dup.mkv").Reason);
        Assert.Equal(ItemStatus.Excluded, ResultFor(run, "sample.mkv").Status);
        Assert.True(File.Exists(_tree.PathOf(@"Dup\Dup.mkv")), "Skipped files stay where they are");
    }

    [Fact]
    public void Execute_DestinationAppearedAfterPreview_RenameRule_NeverOverwrites()
    {
        _tree.AddFile(@"Movie\Movie.mkv", seed: 1);
        var plan = Workflow.Plan(_tree);
        var intruder = _tree.AddFile("Movie.mkv", seed: 9);
        var intruderBefore = File.ReadAllBytes(intruder);

        var run = Execute(plan);

        var result = Assert.Single(run.Items);
        Assert.Equal(ItemStatus.MovedRenamed, result.Status);
        Assert.Equal(_tree.PathOf("Movie (1).mkv"), result.DestinationPath);
        Assert.Equal(intruderBefore, File.ReadAllBytes(intruder));
    }

    [Fact]
    public void Execute_DestinationAppearedAfterPreview_SkipRule_LeavesFile()
    {
        var source = _tree.AddFile(@"Movie\Movie.mkv", seed: 1);
        var plan = Workflow.Plan(_tree, ClashRule.Skip);
        _tree.AddFile("Movie.mkv", seed: 9);

        var result = Assert.Single(Execute(plan).Items);

        Assert.Equal(ItemStatus.Skipped, result.Status);
        Assert.Contains("appeared in the folder after the preview", result.Reason, StringComparison.Ordinal);
        Assert.True(File.Exists(source));
    }

    [Fact]
    public void Execute_IdenticalFileAppearedAfterPreview_IsSkipped()
    {
        var source = _tree.AddFile(@"Movie\Movie.mkv", seed: 1);
        var plan = Workflow.Plan(_tree);
        _tree.AddFile("Movie.mkv", seed: 1);

        var result = Assert.Single(Execute(plan).Items);

        Assert.Equal(ItemStatus.Skipped, result.Status);
        Assert.True(File.Exists(source));
    }

    [Fact]
    public void Execute_VideoRenamedAtMoveTime_SubtitleFollows()
    {
        _tree.AddFile(@"Movie\Movie.mkv", seed: 1);
        _tree.AddFile(@"Movie\English.srt");
        var plan = Workflow.Plan(_tree);
        _tree.AddFile("Movie.mkv", seed: 9);

        var run = Execute(plan);

        Assert.Equal(_tree.PathOf("Movie (1).mkv"), run.Items[0].DestinationPath);
        Assert.Equal(_tree.PathOf("Movie (1).srt"), run.Items[1].DestinationPath);
        Assert.True(File.Exists(_tree.PathOf("Movie (1).srt")));
    }

    [Fact]
    public void Execute_LockedFile_SkippedAndRunCarriesOn()
    {
        var locked = _tree.AddFile(@"A\Locked.mkv");
        _tree.AddFile(@"A\Locked.srt");
        _tree.AddFile(@"B\Free.mkv");
        var plan = Workflow.Plan(_tree);

        RunResult run;
        using (_tree.Lock(@"A\Locked.mkv"))
        {
            run = Execute(plan);
        }

        var skipped = ResultFor(run, "Locked.mkv");
        Assert.Equal(ItemStatus.Skipped, skipped.Status);
        Assert.Equal("It is open in another program, so it was left where it is", skipped.Reason);
        Assert.True(File.Exists(locked));

        var subtitle = ResultFor(run, "Locked.srt");
        Assert.Equal(ItemStatus.Skipped, subtitle.Status);
        Assert.Equal("Its video was not moved", subtitle.Reason);
        Assert.True(File.Exists(_tree.PathOf(@"A\Locked.srt")));

        Assert.Equal(ItemStatus.Moved, ResultFor(run, "Free.mkv").Status);
        Assert.Equal(2, run.Problems.Count());
    }

    /// <summary>D21: a player or download tool can keep a file open while still letting Windows move it.</summary>
    [Fact]
    public void Execute_FileOpenButMovable_IsLeftAlone()
    {
        var playing = _tree.AddFile(@"A\Playing.mkv");
        _tree.AddFile(@"B\Free.mkv");
        var plan = Workflow.Plan(_tree);

        RunResult run;
        using (new FileStream(playing, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        {
            run = Execute(plan);
        }

        var result = ResultFor(run, "Playing.mkv");
        Assert.Equal(ItemStatus.Skipped, result.Status);
        Assert.Contains("open in another program", result.Reason, StringComparison.Ordinal);
        Assert.True(File.Exists(playing));
        Assert.Equal(ItemStatus.Moved, ResultFor(run, "Free.mkv").Status);
    }

    [Fact]
    public void Execute_DownloadStillBeingWritten_IsLeftAlone()
    {
        var downloading = _tree.AddFile(@"A\Downloading.mkv");
        var plan = Workflow.Plan(_tree);

        RunResult run;
        using (new FileStream(downloading, FileMode.Open, FileAccess.Write, FileShare.Read | FileShare.Delete))
        {
            run = Execute(plan);
        }

        Assert.Equal(ItemStatus.Skipped, Assert.Single(run.Items).Status);
        Assert.True(File.Exists(downloading));
    }

    [Fact]
    public void Execute_SubIdxPair_OneFileOpen_NeitherMoves()
    {
        _tree.AddFile(@"Movie\Movie.mkv");
        var sub = _tree.AddFile(@"Movie\vob.sub");
        var idx = _tree.AddFile(@"Movie\vob.idx");
        var plan = Workflow.Plan(_tree);

        RunResult run;
        using (_tree.Lock(@"Movie\vob.idx"))
        {
            run = Execute(plan);
        }

        Assert.Equal(ItemStatus.Skipped, run.Items[1].Status);
        Assert.Equal("'vob.idx' is open in another program, so it was left where it is", run.Items[1].Reason);
        Assert.True(File.Exists(sub));
        Assert.True(File.Exists(idx));
    }

    [Fact]
    public void IsOpenInAnotherProgram_ClosedFile_IsFalse()
    {
        var path = _tree.AddFile(@"A\Closed.mkv");

        Assert.False(MoveExecutor.IsOpenInAnotherProgram(path));
    }

    [Fact]
    public void Execute_AccessDenied_Fails()
    {
        var source = _tree.AddFile(@"A\Protected.mkv");
        var plan = Workflow.Plan(_tree);
        _tree.DenyDelete(@"A\Protected.mkv");

        var result = Assert.Single(Execute(plan).Items);

        Assert.Equal(ItemStatus.Failed, result.Status);
        Assert.Equal("Access was denied", result.Reason);
        Assert.True(File.Exists(source));
    }

    [Fact]
    public void Execute_SourceDeletedAfterPreview_Fails()
    {
        var source = _tree.AddFile(@"A\Gone.mkv");
        var plan = Workflow.Plan(_tree);
        File.Delete(source);

        var result = Assert.Single(Execute(plan).Items);

        Assert.Equal(ItemStatus.Failed, result.Status);
        Assert.Contains("no longer exists", result.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void Execute_SubIdxPair_SecondFileCantMove_FirstIsPutBack()
    {
        _tree.AddFile(@"Movie\Movie.mkv");
        var sub = _tree.AddFile(@"Movie\vob.sub");
        var idx = _tree.AddFile(@"Movie\vob.idx");
        var plan = Workflow.Plan(_tree);

        // The open-file check (D21) would catch the lock before anything moves. Turn it off to simulate a file
        // being locked in the moment between the check and the move, so the .idx move itself fails.
        RunResult run;
        using (_tree.Lock(@"Movie\vob.idx"))
        {
            run = MoveExecutor.Execute(plan, _tree.Storage(), isOpenInAnotherProgram: _ => false);
        }

        Assert.Equal(ItemStatus.Failed, run.Items[1].Status);
        Assert.True(File.Exists(sub));
        Assert.True(File.Exists(idx));
        Assert.False(File.Exists(_tree.PathOf("Movie.sub")));
        Assert.Single(RunHistory.GetLatest(_tree.Storage())!.Moves); // Only the video.
    }

    [Fact]
    public void Execute_Cancelled_StopsAfterCurrentFile_RestUntouched()
    {
        _tree.AddFile(@"A\A.mkv");
        _tree.AddFile(@"B\B.mkv");
        _tree.AddFile(@"C\C.mkv");
        var plan = Workflow.Plan(_tree);
        using var cts = new CancellationTokenSource();
        var progress = new CallbackProgress<MoveProgress>(_ => cts.Cancel());

        var run = Execute(plan, progress, cts.Token);

        Assert.True(run.WasCancelled);
        Assert.Equal([ItemStatus.Moved, ItemStatus.NotRun, ItemStatus.NotRun], run.Items.Select(i => i.Status));
        Assert.True(File.Exists(_tree.PathOf("A.mkv")));
        Assert.True(File.Exists(_tree.PathOf(@"B\B.mkv")));
        Assert.True(File.Exists(_tree.PathOf(@"C\C.mkv")));
    }

    [Fact]
    public void Execute_ReportsProgress()
    {
        _tree.AddFile(@"A\A.mkv");
        _tree.AddFile(@"A\A.srt");
        _tree.AddFile(@"B\sample.mkv");
        var progress = new RecordingProgress<MoveProgress>();

        _ = Execute(Workflow.Plan(_tree), progress);

        Assert.Equal([(1, 2), (2, 2)], progress.Reports.Select(p => (p.Completed, p.Total)));
    }

    [Fact]
    public void Execute_WritesRunRecordOfEveryMove()
    {
        _tree.AddFile(@"Movie\Movie.mkv", size: 40);
        _tree.AddFile(@"Movie\Movie.srt", size: 10);

        var run = Execute(Workflow.Plan(_tree));

        var record = RunHistory.GetLatest(_tree.Storage());
        Assert.NotNull(record);
        Assert.Equal(run.RunId, record.Id);
        Assert.Equal(_tree.Root, record.RootPath);
        Assert.True(record.CanUndo);
        Assert.Equal(
            [(_tree.PathOf(@"Movie\Movie.mkv"), _tree.PathOf("Movie.mkv"), 40L), (_tree.PathOf(@"Movie\Movie.srt"), _tree.PathOf("Movie.srt"), 10L)],
            record.Moves.Select(m => (m.Source, m.Destination, m.SizeBytes)));
    }

    [Fact]
    public void Execute_WritesReadableLog()
    {
        _tree.AddFile(@"Movie\Movie.mkv");
        _tree.AddFile(@"Movie\Sample\sample.mkv");

        var run = Execute(Workflow.Plan(_tree));

        Assert.NotNull(run.LogPath);
        var log = File.ReadAllText(run.LogPath);
        Assert.Contains("[Moved]", log, StringComparison.Ordinal);
        Assert.Contains("[Excluded]", log, StringComparison.Ordinal);
        Assert.Contains("In excluded folder 'Sample'", log, StringComparison.Ordinal);
    }

    [Fact]
    public void Execute_NothingToMove_LeavesNoRecord()
    {
        _tree.AddFile("Dup.mkv", seed: 5);
        _tree.AddFile(@"Dup\Dup.mkv", seed: 5);

        var run = Execute(Workflow.Plan(_tree));

        Assert.Null(run.RunId);
        Assert.Null(RunHistory.GetLatest(_tree.Storage()));
        Assert.False(Directory.Exists(_tree.Storage().RunsFolder) && Directory.EnumerateFiles(_tree.Storage().RunsFolder).Any());
        Assert.NotNull(run.LogPath); // The run is still logged.
    }

    [Fact]
    public void Execute_NothingToMove_PreviousRunCanStillBeUndone()
    {
        _tree.AddFile(@"A\First.mkv");
        var first = Workflow.Move(_tree);
        _tree.AddFile("Dup.mkv", seed: 5);
        _tree.AddFile(@"Dup\Dup.mkv", seed: 5);

        _ = Workflow.Move(_tree);

        var latest = RunHistory.GetLatest(_tree.Storage());
        Assert.NotNull(latest);
        Assert.Equal(first.RunId, latest.Id);
        Assert.True(latest.CanUndo);
    }

    [Fact]
    public void GetLatest_PassesOverOldEmptyRecords()
    {
        var clock = new ManualClock();
        _tree.AddFile(@"A\First.mkv");
        var first = Workflow.Move(_tree, clock: clock);
        clock.Advance(TimeSpan.FromMinutes(1));
        var runs = _tree.Storage().RunsFolder;
        File.WriteAllText(
            Path.Combine(runs, "20261204-100100-000.jsonl"),
            $"{{\"kind\":\"run\",\"schemaVersion\":1,\"id\":\"20261204-100100-000\",\"rootPath\":\"x\",\"at\":\"2026-12-04T10:01:00+00:00\"}}{Environment.NewLine}");

        Assert.Equal(first.RunId, RunHistory.GetLatest(_tree.Storage())!.Id);
    }

    [Fact]
    public void Execute_NeverChangesAnExistingFileInRoot()
    {
        _tree.AddFile("a.mkv", seed: 1);
        _tree.AddFile("a (1).mkv", seed: 2);
        _tree.AddFile("a.srt", seed: 3);
        _tree.AddFile(@"X\a.mkv", seed: 4);
        _tree.AddFile(@"X\a.srt", seed: 5);
        _tree.AddFile(@"Y\a.mkv", seed: 6);
        var before = _tree.Snapshot().Where(kv => !kv.Key.Contains('\\', StringComparison.Ordinal)).ToList();

        _ = Execute(Workflow.Plan(_tree));

        var after = _tree.Snapshot();
        Assert.All(before, kv => Assert.Equal(kv.Value, after[kv.Key]));
        // 3 existing + a (2).mkv, a (2).srt, a (3).mkv
        Assert.Equal(6, after.Count(kv => !kv.Key.Contains('\\', StringComparison.Ordinal) && kv.Value != "<dir>"));
    }

    private sealed class CallbackProgress<T>(Action<T> callback) : IProgress<T>
    {
        public void Report(T value) => callback(value);
    }
}
