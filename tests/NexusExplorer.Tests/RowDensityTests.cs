using Moq;
using NexusExplorer.App.ViewModels;
using NexusExplorer.Core.Abstractions;
using NexusExplorer.Core.Models;
using NexusExplorer.Core.Services;

namespace NexusExplorer.Tests;

public class RowDensityTests
{
    private static MainWindowViewModel CreateVm()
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
    public void RowDensity_DefaultsToNormal_AndCompactIsAtLeast24Px()
    {
        var vm = CreateVm();
        Assert.Equal(RowDensity.Normal, vm.RowDensity);
        Assert.Equal(28, vm.RowMinHeight);

        vm.RowDensity = RowDensity.Compact;
        Assert.True(vm.RowMinHeight >= 24);
        Assert.True(vm.DetailsRowPadding.Top < 4);
        Assert.True(vm.SidebarItemPadding.Top < 5);

        vm.RowDensity = RowDensity.Spacious;
        Assert.True(vm.RowMinHeight > 28);
        Assert.True(vm.DetailsRowPadding.Top > 4);
        Assert.True(vm.SidebarItemPadding.Top > 5);
    }

    [Fact]
    public void UserPreferences_RowDensity_DefaultsToNormal()
    {
        var prefs = new UserPreferences();
        Assert.Equal(RowDensity.Normal, prefs.RowDensity);
    }
}
