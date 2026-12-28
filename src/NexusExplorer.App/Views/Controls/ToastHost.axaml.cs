using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using NexusExplorer.App.ViewModels;

namespace NexusExplorer.App.Views.Controls;

public partial class ToastHost : UserControl
{
    public ToastHost()
    {
        InitializeComponent();
    }

    private ToastViewModel? Vm => DataContext as ToastViewModel;

    private void Toast_PointerEntered(object? sender, PointerEventArgs e)
    {
        Vm?.SetPointerOver(true);
    }

    private void Toast_PointerExited(object? sender, PointerEventArgs e)
    {
        Vm?.SetPointerOver(false);
    }

    private void Toast_GotFocus(object? sender, GotFocusEventArgs e)
    {
        Vm?.SetFocusWithin(true);
    }

    private void Toast_LostFocus(object? sender, RoutedEventArgs e)
    {
        // Only clear focus flag when focus actually leaves the toast subtree.
        if (!IsKeyboardFocusWithin)
            Vm?.SetFocusWithin(false);
    }

    private void Toast_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && IsKeyboardFocusWithin)
        {
            Vm?.Dismiss();
            e.Handled = true;
        }
    }
}
