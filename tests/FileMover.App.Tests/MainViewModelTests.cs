using FileMover.App.Tests.TestSupport;
using FileMover.App.ViewModels;
using FileMover.Core.Cleanup;
using FileMover.Core.Planning;
using FileMover.Core.Settings;
using FileMover.Core.Tests.TestSupport;

namespace FileMover.App.Tests;

// The window's behaviour, through its ViewModel, on real temporary folders (D5) with a fake Recycle Bin (D7).
public sealed class MainViewModelTests : IDisposable
{
    private readonly TempTree _tree = new();
    private readonly FakeDialogs _dialogs = new();
    private readonly FakeRecycleBin _bin;
    private readonly MainViewModel _vm;

    public MainViewModelTests()
    {
        _bin = _tree.RecycleBin();
        _vm = new MainViewModel(_tree.Storage(), _dialogs, _bin);
    }

    public void Dispose()
    {
        _vm.Dispose();
        _tree.Dispose();
    }

    /// <summary>Starts the window on the test folder and waits for the first scan.</summary>
    private async Task OpenAsync()
    {
        await _vm.InitializeAsync();
        _vm.RootFolder = _tree.Root;
        await _vm.ScanCompletion;
    }

    private PlanRowViewModel Row(string fromEnding) =>
        Assert.Single(_vm.Rows, r => r.From.EndsWith(fromEnding, StringComparison.OrdinalIgnoreCase));

    private AppSettings SavedSettings() => new SettingsStore(_tree.Storage()).Load().Settings;

    // ---- Startup and folder (FR-ROOT, FR-SET) ----

    [Fact]
    public async Task Startup_FirstTime_NoFolderAndNoError()
    {
        await _vm.InitializeAsync();

        Assert.Equal(string.Empty, _vm.RootFolder);
        Assert.Null(_vm.RootError);
        Assert.Empty(_vm.Rows);
        Assert.False(_vm.MoveCommand.CanExecute(null));
        Assert.Empty(_dialogs.Messages);
    }

    [Fact]
    public async Task Startup_RemembersLastFolder_AndScansIt()
    {
        _tree.AddFile(@"Movie\Movie.mkv");
        new SettingsStore(_tree.Storage()).Save(AppSettings.Default with { LastRootFolder = _tree.Root });

        await _vm.InitializeAsync();

        Assert.Equal(_tree.Root, _vm.RootFolder);
        Assert.Equal("Move", Row("Movie.mkv").Result);
    }

    [Fact]
    public async Task Startup_CorruptSettings_WarnsAndUsesDefaults()
    {
        Directory.CreateDirectory(_tree.StorageFolder);
        File.WriteAllText(_tree.Storage().SettingsFile, "{ not json");

        await _vm.InitializeAsync();

        var message = Assert.Single(_dialogs.Messages);
        Assert.Contains("couldn't be read", message.Message, StringComparison.Ordinal);
        Assert.True(_vm.Options.IncludeSubtitles);
    }

    [Fact]
    public async Task Startup_LastFolderDeleted_ShowsErrorInsteadOfCrashing()
    {
        var gone = Path.Combine(_tree.Root, "Gone");
        new SettingsStore(_tree.Storage()).Save(AppSettings.Default with { LastRootFolder = gone });

        await _vm.InitializeAsync();

        Assert.Contains("does not exist", _vm.RootError, StringComparison.Ordinal);
        Assert.Empty(_vm.Rows);
    }

    [Fact]
    public async Task Browse_ScansThePickedFolder_AndRemembersIt()
    {
        _tree.AddFile(@"Movie\Movie.mkv");
        await _vm.InitializeAsync();
        _dialogs.FolderToPick = _tree.Root;

        _vm.BrowseCommand.Execute(null);
        await _vm.ScanCompletion;

        Assert.Single(_vm.Rows);
        Assert.Equal(_tree.Root, SavedSettings().LastRootFolder);
    }

    [Fact]
    public async Task Browse_Cancelled_KeepsFolder()
    {
        await OpenAsync();
        _dialogs.FolderToPick = null;

        _vm.BrowseCommand.Execute(null);

        Assert.Equal(_tree.Root, _vm.RootFolder);
    }

