using FileMover.Core.Scanning;

namespace FileMover.Core.Subtitles;

/// <summary>
/// Decides which subtitles go with which video in one video folder (FR-SUB-2, FR-SUB-3, D17).
/// </summary>
public static class SubtitleMatcher
{
    /// <param name="videos">The eligible videos directly in the folder.</param>
    /// <param name="candidates">The folder's subtitle candidates.</param>
    public static SubtitleMatchResult Match(
        IReadOnlyList<MediaFile> videos,
        IReadOnlyList<SubtitleCandidate> candidates)
    {
        ArgumentNullException.ThrowIfNull(videos);
        ArgumentNullException.ThrowIfNull(candidates);

        var automatic = new List<SubtitleAssignment>();
        var choices = new List<SubtitleChoice>();
        if (videos.Count == 0 || candidates.Count == 0)
        {
            return new SubtitleMatchResult(automatic, choices);
        }

        // One video: one subtitle goes automatically, several means ask (FR-SUB-2).
        if (videos.Count == 1)
        {
            if (candidates.Count == 1)
            {
                automatic.Add(new SubtitleAssignment(videos[0], candidates[0]));
            }
            else
            {
                choices.Add(new SubtitleChoice(videos[0], candidates));
            }

            return new SubtitleMatchResult(automatic, choices);
        }

        // Several videos: match by name, longest video name wins (FR-SUB-3).
        var matches = videos.ToDictionary(v => v, _ => new List<SubtitleCandidate>());
        var unmatched = new List<SubtitleCandidate>();
        foreach (var candidate in candidates)
        {
            var best = videos
                .Where(v => NameTokens.StartsWithName(candidate.BaseName, v.BaseName))
                .MaxBy(v => v.BaseName.Length);
            if (best is null)
            {
                unmatched.Add(candidate);
            }
            else
            {
                matches[best].Add(candidate);
            }
        }

        foreach (var video in videos)
        {
            var own = matches[video];
            List<SubtitleCandidate> options;
            if (own.Count == 1)
            {
                automatic.Add(new SubtitleAssignment(video, own[0]));
                options = [.. unmatched];
            }
            else
            {
                options = [.. own, .. unmatched];
            }

            if (options.Count > 0)
            {
                choices.Add(new SubtitleChoice(video, options));
            }
        }

        return new SubtitleMatchResult(automatic, choices);
    }
}
