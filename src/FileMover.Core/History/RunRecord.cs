namespace FileMover.Core.History;

/// <summary>One completed file move, as recorded for undo.</summary>
/// <param name="Source">Where the file was.</param>
/// <param name="Destination">Where it was moved to.</param>
/// <param name="SizeBytes">Its size after the move, to detect later changes.</param>
/// <param name="LastWriteTimeUtc">Its last-modified time after the move, to detect later changes.</param>
public sealed record RecordedMove(string Source, string Destination, long SizeBytes, DateTime LastWriteTimeUtc);

/// <summary>A saved run, read back from <c>runs\</c> (FR-UNDO-1).</summary>
public sealed class RunRecord
{
    public required string Id { get; init; }

    public required string RootPath { get; init; }

    public required DateTimeOffset StartedAt { get; init; }

    /// <summary>The moves in the order they happened.</summary>
    public required IReadOnlyList<RecordedMove> Moves { get; init; }

    /// <summary>When it was undone, or null.</summary>
    public DateTimeOffset? UndoneAt { get; init; }

    public required string FilePath { get; init; }

    /// <summary>True if there is something to undo and it hasn't been undone yet (FR-UNDO-3).</summary>
    public bool CanUndo => Moves.Count > 0 && UndoneAt is null;
}
