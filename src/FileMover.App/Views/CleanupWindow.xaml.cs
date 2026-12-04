using System.Windows;

namespace FileMover.App.Views;

/// <summary>The cleanup confirmation (FR-CLEAN-3). Logic is in <see cref="ViewModels.CleanupViewModel"/>.</summary>
public partial class CleanupWindow : Window
{
    public CleanupWindow()
    {
        InitializeComponent();
    }

    private void OnConfirm(object sender, RoutedEventArgs e) => DialogResult = true;
}
