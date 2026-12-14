namespace ClipVault.Core.Models;

public sealed class SearchFilter
{
    public string Query { get; set; } = string.Empty;
    public ClipboardContentType? ContentType { get; set; }
    public bool PinnedOnly { get; set; }
    public bool FavoritesOnly { get; set; }
    public DateFilterMode DateFilter { get; set; } = DateFilterMode.AnyTime;
    public string? Category { get; set; }
}

public sealed class StorageStats
{
    public string BaseDirectory { get; set; } = string.Empty;
    public int TotalItems { get; set; }
    public int PinnedItems { get; set; }
    public int ImageItems { get; set; }
    public int SnippetCount { get; set; }
    public long HistoryBytes { get; set; }
    public long ImagesBytes { get; set; }
    public long FilesBytes { get; set; }
    public long SettingsBytes { get; set; }
    public long BackupsBytes { get; set; }
    public long TotalBytes => HistoryBytes + ImagesBytes + FilesBytes + SettingsBytes + BackupsBytes;
}

public sealed class HistoryFileEnvelope
{
    public int SchemaVersion { get; set; } = 1;
    public DateTimeOffset SavedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public string ChecksumSha256 { get; set; } = string.Empty;
    public List<ClipboardItem> Items { get; set; } = new();
}

public sealed class ExportPackage
{
    public int SchemaVersion { get; set; } = 1;
    public string Application { get; set; } = "ClipVault";
    public string Version { get; set; } = "1.0.0";
    public DateTimeOffset ExportedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public List<ClipboardItem> History { get; set; } = new();
    public List<SnippetItem> Snippets { get; set; } = new();
    public Dictionary<string, string> EmbeddedImagesBase64 { get; set; } = new();
}
