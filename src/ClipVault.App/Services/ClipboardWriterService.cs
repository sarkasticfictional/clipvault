using System.Runtime.InteropServices;
using System.Text;
using ClipVault.App.Native;
using ClipVault.Core.Models;
using ClipVault.Core.Services;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

namespace ClipVault.App.Services;

/// <summary>
/// Restores ClipVault items back to the Windows clipboard and provides optional safe Paste Now.
/// </summary>
public sealed class ClipboardWriterService
{
    private readonly ClipboardMonitorService _monitor;
    private readonly ClipboardHistoryStore _store;
    private readonly uint _cfHtml;
    private readonly uint _cfPng;

    public IntPtr LastExternalForegroundWindow { get; private set; }

    public ClipboardWriterService(ClipboardMonitorService monitor, ClipboardHistoryStore store)
    {
        _monitor = monitor;
        _store = store;
        _cfHtml = NativeMethods.RegisterClipboardFormatW("HTML Format");
        _cfPng = NativeMethods.RegisterClipboardFormatW("PNG");
    }

    public void CaptureExternalForegroundWindow(IntPtr ownMainHwnd, IntPtr ownWidgetHwnd)
    {
        var fg = NativeMethods.GetForegroundWindow();
        if (fg != IntPtr.Zero && fg != ownMainHwnd && fg != ownWidgetHwnd)
        {
            LastExternalForegroundWindow = fg;
        }
    }

    public async Task<bool> CopyTextAsync(string text, string? html = null)
    {
        _monitor.SuppressNextCapture(900);
        for (int i = 0; i < 5; i++)
        {
            if (NativeMethods.OpenClipboard(IntPtr.Zero))
            {
                try
                {
                    NativeMethods.EmptyClipboard();
                    SetUnicodeTextInternal(text);
                    if (!string.IsNullOrWhiteSpace(html))
                    {
                        SetUtf8FormatInternal(_cfHtml, html);
                    }
                    return true;
                }
                finally
                {
                    NativeMethods.CloseClipboard();
                }
            }
            await Task.Delay(30);
        }
        return false;
    }

    public async Task<bool> CopyItemAsync(ClipboardItem item)
    {
        bool ok = item.ContentType switch
        {
            ClipboardContentType.Image => await CopyImageItemAsync(item),
            ClipboardContentType.Files => await CopyFilesAsync(item.FilePaths),
            _ => await CopyTextAsync(item.TextContent ?? string.Empty, item.HtmlContent)
        };

        if (ok)
        {
            await _store.MarkUsedAsync(item.Id);
        }
        return ok;
    }

    public async Task<bool> PasteNowAsync(ClipboardItem item, Action? hideUiAction = null)
    {
        bool copied = await CopyItemAsync(item);
        if (!copied) return false;

        hideUiAction?.Invoke();

        if (LastExternalForegroundWindow != IntPtr.Zero)
        {
            NativeMethods.SetForegroundWindow(LastExternalForegroundWindow);
            await Task.Delay(120);
            SendCtrlV();
            return true;
        }

        return false;
    }

    public async Task<bool> PasteTextNowAsync(string text, Action? hideUiAction = null)
    {
        bool copied = await CopyTextAsync(text);
        if (!copied) return false;

        hideUiAction?.Invoke();

        if (LastExternalForegroundWindow != IntPtr.Zero)
        {
            NativeMethods.SetForegroundWindow(LastExternalForegroundWindow);
            await Task.Delay(120);
            SendCtrlV();
            return true;
        }
        return false;
    }

    private async Task<bool> CopyImageItemAsync(ClipboardItem item)
    {
        var path = _store.Storage.ResolveImagePath(item.ImageFileName);
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return false;

        var pngBytes = await File.ReadAllBytesAsync(path);
        var dibBytes = await ConvertPngToDibAsync(pngBytes);

        _monitor.SuppressNextCapture(900);
        for (int i = 0; i < 5; i++)
        {
            if (NativeMethods.OpenClipboard(IntPtr.Zero))
            {
                try
                {
                    NativeMethods.EmptyClipboard();
                    SetBytesInternal(_cfPng, pngBytes);
                    if (dibBytes != null)
                    {
                        SetBytesInternal(NativeMethods.CF_DIB, dibBytes);
                    }
                    return true;
                }
                finally
                {
                    NativeMethods.CloseClipboard();
                }
            }
            await Task.Delay(30);
        }
        return false;
    }

