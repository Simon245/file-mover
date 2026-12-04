using FileMover.Core.Scanning;

namespace FileMover.Core.Tests.Scanning;

public class NameTokensTests
{
    [Theory]
    [InlineData("movie-sample", "sample", true)]
    [InlineData("Movie (Sample)", "sample", true)]
    [InlineData("Samples of Life", "sample", false)]
    [InlineData("", "sample", false)]
    [InlineData("movie", "", false)]
    [InlineData("a.Behind_the-Scenes.b", "behind the scenes", true)]
    [InlineData("behind scenes the", "behind the scenes", false)]
    public void ContainsPhrase(string name, string phrase, bool expected)
    {
        Assert.Equal(expected, NameTokens.ContainsPhrase(name, phrase));
    }

    [Theory]
    [InlineData("Episode 01", "Episode 01", true)]
    [InlineData("episode 01.en", "Episode 01", true)]
    [InlineData("Episode 01 - English", "Episode 01", true)]
    [InlineData("Episode 10", "Episode 1", false)]
    [InlineData("Episode", "Episode 1", false)]
    [InlineData("Movie", "", false)]
    public void StartsWithName(string text, string name, bool expected)
    {
        Assert.Equal(expected, NameTokens.StartsWithName(text, name));
    }
}
