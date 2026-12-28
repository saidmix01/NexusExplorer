using System.Collections.ObjectModel;
using System.Runtime.Versioning;
using NexusExplorer.App.Collections;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using NexusExplorer.App.Services;
using NexusExplorer.Core.Abstractions;
using NexusExplorer.Core.Models;
using NexusExplorer.Core.Models.Projects;

namespace NexusExplorer.App.ViewModels;

public partial class MainWindowViewModel
{
    // --- File operation commands ---

    [RelayCommand(CanExecute = nameof(CanModifyCurrentDirectory))]
    private void CopySelected()
    {
        var paths = GetSelectedPaths();
        if (paths.Count > 0)
        {
            _clipboardService.SetCopy(paths);
            StatusText = _clipboardService.Count == 1
                ? Resources.Strings.ClipboardItemSingle
                : Resources.Strings.Format(nameof(Resources.Strings.ClipboardItemsPluralFormat), _clipboardService.Count);
        }
    }

    [RelayCommand]
    private void ClearClipboard()
    {
        _clipboardService.Clear();
        StatusText = Resources.Strings.ClipboardCleared;
    }

    [RelayCommand]
    private void CopyPath()
    {
        var paths = GetSelectedPaths();
        if (paths.Count == 0) return;
        var text = string.Join(Environment.NewLine, paths);
        CopyTextToClipboardRequested?.Invoke(text);
        StatusText = paths.Count == 1
            ? Resources.Strings.PathCopied
            : Resources.Strings.Format(nameof(Resources.Strings.PathsCopiedPluralFormat), paths.Count);
    }

    /// <summary>
    /// Fired when CopyPath needs to set text on the system clipboard.
    /// The View subscribes to this to perform the actual clipboard write.
    /// </summary>
    public event Action<string>? CopyTextToClipboardRequested;

    // --- Compress command ---

    [RelayCommand(CanExecute = nameof(CanModifyCurrentDirectory))]
    private async Task CompressSelectedAsync()
    {
        var paths = GetSelectedPaths();
        if (paths.Count == 0) return;

        var title = paths.Count == 1
            ? $"Compressing '{Path.GetFileName(paths[0])}'"
            : $"Compressing {paths.Count} items";

        // Managed background operation (File Operation Center, survives tray, cancellable).
        var result = await _fileOperationManager.CompressAsync(paths, title);

        if (result.Success)
            StatusText = Resources.Strings.Format(nameof(Resources.Strings.ArchiveCreatedFormat), Path.GetFileName(result.ArchivePath));
        else if (!result.Cancelled && result.Error is not null)
            StatusText = result.Error;

        await RefreshCurrentDirectoryAsync();
    }

    [RelayCommand]
    private async Task ExtractSelectedAsync()
    {
        var paths = GetSelectedPaths();
        if (paths.Count == 0) return;

        // Only extract ZIP files
        var archivePath = paths.FirstOrDefault(p =>
            p.EndsWith(".zip", StringComparison.OrdinalIgnoreCase));
        if (archivePath is null)
        {
            StatusText = Resources.Strings.NoZipSelectedForExtraction;
            return;
        }

        var title = $"Extracting '{Path.GetFileName(archivePath)}'";

        // Suppress watcher refreshes during extraction to avoid list churn.
        using var _suppress = _fileWatcherService.Suppress();

        // Managed background operation (File Operation Center, survives tray, cancellable).
        var result = await _fileOperationManager.ExtractAsync(archivePath, null, title);

        if (result.Success)
            StatusText = Resources.Strings.Format(nameof(Resources.Strings.ExtractedToFormat), Path.GetFileName(result.ArchivePath));
        else if (!result.Cancelled && result.Error is not null)
            StatusText = result.Error;

        await RefreshCurrentDirectoryAsync();
    }

    // --- WinRAR integration ---

    public bool IsWinRarAvailable =>
        OperatingSystem.IsWindows() && NexusExplorer.Platform.Windows.WinRarService.IsAvailable;

    [RelayCommand]
    private void OpenWithWinRar()
    {
        if (!OperatingSystem.IsWindows()) return;
        var item = SelectedItem;
        if (item is null) return;
        NexusExplorer.Platform.Windows.WinRarService.OpenInWinRar(item.Path);
    }

    [RelayCommand]
    private void ExtractHereWithWinRar()
    {
        if (!OperatingSystem.IsWindows()) return;
        var item = SelectedItem;
        if (item is null) return;
        NexusExplorer.Platform.Windows.WinRarService.ExtractHere(item.Path);
        _ = RefreshCurrentDirectoryAsync();
    }

    [RelayCommand]
    private void ExtractToFolderWithWinRar()
    {
        if (!OperatingSystem.IsWindows()) return;
        var item = SelectedItem;
        if (item is null) return;
        NexusExplorer.Platform.Windows.WinRarService.ExtractToFolder(item.Path);
        _ = RefreshCurrentDirectoryAsync();
    }

    [RelayCommand]
    private void AddToArchiveWithWinRar()
    {
        if (!OperatingSystem.IsWindows()) return;
        var paths = GetSelectedPaths();
        if (paths.Count == 0) return;
        NexusExplorer.Platform.Windows.WinRarService.AddToArchiveDialog(paths);
    }

    // --- Move To / Copy To dialog ---

