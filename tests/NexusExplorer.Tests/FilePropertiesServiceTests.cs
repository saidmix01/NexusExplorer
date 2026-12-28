using Moq;
using NexusExplorer.Core.Abstractions;
using NexusExplorer.Infrastructure.FileSystem;

namespace NexusExplorer.Tests;

public class FilePropertiesServiceTests : IDisposable
{
    private readonly string _testDir;
    private readonly FilePropertiesService _service;

    public FilePropertiesServiceTests()
    {
        _testDir = Path.Combine(Path.GetTempPath(), "NexusPropsTest_" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(_testDir);
        _service = new FilePropertiesService();
    }

    public void Dispose()
    {
        try { Directory.Delete(_testDir, true); } catch { }
    }

    // --- GetPropertiesAsync: File ---

    [Fact]
    public async Task GetProperties_File_ReturnsCorrectMetadata()
    {
        var filePath = Path.Combine(_testDir, "test.txt");
        await File.WriteAllTextAsync(filePath, "Hello World");

        var props = await _service.GetPropertiesAsync(filePath);

        Assert.Equal("test.txt", props.Name);
        Assert.Equal(filePath, props.Path);
        Assert.Equal(_testDir, props.DirectoryPath);
        Assert.False(props.IsDirectory);
        Assert.False(string.IsNullOrWhiteSpace(props.TypeDescription));
        Assert.True(props.Size > 0);
        Assert.NotNull(props.Created);
        Assert.NotNull(props.Modified);
        Assert.NotNull(props.LastAccessed);
    }

    [Fact]
    public async Task GetProperties_File_ReturnsCorrectSize()
    {
        var filePath = Path.Combine(_testDir, "sized.bin");
        var data = new byte[1024];
        await File.WriteAllBytesAsync(filePath, data);

        var props = await _service.GetPropertiesAsync(filePath);

        Assert.Equal(1024, props.Size);
    }

    // --- GetPropertiesAsync: Directory ---

    [Fact]
    public async Task GetProperties_Directory_ReturnsCorrectMetadata()
    {
        var dirPath = Path.Combine(_testDir, "subdir");
        Directory.CreateDirectory(dirPath);

        var props = await _service.GetPropertiesAsync(dirPath);

        Assert.Equal("subdir", props.Name);
        Assert.Equal(dirPath, props.Path);
        Assert.True(props.IsDirectory);
        Assert.Equal("Folder", props.TypeDescription);
        Assert.NotNull(props.Created);
        Assert.NotNull(props.Modified);
    }

    // --- GetPropertiesAsync: Hidden attribute ---

    [Fact]
    public async Task GetProperties_HiddenFile_ReportsHidden()
    {
        var filePath = Path.Combine(_testDir, "hidden.txt");
        File.WriteAllText(filePath, "");
        File.SetAttributes(filePath, FileAttributes.Hidden);

        var props = await _service.GetPropertiesAsync(filePath);

        Assert.True(props.IsHidden);
    }

    // --- GetPropertiesAsync: ReadOnly attribute ---

    [Fact]
    public async Task GetProperties_ReadOnlyFile_ReportsReadOnly()
    {
        var filePath = Path.Combine(_testDir, "readonly.txt");
        File.WriteAllText(filePath, "");
        File.SetAttributes(filePath, FileAttributes.ReadOnly);

        var props = await _service.GetPropertiesAsync(filePath);

        Assert.True(props.IsReadOnly);

        // Cleanup: remove readonly so deletion works
        File.SetAttributes(filePath, FileAttributes.Normal);
    }

    // --- GetPropertiesAsync: Not found ---

    [Fact]
    public async Task GetProperties_NonExistentPath_ThrowsFileNotFound()
    {
        var path = Path.Combine(_testDir, "does_not_exist.txt");

        await Assert.ThrowsAsync<FileNotFoundException>(
            () => _service.GetPropertiesAsync(path));
    }

    // --- CalculateDirectorySizeAsync ---

    [Fact]
    public async Task CalculateDirectorySize_EmptyDir_ReturnsZero()
    {
        var dirPath = Path.Combine(_testDir, "emptydir");
        Directory.CreateDirectory(dirPath);

        var result = await _service.CalculateDirectorySizeAsync(dirPath);

        Assert.Equal(0, result.TotalSize);
        Assert.Equal(0, result.FileCount);
        Assert.Equal(0, result.FolderCount);
        Assert.True(result.WasCompleted);
    }

    [Fact]
    public async Task CalculateDirectorySize_WithFiles_ReturnsTotalSize()
    {
        var dirPath = Path.Combine(_testDir, "withfiles");
        Directory.CreateDirectory(dirPath);
        File.WriteAllBytes(Path.Combine(dirPath, "a.bin"), new byte[100]);
        File.WriteAllBytes(Path.Combine(dirPath, "b.bin"), new byte[200]);

        var result = await _service.CalculateDirectorySizeAsync(dirPath);

        Assert.Equal(300, result.TotalSize);
        Assert.Equal(2, result.FileCount);
        Assert.Equal(0, result.FolderCount);
    }

    [Fact]
    public async Task CalculateDirectorySize_Recursive_IncludesSubdirectories()
    {
        var dirPath = Path.Combine(_testDir, "recursive");
        Directory.CreateDirectory(dirPath);
        var subDir = Path.Combine(dirPath, "sub");
        Directory.CreateDirectory(subDir);
        File.WriteAllBytes(Path.Combine(dirPath, "top.bin"), new byte[50]);
        File.WriteAllBytes(Path.Combine(subDir, "nested.bin"), new byte[75]);

        var result = await _service.CalculateDirectorySizeAsync(dirPath);

        Assert.Equal(125, result.TotalSize);
        Assert.Equal(2, result.FileCount);
        Assert.Equal(1, result.FolderCount);
    }

    [Fact]
    public async Task CalculateDirectorySize_CountsFilesAndFolders()
    {
        var dirPath = Path.Combine(_testDir, "counts");
        Directory.CreateDirectory(dirPath);
        Directory.CreateDirectory(Path.Combine(dirPath, "dir1"));
        Directory.CreateDirectory(Path.Combine(dirPath, "dir2"));
        File.WriteAllText(Path.Combine(dirPath, "f1.txt"), "a");
        File.WriteAllText(Path.Combine(dirPath, "f2.txt"), "b");
        File.WriteAllText(Path.Combine(dirPath, "f3.txt"), "c");

        var result = await _service.CalculateDirectorySizeAsync(dirPath);

        Assert.Equal(3, result.FileCount);
        Assert.Equal(2, result.FolderCount);
    }

    [Fact]
    public async Task CalculateDirectorySize_Cancellation_StopsEarly()
    {
        var dirPath = Path.Combine(_testDir, "cancel");
        Directory.CreateDirectory(dirPath);
        for (int i = 0; i < 10; i++)
            File.WriteAllBytes(Path.Combine(dirPath, $"f{i}.bin"), new byte[10]);

        var cts = new CancellationTokenSource();
        cts.Cancel(); // Cancel immediately

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => _service.CalculateDirectorySizeAsync(dirPath, cancellationToken: cts.Token));
    }

