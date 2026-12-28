using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FluentIcons.Common;
using NexusExplorer.App.Helpers;
using NexusExplorer.App.Resources;
using NexusExplorer.Core.Abstractions;

namespace NexusExplorer.App.ViewModels;

/// <summary>
/// ViewModel for the Ctrl+Shift+P Command Palette overlay.
/// </summary>
public sealed partial class CommandPaletteViewModel : ObservableObject
{
    private readonly IRecentFoldersService? _recentFoldersService;
    private readonly Func<IReadOnlyList<CommandPaletteItem>> _buildBaseItems;
    private readonly Func<IReadOnlyList<string>> _getPinnedFolderPaths;
    private readonly Action<string, bool> _openFolder;

    private readonly List<string> _recentCommandIds = [];
    private List<CommandPaletteItem> _allItems = [];
    private CancellationTokenSource? _pathProbeCts;

    public ObservableCollection<CommandPaletteItem> Results { get; } = [];

    [ObservableProperty]
    private bool _isOpen;

    [ObservableProperty]
    private string _searchText = string.Empty;

    [ObservableProperty]
    private CommandPaletteItem? _selectedItem;

    [ObservableProperty]
    private bool _hasNoResults;

    public CommandPaletteViewModel(
        Func<IReadOnlyList<CommandPaletteItem>> buildBaseItems,
        Func<IReadOnlyList<string>> getPinnedFolderPaths,
        Action<string, bool> openFolder,
        IRecentFoldersService? recentFoldersService = null)
    {
        _buildBaseItems = buildBaseItems;
        _getPinnedFolderPaths = getPinnedFolderPaths;
        _openFolder = openFolder;
        _recentFoldersService = recentFoldersService;
    }

    public async void Open()
    {
        CancelPathProbe();
        _allItems = BuildAllItemsSync(recentFolders: []);
        SearchText = string.Empty;
        RefreshResults();
        IsOpen = true;

        if (_recentFoldersService is not null)
        {
            try
            {
                var recent = await _recentFoldersService.GetRecentAsync(12);
                if (!IsOpen) return;
                _allItems = BuildAllItemsSync(recent);
                RefreshResults();
            }
            catch
            {
                // Best-effort recent folder population.
            }
        }
    }

    [RelayCommand]
    public void Close()
    {
        CancelPathProbe();
        IsOpen = false;
    }

    partial void OnSearchTextChanged(string value)
    {
        RefreshResults();

        if (CommandPaletteSearch.LooksLikeFilePath(value))
            _ = ProbePathAsync(value.Trim());
        else
            CancelPathProbe();
    }

    public void MoveSelection(int delta)
    {
        if (Results.Count == 0) return;

        int index = SelectedItem is null ? -1 : Results.IndexOf(SelectedItem);
        int next = index < 0
            ? (delta >= 0 ? 0 : Results.Count - 1)
            : (index + delta + Results.Count) % Results.Count;

        SelectedItem = Results[next];
    }

    public void ExecuteSelected(bool openInNewTab = false)
    {
        if (SelectedItem is null) return;
        ExecuteItem(SelectedItem, openInNewTab);
    }

    public void ExecuteItem(CommandPaletteItem? item, bool openInNewTab = false)
    {
        if (item is null) return;
        if (!item.CheckCanExecute())
        {
            RefreshResults();
            return;
        }

        RecordRecentCommand(item.Id);
        Close();
        item.Execute(openInNewTab);
    }

    private void RefreshResults()
    {
        var ranked = CommandPaletteSearch.FilterAndRank(_allItems, SearchText, _recentCommandIds);
        Results.Clear();
        foreach (var item in ranked)
            Results.Add(item);

        HasNoResults = Results.Count == 0;
        SelectedItem = Results.Count > 0 ? Results[0] : null;
    }

    private List<CommandPaletteItem> BuildAllItemsSync(IReadOnlyList<RecentFolderEntry> recentFolders)
    {
        var list = new List<CommandPaletteItem>(_buildBaseItems());
        var seenPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var entry in recentFolders)
        {
            if (!seenPaths.Add(entry.Path)) continue;
            list.Add(CreateFolderItem(entry.Path, "folder.recent:"));
        }

        foreach (var path in _getPinnedFolderPaths())
        {
            if (!seenPaths.Add(path)) continue;
            list.Add(CreateFolderItem(path, "folder.pinned:"));
        }

        return list;
    }

    private CommandPaletteItem CreateFolderItem(string path, string idPrefix)
    {
        var name = Path.GetFileName(path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        if (string.IsNullOrEmpty(name)) name = path;

        return new CommandPaletteItem
        {
            Id = idPrefix + path,
            Title = name,
            Subtitle = path,
            Keywords = $"folder carpeta {path}",
            IconSymbol = Symbol.Folder,
            Category = Strings.CategoryFolders,
            IsFolder = true,
            Execute = newTab => _openFolder(path, newTab)
        };
    }

    private async Task ProbePathAsync(string candidatePath)
    {
        CancelPathProbe();
        var cts = new CancellationTokenSource();
        _pathProbeCts = cts;
        var token = cts.Token;

        try
        {
            bool exists;
            if (_recentFoldersService is not null)
            {
                exists = await _recentFoldersService.CheckExistsAsync(candidatePath, TimeSpan.FromMilliseconds(500), token);
            }
            else
            {
                var check = Task.Run(() => Directory.Exists(candidatePath), CancellationToken.None);
                var done = await Task.WhenAny(check, Task.Delay(500, token));
                exists = done == check && await check;
            }

            if (token.IsCancellationRequested || !IsOpen || !exists)
                return;

            if (!string.Equals(SearchText.Trim(), candidatePath, StringComparison.OrdinalIgnoreCase))
                return;

            var directItem = new CommandPaletteItem
            {
                Id = "folder.direct:" + candidatePath,
                Title = Strings.Format(nameof(Strings.CommandOpenPathFormat), candidatePath),
                Subtitle = candidatePath,
                IconSymbol = Symbol.FolderOpen,
                Category = Strings.CategoryFolders,
                IsFolder = true,
                Execute = newTab => _openFolder(candidatePath, newTab)
            };

            Results.Insert(0, directItem);
            HasNoResults = false;
            SelectedItem = directItem;
        }
        catch (OperationCanceledException)
        {
            // Typing continued.
        }
    }

    private void RecordRecentCommand(string id)
    {
        _recentCommandIds.Remove(id);
        _recentCommandIds.Insert(0, id);
        if (_recentCommandIds.Count > 20)
            _recentCommandIds.RemoveAt(_recentCommandIds.Count - 1);
    }

    private void CancelPathProbe()
    {
        var cts = Interlocked.Exchange(ref _pathProbeCts, null);
        if (cts is not null)
        {
            cts.Cancel();
            cts.Dispose();
        }
    }
}
