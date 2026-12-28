using Microsoft.Extensions.Logging;
using NexusExplorer.Core.Abstractions;

namespace NexusExplorer.Infrastructure.FileOperations;

/// <summary>
/// Implements undo history for file operations.
/// Maintains a bounded stack of completed operations.
/// </summary>
public sealed class OperationHistoryService : IOperationHistoryService
{
    private readonly Stack<UndoableOperation> _history = new();
    private readonly Stack<UndoableOperation> _redoStack = new();
    private readonly ILogger<OperationHistoryService> _logger;
    private readonly IRecycleBinService? _recycleBin;
    private readonly IRecycleBinQueryService? _recycleBinQuery;
    private const int MaxHistorySize = 100;

    public event EventHandler? HistoryChanged;

    public OperationHistoryService(
        ILogger<OperationHistoryService> logger,
        IRecycleBinService? recycleBin = null,
        IRecycleBinQueryService? recycleBinQuery = null)
    {
        _logger = logger;
        _recycleBin = recycleBin;
        _recycleBinQuery = recycleBinQuery;
    }

    public bool CanUndo => _history.Count > 0 && _history.Peek().IsReversible;
    public bool CanRedo => _redoStack.Count > 0 && _redoStack.Peek().IsReversible;

    public string? UndoDescription
    {
        get
        {
            if (_history.Count == 0) return null;
            var op = _history.Peek();
            return op.IsReversible ? $"Undo {op.Description}" : null;
        }
    }

    public string? RedoDescription
    {
        get
        {
            if (_redoStack.Count == 0) return null;
            var op = _redoStack.Peek();
            return op.IsReversible ? $"Redo {op.Description}" : null;
        }
    }

    public void AddOperation(UndoableOperation operation)
    {
        // Never stack non-reversible operations on top of reversible ones (F-07).
        if (!operation.IsReversible)
            return;

        _history.Push(operation);
        _redoStack.Clear(); // New operation invalidates redo stack

        // Trim history if it exceeds the limit
        if (_history.Count > MaxHistorySize)
        {
            var temp = _history.ToArray();
            _history.Clear();
            for (int i = Math.Min(temp.Length - 1, MaxHistorySize - 1); i >= 0; i--)
                _history.Push(temp[i]);
        }

        HistoryChanged?.Invoke(this, EventArgs.Empty);
    }

    public Task<UndoResult> UndoAsync(Guid operationId, CancellationToken cancellationToken = default)
    {
        if (_history.Count == 0)
            return Task.FromResult(UndoResult.NoOperation());

        if (_history.Peek().Id != operationId)
            return Task.FromResult(UndoResult.Failed("This operation is no longer the most recent action and cannot be undone."));

        return UndoAsync(cancellationToken);
    }

    public async Task<UndoResult> UndoAsync(CancellationToken cancellationToken = default)
    {
        if (_history.Count == 0)
            return UndoResult.NoOperation();

        var operation = _history.Peek();

        if (!operation.IsReversible)
            return UndoResult.Failed("This operation cannot be undone.");

        try
        {
            var result = await ExecuteUndoAsync(operation, cancellationToken);

            if (result.Success)
            {
                _history.Pop();
                if (operation.Type != UndoOperationType.Delete)
                    _redoStack.Push(operation); // Never offer redo for Delete
                HistoryChanged?.Invoke(this, EventArgs.Empty);
            }
            else
            {
                // Remove failing entry so it doesn't permanently block earlier undoable operations.
                _history.Pop();
                HistoryChanged?.Invoke(this, EventArgs.Empty);
            }

            return result;
        }
        catch (OperationCanceledException)
        {
            return UndoResult.Failed("Undo was cancelled.");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Undo failed for operation: {Type}", operation.Type);
            return UndoResult.Failed($"Undo failed: {ex.Message}");
        }
    }

    public async Task<UndoResult> RedoAsync(CancellationToken cancellationToken = default)
    {
        if (_redoStack.Count == 0)
            return UndoResult.NoOperation();

        var operation = _redoStack.Peek();

        if (!operation.IsReversible)
            return UndoResult.Failed("This operation cannot be redone.");

        try
        {
            var result = await ExecuteRedoAsync(operation, cancellationToken);

            if (result.Success)
            {
                _redoStack.Pop();
                _history.Push(operation); // Push back to undo stack
                HistoryChanged?.Invoke(this, EventArgs.Empty);
            }

            return result;
        }
        catch (OperationCanceledException)
        {
            return UndoResult.Failed("Redo was cancelled.");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Redo failed for operation: {Type}", operation.Type);
            return UndoResult.Failed($"Redo failed: {ex.Message}");
        }
    }

