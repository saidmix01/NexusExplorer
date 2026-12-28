using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace NexusExplorer.Core.Models;

/// <summary>
/// Represents a navigation entry in the sidebar (e.g., quick access, favorites, drives).
/// Can also be a section header when IsSectionHeader is true.
/// </summary>
public sealed class NavigationItem : INotifyPropertyChanged
{
    private long? _totalSpaceBytes;
    private long? _freeSpaceBytes;
    private string? _driveSpaceTooltip;

    public event PropertyChangedEventHandler? PropertyChanged;

    public required string Name { get; init; }
    public required string Path { get; init; }
    public string? Icon { get; init; }

    /// <summary>
    /// Language-independent identifier for well-known locations (e.g. "home", "downloads", "this_pc").
    /// Used by icon and color converters so translating <see cref="Name"/> never breaks icons.
    /// </summary>
    public string? IconKey { get; init; }

    public NavigationItemKind Kind { get; init; }

    /// <summary>
    /// The sidebar section this item belongs to (FAVORITES, LOCATIONS, NETWORK).
    /// </summary>
    public NavigationSection Section { get; init; } = NavigationSection.Favorites;

    /// <summary>
    /// When true, this item is rendered as a section header, not a clickable nav item.
    /// </summary>
    public bool IsSectionHeader { get; init; }

    /// <summary>
    /// Whether the target path still exists. Custom group items pointing to a missing
    /// path are shown dimmed so they can be removed without throwing.
    /// </summary>
    public bool IsAvailable { get; init; } = true;

    /// <summary>
    /// Optional color hex (e.g. "#4A9FDE") used to render a color swatch for color-group
    /// sidebar entries. Null for ordinary navigation items.
    /// </summary>
    public string? ColorHex { get; init; }

    public long? TotalSpaceBytes
    {
        get => _totalSpaceBytes;
        set
        {
            if (_totalSpaceBytes == value) return;
            _totalSpaceBytes = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasDriveSpace));
            OnPropertyChanged(nameof(DriveUsagePercent));
        }
    }

    public long? FreeSpaceBytes
    {
        get => _freeSpaceBytes;
        set
        {
            if (_freeSpaceBytes == value) return;
            _freeSpaceBytes = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasDriveSpace));
            OnPropertyChanged(nameof(DriveUsagePercent));
        }
    }

    public string? DriveSpaceTooltip
    {
        get => _driveSpaceTooltip;
        set
        {
            if (_driveSpaceTooltip == value) return;
            _driveSpaceTooltip = value;
            OnPropertyChanged();
        }
    }

    public bool HasDriveSpace => TotalSpaceBytes is > 0 && FreeSpaceBytes is >= 0;

    public double DriveUsagePercent => HasDriveSpace
        ? Math.Clamp((double)(TotalSpaceBytes!.Value - FreeSpaceBytes!.Value) / TotalSpaceBytes.Value * 100.0, 0, 100)
        : 0;

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}

public enum NavigationItemKind
{
    QuickAccess,
    Drive,
    Favorite,
    Network,
    SpecialLocation,
    Custom
}

public enum NavigationSection
{
    Favorites,
    Locations,
    Network
}
