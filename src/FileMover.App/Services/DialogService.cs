using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using FileMover.App.ViewModels;
using FileMover.App.Views;
using Microsoft.Win32;

namespace FileMover.App.Services;

/// <summary>Shows the real windows. Every dialog is owned by the main window so it stays on top of it.</summary>
public sealed class DialogService(Func<Window?> owner) : IDialogService
{
    public string? PickFolder(string? initialFolder)
    {
        var dialog = new OpenFolderDialog { Title = "Choose the folder to tidy up" };
        if (initialFolder is not null && Directory.Exists(initialFolder))
        {
            dialog.InitialDirectory = initialFolder;
        }

        return dialog.ShowDialog(owner()) == true ? dialog.FolderName : null;
    }

    public int? ShowMessage(MessageRequest request)
    {
        var window = new MessageWindow(request) { Owner = owner() };
        window.ShowDialog();
        return window.Choice;
    }

    public bool ChooseSubtitles(SubtitleChooserViewModel chooser) =>
        new SubtitleChooserWindow { DataContext = chooser, Owner = owner() }.ShowDialog() == true;

    public bool ConfirmCleanup(CleanupViewModel cleanup) =>
        new CleanupWindow { DataContext = cleanup, Owner = owner() }.ShowDialog() == true;

    public void ShowSummary(SummaryViewModel summary) =>
        new SummaryWindow(summary, OpenPath) { Owner = owner() }.ShowDialog();

    public void OpenPath(string path)
    {
        try
        {
            using var _ = Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Win32Exception ex)
        {
            ShowMessage(new MessageRequest("File Mover", $"'{path}' couldn't be opened. ({ex.Message})", MessageKind.Error, ["OK"]));
        }
    }
}