    [Fact]
    public async Task DriveRoot_IsRefusedWithReason()
    {
        await _vm.InitializeAsync();

        _vm.RootFolder = @"C:\";
        await _vm.ScanCompletion;

        Assert.Contains("root of a drive", _vm.RootError, StringComparison.Ordinal);
        Assert.Empty(_vm.Rows);
        Assert.False(_vm.CleanUpCommand.CanExecute(null));
        Assert.Null(SavedSettings().LastRootFolder);
    }

    // ---- Preview (FR-PLAN) ----

    [Fact]
    public async Task Preview_ShowsSummaryAndRows()
    {
        _tree.AddFile(@"Movie\Movie.mkv", size: 2048);
        _tree.AddFile(@"Movie\Movie.srt");
        _tree.AddFile(@"Movie\Sample\sample.mkv");

        await OpenAsync();

        Assert.Equal(3, _vm.Rows.Count);
        Assert.StartsWith("2 to move", _vm.PlanSummary, StringComparison.Ordinal);
        Assert.Contains("1 excluded", _vm.PlanSummary, StringComparison.Ordinal);
        Assert.Equal("Move 2 files", _vm.MoveButtonText);
        Assert.True(Row("Movie.mkv").CanToggle);
        Assert.False(Row("Movie.srt").CanToggle);
        Assert.StartsWith("    └ ", Row("Movie.srt").From, StringComparison.Ordinal);
        Assert.Equal("Excluded", Row("sample.mkv").Result);
        Assert.True(_vm.MoveCommand.CanExecute(null));
    }

    [Fact]
    public async Task Filter_ShowsOnlyMatchingRows()
    {
        _tree.AddFile(@"Movie\Movie.mkv");
        _tree.AddFile(@"Movie\Sample\sample.mkv");
        await OpenAsync();

        _vm.SelectedFilter = _vm.FilterChoices.Single(f => f.Value == RowFilter.Excluded);

        Assert.Equal("Excluded", Assert.Single(_vm.Rows).Result);
    }

    [Fact]
    public async Task Untick_LeavesVideoAndSubtitle_AndFreesTheName()
    {
        _tree.AddFile(@"A\Movie.mkv", seed: 1);
        _tree.AddFile(@"A\Movie.srt");
        _tree.AddFile(@"B\Movie.mkv", seed: 2);
        await OpenAsync();
        Assert.Equal("Movie (1).mkv", Row(@"B\Movie.mkv").To);

        Row(@"A\Movie.mkv").IsChecked = false;
        await _vm.ScanCompletion;

        Assert.Equal("Skip – unticked", Row(@"A\Movie.mkv").Result);
        Assert.True(Row(@"A\Movie.mkv").CanToggle, "It can be ticked again");
        Assert.Equal("Skip – video not moved", Row(@"A\Movie.srt").Result);
        Assert.Equal("Movie.mkv", Row(@"B\Movie.mkv").To);
        Assert.Equal("Move 1 file", _vm.MoveButtonText);
    }

    [Fact]
    public async Task Untick_ThenMove_LeavesItWhereItIs()
    {
        _tree.AddFile(@"A\Keep.mkv");
        _tree.AddFile(@"B\Go.mkv");
        await OpenAsync();
        Row("Keep.mkv").IsChecked = false;
        await _vm.ScanCompletion;

        await _vm.MoveCommand.ExecuteAsync(null);

        Assert.True(File.Exists(_tree.PathOf(@"A\Keep.mkv")));
        Assert.True(File.Exists(_tree.PathOf("Go.mkv")));
    }

    [Fact]
    public async Task Untick_SurvivesRefresh_ButNotAFolderChange()
    {
        _tree.AddFile(@"A\Keep.mkv");
        await OpenAsync();
        Row("Keep.mkv").IsChecked = false;
        await _vm.ScanCompletion;

        await _vm.RefreshCommand.ExecuteAsync(null);
        Assert.False(Row("Keep.mkv").IsChecked);

        _vm.RootFolder = _tree.PathOf("A") + Path.DirectorySeparatorChar;
        await _vm.ScanCompletion;
        _vm.RootFolder = _tree.Root;
        await _vm.ScanCompletion;
        Assert.True(Row("Keep.mkv").IsChecked);
    }

