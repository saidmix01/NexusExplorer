using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using NexusExplorer.App.ViewModels;

namespace NexusExplorer.App.Views;

public partial class PropertiesWindow : Window
{
    public PropertiesWindow()
    {
        InitializeComponent();
        NexusExplorer.App.Helpers.NativeWindowAnimations.Enable(this);
        KeyDown += OnWindowKeyDown;

        // Custom title bar drag (SystemDecorations=None uses our own chrome).
        var titleBar = this.FindControl<Border>("TitleBarArea");
        if (titleBar is not null)
        {
            titleBar.PointerPressed += (_, args) =>
            {
                if (args.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
                    BeginMoveDrag(args);
            };
        }
    }

    private void MinimizeButton_Click(object? sender, RoutedEventArgs e)
        => WindowState = WindowState.Minimized;

    private void CloseButton_Click(object? sender, RoutedEventArgs e) => Close();

    public PropertiesWindow(PropertiesViewModel viewModel) : this()
    {
        DataContext = viewModel;
        viewModel.CloseRequested += () => Close();

        viewModel.CopyPathRequested += async path =>
        {
            var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
            if (clipboard is not null)
                await clipboard.SetTextAsync(path);
        };

        viewModel.OpenLocationRequested += parentDir =>
        {
            // Navigate in the main window by closing properties and triggering navigation
            Close();
            if (!string.IsNullOrEmpty(parentDir))
            {
                // The main window will pick up the navigation via the ViewModel
                viewModel.RequestNavigation(parentDir);
            }
        };
    }

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        // Lock the measured General-tab height (clamped 420..640) so switching tabs or calculating
        // folder sizes never causes the window to jump.
        var locked = Math.Clamp(Bounds.Height, 420, 640);
        SizeToContent = SizeToContent.Manual;
        Height = locked;
    }

    protected override void OnClosed(EventArgs e)
    {
        if (DataContext is PropertiesViewModel vm)
        {
            vm.CancelCalculation();
        }
        base.OnClosed(e);
    }

    private void OnWindowKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Close();
            e.Handled = true;
        }
    }

    private void TabsPanel_KeyDown(object? sender, KeyEventArgs e)
    {
        if (DataContext is not PropertiesViewModel vm) return;

        if (e.Key == Key.Right)
        {
            vm.MoveTab(1);
            e.Handled = true;
        }
        else if (e.Key == Key.Left)
        {
            vm.MoveTab(-1);
            e.Handled = true;
        }
    }
}
