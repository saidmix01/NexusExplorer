using System.Globalization;
using System.Resources;

namespace NexusExplorer.App.Resources;

/// <summary>
/// Strongly-typed localization facade backed by <c>Strings.resx</c> and <c>Strings.es.resx</c>.
/// </summary>
public static class Strings
{
    private static readonly ResourceManager s_resourceManager =
        new("NexusExplorer.App.Resources.Strings", typeof(Strings).Assembly);

    public static ResourceManager ResourceManager => s_resourceManager;

    public static CultureInfo? Culture { get; set; } = CultureInfo.GetCultureInfo("en-US");

    public static string Get(string name)
        => s_resourceManager.GetString(name, Culture ?? CultureInfo.CurrentUICulture) ?? name;

    public static string Format(string name, params object?[] args)
        => string.Format(CultureInfo.CurrentCulture, Get(name), args);

    // === Window / Tray / Navigation ===
    public static string AppName => Get(nameof(AppName));
    public static string Close => Get(nameof(Close));
    public static string Minimize => Get(nameof(Minimize));
    public static string Maximize => Get(nameof(Maximize));
    public static string NewTab => Get(nameof(NewTab));
    public static string Back => Get(nameof(Back));
    public static string Forward => Get(nameof(Forward));
    public static string GoUp => Get(nameof(GoUp));
    public static string Refresh => Get(nameof(Refresh));
    public static string Search => Get(nameof(Search));
    public static string SearchPlaceholder => Get(nameof(SearchPlaceholder));
    public static string Settings => Get(nameof(Settings));
    public static string ShowNexusExplorer => Get(nameof(ShowNexusExplorer));
    public static string Exit => Get(nameof(Exit));
    public static string RunningInBackground => Get(nameof(RunningInBackground));

    // === Action Bar ===
    public static string ActionNew => Get(nameof(ActionNew));
    public static string ActionSort => Get(nameof(ActionSort));
    public static string ActionView => Get(nameof(ActionView));
    public static string ActionRestore => Get(nameof(ActionRestore));
    public static string ActionEmptyRecycleBin => Get(nameof(ActionEmptyRecycleBin));
    public static string ActionMore => Get(nameof(ActionMore));

    // === Views / Preview ===
    public static string FilesView => Get(nameof(FilesView));
    public static string ProjectView => Get(nameof(ProjectView));
    public static string Icons => Get(nameof(Icons));
    public static string Details => Get(nameof(Details));
    public static string List => Get(nameof(List));
    public static string SmallIcons => Get(nameof(SmallIcons));
    public static string MediumIcons => Get(nameof(MediumIcons));
    public static string LargeIcons => Get(nameof(LargeIcons));
    public static string ExtraLargeIcons => Get(nameof(ExtraLargeIcons));
    public static string SplitTerminal => Get(nameof(SplitTerminal));
    public static string Terminal => Get(nameof(Terminal));
    public static string ShowHiddenFiles => Get(nameof(ShowHiddenFiles));
    public static string ShowItemInfo => Get(nameof(ShowItemInfo));
    public static string ShowHidePreview => Get(nameof(ShowHidePreview));
    public static string Preview => Get(nameof(Preview));
    public static string SelectFileToPreview => Get(nameof(SelectFileToPreview));

