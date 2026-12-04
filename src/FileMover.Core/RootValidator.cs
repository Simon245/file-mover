namespace FileMover.Core;

/// <summary>Result of checking a folder the user picked as the root.</summary>
/// <param name="IsValid">True if the folder can be scanned.</param>
/// <param name="NormalizedPath">The full, normalised path when valid.</param>
/// <param name="Error">Why the folder can't be used, when not valid.</param>
public sealed record RootValidationResult(bool IsValid, string? NormalizedPath, string? Error)
{
    internal static RootValidationResult Valid(string path) => new(true, path, null);

    internal static RootValidationResult Invalid(string error) => new(false, null, error);
}

/// <summary>
/// Refuses unsafe or unusable root folders (FR-ROOT-2, FR-ROOT-3).
/// </summary>
public sealed class RootValidator
{
    private readonly IReadOnlyList<string> _protectedFolders;

    /// <summary>Uses the real Windows protected folders.</summary>
    public RootValidator()
        : this(DefaultProtectedFolders())
    {
    }

    /// <summary>Uses the given protected folders (for tests).</summary>
    public RootValidator(IEnumerable<string> protectedFolders)
    {
        ArgumentNullException.ThrowIfNull(protectedFolders);
        _protectedFolders = protectedFolders
            .Where(p => !string.IsNullOrWhiteSpace(p))
            .Select(PathUtil.Normalize)
            .ToList();
    }

    /// <summary>The Windows, Program Files and ProgramData folders.</summary>
    public static IReadOnlyList<string> DefaultProtectedFolders() =>
        new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.Windows),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
        }
        .Where(p => !string.IsNullOrEmpty(p))
        .Distinct(PathUtil.Comparer)
        .ToList();

    public RootValidationResult Validate(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return RootValidationResult.Invalid("No folder has been selected.");
        }

        string full;
        try
        {
            if (!Path.IsPathFullyQualified(path))
            {
                return RootValidationResult.Invalid($"'{path}' is not a full folder path.");
            }

            full = PathUtil.Normalize(path);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return RootValidationResult.Invalid($"'{path}' is not a valid folder path.");
        }

        if (PathUtil.PathEquals(full, Path.GetPathRoot(full) ?? full))
        {
            return RootValidationResult.Invalid(
                $"'{full}' is the root of a drive. Choose a folder on the drive instead.");
        }

        var protectedFolder = _protectedFolders.FirstOrDefault(p => PathUtil.IsSameOrInside(full, p));
        if (protectedFolder is not null)
        {
            return RootValidationResult.Invalid(
                $"'{full}' is inside the protected system folder '{protectedFolder}'.");
        }

        if (!Directory.Exists(full))
        {
            return RootValidationResult.Invalid($"The folder '{full}' does not exist.");
        }

        try
        {
            using var entries = Directory.EnumerateFileSystemEntries(full).GetEnumerator();
            _ = entries.MoveNext();
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or System.Security.SecurityException)
        {
            return RootValidationResult.Invalid($"The folder '{full}' can't be read: {ex.Message}");
        }

        return RootValidationResult.Valid(full);
    }
}
