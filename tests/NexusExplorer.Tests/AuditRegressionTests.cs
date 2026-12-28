using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NexusExplorer.App.ViewModels;
using NexusExplorer.Core.Abstractions;
using NexusExplorer.Core.Models;
using NexusExplorer.Core.Services;
using NexusExplorer.Infrastructure.FileOperations;

namespace NexusExplorer.Tests;

/// <summary>Regresiones de AUDITORIA.md. Todas fallan en el commit b3433f5.</summary>
public sealed class AuditRegressionTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("nexus-audit-").FullName;
    private readonly FileOperationService _sut =
        new(new NoRecycleBin(), NullLogger<FileOperationService>.Instance);

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private string NewFile(string relative, string content = "data")
    {
        var path = Path.Combine(_root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
        return path;
    }

    private static Task<ConflictAction> Replace(FileConflict _) => Task.FromResult(ConflictAction.Replace);

    [Fact] // D-01
    public async Task Copy_IntoSameFolder_KeepsOriginal()
    {
        var file = NewFile("a.txt");
        await _sut.CopyAsync([file], _root, conflictResolver: Replace);
        Assert.True(File.Exists(file));
    }

    [Fact] // D-01
    public async Task Move_IntoSameFolder_KeepsOriginal()
    {
        var file = NewFile("a.txt");
        await _sut.MoveAsync([file], _root, conflictResolver: Replace);
        Assert.True(File.Exists(file));
    }

    [Fact] // D-02
    public async Task Move_MissingSource_DoesNotTouchDestination()
    {
        var existing = NewFile("dest/a.txt");
        var result = await _sut.MoveAsync(
            [Path.Combine(_root, "missing", "a.txt")], Path.Combine(_root, "dest"), conflictResolver: Replace);
        Assert.False(result.Success);
        Assert.True(File.Exists(existing));
    }

    [Fact] // D-03 (en Windows requiere modo desarrollador; si no, crear una junction con mklink /J)
    public async Task PermanentDelete_DoesNotFollowLinks()
    {
        var outside = NewFile("outside/important.txt");
        var folder = Directory.CreateDirectory(Path.Combine(_root, "folder")).FullName;
        var linkPath = Path.Combine(folder, "link");
        var targetDir = Path.GetDirectoryName(outside)!;
        try
        {
            Directory.CreateSymbolicLink(linkPath, targetDir);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            // Fallback to Windows junction when Developer Mode / SeCreateSymbolicLinkPrivilege is unavailable
            var psi = new System.Diagnostics.ProcessStartInfo("cmd.exe", $"/c mklink /J \"{linkPath}\" \"{targetDir}\"")
            {
                CreateNoWindow = true,
                UseShellExecute = false
            };
            using var proc = System.Diagnostics.Process.Start(psi)!;
            proc.WaitForExit();
            Assert.Equal(0, proc.ExitCode);
        }
        await _sut.DeleteAsync([folder], useRecycleBin: false);
        Assert.True(File.Exists(outside));
        Assert.False(Directory.Exists(folder));
    }

    [Fact] // D-10
    public async Task Copy_FolderIntoItsOwnChild_IsRejected()
    {
        NewFile("a/f.txt");
        var child = Directory.CreateDirectory(Path.Combine(_root, "a", "sub")).FullName;
        var result = await _sut.CopyAsync([Path.Combine(_root, "a")], child);
        Assert.False(result.Success);
        Assert.False(Directory.Exists(Path.Combine(child, "a")));
    }

    [Fact] // F-06
    public async Task Rename_CaseOnly_IsApplied()
    {
        var file = NewFile("foto.txt");
        await _sut.RenameAsync(file, "Foto.txt");
        Assert.Equal("Foto.txt", Path.GetFileName(Directory.GetFiles(_root).Single()));
    }

    [Fact] // F-01
    public void Clipboard_CopyAfterCut_ReplacesContent()
    {
        var clipboard = new ClipboardService();
        clipboard.SetCut(["A"]);
        clipboard.SetCopy(["B"]);
        Assert.Equal("B", string.Join(",", clipboard.Current!.Paths));
    }

    [Fact] // S-02
    public void Tab_RestoredHistory_KeepsOrder()
    {
        var tab = new TabItem("/a");
        tab.NavigateTo("/b");
        tab.NavigateTo("/c");
        tab.NavigateTo("/d");
        var restored = new TabItem("/d", null, tab.BackStackSnapshot, tab.ForwardStackSnapshot);
        Assert.Equal("/c", restored.GoBack());
    }

    [Fact] // D-08
    public async Task Delete_Move_Rename_RejectRootVirtualAndEmptyPaths()
    {
        Assert.False((await _sut.DeleteAsync([@"C:\"], useRecycleBin: false)).Success);
        Assert.False((await _sut.DeleteAsync([""], useRecycleBin: false)).Success);
        Assert.False((await _sut.DeleteAsync([VirtualPaths.ThisPC], useRecycleBin: false)).Success);
        Assert.False((await _sut.MoveAsync([@"C:\"], _root)).Success);
        Assert.False((await _sut.RenameAsync(@"C:\", "Renamed")).Success);
        Assert.False((await _sut.RenameAsync("", "Renamed")).Success);
        Assert.False((await _sut.RenameAsync(VirtualPaths.ThisPC, "Renamed")).Success);
    }

    [Fact] // D-09
    public async Task DeleteDialog_SnapshotsPathsAndMode_IgnoresSubsequentChanges()
    {
        var opManager = new Mock<IFileOperationManager>();
        opManager.Setup(m => m.DeleteAsync(
                It.IsAny<IReadOnlyList<string>>(),
                It.IsAny<bool>(),
                It.IsAny<string>()))
            .ReturnsAsync(FileOperationResult.Ok(1));

        var vm = CreateViewModel(opManager.Object);
        vm.ActivePane.CurrentPath = _root;
        var itemA = new FileSystemItem { Path = Path.Combine(_root, "a.txt"), Name = "a.txt", Type = FileSystemItemType.File };
        var itemB = new FileSystemItem { Path = Path.Combine(_root, "b.txt"), Name = "b.txt", Type = FileSystemItemType.File };
        vm.Items.Add(itemA);
        vm.Items.Add(itemB);
        vm.SelectedItems.Add(itemA);

        await vm.PermanentDeleteSelectedCommand.ExecuteAsync(null);
        Assert.True(vm.IsDeleteConfirmationVisible);

        // Mutate selection and attempt to trigger regular Delete while confirmation is open
        vm.SelectedItems.Clear();
        vm.SelectedItems.Add(itemB);
        await vm.DeleteSelectedCommand.ExecuteAsync(null);

        await vm.ConfirmDeleteCommand.ExecuteAsync(null);

        opManager.Verify(m => m.DeleteAsync(
            It.Is<IReadOnlyList<string>>(p => p.Count == 1 && p[0] == itemA.Path),
            false,
            It.IsAny<string>()), Times.Once);
    }

    [Fact] // D-07
    public async Task RecycleBin_PermanentDelete_DoesNotTouchLiveFile_AndDisablesMutations()
    {
        var liveFile = NewFile("live.txt", "important content");
        var opManager = new Mock<IFileOperationManager>();
        var binQuery = new Mock<IRecycleBinQueryService>();
        binQuery.Setup(q => q.IsSupported).Returns(true);
        binQuery.Setup(q => q.EnumerateAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([new RecycleBinEntry { Name = "live.txt", OriginalPath = liveFile, IsDirectory = false, Size = 17 }]);
        binQuery.Setup(q => q.DeleteAsync(liveFile, It.IsAny<CancellationToken>())).ReturnsAsync(true);

        var vm = CreateViewModel(opManager.Object, binQuery.Object);
        vm.CurrentPath = VirtualPaths.RecycleBin;
        var recycledItem = new FileSystemItem
        {
            Name = "live.txt",
            Path = liveFile,
            RecycleBinId = liveFile,
            Type = FileSystemItemType.File
        };
        vm.Items.Add(recycledItem);
        vm.SelectedItems.Add(recycledItem);

        Assert.False(vm.CutSelectedCommand.CanExecute(null));
        Assert.False(vm.StartRenameCommand.CanExecute(null));
        Assert.False(vm.DuplicateSelectedCommand.CanExecute(null));
        Assert.False(vm.CompressSelectedCommand.CanExecute(null));
        Assert.False(vm.ShowMoveToCommand.CanExecute(null));

        await vm.PermanentDeleteSelectedCommand.ExecuteAsync(null);
        await vm.ConfirmDeleteCommand.ExecuteAsync(null);

        Assert.True(File.Exists(liveFile));
        opManager.Verify(m => m.DeleteAsync(It.IsAny<IReadOnlyList<string>>(), It.IsAny<bool>(), It.IsAny<string>()), Times.Never);
        binQuery.Verify(q => q.DeleteAsync(liveFile, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact] // D-04
    public async Task CopyAsync_DefaultConflictResolver_RenamesInsteadOfOverwriting()
    {
        var src = NewFile("src/a.txt", "new");
        var existing = NewFile("dest/a.txt", "old");
        var destDir = Path.GetDirectoryName(existing)!;

        var result = await _sut.CopyAsync([src], destDir);

        Assert.True(result.Success);
        Assert.Equal("old", File.ReadAllText(existing));
        Assert.True(File.Exists(Path.Combine(destDir, "a (1).txt")));
    }

    [Fact] // D-05 (Skip)
    public async Task CopyAsync_Skip_RecordsZeroCompletedAndIncrementsSkipped()
    {
        var src = NewFile("src/a.txt", "new");
        var existing = NewFile("dest/a.txt", "old");
        var destDir = Path.GetDirectoryName(existing)!;

        var result = await _sut.CopyAsync([src], destDir, conflictResolver: _ => Task.FromResult(ConflictAction.Skip));

        Assert.True(result.Success);
        Assert.Equal(1, result.Skipped);
        Assert.Empty(result.Completed);
        Assert.Equal("old", File.ReadAllText(existing));
    }

    [Fact] // D-05 (Keep Both)
    public async Task UndoCopy_KeepBoth_DeletesNewCopyNotOriginal()
    {
        var src = NewFile("src/a.txt", "new");
        var existing = NewFile("dest/a.txt", "old");
        var destDir = Path.GetDirectoryName(existing)!;

        var result = await _sut.CopyAsync([src], destDir,
            conflictResolver: _ => Task.FromResult(ConflictAction.RenameAutomatically));

        Assert.Single(result.Completed);
        Assert.True(result.Completed[0].CreatedNew);
        var copyPath = result.Completed[0].Destination;
        Assert.NotEqual(existing, copyPath);

        var history = new OperationHistoryService(NullLogger<OperationHistoryService>.Instance);
        history.AddOperation(new UndoableOperation
        {
            Type = UndoOperationType.Copy,
            Description = "Copy a.txt",
            Entries = result.Completed.Where(c => c.CreatedNew)
                .Select(c => new UndoEntry { SourcePath = c.Source, DestinationPath = c.Destination, IsDirectory = c.IsDirectory, CreatedNew = c.CreatedNew })
                .ToList()
        });

        var undo = await history.UndoAsync();
        Assert.True(undo.Success);
        Assert.True(File.Exists(existing));
        Assert.False(File.Exists(copyPath));
    }

    [Fact] // D-05 (Folder merge)
    public async Task UndoCopy_FolderMerge_KeepsPreexistingFiles()
    {
        var srcFile = NewFile("src/dir/new.txt", "new");
        var preexisting = NewFile("dest/dir/old.txt", "old");
        var srcDir = Path.Combine(_root, "src", "dir");
        var destParent = Path.Combine(_root, "dest");

        var result = await _sut.CopyAsync([srcDir], destParent, conflictResolver: Replace);
        Assert.True(result.Success);
        Assert.True(File.Exists(Path.Combine(_root, "dest", "dir", "new.txt")));

        var history = new OperationHistoryService(NullLogger<OperationHistoryService>.Instance);
        history.AddOperation(new UndoableOperation
        {
            Type = UndoOperationType.Copy,
            Description = "Copy dir",
            Entries = result.Completed.Where(c => c.CreatedNew)
                .Select(c => new UndoEntry { SourcePath = c.Source, DestinationPath = c.Destination, IsDirectory = c.IsDirectory, CreatedNew = c.CreatedNew })
                .ToList()
        });

        await history.UndoAsync();
        Assert.True(File.Exists(preexisting));
        Assert.False(File.Exists(Path.Combine(_root, "dest", "dir", "new.txt")));
    }

    [Fact] // D-05 (Navigation during copy)
    public async Task Paste_WhenUserNavigatesDuringCopy_UsesCapturedDestination()
    {
        var src = NewFile("src/a.txt", "data");
        var folderA = Directory.CreateDirectory(Path.Combine(_root, "folderA")).FullName;
        var folderB = Directory.CreateDirectory(Path.Combine(_root, "folderB")).FullName;

        var tcs = new TaskCompletionSource<FileOperationResult>();
        var opManager = new Mock<IFileOperationManager>();
        var history = new Mock<IOperationHistoryService>();
        var clipboard = new ClipboardService();
        clipboard.SetCopy([src]);

        UndoableOperation? recorded = null;
        history.Setup(h => h.AddOperation(It.IsAny<UndoableOperation>()))
            .Callback<UndoableOperation>(op => recorded = op);

        var vm = CreateViewModel(opManager.Object, clipboardService: clipboard, historyService: history.Object);
        vm.CurrentPath = folderA;

        opManager.Setup(m => m.CopyAsync(
                It.IsAny<IReadOnlyList<string>>(),
                folderA,
                It.IsAny<string>(),
                It.IsAny<Func<FileConflict, Task<ConflictAction>>?>()))
            .Returns(tcs.Task);

        var pasteTask = vm.PasteCommand.ExecuteAsync(null);
        vm.CurrentPath = folderB; // user navigates while copy is in progress
        tcs.SetResult(FileOperationResult.Ok(1, [new CompletedItem(src, Path.Combine(folderA, "a.txt"), false, true)]));
        await pasteTask;

        Assert.NotNull(recorded);
        Assert.Equal(Path.Combine(folderA, "a.txt"), recorded!.Entries[0].DestinationPath);
    }

    [Fact] // D-06
    public async Task UndoCreateFile_WhenModifiedAfterCreation_IsRejected()
    {
        var file = NewFile("notas.txt", "");
        var history = new OperationHistoryService(NullLogger<OperationHistoryService>.Instance);
        history.AddOperation(new UndoableOperation
        {
            Type = UndoOperationType.CreateFile,
            Description = "Create 'notas.txt'",
            Entries = [new UndoEntry { SourcePath = file, DestinationPath = file, IsDirectory = false }]
        });

        File.WriteAllText(file, "hours of important work");
        var undo = await history.UndoAsync();

        Assert.False(undo.Success);
        Assert.True(File.Exists(file));
        Assert.Equal("hours of important work", File.ReadAllText(file));
    }

    [Fact] // D-11 (Folder merge on Move + Replace)
    public async Task Move_FolderReplace_MergesInsteadOfDiscardingDestinationContents()
    {
        var srcFile = NewFile("src/dir/new.txt", "new");
        var onlyInDest = NewFile("dest/dir/onlyInDest.txt", "keep");
        var srcDir = Path.Combine(_root, "src", "dir");
        var destParent = Path.Combine(_root, "dest");

        var result = await _sut.MoveAsync([srcDir], destParent, conflictResolver: Replace);

        Assert.True(result.Success);
        Assert.True(File.Exists(Path.Combine(_root, "dest", "dir", "new.txt")));
        Assert.True(File.Exists(onlyInDest));
    }

    [Fact] // D-11 (Atomic Copy + Replace)
    public async Task Copy_Replace_WhenCopyFails_KeepsOriginalDestinationIntact()
    {
        var src = NewFile("src/a.txt", "new");
        var dest = NewFile("dest/a.txt", "original");
        var destDir = Path.GetDirectoryName(dest)!;

        // Lock source exclusively so CopyFileAsync fails with IOException when reading it
        using var lockStream = new FileStream(src, FileMode.Open, FileAccess.Read, FileShare.None);
        var result = await _sut.CopyAsync([src], destDir, conflictResolver: Replace);

        Assert.False(result.Success);
        Assert.True(File.Exists(dest));
        Assert.Equal("original", File.ReadAllText(dest));
        Assert.Empty(Directory.GetFiles(destDir, "*.nexus-tmp-*"));
    }

    [Fact] // D-12
    public void WindowsRecycleBin_IncludesWantNukeWarningFlag()
    {
        const int FOF_WANTNUKEWARNING = 0x4000;
        Assert.True((NexusExplorer.Platform.Windows.WindowsRecycleBinService.RecycleFlags & FOF_WANTNUKEWARNING) != 0);
    }

    [Fact] // F-07
    public async Task History_NonReversibleOrFailingEntry_DoesNotBlockEarlierUndo()
    {
        var file = NewFile("created.txt", "");
        var history = new OperationHistoryService(NullLogger<OperationHistoryService>.Instance);
        history.AddOperation(new UndoableOperation
        {
            Type = UndoOperationType.CreateFile,
            Description = "Create 'created.txt'",
            Entries = [new UndoEntry { SourcePath = file, DestinationPath = file, IsDirectory = false }]
        });

        // Non-reversible delete must not be stacked on top
        history.AddOperation(new UndoableOperation
        {
            Type = UndoOperationType.Delete,
            Description = "Delete something",
            Entries = [],
            IsReversible = false
        });

        Assert.True(history.CanUndo);
        var undo = await history.UndoAsync();
        Assert.True(undo.Success);
        Assert.False(File.Exists(file));
    }

    [Fact] // F-08
    public async Task DeleteAsync_PartialFailure_ReportsErrorsInResult()
    {
        var f1 = NewFile("ok.txt", "1");
        var f2 = NewFile("locked.txt", "2");
        using var lockStream = new FileStream(f2, FileMode.Open, FileAccess.Read, FileShare.None);

        var result = await _sut.DeleteAsync([f1, f2], useRecycleBin: false);

        Assert.True(result.Success);
        Assert.Equal(1, result.ItemsProcessed);
        Assert.Single(result.Errors);
    }

    [Fact] // S-05
    public async Task GetDrivesAsync_CompletesOffThreadWithoutThrowing()
    {
        var fs = new NexusExplorer.Infrastructure.FileSystem.FileSystemService(
            NullLogger<NexusExplorer.Infrastructure.FileSystem.FileSystemService>.Instance);
        var drives = await fs.GetDrivesAsync();
        Assert.NotNull(drives);
    }

    [Fact] // F-03
    public async Task FileSystemService_NonExistentFolder_ThrowsDirectoryNotFound()
    {
        var fs = new NexusExplorer.Infrastructure.FileSystem.FileSystemService(
            NullLogger<NexusExplorer.Infrastructure.FileSystem.FileSystemService>.Instance);
        await Assert.ThrowsAsync<DirectoryNotFoundException>(
            () => fs.GetItemsAsync(Path.Combine(_root, "does-not-exist")));
    }

    [Fact] // F-04
    public void LaunchArgsHelper_BareDriveLetter_NormalizesToRoot()
    {
        Assert.Equal(@"C:\", NexusExplorer.App.Helpers.LaunchArgsHelper.ResolveTargetDirectory(@"C:"""));
        Assert.Equal(@"C:\", NexusExplorer.App.Helpers.LaunchArgsHelper.NormalizeDrivePath("C:"));
    }

    [Fact] // F-06 (reserved names & trailing dot/space)
    public async Task RenameAsync_ReservedOrTrailingDot_IsRejected()
    {
        var file = NewFile("normal.txt");
        Assert.False((await _sut.RenameAsync(file, "CON")).Success);
        Assert.False((await _sut.RenameAsync(file, "nul.txt")).Success);
        Assert.False((await _sut.RenameAsync(file, "bad.")).Success);
        Assert.False((await _sut.RenameAsync(file, "bad ")).Success);
    }

    [Fact] // M-04
    public void TerminalPathHelper_VirtualPath_FallsBackToHome_AndDriveUsesDrivePath()
    {
        var fromThisPc = NexusExplorer.App.Helpers.TerminalPathHelper.GetTerminalWorkingDirectory(null, VirtualPaths.ThisPC);
        Assert.False(VirtualPaths.IsVirtual(fromThisPc ?? ""));

        var drive = new FileSystemItem { Name = "D:", Path = @"D:\", Type = FileSystemItemType.Drive };
        Assert.Equal(@"D:\", NexusExplorer.App.Helpers.TerminalPathHelper.GetTerminalWorkingDirectory(drive, VirtualPaths.ThisPC));
    }

    [Fact] // T-02
    public void RichTerminalBuffer_SplitEscapeSequenceAcrossChunks_IsParsedCleanly()
    {
        var buffer = new NexusExplorer.App.Terminal.RichTerminalBuffer(80, 24);
        buffer.Write("\x1b[31");
        buffer.Write("mhola");
        var plain = buffer.GetPlainText(0, 0, 0, 10, false, 0);
        Assert.StartsWith("hola", plain);
    }

    [Fact] // R-01
    public async Task Paste_WithSkip_DoesNotAddHistoryAndKeepsExistingFile()
    {
        var src = NewFile("src/a.txt", "new");
        var existing = NewFile("dest/a.txt", "old");
        var destDir = Path.GetDirectoryName(existing)!;

        var clipboard = new ClipboardService();
        clipboard.SetCopy([src]);
        var history = new OperationHistoryService(NullLogger<OperationHistoryService>.Instance);
        var opManager = new Mock<IFileOperationManager>();
        opManager.Setup(m => m.CopyAsync(
                It.IsAny<IReadOnlyList<string>>(),
                destDir,
                It.IsAny<string>(),
                It.IsAny<Func<FileConflict, Task<ConflictAction>>?>()))
            .Returns((IReadOnlyList<string> s, string d, string _, Func<FileConflict, Task<ConflictAction>>? r) =>
                _sut.CopyAsync(s, d, conflictResolver: _ => Task.FromResult(ConflictAction.Skip)));

        var vm = CreateViewModel(opManager.Object, clipboardService: clipboard, historyService: history);
        vm.CurrentPath = destDir;
        await vm.PasteCommand.ExecuteAsync(null);

        Assert.False(history.CanUndo);
        Assert.Equal("old", File.ReadAllText(existing));
    }

    [Fact] // R-02
    public async Task Move_EmptyDirIntoExistingDir_DoesNotRecordMergedDestination()
    {
        var srcDir = Directory.CreateDirectory(Path.Combine(_root, "src", "dir")).FullName;
        var onlyInDest = NewFile("dest/dir/keep.txt", "keep");
        var destParent = Path.Combine(_root, "dest");

        var result = await _sut.MoveAsync([srcDir], destParent, conflictResolver: Replace);

        Assert.True(result.Success);
        Assert.Empty(result.Completed);
        Assert.True(File.Exists(onlyInDest));
    }

    [Fact] // R-05
    public async Task CompressAsync_Pre1980Timestamp_Succeeds()
    {
        var file = NewFile("old.txt", "1970");
        File.SetLastWriteTime(file, new DateTime(1970, 1, 1));
        var cs = new CompressionService(NullLogger<CompressionService>.Instance);
        var result = await cs.CompressAsync([file]);
        Assert.True(result.Success);
    }

    [Fact] // R-06
    public async Task PreviewService_Utf16Bom_DecodesCorrectly()
    {
        var file = Path.Combine(_root, "utf16.txt");
        File.WriteAllText(file, "hola", System.Text.Encoding.Unicode);
        var ps = new NexusExplorer.Infrastructure.Preview.PreviewService(
            NullLogger<NexusExplorer.Infrastructure.Preview.PreviewService>.Instance);
        var item = new FileSystemItem { Name = "utf16.txt", Path = file, Type = FileSystemItemType.File, Size = 10 };
        var preview = await ps.GetPreviewAsync(item);
        Assert.Equal("hola", preview.TextContent);
    }

    [Fact] // R-08
    public async Task Copy_LinkDirectory_RecreatesOrCountsAsSkipped()
    {
        var target = Directory.CreateDirectory(Path.Combine(_root, "target")).FullName;
        var link = Path.Combine(_root, "src", "link");
        Directory.CreateDirectory(Path.GetDirectoryName(link)!);
        var psi = new System.Diagnostics.ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{target}\"")
        {
            CreateNoWindow = true,
            UseShellExecute = false
        };
        using var proc = System.Diagnostics.Process.Start(psi)!;
        proc.WaitForExit();

        var dest = Directory.CreateDirectory(Path.Combine(_root, "dest")).FullName;
        var result = await _sut.CopyAsync([link], dest);

        Assert.True(result.Success);
        Assert.True(result.Completed.Count == 1 || result.Skipped == 1);

        // Clean up junction before TempDir recursive Delete
        if (Directory.Exists(link)) Directory.Delete(link, false);
        var destLink = Path.Combine(dest, "link");
        if (Directory.Exists(destLink)) Directory.Delete(destLink, false);
    }

    [Fact] // D-11 (partial failure keeps Completed)
    public async Task Move_PartialFailure_IncludesAlreadyMovedInCompleted()
    {
        var f1 = NewFile("src/a.txt", "1");
        var f2 = NewFile("src/b.txt", "2");
        var missing = Path.Combine(_root, "src", "missing.txt");
        var dest = Directory.CreateDirectory(Path.Combine(_root, "dest")).FullName;

        var result = await _sut.MoveAsync([f1, f2, missing], dest);

        Assert.False(result.Success);
        Assert.Equal(2, result.Completed.Count);
    }

    [Fact] // R-07
    public void RichTerminalBuffer_StateMachine_CharByCharMatchesSingleBlock()
    {
        var longPath = @"C:\Users\Said\Projects\VeryLongFolderNameThatExceeds64CharactersEasily\Subfolder";
        var payload = $"\x1b(B\x1b]0;My Title\x1b\\\x1b]9;9;{longPath}\x07\x1b[31mhola";

        var single = new NexusExplorer.App.Terminal.RichTerminalBuffer(80, 24);
        string? singleCwd = null;
        single.WorkingDirectoryChanged += p => singleCwd = p;
        single.Write(payload);

        var charByChar = new NexusExplorer.App.Terminal.RichTerminalBuffer(80, 24);
        string? charCwd = null;
        charByChar.WorkingDirectoryChanged += p => charCwd = p;
        foreach (var ch in payload)
            charByChar.Write(ch.ToString());

        Assert.Equal("hola", single.GetPlainText(0, 0, 0, 10, false, 0));
        Assert.Equal(single.GetPlainText(0, 0, 0, 10, false, 0), charByChar.GetPlainText(0, 0, 0, 10, false, 0));
        Assert.Equal(longPath, singleCwd);
        Assert.Equal(longPath, charCwd);
    }

    [Fact] // V-01
    public void DuplicateTab_WithSingleTab_CreatesSecondTab()
    {
        var vm = CreateViewModel();
        Assert.Single(vm.Tabs);
        vm.DuplicateTabCommand.Execute(vm.Tabs[0].Id);
        Assert.Equal(2, vm.Tabs.Count);
    }

    [Fact] // V-02
    public async Task Move_CancelAtThirdConflict_KeepsFirstTwoInCompleted()
    {
        var f1 = NewFile("src/a.txt", "1");
        var f2 = NewFile("src/b.txt", "2");
        var f3 = NewFile("src/c.txt", "3");
        NewFile("dest/c.txt", "old");
        var dest = Path.Combine(_root, "dest");

        var result = await _sut.MoveAsync([f1, f2, f3], dest,
            conflictResolver: _ => Task.FromResult(ConflictAction.Cancel));

        Assert.True(result.Cancelled);
        Assert.Equal(2, result.Completed.Count);
    }

    [Fact] // V-03
    public async Task RecycleBin_DeleteConfirmation_ShowsDisplayNameNotBinId()
    {
        var vm = CreateViewModel();
        vm.CurrentPath = VirtualPaths.RecycleBin;
        var item = new FileSystemItem
        {
            Name = "informe.pdf",
            Path = @"C:\Docs\informe.pdf",
            RecycleBinId = @"C:\$Recycle.Bin\S-1-5-21\$R1A2B3.pdf",
            Type = FileSystemItemType.File
        };
        vm.Items.Add(item);
        vm.SelectedItems.Add(item);

        await vm.DeleteSelectedCommand.ExecuteAsync(null);

        Assert.Contains("informe.pdf", vm.DeleteConfirmationMessage);
        Assert.DoesNotContain("$R1A2B3", vm.DeleteConfirmationMessage);
    }

    [Fact] // V-05
    public void RichTerminalBuffer_CsiWithIntermediateBytes_IsIgnoredCleanly()
    {
        var buffer = new NexusExplorer.App.Terminal.RichTerminalBuffer(80, 24);
        buffer.Write("\x1b[!phola");
        Assert.StartsWith("hola", buffer.GetPlainText(0, 0, 0, 10, false, 0));
    }

    [Fact] // TERMINAR.md 3.1
    public void RichTerminalBuffer_AlternateScreen_SavesAndRestoresWithoutGrowingScrollback()
    {
        var buffer = new NexusExplorer.App.Terminal.RichTerminalBuffer(80, 4);
        buffer.Write("abc");
        var beforeScrollback = buffer.ScrollbackCount;

        buffer.Write("\x1b[?1049h");
        Assert.True(buffer.IsAlternateScreen);
        buffer.Write("xyz\r\n1\r\n2\r\n3\r\n4");
        Assert.Equal(beforeScrollback, buffer.ScrollbackCount);

        buffer.Write("\x1b[?1049l");
        Assert.False(buffer.IsAlternateScreen);
        Assert.Equal("abc", buffer.GetPlainText(0, 0, 0, 10, false, 0));
    }

    [Fact] // TERMINAR.md 3.2 & 3.3
    public void RichTerminalBuffer_CircularScrollbackAndPerLineTrim()
    {
        var buffer = new NexusExplorer.App.Terminal.RichTerminalBuffer(40, 3);
        for (int i = 1; i <= 10; i++)
            buffer.Write($"line {i}\r\n");

        Assert.True(buffer.ScrollbackCount >= 7);
        var text = buffer.GetPlainText(0, 0, 2, 39, false, 0);
        var lines = text.Split(Environment.NewLine);
        Assert.Equal(3, lines.Length);
        Assert.All(lines, l => Assert.Equal(l.TrimEnd(), l));
    }

    [Fact] // TERMINAR.md 3.4
    public void RichTerminalBuffer_256AndTrueColor_ResolveCorrectly()
    {
        var buffer = new NexusExplorer.App.Terminal.RichTerminalBuffer(80, 4);
        buffer.Write("\x1b[38;5;196mA\x1b[38;2;10;20;30mB");

        var row = buffer.GetScreenRow(0);
        var ctrl = new NexusExplorer.App.Terminal.TerminalControl();

        var color256 = ctrl.ResolveColor(row[0].ForegroundIndex, Avalonia.Media.Colors.White, false, true);
        var colorRgb = ctrl.ResolveColor(row[1].ForegroundIndex, Avalonia.Media.Colors.White, false, true);

        Assert.Equal(Avalonia.Media.Color.FromRgb(255, 0, 0), color256);
        Assert.Equal(Avalonia.Media.Color.FromRgb(10, 20, 30), colorRgb);
    }

    private static MainWindowViewModel CreateViewModel(
        IFileOperationManager? opManager = null,
        IRecycleBinQueryService? recycleBinQuery = null,
        IClipboardService? clipboardService = null,
        IOperationHistoryService? historyService = null)
    {
        var fileSystem = new Mock<IFileSystemService>();
        var platformService = new Mock<IPlatformService>();
        platformService.Setup(p => p.HomePath).Returns(Path.GetTempPath());
        platformService.Setup(p => p.GetQuickAccessFolders()).Returns(new List<NavigationItem>());
        fileSystem.Setup(f => f.GetDrivesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(new List<NavigationItem>());

        var sendTo = new Mock<ISendToService>();
        sendTo.Setup(s => s.GetTargets()).Returns(new List<SendToTarget>());

        return new MainWindowViewModel(
            fileSystem.Object,
            new TabService(),
            platformService.Object,
            Mock.Of<IPreviewService>(),
            Mock.Of<ITerminalSessionService>(),
            Mock.Of<IFileOperationService>(),
            clipboardService ?? Mock.Of<IClipboardService>(),
            Mock.Of<ISearchService>(),
            historyService ?? Mock.Of<IOperationHistoryService>(),
            Mock.Of<ICompressionService>(),
            sendTo.Object,
            Mock.Of<IFileWatcherService>(),
            Mock.Of<IStatePersistenceService>(),
            Mock.Of<IFolderColorService>(),
            Mock.Of<IFilePropertiesService>(),
            opManager ?? Mock.Of<IFileOperationManager>(),
            Mock.Of<IEditorService>(),
            Mock.Of<ITerminalDiscoveryService>(),
            Mock.Of<ITerminalLauncher>(),
            Mock.Of<IGlobalHotkeyService>(),
            recycleBinQuery: recycleBinQuery);
    }

    private sealed class NoRecycleBin : IRecycleBinService
    {
        public bool IsSupported => false;
        public Task<bool> RecycleAsync(string path, CancellationToken ct = default) => Task.FromResult(false);
    }
}
