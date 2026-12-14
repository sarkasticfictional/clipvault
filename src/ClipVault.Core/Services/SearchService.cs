using ClipVault.Core.Models;

namespace ClipVault.Core.Services;

public static class SearchService
{
    public static IReadOnlyList<ClipboardItem> FilterHistory(IEnumerable<ClipboardItem> items, SearchFilter filter)
    {
        var query = filter.Query?.Trim() ?? string.Empty;
        var now = DateTimeOffset.UtcNow;

        IEnumerable<ClipboardItem> result = items;

        if (filter.PinnedOnly)
        {
            result = result.Where(i => i.IsPinned);
        }

        if (filter.FavoritesOnly)
        {
            result = result.Where(i => i.IsFavorite);
        }

        if (filter.ContentType.HasValue)
        {
            var ct = filter.ContentType.Value;
            result = result.Where(i => i.ContentType == ct);
        }

        result = filter.DateFilter switch
        {
            DateFilterMode.Today => result.Where(i => i.CreatedAtUtc.ToLocalTime().Date == now.ToLocalTime().Date),
            DateFilterMode.Last7Days => result.Where(i => i.CreatedAtUtc >= now.AddDays(-7)),
            DateFilterMode.Last30Days => result.Where(i => i.CreatedAtUtc >= now.AddDays(-30)),
            _ => result
        };

        if (!string.IsNullOrEmpty(query))
        {
            var terms = query.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            result = result.Where(item => terms.All(term => MatchesItem(item, term)));
        }

        return result
            .OrderByDescending(i => i.IsPinned)
            .ThenByDescending(i => i.LastUsedAtUtc)
            .ToList();
    }

    private static bool MatchesItem(ClipboardItem item, string term)
    {
        if (ContainsIgnoreCase(item.Title, term)) return true;
        if (ContainsIgnoreCase(item.TextContent, term)) return true;
        if (ContainsIgnoreCase(item.PreviewText, term)) return true;
        if (ContainsIgnoreCase(item.OcrText, term)) return true;
        if (ContainsIgnoreCase(item.SourceApp, term)) return true;
        if (ContainsIgnoreCase(item.CodeLanguageHint, term)) return true;
        if (item.Tags.Any(t => ContainsIgnoreCase(t, term))) return true;
        if (item.FilePaths.Any(p => ContainsIgnoreCase(p, term))) return true;
        return false;
    }

    public static IReadOnlyList<SnippetItem> FilterSnippets(
        IEnumerable<SnippetItem> snippets,
        string? query,
        string? category = null,
        bool favoritesOnly = false)
    {
        IEnumerable<SnippetItem> result = snippets;

        if (favoritesOnly)
        {
            result = result.Where(s => s.IsFavorite);
        }

        if (!string.IsNullOrWhiteSpace(category) && !category.Equals("All", StringComparison.OrdinalIgnoreCase))
        {
            result = result.Where(s => s.Category.Equals(category, StringComparison.OrdinalIgnoreCase));
        }

        var trimmed = query?.Trim() ?? string.Empty;
        if (!string.IsNullOrEmpty(trimmed))
        {
            var terms = trimmed.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            result = result.Where(s => terms.All(term =>
                ContainsIgnoreCase(s.Title, term) ||
                ContainsIgnoreCase(s.Content, term) ||
                ContainsIgnoreCase(s.Category, term) ||
                s.Tags.Any(t => ContainsIgnoreCase(t, term))));
        }

        return result
            .OrderByDescending(s => s.IsFavorite)
            .ThenByDescending(s => s.UpdatedAtUtc)
            .ToList();
    }

    private static bool ContainsIgnoreCase(string? source, string term) =>
        !string.IsNullOrEmpty(source) && source.Contains(term, StringComparison.OrdinalIgnoreCase);
}
