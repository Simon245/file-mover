namespace FileMover.Core.Storage;

internal static class StorageFiles
{
    /// <summary>
    /// Creates a new file that doesn't exist yet: name.ext, then name_1.ext, name_2.ext…
    /// ('_' sorts after '.', so later files sort after earlier ones with the same stamp.)
    /// </summary>
    public static (string Path, FileStream Stream) CreateUnique(string folder, string baseName, string extension)
    {
        Directory.CreateDirectory(folder);
        for (var i = 0; ; i++)
        {
            var path = Path.Combine(folder, i == 0 ? baseName + extension : $"{baseName}_{i}{extension}");
            try
            {
                return (path, new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read));
            }
            catch (IOException) when (File.Exists(path))
            {
                // Taken; try the next number.
            }
        }
    }

    /// <summary>The files matching the pattern, newest (by name) first.</summary>
    public static IReadOnlyList<string> NewestFirst(string folder, string pattern) =>
        Directory.Exists(folder)
            ? Directory.GetFiles(folder, pattern)
                .OrderByDescending(f => Path.GetFileName(f), StringComparer.Ordinal)
                .ToList()
            : [];

    /// <summary>Deletes all but the newest <paramref name="keep"/> matching files. Only ever touches the app's own folders.</summary>
    public static void Prune(string folder, string pattern, int keep)
    {
        foreach (var old in NewestFirst(folder, pattern).Skip(keep))
        {
            try
            {
                File.Delete(old);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Try again next time.
            }
        }
    }
}
