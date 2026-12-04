using FileMover.App.Services;
using FileMover.App.ViewModels;

namespace FileMover.App.Tests.TestSupport;

/// <summary>Scripted answers for the dialogs, and a record of what was shown.</summary>
internal sealed class FakeDialogs : IDialogService
{
    private readonly Queue<int?> _answers = new();

    public string? FolderToPick { get; set; }

    public List<MessageRequest> Messages { get; } = [];

    public List<SummaryViewModel> Summaries { get; } = [];

    public List<string> OpenedPaths { get; } = [];

    /// <summary>What the subtitle chooser does. Default: closes without choosing.</summary>
    public Func<SubtitleChooserViewModel, bool> OnChooseSubtitles { get; set; } = _ => false;

    /// <summary>What the cleanup confirmation does. Default: confirms with the folders as offered.</summary>
    public Func<CleanupViewModel, bool> OnConfirmCleanup { get; set; } = _ => true;

    public CleanupViewModel? LastCleanup { get; private set; }

    /// <summary>Queues the button index for the next message (null = closed). Unscripted messages get 0.</summary>
    public FakeDialogs Answer(int? button)
    {
        _answers.Enqueue(button);
        return this;
    }

    public string? PickFolder(string? initialFolder) => FolderToPick;

    public int? ShowMessage(MessageRequest request)
    {
        Messages.Add(request);
        return _answers.Count > 0 ? _answers.Dequeue() : 0;
    }

    public bool ChooseSubtitles(SubtitleChooserViewModel chooser) => OnChooseSubtitles(chooser);

    public bool ConfirmCleanup(CleanupViewModel cleanup)
    {
        LastCleanup = cleanup;
        return OnConfirmCleanup(cleanup);
    }

    public void ShowSummary(SummaryViewModel summary) => Summaries.Add(summary);

    public void OpenPath(string path) => OpenedPaths.Add(path);
}
