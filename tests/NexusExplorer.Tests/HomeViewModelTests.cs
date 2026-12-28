using Moq;
using NexusExplorer.App.ViewModels;
using NexusExplorer.Core.Abstractions;
using NexusExplorer.Core.Models;

namespace NexusExplorer.Tests;

public class HomeViewModelTests
{
    [Fact]
    public async Task RefreshAsync_LoadsPinnedRecentAndDrives_AndSkipsHomeVirtualEntry()
    {
        var pinned = new List<NavigationItem>
        {
            new() { Name = "Home", Path = VirtualPaths.Home, Kind = NavigationItemKind.SpecialLocation },
            new() { Name = "Docs", Path = @"C:\Users\Test\Documents", Kind = NavigationItemKind.Favorite }
        };
        var drives = new List<NavigationItem>
        {
            new()
            {
                Name = "Local Disk (C:)",
                Path = @"C:\",
                Kind = NavigationItemKind.Drive,
                TotalSpaceBytes = 1000,
                FreeSpaceBytes = 400,
                DriveSpaceTooltip = "400 B free of 1000 B"
            }
        };

        var recentMock = new Mock<IRecentFoldersService>();
        recentMock.SetupGet(r => r.IsEnabled).Returns(true);
        recentMock.Setup(r => r.GetRecentAsync(12, It.IsAny<CancellationToken>()))
            .ReturnsAsync([new RecentFolderEntry { Path = @"C:\Projects\App", LastOpenedUtc = DateTime.UtcNow, VisitCount = 3 }]);
        recentMock.Setup(r => r.CheckExistsAsync(It.IsAny<string>(), It.IsAny<TimeSpan?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        var sut = new HomeViewModel(
            () => pinned,
            () => drives,
            recentMock.Object,
            (_, _) => { },
            _ => { },
            _ => { },
            _ => false);

        await sut.RefreshAsync();

        Assert.True(sut.HasPinned);
        Assert.Single(sut.PinnedItems);
        Assert.Equal("Docs", sut.PinnedItems[0].Name);

        Assert.True(sut.HasRecent);
        Assert.Single(sut.RecentItems);
        Assert.Equal("App", sut.RecentItems[0].Name);
        Assert.False(sut.ShowRecentEmptyHint);

        Assert.True(sut.HasDrives);
        Assert.Single(sut.DriveItems);
        Assert.True(sut.DriveItems[0].HasDriveSpace);
    }

    [Fact]
    public async Task RefreshAsync_EmptySections_HideHeadersAndShowHint()
    {
        var recentMock = new Mock<IRecentFoldersService>();
        recentMock.SetupGet(r => r.IsEnabled).Returns(true);
        recentMock.Setup(r => r.GetRecentAsync(12, It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        var sut = new HomeViewModel(
            () => [],
            () => [],
            recentMock.Object,
            (_, _) => { },
            _ => { },
            _ => { },
            _ => false);

        await sut.RefreshAsync();

        Assert.False(sut.HasPinned);
        Assert.False(sut.HasRecent);
        Assert.False(sut.HasDrives);
        Assert.True(sut.ShowRecentEmptyHint);
    }

    [Fact]
    public async Task MoveSelection_NavigatesAcrossCards()
    {
        var pinned = new List<NavigationItem>
        {
            new() { Name = "A", Path = @"C:\A", Kind = NavigationItemKind.Favorite },
            new() { Name = "B", Path = @"C:\B", Kind = NavigationItemKind.Favorite }
        };

        var sut = new HomeViewModel(
            () => pinned,
            () => [],
            null,
            (_, _) => { },
            _ => { },
            _ => { },
            _ => false);

        await sut.RefreshAsync();

        sut.MoveSelection(1);
        Assert.Equal("A", sut.SelectedCard?.Name);

        sut.MoveSelection(1);
        Assert.Equal("B", sut.SelectedCard?.Name);

        sut.MoveSelection(-1);
        Assert.Equal("A", sut.SelectedCard?.Name);
    }

    [Fact]
    public void UserPreferences_NewTabTarget_DefaultsToHome()
    {
        var prefs = new UserPreferences();
        Assert.Equal(NewTabDestination.Home, prefs.NewTabTarget);
        Assert.True(prefs.TrackRecentFolders);
    }
}
