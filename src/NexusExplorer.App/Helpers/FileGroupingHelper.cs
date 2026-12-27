using NexusExplorer.App.Resources;
using NexusExplorer.Core.Models;

namespace NexusExplorer.App.Helpers;

/// <summary>
/// Static helper for file grouping and filtering logic.
/// Extracted for testability.
/// </summary>
public static class FileGroupingHelper
{
    /// <summary>
    /// Gets the group name for an item based on its first character (Group by Name).
    /// Returns the uppercase first letter for letters, or "#" for non-letter characters.
    /// </summary>
    public static string GetNameGroup(FileSystemItem item)
    {
        if (string.IsNullOrEmpty(item.Name)) return "#";
        var firstChar = item.Name[0];
        if (char.IsLetter(firstChar))
            return char.ToUpperInvariant(firstChar).ToString();
        return "#";
    }

    /// <summary>
    /// Gets the group name for an item based on its size (Group by Size).
    /// Directories go to "Folders". Files are categorized: Empty, Small, Medium, Large, Huge.
    /// </summary>
    public static string GetSizeGroup(FileSystemItem item)
    {
        if (item.Type == FileSystemItemType.Directory) return "Folders";

        var size = item.Size ?? 0;
        if (size == 0) return "Empty";
        if (size <= 1L * 1024 * 1024) return "Small";              // 1 B - 1 MB
        if (size <= 100L * 1024 * 1024) return "Medium";           // > 1 MB - 100 MB
        if (size <= 1L * 1024 * 1024 * 1024) return "Large";      // > 100 MB - 1 GB
        return "Huge";                                              // > 1 GB
    }

    /// <summary>
    /// Filters out hidden files from the collection when showHidden is false.
    /// </summary>
    public static IEnumerable<FileSystemItem> FilterHidden(IEnumerable<FileSystemItem> items, bool showHidden)
    {
        if (showHidden) return items;
        return items.Where(i => !i.IsHidden);
    }

    private enum DateGroupKey { Today, Yesterday, EarlierThisWeek, LastWeek, EarlierThisMonth, Older, Unknown }
    private enum SizeGroupKey { Folders, Empty, Small, Medium, Large, Huge }
    private enum TypeGroupKey { Folders, Images, Documents, Code, Archives, Other }

    /// <summary>
    /// Applies grouping to a sorted list of items, inserting group header items.
    /// Ordering uses language-independent keys so localized labels never break sort order.
    /// </summary>
    public static IEnumerable<FileSystemItem> GroupItems(List<FileSystemItem> items, FileGroupMode mode)
    {
        if (mode == FileGroupMode.None) return items;

        IEnumerable<(string DisplayName, IEnumerable<FileSystemItem> Items)> orderedGroups = mode switch
        {
            FileGroupMode.Name => items
                .GroupBy(GetNameGroup)
                .OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase)
                .Select(g => (g.Key, (IEnumerable<FileSystemItem>)g)),

            FileGroupMode.DateModified => items
                .GroupBy(GetDateGroupKey)
                .OrderBy(g => (int)g.Key)
                .Select(g => (FormatDateGroup(g.Key), (IEnumerable<FileSystemItem>)g)),

            FileGroupMode.Type => items
                .GroupBy(GetTypeGroupKey)
                .OrderBy(g => FormatTypeGroup(g.Key), StringComparer.OrdinalIgnoreCase)
                .Select(g => (FormatTypeGroup(g.Key), (IEnumerable<FileSystemItem>)g)),

            FileGroupMode.Size => items
                .GroupBy(GetSizeGroupKey)
                .OrderBy(g => (int)g.Key)
                .Select(g => (FormatSizeGroup(g.Key), (IEnumerable<FileSystemItem>)g)),

            FileGroupMode.Color => items
                .GroupBy(GetColorGroup)
                .OrderBy(g => g.Key is null ? 1 : 0)
                .ThenBy(g => g.Key ?? string.Empty, StringComparer.OrdinalIgnoreCase)
                .Select(g => (g.Key ?? NoColorGroup, (IEnumerable<FileSystemItem>)g)),

            _ => []
        };

        var grouped = new List<FileSystemItem>();
        foreach (var (displayName, groupItems) in orderedGroups)
        {
            grouped.Add(new FileSystemItem
            {
                IsGroupHeader = true,
                GroupName = displayName,
                Name = displayName,
                Path = "",
                Type = FileSystemItemType.File
            });
            grouped.AddRange(groupItems);
        }

