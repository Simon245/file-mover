using System.Windows;

namespace FileMover.App.Views;

/// <summary>The subtitle prompt (FR-SUB-5). Logic is in <see cref="ViewModels.SubtitleChooserViewModel"/>.</summary>
public partial class SubtitleChooserWindow : Window
{
    public SubtitleChooserWindow()
    {
        InitializeComponent();
    }

    private void OnDone(object sender, RoutedEventArgs e) => DialogResult = true;
}