    // --- SetAttributesAsync ---

    [Fact]
    public async Task SetAttributes_SetHidden_AppliesAttribute()
    {
        var filePath = Path.Combine(_testDir, "tohide.txt");
        File.WriteAllText(filePath, "");

        await _service.SetAttributesAsync(filePath, isReadOnly: false, isHidden: true);

        var attrs = File.GetAttributes(filePath);
        Assert.True(attrs.HasFlag(FileAttributes.Hidden));
        Assert.False(attrs.HasFlag(FileAttributes.ReadOnly));
    }

    [Fact]
    public async Task SetAttributes_SetReadOnly_AppliesAttribute()
    {
        var filePath = Path.Combine(_testDir, "toreadonly.txt");
        File.WriteAllText(filePath, "");

        await _service.SetAttributesAsync(filePath, isReadOnly: true, isHidden: false);

        var attrs = File.GetAttributes(filePath);
        Assert.True(attrs.HasFlag(FileAttributes.ReadOnly));
        Assert.False(attrs.HasFlag(FileAttributes.Hidden));

        // Cleanup
        File.SetAttributes(filePath, FileAttributes.Normal);
    }

    [Fact]
    public async Task SetAttributes_ClearAll_RemovesAttributes()
    {
        var filePath = Path.Combine(_testDir, "clearattrs.txt");
        File.WriteAllText(filePath, "");
        File.SetAttributes(filePath, FileAttributes.Hidden | FileAttributes.ReadOnly);

        await _service.SetAttributesAsync(filePath, isReadOnly: false, isHidden: false);

        var attrs = File.GetAttributes(filePath);
        Assert.False(attrs.HasFlag(FileAttributes.Hidden));
        Assert.False(attrs.HasFlag(FileAttributes.ReadOnly));
    }

