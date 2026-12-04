using System.Globalization;

namespace FileMover.Core.Storage;

/// <summary>
/// Where the app keeps its own files (D8): settings.json, runs\ (undo records) and logs\.
/// Tests pass a temporary folder; the app uses <see cref="ForCurrentUser"/>.
/// </summary>
public sealed class AppStorage
{
    /// <summary>How many logs are kept (FR-SET-4).</summary>
    public const int MaxLogs = 50;

    /// <summary>How many run records are kept. Only the latest can be undone, older ones are history.</summary>
    public const int MaxRunRecords = 50;

    public AppStorage(string folder, TimeProvider? clock = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        Folder = Path.GetFullPath(folder);
        Clock = clock ?? TimeProvider.System;
    }

    /// <summary><c>%AppData%\FileMover</c>.</summary>
    public static AppStorage ForCurrentUser() =>
        new(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "FileMover"));

    public string Folder { get; }

    public TimeProvider Clock { get; }

    public string SettingsFile => Path.Combine(Folder, "settings.json");

    public string RunsFolder => Path.Combine(Folder, "runs");

    public string LogsFolder => Path.Combine(Folder, "logs");

    /// <summary>A sortable timestamp used to name records and logs, e.g. 20261204-153012-123.</summary>
    internal string NewStamp() =>
        Clock.GetLocalNow().ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture);
}
