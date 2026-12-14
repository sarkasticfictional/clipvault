namespace ClipVault.Core.Models;

public sealed class AppSettings
{
    public int SchemaVersion { get; set; } = 1;

    // General
    public bool LaunchAtStartup { get; set; } = false;
    public bool MinimizeToTray { get; set; } = true;
    public bool StartMinimized { get; set; } = false;
    public AppThemeMode Theme { get; set; } = AppThemeMode.System;
    public bool WidgetAlwaysOnTop { get; set; } = true;
    public bool WidgetHideOnCopy { get; set; } = true;
    public bool EnablePasteNow { get; set; } = true;

    // Floating widget remembered position & size
    public int? WidgetX { get; set; }
    public int? WidgetY { get; set; }
    public int WidgetWidth { get; set; } = 420;
    public int WidgetHeight { get; set; } = 540;

    // Shortcuts
    public ShortcutBinding OpenWidgetShortcut { get; set; } = ShortcutBinding.AltSpace();
    public ShortcutBinding OpenMainWindowShortcut { get; set; } = ShortcutBinding.CtrlShiftV();

    // Clipboard
    public bool MonitoringEnabled { get; set; } = true;
    public bool DetectDuplicates { get; set; } = true;
    public bool CaptureText { get; set; } = true;
    public bool CaptureUrls { get; set; } = true;
    public bool CaptureCode { get; set; } = true;
    public bool CaptureHtml { get; set; } = true;
    public bool CaptureImages { get; set; } = true;
    public bool CaptureFiles { get; set; } = true;
    public List<string> ExcludedApplications { get; set; } = new()
    {
        "KeePass",
        "KeePassXC",
        "1Password",
        "Bitwarden"
    };

    // Storage & Expiration
    public ExpirationMode ExpirationMode { get; set; } = ExpirationMode.Never;
    public int CustomExpirationDays { get; set; } = 14;
    public bool ProtectPinnedFromExpiration { get; set; } = true;
    public int MaxImageStorageMb { get; set; } = 0; // 0 = unlimited
    public int MaxTextItemSizeKb { get; set; } = 2048; // 2 MB safety cap

    // Privacy
    public bool DisableImageRecording { get; set; } = false;
    public bool SecureOverwriteOnDelete { get; set; } = true;
    public bool PrivacyNoticeDismissed { get; set; } = false;

    public TimeSpan? GetExpirationSpan() => ExpirationMode switch
    {
        ExpirationMode.Never => null,
        ExpirationMode.Days1 => TimeSpan.FromDays(1),
        ExpirationMode.Days7 => TimeSpan.FromDays(7),
        ExpirationMode.Days30 => TimeSpan.FromDays(30),
        ExpirationMode.Days90 => TimeSpan.FromDays(90),
        ExpirationMode.Days180 => TimeSpan.FromDays(180),
        ExpirationMode.Custom => CustomExpirationDays > 0 ? TimeSpan.FromDays(CustomExpirationDays) : null,
        _ => null
    };
}
