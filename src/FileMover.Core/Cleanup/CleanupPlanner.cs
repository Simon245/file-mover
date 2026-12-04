using FileMover.Core.Scanning;

namespace FileMover.Core.Cleanup;

/// <summary>
/// Finds leftover subfolders that can safely go to the Recycle Bin (FR-CLEAN-1, FR-CLEAN-2, FR-CLEAN-5, D15).
/// Read-only.
/// </summary>
/// <remarks>
/// Unlike the move scan, this looks inside hidden and system folders too, because everything in an offered
/// folder would be recycled. A folder is offered only if nothing below it is:
/// <list type="bullet">
/// <item>an eligible video (excluded videos such as samples don't count)</item>
/// <item>a folder that can't be read, or a link (its contents can't be checked)</item>
/// </list>
/// The highest such folders below the root are offered. Hidden or system folders directly under a
/// folder being considered are never offered themselves, and the root is never offered.
/// </remarks>
public static class CleanupPlanner
{
    private static readonly EnumerationOptions ListEverything = new()
    {
        RecurseSubdirectories = false,
        IgnoreInaccessible = false,
        AttributesToSkip = 0,
        ReturnSpecialDirectories = false,
    };

    public static CleanupPlan CreatePlan(string rootPath, ScanOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rootPath);
        ArgumentNullException.ThrowIfNull(options);

        var root = PathUtil.Normalize(rootPath);
        if (!Directory.Exists(root))
        {
            throw new DirectoryNotFoundException($"The folder '{root}' does not exist.");
        }

        var filter = new FileFilter(options);
        var warnings = new List<ScanWarning>();
        var rootNode = Analyze(new DirectoryInfo(root), filter, null, warnings, cancellationToken);
        if (rootNode.Unreadable)
        {
            throw new UnauthorizedAccessException($"The folder '{root}' can't be read.");
        }

        var offered = new List<CleanupFolder>();
        Offer(rootNode, root, offered);
        return new CleanupPlan { RootPath = root, Options = options, Folders = offered, Warnings = warnings };
    }

    /// <summary>Checks one folder again just before recycling it (used by <see cref="CleanupExecutor"/>).</summary>
    internal static bool IsStillClean(string folderPath, ScanOptions options, string? excludedFolderName)
    {
        var info = new DirectoryInfo(folderPath);
        if (!info.Exists || IsLinkOrHiddenSystem(info))
        {
            return false;
        }

        var node = Analyze(info, new FileFilter(options), excludedFolderName, [], CancellationToken.None);
        return !node.Blocked;
    }

    /// <summary>
    /// The first exclusion folder (e.g. "Sample") from the root down to and including this folder,
    /// so its videos are judged the same way as in the preview.
    /// </summary>
    internal static string? ExcludedFolderAbove(string root, string folderPath, ScanOptions options)
    {
        var filter = new FileFilter(options);
        var relative = Path.GetRelativePath(root, folderPath);
        return relative
            .Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries)
            .FirstOrDefault(filter.IsExcludedFolder);
    }

    private static void Offer(Node node, string root, List<CleanupFolder> offered)
    {
        foreach (var child in node.Children)
        {
            if (child.IsHiddenOrSystem || child.IsLink)
            {
                continue;
            }

            if (!child.Blocked)
            {
                offered.Add(new CleanupFolder(
                    child.Path,
                    System.IO.Path.GetRelativePath(root, child.Path),
                    child.FileCount,
                    child.SizeBytes));
            }
            else
            {
                Offer(child, root, offered);
            }
        }
    }

    private static Node Analyze(
        DirectoryInfo directory,
        FileFilter filter,
        string? excludedFolderName,
        List<ScanWarning> warnings,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var node = new Node(directory.FullName) { IsHiddenOrSystem = IsHiddenOrSystem(directory) };

        List<FileSystemInfo> entries;
        try
        {
            entries = directory.EnumerateFileSystemInfos("*", ListEverything)
                .OrderBy(e => e.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or System.Security.SecurityException)
        {
            warnings.Add(new ScanWarning(directory.FullName, "Not offered for cleanup: this folder can't be read."));
            node.Unreadable = true;
            node.Blocked = true;
            return node;
        }

        foreach (var entry in entries)
        {
            if (IsLink(entry))
            {
                warnings.Add(new ScanWarning(entry.FullName, "Not offered for cleanup: contains a link."));
                node.Blocked = true;
                if (entry is DirectoryInfo)
                {
                    node.Children.Add(new Node(entry.FullName) { IsLink = true, Blocked = true });
                }

                continue;
            }

            if (entry is DirectoryInfo subfolder)
            {
                var childExclusion = excludedFolderName
                    ?? (filter.IsExcludedFolder(subfolder.Name) ? subfolder.Name : null);
                var child = Analyze(subfolder, filter, childExclusion, warnings, cancellationToken);
                node.Children.Add(child);
                node.Blocked |= child.Blocked;
                node.FileCount += child.FileCount;
                node.SizeBytes += child.SizeBytes;
            }
            else if (entry is FileInfo file)
            {
                node.FileCount++;
                node.SizeBytes += file.Length;
                if (filter.IsVideo(file.Name)
                    && filter.GetExclusionReason(file.Name, file.Length, excludedFolderName) is null)
                {
                    node.Blocked = true; // An eligible video is still here.
                }
            }
        }

        return node;
    }

    private static bool IsLink(FileSystemInfo entry) =>
        entry.Attributes.HasFlag(FileAttributes.ReparsePoint) && entry.LinkTarget is not null;

    private static bool IsHiddenOrSystem(FileSystemInfo entry) =>
        (entry.Attributes & (FileAttributes.Hidden | FileAttributes.System)) != 0;

    private static bool IsLinkOrHiddenSystem(FileSystemInfo entry) => IsLink(entry) || IsHiddenOrSystem(entry);

    private sealed class Node(string path)
    {
        public string Path { get; } = path;

        public List<Node> Children { get; } = [];

        public bool Blocked { get; set; }

        public bool Unreadable { get; set; }

        public bool IsLink { get; init; }

        public bool IsHiddenOrSystem { get; init; }

        public int FileCount { get; set; }

        public long SizeBytes { get; set; }
    }
}
