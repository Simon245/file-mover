using FileMover.Core.Cleanup;
using FileMover.Core.Execution;
using FileMover.Core.History;

namespace FileMover.App.ViewModels;

/// <summary>A file or folder that didn't go to plan, with why.</summary>
public sealed record SummaryLine(string Name, string Status, string? Reason);

/// <summary>The end-of-run summary (FR-MOVE-6), also used after undo and cleanup.</summary>
public sealed class SummaryViewModel
{
    public SummaryViewModel(string title, string headline, IReadOnlyList<SummaryLine> problems, string? logPath, string? note = null)
    {
        Title = title;
        Headline = headline;
        Problems = problems;
        LogPath = logPath;
        Note = note;
    }

    public string Title { get; }

    public string Headline { get; }

    /// <summary>Optional extra line, e.g. how to restore recycled folders.</summary>
    public string? Note { get; }

    public IReadOnlyList<SummaryLine> Problems { get; }

    public bool HasProblems => Problems.Count > 0;

    public string? LogPath { get; }

    public bool HasLog => LogPath is not null;

    public static SummaryViewModel ForRun(RunResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        var moved = result.Items.Where(i => i.Status is ItemStatus.Moved or ItemStatus.MovedRenamed).Sum(i => i.Files.Count);
        var renamed = result.Items.Count(i => i.Status == ItemStatus.MovedRenamed && i.Item.Kind == Core.Planning.PlanItemKind.Video);
        var parts = new List<string> { $"Moved {Plural(moved, "file")}" + (renamed > 0 ? $" ({renamed} renamed)" : string.Empty) + "." };
        AddCount(parts, result.Count(ItemStatus.Skipped), "skipped");
        AddCount(parts, result.Count(ItemStatus.Failed), "failed");
        AddCount(parts, result.Count(ItemStatus.NotRun), "not moved because you cancelled");

        var headline = (result.WasCancelled ? "The run was cancelled. " : string.Empty) + string.Join(" ", parts);
        var problems = result.Problems
            .Select(i => new SummaryLine(
                Path.GetRelativePath(result.RootPath, i.Item.SourcePath),
                Status(i.Status),
                i.Reason))
            .ToList();
        return new SummaryViewModel("Move finished", headline, problems, result.LogPath);
    }

    public static SummaryViewModel ForUndo(UndoResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        var parts = new List<string> { $"Put back {Plural(result.Count(UndoStatus.Restored), "file")}." };
        AddCount(parts, result.Count(UndoStatus.Skipped), "left where they are");
        AddCount(parts, result.Count(UndoStatus.Failed), "failed");
        var problems = result.Items
            .Where(i => i.Status != UndoStatus.Restored)
            .Select(i => new SummaryLine(i.Move.Destination, i.Status == UndoStatus.Skipped ? "Left" : "Failed", i.Reason))
            .ToList();
        return new SummaryViewModel("Undo finished", string.Join(" ", parts), problems, result.LogPath);
    }

    public static SummaryViewModel ForCleanup(CleanupResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        var recycled = result.Count(CleanupStatus.Recycled);
        var deleted = result.Count(CleanupStatus.Deleted);
        var parts = new List<string>();
        if (recycled > 0 || deleted == 0)
        {
            parts.Add($"Sent {Plural(recycled, "folder")} to the Recycle Bin.");
        }

        if (deleted > 0)
        {
            parts.Add($"Deleted {Plural(deleted, "folder")} permanently.");
        }

        AddCount(parts, result.Count(CleanupStatus.Skipped), "skipped");
        AddCount(parts, result.Count(CleanupStatus.Failed), "failed");
        AddCount(parts, result.Count(CleanupStatus.NotRun), "not done because you cancelled");
        var problems = result.Items
            .Where(i => i.Status is not (CleanupStatus.Recycled or CleanupStatus.Deleted))
            .Select(i => new SummaryLine(i.Folder.RelativePath, i.Status.ToString(), i.Reason))
            .ToList();
        return new SummaryViewModel(
            "Cleanup finished",
            string.Join(" ", parts),
            problems,
            result.LogPath,
            recycled > 0 ? "Recycled folders can be restored from the Recycle Bin." : null);
    }

    private static void AddCount(List<string> parts, int count, string what)
    {
        if (count > 0)
        {
            parts.Add($"{count} {what}.");
        }
    }

    private static string Plural(int count, string noun) => count == 1 ? $"1 {noun}" : $"{count} {noun}s";

    private static string Status(ItemStatus status) => status switch
    {
        ItemStatus.NotRun => "Not moved",
        _ => status.ToString(),
    };
}
