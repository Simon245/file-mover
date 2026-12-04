using FileMover.App.ViewModels;
using FileMover.Core.Planning;
using FileMover.Core.Scanning;
using FileMover.Core.Settings;
using FileMover.Core.Subtitles;

namespace FileMover.App.Tests;

public sealed class DialogViewModelTests
{
    private static MediaFile File(string relative) => new(Path.Combine(@"C:\Videos", relative), relative, 10);

    // ---- Options ----

    [Fact]
    public void Options_Summary_IsShortAndReadable()
    {
        var summary = OptionsViewModel.Summarize(AppSettings.Default);

        Assert.Equal("mkv, mp4, avi +4 · exclude \"sample\" · subtitles on · clashes: rename", summary);
    }

    [Fact]
    public void Options_VideoTypes_AcceptDotsStarsSpacesAndCase()
    {
        var options = new OptionsViewModel();
        var changes = 0;
        options.Changed += (_, _) => changes++;

        options.VideoTypesText = "*.MKV, .mp4 ts";

        Assert.Equal(1, changes);
        Assert.Equal(["mkv", "mp4", "ts"], options.ApplyTo(AppSettings.Default).VideoExtensions);
    }

    [Theory]
    [InlineData("")]
    [InlineData("m/kv")]
    public void Options_BadVideoTypes_AreRefused(string text)
    {
        var options = new OptionsViewModel();
        var changes = 0;
        options.Changed += (_, _) => changes++;

        options.VideoTypesText = text;

        Assert.NotNull(options.Error);
        Assert.Equal(0, changes);
        Assert.Equal(ScanOptions.DefaultVideoExtensions, options.ApplyTo(AppSettings.Default).VideoExtensions);
    }

    [Fact]
    public void Options_ExclusionWords_KeepPhrases()
    {
        var options = new OptionsViewModel { ExclusionWordsText = "sample, behind the scenes" };

        Assert.Equal(["sample", "behind the scenes"], options.ApplyTo(AppSettings.Default).ExclusionWords);
    }

    [Fact]
    public void Options_Load_DoesNotRaiseChanged()
    {
        var options = new OptionsViewModel();
        var changes = 0;
        options.Changed += (_, _) => changes++;

        options.Load(AppSettings.Default with { ClashRule = ClashRule.Skip, MinimumSizeMegabytes = 50 });

        Assert.Equal(0, changes);
        Assert.True(options.SkipOnClash);
        Assert.Equal("50", options.MinimumSizeText);
    }

    // ---- Subtitle chooser ----

    private static SubtitleChooserViewModel Chooser(Dictionary<string, HashSet<string>>? current = null)
    {
        var choices = new[]
        {
            new SubtitleChoice(File(@"A\A.mkv"), [new SubtitleCandidate([File(@"A\Subs\en.srt")]), new SubtitleCandidate([File(@"A\Subs\fr.srt")])]),
            new SubtitleChoice(File(@"B\B.mkv"), [new SubtitleCandidate([File(@"B\b.sub"), File(@"B\b.idx")]), new SubtitleCandidate([File(@"B\b.srt")])]),
        };
        return new SubtitleChooserViewModel(choices, @"C:\Videos", current ?? []);
    }

    [Fact]
    public void Chooser_PagesThroughVideos()
    {
        var chooser = Chooser();

        Assert.Equal("1 of 2", chooser.Position);
        Assert.False(chooser.BackCommand.CanExecute(null));
        chooser.NextCommand.Execute(null);
        Assert.Equal("B.mkv", chooser.CurrentPage.VideoName);
        Assert.Equal("b.sub + b.idx", chooser.CurrentPage.Options[0].DisplayName);
        Assert.False(chooser.NextCommand.CanExecute(null));
    }

    [Fact]
    public void Chooser_SelectionsFromAllPages_AndNoneClearsAPage()
    {
        var chooser = Chooser();
        chooser.CurrentPage.Options[0].IsChecked = true;
        chooser.CurrentPage.Options[1].IsChecked = true;
        chooser.NextCommand.Execute(null);
        chooser.CurrentPage.Options[1].IsChecked = true;

        chooser.BackCommand.Execute(null);
        chooser.NoneCommand.Execute(null);

        var selection = Assert.Single(chooser.Selections);
        Assert.Equal(@"C:\Videos\B\B.mkv", selection.VideoPath);
        Assert.Equal(@"C:\Videos\B\b.srt", selection.SubtitlePath);
    }

    [Fact]
    public void Chooser_ShowsCurrentTicks()
    {
        var chooser = Chooser(new() { [@"C:\Videos\A\A.mkv"] = [@"C:\Videos\A\Subs\fr.srt"] });

        Assert.Equal([false, true], chooser.CurrentPage.Options.Select(o => o.IsChecked));
    }

    // ---- Summary ----

    [Fact]
    public void Summary_Run_CountsFilesAndProblems()
    {
        var video = new PlanItem(PlanItemKind.Video, [new PlannedFile(@"C:\V\A\a.mkv", @"C:\V\a.mkv")], PlanOutcome.Move, null, 1, null);
        var renamed = new PlanItem(PlanItemKind.Video, [new PlannedFile(@"C:\V\B\a.mkv", @"C:\V\a (1).mkv")], PlanOutcome.MoveRenamed, "taken", 1, null);
        var failed = new PlanItem(PlanItemKind.Video, [new PlannedFile(@"C:\V\C\c.mkv", @"C:\V\c.mkv")], PlanOutcome.Move, null, 1, null);
        var result = new Core.Execution.RunResult
        {
            RunId = "x",
            RootPath = @"C:\V",
            WasCancelled = false,
            LogPath = null,
            Items =
            [
                new(video, Core.Execution.ItemStatus.Moved, null, video.Files),
                new(renamed, Core.Execution.ItemStatus.MovedRenamed, "taken", renamed.Files),
                new(failed, Core.Execution.ItemStatus.Failed, "Access was denied", failed.Files),
            ],
        };

        var summary = SummaryViewModel.ForRun(result);

        Assert.Equal("Moved 2 files (1 renamed). 1 failed.", summary.Headline);
        var problem = Assert.Single(summary.Problems);
        Assert.Equal(@"C\c.mkv", problem.Name);
        Assert.Equal("Access was denied", problem.Reason);
        Assert.False(summary.HasLog);
    }
}