    private async Task<bool> CopyFilesAsync(List<string> filePaths)
    {
        if (filePaths == null || filePaths.Count == 0) return false;

        // Build DROPFILES struct + double-null-terminated UTF-16LE file paths
        var sb = new StringBuilder();
        foreach (var path in filePaths)
        {
            sb.Append(path);
            sb.Append('\0');
        }
        sb.Append('\0');

        var pathBytes = Encoding.Unicode.GetBytes(sb.ToString());
        int headerSize = Marshal.SizeOf<NativeMethods.DROPFILES>();
        var buffer = new byte[headerSize + pathBytes.Length];

        var dropFiles = new NativeMethods.DROPFILES
        {
            pFiles = (uint)headerSize,
            fWide = 1
        };

        var tmpPtr = Marshal.AllocHGlobal(headerSize);
        try
        {
            Marshal.StructureToPtr(dropFiles, tmpPtr, false);
            Marshal.Copy(tmpPtr, buffer, 0, headerSize);
        }
        finally
        {
            Marshal.FreeHGlobal(tmpPtr);
        }
        System.Buffer.BlockCopy(pathBytes, 0, buffer, headerSize, pathBytes.Length);

        _monitor.SuppressNextCapture(900);
        for (int i = 0; i < 5; i++)
        {
            if (NativeMethods.OpenClipboard(IntPtr.Zero))
            {
                try
                {
                    NativeMethods.EmptyClipboard();
                    SetBytesInternal(NativeMethods.CF_HDROP, buffer);
                    return true;
                }
                finally
                {
                    NativeMethods.CloseClipboard();
                }
            }
            await Task.Delay(30);
        }
        return false;
    }

    private static async Task<byte[]?> ConvertPngToDibAsync(byte[] pngBytes)
    {
        try
        {
            using var inRas = new InMemoryRandomAccessStream();
            using (var writer = new DataWriter(inRas.GetOutputStreamAt(0)))
            {
                writer.WriteBytes(pngBytes);
                await writer.StoreAsync();
                await writer.FlushAsync();
                writer.DetachStream();
            }
            inRas.Seek(0);

            var decoder = await BitmapDecoder.CreateAsync(inRas);
            using var bitmap = await decoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied);

            using var outRas = new InMemoryRandomAccessStream();
            var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.BmpEncoderId, outRas);
            encoder.SetSoftwareBitmap(bitmap);
            await encoder.FlushAsync();

            outRas.Seek(0);
            var bmpBytes = new byte[outRas.Size];
            using (var reader = new DataReader(outRas.GetInputStreamAt(0)))
            {
                await reader.LoadAsync((uint)bmpBytes.Length);
                reader.ReadBytes(bmpBytes);
                reader.DetachStream();
            }

            // Strip 14-byte BITMAPFILEHEADER to get CF_DIB
            if (bmpBytes.Length <= 14) return null;
            var dib = new byte[bmpBytes.Length - 14];
            System.Buffer.BlockCopy(bmpBytes, 14, dib, 0, dib.Length);
            return dib;
        }
        catch
        {
            return null;
        }
    }

    private static void SetUnicodeTextInternal(string text)
    {
        var bytes = Encoding.Unicode.GetBytes(text + "\0");
        SetBytesInternal(NativeMethods.CF_UNICODETEXT, bytes);
    }

    private static void SetUtf8FormatInternal(uint format, string text)
    {
        var bytes = Encoding.UTF8.GetBytes(text + "\0");
        SetBytesInternal(format, bytes);
    }

    private static void SetBytesInternal(uint format, byte[] data)
    {
        var hGlobal = NativeMethods.GlobalAlloc(NativeMethods.GHND, (UIntPtr)data.Length);
        if (hGlobal == IntPtr.Zero) return;
        var ptr = NativeMethods.GlobalLock(hGlobal);
        if (ptr == IntPtr.Zero)
        {
            NativeMethods.GlobalFree(hGlobal);
            return;
        }
        try
        {
            Marshal.Copy(data, 0, ptr, data.Length);
        }
        finally
        {
            NativeMethods.GlobalUnlock(hGlobal);
        }

        if (NativeMethods.SetClipboardData(format, hGlobal) == IntPtr.Zero)
        {
            NativeMethods.GlobalFree(hGlobal);
        }
    }

    private static void SendCtrlV()
    {
        var inputs = new NativeMethods.INPUT[6];

        // Ensure Alt/Shift aren't stuck from a global hotkey
        inputs[0] = KeyInput(NativeMethods.VK_MENU, NativeMethods.KEYEVENTF_KEYUP);
        inputs[1] = KeyInput(NativeMethods.VK_SHIFT, NativeMethods.KEYEVENTF_KEYUP);
        inputs[2] = KeyInput(NativeMethods.VK_CONTROL, 0);
        inputs[3] = KeyInput(NativeMethods.VK_V, 0);
        inputs[4] = KeyInput(NativeMethods.VK_V, NativeMethods.KEYEVENTF_KEYUP);
        inputs[5] = KeyInput(NativeMethods.VK_CONTROL, NativeMethods.KEYEVENTF_KEYUP);

        NativeMethods.SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<NativeMethods.INPUT>());
    }

    private static NativeMethods.INPUT KeyInput(ushort vk, uint flags) => new()
    {
        type = NativeMethods.INPUT_KEYBOARD,
        U = new NativeMethods.InputUnion
        {
            ki = new NativeMethods.KEYBDINPUT { wVk = vk, dwFlags = flags }
        }
    };
}
