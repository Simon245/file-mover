using FileMover.Core.Scanning;
using FileMover.Core.Tests.TestSupport;

namespace FileMover.Core.Tests.Subtitles;

// FR-SUB-1 to FR-SUB-3, FR-SUB-7: which subtitles the scan finds, against real folders
public sealed class SubtitleScanTests : IDisposable
{
    private readonly TempTree _tree = new();

    public void Dispose() => _tree.Dispose();

    private ScanResult Scan(ScanOptions? options = null) => FolderScanner.Scan(_tree.Root, options ?? ScanOptions.Default);

    [Theory]
    [InlineData("srt")]
    [InlineData("ass")]
    [InlineData("ssa")]
    [InlineData("vtt")]
    [InlineData("sub")]
    [InlineData("SRT")]
    public void SubtitleTypes_AreRecognised(string extension)
    {
        _tree.AddFile(@"Movie\Movie.mkv");
        _tree.AddFile(@"Movie\English." + extension);

        Assert.Single(Scan().AutomaticSubtitles);
    }

    [Fact]
    public void SubtitleInSameFolder_IsAutomatic()
    {
        _tree.AddFile(@"Movie\Movie.mkv");
        _tree.AddFile(@"Movie\Movie.srt");

        var auto = Assert.Single(Scan().AutomaticSubtitles);

        Assert.Equal(@"Movie\Movie.srt", auto.Subtitle.DisplayName);
    }

    [Fact]
    public void SubtitleInSubsFolder_IsAutomatic()
    {
        _tree.AddFile(@"Movie\Movie.mkv");
        _tree.AddFile(@"Movie\Subs\English.srt");

        var auto = Assert.Single(Scan().AutomaticSubtitles);

        Assert.Equal(@"Movie\Subs\English.srt", auto.Subtitle.DisplayName);
    }

    [Fact]
    public void SeveralSubtitlesAcrossFolderAndSubs_AreAsked()
    {
        _tree.AddFile(@"Movie\Movie.mkv");
        _tree.AddFile(@"Movie\Movie.srt");
        _tree.AddFile(@"Movie\Subs\English.srt");
        _tree.AddFile(@"Movie\Subs\French.srt");

        var result = Scan();

        Assert.Empty(result.AutomaticSubtitles);
        var choice = Assert.Single(result.SubtitleChoices);
        Assert.Equal(3, choice.Options.Count);
    }

    [Fact]
    public void SubIdxPair_CountsAsOneSubtitle()
    {
        _tree.AddFile(@"Movie\Movie.mkv");
        _tree.AddFile(@"Movie\film.sub");
        _tree.AddFile(@"Movie\film.idx");

        var auto = Assert.Single(Scan().AutomaticSubtitles);

        Assert.Equal(["film.sub", "film.idx"], auto.Subtitle.Files.Select(f => f.FileName));
    }

    [Fact]
    public void LoneIdx_IsIgnored()
    {
        _tree.AddFile(@"Movie\Movie.mkv");
        _tree.AddFile(@"Movie\film.idx");

        var result = Scan();

        Assert.Empty(result.AutomaticSubtitles);
        Assert.Empty(result.SubtitleChoices);
    }

    [Fact]
    public void SeasonPack_MatchesByName()
    {
        _tree.AddFile(@"Show\S01E01.mkv");
        _tree.AddFile(@"Show\S01E02.mkv");
        _tree.AddFile(@"Show\Subs\S01E01.en.srt");
        _tree.AddFile(@"Show\Subs\S01E02.en.srt");

        var result = Scan();

        Assert.Equal(2, result.AutomaticSubtitles.Count);
        Assert.All(result.AutomaticSubtitles, a => Assert.StartsWith(a.Video.BaseName, a.Subtitle.BaseName, StringComparison.Ordinal));
        Assert.Empty(result.SubtitleChoices);
    }

    [Fact]
    public void SubtitlesOfNestedVideoFolder_StayWithThatFolder()
    {
        _tree.AddFile(@"Show\Episode.mkv");
        _tree.AddFile(@"Show\Extras\Bonus.mkv");
        _tree.AddFile(@"Show\Extras\Bonus.srt");

        var auto = Assert.Single(Scan().AutomaticSubtitles);

        Assert.Equal("Bonus.mkv", auto.Video.FileName);
    }

    [Fact]
    public void SubtitlesInRoot_AreIgnored()
    {
        _tree.AddFile("English.srt");
        _tree.AddFile(@"Movie\Movie.mkv");

        var result = Scan();

        Assert.Empty(result.AutomaticSubtitles);
        Assert.Empty(result.SubtitleChoices);
    }

    [Fact]
    public void SubtitlesOfExcludedVideos_AreIgnored()
    {
        _tree.AddFile(@"Movie\Movie.mkv");
        _tree.AddFile(@"Movie\Movie.srt");
        _tree.AddFile(@"Movie\Sample\sample.mkv");
        _tree.AddFile(@"Movie\Sample\sample.srt");
        _tree.AddFile(@"Other\sample.mkv");
        _tree.AddFile(@"Other\sample.srt");

        var auto = Assert.Single(Scan().AutomaticSubtitles);

        Assert.Equal("Movie.srt", auto.Subtitle.Files[0].FileName);
    }

    [Fact]
    public void SubtitlesSwitchedOff_NothingFound()
    {
        _tree.AddFile(@"Movie\Movie.mkv");
        _tree.AddFile(@"Movie\Movie.srt");

        var result = Scan(new ScanOptions { IncludeSubtitles = false });

        Assert.Empty(result.AutomaticSubtitles);
        Assert.Empty(result.SubtitleChoices);
    }
}