    [RelayCommand(CanExecute = nameof(CanModifyCurrentDirectory))]
    private void ShowMoveTo()
    {
        var paths = GetSelectedPaths();
        if (paths.Count == 0) return;
        _isMoveToModeCopy = false;
        MoveToDialogTitle = "Move To";
        MoveToCurrentPath = _platformService.HomePath;
        LoadMoveToItems(MoveToCurrentPath);
        IsMoveToDialogVisible = true;
    }

    [RelayCommand(CanExecute = nameof(CanModifyCurrentDirectory))]
    private void ShowCopyTo()
    {
        var paths = GetSelectedPaths();
        if (paths.Count == 0) return;
        _isMoveToModeCopy = true;
        MoveToDialogTitle = "Copy To";
        MoveToCurrentPath = _platformService.HomePath;
        LoadMoveToItems(MoveToCurrentPath);
        IsMoveToDialogVisible = true;
    }

    [RelayCommand]
    private void MoveToNavigate(string? path)
    {
        if (string.IsNullOrEmpty(path)) return;
        if (!Directory.Exists(path)) return;
        MoveToCurrentPath = path;
        LoadMoveToItems(path);
    }

    [RelayCommand]
    private void MoveToGoUp()
    {
        var parent = Path.GetDirectoryName(MoveToCurrentPath);
        if (!string.IsNullOrEmpty(parent) && Directory.Exists(parent))
        {
            MoveToCurrentPath = parent;
            LoadMoveToItems(parent);
        }
    }

    [RelayCommand]
    private async Task ConfirmMoveToAsync()
    {
        IsMoveToDialogVisible = false;
        var destination = MoveToCurrentPath;
        if (string.IsNullOrEmpty(destination) || !Directory.Exists(destination)) return;

        var paths = GetSelectedPaths();
        if (paths.Count == 0) return;

        // Use SendToService to perform the actual copy/move
        var title = _isMoveToModeCopy
            ? (paths.Count == 1 ? $"Copying '{Path.GetFileName(paths[0])}'" : $"Copying {paths.Count} items")
            : (paths.Count == 1 ? $"Moving '{Path.GetFileName(paths[0])}'" : $"Moving {paths.Count} items");

        ApplyConflictToAll = false;

        using var _suppress = _fileWatcherService.Suppress();
        var result = _isMoveToModeCopy
            ? await _fileOperationManager.CopyAsync(paths, destination, title, conflictResolver: CreateConflictResolver())
            : await _fileOperationManager.MoveAsync(paths, destination, title, conflictResolver: CreateConflictResolver());

        if (result.Completed.Count > 0)
        {
            var opType = _isMoveToModeCopy ? UndoOperationType.Copy : UndoOperationType.Move;
            var entries = result.Completed
                .Where(c => c.CreatedNew || opType == UndoOperationType.Move)
                .Select(c => new UndoEntry
                {
                    SourcePath = c.Source,
                    DestinationPath = c.Destination,
                    IsDirectory = c.IsDirectory,
                    CreatedNew = c.CreatedNew
                })
                .ToList();

            if (entries.Count > 0)
            {
                var desc = entries.Count == 1
                    ? $"{(_isMoveToModeCopy ? "Copy" : "Move")} '{Path.GetFileName(entries[0].SourcePath)}'"
                    : $"{(_isMoveToModeCopy ? "Copy" : "Move")} {entries.Count} items";

                var op = new UndoableOperation
                {
                    Type = opType,
                    Description = desc,
                    Entries = entries
                };
                _historyService.AddOperation(op);

                var destName = Path.GetFileName(destination);
                var toastMsg = _isMoveToModeCopy
                    ? (entries.Count == 1
                        ? Resources.Strings.Format(nameof(Resources.Strings.CopiedSingleToFormat), destName)
                        : Resources.Strings.Format(nameof(Resources.Strings.CopiedPluralToFormat), entries.Count, destName))
                    : (entries.Count == 1
                        ? Resources.Strings.Format(nameof(Resources.Strings.MovedSingleToFormat), destName)
                        : Resources.Strings.Format(nameof(Resources.Strings.MovedPluralToFormat), entries.Count, destName));
                Toast.Show(toastMsg, op.Id);
            }
        }

        if (result.Success)
        {
            await RefreshCurrentDirectoryAsync();
        }
        else if (result.Cancelled)
        {
            StatusText = _isMoveToModeCopy ? Resources.Strings.CopyCancelled : Resources.Strings.MoveCancelled;
        }
        else
        {
            Toast.Show(result.Error ?? (_isMoveToModeCopy ? Resources.Strings.CopyFailed : Resources.Strings.MoveFailed), isError: true);
        }
    }

    [RelayCommand]
    private void CancelMoveTo()
    {
        IsMoveToDialogVisible = false;
    }

    private void LoadMoveToItems(string path)
    {
        MoveToItems.Clear();
        try
        {
            var dirInfo = new DirectoryInfo(path);
            foreach (var dir in dirInfo.EnumerateDirectories().OrderBy(d => d.Name))
            {
                if ((dir.Attributes & FileAttributes.Hidden) != 0) continue;
                if ((dir.Attributes & FileAttributes.System) != 0) continue;
                MoveToItems.Add(new FileSystemItem
                {
                    Name = dir.Name,
                    Path = dir.FullName,
                    Type = FileSystemItemType.Directory,
                    LastModified = dir.LastWriteTime
                });
            }
        }
        catch
        {
            // Access denied or other error — show empty
        }
    }

