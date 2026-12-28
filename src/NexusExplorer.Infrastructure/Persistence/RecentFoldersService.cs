using System.Text.Json;
using Microsoft.Extensions.Logging;
using NexusExplorer.Core.Abstractions;
using NexusExplorer.Core.Models;

namespace NexusExplorer.Infrastructure.Persistence;

/// <summary>
/// Persists up to 100 recently visited folders in <c>recent.json</c> using atomic writes.
/// </summary>
public sealed class RecentFoldersService : IRecentFoldersService
{
    private const int MaxStoredEntries = 100;
    private static readonly TimeSpan DefaultExistsTimeout = TimeSpan.FromMilliseconds(800);
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private readonly ILogger<RecentFoldersService> _logger;
    private readonly string _filePath;
    private readonly SemaphoreSlim _lock = new(1, 1);
    private readonly string _tempRoot;

    private List<RecentFolderEntry>? _entries;
    private bool _isEnabled = true;

    public event EventHandler? RecentChanged;

    public bool IsEnabled
    {
        get => _isEnabled;
        set => _isEnabled = value;
    }

    public RecentFoldersService(ILogger<RecentFoldersService> logger, string? stateDirectory = null)
    {
        _logger = logger;
        var dir = stateDirectory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "NexusExplorer");
        Directory.CreateDirectory(dir);
        _filePath = Path.Combine(dir, "recent.json");
        _tempRoot = NormalizePath(Path.GetTempPath());
    }

    public async Task<IReadOnlyList<RecentFolderEntry>> GetRecentAsync(int maxCount = 12, CancellationToken ct = default)
    {
        await _lock.WaitAsync(ct);
        try
        {
            var list = await EnsureLoadedAsync(ct);
            return list
                .OrderByDescending(e => e.LastOpenedUtc)
                .Take(Math.Max(0, maxCount))
                .Select(e => new RecentFolderEntry
                {
                    Path = e.Path,
                    LastOpenedUtc = e.LastOpenedUtc,
                    VisitCount = e.VisitCount
                })
                .ToList();
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task RecordVisitAsync(string path, CancellationToken ct = default)
    {
        if (!_isEnabled || !IsEligiblePath(path))
            return;

        var normalized = NormalizePath(path);
        var now = DateTime.UtcNow;

        await _lock.WaitAsync(ct);
        try
        {
            var list = await EnsureLoadedAsync(ct);
            var existing = list.FirstOrDefault(e =>
                string.Equals(NormalizePath(e.Path), normalized, StringComparison.OrdinalIgnoreCase));

            if (existing is not null)
            {
                existing.LastOpenedUtc = now;
                existing.VisitCount++;
            }
            else
            {
                list.Add(new RecentFolderEntry
                {
                    Path = normalized,
                    LastOpenedUtc = now,
                    VisitCount = 1
                });
            }

            if (list.Count > MaxStoredEntries)
            {
                list = list
                    .OrderByDescending(e => e.LastOpenedUtc)
                    .Take(MaxStoredEntries)
                    .ToList();
                _entries = list;
            }

            await SaveAtomicAsync(list, ct);
        }
        finally
        {
            _lock.Release();
        }

        RecentChanged?.Invoke(this, EventArgs.Empty);
    }

    public async Task RemoveAsync(string path, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(path))
            return;

        var normalized = NormalizePath(path);
        bool removed;

        await _lock.WaitAsync(ct);
        try
        {
            var list = await EnsureLoadedAsync(ct);
            removed = list.RemoveAll(e =>
                string.Equals(NormalizePath(e.Path), normalized, StringComparison.OrdinalIgnoreCase)) > 0;

            if (removed)
                await SaveAtomicAsync(list, ct);
        }
        finally
        {
            _lock.Release();
        }

        if (removed)
            RecentChanged?.Invoke(this, EventArgs.Empty);
    }

    public async Task ClearAsync(CancellationToken ct = default)
    {
        await _lock.WaitAsync(ct);
        try
        {
            _entries = [];
            await SaveAtomicAsync(_entries, ct);
        }
        finally
        {
            _lock.Release();
        }

        RecentChanged?.Invoke(this, EventArgs.Empty);
    }

    public async Task<bool> CheckExistsAsync(string path, TimeSpan? timeout = null, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(path))
            return false;

        var effectiveTimeout = timeout ?? DefaultExistsTimeout;
        var checkTask = Task.Run(() =>
        {
            try { return Directory.Exists(path); }
            catch { return false; }
        }, CancellationToken.None);

        var completed = await Task.WhenAny(checkTask, Task.Delay(effectiveTimeout, ct));
        if (completed == checkTask)
            return await checkTask;

        return false;
    }

    private bool IsEligiblePath(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || VirtualPaths.IsVirtual(path))
            return false;

        if (!Path.IsPathRooted(path))
            return false;

        var normalized = NormalizePath(path);
        if (string.Equals(normalized, _tempRoot, StringComparison.OrdinalIgnoreCase) ||
            normalized.StartsWith(_tempRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return true;
    }

    private static string NormalizePath(string path)
    {
        var full = path.Trim();
        var root = Path.GetPathRoot(full);
        if (!string.IsNullOrEmpty(root) && string.Equals(full, root, StringComparison.OrdinalIgnoreCase))
            return full;

        var trimmed = full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (!string.IsNullOrEmpty(root) && string.Equals(trimmed + Path.DirectorySeparatorChar, root, StringComparison.OrdinalIgnoreCase))
            return root;

        return trimmed;
    }

    private async Task<List<RecentFolderEntry>> EnsureLoadedAsync(CancellationToken ct)
    {
        if (_entries is not null)
            return _entries;

        if (!File.Exists(_filePath))
        {
            _entries = [];
            return _entries;
        }

        try
        {
            await using var stream = File.OpenRead(_filePath);
            var loaded = await JsonSerializer.DeserializeAsync<List<RecentFolderEntry>>(stream, JsonOptions, ct);
            _entries = loaded ?? [];
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Corrupt recent.json at {Path}; starting with an empty list.", _filePath);
            _entries = [];
        }

        return _entries;
    }

    private async Task SaveAtomicAsync(List<RecentFolderEntry> list, CancellationToken ct)
    {
        var dir = Path.GetDirectoryName(_filePath);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        var tmpPath = _filePath + ".tmp";
        await using (var stream = new FileStream(tmpPath, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            await JsonSerializer.SerializeAsync(stream, list, JsonOptions, ct);
        }

        File.Move(tmpPath, _filePath, overwrite: true);
    }
}
