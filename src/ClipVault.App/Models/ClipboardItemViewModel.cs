using ClipVault.Core.Models;
using ClipVault.Core.Storage;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media.Imaging;

namespace ClipVault.App.Models;

public sealed class ClipboardItemViewModel
{
    public ClipboardItem Item { get; }
    public string? FullImagePath { get; }
    public string? ThumbnailPath { get; }

    public ClipboardItemViewModel(ClipboardItem item, LocalStorageService storage)
    {
        Item = item;
        FullImagePath = storage.ResolveImagePath(item.ImageFileName);
        ThumbnailPath = storage.ResolveImagePath(item.ThumbnailFileName) ?? FullImagePath;
    }

    public string Id => Item.Id;
    public string Title => string.IsNullOrWhiteSpace(Item.Title) ? "Clipboard Item" : Item.Title;
    public string PreviewText => Item.PreviewText;
    public bool IsPinned => Item.IsPinned;
    public bool IsFavorite => Item.IsFavorite;

    public string TypeBadge => Item.ContentType switch
    {
        ClipboardContentType.PlainText => "Text",
        ClipboardContentType.Url => "Link",
        ClipboardContentType.Image => "Image",
        ClipboardContentType.Files => $"Files ({Item.FilePaths.Count})",
        ClipboardContentType.Html => "HTML",
        ClipboardContentType.CodeSnippet => string.IsNullOrWhiteSpace(Item.CodeLanguageHint) ? "Code" : Item.CodeLanguageHint!,
        _ => "Item"
    };

    public string TypeGlyph => Item.ContentType switch
    {
        ClipboardContentType.PlainText => "\uE8A5", // Document
        ClipboardContentType.Url => "\uE71B",       // Link
        ClipboardContentType.Image => "\uEB9F",     // Photo2
        ClipboardContentType.Files => "\uE8B7",     // Folder
        ClipboardContentType.Html => "\uE943",      // Code
        ClipboardContentType.CodeSnippet => "\uE943",
        _ => "\uE77F"                               // Paste
    };

    public string PinGlyph => Item.IsPinned ? "\uE77A" : "\uE718"; // Unpin vs Pin
    public string PinTooltip => Item.IsPinned ? "Unpin item" : "Pin item";
    public string FavoriteGlyph => Item.IsFavorite ? "\uE735" : "\uE734";

    public Visibility PinnedBadgeVisibility => Item.IsPinned ? Visibility.Visible : Visibility.Collapsed;
    public Visibility ImageVisibility => Item.ContentType == ClipboardContentType.Image && !string.IsNullOrEmpty(ThumbnailPath) && File.Exists(ThumbnailPath)
        ? Visibility.Visible
        : Visibility.Collapsed;
    public Visibility TextPreviewVisibility => Item.ContentType != ClipboardContentType.Image
        ? Visibility.Visible
        : Visibility.Collapsed;
    public Visibility EditVisibility => Item.ContentType != ClipboardContentType.Image && Item.ContentType != ClipboardContentType.Files
        ? Visibility.Visible
        : Visibility.Collapsed;
    public Visibility SourceAppVisibility => !string.IsNullOrWhiteSpace(Item.SourceApp)
        ? Visibility.Visible
        : Visibility.Collapsed;

    public string SourceAppLabel => string.IsNullOrWhiteSpace(Item.SourceApp) ? string.Empty : $"from {Item.SourceApp}";

    public string FormattedTimestamp
    {
        get
        {
            var local = Item.CreatedAtUtc.ToLocalTime();
            var diff = DateTimeOffset.Now - local;
            if (diff.TotalMinutes < 1) return "Just now";
            if (diff.TotalHours < 1) return $"{(int)diff.TotalMinutes}m ago";
            if (local.Date == DateTime.Today) return local.ToString("h:mm tt");
            if (local.Date == DateTime.Today.AddDays(-1)) return $"Yesterday, {local:h:mm tt}";
            return local.ToString("MMM d, yyyy h:mm tt");
        }
    }

    public string ExactTimestamp => Item.CreatedAtUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss");
    public string FormattedSize => LocalStorageService.FormatBytes(Item.ByteSize);

    public BitmapImage? ThumbnailImage
    {
        get
        {
            if (ImageVisibility != Visibility.Visible || string.IsNullOrEmpty(ThumbnailPath)) return null;
            try
            {
                var bmp = new BitmapImage
                {
                    DecodePixelWidth = 280,
                    CreateOptions = BitmapCreateOptions.IgnoreImageCache
                };
                bmp.UriSource = new Uri(ThumbnailPath);
                return bmp;
            }
            catch
            {
                return null;
            }
        }
    }
}
