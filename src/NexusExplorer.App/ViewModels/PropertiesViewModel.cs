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

    // --- Security tab ---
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
        Title = $"Properties - {props.Name}";
        TypeDescription = props.TypeDescription;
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
        OwnerText = props.Owner ?? "";
        OpensWithText = props.OpensWith ?? "";

        // Launch Details and Security immediately so large folders don't block those tabs.
        _ = LoadDetailsAsync(item.Path, ct);
        _ = LoadSecurityAsync(item.Path, ct);

        if (props.IsDirectory)
        {
            SizeText = "Calculating...";
            ContainsText = "Calculating...";
            IsCalculatingSize = true;

            var progress = new Progress<DirectorySizeProgress>(p =>
            {
                SizeText = FormatSize(p.CurrentSize);
                ContainsText = $"{p.FileCount:N0} files, {p.FolderCount:N0} folders";
            });

            try
            {
                var result = await _propertiesService.CalculateDirectorySizeAsync(item.Path, progress, ct);
                SizeText = FormatSize(result.TotalSize);
                SizeOnDiskText = result.TotalSizeOnDisk.HasValue ? FormatSize(result.TotalSizeOnDisk.Value) : "";
                SizeWarningText = FormatSkippedWarning(result.SkippedFolders, result.SkippedFiles);
                ContainsText = $"{result.FileCount:N0} files, {result.FolderCount:N0} folders";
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
                DetailGroups.Add(new DetailGroupViewModel(g.Name, g.Properties));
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
            SecurityNote = info.Note;
            SecurityEntries.Clear();
            foreach (var e in info.Entries)
                SecurityEntries.Add(e);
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

        ItemName = $"{_items.Count} items selected";
        Title = $"Properties - {_items.Count} items";
        TypeDescription = "Multiple items";
        Location = Path.GetDirectoryName(_items[0].Path) ?? "";
        IsDirectory = false;
        CreatedText = "";
        ModifiedText = "";
        AccessedText = "";

        ContainsText = FormatItemCounts(fileCount, folderCount);

        // Calculate total size
        SizeText = "Calculating...";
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
            ContainsText = FormatItemCounts(fileCount, folderCount) + $" ({totalFiles:N0} files, {totalFolders:N0} folders total)";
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
        }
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
    {
        if (date is null) return "";
        return date.Value.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.CurrentCulture);
    }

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
        var parts = new List<string>();
        if (files > 0) parts.Add($"{files} file{(files != 1 ? "s" : "")}");
        if (folders > 0) parts.Add($"{folders} folder{(folders != 1 ? "s" : "")}");
        return string.Join(", ", parts);
    }
}

/// <summary>Bindable wrapper for a detail group (a header + its key/value rows) in the Details tab.</summary>
public sealed class DetailGroupViewModel(string name, IReadOnlyList<DetailProperty> properties)
{
    public string Name { get; } = name;
    public IReadOnlyList<DetailProperty> Properties { get; } = properties;
}