    [RelayCommand(CanExecute = nameof(CanModifyCurrentDirectory))]
    private void CutSelected()
    {
        var paths = GetSelectedPaths();
        if (paths.Count > 0)
            _clipboardService.SetCut(paths);
    }

    [RelayCommand(CanExecute = nameof(CanModifyCurrentDirectory))]
    private async Task PasteAsync(FilePaneViewModel? targetPane = null)
    {
        if (!_clipboardService.HasContent || _clipboardService.Current is null) return;

        var destination = (targetPane ?? ActivePane).CurrentPath;
        if (string.IsNullOrWhiteSpace(destination) || VirtualPaths.IsVirtual(destination)) return;
        using var _suppress = _fileWatcherService.Suppress();
        var op = _clipboardService.Current;
        ApplyConflictToAll = false;

        var sourcePaths = op.Paths.ToList();
        var title = op.IsCut
            ? (sourcePaths.Count == 1 ? $"Moving '{Path.GetFileName(sourcePaths[0])}'" : $"Moving {sourcePaths.Count} items")
            : (sourcePaths.Count == 1 ? $"Copying '{Path.GetFileName(sourcePaths[0])}'" : $"Copying {sourcePaths.Count} items");

        FileOperationResult result;
        if (op.IsCut)
        {
            result = await _fileOperationManager.MoveAsync(sourcePaths, destination, title,
                conflictResolver: CreateConflictResolver());
        }
        else
        {
            result = await _fileOperationManager.CopyAsync(sourcePaths, destination, title,
                conflictResolver: CreateConflictResolver());
        }

        if (result.Success && op.IsCut) _clipboardService.Clear();

        // Record in undo history
        if (result.Completed.Count > 0)
        {
            var opType = op.IsCut ? UndoOperationType.Move : UndoOperationType.Copy;
            var entries = result.Completed
                    .Where(c => c.CreatedNew || opType == UndoOperationType.Move)
                    .Select(c => new UndoEntry
                    {
                        SourcePath = c.Source,
                        DestinationPath = c.Destination,
                        IsDirectory = c.IsDirectory,
                        CreatedNew = c.CreatedNew
                    }).ToList();

            if (entries.Count > 0)
            {
                var desc = entries.Count == 1
                    ? $"{(op.IsCut ? "Move" : "Copy")} '{Path.GetFileName(entries[0].SourcePath)}'"
                    : $"{(op.IsCut ? "Move" : "Copy")} {entries.Count} items";

                var undoOp = new UndoableOperation
                {
                    Type = opType,
                    Description = desc,
                    Entries = entries
                };
                _historyService.AddOperation(undoOp);

                var toastMsg = op.IsCut
                    ? (entries.Count == 1 ? Resources.Strings.ToastMovedSingle : Resources.Strings.Format(nameof(Resources.Strings.ToastMovedPluralFormat), entries.Count))
                    : (entries.Count == 1 ? Resources.Strings.ToastCopiedSingle : Resources.Strings.Format(nameof(Resources.Strings.ToastCopiedPluralFormat), entries.Count));
                Toast.Show(toastMsg, undoOp.Id);
            }
        }

        await RefreshCurrentDirectoryAsync();
        if (!result.Success && !result.Cancelled && result.Error is not null)
            Toast.Show(result.Error, isError: true);
        else if (result.Errors.Count > 0)
            Toast.Show(result.Errors[0], isError: true);
    }

    // --- Drag & Drop ---

    [ObservableProperty]
    private bool _isDragOver;

    [ObservableProperty]
    private string? _dropTargetPath;

    /// <summary>
    /// Executes a drop operation: moves (internal) or copies (external) source files to the destination.
    /// Reuses the same file operation infrastructure as Paste.
    /// </summary>
    public async Task ExecuteDropAsync(IReadOnlyList<string> sourcePaths, string destinationPath, DropEffect effect)
    {
        if (sourcePaths.Count == 0 || string.IsNullOrEmpty(destinationPath))
            return;

        using var _suppress = _fileWatcherService.Suppress();

        ApplyConflictToAll = false;

        var isCopy = effect == DropEffect.Copy;
        var title = isCopy
            ? (sourcePaths.Count == 1 ? $"Copying '{Path.GetFileName(sourcePaths[0])}'" : $"Copying {sourcePaths.Count} items")
            : (sourcePaths.Count == 1 ? $"Moving '{Path.GetFileName(sourcePaths[0])}'" : $"Moving {sourcePaths.Count} items");

        FileOperationResult result;
        if (isCopy)
        {
            result = await _fileOperationManager.CopyAsync(sourcePaths, destinationPath, title,
                conflictResolver: CreateConflictResolver());
        }
        else
        {
            result = await _fileOperationManager.MoveAsync(sourcePaths, destinationPath, title,
                conflictResolver: CreateConflictResolver());
        }

        // Record undo
        if (result.Completed.Count > 0)
        {
            var opType = isCopy ? UndoOperationType.Copy : UndoOperationType.Move;
            var entries = result.Completed
                    .Where(c => c.CreatedNew || opType == UndoOperationType.Move)
                    .Select(c => new UndoEntry
                    {
                        SourcePath = c.Source,
                        DestinationPath = c.Destination,
                        IsDirectory = c.IsDirectory,
                        CreatedNew = c.CreatedNew
                    }).ToList();

            if (entries.Count > 0)
            {
                var desc = entries.Count == 1
                    ? $"{(isCopy ? "Copy" : "Move")} '{Path.GetFileName(entries[0].SourcePath)}'"
                    : $"{(isCopy ? "Copy" : "Move")} {entries.Count} items";

                var undoOp = new UndoableOperation
                {
                    Type = opType,
                    Description = desc,
                    Entries = entries
                };
                _historyService.AddOperation(undoOp);

                var toastMsg = isCopy
                    ? (entries.Count == 1 ? Resources.Strings.ToastCopiedSingle : Resources.Strings.Format(nameof(Resources.Strings.ToastCopiedPluralFormat), entries.Count))
                    : (entries.Count == 1 ? Resources.Strings.ToastMovedSingle : Resources.Strings.Format(nameof(Resources.Strings.ToastMovedPluralFormat), entries.Count));
                Toast.Show(toastMsg, undoOp.Id);
            }
        }

        IsDragOver = false;
        DropTargetPath = null;

        if (!result.Success && !result.Cancelled && result.Error is not null)
            Toast.Show(result.Error, isError: true);
        else if (result.Errors.Count > 0)
            Toast.Show(result.Errors[0], isError: true);
            StatusText = result.Errors[0];
        
        // Refresh if the current path is the destination or the source
        LoadDirectory(CurrentPath);
    }

