using System.Text;

namespace FileMover.Core.Storage;

/// <summary>Writes a readable log for each run, undo and cleanup, keeping the newest 50 (FR-SET-4).</summary>
internal static class OperationLog
{
    /// <returns>The log file's path, or null if it couldn't be written (logging never stops an operation).</returns>
    public static string? Write(AppStorage storage, string operation, IEnumerable<string> lines)
    {
        try
        {
            var (path, stream) = StorageFiles.CreateUnique(storage.LogsFolder, $"{storage.NewStamp()}_{operation}", ".log");
            using (var writer = new StreamWriter(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)))
            {
                foreach (var line in lines)
                {
                    writer.WriteLine(line);
                }
            }

            StorageFiles.Prune(storage.LogsFolder, "*.log", AppStorage.MaxLogs);
            return path;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