        return grouped;
    }

    internal static string NoColorGroup => Strings.GroupNoColor;

    /// <summary>
    /// Group key for color grouping: the color hex for colored folders, or null for uncolored items.
    /// </summary>
    internal static string? GetColorGroup(FileSystemItem item)
    {
        return string.IsNullOrEmpty(item.FolderColor) ? null : item.FolderColor;
    }

    private static DateGroupKey GetDateGroupKey(FileSystemItem item)
    {
        if (item.LastModified is null) return DateGroupKey.Unknown;

        var date = item.LastModified.Value.Date;
        var today = DateTime.Today;
        var diff = today - date;

        if (diff.TotalDays == 0) return DateGroupKey.Today;
        if (diff.TotalDays == 1) return DateGroupKey.Yesterday;
        if (diff.TotalDays < (int)today.DayOfWeek) return DateGroupKey.EarlierThisWeek;
        if (diff.TotalDays < (int)today.DayOfWeek + 7) return DateGroupKey.LastWeek;
        if (date.Month == today.Month && date.Year == today.Year) return DateGroupKey.EarlierThisMonth;

        return DateGroupKey.Older;
    }

    private static string FormatDateGroup(DateGroupKey key) => key switch
    {
        DateGroupKey.Today => Strings.GroupToday,
        DateGroupKey.Yesterday => Strings.GroupYesterday,
        DateGroupKey.EarlierThisWeek => Strings.GroupEarlierThisWeek,
        DateGroupKey.LastWeek => Strings.GroupLastWeek,
        DateGroupKey.EarlierThisMonth => Strings.GroupEarlierThisMonth,
        DateGroupKey.Older => Strings.GroupOlder,
        _ => Strings.GroupUnknown
    };

    private static SizeGroupKey GetSizeGroupKey(FileSystemItem item)
    {
        if (item.Type == FileSystemItemType.Directory) return SizeGroupKey.Folders;

        var size = item.Size ?? 0;
        if (size == 0) return SizeGroupKey.Empty;
        if (size <= 1L * 1024 * 1024) return SizeGroupKey.Small;
        if (size <= 100L * 1024 * 1024) return SizeGroupKey.Medium;
        if (size <= 1L * 1024 * 1024 * 1024) return SizeGroupKey.Large;
        return SizeGroupKey.Huge;
    }

    private static string FormatSizeGroup(SizeGroupKey key) => key switch
    {
        SizeGroupKey.Folders => Strings.GroupFolders,
        SizeGroupKey.Empty => Strings.GroupEmpty,
        SizeGroupKey.Small => Strings.GroupSmall,
        SizeGroupKey.Medium => Strings.GroupMedium,
        SizeGroupKey.Large => Strings.GroupLarge,
        _ => Strings.GroupHuge
    };

    private static TypeGroupKey GetTypeGroupKey(FileSystemItem item)
    {
        if (item.Type == FileSystemItemType.Directory) return TypeGroupKey.Folders;

        var ext = item.Extension?.ToLowerInvariant() ?? "";
        if (new[] { ".png", ".jpg", ".jpeg", ".gif", ".bmp", ".webp", ".svg" }.Contains(ext)) return TypeGroupKey.Images;
        if (new[] { ".txt", ".md", ".pdf", ".doc", ".docx", ".xls", ".xlsx" }.Contains(ext)) return TypeGroupKey.Documents;
        if (new[] { ".cs", ".js", ".ts", ".html", ".css", ".json", ".xml", ".cpp", ".h" }.Contains(ext)) return TypeGroupKey.Code;
        if (new[] { ".zip", ".rar", ".7z", ".tar", ".gz" }.Contains(ext)) return TypeGroupKey.Archives;

        return TypeGroupKey.Other;
    }

    private static string FormatTypeGroup(TypeGroupKey key) => key switch
    {
        TypeGroupKey.Folders => Strings.GroupFolders,
        TypeGroupKey.Images => Strings.GroupImages,
        TypeGroupKey.Documents => Strings.GroupDocuments,
        TypeGroupKey.Code => Strings.GroupCode,
        TypeGroupKey.Archives => Strings.GroupArchives,
        _ => Strings.GroupOther
    };

    internal static string GetDateGroup(FileSystemItem item) => FormatDateGroup(GetDateGroupKey(item));

    internal static string GetTypeGroup(FileSystemItem item) => FormatTypeGroup(GetTypeGroupKey(item));
}
