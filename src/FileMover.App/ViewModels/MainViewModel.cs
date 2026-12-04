using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FileMover.App.Services;
using FileMover.Core;
using FileMover.Core.Cleanup;
using FileMover.Core.Execution;
using FileMover.Core.History;
using FileMover.Core.Planning;
using FileMover.Core.Scanning;
using FileMover.Core.Settings;
using FileMover.Core.Storage;
using FileMover.Core.Subtitles;

namespace FileMover.App.ViewModels;

/// <summary>What the window is doing.</summary>
public enum Activity
{
    Idle,

    /// <summary>Scanning or rebuilding the preview. Can be cancelled, and is replaced by a newer scan.</summary>
    Scanning,

    Moving,
    CheckingCleanup,
    CleaningUp,
    Undoing,
}

/// <summary>A choice in the preview's Show box.</summary>
public sealed record FilterChoice(RowFilter Value, string Label)
{
    public override string ToString() => Label;
}

/// <summary>
/// The main window (D3). All file work runs on background tasks through FileMover.Core, so the window stays
/// responsive (FR-MOVE-4). Dialogs go through <see cref="IDialogService"/> so this class can be tested.
/// </summary>
public sealed partial class MainViewModel : ObservableObject, IDisposable
{
    private static readonly StringComparer PathComparer = StringComparer.OrdinalIgnoreCase;

    private readonly AppStorage _storage;
    private readonly SettingsStore _settingsStore;
    private readonly IDialogService _dialogs;
    private readonly IRecycleBin _recycleBin;
    private readonly RootValidator _rootValidator;

    // Choices the user has made, kept across rescans by path.
    private readonly HashSet<string> _unticked = new(PathComparer);
    private readonly Dictionary<string, HashSet<string>> _subtitleSelections = new(PathComparer);
    private readonly HashSet<string> _answeredChoices = new(PathComparer);

    private AppSettings _settings = AppSettings.Default;
    private ScanResult? _scan;
    private MovePlan? _plan;
    private IReadOnlyList<PlanRowViewModel> _allRows = [];

    private CancellationTokenSource? _scanCts;
    private CancellationTokenSource? _workCts;
    private int _scanVersion;
    private bool _scanCancelledByUser;
    private bool _suppressRootScan;
    private bool _fullScanPending;
    private Task _scanTask = Task.CompletedTask;

    public MainViewModel(AppStorage storage, IDialogService dialogs, IRecycleBin recycleBin, RootValidator? rootValidator = null)
    {
        ArgumentNullException.ThrowIfNull(storage);
        ArgumentNullException.ThrowIfNull(dialogs);
        ArgumentNullException.ThrowIfNull(recycleBin);
        _storage = storage;
        _settingsStore = new SettingsStore(storage);
        _dialogs = dialogs;
        _recycleBin = recycleBin;
        _rootValidator = rootValidator ?? new RootValidator();
        Options.Changed += (_, _) => OnOptionsChanged();
    }

    public OptionsViewModel Options { get; } = new();

    public IReadOnlyList<FilterChoice> FilterChoices { get; } =
    [
        new(RowFilter.All, "All"),
        new(RowFilter.ToMove, "To move"),
        new(RowFilter.Skipped, "Skipped"),
        new(RowFilter.Excluded, "Excluded"),
    ];

    // ---- Folder ----

    /// <summary>The root folder as typed or picked.</summary>
    [ObservableProperty]
    public partial string RootFolder { get; set; } = string.Empty;

    /// <summary>Why the folder can't be used (FR-ROOT-2, FR-ROOT-3), or null.</summary>
    [ObservableProperty]
    public partial string? RootError { get; set; }

    [ObservableProperty]
    public partial bool IsOptionsExpanded { get; set; }

    // ---- Preview ----

    [ObservableProperty]
    public partial IReadOnlyList<PlanRowViewModel> Rows { get; set; } = [];

    [ObservableProperty]
    public partial FilterChoice SelectedFilter { get; set; }

