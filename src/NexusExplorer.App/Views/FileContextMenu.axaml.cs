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
    }
}
