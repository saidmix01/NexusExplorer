using Microsoft.Extensions.Logging;
using NexusExplorer.Core.Abstractions;
using NexusExplorer.Core.Models;

namespace NexusExplorer.Infrastructure.FileOperations;

/// <summary>
/// Implements file operations with buffered I/O, progress reporting, and cancellation.
/// </summary>
public sealed class FileOperationService : IFileOperationService
{
    private readonly IRecycleBinService _recycleBin;
    private readonly ILogger<FileOperationService> _logger;
    private const int BufferSize = 1024 * 1024; // 1 MB buffer — faster large-file throughput

    public FileOperationService(IRecycleBinService recycleBin, ILogger<FileOperationService> logger)
    {
        _recycleBin = recycleBin;
        _logger = logger;
    }

    public async Task<FileOperationResult> CopyAsync(
        IReadOnlyList<string> sourcePaths,
        string destinationDirectory,
        IProgress<FileOperationProgress>? progress = null,
        Func<FileConflict, Task<ConflictAction>>? conflictResolver = null,
        CancellationToken cancellationToken = default)
    {
        // Operations run concurrently: each works on its own paths and its own Task, so there's
        // no need to serialize them behind a global lock (that limited the app to one at a time).
        return await CopyInternalAsync(sourcePaths, destinationDirectory, progress, conflictResolver, cancellationToken);
    }

    /// <summary>
    /// Core copy implementation, shared by CopyAsync and MoveAsync's cross-volume path.
    /// </summary>
    private Task<FileOperationResult> CopyInternalAsync(
        IReadOnlyList<string> sourcePaths,
        string destinationDirectory,
        IProgress<FileOperationProgress>? progress,
        Func<FileConflict, Task<ConflictAction>>? conflictResolver,
        CancellationToken cancellationToken)
    {
        return Task.Run(async () =>
        {
            var totalBytes = CalculateTotalSize(sourcePaths);
            var state = new CopyState { TotalBytes = totalBytes, TotalItems = sourcePaths.Count };

            foreach (var source in sourcePaths)
            {
                if (cancellationToken.IsCancellationRequested)
                    return FileOperationResult.CancelledResult(state.Completed, state.Skipped);
                var name = Path.GetFileName(source);
                var dest = Path.Combine(destinationDirectory, name);

                // Never copy an item over itself or a folder into its own subtree.
                if (IsInsideItself(source, destinationDirectory))
                    return FileOperationResult.Failed($"Cannot copy '{name}' into itself.", completed: state.Completed, skipped: state.Skipped);
                if (PathsEqual(source, dest))
                    dest = GetUniquePath(dest);

                try
                {
                    if (Directory.Exists(source))
                    {
                        var result = await CopyDirectoryAsync(source, dest, conflictResolver, progress, state, cancellationToken);
                        if (result is not null) return result;
                    }
                    else if (File.Exists(source))
                    {
                        var result = await CopyFileAsync(source, dest, conflictResolver, progress, state, cancellationToken);
                        if (result is not null) return result;
                    }
                    else
                    {
                        return FileOperationResult.Failed($"'{name}' no longer exists.", completed: state.Completed, skipped: state.Skipped);
                    }
                }
                catch (OperationCanceledException)
                {
                    return FileOperationResult.CancelledResult(state.Completed, state.Skipped);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Copy failed: {Source} -> {Dest}", source, dest);
                    return FileOperationResult.Failed($"Failed to copy '{name}': {ex.Message}", completed: state.Completed, skipped: state.Skipped);
                }

                state.ItemsProcessed++;
                ReportProgress(progress, FileOperationType.Copy, name, state.ItemsProcessed, state.TotalItems, state.BytesProcessed, state.TotalBytes, state);
            }

            ReportCompleted(progress, FileOperationType.Copy, state.ItemsProcessed);
            return FileOperationResult.Ok(state.ItemsProcessed, state.Completed, state.Errors, skipped: state.Skipped);
        }, cancellationToken);
    }

