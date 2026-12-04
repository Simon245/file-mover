using FileMover.Core.Scanning;
using FileMover.Core.Subtitles;

namespace FileMover.Core.Tests.Subtitles;

// FR-SUB-2, FR-SUB-3 (pure matching, no disk)
public class SubtitleMatcherTests
{
    private static MediaFile File(string name) => new(@"C:\Root\Folder\" + name, @"Folder\" + name, 10);

    private static SubtitleCandidate Sub(string name) => new([File(name)]);

    [Fact]
    public void NoCandidates_NothingToDo()
    {
        var result = SubtitleMatcher.Match([File("Movie.mkv")], []);

        Assert.Empty(result.Automatic);
        Assert.Empty(result.Choices);
    }

    [Fact]
    public void OneVideo_OneSubtitle_IsAutomatic_EvenIfNamesDiffer()
    {
        var video = File("Movie.mkv");
        var sub = Sub("English.srt");

        var result = SubtitleMatcher.Match([video], [sub]);

        var auto = Assert.Single(result.Automatic);
        Assert.Equal(video, auto.Video);
        Assert.Same(sub, auto.Subtitle);
        Assert.Empty(result.Choices);
    }

    [Fact]
    public void OneVideo_SeveralSubtitles_AsksWithAllOfThem()
    {
        var video = File("Movie.mkv");
        SubtitleCandidate[] subs = [Sub("English.srt"), Sub("French.srt"), Sub("Movie.srt")];

        var result = SubtitleMatcher.Match([video], subs);

        Assert.Empty(result.Automatic);
        var choice = Assert.Single(result.Choices);
        Assert.Equal(video, choice.Video);
        Assert.Equal(subs, choice.Options);
    }

    [Fact]
    public void SeveralVideos_MatchedByName_AreAutomatic()
    {
        var ep1 = File("Episode 01.mkv");
        var ep2 = File("Episode 02.mkv");
        var sub1 = Sub("Episode 01.srt");
        var sub2 = Sub("episode 02.en.srt");

        var result = SubtitleMatcher.Match([ep1, ep2], [sub1, sub2]);

        Assert.Equal(
            [(ep1, sub1), (ep2, sub2)],
            result.Automatic.Select(a => (a.Video, a.Subtitle)));
        Assert.Empty(result.Choices);
    }

    [Fact]
    public void SeveralVideos_NameMatchRespectsWordBoundary()
    {
        var ep1 = File("Ep 1.mkv");
        var ep10 = File("Ep 10.mkv");
        var sub10 = Sub("Ep 10.srt");

        var result = SubtitleMatcher.Match([ep1, ep10], [sub10]);

        var auto = Assert.Single(result.Automatic);
        Assert.Equal(ep10, auto.Video);
    }

    [Fact]
    public void SeveralVideos_LongestVideoNameWins()
    {
        var movie = File("Movie.mkv");
        var extended = File("Movie - Extended.mkv");
        var sub = Sub("Movie - Extended.en.srt");

        var result = SubtitleMatcher.Match([movie, extended], [sub]);

        Assert.Equal(extended, Assert.Single(result.Automatic).Video);
    }

    [Fact]
    public void SeveralVideos_VideoWithSeveralMatches_IsAsked()
    {
        var ep1 = File("Ep01.mkv");
        var ep2 = File("Ep02.mkv");
        var en = Sub("Ep01.en.srt");
        var fr = Sub("Ep01.fr.srt");
        var ep2Sub = Sub("Ep02.srt");

        var result = SubtitleMatcher.Match([ep1, ep2], [en, fr, ep2Sub]);

        Assert.Equal(ep2, Assert.Single(result.Automatic).Video);
        var choice = Assert.Single(result.Choices);
        Assert.Equal(ep1, choice.Video);
        Assert.Equal([en, fr], choice.Options);
    }

    [Fact]
    public void SeveralVideos_UnmatchedSubtitle_IsOfferedToEveryVideo()
    {
        var ep1 = File("Ep01.mkv");
        var ep2 = File("Ep02.mkv");
        var ep1Sub = Sub("Ep01.srt");
        var english = Sub("English.srt");

        var result = SubtitleMatcher.Match([ep1, ep2], [ep1Sub, english]);

        Assert.Equal(ep1, Assert.Single(result.Automatic).Video);
        Assert.Equal(2, result.Choices.Count);
        Assert.All(result.Choices, c => Assert.Equal([english], c.Options));
    }
}
