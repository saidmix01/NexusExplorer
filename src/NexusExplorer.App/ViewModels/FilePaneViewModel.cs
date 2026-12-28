using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using NexusExplorer.App.Collections;
using NexusExplorer.App.Helpers;
using NexusExplorer.Core.Abstractions;
using NexusExplorer.Core.Models;

namespace NexusExplorer.App.ViewModels;

/// <summary>
/// Encapsulates the state and operations of a single file-browser pane:
/// path, items, selection, sorting/grouping, loading, search, and file watching.
/// </summary>
public sealed partial class FilePaneViewModel : ObservableObject, IDisposable
{
    private readonly IFileSystemService _fileSystemService;
    private readonly ISearchService _searchService;
    private readonly IFolderColorService? _folderColorService;
    private readonly IFileWatcherService? _fileWatcherService;
    private readonly ILogger _logger;

    private CancellationTokenSource? _loadCts;
    private CancellationTokenSource? _searchCts;
    private bool _disposed;

    public string PaneId { get; }

    [ObservableProperty]
    private bool _isActive = true;

    [ObservableProperty]
    private string _currentPath = string.Empty;

    [ObservableProperty]
    private string _addressBarText = string.Empty;

    [ObservableProperty]
    private FileSystemItem? _selectedItem;

    [ObservableProperty]
    private int _itemCount;

    [ObservableProperty]
    private bool _isLoading;

    [ObservableProperty]
    private bool _isEmpty;

    [ObservableProperty]
    private bool _hasError;

    [ObservableProperty]
    private string _errorMessage = string.Empty;

    [ObservableProperty]
    private FileSortMode _sortMode = FileSortMode.Name;

    [ObservableProperty]
    private SortDirection _sortDirection = SortDirection.Ascending;

    [ObservableProperty]
    private FileGroupMode _groupMode = FileGroupMode.None;

    [ObservableProperty]
    private bool _showHiddenFiles;

    [ObservableProperty]
    private string _searchQuery = string.Empty;

    [ObservableProperty]
    private bool _isSearchActive;

    public BulkObservableCollection<FileSystemItem> Items { get; } = [];
    public ObservableCollection<FileSystemItem> SelectedItems { get; } = [];
    public ObservableCollection<BreadcrumbItem> Breadcrumbs { get; } = [];

    /// <summary>Navigation history for standalone/secondary panes.</summary>
    public Stack<string> BackStack { get; } = new();
    public Stack<string> ForwardStack { get; } = new();
    public bool CanGoBack => BackStack.Count > 0;
    public bool CanGoForward => ForwardStack.Count > 0;

    public event EventHandler? FileWatcherChanged;

    public FilePaneViewModel(
        string paneId,
        IFileSystemService fileSystemService,
        ISearchService searchService,
        IFolderColorService? folderColorService = null,
        IFileWatcherService? fileWatcherService = null,
        ILogger? logger = null)
    {
        PaneId = paneId;
        _fileSystemService = fileSystemService;
        _searchService = searchService;
        _folderColorService = folderColorService;
        _fileWatcherService = fileWatcherService;
        _logger = logger ?? NullLogger<FilePaneViewModel>.Instance;

        if (_fileWatcherService is not null)
            _fileWatcherService.Changed += OnWatcherChanged;
    }

    private void OnWatcherChanged(object? sender, EventArgs e)
    {
        FileWatcherChanged?.Invoke(this, e);
    }

    public void WatchPath(string path)
    {
        if (_fileWatcherService is null) return;
        if (string.IsNullOrWhiteSpace(path) || VirtualPaths.IsVirtual(path))
            _fileWatcherService.StopWatching();
        else
            _fileWatcherService.Watch(path);
    }

    public void StopWatching() => _fileWatcherService?.StopWatching();

    public void CancelPendingOperations()
    {
        _loadCts?.Cancel();
        _loadCts?.Dispose();
        _loadCts = null;

        _searchCts?.Cancel();
        _searchCts?.Dispose();
        _searchCts = null;
    }

    public CancellationToken BeginLoad()
    {
        _loadCts?.Cancel();
        _loadCts?.Dispose();
        _loadCts = new CancellationTokenSource();
        return _loadCts.Token;
    }

    public CancellationToken BeginSearch()
    {
        _searchCts?.Cancel();
        _searchCts?.Dispose();
        _searchCts = new CancellationTokenSource();
        return _searchCts.Token;
    }

    public void CancelSearch()
    {
        _searchCts?.Cancel();
        _searchCts?.Dispose();
        _searchCts = null;
    }

    public List<FileSystemItem> SortAndGroup(List<FileSystemItem> rawItems, Func<List<FileSystemItem>, IEnumerable<FileSystemItem>>? sortItems = null)
    {
        var visible = FileGroupingHelper.FilterHidden(rawItems, ShowHiddenFiles).ToList();
        var sorted = sortItems is not null ? sortItems(visible).ToList() : visible;
        return FileGroupingHelper.GroupItems(sorted, GroupMode).ToList();
    }

    public async Task<IReadOnlyList<FileSystemItem>> LoadRealDirectoryAsync(
        string path,
        CancellationToken ct,
        Func<List<FileSystemItem>, IEnumerable<FileSystemItem>>? sortItems = null)
    {
        var resultItems = await _fileSystemService.GetItemsAsync(path, ct);
        ct.ThrowIfCancellationRequested();

        var list = resultItems.ToList();
        return SortAndGroup(list, sortItems);
    }

    public async IAsyncEnumerable<FileSystemItem> SearchDirectoryAsync(
        string searchPath,
        string query,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
    {
        await foreach (var item in _searchService.SearchAsync(searchPath, query, ct))
        {
            if (!ShowHiddenFiles && item.IsHidden)
                continue;
            yield return item;
        }
    }

    public void NavigateStandalone(string path)
    {
        if (!string.IsNullOrEmpty(CurrentPath) &&
            !string.Equals(CurrentPath, path, StringComparison.OrdinalIgnoreCase))
        {
            BackStack.Push(CurrentPath);
            ForwardStack.Clear();
            OnPropertyChanged(nameof(CanGoBack));
            OnPropertyChanged(nameof(CanGoForward));
        }
    }

    public string? GoBackStandalone()
    {
        if (BackStack.Count == 0) return null;
        if (!string.IsNullOrEmpty(CurrentPath))
            ForwardStack.Push(CurrentPath);
        var target = BackStack.Pop();
        OnPropertyChanged(nameof(CanGoBack));
        OnPropertyChanged(nameof(CanGoForward));
        return target;
    }

    public string? GoForwardStandalone()
    {
        if (ForwardStack.Count == 0) return null;
        if (!string.IsNullOrEmpty(CurrentPath))
            BackStack.Push(CurrentPath);
        var target = ForwardStack.Pop();
        OnPropertyChanged(nameof(CanGoBack));
        OnPropertyChanged(nameof(CanGoForward));
        return target;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        CancelPendingOperations();
        if (_fileWatcherService is not null)
        {
            _fileWatcherService.Changed -= OnWatcherChanged;
            _fileWatcherService.StopWatching();
        }
    }
}
