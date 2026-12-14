using System.Runtime.InteropServices.WindowsRuntime;
using ClipVault.Core.Models;
using ClipVault.Core.Services;
using ClipVault.Core.Storage;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;
using Xunit;

namespace ClipVault.Tests;

public sealed class ClipVaultCoreTests : IDisposable
{
    private readonly string _tempDir;

    public ClipVaultCoreTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"ClipVaultTests_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempDir))
                Directory.Delete(_tempDir, recursive: true);
        }
        catch
        {
            // Ignore temp cleanup race
        }
    }

    [Fact]
    public void Storage_CreatesExpectedDirectoryStructure()
    {
        var storage = new LocalStorageService(_tempDir);

        Assert.True(Directory.Exists(storage.HistoryDirectory));
        Assert.True(Directory.Exists(storage.ImagesDirectory));
        Assert.True(Directory.Exists(storage.FilesDirectory));
        Assert.True(Directory.Exists(storage.SettingsDirectory));
        Assert.True(Directory.Exists(storage.BackupsDirectory));
    }

    [Fact]
    public async Task History_PersistsAcrossRestart_AndDeduplicatesConsecutive()
    {
        var storage1 = new LocalStorageService(_tempDir);
        var store1 = new ClipboardHistoryStore(storage1);
        await store1.InitializeAsync();

        var item1 = CreateTextItem("Hello ClipVault!");
        await store1.AddCapturedItemAsync(item1);

        // Consecutive duplicate should NOT add a second entry
        var dup = CreateTextItem("Hello ClipVault!");
        await store1.AddCapturedItemAsync(dup);
        Assert.Single(store1.Items);

        // Distinct item adds normally
        var item2 = CreateTextItem("https://example.com/docs");
        await store1.AddCapturedItemAsync(item2);
        Assert.Equal(2, store1.Items.Count);

        // Simulate app restart
        var storage2 = new LocalStorageService(_tempDir);
        var store2 = new ClipboardHistoryStore(storage2);
        await store2.InitializeAsync();

        Assert.Equal(2, store2.Items.Count);
        Assert.Contains(store2.Items, i => i.TextContent == "Hello ClipVault!");
        Assert.Contains(store2.Items, i => i.ContentType == ClipboardContentType.Url);
    }

    [Fact]
    public void ContentClassifier_DetectsUrlsCodeHtmlAndPlainText()
    {
        Assert.Equal(ClipboardContentType.Url, ContentClassifier.ClassifyText("https://learn.microsoft.com/en-us/windows/apps/winui/").Type);

        var (csType, csLang) = ContentClassifier.ClassifyText("using System;\npublic class Demo { public void Run() {} }");
        Assert.Equal(ClipboardContentType.CodeSnippet, csType);
        Assert.Equal("C#", csLang);

        var (jsonType, jsonLang) = ContentClassifier.ClassifyText("{\n  \"name\": \"ClipVault\",\n  \"offline\": true\n}");
        Assert.Equal(ClipboardContentType.CodeSnippet, jsonType);
        Assert.Equal("JSON", jsonLang);

        var (sqlType, sqlLang) = ContentClassifier.ClassifyText("SELECT id, title FROM items WHERE pinned = 1");
        Assert.Equal(ClipboardContentType.CodeSnippet, sqlType);
        Assert.Equal("SQL", sqlLang);

        var (plainType, _) = ContentClassifier.ClassifyText("Just a regular note for later.");
        Assert.Equal(ClipboardContentType.PlainText, plainType);
    }

    [Fact]
    public async Task Pinning_ProtectsItemsFromExpirationAndClearUnpinned()
    {
        var storage = new LocalStorageService(_tempDir);
        var store = new ClipboardHistoryStore(storage);
        await store.InitializeAsync();

        var oldPinned = CreateTextItem("Important pinned note");
        oldPinned.IsPinned = true;
        oldPinned.CreatedAtUtc = DateTimeOffset.UtcNow.AddDays(-45);
        oldPinned.LastUsedAtUtc = DateTimeOffset.UtcNow.AddDays(-45);

        var oldUnpinned = CreateTextItem("Old disposable note");
        oldUnpinned.CreatedAtUtc = DateTimeOffset.UtcNow.AddDays(-45);
        oldUnpinned.LastUsedAtUtc = DateTimeOffset.UtcNow.AddDays(-45);

        var freshUnpinned = CreateTextItem("Fresh note");

        await store.ReplaceAllAsync(new List<ClipboardItem> { oldPinned, oldUnpinned, freshUnpinned });

        // Apply 30-day expiration
        store.Settings.ExpirationMode = ExpirationMode.Days30;
        store.Settings.ProtectPinnedFromExpiration = true;
        await store.UpdateSettingsAsync(store.Settings);

        Assert.Equal(2, store.Items.Count);
        Assert.Contains(store.Items, i => i.Id == oldPinned.Id);
        Assert.Contains(store.Items, i => i.Id == freshUnpinned.Id);

        // Clear unpinned should still keep pinned item
        await store.ClearUnpinnedAsync();
        Assert.Single(store.Items);
        Assert.Equal(oldPinned.Id, store.Items[0].Id);
    }

    [Fact]
    public async Task CorruptedHistoryFile_RecoversFromLatestBackupGracefully()
    {
        var storage = new LocalStorageService(_tempDir);
        var store = new ClipboardHistoryStore(storage);
        await store.InitializeAsync();

        await store.AddCapturedItemAsync(CreateTextItem("Backed up item"));
        await store.BackupAsync();

        // Corrupt history.json deliberately
        await File.WriteAllTextAsync(storage.HistoryFilePath, "{ CORRUPTED JSON !!!");

        var storage2 = new LocalStorageService(_tempDir);
        var recovered = await storage2.LoadHistoryAsync();

        Assert.True(storage2.LastHistoryLoadRecoveredFromCorruption);
        Assert.Single(recovered);
        Assert.Equal("Backed up item", recovered[0].TextContent);
    }

    [Fact]
    public async Task ImageSave_GeneratesThumbnail_AndExportImportRoundTrips()
    {
        var storage = new LocalStorageService(_tempDir);
        var pngBytes = await CreateTestPngBytesAsync(400, 200);

        var imgItem = await storage.SaveImageItemAsync(pngBytes, "mspaint");
        Assert.Equal(ClipboardContentType.Image, imgItem.ContentType);
        Assert.Equal(400, imgItem.ImageWidth);
        Assert.Equal(200, imgItem.ImageHeight);
        Assert.True(File.Exists(storage.ResolveImagePath(imgItem.ImageFileName)));
        Assert.True(File.Exists(storage.ResolveImagePath(imgItem.ThumbnailFileName)));

        // Export to JSON
        var exportPath = Path.Combine(_tempDir, "export.json");
        var snippets = new List<SnippetItem>
        {
            new() { Title = "Greeting", Content = "Hello team!", Category = "Email", Tags = new() { "work" } }
        };
        await storage.ExportAsync(exportPath, new List<ClipboardItem> { imgItem }, snippets);
        Assert.True(File.Exists(exportPath));

        // Import into a brand new clean storage directory
        var cleanDir = Path.Combine(_tempDir, "clean-pc");
        var cleanStorage = new LocalStorageService(cleanDir);
        var result = await cleanStorage.ImportAsync(exportPath, new List<ClipboardItem>(), new List<SnippetItem>());

        Assert.Equal(1, result.ImportedHistoryCount);
        Assert.Equal(1, result.ImportedSnippetCount);
        Assert.True(File.Exists(cleanStorage.ResolveImagePath(result.MergedHistory[0].ImageFileName)));
        Assert.True(File.Exists(cleanStorage.ResolveImagePath(result.MergedHistory[0].ThumbnailFileName)));
    }

    [Fact]
    public async Task SearchAndFilters_WorkForHistoryAndSnippets()
    {
        var items = new List<ClipboardItem>
        {
            CreateTextItem("Deploy script for Windows", isPinned: true, tags: new() { "devops" }),
            CreateTextItem("https://github.com/microsoft/WindowsAppSDK"),
            new()
            {
                ContentType = ClipboardContentType.Files,
                Title = "report.pdf",
                FilePaths = new() { @"C:\Docs\report.pdf" },
                PreviewText = "report.pdf",
                CreatedAtUtc = DateTimeOffset.UtcNow.AddDays(-10),
                LastUsedAtUtc = DateTimeOffset.UtcNow.AddDays(-10)
            }
        };

        var byQuery = SearchService.FilterHistory(items, new SearchFilter { Query = "devops" });
        Assert.Single(byQuery);

        var byType = SearchService.FilterHistory(items, new SearchFilter { ContentType = ClipboardContentType.Url });
        Assert.Single(byType);

        var byPinned = SearchService.FilterHistory(items, new SearchFilter { PinnedOnly = true });
        Assert.Single(byPinned);

        var byLast7Days = SearchService.FilterHistory(items, new SearchFilter { DateFilter = DateFilterMode.Last7Days });
        Assert.Equal(2, byLast7Days.Count);

        var storage = new LocalStorageService(_tempDir);
        var snippetService = new SnippetService(storage);
        await snippetService.AddOrUpdateAsync(new SnippetItem
        {
            Title = "Git Force Lease",
            Content = "git push --force-with-lease",
            Category = "Commands",
            Tags = new() { "git" },
            IsFavorite = true
        });

        var foundSnippets = SearchService.FilterSnippets(snippetService.Snippets, "git", "Commands", favoritesOnly: true);
        Assert.Single(foundSnippets);
    }

    [Fact]
    public async Task Settings_PersistAcrossRestart()
    {
        var storage1 = new LocalStorageService(_tempDir);
        var settings = await storage1.LoadSettingsAsync();
        settings.Theme = AppThemeMode.Dark;
        settings.ExpirationMode = ExpirationMode.Days90;
        settings.OpenWidgetShortcut = ShortcutBinding.AltShiftV();
        settings.ExcludedApplications.Add("MySecretApp");
        await storage1.SaveSettingsAsync(settings);

        var storage2 = new LocalStorageService(_tempDir);
        var reloaded = await storage2.LoadSettingsAsync();
        Assert.Equal(AppThemeMode.Dark, reloaded.Theme);
        Assert.Equal(ExpirationMode.Days90, reloaded.ExpirationMode);
        Assert.Equal("Alt + Shift + V", reloaded.OpenWidgetShortcut.DisplayText);
        Assert.Contains("MySecretApp", reloaded.ExcludedApplications);
    }

    [Fact]
    public void StartupService_TogglesCurrentUserRegistryWithoutAdmin()
    {
        var startup = new StartupService("ClipVault_UnitTest_Temp");
        try
        {
            Assert.True(startup.SetEnabled(true, @"C:\Test\ClipVault.App.exe", startMinimized: true));
            Assert.True(startup.IsEnabled());

            Assert.True(startup.SetEnabled(false));
            Assert.False(startup.IsEnabled());
        }
        finally
        {
            startup.SetEnabled(false);
        }
    }

    [Fact]
    public async Task OcrService_RunsLocallyWithoutCrashing()
    {
        var ocr = new OcrService();
        var pngBytes = await CreateTestPngBytesAsync(200, 80);
        var imgPath = Path.Combine(_tempDir, "ocr_test.png");
        await File.WriteAllBytesAsync(imgPath, pngBytes);

        var result = await ocr.ExtractTextFromFileAsync(imgPath);
        Assert.NotNull(result);
        // On a solid test image, OCR succeeds with empty text (or reports language pack status cleanly)
        Assert.True(result.Success || !string.IsNullOrWhiteSpace(result.ErrorMessage));
    }

    private static ClipboardItem CreateTextItem(string text, bool isPinned = false, List<string>? tags = null)
    {
        var (ct, lang) = ContentClassifier.ClassifyText(text);
        var item = new ClipboardItem
        {
            ContentType = ct,
            TextContent = text,
            PreviewText = ContentClassifier.BuildPreview(text),
            ContentHash = ContentClassifier.ComputeHash(text),
            CodeLanguageHint = lang,
            IsPinned = isPinned,
            Tags = tags ?? new List<string>(),
            ByteSize = System.Text.Encoding.UTF8.GetByteCount(text)
        };
        item.Title = ContentClassifier.BuildTitle(item);
        return item;
    }

    private static async Task<byte[]> CreateTestPngBytesAsync(int width, int height)
    {
        var pixels = new byte[width * height * 4];
        for (int i = 0; i < pixels.Length; i += 4)
        {
            pixels[i] = 212;     // B
            pixels[i + 1] = 120; // G
            pixels[i + 2] = 0;   // R
            pixels[i + 3] = 255; // A
        }

        using var ras = new InMemoryRandomAccessStream();
        var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, ras);
        encoder.SetPixelData(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied, (uint)width, (uint)height, 96, 96, pixels);
        await encoder.FlushAsync();

        ras.Seek(0);
        var bytes = new byte[ras.Size];
        await ras.ReadAsync(bytes.AsBuffer(), (uint)bytes.Length, InputStreamOptions.None);
        return bytes;
    }
}
