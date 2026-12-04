using Microsoft.VisualBasic.FileIO;

namespace FileMover.Core.Cleanup;

/// <summary>Sends folders to the Recycle Bin (D7). Tests use a fake so the real bin is never touched.</summary>
public interface IRecycleBin
{
    /// <summary>
    /// True only if a folder here would really go to the Recycle Bin.
    /// Where there's no Recycle Bin, Windows deletes permanently, which File Mover must never do (NFR-1).
    /// </summary>
    bool IsAvailableFor(string folderPath);

    void RecycleFolder(string folderPath);
}

/// <summary>The real Windows Recycle Bin.</summary>
public sealed class WindowsRecycleBin : IRecycleBin
{
    /// <summary>
    /// Only local fixed drives are trusted. Network shares never have a Recycle Bin,
    /// and removable drives (USB sticks, SD cards) usually don't.
    /// </summary>
    public bool IsAvailableFor(string folderPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folderPath);
        var full = Path.GetFullPath(folderPath);
        if (full.StartsWith(@"\\", StringComparison.Ordinal))
        {
            return false;
        }

        var root = Path.GetPathRoot(full);
        if (string.IsNullOrEmpty(root))
        {
            return false;
        }

        try
        {
            return new DriveInfo(root).DriveType == DriveType.Fixed;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    /// <exception cref="IOException">The folder couldn't be recycled.</exception>
    public void RecycleFolder(string folderPath) =>
        FileSystem.DeleteDirectory(
            folderPath,
            UIOption.OnlyErrorDialogs,
            RecycleOption.SendToRecycleBin,
            UICancelOption.ThrowException);
}
