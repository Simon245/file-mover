using System.Diagnostics;
using FileMover.Core.Planning;
using FileMover.Core.Scanning;
using FileMover.Core.Tests.TestSupport;
using Xunit.Abstractions;

namespace FileMover.Core.Tests;

// NFR-5: scanning and planning 10,000 files takes under 10 seconds.
public sealed class PerformanceTests(ITestOutputHelper output) : IDisposable
{
    private readonly TempTree _tree = new();

    public void Dispose() => _tree.Dispose();

    [Fact]
    [Trait("Category", "Performance")]
    public void ScanAndPlan_10000Files_UnderTenSeconds()
    {
        // 1,000 release folders x 10 files: a video, a subtitle, a sample and 7 extras.
        for (var i = 0; i < 1000; i++)
        {
            var folder = $@"Release {i:D4}\";
            _tree.AddFile(folder + $"Movie {i:D4}.mkv", seed: (byte)i);
            _tree.AddFile(folder + $"Movie {i:D4}.srt");
            _tree.AddFile(folder + @"Sample\sample.mkv");
            for (var x = 0; x < 7; x++)
            {
                _tree.AddFile(folder + $"extra{x}.nfo");
            }
        }

        var stopwatch = Stopwatch.StartNew();
        var scan = FolderScanner.Scan(_tree.Root, ScanOptions.Default);
        var plan = MovePlanner.CreatePlan(scan, ClashRule.Rename);
        stopwatch.Stop();
        output.WriteLine($"Scan + plan of 10,000 files: {stopwatch.Elapsed.TotalMilliseconds:0} ms");

        Assert.Equal(1000, scan.Videos.Count);
        Assert.Equal(2000, plan.Summary.ItemsToMove);
        Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(10), $"Took {stopwatch.Elapsed.TotalSeconds:0.0} s");
    }
}
