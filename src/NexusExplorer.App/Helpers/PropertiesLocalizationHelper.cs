using System.Globalization;
using NexusExplorer.App.Resources;

namespace NexusExplorer.App.Helpers;

/// <summary>
/// Translates fixed service keys returned by <c>FilePropertiesService</c> and
/// <c>WindowsShellPropertyProvider</c> into the active UI language.
/// </summary>
public static class PropertiesLocalizationHelper
{
    public const string TypeExtPrefix = "type:ext:";
    public const string TypeFileKey = "type:file";
    public const string SecurityWindowsOnlyKey = "security:windows-only";
    public const string SecurityErrorPrefix = "security:error:";

    private static readonly Dictionary<string, Func<string>> DetailGroupMap = new(StringComparer.Ordinal)
    {
        ["File"] = () => Strings.DetailGroupFile,
        ["Description"] = () => Strings.DetailGroupDescription,
        ["Origin"] = () => Strings.DetailGroupOrigin,
        ["Image"] = () => Strings.DetailGroupImage,
        ["Camera"] = () => Strings.DetailGroupCamera,
        ["Media"] = () => Strings.DetailGroupMedia,
        ["Audio"] = () => Strings.DetailGroupAudio
    };

    private static readonly Dictionary<string, Func<string>> DetailPropMap = new(StringComparer.Ordinal)
    {
        ["Name"] = () => Strings.DetailName,
        ["Item type"] = () => Strings.DetailItemType,
        ["Folder path"] = () => Strings.DetailFolderPath,
        ["Size"] = () => Strings.DetailSize,
        ["Date created"] = () => Strings.DetailDateCreated,
        ["Date modified"] = () => Strings.DetailDateModified,
        ["Date accessed"] = () => Strings.DetailDateAccessed,
        ["Attributes"] = () => Strings.DetailAttributes,
        ["Owner"] = () => Strings.DetailOwner,
        ["Title"] = () => Strings.DetailTitle,
        ["Subject"] = () => Strings.DetailSubject,
        ["Tags"] = () => Strings.DetailTags,
        ["Comments"] = () => Strings.DetailComments,
        ["Authors"] = () => Strings.DetailAuthors,
        ["Date taken"] = () => Strings.DetailDateTaken,
        ["Dimensions"] = () => Strings.DetailDimensions,
        ["Width"] = () => Strings.DetailWidth,
        ["Height"] = () => Strings.DetailHeight,
        ["Bit depth"] = () => Strings.DetailBitDepth,
        ["Camera maker"] = () => Strings.DetailCameraMaker,
        ["Camera model"] = () => Strings.DetailCameraModel,
        ["Length"] = () => Strings.DetailLength,
        ["Frame width"] = () => Strings.DetailFrameWidth,
        ["Frame height"] = () => Strings.DetailFrameHeight,
        ["Total bitrate"] = () => Strings.DetailTotalBitrate,
        ["Artist"] = () => Strings.DetailArtist,
        ["Album"] = () => Strings.DetailAlbum,
        ["Genre"] = () => Strings.DetailGenre,
        ["File version"] = () => Strings.DetailFileVersion,
        ["Product name"] = () => Strings.DetailProductName,
        ["Product version"] = () => Strings.DetailProductVersion,
        ["Copyright"] = () => Strings.DetailCopyright
    };

    private static readonly Dictionary<string, Func<string>> RightMap = new(StringComparer.Ordinal)
    {
        ["Full control"] = () => Strings.RightFullControl,
        ["Modify"] = () => Strings.RightModify,
        ["Read & execute"] = () => Strings.RightReadAndExecute,
        ["Read"] = () => Strings.RightRead,
        ["Write"] = () => Strings.RightWrite,
        ["Special"] = () => Strings.RightSpecial
    };

