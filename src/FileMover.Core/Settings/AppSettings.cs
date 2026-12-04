using FileMover.Core.Planning;
using FileMover.Core.Scanning;

namespace FileMover.Core.Settings;

/// <summary>Everything remembered between sessions (FR-SET-1).</summary>
public sealed record AppSettings
{
    private const long BytesPerMegabyte = 1024L * 1024;

    public static AppSettings Default { get; } = new();

    public string? LastRootFolder { get; init; }

    public IReadOnlyList<string> VideoExtensions { get; init; } = ScanOptions.DefaultVideoExtensions;

    public IReadOnlyList<string> ExclusionWords { get; init; } = ScanOptions.DefaultExclusionWords;

    /// <summary>Null or zero means no minimum.</summary>
    public int? MinimumSizeMegabytes { get; init; }

    public bool IncludeSubtitles { get; init; } = true;

    public ClashRule ClashRule { get; init; } = ClashRule.Rename;

    /// <summary>
    /// Clean up without asking first where there's no Recycle Bin (network and removable drives), deleting
    /// permanently (D22). When false, the user is asked each time.
    /// </summary>
    public bool DeleteWhereNoRecycleBin { get; init; }

    /// <summary>All settings back to default, except the last folder (FR-SET-3).</summary>
    public AppSettings WithDefaultsRestored() => Default with { LastRootFolder = LastRootFolder };

    public ScanOptions ToScanOptions() => new()
    {
        VideoExtensions = VideoExtensions,
        ExclusionWords = ExclusionWords,
        MinimumSizeBytes = MinimumSizeMegabytes is > 0 ? MinimumSizeMegabytes * BytesPerMegabyte : null,
        IncludeSubtitles = IncludeSubtitles,
    };

    /// <summary>Repairs values a hand-edited or old settings file might contain.</summary>
    internal AppSettings Sanitized() => this with
    {
        VideoExtensions = CleanList(VideoExtensions) is { Count: > 0 } videos ? videos : ScanOptions.DefaultVideoExtensions,
        ExclusionWords = CleanList(ExclusionWords) ?? [],
        MinimumSizeMegabytes = MinimumSizeMegabytes is > 0 ? MinimumSizeMegabytes : null,
        ClashRule = Enum.IsDefined(ClashRule) ? ClashRule : ClashRule.Rename,
        LastRootFolder = string.IsNullOrWhiteSpace(LastRootFolder) ? null : LastRootFolder,
    };

    private static List<string>? CleanList(IReadOnlyList<string>? values) =>
        values?
            .Where(v => !string.IsNullOrWhiteSpace(v))
            .Select(v => v.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
}
