namespace FileMover.Core.Scanning;

/// <summary>
/// User-adjustable scan settings (FR-FILT, FR-SUB-1).
/// Extensions may be written with or without the leading dot, in any case.
/// </summary>
public sealed record ScanOptions
{
    public static IReadOnlyList<string> DefaultVideoExtensions { get; } =
        ["mkv", "mp4", "avi", "m4v", "mov", "wmv", "webm"];

    public static IReadOnlyList<string> DefaultExclusionWords { get; } = ["sample"];

    /// <summary>Subtitle types are fixed (FR-SUB-1). <c>sub</c> + <c>idx</c> pairs count as one subtitle.</summary>
    public static IReadOnlyList<string> SubtitleExtensions { get; } = ["srt", "ass", "ssa", "vtt", "sub", "idx"];

    public static ScanOptions Default { get; } = new();

    public IReadOnlyList<string> VideoExtensions { get; init; } = DefaultVideoExtensions;

    public IReadOnlyList<string> ExclusionWords { get; init; } = DefaultExclusionWords;

    /// <summary>Videos smaller than this are excluded. Null or zero means no minimum.</summary>
    public long? MinimumSizeBytes { get; init; }

    public bool IncludeSubtitles { get; init; } = true;
}
