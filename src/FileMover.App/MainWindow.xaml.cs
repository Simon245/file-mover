using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using FileMover.App.ViewModels;

namespace FileMover.App;

/// <summary>
/// The main application window. Logic lives in <see cref="MainViewModel"/> (D3), not here.
/// </summary>
public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
    }

    /// <summary>Enter in the folder box scans straight away instead of waiting for focus to leave.</summary>
    private void OnFolderBoxKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && sender is TextBox box)
        {
            box.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
        }
    }

    /// <summary>Don't close in the middle of a move, cleanup or undo.</summary>
    private void OnClosing(object? sender, CancelEventArgs e)
    {
        if (DataContext is MainViewModel viewModel && !viewModel.CanClose())
        {
            e.Cancel = true;
        }
    }
}
