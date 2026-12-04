using FileMover.Core.Scanning;
using FileMover.Core.Tests.TestSupport;

namespace FileMover.Core.Tests.Scanning;

// FR-SCAN-1 to FR-SCAN-6
public sealed class FolderScannerTests : IDisposable
{
    private readonly TempTree _tree = new();

    public void Dispose() => _tree.Dispose();

    private ScanResult Scan(ScanOptions? options = null) => FolderScanner.Scan(_tree.Root, options ?? ScanOptions.Default);

    private static string[] Relative(IEnumerable<MediaFile> files) => files.Select(f => f.RelativePath).ToArray();

    [Fact]
    public void Scan_FindsVideosAtAnyDepth()
    {
        _tree.AddFile(@"A\one.mkv");
        _tree.AddFile(@"B\C\D\two.mp4");

        var result = Scan();

        Assert.Equal([@"A\one.mkv", @"B\C\D\two.mp4"], Relative(result.Videos));
        Assert.Equal(_tree.Root, result.RootPath);
    }

    [Fact]
    public void Scan_IgnoresFilesDirectlyInRoot()
    {
        _tree.AddFile("already-here.mkv");
        _tree.AddFile(@"Sub\movie.mkv");

        Assert.Equal([@"Sub\movie.mkv"], Relative(Scan().Videos));
    }

    [Theory]
    [InlineData(@"\")]
    [InlineData(@"\\")]
    public void Scan_RootWithTrailingSlashOrDifferentCase_StillIgnoresRootFiles(string suffix)
    {
        _tree.AddFile("already-here.mkv");
        _tree.AddFile(@"Sub\movie.mkv");

        var result = FolderScanner.Scan(_tree.Root.ToUpperInvariant() + suffix, ScanOptions.Default);

        Assert.Single(result.Videos);
        Assert.Equal(_tree.Root, result.RootPath, ignoreCase: true);
    }

    [Fact]
    public void Scan_SkipsHiddenAndSystemFoldersAndFiles()
    {
        _tree.AddFile(@"Hidden\a.mkv");
        _tree.SetAttributes("Hidden", FileAttributes.Hidden);
        _tree.AddFile(@"System\b.mkv");
        _tree.SetAttributes("System", FileAttributes.System);
        _tree.AddFile(@"Visible\hidden.mkv");
        _tree.SetAttributes(@"Visible\hidden.mkv", FileAttributes.Hidden);
        _tree.AddFile(@"Visible\shown.mkv");

        Assert.Equal([@"Visible\shown.mkv"], Relative(Scan().Videos));
    }

    [Fact]
    public void Scan_DoesNotFollowJunctions_EvenOneLoopingBackToRoot()
    {
        _tree.AddFile(@"Real\movie.mkv");
        _tree.AddJunction(@"Real\LoopToRoot", _tree.Root);
        _tree.AddJunction("LinkToReal", _tree.PathOf("Real"));

        var result = Scan();

        Assert.Equal([@"Real\movie.mkv"], Relative(result.Videos));
        Assert.Equal(2, result.Warnings.Count(w => w.Message.Contains("link", StringComparison.Ordinal)));
    }

    [Fact]
    public void Scan_UnreadableFolder_IsWarnedAndScanContinues()
    {
        _tree.AddFile(@"Locked\secret.mkv");
        _tree.AddFile(@"Open\movie.mkv");
        _tree.DenyListing("Locked");

        var result = Scan();

        Assert.Equal([@"Open\movie.mkv"], Relative(result.Videos));
        var warning = Assert.Single(result.Warnings);
        Assert.Equal(_tree.PathOf("Locked"), warning.Path);
    }

    [Fact]
    public void Scan_MissingRoot_Throws()
    {
        Assert.Throws<DirectoryNotFoundException>(() => FolderScanner.Scan(_tree.PathOf("missing"), ScanOptions.Default));
    }

    [Fact]
    public void Scan_Cancelled_Throws()
    {
        _tree.AddFile(@"A\one.mkv");
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        Assert.ThrowsAny<OperationCanceledException>(
            () => FolderScanner.Scan(_tree.Root, ScanOptions.Default, cancellationToken: cts.Token));
    }

    [Fact]
    public void Scan_ReportsProgressForEachFolder()
    {
        _tree.AddFile(@"A\one.mkv");
        _tree.AddFile(@"B\two.mkv");
        var progress = new RecordingProgress<ScanProgress>();

        var result = FolderScanner.Scan(_tree.Root, ScanOptions.Default, progress);

        Assert.Equal(3, result.FoldersScanned);
        Assert.Equal(3, progress.Reports.Count);
        Assert.Equal(2, progress.Reports[^1].VideosFound);
    }

    [Fact]
    public void Scan_RecordsSizeAndPaths()
    {
        var path = _tree.AddFile(@"Movie\film.mkv", size: 1234);

        var video = Assert.Single(Scan().Videos);

        Assert.Equal(path, video.FullPath);
        Assert.Equal(1234, video.SizeBytes);
        Assert.Equal("film.mkv", video.FileName);
        Assert.Equal("film", video.BaseName);
    }

    [Fact]
    public void Scan_LeavesDiskUnchanged()
    {
        _tree.AddFile(@"Movie\film.mkv");
        _tree.AddFile(@"Movie\Subs\English.srt");
        _tree.AddFile(@"Movie\Sample\sample.mkv");
        var before = _tree.Snapshot();

        _ = Scan();

        Assert.Equal(before, _tree.Snapshot());
    }
}
