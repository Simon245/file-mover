using FileMover.Core.Cleanup;
using FileMover.Core.Planning;
using FileMover.Core.Scanning;
using FileMover.Core.Tests.TestSupport;

namespace FileMover.Core.Tests.Cleanup;

// FR-CLEAN-1 to FR-CLEAN-5, D15
public sealed class CleanupTests : IDisposable
{
    private readonly TempTree _tree = new();

    public void Dispose() => _tree.Dispose();

    private CleanupPlan Plan(ScanOptions? options = null) =>
        CleanupPlanner.CreatePlan(_tree.Root, options ?? ScanOptions.Default);

    private static string[] Offered(CleanupPlan plan) => plan.Folders.Select(f => f.RelativePath).ToArray();

    // ---- What is offered ----

    [Fact]
    public void AfterRun_LeftoverFoldersAreOffered_HighestOnly()
    {
        _tree.AddFile(@"Movie\Movie.mkv");
        _tree.AddFile(@"Movie\Movie.nfo", size: 10);
        _tree.AddFile(@"Movie\Extras\poster.jpg", size: 30);
        _tree.AddFile(@"Show\S01\Ep01.mkv");
        _ = Workflow.Move(_tree);

        var plan = Plan();

        Assert.Equal(["Movie", "Show"], Offered(plan));
        var movie = plan.Folders[0];
        Assert.Equal(2, movie.FileCount);
        Assert.Equal(40, movie.SizeBytes);
    }

    [Fact]
    public void FolderStillHoldingAnEligibleVideo_IsNotOffered_ButItsCleanSubfoldersAre()
    {
        _tree.AddFile("Movie.mkv", seed: 1);
        _tree.AddFile(@"Movie\Movie.mkv", seed: 2); // Will be skipped by the Skip rule.
        _tree.AddFile(@"Movie\Extras\poster.jpg");
        _ = Workflow.Move(_tree, ClashRule.Skip);

        Assert.Equal([@"Movie\Extras"], Offered(Plan()));
    }

    [Fact]
    public void ExcludedVideos_DoNotStopCleanup()
    {
        _tree.AddFile(@"Movie\Movie.mkv");
        _tree.AddFile(@"Movie\Sample\Movie-sample.mkv");
        _tree.AddFile(@"Movie\trailer-sample.mkv");
        _ = Workflow.Move(_tree);

        Assert.Equal(["Movie"], Offered(Plan()));
    }

    [Fact]
    public void SmallVideos_UnderMinimumSize_DoNotStopCleanup()
    {
        _tree.AddFile(@"Movie\tiny.mkv", size: 5);

        Assert.Equal(["Movie"], Offered(Plan(new ScanOptions { MinimumSizeBytes = 100 })));
        Assert.Empty(Plan().Folders);
    }

    [Fact]
    public void EmptyFolders_AreOffered()
    {
        _tree.AddFolder(@"Empty\Deeper");

        var folder = Assert.Single(Plan().Folders);

        Assert.Equal("Empty", folder.RelativePath);
        Assert.Equal(0, folder.FileCount);
    }

    [Fact]
    public void HiddenFilesInside_AreCountedAndDoNotBlock()
    {
        _tree.AddFile(@"Movie\Thumbs.db", size: 7);
        _tree.SetAttributes(@"Movie\Thumbs.db", FileAttributes.Hidden | FileAttributes.System);

        var folder = Assert.Single(Plan().Folders);

        Assert.Equal(1, folder.FileCount);
        Assert.Equal(7, folder.SizeBytes);
    }

    [Fact]
    public void HiddenEligibleVideoInside_Blocks()
    {
        _tree.AddFile(@"Movie\Hidden\movie.mkv");
        _tree.SetAttributes(@"Movie\Hidden", FileAttributes.Hidden);

        Assert.Empty(Plan().Folders);
    }

    [Fact]
    public void HiddenOrSystemFolders_AreNeverOfferedThemselves()
    {
        _tree.AddFile(@".thumbnails\a.jpg");
        _tree.SetAttributes(".thumbnails", FileAttributes.Hidden);
        _tree.AddFile(@"System\b.dat");
        _tree.SetAttributes("System", FileAttributes.System);

        Assert.Empty(Plan().Folders);
    }

