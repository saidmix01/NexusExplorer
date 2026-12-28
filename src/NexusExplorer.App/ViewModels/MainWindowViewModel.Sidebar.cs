using System.Collections.ObjectModel;
using System.Runtime.Versioning;
using NexusExplorer.App.Collections;
using NexusExplorer.App.Resources;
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
    private async void LoadSidebarAsync()
    {
        try
        {
            // Load pinned favorites from persisted state (keep unavailable paths so disconnected drives aren't wiped)
            var savedState = await _statePersistence.LoadAsync();
            if (savedState?.Preferences.PinnedFavorites is { Count: > 0 } pinned)
            {
                foreach (var path in pinned)
                {
                    if (!_pinnedFavorites.Contains(path, StringComparer.OrdinalIgnoreCase))
                        _pinnedFavorites.Add(path);
                }
            }

            var persistedGroups = savedState?.SidebarGroups ?? [];

            // FAVORITES group
            var favorites = CreateSystemGroup(SidebarGroupIds.Favorites, Strings.SidebarFavorites, persistedGroups);
            favorites.Items.Add(new NavigationItem
            {
                Name = Strings.LocHome,
                Path = VirtualPaths.Home,
                IconKey = "home",
                Kind = NavigationItemKind.SpecialLocation,
                Section = NavigationSection.Favorites
            });
            var quickAccess = _platformService.GetQuickAccessFolders();
            foreach (var item in quickAccess)
                favorites.Items.Add(LocalizeQuickAccessItem(item));

            // Add user-pinned favorites
            foreach (var path in _pinnedFavorites)
            {
                favorites.Items.Add(new NavigationItem
                {
                    Name = Path.GetFileName(path) is { Length: > 0 } name ? name : path,
                    Path = path,
                    Kind = NavigationItemKind.Favorite,
                    Section = NavigationSection.Favorites,
                    IsAvailable = VirtualPaths.IsVirtual(path) || Directory.Exists(path) || File.Exists(path)
                });
            }

        // LOCATIONS group
        var locations = CreateSystemGroup(SidebarGroupIds.Locations, Strings.SidebarLocations, persistedGroups);
        locations.Items.Add(new NavigationItem
        {
            Name = Strings.LocThisPC,
            Path = VirtualPaths.ThisPC,
            IconKey = "this_pc",
            Kind = NavigationItemKind.SpecialLocation,
            Section = NavigationSection.Locations
        });
        locations.Items.Add(new NavigationItem
        {
            Name = Strings.LocRecycleBin,
            Path = VirtualPaths.RecycleBin,
            IconKey = "recycle_bin",
            Kind = NavigationItemKind.SpecialLocation,
            Section = NavigationSection.Locations
        });

        var drives = await _fileSystemService.GetDrivesAsync();
        foreach (var drive in drives)
        {
            if (drive.Kind != NavigationItemKind.Network)
                locations.Items.Add(drive);
        }

        // NETWORK group
        var network = CreateSystemGroup(SidebarGroupIds.Network, Strings.SidebarNetwork, persistedGroups);
        network.Items.Add(new NavigationItem
        {
            Name = Strings.LocNetwork,
            Path = VirtualPaths.Network,
            IconKey = "network",
            Kind = NavigationItemKind.SpecialLocation,
            Section = NavigationSection.Network
        });

            // Add network drives to network section
            foreach (var drive in drives)
            {
                if (drive.Kind == NavigationItemKind.Network)
                    network.Items.Add(drive);
            }

            // COLORS group: one entry per color currently in use. Clicking navigates to a virtual
        // view that lists every folder with that color.
        var colorsGroup = CreateSystemGroup(SidebarGroupIds.Colors, Strings.SidebarColors, persistedGroups);
        RefreshColorGroups(colorsGroup);

        // Custom (user-created) groups, restored from persistence
        foreach (var groupState in persistedGroups.Where(g => !g.IsSystem))
        {
            var group = new SidebarGroup
            {
                Id = groupState.Id,
                Name = groupState.Name,
                IsSystem = false,
                IsExpanded = groupState.IsExpanded
            };

            foreach (var itemState in groupState.Items)
            {
                if (string.IsNullOrWhiteSpace(itemState.Path)) continue;
                group.Items.Add(CreateCustomNavigationItem(itemState.Path, itemState.DisplayName));
            }

            SidebarGroups.Add(group);
        }
            UpdateActiveSidebarItem(CurrentPath);
            if (IsHomeView)
                _ = Home.RefreshAsync();
            _ = RefreshSidebarDriveSpaceAsync();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to load sidebar.");
        }
    }

    /// <summary>
    /// Rebuilds the COLORS sidebar group: one clickable entry per distinct color currently
    /// assigned to at least one folder. Each entry navigates to the color's virtual view.
    /// </summary>
    private void RefreshColorGroups(SidebarGroup? colorsGroup = null)
    {
        var group = colorsGroup ?? FindGroup(SidebarGroupIds.Colors);
        if (group is null || _folderColorService is null) return;

        var presets = _folderColorService.GetPresetColors();
        var allColors = _folderColorService.GetAllColors();
        if (presets is null || allColors is null) return;

        group.Items.Clear();

        var presetsByHex = presets
            .GroupBy(p => p.ColorHex, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First().Name, StringComparer.OrdinalIgnoreCase);

        // Distinct colors in use, ordered by name/hex for a stable list.
        var usedColors = allColors.Values
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(hex => presetsByHex.TryGetValue(hex, out var n) ? n : hex, StringComparer.OrdinalIgnoreCase);

        foreach (var hex in usedColors)
        {
            var name = presetsByHex.TryGetValue(hex, out var presetName) ? presetName : hex;
            group.Items.Add(new NavigationItem
            {
                Name = name,
                Path = VirtualPaths.ColorGroup(hex),
                Kind = NavigationItemKind.SpecialLocation,
                Section = NavigationSection.Locations,
                ColorHex = hex
            });
        }
    }

    private static NavigationItem LocalizeQuickAccessItem(NavigationItem item)
    {
        var localizedName = item.IconKey?.ToLowerInvariant() switch
        {
            "home" => Path.GetFileName(item.Path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)) is { Length: > 0 } userFolderName
                ? userFolderName
                : Environment.UserName,
            "desktop" => Strings.LocDesktop,
            "documents" => Strings.LocDocuments,
            "downloads" => Strings.LocDownloads,
            "pictures" => Strings.LocPictures,
            "videos" => Strings.LocVideos,
            "music" => Strings.LocMusic,
            _ => item.Name
        };

        if (string.Equals(localizedName, item.Name, StringComparison.Ordinal))
            return item;

        return new NavigationItem
        {
            Name = localizedName,
            Path = item.Path,
            Icon = item.Icon,
            IconKey = item.IconKey,
            Kind = item.Kind,
            Section = item.Section,
            IsSectionHeader = item.IsSectionHeader,
            IsAvailable = item.IsAvailable,
            ColorHex = item.ColorHex
        };
    }

    /// <summary>
    /// Rebuilds the drive entries in LOCATIONS and NETWORK when a volume is connected or removed,
    /// then refreshes their free/total space in the background.
    /// </summary>
    public async Task RefreshSidebarDrivesAsync()
    {
        try
        {
            var drives = await _fileSystemService.GetDrivesAsync();
            var locations = FindGroup(SidebarGroupIds.Locations);
            var network = FindGroup(SidebarGroupIds.Network);

            if (locations is not null)
            {
                for (int i = locations.Items.Count - 1; i >= 0; i--)
                {
                    if (locations.Items[i].Kind == NavigationItemKind.Drive)
                        locations.Items.RemoveAt(i);
                }

                foreach (var drive in drives.Where(d => d.Kind != NavigationItemKind.Network))
                    locations.Items.Add(drive);
            }

            if (network is not null)
            {
                for (int i = network.Items.Count - 1; i >= 0; i--)
                {
                    if (network.Items[i].Kind == NavigationItemKind.Drive || network.Items[i].Kind == NavigationItemKind.Network)
                        network.Items.RemoveAt(i);
                }

                foreach (var drive in drives.Where(d => d.Kind == NavigationItemKind.Network))
                    network.Items.Add(drive);
            }

            // The drive entries are new objects: point the highlight at the current one.
            UpdateActiveSidebarItem(CurrentPath);
            await RefreshSidebarDriveSpaceAsync();
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Failed to refresh sidebar drives.");
        }
    }

    /// <summary>
    /// Reads free/total space for sidebar drives off the UI thread with a per-drive timeout
    /// so disconnected network drives never stall the UI.
    /// </summary>
    public async Task RefreshSidebarDriveSpaceAsync()
    {
        var driveItems = SidebarGroups
            .SelectMany(g => g.Items)
            .Where(i => i.Kind is NavigationItemKind.Drive or NavigationItemKind.Network
                        && !string.IsNullOrWhiteSpace(i.Path)
                        && !VirtualPaths.IsVirtual(i.Path))
            .ToList();

        if (driveItems.Count == 0)
            return;

        var tasks = driveItems.Select(async item =>
        {
            var space = await ReadDriveSpaceWithTimeoutAsync(item.Path, TimeSpan.FromMilliseconds(800));
            if (space is { } s)
            {
                item.TotalSpaceBytes = s.Total;
                item.FreeSpaceBytes = s.Free;
                item.DriveSpaceTooltip = Resources.Strings.Format(
                    nameof(Resources.Strings.DriveSpaceAvailableFormat),
                    FileSizeConverter.Format(s.Free),
                    FileSizeConverter.Format(s.Total));
            }
            else
            {
                item.TotalSpaceBytes = null;
                item.FreeSpaceBytes = null;
                item.DriveSpaceTooltip = null;
            }
        });

        await Task.WhenAll(tasks);
    }

    private static async Task<(long Free, long Total)?> ReadDriveSpaceWithTimeoutAsync(string path, TimeSpan timeout)
    {
        var readTask = Task.Run<(long Free, long Total)?>(() =>
        {
            try
            {
                var info = new DriveInfo(path);
                if (!info.IsReady)
                    return null;

                return (info.AvailableFreeSpace, info.TotalSize);
            }
            catch
            {
                return null;
            }
        });

        var completed = await Task.WhenAny(readTask, Task.Delay(timeout));
        return completed == readTask ? await readTask : null;
    }

    private SidebarGroup CreateSystemGroup(string id, string name, List<SidebarGroupState> persistedGroups)
    {
        var persisted = persistedGroups.FirstOrDefault(g => g.Id == id);
        var group = new SidebarGroup
        {
            Id = id,
            Name = name,
            IsSystem = true,
            IsExpanded = persisted?.IsExpanded ?? !string.Equals(id, SidebarGroupIds.Colors, StringComparison.OrdinalIgnoreCase)
        };
        SidebarGroups.Add(group);
        return group;
    }

    private static NavigationItem CreateCustomNavigationItem(string path, string displayName)
    {
        return new NavigationItem
        {
            Name = string.IsNullOrWhiteSpace(displayName)
                ? (Path.GetFileName(path) ?? path)
                : displayName,
            Path = path,
            Kind = NavigationItemKind.Custom,
            Section = NavigationSection.Favorites,
            IsAvailable = VirtualPaths.IsVirtual(path) || Directory.Exists(path) || File.Exists(path)
        };
    }

    private SidebarGroup? FindGroup(string id) =>
        SidebarGroups.FirstOrDefault(g => string.Equals(g.Id, id, StringComparison.OrdinalIgnoreCase));

    // --- Sidebar group commands ---

    [RelayCommand]
    private void ToggleGroup(SidebarGroup? group)
    {
        if (group is not null)
            group.IsExpanded = !group.IsExpanded;
    }

    [RelayCommand]
    private void NewGroup()
    {
        BeginGroupDialog(null);
    }

    [RelayCommand]
    private void RenameGroup(SidebarGroup? group)
    {
        if (group is null || group.IsSystem) return;
        BeginGroupDialog(group);
    }

    [RelayCommand]
    private void DeleteGroup(SidebarGroup? group)
    {
        if (group is null || group.IsSystem) return;
        SidebarGroups.Remove(group);
        StatusText = Resources.Strings.Format(nameof(Resources.Strings.DeletedGroupFormat), group.Name);
        ScheduleSessionSave();
    }

    private void BeginGroupDialog(SidebarGroup? group)
    {
        _groupDialogTarget = group;
        GroupDialogTitle = group is null ? "New Group" : "Rename Group";
        GroupDialogName = group?.Name ?? string.Empty;
        GroupDialogConfirmText = group is null ? "Create" : "Save";
        GroupDialogError = string.Empty;
        IsGroupDialogVisible = true;
    }

    [RelayCommand]
    private void ConfirmGroupDialog()
    {
        var name = GroupDialogName?.Trim() ?? string.Empty;

        if (name.Length == 0)
        {
            GroupDialogError = Resources.Strings.GroupNameEmptyError;
            return;
        }

        // Avoid duplicate custom group names (system groups are case-insensitive excluded).
        if (SidebarGroups.Any(g => !g.IsSystem && !ReferenceEquals(g, _groupDialogTarget)
                                   && string.Equals(g.Name, name, StringComparison.OrdinalIgnoreCase)))
        {
            GroupDialogError = Resources.Strings.GroupNameDuplicateError;
            return;
        }

        if (_groupDialogTarget is not null)
        {
            _groupDialogTarget.Name = name;
            StatusText = Resources.Strings.Format(nameof(Resources.Strings.RenamedGroupFormat), name);
        }
        else
        {
            var group = new SidebarGroup
            {
                Id = Guid.NewGuid().ToString("N"),
                Name = name,
                IsSystem = false,
                IsExpanded = true
            };
            SidebarGroups.Add(group);
            StatusText = Resources.Strings.Format(nameof(Resources.Strings.CreatedGroupFormat), name);
        }

        IsGroupDialogVisible = false;
        GroupDialogError = string.Empty;
        ScheduleSessionSave();
    }

    [RelayCommand]
    private void CancelGroupDialog()
    {
        IsGroupDialogVisible = false;
        GroupDialogError = string.Empty;
        _groupDialogTarget = null;
    }

    [RelayCommand]
    private void RemoveFromGroup(NavigationItem? item)
    {
        if (item is null) return;

        var group = SidebarGroups.FirstOrDefault(g => g.Items.Contains(item));
        if (group is null) return;

        group.Items.Remove(item);
        StatusText = Resources.Strings.Format(nameof(Resources.Strings.RemovedFromGroupFormat), item.Name, group.Name); ScheduleSessionSave();
    }

    [RelayCommand]
    private void MoveGroupUp(SidebarGroup? group)
    {
        MoveGroup(group, -1);
    }

    [RelayCommand]
    private void MoveGroupDown(SidebarGroup? group)
    {
        MoveGroup(group, +1);
    }

    private void MoveGroup(SidebarGroup? group, int direction)
    {
        if (group is null || group.IsSystem) return;

        var index = SidebarGroups.IndexOf(group);
        if (index < 0) return;

        var newIndex = index + direction;
        if (newIndex < 0 || newIndex >= SidebarGroups.Count) return;

        // Keep system groups pinned to the top: custom groups cannot move above them.
        if (SidebarGroups[newIndex].IsSystem) return;

        SidebarGroups.Move(index, newIndex); ScheduleSessionSave();
    }

    /// <summary>Adds a filesystem path to a custom group (used by the "Add to Sidebar Group" menu).</summary>
    public void AddPathToGroup(string? path, SidebarGroup group)
    {
        if (string.IsNullOrWhiteSpace(path) || group.IsSystem) return;
        if (group.Items.Any(i => string.Equals(i.Path, path, StringComparison.OrdinalIgnoreCase))) return;

        group.Items.Add(CreateCustomNavigationItem(path, Path.GetFileName(path) ?? path));
        StatusText = Resources.Strings.Format(nameof(Resources.Strings.AddedToGroupFormat), Path.GetFileName(path), group.Name); ScheduleSessionSave();
    }

    /// <summary>Adds the currently selected folder to the given custom group.</summary>
    [RelayCommand]
    private void AddToGroup(SidebarGroup? group)
    {
        if (group is null) return;
        AddPathToGroup(SelectedItem?.Path, group);
    }

}