    [Fact]
    public async Task Untick_WhileOptionsRescanRuns_StillUsesTheNewOptions()
    {
        _tree.AddFile(@"A\alpha.mkv");
        _tree.AddFile(@"B\beta.mkv");
        await OpenAsync();
        var beta = Row("beta.mkv");

        _vm.Options.ExclusionWordsText = "sample, alpha"; // Starts a rescan...
        beta.IsChecked = false;                            // ...which this replaces before it finishes.
        await _vm.ScanCompletion;

        Assert.Equal("Excluded", Row("alpha.mkv").Result);
        Assert.Equal("Skip – unticked", Row("beta.mkv").Result);
    }

    // ---- Subtitles (FR-SUB-5) ----

    private void AddVideoWithTwoSubtitles()
    {
        _tree.AddFile(@"Movie\Movie.mkv");
        _tree.AddFile(@"Movie\Subs\English.srt");
        _tree.AddFile(@"Movie\Subs\French.srt");
    }

    [Fact]
    public async Task SubtitleChoice_Pending_BlocksMove()
    {
        AddVideoWithTwoSubtitles();

        await OpenAsync();

        Assert.True(_vm.HasPendingChoices);
        Assert.Equal("1 subtitle choice needed", _vm.SubtitleChoicesText);
        Assert.False(_vm.MoveCommand.CanExecute(null));
    }

    [Fact]
    public async Task SubtitleChoice_Chosen_AddsSubtitleAndAllowsMove()
    {
        AddVideoWithTwoSubtitles();
        await OpenAsync();
        _dialogs.OnChooseSubtitles = chooser =>
        {
            Assert.Equal(["Subs\\English.srt", "Subs\\French.srt"], chooser.CurrentPage.Options.Select(o => o.DisplayName));
            chooser.CurrentPage.Options[1].IsChecked = true;
            return true;
        };

        await _vm.ChooseSubtitlesCommand.ExecuteAsync(null);

        Assert.False(_vm.HasPendingChoices);
        Assert.Equal("Subtitles chosen for 1 video", _vm.SubtitleChoicesText);
        Assert.Equal("Movie.srt", Row("French.srt").To);
        Assert.True(_vm.MoveCommand.CanExecute(null));
    }

    [Fact]
    public async Task SubtitleChoice_None_IsAValidAnswer()
    {
        AddVideoWithTwoSubtitles();
        await OpenAsync();
        _dialogs.OnChooseSubtitles = _ => true;

        await _vm.ChooseSubtitlesCommand.ExecuteAsync(null);

        Assert.False(_vm.HasPendingChoices);
        Assert.Single(_vm.Rows);
        Assert.True(_vm.MoveCommand.CanExecute(null));
    }

    [Fact]
    public async Task SubtitleChoice_Cancelled_StillPending()
    {
        AddVideoWithTwoSubtitles();
        await OpenAsync();
        _dialogs.OnChooseSubtitles = chooser =>
        {
            chooser.CurrentPage.Options[0].IsChecked = true;
            return false;
        };

        await _vm.ChooseSubtitlesCommand.ExecuteAsync(null);

        Assert.True(_vm.HasPendingChoices);
        Assert.Single(_vm.Rows);
    }

    [Fact]
    public async Task SubtitleChoice_ReopeningShowsEarlierTicks()
    {
        AddVideoWithTwoSubtitles();
        await OpenAsync();
        _dialogs.OnChooseSubtitles = chooser =>
        {
            chooser.CurrentPage.Options[0].IsChecked = true;
            return true;
        };
        await _vm.ChooseSubtitlesCommand.ExecuteAsync(null);

        bool[]? ticks = null;
        _dialogs.OnChooseSubtitles = chooser =>
        {
            ticks = chooser.CurrentPage.Options.Select(o => o.IsChecked).ToArray();
            return false;
        };
        await _vm.ChooseSubtitlesCommand.ExecuteAsync(null);

        Assert.Equal([true, false], ticks!);
    }

    // ---- Move (FR-MOVE) ----

    [Fact]
    public async Task Move_MovesFiles_ShowsSummary_AndRescans()
    {
        _tree.AddFile(@"Movie\Movie.mkv");
        _tree.AddFile(@"Movie\Movie.srt");
        await OpenAsync();

        await _vm.MoveCommand.ExecuteAsync(null);

        Assert.True(File.Exists(_tree.PathOf("Movie.mkv")));
        Assert.True(File.Exists(_tree.PathOf("Movie.srt")));
        var summary = Assert.Single(_dialogs.Summaries);
        Assert.Equal("Moved 2 files.", summary.Headline);
        Assert.False(summary.HasProblems);
        Assert.True(summary.HasLog);
        Assert.Empty(_vm.Rows); // Rescanned: nothing left in subfolders.
        Assert.Equal(Activity.Idle, _vm.Activity);
    }