    [Fact]
    public async Task SetAttributes_NonExistentPath_ThrowsFileNotFound()
    {
        var path = Path.Combine(_testDir, "nope.txt");

        await Assert.ThrowsAsync<FileNotFoundException>(
            () => _service.SetAttributesAsync(path, false, false));
    }

    // --- Multiple items scenario ---

    [Fact]
    public async Task CalculateDirectorySize_MultipleDirectories_CanBeCalledSequentially()
    {
        var dir1 = Path.Combine(_testDir, "multi1");
        var dir2 = Path.Combine(_testDir, "multi2");
        Directory.CreateDirectory(dir1);
        Directory.CreateDirectory(dir2);
        File.WriteAllBytes(Path.Combine(dir1, "a.bin"), new byte[100]);
        File.WriteAllBytes(Path.Combine(dir2, "b.bin"), new byte[200]);

        var result1 = await _service.CalculateDirectorySizeAsync(dir1);
        var result2 = await _service.CalculateDirectorySizeAsync(dir2);

        Assert.Equal(100, result1.TotalSize);
        Assert.Equal(200, result2.TotalSize);
        Assert.Equal(300, result1.TotalSize + result2.TotalSize);
    }

    [Fact]
    public async Task ApplyReadOnlyThenHidden_PreservesBothAttributes()
    {
        var file = Path.Combine(_testDir, "attrs.txt");
        File.WriteAllText(file, "hello");

        var item = new Core.Models.FileSystemItem
        {
            Name = "attrs.txt",
            Path = file,
            Type = Core.Models.FileSystemItemType.File
        };

        var vm = new NexusExplorer.App.ViewModels.PropertiesViewModel(_service, [item]);
        await vm.LoadAsync();

        vm.IsReadOnly = true;
        await vm.ApplyAttributesCommand.ExecuteAsync(null);

        vm.IsHidden = true;
        await vm.ApplyAttributesCommand.ExecuteAsync(null);

        var attrs = File.GetAttributes(file);
        Assert.True(attrs.HasFlag(FileAttributes.ReadOnly));
        Assert.True(attrs.HasFlag(FileAttributes.Hidden));

        // Cleanup ReadOnly so Dispose can delete _testDir cleanly
        File.SetAttributes(file, FileAttributes.Normal);
    }

    [Fact]
    public async Task LoadHiddenFile_DoesNotMarkDirty_AndTogglingBackHidesApply()
    {
        var file = Path.Combine(_testDir, "hidden_file.txt");
        File.WriteAllText(file, "secret");
        File.SetAttributes(file, FileAttributes.Hidden | FileAttributes.ReadOnly);

        var item = new Core.Models.FileSystemItem
        {
            Name = "hidden_file.txt",
            Path = file,
            Type = Core.Models.FileSystemItemType.File
        };

        var vm = new NexusExplorer.App.ViewModels.PropertiesViewModel(_service, [item]);
        await vm.LoadAsync();

        Assert.True(vm.IsHidden);
        Assert.True(vm.IsReadOnly);
        Assert.False(vm.AttributesChanged);

        vm.IsHidden = false;
        Assert.True(vm.AttributesChanged);

        vm.IsHidden = true;
        Assert.False(vm.AttributesChanged);

        File.SetAttributes(file, FileAttributes.Normal);
    }

    [Theory]
    [InlineData(0, 4096, 0)]
    [InlineData(1, 4096, 4096)]
    [InlineData(4096, 4096, 4096)]
    [InlineData(4097, 4096, 8192)]
    public void RoundToClusterSize_RoundsUpCorrectly(long logicalSize, long clusterSize, long expected)
    {
        Assert.Equal(expected, FilePropertiesService.RoundToClusterSize(logicalSize, clusterSize));
    }

    [Fact]
    public async Task CalculateDirectorySize_ReturnsTotalSizeOnDiskGreaterOrEqualLogicalSize()
    {
        var dir = Path.Combine(_testDir, "disksize");
        Directory.CreateDirectory(dir);
        File.WriteAllBytes(Path.Combine(dir, "tiny.txt"), new byte[1]);

        var result = await _service.CalculateDirectorySizeAsync(dir);

        Assert.Equal(1, result.TotalSize);
        if (OperatingSystem.IsWindows())
        {
            Assert.NotNull(result.TotalSizeOnDisk);
            Assert.True(result.TotalSizeOnDisk!.Value >= 4096);
        }
    }

