using FileMover.Core.Cleanup;

namespace FileMover.Core.Tests.TestSupport;

/// <summary>Moves "recycled" folders into a test folder instead of the real Recycle Bin (D7).</summary>
internal sealed class FakeRecycleBin(string binFolder) : IRecycleBin
{
    public bool Available { get; set; } = true;

    public List<string> Recycled { get; } = [];

    public bool IsAvailableFor(string folderPath) => Available;

    public void RecycleFolder(string folderPath)
    {
        Directory.CreateDirectory(binFolder);
        Directory.Move(folderPath, Path.Combine(binFolder, Guid.NewGuid().ToString("N")));
        Recycled.Add(folderPath);
    }
}
