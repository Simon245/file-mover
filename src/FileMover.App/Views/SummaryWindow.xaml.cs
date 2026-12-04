using System.Windows;
using FileMover.App.ViewModels;

namespace FileMover.App.Views;

/// <summary>The end-of-run summary (FR-MOVE-6), also used after undo and cleanup.</summary>
public partial class SummaryWindow : Window
{
    private readonly SummaryViewModel _summary;
    private readonly Action<string> _openPath;

    public SummaryWindow(SummaryViewModel summary, Action<string> openPath)
    {
        _summary = summary;
        _openPath = openPath;
        DataContext = summary;
        InitializeComponent();
    }

    private void OnOpenLog(object sender, RoutedEventArgs e)
    {
        if (_summary.LogPath is { } path)
        {
            _openPath(path);
        }
    }
}
