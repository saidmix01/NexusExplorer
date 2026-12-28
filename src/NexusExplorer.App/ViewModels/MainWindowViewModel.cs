using System.Collections.ObjectModel;
using System.Runtime.Versioning;
using NexusExplorer.App.Collections;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using NexusExplorer.App.Services;
using NexusExplorer.Core.Abstractions;
using NexusExplorer.Core.Models;
using NexusExplorer.Core.Models.Projects;

namespace NexusExplorer.App.ViewModels;

public partial class MainWindowViewModel : ObservableObject
{
    private readonly IFileSystemService _fileSystemService;
    private readonly ITabService _tabService;
    private readonly IPlatformService _platformService;
    private readonly IPreviewService _previewService;
    private readonly IFileOperationService _fileOpService;
    private readonly IClipboardService _clipboardService;
    private readonly ISearchService _searchService;
    private readonly IOperationHistoryService _historyService;
    private readonly ISendToService _sendToService;
    private readonly IRecycleBinQueryService? _recycleBinQuery;
    private readonly IRecentFoldersService? _recentFoldersService;
    private CancellationTokenSource? _recentDwellCts;
    private readonly IFileWatcherService _fileWatcherService;
    private readonly IStatePersistenceService _statePersistence;
    private readonly IFolderColorService _folderColorService;
    private readonly IFilePropertiesService _filePropertiesService;
    private readonly IFileOperationManager _fileOperationManager;
    private readonly IEditorService _editorService;
    private readonly ITerminalDiscoveryService _terminalDiscovery;
    private readonly ITerminalLauncher _terminalLauncher;
    private readonly IGlobalHotkeyService _globalHotkeyService;
    private readonly IProjectDetectionService? _projectDetectionService;
    private readonly IShellNewTemplateService? _shellNewTemplateService;
    private readonly ILogger<MainWindowViewModel> _logger;

    private CancellationTokenSource? _loadCts;
    private CancellationTokenSource? _previewCts;
    private CancellationTokenSource? _searchCts;
    private readonly List<string> _pinnedFavorites = [];

    [ObservableProperty]
    private string _currentPath = string.Empty;

    [ObservableProperty]
    private string _addressBarText = string.Empty;

    [ObservableProperty]
    private string _statusText = Resources.Strings.Ready;

    [ObservableProperty]
    private int _itemCount;

    [ObservableProperty]
    private FileSystemItem? _selectedItem;

    [ObservableProperty]
    private bool _isPreviewVisible;

    [ObservableProperty]
    private bool _showColorColumn;

    [ObservableProperty]
    private bool _isCurrentFolderProject;

    private CancellationTokenSource? _projectDetectCts;

    [ObservableProperty]
    private bool _isLoading;

    [ObservableProperty]
    private bool _isEmpty;

    [ObservableProperty]
    private bool _hasError;

    [ObservableProperty]
    private string _errorMessage = string.Empty;

    [ObservableProperty]
    private bool _isAddressBarEditing;

    // --- Preview state ---

    [ObservableProperty]
    private bool _isPreviewLoading;

    [ObservableProperty]
    private PreviewType _previewType;

    [ObservableProperty]
    private string? _previewTextContent;

    [ObservableProperty]
    private string? _previewImagePath;

    /// <summary>Decoded preview image, loaded off the UI thread.</summary>
    [ObservableProperty]
    private Avalonia.Media.Imaging.Bitmap? _previewBitmap;

    [ObservableProperty]
    private string? _previewFileName;

    [ObservableProperty]
    private string? _previewFileType;

    [ObservableProperty]
    private long? _previewFileSize;

    [ObservableProperty]
    private DateTime? _previewLastModified;

    [ObservableProperty]
    private string? _previewFullPath;

    [ObservableProperty]
    private int? _previewImageWidth;

    [ObservableProperty]
    private int? _previewImageHeight;

    [ObservableProperty]
    private DateTime? _previewCreated;

    /// <summary>Rich label/value metadata rows shown in the preview panel.</summary>
    public ObservableCollection<PreviewMetadataEntry> PreviewMetadata { get; } = [];

    [ObservableProperty]
    private bool _hasPreviewError;

    [ObservableProperty]
    private string? _previewErrorMessage;

    // --- Layout state ---

    [ObservableProperty]
    private LayoutMode _layoutMode = LayoutMode.ExplorerOnly;

    [ObservableProperty]
    private SplitOrientation _splitOrientation = SplitOrientation.Horizontal;

    private double _splitRatio = 0.6;

    /// <summary>
    /// The proportion of the split devoted to the first pane (Explorer).
    /// Clamped to [0.2, 0.8].
    /// </summary>
    public double SplitRatio
    {
        get => _splitRatio;
        set
        {
            var clamped = Math.Clamp(value, 0.2, 0.8);
            if (Math.Abs(_splitRatio - clamped) < 0.001) return;
            _splitRatio = clamped;
            OnPropertyChanged();
            if (_tabService?.ActiveTab is not null)
                _tabService.ActiveTab.SplitRatio = _splitRatio;
        }
    }

    [ObservableProperty]
    private bool _isExplorerVisible = true;

    [ObservableProperty]
    private bool _isTerminalVisible;

    // --- File operation state ---

    [ObservableProperty]
    private bool _isOperationInProgress;

    [ObservableProperty]
    private string? _operationTitle;

    [ObservableProperty]
    private string? _operationStatusText;

    [ObservableProperty]
    private string? _operationSpeedText;

    [ObservableProperty]
    private double _operationProgress;

    [ObservableProperty]
    private bool _isRenaming;

    [ObservableProperty]
    private string _renameText = string.Empty;

    [ObservableProperty]
    private bool _isDeleteConfirmationVisible;

    [ObservableProperty]
    private string _deleteConfirmationMessage = string.Empty;

    // --- File Operation Center state ---

    [ObservableProperty]
    private bool _isFileOperationCenterVisible;

    [ObservableProperty]
    private bool _isCloseConfirmationVisible;

    [ObservableProperty]
    private string _closeConfirmationMessage = string.Empty;

    private bool _fileOperationsWereActive;

    public ObservableCollection<FileOperation> Operations =>
        _fileOperationManager?.Operations ?? EmptyOperations;

    public bool HasActiveOperations =>
        _fileOperationManager?.HasActiveOperations ?? false;

    public bool IsOperationIndicatorVisible => HasActiveOperations && !IsFileOperationCenterVisible;

    public double OverallProgress
    {
        get
        {
            var active = GetActiveOperations();
            if (active.Count == 0) return 0;
            return active.Average(o => o.ProgressPercentage);
        }
    }

    public string OperationSummaryText
    {
        get
        {
            var active = GetActiveOperations();
            if (active.Count == 0) return string.Empty;

            var percent = active.Average(o => o.ProgressPercentage);
            return active.Count == 1
                ? $"1 operation in progress · {percent:F0}%"
                : $"{active.Count} operations in progress · {percent:F0}%";
        }
    }

    private List<FileOperation> GetActiveOperations()
    {
        if (_fileOperationManager is null) return [];

        return _fileOperationManager.Operations
            .Where(o => o.Status is FileOperationStatus.Pending or FileOperationStatus.Running)
            .ToList();
    }

    /// <summary>
    /// Raised after active operations have been cancelled so the App can shut down.
    /// </summary>
    public event Action? ApplicationExitRequested;

    private static readonly ObservableCollection<FileOperation> EmptyOperations = new();

    // --- Create Folder/File dialog state ---

    [ObservableProperty]
    private bool _isCreateDialogVisible;

    [ObservableProperty]
    private string _createDialogTitle = "New Folder";

    [ObservableProperty]
    private string _createDialogName = "New Folder";

    [ObservableProperty]
    private string _createDialogError = string.Empty;

    private bool _isCreateDialogForFolder = true;

    // --- Sidebar group dialog state ---

    [ObservableProperty]
    private bool _isGroupDialogVisible;

    [ObservableProperty]
    private string _groupDialogTitle = "New Group";

    [ObservableProperty]
    private string _groupDialogName = string.Empty;

    [ObservableProperty]
    private string _groupDialogError = string.Empty;

    [ObservableProperty]
    private string _groupDialogConfirmText = "Create";

    private SidebarGroup? _groupDialogTarget;

    // --- Move To / Copy To dialog ---

    [ObservableProperty]
    private bool _isMoveToDialogVisible;

    [ObservableProperty]
    private string _moveToCurrentPath = string.Empty;

    [ObservableProperty]
    private string _moveToDialogTitle = "Move To";

    public ObservableCollection<FileSystemItem> MoveToItems { get; } = [];

    private bool _isMoveToModeCopy;

    [ObservableProperty]
    private bool _isConflictResolutionVisible;

    [ObservableProperty]
    private string _conflictMessage = string.Empty;

    [ObservableProperty]
    private string _conflictSourceInfo = string.Empty;

    [ObservableProperty]
    private string _conflictDestinationInfo = string.Empty;

    [ObservableProperty]
    private bool _applyConflictToAll;

    private TaskCompletionSource<(ConflictAction Action, bool ApplyToAll)>? _conflictTcs;
    private readonly SemaphoreSlim _conflictDialogLock = new(1, 1);
    private bool _suppressSearchClearReload;

    [ObservableProperty]
    private NavigationItem? _activeSidebarItem;

    [ObservableProperty]
    private ExplorerViewMode _viewMode = ExplorerViewMode.Details;

    /// <summary>
    /// Whether the content area shows the normal file listing or the Project Explorer.
    /// Persisted per tab; the normal file navigation always remains available.
    /// </summary>
    [ObservableProperty]
    private ExplorerContentMode _contentMode = ExplorerContentMode.Files;

    private enum PendingDeleteMode
    {
        Recycle,
        Permanent,
        EmptyRecycleBin,
        DeleteFromRecycleBin
    }

    private sealed record PendingDelete(PendingDeleteMode Mode, IReadOnlyList<string> Paths);

    private PendingDelete? _pendingDelete;

    public bool HasOpenDialog =>
        IsDeleteConfirmationVisible ||
        IsCloseConfirmationVisible ||
        IsCreateDialogVisible ||
        IsGroupDialogVisible ||
        IsMoveToDialogVisible ||
        IsConflictResolutionVisible ||
        IsQuickLookVisible ||
        CommandPalette.IsOpen;

    partial void OnCurrentPathChanged(string value)
    {
        PrimaryPane.CurrentPath = value;
        OnPropertyChanged(nameof(IsRecycleBinView));
        OnPropertyChanged(nameof(IsThisPCView));
        OnPropertyChanged(nameof(IsHomeView));
        OnPropertyChanged(nameof(IsFilesViewVisible));
        OnPropertyChanged(nameof(IsProjectViewVisible));
        OnPropertyChanged(nameof(IsActionBarVisible));
        OnPropertyChanged(nameof(IsPreviewPanelVisible));
        OnPropertyChanged(nameof(IsStatusBarVisible));
        OnPropertyChanged(nameof(CanModifyCurrentDirectory));
        UpdateActiveSidebarItem(value);
        CutSelectedCommand.NotifyCanExecuteChanged();
        CopySelectedCommand.NotifyCanExecuteChanged();
        PasteCommand.NotifyCanExecuteChanged();
        StartRenameCommand.NotifyCanExecuteChanged();
        DuplicateSelectedCommand.NotifyCanExecuteChanged();
        CompressSelectedCommand.NotifyCanExecuteChanged();
        ShowMoveToCommand.NotifyCanExecuteChanged();
        ShowCopyToCommand.NotifyCanExecuteChanged();
        NotifySelectionStateChanged();

        // Persist navigation (the active tab's path changed) so the restored session matches.
        ScheduleSessionSave();

        // Keep the Project Explorer in sync when navigating while it is the active content.
        if (ContentMode == ExplorerContentMode.Project)
            _ = ProjectExplorer.LoadAsync(value);

        _ = DetectCurrentFolderProjectAsync(value);
    }

    public bool IsProjectToggleVisible => IsCurrentFolderProject || ContentMode == ExplorerContentMode.Project;

    partial void OnIsCurrentFolderProjectChanged(bool value) =>
        OnPropertyChanged(nameof(IsProjectToggleVisible));

    partial void OnShowColorColumnChanged(bool value) => ScheduleSessionSave();

    [RelayCommand]
    private void ToggleShowColorColumn() => ShowColorColumn = !ShowColorColumn;

    private async Task DetectCurrentFolderProjectAsync(string path)
    {
        _projectDetectCts?.Cancel();
        _projectDetectCts?.Dispose();
        _projectDetectCts = new CancellationTokenSource();
        var ct = _projectDetectCts.Token;

        if (_projectDetectionService is null || string.IsNullOrWhiteSpace(path) || VirtualPaths.IsVirtual(path))
        {
            IsCurrentFolderProject = false;
            return;
        }

        try
        {
            var info = await _projectDetectionService.DetectAsync(path, ct);
            if (!ct.IsCancellationRequested)
                IsCurrentFolderProject = info is not null;
        }
        catch (OperationCanceledException)
        {
            // Superseded by newer navigation.
        }
        catch
        {
            if (!ct.IsCancellationRequested)
                IsCurrentFolderProject = false;
        }
    }

    public void RefreshClipboardState()
    {
        OnPropertyChanged(nameof(HasClipboardContent));
        OnPropertyChanged(nameof(ClipboardCount));
        OnPropertyChanged(nameof(CanPaste));
    }

    public bool HasClipboardContent => _clipboardService?.HasContent ?? false;
    public int ClipboardCount => _clipboardService?.Count ?? 0;

    public bool HasSelection => SelectedItems.Count > 0 || SelectedItem is not null;

    public bool CanCreateInCurrentDirectory => CanModifyCurrentDirectory && !VirtualPaths.IsVirtual(CurrentPath);

    public bool CanPaste => CanCreateInCurrentDirectory && HasClipboardContent;

    public bool CanCopyOrCutSelection => CanCreateInCurrentDirectory && HasSelection;

    public bool CanRenameSelection
    {
        get
        {
            if (!CanCreateInCurrentDirectory)
                return false;

            if (SelectedItems.Count == 1)
                return !SelectedItems[0].IsGroupHeader && SelectedItems[0].Type != FileSystemItemType.Drive;

            return SelectedItems.Count == 0
                && SelectedItem is { IsGroupHeader: false } single
                && single.Type != FileSystemItemType.Drive;
        }
    }

    public bool CanDeleteSelection => CanCreateInCurrentDirectory && GetDeletableSelectedPaths().Count > 0;

    private bool _selectionNotifyQueued;

