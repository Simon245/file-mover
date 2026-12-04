using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using FileMover.Core.Storage;

namespace FileMover.Core.History;

/// <summary>
/// The run record file (FR-UNDO-1): one JSON object per line, appended and flushed after every move,
/// so the record survives even if the app is closed or crashes mid-run.
/// <code>
/// {"kind":"run","schemaVersion":1,"id":"…","rootPath":"…","at":"…"}
/// {"kind":"move","source":"…","destination":"…","sizeBytes":123,"lastWriteTimeUtc":"…"}
/// {"kind":"undone","at":"…"}
/// </code>
/// </summary>
internal sealed class RunJournal : IDisposable
{
    public const int SchemaVersion = 1;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private readonly StreamWriter _writer;
    private int _moves;

    private RunJournal(string filePath, StreamWriter writer, string id)
    {
        FilePath = filePath;
        _writer = writer;
        Id = id;
    }

    public string FilePath { get; }

    public string Id { get; }

    /// <summary>
    /// Creates a new record for a run and removes the oldest records beyond the limit.
    /// It is created before anything moves, so a failure to write it stops the run before any file is touched.
    /// </summary>
    public static RunJournal Start(AppStorage storage, string rootPath)
    {
        var stamp = storage.NewStamp();
        var (path, stream) = StorageFiles.CreateUnique(storage.RunsFolder, stamp, ".jsonl");
        var writer = new StreamWriter(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        var journal = new RunJournal(path, writer, Path.GetFileNameWithoutExtension(path));
        journal.Append(new Entry
        {
            Kind = "run",
            SchemaVersion = SchemaVersion,
            Id = journal.Id,
            RootPath = rootPath,
            At = storage.Clock.GetLocalNow(),
        });
        StorageFiles.Prune(storage.RunsFolder, "*.jsonl", AppStorage.MaxRunRecords);
        return journal;
    }

    /// <summary>
    /// Closes the record. If nothing moved, the record is deleted, so the previous run can still be undone.
    /// Returns true if the record was kept.
    /// </summary>
    public bool Finish()
    {
        _writer.Dispose();
        if (_moves > 0)
        {
            return true;
        }

        try
        {
            File.Delete(FilePath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Harmless: RunHistory passes over records with no moves.
        }

        return false;
    }

    public void RecordMove(string source, string destination)
    {
        _moves++;
        var info = new FileInfo(destination);
        Append(new Entry
        {
            Kind = "move",
            Source = source,
            Destination = destination,
            SizeBytes = info.Length,
            LastWriteTimeUtc = info.LastWriteTimeUtc,
        });
    }

    public static void MarkUndone(string filePath, DateTimeOffset at) =>
        File.AppendAllText(
            filePath,
            JsonSerializer.Serialize(new Entry { Kind = "undone", At = at }, JsonOptions) + Environment.NewLine,
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

    /// <summary>Reads a record. Returns null if the file is missing or has no valid header.</summary>
    public static RunRecord? Load(string filePath)
    {
        string[] lines;
        try
        {
            lines = File.ReadAllLines(filePath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }

        var entries = lines.Select(TryParse).Where(e => e is not null).Select(e => e!).ToList();
        var header = entries.FirstOrDefault();
        if (header is not { Kind: "run", Id: not null, RootPath: not null, At: not null }
            || header.SchemaVersion is not SchemaVersion)
        {
            return null;
        }

        return new RunRecord
        {
            Id = header.Id,
            RootPath = header.RootPath,
            StartedAt = header.At.Value,
            Moves = entries
                .Where(e => e is { Kind: "move", Source: not null, Destination: not null, SizeBytes: not null, LastWriteTimeUtc: not null })
                .Select(e => new RecordedMove(e.Source!, e.Destination!, e.SizeBytes!.Value, e.LastWriteTimeUtc!.Value))
                .ToList(),
            UndoneAt = entries.LastOrDefault(e => e.Kind == "undone")?.At,
            FilePath = filePath,
        };
    }

    public void Dispose() => _writer.Dispose();

    private void Append(Entry entry)
    {
        _writer.WriteLine(JsonSerializer.Serialize(entry, JsonOptions));
        _writer.Flush();
    }

    private static Entry? TryParse(string line)
    {
        if (string.IsNullOrWhiteSpace(line))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<Entry>(line, JsonOptions);
        }
        catch (JsonException)
        {
            return null; // e.g. a half-written last line after a crash
        }
    }

    private sealed class Entry
    {
        public string? Kind { get; set; }

        public int? SchemaVersion { get; set; }

        public string? Id { get; set; }

        public string? RootPath { get; set; }

        public DateTimeOffset? At { get; set; }

        public string? Source { get; set; }

        public string? Destination { get; set; }

        public long? SizeBytes { get; set; }

        public DateTime? LastWriteTimeUtc { get; set; }
    }
}
