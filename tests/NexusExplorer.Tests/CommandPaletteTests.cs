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

    [Fact]
    public void Search_IgnoresAccentsAndCase()
    {
        var item = new CommandPaletteItem
        {
            Id = "nav.page",
            Title = "Página de inicio",
            Category = "Navegación",
            Execute = _ => { }
        };

        var results = CommandPaletteSearch.FilterAndRank([item], "pagina");
        Assert.Single(results);
        Assert.Equal("nav.page", results[0].Id);
    }

    [Fact]
    public void Search_OrdersByMatchQuality_AndBoostsRecent()
    {
        var starts = new CommandPaletteItem { Id = "1", Title = "Vista previa", Category = "Vista", Execute = _ => { } };
        var wordStarts = new CommandPaletteItem { Id = "2", Title = "Mostrar vista", Category = "Vista", Execute = _ => { } };
        var contains = new CommandPaletteItem { Id = "3", Title = "Entrevistar", Category = "Vista", Execute = _ => { } };
        var subseq = new CommandPaletteItem { Id = "4", Title = "V-i-s-t-a", Category = "Vista", Execute = _ => { } };

        var results = CommandPaletteSearch.FilterAndRank([subseq, contains, wordStarts, starts], "vista");
        Assert.Equal(["1", "2", "3", "4"], results.Select(r => r.Id).ToArray());

        // Recency boosts wordStarts above another equal-tier item
        var wordA = new CommandPaletteItem { Id = "a", Title = "Abrir carpeta", Category = "Archivos", Execute = _ => { } };
        var wordB = new CommandPaletteItem { Id = "b", Title = "Abrir archivo", Category = "Archivos", Execute = _ => { } };
        var recentResults = CommandPaletteSearch.FilterAndRank([wordA, wordB], "abrir", ["b"]);
        Assert.Equal("b", recentResults[0].Id);
    }

    [Fact]
    public void Search_MatchesEnglishKeywordsEvenWhenTitleIsSpanish()
    {
        var dark = new CommandPaletteItem
        {
            Id = "theme.dark",
            Title = "Tema oscuro",
            Keywords = "theme dark oscuro",
            Category = "Apariencia",
            Execute = _ => { }
        };

        var results = CommandPaletteSearch.FilterAndRank([dark], "dark");
        Assert.Single(results);
    }

    [Fact]
    public void Search_ExcludesUnavailableCommands()
    {
        var disabled = new CommandPaletteItem
        {
            Id = "disabled",
            Title = "Pegar",
            Category = "Archivos",
            CanExecute = () => false,
            Execute = _ => { }
        };

        var results = CommandPaletteSearch.FilterAndRank([disabled], "pegar");
        Assert.Empty(results);
    }

    [Fact]
    public void LooksLikeFilePath_DetectsDriveAndUncPaths()
    {
        Assert.True(CommandPaletteSearch.LooksLikeFilePath(@"C:\Users"));
        Assert.True(CommandPaletteSearch.LooksLikeFilePath(@"\\server\share"));
        Assert.False(CommandPaletteSearch.LooksLikeFilePath("oscuro"));
    }

    [Fact]
    public void Palette_SetsHasOpenDialog_AndDoesNotOpenDuringRenameOrDialog()
    {
        var vm = CreateVm();
        Assert.False(vm.HasOpenDialog);

        vm.OpenCommandPalette();
        Assert.True(vm.CommandPalette.IsOpen);
        Assert.True(vm.HasOpenDialog);

        vm.CommandPalette.Close();
        Assert.False(vm.CommandPalette.IsOpen);
        Assert.False(vm.HasOpenDialog);

        vm.IsRenaming = true;
        vm.OpenCommandPalette();
        Assert.False(vm.CommandPalette.IsOpen);
    }

    [Fact]
    public void Palette_CtrlEnterOnFolder_OpensInNewTab()
    {
        string? openedPath = null;
        bool? openedNewTab = null;
        var folderItem = new CommandPaletteItem
        {
            Id = "folder.pinned:C:\\Docs",
            Title = "Docs",
            Subtitle = @"C:\Docs",
            Category = "Folders",
            IsFolder = true,
            Execute = newTab =>
            {
                openedPath = @"C:\Docs";
                openedNewTab = newTab;
            }
        };

        var palette = new CommandPaletteViewModel(
            () => [folderItem],
            () => [],
            (_, _) => { });

        palette.Open();
        palette.ExecuteSelected(openInNewTab: true);

        Assert.Equal(@"C:\Docs", openedPath);
        Assert.True(openedNewTab);
        Assert.False(palette.IsOpen);
    }
}
