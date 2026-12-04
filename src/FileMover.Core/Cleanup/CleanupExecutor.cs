using System.Globalization;
using FileMover.Core.Storage;

namespace FileMover.Core.Cleanup;

/// <summary>
/// Sends the folders the user confirmed to the Recycle Bin (FR-CLEAN-3 to FR-CLEAN-5).
/// Never deletes permanently: if the Recycle Bin isn't available, the folder is skipped.
/// The one exception is a large folder (over 1 GB) that the user separately agreed Windows may delete
/// permanently (D19); without that agreement, large folders are skipped.
/// </summary>
public static class CleanupExecutor
{
    /// <param name="plan">The cleanup preview.</param>
    /// <param name="confirmedFolders">The folders still ticked. Each must come from <paramref name="plan"/>.</param>
    /// <param name="recycleBin">The Recycle Bin (a fake in tests).</param>
    /// <param name="storage">Where the log is written.</param>
    /// <param name="largeFoldersConfirmed">
    /// True only if the user agreed that Windows may permanently delete the large folders among
    /// <paramref name="confirmedFolders"/>. Otherwise those are skipped.
    /// </param>
    /// <param name="progress">Reported after each folder.</param>
    /// <param name="cancellationToken">Stops after the current folder.</param>
    /// <exception cref="ArgumentException">A folder isn't in the plan.</exception>
    public static CleanupResult Execute(
        CleanupPlan plan,
        IEnumerable<CleanupFolder> confirmedFolders,
        IRecycleBin recycleBin,
        AppStorage storage,
        bool largeFoldersConfirmed = false,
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

        var results = new List<CleanupItemResult>();
        var cancelled = false;
        foreach (var folder in folders)
        {
            cancelled |= cancellationToken.IsCancellationRequested;
            results.Add(cancelled
                ? new CleanupItemResult(folder, CleanupStatus.NotRun, "Cleanup was cancelled before this folder")
                : folder.IsLarge && !largeFoldersConfirmed
                    ? new CleanupItemResult(folder, CleanupStatus.Skipped, "Over 1 GB and not confirmed, so it was not deleted")
                    : Recycle(plan, folder, recycleBin));
            if (!cancelled)
            {
                progress?.Report(new CleanupProgress(results.Count, folders.Count, folder.FullPath));
            }
        }

        var logPath = OperationLog.Write(storage, "cleanup", LogLines(plan, results, storage));
        return new CleanupResult { Items = results, LogPath = logPath };
    }

    private static CleanupItemResult Recycle(CleanupPlan plan, CleanupFolder folder, IRecycleBin recycleBin)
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
            return new CleanupItemResult(folder, CleanupStatus.Skipped, "The Recycle Bin isn't available on this drive, so it was not deleted");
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
