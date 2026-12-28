using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NexusExplorer.App.Resources;
using NexusExplorer.Core.Abstractions;
using NexusExplorer.Core.Models;

namespace NexusExplorer.App.ViewModels;

public sealed partial class HomeCardItem : ObservableObject
{
    public required string Name { get; init; }
    public required string Path { get; init; }
    public string Subtitle { get; init; } = string.Empty;
    public string TimeLabel { get; init; } = string.Empty;
    public string IconKey { get; init; } = "folder";
    public bool IsRecent { get; init; }
    public bool IsDrive { get; init; }
    public bool CanPin { get; init; }
    public bool CanUnpin { get; init; }
    public string SpaceLabel { get; init; } = string.Empty;
    public double DriveUsedPercent { get; init; }
    public bool HasDriveSpace { get; init; }

    [ObservableProperty]
    private bool _isAvailable = true;

    [ObservableProperty]
    private bool _isSelected;
}

/// <summary>
/// ViewModel for the Home virtual location (<c>shell:Home</c>).
/// </summary>
public sealed partial class HomeViewModel : ObservableObject
{
    private readonly Func<IEnumerable<NavigationItem>> _getPinnedItems;
    private readonly Func<IEnumerable<NavigationItem>> _getDriveItems;
    private readonly IRecentFoldersService? _recentFoldersService;
    private readonly Action<string, bool> _openFolder;
    private readonly Action<string> _pinFolder;
    private readonly Action<string> _unpinFolder;
    private readonly Func<string, bool> _isPinned;

    public ObservableCollection<HomeCardItem> PinnedItems { get; } = [];
    public ObservableCollection<HomeCardItem> RecentItems { get; } = [];
    public ObservableCollection<HomeCardItem> DriveItems { get; } = [];

    [ObservableProperty]
    private bool _hasPinned;

    [ObservableProperty]
    private bool _hasRecent;

    [ObservableProperty]
    private bool _showRecentEmptyHint;

    [ObservableProperty]
    private bool _hasDrives;

    [ObservableProperty]
    private HomeCardItem? _selectedCard;

    public HomeViewModel()
        : this(
            () => [],
            () => [],
            null,
            (_, _) => { },
            _ => { },
            _ => { },
            _ => false)
    {
    }

    public HomeViewModel(
        Func<IEnumerable<NavigationItem>> getPinnedItems,
        Func<IEnumerable<NavigationItem>> getDriveItems,
        IRecentFoldersService? recentFoldersService,
        Action<string, bool> openFolder,
        Action<string> pinFolder,
        Action<string> unpinFolder,
        Func<string, bool> isPinned)
    {
        _getPinnedItems = getPinnedItems;
        _getDriveItems = getDriveItems;
        _recentFoldersService = recentFoldersService;
        _openFolder = openFolder;
        _pinFolder = pinFolder;
        _unpinFolder = unpinFolder;
        _isPinned = isPinned;
    }

    public async Task RefreshAsync(CancellationToken ct = default)
    {
        LoadPinned();
        LoadDrives();
        await LoadRecentAsync(ct);
    }

    private void LoadPinned()
    {
        PinnedItems.Clear();
        foreach (var item in _getPinnedItems())
        {
            if (item.Path == VirtualPaths.Home || VirtualPaths.IsVirtual(item.Path))
                continue;

            PinnedItems.Add(new HomeCardItem
            {
                Name = item.Name,
                Path = item.Path,
                Subtitle = FormatShortPath(item.Path),
                IconKey = item.IconKey ?? "folder",
                IsAvailable = item.IsAvailable,
                CanPin = false,
                CanUnpin = _isPinned(item.Path)
            });
        }
        HasPinned = PinnedItems.Count > 0;
    }

    private void LoadDrives()
    {
        DriveItems.Clear();
        foreach (var d in _getDriveItems())
        {
            if (VirtualPaths.IsVirtual(d.Path))
                continue;

            DriveItems.Add(new HomeCardItem
            {
                Name = d.Name,
                Path = d.Path,
                IconKey = d.IconKey ?? "drive",
                IsDrive = true,
                IsAvailable = d.IsAvailable,
                HasDriveSpace = d.HasDriveSpace,
                DriveUsedPercent = d.DriveUsagePercent,
                SpaceLabel = d.DriveSpaceTooltip ?? string.Empty
            });
        }
        HasDrives = DriveItems.Count > 0;
    }

