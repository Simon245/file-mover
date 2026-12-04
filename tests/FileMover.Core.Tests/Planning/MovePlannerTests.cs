using FileMover.Core.Execution;
using FileMover.Core.Planning;
using FileMover.Core.Scanning;
using FileMover.Core.Subtitles;
using FileMover.Core.Tests.TestSupport;

namespace FileMover.Core.Tests.Planning;

// FR-PLAN-1 to FR-PLAN-4, FR-PLAN-6, FR-SUB-4, FR-SUB-6
public sealed class MovePlannerTests : IDisposable
{
    private readonly TempTree _tree = new();

    public void Dispose() => _tree.Dispose();

    private MovePlan Plan(
        ClashRule rule = ClashRule.Rename,
        ScanOptions? options = null,
        Func<ScanResult, IEnumerable<SubtitleSelection>>? select = null)
    {
        var scan = FolderScanner.Scan(_tree.Root, options ?? ScanOptions.Default);
        return MovePlanner.CreatePlan(scan, rule, select?.Invoke(scan));
    }

    private string Root(string name) => _tree.PathOf(name);

    private static PlanItem ItemFor(MovePlan plan, string sourceEnding) =>
        Assert.Single(plan.Items, i => i.SourcePath.EndsWith(sourceEnding, StringComparison.OrdinalIgnoreCase));

    private MovePlan PlanUnticked(params string[] untickedRelative)
    {
        var scan = FolderScanner.Scan(_tree.Root, ScanOptions.Default);
        return MovePlanner.CreatePlan(scan, ClashRule.Rename, untickedVideos: untickedRelative.Select(_tree.PathOf));
    }

    // ---- Unticked items (FR-PLAN-5) ----

    [Fact]
    public void Unticked_VideoAndItsSubtitleStay()
    {
        _tree.AddFile(@"Movie\Movie.mkv");
        _tree.AddFile(@"Movie\Movie.srt");

        var plan = PlanUnticked(@"Movie\Movie.mkv");

        var video = ItemFor(plan, "Movie.mkv");
        Assert.Equal(PlanOutcome.SkipUnticked, video.Outcome);
        Assert.Null(video.DestinationPath);
        Assert.True(video.IsSkipped);
        Assert.Equal(PlanOutcome.SkipVideoNotMoved, ItemFor(plan, "Movie.srt").Outcome);
        Assert.Equal(0, plan.Summary.ItemsToMove);
        Assert.Equal(2, plan.Summary.ItemsSkipped);
    }

    [Fact]
    public void Unticked_FreesItsNameForAnotherVideo()
    {
        _tree.AddFile(@"A\Movie.mkv", seed: 1);
        _tree.AddFile(@"B\Movie.mkv", seed: 2);

        var plan = PlanUnticked(@"A\Movie.mkv");

        var b = ItemFor(plan, @"B\Movie.mkv");
        Assert.Equal(PlanOutcome.Move, b.Outcome);
        Assert.Equal(Root("Movie.mkv"), b.DestinationPath);
    }

    [Fact]
    public void Unticked_PathNotInScan_IsIgnored()
    {
        _tree.AddFile(@"Movie\Movie.mkv");

        var plan = PlanUnticked(@"Gone\Gone.mkv");

        Assert.Equal(PlanOutcome.Move, Assert.Single(plan.Items).Outcome);
    }

    [Fact]
    public void Unticked_IsNotMovedByTheExecutor()
    {
        _tree.AddFile(@"Movie\Movie.mkv");
        _tree.AddFile(@"Other\Other.mkv");

        var run = MoveExecutor.Execute(PlanUnticked(@"Movie\Movie.mkv"), _tree.Storage());

        Assert.True(File.Exists(_tree.PathOf(@"Movie\Movie.mkv")));
        Assert.True(File.Exists(Root("Other.mkv")));
        Assert.Equal(ItemStatus.Skipped, run.Items.Single(i => i.Item.SourcePath.EndsWith("Movie.mkv", StringComparison.Ordinal)).Status);
    }

    // ---- Videos ----

    [Fact]
    public void Video_WithFreeName_MovesToRoot()
    {
        _tree.AddFile(@"Movie\Movie.mkv");

        var item = Assert.Single(Plan().Items);

        Assert.Equal(PlanItemKind.Video, item.Kind);
        Assert.Equal(PlanOutcome.Move, item.Outcome);
        Assert.Equal(_tree.PathOf(@"Movie\Movie.mkv"), item.SourcePath);
        Assert.Equal(Root("Movie.mkv"), item.DestinationPath);
        Assert.Null(item.Reason);
    }

