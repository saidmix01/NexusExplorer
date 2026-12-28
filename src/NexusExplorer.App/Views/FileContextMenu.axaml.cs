using System;
using Avalonia.Controls;

namespace NexusExplorer.App.Views;

/// <summary>
/// Shared, concise context menu for file and folder items across Details, List, and Icon views.
/// </summary>
public partial class FileContextMenu : ContextMenu
{
    protected override Type StyleKeyOverride => typeof(ContextMenu);

    public FileContextMenu()
    {
        InitializeComponent();
        Opening += OnMenuOpening;
    }

    private void OnMenuOpening(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        if (DataContext is ViewModels.MainWindowViewModel vm &&
            (vm.SelectedItem is null || vm.SelectedItem.IsGroupHeader))
        {
            e.Cancel = true;
        }
    }
}