    /// <summary>e.g. "42 to move (18.4 GB) · 3 skipped · 2 excluded" (FR-PLAN-6).</summary>
    [ObservableProperty]
    public partial string PlanSummary { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPendingChoices))]
    [NotifyCanExecuteChangedFor(nameof(MoveCommand))]
    public partial int PendingChoiceCount { get; set; }

    public bool HasPendingChoices => PendingChoiceCount > 0;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSubtitleChoices))]
    public partial int SubtitleChoiceCount { get; set; }

    public bool HasSubtitleChoices => SubtitleChoiceCount > 0;

    /// <summary>e.g. "2 subtitle choices needed", or "Subtitles chosen for 2 videos".</summary>
    [ObservableProperty]
    public partial string SubtitleChoicesText { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasWarnings), nameof(WarningsText))]
    public partial IReadOnlyList<string> Warnings { get; set; } = [];

    public bool HasWarnings => Warnings.Count > 0;

    public string WarningsText => Warnings.Count == 1 ? "1 warning" : $"{Warnings.Count} warnings";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(MoveCommand))]
    public partial int FilesToMove { get; set; }

    public string MoveButtonText => FilesToMove == 1 ? "Move 1 file" : $"Move {FilesToMove} files";

    // ---- Activity and progress ----

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsWorking), nameof(IsNotWorking), nameof(IsBusy), nameof(CanCancel))]
    [NotifyCanExecuteChangedFor(
        nameof(MoveCommand),
        nameof(CleanUpCommand),
        nameof(UndoCommand),
        nameof(BrowseCommand),
        nameof(RefreshCommand),
        nameof(ChooseSubtitlesCommand),
        nameof(RestoreDefaultsCommand),
        nameof(CancelCommand))]
    public partial Activity Activity { get; set; }

    /// <summary>Moving, cleaning up or undoing: the folder and options are locked.</summary>
    public bool IsWorking => Activity is not (Activity.Idle or Activity.Scanning);

    public bool IsNotWorking => !IsWorking;

    /// <summary>Anything running: shows the progress bar.</summary>
    public bool IsBusy => Activity != Activity.Idle;

    /// <summary>Undo can't be cancelled (a half-undone run would be confusing).</summary>
    public bool CanCancel => Activity is Activity.Scanning or Activity.Moving or Activity.CheckingCleanup or Activity.CleaningUp;

    [ObservableProperty]
    public partial string StatusText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial double ProgressValue { get; set; }

    [ObservableProperty]
    public partial double ProgressMaximum { get; set; } = 1;

    [ObservableProperty]
    public partial bool IsProgressIndeterminate { get; set; }

    // ---- Undo ----

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(UndoCommand))]
    public partial RunRecord? LatestRun { get; set; }

    public string UndoButtonText => LatestRun is { CanUndo: true } run
        ? $"Undo last run · {run.StartedAt.ToLocalTime().ToString("d MMM HH:mm", CultureInfo.CurrentCulture)}"
        : "Undo last run";

    /// <summary>For tests: completes when the current scan has finished.</summary>
    public Task ScanCompletion => _scanTask;

    /// <summary>Loads settings, then scans the last folder if there is one (FR-SET-1, FR-SET-2).</summary>
    public Task InitializeAsync()
    {
        SelectedFilter = FilterChoices[0];
        var loaded = _settingsStore.Load();
        _settings = loaded.Settings;
        Options.Load(_settings);
        UpdateLatestRun();
        if (loaded.Warning is not null)
        {
            _ = _dialogs.ShowMessage(new MessageRequest("Settings", loaded.Warning, MessageKind.Warning, ["OK"]));
        }

        if (_settings.LastRootFolder is { } last)
        {
            SetRootWithoutScan(last);
            return RescanAsync();
        }

        return Task.CompletedTask;
    }

    public void Dispose()
    {
        _scanCts?.Cancel();
        _scanCts?.Dispose();
    }

    /// <summary>Called when the window is closing. Returns false (and says why) if work is still running.</summary>
    public bool CanClose()
    {
        if (!IsWorking)
        {
            _scanCts?.Cancel();
            return true;
        }

        _ = _dialogs.ShowMessage(new MessageRequest(
            "File Mover is busy",
            Activity == Activity.Undoing
                ? "Please wait for the undo to finish before closing."
                : "Please wait for File Mover to finish, or click Cancel to stop after the current item, before closing.",
            MessageKind.Information,
            ["OK"]));
        return false;
    }

    // ---- Commands ----

    [RelayCommand(CanExecute = nameof(IsNotWorking))]
    private void Browse()
    {
        var picked = _dialogs.PickFolder(string.IsNullOrWhiteSpace(RootFolder) ? null : RootFolder);
        if (picked is not null)
        {
            RootFolder = picked; // Starts a scan.
        }
    }

    [RelayCommand(CanExecute = nameof(IsNotWorking))]
    private Task Refresh() => RescanAsync();

    [RelayCommand(CanExecute = nameof(CanChooseSubtitles))]
    private async Task ChooseSubtitles()
    {
        if (_scan is null || _scan.SubtitleChoices.Count == 0)
        {
            return;
        }

        // Unanswered videos first, so "Next" walks through what still needs doing.
        var choices = _scan.SubtitleChoices
            .OrderBy(c => _answeredChoices.Contains(c.Video.FullPath))
            .ThenBy(c => c.Video.RelativePath, PathComparer)
            .ToList();
        var chooser = new SubtitleChooserViewModel(choices, _scan.RootPath, _subtitleSelections);
        if (!_dialogs.ChooseSubtitles(chooser))
        {
            return;
        }

        foreach (var choice in choices)
        {
            _answeredChoices.Add(choice.Video.FullPath);
            _subtitleSelections.Remove(choice.Video.FullPath);
        }

        foreach (var selection in chooser.Selections)
        {
            if (!_subtitleSelections.TryGetValue(selection.VideoPath, out var set))
            {
                _subtitleSelections[selection.VideoPath] = set = new HashSet<string>(PathComparer);
            }

            set.Add(selection.SubtitlePath);
        }

        await ReplanAsync();
    }

    private bool CanChooseSubtitles() => IsNotWorking && HasSubtitleChoices;

    [RelayCommand(CanExecute = nameof(CanMove))]
    private async Task Move()
    {
        var plan = _plan;
        if (plan is null)
        {
            return;
        }

        using var cts = new CancellationTokenSource();
        _workCts = cts;
        Activity = Activity.Moving;
        StartProgress($"Moving 0 of {plan.Summary.ItemsToMove}…", plan.Summary.ItemsToMove);
        var progress = new Progress<MoveProgress>(p =>
        {
            ProgressValue = p.Completed;
            StatusText = $"Moved {p.Completed} of {p.Total} · {Path.GetRelativePath(plan.RootPath, p.CurrentFile)}";
        });

        RunResult? result = null;
        try
        {
            result = await Task.Run(() => MoveExecutor.Execute(plan, _storage, progress, cts.Token), CancellationToken.None);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ShowError("Nothing was moved", $"File Mover couldn't save its record of the run, so it didn't start. ({ex.Message})");
        }
        finally
        {
            _workCts = null;
            EndActivity();
        }

        UpdateLatestRun();
        if (result is not null)
        {
            _dialogs.ShowSummary(SummaryViewModel.ForRun(result));
        }

        await RescanAsync();
    }

    private bool CanMove() => Activity == Activity.Idle && FilesToMove > 0 && PendingChoiceCount == 0 && _plan is not null;

    [RelayCommand(CanExecute = nameof(CanCleanUp))]
    private async Task CleanUp()
    {
        var root = _rootValidator.Validate(RootFolder);
        if (!root.IsValid)
        {
            RootError = root.Error;
            return;
        }

        var options = _settings.ToScanOptions();
        using var checkCts = new CancellationTokenSource();
        _workCts = checkCts;
        Activity = Activity.CheckingCleanup;
        StartProgress("Looking for leftover folders…", null);
        CleanupPlan? plan = null;
        try
        {
            plan = await Task.Run(() => CleanupPlanner.CreatePlan(root.NormalizedPath!, options, checkCts.Token), CancellationToken.None);
        }
        catch (OperationCanceledException)
        {
            // The user cancelled.
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ShowError("Cleanup", $"The folder couldn't be checked. ({ex.Message})");
        }
        finally
        {
            _workCts = null;
            EndActivity();
        }

        if (plan is null)
        {
            return;
        }

        if (plan.Folders.Count == 0)
        {
            var cleanup = new CleanupViewModel(plan);
            _ = _dialogs.ShowMessage(new MessageRequest(
                "Clean up folders",
                "There are no leftover folders to clean up.",
                MessageKind.Information,
                ["OK"],
                cleanup.HasNotOffered ? cleanup.NotOffered : null));
            return;
        }

        // D22: where there's no Recycle Bin, cleanup deletes permanently, so ask first unless the option is on.
        var deletesPermanently = !_recycleBin.IsAvailableFor(plan.RootPath);
        if (deletesPermanently && !_settings.DeleteWhereNoRecycleBin && !ConfirmNoRecycleBin())
        {
            return;
        }

        var confirmation = new CleanupViewModel(plan, deletesPermanently);
        if (!_dialogs.ConfirmCleanup(confirmation))
        {
            return;
        }

        var selected = confirmation.SelectedFolders.ToList();
        var large = selected.Where(f => f.IsLarge).ToList();
        var largeConfirmed = false;
        if (large.Count > 0 && !deletesPermanently)
        {
            switch (AskAboutLargeFolders(large))
            {
                case LargeFolderAnswer.Delete:
                    largeConfirmed = true;
                    break;
                case LargeFolderAnswer.LeaveThem:
                    selected.RemoveAll(f => f.IsLarge);
                    break;
                default:
                    return;
            }
        }

        if (selected.Count == 0)
        {
            return;
        }

        using var cts = new CancellationTokenSource();
        _workCts = cts;
        Activity = Activity.CleaningUp;
        StartProgress(deletesPermanently ? "Deleting folders…" : "Sending folders to the Recycle Bin…", selected.Count);
        var verb = deletesPermanently ? "Deleted" : "Recycled";
        var progress = new Progress<CleanupProgress>(p =>
        {
            ProgressValue = p.Completed;
            StatusText = $"{verb} {p.Completed} of {p.Total} · {Path.GetRelativePath(plan.RootPath, p.CurrentFolder)}";
        });
        var consent = new CleanupConsent(LargeFolders: largeConfirmed, PermanentDeletion: deletesPermanently);

        CleanupResult result;
        try
        {
            result = await Task.Run(
                () => CleanupExecutor.Execute(plan, selected, _recycleBin, _storage, consent, progress, cts.Token),
                CancellationToken.None);
        }
        finally
        {
            _workCts = null;
            EndActivity();
        }

        _dialogs.ShowSummary(SummaryViewModel.ForCleanup(result));
        await RescanAsync();
    }

    private bool CanCleanUp() => Activity == Activity.Idle && !string.IsNullOrWhiteSpace(RootFolder) && RootError is null;

    [RelayCommand(CanExecute = nameof(CanUndo))]
    private async Task Undo()
    {
        var run = LatestRun;
        if (run is not { CanUndo: true })
        {
            return;
        }

        var when = run.StartedAt.ToLocalTime().ToString("d MMM 'at' HH:mm", CultureInfo.CurrentCulture);
        var answer = _dialogs.ShowMessage(new MessageRequest(
            "Undo last run",
            $"Put back {Plural(run.Moves.Count, "file")} moved on {when} into their original folders?\n\n{run.RootPath}\n\n" +
            "Files that have changed since, or whose original place is now taken, are left where they are.",
            MessageKind.Information,
            ["Undo", "Cancel"]));
        if (answer != 0)
        {
            return;
        }

        Activity = Activity.Undoing;
        StartProgress("Undoing…", run.Moves.Count);
        var progress = new Progress<UndoProgress>(p =>
        {
            ProgressValue = p.Completed;
            StatusText = $"Put back {p.Completed} of {p.Total}";
        });

        UndoResult? result = null;
        try
        {
            result = await Task.Run(() => UndoService.UndoLatest(_storage, progress), CancellationToken.None);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            ShowError("Undo", $"The run couldn't be undone. ({ex.Message})");
        }
        finally
        {
            EndActivity();
        }

        UpdateLatestRun();
        if (result is not null)
        {
            _dialogs.ShowSummary(SummaryViewModel.ForUndo(result));
        }

        await RescanAsync();
    }

    private bool CanUndo() => Activity == Activity.Idle && LatestRun is { CanUndo: true };

    [RelayCommand(CanExecute = nameof(CanCancel))]
    private void Cancel()
    {
        if (Activity == Activity.Scanning)
        {
            _scanCancelledByUser = true;
            _scanCts?.Cancel();
        }
        else
        {
            _workCts?.Cancel();
            StatusText = "Stopping after the current item…";
        }
    }

    [RelayCommand]
    private void ShowWarnings() =>
        _ = _dialogs.ShowMessage(new MessageRequest("Warnings", "Some things were skipped or couldn't be read:", MessageKind.Warning, ["OK"], Warnings));

    [RelayCommand(CanExecute = nameof(IsNotWorking))]
    private void RestoreDefaults()
    {
        _settings = _settings.WithDefaultsRestored();
        Options.Load(_settings);
        SaveSettings();
        _ = RescanAsync();
    }

    [RelayCommand]
    private void ToggleOptions() => IsOptionsExpanded = !IsOptionsExpanded;

    // ---- Scanning and planning ----

    /// <summary>Scans the folder again and rebuilds the preview. Replaces any scan already running.</summary>
    public Task RescanAsync() => StartScan(rescan: true);

    /// <summary>Rebuilds the preview from the last scan (after unticking or choosing subtitles).</summary>
    public Task ReplanAsync() => StartScan(rescan: _scan is null);

    private Task StartScan(bool rescan)
    {
        // If a full scan was replaced before it finished, the last scan is out of date: scan again.
        rescan |= _fullScanPending;
        _fullScanPending = rescan;
        // The old source isn't disposed here: its scan may still be checking the token.
        _scanCts?.Cancel();
        _scanCts = new CancellationTokenSource();
        _scanCancelledByUser = false;
        _scanTask = ScanAsync(rescan, ++_scanVersion, _scanCts.Token);
        return _scanTask;
    }

    private async Task ScanAsync(bool rescan, int version, CancellationToken cancellationToken)
    {
        var root = _rootValidator.Validate(RootFolder);
        if (!root.IsValid)
        {
            RootError = string.IsNullOrWhiteSpace(RootFolder) ? null : root.Error;
            if (Activity == Activity.Scanning)
            {
                EndActivity(); // A scan this one replaced may have been showing progress.
            }

            ClearPreview();
            return;
        }

        RootError = null;
        var rootPath = root.NormalizedPath!;
        var options = _settings.ToScanOptions();
        var clashRule = _settings.ClashRule;
        var previousScan = rescan || _scan is null || !PathComparer.Equals(_scan.RootPath, rootPath) ? null : _scan;
        var selections = _subtitleSelections
            .SelectMany(kv => kv.Value.Select(s => new SubtitleSelection(kv.Key, s)))
            .ToList();
        var unticked = _unticked.ToList();

        Activity = Activity.Scanning;
        StartProgress(previousScan is null ? "Scanning…" : "Updating the preview…", null);
        var progress = new Progress<ScanProgress>(p =>
        {
            if (version == _scanVersion)
            {
                StatusText = $"Scanning… {Plural(p.FoldersScanned, "folder")}, {Plural(p.VideosFound, "video")} found";
            }
        });

        try
        {
            var (scan, plan) = await Task.Run(
                () =>
                {
                    var scan = previousScan ?? FolderScanner.Scan(rootPath, options, progress, cancellationToken);
                    var plan = MovePlanner.CreatePlan(scan, clashRule, ValidSelections(scan, selections), unticked, cancellationToken);
                    return (scan, plan);
                },
                CancellationToken.None);

            if (version != _scanVersion)
            {
                return; // A newer scan has started.
            }

            _fullScanPending = false;
            Apply(scan, plan);
        }
        catch (OperationCanceledException)
        {
            if (version == _scanVersion && _scanCancelledByUser)
            {
                ClearPreview();
                PlanSummary = "Scan cancelled. Click Refresh to scan again.";
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            if (version == _scanVersion)
            {
                ClearPreview();
                RootError = $"The folder couldn't be scanned. ({ex.Message})";
            }
        }
        finally
        {
            if (version == _scanVersion)
            {
                EndActivity();
            }
        }
    }

    /// <summary>Keeps only selections that are still offered in this scan (files may have changed since).</summary>
    private static List<SubtitleSelection> ValidSelections(ScanResult scan, List<SubtitleSelection> selections)
    {
        var offered = scan.SubtitleChoices.ToDictionary(
            c => c.Video.FullPath,
            c => c.Options.Select(o => o.Path).ToHashSet(PathComparer),
            PathComparer);
        return selections
            .Where(s => offered.TryGetValue(s.VideoPath, out var paths) && paths.Contains(s.SubtitlePath))
            .ToList();
    }

    private void Apply(ScanResult scan, MovePlan plan)
    {
        _scan = scan;
        _plan = plan;

        var videos = scan.Videos.Select(v => v.FullPath).ToHashSet(PathComparer);
        _unticked.RemoveWhere(p => !videos.Contains(p));

        _allRows = plan.Items.Select(i => new PlanRowViewModel(i, plan.RootPath, OnRowToggled)).ToList();
        ApplyFilter();

        var summary = plan.Summary;
        PlanSummary = plan.Items.Count == 0
            ? "No videos found in the subfolders."
            : $"{summary.ItemsToMove} to move ({SizeFormat.Format(summary.BytesToMove)}) · {summary.ItemsSkipped} skipped · {summary.ItemsExcluded} excluded";
        FilesToMove = plan.Items.Where(i => i.WillMove).Sum(i => i.Files.Count);
        OnPropertyChanged(nameof(MoveButtonText));

        SubtitleChoiceCount = scan.SubtitleChoices.Count;
        PendingChoiceCount = scan.SubtitleChoices.Count(c => !_answeredChoices.Contains(c.Video.FullPath));
        SubtitleChoicesText = PendingChoiceCount switch
        {
            0 => SubtitleChoiceCount == 1 ? "Subtitles chosen for 1 video" : $"Subtitles chosen for {SubtitleChoiceCount} videos",
            1 => "1 subtitle choice needed",
            var n => $"{n} subtitle choices needed",
        };

        Warnings = scan.Warnings.Select(w => $"{w.Path}: {w.Message}").Concat(plan.Warnings).ToList();
        ChooseSubtitlesCommand.NotifyCanExecuteChanged();
        CleanUpCommand.NotifyCanExecuteChanged();
    }

    private void ClearPreview()
    {
        _scan = null;
        _plan = null;
        _allRows = [];
        Rows = [];
        PlanSummary = string.Empty;
        FilesToMove = 0;
        OnPropertyChanged(nameof(MoveButtonText));
        SubtitleChoiceCount = 0;
        PendingChoiceCount = 0;
        SubtitleChoicesText = string.Empty;
        Warnings = [];
        ChooseSubtitlesCommand.NotifyCanExecuteChanged();
        CleanUpCommand.NotifyCanExecuteChanged();
    }

    private void OnRowToggled(PlanRowViewModel row)
    {
        if (row.IsChecked)
        {
            _unticked.Remove(row.Item.SourcePath);
        }
        else
        {
            _unticked.Add(row.Item.SourcePath);
        }

        _ = ReplanAsync();
    }

    private void ApplyFilter()
    {
        var filter = SelectedFilter?.Value ?? RowFilter.All;
        Rows = _allRows.Where(r => r.Matches(filter)).ToList();
    }

    partial void OnSelectedFilterChanged(FilterChoice value) => ApplyFilter();

    partial void OnRootFolderChanged(string value)
    {
        if (_suppressRootScan)
        {
            return;
        }

        // A different folder: earlier choices no longer apply.
        _unticked.Clear();
        _subtitleSelections.Clear();
        _answeredChoices.Clear();
        var result = _rootValidator.Validate(value);
        if (result.IsValid)
        {
            _settings = _settings with { LastRootFolder = result.NormalizedPath };
            SaveSettings();
        }

        CleanUpCommand.NotifyCanExecuteChanged();
        _ = RescanAsync();
    }

    partial void OnRootErrorChanged(string? value) => CleanUpCommand.NotifyCanExecuteChanged();

    partial void OnLatestRunChanged(RunRecord? value) => OnPropertyChanged(nameof(UndoButtonText));

    private void SetRootWithoutScan(string folder)
    {
        _suppressRootScan = true;
        try
        {
            RootFolder = folder;
        }
        finally
        {
            _suppressRootScan = false;
        }
    }

    private void OnOptionsChanged()
    {
        _settings = Options.ApplyTo(_settings);
        SaveSettings();
        _ = RescanAsync();
    }

    // ---- Helpers ----

    private enum LargeFolderAnswer
    {
        LeaveThem,
        Delete,
        Cancel,
    }

    /// <summary>D22: asked before cleanup on a drive with no Recycle Bin, unless the option is on.</summary>
    private bool ConfirmNoRecycleBin() =>
        _dialogs.ShowMessage(new MessageRequest(
            "No Recycle Bin",
            "This folder is on a drive with no Recycle Bin, such as a network drive. Folders that are cleaned up " +
            "here will be deleted permanently.\n\n" +
            "Deleted folders can't be restored, and File Mover's Undo can't bring them back.\n\n" +
            "Do you want to continue? You'll see the list of folders before anything is deleted.\n\n" +
            "To stop this question appearing, turn on \"Clean up permanently where there's no Recycle Bin\" in Options.",
            MessageKind.Warning,
            ["Cancel", "Continue"])) == 1;

    /// <summary>D19: folders over 1 GB may be deleted permanently by Windows, so ask separately.</summary>
    private LargeFolderAnswer AskAboutLargeFolders(List<CleanupFolder> large)
    {
        // Written out in full for one folder and for several, so the grammar is right in both.
        var (message, leave, delete) = large.Count == 1
            ? ("This folder is over 1 GB. That may be too big for the Recycle Bin, and if so Windows may delete it " +
               "permanently without asking.\n\n" +
               "If it is permanently deleted, it can't be restored from the Recycle Bin, and File Mover's Undo " +
               "can't bring it back either.\n\n" +
               "Do you want File Mover to delete it anyway? If not, it will be left alone and you can delete it yourself.",
               "Leave it",
               "Yes, delete it")
            : ("These folders are over 1 GB. That may be too big for the Recycle Bin, and if so Windows may delete " +
               "them permanently without asking.\n\n" +
               "If they are permanently deleted, they can't be restored from the Recycle Bin, and File Mover's Undo " +
               "can't bring them back either.\n\n" +
               "Do you want File Mover to delete them anyway? If not, they will be left alone and you can delete " +
               "them yourself.",
               "Leave them",
               "Yes, delete them");
        var answer = _dialogs.ShowMessage(new MessageRequest(
            "Large folders",
            message,
            MessageKind.Warning,
            [leave, delete, "Cancel cleanup"],
            large.Select(f => $"{f.RelativePath}  ({SizeFormat.Format(f.SizeBytes)})").ToList()));
        return answer switch
        {
            0 => LargeFolderAnswer.LeaveThem,
            1 => LargeFolderAnswer.Delete,
            _ => LargeFolderAnswer.Cancel,
        };
    }

    private void UpdateLatestRun()
    {
        LatestRun = RunHistory.GetLatest(_storage);
        UndoCommand.NotifyCanExecuteChanged();
    }

    private void SaveSettings()
    {
        try
        {
            _settingsStore.Save(_settings);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            StatusText = $"Your settings couldn't be saved. ({ex.Message})";
        }
    }

    private void StartProgress(string text, int? total)
    {
        StatusText = text;
        ProgressValue = 0;
        ProgressMaximum = Math.Max(total ?? 1, 1);
        IsProgressIndeterminate = total is null;
    }

    private void EndActivity()
    {
        Activity = Activity.Idle;
        StatusText = string.Empty;
        IsProgressIndeterminate = false;
    }

    private void ShowError(string title, string message) =>
        _ = _dialogs.ShowMessage(new MessageRequest(title, message, MessageKind.Error, ["OK"]));

    private static string Plural(int count, string noun) => count == 1 ? $"1 {noun}" : $"{count} {noun}s";
}
