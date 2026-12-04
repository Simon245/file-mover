using System.Diagnostics;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;

namespace FileMover.Core.Tests.TestSupport;

/// <summary>
/// A real folder tree in %TEMP% for one test (D5). Deleted on dispose.
/// Relative paths use backslashes, e.g. <c>"Movie\Subs\English.srt"</c>.
/// </summary>
internal sealed class TempTree : IDisposable
{
    private readonly List<string> _denied = [];
    private readonly List<string> _junctions = [];

    public TempTree()
    {
        Root = Path.Combine(Path.GetTempPath(), "FileMoverTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Root);
    }

    public string Root { get; }

    public string PathOf(string relativePath) => Path.Combine(Root, relativePath);

    /// <summary>Creates a file. Files with the same size and seed have identical content.</summary>
    public string AddFile(string relativePath, int size = 16, byte seed = 1)
    {
        var path = PathOf(relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var data = new byte[size];
        for (var i = 0; i < size; i++)
        {
            data[i] = unchecked((byte)(seed + (i * 7)));
        }

        File.WriteAllBytes(path, data);
        return path;
    }

    public string AddFolder(string relativePath) => Directory.CreateDirectory(PathOf(relativePath)).FullName;

    public void SetAttributes(string relativePath, FileAttributes attributes)
    {
        var path = PathOf(relativePath);
        File.SetAttributes(path, File.GetAttributes(path) | attributes);
    }

    /// <summary>Creates a directory junction (no admin rights needed).</summary>
    public void AddJunction(string linkRelativePath, string targetPath)
    {
        var link = PathOf(linkRelativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(link)!);
        using var process = Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{targetPath}\"")
        {
            CreateNoWindow = true,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        })!;
        process.WaitForExit();
        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException("mklink failed: " + process.StandardError.ReadToEnd());
        }

        _junctions.Add(link);
    }

    /// <summary>Stops the current user listing a folder's contents. Undone on dispose.</summary>
    public void DenyListing(string relativePath)
    {
        var info = new DirectoryInfo(PathOf(relativePath));
        var security = info.GetAccessControl();
        security.AddAccessRule(DenyRule());
        info.SetAccessControl(security);
        _denied.Add(info.FullName);
    }

    /// <summary>Every file and folder with size and content hash, to prove nothing changed.</summary>
    public IReadOnlyDictionary<string, string> Snapshot()
    {
        var options = new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = 0 };
        var result = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var entry in new DirectoryInfo(Root).EnumerateFileSystemInfos("*", options))
        {
            var relative = Path.GetRelativePath(Root, entry.FullName);
            result[relative] = entry is FileInfo file
                ? $"{file.Length}:{Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file.FullName)))}"
                : "<dir>";
        }

        return result;
    }

    public void Dispose()
    {
        foreach (var path in _denied)
        {
            try
            {
                var info = new DirectoryInfo(path);
                var security = info.GetAccessControl();
                security.RemoveAccessRule(DenyRule());
                info.SetAccessControl(security);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Best effort; deletion below may then fail and leave the folder in %TEMP%.
            }
        }

        try
        {
            // Remove junctions first (non-recursive delete removes only the link) so nothing is followed.
            foreach (var link in _junctions)
            {
                Directory.Delete(link);
            }

            Directory.Delete(Root, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Leave it for the OS temp cleanup rather than failing the test.
        }
    }

    private static FileSystemAccessRule DenyRule() =>
        new(WindowsIdentity.GetCurrent().User!, FileSystemRights.ListDirectory, AccessControlType.Deny);
}
