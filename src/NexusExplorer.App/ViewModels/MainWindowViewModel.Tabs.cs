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
    // --- Tab commands ---

    [RelayCommand]
    private void NewTab()
    {
        var path = _platformService.HomePath;
        _tabService.CreateTab(path);
    }

    [RelayCommand]
    private void NewTabAtPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return;
        _tabService.CreateTab(path);
    }

    [RelayCommand]
    private void CloseTab(string? tabId)
    {
        if (string.IsNullOrEmpty(tabId) || _tabService.Tabs.Count <= 1) return;

        var tab = _tabService.Tabs.FirstOrDefault(t => t.Id == tabId);
        if (tab is null) return;

        // If terminal is running, show confirmation
        // Use IsTerminalOpen + check IsSessionActive via Terminal ViewModel if it's the active tab
        // to avoid calling native IsRunning on the UI thread
        var isTerminalBusy = tab.IsTerminalOpen && (
            _tabService.ActiveTab.Id == tabId
                ? Terminal.IsSessionActive
                : tab.TerminalSession is not null);

        if (isTerminalBusy)
        {
            _pendingCloseTabIds.Clear();
            _pendingCloseTabIds.Add(tabId);
            _pendingCloseAllResetHome = false;
            IsTerminalCloseConfirmVisible = true;
            return;
        }

        Terminal.DisposeTabTerminal(tab);
        _tabService.CloseTab(tabId);
    }

    // --- Terminal close confirmation ---

    [ObservableProperty]
    private bool _isTerminalCloseConfirmVisible;

    [RelayCommand]
    private void ConfirmTerminalClose()
    {
        IsTerminalCloseConfirmVisible = false;
        if (_pendingCloseTabIds.Count == 0) return;

        foreach (var id in _pendingCloseTabIds)
        {
            var tab = _tabService.Tabs.FirstOrDefault(t => t.Id == id);
            if (tab is not null)
                Terminal.DisposeTabTerminal(tab);
            _tabService.CloseTab(id);
        }
        _pendingCloseTabIds.Clear();

        if (_pendingCloseAllResetHome)
        {
            _pendingCloseAllResetHome = false;
            var remaining = _tabService.ActiveTab;
            remaining.NavigateTo(_platformService.HomePath);
            LoadDirectory(_platformService.HomePath);
        }
    }

    [RelayCommand]
    private void CancelTerminalClose()
    {
        IsTerminalCloseConfirmVisible = false;
        _pendingCloseTabIds.Clear();
        _pendingCloseAllResetHome = false;
    }

    private readonly List<string> _pendingCloseTabIds = [];
    private bool _pendingCloseAllResetHome;

    [RelayCommand]
    private void CloseActiveTab()
    {
        if (_tabService.Tabs.Count <= 1) return;

        var tab = _tabService.ActiveTab;
        if (tab.IsTerminalOpen && Terminal.IsSessionActive)
        {
            _pendingCloseTabIds.Clear();
            _pendingCloseTabIds.Add(tab.Id);
            IsTerminalCloseConfirmVisible = true;
            return;
        }
        Terminal.DisposeTabTerminal(tab);
        _tabService.CloseTab(tab.Id);
    }

    [RelayCommand]
    private void DuplicateTab(string? tabId)
    {
        if (string.IsNullOrEmpty(tabId) || _tabService.Tabs.Count <= 1) return;
        var source = _tabService.Tabs.FirstOrDefault(t => t.Id == tabId);
        if (source is null) return;
        _tabService.CreateTab(source.CurrentPath, source.Title);
    }

    [RelayCommand]
    private void CloseOtherTabs(string? tabId)
    {
        if (string.IsNullOrEmpty(tabId) || _tabService.Tabs.Count <= 1) return;
        var idsToClose = _tabService.Tabs
            .Where(t => t.Id != tabId)
            .Select(t => t.Id)
            .ToList();
        if (idsToClose.Count == 0) return;

        var hasBusyTerminal = idsToClose.Any(id =>
        {
            var t = _tabService.Tabs.FirstOrDefault(x => x.Id == id);
            return t is not null && t.IsTerminalOpen && (t == _tabService.ActiveTab ? Terminal.IsSessionActive : t.TerminalSession is not null);
        });

        if (hasBusyTerminal)
        {
            _pendingCloseTabIds.Clear();
            _pendingCloseTabIds.AddRange(idsToClose);
            _pendingCloseAllResetHome = false;
            IsTerminalCloseConfirmVisible = true;
            return;
        }

        foreach (var id in idsToClose)
        {
            var tab = _tabService.Tabs.FirstOrDefault(t => t.Id == id);
            if (tab is not null) Terminal.DisposeTabTerminal(tab);
            _tabService.CloseTab(id);
        }
    }

    [RelayCommand]
    private void CloseAllTabs()
    {
        var ids = _tabService.Tabs.Select(t => t.Id).ToList();
        var idsToClose = ids.Skip(1).ToList();
        var hasBusyTerminal = idsToClose.Any(id =>
        {
            var t = _tabService.Tabs.FirstOrDefault(x => x.Id == id);
            return t is not null && t.IsTerminalOpen && (t == _tabService.ActiveTab ? Terminal.IsSessionActive : t.TerminalSession is not null);
        });

        if (hasBusyTerminal)
        {
            _pendingCloseTabIds.Clear();
            _pendingCloseTabIds.AddRange(idsToClose);
            _pendingCloseAllResetHome = true;
            IsTerminalCloseConfirmVisible = true;
            return;
        }

        foreach (var id in idsToClose)
        {
            var tab = _tabService.Tabs.FirstOrDefault(t => t.Id == id);
            if (tab is not null) Terminal.DisposeTabTerminal(tab);
            _tabService.CloseTab(id);
        }
        // Navigate the remaining tab to home
        var remaining = _tabService.ActiveTab;
        remaining.NavigateTo(_platformService.HomePath);
        LoadDirectory(_platformService.HomePath);
    }

    [RelayCommand]
    private void ActivateTab(string? tabId)
    {
        if (string.IsNullOrEmpty(tabId) || _tabService.Tabs.Count <= 1) return;
        _tabService.ActivateTab(tabId);
    }

    [RelayCommand]
    private void NextTab()
    {
        _tabService.ActivateNextTab();
    }

    [RelayCommand]
    private void PreviousTab()
    {
        _tabService.ActivatePreviousTab();
    }

    [RelayCommand]
    private void MoveTab(int[]? indices)
    {
        if (indices is not { Length: 2 }) return;
        _tabService.MoveTab(indices[0], indices[1]);
    }

}
