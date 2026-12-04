namespace FileMover.Core.Planning;

/// <summary>Builds clash-free names (FR-PLAN-3).</summary>
internal static class NameResolver
{
    /// <summary>"Movie.mkv", 2 → "Movie (2).mkv".</summary>
    public static string Numbered(string fileName, int n) =>
        $"{Path.GetFileNameWithoutExtension(fileName)} ({n}){Path.GetExtension(fileName)}";
}
