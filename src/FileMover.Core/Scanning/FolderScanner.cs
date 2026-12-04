using System.Security;
using FileMover.Core.Subtitles;

namespace FileMover.Core.Scanning;

/// <summary>
/// Finds videos and subtitles below a root folder (FR-SCAN, FR-FILT, FR-SUB-1 to FR-SUB-3).
/// Read-only: never changes anything on disk. Runs synchronously; call it from a background task.
/// </summary>
public static class FolderScanner
{
    private static readonly EnumerationOptions ListOptions = new()
    {
        RecurseSubdirectories = false,
        IgnoreInaccessible = false,
        AttributesToSkip = FileAttributes.Hidden | FileAttributes.System, // FR-SCAN-3
        ReturnSpecialDirectories = false,
    };

    /// <exception cref="DirectoryNotFoundException">The root doesn't exist.</exception>
    /// <exception cref="UnauthorizedAccessException">The root can't be read.</exception>
    /// <exception cref="OperationCanceledException">The scan was cancelled.</exception>
    public static ScanResult Scan(
        string rootPath,
        ScanOptions options,
        IProgress<ScanProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rootPath);
        ArgumentNullException.ThrowIfNull(options);

        var root = PathUtil.Normalize(rootPath);
        if (!Directory.Exists(root))
        {
            throw new DirectoryNotFoundException($"The folder '{root}' does not exist.");
        }

        var walker = new Walker(root, new FileFilter(options), progress, cancellationToken);
        var rootNode = walker.Walk(new DirectoryInfo(root), isRoot: true, excludedFolderName: null);

        var automatic = new List<SubtitleAssignment>();
        var choices = new List<SubtitleChoice>();
        if (options.IncludeSubtitles)
        {
            CollectSubtitleMatches(rootNode, automatic, choices);
        }

        return new ScanResult
        {
            RootPath = root,
            Options = options,
            Videos = walker.Videos.OrderBy(v => v.RelativePath, PathUtil.Comparer).ToList(),
            ExcludedVideos = walker.Excluded.OrderBy(e => e.File.RelativePath, PathUtil.Comparer).ToList(),
            AutomaticSubtitles = automatic,
            SubtitleChoices = choices,
            Warnings = walker.Warnings,
            FoldersScanned = walker.FoldersScanned,
        };
    }

    private static void CollectSubtitleMatches(
        FolderNode node,
        List<SubtitleAssignment> automatic,
        List<SubtitleChoice> choices)
    {
        if (node.Videos.Count > 0)
        {
            // Subtitle candidates: this folder, plus subfolders with no eligible videos, e.g. Subs\ (FR-SUB-2).
            var files = new List<MediaFile>(node.Subtitles);
            foreach (var child in node.Children.Where(c => !c.HasEligibleVideos))
            {
                AddAllSubtitles(child, files);
            }

            var match = SubtitleMatcher.Match(node.Videos, SubtitleCandidate.FromFiles(files));
            automatic.AddRange(match.Automatic);
            choices.AddRange(match.Choices);
        }

        foreach (var child in node.Children)
        {
            CollectSubtitleMatches(child, automatic, choices);
        }
    }

    private static void AddAllSubtitles(FolderNode node, List<MediaFile> files)
    {
        files.AddRange(node.Subtitles);
        foreach (var child in node.Children)
        {
            AddAllSubtitles(child, files);
        }
    }

    private sealed class FolderNode
    {
        public List<MediaFile> Videos { get; } = [];

        public List<MediaFile> Subtitles { get; } = [];

        public List<FolderNode> Children { get; } = [];

        public bool HasEligibleVideos { get; set; }
    }

    private sealed class Walker(
        string root,
        FileFilter filter,
        IProgress<ScanProgress>? progress,
        CancellationToken cancellationToken)
    {
        public List<MediaFile> Videos { get; } = [];

        public List<ExcludedFile> Excluded { get; } = [];

        public List<ScanWarning> Warnings { get; } = [];

        public int FoldersScanned { get; private set; }

        public FolderNode Walk(DirectoryInfo directory, bool isRoot, string? excludedFolderName)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var node = new FolderNode();

            List<FileSystemInfo> entries;
            try
            {
                entries = directory.EnumerateFileSystemInfos("*", ListOptions)
                    .OrderBy(e => e.Name, StringComparer.OrdinalIgnoreCase)
                    .ToList();
            }
            catch (Exception ex) when (!isRoot && IsAccessError(ex))
            {
                // FR-SCAN-5: skip unreadable folders and carry on.
                Warnings.Add(new ScanWarning(directory.FullName, $"Folder could not be read: {ex.Message}"));
                return node;
            }

            FoldersScanned++;

            foreach (var entry in entries)
            {
                if (IsLink(entry))
                {
                    // FR-SCAN-4: never follow junctions or symbolic links.
                    Warnings.Add(new ScanWarning(entry.FullName, "Skipped a link (junction or symbolic link)."));
                    continue;
                }

                if (entry is DirectoryInfo subfolder)
                {
                    var childExclusion = excludedFolderName
                        ?? (filter.IsExcludedFolder(subfolder.Name) ? subfolder.Name : null);
                    var child = Walk(subfolder, isRoot: false, childExclusion);
                    node.Children.Add(child);
                    node.HasEligibleVideos |= child.HasEligibleVideos;
                }
                else if (entry is FileInfo file && !isRoot) // FR-SCAN-2: files in the root are never moved.
                {
                    AddFile(node, file, excludedFolderName);
                }
            }

            node.HasEligibleVideos |= node.Videos.Count > 0;
            progress?.Report(new ScanProgress(FoldersScanned, Videos.Count, directory.FullName));
            return node;
        }

        private void AddFile(FolderNode node, FileInfo file, string? excludedFolderName)
        {
            if (filter.IsVideo(file.Name))
            {
                var media = ToMediaFile(file);
                var reason = filter.GetExclusionReason(file.Name, file.Length, excludedFolderName);
                if (reason is null)
                {
                    node.Videos.Add(media);
                    Videos.Add(media);
                }
                else
                {
                    Excluded.Add(new ExcludedFile(media, reason));
                }
            }
            else if (filter.IsSubtitle(file.Name) && excludedFolderName is null) // FR-SUB-7
            {
                node.Subtitles.Add(ToMediaFile(file));
            }
        }

        private MediaFile ToMediaFile(FileInfo file) =>
            new(file.FullName, Path.GetRelativePath(root, file.FullName), file.Length);

        private static bool IsLink(FileSystemInfo entry) =>
            entry.Attributes.HasFlag(FileAttributes.ReparsePoint) && entry.LinkTarget is not null;

        private static bool IsAccessError(Exception ex) =>
            ex is UnauthorizedAccessException or IOException or SecurityException;
    }
}
