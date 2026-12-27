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

public partial class MainWindowViewModel
{
    // --- Sorting & Grouping Commands ---

    [RelayCommand]
    private void SetSortMode(FileSortMode mode)
    {
        SortMode = mode;
        _tabService.ActiveTab?.SortMode = mode;
        NotifySortIndicators();
        if (IsSearchActive)
            ReSortItemsInMemory();
        else
            LoadDirectory(CurrentPath);
    }

    /// <summary>
    /// Sorts by the given column (from a details-view header click). Clicking the current sort
    /// column toggles the direction; clicking a different column sorts it ascending.
    /// </summary>
    [RelayCommand]
    private void SortByColumn(FileSortMode mode)
    {
        if (SortMode == mode)
            SortDirection = SortDirection == SortDirection.Ascending
                ? SortDirection.Descending
                : SortDirection.Ascending;
        else
        {
            SortMode = mode;
            SortDirection = SortDirection.Ascending;
        }

        if (_tabService.ActiveTab is { } tab)
        {
            tab.SortMode = SortMode;
            tab.SortDirection = SortDirection;
        }

        NotifySortIndicators();
        if (IsSearchActive)
            ReSortItemsInMemory();
        else
            LoadDirectory(CurrentPath);
    }

    // --- Details-view header sort indicators (arrow shown on the active column) ---
    public bool IsSortedByName => SortMode == FileSortMode.Name;
    public bool IsSortedByModified => SortMode == FileSortMode.DateModified;
    public bool IsSortedBySize => SortMode == FileSortMode.Size;
    public bool IsSortedByColor => SortMode == FileSortMode.Color;
    public string SortDirectionGlyph => SortDirection == SortDirection.Ascending ? "\u25B2" : "\u25BC"; // ▲ / ▼

    private void NotifySortIndicators()
    {
        OnPropertyChanged(nameof(IsSortedByName));
        OnPropertyChanged(nameof(IsSortedByModified));
        OnPropertyChanged(nameof(IsSortedBySize));
        OnPropertyChanged(nameof(IsSortedByColor));
        OnPropertyChanged(nameof(SortDirectionGlyph));
    }

    [RelayCommand]
    private void SetSortDirection(SortDirection direction)
    {
        SortDirection = direction;
        if (_tabService.ActiveTab != null)
        {
            _tabService.ActiveTab.SortDirection = direction;
        }
        NotifySortIndicators();
        if (IsSearchActive)
            ReSortItemsInMemory();
        else
            LoadDirectory(CurrentPath);
    }

    private void ReSortItemsInMemory()
    {
        var raw = Items.Where(x => !x.IsGroupHeader).ToList();
        var sorted = SortItems(raw).ToList();
        Items.Clear();
        foreach (var item in sorted)
            Items.Add(item);
    }

    [RelayCommand]
    private void SetGroupMode(FileGroupMode mode)
    {
        GroupMode = mode;
        if (_tabService.ActiveTab != null)
        {
            _tabService.ActiveTab.GroupMode = mode;
        }
        if (IsSearchActive)
            ReSortItemsInMemory();
        else
            LoadDirectory(CurrentPath);
    }

    [RelayCommand]
    private void ToggleShowHiddenFiles()
    {
        ShowHiddenFiles = !ShowHiddenFiles;
        if (_tabService.ActiveTab != null)
        {
            _tabService.ActiveTab.ShowHiddenFiles = ShowHiddenFiles;
        }
        LoadDirectory(CurrentPath);
    }

    [RelayCommand]
    private void ToggleShowItemInfo()
    {
        ShowItemInfo = !ShowItemInfo;
    }

    /// <summary>
    /// Maps any <see cref="ThemeMode"/> (including legacy Light/Dark/System) to one of the
    /// four current themes, matching the normalization done by <see cref="ThemeService"/>.
    /// </summary>
    private static ThemeMode NormalizeTheme(ThemeMode mode) => mode switch
    {
        ThemeMode.RefinedMinimalism or
        ThemeMode.ModernPastel or
        ThemeMode.AdvancedHierarchy or
        ThemeMode.ContextualDark => mode,
        ThemeMode.Dark => ThemeMode.ContextualDark,
        _ => ThemeMode.RefinedMinimalism
    };

    [RelayCommand]
    private void SetThemeRefinedMinimalism() => CurrentTheme = ThemeMode.RefinedMinimalism;

    [RelayCommand]
    private void SetThemeModernPastel() => CurrentTheme = ThemeMode.ModernPastel;

    [RelayCommand]
    private void SetThemeAdvancedHierarchy() => CurrentTheme = ThemeMode.AdvancedHierarchy;

    [RelayCommand]
    private void SetThemeContextualDark() => CurrentTheme = ThemeMode.ContextualDark;

    /// <summary>
    /// Cycles through the four themes in order (used by the toolbar quick-switch button).
    /// </summary>
    [RelayCommand]
    private void ToggleTheme()
    {
        CurrentTheme = CurrentTheme switch
        {
            ThemeMode.RefinedMinimalism => ThemeMode.ModernPastel,
            ThemeMode.ModernPastel => ThemeMode.AdvancedHierarchy,
            ThemeMode.AdvancedHierarchy => ThemeMode.ContextualDark,
            ThemeMode.ContextualDark => ThemeMode.RefinedMinimalism,
            // Legacy values collapse onto the cycle start
            _ => ThemeMode.RefinedMinimalism
        };
    }

