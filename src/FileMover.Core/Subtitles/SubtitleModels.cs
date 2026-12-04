using FileMover.Core.Scanning;

namespace FileMover.Core.Subtitles;

/// <summary>
/// One subtitle: a single file, or a <c>.sub</c> + <c>.idx</c> pair that always moves together (FR-SUB-1).
/// </summary>
public sealed class SubtitleCandidate
{
    public SubtitleCandidate(IReadOnlyList<MediaFile> files)
    {
        ArgumentNullException.ThrowIfNull(files);
        if (files.Count == 0)
        {
            throw new ArgumentException("A subtitle needs at least one file.", nameof(files));
        }

        Files = files;
    }

    /// <summary>The file(s). For a pair, the <c>.sub</c> file is first.</summary>
    public IReadOnlyList<MediaFile> Files { get; }

    /// <summary>Identifies the subtitle: the full path of its first file.</summary>
    public string Path => Files[0].FullPath;

    public string BaseName => Files[0].BaseName;

    public long SizeBytes => Files.Sum(f => f.SizeBytes);

    /// <summary>For display, e.g. <c>Movie\Subs\English.srt</c> or <c>Movie\film.sub + Movie\film.idx</c>.</summary>
    public string DisplayName => string.Join(" + ", Files.Select(f => f.RelativePath));

    public override string ToString() => DisplayName;

    /// <summary>
    /// Groups subtitle files into candidates: <c>.sub</c> + <c>.idx</c> with the same name and folder become one;
    /// a lone <c>.idx</c> (unusable without its <c>.sub</c>) is dropped.
    /// </summary>
    internal static IReadOnlyList<SubtitleCandidate> FromFiles(IEnumerable<MediaFile> files)
    {
        var result = new List<SubtitleCandidate>();
        var groups = files.GroupBy(
            f => System.IO.Path.Combine(System.IO.Path.GetDirectoryName(f.FullPath) ?? string.Empty, f.BaseName),
            StringComparer.OrdinalIgnoreCase);

        foreach (var group in groups)
        {
            var sub = group.FirstOrDefault(f => f.Extension.Equals(".sub", StringComparison.OrdinalIgnoreCase));
            var idx = group.FirstOrDefault(f => f.Extension.Equals(".idx", StringComparison.OrdinalIgnoreCase));

            foreach (var file in group)
            {
                if (file == idx)
                {
                    continue;
                }

                result.Add(file == sub && idx is not null
                    ? new SubtitleCandidate([sub, idx])
                    : new SubtitleCandidate([file]));
            }
        }

        return result
            .OrderBy(c => c.Files[0].RelativePath, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }
}

/// <summary>A subtitle that goes with a video automatically.</summary>
public sealed record SubtitleAssignment(MediaFile Video, SubtitleCandidate Subtitle);

/// <summary>A video whose subtitles the user must choose from <paramref name="Options"/> (FR-SUB-5).</summary>
public sealed record SubtitleChoice(MediaFile Video, IReadOnlyList<SubtitleCandidate> Options);

/// <summary>The user ticked <paramref name="SubtitlePath"/> (a <see cref="SubtitleCandidate.Path"/>) for a video.</summary>
public sealed record SubtitleSelection(string VideoPath, string SubtitlePath);

/// <summary>Result of matching subtitles to the videos in one folder.</summary>
public sealed record SubtitleMatchResult(
    IReadOnlyList<SubtitleAssignment> Automatic,
    IReadOnlyList<SubtitleChoice> Choices);
