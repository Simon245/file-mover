using FileMover.Core.Tests.TestSupport;

namespace FileMover.Core.Tests;

// FR-ROOT-2, FR-ROOT-3
public sealed class RootValidatorTests : IDisposable
{
    private readonly TempTree _tree = new();

    public void Dispose() => _tree.Dispose();

    [Fact]
    public void Validate_ExistingFolder_IsValidAndNormalised()
    {
        var result = new RootValidator([]).Validate(_tree.Root + "\\");

        Assert.True(result.IsValid);
        Assert.Equal(_tree.Root, result.NormalizedPath);
        Assert.Null(result.Error);
    }

    [Theory]
    [InlineData(@"C:\")]
    [InlineData(@"D:\")]
    [InlineData(@"C:")]
    public void Validate_DriveRoot_IsRefused(string path)
    {
        var result = new RootValidator([]).Validate(path);

        Assert.False(result.IsValid);
    }

    [Fact]
    public void Validate_DriveRoot_ExplainsWhy()
    {
        var result = new RootValidator([]).Validate(@"D:\");

        Assert.Contains("root of a drive", result.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void Validate_ProtectedFolderOrInsideIt_IsRefused()
    {
        var protectedFolder = _tree.AddFolder("System");
        _tree.AddFolder(@"System\Inner");
        var validator = new RootValidator([protectedFolder]);

        Assert.False(validator.Validate(protectedFolder).IsValid);
        Assert.False(validator.Validate(_tree.PathOf(@"System\Inner")).IsValid);
        Assert.False(validator.Validate(protectedFolder.ToUpperInvariant() + "\\").IsValid);
    }

    [Fact]
    public void Validate_FolderBesideProtectedFolderWithSimilarName_IsAllowed()
    {
        var protectedFolder = _tree.AddFolder("Windows");
        var sibling = _tree.AddFolder("Windows Videos");

        Assert.True(new RootValidator([protectedFolder]).Validate(sibling).IsValid);
    }

    [Fact]
    public void Validate_DefaultProtectedFolders_RefusesWindowsAndProgramFiles()
    {
        var validator = new RootValidator();

        Assert.False(validator.Validate(Environment.GetFolderPath(Environment.SpecialFolder.Windows)).IsValid);
        Assert.False(validator.Validate(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles)).IsValid);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(@"relative\folder")]
    public void Validate_MissingOrRelativePath_IsRefused(string? path)
    {
        Assert.False(new RootValidator([]).Validate(path).IsValid);
    }

    [Fact]
    public void Validate_FolderThatDoesNotExist_IsRefused()
    {
        var result = new RootValidator([]).Validate(_tree.PathOf("missing"));

        Assert.False(result.IsValid);
        Assert.Contains("does not exist", result.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void Validate_FilePath_IsRefused()
    {
        var file = _tree.AddFile("movie.mkv");

        Assert.False(new RootValidator([]).Validate(file).IsValid);
    }

    [Fact]
    public void Validate_UnreadableFolder_IsRefused()
    {
        _tree.AddFolder("Locked");
        _tree.DenyListing("Locked");

        var result = new RootValidator([]).Validate(_tree.PathOf("Locked"));

        Assert.False(result.IsValid);
        Assert.Contains("can't be read", result.Error, StringComparison.Ordinal);
    }
}