    public async Task<FileOperationResult> MoveAsync(
        IReadOnlyList<string> sourcePaths,
        string destinationDirectory,
        IProgress<FileOperationProgress>? progress = null,
        Func<FileConflict, Task<ConflictAction>>? conflictResolver = null,
        CancellationToken cancellationToken = default)
    {
        return await Task.Run(async () =>
            {
            var itemsProcessed = 0;
            var completed = new List<CompletedItem>();
            var skipped = 0;

            foreach (var source in sourcePaths)
            {
                if (cancellationToken.IsCancellationRequested)
                    return FileOperationResult.CancelledResult(completed, skipped);
                var name = Path.GetFileName(source);
                var dest = Path.Combine(destinationDirectory, name);

                // These guards must run BEFORE the existing destination is touched.
                if (IsProtectedOrInvalidPath(source))
                    return FileOperationResult.Failed($"Cannot move '{source}'.", completed: completed, skipped: skipped);
                if (!File.Exists(source) && !Directory.Exists(source))
                    return FileOperationResult.Failed($"'{name}' no longer exists.", completed: completed, skipped: skipped);
                if (IsInsideItself(source, destinationDirectory))
                    return FileOperationResult.Failed($"Cannot move '{name}' into itself.", completed: completed, skipped: skipped);
                if (PathsEqual(source, dest))
                    continue; // already there

                // Holds the temporarily-renamed pre-existing destination so we can
                // restore it if the move fails (avoids losing the old file/folder).
                string? replacedBackup = null;
                var createdNew = true;

                try
                {
                    // Check conflict
                    if (File.Exists(dest) || Directory.Exists(dest))
                    {
                        var action = await ResolveConflictAsync(source, dest, conflictResolver);
                        switch (action)
                        {
                            case ConflictAction.Skip:
                                skipped++;
                                continue;
                            case ConflictAction.Cancel: return FileOperationResult.CancelledResult(completed, skipped);
                            case ConflictAction.Replace:
                                createdNew = false;
                                if (Directory.Exists(source) && Directory.Exists(dest))
                                {
                                    // Merge directory contents instead of discarding destination-only files.
                                    var children = Directory.EnumerateFileSystemEntries(source).ToList();
                                    if (children.Count > 0)
                                    {
                                        var mergeResult = await MoveAsync(children, dest, progress, conflictResolver, cancellationToken);
                                        completed.AddRange(mergeResult.Completed);
                                        skipped += mergeResult.Skipped;
                                        if (mergeResult.Cancelled)
                                            return FileOperationResult.CancelledResult(completed, skipped);
                                        if (!mergeResult.Success)
                                            return FileOperationResult.Failed(
                                                mergeResult.Error ?? "Move failed.", mergeResult.Errors, completed, skipped);
                                    }
                                    if (!Directory.EnumerateFileSystemEntries(source).Any())
                                        Directory.Delete(source, false);
                                    itemsProcessed++;
                                    ReportProgress(progress, FileOperationType.Move, name, itemsProcessed, sourcePaths.Count, 0, 0);
                                    continue;
                                }

                                // Rename the existing destination aside instead of deleting it
                                // outright, so a failed move can be rolled back without data loss.
                                replacedBackup = GetUniquePath(dest + ".nexus-replaced");
                                if (File.Exists(dest)) File.Move(dest, replacedBackup);
                                else if (Directory.Exists(dest)) Directory.Move(dest, replacedBackup);
                                break;
                            case ConflictAction.RenameAutomatically:
                                dest = GetUniquePath(dest);
                                createdNew = true;
                                break;
                        }
                    }

                    var isDir = Directory.Exists(source);
                    if (isDir)
                        Directory.Move(source, dest);
                    else if (File.Exists(source))
                        File.Move(source, dest);

                    completed.Add(new CompletedItem(source, dest, isDir, createdNew));

                    // Move succeeded — the old destination (if any) can be discarded.
                    DeleteBackup(replacedBackup);
                    replacedBackup = null;
                }
                catch (OperationCanceledException)
                {
                    RestoreBackup(replacedBackup, dest);
                    return FileOperationResult.CancelledResult(completed, skipped);
                }
                catch (IOException) when (IsCrossVolume(source, dest))
                {
                    // Cross-volume move: copy to the already-resolved destination, then delete source only if all items succeeded.
                    try
                    {
                        var copyState = new CopyState { TotalBytes = CalculateTotalSize([source]), TotalItems = 1 };
                        FileOperationResult? copyErr;
                        if (Directory.Exists(source))
                            copyErr = await CopyDirectoryAsync(source, dest, conflictResolver, progress, copyState, cancellationToken);
                        else
                            copyErr = await CopyFileAsync(source, dest, conflictResolver, progress, copyState, cancellationToken);

                        if (copyErr is not null)
                        {
                            RestoreBackup(replacedBackup, dest);
                            return copyErr;
                        }

                        completed.AddRange(copyState.Completed);
                        skipped += copyState.Skipped;

                        if (copyState.Skipped == 0 && copyState.Completed.Count > 0)
                        {
                            if (Directory.Exists(source)) Directory.Delete(source, true);
                            else if (File.Exists(source)) File.Delete(source);
                        }

                        DeleteBackup(replacedBackup);
                        replacedBackup = null;
                    }
                    catch (Exception ex)
                    {
                        RestoreBackup(replacedBackup, dest);
                        _logger.LogError(ex, "Cross-volume move failed: {Source} -> {Dest}", source, dest);
                        return FileOperationResult.Failed($"Failed to move '{name}': {ex.Message}", completed: completed, skipped: skipped);
                    }
                }
                catch (Exception ex)
                {
                    RestoreBackup(replacedBackup, dest);
                    _logger.LogError(ex, "Move failed: {Source} -> {Dest}", source, dest);
                    return FileOperationResult.Failed($"Failed to move '{name}': {ex.Message}", completed: completed, skipped: skipped);
                }

                itemsProcessed++;
                ReportProgress(progress, FileOperationType.Move, name, itemsProcessed, sourcePaths.Count, 0, 0);
            }

            ReportCompleted(progress, FileOperationType.Move, itemsProcessed);
            return FileOperationResult.Ok(itemsProcessed, completed, skipped: skipped);
            }, cancellationToken);
    }

