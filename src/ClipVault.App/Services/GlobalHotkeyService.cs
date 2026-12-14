using System.Runtime.InteropServices;
using ClipVault.App.Native;
using ClipVault.Core.Models;

namespace ClipVault.App.Services;

public sealed record HotkeyRegistrationStatus(
    bool Succeeded,
    string ShortcutDisplay,
    string? WarningMessage = null);

/// <summary>
/// Manages Win32 global keyboard shortcuts (RegisterHotKey / UnregisterHotKey),
/// detects Windows system conflicts (such as Alt+Space), and reports clear warnings.
/// </summary>
public sealed class GlobalHotkeyService : IDisposable
{
    public const int IdOpenWidget = 100;
    public const int IdOpenMainWindow = 101;
    private const int SnippetIdBase = 1000;

    private readonly MessageWindow _messageWindow;
    private readonly Dictionary<int, string> _snippetHotkeys = new();
    private readonly HashSet<int> _registeredIds = new();
    private bool _disposed;

    public HotkeyRegistrationStatus WidgetStatus { get; private set; } = new(false, "Alt + Space");
    public HotkeyRegistrationStatus MainWindowStatus { get; private set; } = new(false, "Ctrl + Shift + V");

    public event EventHandler? OpenWidgetRequested;
    public event EventHandler? OpenMainWindowRequested;
    public event EventHandler<string>? SnippetHotkeyRequested;
    public event EventHandler? RegistrationStatusChanged;

    public GlobalHotkeyService(MessageWindow messageWindow)
    {
        _messageWindow = messageWindow;
        _messageWindow.HotkeyPressed += OnHotkeyPressed;
    }

    public void RegisterAll(AppSettings settings, IReadOnlyList<SnippetItem> snippets)
    {
        UnregisterAll();

        WidgetStatus = RegisterBinding(IdOpenWidget, settings.OpenWidgetShortcut, "Floating Widget");
        MainWindowStatus = RegisterBinding(IdOpenMainWindow, settings.OpenMainWindowShortcut, "Main Window");

        int nextId = SnippetIdBase;
        foreach (var snippet in snippets)
        {
            if (snippet.Shortcut != null && snippet.Shortcut.IsEnabled && snippet.Shortcut.IsValid)
            {
                var status = RegisterBinding(nextId, snippet.Shortcut, $"Snippet '{snippet.Title}'");
                if (status.Succeeded)
                {
                    _snippetHotkeys[nextId] = snippet.Id;
                }
                nextId++;
            }
        }

        RegistrationStatusChanged?.Invoke(this, EventArgs.Empty);
    }

    private HotkeyRegistrationStatus RegisterBinding(int id, ShortcutBinding? binding, string actionName)
    {
        if (binding == null || !binding.IsEnabled || !binding.IsValid)
        {
            return new HotkeyRegistrationStatus(true, "Disabled");
        }

        var display = string.IsNullOrWhiteSpace(binding.DisplayText)
            ? ShortcutBinding.FormatDisplay(binding.Modifiers, binding.VirtualKey)
            : binding.DisplayText;

        bool isAltSpace = binding.Modifiers == ShortcutBinding.ModAlt && binding.VirtualKey == 0x20;

        bool ok = NativeMethods.RegisterHotKey(
            _messageWindow.Hwnd,
            id,
            binding.Modifiers | NativeMethods.MOD_NOREPEAT,
            binding.VirtualKey);

        if (ok)
        {
            _registeredIds.Add(id);
            string? advisory = isAltSpace
                ? "Alt + Space is registered for ClipVault. Note: Windows normally uses Alt + Space for window system menus; you can change this shortcut in Settings if you prefer."
                : null;
            return new HotkeyRegistrationStatus(true, display, advisory);
        }

        int err = Marshal.GetLastWin32Error();
        string reason = isAltSpace
            ? $"Could not register '{display}' for {actionName} because Windows or another app (e.g., PowerToys Run / System Window Menu) already uses Alt + Space. Open Settings → Shortcuts to choose an alternative such as Alt + Shift + V or Ctrl + Alt + V."
            : $"Could not register '{display}' for {actionName} (Win32 error {err}). Another application may already be using this shortcut. Please choose a different shortcut in Settings → Shortcuts.";

        return new HotkeyRegistrationStatus(false, display, reason);
    }

    public void UnregisterAll()
    {
        foreach (var id in _registeredIds)
        {
            NativeMethods.UnregisterHotKey(_messageWindow.Hwnd, id);
        }
        _registeredIds.Clear();
        _snippetHotkeys.Clear();
    }

    private void OnHotkeyPressed(object? sender, int id)
    {
        if (id == IdOpenWidget)
        {
            OpenWidgetRequested?.Invoke(this, EventArgs.Empty);
        }
        else if (id == IdOpenMainWindow)
        {
            OpenMainWindowRequested?.Invoke(this, EventArgs.Empty);
        }
        else if (_snippetHotkeys.TryGetValue(id, out var snippetId))
        {
            SnippetHotkeyRequested?.Invoke(this, snippetId);
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _messageWindow.HotkeyPressed -= OnHotkeyPressed;
        UnregisterAll();
    }
}
