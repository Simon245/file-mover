using FileMover.Core.Planning;

namespace FileMover.Core.Execution;

/// <summary>What actually happened to a plan item (FR-MOVE-6).</summary>
public enum ItemStatus
{
    Moved,
    MovedRenamed,

    /// <summary>Not moved: a duplicate, a clash with the Skip rule, or its video didn't move.</summary>
    Skipped,

    /// <summary>The move was attempted and failed, e.g. the file was locked or access was denied (FR-MOVE-3).</summary>
    Failed,

    /// <summary>The run was cancelled before this item (FR-MOVE-5).</summary>
    NotRun,

    Excluded,
}

/// <summary>The result for one plan item.</summary>
/// <param name="Item">The plan item.</param>
/// <param name="Status">What happened.</param>
/// <param name="Reason">Why, for anything other than a plain move.</param>
/// <param name="Files">The files with their actual destinations (which may differ from the plan).</param>
public sealed record ItemResult(PlanItem Item, ItemStatus Status, string? Reason, IReadOnlyList<PlannedFile> Files)
{
    public string? DestinationPath => Files[0].DestinationPath;
}

/// <summary>Reported after each item that the run attempts (FR-MOVE-4).</summary>
public sealed record MoveProgress(int Completed, int Total, string CurrentFile);

/// <summary>The end-of-run summary (FR-MOVE-6).</summary>
public sealed class RunResult
{
    /// <summary>The run record's id, or null if nothing moved (then no record is kept and Undo still offers the previous run).</summary>
    public required string? RunId { get; init; }

    public required string RootPath { get; init; }

    public required IReadOnlyList<ItemResult> Items { get; init; }

    public required bool WasCancelled { get; init; }

    /// <summary>The log file, or null if it couldn't be written.</summary>
    public required string? LogPath { get; init; }

    public int Count(ItemStatus status) => Items.Count(i => i.Status == status);

    /// <summary>Items that were skipped or failed, with reasons, for the summary list.</summary>
    public IEnumerable<ItemResult> Problems =>
        Items.Where(i => i.Status is ItemStatus.Skipped or ItemStatus.Failed or ItemStatus.NotRun);
}
