using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using ClipVault.App.Native;
using ClipVault.Core.Models;
using ClipVault.Core.Services;

namespace ClipVault.App.Services;

/// <summary>
/// Event-driven native Win32 clipboard monitor (AddClipboardFormatListener).
/// Uses zero background polling and runs continuously while minimized to system tray.
/// </summary>
public sealed class ClipboardMonitorService : IDisposable
{
    private readonly MessageWindow _messageWindow;
    private readonly ClipboardHistoryStore _store;
    private readonly uint _cfHtml;
    private readonly uint _cfPng;
    private readonly SemaphoreSlim _captureLock = new(1, 1);

    private bool _listening;
    private bool _isPaused;
    private bool _disposed;
    private DateTimeOffset _suppressUntilUtc = DateTimeOffset.MinValue;

    public bool IsPaused
    {
        get => _isPaused;
        set
        {
            if (_isPaused == value) return;
            _isPaused = value;
            PauseStateChanged?.Invoke(this, _isPaused);
        }
    }

    public bool IsActivelyMonitoring => _listening && !_isPaused && _store.Settings.MonitoringEnabled;

    public event EventHandler<bool>? PauseStateChanged;
    public event EventHandler<ClipboardItem>? ItemCaptured;

    public ClipboardMonitorService(MessageWindow messageWindow, ClipboardHistoryStore store)
    {
        _messageWindow = messageWindow;
        _store = store;
        _cfHtml = NativeMethods.RegisterClipboardFormatW("HTML Format");
        _cfPng = NativeMethods.RegisterClipboardFormatW("PNG");
    }

    public void Start()
    {
        if (_listening || _messageWindow.Hwnd == IntPtr.Zero) return;
        _messageWindow.ClipboardUpdated += OnClipboardUpdated;
        _listening = NativeMethods.AddClipboardFormatListener(_messageWindow.Hwnd);
    }

    public void Stop()
    {
        if (!_listening) return;
        _messageWindow.ClipboardUpdated -= OnClipboardUpdated;
        if (_messageWindow.Hwnd != IntPtr.Zero)
        {
            NativeMethods.RemoveClipboardFormatListener(_messageWindow.Hwnd);
        }
        _listening = false;
    }

    /// <summary>
    /// Temporarily suppresses capture when ClipVault itself writes to the Windows clipboard.
    /// </summary>
    public void SuppressNextCapture(int milliseconds = 700)
    {
        _suppressUntilUtc = DateTimeOffset.UtcNow.AddMilliseconds(milliseconds);
    }

    private async void OnClipboardUpdated(object? sender, EventArgs e)
    {
        if (_disposed || !IsActivelyMonitoring) return;
        if (DateTimeOffset.UtcNow < _suppressUntilUtc) return;

        if (!await _captureLock.WaitAsync(0)) return;
        try
        {
            var sourceApp = GetForegroundProcessName();
            if (IsAppExcluded(sourceApp)) return;

            var settings = _store.Settings;
            var captured = await TryReadClipboardWithRetryAsync(sourceApp, settings);
            if (captured != null)
            {
                var saved = await _store.AddCapturedItemAsync(captured);
                if (saved != null)
                {
                    ItemCaptured?.Invoke(this, saved);
                }
            }
        }
        catch
        {
            // Never crash background clipboard monitoring on transient clipboard lock or malformed payloads
        }
        finally
        {
            _captureLock.Release();
        }
    }

    private bool IsAppExcluded(string? processName)
    {
        if (string.IsNullOrWhiteSpace(processName)) return false;

        // Never capture from ClipVault itself
        if (processName.Equals("ClipVault.App", StringComparison.OrdinalIgnoreCase) ||
            processName.Equals("ClipVault", StringComparison.OrdinalIgnoreCase))
        {
            return false; // Self-writes are handled by SuppressNextCapture; edits/copies inside ClipVault can be suppressed explicitly
        }

        return _store.Settings.ExcludedApplications.Any(excluded =>
            !string.IsNullOrWhiteSpace(excluded) &&
            (processName.Equals(excluded.Trim(), StringComparison.OrdinalIgnoreCase) ||
             processName.Equals(Path.GetFileNameWithoutExtension(excluded.Trim()), StringComparison.OrdinalIgnoreCase)));
    }