    public void Clear()
    {
        _history.Clear();
        _redoStack.Clear();
        HistoryChanged?.Invoke(this, EventArgs.Empty);
    }

    private async Task<UndoResult> ExecuteUndoAsync(UndoableOperation operation, CancellationToken ct)
    {
        if (operation.Type == UndoOperationType.Delete)
            return await ExecuteUndoDeleteAsync(operation, ct);

        return await Task.Run(() =>
        {
            int reverted = 0;
            var errors = new List<string>();

            foreach (var entry in operation.Entries)
            {
                ct.ThrowIfCancellationRequested();

                try
                {
                    switch (operation.Type)
                    {
                        case UndoOperationType.Copy:
                            UndoCopy(entry);
                            break;
                        case UndoOperationType.Move:
                            UndoMove(entry);
                            break;
                        case UndoOperationType.Rename:
                            UndoRename(entry);
                            break;
                        case UndoOperationType.CreateFile:
                        case UndoOperationType.CreateFolder:
                            UndoCreate(entry);
                            break;
                    }
                    reverted++;
                }
                catch (IOException ex)
                {
                    _logger.LogWarning(ex, "Undo failed for entry: {Path}", entry.DestinationPath);
                    errors.Add($"'{Path.GetFileName(entry.DestinationPath)}': {ex.Message}");
                }
                catch (UnauthorizedAccessException ex)
                {
                    _logger.LogWarning(ex, "Access denied during undo: {Path}", entry.DestinationPath);
                    errors.Add($"'{Path.GetFileName(entry.DestinationPath)}': Access denied.");
                }
            }

            if (errors.Count > 0)
                return UndoResult.Failed(string.Join("\n", errors));

            return UndoResult.Ok(reverted);
        }, ct);
    }

    private async Task<UndoResult> ExecuteUndoDeleteAsync(UndoableOperation operation, CancellationToken ct)
    {
        if (_recycleBinQuery is null || !_recycleBinQuery.IsSupported)
            return UndoResult.Failed("Recycle Bin restore is not supported on this platform.");

        int restored = 0;
        var errors = new List<string>();

        foreach (var entry in operation.Entries)
        {
            ct.ThrowIfCancellationRequested();

            var originalPath = entry.SourcePath;
            var binPath = entry.DestinationPath;
            var itemName = Path.GetFileName(originalPath);

            if (string.IsNullOrWhiteSpace(binPath))
            {
                errors.Add($"Cannot restore '{itemName}': missing Recycle Bin identifier.");
                continue;
            }

            // Never overwrite an existing file or folder at the original path.
            if (File.Exists(originalPath) || Directory.Exists(originalPath))
            {
                errors.Add($"'{itemName}' already exists at destination.");
                continue;
            }

            // Never silently recreate a missing parent directory.
            var parentDir = Path.GetDirectoryName(originalPath);
            if (!string.IsNullOrEmpty(parentDir) && !Directory.Exists(parentDir))
            {
                errors.Add($"Original folder for '{itemName}' no longer exists.");
                continue;
            }

            try
            {
                var invoked = await _recycleBinQuery.RestoreAsync(binPath, ct);
                if (!invoked)
                {
                    errors.Add($"Cannot restore '{itemName}' from the Recycle Bin.");
                    continue;
                }

                // RestoreAsync returns when the shell verb is invoked, not when the move finishes.
                // Confirm the item actually returned to disk before counting it as restored.
                if (await WaitForRestoredItemAsync(originalPath, ct))
                    restored++;
                else
                    errors.Add($"Restore of '{itemName}' did not complete.");
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to restore '{Path}' from Recycle Bin.", originalPath);
                errors.Add($"'{itemName}': {ex.Message}");
            }
        }

        if (errors.Count > 0)
        {
            if (restored > 0)
            {
                return new UndoResult
                {
                    Success = true,
                    ItemsReverted = restored,
                    Error = $"{restored} of {operation.Entries.Count} restored. {string.Join(" ", errors)}"
                };
            }

            return UndoResult.Failed(string.Join("\n", errors));
        }

        return UndoResult.Ok(restored);
    }

