namespace FileMover.Core.Scanning;

/// <summary>
/// Decides what is a video, what is a subtitle, and why a video is excluded (FR-FILT-1 to FR-FILT-3).
/// </summary>
internal sealed class FileFilter
{
    private readonly HashSet<string> _videoExtensions;
    private readonly HashSet<string> _subtitleExtensions;
    private readonly string[] _exclusionWords;
    private readonly long? _minimumSize;

    public FileFilter(ScanOptions options)
    {
        _videoExtensions = new HashSet<string>(
            options.VideoExtensions.Select(NormalizeExtension).Where(e => e.Length > 1),
            StringComparer.OrdinalIgnoreCase);
        _subtitleExtensions = new HashSet<string>(
            ScanOptions.SubtitleExtensions.Select(NormalizeExtension),
            StringComparer.OrdinalIgnoreCase);
        _exclusionWords = options.ExclusionWords
            .Select(w => w.Trim())
            .Where(w => w.Length > 0)
            .ToArray();
        _minimumSize = options.MinimumSizeBytes is > 0 ? options.MinimumSizeBytes : null;
    }

    public static string NormalizeExtension(string extension)
    {
        var trimmed = extension.Trim();
        return trimmed.StartsWith('.') ? trimmed : "." + trimmed;
    }

    public bool IsVideo(string fileName) => _videoExtensions.Contains(Path.GetExtension(fileName));

    public bool IsSubtitle(string fileName) => _subtitleExtensions.Contains(Path.GetExtension(fileName));

    /// <summary>True if a folder with this name excludes everything inside it, e.g. "Sample" or "Samples".</summary>
    public bool IsExcludedFolder(string folderName) =>
        _exclusionWords.Any(w =>
            folderName.Equals(w, StringComparison.OrdinalIgnoreCase)
            || folderName.Equals(w + "s", StringComparison.OrdinalIgnoreCase));

    /// <summary>Why a video is excluded, or null if it is eligible.</summary>
    /// <param name="fileName">The video's file name.</param>
    /// <param name="sizeBytes">The video's size.</param>
    /// <param name="excludedFolderName">Name of the nearest excluding folder above it, if any.</param>
    public string? GetExclusionReason(string fileName, long sizeBytes, string? excludedFolderName)
    {
        if (excludedFolderName is not null)
        {
            return $"In excluded folder '{excludedFolderName}'";
        }

        var baseName = Path.GetFileNameWithoutExtension(fileName);
        var word = _exclusionWords.FirstOrDefault(w => NameTokens.ContainsPhrase(baseName, w));
        if (word is not null)
        {
            return $"Name contains excluded word '{word}'";
        }

        if (_minimumSize is long minimum && sizeBytes < minimum)
        {
            return $"Smaller than the minimum size ({SizeFormat.Format(minimum)})";
        }

        return null;
    }
}