    private async Task<ClipboardItem?> TryReadClipboardWithRetryAsync(string? sourceApp, AppSettings settings)
    {
        for (int attempt = 0; attempt < 5; attempt++)
        {
            if (NativeMethods.OpenClipboard(_messageWindow.Hwnd))
            {
                try
                {
                    // 1. Files (CF_HDROP)
                    if (settings.CaptureFiles && NativeMethods.IsClipboardFormatAvailable(NativeMethods.CF_HDROP))
                    {
                        var files = ReadDropFiles();
                        if (files.Count > 0)
                        {
                            var joined = string.Join("\n", files);
                            var item = new ClipboardItem
                            {
                                ContentType = ClipboardContentType.Files,
                                FilePaths = files,
                                TextContent = joined,
                                PreviewText = string.Join(", ", files.Select(Path.GetFileName)),
                                ContentHash = ContentClassifier.ComputeHash("FILES:" + joined),
                                ByteSize = Encoding.UTF8.GetByteCount(joined),
                                SourceApp = sourceApp,
                                CreatedAtUtc = DateTimeOffset.UtcNow,
                                LastUsedAtUtc = DateTimeOffset.UtcNow
                            };
                            item.Title = ContentClassifier.BuildTitle(item);
                            return item;
                        }
                    }

                    // 2. Images (PNG or DIB)
                    if (settings.CaptureImages && !settings.DisableImageRecording &&
                        (NativeMethods.IsClipboardFormatAvailable(_cfPng) ||
                         NativeMethods.IsClipboardFormatAvailable(NativeMethods.CF_DIB) ||
                         NativeMethods.IsClipboardFormatAvailable(NativeMethods.CF_DIBV5)))
                    {
                        byte[]? imgBytes = ReadImageBytes();
                        if (imgBytes != null && imgBytes.Length > 0 && imgBytes.Length <= 40 * 1024 * 1024)
                        {
                            // Close clipboard before async disk/imaging work
                            NativeMethods.CloseClipboard();
                            return await _store.Storage.SaveImageItemAsync(imgBytes, sourceApp);
                        }
                    }

                    // 3. Text & optional HTML
                    if (NativeMethods.IsClipboardFormatAvailable(NativeMethods.CF_UNICODETEXT))
                    {
                        var text = ReadUnicodeText();
                        string? html = settings.CaptureHtml && NativeMethods.IsClipboardFormatAvailable(_cfHtml)
                            ? ReadUtf8ClipboardFormat(_cfHtml)
                            : null;

                        if (!string.IsNullOrEmpty(text))
                        {
                            long maxBytes = Math.Max(64, settings.MaxTextItemSizeKb) * 1024L;
                            int textBytes = Encoding.UTF8.GetByteCount(text);
                            if (textBytes > maxBytes)
                            {
                                // Safely truncate oversized text to avoid OOM / excessive disk writes
                                text = text[..Math.Min(text.Length, (int)(maxBytes / 2))] + "\n… [truncated due to size limit]";
                                textBytes = Encoding.UTF8.GetByteCount(text);
                            }

                            var (contentType, langHint) = ContentClassifier.ClassifyText(text, html);

                            if (contentType == ClipboardContentType.PlainText && !settings.CaptureText) return null;
                            if (contentType == ClipboardContentType.Url && !settings.CaptureUrls) return null;
                            if (contentType == ClipboardContentType.CodeSnippet && !settings.CaptureCode) return null;
                            if (contentType == ClipboardContentType.Html && !settings.CaptureHtml) contentType = ClipboardContentType.PlainText;

                            var item = new ClipboardItem
                            {
                                ContentType = contentType,
                                TextContent = text,
                                HtmlContent = contentType == ClipboardContentType.Html ? html : null,
                                PreviewText = ContentClassifier.BuildPreview(text),
                                ContentHash = ContentClassifier.ComputeHash(text),
                                ByteSize = textBytes,
                                SourceApp = sourceApp,
                                CodeLanguageHint = langHint,
                                CreatedAtUtc = DateTimeOffset.UtcNow,
                                LastUsedAtUtc = DateTimeOffset.UtcNow
                            };
                            item.Title = ContentClassifier.BuildTitle(item);
                            return item;
                        }
                    }

                    return null;
                }
                finally
                {
                    NativeMethods.CloseClipboard();
                }
            }

            await Task.Delay(35);
        }

        return null;
    }

    private static List<string> ReadDropFiles()
    {
        var list = new List<string>();
        var hDrop = NativeMethods.GetClipboardData(NativeMethods.CF_HDROP);
        if (hDrop == IntPtr.Zero) return list;

        uint count = NativeMethods.DragQueryFileW(hDrop, 0xFFFFFFFF, null, 0);
        for (uint i = 0; i < count && i < 200; i++)
        {
            uint len = NativeMethods.DragQueryFileW(hDrop, i, null, 0);
            if (len == 0) continue;
            var sb = new StringBuilder((int)len + 1);
            NativeMethods.DragQueryFileW(hDrop, i, sb, len + 1);
            list.Add(sb.ToString());
        }
        return list;
    }

