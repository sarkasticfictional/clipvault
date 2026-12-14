using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

namespace ClipVault.Core.Services;

public sealed record ImageMetadataResult(int Width, int Height, string Format, long ByteSize);

public sealed class ImageService
{
    public async Task<ImageMetadataResult> SaveImageAndThumbnailAsync(
        byte[] imageBytes,
        string fullImagePath,
        string thumbnailPath,
        uint maxThumbDimension = 320)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(fullImagePath)!);

        using var inputStream = new InMemoryRandomAccessStream();
        using (var writer = new DataWriter(inputStream.GetOutputStreamAt(0)))
        {
            writer.WriteBytes(imageBytes);
            await writer.StoreAsync();
            await writer.FlushAsync();
            writer.DetachStream();
        }
        inputStream.Seek(0);

        var decoder = await BitmapDecoder.CreateAsync(inputStream);
        int width = (int)decoder.PixelWidth;
        int height = (int)decoder.PixelHeight;
        string format = decoder.DecoderInformation?.CodecId == BitmapDecoder.PngDecoderId ? "PNG" :
                        decoder.DecoderInformation?.CodecId == BitmapDecoder.JpegDecoderId ? "JPEG" :
                        decoder.DecoderInformation?.CodecId == BitmapDecoder.BmpDecoderId ? "BMP" : "PNG";

        using var softwareBitmap = await decoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied);

        // Save full image as PNG atomically
        var tmpFull = fullImagePath + ".tmp";
        using (var outFs = new FileStream(tmpFull, FileMode.Create, FileAccess.ReadWrite, FileShare.None))
        using (var outRas = outFs.AsRandomAccessStream())
        {
            var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, outRas);
            encoder.SetSoftwareBitmap(softwareBitmap);
            await encoder.FlushAsync();
        }
        File.Move(tmpFull, fullImagePath, overwrite: true);

        // Generate thumbnail
        var scale = Math.Min(1.0, (double)maxThumbDimension / Math.Max(1, Math.Max(width, height)));
        uint thumbW = Math.Max(1, (uint)Math.Round(width * scale));
        uint thumbH = Math.Max(1, (uint)Math.Round(height * scale));

        var tmpThumb = thumbnailPath + ".tmp";
        using (var thumbFs = new FileStream(tmpThumb, FileMode.Create, FileAccess.ReadWrite, FileShare.None))
        using (var thumbRas = thumbFs.AsRandomAccessStream())
        {
            var thumbEncoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, thumbRas);
            thumbEncoder.SetSoftwareBitmap(softwareBitmap);
            thumbEncoder.BitmapTransform.ScaledWidth = thumbW;
            thumbEncoder.BitmapTransform.ScaledHeight = thumbH;
            thumbEncoder.BitmapTransform.InterpolationMode = BitmapInterpolationMode.Fant;
            await thumbEncoder.FlushAsync();
        }
        File.Move(tmpThumb, thumbnailPath, overwrite: true);

        var fileInfo = new FileInfo(fullImagePath);
        return new ImageMetadataResult(width, height, "PNG", fileInfo.Length);
    }

    public async Task CopyImageFileToAsync(string sourcePath, string destinationPath)
    {
        if (!File.Exists(sourcePath))
            throw new FileNotFoundException("Image file not found.", sourcePath);

        Directory.CreateDirectory(Path.GetDirectoryName(destinationPath)!);
        await using var src = new FileStream(sourcePath, FileMode.Open, FileAccess.Read, FileShare.Read);
        await using var dst = new FileStream(destinationPath, FileMode.Create, FileAccess.Write, FileShare.None);
        await src.CopyToAsync(dst);
    }
}