    private async Task LoadRecentAsync(CancellationToken ct)
    {
        RecentItems.Clear();
        if (_recentFoldersService is null)
        {
            HasRecent = false;
            ShowRecentEmptyHint = true;
            return;
        }

        var entries = await _recentFoldersService.GetRecentAsync(12, ct);
        if (ct.IsCancellationRequested) return;

        var cards = new List<HomeCardItem>(entries.Count);
        foreach (var entry in entries)
        {
            var pinned = _isPinned(entry.Path);
            cards.Add(new HomeCardItem
            {
                Name = Path.GetFileName(entry.Path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)) is { Length: > 0 } n
                    ? n
                    : entry.Path,
                Path = entry.Path,
                Subtitle = FormatShortPath(entry.Path),
                TimeLabel = FormatRelativeTime(entry.LastOpenedUtc, DateTime.UtcNow),
                IsRecent = true,
                CanPin = !pinned,
                CanUnpin = pinned
            });
        }

        foreach (var card in cards)
            RecentItems.Add(card);

        HasRecent = RecentItems.Count > 0;
        ShowRecentEmptyHint = !HasRecent && _recentFoldersService.IsEnabled;

        // Check existence in background with 800 ms limit per item; never remove disconnected ones.
        _ = Task.Run(async () =>
        {
            foreach (var card in cards)
            {
                if (ct.IsCancellationRequested) return;
                var exists = await _recentFoldersService.CheckExistsAsync(card.Path, ct: ct);
                if (ct.IsCancellationRequested) return;
                if (!exists)
                    card.IsAvailable = false;
            }
        }, ct);
    }

    [RelayCommand]
    public void OpenCard(HomeCardItem? card)
    {
        if (card is null) return;
        _openFolder(card.Path, false);
    }

    [RelayCommand]
    public void OpenCardInNewTab(HomeCardItem? card)
    {
        if (card is null) return;
        _openFolder(card.Path, true);
    }

    [RelayCommand]
    private void PinCard(HomeCardItem? card)
    {
        if (card is null || card.IsDrive) return;
        _pinFolder(card.Path);
        _ = RefreshAsync();
    }

    [RelayCommand]
    private void UnpinCard(HomeCardItem? card)
    {
        if (card is null || card.IsDrive) return;
        _unpinFolder(card.Path);
        _ = RefreshAsync();
    }

    [RelayCommand]
    private async Task RemoveRecentAsync(HomeCardItem? card)
    {
        if (card is null || _recentFoldersService is null) return;
        await _recentFoldersService.RemoveAsync(card.Path);
        await LoadRecentAsync(CancellationToken.None);
    }

    public IReadOnlyList<HomeCardItem> GetAllCardsInOrder()
    {
        var all = new List<HomeCardItem>(PinnedItems.Count + RecentItems.Count + DriveItems.Count);
        all.AddRange(PinnedItems);
        all.AddRange(RecentItems);
        all.AddRange(DriveItems);
        return all;
    }

    public void MoveSelection(int delta)
    {
        var all = GetAllCardsInOrder();
        if (all.Count == 0) return;

        int index = SelectedCard is null ? -1 : -1;
        for (int i = 0; i < all.Count; i++)
        {
            if (ReferenceEquals(all[i], SelectedCard))
            {
                index = i;
                break;
            }
        }

        int next = index < 0
            ? (delta >= 0 ? 0 : all.Count - 1)
            : Math.Clamp(index + delta, 0, all.Count - 1);

        if (SelectedCard is not null)
            SelectedCard.IsSelected = false;
        SelectedCard = all[next];
        SelectedCard.IsSelected = true;
    }

    public static string FormatShortPath(string path)
    {
        var parent = Path.GetDirectoryName(path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        if (string.IsNullOrEmpty(parent))
            return path;

        var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (!string.IsNullOrEmpty(userProfile) &&
            parent.StartsWith(userProfile, StringComparison.OrdinalIgnoreCase))
        {
            return "~" + parent[userProfile.Length..];
        }
        return parent;
    }

    public static string FormatRelativeTime(DateTime utcTime, DateTime utcNow)
    {
        var diff = utcNow - utcTime;
        if (diff.TotalMinutes < 1)
            return Strings.TimeJustNow;
        if (diff.TotalHours < 1)
            return Strings.Format(nameof(Strings.TimeMinutesAgoFormat), (int)diff.TotalMinutes);
        if (diff.TotalDays < 1)
            return Strings.Format(nameof(Strings.TimeHoursAgoFormat), (int)diff.TotalHours);
        if (diff.TotalDays < 2)
            return Strings.TimeYesterday;
        if (diff.TotalDays < 14)
            return Strings.Format(nameof(Strings.TimeDaysAgoFormat), (int)diff.TotalDays);

        return utcTime.ToLocalTime().ToString("d");
    }
}
