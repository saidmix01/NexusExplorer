using System.Globalization;
using System.Text;
using NexusExplorer.App.ViewModels;

namespace NexusExplorer.App.Helpers;

/// <summary>
/// Accent-insensitive, ranked search for Command Palette items.
/// </summary>
public static class CommandPaletteSearch
{
    public static string Normalize(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return string.Empty;

        var decomposed = text.Trim().Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decomposed.Length);
        foreach (var ch in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark)
                sb.Append(char.ToLowerInvariant(ch));
        }
        return sb.ToString().Normalize(NormalizationForm.FormC);
    }

    public static bool LooksLikeFilePath(string? query)
    {
        if (string.IsNullOrWhiteSpace(query))
            return false;

        var trimmed = query.Trim();
        if (trimmed.StartsWith(@"\\", StringComparison.Ordinal))
            return trimmed.Length > 2;

        return trimmed.Length >= 3
               && char.IsLetter(trimmed[0])
               && trimmed[1] == ':'
               && (trimmed[2] == '\\' || trimmed[2] == '/');
    }

    public static IReadOnlyList<CommandPaletteItem> FilterAndRank(
        IEnumerable<CommandPaletteItem> items,
        string? query,
        IReadOnlyList<string>? recentIds = null)
    {
        var available = items.Where(i => i.CheckCanExecute()).ToList();
        var recentRank = BuildRecentRank(recentIds);
        var normQuery = Normalize(query);

        if (string.IsNullOrEmpty(normQuery))
        {
            return available
                .OrderByDescending(i => recentRank.TryGetValue(i.Id, out var r) ? r : 0)
                .ThenByDescending(i => i.IsFolder ? 1 : 0)
                .ToList();
        }

        var scored = new List<(CommandPaletteItem Item, int Score)>();
        foreach (var item in available)
        {
            var score = ScoreItem(item, normQuery);
            if (score <= 0)
                continue;

            if (recentRank.TryGetValue(item.Id, out var boost))
                score += boost;

            scored.Add((item, score));
        }

        return scored
            .OrderByDescending(x => x.Score)
            .ThenBy(x => x.Item.Title.Length)
            .ThenBy(x => x.Item.Title, StringComparer.OrdinalIgnoreCase)
            .Select(x => x.Item)
            .ToList();
    }

    public static int ScoreItem(CommandPaletteItem item, string normQuery)
    {
        var normTitle = Normalize(item.Title);
        if (normTitle.StartsWith(normQuery, StringComparison.Ordinal))
            return 500;

        if (AnyWordStartsWith(normTitle, normQuery))
            return 400;

        if (normTitle.Contains(normQuery, StringComparison.Ordinal))
            return 300;

        var normKeywords = Normalize(item.Keywords);
        var normSubtitle = Normalize(item.Subtitle);
        if (normKeywords.StartsWith(normQuery, StringComparison.Ordinal) ||
            AnyWordStartsWith(normKeywords, normQuery) ||
            normSubtitle.StartsWith(normQuery, StringComparison.Ordinal) ||
            AnyWordStartsWith(normSubtitle, normQuery))
        {
            return 220;
        }

        if (normKeywords.Contains(normQuery, StringComparison.Ordinal) ||
            normSubtitle.Contains(normQuery, StringComparison.Ordinal))
        {
            return 160;
        }

        if (IsSubsequence(normQuery, normTitle))
            return 100;

        return 0;
    }

    private static Dictionary<string, int> BuildRecentRank(IReadOnlyList<string>? recentIds)
    {
        var map = new Dictionary<string, int>(StringComparer.Ordinal);
        if (recentIds is null || recentIds.Count == 0)
            return map;

        int maxBoost = Math.Min(recentIds.Count, 50);
        for (int i = 0; i < recentIds.Count && i < 50; i++)
            map.TryAdd(recentIds[i], maxBoost - i);
        return map;
    }

    private static bool AnyWordStartsWith(string text, string prefix)
    {
        var words = text.Split([' ', ':', '-', '_', '/', '\\'], StringSplitOptions.RemoveEmptyEntries);
        foreach (var word in words)
        {
            if (word.StartsWith(prefix, StringComparison.Ordinal))
                return true;
        }
        return false;
    }

    private static bool IsSubsequence(string query, string target)
    {
        if (query.Length > target.Length)
            return false;

        int qi = 0;
        for (int ti = 0; ti < target.Length && qi < query.Length; ti++)
        {
            if (target[ti] == query[qi])
                qi++;
        }
        return qi == query.Length;
    }
}
