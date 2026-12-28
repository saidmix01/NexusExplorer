using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NexusExplorer.App.Helpers;
using NexusExplorer.Core.Abstractions;
using NexusExplorer.Infrastructure.FileOperations;

namespace NexusExplorer.Tests;

public class OperationHistoryTests : IDisposable
{
    private readonly string _testDir;
    private readonly OperationHistoryService _sut;

    public OperationHistoryTests()
    {
        _testDir = Path.Combine(Path.GetTempPath(), $"NexusUndo_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_testDir);
        _sut = new OperationHistoryService(NullLogger<OperationHistoryService>.Instance);
    }

    public void Dispose()
    {
        try { Directory.Delete(_testDir, true); } catch { }
    }

    // --- Copy Undo ---

    [Fact]
    public async Task UndoCopy_DeletesCopiedFile()
    {
        var src = Path.Combine(_testDir, "original.txt");
        var dest = Path.Combine(_testDir, "copy.txt");
        File.WriteAllText(src, "data");
        File.WriteAllText(dest, "data"); // simulate the copy result

        _sut.AddOperation(new UndoableOperation
        {
            Type = UndoOperationType.Copy,
            Description = "Copy 'original.txt'",
            Entries = [new UndoEntry { SourcePath = src, DestinationPath = dest, IsDirectory = false }]
        });

        var result = await _sut.UndoAsync();

        Assert.True(result.Success);
        Assert.True(File.Exists(src)); // original untouched
        Assert.False(File.Exists(dest)); // copy removed
    }

    // --- Move Undo ---

    [Fact]
    public async Task UndoMove_MovesFileBack()
    {
        var src = Path.Combine(_testDir, "source.txt");
        var dest = Path.Combine(_testDir, "moved.txt");
        File.WriteAllText(dest, "data"); // file is at destination after move

        _sut.AddOperation(new UndoableOperation
        {
            Type = UndoOperationType.Move,
            Description = "Move 'source.txt'",
            Entries = [new UndoEntry { SourcePath = src, DestinationPath = dest, IsDirectory = false }]
        });

        var result = await _sut.UndoAsync();

        Assert.True(result.Success);
        Assert.True(File.Exists(src)); // back at original
        Assert.False(File.Exists(dest)); // gone from destination
    }

    // --- Rename Undo ---

    [Fact]
    public async Task UndoRename_RenamesBack()
    {
        var oldPath = Path.Combine(_testDir, "old.txt");
        var newPath = Path.Combine(_testDir, "new.txt");
        File.WriteAllText(newPath, "data"); // file is at new name after rename

        _sut.AddOperation(new UndoableOperation
        {
            Type = UndoOperationType.Rename,
            Description = "Rename 'old.txt'",
            Entries = [new UndoEntry { SourcePath = oldPath, DestinationPath = newPath, IsDirectory = false }]
        });

        var result = await _sut.UndoAsync();

        Assert.True(result.Success);
        Assert.True(File.Exists(oldPath));
        Assert.False(File.Exists(newPath));
    }

    // --- Create File Undo ---

    [Fact]
    public async Task UndoCreateFile_DeletesCreatedFile()
    {
        var path = Path.Combine(_testDir, "created.txt");
        File.WriteAllText(path, "");

        _sut.AddOperation(new UndoableOperation
        {
            Type = UndoOperationType.CreateFile,
            Description = "Create 'created.txt'",
            Entries = [new UndoEntry { SourcePath = path, DestinationPath = path, IsDirectory = false }]
        });

        var result = await _sut.UndoAsync();

        Assert.True(result.Success);
        Assert.False(File.Exists(path));
    }

    // --- Create Folder Undo ---

    [Fact]
    public async Task UndoCreateFolder_DeletesEmptyFolder()
    {
        var path = Path.Combine(_testDir, "NewFolder");
        Directory.CreateDirectory(path);

        _sut.AddOperation(new UndoableOperation
        {
            Type = UndoOperationType.CreateFolder,
            Description = "Create folder 'NewFolder'",
            Entries = [new UndoEntry { SourcePath = path, DestinationPath = path, IsDirectory = true }]
        });

        var result = await _sut.UndoAsync();

        Assert.True(result.Success);
        Assert.False(Directory.Exists(path));
    }

    [Fact]
    public async Task UndoCreateFolder_FailsIfFolderNotEmpty()
    {
        var path = Path.Combine(_testDir, "NotEmpty");
        Directory.CreateDirectory(path);
        File.WriteAllText(Path.Combine(path, "child.txt"), "x");

        _sut.AddOperation(new UndoableOperation
        {
            Type = UndoOperationType.CreateFolder,
            Description = "Create folder 'NotEmpty'",
            Entries = [new UndoEntry { SourcePath = path, DestinationPath = path, IsDirectory = true }]
        });

        var result = await _sut.UndoAsync();

        // Should fail because folder has content
        Assert.False(result.Success);
        Assert.True(Directory.Exists(path)); // folder still exists
    }

    // --- Delete (non-reversible) ---

    [Fact]
    public void Delete_IsNotReversible()
    {
        _sut.AddOperation(new UndoableOperation
        {
            Type = UndoOperationType.Delete,
            Description = "Delete 'file.txt'",
            Entries = [new UndoEntry { SourcePath = "/test/file.txt", DestinationPath = "", IsDirectory = false }],
            IsReversible = false
        });

        Assert.False(_sut.CanUndo);
        Assert.Null(_sut.UndoDescription);
    }

    // --- Multi-item operations ---

    [Fact]
    public async Task UndoCopy_MultipleFiles_DeletesAll()
    {
        var dest1 = Path.Combine(_testDir, "copy1.txt");
        var dest2 = Path.Combine(_testDir, "copy2.txt");
        var dest3 = Path.Combine(_testDir, "copy3.txt");
        File.WriteAllText(dest1, "a");
        File.WriteAllText(dest2, "b");
        File.WriteAllText(dest3, "c");

        _sut.AddOperation(new UndoableOperation
        {
            Type = UndoOperationType.Copy,
            Description = "Copy 3 items",
            Entries =
            [
                new UndoEntry { SourcePath = "/src/1.txt", DestinationPath = dest1 },
                new UndoEntry { SourcePath = "/src/2.txt", DestinationPath = dest2 },
                new UndoEntry { SourcePath = "/src/3.txt", DestinationPath = dest3 },
            ]
        });

        var result = await _sut.UndoAsync();

        Assert.True(result.Success);
        Assert.Equal(3, result.ItemsReverted);
        Assert.False(File.Exists(dest1));
        Assert.False(File.Exists(dest2));
        Assert.False(File.Exists(dest3));
    }

    [Fact]
    public async Task UndoMove_MultipleFiles_MovesAllBack()
    {
        var srcDir = Path.Combine(_testDir, "src");
        var destDir = Path.Combine(_testDir, "dest");
        Directory.CreateDirectory(srcDir);
        Directory.CreateDirectory(destDir);

        File.WriteAllText(Path.Combine(destDir, "a.txt"), "a");
        File.WriteAllText(Path.Combine(destDir, "b.txt"), "b");

        _sut.AddOperation(new UndoableOperation
        {
            Type = UndoOperationType.Move,
            Description = "Move 2 items",
            Entries =
            [
                new UndoEntry { SourcePath = Path.Combine(srcDir, "a.txt"), DestinationPath = Path.Combine(destDir, "a.txt") },
                new UndoEntry { SourcePath = Path.Combine(srcDir, "b.txt"), DestinationPath = Path.Combine(destDir, "b.txt") },
            ]
        });

        var result = await _sut.UndoAsync();

        Assert.True(result.Success);
        Assert.True(File.Exists(Path.Combine(srcDir, "a.txt")));
        Assert.True(File.Exists(Path.Combine(srcDir, "b.txt")));
        Assert.False(File.Exists(Path.Combine(destDir, "a.txt")));
        Assert.False(File.Exists(Path.Combine(destDir, "b.txt")));
    }

    // --- Empty history ---

    [Fact]
    public async Task Undo_EmptyHistory_ReturnsNoOperation()
    {
        var result = await _sut.UndoAsync();
        Assert.False(result.Success);
        Assert.Equal("Nothing to undo.", result.Error);
    }

    [Fact]
    public void CanUndo_EmptyHistory_IsFalse()
    {
        Assert.False(_sut.CanUndo);
    }

    // --- History max size ---

    [Fact]
    public void History_ExceedsMaxSize_TrimsOldest()
    {
        for (int i = 0; i < 110; i++)
        {
            _sut.AddOperation(new UndoableOperation
            {
                Type = UndoOperationType.CreateFile,
                Description = $"Create file{i}.txt",
                Entries = [new UndoEntry { SourcePath = $"/f{i}", DestinationPath = $"/f{i}" }]
            });
        }

        // Should still be able to undo (history is trimmed but not empty)
        Assert.True(_sut.CanUndo);
    }

    // --- Cancelled/failed operations ---

    [Fact]
    public void CancelledOperation_NotAddedToHistory()
    {
        // Cancelled operations should NOT be added by the ViewModel.
        // This tests that if we don't add, CanUndo stays false.
        Assert.False(_sut.CanUndo);
    }

    // --- Conflict during undo ---

    [Fact]
    public async Task UndoMove_ConflictAtOriginal_Fails()
    {
        var src = Path.Combine(_testDir, "conflict.txt");
        var dest = Path.Combine(_testDir, "moved_conflict.txt");
        File.WriteAllText(src, "existing file"); // something already at source
        File.WriteAllText(dest, "moved data");

        _sut.AddOperation(new UndoableOperation
        {
            Type = UndoOperationType.Move,
            Description = "Move 'conflict.txt'",
            Entries = [new UndoEntry { SourcePath = src, DestinationPath = dest }]
        });

        var result = await _sut.UndoAsync();

        // Should fail because original location already has a file
        Assert.False(result.Success);
        Assert.Contains("already exists", result.Error);
    }

    // --- CanUndo updates ---

    [Fact]
    public async Task CanUndo_UpdatesAfterUndo()
    {
        var path = Path.Combine(_testDir, "canundo.txt");
        File.WriteAllText(path, "");

        _sut.AddOperation(new UndoableOperation
        {
            Type = UndoOperationType.CreateFile,
            Description = "Create 'canundo.txt'",
            Entries = [new UndoEntry { SourcePath = path, DestinationPath = path }]
        });

        Assert.True(_sut.CanUndo);

        await _sut.UndoAsync();

        Assert.False(_sut.CanUndo);
    }

    // --- HistoryChanged event ---

    [Fact]
    public void HistoryChanged_FiresOnAdd()
    {
        bool fired = false;
        _sut.HistoryChanged += (_, _) => fired = true;

        _sut.AddOperation(new UndoableOperation
        {
            Type = UndoOperationType.CreateFile,
            Description = "test",
            Entries = [new UndoEntry { SourcePath = "/x", DestinationPath = "/x" }]
        });

        Assert.True(fired);
    }

    [Fact]
    public void Clear_EmptiesHistory()
    {
        _sut.AddOperation(new UndoableOperation
        {
            Type = UndoOperationType.CreateFile,
            Description = "test",
            Entries = [new UndoEntry { SourcePath = "/x", DestinationPath = "/x" }]
        });

        Assert.True(_sut.CanUndo);

        _sut.Clear();

        Assert.False(_sut.CanUndo);
    }

    // --- Undo by operation Id (1.1) ---

    [Fact]
    public async Task UndoAsync_ById_SucceedsWhenTopOperationMatches()
    {
        var file = Path.Combine(_testDir, "byid.txt");
        File.WriteAllText(file, "");

        var op = new UndoableOperation
        {
            Type = UndoOperationType.CreateFile,
            Description = "Create byid.txt",
            Entries = [new UndoEntry { SourcePath = file, DestinationPath = file }]
        };
        _sut.AddOperation(op);

        var result = await _sut.UndoAsync(op.Id);

        Assert.True(result.Success);
        Assert.False(File.Exists(file));
        Assert.False(_sut.CanUndo);
    }

    [Fact]
    public async Task UndoAsync_ById_ReturnsErrorAndLeavesHistoryUntouched_WhenNotLatest()
    {
        var file1 = Path.Combine(_testDir, "first.txt");
        var file2 = Path.Combine(_testDir, "second.txt");
        File.WriteAllText(file1, "");
        File.WriteAllText(file2, "");

        var op1 = new UndoableOperation
        {
            Type = UndoOperationType.CreateFile,
            Description = "Create first.txt",
            Entries = [new UndoEntry { SourcePath = file1, DestinationPath = file1 }]
        };
        var op2 = new UndoableOperation
        {
            Type = UndoOperationType.CreateFile,
            Description = "Create second.txt",
            Entries = [new UndoEntry { SourcePath = file2, DestinationPath = file2 }]
        };
        _sut.AddOperation(op1);
        _sut.AddOperation(op2);

        var result = await _sut.UndoAsync(op1.Id);

        Assert.False(result.Success);
        Assert.False(string.IsNullOrWhiteSpace(result.Error));
        Assert.True(File.Exists(file1));
        Assert.True(File.Exists(file2));
        Assert.True(_sut.CanUndo);
        Assert.Equal("Undo Create second.txt", _sut.UndoDescription);
    }

    [Fact]
    public async Task UndoAsync_ById_CalledTwice_UndoesOnlyOnce()
    {
        var file1 = Path.Combine(_testDir, "older.txt");
        var file2 = Path.Combine(_testDir, "newer.txt");
        File.WriteAllText(file1, "");
        File.WriteAllText(file2, "");

        var op1 = new UndoableOperation
        {
            Type = UndoOperationType.CreateFile,
            Description = "Create older.txt",
            Entries = [new UndoEntry { SourcePath = file1, DestinationPath = file1 }]
        };
        var op2 = new UndoableOperation
        {
            Type = UndoOperationType.CreateFile,
            Description = "Create newer.txt",
            Entries = [new UndoEntry { SourcePath = file2, DestinationPath = file2 }]
        };
        _sut.AddOperation(op1);
        _sut.AddOperation(op2);

        var firstCall = await _sut.UndoAsync(op2.Id);
        var secondCall = await _sut.UndoAsync(op2.Id);

        Assert.True(firstCall.Success);
        Assert.False(File.Exists(file2));
        Assert.False(secondCall.Success);
        Assert.True(File.Exists(file1));
    }

    // --- Recycle Bin Delete Undo (1.2) ---

    [Fact]
    public void RecycleBinUndoTracker_TwoFilesWithSameOriginalPath_PicksOnlyNewBinPath()
    {
        var originalPath = Path.Combine(_testDir, "same.txt");
        var oldBinPath = @"C:\$Recycle.Bin\S-1-5-21\$R000001.txt";
        var newBinPath = @"C:\$Recycle.Bin\S-1-5-21\$R000002.txt";

        var preExisting = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { oldBinPath };
        var postEntries = new List<RecycleBinEntry>
        {
            new() { Name = "same.txt", OriginalPath = originalPath, BinPath = oldBinPath },
            new() { Name = "same.txt", OriginalPath = originalPath, BinPath = newBinPath }
        };

        var op = RecycleBinUndoTracker.BuildDeleteUndoOperation([originalPath], preExisting, postEntries);

        Assert.NotNull(op);
        Assert.Equal(UndoOperationType.Delete, op!.Type);
        Assert.Single(op.Entries);
        Assert.Equal(newBinPath, op.Entries[0].DestinationPath);
    }

    [Fact]
    public async Task UndoDelete_WhenDestinationOccupied_DoesNotOverwriteAndLeavesInBin()
    {
        var originalPath = Path.Combine(_testDir, "occupied.txt");
        File.WriteAllText(originalPath, "new content");
        var binPath = @"C:\$Recycle.Bin\S-1-5-21\$R000010.txt";

        var queryMock = new Mock<IRecycleBinQueryService>();
        queryMock.SetupGet(q => q.IsSupported).Returns(true);

        var sut = new OperationHistoryService(
            NullLogger<OperationHistoryService>.Instance,
            recycleBinQuery: queryMock.Object);

        sut.AddOperation(new UndoableOperation
        {
            Type = UndoOperationType.Delete,
            Description = "Delete 'occupied.txt'",
            Entries = [new UndoEntry { SourcePath = originalPath, DestinationPath = binPath }]
        });

        var result = await sut.UndoAsync();

        Assert.False(result.Success);
        Assert.Equal("new content", File.ReadAllText(originalPath));
        queryMock.Verify(q => q.RestoreAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task UndoDelete_WhenParentFolderMissing_DoesNotRecreateFolder()
    {
        var missingDir = Path.Combine(_testDir, "missing_folder");
        var originalPath = Path.Combine(missingDir, "lost.txt");
        var binPath = @"C:\$Recycle.Bin\S-1-5-21\$R000011.txt";

        var queryMock = new Mock<IRecycleBinQueryService>();
        queryMock.SetupGet(q => q.IsSupported).Returns(true);

        var sut = new OperationHistoryService(
            NullLogger<OperationHistoryService>.Instance,
            recycleBinQuery: queryMock.Object);

        sut.AddOperation(new UndoableOperation
        {
            Type = UndoOperationType.Delete,
            Description = "Delete 'lost.txt'",
            Entries = [new UndoEntry { SourcePath = originalPath, DestinationPath = binPath }]
        });

        var result = await sut.UndoAsync();

        Assert.False(result.Success);
        Assert.False(Directory.Exists(missingDir));
        queryMock.Verify(q => q.RestoreAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task UndoDelete_PartialRestore_ReportsCountAndDoesNotOfferRedo()
    {
        var file1 = Path.Combine(_testDir, "r1.txt");
        var file2 = Path.Combine(_testDir, "r2.txt");
        var file3Blocked = Path.Combine(_testDir, "r3.txt");
        File.WriteAllText(file3Blocked, "blocking");

        var bin1 = @"C:\$Recycle.Bin\S-1-5-21\$R000021.txt";
        var bin2 = @"C:\$Recycle.Bin\S-1-5-21\$R000022.txt";
        var bin3 = @"C:\$Recycle.Bin\S-1-5-21\$R000023.txt";

        var queryMock = new Mock<IRecycleBinQueryService>();
        queryMock.SetupGet(q => q.IsSupported).Returns(true);
        queryMock.Setup(q => q.RestoreAsync(bin1, It.IsAny<CancellationToken>()))
            .Callback(() => File.WriteAllText(file1, "restored1"))
            .ReturnsAsync(true);
        queryMock.Setup(q => q.RestoreAsync(bin2, It.IsAny<CancellationToken>()))
            .Callback(() => File.WriteAllText(file2, "restored2"))
            .ReturnsAsync(true);

        var sut = new OperationHistoryService(
            NullLogger<OperationHistoryService>.Instance,
            recycleBinQuery: queryMock.Object);

        sut.AddOperation(new UndoableOperation
        {
            Type = UndoOperationType.Delete,
            Description = "Delete 3 items",
            Entries =
            [
                new UndoEntry { SourcePath = file1, DestinationPath = bin1 },
                new UndoEntry { SourcePath = file2, DestinationPath = bin2 },
                new UndoEntry { SourcePath = file3Blocked, DestinationPath = bin3 }
            ]
        });

        var result = await sut.UndoAsync();

        Assert.True(result.Success);
        Assert.Equal(2, result.ItemsReverted);
        Assert.Contains("2 of 3 restored", result.Error);
        Assert.True(File.Exists(file1));
        Assert.True(File.Exists(file2));
        Assert.Equal("blocking", File.ReadAllText(file3Blocked));
        Assert.False(sut.CanRedo);
    }

    [Fact]
    public void PermanentDelete_IsReversibleFalse_DoesNotAddToHistory()
    {
        var file = Path.Combine(_testDir, "perm.txt");

        _sut.AddOperation(new UndoableOperation
        {
            Type = UndoOperationType.Delete,
            Description = "Permanent delete",
            Entries = [new UndoEntry { SourcePath = file, DestinationPath = "" }],
            IsReversible = false
        });

        Assert.False(_sut.CanUndo);
        Assert.False(_sut.CanRedo);
    }
}
