using FileMover.Core.Subtitles;

namespace FileMover.Core.Tests.Subtitles;

// FR-SUB-4
public class SubtitleNamingTests
{
    [Theory]
    // One subtitle: take the video's name.
    [InlineData("English", "Movie", "Movie", 1, "Movie")]
    // Several: video name + original name.
    [InlineData("English", "Movie", "Movie", 2, "Movie.English")]
    // Already starts with the video's name: keep it.
    [InlineData("Movie", "Movie", "Movie", 1, "Movie")]
    [InlineData("Movie.en", "Movie", "Movie", 1, "Movie.en")]
    [InlineData("movie.en", "Movie", "Movie", 2, "Movie.en")]
    // Video renamed because of a clash: follow it.
    [InlineData("English", "Movie", "Movie (1)", 1, "Movie (1)")]
    [InlineData("Movie.en", "Movie", "Movie (1)", 1, "Movie (1).en")]
    [InlineData("French", "Movie", "Movie (1)", 3, "Movie (1).French")]
    // Word boundary: "Movie2" does not start with the name "Movie".
    [InlineData("Movie2", "Movie", "Movie", 2, "Movie.Movie2")]
    public void TargetBaseName(string subtitle, string video, string videoDestination, int count, string expected)
    {
        Assert.Equal(expected, SubtitleNaming.TargetBaseName(subtitle, video, videoDestination, count));
    }
}