    /// <summary>
    /// Gets paths of currently selected items for starting a drag operation.
    /// If the specified item is not in the selection, selects it first.
    /// </summary>
    public IReadOnlyList<string> GetDragPaths(FileSystemItem? draggedItem)
    {
        if (IsRecycleBinView || draggedItem is null || draggedItem.IsGroupHeader)
            return [];

        // If the dragged item is already in the selection, drag the whole selection
        if (SelectedItems.Contains(draggedItem))
            return SelectedItems.Select(i => i.Path).ToList();

        // Otherwise, select just this item
        SelectedItem = draggedItem;
        return [draggedItem.Path];
    }

    [RelayCommand]
    private Task DeleteSelectedAsync(FilePaneViewModel? targetPane = null)
    {
        if (IsDeleteConfirmationVisible) return Task.CompletedTask;

        var pane = targetPane ?? ActivePane;
        if (pane.CurrentPath == VirtualPaths.RecycleBin)
        {
            var binIds = GetSelectedRecycleBinIds();
            if (binIds.Count == 0) return Task.CompletedTask;

            _pendingDelete = new PendingDelete(PendingDeleteMode.DeleteFromRecycleBin, binIds);
            DeleteConfirmationMessage = binIds.Count == 1
                ? Resources.Strings.Format(nameof(Resources.Strings.ConfirmDeletePermanentSingleFormat), (SelectedItems.FirstOrDefault() ?? SelectedItem)?.Name)
                : Resources.Strings.Format(nameof(Resources.Strings.ConfirmDeletePermanentPluralFormat), binIds.Count);
            IsDeleteConfirmationVisible = true;
            return Task.CompletedTask;
        }

        var paths = GetDeletableSelectedPaths(pane);
        if (paths.Count == 0) return Task.CompletedTask;

        _pendingDelete = new PendingDelete(PendingDeleteMode.Recycle, paths);
        DeleteConfirmationMessage = paths.Count == 1
            ? Resources.Strings.Format(nameof(Resources.Strings.ConfirmDeleteRecycleSingleFormat), Path.GetFileName(paths[0]))
            : Resources.Strings.Format(nameof(Resources.Strings.ConfirmDeleteRecyclePluralFormat), paths.Count);
        IsDeleteConfirmationVisible = true;
        return Task.CompletedTask;
    }

