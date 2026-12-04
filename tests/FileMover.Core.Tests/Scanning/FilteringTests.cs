using FileMover.Core.Scanning;
using FileMover.Core.Tests.TestSupport;

namespace FileMover.Core.Tests.Scanning;

// FR-FILT-1 to FR-FILT-4
public sealed class FilteringTests : IDisposable
{
    private readonly TempTree _tree = new();

    public void Dispose() => _tree.Dispose();

    private ScanResult Scan(ScanOptions? options = null) => FolderScanner.Scan(_tree.Root, options ?? ScanOptions.Default);

    [Theory]
    [InlineData("a.mkv")]
    [InlineData("a.mp4")]
    [InlineData("a.avi")]
    [InlineData("a.m4v")]
    [InlineData("a.mov")]
    [InlineData("a.wmv")]
    [InlineData("a.webm")]
    [InlineData("a.MKV")]
    [InlineData("a.Mp4")]
    public void DefaultVideoTypes_AreFound_IgnoringCase(string fileName)
    {
        _tree.AddFile(@"Sub\" + fileName);

        Assert.Single(Scan().Videos);
    }

    [Theory]
    [InlineData("a.txt")]
    [InlineData("a.nfo")]
    [InlineData("a.jpg")]
    [InlineData("a.mkv.part")]
    [InlineData("mkv")]
    public void OtherFiles_AreIgnored(string fileName)
    {
        _tree.AddFile(@"Sub\" + fileName);

        var result = Scan();

        Assert.Empty(result.Videos);
        Assert.Empty(result.ExcludedVideos);
    }

    [Fact]
    public void CustomVideoTypes_AcceptWithOrWithoutDot()
    {
        _tree.AddFile(@"Sub\a.ts");
        _tree.AddFile(@"Sub\b.flv");
        _tree.AddFile(@"Sub\c.mkv");

        var result = Scan(new ScanOptions { VideoExtensions = ["ts", " .FLV "] });

        Assert.Equal(["a.ts", "b.flv"], result.Videos.Select(v => v.FileName));
    }

    [Theory]
    [InlineData("movie-sample.mkv")]
    [InlineData("movie.sample.mkv")]
    [InlineData("Sample.mkv")]
    [InlineData("movie [SAMPLE].mkv")]
    [InlineData("movie_sample_1080p.mkv")]
    public void ExclusionWord_AsWholeWord_Excludes(string fileName)
    {
        _tree.AddFile(@"Movie\" + fileName);

        var result = Scan();

        Assert.Empty(result.Videos);
        var excluded = Assert.Single(result.ExcludedVideos);
        Assert.Equal("Name contains excluded word 'sample'", excluded.Reason);
    }

    [Theory]
    [InlineData("Samples of Life.mkv")]
    [InlineData("Resampled.mkv")]
    [InlineData("TheSampleMovie.mkv")]
    public void ExclusionWord_InsideAnotherWord_DoesNotExclude(string fileName)
    {
        _tree.AddFile(@"Movie\" + fileName);

        Assert.Single(Scan().Videos);
    }

    [Theory]
    [InlineData(@"Movie\Sample\movie.mkv", "Sample")]
    [InlineData(@"Movie\samples\movie.mkv", "samples")]
    [InlineData(@"Movie\Sample\Deeper\movie.mkv", "Sample")]
    public void ExcludedFolderName_ExcludesEverythingInside(string relativePath, string folder)
    {
        _tree.AddFile(relativePath);

        var excluded = Assert.Single(Scan().ExcludedVideos);

        Assert.Equal($"In excluded folder '{folder}'", excluded.Reason);
    }

    [Fact]
    public void FolderNameContainingExclusionWord_DoesNotExclude()
    {
        _tree.AddFile(@"Sample Movie\movie.mkv");

        Assert.Single(Scan().Videos);
    }

    [Fact]
    public void MultiWordExclusion_MatchesConsecutiveWords()
    {
        _tree.AddFile(@"Movie\Movie.Behind.The.Scenes.mkv");
        _tree.AddFile(@"Movie\Behind Enemy Lines.mkv");

        var result = Scan(new ScanOptions { ExclusionWords = ["behind the scenes"] });

        Assert.Equal(["Behind Enemy Lines.mkv"], result.Videos.Select(v => v.FileName));
        Assert.Single(result.ExcludedVideos);
    }

    [Fact]
    public void NoExclusionWords_ExcludesNothing()
    {
        _tree.AddFile(@"Movie\Sample\sample.mkv");

        Assert.Single(Scan(new ScanOptions { ExclusionWords = [] }).Videos);
    }

    [Fact]
    public void MinimumSize_ExcludesSmallerVideos()
    {
        _tree.AddFile(@"Movie\small.mkv", size: 99);
        _tree.AddFile(@"Movie\exact.mkv", size: 100);
        _tree.AddFile(@"Movie\big.mkv", size: 101);

        var result = Scan(new ScanOptions { MinimumSizeBytes = 100 });

        Assert.Equal(["big.mkv", "exact.mkv"], result.Videos.Select(v => v.FileName));
        var excluded = Assert.Single(result.ExcludedVideos);
        Assert.Equal("small.mkv", excluded.File.FileName);
        Assert.StartsWith("Smaller than the minimum size", excluded.Reason, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0L)]
    public void MinimumSize_OffByDefault(long? minimum)
    {
        _tree.AddFile(@"Movie\tiny.mkv", size: 1);

        Assert.Single(Scan(new ScanOptions { MinimumSizeBytes = minimum }).Videos);
    }

    [Fact]
    public void ExcludedVideos_ListedWithReason_InPathOrder()
    {
        _tree.AddFile(@"B\sample.mkv");
        _tree.AddFile(@"A\Sample\x.mkv");

        var result = Scan();

        Assert.Equal([@"A\Sample\x.mkv", @"B\sample.mkv"], result.ExcludedVideos.Select(e => e.File.RelativePath));
        Assert.All(result.ExcludedVideos, e => Assert.False(string.IsNullOrEmpty(e.Reason)));
    }
}
