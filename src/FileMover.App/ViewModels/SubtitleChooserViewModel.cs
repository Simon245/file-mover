using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FileMover.Core.Subtitles;

namespace FileMover.App.ViewModels;

/// <summary>One subtitle the user can tick.</summary>
public sealed partial class SubtitleOptionViewModel(SubtitleCandidate candidate, string displayName) : ObservableObject
{
    public SubtitleCandidate Candidate { get; } = candidate;

    public string DisplayName { get; } = displayName;

    [ObservableProperty]
    public partial bool IsChecked { get; set; }
}

/// <summary>One video and the subtitles offered for it.</summary>
public sealed class SubtitlePageViewModel
{
    public SubtitlePageViewModel(SubtitleChoice choice, string rootPath, IReadOnlySet<string>? ticked)
    {
        ArgumentNullException.ThrowIfNull(choice);
        Choice = choice;
        VideoName = choice.Video.FileName;
        VideoFolder = Path.GetDirectoryName(Path.GetRelativePath(rootPath, choice.Video.FullPath)) ?? string.Empty;
        var videoFolder = Path.GetDirectoryName(choice.Video.FullPath)!;
        Options = choice.Options
            .Select(o => new SubtitleOptionViewModel(
                o,
                string.Join(" + ", o.Files.Select(f => Path.GetRelativePath(videoFolder, f.FullPath))))
            {
                IsChecked = ticked?.Contains(o.Path) == true,
            })
            .ToList();
    }

    public SubtitleChoice Choice { get; }

    public string VideoName { get; }

    public string VideoFolder { get; }

    public IReadOnlyList<SubtitleOptionViewModel> Options { get; }
}

/// <summary>The subtitle prompt (FR-SUB-5): one page per video, with Back / Next / None / Done.</summary>
public sealed partial class SubtitleChooserViewModel : ObservableObject
{
    /// <param name="choices">The videos needing a choice.</param>
    /// <param name="rootPath">For showing paths relative to the root.</param>
    /// <param name="current">Subtitle paths already ticked, by video path.</param>
    public SubtitleChooserViewModel(
        IReadOnlyList<SubtitleChoice> choices,
        string rootPath,
        IReadOnlyDictionary<string, HashSet<string>> current)
    {
        ArgumentNullException.ThrowIfNull(choices);
        ArgumentNullException.ThrowIfNull(current);
        if (choices.Count == 0)
        {
            throw new ArgumentException("There are no subtitle choices to make.", nameof(choices));
        }

        Pages = choices
            .Select(c => new SubtitlePageViewModel(c, rootPath, current.GetValueOrDefault(c.Video.FullPath)))
            .ToList();
    }

    public IReadOnlyList<SubtitlePageViewModel> Pages { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CurrentPage), nameof(Position))]
    [NotifyCanExecuteChangedFor(nameof(BackCommand), nameof(NextCommand))]
    public partial int Index { get; set; }

    public SubtitlePageViewModel CurrentPage => Pages[Index];

    public string Position => $"{Index + 1} of {Pages.Count}";

    /// <summary>Everything ticked, on every page.</summary>
    public IReadOnlyList<SubtitleSelection> Selections =>
        Pages
            .SelectMany(p => p.Options
                .Where(o => o.IsChecked)
                .Select(o => new SubtitleSelection(p.Choice.Video.FullPath, o.Candidate.Path)))
            .ToList();

    [RelayCommand(CanExecute = nameof(CanGoBack))]
    private void Back() => Index--;

    private bool CanGoBack() => Index > 0;

    [RelayCommand(CanExecute = nameof(CanGoNext))]
    private void Next() => Index++;

    private bool CanGoNext() => Index < Pages.Count - 1;

    /// <summary>No subtitles for this video.</summary>
    [RelayCommand]
    private void None()
    {
        foreach (var option in CurrentPage.Options)
        {
            option.IsChecked = false;
        }
    }
}
