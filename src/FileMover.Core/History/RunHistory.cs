using FileMover.Core.Storage;

namespace FileMover.Core.History;

/// <summary>Finds saved runs.</summary>
public static class RunHistory
{
    /// <summary>
    /// The most recent run that moved something, or null if there is none or it can't be read.
    /// Only this one can be undone. Runs that moved nothing aren't recorded; older empty records
    /// (or one left by a crash before the first move) are passed over.
    /// </summary>
    public static RunRecord? GetLatest(AppStorage storage)
    {
        ArgumentNullException.ThrowIfNull(storage);
        foreach (var path in StorageFiles.NewestFirst(storage.RunsFolder, "*.jsonl"))
        {
            var record = RunJournal.Load(path);
            if (record is null)
            {
                return null; // Never fall back past an unreadable record to an older run.
            }

            if (record.Moves.Count > 0)
            {
                return record;
            }
        }

        return null;
    }
}
