using FileMover.Core;

namespace FileMover.Core.Tests;

// Placeholder test proving the test project is wired up (roadmap M0).
// Real tests arrive with M1.
public class AppInfoTests
{
    [Fact]
    public void Name_IsFileMover()
    {
        Assert.Equal("File Mover", AppInfo.Name);
    }
}
