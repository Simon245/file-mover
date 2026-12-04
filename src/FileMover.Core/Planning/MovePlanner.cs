using FileMover.Core.Scanning;
using FileMover.Core.Subtitles;

namespace FileMover.Core.Planning;

/// <summary>
/// Builds the plan from a scan (FR-PLAN-1 to FR-PLAN-4, FR-PLAN-6, FR-SUB-4, FR-SUB-6).
/// Reads files to detect duplicates, but never changes anything on disk (D6).
/// </summary>
public static class MovePlanner
{
    /// <param name="scan">The scan to plan from.</param>
    /// <param name="clashRule">What to do when a name is taken by a different file.</param>
    /// <param name="subtitleSelections">
    /// Subtitles the user ticked in the prompt. Each must be one of the options in <see cref="ScanResult.SubtitleChoices"/>.
    /// </param>
    /// <param name="untickedVideos">
    /// Full paths of videos the user unticked (FR-PLAN-5). They stay where they are, with their subtitles,
    /// and don't take a name in the root. Paths that aren't in the scan are ignored.
    /// </param>
    /// <param name="cancellationToken">Cancels duplicate checking on large files.</param>
    /// <exception cref="ArgumentException">A selection doesn't match any offered choice.</exception>
    public static MovePlan CreatePlan(
        ScanResult scan,
        ClashRule clashRule,
        IEnumerable<SubtitleSelection>? subtitleSelections = null,
        IEnumerable<string>? untickedVideos = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(scan);

        var unticked = new HashSet<string>(untickedVideos ?? [], PathUtil.Comparer);
        var warnings = new List<string>();
        var subtitlesByVideo = AssignSubtitles(scan, subtitleSelections ?? [], warnings);
        var builder = new Builder(scan.RootPath, clashRule, cancellationToken);
        var items = new List<PlanItem>();

        foreach (var video in scan.Videos.OrderBy(v => v.RelativePath, PathUtil.Comparer))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var videoItem = unticked.Contains(video.FullPath)
                ? new PlanItem(
                    PlanItemKind.Video,
                    [new PlannedFile(video.FullPath, null)],
                    PlanOutcome.SkipUnticked,
                    "You unticked it",
                    video.SizeBytes,
                    null)
                : builder.Plan(PlanItemKind.Video, [video], [video.FileName], videoSourcePath: null);
            items.Add(videoItem);

            if (!subtitlesByVideo.TryGetValue(video.FullPath, out var subtitles))
            {
                continue;
            }

            var destinationBase = videoItem.WillMove
                ? Path.GetFileNameWithoutExtension(videoItem.DestinationPath!)
                : video.BaseName;

            foreach (var subtitle in subtitles)
            {
                var newBase = SubtitleNaming.TargetBaseName(subtitle.BaseName, video.BaseName, destinationBase, subtitles.Count);
                var names = subtitle.Files.Select(f => newBase + f.Extension).ToList();
                items.Add(videoItem.WillMove
                    ? builder.Plan(PlanItemKind.Subtitle, subtitle.Files, names, video.FullPath)
                    : new PlanItem(
                        PlanItemKind.Subtitle,
                        subtitle.Files.Select(f => new PlannedFile(f.FullPath, null)).ToList(),
                        PlanOutcome.SkipVideoNotMoved,
                        "Its video is not being moved",
                        subtitle.SizeBytes,
                        video.FullPath));
            }
        }

        foreach (var excluded in scan.ExcludedVideos)
        {
            items.Add(new PlanItem(
                PlanItemKind.Video,
                [new PlannedFile(excluded.File.FullPath, null)],
                PlanOutcome.Excluded,
                excluded.Reason,
                excluded.File.SizeBytes,
                null));
        }