    private static async Task<bool> WaitForRestoredItemAsync(string originalPath, CancellationToken ct)
    {
        if (File.Exists(originalPath) || Directory.Exists(originalPath))
            return true;

        const int maxAttempts = 40; // ~2 seconds max
        for (int i = 0; i < maxAttempts; i++)
        {
            await Task.Delay(50, ct);
            if (File.Exists(originalPath) || Directory.Exists(originalPath))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Undo Copy: delete the copied file/folder (the destination) only if it was newly created.
    /// </summary>
    private void UndoCopy(UndoEntry entry)
    {
        if (!entry.CreatedNew)
            return;

        var path = entry.DestinationPath;

        if (_recycleBin is { IsSupported: true } && (File.Exists(path) || Directory.Exists(path)))
        {
            if (_recycleBin.RecycleAsync(path).GetAwaiter().GetResult())
                return;
        }

        if (entry.IsDirectory)
        {
            if (Directory.Exists(path))
                Directory.Delete(path, true);
        }
        else
        {
            if (File.Exists(path))
                File.Delete(path);
        }
    }

    /// <summary>
    /// Undo Move: move the item back from destination to source.
    /// </summary>
    private void UndoMove(UndoEntry entry)
    {
        var currentPath = entry.DestinationPath;
        var originalPath = entry.SourcePath;

        // Check that current location still exists
        if (!File.Exists(currentPath) && !Directory.Exists(currentPath))
            throw new FileNotFoundException($"Cannot find '{Path.GetFileName(currentPath)}' to move back.");

        // Check that target doesn't already exist (conflict)
        if (File.Exists(originalPath) || Directory.Exists(originalPath))
            throw new IOException($"'{Path.GetFileName(originalPath)}' already exists at the original location.");

        // Ensure parent directory exists
        var parentDir = Path.GetDirectoryName(originalPath);
        if (!string.IsNullOrEmpty(parentDir) && !Directory.Exists(parentDir))
            Directory.CreateDirectory(parentDir);

        if (entry.IsDirectory)
            Directory.Move(currentPath, originalPath);
        else
            File.Move(currentPath, originalPath);
    }

    /// <summary>
    /// Undo Rename: rename back from new name to old name.
    /// </summary>
    private void UndoRename(UndoEntry entry)
    {
        var currentPath = entry.DestinationPath; // The new name
        var originalPath = entry.SourcePath;     // The old name

        if (!File.Exists(currentPath) && !Directory.Exists(currentPath))
            throw new FileNotFoundException($"Cannot find '{Path.GetFileName(currentPath)}' to rename back.");

        if (File.Exists(originalPath) || Directory.Exists(originalPath))
            throw new IOException($"'{Path.GetFileName(originalPath)}' already exists.");

        if (entry.IsDirectory)
            Directory.Move(currentPath, originalPath);
        else
            File.Move(currentPath, originalPath);
    }

    /// <summary>
    /// Undo Create: delete the created file or empty folder only if unmodified.
    /// </summary>
    private void UndoCreate(UndoEntry entry)
    {
        var path = entry.DestinationPath;

        if (entry.IsDirectory)
        {
            if (!Directory.Exists(path)) return;

            // Safety: only delete if the folder is empty or still has no user content
            var dirInfo = new DirectoryInfo(path);
            if (dirInfo.EnumerateFileSystemInfos().Any())
                throw new IOException($"Folder '{dirInfo.Name}' is not empty. Cannot undo creation safely.");

            if (_recycleBin is { IsSupported: true } && _recycleBin.RecycleAsync(path).GetAwaiter().GetResult())
                return;

            Directory.Delete(path, false);
        }
        else
        {
            if (!File.Exists(path)) return;

            var fi = new FileInfo(path);
            if (fi.Length != entry.ExpectedSize
                || (entry.ExpectedLastWriteUtc.HasValue && fi.LastWriteTimeUtc != entry.ExpectedLastWriteUtc.Value))
            {
                throw new IOException($"File '{fi.Name}' has been modified since creation. Cannot undo creation safely.");
            }

            if (_recycleBin is { IsSupported: true } && _recycleBin.RecycleAsync(path).GetAwaiter().GetResult())
                return;

            File.Delete(path);
        }
    }

    /// <summary>
    /// Re-executes an undone operation (redo). Reverses the undo for each operation type.
    /// </summary>
    private async Task<UndoResult> ExecuteRedoAsync(UndoableOperation operation, CancellationToken ct)
    {
        return await Task.Run(() =>
        {
            int redone = 0;
            var errors = new List<string>();

            foreach (var entry in operation.Entries)
            {
                ct.ThrowIfCancellationRequested();

                try
                {
                    switch (operation.Type)
                    {
                        case UndoOperationType.Copy:
                            // Redo copy: copy the source back to destination
                            RedoCopy(entry);
                            break;
                        case UndoOperationType.Move:
                            // Redo move: move from source to destination again
                            RedoMove(entry);
                            break;
                        case UndoOperationType.Rename:
                            // Redo rename: rename from source to destination again
                            RedoRename(entry);
                            break;
                        case UndoOperationType.CreateFile:
                            // Redo create file
                            if (!File.Exists(entry.DestinationPath))
                                File.Create(entry.DestinationPath).Dispose();
                            break;
                        case UndoOperationType.CreateFolder:
                            // Redo create folder
                            if (!Directory.Exists(entry.DestinationPath))
                                Directory.CreateDirectory(entry.DestinationPath);
                            break;
                        case UndoOperationType.Delete:
                            errors.Add($"Cannot redo delete for '{Path.GetFileName(entry.SourcePath)}'.");
                            continue;
                    }
                    redone++;
                }
                catch (IOException ex)
                {
                    _logger.LogWarning(ex, "Redo failed for entry: {Path}", entry.DestinationPath);
                    errors.Add($"'{Path.GetFileName(entry.DestinationPath)}': {ex.Message}");
                }
                catch (UnauthorizedAccessException ex)
                {
                    _logger.LogWarning(ex, "Access denied during redo: {Path}", entry.DestinationPath);
                    errors.Add($"'{Path.GetFileName(entry.DestinationPath)}': Access denied.");
                }
            }

            if (errors.Count > 0 && redone == 0)
                return UndoResult.Failed(string.Join("\n", errors));

            return UndoResult.Ok(redone);
        }, ct);
    }

    private static void RedoCopy(UndoEntry entry)
    {
        if (entry.IsDirectory)
        {
            // Re-copy directory from source to destination, overwriting so the redo
            // restores the copied result even if a stale destination is present.
            if (Directory.Exists(entry.SourcePath))
                CopyDirectory(entry.SourcePath, entry.DestinationPath);
        }
        else
        {
            if (File.Exists(entry.SourcePath))
                File.Copy(entry.SourcePath, entry.DestinationPath, overwrite: true);
        }
    }

    private static void RedoMove(UndoEntry entry)
    {
        // After undo, item is back at SourcePath. Redo moves it to DestinationPath again.
        if (entry.IsDirectory)
        {
            if (Directory.Exists(entry.SourcePath))
                Directory.Move(entry.SourcePath, entry.DestinationPath);
        }
        else
        {
            if (File.Exists(entry.SourcePath))
                File.Move(entry.SourcePath, entry.DestinationPath);
        }
    }

    private static void RedoRename(UndoEntry entry)
    {
        // After undo, item is back at SourcePath. Redo renames it to DestinationPath again.
        if (entry.IsDirectory)
        {
            if (Directory.Exists(entry.SourcePath))
                Directory.Move(entry.SourcePath, entry.DestinationPath);
        }
        else
        {
            if (File.Exists(entry.SourcePath))
                File.Move(entry.SourcePath, entry.DestinationPath);
        }
    }

    private static void CopyDirectory(string source, string destination)
    {
        Directory.CreateDirectory(destination);
        foreach (var file in Directory.GetFiles(source))
            File.Copy(file, Path.Combine(destination, Path.GetFileName(file)), overwrite: true);
        foreach (var dir in Directory.GetDirectories(source))
            CopyDirectory(dir, Path.Combine(destination, Path.GetFileName(dir)));
    }
}
