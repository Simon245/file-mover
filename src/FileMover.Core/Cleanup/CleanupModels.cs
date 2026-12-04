using FileMover.Core.Scanning;

namespace FileMover.Core.Cleanup;

/// <summary>A leftover folder offered for cleanup, with everything inside it (FR-CLEAN-3).</summary>
/// <param name="FullPath">The folder.</param>
/// <param name="RelativePath">Relative to the root.</param>
/// <param name="FileCount">Files inside, at any depth, including hidden ones.</param>
/// <param name="SizeBytes">Total size of those files.</param>
public sealed record CleanupFolder(string FullPath, string RelativePath, int FileCount, long SizeBytes)
{
    /// <summary>Folders larger than this may be too big for the Recycle Bin (D19).</summary>
    public const long LargeFolderBytes = 1024L * 1024 * 1024;

    /// <summary>
    /// Windows may permanently delete a folder this size, without asking, instead of recycling it.
    /// It is only cleaned up if the user confirms that separately (D19).
    /// </summary>
    public bool IsLarge => SizeBytes > LargeFolderBytes;
}

/// <summary>The folders that can be sent to the Recycle Bin. Building it changes nothing.</summary>
public sealed class CleanupPlan
{
    public required string RootPath { get; init; }

    public required ScanOptions Options { get; init; }

    public required IReadOnlyList<CleanupFolder> Folders { get; init; }

    /// <summary>Folders held back because something inside couldn't be checked (unreadable folders, links).</summary>
    public required IReadOnlyList<ScanWarning> Warnings { get; init; }
}

/// <summary>What the user agreed to for one cleanup, beyond the normal confirmation.</summary>
/// <param name="LargeFolders">Windows may permanently delete large folders instead of recycling them (D19).</param>
/// <param name="PermanentDeletion">Where there is no Recycle Bin, folders are deleted permanently (D22).</param>
public sealed record CleanupConsent(bool LargeFolders = false, bool PermanentDeletion = false)
{
    public static CleanupConsent None { get; } = new();
}

public enum CleanupStatus
{
    Recycled,

    /// <summary>Deleted permanently, because there is no Recycle Bin there and the user agreed (D22).</summary>
    Deleted,

    /// <summary>Not deleted: it changed since the preview, or the Recycle Bin isn't available there.</summary>
    Skipped,

    Failed,

    /// <summary>Cleanup was cancelled before this folder.</summary>
    NotRun,
}

public sealed record CleanupItemResult(CleanupFolder Folder, CleanupStatus Status, string? Reason);

public sealed record CleanupProgress(int Completed, int Total, string CurrentFolder);

public sealed class CleanupResult
{
    public required IReadOnlyList<CleanupItemResult> Items { get; init; }

    public required string? LogPath { get; init; }

    public int Count(CleanupStatus status) => Items.Count(i => i.Status == status);
}
