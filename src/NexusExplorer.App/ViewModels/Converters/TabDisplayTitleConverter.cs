using System.Globalization;
using Avalonia.Data.Converters;
using NexusExplorer.App.Helpers;
using NexusExplorer.Core.Models;

namespace NexusExplorer.App.ViewModels;

/// <summary>
/// Converts a <see cref="TabItem"/> into its localized display title.
/// </summary>
public sealed class TabDisplayTitleConverter : IValueConverter
{
    public static readonly TabDisplayTitleConverter Instance = new();

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => VirtualPathDisplayHelper.GetTabDisplayTitle(value as TabItem);

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
