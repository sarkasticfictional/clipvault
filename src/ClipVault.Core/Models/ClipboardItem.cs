namespace ClipVault.Core.Models;

public sealed class ClipboardItem
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public ClipboardContentType ContentType { get; set; } = ClipboardContentType.PlainText;
    public string Title { get; set; } = string.Empty;
    public string PreviewText { get; set; } = string.Empty;
    public string? TextContent { get; set; }
    public string? HtmlContent { get; set; }
    public string ContentHash { get; set; } = string.Empty;

    // Image fields (stored in %LOCALAPPDATA%\ClipVault\images\)
    public string? ImageFileName { get; set; }
    public string? ThumbnailFileName { get; set; }
    public int ImageWidth { get; set; }
    public int ImageHeight { get; set; }
    public string? ImageFormat { get; set; }
    public string? OcrText { get; set; }

    // File list fields
    public List<string> FilePaths { get; set; } = new();

    // Metadata
    public long ByteSize { get; set; }
    public string? SourceApp { get; set; }
    public string? CodeLanguageHint { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset LastUsedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? ModifiedAtUtc { get; set; }
    public bool IsPinned { get; set; }
    public bool IsFavorite { get; set; }
    public List<string> Tags { get; set; } = new();
}