    [Fact]
    public void OpenLocation_ForFolderReturnsParent_AndHidesForDriveRoot()
    {
        var folder = Path.Combine(_testDir, "sub");
        Directory.CreateDirectory(folder);

        var vmFolder = new NexusExplorer.App.ViewModels.PropertiesViewModel(
            _service,
            [new Core.Models.FileSystemItem { Name = "sub", Path = folder, Type = Core.Models.FileSystemItemType.Directory }]);

        string? navigatedTo = null;
        vmFolder.OpenLocationRequested += p => navigatedTo = p;
        Assert.True(vmFolder.CanOpenLocation);
        vmFolder.OpenLocationCommand.Execute(null);
        Assert.Equal(_testDir, navigatedTo);

        var root = Path.GetPathRoot(_testDir)!;
        var vmRoot = new NexusExplorer.App.ViewModels.PropertiesViewModel(
            _service,
            [new Core.Models.FileSystemItem { Name = root, Path = root, Type = Core.Models.FileSystemItemType.Drive }]);
        Assert.False(vmRoot.CanOpenLocation);
    }

    [Fact]
    public async Task DirectorySize_WhenSkippedFoldersExist_SetsSizeWarningTextAndWasCompletedFalse()
    {
        var dir = Path.Combine(_testDir, "partial");
        Directory.CreateDirectory(dir);
        var item = new Core.Models.FileSystemItem { Name = "partial", Path = dir, Type = Core.Models.FileSystemItemType.Directory };

        var mockSvc = new Moq.Mock<Core.Abstractions.IFilePropertiesService>();
        mockSvc.Setup(s => s.GetPropertiesAsync(dir, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Core.Abstractions.FileProperties
            {
                Name = "partial",
                Path = dir,
                DirectoryPath = _testDir,
                IsDirectory = true,
                TypeDescription = "Folder"
            });
        mockSvc.Setup(s => s.CalculateDirectorySizeAsync(dir, It.IsAny<IProgress<Core.Abstractions.DirectorySizeProgress>?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Core.Abstractions.DirectorySizeResult
            {
                TotalSize = 1024,
                TotalSizeOnDisk = 4096,
                FileCount = 2,
                FolderCount = 1,
                SkippedFolders = 3,
                WasCompleted = false
            });
        mockSvc.Setup(s => s.GetDetailsAsync(dir, It.IsAny<CancellationToken>())).ReturnsAsync([]);
        mockSvc.Setup(s => s.GetSecurityAsync(dir, It.IsAny<CancellationToken>())).ReturnsAsync(new Core.Abstractions.SecurityInfo());

        var vm = new NexusExplorer.App.ViewModels.PropertiesViewModel(mockSvc.Object, [item]);
        await vm.LoadAsync();

        Assert.Equal(NexusExplorer.App.Resources.Strings.Format(nameof(NexusExplorer.App.Resources.Strings.SizeSkippedFoldersPluralFormat), 3), vm.SizeWarningText);
    }

    [Fact]
    public async Task Folder_HidesReadOnlyCheckbox_AndMixedMultiSelectionShowsIndeterminate()
    {
        var dir = Path.Combine(_testDir, "folder_ro");
        Directory.CreateDirectory(dir);
        var dirItem = new Core.Models.FileSystemItem { Name = "folder_ro", Path = dir, Type = Core.Models.FileSystemItemType.Directory };

        var vmDir = new NexusExplorer.App.ViewModels.PropertiesViewModel(_service, [dirItem]);
        Assert.False(vmDir.ShowReadOnlyAttribute);

        var f1 = Path.Combine(_testDir, "m1.txt");
        var f2 = Path.Combine(_testDir, "m2.txt");
        File.WriteAllText(f1, "1");
        File.WriteAllText(f2, "2");
        var item1 = new Core.Models.FileSystemItem { Name = "m1.txt", Path = f1, Type = Core.Models.FileSystemItemType.File, IsReadOnly = true, IsHidden = false };
        var item2 = new Core.Models.FileSystemItem { Name = "m2.txt", Path = f2, Type = Core.Models.FileSystemItemType.File, IsReadOnly = false, IsHidden = true };

        var vmMulti = new NexusExplorer.App.ViewModels.PropertiesViewModel(_service, [item1, item2]);
        await vmMulti.LoadAsync();

        Assert.True(vmMulti.ShowReadOnlyAttribute);
        Assert.Null(vmMulti.ReadOnlyCheckState);
        Assert.Null(vmMulti.HiddenCheckState);
        Assert.False(vmMulti.AttributesChanged);
    }

    [Fact]
    public void PropertiesLocalizationHelper_TranslatesServiceKeys()
    {
        Assert.False(string.IsNullOrWhiteSpace(NexusExplorer.App.Helpers.PropertiesLocalizationHelper.TranslateTypeDescription("Folder")));
        Assert.False(string.IsNullOrWhiteSpace(NexusExplorer.App.Helpers.PropertiesLocalizationHelper.TranslateTypeDescription("type:ext:PDF")));
        Assert.Equal(NexusExplorer.App.Resources.Strings.AccessAllow, NexusExplorer.App.Helpers.PropertiesLocalizationHelper.TranslateAccessType("Allow"));
        Assert.Equal(NexusExplorer.App.Resources.Strings.AccessDeny, NexusExplorer.App.Helpers.PropertiesLocalizationHelper.TranslateAccessType("Deny"));
        Assert.Equal(NexusExplorer.App.Resources.Strings.RightFullControl, NexusExplorer.App.Helpers.PropertiesLocalizationHelper.TranslatePermissions("Full control"));
    }

    [Fact]
    public void FormatFriendlyDate_UsesTodayYesterdayAndCultureTime()
    {
        var es = System.Globalization.CultureInfo.GetCultureInfo("es-ES");
        var now = new DateTime(2026, 12, 27, 21, 0, 0);
        var yesterday = new DateTime(2026, 12, 26, 17, 53, 36);
        var older = new DateTime(2026, 11, 15, 9, 5, 0);

        var todayStr = NexusExplorer.App.Helpers.PropertiesLocalizationHelper.FormatFriendlyDate(now, now, es);
        var yesterdayStr = NexusExplorer.App.Helpers.PropertiesLocalizationHelper.FormatFriendlyDate(yesterday, now, es);
        var olderStr = NexusExplorer.App.Helpers.PropertiesLocalizationHelper.FormatFriendlyDate(older, now, es);
        var fullTooltip = NexusExplorer.App.Helpers.PropertiesLocalizationHelper.FormatFullDateTooltip(yesterday, es);

        Assert.StartsWith("Hoy,", todayStr);
        Assert.StartsWith("Ayer,", yesterdayStr);
        Assert.Contains("2026", olderStr);
        Assert.Contains("53", fullTooltip);
        Assert.Contains("36", fullTooltip);
    }

    [Fact]
    public async Task PropertiesViewModel_DeduplicatesSecurityEntries_AndFormatsOwnerShortText()
    {
        var file = Path.Combine(_testDir, "sec.txt");
        File.WriteAllText(file, "x");
        var item = new Core.Models.FileSystemItem { Name = "sec.txt", Path = file, Type = Core.Models.FileSystemItemType.File };

        var mockSvc = new Mock<IFilePropertiesService>();
        mockSvc.Setup(s => s.GetPropertiesAsync(file, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new FileProperties
            {
                Name = "sec.txt",
                Path = file,
                DirectoryPath = _testDir,
                IsDirectory = false,
                TypeDescription = "type:ext:TXT",
                Owner = @"DESKTOP-ABC\Said"
            });
        mockSvc.Setup(s => s.GetDetailsAsync(file, It.IsAny<CancellationToken>())).ReturnsAsync([]);
        mockSvc.Setup(s => s.GetSecurityAsync(file, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SecurityInfo
            {
                Owner = @"DESKTOP-ABC\Said",
                Entries =
                [
                    new SecurityEntry { Principal = @"DESKTOP-ABC\Said", Permissions = "Full control", AccessType = "Allow" },
                    new SecurityEntry { Principal = @"DESKTOP-ABC\Said", Permissions = "Full control", AccessType = "Allow" },
                    new SecurityEntry { Principal = @"DESKTOP-ABC\Said", Permissions = "Write", AccessType = "Deny" }
                ]
            });

        var vm = new NexusExplorer.App.ViewModels.PropertiesViewModel(mockSvc.Object, [item]);
        await vm.LoadAsync();
        await Task.Delay(50);

        Assert.Equal("Said", vm.OwnerShortText);
        Assert.Equal(2, vm.SecurityDisplayEntries.Count);
        Assert.False(vm.SecurityDisplayEntries[0].IsDeny);
        Assert.True(vm.SecurityDisplayEntries[1].IsDeny);
    }
}
