using FileMover.Core.Planning;
using FileMover.Core.Settings;
using FileMover.Core.Tests.TestSupport;

namespace FileMover.Core.Tests.Settings;

// FR-SET-1 to FR-SET-3
public sealed class SettingsTests : IDisposable
{
    private readonly TempTree _tree = new();

    public void Dispose() => _tree.Dispose();

    private SettingsStore Store() => new(_tree.Storage());

    private void WriteSettingsFile(string json)
    {
        Directory.CreateDirectory(_tree.StorageFolder);
        File.WriteAllText(_tree.Storage().SettingsFile, json);
    }

    [Fact]
    public void Load_NoFile_DefaultsWithoutWarning()
    {
        var result = Store().Load();

        Assert.Equal(AppSettings.Default, result.Settings);
        Assert.Null(result.Warning);
    }

    [Fact]
    public void SaveThenLoad_RoundTrips()
    {
        var settings = new AppSettings
        {
            LastRootFolder = @"D:\Videos",
            VideoExtensions = ["mkv", "ts"],
            ExclusionWords = ["sample", "trailer"],
            MinimumSizeMegabytes = 50,
            IncludeSubtitles = false,
            ClashRule = ClashRule.Skip,
            DeleteWhereNoRecycleBin = true,
        };

        Store().Save(settings);
        var loaded = Store().Load();

        Assert.Null(loaded.Warning);
        Assert.Equal(settings.LastRootFolder, loaded.Settings.LastRootFolder);
        Assert.Equal(settings.VideoExtensions, loaded.Settings.VideoExtensions);
        Assert.Equal(settings.ExclusionWords, loaded.Settings.ExclusionWords);
        Assert.Equal(50, loaded.Settings.MinimumSizeMegabytes);
        Assert.False(loaded.Settings.IncludeSubtitles);
        Assert.Equal(ClashRule.Skip, loaded.Settings.ClashRule);
        Assert.True(loaded.Settings.DeleteWhereNoRecycleBin);
    }

    [Fact]
    public void Save_IsReadableJson()
    {
        Store().Save(AppSettings.Default with { ClashRule = ClashRule.Skip });

        var json = File.ReadAllText(_tree.Storage().SettingsFile);

        Assert.Contains("\"clashRule\": \"Skip\"", json, StringComparison.Ordinal);
        Assert.False(File.Exists(_tree.Storage().SettingsFile + ".tmp"));
    }

    [Theory]
    [InlineData("{ not json")]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("{\"clashRule\": \"Explode\"}")]
    public void Load_CorruptFile_DefaultsWithWarning(string json)
    {
        WriteSettingsFile(json);

        var result = Store().Load();

        Assert.Equal(AppSettings.Default, result.Settings);
        Assert.NotNull(result.Warning);
    }

    [Fact]
    public void Load_OddValues_AreRepaired()
    {
        WriteSettingsFile("""
            {
              "lastRootFolder": "  ",
              "videoExtensions": ["", " mkv ", "MKV"],
              "exclusionWords": null,
              "minimumSizeMegabytes": -5
            }
            """);

        var settings = Store().Load().Settings;

        Assert.Null(settings.LastRootFolder);
        Assert.Equal(["mkv"], settings.VideoExtensions);
        Assert.Empty(settings.ExclusionWords);
        Assert.Null(settings.MinimumSizeMegabytes);
    }

    [Fact]
    public void Load_EmptyVideoList_FallsBackToDefaults()
    {
        WriteSettingsFile("""{ "videoExtensions": [] }""");

        Assert.Equal(AppSettings.Default.VideoExtensions, Store().Load().Settings.VideoExtensions);
    }

    [Fact]
    public void RestoreDefaults_KeepsLastFolder()
    {
        var custom = new AppSettings { LastRootFolder = @"D:\Videos", MinimumSizeMegabytes = 10, ClashRule = ClashRule.Skip };

        var restored = custom.WithDefaultsRestored();

        Assert.Equal(AppSettings.Default with { LastRootFolder = @"D:\Videos" }, restored);
    }

    [Fact]
    public void ToScanOptions_ConvertsMegabytes()
    {
        Assert.Equal(50L * 1024 * 1024, new AppSettings { MinimumSizeMegabytes = 50 }.ToScanOptions().MinimumSizeBytes);
        Assert.Null(new AppSettings().ToScanOptions().MinimumSizeBytes);
    }
}
