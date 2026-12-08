using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using Microsoft.Win32;

namespace EvgaZ20Setup;

public sealed class InstallOptions
{
    public string InstallDir { get; set; } = InstallerEngine.DefaultInstallDir;
    public bool CreateStartMenu { get; set; } = true;
    public bool CreateDesktopShortcut { get; set; } = true;
    public bool EnableBootWithWindows { get; set; } = true;
    public bool ApplyUsbNoSleepFix { get; set; } = true;
    public bool LaunchAfterFinish { get; set; } = true;
}

public static class InstallerEngine
{
    public const string AppDisplayName = "EVGA Z20 LED Controller";
    public const string AppVersion = "1.1.0";
    public const string PublisherName = "EVGA Z20 LED Controller";
    public const string ExeName = "EvgaZ20Controller.exe";
    public const string IconName = "app.ico";
    public const string UninstallerName = "Uninstall.exe";
    public const string ScheduledTaskName = "EVGA Z20 LED Controller";

    public static readonly string DefaultInstallDir = @"C:\Program Files\EVGA Z20 LED Controller";
    public const string UninstallRegKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\EvgaZ20Controller";

    public static string StartMenuFolder =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms), AppDisplayName);

    public static string DesktopShortcutPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory), $"{AppDisplayName}.lnk");

    public static string? GetInstalledPath()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(UninstallRegKey);
            return key?.GetValue("InstallLocation") as string;
        }
        catch
        {
            return null;
        }
    }

    public static (bool Passed, List<string> Logs) VerifyPayload()
    {
        var logs = new List<string>();
        bool ok = true;

        try
        {
            using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("app-payload.zip");
            if (stream is null)
            {
                logs.Add("[FAIL] Embedded resource 'app-payload.zip' not found.");
                return (false, logs);
            }

            using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
            var entryNames = archive.Entries.Select(e => e.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
            bool hasExe = entryNames.Contains(ExeName);
            bool hasIco = entryNames.Contains(IconName);
            logs.Add(hasExe
                ? $"[PASS] Embedded payload contains {ExeName} ({archive.GetEntry(ExeName)!.Length} bytes)."
                : $"[FAIL] Embedded payload missing {ExeName}.");
            logs.Add(hasIco
                ? $"[PASS] Embedded payload contains {IconName} ({archive.GetEntry(IconName)!.Length} bytes)."
                : $"[FAIL] Embedded payload missing {IconName}.");
            ok &= hasExe && hasIco;

            string tempDir = Path.Combine(Path.GetTempPath(), $"evga_z20_setup_verify_{Guid.NewGuid():N}");
            Directory.CreateDirectory(tempDir);
            try
            {
                string lnkPath = Path.Combine(tempDir, "TestShortcut.lnk");
                ShortcutHelper.CreateShortcut(
                    lnkPath,
                    @"C:\Windows\System32\notepad.exe",
                    "--minimized",
                    tempDir,
                    "Verify Shortcut",
                    @"C:\Windows\System32\notepad.exe");
                bool lnkExists = File.Exists(lnkPath) && new FileInfo(lnkPath).Length > 0;
                logs.Add(lnkExists
                    ? $"[PASS] ShortcutHelper created valid .lnk ({new FileInfo(lnkPath).Length} bytes)."
                    : "[FAIL] ShortcutHelper did not produce a valid .lnk file.");
                ok &= lnkExists;
            }
            finally
            {
                try { Directory.Delete(tempDir, recursive: true); } catch { }
            }
        }
        catch (Exception ex)
        {
            logs.Add($"[FAIL] Exception during payload verification: {ex.Message}");
            ok = false;
        }

        return (ok, logs);
    }

    public static void Install(InstallOptions opts, Action<string, int> reportProgress)
    {
        string installDir = string.IsNullOrWhiteSpace(opts.InstallDir)
            ? DefaultInstallDir
            : opts.InstallDir.Trim();
        string exePath = Path.Combine(installDir, ExeName);
        string iconPath = Path.Combine(installDir, IconName);
        string uninstallPath = Path.Combine(installDir, UninstallerName);

        reportProgress("Stopping any running EVGA Z20 Controller instances...", 10);
        StopRunningApp();

        reportProgress($"Creating folder {installDir}...", 22);
        Directory.CreateDirectory(installDir);

        reportProgress("Extracting application files...", 40);
        using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("app-payload.zip")
            ?? throw new InvalidOperationException("Embedded payload 'app-payload.zip' is missing."))
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Read))
        {
            archive.ExtractToDirectory(installDir, overwriteFiles: true);
        }

        reportProgress("Installing uninstaller...", 55);
        string? selfExe = Environment.ProcessPath;
        if (!string.IsNullOrEmpty(selfExe) &&
            File.Exists(selfExe) &&
            !string.Equals(Path.GetFullPath(selfExe), Path.GetFullPath(uninstallPath), StringComparison.OrdinalIgnoreCase))
        {
            File.Copy(selfExe, uninstallPath, overwrite: true);
        }

        if (opts.CreateStartMenu)
        {
            reportProgress("Creating Start Menu shortcuts...", 65);
            Directory.CreateDirectory(StartMenuFolder);
            ShortcutHelper.CreateShortcut(
                Path.Combine(StartMenuFolder, $"{AppDisplayName}.lnk"),
                exePath,
                "",
                installDir,
                "Control EVGA Z20 RGB lighting and keep USB drivers awake",
                iconPath);

            ShortcutHelper.CreateShortcut(
                Path.Combine(StartMenuFolder, $"Uninstall {AppDisplayName}.lnk"),
                uninstallPath,
                "--uninstall",
                installDir,
                $"Uninstall {AppDisplayName}",
                iconPath);
        }

        if (opts.CreateDesktopShortcut)
        {
            reportProgress("Creating Desktop shortcut...", 72);
            ShortcutHelper.CreateShortcut(
                DesktopShortcutPath,
                exePath,
                "",
                installDir,
                "Control EVGA Z20 RGB lighting and keep USB drivers awake",
                iconPath);
        }

        reportProgress("Registering app in Windows Apps & Features...", 80);
        long estimatedKb = 0;
        if (File.Exists(exePath)) estimatedKb += new FileInfo(exePath).Length / 1024;
        if (File.Exists(uninstallPath)) estimatedKb += new FileInfo(uninstallPath).Length / 1024;

        using (var key = Registry.LocalMachine.CreateSubKey(UninstallRegKey, writable: true))
        {
            key.SetValue("DisplayName", AppDisplayName);
            key.SetValue("DisplayVersion", AppVersion);
            key.SetValue("Publisher", PublisherName);
            key.SetValue("InstallLocation", installDir);
            key.SetValue("DisplayIcon", iconPath);
            key.SetValue("UninstallString", $"\"{uninstallPath}\" --uninstall");
            key.SetValue("QuietUninstallString", $"\"{uninstallPath}\" --uninstall");
            key.SetValue("EstimatedSize", (int)Math.Max(100, estimatedKb), RegistryValueKind.DWord);
            key.SetValue("NoModify", 1, RegistryValueKind.DWord);
            key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
        }

        if (opts.ApplyUsbNoSleepFix)
        {
            reportProgress("Disabling Windows USB Selective Suspend & Z20 sleep...", 88);
            RunElevatedHelper(exePath, "--apply-usb-fix", 20000);
        }

        if (opts.EnableBootWithWindows)
        {
            reportProgress("Registering silent elevated Boot with Windows task...", 95);
            RunElevatedHelper(exePath, "--install-startup", 15000);
        }

        reportProgress("Installation completed successfully.", 100);
    }

    public static void Uninstall(Action<string, int> reportProgress)
    {
        string installDir = GetInstalledPath() ?? Path.GetDirectoryName(Environment.ProcessPath) ?? DefaultInstallDir;

        reportProgress("Stopping running EVGA Z20 Controller...", 15);
        StopRunningApp();

        reportProgress("Removing Boot with Windows scheduled task...", 35);
        RunProcess("schtasks.exe", $"/Delete /TN \"{ScheduledTaskName}\" /F", 10000);

        reportProgress("Removing Start Menu & Desktop shortcuts...", 55);
        try { if (Directory.Exists(StartMenuFolder)) Directory.Delete(StartMenuFolder, recursive: true); } catch { }
        try { if (File.Exists(DesktopShortcutPath)) File.Delete(DesktopShortcutPath); } catch { }

        reportProgress("Removing Windows Apps & Features registration...", 75);
        try { Registry.LocalMachine.DeleteSubKeyTree(UninstallRegKey, throwOnMissingSubKey: false); } catch { }

        reportProgress("Cleaning up installed files...", 90);
        try
        {
            string exePath = Path.Combine(installDir, ExeName);
            string icoPath = Path.Combine(installDir, IconName);
            if (File.Exists(exePath)) File.Delete(exePath);
            if (File.Exists(icoPath)) File.Delete(icoPath);
        }
        catch { }

        if (Directory.Exists(installDir))
        {
            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = "cmd.exe",
                    Arguments = $"/c ping 127.0.0.1 -n 3 > nul & rd /s /q \"{installDir}\"",
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.Windows)
                });
            }
            catch { }
        }

        reportProgress("Uninstallation complete.", 100);
    }

    public static void LaunchInstalledApp(string installDir)
    {
        string exePath = Path.Combine(installDir, ExeName);
        if (!File.Exists(exePath)) return;

        Process.Start(new ProcessStartInfo
        {
            FileName = exePath,
            WorkingDirectory = installDir,
            UseShellExecute = true
        });
    }

    private static void StopRunningApp()
    {
        foreach (var proc in Process.GetProcessesByName("EvgaZ20Controller"))
        {
            try
            {
                proc.Kill(entireProcessTree: true);
                proc.WaitForExit(3000);
            }
            catch { }
        }
        Thread.Sleep(300);
    }

    private static void RunElevatedHelper(string exePath, string arguments, int timeoutMs)
    {
        if (!File.Exists(exePath)) return;
        RunProcess(exePath, arguments, timeoutMs);
    }

    private static void RunProcess(string fileName, string arguments, int timeoutMs)
    {
        try
        {
            using var proc = Process.Start(new ProcessStartInfo
            {
                FileName = fileName,
                Arguments = arguments,
                UseShellExecute = false,
                CreateNoWindow = true
            });
            proc?.WaitForExit(timeoutMs);
        }
        catch { }
    }
}
