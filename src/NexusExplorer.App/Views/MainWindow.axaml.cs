#pragma warning disable CS0618 // Suppress obsolete warnings for Avalonia DnD API transition

using System.IO;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.VisualTree;
using NexusExplorer.App.Behaviors;
using NexusExplorer.App.Controls;
using NexusExplorer.App.ViewModels;
using NexusExplorer.Core.Models;

namespace NexusExplorer.App.Views;

public partial class MainWindow : Window
{
    private DragPreviewControl? _dragPreview;
    private ScrollViewer? _breadcrumbScroll;

    // Last known "restored" (non-minimized, non-maximized) size/position. We persist THIS rather
    // than the live Bounds so that saving while minimized or hidden in the tray doesn't record a
    // bogus/minimized state — that was why the window kept reopening minimized.
    private double _lastNormalWidth = 1100;
    private double _lastNormalHeight = 720;
    private PixelPoint _lastNormalPosition = new(int.MinValue, int.MinValue);
    private bool _lastWasMaximized;

    public MainWindow()
    {
        InitializeComponent();
        NexusExplorer.App.Helpers.NativeWindowAnimations.Enable(this);
        KeyDown += OnWindowKeyDown;
        AddHandler(KeyDownEvent, OnWindowPreviewKeyDown, RoutingStrategies.Tunnel);
        Loaded += OnWindowLoaded;
        PropertyChanged += OnWindowPropertyChanged;

        if (OperatingSystem.IsWindows())
        {
            Win32Properties.AddWndProcHookCallback(this, WndProcHook);
        }

        // Register window-level drag events for the drag preview overlay
        // Use Bubble strategy with handledEventsToo so we see events after child handlers process them
        AddHandler(DragDrop.DragOverEvent, OnWindowDragOver, RoutingStrategies.Bubble, handledEventsToo: true);
        AddHandler(DragDrop.DragLeaveEvent, OnWindowDragLeave, RoutingStrategies.Bubble, handledEventsToo: true);
        AddHandler(DragDrop.DropEvent, OnWindowDrop, RoutingStrategies.Bubble, handledEventsToo: true);

        // Hide preview when drag operation ends (Escape, drop outside, etc.)
        DragDropBehavior.DragEnded += () =>
        {
            if (_dragPreview is not null)
            {
                _dragPreview.Hide();
                _dragPreviewShown = false;
            }
        };
    }

    // ================================================================
    // Window loaded — wire up layout, clipboard, and title bar drag
    // ================================================================

    private void OnWindowLoaded(object? sender, RoutedEventArgs e)
    {
        StartupTiming.MarkReady("UI ready");

        // Apply the correct rounded/flat chrome for the current window state.
        UpdateChromeForWindowState();

        // Make the custom title bar draggable
        var titleBar = this.FindControl<Border>("TitleBarArea");
        if (titleBar is not null)
        {
            titleBar.PointerPressed += (s, args) =>
            {
                if (args.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
                    BeginMoveDrag(args);
            };
        }

        // Tab drag-and-drop handlers are attached per-tab in XAML (DragDrop.DragOver / .Drop on
        // each tab Border) so the drop target resolves to the correct tab.

        // Restore window bounds and wire up ViewModel events
        if (DataContext is MainWindowViewModel vm)
        {
            Activated += (_, _) => vm.RefreshClipboardState();
            _ = RestoreWindowBoundsAsync(vm);

            vm.CopyTextToClipboardRequested += async text =>
            {
                var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
                if (clipboard is not null)
                    await clipboard.SetTextAsync(text);
            };

            vm.CommandPalette.PropertyChanged += (_, args) =>
            {
                if (args.PropertyName == nameof(CommandPaletteViewModel.IsOpen) && !vm.CommandPalette.IsOpen)
                {
                    var prev = _palettePreviousFocus as Control;
                    _palettePreviousFocus = null;
                    if (prev is not null)
                        Avalonia.Threading.Dispatcher.UIThread.Post(() => prev.Focus());
                }
            };
            vm.PropertyChanged += (_, args) =>
            {
                if (args.PropertyName is nameof(MainWindowViewModel.LayoutMode)
                    or nameof(MainWindowViewModel.SplitOrientation))
                    UpdateContentLayout(vm);
                if (args.PropertyName == nameof(MainWindowViewModel.IsPreviewVisible))
                    UpdatePreviewLayout(vm.IsPreviewVisible);
                if (args.PropertyName == nameof(MainWindowViewModel.IsDualPane))
                    UpdateDualPaneLayout(vm.IsDualPane);
                if (args.PropertyName == nameof(MainWindowViewModel.IsCreateDialogVisible) && vm.IsCreateDialogVisible)
                    FocusCreateDialogTextBox();
                if (args.PropertyName == nameof(MainWindowViewModel.IsGroupDialogVisible) && vm.IsGroupDialogVisible)
                    FocusGroupDialogTextBox();
            };
            UpdateContentLayout(vm);
            UpdatePreviewLayout(vm.IsPreviewVisible);
            UpdateDualPaneLayout(vm.IsDualPane);

            if (this.FindControl<Border>("PrimaryPaneBorder") is { } primaryBorder)
                primaryBorder.AddHandler(PointerPressedEvent, PrimaryPane_PointerPressed, RoutingStrategies.Tunnel | RoutingStrategies.Bubble, handledEventsToo: true);
            if (this.FindControl<Border>("SecondaryPaneBorder") is { } secondaryBorder)
                secondaryBorder.AddHandler(PointerPressedEvent, SecondaryPane_PointerPressed, RoutingStrategies.Tunnel | RoutingStrategies.Bubble, handledEventsToo: true);

            // Auto-scroll the breadcrumb to the right end so the current folder
            // (last segment) stays visible when the path grows.
            _breadcrumbScroll = this.FindControl<ScrollViewer>("BreadcrumbScrollViewer");
            if (_breadcrumbScroll is not null)
            {
                // Defer the scroll until after the layout pass completes. Scrolling
                // synchronously (or on the first LayoutUpdated) reads a stale
                // ScrollBarMaximum because the new segments aren't measured yet,
                // which leaves the current folder hidden off-screen.
                vm.Breadcrumbs.CollectionChanged += (_, _) =>
                    Avalonia.Threading.Dispatcher.UIThread.Post(
                        ScrollBreadcrumbToEnd,
                        Avalonia.Threading.DispatcherPriority.Loaded);
            }
        }

        _dragPreview = this.FindControl<DragPreviewControl>("DragPreview");
    }

    private void ScrollBreadcrumbToEnd()
    {
        if (_breadcrumbScroll is not null)
            _breadcrumbScroll.Offset = _breadcrumbScroll.ScrollBarMaximum;
    }

    // ================================================================
    // Drag Preview — window-level handlers for visual feedback
    // ================================================================

    private bool _dragPreviewShown;

    private void OnWindowDragOver(object? sender, DragEventArgs e)
    {
        if (_dragPreview is null) return;

        var (paths, isInternal, sourceDir) = DragDropBehavior.ExtractDragData(e);
        if (paths.Count == 0) return;

        // Show drag preview on first DragOver
        if (!_dragPreviewShown)
        {
            _dragPreviewShown = true;
            var primaryItem = GetPrimaryDragItem(paths);
            _dragPreview.Show(paths, primaryItem);
        }

        // Update position to follow cursor
        var pos = e.GetPosition(this);
        _dragPreview.UpdatePosition(pos);

        // Update valid/invalid visual state
        var isValid = e.DragEffects != DragDropEffects.None;
        _dragPreview.SetValidTarget(isValid);
    }

    private void OnWindowDragLeave(object? sender, DragEventArgs e)
    {
        // DragLeave fires when moving between children within the window.
        // Only hide if the pointer actually left the window bounds.
        // We use a brief delay — if DragOver fires again quickly, we cancel the hide.
        if (_dragPreview is not null && _dragPreviewShown)
        {
            // Check if the pointer is still within the window bounds
            var pos = e.GetPosition(this);
            if (pos.X < 0 || pos.Y < 0 || pos.X > Bounds.Width || pos.Y > Bounds.Height)
            {
                _dragPreview.Hide();
                _dragPreviewShown = false;
            }
        }
    }

    private void OnWindowDrop(object? sender, DragEventArgs e)
    {
        if (_dragPreview is not null)
        {
            _dragPreview.Hide();
            _dragPreviewShown = false;
        }
    }

    /// <summary>
    /// Tries to find the FileSystemItem for the first dragged path from the current Items collection.
    /// Used to determine the icon/thumbnail for the drag preview.
    /// </summary>
    private FileSystemItem? GetPrimaryDragItem(IReadOnlyList<string> paths)
    {
        if (paths.Count == 0) return null;
        if (DataContext is not MainWindowViewModel vm) return null;

        var firstPath = paths[0];
        // Look in current items
        var item = vm.Items.FirstOrDefault(i => string.Equals(i.Path, firstPath, StringComparison.OrdinalIgnoreCase));
        if (item is not null) return item;

        // Create a minimal FileSystemItem from the path for icon resolution
        var name = System.IO.Path.GetFileName(firstPath);
        var ext = System.IO.Path.GetExtension(firstPath);
        var isDir = System.IO.Directory.Exists(firstPath);

        return new FileSystemItem
        {
            Name = name ?? firstPath,
            Path = firstPath,
            Type = isDir ? FileSystemItemType.Directory : FileSystemItemType.File,
            Extension = isDir ? null : ext
        };
    }

    // ================================================================
    // Traffic light buttons: Close / Minimize / Maximize
    // ================================================================

    private void CloseButton_Click(object? sender, RoutedEventArgs e)
    {
        Close();
    }

    private void MinimizeButton_Click(object? sender, RoutedEventArgs e)
    {
        WindowState = WindowState.Minimized;
    }

    private void MaximizeButton_Click(object? sender, RoutedEventArgs e)
    {
        WindowState = WindowState == WindowState.Maximized
            ? WindowState.Normal
            : WindowState.Maximized;
    }

    /// <summary>
    /// Starts an OS resize drag from one of the custom edge/corner grips. Needed because
    /// SystemDecorations="None" removes the native resize borders.
    /// </summary>
    private void ResizeGrip_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (WindowState == WindowState.Maximized) return;
        if (sender is not Border { Tag: string edgeName }) return;
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        if (System.Enum.TryParse<WindowEdge>(edgeName, out var edge))
        {
            BeginResizeDrag(edge, e);
            e.Handled = true;
        }
    }

