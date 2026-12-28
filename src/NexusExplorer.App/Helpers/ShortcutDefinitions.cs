namespace NexusExplorer.App.Helpers;

/// <summary>
/// Single source of truth for keyboard shortcut labels shared between the window and the Command Palette.
/// </summary>
public static class ShortcutDefinitions
{
    public const string CommandPalette = "Ctrl+Shift+P";
    public const string NewFolder = "Ctrl+Shift+N";
    public const string Paste = "Ctrl+V";
    public const string Rename = "F2";
    public const string Delete = "Del";
    public const string CopyPath = "Ctrl+Shift+C";
    public const string Undo = "Ctrl+Z";
    public const string ToggleHidden = "Ctrl+H";
    public const string TogglePreview = "Ctrl+P";
    public const string ToggleTerminal = "Ctrl+`";
    public const string NewTab = "Ctrl+T";
    public const string CloseTab = "Ctrl+W";
    public const string ViewExtraLargeIcons = "Ctrl+Shift+1";
    public const string ViewLargeIcons = "Ctrl+Shift+2";
    public const string ViewMediumIcons = "Ctrl+Shift+3";
    public const string ViewSmallIcons = "Ctrl+Shift+4";
    public const string ViewList = "Ctrl+Shift+5";
    public const string ViewDetails = "Ctrl+Shift+6";

    private static readonly Dictionary<string, string> Map = new(StringComparer.Ordinal)
    {
        ["app.command-palette"] = CommandPalette,
        ["file.new-folder"] = NewFolder,
        ["file.paste"] = Paste,
        ["file.rename"] = Rename,
        ["file.delete"] = Delete,
        ["file.copy-path"] = CopyPath,
        ["file.undo"] = Undo,
        ["view.hidden"] = ToggleHidden,
        ["view.preview"] = TogglePreview,
        ["view.terminal"] = ToggleTerminal,
        ["tab.new"] = NewTab,
        ["tab.close"] = CloseTab,
        ["view.extra-large"] = ViewExtraLargeIcons,
        ["view.large"] = ViewLargeIcons,
        ["view.medium"] = ViewMediumIcons,
        ["view.small"] = ViewSmallIcons,
        ["view.list"] = ViewList,
        ["view.details"] = ViewDetails
    };

    public static string? Get(string commandId)
        => Map.TryGetValue(commandId, out var shortcut) ? shortcut : null;
}
