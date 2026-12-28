using FluentIcons.Common;
using Moq;
using NexusExplorer.App.Resources;
using NexusExplorer.App.ViewModels;
using NexusExplorer.Core.Abstractions;
using NexusExplorer.Core.Models;
using NexusExplorer.Core.Services;

namespace NexusExplorer.Tests;

public class EmptyStateTests
{
    private static MainWindowViewModel CreateVm(IClipboardService? clipboard = null)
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
            clipboard ?? Mock.Of<IClipboardService>(),
            Mock.Of<ISearchService>(),
            Mock.Of<IOperationHistoryService>(),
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
    public void NormalEmptyFolder_ShowsCreateButtonsAndPasteOnlyWhenClipboardHasContent()
    {
        var clipboard = new Mock<IClipboardService>();
        clipboard.SetupGet(c => c.HasContent).Returns(false);

        var vm = CreateVm(clipboard.Object);
        vm.CurrentPath = @"C:\EmptyFolder";
        vm.IsEmpty = true;

        Assert.True(vm.ShowEmptyOverlay);
        Assert.True(vm.ShowEmptyCreateButtons);
        Assert.False(vm.ShowEmptyHiddenButton);
        Assert.False(vm.CanPaste);
        Assert.Equal(Symbol.FolderOpen, vm.EmptyStateSymbol);

        clipboard.SetupGet(c => c.HasContent).Returns(true);
        Assert.True(vm.CanPaste);
    }

    [Fact]
    public void EmptyRecycleBin_And_EmptySearch_HideCreateButtons()
    {
        var vm = CreateVm();
        vm.CurrentPath = VirtualPaths.RecycleBin;
        vm.IsEmpty = true;

        Assert.True(vm.ShowEmptyOverlay);
        Assert.False(vm.ShowEmptyCreateButtons);
        Assert.Equal(Symbol.Delete, vm.EmptyStateSymbol);
        Assert.Equal(Strings.EmptyRecycleBinMessage, vm.EmptyStateMessage);

        vm.CurrentPath = @"C:\Projects";
        vm.IsSearchActive = true;
        vm.NotifyEmptyStateProperties();

        Assert.False(vm.ShowEmptyCreateButtons);
        Assert.Equal(Symbol.Search, vm.EmptyStateSymbol);
        Assert.Equal(Strings.NoItemsFound, vm.EmptyStateMessage);
    }

    [Fact]
    public void AllHiddenFiles_ShowsHiddenCountAndShowHiddenButton()
    {
        var vm = CreateVm();
        vm.CurrentPath = @"C:\Secret";
        vm.IsEmpty = true;
        vm.HiddenItemsCount = 4;

        Assert.False(vm.ShowEmptyCreateButtons);
        Assert.True(vm.ShowEmptyHiddenButton);
        Assert.Equal(Symbol.EyeOff, vm.EmptyStateSymbol);
        Assert.Equal(Strings.Format(nameof(Strings.EmptyHiddenPluralFormat), 4), vm.EmptyStateMessage);
    }
}