    private static string? ReadUnicodeText()
    {
        var handle = NativeMethods.GetClipboardData(NativeMethods.CF_UNICODETEXT);
        if (handle == IntPtr.Zero) return null;
        var ptr = NativeMethods.GlobalLock(handle);
        if (ptr == IntPtr.Zero) return null;
        try
        {
            return Marshal.PtrToStringUni(ptr);
        }
        finally
        {
            NativeMethods.GlobalUnlock(handle);
        }
    }

    private static string? ReadUtf8ClipboardFormat(uint format)
    {
        var handle = NativeMethods.GetClipboardData(format);
        if (handle == IntPtr.Zero) return null;
        var size = (int)NativeMethods.GlobalSize(handle);
        if (size <= 0 || size > 4 * 1024 * 1024) return null;

        var ptr = NativeMethods.GlobalLock(handle);
        if (ptr == IntPtr.Zero) return null;
        try
        {
            var bytes = new byte[size];
            Marshal.Copy(ptr, bytes, 0, size);
            int nullIdx = Array.IndexOf(bytes, (byte)0);
            int len = nullIdx >= 0 ? nullIdx : bytes.Length;
            return Encoding.UTF8.GetString(bytes, 0, len);
        }
        finally
        {
            NativeMethods.GlobalUnlock(handle);
        }
    }

    private byte[]? ReadImageBytes()
    {
        // Prefer PNG clipboard format if available (preserves alpha & smaller)
        if (NativeMethods.IsClipboardFormatAvailable(_cfPng))
        {
            var pngHandle = NativeMethods.GetClipboardData(_cfPng);
            if (pngHandle != IntPtr.Zero)
            {
                var size = (int)NativeMethods.GlobalSize(pngHandle);
                if (size > 0 && size <= 40 * 1024 * 1024)
                {
                    var ptr = NativeMethods.GlobalLock(pngHandle);
                    if (ptr != IntPtr.Zero)
                    {
                        try
                        {
                            var bytes = new byte[size];
                            Marshal.Copy(ptr, bytes, 0, size);
                            return bytes;
                        }
                        finally
                        {
                            NativeMethods.GlobalUnlock(pngHandle);
                        }
                    }
                }
            }
        }

        // Fall back to CF_DIB and wrap with a 14-byte BITMAPFILEHEADER so WinRT BitmapDecoder can decode it
        uint dibFormat = NativeMethods.IsClipboardFormatAvailable(NativeMethods.CF_DIB)
            ? NativeMethods.CF_DIB
            : NativeMethods.CF_DIBV5;

        var hDib = NativeMethods.GetClipboardData(dibFormat);
        if (hDib == IntPtr.Zero) return null;
        var dibSize = (int)NativeMethods.GlobalSize(hDib);
        if (dibSize < 40 || dibSize > 40 * 1024 * 1024) return null;

        var pDib = NativeMethods.GlobalLock(hDib);
        if (pDib == IntPtr.Zero) return null;
        try
        {
            var dibBytes = new byte[dibSize];
            Marshal.Copy(pDib, dibBytes, 0, dibSize);

            int headerSize = BitConverter.ToInt32(dibBytes, 0);
            short bitCount = BitConverter.ToInt16(dibBytes, 14);
            int compression = BitConverter.ToInt32(dibBytes, 16);
            int clrUsed = BitConverter.ToInt32(dibBytes, 32);

            int colorTableSize = 0;
            if (bitCount <= 8)
            {
                colorTableSize = (clrUsed == 0 ? (1 << bitCount) : clrUsed) * 4;
            }
            else if (compression == 3 && headerSize == 40) // BI_BITFIELDS
            {
                colorTableSize = 12;
            }

            int pixelDataOffset = 14 + headerSize + colorTableSize;
            int totalSize = 14 + dibSize;

            var bmp = new byte[totalSize];
            bmp[0] = (byte)'B';
            bmp[1] = (byte)'M';
            BitConverter.GetBytes(totalSize).CopyTo(bmp, 2);
            BitConverter.GetBytes(pixelDataOffset).CopyTo(bmp, 10);
            Buffer.BlockCopy(dibBytes, 0, bmp, 14, dibSize);
            return bmp;
        }
        finally
        {
            NativeMethods.GlobalUnlock(hDib);
        }
    }

    private static string? GetForegroundProcessName()
    {
        try
        {
            var hwnd = NativeMethods.GetForegroundWindow();
            if (hwnd == IntPtr.Zero) return null;
            NativeMethods.GetWindowThreadProcessId(hwnd, out uint pid);
            if (pid == 0) return null;
            using var proc = Process.GetProcessById((int)pid);
            return proc.ProcessName;
        }
        catch
        {
            return null;
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Stop();
        _captureLock.Dispose();
    }
}
