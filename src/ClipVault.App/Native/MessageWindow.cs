using System.Runtime.InteropServices;

namespace ClipVault.App.Native;

/// <summary>
/// Hidden top-level Win32 window hosted on the UI thread to receive WM_CLIPBOARDUPDATE,
/// WM_HOTKEY, and system tray notifications even when the main WinUI window is closed/hidden.
/// </summary>
public sealed class MessageWindow : IDisposable
{
    private readonly NativeMethods.WndProcDelegate _wndProc;
    private readonly string _className;
    private bool _disposed;

    public IntPtr Hwnd { get; private set; }

    public event EventHandler? ClipboardUpdated;
    public event EventHandler<int>? HotkeyPressed;
    public event EventHandler<uint>? TrayIconMessage;

    public MessageWindow()
    {
        _className = $"ClipVaultMsgWnd_{Guid.NewGuid():N}";
        _wndProc = WndProc;

        var wc = new NativeMethods.WNDCLASSEX
        {
            cbSize = (uint)Marshal.SizeOf<NativeMethods.WNDCLASSEX>(),
            lpfnWndProc = _wndProc,
            hInstance = NativeMethods.GetModuleHandleW(null),
            lpszClassName = _className
        };

        NativeMethods.RegisterClassExW(ref wc);

        Hwnd = NativeMethods.CreateWindowExW(
            0,
            _className,
            "ClipVault Message Host",
            0,
            0, 0, 0, 0,
            IntPtr.Zero,
            IntPtr.Zero,
            wc.hInstance,
            IntPtr.Zero);
    }

    private IntPtr WndProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        switch (msg)
        {
            case NativeMethods.WM_CLIPBOARDUPDATE:
                ClipboardUpdated?.Invoke(this, EventArgs.Empty);
                return IntPtr.Zero;

            case NativeMethods.WM_HOTKEY:
                HotkeyPressed?.Invoke(this, wParam.ToInt32());
                return IntPtr.Zero;

            case NativeMethods.WM_TRAYICON:
                TrayIconMessage?.Invoke(this, (uint)(lParam.ToInt64() & 0xFFFF));
                return IntPtr.Zero;
        }

        return NativeMethods.DefWindowProcW(hWnd, msg, wParam, lParam);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (Hwnd != IntPtr.Zero)
        {
            NativeMethods.DestroyWindow(Hwnd);
            Hwnd = IntPtr.Zero;
        }
    }
}
