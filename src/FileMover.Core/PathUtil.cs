namespace FileMover.Core;

/// <summary>
/// Path helpers. Windows paths are compared case-insensitively and without trailing separators (FR-SCAN-2).
/// </summary>
internal static class PathUtil
{
    public static StringComparer Comparer => StringComparer.OrdinalIgnoreCase;

    /// <summary>Full path with any trailing separator removed (drive roots such as <c>C:\</c> keep theirs).</summary>
    public static string Normalize(string path) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));

    public static bool PathEquals(string a, string b) =>
        string.Equals(Normalize(a), Normalize(b), StringComparison.OrdinalIgnoreCase);

    /// <summary>True if <paramref name="path"/> is <paramref name="folder"/> or somewhere below it.</summary>
    public static bool IsSameOrInside(string path, string folder)
    {
        var p = Normalize(path);
        var f = Normalize(folder);
        if (p.Equals(f, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        var prefix = Path.EndsInDirectorySeparator(f) ? f : f + Path.DirectorySeparatorChar;
        return p.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
    }
}
