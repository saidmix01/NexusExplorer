using Microsoft.Extensions.Logging.Abstractions;
using NexusExplorer.Core.Models;
using NexusExplorer.Infrastructure.Persistence;

namespace NexusExplorer.Tests;

public class RecentFoldersServiceTests : IDisposable
{
    private readonly string _stateDir;

    public RecentFoldersServiceTests()
    {
        _stateDir = Path.Combine(Path.GetTempPath(), $"NexusRecentTest_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_stateDir);
    }

    public void Dispose()
    {
        try { Directory.Delete(_stateDir, true); } catch { }
    }

    [Fact]
    public async Task RecordVisitAsync_NormalizesCaseAndTrailingSlash_AndIncrementsVisitCount()
    {
        var sut = new RecentFoldersService(NullLogger<RecentFoldersService>.Instance, _stateDir);

        await sut.RecordVisitAsync(@"C:\NexusTest\Projects\");
        await sut.RecordVisitAsync(@"c:\nexustest\projects");

        var items = await sut.GetRecentAsync();
        Assert.Single(items);
        Assert.Equal(2, items[0].VisitCount);
        Assert.Equal(@"C:\NexusTest\Projects", items[0].Path);
    }

    [Fact]
    public async Task RecordVisitAsync_IgnoresVirtualAndTempPaths()
    {
        var sut = new RecentFoldersService(NullLogger<RecentFoldersService>.Instance, _stateDir);

        await sut.RecordVisitAsync(VirtualPaths.Home);
        await sut.RecordVisitAsync(VirtualPaths.ThisPC);
        await sut.RecordVisitAsync(Path.GetTempPath());
        await sut.RecordVisitAsync(Path.Combine(Path.GetTempPath(), "sub"));

        var items = await sut.GetRecentAsync();
        Assert.Empty(items);
    }

    [Fact]
    public async Task RecordVisitAsync_WhenDisabled_DoesNotRecord()
    {
        var sut = new RecentFoldersService(NullLogger<RecentFoldersService>.Instance, _stateDir)
        {
            IsEnabled = false
        };

        await sut.RecordVisitAsync(@"C:\NexusTest\Docs");

        var items = await sut.GetRecentAsync();
        Assert.Empty(items);
    }

    [Fact]
    public async Task RecordVisitAsync_CapsAt100_AndGetRecentReturns12Newest()
    {
        var sut = new RecentFoldersService(NullLogger<RecentFoldersService>.Instance, _stateDir);

        for (int i = 0; i < 110; i++)
            await sut.RecordVisitAsync($@"C:\NexusTest\Folder_{i:D3}");

        var top12 = await sut.GetRecentAsync(12);
        var all = await sut.GetRecentAsync(200);

        Assert.Equal(12, top12.Count);
        Assert.Equal(100, all.Count);
        Assert.Equal(@"C:\NexusTest\Folder_109", top12[0].Path);
    }

    [Fact]
    public async Task CorruptRecentJson_IsIgnoredAndStartsFresh()
    {
        var jsonPath = Path.Combine(_stateDir, "recent.json");
        await File.WriteAllTextAsync(jsonPath, "{ not valid json !!!");

        var sut = new RecentFoldersService(NullLogger<RecentFoldersService>.Instance, _stateDir);
        var items = await sut.GetRecentAsync();

        Assert.Empty(items);

        await sut.RecordVisitAsync(@"C:\NexusTest\Recovered");
        var after = await sut.GetRecentAsync();
        Assert.Single(after);
    }

    [Fact]
    public async Task ClearAndRemove_UpdatePersistedState()
    {
        var sut = new RecentFoldersService(NullLogger<RecentFoldersService>.Instance, _stateDir);
        await sut.RecordVisitAsync(@"C:\NexusTest\One");
        await sut.RecordVisitAsync(@"C:\NexusTest\Two");

        await sut.RemoveAsync(@"C:\NexusTest\One");
        var afterRemove = await sut.GetRecentAsync();
        Assert.Single(afterRemove);
        Assert.Equal(@"C:\NexusTest\Two", afterRemove[0].Path);

        await sut.ClearAsync();
        var afterClear = await sut.GetRecentAsync();
        Assert.Empty(afterClear);
    }

    [Fact]
    public async Task CheckExistsAsync_MissingPath_ReturnsFalseWithinTimeout()
    {
        var sut = new RecentFoldersService(NullLogger<RecentFoldersService>.Instance, _stateDir);
        var missing = Path.Combine(_stateDir, "does_not_exist");

        Assert.False(await sut.CheckExistsAsync(missing, TimeSpan.FromMilliseconds(200)));
        Assert.True(await sut.CheckExistsAsync(_stateDir, TimeSpan.FromMilliseconds(200)));
    }
}
