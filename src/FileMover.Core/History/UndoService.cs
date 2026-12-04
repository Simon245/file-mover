using System.Globalization;
using FileMover.Core.Storage;

namespace FileMover.Core.History;

public enum UndoStatus
{
    Restored,

    /// <summary>Left alone: the file changed or disappeared, or its original place is taken.</summary>
    Skipped,

    Failed,
}

public sealed record UndoItemResult(RecordedMove Move, UndoStatus Status, string? Reason);

public sealed record UndoProgress(int Completed, int Total, string CurrentFile);

public sealed class UndoResult
{
    public required string RunId { get; init; }

    public required IReadOnlyList<UndoItemResult> Items { get; init; }

    public required string? LogPath { get; init; }

    public int Count(UndoStatus status) => Items.Count(i => i.Status == status);
}

/// <summary>
/// Reverses the most recent run, once (FR-UNDO-2, FR-UNDO-3, D16). Never overwrites a file.
/// Not cancellable: it is quick, and a half-undone run would be confusing.
/// </summary>
public static class UndoService
{
    /// <exception cref="InvalidOperationException">There is nothing to undo.</exception>
    public static UndoResult UndoLatest(AppStorage storage, IProgress<UndoProgress>? progress = null)
    {
        ArgumentNullException.ThrowIfNull(storage);

        var run = RunHistory.GetLatest(storage);
        if (run is null || !run.CanUndo)
        {
            throw new InvalidOperationException("There is no move to undo.");
        }

        // Mark it first, so a crash part-way can't lead to undoing the same run twice.
        RunJournal.MarkUndone(run.FilePath, storage.Clock.GetLocalNow());

        var results = new List<UndoItemResult>();
        var moves = run.Moves.Reverse().ToList();
        foreach (var move in moves)
        {
            results.Add(Restore(move));
            progress?.Report(new UndoProgress(results.Count, moves.Count, move.Destination));
        }

        var logPath = OperationLog.Write(storage, "undo", LogLines(run, results, storage));
        return new UndoResult { RunId = run.Id, Items = results, LogPath = logPath };
    }

    private static UndoItemResult Restore(RecordedMove move)
    {
        var current = new FileInfo(move.Destination);
        if (!current.Exists)
        {
            return new UndoItemResult(move, UndoStatus.Skipped, "It is no longer in the folder");
        }

        if (current.Length != move.SizeBytes || current.LastWriteTimeUtc != move.LastWriteTimeUtc)
        {
            return new UndoItemResult(move, UndoStatus.Skipped, "It has changed since it was moved");
        }

        if (Path.Exists(move.Source))
        {
            return new UndoItemResult(move, UndoStatus.Skipped, "Something else is now at its original location");
        }

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(move.Source)!); // Recreate folders removed by cleanup.
            File.Move(move.Destination, move.Source, overwrite: false);
            return new UndoItemResult(move, UndoStatus.Restored, null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new UndoItemResult(move, UndoStatus.Failed, ex.Message);
        }
    }

    private static IEnumerable<string> LogLines(RunRecord run, List<UndoItemResult> results, AppStorage storage)
    {
        yield return "File Mover - undo";
        yield return $"Run:     {run.Id} in {run.RootPath}";
        yield return $"Undone:  {storage.Clock.GetLocalNow().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)}";
        yield return string.Join(", ", Enum.GetValues<UndoStatus>().Select(s => $"{s}: {results.Count(r => r.Status == s)}"));
        yield return string.Empty;
        foreach (var r in results)
        {
            var reason = r.Reason is null ? string.Empty : $"  ({r.Reason})";
            yield return $"[{r.Status}] {r.Move.Destination} -> {r.Move.Source}{reason}";
        }
    }
}