    [Fact]
    public async Task Move_FileOpenInAnotherProgram_IsReportedInSummary()
    {
        var playing = _tree.AddFile(@"A\Playing.mkv");
        _tree.AddFile(@"B\Free.mkv");
        await OpenAsync();

        // Opened the way a video player does: Windows would allow a move, but File Mover leaves it (D21).
        using (new FileStream(playing, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        {
            await _vm.MoveCommand.ExecuteAsync(null);
        }

        var summary = Assert.Single(_dialogs.Summaries);
        Assert.Equal("Moved 1 file. 1 skipped.", summary.Headline);
        var problem = Assert.Single(summary.Problems);
        Assert.Equal(@"A\Playing.mkv", problem.Name);
        Assert.Equal("Skipped", problem.Status);
        Assert.Equal("It is open in another program, so it was left where it is", problem.Reason);
        Assert.True(File.Exists(playing));
    }

    [Fact]
    public async Task Move_ThenUndo_PutsFilesBack()
    {
        _tree.AddFile(@"Movie\Movie.mkv");
        await OpenAsync();
        var before = _tree.Snapshot();
        await _vm.MoveCommand.ExecuteAsync(null);
        Assert.True(_vm.UndoCommand.CanExecute(null));
        Assert.StartsWith("Undo last run · ", _vm.UndoButtonText, StringComparison.Ordinal);

        _dialogs.Answer(0); // "Undo"
        await _vm.UndoCommand.ExecuteAsync(null);

        Assert.Equal(before, _tree.Snapshot());
        Assert.Equal("Put back 1 file.", _dialogs.Summaries[^1].Headline);
        Assert.False(_vm.UndoCommand.CanExecute(null), "Only once (FR-UNDO-3)");
        Assert.Equal("Undo last run", _vm.UndoButtonText);
        Assert.Single(_vm.Rows);
    }

    [Fact]
    public async Task Undo_Declined_ChangesNothing()
    {
        _tree.AddFile(@"Movie\Movie.mkv");
        await OpenAsync();
        await _vm.MoveCommand.ExecuteAsync(null);

        _dialogs.Answer(1); // "Cancel"
        await _vm.UndoCommand.ExecuteAsync(null);

        Assert.True(File.Exists(_tree.PathOf("Movie.mkv")));
        Assert.True(_vm.UndoCommand.CanExecute(null));
    }

    [Fact]
    public async Task Undo_OfferedOnNextStartup()
    {
        _tree.AddFile(@"Movie\Movie.mkv");
        await OpenAsync();
        await _vm.MoveCommand.ExecuteAsync(null);

        using var restarted = new MainViewModel(_tree.Storage(), _dialogs, _bin);
        await restarted.InitializeAsync();

        Assert.True(restarted.UndoCommand.CanExecute(null));
    }

    [Fact]
    public async Task CanClose_WhenIdle()
    {
        await OpenAsync();

        Assert.True(_vm.CanClose());
    }

    // ---- Cleanup (FR-CLEAN, D19) ----

    [Fact]
    public async Task Cleanup_Confirmed_RecyclesLeftoverFolders()
    {
        _tree.AddFile(@"Movie\Movie.mkv");
        _tree.AddFile(@"Movie\Movie.nfo");
        await OpenAsync();
        await _vm.MoveCommand.ExecuteAsync(null);

        await _vm.CleanUpCommand.ExecuteAsync(null);

        Assert.Equal("Recycle 1 folder", _dialogs.LastCleanup!.ConfirmText);
        Assert.Equal([_tree.PathOf("Movie")], _bin.Recycled);
        Assert.True(File.Exists(_tree.PathOf("Movie.mkv")));
        Assert.Equal("Sent 1 folder to the Recycle Bin.", _dialogs.Summaries[^1].Headline);
    }

    [Fact]
    public async Task Cleanup_Declined_ChangesNothing()
    {
        _tree.AddFile(@"Done\info.nfo");
        await OpenAsync();
        _dialogs.OnConfirmCleanup = _ => false;

        await _vm.CleanUpCommand.ExecuteAsync(null);

        Assert.Empty(_bin.Recycled);
        Assert.True(Directory.Exists(_tree.PathOf("Done")));
    }

    [Fact]
    public async Task Cleanup_UntickedFolder_IsKept()
    {
        _tree.AddFile(@"A\a.nfo");
        _tree.AddFile(@"B\b.nfo");
        await OpenAsync();
        _dialogs.OnConfirmCleanup = cleanup =>
        {
            cleanup.Folders.Single(f => f.Name == "B").IsChecked = false;
            Assert.Equal("Recycle 1 folder", cleanup.ConfirmText);
            return true;
        };

        await _vm.CleanUpCommand.ExecuteAsync(null);

        Assert.Equal([_tree.PathOf("A")], _bin.Recycled);
    }

    [Fact]
    public async Task Cleanup_NothingToClean_SaysSo()
    {
        _tree.AddFile(@"Movie\Movie.mkv");
        await OpenAsync();

        await _vm.CleanUpCommand.ExecuteAsync(null);

        Assert.Null(_dialogs.LastCleanup);
        Assert.Equal("There are no leftover folders to clean up.", Assert.Single(_dialogs.Messages).Message);
    }

    private void AddLargeAndSmallLeftovers()
    {
        SparseFile.Create(_tree.PathOf(@"Big\disc.iso"), CleanupFolder.LargeFolderBytes + 1);
        _tree.AddFile(@"Small\info.nfo");
    }

    private static bool TickLargeFolders(CleanupViewModel cleanup)
    {
        Assert.False(Assert.Single(cleanup.LargeFolders).IsChecked, "Large folders start unticked");
        cleanup.LargeFolders[0].IsChecked = true;
        return true;
    }

    [Fact]
    public async Task Cleanup_LargeFolder_NotTicked_NoExtraQuestion()
    {
        AddLargeAndSmallLeftovers();
        await OpenAsync();

        await _vm.CleanUpCommand.ExecuteAsync(null);

        Assert.Empty(_dialogs.Messages);
        Assert.Equal([_tree.PathOf("Small")], _bin.Recycled);
        Assert.True(Directory.Exists(_tree.PathOf("Big")));
    }

    [Fact]
    public async Task Cleanup_LargeFolderTicked_AsksAndWarnsAboutPermanentDeletionAndUndo()
    {
        AddLargeAndSmallLeftovers();
        await OpenAsync();
        _dialogs.OnConfirmCleanup = TickLargeFolders;
        _dialogs.Answer(null); // Closed: treated as cancel.

        await _vm.CleanUpCommand.ExecuteAsync(null);

        var question = Assert.Single(_dialogs.Messages);
        Assert.Contains("over 1 GB", question.Message, StringComparison.Ordinal);
        Assert.Contains("permanently without asking", question.Message, StringComparison.Ordinal);
        Assert.Contains("If it is permanently deleted, it can't be restored", question.Message, StringComparison.Ordinal);
        Assert.Contains("Undo can't bring it back", question.Message, StringComparison.Ordinal);
        Assert.Equal(["Leave it", "Yes, delete it", "Cancel cleanup"], question.Buttons); // The safe choice is first, the default.
        Assert.Contains(question.Details!, d => d.StartsWith("Big", StringComparison.Ordinal));
        Assert.Empty(_bin.Recycled);
    }

    [Fact]
    public async Task Cleanup_SeveralLargeFolders_WordedForSeveral()
    {
        AddLargeAndSmallLeftovers();
        SparseFile.Create(_tree.PathOf(@"Big2\disc.iso"), CleanupFolder.LargeFolderBytes + 1);
        await OpenAsync();
        _dialogs.OnConfirmCleanup = cleanup =>
        {
            foreach (var folder in cleanup.LargeFolders)
            {
                folder.IsChecked = true;
            }

            return true;
        };
        _dialogs.Answer(2); // "Cancel cleanup"

        await _vm.CleanUpCommand.ExecuteAsync(null);

        var question = Assert.Single(_dialogs.Messages);
        Assert.StartsWith("These folders are over 1 GB.", question.Message, StringComparison.Ordinal);
        Assert.Contains("If they are permanently deleted, they can't be restored", question.Message, StringComparison.Ordinal);
        Assert.Contains("Undo can't bring them back", question.Message, StringComparison.Ordinal);
        Assert.Equal(["Leave them", "Yes, delete them", "Cancel cleanup"], question.Buttons);
        Assert.Equal(2, question.Details!.Count);
    }

    [Fact]
    public async Task Cleanup_LargeFolder_LeaveThem_OthersStillRecycled()
    {
        AddLargeAndSmallLeftovers();
        await OpenAsync();
        _dialogs.OnConfirmCleanup = TickLargeFolders;
        _dialogs.Answer(0); // "Leave them"

        await _vm.CleanUpCommand.ExecuteAsync(null);

        Assert.Equal([_tree.PathOf("Small")], _bin.Recycled);
        Assert.True(Directory.Exists(_tree.PathOf("Big")));
    }

    [Fact]
    public async Task Cleanup_LargeFolder_Confirmed_IsDeleted()
    {
        AddLargeAndSmallLeftovers();
        await OpenAsync();
        _dialogs.OnConfirmCleanup = TickLargeFolders;
        _dialogs.Answer(1); // "Yes, delete them"

        await _vm.CleanUpCommand.ExecuteAsync(null);

        Assert.Equal(2, _bin.Recycled.Count);
        Assert.False(Directory.Exists(_tree.PathOf("Big")));
    }

    [Fact]
    public async Task Cleanup_LargeFolder_CancelCleanup_ChangesNothing()
    {
        AddLargeAndSmallLeftovers();
        await OpenAsync();
        _dialogs.OnConfirmCleanup = TickLargeFolders;
        _dialogs.Answer(2); // "Cancel cleanup"

        await _vm.CleanUpCommand.ExecuteAsync(null);

        Assert.Empty(_bin.Recycled);
    }

    // ---- No Recycle Bin, e.g. a network drive (D22) ----

    [Fact]
    public async Task NoRecycleBin_OptionOff_AsksFirst_CancelChangesNothing()
    {
        _tree.AddFile(@"Old\info.nfo");
        _bin.Available = false;
        await OpenAsync();
        _dialogs.Answer(0); // "Cancel"

        await _vm.CleanUpCommand.ExecuteAsync(null);

        var question = Assert.Single(_dialogs.Messages);
        Assert.Equal("No Recycle Bin", question.Title);
        Assert.Contains("deleted permanently", question.Message, StringComparison.Ordinal);
        Assert.Contains("Undo can't bring them back", question.Message, StringComparison.Ordinal);
        Assert.Equal("Cancel", question.Buttons[0]); // The safe choice is the default.
        Assert.Null(_dialogs.LastCleanup); // The folder list was never shown.
        Assert.True(Directory.Exists(_tree.PathOf("Old")));
    }

    [Fact]
    public async Task NoRecycleBin_OptionOff_Continue_DeletesPermanently()
    {
        _tree.AddFile(@"Old\info.nfo");
        _tree.AddFile("keep.mkv");
        _bin.Available = false;
        await OpenAsync();
        _dialogs.Answer(1); // "Continue"

        await _vm.CleanUpCommand.ExecuteAsync(null);

        var cleanup = _dialogs.LastCleanup!;
        Assert.True(cleanup.DeletesPermanently);
        Assert.Equal("Delete 1 folder permanently", cleanup.ConfirmText);
        Assert.False(Directory.Exists(_tree.PathOf("Old")));
        Assert.Empty(_bin.Recycled);
        Assert.True(File.Exists(_tree.PathOf("keep.mkv")));
        var summary = _dialogs.Summaries[^1];
        Assert.Equal("Deleted 1 folder permanently.", summary.Headline);
        Assert.Null(summary.Note);
    }

    [Fact]
    public async Task NoRecycleBin_OptionOn_NoExtraQuestion()
    {
        _tree.AddFile(@"Old\info.nfo");
        _bin.Available = false;
        await OpenAsync();
        _vm.Options.DeleteWhereNoRecycleBin = true;
        await _vm.ScanCompletion;

        await _vm.CleanUpCommand.ExecuteAsync(null);

        Assert.Empty(_dialogs.Messages);
        Assert.True(_dialogs.LastCleanup!.DeletesPermanently);
        Assert.False(Directory.Exists(_tree.PathOf("Old")));
    }

    [Fact]
    public async Task NoRecycleBin_OptionOn_CleanupDialogCancelled_ChangesNothing()
    {
        _tree.AddFile(@"Old\info.nfo");
        _bin.Available = false;
        await OpenAsync();
        _vm.Options.DeleteWhereNoRecycleBin = true;
        await _vm.ScanCompletion;
        _dialogs.OnConfirmCleanup = _ => false;

        await _vm.CleanUpCommand.ExecuteAsync(null);

        Assert.True(Directory.Exists(_tree.PathOf("Old")));
    }

    [Fact]
    public async Task NoRecycleBin_LargeFolder_ListedWithOthersAndTicked_NoLargeFolderQuestion()
    {
        AddLargeAndSmallLeftovers();
        _bin.Available = false;
        await OpenAsync();
        _vm.Options.DeleteWhereNoRecycleBin = true;
        await _vm.ScanCompletion;

        await _vm.CleanUpCommand.ExecuteAsync(null);

        var cleanup = _dialogs.LastCleanup!;
        Assert.Empty(cleanup.LargeFolders);
        Assert.All(cleanup.Folders, f => Assert.True(f.IsChecked));
        Assert.Empty(_dialogs.Messages);
        Assert.False(Directory.Exists(_tree.PathOf("Big")));
        Assert.False(Directory.Exists(_tree.PathOf("Small")));
    }

    [Fact]
    public async Task NoRecycleBin_Option_IsSavedAndSummarised()
    {
        await OpenAsync();

        _vm.Options.DeleteWhereNoRecycleBin = true;
        await _vm.ScanCompletion;

        Assert.True(SavedSettings().DeleteWhereNoRecycleBin);
        Assert.EndsWith("no Recycle Bin: delete", _vm.Options.Summary, StringComparison.Ordinal);
    }

    // ---- Options (FR-FILT, FR-SET) ----

    [Fact]
    public async Task Options_Change_RescansAndSaves()
    {
        _tree.AddFile(@"Small\small.mkv", size: 100);
        await OpenAsync();
        Assert.Equal("Move", Row("small.mkv").Result);

        _vm.Options.MinimumSizeText = "1";
        await _vm.ScanCompletion;

        Assert.Equal("Excluded", Row("small.mkv").Result);
        Assert.Equal(1, SavedSettings().MinimumSizeMegabytes);
        Assert.Contains("min 1 MB", _vm.Options.Summary, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Options_Invalid_ShowsErrorAndKeepsSettings()
    {
        await OpenAsync();

        _vm.Options.MinimumSizeText = "lots";

        Assert.NotNull(_vm.Options.Error);
        Assert.Null(SavedSettings().MinimumSizeMegabytes);

        _vm.Options.MinimumSizeText = string.Empty;
        Assert.Null(_vm.Options.Error);
    }

    [Fact]
    public async Task Options_ClashSkip_IsUsed()
    {
        _tree.AddFile("Movie.mkv", seed: 1);
        _tree.AddFile(@"Movie\Movie.mkv", seed: 2);
        await OpenAsync();
        Assert.Equal("Move – renamed", Row(@"Movie\Movie.mkv").Result);

        _vm.Options.SkipOnClash = true;
        await _vm.ScanCompletion;

        Assert.Equal("Skip – name taken", Row(@"Movie\Movie.mkv").Result);
        Assert.Equal(ClashRule.Skip, SavedSettings().ClashRule);
    }

    [Fact]
    public async Task RestoreDefaults_KeepsFolder()
    {
        await OpenAsync();
        _vm.Options.ExclusionWordsText = "trailer";
        _vm.Options.IncludeSubtitles = false;
        await _vm.ScanCompletion;

        _vm.RestoreDefaultsCommand.Execute(null);
        await _vm.ScanCompletion;

        var saved = SavedSettings();
        Assert.Equal(["sample"], saved.ExclusionWords);
        Assert.True(saved.IncludeSubtitles);
        Assert.Equal(_tree.Root, saved.LastRootFolder);
        Assert.Equal("sample", _vm.Options.ExclusionWordsText);
    }

    // ---- Warnings ----

    [Fact]
    public async Task Warnings_AreCountedAndListed()
    {
        _tree.AddFile(@"Movie\Movie.mkv");
        _tree.AddJunction("Link", _tree.PathOf("Movie"));

        await OpenAsync();

        Assert.True(_vm.HasWarnings);
        Assert.Equal("1 warning", _vm.WarningsText);
        _vm.ShowWarningsCommand.Execute(null);
        Assert.Contains(_dialogs.Messages[^1].Details!, d => d.Contains("Link", StringComparison.Ordinal));
    }
}
