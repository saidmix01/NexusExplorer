using System.Globalization;
using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NexusExplorer.Core.Abstractions;
using NexusExplorer.Core.Models;

namespace NexusExplorer.App.ViewModels;

/// <summary>
/// ViewModel for the Properties dialog. Supports single file, single folder, and multi-selection.
/// </summary>
public partial class PropertiesViewModel : ObservableObject
{
    private readonly IFilePropertiesService _propertiesService;
    private readonly IReadOnlyList<FileSystemItem> _items;
    private CancellationTokenSource? _sizeCts;

    // --- Display properties ---

    [ObservableProperty]
    private string _title = "Properties";

    /// <summary>Selected section in the properties window: 0=General, 1=Details, 2=Security.</summary>
    [ObservableProperty]
    private int _selectedTabIndex;

    [ObservableProperty]
    private string _itemName = "";

    [ObservableProperty]
    private string _typeDescription = "";

    [ObservableProperty]
    private string _location = "";

    [ObservableProperty]
    private string _sizeText = "";

    [ObservableProperty]
    private string _containsText = "";

    [ObservableProperty]
    private string _createdText = "";

    [ObservableProperty]
    private string _modifiedText = "";

    [ObservableProperty]
    private string _accessedText = "";

    [ObservableProperty]
    private string _createdTooltip = "";

    [ObservableProperty]
    private string _modifiedTooltip = "";

    [ObservableProperty]
    private string _accessedTooltip = "";

    [ObservableProperty]
    private bool _isReadOnly;

    [ObservableProperty]
    private bool _isHidden;

    [ObservableProperty]
    private bool? _readOnlyCheckState = false;

    [ObservableProperty]
    private bool? _hiddenCheckState = false;

    public bool ShowReadOnlyAttribute => _items.Any(i => i.Type != FileSystemItemType.Directory);

    [ObservableProperty]
    private bool _isSingleItem;

    [ObservableProperty]
    private bool _isDirectory;

    [ObservableProperty]
    private bool _isMultipleItems;

    [ObservableProperty]
    private bool _isCalculatingSize;

    [ObservableProperty]
    private bool _hasError;

    [ObservableProperty]
    private string _errorMessage = "";

    [ObservableProperty]
    private bool _attributesChanged;

    // --- General tab (extra) ---
    [ObservableProperty]
    private string _sizeOnDiskText = "";

    [ObservableProperty]
    private string _sizeWarningText = "";

    [ObservableProperty]
    private string _ownerText = "";

    [ObservableProperty]
    private string _opensWithText = "";

    [ObservableProperty]
    private bool _isSystem;

    // --- Details tab ---
    public ObservableCollection<DetailGroupViewModel> DetailGroups { get; } = [];

    [ObservableProperty]
    private bool _isLoadingDetails;

    [ObservableProperty]
    private bool _isPathCopied;

    private CancellationTokenSource? _copyFeedbackCts;

    public FileSystemItem? PrimaryItem => _items.Count == 1 ? _items[0] : null;

    public string HeaderSubtitle
    {
        get
        {
            if (string.IsNullOrWhiteSpace(TypeDescription)) return SizeText;
            if (string.IsNullOrWhiteSpace(SizeText)) return TypeDescription;
            return $"{TypeDescription} \u00B7 {SizeText}";
        }
    }

    public string OwnerShortText
    {
        get
        {
            if (string.IsNullOrEmpty(OwnerText)) return "";
            var idx = OwnerText.LastIndexOf('\\');
            return idx >= 0 && idx + 1 < OwnerText.Length ? OwnerText[(idx + 1)..] : OwnerText;
        }
    }

    partial void OnTypeDescriptionChanged(string value) => OnPropertyChanged(nameof(HeaderSubtitle));
    partial void OnSizeTextChanged(string value) => OnPropertyChanged(nameof(HeaderSubtitle));
    partial void OnOwnerTextChanged(string value) => OnPropertyChanged(nameof(OwnerShortText));

