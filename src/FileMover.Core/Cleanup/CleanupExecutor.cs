using System.Globalization;
using FileMover.Core.Storage;

namespace FileMover.Core.Cleanup;

/// <summary>
/// Sends the folders the user confirmed to the Recycle Bin (FR-CLEAN-3 to FR-CLEAN-5).
/// Deletes permanently only with the user's agreement (<see cref="CleanupConsent"/>):
/// <list type="bullet">
/// <item>Where there's no Recycle Bin (network or removable drives), folders are skipped unless the user agreed
/// to permanent deletion (D22).</item>
/// <item>Large folders (over 1 GB), which Windows may delete permanently instead of recycling, are skipped
/// unless the user agreed to that (D19).</item>
/// </list>
/// </summary>
public static class CleanupExecutor
{
    /// <param name="plan">The cleanup preview.</param>
    /// <param name="confirmedFolders">The folders still ticked. Each must come from <paramref name="plan"/>.</param>
    /// <param name="recycleBin">The Recycle Bin (a fake in tests).</param>
    /// <param name="storage">Where the log is written.</param>
    /// <param name="consent">What the user agreed to beyond the normal confirmation. Defaults to nothing.</param>
    /// <param name="progress">Reported after each folder.</param>
    /// <param name="cancellationToken">Stops after the current folder.</param>
    /// <exception cref="ArgumentException">A folder isn't in the plan.</exception>
    public static CleanupResult Execute(
        CleanupPlan plan,
        IEnumerable<CleanupFolder> confirmedFolders,
        IRecycleBin recycleBin,
        AppStorage storage,
        CleanupConsent? consent = null,
        IProgress<CleanupProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(confirmedFolders);
        ArgumentNullException.ThrowIfNull(recycleBin);
        ArgumentNullException.ThrowIfNull(storage);

        var folders = confirmedFolders.ToList();
        foreach (var folder in folders)
        {
            // Only folders from the preview, and never the root or anything outside it (FR-CLEAN-5).
            if (!plan.Folders.Contains(folder)
                || PathUtil.PathEquals(folder.FullPath, plan.RootPath)
                || !PathUtil.IsSameOrInside(folder.FullPath, plan.RootPath))
            {
                throw new ArgumentException($"'{folder.FullPath}' is not part of this cleanup.", nameof(confirmedFolders));
            }
        }

        consent ??= CleanupConsent.None;
        var results = new List<CleanupItemResult>();
        var cancelled = false;
        foreach (var folder in folders)
        {
            cancelled |= cancellationToken.IsCancellationRequested;
            results.Add(cancelled
                ? new CleanupItemResult(folder, CleanupStatus.NotRun, "Cleanup was cancelled before this folder")
                : Clean(plan, folder, recycleBin, consent));
            if (!cancelled)
            {
                progress?.Report(new CleanupProgress(results.Count, folders.Count, folder.FullPath));
            }
        }

        var logPath = OperationLog.Write(storage, "cleanup", LogLines(plan, results, storage));
        return new CleanupResult { Items = results, LogPath = logPath };
    }

    private static CleanupItemResult Clean(CleanupPlan plan, CleanupFolder folder, IRecycleBin recycleBin, CleanupConsent consent)
    {
        if (!Directory.Exists(folder.FullPath))
        {
            return new CleanupItemResult(folder, CleanupStatus.Skipped, "The folder no longer exists");
        }

        // Check again: a video may have been added since the preview.
        var excludedAbove = CleanupPlanner.ExcludedFolderAbove(plan.RootPath, folder.FullPath, plan.Options);
        if (!CleanupPlanner.IsStillClean(folder.FullPath, plan.Options, excludedAbove))
        {
            return new CleanupItemResult(folder, CleanupStatus.Skipped, "It changed since the preview and now holds a video or something that can't be checked");
        }

        if (!recycleBin.IsAvailableFor(folder.FullPath))
        {
            if (!consent.PermanentDeletion)
            {
                return new CleanupItemResult(folder, CleanupStatus.Skipped, "The Recycle Bin isn't available on this drive, so it was not deleted");
            }

            try
            {
                DeletePermanently(folder.FullPath);
                return new CleanupItemResult(folder, CleanupStatus.Deleted, null);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return new CleanupItemResult(folder, CleanupStatus.Failed, ex.Message);
            }
        }

        if (folder.IsLarge && !consent.LargeFolders)
        {
            return new CleanupItemResult(folder, CleanupStatus.Skipped, "Over 1 GB and not confirmed, so it was not deleted");
        }

        try
        {
            recycleBin.RecycleFolder(folder.FullPath);
            return new CleanupItemResult(folder, CleanupStatus.Recycled, null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or OperationCanceledException)
        {
            return new CleanupItemResult(folder, CleanupStatus.Failed, ex.Message);
        }
    }

    /// <summary>
    /// Deletes a folder and everything in it, for drives with no Recycle Bin (D22).
    /// First walks the whole folder: if anything inside is a link (junction or symbolic link), nothing is deleted.
    /// The cleanup preview and re-check never offer such a folder anyway; this is a second safety net.
    /// Read-only attributes are cleared during the walk, since they would stop the delete part-way.
    /// </summary>
    /// <exception cref="IOException">The folder contains a link, or couldn't be deleted.</exception>
    internal static void DeletePermanently(string folderPath)
    {
        var folder = new DirectoryInfo(folderPath);
        if (folder.Attributes.HasFlag(FileAttributes.ReparsePoint))
        {
            throw new IOException($"'{folderPath}' is a link, so it was not deleted.");
        }

        PrepareForDelete(folder);
        Directory.Delete(folderPath, recursive: true);
    }

    private static void PrepareForDelete(DirectoryInfo folder)
    {
        var oneLevel = new EnumerationOptions { RecurseSubdirectories = false, AttributesToSkip = 0, IgnoreInaccessible = false };
        foreach (var entry in folder.EnumerateFileSystemInfos("*", oneLevel))
        {
            if (entry.Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                throw new IOException($"'{entry.FullName}' is a link, so nothing was deleted.");
            }

            if (entry.Attributes.HasFlag(FileAttributes.ReadOnly))
            {
                entry.Attributes &= ~FileAttributes.ReadOnly;
            }

            if (entry is DirectoryInfo subfolder)
            {
                PrepareForDelete(subfolder);
            }
        }
    }

    private static IEnumerable<string> LogLines(CleanupPlan plan, List<CleanupItemResult> results, AppStorage storage)
    {
        yield return "File Mover - cleanup";
        yield return $"Folder:   {plan.RootPath}";
        yield return $"Finished: {storage.Clock.GetLocalNow().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)}";
        yield return string.Join(", ", Enum.GetValues<CleanupStatus>().Select(s => $"{s}: {results.Count(r => r.Status == s)}"));
        yield return string.Empty;
        foreach (var r in results)
        {
            var reason = r.Reason is null ? string.Empty : $"  ({r.Reason})";
            yield return $"[{r.Status}] {r.Folder.FullPath} ({r.Folder.FileCount} files, {SizeFormat.Format(r.Folder.SizeBytes)}){reason}";
        }
    }
}
