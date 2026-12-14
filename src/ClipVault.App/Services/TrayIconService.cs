using System.Runtime.InteropServices;
using ClipVault.App.Native;

namespace ClipVault.App.Services;

/// <summary>
/// Native Win32 system tray icon (Shell_NotifyIconW) with context menu.
/// </summary>
public sealed class TrayIconService : IDisposable
{
    private const uint TrayIconId = 1;
    private const uint CmdOpen = 1001;
    private const uint CmdWidget = 1002;
    private const uint CmdTogglePause = 1003;
    private const uint CmdSettings = 1004;
    private const uint CmdExit = 1005;

    private readonly MessageWindow _messageWindow;
    private IntPtr _hIcon;
    private bool _added;
    private bool _isPaused;
    private bool _disposed;

    public event EventHandler? OpenRequested;
    public event EventHandler? OpenWidgetRequested;
    public event EventHandler? TogglePauseRequested;
    public event EventHandler? SettingsRequested;
    public event EventHandler? ExitRequested;

    public TrayIconService(MessageWindow messageWindow)
    {
        _messageWindow = messageWindow;
        _messageWindow.TrayIconMessage += OnTrayIconMessage;
    }

    public void Initialize(string iconPath)
    {
        if (_added || _messageWindow.Hwnd == IntPtr.Zero) return;

        if (File.Exists(iconPath))
        {
            _hIcon = NativeMethods.LoadImageW(
                IntPtr.Zero,
                iconPath,
                NativeMethods.IMAGE_ICON,
                32,
                32,
                NativeMethods.LR_LOADFROMFILE);
        }

        var data = CreateNotifyIconData("ClipVault — Clipboard monitoring active");
        _added = NativeMethods.Shell_NotifyIconW(NativeMethods.NIM_ADD, ref data);
    }

    public void UpdatePauseState(bool isPaused)
    {
        _isPaused = isPaused;
        if (!_added) return;

        var tip = isPaused
            ? "ClipVault — Monitoring paused"
            : "ClipVault — Clipboard monitoring active";
        var data = CreateNotifyIconData(tip);
        NativeMethods.Shell_NotifyIconW(NativeMethods.NIM_MODIFY, ref data);
    }

    private NativeMethods.NOTIFYICONDATA CreateNotifyIconData(string tip) => new()
    {
        cbSize = (uint)Marshal.SizeOf<NativeMethods.NOTIFYICONDATA>(),
        hWnd = _messageWindow.Hwnd,
        uID = TrayIconId,
        uFlags = NativeMethods.NIF_MESSAGE | NativeMethods.NIF_ICON | NativeMethods.NIF_TIP,
        uCallbackMessage = NativeMethods.WM_TRAYICON,
        hIcon = _hIcon,
        szTip = tip.Length > 127 ? tip[..127] : tip
    };

    private void OnTrayIconMessage(object? sender, uint mouseMsg)
    {
        switch (mouseMsg)
        {
            case NativeMethods.WM_LBUTTONUP:
            case NativeMethods.WM_LBUTTONDBLCLK:
                OpenRequested?.Invoke(this, EventArgs.Empty);
                break;

            case NativeMethods.WM_RBUTTONUP:
            case NativeMethods.WM_CONTEXTMENU:
                ShowContextMenu();
                break;
        }
    }

    private void ShowContextMenu()
    {
        var menu = NativeMethods.CreatePopupMenu();
        if (menu == IntPtr.Zero) return;

        try
        {
            NativeMethods.AppendMenuW(menu, NativeMethods.MF_STRING, (UIntPtr)CmdOpen, "Open ClipVault");
            NativeMethods.AppendMenuW(menu, NativeMethods.MF_STRING, (UIntPtr)CmdWidget, "Open Floating Widget");
            NativeMethods.AppendMenuW(menu, NativeMethods.MF_SEPARATOR, UIntPtr.Zero, null);
            NativeMethods.AppendMenuW(menu, NativeMethods.MF_STRING, (UIntPtr)CmdTogglePause,
                _isPaused ? "Resume Monitoring" : "Pause Monitoring");
            NativeMethods.AppendMenuW(menu, NativeMethods.MF_STRING, (UIntPtr)CmdSettings, "Settings");
            NativeMethods.AppendMenuW(menu, NativeMethods.MF_SEPARATOR, UIntPtr.Zero, null);
            NativeMethods.AppendMenuW(menu, NativeMethods.MF_STRING, (UIntPtr)CmdExit, "Exit ClipVault");

            NativeMethods.GetCursorPos(out var pt);
            NativeMethods.SetForegroundWindow(_messageWindow.Hwnd);

            uint cmd = NativeMethods.TrackPopupMenu(
                menu,
                NativeMethods.TPM_RIGHTBUTTON | NativeMethods.TPM_RETURNCMD,
                pt.X, pt.Y, 0, _messageWindow.Hwnd, IntPtr.Zero);

            NativeMethods.PostMessageW(_messageWindow.Hwnd, 0, IntPtr.Zero, IntPtr.Zero);

            switch (cmd)
            {
                case CmdOpen: OpenRequested?.Invoke(this, EventArgs.Empty); break;
                case CmdWidget: OpenWidgetRequested?.Invoke(this, EventArgs.Empty); break;
                case CmdTogglePause: TogglePauseRequested?.Invoke(this, EventArgs.Empty); break;
                case CmdSettings: SettingsRequested?.Invoke(this, EventArgs.Empty); break;
                case CmdExit: ExitRequested?.Invoke(this, EventArgs.Empty); break;
            }
        }
        finally
        {
            NativeMethods.DestroyMenu(menu);
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _messageWindow.TrayIconMessage -= OnTrayIconMessage;

        if (_added)
        {
            var data = CreateNotifyIconData(string.Empty);
            NativeMethods.Shell_NotifyIconW(NativeMethods.NIM_DELETE, ref data);
            _added = false;
        }

        if (_hIcon != IntPtr.Zero)
        {
            NativeMethods.DestroyIcon(_hIcon);
            _hIcon = IntPtr.Zero;
        }
    }
}
