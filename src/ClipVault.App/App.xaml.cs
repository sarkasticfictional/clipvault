using ClipVault.App.Native;
using ClipVault.App.Services;
using ClipVault.Core.Models;
using ClipVault.Core.Services;
using ClipVault.Core.Storage;
using Microsoft.UI.Xaml;

namespace ClipVault.App;

public partial class App : Application
{
    private Mutex? _singleInstanceMutex;
    private bool _isExiting;

    public static App CurrentApp => (App)Current;

    public LocalStorageService Storage { get; private set; } = null!;
    public ClipboardHistoryStore HistoryStore { get; private set; } = null!;
    public SnippetService Snippets { get; private set; } = null!;
    public StartupService Startup { get; private set; } = null!;
    public OcrService Ocr { get; private set; } = null!;
    public ImageService Images { get; private set; } = null!;

    public MessageWindow MessageHost { get; private set; } = null!;
    public ClipboardMonitorService ClipboardMonitor { get; private set; } = null!;
    public ClipboardWriterService ClipboardWriter { get; private set; } = null!;
    public GlobalHotkeyService Hotkeys { get; private set; } = null!;
    public TrayIconService TrayIcon { get; private set; } = null!;

    public MainWindow? MainWin { get; private set; }
    public FloatingWidgetWindow? WidgetWin { get; private set; }

    public App()
    {
        InitializeComponent();
    }

    protected override async void OnLaunched(LaunchActivatedEventArgs args)
    {
        _singleInstanceMutex = new Mutex(true, "Local\\ClipVault_SingleInstance_v1", out bool createdNew);
        if (!createdNew)
        {
            Exit();
            return;
        }

        var cmdArgs = Environment.GetCommandLineArgs();
        bool startMinimizedArg = cmdArgs.Any(a => a.Equals("--minimized", StringComparison.OrdinalIgnoreCase));

        // 1. Core services
        Storage = new LocalStorageService();
        HistoryStore = new ClipboardHistoryStore(Storage);
        Snippets = new SnippetService(Storage);
        Startup = new StartupService();
        Ocr = new OcrService();
        Images = new ImageService();

        await HistoryStore.InitializeAsync();
        await Snippets.LoadAsync();

        // 2. Native Win32 host, clipboard monitor, writer, hotkeys, tray
        MessageHost = new MessageWindow();
        ClipboardMonitor = new ClipboardMonitorService(MessageHost, HistoryStore);
        ClipboardWriter = new ClipboardWriterService(ClipboardMonitor, HistoryStore);
        Hotkeys = new GlobalHotkeyService(MessageHost);
        TrayIcon = new TrayIconService(MessageHost);

        // 3. Wire events
        TrayIcon.OpenRequested += (_, _) => ShowMainWindow();
        TrayIcon.OpenWidgetRequested += (_, _) => ToggleFloatingWidget();
        TrayIcon.TogglePauseRequested += (_, _) => ToggleMonitoringPause();
        TrayIcon.SettingsRequested += (_, _) => ShowMainWindow(openSettings: true);
        TrayIcon.ExitRequested += (_, _) => ShutdownApplication();

        ClipboardMonitor.PauseStateChanged += (_, paused) => TrayIcon.UpdatePauseState(paused);

        Hotkeys.OpenWidgetRequested += (_, _) => ToggleFloatingWidget();
        Hotkeys.OpenMainWindowRequested += (_, _) => ShowMainWindow();
        Hotkeys.SnippetHotkeyRequested += async (_, snippetId) =>
        {
            var snippet = Snippets.Snippets.FirstOrDefault(s => s.Id == snippetId);
            if (snippet != null)
            {
                await ClipboardWriter.CopyTextAsync(snippet.Content);
                await Snippets.RecordUseAsync(snippet.Id);
            }
        };

        HistoryStore.SettingsChanged += (_, _) =>
        {
            ApplyThemeToWindows(HistoryStore.Settings.Theme);
            Hotkeys.RegisterAll(HistoryStore.Settings, Snippets.Snippets);
            TrayIcon.UpdatePauseState(ClipboardMonitor.IsPaused || !HistoryStore.Settings.MonitoringEnabled);
        };

        Snippets.SnippetsChanged += (_, _) =>
        {
            Hotkeys.RegisterAll(HistoryStore.Settings, Snippets.Snippets);
        };

        // 4. Initialize tray icon, clipboard listener, and global hotkeys
        var iconPath = Path.Combine(AppContext.BaseDirectory, "Assets", "ClipVault.ico");
        TrayIcon.Initialize(iconPath);
        ClipboardMonitor.Start();
        Hotkeys.RegisterAll(HistoryStore.Settings, Snippets.Snippets);

        // 5. Create Main Window
        MainWin = new MainWindow();
        ApplyThemeToWindows(HistoryStore.Settings.Theme);

        if (!(startMinimizedArg || HistoryStore.Settings.StartMinimized))
        {
            MainWin.Activate();
        }
    }

    public void ToggleMonitoringPause()
    {
        ClipboardMonitor.IsPaused = !ClipboardMonitor.IsPaused;
        MainWin?.SyncMonitoringStatus();
    }

    public void ShowMainWindow(bool openSettings = false)
    {
        if (MainWin == null)
        {
            MainWin = new MainWindow();
        }

        ClipboardWriter.CaptureExternalForegroundWindow(
            MainWin.Hwnd,
            WidgetWin?.Hwnd ?? IntPtr.Zero);

        MainWin.ShowAndFocus(openSettings);
    }

    public void ToggleFloatingWidget()
    {
        // Capture the active external app window BEFORE creating or showing the widget
        if (WidgetWin == null || !WidgetWin.IsVisible)
        {
            ClipboardWriter.CaptureExternalForegroundWindow(
                MainWin?.Hwnd ?? IntPtr.Zero,
                WidgetWin?.Hwnd ?? IntPtr.Zero);
        }

        if (WidgetWin == null)
        {
            WidgetWin = new FloatingWidgetWindow();
            ApplyThemeToWindows(HistoryStore.Settings.Theme);
        }

        if (WidgetWin.IsVisible)
        {
            WidgetWin.HideWidget();
        }
        else
        {
            WidgetWin.ShowWidget();
        }
    }

    public void ApplyThemeToWindows(AppThemeMode mode)
    {
        var theme = mode switch
        {
            AppThemeMode.Light => ElementTheme.Light,
            AppThemeMode.Dark => ElementTheme.Dark,
            _ => ElementTheme.Default
        };

        MainWin?.ApplyTheme(theme);
        WidgetWin?.ApplyTheme(theme);
    }

    public bool IsExiting => _isExiting;

    public void ShutdownApplication()
    {
        if (_isExiting) return;
        _isExiting = true;

        try { Hotkeys?.Dispose(); } catch { }
        try { ClipboardMonitor?.Dispose(); } catch { }
        try { TrayIcon?.Dispose(); } catch { }
        try { MessageHost?.Dispose(); } catch { }
        try { WidgetWin?.Close(); } catch { }
        try { MainWin?.Close(); } catch { }
        try { _singleInstanceMutex?.ReleaseMutex(); _singleInstanceMutex?.Dispose(); } catch { }

        Exit();
    }
}
