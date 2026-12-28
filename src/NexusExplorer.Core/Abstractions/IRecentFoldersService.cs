namespace NexusExplorer.Core.Abstractions;

/// <summary>
/// Represents a recently visited filesystem folder.
/// </summary>
public sealed class RecentFolderEntry
{
    public required string Path { get; init; }
    public DateTime LastOpenedUtc { get; set; }
    public int VisitCount { get; set; }
}

/// <summary>
/// Tracks recently visited folders in <c>recent.json</c> for the Home page.
/// </summary>
public interface IRecentFoldersService
{
    /// <summary>
    /// Whether visits are currently recorded.
    /// </summary>
    bool IsEnabled { get; set; }

    /// <summary>
    /// Returns the most recent folders (up to <paramref name="maxCount"/>), newest first.
    /// </summary>
    Task<IReadOnlyList<RecentFolderEntry>> GetRecentAsync(int maxCount = 12, CancellationToken ct = default);

    /// <summary>
    /// Records a visit to <paramref name="path"/> if tracking is enabled and the path is eligible.
    /// </summary>
    Task RecordVisitAsync(string path, CancellationToken ct = default);

    /// <summary>
    /// Removes a specific folder from the recent list.
    /// </summary>
    Task RemoveAsync(string path, CancellationToken ct = default);

    /// <summary>
    /// Clears all recorded recent folders.
    /// </summary>
    Task ClearAsync(CancellationToken ct = default);

    /// <summary>
    /// Checks in the background whether <paramref name="path"/> exists, bounded by <paramref name="timeout"/>
    /// (default 800 ms) so disconnected network drives never stall the UI.
    /// </summary>
    Task<bool> CheckExistsAsync(string path, TimeSpan? timeout = null, CancellationToken ct = default);

    /// <summary>
    /// Fired when the recent folders list changes.
    /// </summary>
    event EventHandler? RecentChanged;
}