    private static readonly Dictionary<string, Func<string>> AttrMap = new(StringComparer.Ordinal)
    {
        ["Read-only"] = () => Strings.ReadOnly,
        ["Hidden"] = () => Strings.Hidden,
        ["System"] = () => Strings.AttrSystem,
        ["Archive"] = () => Strings.AttrArchive,
        ["Compressed"] = () => Strings.AttrCompressed,
        ["Encrypted"] = () => Strings.AttrEncrypted,
        ["Reparse point"] = () => Strings.AttrReparsePoint,
        ["Normal"] = () => Strings.AttrNormal
    };

    public static string TranslateTypeDescription(string typeKey)
    {
        if (string.Equals(typeKey, "Folder", StringComparison.Ordinal))
            return Strings.FolderLabel;

        if (string.Equals(typeKey, TypeFileKey, StringComparison.Ordinal))
            return Strings.FileLabel;

        if (typeKey.StartsWith(TypeExtPrefix, StringComparison.Ordinal))
        {
            var ext = typeKey[TypeExtPrefix.Length..];
            return Strings.Format(nameof(Strings.FileTypeWithExtFormat), ext);
        }

        return typeKey;
    }

    public static string TranslateDetailGroupName(string key)
        => DetailGroupMap.TryGetValue(key, out var fn) ? fn() : key;

    public static string TranslateDetailPropertyName(string key)
        => DetailPropMap.TryGetValue(key, out var fn) ? fn() : key;

    public static string TranslateDetailPropertyValue(string key, string value)
    {
        if (string.Equals(key, "Item type", StringComparison.Ordinal))
            return TranslateTypeDescription(value);

        if (string.Equals(key, "Attributes", StringComparison.Ordinal))
        {
            var parts = value.Split(", ", StringSplitOptions.RemoveEmptyEntries);
            return string.Join(", ", parts.Select(p => AttrMap.TryGetValue(p, out var fn) ? fn() : p));
        }

        return value;
    }

    public static string? TranslateAccessType(string? accessType) => accessType switch
    {
        "Allow" => Strings.AccessAllow,
        "Deny" => Strings.AccessDeny,
        _ => accessType
    };

    public static string TranslatePermissions(string permissions)
    {
        var parts = permissions.Split(", ", StringSplitOptions.RemoveEmptyEntries);
        return string.Join(", ", parts.Select(p => RightMap.TryGetValue(p, out var fn) ? fn() : p));
    }

    public static string? TranslateSecurityNote(string? note)
    {
        if (string.IsNullOrEmpty(note)) return note;
        if (string.Equals(note, SecurityWindowsOnlyKey, StringComparison.Ordinal))
            return Strings.SecurityWindowsOnlyNote;
        if (note.StartsWith(SecurityErrorPrefix, StringComparison.Ordinal))
            return Strings.Format(nameof(Strings.SecurityReadErrorFormat), note[SecurityErrorPrefix.Length..]);
        return note;
    }

    public static string FormatFriendlyDate(DateTime? date, DateTime? nowLocal = null, CultureInfo? culture = null)
    {
        if (date is null) return "";
        var effectiveCulture = culture ?? Strings.Culture ?? CultureInfo.CurrentCulture;
        var local = date.Value.Kind == DateTimeKind.Utc ? date.Value.ToLocalTime() : date.Value;
        var today = (nowLocal ?? DateTime.Now).Date;
        var timePart = local.ToString("t", effectiveCulture);

        if (local.Date == today)
            return Strings.Format(nameof(Strings.DateTodayWithTimeFormat), effectiveCulture, timePart);
        if (local.Date == today.AddDays(-1))
            return Strings.Format(nameof(Strings.DateYesterdayWithTimeFormat), effectiveCulture, timePart);

        var datePart = local.ToString("d MMM yyyy", effectiveCulture);
        return Strings.Format(nameof(Strings.DateWithTimeFormat), effectiveCulture, datePart, timePart);
    }

    public static string FormatFullDateTooltip(DateTime? date, CultureInfo? culture = null)
    {
        if (date is null) return "";
        var effectiveCulture = culture ?? Strings.Culture ?? CultureInfo.CurrentCulture;
        var local = date.Value.Kind == DateTimeKind.Utc ? date.Value.ToLocalTime() : date.Value;
        return local.ToString("G", effectiveCulture);
    }
}
