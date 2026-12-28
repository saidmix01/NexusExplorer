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

    public static string Get(string name, CultureInfo? culture)
        => s_resourceManager.GetString(name, culture ?? Culture ?? CultureInfo.CurrentUICulture) ?? name;

    public static string Format(string name, params object?[] args)
        => string.Format(CultureInfo.CurrentCulture, Get(name), args);

    public static string Format(string name, CultureInfo? culture, params object?[] args)
        => string.Format(culture ?? CultureInfo.CurrentCulture, Get(name, culture), args);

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

    public static string DuplicateTab => Get(nameof(DuplicateTab));
    public static string CloseTab => Get(nameof(CloseTab));
    public static string CloseOtherTabs => Get(nameof(CloseOtherTabs));
    public static string CloseAllTabs => Get(nameof(CloseAllTabs));
    public static string NewTabTooltip => Get(nameof(NewTabTooltip));
    public static string MinimizeWindow => Get(nameof(MinimizeWindow));
    public static string MaximizeWindow => Get(nameof(MaximizeWindow));
    public static string CloseWindow => Get(nameof(CloseWindow));
    public static string FileOperations => Get(nameof(FileOperations));
    public static string SearchTooltip => Get(nameof(SearchTooltip));
    public static string SearchA11y => Get(nameof(SearchA11y));
    public static string ViewAndLayout => Get(nameof(ViewAndLayout));
    public static string ViewLayoutTooltip => Get(nameof(ViewLayoutTooltip));
    public static string EditAddress => Get(nameof(EditAddress));
    public static string BackTooltip => Get(nameof(BackTooltip));
    public static string ForwardTooltip => Get(nameof(ForwardTooltip));
    public static string AddressBarA11y => Get(nameof(AddressBarA11y));
    public static string NavigationSidebarA11y => Get(nameof(NavigationSidebarA11y));
    public static string RenameGroup => Get(nameof(RenameGroup));
    public static string DeleteGroup => Get(nameof(DeleteGroup));
    public static string MoveUp => Get(nameof(MoveUp));
    public static string MoveDown => Get(nameof(MoveDown));
    public static string DualPane => Get(nameof(DualPane));
    public static string DualPaneTooltip => Get(nameof(DualPaneTooltip));
    public static string CutTooltip => Get(nameof(CutTooltip));
    public static string CopyTooltip => Get(nameof(CopyTooltip));
    public static string PasteTooltip => Get(nameof(PasteTooltip));
    public static string RenameTooltip => Get(nameof(RenameTooltip));
    public static string DeleteTooltip => Get(nameof(DeleteTooltip));
    public static string FileListDetailsA11y => Get(nameof(FileListDetailsA11y));
    public static string FileListIconA11y => Get(nameof(FileListIconA11y));
    public static string FileListCompactA11y => Get(nameof(FileListCompactA11y));
    public static string Created => Get(nameof(Created));
    public static string Contents => Get(nameof(Contents));
    public static string NoInlinePreview => Get(nameof(NoInlinePreview));
    public static string EmptyRecycleBinTooltip => Get(nameof(EmptyRecycleBinTooltip));
    public static string TerminalProcessRunning => Get(nameof(TerminalProcessRunning));
    public static string TerminalProcessRunningMsg => Get(nameof(TerminalProcessRunningMsg));
    public static string NameLabel => Get(nameof(NameLabel));
    public static string GroupNameLabel => Get(nameof(GroupNameLabel));
    public static string FileConflict => Get(nameof(FileConflict));
    public static string SourceLabel => Get(nameof(SourceLabel));
    public static string DestinationLabel => Get(nameof(DestinationLabel));
    public static string ApplyToAllConflicts => Get(nameof(ApplyToAllConflicts));
    public static string Skip => Get(nameof(Skip));
    public static string Replace => Get(nameof(Replace));
    public static string KeepBoth => Get(nameof(KeepBoth));
    public static string OperationInProgress => Get(nameof(OperationInProgress));
    public static string ContinueUsingNexus => Get(nameof(ContinueUsingNexus));
    public static string WaitForOperation => Get(nameof(WaitForOperation));
    public static string CancelAndExit => Get(nameof(CancelAndExit));
    public static string ConfirmDeletePermanentSingleFormat => Get(nameof(ConfirmDeletePermanentSingleFormat));
    public static string ConfirmDeletePermanentPluralFormat => Get(nameof(ConfirmDeletePermanentPluralFormat));
    public static string ConfirmDeleteRecycleSingleFormat => Get(nameof(ConfirmDeleteRecycleSingleFormat));
    public static string ConfirmDeleteRecyclePluralFormat => Get(nameof(ConfirmDeleteRecyclePluralFormat));
    public static string RecycleBinEmptied => Get(nameof(RecycleBinEmptied));
    public static string RecycleBinEmptyFailed => Get(nameof(RecycleBinEmptyFailed));
    public static string DefaultGlobalHotkeyDescFormat => Get(nameof(DefaultGlobalHotkeyDescFormat));
    public static string StartupTitle => Get(nameof(StartupTitle));
    public static string StartupDesc => Get(nameof(StartupDesc));
    public static string StartWithWindows => Get(nameof(StartWithWindows));
    public static string NotAvailableInStore => Get(nameof(NotAvailableInStore));
    public static string DefaultManagerTitle => Get(nameof(DefaultManagerTitle));
    public static string DefaultManagerDesc => Get(nameof(DefaultManagerDesc));
    public static string DefaultManagerStoreNote => Get(nameof(DefaultManagerStoreNote));
    public static string IsDefaultExplorerMsg => Get(nameof(IsDefaultExplorerMsg));
    public static string IsNotDefaultExplorerMsg => Get(nameof(IsNotDefaultExplorerMsg));
    public static string SetAsDefaultExplorer => Get(nameof(SetAsDefaultExplorer));
    public static string RestoreWindowsExplorer => Get(nameof(RestoreWindowsExplorer));
    public static string DefaultManagerTaskbarNote => Get(nameof(DefaultManagerTaskbarNote));
    public static string KeyboardShortcuts => Get(nameof(KeyboardShortcuts));
    public static string GlobalSection => Get(nameof(GlobalSection));
    public static string OpenNexusExplorer => Get(nameof(OpenNexusExplorer));
    public static string OpenNexusExplorerDesc => Get(nameof(OpenNexusExplorerDesc));
    public static string Change => Get(nameof(Change));
    public static string EnableGlobalShortcut => Get(nameof(EnableGlobalShortcut));
    public static string ResetToDefault => Get(nameof(ResetToDefault));
    public static string General => Get(nameof(General));
    public static string Security => Get(nameof(Security));
    public static string TypeLabel => Get(nameof(TypeLabel));
    public static string OpensWith => Get(nameof(OpensWith));
    public static string LocationLabel => Get(nameof(LocationLabel));
    public static string OwnerLabel => Get(nameof(OwnerLabel));
    public static string SizeOnDisk => Get(nameof(SizeOnDisk));
    public static string ContainsLabel => Get(nameof(ContainsLabel));
    public static string LastAccessed => Get(nameof(LastAccessed));
    public static string AttributesHeader => Get(nameof(AttributesHeader));
    public static string ReadOnly => Get(nameof(ReadOnly));
    public static string Hidden => Get(nameof(Hidden));
    public static string PermissionsHeader => Get(nameof(PermissionsHeader));
    public static string AccessHeader => Get(nameof(AccessHeader));
    public static string OpenLocation => Get(nameof(OpenLocation));
    public static string ApplyChanges => Get(nameof(ApplyChanges));
    public static string Apply => Get(nameof(Apply));
    public static string TerminalNew => Get(nameof(TerminalNew));
    public static string TerminalNewTooltip => Get(nameof(TerminalNewTooltip));
    public static string TerminalClear => Get(nameof(TerminalClear));
    public static string TerminalCloseTooltip => Get(nameof(TerminalCloseTooltip));
    public static string NoProjectDetected => Get(nameof(NoProjectDetected));
    public static string NoProjectDetectedDesc => Get(nameof(NoProjectDetectedDesc));
    public static string RunInTerminal => Get(nameof(RunInTerminal));
    public static string Run => Get(nameof(Run));

    // === Virtual paths & This PC ===
    public static string ColorFallbackFormat => Get(nameof(ColorFallbackFormat));
    public static string DevicesAndDrives => Get(nameof(DevicesAndDrives));
    public static string NetworkLocations => Get(nameof(NetworkLocations));

    // === Confirmations, Conflicts & Recycle Bin ===
    public static string ConfirmEmptyRecycleBin => Get(nameof(ConfirmEmptyRecycleBin));
    public static string NothingWasDeleted => Get(nameof(NothingWasDeleted));
    public static string PermanentlyDeletedSingle => Get(nameof(PermanentlyDeletedSingle));
    public static string PermanentlyDeletedPluralFormat => Get(nameof(PermanentlyDeletedPluralFormat));
    public static string NothingWasRestored => Get(nameof(NothingWasRestored));
    public static string RestoredSingle => Get(nameof(RestoredSingle));
    public static string RestoredPluralFormat => Get(nameof(RestoredPluralFormat));
    public static string DeletePartialErrorFormat => Get(nameof(DeletePartialErrorFormat));
    public static string DeleteCancelled => Get(nameof(DeleteCancelled));
    public static string ConflictFolderMessageFormat => Get(nameof(ConflictFolderMessageFormat));
    public static string ConflictFileMessageFormat => Get(nameof(ConflictFileMessageFormat));
    public static string FolderLabel => Get(nameof(FolderLabel));
    public static string CloseConfirmationRunningOp => Get(nameof(CloseConfirmationRunningOp));

    // === File Operations Status ===
    public static string ClipboardItemSingle => Get(nameof(ClipboardItemSingle));
    public static string ClipboardItemsPluralFormat => Get(nameof(ClipboardItemsPluralFormat));
    public static string PathsCopiedPluralFormat => Get(nameof(PathsCopiedPluralFormat));
    public static string ArchiveCreatedFormat => Get(nameof(ArchiveCreatedFormat));
    public static string NoZipSelectedForExtraction => Get(nameof(NoZipSelectedForExtraction));
    public static string ExtractedToFormat => Get(nameof(ExtractedToFormat));
    public static string CopiedSingleToFormat => Get(nameof(CopiedSingleToFormat));
    public static string CopiedPluralToFormat => Get(nameof(CopiedPluralToFormat));
    public static string MovedSingleToFormat => Get(nameof(MovedSingleToFormat));
    public static string MovedPluralToFormat => Get(nameof(MovedPluralToFormat));
    public static string CopyCancelled => Get(nameof(CopyCancelled));
    public static string MoveCancelled => Get(nameof(MoveCancelled));
    public static string CopyFailed => Get(nameof(CopyFailed));
    public static string MoveFailed => Get(nameof(MoveFailed));
    public static string UndoneSingle => Get(nameof(UndoneSingle));
    public static string UndonePluralFormat => Get(nameof(UndonePluralFormat));
    public static string RedoneSingle => Get(nameof(RedoneSingle));
    public static string RedonePluralFormat => Get(nameof(RedonePluralFormat));
    public static string DuplicatedSingle => Get(nameof(DuplicatedSingle));
    public static string DuplicatedPluralFormat => Get(nameof(DuplicatedPluralFormat));

    // === MainWindowViewModel Status & Errors ===
    public static string CannotOpenFileFormat => Get(nameof(CannotOpenFileFormat));
    public static string CannotOpenFormat => Get(nameof(CannotOpenFormat));
    public static string CannotOpenWithFormat => Get(nameof(CannotOpenWithFormat));
    public static string CannotShowInExplorerFormat => Get(nameof(CannotShowInExplorerFormat));
    public static string NotAvailableInVersion => Get(nameof(NotAvailableInVersion));
    public static string DefaultExplorerRegistered => Get(nameof(DefaultExplorerRegistered));
    public static string DefaultExplorerRegisterFailed => Get(nameof(DefaultExplorerRegisterFailed));
    public static string DefaultExplorerRestored => Get(nameof(DefaultExplorerRestored));
    public static string DefaultExplorerRestoreFailed => Get(nameof(DefaultExplorerRestoreFailed));
    public static string StartupNotAvailable => Get(nameof(StartupNotAvailable));
    public static string StartupChangeFailed => Get(nameof(StartupChangeFailed));
    public static string StartupEnabledStatus => Get(nameof(StartupEnabledStatus));
    public static string StartupDisabledStatus => Get(nameof(StartupDisabledStatus));
    public static string SentSingleToFormat => Get(nameof(SentSingleToFormat));
    public static string SentPluralToFormat => Get(nameof(SentPluralToFormat));
    public static string ProjectFolderMissing => Get(nameof(ProjectFolderMissing));
    public static string RunningCommandFormat => Get(nameof(RunningCommandFormat));
    public static string TargetFolderMissing => Get(nameof(TargetFolderMissing));
    public static string CannotOpenProfileFormat => Get(nameof(CannotOpenProfileFormat));
    public static string RecycleBinRestoreHint => Get(nameof(RecycleBinRestoreHint));
    public static string PinnedToQuickAccessFormat => Get(nameof(PinnedToQuickAccessFormat));
    public static string UnpinnedFromQuickAccessFormat => Get(nameof(UnpinnedFromQuickAccessFormat));
    public static string AccessDeniedFolderMessage => Get(nameof(AccessDeniedFolderMessage));
    public static string FolderNoLongerExistsFormat => Get(nameof(FolderNoLongerExistsFormat));
    public static string CannotReadFolderFormat => Get(nameof(CannotReadFolderFormat));
    public static string UnexpectedErrorFormat => Get(nameof(UnexpectedErrorFormat));
    public static string NoNetworkDrivesMapped => Get(nameof(NoNetworkDrivesMapped));
    public static string RecycleBinUnavailable => Get(nameof(RecycleBinUnavailable));

    // === Search & Sidebar ===
    public static string SearchResultsSingle => Get(nameof(SearchResultsSingle));
    public static string SearchResultsPluralFormat => Get(nameof(SearchResultsPluralFormat));
    public static string SearchResultsPendingSingle => Get(nameof(SearchResultsPendingSingle));
    public static string SearchResultsPendingPluralFormat => Get(nameof(SearchResultsPendingPluralFormat));
    public static string SearchScopeSuffix => Get(nameof(SearchScopeSuffix));
    public static string SearchFailedFormat => Get(nameof(SearchFailedFormat));
    public static string DeletedGroupFormat => Get(nameof(DeletedGroupFormat));
    public static string RenamedGroupFormat => Get(nameof(RenamedGroupFormat));
    public static string CreatedGroupFormat => Get(nameof(CreatedGroupFormat));
    public static string RemovedFromGroupFormat => Get(nameof(RemovedFromGroupFormat));
    public static string AddedToGroupFormat => Get(nameof(AddedToGroupFormat));
    public static string GroupNameEmptyError => Get(nameof(GroupNameEmptyError));
    public static string GroupNameDuplicateError => Get(nameof(GroupNameDuplicateError));

    // === Properties & Terminal ===
    public static string NotFoundFormat => Get(nameof(NotFoundFormat));
    public static string AccessDeniedMessage => Get(nameof(AccessDeniedMessage));
    public static string ErrorMessageFormat => Get(nameof(ErrorMessageFormat));
    public static string AccessDeniedAttributes => Get(nameof(AccessDeniedAttributes));
    public static string TerminalInputFailedFormat => Get(nameof(TerminalInputFailedFormat));
    public static string TerminalSyncFailedFormat => Get(nameof(TerminalSyncFailedFormat));
    public static string TerminalUnsupportedPlatform => Get(nameof(TerminalUnsupportedPlatform));
    public static string TerminalNoSupportedShell => Get(nameof(TerminalNoSupportedShell));
    public static string PreviewFailedFormat => Get(nameof(PreviewFailedFormat));

    // === Toast Notifications ===
    public static string ToastMovedToRecycleBinSingle => Get(nameof(ToastMovedToRecycleBinSingle));
    public static string ToastMovedToRecycleBinPluralFormat => Get(nameof(ToastMovedToRecycleBinPluralFormat));
    public static string ToastDeletedPermanentlySingle => Get(nameof(ToastDeletedPermanentlySingle));
    public static string ToastDeletedPermanentlyPluralFormat => Get(nameof(ToastDeletedPermanentlyPluralFormat));
    public static string ToastCopiedSingle => Get(nameof(ToastCopiedSingle));
    public static string ToastCopiedPluralFormat => Get(nameof(ToastCopiedPluralFormat));
    public static string ToastMovedSingle => Get(nameof(ToastMovedSingle));
    public static string ToastMovedPluralFormat => Get(nameof(ToastMovedPluralFormat));
    public static string ToastRenamedToFormat => Get(nameof(ToastRenamedToFormat));
    public static string ToastCreatedFolderFormat => Get(nameof(ToastCreatedFolderFormat));
    public static string ToastCreatedFileFormat => Get(nameof(ToastCreatedFileFormat));

    // === Recent Folders & Home ===
    public static string SettingsRecentFoldersTitle => Get(nameof(SettingsRecentFoldersTitle));
    public static string TrackRecentFolders => Get(nameof(TrackRecentFolders));
    public static string ClearRecentFolders => Get(nameof(ClearRecentFolders));
    public static string RecentFoldersCleared => Get(nameof(RecentFoldersCleared));
    public static string HomeSectionPinned => Get(nameof(HomeSectionPinned));
    public static string HomeSectionRecent => Get(nameof(HomeSectionRecent));
    public static string HomeSectionDrives => Get(nameof(HomeSectionDrives));
    public static string HomeRecentEmptyHint => Get(nameof(HomeRecentEmptyHint));
    public static string HomeRemoveFromRecent => Get(nameof(HomeRemoveFromRecent));
    public static string TimeJustNow => Get(nameof(TimeJustNow));
    public static string TimeMinutesAgoFormat => Get(nameof(TimeMinutesAgoFormat));
    public static string TimeHoursAgoFormat => Get(nameof(TimeHoursAgoFormat));
    public static string TimeYesterday => Get(nameof(TimeYesterday));
    public static string TimeDaysAgoFormat => Get(nameof(TimeDaysAgoFormat));
    public static string SettingsNewTabTitle => Get(nameof(SettingsNewTabTitle));
    public static string NewTabOpenHome => Get(nameof(NewTabOpenHome));
    public static string NewTabOpenPersonalFolder => Get(nameof(NewTabOpenPersonalFolder));

    // === Command Palette ===
    public static string CommandPalettePlaceholder => Get(nameof(CommandPalettePlaceholder));
    public static string CommandPaletteNoResults => Get(nameof(CommandPaletteNoResults));
    public static string CategoryFiles => Get(nameof(CategoryFiles));
    public static string CategoryView => Get(nameof(CategoryView));
    public static string CategoryNavigation => Get(nameof(CategoryNavigation));
    public static string CategoryAppearance => Get(nameof(CategoryAppearance));
    public static string CategoryFolders => Get(nameof(CategoryFolders));
    public static string GoToHome => Get(nameof(GoToHome));
    public static string CommandOpenPathFormat => Get(nameof(CommandOpenPathFormat));

    // === Empty States ===
    public static string EmptyRecycleBinMessage => Get(nameof(EmptyRecycleBinMessage));
    public static string EmptyHiddenSingle => Get(nameof(EmptyHiddenSingle));
    public static string EmptyHiddenPluralFormat => Get(nameof(EmptyHiddenPluralFormat));
    public static string ShowHiddenFilesButton => Get(nameof(ShowHiddenFilesButton));

    // === Row Density ===
    public static string SettingsRowDensityTitle => Get(nameof(SettingsRowDensityTitle));
    public static string RowDensityCompact => Get(nameof(RowDensityCompact));
    public static string RowDensityNormal => Get(nameof(RowDensityNormal));
    public static string RowDensitySpacious => Get(nameof(RowDensitySpacious));
    public static string AttributeApplyFailedSingleFormat => Get(nameof(AttributeApplyFailedSingleFormat));
    public static string AttributeApplyFailedPluralFormat => Get(nameof(AttributeApplyFailedPluralFormat));
    public static string SizeSkippedFoldersSingle => Get(nameof(SizeSkippedFoldersSingle));
    public static string SizeSkippedFoldersPluralFormat => Get(nameof(SizeSkippedFoldersPluralFormat));
    public static string SizeSkippedFilesSingle => Get(nameof(SizeSkippedFilesSingle));
    public static string SizeSkippedFilesPluralFormat => Get(nameof(SizeSkippedFilesPluralFormat));
    public static string SizeSkippedFoldersAndFilesFormat => Get(nameof(SizeSkippedFoldersAndFilesFormat));

    // === Properties Localization (B.1) ===
    public static string PropertiesTitleFormat => Get(nameof(PropertiesTitleFormat));
    public static string ItemsSelectedFormat => Get(nameof(ItemsSelectedFormat));
    public static string PropertiesItemsCountFormat => Get(nameof(PropertiesItemsCountFormat));
    public static string MultipleItems => Get(nameof(MultipleItems));
    public static string Calculating => Get(nameof(Calculating));
    public static string FileSingleCount => Get(nameof(FileSingleCount));
    public static string FilePluralCountFormat => Get(nameof(FilePluralCountFormat));
    public static string FolderSingleCount => Get(nameof(FolderSingleCount));
    public static string FolderPluralCountFormat => Get(nameof(FolderPluralCountFormat));
    public static string FileAndFolderCountsFormat => Get(nameof(FileAndFolderCountsFormat));
    public static string TotalCountsSuffixFormat => Get(nameof(TotalCountsSuffixFormat));
    public static string FileLabel => Get(nameof(FileLabel));
    public static string FileTypeWithExtFormat => Get(nameof(FileTypeWithExtFormat));
    public static string AccessAllow => Get(nameof(AccessAllow));
    public static string AccessDeny => Get(nameof(AccessDeny));
    public static string RightFullControl => Get(nameof(RightFullControl));
    public static string RightModify => Get(nameof(RightModify));
    public static string RightReadAndExecute => Get(nameof(RightReadAndExecute));
    public static string RightRead => Get(nameof(RightRead));
    public static string RightWrite => Get(nameof(RightWrite));
    public static string RightSpecial => Get(nameof(RightSpecial));
    public static string SecurityWindowsOnlyNote => Get(nameof(SecurityWindowsOnlyNote));
    public static string SecurityReadErrorFormat => Get(nameof(SecurityReadErrorFormat));
    public static string AttrSystem => Get(nameof(AttrSystem));
    public static string AttrArchive => Get(nameof(AttrArchive));
    public static string AttrCompressed => Get(nameof(AttrCompressed));
    public static string AttrEncrypted => Get(nameof(AttrEncrypted));
    public static string AttrReparsePoint => Get(nameof(AttrReparsePoint));
    public static string AttrNormal => Get(nameof(AttrNormal));
    public static string DetailGroupFile => Get(nameof(DetailGroupFile));
    public static string DetailGroupDescription => Get(nameof(DetailGroupDescription));
    public static string DetailGroupOrigin => Get(nameof(DetailGroupOrigin));
    public static string DetailGroupImage => Get(nameof(DetailGroupImage));
    public static string DetailGroupCamera => Get(nameof(DetailGroupCamera));
    public static string DetailGroupMedia => Get(nameof(DetailGroupMedia));
    public static string DetailGroupAudio => Get(nameof(DetailGroupAudio));
    public static string DetailName => Get(nameof(DetailName));
    public static string DetailItemType => Get(nameof(DetailItemType));
    public static string DetailFolderPath => Get(nameof(DetailFolderPath));
    public static string DetailSize => Get(nameof(DetailSize));
    public static string DetailDateCreated => Get(nameof(DetailDateCreated));
    public static string DetailDateModified => Get(nameof(DetailDateModified));
    public static string DetailDateAccessed => Get(nameof(DetailDateAccessed));
    public static string DetailAttributes => Get(nameof(DetailAttributes));
    public static string DetailOwner => Get(nameof(DetailOwner));
    public static string DetailTitle => Get(nameof(DetailTitle));
    public static string DetailSubject => Get(nameof(DetailSubject));
    public static string DetailTags => Get(nameof(DetailTags));
    public static string DetailComments => Get(nameof(DetailComments));
    public static string DetailAuthors => Get(nameof(DetailAuthors));
    public static string DetailDateTaken => Get(nameof(DetailDateTaken));
    public static string DetailDimensions => Get(nameof(DetailDimensions));
    public static string DetailWidth => Get(nameof(DetailWidth));
    public static string DetailHeight => Get(nameof(DetailHeight));
    public static string DetailBitDepth => Get(nameof(DetailBitDepth));
    public static string DetailCameraMaker => Get(nameof(DetailCameraMaker));
    public static string DetailCameraModel => Get(nameof(DetailCameraModel));
    public static string DetailLength => Get(nameof(DetailLength));
    public static string DetailFrameWidth => Get(nameof(DetailFrameWidth));
    public static string DetailFrameHeight => Get(nameof(DetailFrameHeight));
    public static string DetailTotalBitrate => Get(nameof(DetailTotalBitrate));
    public static string DetailArtist => Get(nameof(DetailArtist));
    public static string DetailAlbum => Get(nameof(DetailAlbum));
    public static string DetailGenre => Get(nameof(DetailGenre));
    public static string DetailFileVersion => Get(nameof(DetailFileVersion));
    public static string DetailProductName => Get(nameof(DetailProductName));
    public static string DetailProductVersion => Get(nameof(DetailProductVersion));
    public static string DetailCopyright => Get(nameof(DetailCopyright));
    public static string DateTodayWithTimeFormat => Get(nameof(DateTodayWithTimeFormat));
    public static string DateYesterdayWithTimeFormat => Get(nameof(DateYesterdayWithTimeFormat));
    public static string DateWithTimeFormat => Get(nameof(DateWithTimeFormat));
}
