namespace NexusExplorer.Core.Models;

public sealed record CompletedItem(
    string Source, string Destination, bool IsDirectory, bool CreatedNew);

/// <summary>
/// The result of a file operation.
/// </summary>
public sealed class FileOperationResult
{
    public bool Success { get; init; }
    public bool Cancelled { get; init; }
    public string? Error { get; init; }
    public FileConflict? Conflict { get; init; }
    public int ItemsProcessed { get; init; }
    public IReadOnlyList<CompletedItem> Completed { get; init; } = [];
    public IReadOnlyList<string> Errors { get; init; } = [];
    public int Skipped { get; init; }

    public static FileOperationResult Ok(
        int items = 1,
        IReadOnlyList<CompletedItem>? completed = null,
        IReadOnlyList<string>? errors = null,
        int skipped = 0) => new()
    {
        Success = true,
        ItemsProcessed = items,
        Completed = completed ?? [],
        Errors = errors ?? [],
        Skipped = skipped
    };

    public static FileOperationResult Failed(
        string error,
        IReadOnlyList<string>? errors = null,
        IReadOnlyList<CompletedItem>? completed = null,
        int skipped = 0) => new()
    {
        Success = false,
        Error = error,
        Errors = errors ?? [error],
        Completed = completed ?? [],
        Skipped = skipped
    };

    public static FileOperationResult CancelledResult(
        IReadOnlyList<CompletedItem>? completed = null,
        int skipped = 0) => new()
    {
        Cancelled = true,
        Completed = completed ?? [],
        Skipped = skipped
    };
    public static FileOperationResult ConflictResult(FileConflict conflict) => new() { Conflict = conflict };
}
