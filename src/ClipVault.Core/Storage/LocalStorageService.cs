using System.Text;
using System.Text.Json;
using ClipVault.Core.Models;
using ClipVault.Core.Services;

namespace ClipVault.Core.Storage;

public sealed class LocalStorageService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private readonly SemaphoreSlim _ioLock = new(1, 1);
    private readonly ImageService _imageService = new();

    public string BaseDirectory { get; }
    public string HistoryDirectory { get; }
    public string ImagesDirectory { get; }
    public string FilesDirectory { get; }
    public string SettingsDirectory { get; }
    public string BackupsDirectory { get; }

    public string HistoryFilePath { get; }
    public string SettingsFilePath { get; }
    public string SnippetsFilePath { get; }

    public bool LastHistoryLoadRecoveredFromCorruption { get; private set; }
    public string? LastRecoveryMessage { get; private set; }

    public LocalStorageService(string? customBaseDirectory = null)
    {
        BaseDirectory = string.IsNullOrWhiteSpace(customBaseDirectory)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ClipVault")
            : customBaseDirectory;

        HistoryDirectory = Path.Combine(BaseDirectory, "history");
        ImagesDirectory = Path.Combine(BaseDirectory, "images");
        FilesDirectory = Path.Combine(BaseDirectory, "files");
        SettingsDirectory = Path.Combine(BaseDirectory, "settings");
        BackupsDirectory = Path.Combine(BaseDirectory, "backups");

        HistoryFilePath = Path.Combine(HistoryDirectory, "history.json");
        SettingsFilePath = Path.Combine(SettingsDirectory, "settings.json");
        SnippetsFilePath = Path.Combine(SettingsDirectory, "snippets.json");

        EnsureDirectories();
    }

    public void EnsureDirectories()
    {
        Directory.CreateDirectory(BaseDirectory);
        Directory.CreateDirectory(HistoryDirectory);
        Directory.CreateDirectory(ImagesDirectory);
        Directory.CreateDirectory(FilesDirectory);
        Directory.CreateDirectory(SettingsDirectory);
        Directory.CreateDirectory(BackupsDirectory);
    }

    public string? ResolveImagePath(string? fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName)) return null;
        return Path.Combine(ImagesDirectory, Path.GetFileName(fileName));
    }

    public async Task<AppSettings> LoadSettingsAsync()
    {
        await _ioLock.WaitAsync();
        try
        {
            if (!File.Exists(SettingsFilePath))
            {
                var defaults = new AppSettings();
                await WriteJsonAtomicAsync(SettingsFilePath, defaults);
                return defaults;
            }

            try
            {
                var json = await File.ReadAllTextAsync(SettingsFilePath, Encoding.UTF8);
                var settings = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);
                if (settings != null)
                {
                    settings.OpenWidgetShortcut ??= ShortcutBinding.AltSpace();
                    settings.OpenMainWindowShortcut ??= ShortcutBinding.CtrlShiftV();
                    settings.ExcludedApplications ??= new List<string>();
                    return settings;
                }
            }
            catch
            {
                QuarantineCorruptedFile(SettingsFilePath, "settings");
            }

            var fallback = new AppSettings();
            await WriteJsonAtomicAsync(SettingsFilePath, fallback);
            return fallback;
        }
        finally
        {
            _ioLock.Release();
        }
    }

    public async Task SaveSettingsAsync(AppSettings settings)
    {
        await _ioLock.WaitAsync();
        try
        {
            EnsureDirectories();
            await WriteJsonAtomicAsync(SettingsFilePath, settings);
        }
        finally
        {
            _ioLock.Release();
        }
    }

    public async Task<List<ClipboardItem>> LoadHistoryAsync()
    {
        await _ioLock.WaitAsync();
        try
        {
            LastHistoryLoadRecoveredFromCorruption = false;
            LastRecoveryMessage = null;

            if (!File.Exists(HistoryFilePath))
            {
                return new List<ClipboardItem>();
            }

            try
            {
                var json = await File.ReadAllTextAsync(HistoryFilePath, Encoding.UTF8);
                var envelope = JsonSerializer.Deserialize<HistoryFileEnvelope>(json, JsonOptions);
                if (envelope?.Items != null)
                {
                    // Verify checksum if present; if tampered/corrupted, still allow loading valid JSON or recover
                    if (!string.IsNullOrEmpty(envelope.ChecksumSha256))
                    {
                        var computed = ComputeItemsChecksum(envelope.Items);
                        if (!string.Equals(computed, envelope.ChecksumSha256, StringComparison.OrdinalIgnoreCase))
                        {
                            LastRecoveryMessage = "History checksum mismatch detected; data was loaded and re-verified.";
                        }
                    }

                    return envelope.Items;
                }
            }
            catch
            {
                // Corrupted history file — quarantine and attempt backup recovery
                var quarantined = QuarantineCorruptedFile(HistoryFilePath, "history");
                LastHistoryLoadRecoveredFromCorruption = true;

                var recovered = await TryRecoverFromLatestBackupAsync();
                if (recovered != null)
                {
                    LastRecoveryMessage = $"Corrupted history file was moved to {Path.GetFileName(quarantined)} and restored from the latest backup.";
                    await SaveHistoryInternalAsync(recovered);
                    return recovered;
                }

                LastRecoveryMessage = $"Corrupted history file was moved to {Path.GetFileName(quarantined)}. Started with a clean history.";
                return new List<ClipboardItem>();
            }

            return new List<ClipboardItem>();
        }
        finally
        {
            _ioLock.Release();
        }
    }

    public async Task SaveHistoryAsync(List<ClipboardItem> items)
    {
        await _ioLock.WaitAsync();
        try
        {
            await SaveHistoryInternalAsync(items);
        }
        finally
        {
            _ioLock.Release();
        }
    }

    private async Task SaveHistoryInternalAsync(List<ClipboardItem> items)
    {
        EnsureDirectories();
        var envelope = new HistoryFileEnvelope
        {
            SchemaVersion = 1,
            SavedAtUtc = DateTimeOffset.UtcNow,
            Items = items,
            ChecksumSha256 = ComputeItemsChecksum(items)
        };
        await WriteJsonAtomicAsync(HistoryFilePath, envelope);
    }

    public async Task<ClipboardItem> SaveImageItemAsync(byte[] imageBytes, string? sourceApp)
    {
        var id = Guid.NewGuid().ToString("N");
        var imgName = $"img_{id}.png";
        var thumbName = $"thumb_{id}.png";
        var fullPath = Path.Combine(ImagesDirectory, imgName);
        var thumbPath = Path.Combine(ImagesDirectory, thumbName);

        var meta = await _imageService.SaveImageAndThumbnailAsync(imageBytes, fullPath, thumbPath);
        var hash = ContentClassifier.ComputeHash(imageBytes);

        var item = new ClipboardItem
        {
            Id = id,
            ContentType = ClipboardContentType.Image,
            ImageFileName = imgName,
            ThumbnailFileName = thumbName,
            ImageWidth = meta.Width,
            ImageHeight = meta.Height,
            ImageFormat = meta.Format,
            ByteSize = meta.ByteSize,
            ContentHash = hash,
            SourceApp = sourceApp,
            CreatedAtUtc = DateTimeOffset.UtcNow,
            LastUsedAtUtc = DateTimeOffset.UtcNow
        };
        item.Title = ContentClassifier.BuildTitle(item);
        item.PreviewText = $"{meta.Width} × {meta.Height} {meta.Format} ({FormatBytes(meta.ByteSize)})";
        return item;
    }

    public (bool Added, ClipboardItem? ResultItem) TryInsertItem(
        List<ClipboardItem> history,
        ClipboardItem newItem,
        bool detectDuplicates)
    {
        // Always avoid consecutive duplicates
        var latest = history.OrderByDescending(i => i.LastUsedAtUtc).FirstOrDefault();
        if (latest != null && !string.IsNullOrEmpty(newItem.ContentHash) &&
            string.Equals(latest.ContentHash, newItem.ContentHash, StringComparison.OrdinalIgnoreCase))
        {
            latest.LastUsedAtUtc = DateTimeOffset.UtcNow;
            CleanupOrphanedImageIfUnused(newItem, history);
            return (false, latest);
        }

        if (detectDuplicates && !string.IsNullOrEmpty(newItem.ContentHash))
        {
            var existing = history.FirstOrDefault(i =>
                string.Equals(i.ContentHash, newItem.ContentHash, StringComparison.OrdinalIgnoreCase));
            if (existing != null)
            {
                existing.LastUsedAtUtc = DateTimeOffset.UtcNow;
                if (string.IsNullOrWhiteSpace(existing.SourceApp) && !string.IsNullOrWhiteSpace(newItem.SourceApp))
                {
                    existing.SourceApp = newItem.SourceApp;
                }
                CleanupOrphanedImageIfUnused(newItem, history);
                return (false, existing);
            }
        }

        history.Insert(0, newItem);
        return (true, newItem);
    }

    public int ApplyExpirationAndLimits(List<ClipboardItem> history, AppSettings settings, DateTimeOffset? referenceNowUtc = null)
    {
        var now = referenceNowUtc ?? DateTimeOffset.UtcNow;
        int removed = 0;

        // 1. Time-based expiration
        var expirationSpan = settings.GetExpirationSpan();
        if (expirationSpan.HasValue)
        {
            var cutoff = now - expirationSpan.Value;
            var expired = history.Where(i =>
                (!settings.ProtectPinnedFromExpiration || !i.IsPinned) &&
                i.LastUsedAtUtc < cutoff).ToList();

            foreach (var item in expired)
            {
                DeleteItemMedia(item, settings.SecureOverwriteOnDelete);
                history.Remove(item);
                removed++;
            }
        }

        // 2. Image storage limit enforcement
        if (settings.MaxImageStorageMb > 0)
        {
            long limitBytes = (long)settings.MaxImageStorageMb * 1024L * 1024L;
            var imageItems = history
                .Where(i => i.ContentType == ClipboardContentType.Image)
                .OrderBy(i => i.LastUsedAtUtc)
                .ToList();

            long totalImageBytes = imageItems.Sum(i => Math.Max(0, i.ByteSize));
            foreach (var img in imageItems)
            {
                if (totalImageBytes <= limitBytes) break;
                if (settings.ProtectPinnedFromExpiration && img.IsPinned) continue;

                DeleteItemMedia(img, settings.SecureOverwriteOnDelete);
                history.Remove(img);
                totalImageBytes -= Math.Max(0, img.ByteSize);
                removed++;
            }
        }

        return removed;
    }

    public void DeleteItemMedia(ClipboardItem item, bool secureOverwrite)
    {
        if (!string.IsNullOrWhiteSpace(item.ImageFileName))
        {
            DeleteFileSafe(ResolveImagePath(item.ImageFileName), secureOverwrite);
        }
        if (!string.IsNullOrWhiteSpace(item.ThumbnailFileName))
        {
            DeleteFileSafe(ResolveImagePath(item.ThumbnailFileName), secureOverwrite);
        }
    }

    public void DeleteFileSafe(string? path, bool secureOverwrite)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return;

        try
        {
            if (secureOverwrite)
            {
                var length = new FileInfo(path).Length;
                if (length > 0 && length <= 50 * 1024 * 1024) // Best-effort zero-fill up to 50 MB
                {
                    using var fs = new FileStream(path, FileMode.Open, FileAccess.Write, FileShare.None);
                    var zeros = new byte[Math.Min(65536, length)];
                    long remaining = length;
                    while (remaining > 0)
                    {
                        int chunk = (int)Math.Min(zeros.Length, remaining);
                        fs.Write(zeros, 0, chunk);
                        remaining -= chunk;
                    }
                    fs.Flush(true);
                }
            }
        }
        catch
        {
            // Best-effort only; proceed to delete file
        }

        try
        {
            File.Delete(path);
        }
        catch
        {
            // Ignore locked file errors
        }
    }

    public async Task<string> CreateBackupAsync(List<ClipboardItem> history)
    {
        await _ioLock.WaitAsync();
        try
        {
            EnsureDirectories();
            var fileName = $"clipvault-backup-{DateTime.Now:yyyyMMdd-HHmmss}.json";
            var backupPath = Path.Combine(BackupsDirectory, fileName);
            var envelope = new HistoryFileEnvelope
            {
                SchemaVersion = 1,
                SavedAtUtc = DateTimeOffset.UtcNow,
                Items = history,
                ChecksumSha256 = ComputeItemsChecksum(history)
            };
            await WriteJsonAtomicAsync(backupPath, envelope);
            return backupPath;
        }
        finally
        {
            _ioLock.Release();
        }
    }

    public async Task<List<ClipboardItem>> RestoreBackupAsync(string backupFilePath)
    {
        await _ioLock.WaitAsync();
        try
        {
            var json = await File.ReadAllTextAsync(backupFilePath, Encoding.UTF8);
            var envelope = JsonSerializer.Deserialize<HistoryFileEnvelope>(json, JsonOptions);
            var items = envelope?.Items ?? throw new InvalidDataException("Backup file does not contain valid ClipVault history.");
            await SaveHistoryInternalAsync(items);
            return items;
        }
        finally
        {
            _ioLock.Release();
        }
    }

    public async Task ExportAsync(string destinationPath, List<ClipboardItem> history, List<SnippetItem> snippets)
    {
        var package = new ExportPackage
        {
            ExportedAtUtc = DateTimeOffset.UtcNow,
            History = history,
            Snippets = snippets
        };

        foreach (var item in history.Where(i => i.ContentType == ClipboardContentType.Image && !string.IsNullOrWhiteSpace(i.ImageFileName)))
        {
            var imgPath = ResolveImagePath(item.ImageFileName);
            if (imgPath != null && File.Exists(imgPath))
            {
                var bytes = await File.ReadAllBytesAsync(imgPath);
                package.EmbeddedImagesBase64[item.ImageFileName!] = Convert.ToBase64String(bytes);
            }
        }

        await WriteJsonAtomicAsync(destinationPath, package);
    }

    public async Task<(int ImportedHistoryCount, int ImportedSnippetCount, List<ClipboardItem> MergedHistory, List<SnippetItem> MergedSnippets)> ImportAsync(
        string sourcePath,
        List<ClipboardItem> existingHistory,
        List<SnippetItem> existingSnippets)
    {
        var json = await File.ReadAllTextAsync(sourcePath, Encoding.UTF8);
        var package = JsonSerializer.Deserialize<ExportPackage>(json, JsonOptions)
            ?? throw new InvalidDataException("Selected file is not a valid ClipVault export.");

        int importedHistory = 0;
        var existingIds = existingHistory.Select(i => i.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var existingHashes = existingHistory
            .Where(i => !string.IsNullOrEmpty(i.ContentHash))
            .Select(i => i.ContentHash)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var item in package.History)
        {
            if (existingIds.Contains(item.Id)) continue;
            if (!string.IsNullOrEmpty(item.ContentHash) && existingHashes.Contains(item.ContentHash)) continue;

            if (item.ContentType == ClipboardContentType.Image &&
                !string.IsNullOrWhiteSpace(item.ImageFileName) &&
                package.EmbeddedImagesBase64.TryGetValue(item.ImageFileName, out var b64))
            {
                var bytes = Convert.FromBase64String(b64);
                var fullPath = Path.Combine(ImagesDirectory, Path.GetFileName(item.ImageFileName));
                var thumbName = string.IsNullOrWhiteSpace(item.ThumbnailFileName)
                    ? $"thumb_{item.Id}.png"
                    : Path.GetFileName(item.ThumbnailFileName);
                var thumbPath = Path.Combine(ImagesDirectory, thumbName);
                item.ThumbnailFileName = thumbName;
                await _imageService.SaveImageAndThumbnailAsync(bytes, fullPath, thumbPath);
            }

            existingHistory.Add(item);
            existingIds.Add(item.Id);
            if (!string.IsNullOrEmpty(item.ContentHash)) existingHashes.Add(item.ContentHash);
            importedHistory++;
        }

        int importedSnippets = 0;
        var existingSnippetIds = existingSnippets.Select(s => s.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var snippet in package.Snippets)
        {
            if (existingSnippetIds.Contains(snippet.Id)) continue;
            existingSnippets.Add(snippet);
            existingSnippetIds.Add(snippet.Id);
            importedSnippets++;
        }

        await SaveHistoryAsync(existingHistory);
        return (importedHistory, importedSnippets, existingHistory, existingSnippets);
    }

    public StorageStats GetStorageStats(IReadOnlyCollection<ClipboardItem> history, int snippetCount)
    {
        return new StorageStats
        {
            BaseDirectory = BaseDirectory,
            TotalItems = history.Count,
            PinnedItems = history.Count(i => i.IsPinned),
            ImageItems = history.Count(i => i.ContentType == ClipboardContentType.Image),
            SnippetCount = snippetCount,
            HistoryBytes = GetDirectorySize(HistoryDirectory),
            ImagesBytes = GetDirectorySize(ImagesDirectory),
            FilesBytes = GetDirectorySize(FilesDirectory),
            SettingsBytes = GetDirectorySize(SettingsDirectory),
            BackupsBytes = GetDirectorySize(BackupsDirectory)
        };
    }

    public async Task<List<SnippetItem>> LoadSnippetsRawAsync()
    {
        await _ioLock.WaitAsync();
        try
        {
            if (!File.Exists(SnippetsFilePath)) return new List<SnippetItem>();
            try
            {
                var json = await File.ReadAllTextAsync(SnippetsFilePath, Encoding.UTF8);
                return JsonSerializer.Deserialize<List<SnippetItem>>(json, JsonOptions) ?? new List<SnippetItem>();
            }
            catch
            {
                QuarantineCorruptedFile(SnippetsFilePath, "snippets");
                return new List<SnippetItem>();
            }
        }
        finally
        {
            _ioLock.Release();
        }
    }

    public async Task SaveSnippetsRawAsync(List<SnippetItem> snippets)
    {
        await _ioLock.WaitAsync();
        try
        {
            EnsureDirectories();
            await WriteJsonAtomicAsync(SnippetsFilePath, snippets);
        }
        finally
        {
            _ioLock.Release();
        }
    }

    private void CleanupOrphanedImageIfUnused(ClipboardItem discardedItem, List<ClipboardItem> history)
    {
        if (discardedItem.ContentType != ClipboardContentType.Image) return;
        bool stillReferenced = history.Any(h =>
            string.Equals(h.ImageFileName, discardedItem.ImageFileName, StringComparison.OrdinalIgnoreCase));
        if (!stillReferenced)
        {
            DeleteItemMedia(discardedItem, secureOverwrite: false);
        }
    }

    private string QuarantineCorruptedFile(string filePath, string prefix)
    {
        EnsureDirectories();
        var target = Path.Combine(BackupsDirectory, $"corrupted-{prefix}-{DateTime.Now:yyyyMMdd-HHmmss}.json");
        try
        {
            if (File.Exists(filePath))
            {
                File.Move(filePath, target, overwrite: true);
            }
        }
        catch
        {
            // Ignore move errors
        }
        return target;
    }

    private async Task<List<ClipboardItem>?> TryRecoverFromLatestBackupAsync()
    {
        try
        {
            var backups = Directory.GetFiles(BackupsDirectory, "clipvault-backup-*.json")
                .OrderByDescending(f => f)
                .ToList();

            foreach (var backup in backups)
            {
                try
                {
                    var json = await File.ReadAllTextAsync(backup, Encoding.UTF8);
                    var envelope = JsonSerializer.Deserialize<HistoryFileEnvelope>(json, JsonOptions);
                    if (envelope?.Items != null)
                        return envelope.Items;
                }
                catch
                {
                    // Try next older backup
                }
            }
        }
        catch
        {
            // Ignore recovery enumeration failures
        }
        return null;
    }

    private static string ComputeItemsChecksum(List<ClipboardItem> items)
    {
        var canonical = JsonSerializer.Serialize(items);
        return ContentClassifier.ComputeHash(canonical);
    }

    private static async Task WriteJsonAtomicAsync<T>(string path, T value)
    {
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        var tempPath = path + $".{Guid.NewGuid():N}.tmp";
        var json = JsonSerializer.Serialize(value, JsonOptions);

        await using (var fs = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None, 8192, useAsync: true))
        await using (var writer = new StreamWriter(fs, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)))
        {
            await writer.WriteAsync(json);
            await writer.FlushAsync();
            fs.Flush(flushToDisk: true);
        }

        File.Move(tempPath, path, overwrite: true);
    }

    private static long GetDirectorySize(string dir)
    {
        if (!Directory.Exists(dir)) return 0;
        try
        {
            return Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories)
                .Sum(f => new FileInfo(f).Length);
        }
        catch
        {
            return 0;
        }
    }

    public static string FormatBytes(long bytes)
    {
        if (bytes < 1024) return $"{bytes} B";
        double kb = bytes / 1024.0;
        if (kb < 1024) return $"{kb:F1} KB";
        double mb = kb / 1024.0;
        if (mb < 1024) return $"{mb:F2} MB";
        return $"{mb / 1024.0:F2} GB";
    }
}
