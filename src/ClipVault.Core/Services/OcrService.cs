using Windows.Graphics.Imaging;
using Windows.Media.Ocr;

namespace ClipVault.Core.Services;

public sealed record OcrResult(bool Success, string Text, string? ErrorMessage = null);

/// <summary>
/// Extracts text locally from saved clipboard images using the built-in Windows OCR engine.
/// Operates 100% offline with zero network calls.
/// </summary>
public sealed class OcrService
{
    public bool IsSupported()
    {
        try
        {
            return OcrEngine.TryCreateFromUserProfileLanguages() != null
                   || OcrEngine.AvailableRecognizerLanguages.Count > 0;
        }
        catch
        {
            return false;
        }
    }

    public async Task<OcrResult> ExtractTextFromFileAsync(string imagePath)
    {
        if (string.IsNullOrWhiteSpace(imagePath) || !File.Exists(imagePath))
        {
            return new OcrResult(false, string.Empty, "Image file not found.");
        }

        try
        {
            var engine = OcrEngine.TryCreateFromUserProfileLanguages();
            if (engine == null && OcrEngine.AvailableRecognizerLanguages.Count > 0)
            {
                engine = OcrEngine.TryCreateFromLanguage(OcrEngine.AvailableRecognizerLanguages[0]);
            }

            if (engine == null)
            {
                return new OcrResult(false, string.Empty,
                    "Windows OCR is not available for the installed display languages. Install a Windows OCR language pack in Windows Settings.");
            }

            using var stream = File.OpenRead(imagePath);
            using var randomAccessStream = stream.AsRandomAccessStream();
            var decoder = await BitmapDecoder.CreateAsync(randomAccessStream);
            using var bitmap = await decoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied);

            var result = await engine.RecognizeAsync(bitmap);
            var lines = result.Lines.Select(l => l.Text.Trim()).Where(t => !string.IsNullOrEmpty(t));
            var text = string.Join(Environment.NewLine, lines);

            return string.IsNullOrWhiteSpace(text)
                ? new OcrResult(true, string.Empty, "No readable text detected in this image.")
                : new OcrResult(true, text);
        }
        catch (Exception ex)
        {
            return new OcrResult(false, string.Empty, $"OCR failed: {ex.Message}");
        }
    }
}