    // === Context Menu & File Operations ===
    public static string Open => Get(nameof(Open));
    public static string OpenWith => Get(nameof(OpenWith));
    public static string OpenWithEditor => Get(nameof(OpenWithEditor));
    public static string OpenInNewTab => Get(nameof(OpenInNewTab));
    public static string OpenInTerminal => Get(nameof(OpenInTerminal));
    public static string OpenInOtherTerminal => Get(nameof(OpenInOtherTerminal));
    public static string Project => Get(nameof(Project));
    public static string Cut => Get(nameof(Cut));
    public static string Copy => Get(nameof(Copy));
    public static string CopyPath => Get(nameof(CopyPath));
    public static string CopyAddress => Get(nameof(CopyAddress));
    public static string Paste => Get(nameof(Paste));
    public static string Rename => Get(nameof(Rename));
    public static string Duplicate => Get(nameof(Duplicate));
    public static string Delete => Get(nameof(Delete));
    public static string PermanentlyDelete => Get(nameof(PermanentlyDelete));
    public static string MoreOptions => Get(nameof(MoreOptions));
    public static string CompressArchive => Get(nameof(CompressArchive));
    public static string Compress => Get(nameof(Compress));
    public static string ExtractHere => Get(nameof(ExtractHere));
    public static string OpenWithWinRar => Get(nameof(OpenWithWinRar));
    public static string ExtractHereWinRar => Get(nameof(ExtractHereWinRar));
    public static string ExtractToFolderWinRar => Get(nameof(ExtractToFolderWinRar));
    public static string AddToArchiveWinRar => Get(nameof(AddToArchiveWinRar));
    public static string MoveCopy => Get(nameof(MoveCopy));
    public static string MoveTo => Get(nameof(MoveTo));
    public static string CopyTo => Get(nameof(CopyTo));
    public static string FolderColor => Get(nameof(FolderColor));
    public static string AddPin => Get(nameof(AddPin));
    public static string PinToQuickAccess => Get(nameof(PinToQuickAccess));
    public static string AddToSidebarGroup => Get(nameof(AddToSidebarGroup));
    public static string ShowInExplorer => Get(nameof(ShowInExplorer));
    public static string Properties => Get(nameof(Properties));
    public static string Undo => Get(nameof(Undo));

    // === Details Columns ===
    public static string ColName => Get(nameof(ColName));
    public static string ColModified => Get(nameof(ColModified));
    public static string ColSize => Get(nameof(ColSize));
    public static string ColColor => Get(nameof(ColColor));
    public static string ShowColorColumn => Get(nameof(ShowColorColumn));

    // === Sort / Group ===
    public static string SortBy => Get(nameof(SortBy));
    public static string SortName => Get(nameof(SortName));
    public static string SortDateModified => Get(nameof(SortDateModified));
    public static string SortSize => Get(nameof(SortSize));
    public static string SortType => Get(nameof(SortType));
    public static string SortColor => Get(nameof(SortColor));
    public static string Ascending => Get(nameof(Ascending));
    public static string Descending => Get(nameof(Descending));
    public static string GroupBy => Get(nameof(GroupBy));
    public static string GroupNone => Get(nameof(GroupNone));

    // === Dialogs ===
    public static string NewFolder => Get(nameof(NewFolder));
    public static string NewFile => Get(nameof(NewFile));
    public static string NewGroup => Get(nameof(NewGroup));
    public static string Cancel => Get(nameof(Cancel));
    public static string Create => Get(nameof(Create));
    public static string ConfirmDelete => Get(nameof(ConfirmDelete));

    // === Sidebar ===
    public static string SidebarFavorites => Get(nameof(SidebarFavorites));
    public static string SidebarLocations => Get(nameof(SidebarLocations));
    public static string SidebarNetwork => Get(nameof(SidebarNetwork));
    public static string SidebarColors => Get(nameof(SidebarColors));
    public static string LocHome => Get(nameof(LocHome));
    public static string LocDesktop => Get(nameof(LocDesktop));
    public static string LocDocuments => Get(nameof(LocDocuments));
    public static string LocDownloads => Get(nameof(LocDownloads));
    public static string LocPictures => Get(nameof(LocPictures));
    public static string LocVideos => Get(nameof(LocVideos));
    public static string LocMusic => Get(nameof(LocMusic));
    public static string LocThisPC => Get(nameof(LocThisPC));
    public static string LocRecycleBin => Get(nameof(LocRecycleBin));
    public static string LocNetwork => Get(nameof(LocNetwork));

    // === File Grouping ===
    public static string GroupToday => Get(nameof(GroupToday));
    public static string GroupYesterday => Get(nameof(GroupYesterday));
    public static string GroupEarlierThisWeek => Get(nameof(GroupEarlierThisWeek));
    public static string GroupLastWeek => Get(nameof(GroupLastWeek));
    public static string GroupEarlierThisMonth => Get(nameof(GroupEarlierThisMonth));
    public static string GroupOlder => Get(nameof(GroupOlder));
    public static string GroupUnknown => Get(nameof(GroupUnknown));
    public static string GroupFolders => Get(nameof(GroupFolders));
    public static string GroupEmpty => Get(nameof(GroupEmpty));
    public static string GroupSmall => Get(nameof(GroupSmall));
    public static string GroupMedium => Get(nameof(GroupMedium));
    public static string GroupLarge => Get(nameof(GroupLarge));
    public static string GroupHuge => Get(nameof(GroupHuge));
    public static string GroupImages => Get(nameof(GroupImages));
    public static string GroupDocuments => Get(nameof(GroupDocuments));
    public static string GroupCode => Get(nameof(GroupCode));
    public static string GroupArchives => Get(nameof(GroupArchives));
    public static string GroupOther => Get(nameof(GroupOther));
    public static string GroupNoColor => Get(nameof(GroupNoColor));