    [Fact]
    public void UnreadableFolder_BlocksEverythingAboveIt()
    {
        _tree.AddFile(@"Movie\Locked\x.txt");
        _tree.AddFile(@"Movie\Open\y.txt");
        _tree.DenyListing(@"Movie\Locked");

        var plan = Plan();

        Assert.Equal([@"Movie\Open"], Offered(plan));
        Assert.Contains(plan.Warnings, w => w.Path == _tree.PathOf(@"Movie\Locked"));
    }

    [Fact]
    public void Links_BlockTheirFolder()
    {
        var outside = _tree.AddFolder("Target");
        _tree.AddFile(@"Target\keep.txt");
        _tree.AddJunction(@"Movie\Link", outside);

        var plan = Plan();

        Assert.Equal(["Target"], Offered(plan));
        Assert.Contains(plan.Warnings, w => w.Message.Contains("link", StringComparison.Ordinal));
    }

    [Fact]
    public void RootIsNeverOffered_AndFilesInRootAreIgnored()
    {
        _tree.AddFile("notes.txt");

        Assert.Empty(Plan().Folders);
    }

    // ---- Recycling ----

    [Fact]
    public void Execute_RecyclesConfirmedFoldersOnly()
    {
        _tree.AddFile(@"A\a.nfo");
        _tree.AddFile(@"B\b.nfo");
        _tree.AddFile("keep.mkv");
        var plan = Plan();
        var bin = _tree.RecycleBin();

        var result = CleanupExecutor.Execute(plan, [plan.Folders[0]], bin, _tree.Storage());

        Assert.Equal(CleanupStatus.Recycled, Assert.Single(result.Items).Status);
        Assert.False(Directory.Exists(_tree.PathOf("A")));
        Assert.True(Directory.Exists(_tree.PathOf("B")));
        Assert.True(File.Exists(_tree.PathOf("keep.mkv")));
        Assert.Equal([_tree.PathOf("A")], bin.Recycled);
        Assert.True(Directory.Exists(_tree.Root));
    }

    // ---- Large folders (D19) ----

    [Theory]
    [InlineData(CleanupFolder.LargeFolderBytes, false)]
    [InlineData(CleanupFolder.LargeFolderBytes + 1, true)]
    public void IsLarge_OnlyOver1GB(long size, bool expected) =>
        Assert.Equal(expected, new CleanupFolder(@"C:\x\A", "A", 1, size).IsLarge);

    /// <summary>The same folders as <see cref="Plan"/>, but with "Big" reported as 2 GB, so no real 2 GB file is needed.</summary>
    private CleanupPlan PlanWithLargeFolder()
    {
        var real = Plan();
        return new CleanupPlan
        {
            RootPath = real.RootPath,
            Options = real.Options,
            Warnings = real.Warnings,
            Folders = real.Folders
                .Select(f => f.RelativePath == "Big" ? f with { SizeBytes = 2 * CleanupFolder.LargeFolderBytes } : f)
                .ToList(),
        };
    }

    [Fact]
    public void Execute_LargeFolderNotConfirmed_IsSkipped_OthersRecycled()
    {
        _tree.AddFile(@"Big\big.iso");
        _tree.AddFile(@"Small\a.nfo");
        var plan = PlanWithLargeFolder();
        var bin = _tree.RecycleBin();

        var result = CleanupExecutor.Execute(plan, plan.Folders, bin, _tree.Storage());

        var big = result.Items.Single(i => i.Folder.RelativePath == "Big");
        Assert.Equal(CleanupStatus.Skipped, big.Status);
        Assert.Contains("Over 1 GB", big.Reason, StringComparison.Ordinal);
        Assert.True(Directory.Exists(_tree.PathOf("Big")));
        Assert.Equal([_tree.PathOf("Small")], bin.Recycled);
    }

    [Fact]
    public void Execute_LargeFolderConfirmed_IsRecycled()
    {
        _tree.AddFile(@"Big\big.iso");
        var plan = PlanWithLargeFolder();
        var bin = _tree.RecycleBin();

        var item = Assert.Single(CleanupExecutor.Execute(plan, plan.Folders, bin, _tree.Storage(), consent: new CleanupConsent(LargeFolders: true)).Items);

        Assert.Equal(CleanupStatus.Recycled, item.Status);
        Assert.False(Directory.Exists(_tree.PathOf("Big")));
    }

