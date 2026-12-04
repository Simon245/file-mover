using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using FileMover.App.Services;

namespace FileMover.App.Views;

/// <summary>A message with custom button labels. The first button is the default; Esc or closing gives no choice.</summary>
public partial class MessageWindow : Window
{
    public MessageWindow(MessageRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        InitializeComponent();
        Title = request.Title;
        MessageText.Text = request.Message;
        IconGlyph.Text = request.Kind switch
        {
            MessageKind.Warning => "⚠",
            MessageKind.Error => "⛔",
            _ => "ℹ",
        };
        IconGlyph.Foreground = request.Kind switch
        {
            MessageKind.Warning => System.Windows.Media.Brushes.DarkOrange,
            MessageKind.Error => System.Windows.Media.Brushes.Firebrick,
            _ => System.Windows.Media.Brushes.SteelBlue,
        };

        if (request.Details is { Count: > 0 } details)
        {
            DetailsList.ItemsSource = details;
            DetailsList.Visibility = Visibility.Visible;
        }

        for (var i = 0; i < request.Buttons.Count; i++)
        {
            var index = i;
            var button = new Button { Content = request.Buttons[i], IsDefault = i == 0 };
            button.Click += (_, _) =>
            {
                Choice = index;
                Close();
            };
            ButtonPanel.Items.Add(button);
        }

        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                Close();
            }
        };
        Loaded += (_, _) => (ButtonPanel.Items[0] as Button)?.Focus();
    }

    /// <summary>The index of the button clicked, or null if the window was closed.</summary>
    public int? Choice { get; private set; }
}