    [Fact]
    public void Video_IdenticalFileAlreadyInRoot_IsSkippedAsDuplicate()
    {
        _tree.AddFile("Movie.mkv", size: 500, seed: 3);
        _tree.AddFile(@"Movie\Movie.mkv", size: 500, seed: 3);

        var item = Assert.Single(Plan().Items);

        Assert.Equal(PlanOutcome.SkipDuplicate, item.Outcome);
        Assert.Equal(Root("Movie.mkv"), item.DestinationPath);
        Assert.Equal("An identical file is already in the folder", item.Reason);
    }

    [Fact]
    public void Video_SameSizeButDifferentContent_IsNotADuplicate()
    {
        _tree.AddFile("Movie.mkv", size: 500, seed: 3);
        _tree.AddFile(@"Movie\Movie.mkv", size: 500, seed: 4);

        Assert.Equal(PlanOutcome.MoveRenamed, Assert.Single(Plan().Items).Outcome);
    }

    [Fact]
    public void Video_NameClash_Rename_UsesLowestFreeNumber()
    {
        _tree.AddFile("Movie.mkv", seed: 1);
        _tree.AddFile("Movie (1).mkv", seed: 2);
        _tree.AddFile(@"Movie\Movie.mkv", seed: 3);

        var item = Assert.Single(Plan().Items);

        Assert.Equal(PlanOutcome.MoveRenamed, item.Outcome);
        Assert.Equal(Root("Movie (2).mkv"), item.DestinationPath);
        Assert.Contains("already in the folder", item.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void Video_NameClash_IgnoresCase()
    {
        _tree.AddFile("MOVIE.MKV", seed: 1);
        _tree.AddFile(@"Movie\movie.mkv", seed: 2);

        Assert.Equal(Root("movie (1).mkv"), Assert.Single(Plan().Items).DestinationPath);
    }

    [Fact]
    public void Video_NameTakenByFolder_IsRenamed()
    {
        _tree.AddFolder("Movie.mkv");
        _tree.AddFile(@"Movie\Movie.mkv");

        Assert.Equal(Root("Movie (1).mkv"), Assert.Single(Plan().Items).DestinationPath);
    }

    [Fact]
    public void Video_NameClash_Skip_LeavesItWhereItIs()
    {
        _tree.AddFile("Movie.mkv", seed: 1);
        _tree.AddFile(@"Movie\Movie.mkv", seed: 2);

        var item = Assert.Single(Plan(ClashRule.Skip).Items);

        Assert.Equal(PlanOutcome.SkipClash, item.Outcome);
        Assert.Equal(Root("Movie.mkv"), item.DestinationPath);
        Assert.False(item.WillMove);
    }

    [Fact]
    public void Videos_ClashingWithinThePlan_AreNumbered()
    {
        _tree.AddFile(@"A\movie.mkv", seed: 1);
        _tree.AddFile(@"B\movie.mkv", seed: 2);
        _tree.AddFile(@"C\MOVIE.mkv", seed: 3);

        var plan = Plan();

        Assert.Equal(
            [Root("movie.mkv"), Root("movie (1).mkv"), Root("MOVIE (2).mkv")],
            plan.Items.Select(i => i.DestinationPath));
        Assert.Equal(PlanOutcome.Move, plan.Items[0].Outcome);
        Assert.Contains("also being moved", plan.Items[1].Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void Videos_ClashingWithinThePlan_Skip_SkipsTheLaterOne()
    {
        _tree.AddFile(@"A\movie.mkv", seed: 1);
        _tree.AddFile(@"B\movie.mkv", seed: 2);

        var plan = Plan(ClashRule.Skip);

        Assert.Equal([PlanOutcome.Move, PlanOutcome.SkipClash], plan.Items.Select(i => i.Outcome));
    }

    [Fact]
    public void Videos_IdenticalWithinThePlan_LaterOneIsSkippedAsDuplicate()
    {
        _tree.AddFile(@"A\movie.mkv", seed: 1);
        _tree.AddFile(@"B\movie.mkv", seed: 1);

        var plan = Plan();

        Assert.Equal([PlanOutcome.Move, PlanOutcome.SkipDuplicate], plan.Items.Select(i => i.Outcome));
        Assert.Equal("Identical to another file that is also being moved", plan.Items[1].Reason);
    }

    [Fact]
    public void ExcludedVideos_AppearAtTheEndWithReason()
    {
        _tree.AddFile(@"Movie\Movie.mkv");
        _tree.AddFile(@"Movie\Sample\sample.mkv");

        var plan = Plan();

        Assert.Equal([PlanOutcome.Move, PlanOutcome.Excluded], plan.Items.Select(i => i.Outcome));
        Assert.Null(plan.Items[1].DestinationPath);
        Assert.Equal("In excluded folder 'Sample'", plan.Items[1].Reason);
    }

    // ---- Subtitles ----

    [Fact]
    public void Subtitle_FollowsItsVideo_RenamedToMatch()
    {
        _tree.AddFile(@"Movie\Movie.mkv");
        _tree.AddFile(@"Movie\Subs\English.srt");

        var plan = Plan();

        Assert.Equal(2, plan.Items.Count);
        var sub = plan.Items[1];
        Assert.Equal(PlanItemKind.Subtitle, sub.Kind);
        Assert.Equal(PlanOutcome.MoveRenamed, sub.Outcome);
        Assert.Equal(Root("Movie.srt"), sub.DestinationPath);
        Assert.Equal(_tree.PathOf(@"Movie\Movie.mkv"), sub.VideoSourcePath);
        Assert.Equal("Renamed to match its video", sub.Reason);
    }

    [Fact]
    public void Subtitle_AlreadyNamedForVideo_KeepsItsName()
    {
        _tree.AddFile(@"Movie\Movie.mkv");
        _tree.AddFile(@"Movie\Movie.en.srt");

        var sub = Plan().Items[1];

        Assert.Equal(PlanOutcome.Move, sub.Outcome);
        Assert.Equal(Root("Movie.en.srt"), sub.DestinationPath);
    }

    [Fact]
    public void Subtitle_FollowsVideoClashRename()
    {
        _tree.AddFile("Movie.mkv", seed: 1);
        _tree.AddFile(@"Movie\Movie.mkv", seed: 2);
        _tree.AddFile(@"Movie\English.srt");

        var plan = Plan();

        Assert.Equal(Root("Movie (1).mkv"), plan.Items[0].DestinationPath);
        Assert.Equal(Root("Movie (1).srt"), plan.Items[1].DestinationPath);
    }

    [Fact]
    public void Subtitle_StaysIfVideoIsNotMoving()
    {
        _tree.AddFile("Movie.mkv", seed: 1);
        _tree.AddFile(@"Movie\Movie.mkv", seed: 1);
        _tree.AddFile(@"Movie\English.srt");

        var plan = Plan();

        Assert.Equal(PlanOutcome.SkipDuplicate, plan.Items[0].Outcome);
        Assert.Equal(PlanOutcome.SkipVideoNotMoved, plan.Items[1].Outcome);
        Assert.Null(plan.Items[1].DestinationPath);
    }

    [Fact]
    public void Subtitle_NameClash_FollowsClashRule()
    {
        _tree.AddFile("Movie.srt", seed: 1);
        _tree.AddFile(@"Movie\Movie.mkv");
        _tree.AddFile(@"Movie\English.srt", seed: 2);

        Assert.Equal(Root("Movie (1).srt"), Plan().Items[1].DestinationPath);
        Assert.Equal(PlanOutcome.SkipClash, Plan(ClashRule.Skip).Items[1].Outcome);
    }

    [Fact]
    public void SubIdxPair_MovesTogetherUnderTheVideoName()
    {
        _tree.AddFile(@"Movie\Movie.mkv");
        _tree.AddFile(@"Movie\vobsub.sub");
        _tree.AddFile(@"Movie\vobsub.idx");

        var sub = Plan().Items[1];

        Assert.Equal(
            [Root("Movie.sub"), Root("Movie.idx")],
            sub.Files.Select(f => f.DestinationPath));
    }

    [Fact]
    public void SubIdxPair_ClashOnEitherFile_RenamesBoth()
    {
        _tree.AddFile("Movie.idx", seed: 9);
        _tree.AddFile(@"Movie\Movie.mkv");
        _tree.AddFile(@"Movie\vobsub.sub");
        _tree.AddFile(@"Movie\vobsub.idx");

        var sub = Plan().Items[1];

        Assert.Equal(
            [Root("Movie (1).sub"), Root("Movie (1).idx")],
            sub.Files.Select(f => f.DestinationPath));
    }

    [Fact]
    public void ChosenSubtitles_MoveWithVideoNamesAndUnchosenStay()
    {
        _tree.AddFile(@"Movie\Movie.mkv");
        _tree.AddFile(@"Movie\Subs\English.srt");
        _tree.AddFile(@"Movie\Subs\French.srt");
        _tree.AddFile(@"Movie\Subs\German.srt");

        var plan = Plan(select: scan =>
        {
            var choice = Assert.Single(scan.SubtitleChoices);
            return choice.Options
                .Where(o => o.BaseName != "German")
                .Select(o => new SubtitleSelection(choice.Video.FullPath, o.Path));
        });

        Assert.Equal(
            [Root("Movie.mkv"), Root("Movie.English.srt"), Root("Movie.French.srt")],
            plan.Items.Select(i => i.DestinationPath));
    }

    [Fact]
    public void NoSelections_AskedSubtitlesStay()
    {
        _tree.AddFile(@"Movie\Movie.mkv");
        _tree.AddFile(@"Movie\English.srt");
        _tree.AddFile(@"Movie\French.srt");

        Assert.Single(Plan().Items);
    }

    [Fact]
    public void SelectionNotOffered_Throws()
    {
        _tree.AddFile(@"Movie\Movie.mkv");
        _tree.AddFile(@"Movie\English.srt");
        _tree.AddFile(@"Movie\French.srt");
        var scan = FolderScanner.Scan(_tree.Root, ScanOptions.Default);
        var video = scan.Videos[0].FullPath;

        Assert.Throws<ArgumentException>(() => MovePlanner.CreatePlan(
            scan, ClashRule.Rename, [new SubtitleSelection(video, _tree.PathOf(@"Movie\Other.srt"))]));
        Assert.Throws<ArgumentException>(() => MovePlanner.CreatePlan(
            scan, ClashRule.Rename, [new SubtitleSelection(_tree.PathOf("nope.mkv"), _tree.PathOf(@"Movie\English.srt"))]));
    }

    [Fact]
    public void SameSubtitleChosenForTwoVideos_MovesOnceWithWarning()
    {
        _tree.AddFile(@"Show\Ep01.mkv");
        _tree.AddFile(@"Show\Ep02.mkv");
        _tree.AddFile(@"Show\English.srt");

        var plan = Plan(select: scan => scan.SubtitleChoices
            .Select(c => new SubtitleSelection(c.Video.FullPath, c.Options[0].Path)));

        var sub = Assert.Single(plan.Items, i => i.Kind == PlanItemKind.Subtitle);
        Assert.Equal(Root("Ep01.srt"), sub.DestinationPath);
        Assert.Single(plan.Warnings);
    }

    [Fact]
    public void ItemsAreOrdered_VideoThenItsSubtitles()
    {
        _tree.AddFile(@"B\B.mkv");
        _tree.AddFile(@"B\B.srt");
        _tree.AddFile(@"A\A.mkv");
        _tree.AddFile(@"A\A.srt");

        var plan = Plan();

        Assert.Equal(
            ["A.mkv", "A.srt", "B.mkv", "B.srt"],
            plan.Items.Select(i => Path.GetFileName(i.SourcePath)));
    }

    // ---- Summary and safety ----

    [Fact]
    public void Summary_CountsOutcomesAndBytes()
    {
        _tree.AddFile("Dup.mkv", size: 50, seed: 5);
        _tree.AddFile(@"Dup\Dup.mkv", size: 50, seed: 5);
        _tree.AddFile(@"Movie\Movie.mkv", size: 1000);
        _tree.AddFile(@"Movie\Movie.srt", size: 20);
        _tree.AddFile(@"Movie\Sample\sample.mkv", size: 300);

        var summary = Plan().Summary;

        Assert.Equal(new PlanSummary(ItemsToMove: 2, BytesToMove: 1020, ItemsSkipped: 1, ItemsExcluded: 1), summary);
    }

    [Fact]
    public void Planning_LeavesDiskUnchanged()
    {
        _tree.AddFile("Movie.mkv", size: 64, seed: 1);
        _tree.AddFile(@"Movie\Movie.mkv", size: 64, seed: 2);
        _tree.AddFile(@"Movie\Subs\English.srt");
        _tree.AddFile(@"Dup\Dup.mkv", size: 64, seed: 7);
        _tree.AddFile("Dup.mkv", size: 64, seed: 7);
        _tree.AddFile(@"Movie\Sample\sample.mkv");
        var before = _tree.Snapshot();

        var plan = Plan();

        Assert.NotEmpty(plan.Items);
        Assert.Equal(before, _tree.Snapshot());
    }

    [Fact]
    public void NoPlannedDestination_IsAnExistingFile()
    {
        _tree.AddFile("a.mkv", seed: 1);
        _tree.AddFile("a (1).mkv", seed: 2);
        _tree.AddFile("a.srt", seed: 3);
        _tree.AddFile(@"X\a.mkv", seed: 4);
        _tree.AddFile(@"X\a.srt", seed: 5);
        _tree.AddFile(@"Y\a.mkv", seed: 6);

        var moving = Plan().Items.Where(i => i.WillMove).SelectMany(i => i.Files).ToList();

        Assert.All(moving, f => Assert.False(Path.Exists(f.DestinationPath)));
        Assert.Equal(moving.Count, moving.Select(f => f.DestinationPath).Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    [Fact]
    public void Cancelled_Throws()
    {
        _tree.AddFile(@"Movie\Movie.mkv");
        var scan = FolderScanner.Scan(_tree.Root, ScanOptions.Default);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        Assert.ThrowsAny<OperationCanceledException>(
            () => MovePlanner.CreatePlan(scan, ClashRule.Rename, cancellationToken: cts.Token));
    }
}
