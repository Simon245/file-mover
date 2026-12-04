using System.Windows;
using System.Windows.Threading;
using FileMover.App.Services;
using FileMover.App.ViewModels;
using FileMover.Core.Cleanup;
using FileMover.Core.Storage;

namespace FileMover.App;

/// <summary>Builds the main window and its ViewModel.</summary>
public partial class App : Application
{
    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += OnUnhandledException;

        var window = new MainWindow();
        var dialogs = new DialogService(() => window.IsLoaded ? window : null);
        var viewModel = new MainViewModel(AppStorage.ForCurrentUser(), dialogs, new WindowsRecycleBin());
        window.DataContext = viewModel;
        window.Closed += (_, _) => viewModel.Dispose();
        MainWindow = window;
        window.Show();

        await viewModel.InitializeAsync();
    }

    /// <summary>Last resort: report the error instead of vanishing. Core code reports expected problems itself.</summary>
    private void OnUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        MessageBox.Show(
            MainWindow,
            $"Something went wrong:\n\n{e.Exception.Message}\n\nNo files were overwritten. If any were moved, they're recorded and Undo last run can put them back.",
            "File Mover",
            MessageBoxButton.OK,
            MessageBoxImage.Error);
        e.Handled = true;
    }
}