    /// <summary>Deletes a temporary "replaced" backup after a successful move. Best effort.</summary>
    private static void DeleteBackup(string? backupPath)
    {
        if (string.IsNullOrEmpty(backupPath)) return;
        try
        {
            if (Directory.Exists(backupPath)) Directory.Delete(backupPath, true);
            else if (File.Exists(backupPath)) File.Delete(backupPath);
        }
        catch { /* best effort — the backup is orphaned but no data is lost */ }
    }

    /// <summary>Restores a temporarily-renamed destination back to its original path after a failed move.</summary>
    private static void RestoreBackup(string? backupPath, string originalDest)
    {
        if (string.IsNullOrEmpty(backupPath)) return;
        try
        {
            // Only restore if the move did not already recreate the destination.
            if (File.Exists(originalDest) || Directory.Exists(originalDest)) return;

            if (Directory.Exists(backupPath)) Directory.Move(backupPath, originalDest);
            else if (File.Exists(backupPath)) File.Move(backupPath, originalDest);
        }
        catch { /* best effort */ }
    }

    public async Task<FileOperationResult> DeleteAsync(
        IReadOnlyList<string> paths,
        bool useRecycleBin = true,
        IProgress<FileOperationProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        return await Task.Run(async () =>
            {
                foreach (var path in paths)
                {
                    if (IsProtectedOrInvalidPath(path))
                        return FileOperationResult.Failed($"Cannot delete '{path}'.");
                }

                // Phase 1: Count total items for accurate progress
                int totalItems;
                if (useRecycleBin && _recycleBin.IsSupported)
                {
                    // Recycle bin operates per top-level item
                    totalItems = paths.Count;
                }
                else
                {
                    // For permanent delete, count all files/dirs recursively
                    totalItems = 0;
                    foreach (var path in paths)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        totalItems += CountItems(path);
                    }
                }

                // Phase 2: Delete with progress
                var itemsProcessed = 0;
                var errors = new List<string>();

                foreach (var path in paths)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var name = Path.GetFileName(path);

                    try
                    {
                        if (useRecycleBin && _recycleBin.IsSupported)
                        {
                            ReportProgress(progress, FileOperationType.Delete, name, itemsProcessed, totalItems, 0, 0);
                            var recycled = await _recycleBin.RecycleAsync(path, cancellationToken);
                            if (!recycled)
                            {
                                errors.Add($"Failed to move '{name}' to Recycle Bin.");
                                continue;
                            }
                            itemsProcessed++;
                            ReportProgress(progress, FileOperationType.Delete, name, itemsProcessed, totalItems, 0, 0);
                        }
                        else
                        {
                            // Permanent delete with granular progress
                            if (Directory.Exists(path))
                            {
                                itemsProcessed = DeleteDirectoryRecursive(path, progress, totalItems, itemsProcessed, errors, cancellationToken);
                            }
                            else if (File.Exists(path))
                            {
                                File.Delete(path);
                                itemsProcessed++;
                                ReportProgress(progress, FileOperationType.Delete, name, itemsProcessed, totalItems, 0, 0);
                            }
                        }
                    }
                    catch (OperationCanceledException)
                    {
                        ReportProgress(progress, FileOperationType.Delete, name, itemsProcessed, totalItems, 0, 0);
                        return FileOperationResult.CancelledResult();
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "Delete failed: {Path}", path);
                        errors.Add($"Failed to delete '{name}': {ex.Message}");
                    }
                }

