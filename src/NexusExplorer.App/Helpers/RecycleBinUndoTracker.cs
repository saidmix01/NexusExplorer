using NexusExplorer.Core.Abstractions;

namespace NexusExplorer.App.Helpers;

/// <summary>
/// Tracks Recycle Bin entries before and after a delete-to-bin operation so each deleted item
/// is identified by its unique <see cref="RecycleBinEntry.BinPath"/> rather than its original path alone.
/// </summary>
public static class RecycleBinUndoTracker
{
    public static async Task<IReadOnlySet<string>> CapturePreDeleteBinPathsAsync(
        IRecycleBinQueryService? recycleBinQuery,
        IReadOnlyList<string> paths,
        CancellationToken ct = default)
    {
        if (recycleBinQuery is null || !recycleBinQuery.IsSupported || paths.Count == 0)
            return new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var targetPaths = new HashSet<string>(paths, StringComparer.OrdinalIgnoreCase);
        var entries = await recycleBinQuery.EnumerateAsync(ct);

        return entries
            .Where(e => !string.IsNullOrWhiteSpace(e.BinPath) && targetPaths.Contains(e.OriginalPath))
            .Select(e => e.BinPath!)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    public static UndoableOperation? BuildDeleteUndoOperation(
        IReadOnlyList<string> deletedPaths,
        IReadOnlySet<string> preExistingBinPaths,
        IReadOnlyList<RecycleBinEntry> postDeleteEntries)
    {
        if (deletedPaths.Count == 0 || postDeleteEntries.Count == 0)
            return null;

        var consumedBinPaths = new HashSet<string>(preExistingBinPaths, StringComparer.OrdinalIgnoreCase);
        var undoEntries = new List<UndoEntry>();

        foreach (var path in deletedPaths)
        {
            var match = postDeleteEntries.FirstOrDefault(e =>
                !string.IsNullOrWhiteSpace(e.BinPath) &&
                string.Equals(e.OriginalPath, path, StringComparison.OrdinalIgnoreCase) &&
                !consumedBinPaths.Contains(e.BinPath!));

            if (match is null)
                continue;

            consumedBinPaths.Add(match.BinPath!);
            undoEntries.Add(new UndoEntry
            {
                SourcePath = path,
                DestinationPath = match.BinPath!,
                IsDirectory = match.IsDirectory,
                CreatedNew = false
            });
        }

        if (undoEntries.Count == 0)
            return null;

        return new UndoableOperation
        {
            Type = UndoOperationType.Delete,
            Description = undoEntries.Count == 1
                ? $"Delete '{Path.GetFileName(undoEntries[0].SourcePath)}'"
                : $"Delete {undoEntries.Count} items",
            Entries = undoEntries,
            IsReversible = true
        };
    }

    public static async Task<UndoableOperation?> TrackAndRegisterAsync(
        IRecycleBinQueryService? recycleBinQuery,
        IOperationHistoryService historyService,
        IReadOnlyList<string> deletedPaths,
        IReadOnlySet<string> preExistingBinPaths,
        CancellationToken ct = default)
    {
        if (recycleBinQuery is null || !recycleBinQuery.IsSupported || deletedPaths.Count == 0)
            return null;

        var postEntries = await recycleBinQuery.EnumerateAsync(ct);
        var op = BuildDeleteUndoOperation(deletedPaths, preExistingBinPaths, postEntries);
        if (op is not null)
            historyService.AddOperation(op);

        return op;
    }
}
