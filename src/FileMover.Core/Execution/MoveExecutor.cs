using System.Globalization;
using FileMover.Core.History;
using FileMover.Core.Planning;
using FileMover.Core.Scanning;
using FileMover.Core.Storage;

namespace FileMover.Core.Execution;

/// <summary>
/// Carries out a plan (FR-MOVE, FR-SUB-6, FR-UNDO-1). Never overwrites a file (NFR-1).
/// Each completed move is written to the run record straight away so it can be undone.
/// Runs synchronously; call it from a background task.
/// </summary>
public static class MoveExecutor
{
    /// <param name="plan">The plan, as shown in the preview.</param>
    /// <param name="storage">Where the run record and log are written.</param>
    /// <param name="progress">Reported after each item.</param>
    /// <param name="cancellationToken">
    /// Stops the run after the current item (FR-MOVE-5). Cancelling doesn't throw: the result says what was done.
    /// </param>
    public static RunResult Execute(
        MovePlan plan,
        AppStorage storage,
        IProgress<MoveProgress>? progress = null,
        CancellationToken cancellationToken = default) =>
        Execute(plan, storage, IsOpenInAnotherProgram, progress, cancellationToken);

    /// <param name="isOpenInAnotherProgram">
    /// The open-file check (D21). Tests can replace it to simulate a file being locked just after the check.
    /// </param>
    internal static RunResult Execute(
        MovePlan plan,
        AppStorage storage,
        Func<string, bool> isOpenInAnotherProgram,
        IProgress<MoveProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(storage);

        var startedAt = storage.Clock.GetLocalNow();
        using var journal = RunJournal.Start(storage, plan.RootPath);
        var run = new Run(plan, journal, isOpenInAnotherProgram);
        var total = plan.Items.Count(i => i.WillMove);
        var completed = 0;
        var cancelled = false;
        var results = new List<ItemResult>(plan.Items.Count);

        foreach (var item in plan.Items)
        {
            if (!item.WillMove)
            {
                results.Add(new ItemResult(
                    item,
                    item.Outcome == PlanOutcome.Excluded ? ItemStatus.Excluded : ItemStatus.Skipped,
                    item.Reason,
                    item.Files));
                continue;
            }

            cancelled |= cancellationToken.IsCancellationRequested;
            if (cancelled)
            {
                results.Add(new ItemResult(item, ItemStatus.NotRun, "The run was cancelled before this file", item.Files));
                continue;
            }

            results.Add(run.Execute(item));
            completed++;
            progress?.Report(new MoveProgress(completed, total, item.SourcePath));
        }

        var recordKept = journal.Finish();
        var logPath = OperationLog.Write(storage, "run", LogLines(plan, results, cancelled, startedAt, storage.Clock.GetLocalNow()));
        return new RunResult
        {
            RunId = recordKept ? journal.Id : null,
            RootPath = plan.RootPath,
            Items = results,
            WasCancelled = cancelled,
            LogPath = logPath,
        };
    }

    private static IEnumerable<string> LogLines(
        MovePlan plan,
        List<ItemResult> results,
        bool cancelled,
        DateTimeOffset startedAt,
        DateTimeOffset finishedAt)
    {
        yield return "File Mover - move run";
        yield return $"Folder:   {plan.RootPath}";
        yield return $"Started:  {startedAt.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)}";
        yield return $"Finished: {finishedAt.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)}";
        if (cancelled)
        {
            yield return "The run was cancelled.";
        }

        yield return string.Join(", ", Enum.GetValues<ItemStatus>().Select(s => $"{s}: {results.Count(r => r.Status == s)}"));
        yield return string.Empty;
        foreach (var result in results)
        {
            var target = result.Status is ItemStatus.Moved or ItemStatus.MovedRenamed
                ? $" -> {result.DestinationPath}"
                : string.Empty;
            var reason = result.Reason is null ? string.Empty : $"  ({result.Reason})";
            yield return $"[{result.Status}] {result.Item.SourcePath}{target}{reason}";
        }
    }