    [Fact]
    public void Execute_LargeFolderConfirmed_StillNeedsARecycleBin()
    {
        _tree.AddFile(@"Big\big.iso");
        var plan = PlanWithLargeFolder();
        var bin = _tree.RecycleBin();
        bin.Available = false;

        var item = Assert.Single(CleanupExecutor.Execute(plan, plan.Folders, bin, _tree.Storage(), consent: new CleanupConsent(LargeFolders: true)).Items);

        Assert.Equal(CleanupStatus.Skipped, item.Status);
        Assert.True(Directory.Exists(_tree.PathOf("Big")));
    }

    // ---- No Recycle Bin: permanent deletion only with consent (D22) ----

    private static readonly CleanupConsent PermanentDeletion = new(PermanentDeletion: true);

    private FakeRecycleBin NoRecycleBin()
    {
        var bin = _tree.RecycleBin();
        bin.Available = false;
        return bin;
    }

    [Fact]
    public void Execute_NoRecycleBin_WithConsent_DeletesEverythingInside()
    {
        _tree.AddFile(@"Old\info.nfo");
        _tree.AddFile(@"Old\Extras\poster.jpg");
        _tree.AddFile(@"Old\hidden.txt");
        _tree.SetAttributes(@"Old\hidden.txt", FileAttributes.Hidden);
        _tree.AddFile(@"Old\readonly.txt");
        _tree.SetAttributes(@"Old\readonly.txt", FileAttributes.ReadOnly);
        _tree.AddFile("keep.mkv");
        var plan = Plan();
        var bin = NoRecycleBin();

        var item = Assert.Single(CleanupExecutor.Execute(plan, plan.Folders, bin, _tree.Storage(), PermanentDeletion).Items);

        Assert.Equal(CleanupStatus.Deleted, item.Status);
        Assert.False(Directory.Exists(_tree.PathOf("Old")));
        Assert.Empty(bin.Recycled);
        Assert.True(File.Exists(_tree.PathOf("keep.mkv")));
        Assert.True(Directory.Exists(_tree.Root));
    }

    [Fact]
    public void Execute_NoRecycleBin_WithConsent_StillRechecksFolder()
    {
        _tree.AddFile(@"Old\info.nfo");
        var plan = Plan();
        _tree.AddFile(@"Old\New Download.mkv");

        var item = Assert.Single(CleanupExecutor.Execute(plan, plan.Folders, NoRecycleBin(), _tree.Storage(), PermanentDeletion).Items);

        Assert.Equal(CleanupStatus.Skipped, item.Status);
        Assert.True(File.Exists(_tree.PathOf(@"Old\New Download.mkv")));
    }

    [Fact]
    public void Execute_NoRecycleBin_WithConsent_LargeFolderNeedsNoSeparateConsent()
    {
        _tree.AddFile(@"Big\big.iso");
        var plan = PlanWithLargeFolder();

        var item = Assert.Single(CleanupExecutor.Execute(plan, plan.Folders, NoRecycleBin(), _tree.Storage(), PermanentDeletion).Items);

        Assert.Equal(CleanupStatus.Deleted, item.Status);
    }

    [Fact]
    public void Execute_RecycleBinAvailable_PermanentConsentStillRecycles()
    {
        _tree.AddFile(@"Old\info.nfo");
        var plan = Plan();
        var bin = _tree.RecycleBin();

        var item = Assert.Single(CleanupExecutor.Execute(plan, plan.Folders, bin, _tree.Storage(), PermanentDeletion).Items);

        Assert.Equal(CleanupStatus.Recycled, item.Status);
        Assert.Single(bin.Recycled);
    }

    [Fact]
    public void DeletePermanently_FolderContainingALink_DeletesNothing()
    {
        var outside = Path.Combine(_tree.StorageFolder, "Outside");
        Directory.CreateDirectory(outside);
        var precious = Path.Combine(outside, "precious.mkv");
        File.WriteAllText(precious, "keep me");
        _tree.AddFile(@"Old\info.nfo");
        _tree.AddJunction(@"Old\Deeper\Link", outside);

        var error = Assert.Throws<IOException>(() => CleanupExecutor.DeletePermanently(_tree.PathOf("Old")));

        Assert.Contains("is a link", error.Message, StringComparison.Ordinal);
        Assert.True(File.Exists(precious));
        Assert.True(File.Exists(_tree.PathOf(@"Old\info.nfo")), "Nothing is deleted");
    }

