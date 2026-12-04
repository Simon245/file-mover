using FileMover.App.ViewModels;

namespace FileMover.App.Services;

public enum MessageKind
{
    Information,
    Warning,
    Error,
}

/// <summary>A message box with custom button labels.</summary>
/// <param name="Title">Window title.</param>
/// <param name="Message">The main text.</param>
/// <param name="Kind">Sets the icon.</param>
/// <param name="Buttons">Button labels, left to right. The first is the default (Enter).</param>
/// <param name="Details">Optional list shown under the message, e.g. folder names.</param>
public sealed record MessageRequest(
    string Title,
    string Message,
    MessageKind Kind,
    IReadOnlyList<string> Buttons,
    IReadOnlyList<string>? Details = null);

/// <summary>
/// Everything the ViewModels need from the screen (D3). The window implementation is
/// <see cref="DialogService"/>; tests use a scripted fake.
/// </summary>
public interface IDialogService
{
    /// <summary>Returns the chosen folder, or null if cancelled.</summary>
    string? PickFolder(string? initialFolder);

    /// <summary>Returns the index of the button clicked, or null if the window was closed.</summary>
    int? ShowMessage(MessageRequest request);

    /// <summary>Returns true if the user clicked Done.</summary>
    bool ChooseSubtitles(SubtitleChooserViewModel chooser);

    /// <summary>Returns true if the user confirmed the cleanup.</summary>
    bool ConfirmCleanup(CleanupViewModel cleanup);

    void ShowSummary(SummaryViewModel summary);

    /// <summary>Opens a file or folder in its usual program.</summary>
    void OpenPath(string path);
}
