using System.Diagnostics;
using System.IO.Compression;
using System.Reflection;

namespace ClipVault.Launcher;

internal static class Program
{
    private const string AppVersion = "1.0.0";
    private const string TargetExeName = "ClipVault.App.exe";

    [STAThread]
    static void Main(string[] args)
    {
        try
        {
            var runtimeDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "ClipVault",
                "runtime",
                AppVersion);

            var markerFile = Path.Combine(runtimeDir, ".ready");
            var appExePath = Path.Combine(runtimeDir, TargetExeName);
            var selfPath = Environment.ProcessPath;
            var buildStamp = !string.IsNullOrEmpty(selfPath) && File.Exists(selfPath)
                ? $"{AppVersion}|{File.GetLastWriteTimeUtc(selfPath).Ticks}|{new FileInfo(selfPath).Length}"
                : AppVersion;

            bool needsExtract = !File.Exists(markerFile) ||
                                !File.Exists(appExePath) ||
                                !string.Equals(File.ReadAllText(markerFile).Trim(), buildStamp, StringComparison.Ordinal);

            if (needsExtract)
            {
                using var payloadStream = OpenPayloadStream();
                if (payloadStream == null)
                {
                    // Fallback: if placed next to Published\ClipVault.App.exe
                    var localExe = Path.Combine(AppContext.BaseDirectory, "Published", TargetExeName);
                    if (File.Exists(localExe))
                    {
                        LaunchApp(localExe, Path.GetDirectoryName(localExe)!, args);
                        return;
                    }
                    throw new FileNotFoundException("Embedded ClipVault application payload was not found.");
                }

                Directory.CreateDirectory(runtimeDir);
                using (var archive = new ZipArchive(payloadStream, ZipArchiveMode.Read))
                {
                    archive.ExtractToDirectory(runtimeDir, overwriteFiles: true);
                }
                File.WriteAllText(markerFile, buildStamp);
            }

            LaunchApp(appExePath, runtimeDir, args);
        }
        catch (Exception ex)
        {
            // Minimal native error dialog via Win32 MessageBoxW (zero WinForms/WPF overhead)
            MessageBoxW(IntPtr.Zero, $"ClipVault failed to start:\n\n{ex.Message}", "ClipVault", 0x00000010);
        }
    }

    private static Stream? OpenPayloadStream()
    {
        var asm = Assembly.GetExecutingAssembly();
        var embedded = asm.GetManifestResourceStream("ClipVault.Payload.zip");
        if (embedded != null) return embedded;

        var adjacent = Path.Combine(AppContext.BaseDirectory, "ClipVault-Portable-win-x64.zip");
        return File.Exists(adjacent) ? File.OpenRead(adjacent) : null;
    }

    private static void LaunchApp(string exePath, string workingDir, string[] args)
    {
        var psi = new ProcessStartInfo
        {
            FileName = exePath,
            WorkingDirectory = workingDir,
            UseShellExecute = false
        };
        foreach (var a in args)
            psi.ArgumentList.Add(a);

        Process.Start(psi);
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern int MessageBoxW(IntPtr hWnd, string text, string caption, uint type);
}