    public ObservableCollection<SecurityDisplayEntry> SecurityDisplayEntries { get; } = [];
    public ObservableCollection<SecurityEntry> SecurityEntries { get; } = [];

    [ObservableProperty]
    private string _securityOwnerText = "";

    [ObservableProperty]
    private string? _securityNote;

    [ObservableProperty]
    private bool _isLoadingSecurity;

    /// <summary>
    /// Fired when attributes have been applied and the Explorer should refresh.
    /// </summary>
    public event Action? AttributesApplied;

    /// <summary>
    /// Fired to request closing the dialog.
    /// </summary>
    public event Action? CloseRequested;

    public bool CanOpenLocation => IsSingleItem && GetParentLocation(_items[0].Path) is not null;

    public static string? GetParentLocation(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return null;

        var root = Path.GetPathRoot(path);
        var trimmed = path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (!string.IsNullOrEmpty(root) &&
            string.Equals(root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar), trimmed, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var parent = Path.GetDirectoryName(trimmed);
        return string.IsNullOrEmpty(parent) ? null : parent;
    }

    public PropertiesViewModel(IFilePropertiesService propertiesService, IReadOnlyList<FileSystemItem> items)
    {
        _propertiesService = propertiesService;
        _items = items;

        if (items.Count == 1)
        {
            IsSingleItem = true;
            IsMultipleItems = false;
        }
        else
        {
            IsSingleItem = false;
            IsMultipleItems = true;
        }
    }

    /// <summary>
    /// Loads properties asynchronously. Call after the dialog is shown.
    /// </summary>
    public async Task LoadAsync()
    {
        if (_items.Count == 0) return;

        _sizeCts?.Cancel();
        _sizeCts = new CancellationTokenSource();
        var ct = _sizeCts.Token;

        try
        {
            if (_items.Count == 1)
                await LoadSingleItemAsync(_items[0], ct);
            else
                await LoadMultipleItemsAsync(ct);
        }
        catch (OperationCanceledException)
        {
            // Dialog closed during loading
        }
        catch (FileNotFoundException ex)
        {
            HasError = true;
            ErrorMessage = Resources.Strings.Format(nameof(Resources.Strings.NotFoundFormat), ex.FileName);
        }
        catch (UnauthorizedAccessException)
        {
            HasError = true;
            ErrorMessage = Resources.Strings.AccessDeniedMessage;
        }
        catch (Exception ex)
        {
            HasError = true;
            ErrorMessage = Resources.Strings.Format(nameof(Resources.Strings.ErrorMessageFormat), ex.Message);
        }
    }

    private async Task LoadSingleItemAsync(FileSystemItem item, CancellationToken ct)
    {
        var props = await _propertiesService.GetPropertiesAsync(item.Path, ct);

        ItemName = props.Name;
        Title = Resources.Strings.Format(nameof(Resources.Strings.PropertiesTitleFormat), props.Name);
        TypeDescription = Helpers.PropertiesLocalizationHelper.TranslateTypeDescription(props.TypeDescription);
        Location = props.DirectoryPath;
        IsDirectory = props.IsDirectory;
        _isLoadingAttributes = true;
        try
        {
            _initialReadOnlyState = props.IsReadOnly;
            _initialHiddenState = props.IsHidden;
            IsReadOnly = props.IsReadOnly;
            IsHidden = props.IsHidden;
            ReadOnlyCheckState = props.IsReadOnly;
            HiddenCheckState = props.IsHidden;
            _readOnlyChanged = false;
            _hiddenChanged = false;
            AttributesChanged = false;
        }
        finally
        {
            _isLoadingAttributes = false;
        }
        IsSystem = props.IsSystem;
        CreatedText = FormatDate(props.Created);
        ModifiedText = FormatDate(props.Modified);
        AccessedText = FormatDate(props.LastAccessed);
        CreatedTooltip = Helpers.PropertiesLocalizationHelper.FormatFullDateTooltip(props.Created);
        ModifiedTooltip = Helpers.PropertiesLocalizationHelper.FormatFullDateTooltip(props.Modified);
        AccessedTooltip = Helpers.PropertiesLocalizationHelper.FormatFullDateTooltip(props.LastAccessed);
        OwnerText = props.Owner ?? "";
        OpensWithText = props.OpensWith ?? "";

        // Launch Details and Security immediately so large folders don't block those tabs.
        _ = LoadDetailsAsync(item.Path, ct);
        _ = LoadSecurityAsync(item.Path, ct);

        if (props.IsDirectory)
        {
            SizeText = Resources.Strings.Calculating;
            ContainsText = Resources.Strings.Calculating;
            IsCalculatingSize = true;

            var progress = new Progress<DirectorySizeProgress>(p =>
            {
                SizeText = FormatSize(p.CurrentSize);
                ContainsText = FormatItemCounts(p.FileCount, p.FolderCount);
            });

            try
            {
                var result = await _propertiesService.CalculateDirectorySizeAsync(item.Path, progress, ct);
                SizeText = FormatSize(result.TotalSize);
                SizeOnDiskText = result.TotalSizeOnDisk.HasValue ? FormatSize(result.TotalSizeOnDisk.Value) : "";
                SizeWarningText = FormatSkippedWarning(result.SkippedFolders, result.SkippedFiles);
                ContainsText = FormatItemCounts(result.FileCount, result.FolderCount);
            }
            catch (OperationCanceledException) { }
            finally
            {
                IsCalculatingSize = false;
            }
        }
        else
        {
            SizeText = FormatSize(props.Size);
            SizeOnDiskText = props.SizeOnDisk.HasValue ? FormatSize(props.SizeOnDisk.Value) : "";
            ContainsText = "";
        }
    }

    private async Task LoadDetailsAsync(string path, CancellationToken ct)
    {
        IsLoadingDetails = true;
        try
        {
            var groups = await _propertiesService.GetDetailsAsync(path, ct);
            ct.ThrowIfCancellationRequested();

            DetailGroups.Clear();
            foreach (var g in groups)
            {
                var translatedProps = g.Properties
                    .Select(p => new DetailProperty
                    {
                        Name = Helpers.PropertiesLocalizationHelper.TranslateDetailPropertyName(p.Name),
                        Value = Helpers.PropertiesLocalizationHelper.TranslateDetailPropertyValue(p.Name, p.Value)
                    })
                    .ToList();
                DetailGroups.Add(new DetailGroupViewModel(
                    Helpers.PropertiesLocalizationHelper.TranslateDetailGroupName(g.Name),
                    translatedProps));
            }
        }
        catch (OperationCanceledException) { }
        catch { /* details are best-effort */ }
        finally
        {
            IsLoadingDetails = false;
        }
    }

    private async Task LoadSecurityAsync(string path, CancellationToken ct)
    {
        IsLoadingSecurity = true;
        try
        {
            var info = await _propertiesService.GetSecurityAsync(path, ct);
            ct.ThrowIfCancellationRequested();

            SecurityOwnerText = info.Owner ?? "";
            SecurityNote = Helpers.PropertiesLocalizationHelper.TranslateSecurityNote(info.Note);
            SecurityEntries.Clear();
            SecurityDisplayEntries.Clear();
            var seen = new HashSet<(string Principal, string AccessType, string Permissions)>();
            foreach (var e in info.Entries)
            {
                var translatedAccess = Helpers.PropertiesLocalizationHelper.TranslateAccessType(e.AccessType);
                var translatedPerms = Helpers.PropertiesLocalizationHelper.TranslatePermissions(e.Permissions);
                var localized = new SecurityEntry
                {
                    Principal = e.Principal,
                    Permissions = translatedPerms,
                    AccessType = translatedAccess
                };
                SecurityEntries.Add(localized);

                var key = (e.Principal.ToUpperInvariant(), (e.AccessType ?? "").ToUpperInvariant(), translatedPerms.ToUpperInvariant());
                if (seen.Add(key))
                {
                    SecurityDisplayEntries.Add(new SecurityDisplayEntry
                    {
                        Principal = e.Principal,
                        Permissions = translatedPerms,
                        AccessType = translatedAccess ?? "",
                        IsDeny = string.Equals(e.AccessType, "Deny", StringComparison.OrdinalIgnoreCase)
                    });
                }
            }
        }
        catch (OperationCanceledException) { }
        catch { /* security is best-effort */ }
        finally
        {
            IsLoadingSecurity = false;
        }
    }

    private async Task LoadMultipleItemsAsync(CancellationToken ct)
    {
        var fileCount = _items.Count(i => i.Type == FileSystemItemType.File);
        var folderCount = _items.Count(i => i.Type == FileSystemItemType.Directory);

        ItemName = Resources.Strings.Format(nameof(Resources.Strings.ItemsSelectedFormat), _items.Count);
        Title = Resources.Strings.Format(
            nameof(Resources.Strings.PropertiesTitleFormat),
            Resources.Strings.Format(nameof(Resources.Strings.PropertiesItemsCountFormat), _items.Count));
        TypeDescription = Resources.Strings.MultipleItems;
        Location = Path.GetDirectoryName(_items[0].Path) ?? "";
        IsDirectory = false;
        CreatedText = "";
        ModifiedText = "";
        AccessedText = "";

        ContainsText = FormatItemCounts(fileCount, folderCount);

        // Calculate total size
        SizeText = Resources.Strings.Calculating;
        IsCalculatingSize = true;

        long totalSize = 0;
        int totalFiles = 0;
        int totalFolders = 0;

        try
        {
            foreach (var item in _items)
            {
                ct.ThrowIfCancellationRequested();

                if (item.Type == FileSystemItemType.File)
                {
                    totalSize += item.Size ?? 0;
                    totalFiles++;
                }
                else
                {
                    var progress = new Progress<DirectorySizeProgress>(p =>
                    {
                        SizeText = FormatSize(totalSize + p.CurrentSize);
                    });

                    var result = await _propertiesService.CalculateDirectorySizeAsync(item.Path, progress, ct);
                    totalSize += result.TotalSize;
                    totalFiles += result.FileCount;
                    totalFolders += result.FolderCount + 1; // +1 for the folder itself
                }
            }

            SizeText = FormatSize(totalSize);
            ContainsText = FormatItemCounts(fileCount, folderCount)
                + Resources.Strings.Format(
                    nameof(Resources.Strings.TotalCountsSuffixFormat),
                    FormatItemCounts(totalFiles, totalFolders));
        }
        catch (OperationCanceledException) { }
        finally
        {
            IsCalculatingSize = false;
        }

        // For multiple items, show combined attributes (indeterminate when mixed) without marking dirty
        _isLoadingAttributes = true;
        try
        {
            bool? combinedReadOnly = _items.All(i => i.IsReadOnly) ? true
                : _items.All(i => !i.IsReadOnly) ? false : null;
            bool? combinedHidden = _items.All(i => i.IsHidden) ? true
                : _items.All(i => !i.IsHidden) ? false : null;

            _initialReadOnlyState = combinedReadOnly;
            _initialHiddenState = combinedHidden;
            ReadOnlyCheckState = combinedReadOnly;
            HiddenCheckState = combinedHidden;
            IsReadOnly = combinedReadOnly == true;
            IsHidden = combinedHidden == true;
            _readOnlyChanged = false;
            _hiddenChanged = false;
            AttributesChanged = false;
        }
        finally
        {
            _isLoadingAttributes = false;
        }
    }

    private bool _isLoadingAttributes;
    private bool? _initialReadOnlyState;
    private bool? _initialHiddenState;
    private bool _readOnlyChanged;
    private bool _hiddenChanged;

    [RelayCommand]
    private async Task ApplyAttributesAsync()
    {
        bool? targetReadOnly = _readOnlyChanged && ReadOnlyCheckState.HasValue ? ReadOnlyCheckState.Value : null;
        bool? targetHidden = _hiddenChanged && HiddenCheckState.HasValue ? HiddenCheckState.Value : null;
        if (targetReadOnly is null && targetHidden is null)
            return;

        HasError = false;
        ErrorMessage = "";

        int succeeded = 0;
        int failed = 0;
        string? firstError = null;

        foreach (var item in _items)
        {
            // Windows folder ReadOnly is a customization flag, not protection: never modify it on folders.
            var itemReadOnly = item.Type == FileSystemItemType.Directory ? null : targetReadOnly;
            if (itemReadOnly is null && targetHidden is null)
                continue;

            try
            {
                await _propertiesService.SetAttributeChangesAsync(item.Path, itemReadOnly, targetHidden);
                succeeded++;
            }
            catch (UnauthorizedAccessException)
            {
                failed++;
                firstError ??= Resources.Strings.AccessDeniedAttributes;
            }
            catch (Exception ex) when (ex is IOException or FileNotFoundException)
            {
                failed++;
                firstError ??= ex.Message;
            }
        }

        if (failed == 0)
        {
            _initialReadOnlyState = ReadOnlyCheckState;
            _initialHiddenState = HiddenCheckState;
            _readOnlyChanged = false;
            _hiddenChanged = false;
            AttributesChanged = false;
            AttributesApplied?.Invoke();
        }
        else
        {
            HasError = true;
            ErrorMessage = failed == 1
                ? Resources.Strings.Format(nameof(Resources.Strings.AttributeApplyFailedSingleFormat), firstError ?? "")
                : Resources.Strings.Format(nameof(Resources.Strings.AttributeApplyFailedPluralFormat), failed, firstError ?? "");
            if (succeeded > 0)
                AttributesApplied?.Invoke();
        }
    }

    [RelayCommand]
    private void Close()
    {
        CancelCalculation();
        CloseRequested?.Invoke();
    }

    [RelayCommand]
    private void CopyPath()
    {
        if (_items.Count == 1)
        {
            var path = _items[0].Path;
            CopyPathRequested?.Invoke(path);
            TriggerCopyFeedback();
        }
    }

    private void TriggerCopyFeedback()
    {
        _copyFeedbackCts?.Cancel();
        _copyFeedbackCts?.Dispose();
        var cts = new CancellationTokenSource();
        _copyFeedbackCts = cts;
        IsPathCopied = true;
        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(2000, cts.Token);
                if (!cts.Token.IsCancellationRequested)
                    IsPathCopied = false;
            }
            catch (OperationCanceledException) { }
        }, cts.Token);
    }

    public void MoveTab(int delta)
    {
        if (!IsSingleItem)
        {
            SelectedTabIndex = 0;
            return;
        }
        SelectedTabIndex = (SelectedTabIndex + delta + 3) % 3;
    }

    [RelayCommand]
    private void OpenLocation()
    {
        if (_items.Count == 1 && GetParentLocation(_items[0].Path) is { } parent)
        {
            OpenLocationRequested?.Invoke(parent);
        }
    }

    /// <summary>
    /// Fired when Copy Path is requested — the View sets this to the system clipboard.
    /// </summary>
    public event Action<string>? CopyPathRequested;

    /// <summary>
    /// Fired when Open Location is requested — navigates to the item in Nexus.
    /// </summary>
    public event Action<string>? OpenLocationRequested;

    /// <summary>
    /// Fired when navigation to a path is requested (from Open Location).
    /// The MainWindowViewModel subscribes to this.
    /// </summary>
    public event Action<string>? NavigationRequested;

    public void RequestNavigation(string path)
    {
        NavigationRequested?.Invoke(path);
    }

    partial void OnIsReadOnlyChanged(bool value)
    {
        if (_isLoadingAttributes) return;
        ReadOnlyCheckState = value;
    }

    partial void OnIsHiddenChanged(bool value)
    {
        if (_isLoadingAttributes) return;
        HiddenCheckState = value;
    }

    partial void OnReadOnlyCheckStateChanged(bool? value)
    {
        if (_isLoadingAttributes) return;
        if (value.HasValue && IsReadOnly != value.Value)
            IsReadOnly = value.Value;
        _readOnlyChanged = value.HasValue && _initialReadOnlyState != value;
        AttributesChanged = _readOnlyChanged || _hiddenChanged;
    }

    partial void OnHiddenCheckStateChanged(bool? value)
    {
        if (_isLoadingAttributes) return;
        if (value.HasValue && IsHidden != value.Value)
            IsHidden = value.Value;
        _hiddenChanged = value.HasValue && _initialHiddenState != value;
        AttributesChanged = _readOnlyChanged || _hiddenChanged;
    }

    public void CancelCalculation()
    {
        _sizeCts?.Cancel();
        _sizeCts?.Dispose();
        _sizeCts = null;
    }

    private static string FormatDate(DateTime? date)
        => Helpers.PropertiesLocalizationHelper.FormatFriendlyDate(date);

    public static string FormatSkippedWarning(int skippedFolders, int skippedFiles)
    {
        if (skippedFolders <= 0 && skippedFiles <= 0) return "";
        var folderPart = skippedFolders <= 0 ? null
            : skippedFolders == 1
                ? Resources.Strings.SizeSkippedFoldersSingle
                : Resources.Strings.Format(nameof(Resources.Strings.SizeSkippedFoldersPluralFormat), skippedFolders);
        var filePart = skippedFiles <= 0 ? null
            : skippedFiles == 1
                ? Resources.Strings.SizeSkippedFilesSingle
                : Resources.Strings.Format(nameof(Resources.Strings.SizeSkippedFilesPluralFormat), skippedFiles);

        if (folderPart is not null && filePart is not null)
            return Resources.Strings.Format(nameof(Resources.Strings.SizeSkippedFoldersAndFilesFormat), folderPart, filePart);
        return folderPart ?? filePart ?? "";
    }

    private static string FormatSize(long bytes)
    {
        if (bytes == 0) return "0 bytes";

        string[] units = ["B", "KB", "MB", "GB", "TB"];
        var unitIndex = 0;
        var size = (double)bytes;

        while (size >= 1024 && unitIndex < units.Length - 1)
        {
            size /= 1024;
            unitIndex++;
        }

        var formatted = $"{size:0.##} {units[unitIndex]}";
        if (unitIndex > 0)
            formatted += $" ({bytes:N0} bytes)";

        return formatted;
    }

    private static string FormatItemCounts(int files, int folders)
    {
        var filePart = files <= 0 ? null
            : files == 1
                ? Resources.Strings.FileSingleCount
                : Resources.Strings.Format(nameof(Resources.Strings.FilePluralCountFormat), files);
        var folderPart = folders <= 0 ? null
            : folders == 1
                ? Resources.Strings.FolderSingleCount
                : Resources.Strings.Format(nameof(Resources.Strings.FolderPluralCountFormat), folders);

        if (filePart is not null && folderPart is not null)
            return Resources.Strings.Format(nameof(Resources.Strings.FileAndFolderCountsFormat), filePart, folderPart);
        return filePart ?? folderPart ?? "";
    }
}

/// <summary>Bindable wrapper for a detail group (a header + its key/value rows) in the Details tab.</summary>
public sealed class DetailGroupViewModel(string name, IReadOnlyList<DetailProperty> properties)
{
    public string Name { get; } = name;
    public IReadOnlyList<DetailProperty> Properties { get; } = properties;
}

/// <summary>Deduplicated display model for a single row in the Security tab.</summary>
public sealed class SecurityDisplayEntry
{
    public required string Principal { get; init; }
    public required string Permissions { get; init; }
    public required string AccessType { get; init; }
    public bool IsDeny { get; init; }
}
