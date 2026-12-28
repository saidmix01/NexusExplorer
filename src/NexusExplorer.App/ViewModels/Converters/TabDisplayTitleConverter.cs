using System.Globalization;
using Avalonia.Data.Converters;
using NexusExplorer.App.Helpers;
using NexusExplorer.Core.Models;

namespace NexusExplorer.App.ViewModels;

/// <summary>
/// Converts a <see cref="TabItem"/> (or [CurrentPath, Title]) into its localized display title.
/// </summary>
public sealed class TabDisplayTitleConverter : IValueConverter, IMultiValueConverter
{
    public static readonly TabDisplayTitleConverter Instance = new();

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => VirtualPathDisplayHelper.GetTabDisplayTitle(value as TabItem);

    public object? Convert(IList<object?> values, Type targetType, object? parameter, CultureInfo culture)
    {
        if (values.Count >= 2 && values[0] is string currentPath)
        {
            return VirtualPaths.IsVirtual(currentPath)
                ? VirtualPathDisplayHelper.GetDisplayName(currentPath)
                : values[1] as string ?? currentPath;
        }
        return string.Empty;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
