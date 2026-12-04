namespace FileMover.Core.Planning;

/// <summary>How to handle a name that is already taken in the root folder (FR-PLAN-3).</summary>
public enum ClashRule
{
    /// <summary>Use the lowest free <c>name (n).ext</c>.</summary>
    Rename,

    /// <summary>Leave the file where it is.</summary>
    Skip,
}

public enum PlanItemKind
{
    Video,
    Subtitle,
}

/// <summary>What will happen to a plan item (FR-PLAN-1).</summary>
public enum PlanOutcome
{
    /// <summary>Moves under its own name.</summary>
    Move,

    /// <summary>Moves under a new name, because its name is taken or (for subtitles) to match the video.</summary>
    MoveRenamed,

    /// <summary>An identical file is already there, or is also being moved there.</summary>
    SkipDuplicate,

    /// <summary>The name is taken by a different file and the clash rule is Skip.</summary>
    SkipClash,

    /// <summary>A subtitle whose video isn't moving, so it stays too (FR-SUB-6).</summary>
    SkipVideoNotMoved,

    /// <summary>A video excluded by the filters (FR-FILT-4).</summary>
    Excluded,

    /// <summary>The user unticked this video in the preview, so it stays where it is (FR-PLAN-5).</summary>
    SkipUnticked,
}

/// <summary>One file within a plan item.</summary>
/// <param name="SourcePath">Where the file is now.</param>
/// <param name="DestinationPath">
/// Where it will go (Move, MoveRenamed), the file it duplicates (SkipDuplicate),
/// the taken path (SkipClash), or null (SkipVideoNotMoved, Excluded).
/// </param>
public sealed record PlannedFile(string SourcePath, string? DestinationPath);

/// <summary>A video, or a subtitle (one file, or a .sub + .idx pair), and what will happen to it.</summary>
public sealed record PlanItem(
    PlanItemKind Kind,
    IReadOnlyList<PlannedFile> Files,
    PlanOutcome Outcome,
    string? Reason,
    long SizeBytes,
    string? VideoSourcePath)
{
    public string SourcePath => Files[0].SourcePath;

    public string? DestinationPath => Files[0].DestinationPath;

    public bool WillMove => Outcome is PlanOutcome.Move or PlanOutcome.MoveRenamed;

    public bool IsSkipped =>
        Outcome is PlanOutcome.SkipDuplicate or PlanOutcome.SkipClash or PlanOutcome.SkipVideoNotMoved
            or PlanOutcome.SkipUnticked;
}

/// <summary>Totals shown under the preview (FR-PLAN-6).</summary>
public sealed record PlanSummary(int ItemsToMove, long BytesToMove, int ItemsSkipped, int ItemsExcluded);

/// <summary>Everything that would happen. Building it changes nothing on disk (D6).</summary>
public sealed class MovePlan
{
    public MovePlan(string rootPath, ClashRule clashRule, IReadOnlyList<PlanItem> items, IReadOnlyList<string> warnings)
    {
        RootPath = rootPath;
        ClashRule = clashRule;
        Items = items;
        Warnings = warnings;
        Summary = new PlanSummary(
            items.Count(i => i.WillMove),
            items.Where(i => i.WillMove).Sum(i => i.SizeBytes),
            items.Count(i => i.IsSkipped),
            items.Count(i => i.Outcome == PlanOutcome.Excluded));
    }

    public string RootPath { get; }

    /// <summary>The clash rule used. It is applied again at move time (FR-MOVE-2).</summary>
    public ClashRule ClashRule { get; }

    /// <summary>Videos (each followed by its subtitles) sorted by path, then excluded videos.</summary>
    public IReadOnlyList<PlanItem> Items { get; }

    public IReadOnlyList<string> Warnings { get; }

    public PlanSummary Summary { get; }
}
