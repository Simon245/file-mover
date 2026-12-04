using System.Windows;
using FileMover.App.Services;
using FileMover.App.ViewModels;
using FileMover.App.Views;
using FileMover.Core.Cleanup;
using FileMover.Core.Scanning;
using FileMover.Core.Subtitles;

namespace FileMover.App.Tests;

/// <summary>
/// Creates every window with the app's resources loaded, as the running app does, to catch XAML errors
/// (missing resources, bad bindings in markup) that only show up when a window is opened. Windows are never shown.
/// </summary>
public sealed class WindowLoadTests
{
    private static readonly MediaFile Video = new(@"C:\Videos\A\A.mkv", @"A\A.mkv", 10);

    /// <summary>WPF needs an STA thread, and the App's resources, which are created once per test process.</summary>
    private static void OnUiThread(Action action)
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                if (Application.Current is null)
                {
                    var app = new App();
                    app.InitializeComponent();
                }

                action();
            }
            catch (Exception ex)
            {
                error = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (error is not null)
        {
            throw new InvalidOperationException(Describe(error), error);
        }
    }

    private static string Describe(Exception ex) =>
        ex.InnerException is null ? ex.Message : ex.Message + " -> " + Describe(ex.InnerException);

    [Fact]
    public void AllWindows_CanBeCreated() => OnUiThread(() =>
    {
        var chooser = new SubtitleChooserViewModel(
            [new SubtitleChoice(Video, [new SubtitleCandidate([new MediaFile(@"C:\Videos\A\en.srt", @"A\en.srt", 1)])])],
            @"C:\Videos",
            new Dictionary<string, HashSet<string>>());
        var cleanup = new CleanupViewModel(new CleanupPlan
        {
            RootPath = @"C:\Videos",
            Options = ScanOptions.Default,
            Folders = [new CleanupFolder(@"C:\Videos\A", "A", 1, 10)],
            Warnings = [],
        });

        var windows = new Window[]
        {
            new MainWindow(),
            new SubtitleChooserWindow { DataContext = chooser },
            new CleanupWindow { DataContext = cleanup },
            new SummaryWindow(new SummaryViewModel("t", "h", [], null), _ => { }),
            new MessageWindow(new MessageRequest("t", "m", MessageKind.Warning, ["OK", "Cancel"], ["detail"])),
        };

        foreach (var window in windows)
        {
            window.Close();
        }
    });
}