    [Fact]
    public void DeletePermanently_ReadOnlyFolderAndFiles_AreDeleted()
    {
        _tree.AddFile(@"Old\Sub\locked-down.nfo");
        _tree.SetAttributes(@"Old\Sub\locked-down.nfo", FileAttributes.ReadOnly);
        new DirectoryInfo(_tree.PathOf(@"Old\Sub")).Attributes |= FileAttributes.ReadOnly;

        CleanupExecutor.DeletePermanently(_tree.PathOf("Old"));

        Assert.False(Directory.Exists(_tree.PathOf("Old")));
    }

    [Fact]
    public void Execute_RecycleBinUnavailable_SkipsAndKeepsFolder()
    {
        _tree.AddFile(@"A\a.nfo");
        var plan = Plan();
        var bin = _tree.RecycleBin();
        bin.Available = false;

        var item = Assert.Single(CleanupExecutor.Execute(plan, plan.Folders, bin, _tree.Storage()).Items);

        Assert.Equal(CleanupStatus.Skipped, item.Status);
        Assert.Contains("Recycle Bin isn't available", item.Reason, StringComparison.Ordinal);
        Assert.True(Directory.Exists(_tree.PathOf("A")));
        Assert.Empty(bin.Recycled);
    }

    [Fact]
    public void Execute_VideoAddedAfterPreview_SkipsFolder()
    {
        _tree.AddFile(@"A\a.nfo");
        var plan = Plan();
        _tree.AddFile(@"A\New Download.mkv");

        var item = Assert.Single(CleanupExecutor.Execute(plan, plan.Folders, _tree.RecycleBin(), _tree.Storage()).Items);

        Assert.Equal(CleanupStatus.Skipped, item.Status);
        Assert.True(File.Exists(_tree.PathOf(@"A\New Download.mkv")));
    }

    [Fact]
    public void Execute_SampleFolderOffered_IsStillCleanAtRecheck()
    {
        _tree.AddFile(@"Movie\Movie.mkv");
        _tree.AddFile(@"Movie\Sample\sample.mkv");
        _tree.AddFile(@"Movie\Sample\Inner\clip.mkv");
        _tree.AddFile("Movie.mkv", seed: 9); // Movie\Movie.mkv will be skipped, so only Sample is offered.
        _ = Workflow.Move(_tree, ClashRule.Skip);
        var plan = Plan();
        Assert.Equal([@"Movie\Sample"], Offered(plan));

        var item = Assert.Single(CleanupExecutor.Execute(plan, plan.Folders, _tree.RecycleBin(), _tree.Storage()).Items);

        Assert.Equal(CleanupStatus.Recycled, item.Status);
    }

    [Fact]
    public void Execute_FolderNotInPlan_Throws()
    {
        _tree.AddFile(@"A\a.nfo");
        var plan = Plan();
        var outsider = new CleanupFolder(_tree.Root, ".", 0, 0);

        Assert.Throws<ArgumentException>(() =>
            CleanupExecutor.Execute(plan, [outsider], _tree.RecycleBin(), _tree.Storage()));
        Assert.True(Directory.Exists(_tree.PathOf("A")));
    }

    [Fact]
    public void Execute_Cancelled_LeavesRemainingFolders()
    {
        _tree.AddFile(@"A\a.nfo");
        _tree.AddFile(@"B\b.nfo");
        var plan = Plan();
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var result = CleanupExecutor.Execute(plan, plan.Folders, _tree.RecycleBin(), _tree.Storage(), cancellationToken: cts.Token);

        Assert.All(result.Items, i => Assert.Equal(CleanupStatus.NotRun, i.Status));
        Assert.True(Directory.Exists(_tree.PathOf("A")));
    }

    [Fact]
    public void Execute_WritesLog()
    {
        _tree.AddFile(@"A\a.nfo");
        var plan = Plan();

        var result = CleanupExecutor.Execute(plan, plan.Folders, _tree.RecycleBin(), _tree.Storage());

        Assert.NotNull(result.LogPath);
        Assert.Contains("[Recycled]", File.ReadAllText(result.LogPath), StringComparison.Ordinal);
    }

    // ---- The real Recycle Bin: only the safety check is tested, never an actual recycle ----

    [Fact]
    public void WindowsRecycleBin_NetworkPaths_AreNeverTrusted()
    {
        var bin = new WindowsRecycleBin();

        Assert.False(bin.IsAvailableFor(@"\\server\share\Videos"));
        Assert.True(bin.IsAvailableFor(_tree.Root)); // %TEMP% is on a local fixed drive.
    }
}
