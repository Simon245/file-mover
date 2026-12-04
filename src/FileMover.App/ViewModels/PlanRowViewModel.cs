using CommunityToolkit.Mvvm.ComponentModel;
using FileMover.Core;
using FileMover.Core.Planning;

namespace FileMover.App.ViewModels;

/// <summary>Which rows the preview shows.</summary>
public enum RowFilter
{
    All,
    ToMove,
    Skipped,
    Excluded,
}

/// <summary>One row of the preview: a video, or a subtitle shown under its video.</summary>
public sealed partial class PlanRowViewModel : ObservableObject
{
    private readonly Action<PlanRowViewModel>? _toggled;

    public PlanRowViewModel(PlanItem item, string rootPath, Action<PlanRowViewModel>? toggled = null)
    {
        ArgumentNullException.ThrowIfNull(item);
        Item = item;
        IsSubtitle = item.Kind == PlanItemKind.Subtitle;
        CanToggle = !IsSubtitle && (item.WillMove || item.Outcome == PlanOutcome.SkipUnticked);
        IsChecked = item.WillMove;

        var from = string.Join(" + ", item.Files.Select(f => Path.GetRelativePath(rootPath, f.SourcePath)));
        From = IsSubtitle ? "    └ " + from : from;
        To = item.WillMove ? string.Join(" + ", item.Files.Select(f => Path.GetFileName(f.DestinationPath!))) : "—";
        Size = SizeFormat.Format(item.SizeBytes);
        Result = Describe(item);
        Reason = item.Reason;
        FileCount = item.Files.Count;

        _toggled = toggled; // Set last, so setting IsChecked above doesn't report a toggle.
    }

    public PlanItem Item { get; }

    /// <summary>Only videos that will move, or that the user unticked, have a tick box (FR-PLAN-5).</summary>
    public bool CanToggle { get; }

    public bool IsSubtitle { get; }

    public bool WillMove => Item.WillMove;

    public string From { get; }

    public string To { get; }

    public string Size { get; }

    public string Result { get; }

    /// <summary>Shown as a tooltip on the result.</summary>
    public string? Reason { get; }

    public int FileCount { get; }

    [ObservableProperty]
    public partial bool IsChecked { get; set; }

    public bool Matches(RowFilter filter) => filter switch
    {
        RowFilter.ToMove => Item.WillMove,
        RowFilter.Skipped => Item.IsSkipped,
        RowFilter.Excluded => Item.Outcome == PlanOutcome.Excluded,
        _ => true,
    };

    partial void OnIsCheckedChanged(bool value)
    {
        if (CanToggle)
        {
            _toggled?.Invoke(this);
        }
    }

    internal static string Describe(PlanItem item) => (item.Kind, item.Outcome) switch
    {
        (PlanItemKind.Subtitle, PlanOutcome.Move or PlanOutcome.MoveRenamed) => "Subtitle",
        (_, PlanOutcome.Move) => "Move",
        (_, PlanOutcome.MoveRenamed) => "Move – renamed",
        (_, PlanOutcome.SkipDuplicate) => "Skip – duplicate",
        (_, PlanOutcome.SkipClash) => "Skip – name taken",
        (_, PlanOutcome.SkipVideoNotMoved) => "Skip – video not moved",
        (_, PlanOutcome.SkipUnticked) => "Skip – unticked",
        (_, PlanOutcome.Excluded) => "Excluded",
        _ => item.Outcome.ToString(),
    };
}
