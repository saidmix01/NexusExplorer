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
    // --- Session persistence ---

    private async Task RestoreSessionAsync()
    {
        var launchPath = App.InitialLaunchPath;
        var hasLaunchPath = !string.IsNullOrWhiteSpace(launchPath) && Directory.Exists(launchPath);
        var restoredTabs = false;
        try
        {
            var state = await _statePersistence.LoadAsync();
            if (state is not null && state.Tabs.Count > 0)
            {
                restoredTabs = true;
                // Restore preferences
                IsPreviewVisible = state.Preferences.ShowPreviewPanel;
                ShowColorColumn = state.Preferences.ShowColorColumn;
                TrackRecentFolders = state.Preferences.TrackRecentFolders;
                NewTabTarget = state.Preferences.NewTabTarget;
                RowDensity = state.Preferences.RowDensity;
                if (_recentFoldersService is not null)
                    _recentFoldersService.IsEnabled = TrackRecentFolders;
                IconZoomLevel = state.Preferences.IconZoomLevel;
                // Normalize legacy persisted theme values (Light/Dark/System) onto the
                // current four-theme set so the Settings selection reflects reality.
                var (migratedTheme, migratedAccent) = UserPreferences.NormalizeThemeAndAccent(
                    state.Preferences.Theme, state.Preferences.Accent);
                _startupLanguage = state.Preferences.Language;
                CurrentLanguage = state.Preferences.Language;
                IsLanguageRestartHintVisible = false;
                CurrentAccent = migratedAccent;
                CurrentTheme = migratedTheme;

                if (!string.IsNullOrWhiteSpace(state.Preferences.GlobalHotkeyShortcut)) GlobalHotkeyShortcut = string.Equals(state.Preferences.GlobalHotkeyShortcut, "Ctrl+Alt+E", StringComparison.OrdinalIgnoreCase) ? DefaultGlobalHotkey : state.Preferences.GlobalHotkeyShortcut;
                GlobalHotkeyEnabled = state.Preferences.GlobalHotkeyEnabled;

                // Reflect the real OS startup state (registry is the source of truth).
                StartWithWindows = OperatingSystem.IsWindows()
                    && NexusExplorer.Platform.Windows.StartupService.IsEnabled();

                // Restore tabs
                for (int i = 0; i < state.Tabs.Count; i++)
                {
                    var ts = state.Tabs[i];
                    var path = VirtualPaths.IsVirtual(ts.CurrentPath) || Path.IsPathRooted(ts.CurrentPath)
                        ? ts.CurrentPath
                        : _platformService.HomePath;
                    // Keep the saved title only if the tab reopens at the same location; otherwise
                    // (virtual paths such as color groups, or a deleted folder) let the tab derive
                    // its title from the path it actually opens.
                    var title = string.Equals(path, ts.CurrentPath, StringComparison.OrdinalIgnoreCase) ? ts.Title : null;
                    var tab = new TabItem(path, title, ts.BackStack, ts.ForwardStack)
                    {
                        // List mode was removed from the UI; coerce legacy saves to Details.
                        ViewMode = ts.ViewMode == ExplorerViewMode.List ? ExplorerViewMode.Details : ts.ViewMode,
                        LayoutMode = ts.LayoutMode,
                        SplitOrientation = ts.SplitOrientation,
                        SplitRatio = ts.SplitRatio,
                        SortMode = ts.SortMode,
                        SortDirection = ts.SortDirection,
                        GroupMode = ts.GroupMode,
                        ShowHiddenFiles = ts.ShowHiddenFiles,
                        IsTerminalOpen = ts.IsTerminalOpen
                    };
                    _tabService.AddTab(tab, activate: i == state.ActiveTabIndex);
                }
            }
            else if (!hasLaunchPath)
            {
                // No saved state and no launch path: create default Home tab.
                _tabService.CreateTab(GetDefaultTabPath());
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to restore session; falling back to default tab");
            // Fallback to default if restore fails (unless we have a launch path to open).
            if (_tabService.Tabs.Count == 0 && !hasLaunchPath)
                _tabService.CreateTab(GetDefaultTabPath());
        }

        // If launched with a folder (e.g. "Reveal in Explorer" or a folder double-click):
        //  - if we restored/have existing tabs, open it in a NEW tab (keep the user's tabs);
        //  - if this is a fresh launch with no tabs yet, open it as the single tab (no extra Home).
        if (hasLaunchPath)
        {
            App.InitialLaunchPath = null;
            if (restoredTabs || _tabService.Tabs.Count > 0)
                OpenFolder(launchPath);
            else
            {
                _tabService.CreateTab(launchPath!);
                LoadDirectory(launchPath!);
            }
        }

        RegisterGlobalHotkeyOnStartup();

        // Restore is complete: from now on, persist tab changes as they happen so a PC shutdown
        // (which kills the process without a window-close) never resurrects stale tabs.
        _sessionRestored = true;
    }

    private bool _sessionRestored;

    /// <summary>
    /// Opens the given folder in a NEW tab (used for external launches: shell "open"/"reveal",
    /// folder double-click, and single-instance activation). Creating a new tab preserves
    /// whatever the user was already looking at.
    /// </summary>
    [RelayCommand]
    private void OpenFolder(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return;
        if (!Directory.Exists(path) && !VirtualPaths.IsVirtual(path)) return;

        // If this folder is already open in a tab, activate that tab instead of duplicating it.
        var existing = _tabService.Tabs.FirstOrDefault(t =>
            string.Equals(t.CurrentPath, path, StringComparison.OrdinalIgnoreCase));
        if (existing is not null)
        {
            _tabService.ActivateTab(existing.Id);
            return;
        }

        _tabService.CreateTab(path);
        LoadDirectory(path);
    }

    /// <summary>
    /// Saves the current session state. Called from the View on window closing.
    /// </summary>
    public async Task SaveSessionAsync(double windowWidth, double windowHeight, double windowX, double windowY, bool isMaximized)
    {
        var window = new WindowBoundsState
        {
            Width = windowWidth,
            Height = windowHeight,
            X = windowX,
            Y = windowY,
            IsMaximized = isMaximized
        };
        _lastWindowBounds = window;
        await _statePersistence.SaveAsync(BuildAppState(window));
    }

    /// <summary>
    /// Builds the full <see cref="AppState"/> snapshot (tabs, preferences, sidebar) for the
    /// given window bounds.
    /// </summary>
    private AppState BuildAppState(WindowBoundsState window)
    {
        var state = new AppState
        {
            Window = window,
            ActiveTabIndex = Math.Max(0, _tabService.Tabs.ToList().FindIndex(t => t.IsActive)),
            Preferences = new UserPreferences
            {
                ShowPreviewPanel = IsPreviewVisible,
                ShowColorColumn = ShowColorColumn,
                IconZoomLevel = IconZoomLevel,
                PinnedFavorites = _pinnedFavorites.ToList(),
                Theme = CurrentTheme,
                Accent = CurrentAccent,
                Language = CurrentLanguage,
                GlobalHotkeyEnabled = GlobalHotkeyEnabled,
                GlobalHotkeyShortcut = GlobalHotkeyShortcut,
                StartWithWindows = StartWithWindows,
                TrackRecentFolders = TrackRecentFolders,
                NewTabTarget = NewTabTarget,
                RowDensity = RowDensity
            },
            SidebarGroups = SidebarGroups.Select(g => new SidebarGroupState
            {
                Id = g.Id,
                Name = g.Name,
                IsSystem = g.IsSystem,
                IsExpanded = g.IsExpanded,
                Items = g.IsSystem
                    ? []
                    : g.Items.Select(i => new SidebarItemState
                    {
                        Path = i.Path,
                        DisplayName = i.Name
                    }).ToList()
            }).ToList()
        };

        foreach (var tab in _tabService.Tabs)
        {
            state.Tabs.Add(new TabState
            {
                CurrentPath = tab.CurrentPath,
                Title = tab.Title,
                ViewMode = tab.ViewMode,
                LayoutMode = tab.LayoutMode,
                SplitOrientation = tab.SplitOrientation,
                SplitRatio = tab.SplitRatio,
                SortMode = tab.SortMode,
                SortDirection = tab.SortDirection,
                GroupMode = tab.GroupMode,
                ShowHiddenFiles = tab.ShowHiddenFiles,
                IsTerminalOpen = tab.IsTerminalOpen,
                BackStack = tab.BackStackSnapshot.ToList(),
                ForwardStack = tab.ForwardStackSnapshot.ToList()
            });
        }

        return state;
    }

    // Last window bounds captured on a window-close save; reused when persisting mid-session
    // (tab open/close/navigation) so the saved state always reflects the current tabs even if
    // the process is later killed by a PC shutdown while sitting in the tray.
    private WindowBoundsState? _lastWindowBounds;
    private CancellationTokenSource? _sessionSaveCts;

    /// <summary>
    /// Debounced "save the session now" used whenever tabs change or we navigate, so the
    /// persisted tab set stays current without waiting for the window to close.
    /// </summary>
    private async void ScheduleSessionSave()
    {
        // Don't start persisting until the initial session restore has populated the tabs,
        // otherwise an early (empty) save could wipe the user's saved tabs.
        if (!_sessionRestored) return;

        _sessionSaveCts?.Cancel();
        _sessionSaveCts?.Dispose();
        _sessionSaveCts = new CancellationTokenSource();
        var ct = _sessionSaveCts.Token;

        try
        {
            await Task.Delay(600, ct);
            await SaveSessionStateOnlyAsync();
        }
        catch (OperationCanceledException) { /* superseded by a newer change */ }
        catch (Exception ex) { _logger.LogWarning(ex, "Debounced session save failed."); }
    }

    /// <summary>
    /// Persists tabs/preferences immediately, reusing the last known window bounds (or the
    /// persisted ones) so we never need the live window to save tab changes.
    /// </summary>
    public async Task SaveSessionStateOnlyAsync()
    {
        try
        {
            var window = _lastWindowBounds
                ?? (await _statePersistence.LoadAsync())?.Window
                ?? new WindowBoundsState { Width = 1100, Height = 720, X = double.NaN, Y = double.NaN };
            await _statePersistence.SaveAsync(BuildAppState(window));
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to persist session state.");
        }
    }

    /// <summary>
    /// Loads window bounds from persisted state. Called from the View on startup.
    /// </summary>
    public async Task<WindowBoundsState?> GetPersistedWindowStateAsync()
    {
        var state = await _statePersistence.LoadAsync();
        return state?.Window;
    }

}
