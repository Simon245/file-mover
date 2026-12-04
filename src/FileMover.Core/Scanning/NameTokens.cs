namespace FileMover.Core.Scanning;

/// <summary>
/// Splits file names into words. Separators: space . _ - ( ) [ ] (FR-FILT-2).
/// </summary>
internal static class NameTokens
{
    private static readonly char[] Separators = [' ', '.', '_', '-', '(', ')', '[', ']'];

    public static bool IsSeparator(char c) => Array.IndexOf(Separators, c) >= 0;

    public static string[] Split(string text) =>
        text.Split(Separators, StringSplitOptions.RemoveEmptyEntries);

    /// <summary>
    /// True if <paramref name="phrase"/> appears in <paramref name="name"/> as whole words,
    /// e.g. "sample" is in "movie-sample" but not in "Samples of Life". Ignores case.
    /// </summary>
    public static bool ContainsPhrase(string name, string phrase)
    {
        var words = Split(name);
        var target = Split(phrase);
        if (target.Length == 0)
        {
            return false;
        }

        for (var start = 0; start + target.Length <= words.Length; start++)
        {
            var match = true;
            for (var i = 0; i < target.Length && match; i++)
            {
                match = words[start + i].Equals(target[i], StringComparison.OrdinalIgnoreCase);
            }

            if (match)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// True if <paramref name="text"/> equals <paramref name="name"/>, or starts with it followed by a separator.
    /// "Episode 01.en" starts with "Episode 01"; "Episode 10" does not start with "Episode 1". Ignores case.
    /// </summary>
    public static bool StartsWithName(string text, string name) =>
        text.Equals(name, StringComparison.OrdinalIgnoreCase)
        || (text.Length > name.Length
            && name.Length > 0
            && text.StartsWith(name, StringComparison.OrdinalIgnoreCase)
            && IsSeparator(text[name.Length]));
}
