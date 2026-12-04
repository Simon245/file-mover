using FileMover.Core.Execution;
using FileMover.Core.Planning;
using FileMover.Core.Scanning;
using FileMover.Core.Subtitles;

namespace FileMover.Core.Tests.TestSupport;

/// <summary>Shortcuts for the scan → plan → move steps.</summary>
internal static class Workflow
{
    public static MovePlan Plan(
        TempTree tree,
        ClashRule rule = ClashRule.Rename,
        ScanOptions? options = null,
        Func<ScanResult, IEnumerable<SubtitleSelection>>? select = null)
    {
        var scan = FolderScanner.Scan(tree.Root, options ?? ScanOptions.Default);
        return MovePlanner.CreatePlan(scan, rule, select?.Invoke(scan));
    }

    public static RunResult Move(TempTree tree, ClashRule rule = ClashRule.Rename, TimeProvider? clock = null) =>
        MoveExecutor.Execute(Plan(tree, rule), tree.Storage(clock));
}
