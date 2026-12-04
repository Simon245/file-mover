using CommunityToolkit.Mvvm.ComponentModel;
using FileMover.Core;
using FileMover.Core.Cleanup;

namespace FileMover.App.ViewModels;

/// <summary>A folder in the cleanup confirmation.</summary>
public sealed partial class CleanupFolderViewModel : ObservableObject
{
    private readonly Action _changed;

    /// <param name="folder">The folder.</param>
    /// <param name="changed">Called when the tick changes.</param>
    /// <param name="ticked">
    /// Whether it starts ticked. Large folders start unticked where there's a Recycle Bin (D19).
    /// </param>
    public CleanupFolderViewModel(CleanupFolder folder, Action changed, bool ticked)
    {
        ArgumentNullException.ThrowIfNull(folder);
        Folder = folder;
        IsChecked = ticked;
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
    /// <param name="plan">The cleanup preview.</param>
    /// <param name="deletesPermanently">
    /// True where there's no Recycle Bin (D22): every folder is listed together and ticked, since all are deleted
    /// permanently anyway, so the separate large-folder list (D19) doesn't apply.
    /// </param>
    public CleanupViewModel(CleanupPlan plan, bool deletesPermanently = false)
    {
        ArgumentNullException.ThrowIfNull(plan);
        Plan = plan;
        DeletesPermanently = deletesPermanently;
        var rows = plan.Folders
            .Select(f => new CleanupFolderViewModel(f, Update, ticked: deletesPermanently || !f.IsLarge))
            .ToList();
        Folders = rows.Where(r => deletesPermanently || !r.Folder.IsLarge).ToList();
        LargeFolders = rows.Where(r => !deletesPermanently && r.Folder.IsLarge).ToList();
        NotOffered = plan.Warnings
            .Select(w => $"{Relative(plan.RootPath, w.Path)}: {w.Message.Replace("Not offered for cleanup: ", string.Empty, StringComparison.Ordinal)}")
            .Distinct()
            .ToList();
        Update();
    }

    public CleanupPlan Plan { get; }

    /// <summary>There's no Recycle Bin here, so folders are deleted permanently (D22).</summary>
    public bool DeletesPermanently { get; }

    public string Intro => DeletesPermanently
        ? "These leftover folders have no videos left in them. There's no Recycle Bin on this drive, so ticked folders will be deleted permanently:"
        : "These leftover folders have no videos left in them. Ticked folders will go to the Recycle Bin:";

    public string Footnote => DeletesPermanently
        ? "Deleted folders can't be restored, and Undo last run can't bring them back."
        : "Recycled folders can be restored from the Recycle Bin. Undo last run doesn't restore them.";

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
        var folders = count == 1 ? "1 folder" : $"{count} folders";
        ConfirmText = DeletesPermanently ? $"Delete {folders} permanently" : $"Recycle {folders}";
        CanConfirm = count > 0;
    }

    private static string Relative(string root, string path)
    {
        var relative = Path.GetRelativePath(root, path);
        return relative == "." ? path : relative;
    }
}
