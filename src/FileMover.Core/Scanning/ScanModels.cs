using FileMover.Core.Subtitles;

namespace FileMover.Core.Scanning;

/// <summary>A file found by the scan.</summary>
/// <param name="FullPath">Absolute path.</param>
/// <param name="RelativePath">Path relative to the root folder.</param>
/// <param name="SizeBytes">File size.</param>
public sealed record MediaFile(string FullPath, string RelativePath, long SizeBytes)
{
    public string FileName => Path.GetFileName(FullPath);

    public string BaseName => Path.GetFileNameWithoutExtension(FullPath);

    public string Extension => Path.GetExtension(FullPath);
}

/// <summary>A video that matched the video types but was excluded (FR-FILT-4).</summary>
public sealed record ExcludedFile(MediaFile File, string Reason);

/// <summary>Something the scan skipped or couldn't read (FR-SCAN-5).</summary>
public sealed record ScanWarning(string Path, string Message);

/// <summary>Progress reported once per folder scanned (FR-SCAN-6).</summary>
public sealed record ScanProgress(int FoldersScanned, int VideosFound, string CurrentFolder);

/// <summary>Everything the scan found. Nothing on disk has been changed.</summary>
public sealed class ScanResult
{
    public required string RootPath { get; init; }

    public required ScanOptions Options { get; init; }

    /// <summary>Eligible videos in subfolders, sorted by relative path.</summary>
    public required IReadOnlyList<MediaFile> Videos { get; init; }

    public required IReadOnlyList<ExcludedFile> ExcludedVideos { get; init; }

    /// <summary>Subtitles that will go with a video without asking (FR-SUB-2, FR-SUB-3).</summary>
    public required IReadOnlyList<SubtitleAssignment> AutomaticSubtitles { get; init; }

    /// <summary>Videos where the user must choose subtitles (FR-SUB-5).</summary>
    public required IReadOnlyList<SubtitleChoice> SubtitleChoices { get; init; }

    public required IReadOnlyList<ScanWarning> Warnings { get; init; }

    public required int FoldersScanned { get; init; }
}