    // === Status Bar & Errors ===
    public static string Ready => Get(nameof(Ready));
    public static string Loading => Get(nameof(Loading));
    public static string FolderIsEmpty => Get(nameof(FolderIsEmpty));
    public static string ItemSingular => Get(nameof(ItemSingular));
    public static string ItemsPluralFormat => Get(nameof(ItemsPluralFormat));
    public static string SelectedFormat => Get(nameof(SelectedFormat));
    public static string SelectedWithSizeFormat => Get(nameof(SelectedWithSizeFormat));
    public static string SearchingStatus => Get(nameof(SearchingStatus));
    public static string NoItemsFound => Get(nameof(NoItemsFound));
    public static string PathCopied => Get(nameof(PathCopied));
    public static string ClipboardCleared => Get(nameof(ClipboardCleared));
    public static string ClipboardItemsFormat => Get(nameof(ClipboardItemsFormat));
    public static string AccessDenied => Get(nameof(AccessDenied));
    public static string FolderNotFound => Get(nameof(FolderNotFound));
    public static string ErrorGeneric => Get(nameof(ErrorGeneric));
    public static string PathNotFoundFormat => Get(nameof(PathNotFoundFormat));

    // === Settings ===
    public static string SettingsAppearance => Get(nameof(SettingsAppearance));
    public static string SettingsDefaultManager => Get(nameof(SettingsDefaultManager));
    public static string SettingsShortcuts => Get(nameof(SettingsShortcuts));
    public static string SettingsTheme => Get(nameof(SettingsTheme));
    public static string SettingsThemeSubtitle => Get(nameof(SettingsThemeSubtitle));
    public static string ThemeSystem => Get(nameof(ThemeSystem));
    public static string ThemeSystemDesc => Get(nameof(ThemeSystemDesc));
    public static string ThemeLight => Get(nameof(ThemeLight));
    public static string ThemeLightDesc => Get(nameof(ThemeLightDesc));
    public static string ThemeDark => Get(nameof(ThemeDark));
    public static string ThemeDarkDesc => Get(nameof(ThemeDarkDesc));
    public static string SettingsAccentColor => Get(nameof(SettingsAccentColor));
    public static string SettingsAccentColorSubtitle => Get(nameof(SettingsAccentColorSubtitle));
    public static string AccentBlue => Get(nameof(AccentBlue));
    public static string AccentIndigo => Get(nameof(AccentIndigo));
    public static string AccentTeal => Get(nameof(AccentTeal));
    public static string AccentGreen => Get(nameof(AccentGreen));
    public static string AccentAmber => Get(nameof(AccentAmber));
    public static string AccentRose => Get(nameof(AccentRose));
    public static string SettingsLanguage => Get(nameof(SettingsLanguage));
    public static string SettingsLanguageSubtitle => Get(nameof(SettingsLanguageSubtitle));
    public static string LanguageSystem => Get(nameof(LanguageSystem));
    public static string LanguageEnglish => Get(nameof(LanguageEnglish));
    public static string LanguageSpanish => Get(nameof(LanguageSpanish));
    public static string LanguageRestartHint => Get(nameof(LanguageRestartHint));
    public static string HotkeyMinModifierError => Get(nameof(HotkeyMinModifierError));
    public static string QuickLookPrevious => Get(nameof(QuickLookPrevious));
    public static string QuickLookNext => Get(nameof(QuickLookNext));
    public static string QuickLookNoPreview => Get(nameof(QuickLookNoPreview));
    public static string DriveSpaceAvailableFormat => Get(nameof(DriveSpaceAvailableFormat));
    public static string UnpinFromQuickAccess => Get(nameof(UnpinFromQuickAccess));
    public static string RemoveFromGroup => Get(nameof(RemoveFromGroup));
}