    /// <summary>
    /// True if another program has the file open in any way (D21). Opening it with no sharing fails if any other
    /// handle is open, even one that would still allow the file to be moved.
    /// </summary>
    internal static bool IsOpenInAnotherProgram(string path)
    {
        try
        {
            using var handle = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.None);
            return false;
        }
        catch (IOException ex) when (IsSharingViolation(ex))
        {
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false; // Not an "open elsewhere" problem; the move itself will report it.
        }
    }

    private static bool IsSharingViolation(IOException ex) => (ex.HResult & 0xFFFF) is 32 or 33;

    private sealed class Run(MovePlan plan, RunJournal journal, Func<string, bool> isOpenInAnotherProgram)
    {
        // Video source path -> how its move went, so its subtitles can follow (FR-SUB-6).
        private readonly Dictionary<string, VideoOutcome> _videos = new(PathUtil.Comparer);

        public ItemResult Execute(PlanItem item)
        {
            if (item.Kind == PlanItemKind.Video)
            {
                var result = Move(item, item.Files.Select(f => f.DestinationPath!).ToList());
                _videos[item.SourcePath] = new VideoOutcome(
                    result.Status is ItemStatus.Moved or ItemStatus.MovedRenamed,
                    Path.GetFileNameWithoutExtension(item.DestinationPath!),
                    result.DestinationPath is null ? null : Path.GetFileNameWithoutExtension(result.DestinationPath));
                return result;
            }

            if (item.VideoSourcePath is null
                || !_videos.TryGetValue(item.VideoSourcePath, out var video)
                || !video.Moved)
            {
                return new ItemResult(item, ItemStatus.Skipped, "Its video was not moved", item.Files);
            }

            return Move(item, item.Files.Select(f => FollowVideo(f.DestinationPath!, video)).ToList());
        }

        /// <summary>If the video got a different name at move time, subtitles named after it follow.</summary>
        private string FollowVideo(string plannedDestination, VideoOutcome video)
        {
            if (video.ActualBase is null
                || string.Equals(video.PlannedBase, video.ActualBase, StringComparison.OrdinalIgnoreCase))
            {
                return plannedDestination;
            }

            var name = Path.GetFileName(plannedDestination);
            return NameTokens.StartsWithName(Path.GetFileNameWithoutExtension(name), video.PlannedBase)
                ? Path.Combine(plan.RootPath, video.ActualBase + name[video.PlannedBase.Length..])
                : plannedDestination;
        }

        private ItemResult Move(PlanItem item, List<string> destinations)
        {
            var sources = item.Files.Select(f => f.SourcePath).ToList();
            if (sources.FirstOrDefault(s => !File.Exists(s)) is { } missing)
            {
                return Failed(item, $"'{Path.GetFileName(missing)}' no longer exists");
            }

            // D21: Windows lets some programs (players, download tools) keep a file open while it is moved.
            // Leave such files alone, so a download that is still being written is never moved.
            if (sources.FirstOrDefault(isOpenInAnotherProgram) is { } open)
            {
                return Skipped(item, OpenReason(item, open));
            }

            var renamedNow = false;
            if (destinations.Any(Path.Exists))
            {
                // FR-MOVE-2: something appeared since the preview; apply the clash rule again.
                if (destinations.Select((d, i) => File.Exists(d) && FileComparer.AreIdentical(sources[i], d, CancellationToken.None)).All(x => x))
                {
                    return Skipped(item, "An identical file appeared in the folder after the preview");
                }

                if (plan.ClashRule == ClashRule.Skip)
                {
                    return Skipped(item, $"'{Path.GetFileName(destinations[0])}' appeared in the folder after the preview");
                }

                destinations = FreeNumberedNames(destinations);
                renamedNow = true;
            }

            var moved = new List<(string Source, string Destination)>();
            try
            {
                for (var i = 0; i < sources.Count; i++)
                {
                    File.Move(sources[i], destinations[i], overwrite: false);
                    moved.Add((sources[i], destinations[i]));
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                RollBack(moved);
                return Failed(item, Describe(ex));
            }

            foreach (var (source, destination) in moved)
            {
                journal.RecordMove(source, destination);
            }

            var files = sources.Zip(destinations, (s, d) => new PlannedFile(s, d)).ToList();
            return renamedNow
                ? new ItemResult(item, ItemStatus.MovedRenamed, "Renamed because the name was taken after the preview", files)
                : new ItemResult(
                    item,
                    item.Outcome == PlanOutcome.MoveRenamed || !destinations.SequenceEqual(item.Files.Select(f => f.DestinationPath!), StringComparer.OrdinalIgnoreCase)
                        ? ItemStatus.MovedRenamed
                        : ItemStatus.Moved,
                    item.Reason,
                    files);
        }

        /// <summary>For a .sub + .idx pair whose second file failed: put the first back, or record it if that fails too.</summary>
        private void RollBack(List<(string Source, string Destination)> moved)
        {
            foreach (var (source, destination) in Enumerable.Reverse(moved))
            {
                try
                {
                    File.Move(destination, source, overwrite: false);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    journal.RecordMove(source, destination); // Still moved, so make it undoable.
                }
            }
        }

        private List<string> FreeNumberedNames(List<string> destinations)
        {
            for (var n = 1; ; n++)
            {
                var candidate = destinations
                    .Select(d => Path.Combine(plan.RootPath, NameResolver.Numbered(Path.GetFileName(d), n)))
                    .ToList();
                if (!candidate.Any(Path.Exists))
                {
                    return candidate;
                }
            }
        }

        private static ItemResult Skipped(PlanItem item, string reason) =>
            new(item, ItemStatus.Skipped, reason, item.Files);

        private static ItemResult Failed(PlanItem item, string reason) =>
            new(item, ItemStatus.Failed, reason, item.Files);

        private static string Describe(Exception ex) => ex switch
        {
            UnauthorizedAccessException => "Access was denied",
            IOException io when IsSharingViolation(io) => "The file is in use by another program",
            _ => ex.Message,
        };

        private static string OpenReason(PlanItem item, string openFile) =>
            item.Files.Count == 1
                ? "It is open in another program, so it was left where it is"
                : $"'{Path.GetFileName(openFile)}' is open in another program, so it was left where it is";

        private sealed record VideoOutcome(bool Moved, string PlannedBase, string? ActualBase);
    }
}
