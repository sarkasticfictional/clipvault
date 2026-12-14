using ClipVault.Core.Models;
using ClipVault.Core.Storage;

namespace ClipVault.Core.Services;

public sealed class SnippetService
{
    private readonly LocalStorageService _storage;
    private List<SnippetItem> _snippets = new();

    public IReadOnlyList<SnippetItem> Snippets => _snippets;
    public event EventHandler? SnippetsChanged;

    public SnippetService(LocalStorageService storage)
    {
        _storage = storage;
    }

    public async Task LoadAsync()
    {
        _snippets = await _storage.LoadSnippetsRawAsync();
        SnippetsChanged?.Invoke(this, EventArgs.Empty);
    }

    public async Task<SnippetItem> AddOrUpdateAsync(SnippetItem snippet)
    {
        snippet.Title = snippet.Title.Trim();
        snippet.Category = string.IsNullOrWhiteSpace(snippet.Category) ? "General" : snippet.Category.Trim();
        snippet.UpdatedAtUtc = DateTimeOffset.UtcNow;

        var idx = _snippets.FindIndex(s => s.Id == snippet.Id);
        if (idx >= 0)
        {
            _snippets[idx] = snippet;
        }
        else
        {
            snippet.CreatedAtUtc = DateTimeOffset.UtcNow;
            _snippets.Insert(0, snippet);
        }

        await _storage.SaveSnippetsRawAsync(_snippets);
        SnippetsChanged?.Invoke(this, EventArgs.Empty);
        return snippet;
    }

    public async Task<bool> DeleteAsync(string id)
    {
        var removed = _snippets.RemoveAll(s => s.Id == id) > 0;
        if (removed)
        {
            await _storage.SaveSnippetsRawAsync(_snippets);
            SnippetsChanged?.Invoke(this, EventArgs.Empty);
        }
        return removed;
    }

    public async Task ToggleFavoriteAsync(string id)
    {
        var item = _snippets.FirstOrDefault(s => s.Id == id);
        if (item == null) return;
        item.IsFavorite = !item.IsFavorite;
        item.UpdatedAtUtc = DateTimeOffset.UtcNow;
        await _storage.SaveSnippetsRawAsync(_snippets);
        SnippetsChanged?.Invoke(this, EventArgs.Empty);
    }

    public async Task RecordUseAsync(string id)
    {
        var item = _snippets.FirstOrDefault(s => s.Id == id);
        if (item == null) return;
        item.UseCount++;
        item.UpdatedAtUtc = DateTimeOffset.UtcNow;
        await _storage.SaveSnippetsRawAsync(_snippets);
    }

    public IReadOnlyList<string> GetCategories()
    {
        var defaults = new[] { "All", "General", "Email", "Commands", "Code", "Links", "Addresses" };
        var custom = _snippets.Select(s => s.Category).Where(c => !string.IsNullOrWhiteSpace(c));
        return defaults.Concat(custom).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    public async Task ReplaceAllAsync(List<SnippetItem> snippets)
    {
        _snippets = snippets;
        await _storage.SaveSnippetsRawAsync(_snippets);
        SnippetsChanged?.Invoke(this, EventArgs.Empty);
    }
}
