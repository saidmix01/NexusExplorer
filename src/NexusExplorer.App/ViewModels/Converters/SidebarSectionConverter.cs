using System.Globalization;
using Avalonia;
using Avalonia.Data.Converters;
using NexusExplorer.App.Resources;
using NexusExplorer.Core.Models;

namespace NexusExplorer.App.ViewModels;

/// <summary>
/// Converts a NavigationSection enum to its display header text.
/// </summary>
public sealed class SectionToHeaderConverter : IValueConverter
{
    public static readonly SectionToHeaderConverter Instance = new();

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        return value switch
        {
            NavigationSection.Favorites => Strings.SidebarFavorites,
            NavigationSection.Locations => Strings.SidebarLocations,
            NavigationSection.Network => Strings.SidebarNetwork,
            _ => ""
        };
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
