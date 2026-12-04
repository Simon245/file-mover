using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using FileMover.Core.Planning;
using FileMover.Core.Settings;

namespace FileMover.App.ViewModels;

/// <summary>
/// The Options panel (FR-FILT, FR-SUB-1, FR-PLAN-3). Raises <see cref="Changed"/> when a valid change is made;
/// invalid text shows <see cref="Error"/> and the last valid settings stay in use.
/// </summary>
public sealed partial class OptionsViewModel : ObservableObject
{
    private const int MaxMinimumSizeMegabytes = 1_000_000;

    private static readonly char[] ListSeparators = [',', ';'];
    private static readonly char[] TypeSeparators = [',', ';', ' ', '\t'];

    private bool _loading;

    public OptionsViewModel() => Load(AppSettings.Default);

    /// <summary>A valid change was made. Read the result with <see cref="ApplyTo"/>.</summary>
    public event EventHandler? Changed;

    [ObservableProperty]
    public partial string VideoTypesText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string ExclusionWordsText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string MinimumSizeText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IncludeSubtitles { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SkipOnClash))]
    public partial bool RenameOnClash { get; set; }

    /// <summary>Clean up permanently, without asking, where there's no Recycle Bin (D22).</summary>
    [ObservableProperty]
    public partial bool DeleteWhereNoRecycleBin { get; set; }

    /// <summary>The other radio button; always the opposite of <see cref="RenameOnClash"/>.</summary>
    public bool SkipOnClash
    {
        get => !RenameOnClash;
        set => RenameOnClash = !value;
    }

    /// <summary>Why the current text can't be used, or null.</summary>
    [ObservableProperty]
    public partial string? Error { get; set; }

    /// <summary>One line shown when the panel is collapsed.</summary>
    [ObservableProperty]
    public partial string Summary { get; set; } = string.Empty;

    /// <summary>Shows the settings without raising <see cref="Changed"/>.</summary>
    public void Load(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        _loading = true;
        try
        {
            VideoTypesText = string.Join(", ", settings.VideoExtensions);
            ExclusionWordsText = string.Join(", ", settings.ExclusionWords);
            MinimumSizeText = settings.MinimumSizeMegabytes?.ToString(CultureInfo.CurrentCulture) ?? string.Empty;
            IncludeSubtitles = settings.IncludeSubtitles;
            RenameOnClash = settings.ClashRule == ClashRule.Rename;
            DeleteWhereNoRecycleBin = settings.DeleteWhereNoRecycleBin;
            Error = null;
            Summary = Summarize(settings);
        }
        finally
        {
            _loading = false;
        }
    }

    /// <summary>Returns <paramref name="settings"/> with these options, or unchanged if the text is invalid.</summary>
    public AppSettings ApplyTo(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return Validate() is { } valid
            ? settings with
            {
                VideoExtensions = valid.Types,
                ExclusionWords = valid.Words,
                MinimumSizeMegabytes = valid.MinimumMegabytes,
                IncludeSubtitles = IncludeSubtitles,
                ClashRule = RenameOnClash ? ClashRule.Rename : ClashRule.Skip,
                DeleteWhereNoRecycleBin = DeleteWhereNoRecycleBin,
            }
            : settings;
    }

    internal static string Summarize(AppSettings s)
    {
        var parts = new List<string>
        {
            s.VideoExtensions.Count > 3
                ? $"{string.Join(", ", s.VideoExtensions.Take(3))} +{s.VideoExtensions.Count - 3}"
                : string.Join(", ", s.VideoExtensions),
            s.ExclusionWords.Count == 0 ? "no exclusions" : $"exclude {string.Join(", ", s.ExclusionWords.Select(w => $"\"{w}\""))}",
        };
        if (s.MinimumSizeMegabytes is > 0)
        {
            parts.Add($"min {s.MinimumSizeMegabytes} MB");
        }

        parts.Add(s.IncludeSubtitles ? "subtitles on" : "subtitles off");
        parts.Add(s.ClashRule == ClashRule.Rename ? "clashes: rename" : "clashes: skip");
        if (s.DeleteWhereNoRecycleBin)
        {
            parts.Add("no Recycle Bin: delete");
        }
        return string.Join(" · ", parts);
    }

    partial void OnVideoTypesTextChanged(string value) => OnEdited();

    partial void OnExclusionWordsTextChanged(string value) => OnEdited();

    partial void OnMinimumSizeTextChanged(string value) => OnEdited();

    partial void OnIncludeSubtitlesChanged(bool value) => OnEdited();

    partial void OnRenameOnClashChanged(bool value) => OnEdited();

    partial void OnDeleteWhereNoRecycleBinChanged(bool value) => OnEdited();

    private void OnEdited()
    {
        if (_loading)
        {
            return;
        }

        if (Validate() is null)
        {
            return;
        }

        Summary = Summarize(ApplyTo(AppSettings.Default));
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Parses the text boxes, setting <see cref="Error"/>. Returns null if invalid.</summary>
    private (List<string> Types, List<string> Words, int? MinimumMegabytes)? Validate()
    {
        var types = VideoTypesText
            .Split(TypeSeparators, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(t => t.TrimStart('*', '.').ToLowerInvariant())
            .Where(t => t.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (types.Count == 0)
        {
            Error = "Enter at least one video type, e.g. mkv, mp4.";
            return null;
        }

        if (types.FirstOrDefault(t => !t.All(char.IsLetterOrDigit)) is { } bad)
        {
            Error = $"'{bad}' isn't a valid file type. Use letters and numbers only, e.g. mkv.";
            return null;
        }

        var words = ExclusionWordsText
            .Split(ListSeparators, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        int? minimum = null;
        if (!string.IsNullOrWhiteSpace(MinimumSizeText))
        {
            if (!int.TryParse(MinimumSizeText.Trim(), NumberStyles.Integer, CultureInfo.CurrentCulture, out var mb)
                || mb < 0 || mb > MaxMinimumSizeMegabytes)
            {
                Error = "The minimum size must be a whole number of MB, or empty for no minimum.";
                return null;
            }

            minimum = mb == 0 ? null : mb;
        }

        Error = null;
        return (types, words, minimum);
    }
}