    [RelayCommand]
    private async Task ConfirmDeleteAsync()
    {
        var pending = _pendingDelete;
        _pendingDelete = null;
        IsDeleteConfirmationVisible = false;

        if (pending is null) return;

        if (pending.Mode == PendingDeleteMode.EmptyRecycleBin)
        {
            if (_recycleBinQuery is not null)
            {
                var ok = await _recycleBinQuery.EmptyAsync();
                StatusText = ok ? Resources.Strings.RecycleBinEmptied : Resources.Strings.RecycleBinEmptyFailed;
                if (ActivePane.CurrentPath == VirtualPaths.RecycleBin)
                    LoadDirectory(VirtualPaths.RecycleBin);
            }
            return;
        }

        if (pending.Mode == PendingDeleteMode.DeleteFromRecycleBin)
        {
            if (pending.Paths.Count == 0 || _recycleBinQuery is null) return;

            int removed = 0;
            foreach (var original in pending.Paths)
            {
                if (await _recycleBinQuery.DeleteAsync(original))
                    removed++;
            }
            StatusText = removed == 0
                ? Resources.Strings.NothingWasDeleted
                : removed == 1
                    ? Resources.Strings.PermanentlyDeletedSingle
                    : Resources.Strings.Format(nameof(Resources.Strings.PermanentlyDeletedPluralFormat), removed);

            if (ActivePane.CurrentPath == VirtualPaths.RecycleBin)
                LoadDirectory(VirtualPaths.RecycleBin);
            return;
        }

        var paths = pending.Paths;
        if (paths.Count == 0) return;

        using var _suppress = _fileWatcherService.Suppress();

        var useRecycleBin = pending.Mode == PendingDeleteMode.Recycle;
        var title = useRecycleBin
            ? (paths.Count == 1 ? $"Moving '{Path.GetFileName(paths[0])}' to Recycle Bin" : $"Moving {paths.Count} items to Recycle Bin")
            : (paths.Count == 1 ? $"Deleting '{Path.GetFileName(paths[0])}'" : $"Deleting {paths.Count} items");

        IReadOnlySet<string>? preExistingBinPaths = null;
        if (useRecycleBin && _recycleBinQuery is { IsSupported: true })
        {
            try
            {
                preExistingBinPaths = await Helpers.RecycleBinUndoTracker.CapturePreDeleteBinPathsAsync(
                    _recycleBinQuery, paths);
            }
            catch
            {
                // Best-effort snapshot; if it fails we simply skip Undo registration.
            }
        }

        try
        {
            var result = await _fileOperationManager.DeleteAsync(paths, useRecycleBin, title);

            if (result.Success && result.Errors.Count > 0)
            {
                Toast.Show(Resources.Strings.Format(nameof(Resources.Strings.DeletePartialErrorFormat), result.ItemsProcessed, result.Errors.Count, result.Errors[0]), isError: true);
            }
            else if (result.Cancelled)
                StatusText = Resources.Strings.DeleteCancelled;
            else if (!result.Success && result.Error is not null)
                Toast.Show(result.Error, isError: true);
            else if (result.Success)
            {
                if (useRecycleBin)
                {
                    var count = result.ItemsProcessed > 0 ? result.ItemsProcessed : paths.Count;
                    var toastMsg = count == 1
                        ? Resources.Strings.ToastMovedToRecycleBinSingle
                        : Resources.Strings.Format(nameof(Resources.Strings.ToastMovedToRecycleBinPluralFormat), count);
                    Toast.Show(toastMsg);

                    if (preExistingBinPaths is not null && _recycleBinQuery is { IsSupported: true })
                    {
                        var snapshot = preExistingBinPaths;
                        _ = Task.Run(async () =>
                        {
                            try
                            {
                                var op = await Helpers.RecycleBinUndoTracker.TrackAndRegisterAsync(
                                    _recycleBinQuery, _historyService, paths, snapshot);
                                if (op is not null)
                                {
                                    await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() =>
                                    {
                                        OnPropertyChanged(nameof(CanUndo));
                                        OnPropertyChanged(nameof(UndoDescription));
                                        Toast.AttachUndo(op.Id);
                                    });
                                }
                            }
                            catch
                            {
                                // Background tracking must never crash the app.
                            }
                        });
                    }
                }
                else
                {
                    var count = result.ItemsProcessed > 0 ? result.ItemsProcessed : paths.Count;
                    var toastMsg = count == 1
                        ? Resources.Strings.ToastDeletedPermanentlySingle
                        : Resources.Strings.Format(nameof(Resources.Strings.ToastDeletedPermanentlyPluralFormat), count);
                    Toast.Show(toastMsg);
                }
            }
        }
        finally
        {
            await RefreshCurrentDirectoryAsync();
        }
    }

    [RelayCommand]
    private void CancelDelete()
    {
        IsDeleteConfirmationVisible = false;
        _pendingDelete = null;
    }

    [RelayCommand]
    private Task PermanentDeleteSelectedAsync()
    {
        if (IsDeleteConfirmationVisible) return Task.CompletedTask;

        if (ActivePane.CurrentPath == VirtualPaths.RecycleBin)
            return DeleteSelectedAsync();

        var paths = GetDeletableSelectedPaths(ActivePane);
        if (paths.Count == 0) return Task.CompletedTask;

        _pendingDelete = new PendingDelete(PendingDeleteMode.Permanent, paths);
        DeleteConfirmationMessage = paths.Count == 1
            ? Resources.Strings.Format(nameof(Resources.Strings.ConfirmDeletePermanentSingleFormat), Path.GetFileName(paths[0]))
            : Resources.Strings.Format(nameof(Resources.Strings.ConfirmDeletePermanentPluralFormat), paths.Count);
        IsDeleteConfirmationVisible = true;
        return Task.CompletedTask;
    }

    /// <summary>True when the current view is the Recycle Bin (enables restore/empty actions).</summary>
    public bool IsRecycleBinView => CurrentPath == VirtualPaths.RecycleBin;

    /// <summary>True when file modification commands are allowed in the current view.</summary>
    public bool CanModifyCurrentDirectory => !IsRecycleBinView;

    /// <summary>
    /// Restores the selected Recycle Bin items to their original locations.
    /// Each selected item's Path is the original path (set by the loader).
    /// </summary>
    [RelayCommand]
    private async Task RestoreSelectedAsync()
    {
        if (_recycleBinQuery is null || CurrentPath != VirtualPaths.RecycleBin) return;

        var binIds = GetSelectedRecycleBinIds();
        if (binIds.Count == 0) return;

        int restored = 0;
        foreach (var id in binIds)
        {
            if (await _recycleBinQuery.RestoreAsync(id))
                restored++;
        }

        StatusText = restored == 0
            ? Resources.Strings.NothingWasRestored
            : restored == 1
                ? Resources.Strings.RestoredSingle
                : Resources.Strings.Format(nameof(Resources.Strings.RestoredPluralFormat), restored);

        LoadDirectory(VirtualPaths.RecycleBin);
    }

    /// <summary>Permanently empties the entire Recycle Bin (asks for confirmation via overlay).</summary>
    [RelayCommand]
    private void EmptyRecycleBin()
    {
        if (IsDeleteConfirmationVisible) return;

        _pendingDelete = new PendingDelete(PendingDeleteMode.EmptyRecycleBin, []);
        DeleteConfirmationMessage = Resources.Strings.ConfirmEmptyRecycleBin;
        IsDeleteConfirmationVisible = true;
    }

    private FileSystemItem? _renameTarget;

    [RelayCommand(CanExecute = nameof(CanModifyCurrentDirectory))]
    private void StartRename()
    {
        if (SelectedItem is null) return;
        _renameTarget = SelectedItem;
        RenameText = SelectedItem.Name;
        IsRenaming = true;
    }

    [RelayCommand]
    private async Task ConfirmRenameAsync()
    {
        var target = _renameTarget ?? SelectedItem;
        _renameTarget = null;
        if (!IsRenaming || target is null) return;
        IsRenaming = false;

        var newName = RenameText.Trim();
        if (string.IsNullOrEmpty(newName) || newName == target.Name) return;

        var oldPath = target.Path;
        var origExt = Path.GetExtension(oldPath);
        if ((string.Equals(origExt, ".lnk", StringComparison.OrdinalIgnoreCase)
             || string.Equals(origExt, ".url", StringComparison.OrdinalIgnoreCase))
            && !newName.EndsWith(origExt, StringComparison.OrdinalIgnoreCase))
        {
            newName += origExt;
        }

        var directory = Path.GetDirectoryName(oldPath) ?? "";
        var newPath = Path.Combine(directory, newName);
        var isDir = target.Type == Core.Models.FileSystemItemType.Directory;

        var result = await _fileOpService.RenameAsync(oldPath, newName);
        if (result.Success && !string.Equals(oldPath, newPath, StringComparison.Ordinal))
        {
            var op = new UndoableOperation
            {
                Type = UndoOperationType.Rename,
                Description = $"Rename '{Path.GetFileName(oldPath)}'",
                Entries = [new UndoEntry { SourcePath = oldPath, DestinationPath = newPath, IsDirectory = isDir }]
            };
            _historyService.AddOperation(op);
            await RefreshCurrentDirectoryAsync();
            Toast.Show(Resources.Strings.Format(nameof(Resources.Strings.ToastRenamedToFormat), newName), op.Id);
        }
        else if (result.Success)
        {
            await RefreshCurrentDirectoryAsync();
        }
        else if (result.Error is not null)
            Toast.Show(result.Error, isError: true);
    }

    [RelayCommand]
    private void CancelRename()
    {
        IsRenaming = false;
        _renameTarget = null;
    }
    private CancellationTokenSource _conflictCancelCts = new();

    [RelayCommand]
    private void ResolveConflict(string actionString)
    {
        if (Enum.TryParse<ConflictAction>(actionString, out var action))
        {
            _conflictTcs?.TrySetResult((action, ApplyConflictToAll));
            IsConflictResolutionVisible = false;
        }
    }

    private Func<FileConflict, Task<ConflictAction>> CreateConflictResolver()
    {
        ConflictAction? applyToAll = null;
        var ct = _conflictCancelCts.Token;
        return async conflict =>
        {
            if (applyToAll.HasValue)
                return applyToAll.Value;

            var (action, rememberAll) = await HandleConflictCoreAsync(conflict, ct);
            if (rememberAll)
                applyToAll = action;
            return action;
        };
    }

    private async Task<(ConflictAction Action, bool ApplyToAll)> HandleConflictCoreAsync(
        FileConflict conflict, CancellationToken ct)
    {
        try
        {
            await _conflictDialogLock.WaitAsync(ct);
        }
        catch (OperationCanceledException)
        {
            return (ConflictAction.Cancel, false);
        }

        try
        {
            var tcs = new TaskCompletionSource<(ConflictAction, bool)>(TaskCreationOptions.RunContinuationsAsynchronously);

            void ShowOnUi()
            {
                _conflictTcs = tcs;
                ApplyConflictToAll = false;
                ConflictMessage = conflict.IsDirectory
                    ? Resources.Strings.Format(nameof(Resources.Strings.ConflictFolderMessageFormat), conflict.FileName)
                    : Resources.Strings.Format(nameof(Resources.Strings.ConflictFileMessageFormat), conflict.FileName);
                if (conflict.IsDirectory)
                {
                    ConflictSourceInfo = Resources.Strings.FolderLabel;
                    ConflictDestinationInfo = Resources.Strings.FolderLabel;
                }
                else
                {
                    ConflictSourceInfo = $"{FormatSize(conflict.SourceSize)}\n{conflict.SourceModified:g}";
                    ConflictDestinationInfo = $"{FormatSize(conflict.DestinationSize)}\n{conflict.DestinationModified:g}";
                }
                IsConflictResolutionVisible = true;
            }

            if (Avalonia.Application.Current is not null && !Avalonia.Threading.Dispatcher.UIThread.CheckAccess())
                await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(ShowOnUi);
            else
                ShowOnUi();

            try
            {
                return await tcs.Task.WaitAsync(ct);
            }
            catch (OperationCanceledException)
            {
                if (Avalonia.Application.Current is not null && !Avalonia.Threading.Dispatcher.UIThread.CheckAccess())
                    await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => IsConflictResolutionVisible = false);
                else
                    IsConflictResolutionVisible = false;
                return (ConflictAction.Cancel, false);
            }
        }
        finally
        {
            _conflictDialogLock.Release();
        }
    }

    private static string FormatSize(long? bytes)
    {
        if (bytes is null) return "Unknown size";
        string[] suf = { "B", "KB", "MB", "GB", "TB" };
        if (bytes.Value == 0) return "0 B";
        var place = Convert.ToInt32(Math.Floor(Math.Log(bytes.Value, 1024)));
        var num = Math.Round(bytes.Value / Math.Pow(1024, place), 1);
        return $"{num} {suf[place]}";
    }

    private FilePaneViewModel? _createTargetPane;

    [RelayCommand]
    private void CreateFolder(FilePaneViewModel? targetPane = null)
    {
        _createTargetPane = targetPane ?? ActivePane;
        _isCreateDialogForFolder = true;
        CreateDialogTitle = "New Folder";
        CreateDialogName = "New Folder";
        CreateDialogError = string.Empty;
        IsCreateDialogVisible = true;
    }

    [RelayCommand]
    private void CreateFile(FilePaneViewModel? targetPane = null)
    {
        _createTargetPane = targetPane ?? ActivePane;
        _isCreateDialogForFolder = false;
        CreateDialogTitle = "New File";
        CreateDialogName = "New Text Document.txt";
        CreateDialogError = string.Empty;
        IsCreateDialogVisible = true;
    }

    [RelayCommand]
    private async Task ConfirmCreateAsync()
    {
        var name = CreateDialogName?.Trim();
        var pane = _createTargetPane ?? ActivePane;
        var targetDir = pane.CurrentPath;

        // Validation
        if (string.IsNullOrWhiteSpace(name))
        {
            CreateDialogError = "Name cannot be empty.";
            return;
        }

        var invalidChars = Path.GetInvalidFileNameChars();
        if (name.IndexOfAny(invalidChars) >= 0)
        {
            CreateDialogError = "Name contains invalid characters.";
            return;
        }

        var targetPath = Path.Combine(targetDir, name);
        if (Directory.Exists(targetPath) || File.Exists(targetPath))
        {
            CreateDialogError = _isCreateDialogForFolder
                ? "A folder with this name already exists."
                : "A file with this name already exists.";
            return;
        }

        IsCreateDialogVisible = false;

        if (_isCreateDialogForFolder)
        {
            var (result, createdPath) = await _fileOpService.CreateDirectoryAsync(targetDir, name);
            if (result.Success && createdPath is not null)
            {
                var op = new UndoableOperation
                {
                    Type = UndoOperationType.CreateFolder,
                    Description = $"Create folder '{name}'",
                    Entries = [new UndoEntry { SourcePath = createdPath, DestinationPath = createdPath, IsDirectory = true }]
                };
                _historyService.AddOperation(op);
                await RefreshCurrentDirectoryAsync();
                var newItem = Items.FirstOrDefault(i => i.Name == name);
                if (newItem is not null) SelectedItem = newItem;
                Toast.Show(Resources.Strings.Format(nameof(Resources.Strings.ToastCreatedFolderFormat), name), op.Id);
            }
            else if (result.Error is not null)
            {
                Toast.Show(result.Error, isError: true);
            }
        }
        else
        {
            var (result, createdPath) = await _fileOpService.CreateFileAsync(targetDir, name);
            if (result.Success && createdPath is not null)
            {
                var fi = File.Exists(createdPath) ? new FileInfo(createdPath) : null;
                var op = new UndoableOperation
                {
                    Type = UndoOperationType.CreateFile,
                    Description = $"Create '{name}'",
                    Entries = [new UndoEntry
                    {
                        SourcePath = createdPath,
                        DestinationPath = createdPath,
                        IsDirectory = false,
                        ExpectedSize = fi?.Length ?? 0,
                        ExpectedLastWriteUtc = fi?.LastWriteTimeUtc
                    }]
                };
                _historyService.AddOperation(op);
                await RefreshCurrentDirectoryAsync();
                var newItem = Items.FirstOrDefault(i => i.Name == name);
                if (newItem is not null) SelectedItem = newItem;
                Toast.Show(Resources.Strings.Format(nameof(Resources.Strings.ToastCreatedFileFormat), name), op.Id);
            }
            else if (result.Error is not null)
            {
                Toast.Show(result.Error, isError: true);
            }
        }
    }

    [RelayCommand]
    private void CancelCreate()
    {
        IsCreateDialogVisible = false;
        CreateDialogError = string.Empty;
    }

    // --- File Operation Center commands ---

    [RelayCommand]
    private void MinimizeFileOperationCenter() => IsFileOperationCenterVisible = false;

    [RelayCommand]
    private void ShowFileOperationCenter() => IsFileOperationCenterVisible = true;

    public void RequestCloseConfirmation()
    {
        CloseConfirmationMessage = Resources.Strings.CloseConfirmationRunningOp;
        IsCloseConfirmationVisible = true;
    }

    [RelayCommand]
    private void ContinueUsing() => IsCloseConfirmationVisible = false;

    /// <summary>
    /// Keeps the app open until the running operations finish, then exits automatically.
    /// The File Operation Center stays visible so the user can watch progress.
    /// </summary>
    [RelayCommand]
    private async Task WaitForOperation()
    {
        IsCloseConfirmationVisible = false;
        IsFileOperationCenterVisible = true;

        await _fileOperationManager.WaitForAllAsync();
        ApplicationExitRequested?.Invoke();
    }

    [RelayCommand]
    private async Task CancelAndExitAsync()
    {
        IsCloseConfirmationVisible = false;
        _conflictCancelCts.Cancel(); await _fileOperationManager.CancelAllAndWaitAsync();
        ApplicationExitRequested?.Invoke();
    }

    // --- Undo ---

    public bool CanUndo => _historyService?.CanUndo ?? false;
    public string? UndoDescription => _historyService?.UndoDescription;
    public bool CanRedo => _historyService?.CanRedo ?? false;
    public string? RedoDescription => _historyService?.RedoDescription;

    [RelayCommand]
    private async Task UndoAsync()
    {
        if (_historyService is null || !_historyService.CanUndo) return;

        var result = await _historyService.UndoAsync();
        await RefreshCurrentDirectoryAsync();
        if (result.Success)
        {
            StatusText = result.ItemsReverted == 1
                ? Resources.Strings.UndoneSingle
                : Resources.Strings.Format(nameof(Resources.Strings.UndonePluralFormat), result.ItemsReverted);
        }
        else if (result.Error is not null)
        {
            StatusText = result.Error;
        }
    }

    [RelayCommand]
    private async Task RedoAsync()
    {
        if (_historyService is null || !_historyService.CanRedo) return;

        var result = await _historyService.RedoAsync();
        if (result.Success)
        {
            await RefreshCurrentDirectoryAsync();
            StatusText = result.ItemsReverted == 1
                ? Resources.Strings.RedoneSingle
                : Resources.Strings.Format(nameof(Resources.Strings.RedonePluralFormat), result.ItemsReverted);
        }
        else if (result.Error is not null)
        {
            StatusText = result.Error;
        }
    }

    [RelayCommand(CanExecute = nameof(CanModifyCurrentDirectory))]
    private async Task DuplicateSelectedAsync()
    {
        var paths = GetDeletableSelectedPaths(ActivePane);
        if (paths.Count == 0 || string.IsNullOrEmpty(CurrentPath)) return;

        var destination = ActivePane.CurrentPath;
        if (string.IsNullOrWhiteSpace(destination) || VirtualPaths.IsVirtual(destination)) return;
        var title = paths.Count == 1
            ? $"Duplicating '{Path.GetFileName(paths[0])}'"
            : $"Duplicating {paths.Count} items";

        using var _suppress = _fileWatcherService.Suppress();
        var result = await _fileOperationManager.CopyAsync(
            paths, destination, title,
            conflictResolver: _ => Task.FromResult(ConflictAction.RenameAutomatically));

        if (result.Completed.Count > 0)
        {
            var entries = result.Completed
                .Where(c => c.CreatedNew)
                .Select(c => new UndoEntry
                {
                    SourcePath = c.Source,
                    DestinationPath = c.Destination,
                    IsDirectory = c.IsDirectory,
                    CreatedNew = true
                })
                .ToList();

            if (entries.Count > 0)
            {
                var op = new UndoableOperation
                {
                    Type = UndoOperationType.Copy,
                    Description = entries.Count == 1
                        ? $"Duplicate '{Path.GetFileName(entries[0].SourcePath)}'"
                        : $"Duplicate {entries.Count} items",
                    Entries = entries
                };
                _historyService.AddOperation(op);
                await RefreshCurrentDirectoryAsync();

                var toastMsg = paths.Count == 1
                    ? Resources.Strings.DuplicatedSingle
                    : Resources.Strings.Format(nameof(Resources.Strings.DuplicatedPluralFormat), paths.Count);
                Toast.Show(toastMsg, op.Id);
            }
            else
            {
                await RefreshCurrentDirectoryAsync();
            }
        }
        else if (!result.Success && !result.Cancelled && result.Error is not null)
        {
            Toast.Show(result.Error, isError: true);
        }
    }

    [RelayCommand]
    private void SetExtraLargeIconsView() => SetViewMode(ExplorerViewMode.ExtraLargeIcons);

    [RelayCommand]
    private void SetLargeIconsView() => SetViewMode(ExplorerViewMode.LargeIcons);

    [RelayCommand]
    private void SetMediumIconsView() => SetViewMode(ExplorerViewMode.MediumIcons);

    [RelayCommand]
    private void SetSmallIconsView() => SetViewMode(ExplorerViewMode.SmallIcons);

    [RelayCommand]
    private void SetListView() => SetViewMode(ExplorerViewMode.List);

    [RelayCommand]
    private void SetDetailsView() => SetViewMode(ExplorerViewMode.Details);

    private void SetViewMode(ExplorerViewMode mode)
    {
        // The List and Tiles toolbar entries were removed; coerce any legacy/List value
        // to Details so no view ever renders in the removed List mode.
        if (mode == ExplorerViewMode.List)
            mode = ExplorerViewMode.Details;

        ViewMode = mode;
        if (_tabService?.ActiveTab is not null)
            _tabService.ActiveTab.ViewMode = mode;

        // Selecting a content view (Icons/Details) implies the explorer-only layout:
        // leave Split/Terminal if we were in it.
        if (LayoutMode != LayoutMode.ExplorerOnly)
            _ = SetLayoutModeAsync(LayoutMode.ExplorerOnly);
    }

    [RelayCommand]
    private async Task OpenInTerminalAsync(FileSystemItem? item)
    {
        if (item is null) return;

        // Determine the target directory
        var targetPath = Helpers.TerminalPathHelper.GetTerminalWorkingDirectory(item, CurrentPath);
        if (targetPath is null) return;

        await OpenTerminalAtDirectoryAsync(targetPath);
    }

}
