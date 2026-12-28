using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using NexusExplorer.App.ViewModels;

namespace NexusExplorer.App.Views;

public partial class HomeView : UserControl
{
    public HomeView()
    {
        InitializeComponent();
    }

    private HomeViewModel? Vm => DataContext as HomeViewModel;

    private void Card_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is not Control { DataContext: HomeCardItem card } || Vm is null)
            return;

        Focus();
        var props = e.GetCurrentPoint(this).Properties;
        if (props.IsMiddleButtonPressed)
        {
            Vm.OpenCardInNewTab(card);
            e.Handled = true;
            return;
        }

        if (props.IsLeftButtonPressed)
        {
            var inNewTab = e.KeyModifiers.HasFlag(KeyModifiers.Control);
            if (inNewTab)
                Vm.OpenCardInNewTab(card);
            else
                Vm.OpenCard(card);
            e.Handled = true;
        }
    }

    private void HomeView_KeyDown(object? sender, KeyEventArgs e)
    {
        if (Vm is null) return;

        switch (e.Key)
        {
            case Key.Right:
            case Key.Down:
                Vm.MoveSelection(1);
                e.Handled = true;
                break;
            case Key.Left:
            case Key.Up:
                Vm.MoveSelection(-1);
                e.Handled = true;
                break;
            case Key.Enter:
                if (Vm.SelectedCard is not null)
                {
                    Vm.OpenCard(Vm.SelectedCard);
                    e.Handled = true;
                }
                break;
        }
    }

    private static HomeCardItem? CardFromMenu(object? sender)
        => (sender as MenuItem)?.DataContext as HomeCardItem;

    private void Ctx_OpenInNewTab(object? sender, RoutedEventArgs e)
    {
        if (CardFromMenu(sender) is { } card)
            Vm?.OpenCardInNewTab(card);
    }

    private void Ctx_Pin(object? sender, RoutedEventArgs e)
    {
        if (CardFromMenu(sender) is { } card)
            Vm?.PinCardCommand.Execute(card);
    }

    private void Ctx_Unpin(object? sender, RoutedEventArgs e)
    {
        if (CardFromMenu(sender) is { } card)
            Vm?.UnpinCardCommand.Execute(card);
    }

    private void Ctx_RemoveRecent(object? sender, RoutedEventArgs e)
    {
        if (CardFromMenu(sender) is { } card)
            Vm?.RemoveRecentCommand.Execute(card);
    }
}
