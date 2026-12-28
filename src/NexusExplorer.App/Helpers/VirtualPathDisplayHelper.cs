using System.Globalization;
using NexusExplorer.App.Resources;
using NexusExplorer.Core.Abstractions;
using NexusExplorer.Core.Models;

namespace NexusExplorer.App.Helpers;

/// <summary>
/// Resolves localized UI display names for virtual paths without coupling Core to UI resources.
/// </summary>
public static class VirtualPathDisplayHelper
{
    public static string GetDisplayName(string path, CultureInfo? culture = null)
    {
        if (VirtualPaths.IsColorGroup(path))
        {
            var hex = VirtualPaths.GetColorHex(path);
            return FolderColorOption.GetPresetName(hex)
                ?? Strings.Format(nameof(Strings.ColorFallbackFormat), culture, hex ?? string.Empty);
        }

        return path switch
        {
            VirtualPaths.Home => Strings.Get(nameof(Strings.LocHome), culture),
            VirtualPaths.ThisPC => Strings.Get(nameof(Strings.LocThisPC), culture),
            VirtualPaths.Network => Strings.Get(nameof(Strings.LocNetwork), culture),
            VirtualPaths.RecycleBin => Strings.Get(nameof(Strings.LocRecycleBin), culture),
            _ => VirtualPaths.GetDisplayName(path)
        };
    }

    public static string GetTabDisplayTitle(TabItem? tab, CultureInfo? culture = null)
    {
        if (tab is null) return string.Empty;
        return VirtualPaths.IsVirtual(tab.CurrentPath)
            ? GetDisplayName(tab.CurrentPath, culture)
            : tab.Title;
    }
}
