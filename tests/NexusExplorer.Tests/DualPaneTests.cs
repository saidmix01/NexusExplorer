using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NexusExplorer.App.ViewModels;
using NexusExplorer.Core.Abstractions;
using NexusExplorer.Core.Models;
using NexusExplorer.Core.Services;
using NexusExplorer.Infrastructure.FileOperations;
using Xunit;

namespace NexusExplorer.Tests;

public sealed class DualPaneTests : IDisposable
{
    private readonly string _tempRoot;
    private readonly string _dirA;
    private readonly string _dirB;

    public DualPaneTests()
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), $"NexusDualPane_{Guid.NewGuid():N}");
        _dirA = Path.Combine(_tempRoot, "PaneA");
        _dirB = Path.Combine(_tempRoot, "PaneB");
        Directory.CreateDirectory(_dirA);
        Directory.CreateDirectory(_dirB);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempRoot))
                Directory.Delete(_tempRoot, recursive: true);
        }
        catch { }
    }

    private static FileOperationService CreateRealFileOpService()
        => new(Mock.Of<IRecycleBinService>(), NullLogger<FileOperationService>.Instance);

    private static MainWindowViewModel CreateViewModel(IFileOperationService? customFileOp = null)
    {
        var fileSystem = new Mock<IFileSystemService>();
        var tabService = new TabService();
        var platformService = new Mock<IPlatformService>();
        var sendToService = new Mock<ISendToService>();

        platformService.Setup(p => p.HomePath).Returns(Path.GetTempPath());
        platformService.Setup(p => p.GetQuickAccessFolders()).Returns(new List<NavigationItem>());
        fileSystem.Setup(f => f.GetDrivesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(new List<NavigationItem>());
        sendToService.Setup(s => s.GetTargets()).Returns(new List<SendToTarget>());

        var fileOp = customFileOp ?? CreateRealFileOpService();
        var fileOpManager = new FileOperationManager(fileOp, Mock.Of<ICompressionService>(), sendToService.Object);
        var history = new OperationHistoryService(NullLogger<OperationHistoryService>.Instance, Mock.Of<IRecycleBinService>());

        return new MainWindowViewModel(
            fileSystem.Object,
            tabService,
            platformService.Object,
            Mock.Of<IPreviewService>(),
            Mock.Of<ITerminalSessionService>(),
            fileOp,
            Mock.Of<IClipboardService>(),
            Mock.Of<ISearchService>(),
            history,
            Mock.Of<ICompressionService>(),
            sendToService.Object,
            Mock.Of<IFileWatcherService>(),
            Mock.Of<IStatePersistenceService>(),
            Mock.Of<IFolderColorService>(),
            Mock.Of<IFilePropertiesService>(),
            fileOpManager,
            Mock.Of<IEditorService>(),
            Mock.Of<ITerminalDiscoveryService>(),
            Mock.Of<ITerminalLauncher>(),
            Mock.Of<IGlobalHotkeyService>());
    }

    [Fact]
    public void SwitchActivePane_TogglesActiveFlagBetweenPanes()
    {
        var vm = CreateViewModel();
        vm.ToggleDualPaneCommand.Execute(null);

        Assert.True(vm.IsDualPane);
        Assert.Same(vm.PrimaryPane, vm.ActivePane);
        Assert.True(vm.PrimaryPane.IsActive);
        Assert.False(vm.SecondaryPane.IsActive);

        vm.SwitchActivePaneCommand.Execute(null);
        Assert.Same(vm.SecondaryPane, vm.ActivePane);
        Assert.False(vm.PrimaryPane.IsActive);
        Assert.True(vm.SecondaryPane.IsActive);

        vm.SwitchActivePaneCommand.Execute(null);
        Assert.Same(vm.PrimaryPane, vm.ActivePane);
    }

    [Fact]
    public async Task CopyMoveDeleteUndo_WorksFromBothPanes()
    {
        var vm = CreateViewModel();
        vm.ToggleDualPaneCommand.Execute(null);

        var file1 = Path.Combine(_dirA, "fromA.txt");
        var file2 = Path.Combine(_dirB, "fromB.txt");
        await File.WriteAllTextAsync(file1, "hello A");
        await File.WriteAllTextAsync(file2, "hello B");

        vm.PrimaryPane.CurrentPath = _dirA;
        vm.SecondaryPane.CurrentPath = _dirB;

        // 1. Copy Primary -> Secondary
        vm.PrimaryPane.SelectedItem = new FileSystemItem { Name = "fromA.txt", Path = file1, Type = FileSystemItemType.File };
        var copyResult = await vm.CopyBetweenPanesAsync(vm.PrimaryPane, vm.SecondaryPane);
        Assert.True(copyResult.Success);
        Assert.True(File.Exists(Path.Combine(_dirB, "fromA.txt")));

        // Undo copy
        await vm.UndoLastOperationAsync();
        Assert.False(File.Exists(Path.Combine(_dirB, "fromA.txt")));

        // 2. Move Secondary -> Primary
        vm.SecondaryPane.SelectedItem = new FileSystemItem { Name = "fromB.txt", Path = file2, Type = FileSystemItemType.File };
        var moveResult = await vm.MoveBetweenPanesAsync(vm.SecondaryPane, vm.PrimaryPane);
        Assert.True(moveResult.Success);
        Assert.False(File.Exists(file2));
        Assert.True(File.Exists(Path.Combine(_dirA, "fromB.txt")));

        // Undo move
        await vm.UndoLastOperationAsync();
        Assert.True(File.Exists(file2));
        Assert.False(File.Exists(Path.Combine(_dirA, "fromB.txt")));

        // 3. Delete in Primary
        vm.PrimaryPane.SelectedItem = new FileSystemItem { Name = "fromA.txt", Path = file1, Type = FileSystemItemType.File };
        var deleteResult = await vm.DeleteInPaneAsync(vm.PrimaryPane, permanent: true);
        Assert.True(deleteResult.Success);
        Assert.False(File.Exists(file1));
    }

    [Fact]
    public async Task MoveBetweenPanes_SameFolder_ReturnsFailureWithoutDataLoss()
    {
        var vm = CreateViewModel();
        vm.ToggleDualPaneCommand.Execute(null);

        var file = Path.Combine(_dirA, "same.txt");
        await File.WriteAllTextAsync(file, "keep me");

        vm.PrimaryPane.CurrentPath = _dirA;
        vm.SecondaryPane.CurrentPath = _dirA;
        vm.PrimaryPane.SelectedItem = new FileSystemItem { Name = "same.txt", Path = file, Type = FileSystemItemType.File };

        var result = await vm.MoveBetweenPanesAsync(vm.PrimaryPane, vm.SecondaryPane);
        Assert.False(result.Success);
        Assert.True(File.Exists(file));
    }

    [Fact]
    public async Task ClosingSecondaryPaneDuringCopy_StillCompletesToCapturedDestination()
    {
        var tcs = new TaskCompletionSource<bool>();
        var delayedOp = new DelayedCopyFileOpService(CreateRealFileOpService(), tcs.Task);
        var vm = CreateViewModel(delayedOp);

        vm.ToggleDualPaneCommand.Execute(null);
        var file = Path.Combine(_dirA, "doc.txt");
        await File.WriteAllTextAsync(file, "content");

        vm.PrimaryPane.CurrentPath = _dirA;
        vm.SecondaryPane.CurrentPath = _dirB;
        vm.PrimaryPane.SelectedItem = new FileSystemItem { Name = "doc.txt", Path = file, Type = FileSystemItemType.File };

        var copyTask = vm.CopyBetweenPanesAsync(vm.PrimaryPane, vm.SecondaryPane);

        // Close secondary pane while copy is in progress
        vm.ToggleDualPaneCommand.Execute(null);
        Assert.False(vm.IsDualPane);

        tcs.SetResult(true);
        var result = await copyTask;

        Assert.True(result.Success);
        Assert.Equal(_dirB, delayedOp.CapturedDestination);
        Assert.True(File.Exists(Path.Combine(_dirB, "doc.txt")));
    }

    [Fact]
    public async Task DeleteSelectedCommand_WithRightPaneActive_TargetsOnlyRightPaneSelection()
    {
        var vm = CreateViewModel();
        vm.ToggleDualPaneCommand.Execute(null);

        var fileA = Path.Combine(_dirA, "leftA.txt");
        var fileB = Path.Combine(_dirB, "rightB.txt");
        await File.WriteAllTextAsync(fileA, "A");
        await File.WriteAllTextAsync(fileB, "B");

        vm.PrimaryPane.CurrentPath = _dirA;
        vm.SecondaryPane.CurrentPath = _dirB;
        vm.PrimaryPane.SelectedItem = new FileSystemItem { Name = "leftA.txt", Path = fileA, Type = FileSystemItemType.File };
        vm.SecondaryPane.SelectedItem = new FileSystemItem { Name = "rightB.txt", Path = fileB, Type = FileSystemItemType.File };

        vm.SetActivePane(vm.SecondaryPane);
        await vm.DeleteSelectedCommand.ExecuteAsync(null);

        Assert.True(vm.IsDeleteConfirmationVisible);
        Assert.Contains("rightB.txt", vm.DeleteConfirmationMessage);
        Assert.DoesNotContain("leftA.txt", vm.DeleteConfirmationMessage);
    }

    [Fact]
    public async Task DeleteSelectedCommand_RightPaneActiveWithNoSelection_DoesNothing()
    {
        var vm = CreateViewModel();
        vm.ToggleDualPaneCommand.Execute(null);

        var fileA = Path.Combine(_dirA, "leftA.txt");
        await File.WriteAllTextAsync(fileA, "A");

        vm.PrimaryPane.CurrentPath = _dirA;
        vm.SecondaryPane.CurrentPath = _dirB;
        vm.PrimaryPane.SelectedItem = new FileSystemItem { Name = "leftA.txt", Path = fileA, Type = FileSystemItemType.File };
        vm.SecondaryPane.SelectedItem = null;
        vm.SecondaryPane.SelectedItems.Clear();

        vm.SetActivePane(vm.SecondaryPane);
        await vm.DeleteSelectedCommand.ExecuteAsync(null);

        Assert.False(vm.IsDeleteConfirmationVisible);
    }

    [Fact]
    public async Task CreateFolderCommand_ActsInActivePane()
    {
        var vm = CreateViewModel();
        vm.ToggleDualPaneCommand.Execute(null);

        vm.PrimaryPane.CurrentPath = _dirA;
        vm.SecondaryPane.CurrentPath = _dirB;
        vm.SetActivePane(vm.SecondaryPane);

        vm.CreateFolderCommand.Execute(null);
        vm.CreateDialogName = "CreatedInRight";
        await vm.ConfirmCreateCommand.ExecuteAsync(null);

        Assert.True(Directory.Exists(Path.Combine(_dirB, "CreatedInRight")));
        Assert.False(Directory.Exists(Path.Combine(_dirA, "CreatedInRight")));
    }

    [Fact]
    public async Task LoadPaneDirectoryAsync_SilentRefreshWithMultiSelection_DoesNotThrowAndPreservesOtherPane()
    {
        var vm = CreateViewModel();
        vm.ToggleDualPaneCommand.Execute(null);

        var item1 = new FileSystemItem { Name = "one.txt", Path = Path.Combine(_dirB, "one.txt"), Type = FileSystemItemType.File };
        var item2 = new FileSystemItem { Name = "two.txt", Path = Path.Combine(_dirB, "two.txt"), Type = FileSystemItemType.File };
        vm.SecondaryPane.CurrentPath = _dirB;
        vm.SecondaryPane.Items.AddRange([item1, item2]);
        vm.SecondaryPane.SelectedItems.Add(item1);
        vm.SecondaryPane.SelectedItems.Add(item2);

        // Silent refresh on SecondaryPane with multi-selection must not throw
        await vm.LoadPaneDirectoryAsync(vm.SecondaryPane, _dirB, silent: true);

        // PrimaryPane items stay untouched
        Assert.Empty(vm.PrimaryPane.Items);
    }

    private sealed class DelayedCopyFileOpService : IFileOperationService
    {
        private readonly IFileOperationService _inner;
        private readonly Task _gate;
        public string? CapturedDestination { get; private set; }

        public DelayedCopyFileOpService(IFileOperationService inner, Task gate)
        {
            _inner = inner;
            _gate = gate;
        }

        public async Task<FileOperationResult> CopyAsync(
            IReadOnlyList<string> sourcePaths,
            string destinationDirectory,
            IProgress<FileOperationProgress>? progress = null,
            Func<FileConflict, Task<ConflictAction>>? conflictResolver = null,
            CancellationToken cancellationToken = default)
        {
            CapturedDestination = destinationDirectory;
            await _gate;
            return await _inner.CopyAsync(sourcePaths, destinationDirectory, progress, conflictResolver, cancellationToken);
        }

        public Task<FileOperationResult> MoveAsync(
            IReadOnlyList<string> sourcePaths,
            string destinationDirectory,
            IProgress<FileOperationProgress>? progress = null,
            Func<FileConflict, Task<ConflictAction>>? conflictResolver = null,
            CancellationToken cancellationToken = default)
            => _inner.MoveAsync(sourcePaths, destinationDirectory, progress, conflictResolver, cancellationToken);

        public Task<FileOperationResult> DeleteAsync(
            IReadOnlyList<string> paths,
            bool permanent = false,
            IProgress<FileOperationProgress>? progress = null,
            CancellationToken cancellationToken = default)
            => _inner.DeleteAsync(paths, permanent, progress, cancellationToken);

        public Task<FileOperationResult> RenameAsync(string path, string newName, CancellationToken cancellationToken = default)
            => _inner.RenameAsync(path, newName, cancellationToken);

        public Task<(FileOperationResult Result, string? CreatedPath)> CreateDirectoryAsync(string parentPath, string? name = null, CancellationToken cancellationToken = default)
            => _inner.CreateDirectoryAsync(parentPath, name, cancellationToken);

        public Task<(FileOperationResult Result, string? CreatedPath)> CreateFileAsync(string parentPath, string name, bool overwrite = false, CancellationToken cancellationToken = default)
            => _inner.CreateFileAsync(parentPath, name, overwrite, cancellationToken);

        public Task<(FileOperationResult Result, string? CreatedPath)> CreateFromDefinitionAsync(string parentPath, NewItemDefinition definition, CancellationToken cancellationToken = default)
            => _inner.CreateFromDefinitionAsync(parentPath, definition, cancellationToken);
    }
}
