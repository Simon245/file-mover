using CommunityToolkit.Mvvm.ComponentModel;
using FileMover.Core;
using FileMover.Core.Cleanup;

namespace FileMover.App.ViewModels;

/// <summary>A folder in the cleanup confirmation.</summary>
public sealed partial class CleanupFolderViewModel : ObservableObject
{
    private readonly Action _changed;

    public CleanupFolderViewModel(CleanupFolder folder, Action changed)
    {
        ArgumentNullException.ThrowIfNull(folder);
        Folder = folder;
        IsChecked = !folder.IsLarge; // Large folders are never ticked to start with (D19).
        _changed = changed;
    }

    public CleanupFolder Folder { get; }

    public string Name => Folder.RelativePath;

    public string Files => Folder.FileCount == 1 ? "1 file" : $"{Folder.FileCount} files";

    public string Size => SizeFormat.Format(Folder.SizeBytes);

    [ObservableProperty]
    public partial bool IsChecked { get; set; }

    partial void OnIsCheckedChanged(bool value) => _changed?.Invoke();
}

/// <summary>The cleanup confirmation (FR-CLEAN-3): tickable folders, large folders separately, and what can't be cleaned.</summary>
public sealed partial class CleanupViewModel : ObservableObject
{
    public CleanupViewModel(CleanupPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        Plan = plan;
        var rows = plan.Folders.Select(f => new CleanupFolderViewModel(f, Update)).ToList();
        Folders = rows.Where(r => !r.Folder.IsLarge).ToList();
        LargeFolders = rows.Where(r => r.Folder.IsLarge).ToList();
        NotOffered = plan.Warnings
            .Select(w => $"{Relative(plan.RootPath, w.Path)}: {w.Message.Replace("Not offered for cleanup: ", string.Empty, StringComparison.Ordinal)}")
            .Distinct()
            .ToList();
        Update();
    }

    public CleanupPlan Plan { get; }

    public IReadOnlyList<CleanupFolderViewModel> Folders { get; }

    /// <summary>Over 1 GB: may be deleted permanently by Windows, so confirmed separately (D19).</summary>
    public IReadOnlyList<CleanupFolderViewModel> LargeFolders { get; }

    public bool HasLargeFolders => LargeFolders.Count > 0;

    /// <summary>Folders held back, with the reason.</summary>
    public IReadOnlyList<string> NotOffered { get; }

    public bool HasNotOffered => NotOffered.Count > 0;

    public IReadOnlyList<CleanupFolder> SelectedFolders =>
        Folders.Concat(LargeFolders).Where(f => f.IsChecked).Select(f => f.Folder).ToList();

    [ObservableProperty]
    public partial string ConfirmText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool CanConfirm { get; set; }

    private void Update()
    {
        var count = Folders.Concat(LargeFolders).Count(f => f.IsChecked);
        ConfirmText = count == 1 ? "Recycle 1 folder" : $"Recycle {count} folders";
        CanConfirm = count > 0;
    }

    private static string Relative(string root, string path)
    {
        var relative = Path.GetRelativePath(root, path);
        return relative == "." ? path : relative;
    }
}