        return new MovePlan(scan.RootPath, clashRule, items, warnings);
    }

    private static Dictionary<string, List<SubtitleCandidate>> AssignSubtitles(
        ScanResult scan,
        IEnumerable<SubtitleSelection> selections,
        List<string> warnings)
    {
        var result = new Dictionary<string, List<SubtitleCandidate>>(PathUtil.Comparer);
        var used = new HashSet<string>(PathUtil.Comparer);

        foreach (var auto in scan.AutomaticSubtitles)
        {
            Add(auto.Video.FullPath, auto.Subtitle);
        }

        var choices = scan.SubtitleChoices.ToDictionary(c => c.Video.FullPath, PathUtil.Comparer);
        foreach (var selection in selections)
        {
            if (!choices.TryGetValue(selection.VideoPath, out var choice))
            {
                throw new ArgumentException(
                    $"No subtitle choice was offered for '{selection.VideoPath}'.", nameof(selections));
            }

            var subtitle = choice.Options.FirstOrDefault(o => PathUtil.PathEquals(o.Path, selection.SubtitlePath))
                ?? throw new ArgumentException(
                    $"'{selection.SubtitlePath}' was not offered for '{selection.VideoPath}'.", nameof(selections));

            if (result.TryGetValue(selection.VideoPath, out var existing) && existing.Contains(subtitle))
            {
                continue; // Same selection twice.
            }

            if (used.Contains(subtitle.Path))
            {
                warnings.Add($"Subtitle '{subtitle.DisplayName}' was chosen for more than one video. " +
                    "It will only move with the first one.");
                continue;
            }

            Add(selection.VideoPath, subtitle);
        }

        return result;

        void Add(string videoPath, SubtitleCandidate subtitle)
        {
            used.Add(subtitle.Path);
            if (!result.TryGetValue(videoPath, out var list))
            {
                result[videoPath] = list = [];
            }

            list.Add(subtitle);
        }
    }

    /// <summary>Resolves destinations, remembering names already claimed by earlier items (FR-PLAN-4).</summary>
    private sealed class Builder(string root, ClashRule clashRule, CancellationToken cancellationToken)
    {
        // Destination path -> source path of the item that claimed it.
        private readonly Dictionary<string, string> _claimed = new(PathUtil.Comparer);

        public PlanItem Plan(
            PlanItemKind kind,
            IReadOnlyList<MediaFile> sources,
            List<string> fileNames,
            string? videoSourcePath)
        {
            var size = sources.Sum(s => s.SizeBytes);
            var wanted = fileNames.Select(n => Path.Combine(root, n)).ToList();
            var nameChanged = !sources.Select(s => s.FileName).SequenceEqual(fileNames, StringComparer.Ordinal);

            if (!wanted.Any(IsTaken))
            {
                return Claim(sources, wanted, nameChanged ? PlanOutcome.MoveRenamed : PlanOutcome.Move,
                    nameChanged ? "Renamed to match its video" : null);
            }

            var duplicateReason = FindDuplicate(sources, wanted);
            if (duplicateReason is not null)
            {
                return Item(sources, wanted, PlanOutcome.SkipDuplicate, duplicateReason);
            }

            var takenBy = wanted.Any(Path.Exists)
                ? "a different file already in the folder"
                : "another file that is also being moved";

            if (clashRule == ClashRule.Skip)
            {
                return Item(sources, wanted, PlanOutcome.SkipClash, $"'{fileNames[0]}' is taken by {takenBy}");
            }

            for (var n = 1; ; n++)
            {
                var renamed = fileNames
                    .Select(name => Path.Combine(root, NameResolver.Numbered(name, n)))
                    .ToList();
                if (!renamed.Any(IsTaken))
                {
                    return Claim(sources, renamed, PlanOutcome.MoveRenamed,
                        $"'{fileNames[0]}' is taken by {takenBy}");
                }
            }

            PlanItem Item(IReadOnlyList<MediaFile> files, IReadOnlyList<string> destinations, PlanOutcome outcome, string? reason) =>
                new(kind,
                    files.Zip(destinations, (s, d) => new PlannedFile(s.FullPath, d)).ToList(),
                    outcome,
                    reason,
                    size,
                    videoSourcePath);

            PlanItem Claim(IReadOnlyList<MediaFile> files, IReadOnlyList<string> destinations, PlanOutcome outcome, string? reason)
            {
                for (var i = 0; i < files.Count; i++)
                {
                    _claimed[destinations[i]] = files[i].FullPath;
                }

                return Item(files, destinations, outcome, reason);
            }
        }

        private bool IsTaken(string path) => _claimed.ContainsKey(path) || Path.Exists(path);

        /// <summary>A reason if every file is identical to whatever holds its wanted name, otherwise null (FR-PLAN-2).</summary>
        private string? FindDuplicate(IReadOnlyList<MediaFile> sources, List<string> wanted)
        {
            var anyPlanned = false;
            for (var i = 0; i < sources.Count; i++)
            {
                string? other;
                if (_claimed.TryGetValue(wanted[i], out var claimedBy))
                {
                    other = claimedBy;
                    anyPlanned = true;
                }
                else
                {
                    other = File.Exists(wanted[i]) ? wanted[i] : null;
                }

                if (other is null || !FileComparer.AreIdentical(sources[i].FullPath, other, cancellationToken))
                {
                    return null;
                }
            }

            return anyPlanned
                ? "Identical to another file that is also being moved"
                : "An identical file is already in the folder";
        }
    }
}
