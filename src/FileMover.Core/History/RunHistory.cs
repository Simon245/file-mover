using FileMover.Core.Storage;

namespace FileMover.Core.History;

/// <summary>Finds saved runs.</summary>
public static class RunHistory
{
    /// <summary>The most recent run, or null if there is none or it can't be read. Only this one can be undone.</summary>
    public static RunRecord? GetLatest(AppStorage storage)
    {
        ArgumentNullException.ThrowIfNull(storage);
        var runs = StorageFiles.NewestFirst(storage.RunsFolder, "*.jsonl");
        return runs.Count == 0 ? null : RunJournal.Load(runs[0]);
    }
}