                ReportCompleted(progress, FileOperationType.Delete, itemsProcessed);

                if (errors.Count > 0 && itemsProcessed == 0)
                    return FileOperationResult.Failed(string.Join("\n", errors), errors);

                return FileOperationResult.Ok(itemsProcessed, errors: errors);
            }, cancellationToken);
    }

    private static int CountItems(string path)
    {
        if (File.Exists(path)) return 1;
        if (!Directory.Exists(path)) return 0;

        int count = 0;
        try
        {
            var dirInfo = new DirectoryInfo(path);
            if (dirInfo.Attributes.HasFlag(FileAttributes.ReparsePoint))
                return 1;

            foreach (var _ in dirInfo.EnumerateFiles())
                count++;
            foreach (var subDir in dirInfo.EnumerateDirectories())
                count += CountItems(subDir.FullName);
            count++; // The directory itself
        }
        catch { count = 1; }
        return count;
    }

    private int DeleteDirectoryRecursive(
        string path,
        IProgress<FileOperationProgress>? progress,
        int totalItems,
        int itemsProcessed,
        List<string> errors,
        CancellationToken cancellationToken)
    {
        try
        {
            var dirInfo = new DirectoryInfo(path);

            // Junction / symlink: remove the link only, never the target's contents.
            if (dirInfo.Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                dirInfo.Delete(false);
                return itemsProcessed + 1;
            }

            // Delete files first
            foreach (var file in dirInfo.EnumerateFiles())
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    file.Delete();
                    itemsProcessed++;
                    if (itemsProcessed % 10 == 0 || itemsProcessed == totalItems)
                        ReportProgress(progress, FileOperationType.Delete, file.Name, itemsProcessed, totalItems, 0, 0);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _logger.LogWarning(ex, "Failed to delete file: {Path}", file.FullName);
                    errors.Add($"'{file.Name}': {ex.Message}");
                    itemsProcessed++;
                }
            }

            // Recurse into subdirectories
            foreach (var subDir in dirInfo.EnumerateDirectories())
            {
                cancellationToken.ThrowIfCancellationRequested();
                itemsProcessed = DeleteDirectoryRecursive(subDir.FullName, progress, totalItems, itemsProcessed, errors, cancellationToken);
            }

            // Delete the now-empty directory
            try
            {
                dirInfo.Delete(false);
                itemsProcessed++;
                ReportProgress(progress, FileOperationType.Delete, dirInfo.Name, itemsProcessed, totalItems, 0, 0);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogWarning(ex, "Failed to delete directory: {Path}", path);
                errors.Add($"'{dirInfo.Name}': {ex.Message}");
                itemsProcessed++;
            }
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error during recursive delete: {Path}", path);
            errors.Add($"'{Path.GetFileName(path)}': {ex.Message}");
        }

        return itemsProcessed;
    }

    public async Task<FileOperationResult> RenameAsync(string path, string newName, CancellationToken cancellationToken = default)
    {
        return await Task.Run(() =>
            {
                try
                {
                    if (IsProtectedOrInvalidPath(path))
                        return FileOperationResult.Failed($"Cannot rename '{path}'.");

                    if (string.IsNullOrWhiteSpace(newName))
                        return FileOperationResult.Failed("Name cannot be empty.");

                    var invalidChars = Path.GetInvalidFileNameChars();
                    if (newName.IndexOfAny(invalidChars) >= 0)
                        return FileOperationResult.Failed("Name contains invalid characters.");

                    if (newName.EndsWith('.') || newName.EndsWith(' '))
                        return FileOperationResult.Failed("Name cannot end with a period or space.");

                    var baseName = Path.GetFileNameWithoutExtension(newName).ToUpperInvariant();
                    if (ReservedDeviceNames.Contains(baseName))
                        return FileOperationResult.Failed($"'{newName}' is a reserved system name.");

                    var directory = Path.GetDirectoryName(path);
                    if (directory is null)
                        return FileOperationResult.Failed("Invalid path.");

                    var newPath = Path.Combine(directory, newName);

                    if (string.Equals(path, newPath, StringComparison.Ordinal))
                        return FileOperationResult.Ok();

                    var caseOnly = string.Equals(path, newPath, StringComparison.OrdinalIgnoreCase);
                    if (!caseOnly && (File.Exists(newPath) || Directory.Exists(newPath)))
                        return FileOperationResult.Failed($"'{newName}' already exists.");

                    if (Directory.Exists(path))
                        Directory.Move(path, newPath);
                    else if (File.Exists(path))
                        File.Move(path, newPath);
                    else
                        return FileOperationResult.Failed("Item not found.");

                    return FileOperationResult.Ok();
                }
                catch (Exception ex)
                {
                    return FileOperationResult.Failed(ex.Message);
                }
            }, cancellationToken);
    }

    public async Task<(FileOperationResult Result, string? CreatedPath)> CreateDirectoryAsync(
        string parentDirectory, string? suggestedName = null, CancellationToken cancellationToken = default)
    {
        return await Task.Run<(FileOperationResult, string?)>(() =>
            {
                try
                {
                    var baseName = suggestedName ?? "New Folder";
                    var name = baseName;
                    var path = Path.Combine(parentDirectory, name);
                    var counter = 2;

                    while (Directory.Exists(path) || File.Exists(path))
                    {
                        name = $"{baseName} ({counter})";
                        path = Path.Combine(parentDirectory, name);
                        counter++;
                    }

                    Directory.CreateDirectory(path);
                    return (FileOperationResult.Ok(), path);
                }
                catch (Exception ex)
                {
                    return (FileOperationResult.Failed(ex.Message), null);
                }
            }, cancellationToken);
    }

    public async Task<(FileOperationResult Result, string? CreatedPath)> CreateFileAsync(
        string parentDirectory, string fileName, bool autoResolveConflicts = false,
        CancellationToken cancellationToken = default)
    {
        return await Task.Run<(FileOperationResult, string?)>(() =>
            {
                try
                {
                    if (string.IsNullOrWhiteSpace(fileName))
                        return (FileOperationResult.Failed("File name cannot be empty."), null);

                    var path = Path.Combine(parentDirectory, fileName);
                    if (File.Exists(path) || Directory.Exists(path))
                    {
                        if (!autoResolveConflicts)
                            return (FileOperationResult.Failed($"'{fileName}' already exists."), null);
                        path = GetUniqueCreatePath(parentDirectory, fileName);
                    }

                    File.Create(path).Dispose();
                    return (FileOperationResult.Ok(), path);
                }
                catch (Exception ex)
                {
                    return (FileOperationResult.Failed(ex.Message), null);
                }
            }, cancellationToken);
    }

    public async Task<(FileOperationResult Result, string? CreatedPath)> CreateFromDefinitionAsync(
        string parentDirectory, NewItemDefinition definition, CancellationToken cancellationToken = default)
    {
        return await Task.Run<(FileOperationResult, string?)>(() =>
            {
                try
                {
                    if (string.IsNullOrWhiteSpace(parentDirectory) || !Directory.Exists(parentDirectory))
                        return (FileOperationResult.Failed("The target folder no longer exists."), null);

                    // Build "New <Base><ext>" and always de-duplicate so the action never fails on a
                    // name clash (matches the New Folder behavior).
                    var baseName = string.IsNullOrWhiteSpace(definition.DefaultBaseName)
                        ? "New File"
                        : definition.DefaultBaseName;
                    var ext = NormalizeExtension(definition.Extension);
                    var fileName = baseName + ext;
                    var path = GetUniqueCreatePath(parentDirectory, fileName);

                    switch (definition.Kind)
                    {
                        case NewItemKind.TemplateFile:
                            // A real template (e.g. a minimal .docx) is copied verbatim so the new
                            // file is a valid document of that type. Validate the source first; if it
                            // vanished since discovery, fall back to an empty file.
                            if (!string.IsNullOrWhiteSpace(definition.TemplatePath)
                                && File.Exists(definition.TemplatePath))
                            {
                                File.Copy(definition.TemplatePath!, path, overwrite: false);
                            }
                            else
                            {
                                File.Create(path).Dispose();
                            }
                            break;

                        case NewItemKind.DataFile:
                            if (definition.Data is { Length: > 0 })
                                File.WriteAllBytes(path, definition.Data);
                            else
                                File.Create(path).Dispose();
                            break;

                        case NewItemKind.EmptyFile:
                        default:
                            File.Create(path).Dispose();
                            break;
                    }

                    return (FileOperationResult.Ok(), path);
                }
                catch (Exception ex)
                {
                    return (FileOperationResult.Failed(ex.Message), null);
                }
            }, cancellationToken);
    }

    /// <summary>
    /// Returns a non-colliding path for a new file in <paramref name="parentDirectory"/>, using the
    /// " (2)", " (3)" … convention Nexus already uses for folders.
    /// </summary>
    private static string GetUniqueCreatePath(string parentDirectory, string fileName)
    {
        var name = Path.GetFileNameWithoutExtension(fileName);
        var ext = Path.GetExtension(fileName);
        var path = Path.Combine(parentDirectory, fileName);
        var counter = 2;

        while (File.Exists(path) || Directory.Exists(path))
        {
            path = Path.Combine(parentDirectory, $"{name} ({counter}){ext}");
            counter++;
        }

        return path;
    }

    /// <summary>Ensures an extension starts with a single leading dot (or is empty).</summary>
    private static string NormalizeExtension(string? ext)
    {
        if (string.IsNullOrWhiteSpace(ext))
            return string.Empty;
        return ext.StartsWith('.') ? ext : "." + ext;
    }

    // --- Private helpers ---

    private async Task<FileOperationResult?> CopyFileAsync(
        string source, string dest,
        Func<FileConflict, Task<ConflictAction>>? conflictResolver,
        IProgress<FileOperationProgress>? progress,
        CopyState state,
        CancellationToken ct)
    {
        var createdNew = !File.Exists(dest);
        var isReplacing = false;
        if (!createdNew)
        {
            var action = await ResolveConflictAsync(source, dest, conflictResolver);
            switch (action)
            {
                case ConflictAction.Skip:
                    state.Skipped++;
                    return null;
                case ConflictAction.Cancel: return FileOperationResult.CancelledResult(state.Completed, state.Skipped);
                case ConflictAction.Replace:
                    isReplacing = true;
                    createdNew = false;
                    break;
                case ConflictAction.RenameAutomatically:
                    dest = GetUniquePath(dest);
                    createdNew = true;
                    break;
            }
        }

        // Write to a staging file in the destination directory when replacing so
        // an IOException or cancellation never leaves a deleted or half-written target.
        var writePath = isReplacing
            ? Path.Combine(Path.GetDirectoryName(dest) ?? string.Empty, $".{Path.GetFileName(dest)}.nexus-tmp-{Guid.NewGuid():N}")
            : dest;

        try
        {
            await using (var sourceStream = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read, BufferSize, true))
            await using (var destStream = new FileStream(writePath, FileMode.Create, FileAccess.Write, FileShare.None, BufferSize, true))
            {
                var buffer = new byte[BufferSize];
                int read;
                while ((read = await sourceStream.ReadAsync(buffer, ct)) > 0)
                {
                    await destStream.WriteAsync(buffer.AsMemory(0, read), ct);
                    state.BytesProcessed += read;

                    // Throttled: report at most every ~100ms to keep the UI responsive.
                    if (state.ShouldReport())
                        ReportProgress(progress, FileOperationType.Copy, Path.GetFileName(source),
                            state.ItemsProcessed, state.TotalItems, state.BytesProcessed, state.TotalBytes, state);
                }

                // Flush the OS write cache before the stream is disposed so the file is fully
                // written to disk (prevents "incomplete" results on large files).
                await destStream.FlushAsync(ct);
            }

            // Timestamps are set after both streams are closed so the handle isn't locked.
            try
            {
                var fi = new FileInfo(source);
                File.SetCreationTime(writePath, fi.CreationTime);
                File.SetLastWriteTime(writePath, fi.LastWriteTime);
            }
            catch { /* timestamp preservation is best-effort */ }

            if (isReplacing)
                File.Move(writePath, dest, overwrite: true);

            CopyZoneIdentifier(source, dest);
            state.Completed.Add(new CompletedItem(source, dest, false, createdNew));
        }
        catch
        {
            // Remove the staging/partial file so a failed or cancelled copy leaves the original intact.
            TryDeleteFile(writePath);
            throw;
        }

        return null;
    }

    private static void CopyZoneIdentifier(string source, string dest)
    {
        if (!OperatingSystem.IsWindows()) return;
        try
        {
            var zoneSource = source + ":Zone.Identifier";
            if (File.Exists(zoneSource))
                File.Copy(zoneSource, dest + ":Zone.Identifier", overwrite: true);
        }
        catch { /* ADS propagation is best-effort */ }
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path))
                File.Delete(path);
        }
        catch
        {
            // Best effort cleanup — the file may be in use or already removed.
        }
    }

    private async Task<FileOperationResult?> CopyDirectoryAsync(
        string source, string dest,
        Func<FileConflict, Task<ConflictAction>>? conflictResolver,
        IProgress<FileOperationProgress>? progress,
        CopyState state,
        CancellationToken ct)
    {
        var sourceInfo = new DirectoryInfo(source);
        if (sourceInfo.Attributes.HasFlag(FileAttributes.ReparsePoint))
        {
            if (sourceInfo.LinkTarget is { Length: > 0 } target && !Directory.Exists(dest))
            {
                try
                {
                    Directory.CreateSymbolicLink(dest, target);
                    state.Completed.Add(new CompletedItem(source, dest, true, true));
                    return null;
                }
                catch
                {
                    // Fall through to mark as skipped when symlink creation isn't permitted.
                }
            }

            state.Skipped++;
            state.Errors.Add($"Skipped link '{sourceInfo.Name}'.");
            return null;
        }

        var createdNew = !Directory.Exists(dest);
        if (!createdNew)
        {
            var action = await ResolveConflictAsync(source, dest, conflictResolver);
            switch (action)
            {
                case ConflictAction.Skip:
                    state.Skipped++;
                    return null;
                case ConflictAction.Cancel: return FileOperationResult.CancelledResult(state.Completed, state.Skipped);
                case ConflictAction.Replace:
                    createdNew = false;
                    break; // merge into existing
                case ConflictAction.RenameAutomatically:
                    dest = GetUniquePath(dest);
                    createdNew = true;
                    break;
            }
        }

        Directory.CreateDirectory(dest);
        state.Completed.Add(new CompletedItem(source, dest, true, createdNew));

        foreach (var file in Directory.EnumerateFiles(source))
        {
            ct.ThrowIfCancellationRequested();
            var fileDest = Path.Combine(dest, Path.GetFileName(file));
            var result = await CopyFileAsync(file, fileDest, conflictResolver, progress, state, ct);
            if (result is not null) return result;
        }

        foreach (var dir in Directory.EnumerateDirectories(source))
        {
            ct.ThrowIfCancellationRequested();
            var dirDest = Path.Combine(dest, Path.GetFileName(dir));
            var result = await CopyDirectoryAsync(dir, dirDest, conflictResolver, progress, state, ct);
            if (result is not null) return result;
        }

        return null;
    }

    private sealed class CopyState
    {
        public long BytesProcessed;
        public long TotalBytes;
        public int ItemsProcessed;
        public int TotalItems;
        public int Skipped;
        public List<CompletedItem> Completed { get; } = [];
        public List<string> Errors { get; } = [];
        public System.Diagnostics.Stopwatch Stopwatch = System.Diagnostics.Stopwatch.StartNew();

        // Throttling: only surface a progress report every so often so multi-GB copies don't
        // flood the UI thread with hundreds of thousands of updates (which froze the UI).
        private long _lastReportMs = -1;
        public bool ShouldReport()
        {
            var now = Stopwatch.ElapsedMilliseconds;
            if (_lastReportMs < 0 || now - _lastReportMs >= ProgressThrottleMs)
            {
                _lastReportMs = now;
                return true;
            }
            return false;
        }
    }

    private const int ProgressThrottleMs = 100;

    private static string GetUniquePath(string path)
    {
        var dir = Path.GetDirectoryName(path) ?? string.Empty;
        var name = Path.GetFileNameWithoutExtension(path);
        var ext = Path.GetExtension(path);
        
        var counter = 1;
        var newPath = path;
        
        while (File.Exists(newPath) || Directory.Exists(newPath))
        {
            newPath = Path.Combine(dir, $"{name} ({counter}){ext}");
            counter++;
        }
        
        return newPath;
    }

    private static async Task<ConflictAction> ResolveConflictAsync(
        string source, string dest, Func<FileConflict, Task<ConflictAction>>? resolver)
    {
        if (resolver is null) return ConflictAction.RenameAutomatically;

        var conflict = new FileConflict
        {
            SourcePath = source,
            DestinationPath = dest,
            FileName = Path.GetFileName(dest),
            IsDirectory = Directory.Exists(source),
            SourceSize = File.Exists(source) ? new FileInfo(source).Length : null,
            DestinationSize = File.Exists(dest) ? new FileInfo(dest).Length : null,
            SourceModified = File.Exists(source) ? File.GetLastWriteTime(source) : null,
            DestinationModified = File.Exists(dest) ? File.GetLastWriteTime(dest) : null
        };

        return await resolver(conflict);
    }

    private static long CalculateTotalSize(IReadOnlyList<string> paths)
    {
        long total = 0;
        foreach (var path in paths)
        {
            try
            {
                if (File.Exists(path))
                    total += new FileInfo(path).Length;
                else if (Directory.Exists(path))
                    total += GetDirectorySize(path);
            }
            catch { /* skip inaccessible */ }
        }
        return total;
    }

    private static long GetDirectorySize(string path)
    {
        long size = 0;
        try
        {
            foreach (var file in Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories))
            {
                try { size += new FileInfo(file).Length; } catch { }
            }
        }
        catch { }
        return size;
    }

    private static readonly HashSet<string> ReservedDeviceNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"
    };

    private static bool IsProtectedOrInvalidPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || VirtualPaths.IsVirtual(path))
            return true;
        try
        {
            var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
            var root = Path.GetPathRoot(full);
            if (string.IsNullOrEmpty(root))
                return true;
            return string.Equals(full, Path.TrimEndingDirectorySeparator(root), StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return true;
        }
    }

    private static string Normalize(string path) =>
        Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));

    private static bool PathsEqual(string a, string b) =>
        string.Equals(Normalize(a), Normalize(b), StringComparison.OrdinalIgnoreCase);

    private static bool IsInsideItself(string source, string destinationDirectory) =>
        Directory.Exists(source)
        && (PathsEqual(source, destinationDirectory)
            || DragDropValidator.IsDescendant(Normalize(source), Normalize(destinationDirectory)));

    private static bool IsCrossVolume(string source, string dest)
    {
        return Path.GetPathRoot(source) != Path.GetPathRoot(dest);
    }

    private static void ReportProgress(IProgress<FileOperationProgress>? progress, FileOperationType type,
        string? item, int currentIndex, int totalItems, long bytesProcessed, long totalBytes, CopyState? state = null)
    {
        double bytesPerSecond = 0;
        TimeSpan? estimatedRemaining = null;

        if (state != null && bytesProcessed > 0 && state.Stopwatch.Elapsed.TotalSeconds > 0)
        {
            bytesPerSecond = bytesProcessed / state.Stopwatch.Elapsed.TotalSeconds;
            if (bytesPerSecond > 0 && totalBytes > bytesProcessed)
            {
                var secondsRemaining = (totalBytes - bytesProcessed) / bytesPerSecond;
                estimatedRemaining = TimeSpan.FromSeconds(secondsRemaining);
            }
        }

        progress?.Report(new FileOperationProgress
        {
            OperationType = type,
            CurrentItem = item,
            CurrentItemIndex = currentIndex,
            TotalItems = totalItems,
            BytesProcessed = bytesProcessed,
            TotalBytes = totalBytes,
            BytesPerSecond = bytesPerSecond,
            EstimatedRemaining = estimatedRemaining
        });
    }

    private static void ReportCompleted(IProgress<FileOperationProgress>? progress, FileOperationType type, int totalItems)
    {
        progress?.Report(new FileOperationProgress
        {
            OperationType = type,
            CurrentItemIndex = totalItems,
            TotalItems = totalItems,
            IsCompleted = true
        });
    }
}
