using Microsoft.Win32;

namespace ClipVault.Core.Services;

/// <summary>
/// Manages per-user Windows startup registration via HKCU\Software\Microsoft\Windows\CurrentVersion\Run.
/// Does not require administrator privileges.
/// </summary>
public sealed class StartupService
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private readonly string _valueName;

    public StartupService(string valueName = "ClipVault")
    {
        _valueName = valueName;
    }

    public bool IsEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: false);
            var val = key?.GetValue(_valueName) as string;
            return !string.IsNullOrWhiteSpace(val);
        }
        catch
        {
            return false;
        }
    }

    public bool SetEnabled(bool enable, string? executablePath = null, bool startMinimized = false)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true)
                            ?? Registry.CurrentUser.CreateSubKey(RunKeyPath, writable: true);
            if (key == null) return false;

            if (enable)
            {
                var exePath = executablePath ?? Environment.ProcessPath;
                if (string.IsNullOrWhiteSpace(exePath)) return false;

                var command = startMinimized
                    ? $"\"{exePath}\" --minimized"
                    : $"\"{exePath}\"";
                key.SetValue(_valueName, command, RegistryValueKind.String);
            }
            else
            {
                if (key.GetValue(_valueName) != null)
                {
                    key.DeleteValue(_valueName, throwOnMissingValue: false);
                }
            }

            return true;
        }
        catch
        {
            return false;
        }
    }
}