    // --- Search logic ---
    
    partial void OnSearchQueryChanged(string value)
    {
        if (_tabService.ActiveTab != null)
        {
            _tabService.ActiveTab.SearchQuery = value;
        }
        
        // Cancel any previous search
        _searchCts?.Cancel();
        _searchCts?.Dispose();
        _searchCts = new CancellationTokenSource();

        if (string.IsNullOrWhiteSpace(value))
        {
            if (_suppressSearchClearReload)
                return;
            // Immediately clear search and restore directory view
            ExecuteSearch(value, _searchCts.Token);
        }
        else
        {
            // Debounce: wait briefly before starting search to avoid cancelling on every keystroke
            var cts = _searchCts;
            _ = DebounceSearchAsync(value, cts);
        }
    }

    private async Task DebounceSearchAsync(string query, CancellationTokenSource cts)
    {
        try
        {
            await Task.Delay(300, cts.Token);
            ExecuteSearch(query, cts.Token);
        }
        catch (OperationCanceledException)
        {
            // Expected when user types quickly
        }
    }

    private async void ExecuteSearch(string query, CancellationToken? token = null)
    {
        // Use the token captured when this search was launched, not the current field,
        // so a newer search's CTS can't be mistaken for this one (cancellation race).
        var ct = token ?? _searchCts?.Token ?? CancellationToken.None;

        if (string.IsNullOrWhiteSpace(query))
        {
            IsSearchActive = false;
            if (_tabService.ActiveTab != null)
                _tabService.ActiveTab.SearchActive = false;
            
            LoadDirectory(CurrentPath);
            return;
        }

        // Cannot search in virtual paths — use home directory as fallback
        var searchPath = CurrentPath;
        if (string.IsNullOrEmpty(searchPath) || VirtualPaths.IsVirtual(searchPath))
            searchPath = _platformService.HomePath;

        IsSearchActive = true;
        if (_tabService.ActiveTab != null)
            _tabService.ActiveTab.SearchActive = true;

        IsLoading = true;
        IsEmpty = false;
        Items.Clear();
        ItemCount = 0;
        StatusText = "Searching...";

        try
        {
            var searchResults = new List<FileSystemItem>();

            // First: quickly show matches from immediate directory
            try
            {
                var immediateItems = await _fileSystemService.GetItemsAsync(searchPath, ct);
                var immediateMatches = immediateItems
                    .Where(i => i.Name.Contains(query, StringComparison.OrdinalIgnoreCase))
                    .ToList();
                if (immediateMatches.Count > 0)
                {
                    searchResults.AddRange(immediateMatches);
                    UpdateSearchUI(searchResults);
                    StatusText = $"{searchResults.Count} results";
                }
            }
            catch (OperationCanceledException) { throw; }
            catch { /* Directory might not be accessible */ }

            // Then: recursive search for deeper results (HashSet + 250ms throttle — M-11)
            var seenPaths = new HashSet<string>(
                searchResults.Select(r => r.Path), StringComparer.OrdinalIgnoreCase);
            var lastUiUpdateMs = Environment.TickCount64;

            await foreach (var item in _searchService.SearchAsync(searchPath, query, ct))
            {
                if (!seenPaths.Add(item.Path))
                    continue;

                searchResults.Add(item);

                var nowMs = Environment.TickCount64;
                if (nowMs - lastUiUpdateMs >= 250)
                {
                    lastUiUpdateMs = nowMs;
                    UpdateSearchUI(searchResults);
                    StatusText = $"{searchResults.Count} results...";
                }
            }
            
            UpdateSearchUI(searchResults);
            
            IsEmpty = searchResults.Count == 0;
            // SearchService stops 5 levels down and skips system folders: say so, so that an
            // empty result is not read as "the file does not exist".
            StatusText = (IsEmpty ? "No items found" : $"{searchResults.Count} results")
                + " (searched 5 subfolder levels, system folders skipped)";
        }
        catch (OperationCanceledException)
        {
            // Ignore
        }
        catch (Exception ex)
        {
            HasError = true;
            ErrorMessage = $"Search failed: {ex.Message}";
            StatusText = "Error";
        }
        finally
        {
            IsLoading = false;
        }
    }

    private void UpdateSearchUI(List<FileSystemItem> results)
    {
        var sorted = SortItems(results);
        Items.ReplaceAll(sorted);
        ItemCount = Items.Count;
    }

    [RelayCommand]
    private void ClearSearch()
    {
        SearchQuery = string.Empty; // Triggers OnSearchQueryChanged
    }

    private sealed class NaturalNameComparer : IComparer<string>
    {
        public static readonly NaturalNameComparer Instance = new();

        [System.Runtime.InteropServices.DllImport("shlwapi.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        private static extern int StrCmpLogicalW(string psz1, string psz2);

        public int Compare(string? x, string? y)
        {
            if (ReferenceEquals(x, y)) return 0;
            if (x is null) return -1;
            if (y is null) return 1;
            return StrCmpLogicalW(x, y);
        }
    }
}
