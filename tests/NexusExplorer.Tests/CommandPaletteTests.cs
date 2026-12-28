using Moq;
using NexusExplorer.App.Helpers;
using NexusExplorer.App.ViewModels;
using NexusExplorer.Core.Abstractions;
using NexusExplorer.Core.Models;
using NexusExplorer.Core.Services;

namespace NexusExplorer.Tests;

public class CommandPaletteTests
{
    private static MainWindowViewModel CreateVm(IOperationHistoryService? history = null)
    {
        var fileSystem = new Mock<IFileSystemService>();
        var platformService = new Mock<IPlatformService>();
        platformService.Setup(p => p.HomePath).Returns(Path.GetTempPath());
        platformService.Setup(p => p.GetQuickAccessFolders()).Returns([]);
        fileSystem.Setup(f => f.GetDrivesAsync(It.IsAny<CancellationToken>())).ReturnsAsync([]);

        var sendTo = new Mock<ISendToService>();
        sendTo.Setup(s => s.GetTargets()).Returns([]);

        return new MainWindowViewModel(
            fileSystem.Object,
            new TabService(),
            platformService.Object,
            Mock.Of<IPreviewService>(),
            Mock.Of<ITerminalSessionService>(),
            Mock.Of<IFileOperationService>(),
            Mock.Of<IClipboardService>(),
            Mock.Of<ISearchService>(),
            history ?? Mock.Of<IOperationHistoryService>(),
            Mock.Of<ICompressionService>(),
            sendTo.Object,
            Mock.Of<IFileWatcherService>(),
            Mock.Of<IStatePersistenceService>(),
            Mock.Of<IFolderColorService>(),
            Mock.Of<IFilePropertiesService>(),
            Mock.Of<IFileOperationManager>(),
            Mock.Of<IEditorService>(),
            Mock.Of<ITerminalDiscoveryService>(),
            Mock.Of<ITerminalLauncher>(),
            Mock.Of<IGlobalHotkeyService>());
    }

    [Fact]
    public void Registry_AllCommandIdsAreUnique_AndExcludesDestructivePermanentActions()
    {
        var vm = CreateVm();
        var commands = CommandPaletteRegistry.BuildCommands(vm);

        var ids = commands.Select(c => c.Id).ToList();
        Assert.Equal(ids.Count, ids.Distinct(StringComparer.Ordinal).Count());
        Assert.DoesNotContain(commands, c => c.Id.Contains("permanent", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(commands, c => c.Id.Contains("empty-recycle", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Registry_UnavailableCommands_ReportCanExecuteFalse_AndDoNotExecuteWhenStateChanges()
    {
        var historyMock = new Mock<IOperationHistoryService>();
        historyMock.SetupGet(h => h.CanUndo).Returns(true);
        var vm = CreateVm(historyMock.Object);

        var commands = CommandPaletteRegistry.BuildCommands(vm);
        var undoItem = commands.Single(c => c.Id == "file.undo");
        Assert.True(undoItem.CheckCanExecute());

        // State changes before user presses Enter
        historyMock.SetupGet(h => h.CanUndo).Returns(false);
        Assert.False(undoItem.CheckCanExecute());

        undoItem.Execute(false);
        historyMock.Verify(h => h.UndoAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public void Registry_ShortcutsComeFromSingleShortcutDefinitionsMap()
    {
        var vm = CreateVm();
        var commands = CommandPaletteRegistry.BuildCommands(vm);
        var preview = commands.Single(c => c.Id == "view.preview");

        Assert.Equal(ShortcutDefinitions.TogglePreview, preview.Shortcut);
    }
}
