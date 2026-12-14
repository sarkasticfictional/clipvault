using System.Diagnostics;
using System.IO.Compression;
using System.Reflection;
using Microsoft.Win32;

namespace ClipVault.Installer;

internal static class Program
{
    private const string AppName = "ClipVault";
    private const string AppVersion = "1.0.0";
    private const string ExeName = "ClipVault.App.exe";
    private const string UninstallKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\ClipVault";
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";

    [STAThread]
    static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();

        bool isUninstall = args.Any(a =>
            a.Equals("--uninstall", StringComparison.OrdinalIgnoreCase) ||
            a.Equals("/uninstall", StringComparison.OrdinalIgnoreCase));

        if (isUninstall)
        {
            RunUninstallUi();
        }
        else
        {
            Application.Run(new InstallerForm());
        }
    }

    private static string DefaultInstallDir =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", AppName);

    private static string PersonalDataDir =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), AppName);

    private static string StartMenuShortcutPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), $"{AppName}.lnk");

    private static string DesktopShortcutPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), $"{AppName}.lnk");

    private static void StopRunningClipVault()
    {
        foreach (var proc in Process.GetProcessesByName("ClipVault.App"))
        {
            try
            {
                proc.CloseMainWindow();
                if (!proc.WaitForExit(2000))
                    proc.Kill(true);
            }
            catch { }
        }
    }

    private static void CreateShortcut(string shortcutPath, string targetPath, string workingDir, string description)
    {
        // Use WScript.Shell COM object via late binding (built into every Windows 10/11 system, zero extra deps)
        var shellType = Type.GetTypeFromProgID("WScript.Shell");
        if (shellType == null) return;
        dynamic shell = Activator.CreateInstance(shellType)!;
        dynamic shortcut = shell.CreateShortcut(shortcutPath);
        shortcut.TargetPath = targetPath;
        shortcut.WorkingDirectory = workingDir;
        shortcut.Description = description;
        shortcut.IconLocation = $"{targetPath},0";
        shortcut.Save();
    }

    private static void RunUninstallUi()
    {
        var confirm = MessageBox.Show(
            "Are you sure you want to uninstall ClipVault?\n\nYour personal clipboard history and settings will NOT be deleted unless you choose to remove them in the next step.",
            "Uninstall ClipVault",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Question,
            MessageBoxDefaultButton.Button2);

        if (confirm != DialogResult.Yes) return;

        StopRunningClipVault();

        // Remove shortcuts
        try { if (File.Exists(StartMenuShortcutPath)) File.Delete(StartMenuShortcutPath); } catch { }
        try { if (File.Exists(DesktopShortcutPath)) File.Delete(DesktopShortcutPath); } catch { }

        // Remove startup entry
        try
        {
            using var runKey = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true);
            runKey?.DeleteValue(AppName, throwOnMissingValue: false);
        }
        catch { }

        // Remove Uninstall registry entry
        string? installDir = DefaultInstallDir;
        try
        {
            using var uKey = Registry.CurrentUser.OpenSubKey(UninstallKeyPath, writable: false);
            if (uKey?.GetValue("InstallLocation") is string loc && !string.IsNullOrWhiteSpace(loc))
                installDir = loc;
            Registry.CurrentUser.DeleteSubKeyTree(UninstallKeyPath, throwOnMissingSubKey: false);
        }
        catch { }

        // Ask explicitly before deleting personal history (default: No)
        if (Directory.Exists(PersonalDataDir))
        {
            var delData = MessageBox.Show(
                $"Do you also want to permanently delete your personal clipboard history, images, snippets, and settings?\n\nFolder: {PersonalDataDir}\n\nClick 'No' (recommended) to keep your personal data.",
                "Keep Personal Clipboard History?",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2);

            if (delData == DialogResult.Yes)
            {
                try { Directory.Delete(PersonalDataDir, recursive: true); } catch { }
            }
        }

        // Schedule cleanup of install directory after this uninstaller exits
        if (!string.IsNullOrWhiteSpace(installDir) && Directory.Exists(installDir))
        {
            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = "cmd.exe",
                    Arguments = $"/c ping 127.0.0.1 -n 3 > nul & rmdir /s /q \"{installDir}\"",
                    CreateNoWindow = true,
                    UseShellExecute = false
                });
            }
            catch { }
        }

        MessageBox.Show("ClipVault has been uninstalled.", "Uninstall Complete", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    private sealed class InstallerForm : Form
    {
        private readonly TextBox _dirBox;
        private readonly CheckBox _startMenuCheck;
        private readonly CheckBox _desktopCheck;
        private readonly CheckBox _startupCheck;
        private readonly CheckBox _launchCheck;
        private readonly ProgressBar _progress;
        private readonly Label _statusLabel;
        private readonly Button _installBtn;

        public InstallerForm()
        {
            Text = $"Install {AppName} {AppVersion}";
            Width = 520;
            Height = 400;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Segoe UI", 9.5f);

            var title = new Label
            {
                Text = $"{AppName} {AppVersion} Setup",
                Font = new Font("Segoe UI", 16f, FontStyle.Bold),
                Location = new Point(24, 18),
                AutoSize = true
            };

            var subtitle = new Label
            {
                Text = "100% local offline Windows clipboard manager. No administrator privileges required.",
                ForeColor = Color.DimGray,
                Location = new Point(24, 52),
                Size = new Size(460, 22)
            };

            var dirLabel = new Label
            {
                Text = "Installation folder:",
                Location = new Point(24, 88),
                AutoSize = true
            };

            _dirBox = new TextBox
            {
                Text = DefaultInstallDir,
                Location = new Point(24, 112),
                Width = 370
            };

            var browseBtn = new Button
            {
                Text = "Browse...",
                Location = new Point(402, 110),
                Width = 82,
                Height = 27
            };
            browseBtn.Click += (_, _) =>
            {
                using var dlg = new FolderBrowserDialog { SelectedPath = _dirBox.Text };
                if (dlg.ShowDialog(this) == DialogResult.OK) _dirBox.Text = dlg.SelectedPath;
            };

            _startMenuCheck = new CheckBox { Text = "Create Start Menu shortcut", Checked = true, Location = new Point(24, 152), AutoSize = true };
            _desktopCheck = new CheckBox { Text = "Create Desktop shortcut", Checked = false, Location = new Point(24, 178), AutoSize = true };
            _startupCheck = new CheckBox { Text = "Launch ClipVault at Windows startup (optional)", Checked = false, Location = new Point(24, 204), AutoSize = true };
            _launchCheck = new CheckBox { Text = "Launch ClipVault after installation", Checked = true, Location = new Point(24, 230), AutoSize = true };

            _progress = new ProgressBar
            {
                Location = new Point(24, 268),
                Size = new Size(460, 20),
                Style = ProgressBarStyle.Continuous
            };

            _statusLabel = new Label
            {
                Text = "Ready to install. Personal data will be stored separately in %LOCALAPPDATA%\\ClipVault.",
                ForeColor = Color.DimGray,
                Location = new Point(24, 294),
                Size = new Size(460, 20)
            };

            _installBtn = new Button
            {
                Text = "Install",
                Location = new Point(304, 322),
                Size = new Size(88, 30)
            };
            _installBtn.Click += async (_, _) => await RunInstallAsync();

            var cancelBtn = new Button
            {
                Text = "Cancel",
                Location = new Point(398, 322),
                Size = new Size(86, 30)
            };
            cancelBtn.Click += (_, _) => Close();

            Controls.AddRange(new Control[]
            {
                title, subtitle, dirLabel, _dirBox, browseBtn,
                _startMenuCheck, _desktopCheck, _startupCheck, _launchCheck,
                _progress, _statusLabel, _installBtn, cancelBtn
            });
        }

        private async Task RunInstallAsync()
        {
            _installBtn.Enabled = false;
            _progress.Value = 10;
            _statusLabel.Text = "Preparing installation...";

            var targetDir = _dirBox.Text.Trim();
            if (string.IsNullOrWhiteSpace(targetDir))
            {
                MessageBox.Show("Please choose a valid installation directory.", "Invalid Folder", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                _installBtn.Enabled = true;
                return;
            }

            try
            {
                await Task.Run(() =>
                {
                    StopRunningClipVault();
                    Directory.CreateDirectory(targetDir);

                    using var payloadStream = OpenPayloadStream();
                    if (payloadStream == null)
                        throw new FileNotFoundException("Installer payload ZIP was not found.");

                    using var archive = new ZipArchive(payloadStream, ZipArchiveMode.Read);
                    archive.ExtractToDirectory(targetDir, overwriteFiles: true);

                    // Copy self as uninstaller
                    var selfPath = Environment.ProcessPath;
                    var uninstallPath = Path.Combine(targetDir, "ClipVault-Uninstall.exe");
                    if (!string.IsNullOrEmpty(selfPath) && File.Exists(selfPath))
                    {
                        File.Copy(selfPath, uninstallPath, overwrite: true);
                    }

                    var exePath = Path.Combine(targetDir, ExeName);

                    if (_startMenuCheck.Checked)
                        CreateShortcut(StartMenuShortcutPath, exePath, targetDir, "ClipVault — Local Windows Clipboard Manager");

                    if (_desktopCheck.Checked)
                        CreateShortcut(DesktopShortcutPath, exePath, targetDir, "ClipVault — Local Windows Clipboard Manager");

                    if (_startupCheck.Checked)
                    {
                        using var runKey = Registry.CurrentUser.CreateSubKey(RunKeyPath, writable: true);
                        runKey?.SetValue(AppName, $"\"{exePath}\" --minimized", RegistryValueKind.String);
                    }

                    // Register in Windows Installed Apps (per-user, no admin required)
                    using var uKey = Registry.CurrentUser.CreateSubKey(UninstallKeyPath, writable: true);
                    uKey?.SetValue("DisplayName", AppName);
                    uKey?.SetValue("DisplayVersion", AppVersion);
                    uKey?.SetValue("Publisher", "ClipVault");
                    uKey?.SetValue("InstallLocation", targetDir);
                    uKey?.SetValue("DisplayIcon", exePath);
                    uKey?.SetValue("UninstallString", $"\"{uninstallPath}\" --uninstall");
                    uKey?.SetValue("NoModify", 1, RegistryValueKind.DWord);
                    uKey?.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                });

                _progress.Value = 100;
                _statusLabel.Text = "Installation complete!";

                if (_launchCheck.Checked)
                {
                    var exePath = Path.Combine(targetDir, ExeName);
                    if (File.Exists(exePath))
                    {
                        Process.Start(new ProcessStartInfo { FileName = exePath, WorkingDirectory = targetDir, UseShellExecute = true });
                    }
                }

                MessageBox.Show("ClipVault has been installed successfully!", "Installation Complete", MessageBoxButtons.OK, MessageBoxIcon.Information);
                Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Installation failed:\n{ex.Message}", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                _installBtn.Enabled = true;
                _progress.Value = 0;
                _statusLabel.Text = "Installation failed.";
            }
        }

        private static Stream? OpenPayloadStream()
        {
            var asm = Assembly.GetExecutingAssembly();
            var embedded = asm.GetManifestResourceStream("ClipVault.Payload.zip");
            if (embedded != null) return embedded;

            // Fallback: check adjacent portable ZIP
            var adjacent = Path.Combine(AppContext.BaseDirectory, "ClipVault-Portable-win-x64.zip");
            return File.Exists(adjacent) ? File.OpenRead(adjacent) : null;
        }
    }
}
