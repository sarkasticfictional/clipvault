using ClipVault.Core.Models;
using ClipVault.Core.Storage;

namespace ClipVault.Core.Services;

public sealed class ClipboardHistoryStore
{
    private readonly LocalStorageService _storage;
    private readonly List<ClipboardItem> _items = new();
    private AppSettings _settings = new();

    public LocalStorageService Storage => _storage;
    public AppSettings Settings => _settings;
    public IReadOnlyList<ClipboardItem> Items => _items;

    public event EventHandler? HistoryChanged;
    public event EventHandler? SettingsChanged;

    public ClipboardHistoryStore(LocalStorageService storage)
    {
        _storage = storage;
    }

    public async Task InitializeAsync()
    {
        _settings = await _storage.LoadSettingsAsync();
        var loaded = await _storage.LoadHistoryAsync();
        _items.Clear();
        _items.AddRange(loaded);

        int cleaned = _storage.ApplyExpirationAndLimits(_items, _settings);
        if (cleaned > 0)
        {
            await _storage.SaveHistoryAsync(_items);
        }

        HistoryChanged?.Invoke(this, EventArgs.Empty);
        SettingsChanged?.Invoke(this, EventArgs.Empty);
    }

    public async Task UpdateSettingsAsync(AppSettings settings)
    {
        _settings = settings;
        await _storage.SaveSettingsAsync(_settings);
        int cleaned = _storage.ApplyExpirationAndLimits(_items, _settings);
        if (cleaned > 0)
        {
            await _storage.SaveHistoryAsync(_items);
            HistoryChanged?.Invoke(this, EventArgs.Empty);
        }
        SettingsChanged?.Invoke(this, EventArgs.Empty);
    }

    public async Task<ClipboardItem?> AddCapturedItemAsync(ClipboardItem item)
    {
        var (added, result) = _storage.TryInsertItem(_items, item, _settings.DetectDuplicates);
        _storage.ApplyExpirationAndLimits(_items, _settings);
        await _storage.SaveHistoryAsync(_items);
        HistoryChanged?.Invoke(this, EventArgs.Empty);
        return added ? result : result;
    }

    public async Task TogglePinAsync(string id)
    {
        var item = _items.FirstOrDefault(i => i.Id == id);
        if (item == null) return;
        item.IsPinned = !item.IsPinned;
        await _storage.SaveHistoryAsync(_items);
        HistoryChanged?.Invoke(this, EventArgs.Empty);
    }

    public async Task ToggleFavoriteAsync(string id)
    {
        var item = _items.FirstOrDefault(i => i.Id == id);
        if (item == null) return;
        item.IsFavorite = !item.IsFavorite;
        await _storage.SaveHistoryAsync(_items);
        HistoryChanged?.Invoke(this, EventArgs.Empty);
    }

    public async Task UpdateTextAsync(string id, string newText, string? newTitle = null)
    {
        var item = _items.FirstOrDefault(i => i.Id == id);
        if (item == null) return;

        item.TextContent = newText;
        item.PreviewText = ContentClassifier.BuildPreview(newText);
        item.ContentHash = ContentClassifier.ComputeHash(newText);
        item.ByteSize = System.Text.Encoding.UTF8.GetByteCount(newText);
        item.ModifiedAtUtc = DateTimeOffset.UtcNow;

        if (!string.IsNullOrWhiteSpace(newTitle))
        {
            item.Title = newTitle.Trim();
        }
        else
        {
            var (ct, lang) = ContentClassifier.ClassifyText(newText, item.HtmlContent);
            item.ContentType = ct;
            item.CodeLanguageHint = lang;
            item.Title = ContentClassifier.BuildTitle(item);
        }

        await _storage.SaveHistoryAsync(_items);
        HistoryChanged?.Invoke(this, EventArgs.Empty);
    }

    public async Task UpdateOcrTextAsync(string id, string ocrText)
    {
        var item = _items.FirstOrDefault(i => i.Id == id);
        if (item == null) return;
        item.OcrText = ocrText;
        await _storage.SaveHistoryAsync(_items);
        HistoryChanged?.Invoke(this, EventArgs.Empty);
    }

    public async Task MarkUsedAsync(string id)
    {
        var item = _items.FirstOrDefault(i => i.Id == id);
        if (item == null) return;
        item.LastUsedAtUtc = DateTimeOffset.UtcNow;
        await _storage.SaveHistoryAsync(_items);
        HistoryChanged?.Invoke(this, EventArgs.Empty);
    }

    public async Task DeleteItemAsync(string id)
    {
        var item = _items.FirstOrDefault(i => i.Id == id);
        if (item == null) return;
        _storage.DeleteItemMedia(item, _settings.SecureOverwriteOnDelete);
        _items.Remove(item);
        await _storage.SaveHistoryAsync(_items);
        HistoryChanged?.Invoke(this, EventArgs.Empty);
    }

    public async Task DeleteItemsAsync(IEnumerable<string> ids)
    {
        var set = ids.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var toRemove = _items.Where(i => set.Contains(i.Id)).ToList();
        if (toRemove.Count == 0) return;

        foreach (var item in toRemove)
        {
            _storage.DeleteItemMedia(item, _settings.SecureOverwriteOnDelete);
            _items.Remove(item);
        }

        await _storage.SaveHistoryAsync(_items);
        HistoryChanged?.Invoke(this, EventArgs.Empty);
    }

    public async Task ClearUnpinnedAsync()
    {
        var unpinned = _items.Where(i => !i.IsPinned).ToList();
        foreach (var item in unpinned)
        {
            _storage.DeleteItemMedia(item, _settings.SecureOverwriteOnDelete);
            _items.Remove(item);
        }

        await _storage.SaveHistoryAsync(_items);
        HistoryChanged?.Invoke(this, EventArgs.Empty);
    }

    public async Task ClearAllAsync()
    {
        foreach (var item in _items.ToList())
        {
            _storage.DeleteItemMedia(item, _settings.SecureOverwriteOnDelete);
        }
        _items.Clear();
        await _storage.SaveHistoryAsync(_items);
        HistoryChanged?.Invoke(this, EventArgs.Empty);
    }

    public async Task<int> RunExpirationCleanupAsync()
    {
        int removed = _storage.ApplyExpirationAndLimits(_items, _settings);
        if (removed > 0)
        {
            await _storage.SaveHistoryAsync(_items);
            HistoryChanged?.Invoke(this, EventArgs.Empty);
        }
        return removed;
    }

    public async Task<string> BackupAsync() => await _storage.CreateBackupAsync(_items);

    public async Task RestoreAsync(string backupPath)
    {
        var restored = await _storage.RestoreBackupAsync(backupPath);
        _items.Clear();
        _items.AddRange(restored);
        HistoryChanged?.Invoke(this, EventArgs.Empty);
    }

    public async Task ReplaceAllAsync(List<ClipboardItem> items)
    {
        _items.Clear();
        _items.AddRange(items);
        await _storage.SaveHistoryAsync(_items);
        HistoryChanged?.Invoke(this, EventArgs.Empty);
    }
}
