using FileMover.Core.Scanning;

namespace FileMover.Core.Subtitles;

/// <summary>
/// Works out a moved subtitle's new name so players load it with its video (FR-SUB-4, D17).
/// </summary>
public static class SubtitleNaming
{
    /// <summary>
    /// The new file name without extension.
    /// </summary>
    /// <param name="subtitleBaseName">The subtitle's current name without extension, e.g. "English".</param>
    /// <param name="videoBaseName">The video's current name without extension, e.g. "Movie".</param>
    /// <param name="videoDestinationBaseName">The video's name after the move, e.g. "Movie (1)" if it was renamed.</param>
    /// <param name="subtitleCountForVideo">How many subtitles are moving with this video.</param>
    /// <returns>
    /// One subtitle: "Movie". Several: "Movie.English".
    /// If the subtitle already starts with the video's name ("Movie.en"), the part after it is kept: "Movie.en"
    /// (or "Movie (1).en" if the video was renamed).
    /// </returns>
    public static string TargetBaseName(
        string subtitleBaseName,
        string videoBaseName,
        string videoDestinationBaseName,
        int subtitleCountForVideo)
    {
        ArgumentNullException.ThrowIfNull(subtitleBaseName);
        ArgumentNullException.ThrowIfNull(videoBaseName);
        ArgumentNullException.ThrowIfNull(videoDestinationBaseName);

        if (NameTokens.StartsWithName(subtitleBaseName, videoBaseName))
        {
            return videoDestinationBaseName + subtitleBaseName[videoBaseName.Length..];
        }

        return subtitleCountForVideo == 1
            ? videoDestinationBaseName
            : videoDestinationBaseName + "." + subtitleBaseName;
    }
}