    /// <summary>
    /// The views refill SelectedItems one item at a time. Recomputing the whole selection on each
    /// one is quadratic and freezes the window with Ctrl+A in a large folder, so do it once.
    /// </summary>
    private void QueueSelectionStateChanged()
    {
        if (_selectionNotifyQueued) return;
        _selectionNotifyQueued = true;
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            _selectionNotifyQueued = false;
            NotifySelectionStateChanged();
        });
    }

    private void NotifySelectionStateChanged()
    {
        OnPropertyChanged(nameof(HasSelection));
        OnPropertyChanged(nameof(CanCreateInCurrentDirectory));
        OnPropertyChanged(nameof(CanPaste));
        OnPropertyChanged(nameof(CanCopyOrCutSelection));
        OnPropertyChanged(nameof(CanRenameSelection));
        OnPropertyChanged(nameof(CanDeleteSelection));
        UpdateSelectionStatusText();
    }

    private void UpdateSelectionStatusText()
    {
        if (IsLoading || HasError)
            return;

        var selected = SelectedItems.Where(i => !i.IsGroupHeader).ToList();
        if (selected.Count == 0 && SelectedItem is { IsGroupHeader: false } single)
            selected = [single];

        if (selected.Count > 0)
        {
            var totalBytes = selected
                .Where(i => i.Type is not FileSystemItemType.Directory and not FileSystemItemType.Drive && i.Size > 0)
                .Sum(i => i.Size ?? 0);

            StatusText = totalBytes > 0
                ? Resources.Strings.Format(nameof(Resources.Strings.SelectedWithSizeFormat), selected.Count, FileSizeConverter.Format(totalBytes))
                : Resources.Strings.Format(nameof(Resources.Strings.SelectedFormat), selected.Count);
        }
        else
        {
            StatusText = FormatItemCountStatus(ItemCount);
        }
    }

    private static string FormatItemCountStatus(int count) => count switch
    {
        0 => Resources.Strings.FolderIsEmpty,
        1 => Resources.Strings.ItemSingular,
        _ => Resources.Strings.Format(nameof(Resources.Strings.ItemsPluralFormat), count)
    };

    [ObservableProperty]
    private string _searchQuery = string.Empty;

    [ObservableProperty]
    private bool _isSearchActive;

    [ObservableProperty]
    private FileSortMode _sortMode = FileSortMode.Name;

    [ObservableProperty]
    private SortDirection _sortDirection = SortDirection.Ascending;

    [ObservableProperty]
    private FileGroupMode _groupMode = FileGroupMode.None;

    [ObservableProperty]
    private bool _showHiddenFiles = false;

    [ObservableProperty]
    private bool _showItemInfo = false;

    [ObservableProperty]
    private ThemeMode _currentTheme = ThemeMode.System;

    [ObservableProperty]
    private AccentColor _currentAccent = AccentColor.Blue;

    [ObservableProperty]
    private AppLanguage _currentLanguage = AppLanguage.System;

    [ObservableProperty]
    private bool _isLanguageRestartHintVisible;

    private AppLanguage _startupLanguage = AppLanguage.System;

    partial void OnCurrentLanguageChanged(AppLanguage value)
    {
        IsLanguageRestartHintVisible = value != _startupLanguage;
        ScheduleSessionSave();
    }

    /// <summary>Selected section in the Settings window: 0=Appearance, 1=Default Manager, 2=Shortcuts.</summary>
    [ObservableProperty]
    private int _settingsTabIndex;

    [ObservableProperty]
    private double _iconZoomLevel = 50;

    // Computed icon dimensions based on ViewMode + IconZoomLevel
    public int ComputedIconSize => ComputeIconSize();
    public double ComputedItemWidth => ComputeItemWidth();
    public double ComputedFontSize => ComputeFontSize();

    partial void OnIconZoomLevelChanged(double value)
    {
        OnPropertyChanged(nameof(ComputedIconSize));
        OnPropertyChanged(nameof(ComputedItemWidth));
        OnPropertyChanged(nameof(ComputedFontSize));
    }

    partial void OnIsFileOperationCenterVisibleChanged(bool value) =>
        OnPropertyChanged(nameof(IsOperationIndicatorVisible));

    partial void OnCurrentThemeChanged(ThemeMode value)
    {
        ThemeService.Instance.ApplyTheme(value, CurrentAccent);
        RefreshTabThemeBindings();
        ScheduleSessionSave();
    }

    partial void OnCurrentAccentChanged(AccentColor value)
    {
        ThemeService.Instance.ApplyTheme(CurrentTheme, value);
        RefreshTabThemeBindings();
        ScheduleSessionSave();
    }

    private void RefreshTabThemeBindings()
    {
        // Force tab binding converters to re-evaluate with new theme colors.
        // Temporarily toggle IsActive to trigger PropertyChanged notification.
        foreach (var tab in Tabs)
        {
            var wasActive = tab.IsActive;
            tab.IsActive = !wasActive;
            tab.IsActive = wasActive;
            // Also re-notify FolderColor for the border converter
            var color = tab.FolderColor;
            tab.FolderColor = null;
            tab.FolderColor = color;
        }
    }

    partial void OnViewModeChanged(ExplorerViewMode value)
    {
        OnPropertyChanged(nameof(ComputedIconSize));
        OnPropertyChanged(nameof(ComputedItemWidth));
        OnPropertyChanged(nameof(ComputedFontSize));
    }

    partial void OnContentModeChanged(ExplorerContentMode value)
    {
        OnPropertyChanged(nameof(IsProjectToggleVisible));
        OnPropertyChanged(nameof(IsFilesViewVisible));
        OnPropertyChanged(nameof(IsProjectViewVisible));
        OnPropertyChanged(nameof(IsActionBarVisible));

        // Persist on the active tab like the other per-tab view state.
        if (_tabService?.ActiveTab is { } tab)
            tab.ContentMode = value;

        if (value == ExplorerContentMode.Project)
            _ = ProjectExplorer.LoadAsync(CurrentPath);
        else
            ProjectExplorer.Clear();
    }

    /// <summary>Shows the normal file listing. Project detection has no effect on it.</summary>
    [RelayCommand]
    private void ShowFilesContent() => ContentMode = ExplorerContentMode.Files;

    /// <summary>Shows the Project Explorer logical view for the current folder.</summary>
    [RelayCommand]
    private void ShowProjectContent() => ContentMode = ExplorerContentMode.Project;

    private int ComputeIconSize()
    {
        double baseSize = ViewMode switch
        {
            ExplorerViewMode.ExtraLargeIcons => 96.0,
            ExplorerViewMode.LargeIcons => 64.0,
            ExplorerViewMode.MediumIcons => 48.0,
            ExplorerViewMode.SmallIcons => 32.0,
            _ => 48.0
        };
        var factor = 0.5 + (IconZoomLevel / 100.0) * 1.5;
        return (int)Math.Clamp(baseSize * factor, 16.0, 256.0);
    }

    private double ComputeItemWidth()
    {
        double baseWidth = ViewMode switch
        {
            ExplorerViewMode.ExtraLargeIcons => 140.0,
            ExplorerViewMode.LargeIcons => 100.0,
            ExplorerViewMode.MediumIcons => 80.0,
            ExplorerViewMode.SmallIcons => 60.0,
            _ => 80.0
        };
        var factor = 0.5 + (IconZoomLevel / 100.0) * 1.5;
        return Math.Clamp(baseWidth * factor, 50.0, 300.0);
    }

    private double ComputeFontSize()
    {
        double baseFontSize = ViewMode switch
        {
            ExplorerViewMode.ExtraLargeIcons => 13.0,
            ExplorerViewMode.LargeIcons => 12.0,
            ExplorerViewMode.MediumIcons => 11.0,
            ExplorerViewMode.SmallIcons => 10.0,
            _ => 11.0
        };
        var factor = 0.8 + (IconZoomLevel / 100.0) * 0.5;
        return Math.Clamp(baseFontSize * factor, 9.0, 18.0);
    }

    public FilePaneViewModel PrimaryPane { get; }
    public FilePaneViewModel SecondaryPane { get; }
    public FilePaneViewModel ActivePane { get; private set; }

    [ObservableProperty]
    private bool _isDualPane;

    public FilePaneViewModel OtherPane => ReferenceEquals(ActivePane, PrimaryPane) ? SecondaryPane : PrimaryPane;

    public ObservableCollection<FileSystemItem> SelectedItems => ActivePane.SelectedItems;

    public TerminalViewModel Terminal { get; }

    /// <summary>Project Explorer child view model (logical project view for the active folder).</summary>
    public ProjectExplorerViewModel ProjectExplorer { get; }

    public BulkObservableCollection<FileSystemItem> Items => ActivePane.Items;
    public ObservableCollection<SidebarGroup> SidebarGroups { get; } = [];

    /// <summary>User-created (non-system) sidebar groups, used by the "Add to Sidebar Group" submenu.</summary>
    public IReadOnlyList<SidebarGroup> CustomGroups => SidebarGroups.Where(g => !g.IsSystem).ToList();

    public ObservableCollection<TabItem> Tabs { get; } = [];
    public ObservableCollection<BreadcrumbItem> Breadcrumbs { get; } = [];

    public MainWindowViewModel(
        IFileSystemService fileSystemService,
        ITabService tabService,
        IPlatformService platformService,
        IPreviewService previewService,
        ITerminalSessionService terminalSessionService,
        IFileOperationService fileOpService,
        IClipboardService clipboardService,
        ISearchService searchService,
        IOperationHistoryService historyService,
        ICompressionService compressionService,
        ISendToService sendToService,
        IFileWatcherService fileWatcherService,
        IStatePersistenceService statePersistence,
        IFolderColorService folderColorService,
        IFilePropertiesService filePropertiesService,
        IFileOperationManager fileOperationManager,
        IEditorService editorService,
        ITerminalDiscoveryService terminalDiscovery,
        ITerminalLauncher terminalLauncher,
        IGlobalHotkeyService globalHotkeyService,
        IRecycleBinQueryService? recycleBinQuery = null,
        IProjectDetectionService? projectDetectionService = null,
        IShellNewTemplateService? shellNewTemplateService = null,
        IRecentFoldersService? recentFoldersService = null,
        ILogger<MainWindowViewModel>? logger = null)
    {
        StartupTiming.Mark("MainWindowViewModel ctor begin");
        _fileSystemService = fileSystemService;
        _tabService = tabService;
        _platformService = platformService;
        _previewService = previewService;
        _fileOpService = fileOpService;
        _clipboardService = clipboardService;
        _searchService = searchService;
        _historyService = historyService;
        // compressionService is now owned by the FileOperationManager; kept as a ctor param
        // for DI/signature stability but no longer stored on the view model.
        _ = compressionService;
        _sendToService = sendToService;
        _fileWatcherService = fileWatcherService;
        _statePersistence = statePersistence;
        _folderColorService = folderColorService;
        _filePropertiesService = filePropertiesService;
        _fileOperationManager = fileOperationManager;
        _fileOperationManager.Changed += OnFileOperationsChanged;
        _editorService = editorService;
        _terminalDiscovery = terminalDiscovery;
        _terminalLauncher = terminalLauncher;
        _globalHotkeyService = globalHotkeyService;
        _projectDetectionService = projectDetectionService;
        _shellNewTemplateService = shellNewTemplateService;
        _recycleBinQuery = recycleBinQuery;
        _recentFoldersService = recentFoldersService;
        _logger = logger ?? NullLogger<MainWindowViewModel>.Instance;

        PrimaryPane = new FilePaneViewModel(
            "Primary",
            _fileSystemService,
            _searchService,
            _folderColorService,
            _fileWatcherService,
            _logger);
        SecondaryPane = new FilePaneViewModel(
            "Secondary",
            _fileSystemService,
            _searchService,
            _folderColorService,
            null,
            _logger)
        {
            IsActive = false
        };
        ActivePane = PrimaryPane;

        // Project Explorer: a logical view over the active folder. It reuses this view model's
        // existing navigation/open pipeline for file mapping instead of duplicating it.
        // When no detection service is available (e.g. unit tests), fall back to an inert instance.
        ProjectExplorer = _projectDetectionService is null
            ? new ProjectExplorerViewModel()
            : new ProjectExplorerViewModel(
                _projectDetectionService,
                openFolderAsync: path =>
                {
                    _tabService.ActiveTab.NavigateTo(path);
                    LoadDirectory(path);
                    return Task.CompletedTask;
                },
                openFileAsync: async path =>
                {
                    try
                    {
                        await _platformService.OpenWithDefaultAsync(path);
                    }
                    catch (Exception ex)
                    {
                        StatusText = Resources.Strings.Format(nameof(Resources.Strings.CannotOpenFileFormat), ex.Message);
                    }
                },
                // Reuse the existing terminal-run pipeline so Project Explorer can actually run
                // scripts/commands instead of only describing them.
                runCommandAsync: command => RunProjectCommandInTerminalAsync(command));
        Toast = new ToastViewModel(UndoByIdFromToastAsync);
        CommandPalette = new CommandPaletteViewModel(
            buildBaseItems: () => Helpers.CommandPaletteRegistry.BuildCommands(this),
            getPinnedFolderPaths: () =>
            {
                var favs = FindGroup(SidebarGroupIds.Favorites)?.Items
                    .Where(i => !VirtualPaths.IsVirtual(i.Path))
                    .Select(i => i.Path)
                    .ToList();
                return favs ?? [];
            },
            openFolder: OpenLocationFromPalette,
            recentFoldersService: _recentFoldersService);
        CommandPalette.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(CommandPaletteViewModel.IsOpen))
                OnPropertyChanged(nameof(HasOpenDialog));
        };
        Home = new HomeViewModel(
            getPinnedItems: () => FindGroup(SidebarGroupIds.Favorites)?.Items ?? [],
            getDriveItems: () =>
            {
                var locs = FindGroup(SidebarGroupIds.Locations)?.Items
                    .Where(i => i.Kind is NavigationItemKind.Drive or NavigationItemKind.Network)
                    ?? [];
                var nets = FindGroup(SidebarGroupIds.Network)?.Items
                    .Where(i => i.Kind is NavigationItemKind.Drive or NavigationItemKind.Network)
                    ?? [];
                return locs.Concat(nets);
            },
            recentFoldersService: _recentFoldersService,
            openFolder: (path, inNewTab) =>
            {
                if (inNewTab)
                {
                    _tabService.CreateTab(path);
                }
                else
                {
                    _tabService.ActiveTab.NavigateTo(path);
                    LoadDirectory(path);
                }
            },
            pinFolder: path => PinToFavorites(path),
            unpinFolder: path => UnpinFromFavorites(path),
            isPinned: IsPinned);
        _historyService.HistoryChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(CanUndo));
            OnPropertyChanged(nameof(UndoDescription));
            OnPropertyChanged(nameof(CanRedo));
            OnPropertyChanged(nameof(RedoDescription));
            Toast.ClearUndo();
        };
        _clipboardService.ClipboardChanged += (s, e) =>
        {
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                OnPropertyChanged(nameof(HasClipboardContent));
                OnPropertyChanged(nameof(ClipboardCount));
                OnPropertyChanged(nameof(CanPaste));
            });
        };
        _fileWatcherService.Changed += OnFileWatcherChanged;
        Terminal = new TerminalViewModel(terminalSessionService);
        Terminal.TerminalDirectoryChanged += OnTerminalDirectoryChanged;
        Terminal.TerminalCloseRequested += OnTerminalCloseRequested;

        _tabService.TabsChanged += OnTabsChanged;
        _tabService.ActiveTabChanged += OnActiveTabChanged;

        SidebarGroups.CollectionChanged += (_, _) => OnPropertyChanged(nameof(CustomGroups));
        SelectedItems.CollectionChanged += (_, _) => QueueSelectionStateChanged();
        ThemeService.Instance.ThemeApplied += RefreshTabThemeBindings;

        LoadSidebarAsync();
        LoadFolderColorPresets();
        _ = LoadSecondaryDataAsync();

        // Restore session or create initial tab at home
        _ = RestoreSessionAsync();
        StartupTiming.Mark("MainWindowViewModel ctor end");
    }

    /// <summary>
    /// Loads non-critical startup data (installed editors and Send To targets)
    /// off the UI thread after the window is created. These are only needed when
    /// the user opens the "Open with" or "Send to" menus, so they must not delay
    /// the appearance of the main window.
    /// </summary>
    private async Task LoadSecondaryDataAsync()
    {
        try
        {
            var editors = await Task.Run(_editorService.GetInstalledEditors);
            foreach (var editor in editors)
                InstalledEditors.Add(editor);
        }
        catch
        {
            // Editor discovery is non-critical — ignore failures.
        }

        try
        {
            var targets = await Task.Run(_sendToService.GetTargets);
            foreach (var target in targets)
                SendToTargets.Add(target);
        }
        catch
        {
            // Send To discovery is non-critical — ignore failures.
        }

        try
        {
            var profiles = await Task.Run(_terminalDiscovery.Discover);
            foreach (var profile in profiles)
                AvailableTerminalProfiles.Add(profile);
        }
        catch (Exception ex)
        {
            // Terminal discovery is non-critical — the submenu just stays empty.
            _logger.LogWarning(ex, "Terminal discovery failed.");
        }

        // Build the dynamic "New" submenu up front (like Send To above) so HasNewMenuItems is
        // already true before any context menu opens — otherwise the menu evaluates visibility
        // before the async load finishes and the submenu never shows on first open.
        await LoadNewMenuItemsAsync();
    }

    /// <summary>
    /// Design-time constructor.
    /// </summary>
    public MainWindowViewModel()
    {
        PrimaryPane = new FilePaneViewModel("Primary", null!, null!);
        SecondaryPane = new FilePaneViewModel("Secondary", null!, null!) { IsActive = false };
        ActivePane = PrimaryPane;
        Toast = new ToastViewModel(_ => Task.FromResult(UndoResult.NoOperation()));
        CommandPalette = new CommandPaletteViewModel(() => [], () => [], (_, _) => { });
        Home = new HomeViewModel();
        _fileSystemService = null!;
        _tabService = null!;
        _platformService = null!;
        _previewService = null!;
        _fileOpService = null!;
        _clipboardService = null!;
        _searchService = null!;
        _historyService = null!;
        _sendToService = null!;
        _fileWatcherService = null!;
        _statePersistence = null!;
        _folderColorService = null!;
        _filePropertiesService = null!;
        _fileOperationManager = null!;
        _editorService = null!;
        _terminalDiscovery = null!;
        _terminalLauncher = null!;
        _globalHotkeyService = null!;
        _projectDetectionService = null!;
        _logger = NullLogger<MainWindowViewModel>.Instance;
        Terminal = new TerminalViewModel();
        ProjectExplorer = new ProjectExplorerViewModel();
    }

    public bool CanGoBack => _tabService?.ActiveTab?.CanGoBack ?? false;
    public bool CanGoForward => _tabService?.ActiveTab?.CanGoForward ?? false;
    public bool CanGoUp => _tabService?.ActiveTab?.CanGoUp ?? false;

    // --- Selection changed handler ---

    private void UpdateActiveSidebarItem(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            ActiveSidebarItem = null;
            return;
        }

        var normalizedTarget = NormalizeSidebarPath(path);
        foreach (var group in SidebarGroups)
        {
            foreach (var item in group.Items)
            {
                if (!string.IsNullOrWhiteSpace(item.Path)
                    && string.Equals(NormalizeSidebarPath(item.Path), normalizedTarget, StringComparison.OrdinalIgnoreCase))
                {
                    ActiveSidebarItem = item;
                    return;
                }
            }
        }
        ActiveSidebarItem = null;
    }

    private static string NormalizeSidebarPath(string path)
    {
        if (VirtualPaths.IsVirtual(path))
            return path;
        try
        {
            var full = Path.GetFullPath(path);
            var root = Path.GetPathRoot(full);
            if (string.Equals(full, root, StringComparison.OrdinalIgnoreCase))
                return full;
            return Path.TrimEndingDirectorySeparator(full);
        }
        catch
        {
            return path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }
    }

    partial void OnSelectedItemChanged(FileSystemItem? value)
    {
        PrimaryPane.SelectedItem = value;
        if (_tabService?.ActiveTab is not null)
        {
            _tabService.ActiveTab.SelectedItem = value;
            if (!IsLoading)
                _tabService.ActiveTab.SelectedItemPath = value?.Path;
        }

        if (IsPreviewVisible)
            LoadPreviewAsync(value);

        NotifySelectionStateChanged();
    }

    partial void OnIsPreviewVisibleChanged(bool value)
    {
        OnPropertyChanged(nameof(IsPreviewPanelVisible));
        if (value && SelectedItem is not null)
            LoadPreviewAsync(SelectedItem);
        else if (!value)
            ClearPreview();
    }

    // --- Navigation commands (operate on active tab) ---

    [RelayCommand]
    private void GoBack()
    {
        if (_tabService.ActiveTab is not { } tab) return;
        var path = tab.GoBack();
        if (path is not null)
            LoadDirectory(path);
    }

    [RelayCommand]
    private void GoForward()
    {
        if (_tabService.ActiveTab is not { } tab) return;
        var path = tab.GoForward();
        if (path is not null)
            LoadDirectory(path);
    }

    [RelayCommand]
    private void GoUp()
    {
        if (_tabService.ActiveTab is not { } tab) return;
        var path = tab.GoUp();
        if (path is not null)
            LoadDirectory(path);
    }

    [RelayCommand]
    private void Refresh()
    {
        if (_tabService.ActiveTab is not { } tab) return;
        var path = tab.Refresh();
        LoadDirectory(path);
    }

    /// <summary>
    /// Returns true if the active tab has a terminal session with a running process.
    /// Uses the TerminalViewModel's reactive IsSessionActive property to avoid
    /// calling native Win32 APIs on the UI thread.
    /// </summary>
    private bool IsCurrentTabTerminalBusy()
    {
        return Terminal.IsTerminalOpen && Terminal.IsSessionActive;
    }

    [RelayCommand]
    private void NavigateTo(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return;
        _tabService.ActiveTab.NavigateTo(path);
        LoadDirectory(path);
    }

    [RelayCommand]
    private void NavigateToAddress(string? addressBarText)
    {
        var path = (addressBarText ?? AddressBarText).Trim();
        if (string.IsNullOrWhiteSpace(path))
            return;

        // Handle file:// URIs
        if (path.StartsWith("file:///", StringComparison.OrdinalIgnoreCase))
        {
            try { path = new Uri(path).LocalPath; }
            catch { /* Keep original if URI parsing fails */ }
        }
        else if (path.StartsWith("file://", StringComparison.OrdinalIgnoreCase))
        {
            try { path = new Uri(path).LocalPath; }
            catch { }
        }

        // Normalize path separators (Windows only) and bare drive letters (F-04, A-07)
        if (OperatingSystem.IsWindows())
            path = Helpers.LaunchArgsHelper.NormalizeDrivePath(path.Replace('/', '\\'));

        IsAddressBarEditing = false;

        if (Directory.Exists(path))
        {
            _tabService.ActiveTab.NavigateTo(path);
            LoadDirectory(path);
        }
        else if (File.Exists(path))
        {
            // If it's a file, navigate to its directory and open it
            var dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir))
            {
                _tabService.ActiveTab.NavigateTo(dir);
                LoadDirectory(dir);
            }
            _ = _platformService.OpenWithDefaultAsync(path);
        }
        else
        {
            // Check if it's a potential UNC path or unmapped drive
            StatusText = Resources.Strings.Format(nameof(Resources.Strings.PathNotFoundFormat), path);
        }
    }

    // --- Terminal commands ---

    [RelayCommand]
    private async Task ToggleTerminalAsync()
    {
        if (LayoutMode == LayoutMode.ExplorerOnly)
            await SetLayoutModeAsync(LayoutMode.Split);
        else if (LayoutMode == LayoutMode.Split)
            await SetLayoutModeAsync(LayoutMode.ExplorerOnly);
        else
            await SetLayoutModeAsync(LayoutMode.Split);
    }

    [RelayCommand]
    private async Task SetExplorerOnlyAsync()
    {
        await SetLayoutModeAsync(LayoutMode.ExplorerOnly);
    }

    [RelayCommand]
    private async Task SetSplitAsync()
    {
        await SetLayoutModeAsync(LayoutMode.Split);
    }

    [RelayCommand]
    private async Task SetTerminalOnlyAsync()
    {
        await SetLayoutModeAsync(LayoutMode.TerminalOnly);
    }

    [RelayCommand]
    private void ToggleSplitOrientation()
    {
        SplitOrientation = SplitOrientation == SplitOrientation.Horizontal
            ? SplitOrientation.Vertical
            : SplitOrientation.Horizontal;

        if (_tabService?.ActiveTab is not null)
            _tabService.ActiveTab.SplitOrientation = SplitOrientation;

        // The code-behind listens to SplitOrientation changes via PropertyChanged
    }

    private async Task SetLayoutModeAsync(LayoutMode mode)
    {
        LayoutMode = mode;
        IsExplorerVisible = mode != LayoutMode.TerminalOnly;
        IsTerminalVisible = mode != LayoutMode.ExplorerOnly;

        if (_tabService?.ActiveTab is not null)
        {
            _tabService.ActiveTab.LayoutMode = mode;
            _tabService.ActiveTab.IsTerminalOpen = IsTerminalVisible;
        }

        // Lazily create the terminal session, or sync an existing session's directory.
        if (IsTerminalVisible)
        {
            if (!Terminal.IsSessionActive)
            {
                await Terminal.OpenTerminalAsync();
            }
            else if (_tabService?.ActiveTab is not null)
            {
                // A session is already running (e.g. the terminal was hidden and is being
                // shown again). Make sure it points at the folder currently being browsed.
                await Terminal.SyncWorkingDirectoryAsync(_tabService.ActiveTab.CurrentPath);
            }
        }
    }

    // --- Other commands ---

    [RelayCommand]
    private void TogglePreview()
    {
        IsPreviewVisible = !IsPreviewVisible;
    }

    // --- Default Explorer registration ---

    /// <summary>
    /// Replacing Explorer works by writing per-user shell registrations. MSIX virtualizes those
    /// writes into a private hive that Explorer never reads, so the option is unavailable (and
    /// hidden) in the Microsoft Store build.
    /// </summary>
    [System.Runtime.Versioning.SupportedOSPlatformGuard("windows")]
    public bool CanSetDefaultExplorer =>
        OperatingSystem.IsWindows() && !NexusExplorer.Platform.Windows.PackageInfo.IsPackaged;

    public bool IsDefaultExplorer =>
        CanSetDefaultExplorer && NexusExplorer.Platform.Windows.DefaultExplorerService.IsDefault();

    [RelayCommand]
    private void SetAsDefaultExplorer()
    {
        if (!CanSetDefaultExplorer) { StatusText = Resources.Strings.NotAvailableInVersion; return; }
        var success = NexusExplorer.Platform.Windows.DefaultExplorerService.Register();
        StatusText = success
            ? Resources.Strings.DefaultExplorerRegistered
            : Resources.Strings.DefaultExplorerRegisterFailed;
        OnPropertyChanged(nameof(IsDefaultExplorer));
    }

    [RelayCommand]
    private void RestoreDefaultExplorer()
    {
        if (!CanSetDefaultExplorer) { StatusText = Resources.Strings.NotAvailableInVersion; return; }
        var success = NexusExplorer.Platform.Windows.DefaultExplorerService.Unregister();
        StatusText = success
            ? Resources.Strings.DefaultExplorerRestored
            : Resources.Strings.DefaultExplorerRestoreFailed;
        OnPropertyChanged(nameof(IsDefaultExplorer));
    }

    // --- Start with Windows (run at login) ---

    /// <summary>Whether the run-at-login option is available on this build/platform.</summary>
    public bool CanStartWithWindows =>
        OperatingSystem.IsWindows() && StartupSupportedWindows();

    [SupportedOSPlatform("windows")]
    private static bool StartupSupportedWindows()
        => NexusExplorer.Platform.Windows.StartupService.IsSupported;

    [ObservableProperty]
    private bool _startWithWindows;

    /// <summary>
    /// Applies the run-at-login setting to the OS (HKCU Run key) and persists the preference.
    /// Called from the Settings checkbox. Rolls back the toggle if the OS change fails.
    /// </summary>
    public async Task ApplyStartWithWindowsAsync()
    {
        if (!OperatingSystem.IsWindows() || !CanStartWithWindows)
        {
            StatusText = Resources.Strings.StartupNotAvailable;
            return;
        }

        var ok = NexusExplorer.Platform.Windows.StartupService.SetEnabled(StartWithWindows);
        if (!ok)
        {
            // Roll back the UI toggle to reflect the real OS state.
            StartWithWindows = NexusExplorer.Platform.Windows.StartupService.IsEnabled();
            StatusText = Resources.Strings.StartupChangeFailed;
        }
        else
        {
            StatusText = StartWithWindows
                ? Resources.Strings.StartupEnabledStatus
                : Resources.Strings.StartupDisabledStatus;
        }

        try
        {
            var state = await _statePersistence.LoadAsync() ?? new AppState();
            state.Preferences.StartWithWindows = StartWithWindows;
            await _statePersistence.SaveAsync(state);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to persist StartWithWindows preference.");
        }
    }

    // --- Open with editor ---

    public ObservableCollection<EditorInfo> InstalledEditors { get; } = [];

    /// <summary>External terminals detected on this system, shown under "Open in Other Terminal".</summary>
    public ObservableCollection<TerminalProfile> AvailableTerminalProfiles { get; } = [];

    // --- Global hotkey ---

    private const string GlobalHotkeyId = "open-nexus";
    private const string DefaultGlobalHotkey = "Ctrl+Shift+Space";

    public string DefaultGlobalHotkeyDescription =>
        Resources.Strings.Format(nameof(Resources.Strings.DefaultGlobalHotkeyDescFormat), DefaultGlobalHotkey.Replace("+", " + "));

    [ObservableProperty]
    private string _globalHotkeyShortcut = DefaultGlobalHotkey;

    [ObservableProperty]
    private bool _globalHotkeyEnabled = true;

    [ObservableProperty]
    private string _globalHotkeyStatus = string.Empty;

    [ObservableProperty]
    private bool _isGlobalHotkeyCapturing;

    public bool IsGlobalHotkeySupported => _globalHotkeyService?.IsSupported ?? false;

    /// <summary>Raised when the user requests to open the Settings dialog.</summary>
    public event Action? OpenSettingsRequested;

    [RelayCommand]
    private void OpenSettings() => OpenSettingsRequested?.Invoke();

    [RelayCommand]
    private void StartGlobalHotkeyCapture()
    {
        GlobalHotkeyStatus = "Press a new shortcut... (Esc to cancel)";
        IsGlobalHotkeyCapturing = true;
    }

    [RelayCommand]
    private void CancelGlobalHotkeyCapture()
    {
        IsGlobalHotkeyCapturing = false;
        if (GlobalHotkeyStatus == "Press a new shortcut... (Esc to cancel)")
            GlobalHotkeyStatus = string.Empty;
    }

    public async Task ApplyGlobalHotkeyShortcutAsync(string shortcut)
    {
        if (string.IsNullOrWhiteSpace(shortcut)) return;

        var previous = GlobalHotkeyShortcut;
        GlobalHotkeyShortcut = shortcut;

        if (TryRegisterCurrentHotkey())
        {
            GlobalHotkeyStatus = string.Empty;
            await SaveGlobalHotkeyConfigAsync();
        }
        else
        {
            // Roll back to the previous shortcut so the user is never left without one.
            GlobalHotkeyShortcut = previous;
            if (GlobalHotkeyEnabled)
                _ = _globalHotkeyService?.Register(new GlobalHotkey { Id = GlobalHotkeyId, Shortcut = previous });
            GlobalHotkeyStatus = "Shortcut unavailable. It is already registered by another application or Windows.";
        }
    }

    public async Task ApplyGlobalHotkeyEnabledAsync()
    {
        if (GlobalHotkeyEnabled)
        {
            if (!TryRegisterCurrentHotkey())
            {
                GlobalHotkeyEnabled = false;
                GlobalHotkeyStatus = "Shortcut unavailable. It is already registered by another application or Windows.";
            }
            else
            {
                GlobalHotkeyStatus = string.Empty;
            }
        }
        else
        {
            _globalHotkeyService?.Unregister(GlobalHotkeyId);
            GlobalHotkeyStatus = string.Empty;
        }

        await SaveGlobalHotkeyConfigAsync();
    }

    [RelayCommand]
    private async Task ResetGlobalHotkeyAsync()
    {
        await ApplyGlobalHotkeyShortcutAsync(DefaultGlobalHotkey);
    }

    private bool TryRegisterCurrentHotkey()
    {
        if (_globalHotkeyService is null || !_globalHotkeyService.IsSupported)
            return true; // nothing to register on unsupported platforms

        _globalHotkeyService.Unregister(GlobalHotkeyId);
        return _globalHotkeyService.Register(new GlobalHotkey
        {
            Id = GlobalHotkeyId,
            Enabled = GlobalHotkeyEnabled,
            Shortcut = GlobalHotkeyShortcut,
        });
    }

    private void RegisterGlobalHotkeyOnStartup()
    {
        if (!GlobalHotkeyEnabled) return;

        if (!TryRegisterCurrentHotkey())
            GlobalHotkeyStatus = "Shortcut unavailable. It is already registered by another application or Windows.";
    }

    private async Task SaveGlobalHotkeyConfigAsync()
    {
        try
        {
            var state = await _statePersistence.LoadAsync() ?? new AppState();
            state.Preferences.GlobalHotkeyEnabled = GlobalHotkeyEnabled;
            state.Preferences.GlobalHotkeyShortcut = GlobalHotkeyShortcut;
            await _statePersistence.SaveAsync(state);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to save global hotkey configuration.");
        }
    }

    [RelayCommand]
    private void OpenWithEditor(EditorInfo? editor)
    {
        if (editor is null) return;

        var folder = SelectedItem?.Path;
        if (string.IsNullOrWhiteSpace(folder) || SelectedItem?.Type != FileSystemItemType.Directory)
            folder = CurrentPath;
        if (string.IsNullOrWhiteSpace(folder)) return;

        try
        {
            _editorService.Open(editor, folder);
        }
        catch (Exception ex)
        {
            StatusText = Resources.Strings.Format(nameof(Resources.Strings.CannotOpenWithFormat), editor.Name, ex.Message);
        }
    }

    // --- Send To commands ---

    public ObservableCollection<SendToTarget> SendToTargets { get; } = [];

    [RelayCommand]
    private void RefreshSendToTargets()
    {
        SendToTargets.Clear();
        var targets = _sendToService.GetTargets();
        foreach (var target in targets)
            SendToTargets.Add(target);
    }

    [RelayCommand]
    private async Task SendToAsync(SendToTarget? target)
    {
        if (target is null) return;
        var paths = GetSelectedPaths();
        if (paths.Count == 0) return;

        ApplyConflictToAll = false;

        var title = paths.Count == 1
            ? $"Sending '{Path.GetFileName(paths[0])}' to {target.Name}"
            : $"Sending {paths.Count} items to {target.Name}";

        // Runs as a managed background operation (visible in the File Operation Center,
        // survives minimizing to tray, and cancellable from any tab).
        var result = await _fileOperationManager.SendToAsync(
            paths, target, title, conflictResolver: CreateConflictResolver());

        if (result.Success)
            StatusText = result.ItemsProcessed == 1
                ? Resources.Strings.Format(nameof(Resources.Strings.SentSingleToFormat), target.Name)
                : Resources.Strings.Format(nameof(Resources.Strings.SentPluralToFormat), result.ItemsProcessed, target.Name);
        else if (!result.Cancelled && result.Error is not null)
            StatusText = result.Error;

        await RefreshCurrentDirectoryAsync();
    }

    // --- Folder Color commands ---

    public ObservableCollection<FolderColorOption> FolderColorPresets { get; } = new();

    /// <summary>
    /// Folder color menu entries: a "Default" (clears the color) entry followed by the
    /// preset colors. Lets the "Folder Color ▸" submenu host the reset option inline.
    /// A Default entry is identified by an empty <see cref="FolderColorOption.ColorHex"/>.
    /// </summary>
    public ObservableCollection<FolderColorOption> FolderColorMenuOptions { get; } = new();

    private void LoadFolderColorPresets()
    {
        FolderColorPresets.Clear();
        FolderColorMenuOptions.Clear();
        FolderColorMenuOptions.Add(new FolderColorOption { Name = "Default", ColorHex = "" });
        var presets = _folderColorService?.GetPresetColors();
        if (presets is null) return;
        foreach (var preset in presets)
        {
            FolderColorPresets.Add(preset);
            FolderColorMenuOptions.Add(preset);
        }
    }

    [RelayCommand]
    private void SetFolderColor(string? colorHex)
    {
        // An empty hex (the "Default" menu entry) clears the custom color.
        if (string.IsNullOrEmpty(colorHex)) colorHex = null;

        // Apply to all selected directories (or the single selected item as a fallback).
        var targets = SelectedItems.Count > 0
            ? SelectedItems.Where(i => i.Type == FileSystemItemType.Directory).ToList()
            : SelectedItem is { Type: FileSystemItemType.Directory } single ? [single] : [];
        if (targets.Count == 0) return;

        foreach (var folder in targets)
        {
            _folderColorService.SetColor(folder.Path, colorHex);
            if (string.Equals(folder.Path, CurrentPath, StringComparison.OrdinalIgnoreCase)
                && _tabService?.ActiveTab is { } tab)
                tab.FolderColor = colorHex;
        }
        RefreshColorGroups();
        LoadDirectory(CurrentPath);
    }

    [RelayCommand]
    private void RemoveFolderColor()
    {
        var targets = SelectedItems.Count > 0
            ? SelectedItems.Where(i => i.Type == FileSystemItemType.Directory).ToList()
            : SelectedItem is { Type: FileSystemItemType.Directory } single ? [single] : [];
        if (targets.Count == 0) return;

        foreach (var folder in targets)
        {
            _folderColorService.SetColor(folder.Path, null);
            if (string.Equals(folder.Path, CurrentPath, StringComparison.OrdinalIgnoreCase)
                && _tabService?.ActiveTab is { } tab)
                tab.FolderColor = null;
        }
        RefreshColorGroups();
        LoadDirectory(CurrentPath);
    }

    // --- Project commands in the context menu (Developer Mode / Nexus Actions entry point) ---

    /// <summary>
    /// Runnable project commands for the folder the user right-clicked, populated on demand by
    /// <see cref="LoadProjectCommandsForAsync"/>. Bound to the "Project" submenu in the context menu.
    /// </summary>
    public ObservableCollection<ProjectCommand> ContextMenuProjectCommands { get; } = [];

    /// <summary>True when the right-clicked folder exposes runnable project commands.</summary>
    public bool HasContextMenuProjectCommands => ContextMenuProjectCommands.Count > 0;

    /// <summary>
    /// Detects the project at the given folder (if any) and refreshes
    /// <see cref="ContextMenuProjectCommands"/> so the context menu can offer run/build actions.
    /// Called just before the folder's context menu opens; detection is cached and root-only, so
    /// it is cheap to call on each right-click. Non-directory items clear the list.
    /// </summary>
    public async Task LoadProjectCommandsForAsync(FileSystemItem? item)
    {
        ContextMenuProjectCommands.Clear();

        if (_projectDetectionService is null
            || item is null
            || item.Type is not (FileSystemItemType.Directory or FileSystemItemType.Drive))
        {
            OnPropertyChanged(nameof(HasContextMenuProjectCommands));
            return;
        }

        try
        {
            var info = await _projectDetectionService.DetectAsync(item.Path);
            if (info is not null)
            {
                foreach (var command in info.Commands)
                    ContextMenuProjectCommands.Add(command);
            }
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Could not load project commands for {Path}.", item.Path);
        }

        OnPropertyChanged(nameof(HasContextMenuProjectCommands));
    }

    // --- "New" submenu (Windows Shell integration) ---

    /// <summary>
    /// Dynamic entries for the context menu's "New" submenu, discovered from the OS shell (on
    /// Windows, the registered ShellNew associations) plus Nexus's built-ins. Populated by
    /// <see cref="LoadNewMenuItemsAsync"/> just before the context menu opens.
    /// </summary>
    public ObservableCollection<NewMenuItemViewModel> NewMenuItems { get; } = [];

    /// <summary>True once the "New" submenu has at least one entry to show.</summary>
    public bool HasNewMenuItems => NewMenuItems.Count > 0;

    private bool _newMenuItemsLoaded;

    /// <summary>
    /// Loads the "New" submenu entries on demand. The underlying service caches its registry walk,
    /// so this is cheap on repeat calls; discovery runs off the UI thread and the collection is only
    /// touched here on the UI thread. Native type icons are resolved lazily afterwards so the menu
    /// appears immediately. Fails safe: any error leaves whatever was already loaded intact.
    /// </summary>
    public async Task LoadNewMenuItemsAsync()
    {
        // Build once per session; the service's own cache handles association changes via
        // InvalidateCache. Re-running on every right-click would needlessly rebuild the icons.
        if (_newMenuItemsLoaded) return;

        if (_shellNewTemplateService is null)
        {
            OnPropertyChanged(nameof(HasNewMenuItems));
            return;
        }

        try
        {
            var definitions = await _shellNewTemplateService.GetNewItemsAsync();

            NewMenuItems.Clear();
            foreach (var def in definitions)
                NewMenuItems.Add(new NewMenuItemViewModel(def));

            _newMenuItemsLoaded = true;
            OnPropertyChanged(nameof(HasNewMenuItems));

            // Resolve native icons in the background; the UI shows the generic glyph until each
            // one arrives. Only meaningful on Windows — elsewhere IconSource is null.
            _ = ResolveNewMenuIconsAsync();
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Could not load dynamic New menu items.");
            OnPropertyChanged(nameof(HasNewMenuItems));
        }
    }

    private async Task ResolveNewMenuIconsAsync()
    {
        if (!OperatingSystem.IsWindows()) return;

        foreach (var vm in NewMenuItems.ToArray())
        {
            if (vm.Definition.IconSource is not string ext || string.IsNullOrEmpty(ext))
                continue;

            try
            {
                var bitmap = await Services.Thumbnails.WindowsShellIconExtractor
                    .ExtractIconForExtensionAsync(ext, 16);
                if (bitmap is not null)
                    vm.Icon = bitmap;
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Could not resolve New menu icon for {Ext}.", ext);
            }
        }
    }

    /// <summary>
    /// Creates the item described by a "New" menu entry in the current folder, then selects it.
    /// Folders go through the existing CreateDirectory path; files go through the definition-aware
    /// creation path (empty file, template copy, or inline data). Undo is recorded exactly like the
    /// existing New Folder / New File flow.
    /// </summary>
    [RelayCommand]
    private async Task CreateFromNewItemAsync(NewMenuItemViewModel? menuItem)
    {
        if (menuItem is null || string.IsNullOrEmpty(CurrentPath)) return;

        var definition = menuItem.Definition;

        if (definition.Kind == NewItemKind.Folder)
        {
            var (result, createdPath) = await _fileOpService.CreateDirectoryAsync(
                CurrentPath, definition.DefaultBaseName);
            await FinalizeCreationAsync(result, createdPath, isDirectory: true);
            return;
        }

        var (fileResult, filePath) = await _fileOpService.CreateFromDefinitionAsync(CurrentPath, definition);
        await FinalizeCreationAsync(fileResult, filePath, isDirectory: false);
    }

    /// <summary>
    /// Shared post-creation handling: records undo, refreshes the folder, selects the new item, or
    /// surfaces the error in the status bar — mirroring <see cref="ConfirmCreateAsync"/>.
    /// </summary>
    private async Task FinalizeCreationAsync(FileOperationResult result, string? createdPath, bool isDirectory)
    {
        if (result.Success && createdPath is not null)
        if (result.Success && createdPath is not null)
        {
            var name = Path.GetFileName(createdPath);
            var fi = !isDirectory && File.Exists(createdPath) ? new FileInfo(createdPath) : null;
            var op = new UndoableOperation
            {
                Type = isDirectory ? UndoOperationType.CreateFolder : UndoOperationType.CreateFile,
                Description = isDirectory ? $"Create folder '{name}'" : $"Create '{name}'",
                Entries = [new UndoEntry
                {
                    SourcePath = createdPath,
                    DestinationPath = createdPath,
                    IsDirectory = isDirectory,
                    ExpectedSize = fi?.Length ?? 0,
                    ExpectedLastWriteUtc = fi?.LastWriteTimeUtc
                }]
            };
            _historyService.AddOperation(op);
            await RefreshCurrentDirectoryAsync();
            var newItem = Items.FirstOrDefault(i => i.Name == name);
            if (newItem is not null) SelectedItem = newItem;

            var toastMsg = isDirectory
                ? Resources.Strings.Format(nameof(Resources.Strings.ToastCreatedFolderFormat), name)
                : Resources.Strings.Format(nameof(Resources.Strings.ToastCreatedFileFormat), name);
            Toast.Show(toastMsg, op.Id);
        }
        else if (result.Error is not null)
        {
            Toast.Show(result.Error, isError: true);
        }
    }

    /// <summary>
    /// Runs a project command in the integrated terminal: opens the terminal at the command's
    /// working directory and submits the command line. This is the first concrete Nexus Actions
    /// consumer; it reuses the existing terminal pipeline rather than spawning processes directly.
    /// </summary>
    [RelayCommand]
    private async Task RunProjectCommandInTerminalAsync(ProjectCommand? command)
    {
        if (command is null) return;

        var workingDir = command.WorkingDirectory;
        if (string.IsNullOrWhiteSpace(workingDir) || !Directory.Exists(workingDir))
        {
            StatusText = Resources.Strings.ProjectFolderMissing;
            return;
        }

        await OpenTerminalAtDirectoryAsync(workingDir);

        // Submit the command line to the shell (Enter is a trailing carriage return).
        var line = command.DisplayCommand + "\r";
        await Terminal.SendInputAsync(line);
        StatusText = Resources.Strings.Format(nameof(Resources.Strings.RunningCommandFormat), command.DisplayCommand);
    }

    [RelayCommand]
    private async Task OpenCurrentInTerminalAsync()
    {
        var targetPath = Helpers.TerminalPathHelper.GetTerminalWorkingDirectory(null, CurrentPath);
        if (targetPath is null) return;

        await OpenTerminalAtDirectoryAsync(targetPath);
    }

    [RelayCommand]
    private void OpenInOtherTerminal(TerminalProfile? profile)
    {
        if (profile is null) return;

        var targetPath = Helpers.TerminalPathHelper.GetTerminalWorkingDirectory(SelectedItem, CurrentPath);
        OpenExternalTerminal(profile, targetPath);
    }

    [RelayCommand]
    private void OpenCurrentInOtherTerminal(TerminalProfile? profile)
    {
        if (profile is null) return;

        var targetPath = Helpers.TerminalPathHelper.GetTerminalWorkingDirectory(null, CurrentPath);
        OpenExternalTerminal(profile, targetPath);
    }

    private void OpenExternalTerminal(TerminalProfile profile, string? targetPath)
    {
        if (string.IsNullOrWhiteSpace(targetPath) || !Directory.Exists(targetPath))
        {
            StatusText = Resources.Strings.TargetFolderMissing;
            _logger.LogWarning("Cannot open terminal '{Name}': directory does not exist ({Directory}).",
                profile.Name, targetPath);
            return;
        }

        try
        {
            _logger.LogInformation("Launching {Name} in {Directory}.", profile.Name, targetPath);
            _terminalLauncher.Launch(profile, targetPath);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to launch terminal {Name} in {Directory}.", profile.Name, targetPath);
            StatusText = Resources.Strings.Format(nameof(Resources.Strings.CannotOpenProfileFormat), profile.Name, ex.Message);
        }
    }

    private async Task OpenTerminalAtDirectoryAsync(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return;

        // Ensure terminal panel is visible (Split mode)
        if (LayoutMode != LayoutMode.Split)
        {
            LayoutMode = LayoutMode.Split;
            IsExplorerVisible = true;
            IsTerminalVisible = true;

            if (_tabService?.ActiveTab is not null)
            {
                _tabService.ActiveTab.LayoutMode = LayoutMode.Split;
                _tabService.ActiveTab.IsTerminalOpen = true;
            }
        }

        // Open terminal at the specified path
        await Terminal.OpenTerminalAtPathAsync(path);
    }

    /// <summary>
    /// Raised when the Properties dialog should be shown for the given items.
    /// The App layer handles this by creating and showing the PropertiesWindow.
    /// </summary>
    public event Action<IReadOnlyList<FileSystemItem>>? ShowPropertiesRequested;

    [RelayCommand]
    private Task ShowPropertiesAsync(FileSystemItem? item)
    {
        // Determine which items to show. If the invoked item is part of the current
        // multi-selection (or no specific item was passed), show the whole selection;
        // otherwise show just the invoked item. This matches Windows Explorer behavior:
        // selecting several items and choosing Properties opens ONE combined dialog.
        IReadOnlyList<FileSystemItem> items;
        if (item is not null && !SelectedItems.Contains(item))
        {
            items = [item];
        }
        else if (SelectedItems.Count > 0)
        {
            items = SelectedItems.ToList();
        }
        else if (item is not null)
        {
            items = [item];
        }
        else if (SelectedItem is not null)
        {
            items = [SelectedItem];
        }
        else
        {
            return Task.CompletedTask;
        }

        ShowPropertiesRequested?.Invoke(items);
        return Task.CompletedTask;
    }

    private IReadOnlyList<string> GetSelectedRecycleBinIds()
    {
        if (SelectedItems.Count > 0)
            return SelectedItems.Select(i => i.RecycleBinId).Where(id => !string.IsNullOrWhiteSpace(id)).Cast<string>().ToList();
        if (SelectedItem?.RecycleBinId is { Length: > 0 } singleId)
            return [singleId];
        return [];
    }

    private IReadOnlyList<string> GetSelectedPaths(FilePaneViewModel? pane = null)
    {
        var target = pane ?? ActivePane;
        if (target.SelectedItems.Count > 0)
            return target.SelectedItems.Select(i => i.Path).Where(p => !string.IsNullOrWhiteSpace(p)).ToList();
        if (target.SelectedItem is not null && !string.IsNullOrWhiteSpace(target.SelectedItem.Path))
            return [target.SelectedItem.Path];
        return [];
    }

    private IReadOnlyList<string> GetDeletableSelectedPaths(FilePaneViewModel? pane = null)
    {
        var target = pane ?? ActivePane;
        if (VirtualPaths.IsVirtual(target.CurrentPath))
            return [];

        IEnumerable<FileSystemItem> items = target.SelectedItems.Count > 0
            ? target.SelectedItems
            : (target.SelectedItem is not null ? [target.SelectedItem] : []);

        return items
            .Where(i => i.Type != FileSystemItemType.Drive
                        && !i.IsGroupHeader
                        && !string.IsNullOrWhiteSpace(i.Path)
                        && !VirtualPaths.IsVirtual(i.Path)
                        && !IsRootPath(i.Path))
            .Select(i => i.Path)
            .ToList();
    }

    private static bool IsRootPath(string path)
    {
        try
        {
            var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
            var root = Path.GetPathRoot(full);
            return string.IsNullOrEmpty(root)
                || string.Equals(full, Path.TrimEndingDirectorySeparator(root), StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return true;
        }
    }

    public double ActiveTabSplitRatio => _tabService?.ActiveTab?.SplitRatio ?? 0.6;

    private async Task RefreshCurrentDirectoryAsync()
    {
        var path = _tabService.ActiveTab.Refresh();
        LoadDirectory(path, silent: true);
        _ = RefreshSidebarDriveSpaceAsync();
        await Task.CompletedTask;
    }

    private void OnFileOperationsChanged(object? sender, EventArgs e)
    {
        var active = HasActiveOperations;
        if (active && !_fileOperationsWereActive)
            IsFileOperationCenterVisible = true;
        else if (!active && _fileOperationsWereActive)
            IsFileOperationCenterVisible = false;

        _fileOperationsWereActive = active;

        OnPropertyChanged(nameof(HasActiveOperations));
        OnPropertyChanged(nameof(OperationSummaryText));
        OnPropertyChanged(nameof(OverallProgress));
        OnPropertyChanged(nameof(IsOperationIndicatorVisible));
    }

    private void OnFileWatcherChanged(object? sender, EventArgs e)
    {
        // Marshal to UI thread and refresh if we're not already loading
        if (IsLoading || IsSearchActive || IsOperationInProgress || HasActiveOperations) return;
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            if (!IsLoading && !IsSearchActive && !IsOperationInProgress && !HasActiveOperations)
            {
                var path = _tabService?.ActiveTab?.CurrentPath;
                // Silent refresh: diff-merge so the list doesn't flicker or lose selection.
                if (!string.IsNullOrEmpty(path) && !VirtualPaths.IsVirtual(path))
                    LoadDirectory(path, silent: true);
            }
        });
    }

    [RelayCommand]
    private async Task OpenItemAsync(FileSystemItem? item)
    {
        if (item is null) return;

        // Recycle Bin entries have no live on-disk path; double-clicking shouldn't try to open
        // or navigate into them. Offer restore via the context menu instead.
        if (CurrentPath == VirtualPaths.RecycleBin)
        {
            StatusText = Resources.Strings.RecycleBinRestoreHint;
            return;
        }

        if (item.Type is FileSystemItemType.Directory or FileSystemItemType.Drive)
        {
            _tabService.ActiveTab.NavigateTo(item.Path);
            LoadDirectory(item.Path);
        }
        else
        {
            try
            {
                await _platformService.OpenWithDefaultAsync(item.Path);
            }
            catch (System.ComponentModel.Win32Exception wex) when (wex.NativeErrorCode == 1223)
            {
                // User cancelled UAC prompt — do not open "Open With" (M-02).
            }
            catch (System.ComponentModel.Win32Exception wex) when (wex.NativeErrorCode == 1155)
            {
                // No default app associated — open "Open With" dialog instead
                try
                {
                    await _platformService.OpenWithDialogAsync(item.Path);
                }
                catch (Exception ex2)
                {
                    StatusText = Resources.Strings.Format(nameof(Resources.Strings.CannotOpenFileFormat), ex2.Message);
                }
            }
            catch (Exception ex)
            {
                StatusText = Resources.Strings.Format(nameof(Resources.Strings.CannotOpenFileFormat), ex.Message);
            }
        }
    }

    [RelayCommand]
    private async Task OpenWithAsync(FileSystemItem? item)
    {
        if (item is null || item.Type == FileSystemItemType.Directory) return;

        try
        {
            await _platformService.OpenWithDialogAsync(item.Path);
        }
        catch (Exception ex)
        {
            StatusText = Resources.Strings.Format(nameof(Resources.Strings.CannotOpenFormat), ex.Message);
        }
    }

    [RelayCommand]
    private async Task ShowInExplorerAsync(FileSystemItem? item)
    {
        if (item is null) return;

        try
        {
            await _platformService.ShowInSystemExplorerAsync(item.Path);
        }
        catch (Exception ex)
        {
            StatusText = Resources.Strings.Format(nameof(Resources.Strings.CannotShowInExplorerFormat), ex.Message);
        }
    }

    [RelayCommand]
    private void OpenInNewTab(FileSystemItem? item)
    {
        if (item is null || item.Type != FileSystemItemType.Directory) return;
        _tabService.CreateTab(item.Path);
    }

    [RelayCommand]
    private void SidebarNavigate(NavigationItem? item)
    {
        if (item is null) return;
        _tabService.ActiveTab.NavigateTo(item.Path);
        LoadDirectory(item.Path);
    }

    [RelayCommand]
    private void PinToFavorites(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path)) return;
        if (_pinnedFavorites.Contains(path, StringComparer.OrdinalIgnoreCase)) return;

        _pinnedFavorites.Add(path);

        var favorites = FindGroup(SidebarGroupIds.Favorites);
        favorites?.Items.Add(new NavigationItem
        {
            Name = Path.GetFileName(path) ?? path,
            Path = path,
            Kind = NavigationItemKind.Favorite,
            Section = NavigationSection.Favorites
        });

        StatusText = Resources.Strings.Format(nameof(Resources.Strings.PinnedToQuickAccessFormat), Path.GetFileName(path));
        ScheduleSessionSave();
    }

    [RelayCommand]
    private void UnpinFromFavorites(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return;

        _pinnedFavorites.RemoveAll(p => string.Equals(p, path, StringComparison.OrdinalIgnoreCase));

        var favorites = FindGroup(SidebarGroupIds.Favorites);
        var item = favorites?.Items.FirstOrDefault(n =>
            n.Kind == NavigationItemKind.Favorite &&
            string.Equals(n.Path, path, StringComparison.OrdinalIgnoreCase));

        if (item is not null)
            favorites!.Items.Remove(item);

        StatusText = Resources.Strings.Format(nameof(Resources.Strings.UnpinnedFromQuickAccessFormat), Path.GetFileName(path));
        ScheduleSessionSave();
    }

    /// <summary>
    /// Whether the given path is pinned in favorites.
    /// </summary>
    public bool IsPinned(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;
        return _pinnedFavorites.Contains(path, StringComparer.OrdinalIgnoreCase);
    }

    [RelayCommand]
    private void PinCurrentFolder()
    {
        PinToFavorites(CurrentPath);
    }

    [RelayCommand]
    private void BreadcrumbNavigate(BreadcrumbItem? item)
    {
        if (item is null) return;
        _tabService.ActiveTab.NavigateTo(item.Path);
        LoadDirectory(item.Path);
    }

    [RelayCommand]
    private void StartAddressBarEdit()
    {
        AddressBarText = CurrentPath;
        IsAddressBarEditing = true;
    }

    [RelayCommand]
    private void CancelAddressBarEdit()
    {
        IsAddressBarEditing = false;
        AddressBarText = CurrentPath;
    }

    /// <summary>
    /// Gets autocomplete suggestions for the current address bar text.
    /// Returns the first matching subdirectory path, or null if no match.
    /// </summary>
    public Task<string?> GetAutocompleteSuggestionAsync(string text, CancellationToken ct = default)
        => Task.Run(() => GetAutocompleteSuggestion(text), ct);

    public string? GetAutocompleteSuggestion(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;

        try
        {
            // Get the directory portion and the partial name
            var dir = Path.GetDirectoryName(text);
            var partial = Path.GetFileName(text);

            if (string.IsNullOrEmpty(dir)) return null;
            if (string.IsNullOrEmpty(partial)) return null;
            if (!Directory.Exists(dir)) return null;

            var match = Directory.EnumerateDirectories(dir)
                .Select(d => Path.GetFileName(d))
                .Where(name => name != null && name.StartsWith(partial, StringComparison.OrdinalIgnoreCase))
                .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault();

            if (match is not null)
                return Path.Combine(dir, match);
        }
        catch
        {
            // Ignore filesystem errors during autocomplete
        }

        return null;
    }

    /// <summary>
    /// Gets the immediate subdirectories of a given path for breadcrumb dropdown.
    /// </summary>
    public IReadOnlyList<string> GetSubfolders(string path)
    {
        try
        {
            if (!Directory.Exists(path)) return [];
            return Directory.EnumerateDirectories(path)
                .Select(d => Path.GetFileName(d) ?? d)
                .Where(name => !name.StartsWith('$') && !name.StartsWith('.'))
                .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
                .Take(30) // Limit for performance
                .ToList();
        }
        catch
        {
            return [];
        }
    }

    /// <summary>
    /// Copies the current path to the system clipboard via event.
    /// </summary>
    [RelayCommand]
    private void CopyCurrentPath()
    {
        var path = VirtualPaths.IsVirtual(CurrentPath) ? Helpers.VirtualPathDisplayHelper.GetDisplayName(CurrentPath) : CurrentPath;
        CopyTextToClipboardRequested?.Invoke(path);
        StatusText = Resources.Strings.PathCopied;
    }

    // --- Private methods ---

    private void OnActiveTabChanged(object? sender, TabItem tab)
    {
        LoadDirectory(tab.CurrentPath);
        SelectedItem = tab.SelectedItem;
        // Note: do NOT rebuild the Tabs collection here. Activation only changes which tab is
        // active (handled by the IsActive binding); rebuilding the collection on every navigation
        // caused the tab strip to visually reshuffle.

        // Restore layout state
        LayoutMode = tab.LayoutMode;
        SplitOrientation = tab.SplitOrientation;
        SplitRatio = tab.SplitRatio;   // uses clamped setter
        // Coerce the removed List mode to Details for any tab saved before List was dropped.
        ViewMode = tab.ViewMode == ExplorerViewMode.List ? ExplorerViewMode.Details : tab.ViewMode;

        // Restore the Files/Project content mode for this tab and refresh Project Explorer.
        ContentMode = tab.ContentMode;
        if (ContentMode == ExplorerContentMode.Project)
            _ = ProjectExplorer.LoadAsync(tab.CurrentPath);
        else
            ProjectExplorer.Clear();
        
        // Search, Sort, Group state
        SortMode = tab.SortMode;
        SortDirection = tab.SortDirection;
        GroupMode = tab.GroupMode;
        ShowHiddenFiles = tab.ShowHiddenFiles;
        SearchQuery = tab.SearchQuery;
        IsSearchActive = tab.SearchActive;

        IsExplorerVisible = tab.LayoutMode != LayoutMode.TerminalOnly;
        IsTerminalVisible = tab.LayoutMode != LayoutMode.ExplorerOnly;

        // Switch terminal to this tab's state
        Terminal.SwitchToTab(tab);

        // Auto-restart terminal session if the tab had the terminal open
        // but the session is gone (e.g. after app restart)
        if (IsTerminalVisible && !Terminal.IsSessionActive)
        {
            _ = Terminal.OpenTerminalAsync();
        }

        // Switching the active tab is part of session state too.
        ScheduleSessionSave();
    }

    private void OnTabsChanged(object? sender, EventArgs e)
    {
        SyncTabCollection();
        // Persist whenever tabs are opened/closed/reordered so the saved set is always current.
        ScheduleSessionSave();
    }

    private void OnTerminalDirectoryChanged(string path)
    {
        if (string.IsNullOrEmpty(path)) return;
        if (!Directory.Exists(path)) return;
        if (string.Equals(CurrentPath, path, StringComparison.OrdinalIgnoreCase)) return;

        _tabService.ActiveTab.NavigateTo(path);
        LoadDirectory(path);
    }

    private void OnTerminalCloseRequested()
    {
        _ = SetLayoutModeAsync(LayoutMode.ExplorerOnly);
    }

    private void SyncTabCollection()
    {
        var source = _tabService.Tabs;

        // Reconcile in place instead of Clear()+re-add so the tab strip never flickers or
        // visually reshuffles. Remove tabs no longer present, then add/move to match order.
        for (var i = Tabs.Count - 1; i >= 0; i--)
        {
            if (!source.Contains(Tabs[i]))
                Tabs.RemoveAt(i);
        }

        for (var i = 0; i < source.Count; i++)
        {
            var tab = source[i];
            if (i >= Tabs.Count)
            {
                Tabs.Add(tab);
            }
            else if (!ReferenceEquals(Tabs[i], tab))
            {
                var existing = Tabs.IndexOf(tab);
                if (existing >= 0)
                    Tabs.Move(existing, i);
                else
                    Tabs.Insert(i, tab);
            }
        }
    }

    private void LoadDirectory(string path) => LoadDirectory(path, silent: false);

    /// <summary>
    /// Loads a directory into the file list.
    /// When <paramref name="silent"/> is true (e.g. an automatic refresh triggered by the file
    /// watcher), the existing <see cref="Items"/> collection is diff-merged instead of cleared
    /// and repopulated, so the list doesn't flicker/reset selection when nothing visible changed.
    /// </summary>
    private async void LoadDirectory(string path, bool silent)
    {
        _loadCts?.Cancel();
        _loadCts?.Dispose();
        _loadCts = new CancellationTokenSource();
        var ct = _loadCts.Token;

        var savedSelectionPath = _tabService?.ActiveTab?.SelectedItem?.Path
                                 ?? _tabService?.ActiveTab?.SelectedItemPath;

        if (!silent)
        {
            // Cancel any in-flight search when navigating so stale results don't overwrite the folder (F-10).
            _searchCts?.Cancel();
            _searchCts?.Dispose();
            _searchCts = null;

            if (IsSearchActive || !string.IsNullOrEmpty(SearchQuery))
            {
                _suppressSearchClearReload = true;
                try
                {
                    IsSearchActive = false;
                    SearchQuery = string.Empty;
                    if (_tabService?.ActiveTab is not null)
                    {
                        _tabService.ActiveTab.SearchActive = false;
                        _tabService.ActiveTab.SearchQuery = string.Empty;
                    }
                }
                finally
                {
                    _suppressSearchClearReload = false;
                }
            }

            CurrentPath = path;
            AddressBarText = VirtualPaths.IsVirtual(path) ? Helpers.VirtualPathDisplayHelper.GetDisplayName(path) : path;
            IsAddressBarEditing = false;
            HasError = false;
            ErrorMessage = string.Empty;
            IsLoading = true;
            IsEmpty = false;
            SelectedItem = null;

            _logger.LogDebug("Loading directory: {Path}", path);

            Items.Clear();
            UpdateBreadcrumbs(path);
            NotifyNavigationState();
        }

        // Update the tab's folder color from the color service
        if (_tabService?.ActiveTab is { } activeTab && _folderColorService is not null)
            activeTab.FolderColor = _folderColorService.GetColor(path);

        try
        {
            IEnumerable<FileSystemItem> resultItems;

            if (path == VirtualPaths.Home)
            {
                _fileWatcherService.StopWatching();
                IsLoading = false;
                IsEmpty = false;
                HasError = false;
                if (ReferenceEquals(ActivePane, PrimaryPane))
                {
                    PrimaryPane.ItemCount = 0;
                    PrimaryPane.IsEmpty = false;
                    ItemCount = 0;
                    StatusText = string.Empty;
                }
                await Home.RefreshAsync(ct);
                return;
            }
            else if (path == VirtualPaths.ThisPC)
            {
                // Load drives as FileSystemItems for This PC view
                resultItems = await LoadThisPCItemsAsync(ct);
            }
            else if (path == VirtualPaths.Network)
            {
                // Load network drives
                resultItems = await LoadNetworkItemsAsync(ct);
            }
            else if (VirtualPaths.IsColorGroup(path))
            {
                // Virtual view: all folders assigned a specific color, gathered from any location.
                resultItems = await LoadColorGroupItemsAsync(path, ct);
            }
            else if (path == VirtualPaths.RecycleBin)
            {
                resultItems = await LoadRecycleBinItemsAsync(ct);
            }
            else
            {
                var items = await _fileSystemService.GetItemsAsync(path, ct);
                ct.ThrowIfCancellationRequested();
                resultItems = items;
            }

            // Filter hidden files if the option is disabled
            var allItemsList = resultItems as IList<FileSystemItem> ?? resultItems.ToList();
            HiddenItemsCount = ShowHiddenFiles ? 0 : allItemsList.Count(i => i.IsHidden);
            var filteredItems = ShowHiddenFiles
                ? allItemsList.ToList()
                : allItemsList.Where(i => !i.IsHidden).ToList();

            // Stamp the custom folder color onto directory items so the UI can show a color
            // swatch and sort/group by color without querying the service per item.
            filteredItems = StampFolderColors(filteredItems);

            var sortedItems = SortItems(filteredItems).ToList();

            if (silent)
            {
                // Diff-merge into the existing collection and preserve multi-selection (M-13).
                var prevSelected = SelectedItems.Select(i => i.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
                MergeItems(sortedItems);
                if (prevSelected.Count > 0)
                {
                    SelectedItems.Clear();
                    foreach (var item in Items)
                    {
                        if (prevSelected.Contains(item.Path))
                            SelectedItems.Add(item);
                    }
                }
            }
            else
            {
                // Batch add: a single Reset notification instead of one CollectionChanged per
                // item, so the bound view realizes containers in one layout pass.
                Items.AddRange(sortedItems);
            }

            if (!silent && !string.IsNullOrEmpty(savedSelectionPath))
            {
                var match = PrimaryPane.Items.FirstOrDefault(i =>
                    string.Equals(i.Path, savedSelectionPath, StringComparison.OrdinalIgnoreCase));
                if (match is not null)
                    PrimaryPane.SelectedItem = match;
            }

            PrimaryPane.ItemCount = PrimaryPane.Items.Count(i => !i.IsGroupHeader);
            PrimaryPane.IsEmpty = PrimaryPane.ItemCount == 0;
            if (ReferenceEquals(ActivePane, PrimaryPane))
            {
                ItemCount = PrimaryPane.ItemCount;
                IsEmpty = PrimaryPane.IsEmpty;
                SelectedItem = PrimaryPane.SelectedItem;
                StatusText = FormatItemCountStatus(ItemCount);
            }

            // Start watching this directory for external changes
            if (!VirtualPaths.IsVirtual(path))
            {
                _fileWatcherService.Watch(path);
                if (!silent)
                    ScheduleRecentFolderVisit(path);
            }
            else
                _fileWatcherService.StopWatching();
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (UnauthorizedAccessException ex)
        {
            _logger.LogWarning(ex, "Access denied loading directory: {Path}", path);
            // On a silent background refresh, don't disrupt the view with an error overlay.
            if (silent) return;
            HasError = true;
            ErrorMessage = Resources.Strings.AccessDeniedFolderMessage;
            StatusText = Resources.Strings.AccessDenied;
            ItemCount = 0;
        }
        catch (DirectoryNotFoundException ex)
        {
            _logger.LogWarning(ex, "Directory not found: {Path}", path);
            if (silent) return;
            HasError = true;
            ErrorMessage = Resources.Strings.Format(nameof(Resources.Strings.FolderNoLongerExistsFormat), Path.GetFileName(path));
            StatusText = Resources.Strings.FolderNotFound;
            ItemCount = 0;
        }
        catch (IOException ex)
        {
            _logger.LogError(ex, "Cannot read directory: {Path}", path);
            if (silent) return;
            HasError = true;
            ErrorMessage = Resources.Strings.Format(nameof(Resources.Strings.CannotReadFolderFormat), ex.Message);
            StatusText = Resources.Strings.ErrorGeneric;
            ItemCount = 0;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error loading directory: {Path}", path);
            if (silent) return;
            HasError = true;
            ErrorMessage = Resources.Strings.Format(nameof(Resources.Strings.UnexpectedErrorFormat), ex.Message);
            StatusText = Resources.Strings.ErrorGeneric;
            ItemCount = 0;
        }
        finally
        {
            if (!silent)
                IsLoading = false;
        }
    }

    /// <summary>
    /// Reconciles the current <see cref="Items"/> collection with a freshly computed list,
    /// applying the minimal set of edits so unchanged rows stay in place (no flicker, no
    /// selection loss). A row is considered "the same" when its visible signature matches.
    /// </summary>
    private void MergeItems(List<FileSystemItem> newItems)
    {
        // Fast path: identical length and every signature matches → nothing to do.
        if (Items.Count == newItems.Count)
        {
            var identical = true;
            for (var i = 0; i < newItems.Count; i++)
            {
                if (!SameRow(Items[i], newItems[i]))
                {
                    identical = false;
                    break;
                }
            }
            if (identical) return;
        }

        // Remove rows (from the end) that are no longer present anywhere in the new list.
        var newKeys = new HashSet<string>(newItems.Select(RowKey), StringComparer.OrdinalIgnoreCase);
        for (var i = Items.Count - 1; i >= 0; i--)
        {
            if (!newKeys.Contains(RowKey(Items[i])))
                Items.RemoveAt(i);
        }

        // Walk the target list and align Items to it, inserting/replacing as needed.
        for (var i = 0; i < newItems.Count; i++)
        {
            var target = newItems[i];

            if (i >= Items.Count)
            {
                Items.Add(target);
                continue;
            }

            if (SameRow(Items[i], target))
                continue;

            // If the target already exists later in the collection, move it up; otherwise insert.
            var existingIndex = -1;
            for (var j = i + 1; j < Items.Count; j++)
            {
                if (string.Equals(RowKey(Items[j]), RowKey(target), StringComparison.OrdinalIgnoreCase))
                {
                    existingIndex = j;
                    break;
                }
            }

            if (existingIndex >= 0)
            {
                // Content may have changed (size/date/color) — replace so the row updates.
                if (SameRow(Items[existingIndex], target))
                    Items.Move(existingIndex, i);
                else
                {
                    Items.RemoveAt(existingIndex);
                    Items.Insert(i, target);
                }
            }
            else
            {
                Items.Insert(i, target);
            }
        }

        // Trim any trailing leftovers.
        while (Items.Count > newItems.Count)
            Items.RemoveAt(Items.Count - 1);
    }

    /// <summary>Stable identity of a row (path, or the group name for headers).</summary>
    private static string RowKey(FileSystemItem item)
        => item.IsGroupHeader ? "\u0000header:" + item.GroupName : item.Path;

    /// <summary>True when two rows are visually identical (same identity and displayed data).</summary>
    private static bool SameRow(FileSystemItem a, FileSystemItem b)
    {
        return a.IsGroupHeader == b.IsGroupHeader
            && string.Equals(RowKey(a), RowKey(b), StringComparison.OrdinalIgnoreCase)
            && string.Equals(a.Name, b.Name, StringComparison.Ordinal)
            && a.Size == b.Size
            && a.LastModified == b.LastModified
            && string.Equals(a.FolderColor, b.FolderColor, StringComparison.OrdinalIgnoreCase)
            && string.Equals(a.GroupName, b.GroupName, StringComparison.Ordinal);
    }

    private async Task<IEnumerable<FileSystemItem>> LoadThisPCItemsAsync(CancellationToken ct)
    {
        var driveItems = await _fileSystemService.GetDriveItemsAsync(ct);
        ct.ThrowIfCancellationRequested();

        var result = new List<FileSystemItem>();

        // Group: Devices and Drives
        var localDrives = driveItems.Where(d => d.Category is DriveCategory.Fixed or DriveCategory.Removable or DriveCategory.Optical or DriveCategory.Ram).ToList();
        if (localDrives.Count > 0)
        {
            result.Add(new FileSystemItem
            {
                IsGroupHeader = true,
                GroupName = Resources.Strings.DevicesAndDrives,
                Name = Resources.Strings.DevicesAndDrives,
                Path = "",
                Type = FileSystemItemType.File
            });
            foreach (var d in localDrives)
            {
                result.Add(new FileSystemItem
                {
                    Name = d.Name,
                    Path = d.Path,
                    Type = FileSystemItemType.Drive,
                    Size = d.IsReady ? d.TotalSize : null,
                    TotalSpace = d.IsReady ? d.TotalSize : null,
                    FreeSpace = d.IsReady ? d.FreeSpace : null
                });
            }
        }

        // Group: Network Locations
        var networkDrives = driveItems.Where(d => d.Category == DriveCategory.Network).ToList();
        if (networkDrives.Count > 0)
        {
            result.Add(new FileSystemItem
            {
                IsGroupHeader = true,
                GroupName = Resources.Strings.NetworkLocations,
                Name = Resources.Strings.NetworkLocations,
                Path = "",
                Type = FileSystemItemType.File
            });
            foreach (var d in networkDrives)
            {
                result.Add(new FileSystemItem
                {
                    Name = d.Name,
                    Path = d.Path,
                    Type = FileSystemItemType.Drive,
                    Size = d.IsReady ? d.TotalSize : null,
                    TotalSpace = d.IsReady ? d.TotalSize : null,
                    FreeSpace = d.IsReady ? d.FreeSpace : null
                });
            }
        }

        return result;
    }

    private async Task<IEnumerable<FileSystemItem>> LoadNetworkItemsAsync(CancellationToken ct)
    {
        var driveItems = await _fileSystemService.GetDriveItemsAsync(ct);
        ct.ThrowIfCancellationRequested();

        var networkDrives = driveItems.Where(d => d.Category == DriveCategory.Network).ToList();

        if (networkDrives.Count == 0)
        {
            // Show informational status for empty network view
            StatusText = Resources.Strings.NoNetworkDrivesMapped;
            return Enumerable.Empty<FileSystemItem>();
        }

        var result = new List<FileSystemItem>();
        foreach (var d in networkDrives)
        {
            result.Add(new FileSystemItem
            {
                Name = d.Name,
                Path = d.Path,
                Type = FileSystemItemType.Drive,
                Size = d.IsReady ? d.TotalSize : null,
                TotalSpace = d.IsReady ? d.TotalSize : null,
                FreeSpace = d.IsReady ? d.FreeSpace : null
            });
        }
        return result;
    }

    /// <summary>
    /// Copies each directory item with its assigned custom color stamped onto FolderColor.
    /// Non-directory items and group headers pass through unchanged.
    /// </summary>
    private List<FileSystemItem> StampFolderColors(List<FileSystemItem> items)
    {
        if (_folderColorService is null) return items;

        var result = new List<FileSystemItem>(items.Count);
        foreach (var item in items)
        {
            if (item.Type != FileSystemItemType.Directory || item.IsGroupHeader)
            {
                result.Add(item);
                continue;
            }

            var color = _folderColorService.GetColor(item.Path);
            if (color is null)
            {
                result.Add(item);
                continue;
            }

            result.Add(new FileSystemItem
            {
                Name = item.Name,
                Path = item.Path,
                Type = item.Type,
                Size = item.Size,
                LastModified = item.LastModified,
                Created = item.Created,
                Extension = item.Extension,
                IsHidden = item.IsHidden,
                IsReadOnly = item.IsReadOnly,
                TotalSpace = item.TotalSpace,
                FreeSpace = item.FreeSpace,
                IsGroupHeader = item.IsGroupHeader,
                GroupName = item.GroupName,
                FolderColor = color
            });
        }
        return result;
    }

    /// <summary>
    /// Builds the item list for a color-group virtual view: every folder assigned the given
    /// color, gathered from anywhere on disk. Missing folders are skipped.
    /// </summary>
    private Task<IEnumerable<FileSystemItem>> LoadColorGroupItemsAsync(string virtualPath, CancellationToken ct)
    {
        var targetColor = VirtualPaths.GetColorHex(virtualPath);
        if (string.IsNullOrEmpty(targetColor) || _folderColorService is null)
            return Task.FromResult(Enumerable.Empty<FileSystemItem>());

        return Task.Run<IEnumerable<FileSystemItem>>(() =>
        {
            var result = new List<FileSystemItem>();
            foreach (var (folderPath, colorHex) in _folderColorService.GetAllColors())
            {
                ct.ThrowIfCancellationRequested();

                if (!string.Equals(colorHex, targetColor, StringComparison.OrdinalIgnoreCase))
                    continue;
                if (!Directory.Exists(folderPath))
                    continue;

                DateTime? modified = null;
                try { modified = Directory.GetLastWriteTime(folderPath); } catch { }

                result.Add(new FileSystemItem
                {
                    Name = Path.GetFileName(folderPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)),
                    Path = folderPath,
                    Type = FileSystemItemType.Directory,
                    LastModified = modified,
                    FolderColor = colorHex
                });
            }
            return result;
        }, ct);
    }

    /// <summary>
    /// Builds the item list for the Recycle Bin virtual view by enumerating the system bin.
    /// Each entry's Path is its original location (used by Restore).
    /// </summary>
    private async Task<IEnumerable<FileSystemItem>> LoadRecycleBinItemsAsync(CancellationToken ct)
    {
        if (_recycleBinQuery is null || !_recycleBinQuery.IsSupported)
        {
            StatusText = Resources.Strings.RecycleBinUnavailable;
            return Enumerable.Empty<FileSystemItem>();
        }

        var entries = await _recycleBinQuery.EnumerateAsync(ct);
        ct.ThrowIfCancellationRequested();

        var result = new List<FileSystemItem>(entries.Count);
        foreach (var e in entries)
        {
            result.Add(new FileSystemItem
            {
                Name = e.Name,
                Path = e.OriginalPath,
                RecycleBinId = !string.IsNullOrEmpty(e.BinPath) ? e.BinPath : e.OriginalPath,
                Type = e.IsDirectory ? FileSystemItemType.Directory : FileSystemItemType.File,
                Size = e.Size,
                LastModified = e.DeletedAt,
                Extension = e.IsDirectory ? null : Path.GetExtension(e.Name)
            });
        }
        return result;
    }

    private IEnumerable<FileSystemItem> SortItems(IEnumerable<FileSystemItem> items)
    {
        var list = items.ToList();

        // If items contain group headers (e.g., This PC view), don't sort — they're pre-ordered
        if (list.Any(x => x.IsGroupHeader))
            return list;

        // Name is the stable tie-breaker so items that compare equal on the primary key
        // (e.g. same modified date, same size) always appear in a deterministic order instead
        // of the OS enumeration order, which changes between loads.
        var asc = SortDirection == SortDirection.Ascending;
        IComparer<string> nameComparer = OperatingSystem.IsWindows()
            ? NaturalNameComparer.Instance
            : StringComparer.OrdinalIgnoreCase;

        // 1. Primary sort by the selected property, 2. directories first, 3. tie-break by name.
        //    We start with the directories-first key so folders always lead regardless of mode.
        IOrderedEnumerable<FileSystemItem> ordered = list
            .OrderByDescending(x => x.Type == FileSystemItemType.Directory ? 1 : 0);

        ordered = SortMode switch
        {
            FileSortMode.Name => asc
                ? ordered.ThenBy(x => x.Name, nameComparer)
                : ordered.ThenByDescending(x => x.Name, nameComparer),

            FileSortMode.DateModified => asc
                ? ordered.ThenBy(x => x.LastModified ?? DateTime.MinValue)
                : ordered.ThenByDescending(x => x.LastModified ?? DateTime.MinValue),

            FileSortMode.Type => asc
                ? ordered.ThenBy(x => x.Extension ?? "", nameComparer)
                : ordered.ThenByDescending(x => x.Extension ?? "", nameComparer),

            FileSortMode.Size => asc
                ? ordered.ThenBy(x => x.Size ?? 0)
                : ordered.ThenByDescending(x => x.Size ?? 0),

            FileSortMode.Color => asc
                ? ordered.ThenBy(x => string.IsNullOrEmpty(x.FolderColor) ? 1 : 0).ThenBy(x => x.FolderColor ?? "", nameComparer)
                : ordered.ThenBy(x => string.IsNullOrEmpty(x.FolderColor) ? 1 : 0).ThenByDescending(x => x.FolderColor ?? "", nameComparer),

            _ => ordered
        };

        // Final deterministic tie-break by name (ascending) for any items still equal.
        var finalSorted = ordered.ThenBy(x => x.Name, nameComparer).ToList();

        // 3. Apply grouping
        if (GroupMode != FileGroupMode.None)
        {
            return GroupItems(finalSorted);
        }

        return finalSorted;
    }

    private IEnumerable<FileSystemItem> GroupItems(List<FileSystemItem> items)
    {
        return Helpers.FileGroupingHelper.GroupItems(items, GroupMode);
    }

    private async void LoadPreviewAsync(FileSystemItem? item)
    {
        _previewCts?.Cancel();
        _previewCts?.Dispose();
        _previewCts = new CancellationTokenSource();
        var ct = _previewCts.Token;

        if (item is null ||
            item.Type is not (FileSystemItemType.File or FileSystemItemType.Directory))
        {
            ClearPreview();
            return;
        }

        IsPreviewLoading = true;
        HasPreviewError = false;
        PreviewErrorMessage = null;

        try
        {
            var result = await _previewService.GetPreviewAsync(item, ct);
            ct.ThrowIfCancellationRequested();

            var bitmap = result.ImagePath is { } imagePath
                ? await Task.Run(() => Helpers.PreviewBitmapLoader.TryLoad(imagePath, result.ImageWidth), ct)
                : null;
            ct.ThrowIfCancellationRequested();

            PreviewType = result.Type;
            PreviewTextContent = result.TextContent;
            PreviewImagePath = result.ImagePath;
            PreviewBitmap = bitmap;
            PreviewFileName = result.FileName;
            PreviewFileType = result.FileType;
            PreviewFileSize = result.FileSize;
            PreviewLastModified = result.LastModified;
            PreviewFullPath = result.FullPath;
            PreviewImageWidth = result.ImageWidth;
            PreviewImageHeight = result.ImageHeight;
            PreviewCreated = result.Created;

            PreviewMetadata.Clear();
            foreach (var entry in result.Metadata)
                PreviewMetadata.Add(entry);

            if (result.ErrorMessage is not null)
            {
                HasPreviewError = true;
                PreviewErrorMessage = result.ErrorMessage;
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            HasPreviewError = true;
            PreviewErrorMessage = Resources.Strings.Format(nameof(Resources.Strings.PreviewFailedFormat), ex.Message);
            PreviewType = PreviewType.None;
        }
        finally
        {
            IsPreviewLoading = false;
        }
    }

    private void ClearPreview()
    {
        PreviewType = PreviewType.None;
        PreviewTextContent = null;
        PreviewImagePath = null;
        PreviewBitmap = null;
        PreviewFileName = null;
        PreviewFileType = null;
        PreviewFileSize = null;
        PreviewLastModified = null;
        PreviewFullPath = null;
        PreviewImageWidth = null;
        PreviewImageHeight = null;
        PreviewCreated = null;
        PreviewMetadata.Clear();
        HasPreviewError = false;
        PreviewErrorMessage = null;
        IsPreviewLoading = false;
    }

    // --- Quick Look (Spacebar overlay) ---

    [ObservableProperty]
    private bool _isQuickLookVisible;

    [ObservableProperty]
    private FileSystemItem? _quickLookItem;

    [ObservableProperty]
    private PreviewType _quickLookType = PreviewType.None;

    [ObservableProperty]
    private string? _quickLookTextContent;

    [ObservableProperty]
    private Avalonia.Media.Imaging.Bitmap? _quickLookBitmap;

    [ObservableProperty]
    private string? _quickLookFileName;

    [ObservableProperty]
    private string? _quickLookFileType;

    [ObservableProperty]
    private long? _quickLookFileSize;

    [ObservableProperty]
    private DateTime? _quickLookLastModified;

    [ObservableProperty]
    private string? _quickLookFullPath;

    [ObservableProperty]
    private bool _isQuickLookLoading;

    [ObservableProperty]
    private bool _hasQuickLookError;

    [ObservableProperty]
    private string? _quickLookErrorMessage;

    private CancellationTokenSource? _quickLookCts;

    [RelayCommand]
    private void ToggleQuickLook()
    {
        if (IsQuickLookVisible)
        {
            CloseQuickLook();
            return;
        }

        if (SelectedItem is { IsGroupHeader: false } item
            && item.Type != FileSystemItemType.Drive
            && !VirtualPaths.IsVirtual(item.Path))
        {
            IsQuickLookVisible = true;
            LoadQuickLookAsync(item);
        }
    }

    [RelayCommand]
    private void CloseQuickLook()
    {
        _quickLookCts?.Cancel();
        _quickLookCts?.Dispose();
        _quickLookCts = null;

        IsQuickLookVisible = false;
        QuickLookItem = null;
        QuickLookType = PreviewType.None;
        QuickLookTextContent = null;
        QuickLookBitmap = null;
        QuickLookFileName = null;
        QuickLookFileType = null;
        QuickLookFileSize = null;
        QuickLookLastModified = null;
        QuickLookFullPath = null;
        HasQuickLookError = false;
        QuickLookErrorMessage = null;
        IsQuickLookLoading = false;
    }

    // --- Dual Pane (Phase 6) ---

    [RelayCommand]
    private void ToggleDualPane()
    {
        if (IsDualPane)
        {
            SecondaryPane.CancelPendingOperations();
            SecondaryPane.StopWatching();
            IsDualPane = false;
            SetActivePane(PrimaryPane);
        }
        else
        {
            IsDualPane = true;
            var initialPath = !string.IsNullOrWhiteSpace(PrimaryPane.CurrentPath) && !VirtualPaths.IsVirtual(PrimaryPane.CurrentPath)
                ? PrimaryPane.CurrentPath
                : _platformService.HomePath;
            _ = LoadPaneDirectoryAsync(SecondaryPane, initialPath);
        }
    }

    [RelayCommand]
    private void SwitchActivePane()
    {
        if (!IsDualPane)
            return;

        SetActivePane(ReferenceEquals(ActivePane, PrimaryPane) ? SecondaryPane : PrimaryPane);
    }

    [RelayCommand]
    private void SecondaryPaneGoUp()
    {
        if (string.IsNullOrWhiteSpace(SecondaryPane.CurrentPath))
            return;

        var parent = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(SecondaryPane.CurrentPath));
        if (!string.IsNullOrWhiteSpace(parent))
        {
            SecondaryPane.NavigateStandalone(parent);
            _ = LoadPaneDirectoryAsync(SecondaryPane, parent);
        }
    }

    public void SetActivePane(FilePaneViewModel pane)
    {
        if (ReferenceEquals(ActivePane, pane))
            return;

        ActivePane = pane;
        PrimaryPane.IsActive = ReferenceEquals(pane, PrimaryPane);
        SecondaryPane.IsActive = ReferenceEquals(pane, SecondaryPane);

        OnPropertyChanged(nameof(ActivePane));
        OnPropertyChanged(nameof(OtherPane));
        OnPropertyChanged(nameof(Items));
        OnPropertyChanged(nameof(SelectedItems));
        NotifySelectionStateChanged();
    }

    public async Task LoadPaneDirectoryAsync(FilePaneViewModel pane, string path, bool silent = false)
    {
        if (ReferenceEquals(pane, PrimaryPane))
        {
            LoadDirectory(path, silent);
            return;
        }

        var ct = pane.BeginLoad();
        var prevSelected = silent
            ? pane.SelectedItems.Select(i => i.Path).ToHashSet(StringComparer.OrdinalIgnoreCase)
            : null;

        pane.SelectedItems.Clear();
        pane.SelectedItem = null;

        if (!silent)
        {
            pane.CurrentPath = path;
            pane.AddressBarText = VirtualPaths.IsVirtual(path) ? Helpers.VirtualPathDisplayHelper.GetDisplayName(path) : path;
            pane.HasError = false;
            pane.ErrorMessage = string.Empty;
            pane.IsLoading = true;
            pane.IsEmpty = false;
        }

        pane.Items.Clear();

        try
        {
            var items = await pane.LoadRealDirectoryAsync(path, ct, raw => SortItems(raw));
            ct.ThrowIfCancellationRequested();

            pane.Items.AddRange(items);
            pane.ItemCount = pane.Items.Count;
            pane.IsEmpty = pane.ItemCount == 0;

            if (prevSelected is { Count: > 0 })
            {
                foreach (var item in pane.Items)
                {
                    if (prevSelected.Contains(item.Path))
                        pane.SelectedItems.Add(item);
                }
                pane.SelectedItem = pane.SelectedItems.FirstOrDefault();
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            pane.HasError = true;
            pane.ErrorMessage = ex.Message;
        }
        finally
        {
            pane.IsLoading = false;
        }
    }

    /// <summary>
    /// Copies selected items from <paramref name="sourcePane"/> to <paramref name="destinationPane"/>,
    /// capturing both source paths and destination folder at the start of the operation.
    /// </summary>
    public async Task<FileOperationResult> CopyBetweenPanesAsync(FilePaneViewModel sourcePane, FilePaneViewModel destinationPane)
    {
        var sourcePaths = GetPaneSelectedPaths(sourcePane);
        var destinationDir = destinationPane.CurrentPath;

        if (sourcePaths.Count == 0 || string.IsNullOrWhiteSpace(destinationDir) || VirtualPaths.IsVirtual(destinationDir))
            return new FileOperationResult { Success = false, Error = "Invalid source or destination." };

        var result = await _fileOperationManager.CopyAsync(
            sourcePaths,
            destinationDir,
            sourcePaths.Count == 1 ? $"Copying '{Path.GetFileName(sourcePaths[0])}'" : $"Copying {sourcePaths.Count} items",
            conflictResolver: CreateConflictResolver());
        if (result.Success)
        {
            RecordPaneUndoOperation(UndoOperationType.Copy, result, $"Copy {sourcePaths.Count} item(s)");
            await RefreshOpenPanesForDirectoryAsync(destinationDir);
        }

        return result;
    }

    /// <summary>
    /// Moves selected items from <paramref name="sourcePane"/> to <paramref name="destinationPane"/>,
    /// capturing both source paths and destination folder at the start of the operation.
    /// </summary>
    public async Task<FileOperationResult> MoveBetweenPanesAsync(FilePaneViewModel sourcePane, FilePaneViewModel destinationPane)
    {
        var sourcePaths = GetPaneSelectedPaths(sourcePane);
        var sourceDir = sourcePane.CurrentPath;
        var destinationDir = destinationPane.CurrentPath;

        if (sourcePaths.Count == 0 || string.IsNullOrWhiteSpace(destinationDir) || VirtualPaths.IsVirtual(destinationDir))
            return new FileOperationResult { Success = false, Error = "Invalid source or destination." };

        if (string.Equals(Path.TrimEndingDirectorySeparator(sourceDir), Path.TrimEndingDirectorySeparator(destinationDir), StringComparison.OrdinalIgnoreCase))
            return new FileOperationResult { Success = false, Error = "Source and destination are the same folder." };

        var result = await _fileOperationManager.MoveAsync(
            sourcePaths,
            destinationDir,
            sourcePaths.Count == 1 ? $"Moving '{Path.GetFileName(sourcePaths[0])}'" : $"Moving {sourcePaths.Count} items",
            conflictResolver: CreateConflictResolver());
        if (result.Success)
        {
            RecordPaneUndoOperation(UndoOperationType.Move, result, $"Move {sourcePaths.Count} item(s)");
            await RefreshOpenPanesForDirectoryAsync(sourceDir, destinationDir);
        }

        return result;
    }

    private void RecordPaneUndoOperation(UndoOperationType opType, FileOperationResult result, string description)
    {
        var entries = result.Completed
            .Where(c => c.CreatedNew || opType == UndoOperationType.Move)
            .Select(c => new UndoEntry
            {
                SourcePath = c.Source,
                DestinationPath = c.Destination,
                IsDirectory = c.IsDirectory,
                CreatedNew = c.CreatedNew
            })
            .ToList();

        if (entries.Count > 0)
        {
            var op = new UndoableOperation
            {
                Type = opType,
                Description = description,
                Entries = entries
            };
            _historyService.AddOperation(op);

            var msg = opType == UndoOperationType.Copy
                ? (entries.Count == 1 ? Resources.Strings.ToastCopiedSingle : Resources.Strings.Format(nameof(Resources.Strings.ToastCopiedPluralFormat), entries.Count))
                : (entries.Count == 1 ? Resources.Strings.ToastMovedSingle : Resources.Strings.Format(nameof(Resources.Strings.ToastMovedPluralFormat), entries.Count));
            Toast.Show(msg, op.Id);
        }
    }

    [ObservableProperty]
    private bool _trackRecentFolders = true;

    [ObservableProperty]
    private NewTabDestination _newTabTarget = NewTabDestination.Home;

    [ObservableProperty]
    private RowDensity _rowDensity = RowDensity.Normal;

    partial void OnRowDensityChanged(RowDensity value)
    {
        OnPropertyChanged(nameof(RowMinHeight));
        OnPropertyChanged(nameof(DetailsRowPadding));
        OnPropertyChanged(nameof(ListRowMargin));
        OnPropertyChanged(nameof(SidebarItemPadding));
        ScheduleSessionSave();
    }

    public double RowMinHeight => RowDensity switch
    {
        RowDensity.Compact => 24,
        RowDensity.Spacious => 36,
        _ => 28
    };

    public Avalonia.Thickness DetailsRowPadding => RowDensity switch
    {
        RowDensity.Compact => new Avalonia.Thickness(0, 1),
        RowDensity.Spacious => new Avalonia.Thickness(0, 8),
        _ => new Avalonia.Thickness(0, 4)
    };

    public Avalonia.Thickness ListRowMargin => RowDensity switch
    {
        RowDensity.Compact => new Avalonia.Thickness(2, 0),
        RowDensity.Spacious => new Avalonia.Thickness(2, 4),
        _ => new Avalonia.Thickness(2, 1)
    };

    public Avalonia.Thickness SidebarItemPadding => RowDensity switch
    {
        RowDensity.Compact => new Avalonia.Thickness(8, 2),
        RowDensity.Spacious => new Avalonia.Thickness(8, 8),
        _ => new Avalonia.Thickness(8, 5)
    };

    partial void OnNewTabTargetChanged(NewTabDestination value)
    {
        ScheduleSessionSave();
    }

    internal void OpenLocationFromPalette(string path, bool newTab)
    {
        if (string.IsNullOrWhiteSpace(path)) return;
        if (newTab)
        {
            _tabService.CreateTab(path);
        }
        else
        {
            _tabService.ActiveTab.NavigateTo(path);
            LoadDirectory(path);
        }
    }

    internal string GetDefaultTabPath()
        => NewTabTarget == NewTabDestination.PersonalFolder
            ? _platformService.HomePath
            : VirtualPaths.Home;

    partial void OnTrackRecentFoldersChanged(bool value)
    {
        if (_recentFoldersService is not null)
            _recentFoldersService.IsEnabled = value;
        ScheduleSessionSave();
    }

    [RelayCommand]
    private async Task ClearRecentFoldersAsync()
    {
        if (_recentFoldersService is null) return;
        await _recentFoldersService.ClearAsync();
        StatusText = Resources.Strings.RecentFoldersCleared;
    }

    private void ScheduleRecentFolderVisit(string path)
    {
        _recentDwellCts?.Cancel();
        _recentDwellCts?.Dispose();
        if (_recentFoldersService is null || !_recentFoldersService.IsEnabled || VirtualPaths.IsVirtual(path))
            return;

        var cts = new CancellationTokenSource();
        _recentDwellCts = cts;
        var token = cts.Token;

        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(2000, token);
                if (token.IsCancellationRequested) return;
                if (string.Equals(CurrentPath, path, StringComparison.OrdinalIgnoreCase))
                    await _recentFoldersService.RecordVisitAsync(path, token);
            }
            catch (OperationCanceledException)
            {
                // Navigated away before 2 seconds.
            }
            catch
            {
                // Best-effort tracking.
            }
        }, token);
    }

    [ObservableProperty]
    private int _hiddenItemsCount;

    partial void OnHiddenItemsCountChanged(int value) => NotifyEmptyStateProperties();

    partial void OnIsEmptyChanged(bool value) => NotifyEmptyStateProperties();

    public void NotifyEmptyStateProperties()
    {
        OnPropertyChanged(nameof(ShowEmptyOverlay));
        OnPropertyChanged(nameof(EmptyStateSymbol));
        OnPropertyChanged(nameof(EmptyStateMessage));
        OnPropertyChanged(nameof(ShowEmptyCreateButtons));
        OnPropertyChanged(nameof(ShowEmptyHiddenButton));
    }

    public bool ShowEmptyOverlay => IsEmpty && !HasError && !IsLoading && !IsHomeView;

    public FluentIcons.Common.Symbol EmptyStateSymbol => IsRecycleBinView
        ? FluentIcons.Common.Symbol.Delete
        : IsSearchActive
            ? FluentIcons.Common.Symbol.Search
            : HiddenItemsCount > 0
                ? FluentIcons.Common.Symbol.EyeOff
                : FluentIcons.Common.Symbol.FolderOpen;

    public string EmptyStateMessage
    {
        get
        {
            if (IsRecycleBinView) return Resources.Strings.EmptyRecycleBinMessage;
            if (IsSearchActive) return Resources.Strings.NoItemsFound;
            if (HiddenItemsCount > 0)
            {
                return HiddenItemsCount == 1
                    ? Resources.Strings.EmptyHiddenSingle
                    : Resources.Strings.Format(nameof(Resources.Strings.EmptyHiddenPluralFormat), HiddenItemsCount);
            }
            return Resources.Strings.FolderIsEmpty;
        }
    }

    public bool ShowEmptyCreateButtons =>
        ShowEmptyOverlay && !IsRecycleBinView && !IsSearchActive && HiddenItemsCount == 0
        && CanModifyCurrentDirectory && !VirtualPaths.IsVirtual(CurrentPath);

    public bool ShowEmptyHiddenButton =>
        ShowEmptyOverlay && !IsRecycleBinView && !IsSearchActive && HiddenItemsCount > 0;

    public ToastViewModel Toast { get; }

    public CommandPaletteViewModel CommandPalette { get; }

    public void OpenCommandPalette()
    {
        if (HasOpenDialog || IsRenaming) return;
        CommandPalette.Open();
    }

    public HomeViewModel Home { get; }

    public bool IsHomeView => CurrentPath == VirtualPaths.Home;
    public bool IsThisPCView => CurrentPath == VirtualPaths.ThisPC;
    public bool IsFilesViewVisible => !IsHomeView && ContentMode == ExplorerContentMode.Files;
    public bool IsProjectViewVisible => !IsHomeView && ContentMode == ExplorerContentMode.Project;
    public bool IsActionBarVisible => !IsHomeView && ContentMode == ExplorerContentMode.Files;
    public bool IsPreviewPanelVisible => !IsHomeView && IsPreviewVisible;
    public bool IsStatusBarVisible => !IsHomeView;

    private async Task<UndoResult> UndoByIdFromToastAsync(Guid operationId)
    {
        var result = await _historyService.UndoAsync(operationId);
        if (result.ItemsReverted > 0 || result.Success)
            await RefreshCurrentDirectoryAsync();
        return result;
    }

    /// <summary>
    /// Deletes selected items in <paramref name="pane"/>, capturing paths at start.
    /// </summary>
    public async Task<FileOperationResult> DeleteInPaneAsync(FilePaneViewModel pane, bool permanent = false)
    {
        var sourcePaths = GetPaneSelectedPaths(pane);
        var paneDir = pane.CurrentPath;
        if (sourcePaths.Count == 0 || VirtualPaths.IsVirtual(paneDir))
            return new FileOperationResult { Success = false, Error = "Nothing selected to delete." };

        var result = await _fileOpService.DeleteAsync(sourcePaths, permanent, null, CancellationToken.None);
        if (result.Success)
        {
            await RefreshOpenPanesForDirectoryAsync(paneDir);
        }
        return result;
    }

    /// <summary>
    /// Undoes the last recorded file operation and refreshes affected open panes.
    /// </summary>
    public async Task UndoLastOperationAsync()
    {
        await _historyService.UndoAsync();
        await RefreshOpenPanesForDirectoryAsync(PrimaryPane.CurrentPath, IsDualPane ? SecondaryPane.CurrentPath : null);
    }

    private static IReadOnlyList<string> GetPaneSelectedPaths(FilePaneViewModel pane)
    {
        if (pane.SelectedItems.Count > 0)
            return pane.SelectedItems.Where(i => !i.IsGroupHeader && !string.IsNullOrWhiteSpace(i.Path)).Select(i => i.Path).ToList();
        if (pane.SelectedItem is { IsGroupHeader: false } single && !string.IsNullOrWhiteSpace(single.Path))
            return [single.Path];
        return [];
    }

    private async Task RefreshOpenPanesForDirectoryAsync(params string?[] directories)
    {
        foreach (var dir in directories.Where(d => !string.IsNullOrWhiteSpace(d)).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (string.Equals(PrimaryPane.CurrentPath, dir, StringComparison.OrdinalIgnoreCase))
                LoadDirectory(PrimaryPane.CurrentPath, silent: true);
            if (IsDualPane && string.Equals(SecondaryPane.CurrentPath, dir, StringComparison.OrdinalIgnoreCase))
                await LoadPaneDirectoryAsync(SecondaryPane, SecondaryPane.CurrentPath, silent: true);
        }
    }

    [RelayCommand]
    private void QuickLookNext() => StepQuickLook(1);

    [RelayCommand]
    private void QuickLookPrevious() => StepQuickLook(-1);

    [RelayCommand]
    private async Task QuickLookOpenFileAsync()
    {
        var item = QuickLookItem;
        CloseQuickLook();
        if (item is not null)
            await OpenItemAsync(item);
    }

    private void StepQuickLook(int delta)
    {
        var candidates = Items
            .Where(i => !i.IsGroupHeader && i.Type != FileSystemItemType.Drive && !VirtualPaths.IsVirtual(i.Path))
            .ToList();
        if (candidates.Count == 0)
            return;

        var currentIndex = QuickLookItem is not null ? candidates.IndexOf(QuickLookItem) : -1;
        var nextIndex = currentIndex < 0
            ? 0
            : (currentIndex + delta + candidates.Count) % candidates.Count;

        var nextItem = candidates[nextIndex];
        SelectedItem = nextItem;
        LoadQuickLookAsync(nextItem);
    }

    private async void LoadQuickLookAsync(FileSystemItem item)
    {
        _quickLookCts?.Cancel();
        _quickLookCts?.Dispose();
        _quickLookCts = new CancellationTokenSource();
        var ct = _quickLookCts.Token;

        QuickLookItem = item;
        QuickLookFileName = item.Name;
        QuickLookFileSize = item.Size;
        QuickLookLastModified = item.LastModified;
        QuickLookFullPath = item.Path;
        QuickLookBitmap = null;
        QuickLookTextContent = null;
        QuickLookType = PreviewType.None;
        IsQuickLookLoading = true;
        HasQuickLookError = false;
        QuickLookErrorMessage = null;

        try
        {
            var result = await _previewService.GetPreviewAsync(item, ct);
            ct.ThrowIfCancellationRequested();

            var bitmap = result.ImagePath is { } imagePath
                ? await Task.Run(() => Helpers.PreviewBitmapLoader.TryLoad(imagePath, result.ImageWidth, maxWidth: 1600), ct)
                : null;
            ct.ThrowIfCancellationRequested();

            QuickLookType = result.Type;
            QuickLookTextContent = result.TextContent;
            QuickLookBitmap = bitmap;
            QuickLookFileName = result.FileName;
            QuickLookFileType = result.FileType;
            QuickLookFileSize = result.FileSize;
            QuickLookLastModified = result.LastModified;
            QuickLookFullPath = result.FullPath;

            if (result.ErrorMessage is not null)
            {
                HasQuickLookError = true;
                QuickLookErrorMessage = result.ErrorMessage;
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            HasQuickLookError = true;
            QuickLookErrorMessage = ex.Message;
            QuickLookType = PreviewType.None;
        }
        finally
        {
            IsQuickLookLoading = false;
        }
    }

    private void UpdateBreadcrumbs(string path)
    {
        Breadcrumbs.Clear();

        // Handle virtual paths
        if (VirtualPaths.IsVirtual(path))
        {
            Breadcrumbs.Add(new BreadcrumbItem { Name = Helpers.VirtualPathDisplayHelper.GetDisplayName(path), Path = path, IsLast = true, IsFirst = true });
            return;
        }

        var segments = new List<BreadcrumbItem>();
        var current = path;

        while (!string.IsNullOrEmpty(current))
        {
            var name = Path.GetFileName(current);
            if (string.IsNullOrEmpty(name)) name = current;
            segments.Add(new BreadcrumbItem { Name = name, Path = current });
            var parent = Path.GetDirectoryName(current);
            if (string.Equals(parent, current, StringComparison.OrdinalIgnoreCase)) break;
            current = parent;
        }

        segments.Reverse();
        // Mark the last segment for visual hierarchy, and the first to drop its leading chevron.
        if (segments.Count > 0)
        {
            segments[^1].IsLast = true;
            segments[0].IsFirst = true;
        }
        foreach (var segment in segments)
            Breadcrumbs.Add(segment);
    }

    private void NotifyNavigationState()
    {
        OnPropertyChanged(nameof(CanGoBack));
        OnPropertyChanged(nameof(CanGoForward));
        OnPropertyChanged(nameof(CanGoUp));
    }

}