    // ================================================================
    // Session persistence — save on close, restore on load
    // ================================================================

    private void OnWindowPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        // Track the maximized flag, and remember the size/position while the window is in its
        // normal (restored) state so we can persist meaningful bounds later.
        if (e.Property == WindowStateProperty)
        {
            if (WindowState == WindowState.Maximized)
                _lastWasMaximized = true;
            else if (WindowState == WindowState.Normal)
                _lastWasMaximized = false;
            UpdateChromeForWindowState();
            CaptureNormalBoundsIfApplicable();
        }
        else if (e.Property == ClientSizeProperty || e.Property == BoundsProperty)
        {
            CaptureNormalBoundsIfApplicable();
        }
    }

    private void CaptureNormalBoundsIfApplicable()
    {
        // Only capture when the window is actually shown in its normal state.
        if (WindowState != WindowState.Normal || !IsVisible) return;
        if (Bounds.Width <= 0 || Bounds.Height <= 0) return;

        _lastNormalWidth = Bounds.Width;
        _lastNormalHeight = Bounds.Height;
        _lastNormalPosition = Position;
    }

    /// <summary>
    /// When maximized, the floating rounded shell must become edge-to-edge: remove the
    /// outer margin, the rounded corners and the drop shadow. Restored state gets them back.
    /// </summary>
    private void UpdateChromeForWindowState()
    {
        var chrome = this.FindControl<Border>("ChromeBorder");
        if (chrome is null) return;

        if (WindowState == WindowState.Maximized)
        {
            chrome.Margin = new Thickness(0);
            chrome.CornerRadius = new CornerRadius(0);
            chrome.BorderThickness = new Thickness(0);
            chrome.BoxShadow = default;
        }
        else
        {
            // Rounded corners with a 1px gutter (just enough for the rounding to
            // not reveal the transparent desktop behind the corners).
            chrome.Margin = new Thickness(1);
            chrome.CornerRadius = new CornerRadius(12);
            chrome.BorderThickness = new Thickness(1);
            chrome.BoxShadow = default;
        }
    }

    /// <summary>
    /// Persists the session and window state. Safe to call while the window is minimized or
    /// hidden in the tray: it saves the last known normal bounds and the maximized flag, never
    /// a minimized state.
    /// </summary>
    public void SaveWindowStateSync()
    {
        if (DataContext is not MainWindowViewModel vm) return;
        CaptureNormalBoundsIfApplicable();
        var hasPos = _lastNormalPosition.X != int.MinValue && _lastNormalPosition.Y != int.MinValue;
        // Read UI state here: WindowState throws if accessed from the thread pool (R-04).
        var (width, height) = (_lastNormalWidth, _lastNormalHeight);
        double x = hasPos ? _lastNormalPosition.X : double.NaN;
        double y = hasPos ? _lastNormalPosition.Y : double.NaN;
        var isMaximized = WindowState == WindowState.Maximized;
        try
        {
            Task.Run(() => vm.SaveSessionAsync(width, height, x, y, isMaximized))
                .Wait(TimeSpan.FromSeconds(3));
        }
        catch (AggregateException)
        {
            // Never block or crash a Windows shutdown because of a failed save.
        }
    }

    public async Task SaveWindowStateAsync()
    {
        if (DataContext is not MainWindowViewModel vm) return;

        // If currently in a normal, visible state, refresh the captured bounds first.
        CaptureNormalBoundsIfApplicable();

        var hasPos = _lastNormalPosition.X != int.MinValue && _lastNormalPosition.Y != int.MinValue;
        await vm.SaveSessionAsync(
            _lastNormalWidth,
            _lastNormalHeight,
            hasPos ? _lastNormalPosition.X : double.NaN,
            hasPos ? _lastNormalPosition.Y : double.NaN,
            _lastWasMaximized);
    }

    private async Task RestoreWindowBoundsAsync(MainWindowViewModel vm)
    {
        try
        {
            var windowState = await vm.GetPersistedWindowStateAsync();
            if (windowState is null) return;

            if (windowState.IsMaximized)
            {
                WindowState = WindowState.Maximized;
            }
            else
            {
                Width = windowState.Width;
                Height = windowState.Height;

                if (!double.IsNaN(windowState.X) && !double.IsNaN(windowState.Y))
                {
                    var target = new PixelPoint((int)windowState.X, (int)windowState.Y);
                    var screens = Screens?.All;
                    // Only restore position if it intersects at least one active monitor (M-20).
                    if (screens is null || screens.Any(s => s.WorkingArea.Contains(target)))
                        Position = target;
                }
            }
        }
        catch
        {
            // Ignore restore failures — use defaults
        }
    }

    // ================================================================
    // Content layout management (Explorer / Terminal / Split)
    // ================================================================

    private void UpdateContentLayout(MainWindowViewModel vm)
    {
        var contentGrid = this.FindControl<Grid>("ContentGrid");
        if (contentGrid is null) return;
        if (contentGrid.ColumnDefinitions.Count < 3 || contentGrid.RowDefinitions.Count < 3) return;

        var explorerGrid = this.FindControl<Grid>("ExplorerGrid");
        var terminalPanel = this.FindControl<UserControl>("TerminalPanel");
        var splitter = this.FindControl<GridSplitter>("SplitDivider");

        var mode = vm.LayoutMode;
        var orientation = vm.SplitOrientation;

        // Reset all grid positions to column-based defaults
        if (explorerGrid is not null) { Grid.SetColumn(explorerGrid, 0); Grid.SetRow(explorerGrid, 0); Grid.SetColumnSpan(explorerGrid, 1); Grid.SetRowSpan(explorerGrid, 1); }
        if (splitter is not null) { Grid.SetColumn(splitter, 1); Grid.SetRow(splitter, 0); Grid.SetColumnSpan(splitter, 1); Grid.SetRowSpan(splitter, 1); }
        if (terminalPanel is not null) { Grid.SetColumn(terminalPanel, 2); Grid.SetRow(terminalPanel, 0); Grid.SetColumnSpan(terminalPanel, 1); Grid.SetRowSpan(terminalPanel, 1); }

        switch (mode)
        {
            case LayoutMode.ExplorerOnly:
                // All columns to explorer, rows collapsed
                contentGrid.ColumnDefinitions[0].Width = new GridLength(1, GridUnitType.Star);
                contentGrid.ColumnDefinitions[1].Width = new GridLength(0);
                contentGrid.ColumnDefinitions[2].Width = new GridLength(0);
                contentGrid.RowDefinitions[0].Height = new GridLength(1, GridUnitType.Star);
                contentGrid.RowDefinitions[1].Height = new GridLength(0);
                contentGrid.RowDefinitions[2].Height = new GridLength(0);

                if (explorerGrid is not null) explorerGrid.IsVisible = true;
                if (terminalPanel is not null) terminalPanel.IsVisible = false;
                if (splitter is not null) splitter.IsVisible = false;
                break;

            case LayoutMode.TerminalOnly:
                contentGrid.ColumnDefinitions[0].Width = new GridLength(0);
                contentGrid.ColumnDefinitions[1].Width = new GridLength(0);
                contentGrid.ColumnDefinitions[2].Width = new GridLength(1, GridUnitType.Star);
                contentGrid.RowDefinitions[0].Height = new GridLength(1, GridUnitType.Star);
                contentGrid.RowDefinitions[1].Height = new GridLength(0);
                contentGrid.RowDefinitions[2].Height = new GridLength(0);

                if (explorerGrid is not null) explorerGrid.IsVisible = false;
                if (terminalPanel is not null) { terminalPanel.IsVisible = true; Grid.SetColumn(terminalPanel, 0); Grid.SetColumnSpan(terminalPanel, 3); }
                if (splitter is not null) splitter.IsVisible = false;
                break;

            case LayoutMode.Split when orientation == SplitOrientation.Vertical:
            {
                var ratio = Math.Clamp(vm.ActiveTabSplitRatio, 0.15, 0.85);
                // Side by side: Explorer left | Splitter | Terminal right (columns)
                contentGrid.ColumnDefinitions[0].Width = new GridLength(ratio, GridUnitType.Star);
                contentGrid.ColumnDefinitions[1].Width = new GridLength(5, GridUnitType.Pixel);
                contentGrid.ColumnDefinitions[2].Width = new GridLength(1.0 - ratio, GridUnitType.Star);
                contentGrid.RowDefinitions[0].Height = new GridLength(1, GridUnitType.Star);
                contentGrid.RowDefinitions[1].Height = new GridLength(0);
                contentGrid.RowDefinitions[2].Height = new GridLength(0);

                if (explorerGrid is not null) explorerGrid.IsVisible = true;
                if (terminalPanel is not null) terminalPanel.IsVisible = true;
                if (splitter is not null)
                {
                    splitter.IsVisible = true;
                    splitter.Width = 5;
                    splitter.Height = double.NaN;
                    splitter.ResizeDirection = Avalonia.Controls.GridResizeDirection.Columns;
                }
                break;
            }

            case LayoutMode.Split: // Horizontal orientation
            {
                var ratio = Math.Clamp(vm.ActiveTabSplitRatio, 0.15, 0.85);
                // Stacked: Explorer top | Splitter | Terminal bottom (rows)
                contentGrid.ColumnDefinitions[0].Width = new GridLength(1, GridUnitType.Star);
                contentGrid.ColumnDefinitions[1].Width = new GridLength(0);
                contentGrid.ColumnDefinitions[2].Width = new GridLength(0);
                contentGrid.RowDefinitions[0].Height = new GridLength(ratio, GridUnitType.Star);
                contentGrid.RowDefinitions[1].Height = new GridLength(5, GridUnitType.Pixel);
                contentGrid.RowDefinitions[2].Height = new GridLength(1.0 - ratio, GridUnitType.Star);

                if (explorerGrid is not null) { explorerGrid.IsVisible = true; Grid.SetColumnSpan(explorerGrid, 3); }
                if (splitter is not null)
                {
                    splitter.IsVisible = true;
                    Grid.SetRow(splitter, 1);
                    Grid.SetColumn(splitter, 0);
                    Grid.SetColumnSpan(splitter, 3);
                    splitter.Width = double.NaN;
                    splitter.Height = 5;
                    splitter.ResizeDirection = Avalonia.Controls.GridResizeDirection.Rows;
                }
                if (terminalPanel is not null)
                {
                    terminalPanel.IsVisible = true;
                    Grid.SetRow(terminalPanel, 2);
                    Grid.SetColumn(terminalPanel, 0);
                    Grid.SetColumnSpan(terminalPanel, 3);
                }
                break;
            }
        }
    }

    private void UpdateContentLayout(LayoutMode mode)
    {
        if (DataContext is MainWindowViewModel vm)
            UpdateContentLayout(vm);
    }

    private void UpdateDualPaneLayout(bool isDualPane)
    {
        var dualGrid = this.FindControl<Grid>("DualPaneGrid");
        if (dualGrid is null || dualGrid.ColumnDefinitions.Count < 3) return;

        if (isDualPane)
        {
            dualGrid.ColumnDefinitions[0].Width = new GridLength(1, GridUnitType.Star);
            dualGrid.ColumnDefinitions[1].Width = new GridLength(6, GridUnitType.Pixel);
            dualGrid.ColumnDefinitions[2].Width = new GridLength(1, GridUnitType.Star);
        }
        else
        {
            dualGrid.ColumnDefinitions[0].Width = new GridLength(1, GridUnitType.Star);
            dualGrid.ColumnDefinitions[1].Width = new GridLength(0);
            dualGrid.ColumnDefinitions[2].Width = new GridLength(0);
        }
    }

    // ================================================================
    // Preview pane layout
    // ================================================================

    private void UpdatePreviewLayout(bool isPreviewVisible)
    {
        var explorerGrid = this.FindControl<Grid>("ExplorerGrid");
        if (explorerGrid is null || explorerGrid.ColumnDefinitions.Count < 3) return;

        if (isPreviewVisible)
        {
            // Use star-based sizing so the GridSplitter works for user resizing.
            // The MinWidth keeps the preview card wide enough that its content
            // never overflows/clips when the user drags the splitter.
            explorerGrid.ColumnDefinitions[0].Width = new GridLength(3, GridUnitType.Star);
            explorerGrid.ColumnDefinitions[1].Width = new GridLength(5, GridUnitType.Pixel);
            explorerGrid.ColumnDefinitions[2].Width = new GridLength(1, GridUnitType.Star);
            explorerGrid.ColumnDefinitions[2].MinWidth = 240;
        }
        else
        {
            // Clear the MinWidth first so the hidden (0-width) column truly collapses.
            explorerGrid.ColumnDefinitions[2].MinWidth = 0;
            explorerGrid.ColumnDefinitions[0].Width = new GridLength(1, GridUnitType.Star);
            explorerGrid.ColumnDefinitions[1].Width = new GridLength(0);
            explorerGrid.ColumnDefinitions[2].Width = new GridLength(0);
        }
    }

    // ================================================================
    // Terminal focus detection
    // ================================================================

    private bool IsTerminalFocused()
    {
        var focused = FocusManager?.GetFocusedElement();
        if (focused is Visual visual)
        {
            var terminalPanel = this.FindControl<TerminalView>("TerminalPanel");
            if (terminalPanel is not null)
            {
                var current = visual as Control;
                while (current is not null)
                {
                    if (ReferenceEquals(current, terminalPanel))
                        return true;
                    current = current.Parent as Control;
                }
            }
        }
        return false;
    }

    // ================================================================
    // Tab interactions
    // ================================================================

    private void Tab_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is Border { DataContext: Core.Models.TabItem tab }
            && DataContext is MainWindowViewModel vm)
        {
            vm.ActivateTabCommand.Execute(tab.Id);
            // Start tracking for potential drag-reorder
            _tabDragStart = e.GetPosition(this);
            _draggedTab = tab;
            e.Handled = true;
        }
    }

    private void TabClose_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: Core.Models.TabItem tab }
            && DataContext is MainWindowViewModel vm)
        {
            vm.CloseTabCommand.Execute(tab.Id);
            e.Handled = true;
        }
    }

    // ================================================================
    // Tab context menu handlers
    // ================================================================

    private void TabCtx_DuplicateTab(object? sender, RoutedEventArgs e)
    {
        if (sender is MenuItem { DataContext: Core.Models.TabItem tab }
            && DataContext is MainWindowViewModel vm)
        {
            vm.DuplicateTabCommand.Execute(tab.Id);
        }
    }

    private void TabCtx_CloseTab(object? sender, RoutedEventArgs e)
    {
        if (sender is MenuItem { DataContext: Core.Models.TabItem tab }
            && DataContext is MainWindowViewModel vm)
        {
            vm.CloseTabCommand.Execute(tab.Id);
        }
    }

    private void TabCtx_CloseOtherTabs(object? sender, RoutedEventArgs e)
    {
        if (sender is MenuItem { DataContext: Core.Models.TabItem tab }
            && DataContext is MainWindowViewModel vm)
        {
            vm.CloseOtherTabsCommand.Execute(tab.Id);
        }
    }

    private void TabCtx_CloseAllTabs(object? sender, RoutedEventArgs e)
    {
        if (DataContext is MainWindowViewModel vm)
        {
            vm.CloseAllTabsCommand.Execute(null);
        }
    }

    // ================================================================
    // Move To dialog — folder navigation
    // ================================================================

    private void MoveTo_FolderDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (sender is ListBox listBox
            && listBox.SelectedItem is Core.Models.FileSystemItem item
            && item.Type == Core.Models.FileSystemItemType.Directory
            && DataContext is MainWindowViewModel vm)
        {
            vm.MoveToNavigateCommand.Execute(item.Path);
        }
    }

    private void TabBar_DoubleTapped(object? sender, TappedEventArgs e)
    {
        if (DataContext is MainWindowViewModel vm)
        {
            vm.NewTabCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void TabScroll_PointerWheelChanged(object? sender, PointerWheelEventArgs e)
    {
        if (sender is ScrollViewer sv)
        {
            // Convert vertical wheel to horizontal scroll
            var offset = sv.Offset;
            var delta = e.Delta.Y != 0 ? e.Delta.Y : e.Delta.X;
            sv.Offset = offset.WithX(offset.X - delta * 50);
            e.Handled = true;
        }
    }

    // ================================================================
    // Tab drag-and-drop reordering
    // ================================================================

    private Point _tabDragStart;
    private bool _isTabDragging;
    private Core.Models.TabItem? _draggedTab;

    private void Tab_PointerMoved(object? sender, PointerEventArgs e)
    {
        if (_draggedTab is null || _isTabDragging) return;

        var pos = e.GetPosition(this);
        var delta = pos - _tabDragStart;
        if (Math.Abs(delta.X) > 8 || Math.Abs(delta.Y) > 8)
        {
            _isTabDragging = true;
            // Start a drag operation with the tab ID
            var dataObject = new DataObject();
            dataObject.Set("NexusTabId", _draggedTab.Id);
            _ = DragDrop.DoDragDrop(e, dataObject, DragDropEffects.Move);
            _isTabDragging = false;
            _draggedTab = null;
        }
    }

    private void Tab_PointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        _draggedTab = null;
        _isTabDragging = false;
    }

    private void TabItem_DragOver(object? sender, DragEventArgs e)
    {
        if (!e.Data.Contains("NexusTabId"))
        {
            // Not a tab being reordered: treat it as files dropped onto the tab's folder.
            NexusExplorer.App.Behaviors.DragDropBehavior.HandleDragOver(sender, e);
            return;
        }
        e.DragEffects = DragDropEffects.Move;
        e.Handled = true;
    }

    private void TabItem_DragLeave(object? sender, DragEventArgs e)
    {
        if (!e.Data.Contains("NexusTabId"))
            NexusExplorer.App.Behaviors.DragDropBehavior.HandleDragLeave(sender, e);
    }

    private void TabItem_Drop(object? sender, DragEventArgs e)
    {
        if (!e.Data.Contains("NexusTabId"))
        {
            NexusExplorer.App.Behaviors.DragDropBehavior.HandleDrop(sender, e);
            return;
        }
        if (sender is not Border { DataContext: Core.Models.TabItem targetTab }) return;
        if (DataContext is not MainWindowViewModel vm) return;

        var sourceTabId = e.Data.Get("NexusTabId") as string;
        if (string.IsNullOrEmpty(sourceTabId) || sourceTabId == targetTab.Id) return;

        var tabs = vm.Tabs;
        var fromIndex = -1;
        var toIndex = -1;
        for (int i = 0; i < tabs.Count; i++)
        {
            if (tabs[i].Id == sourceTabId) fromIndex = i;
            if (tabs[i].Id == targetTab.Id) toIndex = i;
        }

        if (fromIndex >= 0 && toIndex >= 0)
            vm.MoveTabCommand.Execute(new[] { fromIndex, toIndex });

        e.Handled = true;
    }

    // ================================================================
    // Sidebar navigation
    // ================================================================

    private void SidebarListBox_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (sender is ListBox listBox
            && listBox.SelectedItem is NavigationItem item
            && DataContext is MainWindowViewModel vm)
        {
            vm.SidebarNavigateCommand.Execute(item);
            listBox.SelectedItem = null; // Reset so same item can be re-selected
        }
    }

    private void SidebarItem_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is Border { DataContext: NavigationItem item }
            && DataContext is MainWindowViewModel vm)
        {
            vm.SidebarNavigateCommand.Execute(item);
            e.Handled = true;
        }
    }

    private void SidebarItem_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key is Key.Enter or Key.Space
            && sender is Border { DataContext: NavigationItem item }
            && DataContext is MainWindowViewModel vm)
        {
            vm.SidebarNavigateCommand.Execute(item);
            e.Handled = true;
        }
    }

    private void PrimaryPane_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (DataContext is MainWindowViewModel vm)
            vm.SetActivePane(vm.PrimaryPane);
    }

    private void SecondaryPane_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (DataContext is MainWindowViewModel vm)
            vm.SetActivePane(vm.SecondaryPane);
    }

    private void SecondaryList_DoubleTapped(object? sender, TappedEventArgs e)
    {
        if (DataContext is MainWindowViewModel vm &&
            vm.SecondaryPane.SelectedItem is { Type: FileSystemItemType.Directory or FileSystemItemType.Drive } dir)
        {
            vm.SecondaryPane.NavigateStandalone(dir.Path);
            _ = vm.LoadPaneDirectoryAsync(vm.SecondaryPane, dir.Path);
        }
    }

    private void SecondaryList_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (sender is ListBox lb && DataContext is MainWindowViewModel vm)
        {
            vm.SecondaryPane.SelectedItems.Clear();
            if (lb.SelectedItems is not null)
            {
                foreach (var obj in lb.SelectedItems)
                {
                    if (obj is FileSystemItem item)
                        vm.SecondaryPane.SelectedItems.Add(item);
                }
            }
        }
    }

    private void QuickLookScrim_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (DataContext is MainWindowViewModel vm)
            vm.CloseQuickLookCommand.Execute(null);
    }

    private void SidebarGroupHeader_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: SidebarGroup group }
            && DataContext is MainWindowViewModel vm)
        {
            vm.ToggleGroupCommand.Execute(group);
        }
    }

    private void GroupDialogTextBox_KeyDown(object? sender, KeyEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm) return;

        if (e.Key == Key.Enter)
        {
            vm.ConfirmGroupDialogCommand.Execute(null);
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            vm.CancelGroupDialogCommand.Execute(null);
            e.Handled = true;
        }
    }

    // ================================================================
    // Address bar editing
    // ================================================================

    private void AddressBar_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        // No longer used — double-click triggers edit instead
    }

    private void AddressBar_DoubleTapped(object? sender, TappedEventArgs e)
    {
        // The Back/Forward and breadcrumb-segment buttons live INSIDE the address bar now.
        // Double-clicking (or rapid-clicking) one of them bubbles a DoubleTapped up to this
        // Border — don't let that switch the bar into path-edit mode. Only a double-click on
        // the empty breadcrumb area should start editing.
        if (e.Source is Control src && src.FindAncestorOfType<Button>(includeSelf: true) is not null)
        {
            e.Handled = true;
            return;
        }

        if (DataContext is MainWindowViewModel vm)
        {
            vm.StartAddressBarEditCommand.Execute(null);
            var textBox = this.FindControl<TextBox>("AddressBarTextBox");
            if (textBox is not null)
            {
                textBox.Focus();
                textBox.SelectAll();
            }
        }
    }

    private void AddressBar_KeyDown(object? sender, KeyEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm) return;

        if (e.Key == Key.Enter)
        {
            var textBox = sender as TextBox;
            vm.NavigateToAddressCommand.Execute(textBox?.Text);
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            vm.CancelAddressBarEditCommand.Execute(null);
            e.Handled = true;
        }
        else if (e.Key == Key.Tab)
        {
            // Autocomplete: complete the path with Tab key
            var textBox = sender as TextBox;
            if (textBox is not null)
            {
                var suggestion = vm.GetAutocompleteSuggestion(textBox.Text ?? "");
                if (suggestion is not null)
                {
                    vm.AddressBarText = suggestion + Path.DirectorySeparatorChar;
                    textBox.CaretIndex = textBox.Text?.Length ?? 0;
                }
            }
            e.Handled = true;
        }
    }

    private void AddressBar_LostFocus(object? sender, RoutedEventArgs e)
    {
        if (DataContext is MainWindowViewModel vm && vm.IsAddressBarEditing)
        {
            vm.CancelAddressBarEditCommand.Execute(null);
        }
    }

    // ================================================================
    // Search box
    // ================================================================

    private void SearchBox_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            if (DataContext is MainWindowViewModel vm)
            {
                vm.ClearSearchCommand.Execute(null);
            }
            CollapseSearchBox();
            e.Handled = true;
        }
        else if (e.Key == Key.Enter)
        {
            // Query is applied live; Enter just dismisses the floating box.
            CollapseSearchBox();
            e.Handled = true;
        }
    }

    // Time the search popup was last light-dismissed. Clicking the search icon while the popup
    // is open first light-dismisses it (pointer press outside), then fires Click — without this
    // guard the click would immediately reopen it.
    private DateTime _searchPopupClosedAt = DateTime.MinValue;

    /// <summary>Search icon: toggles the floating search input below the icon.</summary>
    private void SearchToggle_Click(object? sender, RoutedEventArgs e)
    {
        var popup = this.FindControl<Avalonia.Controls.Primitives.Popup>("SearchPopup");
        if (popup is null) return;

        if (popup.IsOpen)
        {
            popup.IsOpen = false;
            return;
        }
        if ((DateTime.UtcNow - _searchPopupClosedAt).TotalMilliseconds < 300)
            return; // this click is the one that just dismissed it

        ExpandSearchBox();
    }

    private void SearchPopup_Closed(object? sender, EventArgs e)
    {
        _searchPopupClosedAt = DateTime.UtcNow;
    }

    /// <summary>Runs the chosen view/layout command and closes the flyout. Commands are invoked
    /// from code-behind because a Flyout's content popup doesn't inherit the window DataContext,
    /// so XAML {Binding} commands inside it don't resolve.</summary>
    private void ViewOption_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is not Control c) return;

        if (DataContext is MainWindowViewModel vm && c.Tag is string tag)
        {
            switch (tag)
            {
                case "Icons": vm.SetLargeIconsViewCommand.Execute(null); break;
                case "Details": vm.SetDetailsViewCommand.Execute(null); break;
                case "Split": vm.SetSplitCommand.Execute(null); break;
                case "Terminal": vm.SetTerminalOnlyCommand.Execute(null); break;
            }
        }

        // Close the flyout
        var presenter = c.FindAncestorOfType<Avalonia.Controls.FlyoutPresenter>();
        if (presenter?.Parent is Avalonia.Controls.Primitives.Popup popup)
            popup.IsOpen = false;

        if (c.Tag is string viewTag && viewTag is "Split" or "Terminal")
        {
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                this.FindControl<TerminalView>("TerminalPanel")?.FocusTerminal());
        }
    }

    private void ExpandSearchBox()
    {
        var popup = this.FindControl<Avalonia.Controls.Primitives.Popup>("SearchPopup");
        var box = this.FindControl<TextBox>("SearchBoxTextBox");
        if (popup is null || box is null) return;

        popup.IsOpen = true;
        // Focus after the popup is laid out so the input can take focus.
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            box.Focus();
            box.SelectAll();
        }, Avalonia.Threading.DispatcherPriority.Loaded);
    }

    private void CollapseSearchBox()
    {
        var popup = this.FindControl<Avalonia.Controls.Primitives.Popup>("SearchPopup");
        if (popup is not null)
            popup.IsOpen = false;
    }

    private void SearchBox_TextChanged(object? sender, TextChangedEventArgs e)
    {
        if (sender is TextBox tb && DataContext is MainWindowViewModel vm)
        {
            // Ensure the ViewModel's SearchQuery stays in sync even if binding is delayed
            var text = tb.Text ?? string.Empty;
            if (vm.SearchQuery != text)
            {
                vm.SearchQuery = text;
            }
        }
    }

    // ================================================================
    // Create dialog
    // ================================================================

    private void CreateDialogTextBox_Attached(object? sender, VisualTreeAttachmentEventArgs e)
    {
        // No-op: focus is handled by watching IsCreateDialogVisible in OnWindowLoaded
    }

    private void CreateDialogTextBox_KeyDown(object? sender, KeyEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm) return;

        if (e.Key == Key.Enter)
        {
            vm.ConfirmCreateCommand.Execute(null);
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            vm.CancelCreateCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void FocusCreateDialogTextBox()
    {
        var tb = this.FindControl<TextBox>("CreateDialogTextBox");
        if (tb is not null)
        {
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                tb.Focus();
                tb.SelectAll();
            }, Avalonia.Threading.DispatcherPriority.Background);
        }
    }

    private void FocusGroupDialogTextBox()
    {
        var tb = this.FindControl<TextBox>("GroupDialogTextBox");
        if (tb is not null)
        {
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                tb.Focus();
                tb.SelectAll();
            }, Avalonia.Threading.DispatcherPriority.Background);
        }
    }

    // ================================================================
    // Keyboard shortcuts — Tunnel phase (before children)
    // ================================================================

    private DateTime _lastTypeAheadUtc;
    private DateTime _lastQuickLookToggleUtc;
    private IInputElement? _palettePreviousFocus;

    private nint WndProcHook(nint hWnd, uint msg, nint wParam, nint lParam, ref bool handled)
    {
        const uint WM_DEVICECHANGE = 0x0219;
        const nint DBT_DEVNODES_CHANGED = 0x0007;
        const nint DBT_DEVICEARRIVAL = 0x8000;
        const nint DBT_DEVICEREMOVECOMPLETE = 0x8004;

        if (msg == WM_DEVICECHANGE &&
            (wParam == DBT_DEVICEARRIVAL || wParam == DBT_DEVICEREMOVECOMPLETE || wParam == DBT_DEVNODES_CHANGED))
        {
            if (DataContext is MainWindowViewModel vm)
                Avalonia.Threading.Dispatcher.UIThread.Post(() => _ = vm.RefreshSidebarDrivesAsync());
        }

        return IntPtr.Zero;
    }

    private void OnWindowPreviewKeyDown(object? sender, KeyEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm) return;

        // Ctrl+Shift+P opens/closes the Command Palette even when Terminal has focus (never reaches PowerShell).
        if (e.Key == Key.P && e.KeyModifiers == (KeyModifiers.Control | KeyModifiers.Shift))
        {
            if (vm.CommandPalette.IsOpen)
            {
                vm.CommandPalette.Close();
                e.Handled = true;
                return;
            }

            if (!vm.HasOpenDialog && !vm.IsRenaming)
            {
                _palettePreviousFocus = FocusManager?.GetFocusedElement();
                vm.OpenCommandPalette();
                Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                    CommandPaletteOverlay.FocusSearchBox());
                e.Handled = true;
                return;
            }
        }

        // Quick Look overlay handles Space / Escape / Arrow navigation first.
        if (vm.IsQuickLookVisible)
        {
            if (e.Key == Key.Escape || (e.Key == Key.Space && e.KeyModifiers == KeyModifiers.None))
            {
                if (e.Key == Key.Space && (DateTime.UtcNow - _lastQuickLookToggleUtc).TotalMilliseconds < 350)
                {
                    e.Handled = true;
                    return;
                }
                _lastQuickLookToggleUtc = DateTime.UtcNow;
                vm.CloseQuickLookCommand.Execute(null);
                e.Handled = true;
            }
            else if (e.Key is Key.Right or Key.Down)
            {
                vm.QuickLookNextCommand.Execute(null);
                e.Handled = true;
            }
            else if (e.Key is Key.Left or Key.Up)
            {
                vm.QuickLookPreviousCommand.Execute(null);
                e.Handled = true;
            }
            else if (e.Key == Key.Enter)
            {
                vm.QuickLookOpenFileCommand.Execute(null);
                e.Handled = true;
            }
            return;
        }

        // Don't intercept when terminal or text input has focus
        var isTerminalFocused = IsTerminalFocused();
        var focusedElement = FocusManager?.GetFocusedElement();
        var isTextInput = focusedElement is TextBox;
        if (isTerminalFocused || isTextInput || vm.HasOpenDialog || vm.IsRenaming) return;

        if (e.Key == Key.Space && e.KeyModifiers == KeyModifiers.None)
        {
            // If user is mid-type-ahead search (typing a name with spaces), let Space belong to search.
            if ((DateTime.UtcNow - _lastTypeAheadUtc).TotalMilliseconds < 800)
                return;

            // Don't hijack Space on buttons or sidebar items.
            if (focusedElement is Button)
                return;
            if (focusedElement is Control c && c.GetVisualAncestors().OfType<ListBox>().Any(lb => lb.Name != "FileListBox"))
                return;

            if (vm.SelectedItem is { IsGroupHeader: false } && vm.SelectedItem.Type != FileSystemItemType.Drive)
            {
                if ((DateTime.UtcNow - _lastQuickLookToggleUtc).TotalMilliseconds < 350)
                {
                    e.Handled = true;
                    return;
                }
                _lastQuickLookToggleUtc = DateTime.UtcNow;
                vm.ToggleQuickLookCommand.Execute(null);
                e.Handled = true;
                return;
            }
        }

        // File operation shortcuts (Tunnel so they fire before ListBox consumes them)
        switch (e.KeyModifiers)
        {
            case KeyModifiers.Control when e.Key == Key.C:
                vm.CopySelectedCommand.Execute(null);
                e.Handled = true;
                break;
            case KeyModifiers.Control when e.Key == Key.X:
                vm.CutSelectedCommand.Execute(null);
                e.Handled = true;
                break;
            case KeyModifiers.Control when e.Key == Key.V:
                vm.PasteCommand.Execute(null);
                e.Handled = true;
                break;
            case KeyModifiers.None when e.Key == Key.Escape && vm.HasSelection:
                this.GetVisualDescendants()
                    .OfType<FileView>()
                    .FirstOrDefault(view => view.IsEffectivelyVisible)
                    ?.ClearSelection();
                e.Handled = true;
                break;
            case KeyModifiers.Control when e.Key == Key.A:
                {
                    var visibleList = this.GetVisualDescendants()
                        .OfType<ListBox>()
                        .FirstOrDefault(lb => lb.IsEffectivelyVisible);
                    if (visibleList is not null)
                        visibleList.SelectAll();
                    vm.SelectedItems.Clear();
                    foreach (var item in vm.Items.Where(i => !i.IsGroupHeader))
                        vm.SelectedItems.Add(item);
                    e.Handled = true;
                    break;
                }
            case KeyModifiers.Control | KeyModifiers.Shift when e.Key == Key.C:
                vm.CopyPathCommand.Execute(null);
                e.Handled = true;
                break;
            case KeyModifiers.Control | KeyModifiers.Shift when e.Key == Key.N:
                vm.CreateFolderCommand.Execute(null);
                e.Handled = true;
                break;
            case KeyModifiers.Shift when e.Key == Key.Delete:
                vm.PermanentDeleteSelectedCommand.Execute(null);
                e.Handled = true;
                break;
            case KeyModifiers.None when e.Key == Key.Delete:
                vm.DeleteSelectedCommand.Execute(null);
                e.Handled = true;
                break;
            case KeyModifiers.None when e.Key == Key.F6:
                if (vm.IsDualPane)
                {
                    vm.SwitchActivePaneCommand.Execute(null);
                    e.Handled = true;
                }
                break;
            case KeyModifiers.None when e.Key == Key.F2:
                vm.StartRenameCommand.Execute(null);
                e.Handled = true;
                break;
            case KeyModifiers.None when e.Key == Key.Enter:
                if (vm.SelectedItem is not null && !vm.SelectedItem.IsGroupHeader)
                {
                    vm.OpenItemCommand.Execute(vm.SelectedItem);
                    e.Handled = true;
                }
                break;
            case KeyModifiers.None when e.Key == Key.Back:
                if (vm.GoBackCommand.CanExecute(null))
                {
                    vm.GoBackCommand.Execute(null);
                    e.Handled = true;
                }
                break;
        }
    }

    protected override void OnTextInput(TextInputEventArgs e)
    {
        base.OnTextInput(e);
        if (e.Handled || string.IsNullOrWhiteSpace(e.Text)) return;
        if (DataContext is not MainWindowViewModel vm) return;
        if (IsTerminalFocused() || FocusManager?.GetFocusedElement() is TextBox || vm.HasOpenDialog) return;

        var prefix = e.Text;
        var items = vm.Items;
        if (items.Count == 0) return;

        _lastTypeAheadUtc = DateTime.UtcNow;

        var startIndex = vm.SelectedItem is not null ? items.IndexOf(vm.SelectedItem) + 1 : 0;
        for (int offset = 0; offset < items.Count; offset++)
        {
            var idx = (startIndex + offset) % items.Count;
            var candidate = items[idx];
            if (candidate.IsGroupHeader) continue;
            if (candidate.Name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                vm.SelectedItem = candidate;
                e.Handled = true;
                return;
            }
        }
    }

    // ================================================================
    // Keyboard shortcuts — Bubble phase (after children)
    // ================================================================

    private void OnWindowKeyDown(object? sender, KeyEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm) return;

        var focusedElement = FocusManager?.GetFocusedElement();
        var isTextInput = focusedElement is TextBox;
        var isTerminalFocused = IsTerminalFocused();

        // Ctrl+` — toggle terminal (always works)
        if (e.KeyModifiers == KeyModifiers.Control && e.Key == Key.OemTilde)
        {
            vm.ToggleTerminalCommand.Execute(null);
            if (vm.IsTerminalVisible)
            {
                var terminalPanel = this.FindControl<TerminalView>("TerminalPanel");
                terminalPanel?.FocusTerminal();
            }
            e.Handled = true;
            return;
        }

        // Ctrl+L — focus address bar (works even from terminal)
        if (e.KeyModifiers == KeyModifiers.Control && e.Key == Key.L)
        {
            vm.StartAddressBarEditCommand.Execute(null);
            var textBox = this.FindControl<TextBox>("AddressBarTextBox");
            if (textBox is not null)
            {
                textBox.Focus();
                textBox.SelectAll();
            }
            e.Handled = true;
            return;
        }

        // Ctrl+F — focus search box
        if (e.KeyModifiers == KeyModifiers.Control && e.Key == Key.F)
        {
            ExpandSearchBox();
            e.Handled = true;
            return;
        }

        // When terminal has focus, let it handle all other input
        if (isTerminalFocused) return;

        // Don't intercept other shortcuts when in text input
        if (isTextInput) return;

        switch (e.KeyModifiers)
        {
            case KeyModifiers.Control when e.Key == Key.T:
                vm.NewTabCommand.Execute(null);
                e.Handled = true;
                break;
            case KeyModifiers.Control when e.Key == Key.W:
                vm.CloseActiveTabCommand.Execute(null);
                e.Handled = true;
                break;
            case KeyModifiers.Control when e.Key == Key.Tab:
                vm.NextTabCommand.Execute(null);
                e.Handled = true;
                break;
            case KeyModifiers.Control | KeyModifiers.Shift when e.Key == Key.Tab:
                vm.PreviousTabCommand.Execute(null);
                e.Handled = true;
                break;
            case KeyModifiers.Alt when e.Key == Key.Left:
                vm.GoBackCommand.Execute(null);
                e.Handled = true;
                break;
            case KeyModifiers.Alt when e.Key == Key.Right:
                vm.GoForwardCommand.Execute(null);
                e.Handled = true;
                break;
            case KeyModifiers.Alt when e.Key == Key.Up:
                vm.GoUpCommand.Execute(null);
                e.Handled = true;
                break;
            case KeyModifiers.None when e.Key == Key.F5:
                vm.RefreshCommand.Execute(null);
                e.Handled = true;
                break;
            case KeyModifiers.Control when e.Key == Key.Z:
                vm.UndoCommand.Execute(null);
                e.Handled = true;
                break;
            // Redo: Ctrl+Shift+Z or Ctrl+Y
            case KeyModifiers.Control | KeyModifiers.Shift when e.Key == Key.Z:
                vm.RedoCommand.Execute(null);
                e.Handled = true;
                break;
            case KeyModifiers.Control when e.Key == Key.Y:
                vm.RedoCommand.Execute(null);
                e.Handled = true;
                break;
            // Ctrl+D — Duplicate selected items
            case KeyModifiers.Control when e.Key == Key.D:
                vm.DuplicateSelectedCommand.Execute(null);
                e.Handled = true;
                break;
            // Ctrl+H — Toggle hidden files
            case KeyModifiers.Control when e.Key == Key.H:
                vm.ToggleShowHiddenFilesCommand.Execute(null);
                e.Handled = true;
                break;
            // Ctrl+P — Toggle preview panel
            case KeyModifiers.Control when e.Key == Key.P:
                vm.TogglePreviewCommand.Execute(null);
                e.Handled = true;
                break;
            // View mode shortcuts: Ctrl+Shift+1-6
            case KeyModifiers.Control | KeyModifiers.Shift when e.Key == Key.D1:
                vm.SetExtraLargeIconsViewCommand.Execute(null);
                e.Handled = true;
                break;
            case KeyModifiers.Control | KeyModifiers.Shift when e.Key == Key.D2:
                vm.SetLargeIconsViewCommand.Execute(null);
                e.Handled = true;
                break;
            case KeyModifiers.Control | KeyModifiers.Shift when e.Key == Key.D3:
                vm.SetMediumIconsViewCommand.Execute(null);
                e.Handled = true;
                break;
            case KeyModifiers.Control | KeyModifiers.Shift when e.Key == Key.D4:
                vm.SetSmallIconsViewCommand.Execute(null);
                e.Handled = true;
                break;
            case KeyModifiers.Control | KeyModifiers.Shift when e.Key == Key.D5:
                vm.SetListViewCommand.Execute(null);
                e.Handled = true;
                break;
            case KeyModifiers.Control | KeyModifiers.Shift when e.Key == Key.D6:
                vm.SetDetailsViewCommand.Execute(null);
                e.Handled = true;
                break;
        }
    }
}
