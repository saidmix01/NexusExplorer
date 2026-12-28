using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using NexusExplorer.App.ViewModels;

namespace NexusExplorer.App.Views.Controls;

public partial class CommandPaletteView : UserControl
{
    public CommandPaletteView()
    {
        InitializeComponent();
        AddHandler(KeyDownEvent, OnPaletteKeyDown, RoutingStrategies.Tunnel);
    }

    private CommandPaletteViewModel? Vm => DataContext as CommandPaletteViewModel;

    public void FocusSearchBox()
    {
        PaletteSearchBox.Focus();
        PaletteSearchBox.SelectAll();
    }

    private void OnPaletteKeyDown(object? sender, KeyEventArgs e)
    {
        if (Vm is null || !Vm.IsOpen) return;

        switch (e.Key)
        {
            case Key.Down:
                Vm.MoveSelection(1);
                ScrollSelectedIntoView();
                e.Handled = true;
                break;
            case Key.Up:
                Vm.MoveSelection(-1);
                ScrollSelectedIntoView();
                e.Handled = true;
                break;
            case Key.Enter:
                Vm.ExecuteSelected(e.KeyModifiers.HasFlag(KeyModifiers.Control));
                e.Handled = true;
                break;
            case Key.Escape:
                Vm.Close();
                e.Handled = true;
                break;
        }
    }

    private void ScrollSelectedIntoView()
    {
        if (Vm?.SelectedItem is { } item)
            ResultsList.ScrollIntoView(item);
    }

    private void Backdrop_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        Vm?.Close();
        e.Handled = true;
    }

    private void ResultsList_PointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (Vm?.SelectedItem is { } item && e.InitialPressMouseButton == MouseButton.Left)
        {
            Vm.ExecuteItem(item, e.KeyModifiers.HasFlag(KeyModifiers.Control));
            e.Handled = true;
        }
    }
}
