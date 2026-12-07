using System.Diagnostics;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace EvgaZ20Controller.Services;

public sealed class UsbPowerEntry
{
    public string InstanceName { get; init; } = "";
    public string Label { get; init; } = "";
    public bool PowerOffAllowed { get; init; }
}

public sealed class UsbPowerStatus
{
    public bool IsElevated { get; init; }
    public bool? SelectiveSuspendAcEnabled { get; init; }
    public bool? SelectiveSuspendDcEnabled { get; init; }
    public List<UsbPowerEntry> Entries { get; init; } = [];
    public bool UnleashRgbRunning { get; init; }
    public string? Error { get; init; }

    public bool IsFullyFixed =>
        SelectiveSuspendAcEnabled == false &&
        SelectiveSuspendDcEnabled == false &&
        Entries.Count > 0 &&
        Entries.All(e => !e.PowerOffAllowed);
}

public static partial class UsbPowerService
{
    private const string UsbSubgroupGuid = "2a737441-1930-4402-8d77-b2bebba308a3";
    private const string SelectiveSuspendGuid = "48e6b7a6-50f5-4782-a5d4-53bb8f07e226";

    public static bool IsAdministrator()
    {
        using var identity = WindowsIdentity.GetCurrent();
        var principal = new WindowsPrincipal(identity);
        return principal.IsInRole(WindowsBuiltInRole.Administrator);
    }

    public static bool IsUnleashRgbRunning() =>
        Process.GetProcesses().Any(p =>
        {
            try { return p.ProcessName.Contains("Unleash", StringComparison.OrdinalIgnoreCase); }
            catch { return false; }
        });

    public static int StopUnleashRgbIfRunning()
    {
        int killed = 0;
        foreach (var proc in Process.GetProcesses())
        {
            try
            {
                if (proc.ProcessName.Contains("Unleash", StringComparison.OrdinalIgnoreCase))
                {
                    proc.Kill(entireProcessTree: true);
                    proc.WaitForExit(3000);
                    killed++;
                }
            }
            catch
            {
                // Ignore if process already exited or requires elevation.
            }
        }
        return killed;
    }

    public static UsbPowerStatus GetStatus()
    {
        bool isAdmin = IsAdministrator();
        bool unleashRunning = IsUnleashRgbRunning();

        try
        {
            var (ac, dc) = QuerySelectiveSuspend();
            var entries = QueryWmiPowerEntries();

            return new UsbPowerStatus
            {
                IsElevated = isAdmin,
                SelectiveSuspendAcEnabled = ac,
                SelectiveSuspendDcEnabled = dc,
                Entries = entries,
                UnleashRgbRunning = unleashRunning
            };
        }
        catch (Exception ex)
        {
            return new UsbPowerStatus
            {
                IsElevated = isAdmin,
                UnleashRgbRunning = unleashRunning,
                Error = ex.Message
            };
        }
    }

    public static (bool Success, string Message) ApplyNoSleepFix(bool allowUacPrompt = true)
    {
        if (!IsAdministrator())
        {
            if (!allowUacPrompt)
                return (false, "Administrator privileges are required to update Windows USB driver power settings.");
            return RunSelfElevated("--apply-usb-fix");
        }

        try
        {
            var sb = new StringBuilder();

            RunProcess("powercfg.exe", $"/setacvalueindex SCHEME_CURRENT {UsbSubgroupGuid} {SelectiveSuspendGuid} 0");
            RunProcess("powercfg.exe", $"/setdcvalueindex SCHEME_CURRENT {UsbSubgroupGuid} {SelectiveSuspendGuid} 0");
            RunProcess("powercfg.exe", "/setactive SCHEME_CURRENT");
            sb.AppendLine("USB Selective Suspend disabled (AC & DC).");

            string psScript = @"
$parents = @()
Get-PnpDevice -PresentOnly -ErrorAction SilentlyContinue | Where-Object { $_.InstanceId -match 'VID_3842&PID_260[AC]|VID_3842&PID_261[07]' } | ForEach-Object {
    $prop = Get-PnpDeviceProperty -InstanceId $_.InstanceId -KeyName 'DEVPKEY_Device_Parent' -ErrorAction SilentlyContinue
    if ($prop -and $prop.Data) { $parents += $prop.Data }
}
$parents = $parents | Select-Object -Unique
Get-CimInstance -Namespace root\wmi -ClassName MSPower_DeviceEnable -ErrorAction SilentlyContinue | Where-Object {
    $inst = $_.InstanceName
    ($inst -match 'VID_3842') -or ($parents | Where-Object { $inst.StartsWith($_, [System.StringComparison]::OrdinalIgnoreCase) })
} | ForEach-Object {
    if ($_.Enable) {
        $_ | Set-CimInstance -Property @{ Enable = $false } -ErrorAction SilentlyContinue
    }
    Write-Output ($_.InstanceName + '=False')
}
";
            var (code, output, err) = RunPowerShell(psScript);
            if (code == 0 && !string.IsNullOrWhiteSpace(output))
                sb.AppendLine("Disabled Device Manager power-off on Z20 interfaces & parent USB root hub.");
            else if (!string.IsNullOrWhiteSpace(err))
                sb.AppendLine("WMI note: " + err.Trim());

            UpdateUsbRegistryPowerFlags(disableSleep: true);
            sb.AppendLine("Updated USB device power parameters in registry.");

            return (true, sb.ToString().Trim());
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    public static (bool Success, string Message) RestoreDefaultUsbPower(bool allowUacPrompt = true)
    {
        if (!IsAdministrator())
        {
            if (!allowUacPrompt)
                return (false, "Administrator privileges are required.");
            return RunSelfElevated("--restore-usb-default");
        }

        try
        {
            RunProcess("powercfg.exe", $"/setacvalueindex SCHEME_CURRENT {UsbSubgroupGuid} {SelectiveSuspendGuid} 1");
            RunProcess("powercfg.exe", $"/setdcvalueindex SCHEME_CURRENT {UsbSubgroupGuid} {SelectiveSuspendGuid} 1");
            RunProcess("powercfg.exe", "/setactive SCHEME_CURRENT");

            string psScript = @"
Get-CimInstance -Namespace root\wmi -ClassName MSPower_DeviceEnable -ErrorAction SilentlyContinue | Where-Object {
    $_.InstanceName -match 'VID_3842'
} | ForEach-Object {
    $_ | Set-CimInstance -Property @{ Enable = $true } -ErrorAction SilentlyContinue
}
";
            RunPowerShell(psScript);
            UpdateUsbRegistryPowerFlags(disableSleep: false);
            return (true, "Restored default Windows USB power management.");
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    public static (bool Success, string Message) RunSelfElevated(string argument)
    {
        try
        {
            string? exePath = Environment.ProcessPath;
            if (string.IsNullOrEmpty(exePath))
                return (false, "Unable to determine executable path.");

            var psi = new ProcessStartInfo
            {
                FileName = exePath,
                Arguments = argument,
                UseShellExecute = true,
                Verb = "runas"
            };
            using var proc = Process.Start(psi);
            if (proc is null)
                return (false, "Failed to start elevated helper process.");
            proc.WaitForExit(30000);
            return proc.ExitCode == 0
                ? (true, "Elevated operation completed successfully.")
                : (false, $"Elevated helper exited with code {proc.ExitCode}.");
        }
        catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            return (false, "UAC prompt was cancelled.");
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    private static (bool? Ac, bool? Dc) QuerySelectiveSuspend()
    {
        var (code, output, _) = RunProcess("powercfg.exe", $"/q SCHEME_CURRENT {UsbSubgroupGuid} {SelectiveSuspendGuid}");
        if (code != 0 || string.IsNullOrWhiteSpace(output))
            return (null, null);

        bool? ac = null;
        bool? dc = null;

        var acMatch = AcIndexRegex().Match(output);
        if (acMatch.Success && int.TryParse(acMatch.Groups[1].Value, System.Globalization.NumberStyles.HexNumber, null, out int acVal))
            ac = acVal != 0;

        var dcMatch = DcIndexRegex().Match(output);
        if (dcMatch.Success && int.TryParse(dcMatch.Groups[1].Value, System.Globalization.NumberStyles.HexNumber, null, out int dcVal))
            dc = dcVal != 0;

        return (ac, dc);
    }

    private static List<UsbPowerEntry> QueryWmiPowerEntries()
    {
        string psScript = @"
$parents = @()
Get-PnpDevice -PresentOnly -ErrorAction SilentlyContinue | Where-Object { $_.InstanceId -match 'VID_3842&PID_260[AC]|VID_3842&PID_261[07]' } | ForEach-Object {
    $prop = Get-PnpDeviceProperty -InstanceId $_.InstanceId -KeyName 'DEVPKEY_Device_Parent' -ErrorAction SilentlyContinue
    if ($prop -and $prop.Data) { $parents += $prop.Data }
}
$parents = $parents | Select-Object -Unique
Get-CimInstance -Namespace root\wmi -ClassName MSPower_DeviceEnable -ErrorAction SilentlyContinue | Where-Object {
    $inst = $_.InstanceName
    ($inst -match 'VID_3842') -or ($parents | Where-Object { $inst.StartsWith($_, [System.StringComparison]::OrdinalIgnoreCase) })
} | ForEach-Object {
    Write-Output ($_.InstanceName + '|' + $_.Enable)
}
";
        var (_, output, _) = RunPowerShell(psScript);
        var entries = new List<UsbPowerEntry>();
        foreach (string rawLine in output.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            string[] parts = rawLine.Split('|');
            if (parts.Length != 2)
                continue;
            string inst = parts[0].Trim();
            bool enabled = bool.TryParse(parts[1].Trim(), out bool val) && val;
            string label = inst.Contains("ROOT_HUB", StringComparison.OrdinalIgnoreCase)
                ? "Z20 Parent USB Root Hub"
                : inst.Contains("MI_00", StringComparison.OrdinalIgnoreCase) ? "Z20 Interface MI_00 (Keyboard)"
                : inst.Contains("MI_01", StringComparison.OrdinalIgnoreCase) ? "Z20 Interface MI_01 (RGB / HID / Media)"
                : inst.Contains("MI_02", StringComparison.OrdinalIgnoreCase) ? "Z20 Interface MI_02 (N-Key / Macro)"
                : inst;

            entries.Add(new UsbPowerEntry
            {
                InstanceName = inst,
                Label = label,
                PowerOffAllowed = enabled
            });
        }
        return entries;
    }

    private static void UpdateUsbRegistryPowerFlags(bool disableSleep)
    {
        try
        {
            using var usbRoot = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\USB", writable: false);
            if (usbRoot is null) return;

            foreach (string deviceKeyName in usbRoot.GetSubKeyNames())
            {
                if (!deviceKeyName.Contains("VID_3842", StringComparison.OrdinalIgnoreCase))
                    continue;

                using var deviceKey = usbRoot.OpenSubKey(deviceKeyName, writable: false);
                if (deviceKey is null) continue;

                foreach (string instanceName in deviceKey.GetSubKeyNames())
                {
                    try
                    {
                        using var paramKey = Registry.LocalMachine.OpenSubKey(
                            $@"SYSTEM\CurrentControlSet\Enum\USB\{deviceKeyName}\{instanceName}\Device Parameters",
                            writable: true);
                        if (paramKey is null) continue;

                        if (disableSleep)
                        {
                            paramKey.SetValue("EnhancedPowerManagementEnabled", 0, RegistryValueKind.DWord);
                            paramKey.SetValue("DeviceSelectiveSuspended", 0, RegistryValueKind.DWord);
                            paramKey.SetValue("SelectiveSuspendEnabled", 0, RegistryValueKind.DWord);
                            paramKey.SetValue("AllowIdleIrpInD3", 0, RegistryValueKind.DWord);
                        }
                        else
                        {
                            paramKey.DeleteValue("EnhancedPowerManagementEnabled", throwOnMissingValue: false);
                            paramKey.DeleteValue("DeviceSelectiveSuspended", throwOnMissingValue: false);
                            paramKey.DeleteValue("SelectiveSuspendEnabled", throwOnMissingValue: false);
                            paramKey.DeleteValue("AllowIdleIrpInD3", throwOnMissingValue: false);
                        }
                    }
                    catch
                    {
                        // Some Enum subkeys are protected by SYSTEM ACLs; WMI MSPower_DeviceEnable + powercfg handle those.
                    }
                }
            }
        }
        catch
        {
            // Best-effort registry flags.
        }
    }

    internal static (int ExitCode, string StdOut, string StdErr) RunPowerShell(string script)
    {
        string encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(script));
        return RunProcess("powershell.exe", $"-NoProfile -NonInteractive -InputFormat None -ExecutionPolicy Bypass -EncodedCommand {encoded}");
    }

    internal static (int ExitCode, string StdOut, string StdErr) RunProcess(string fileName, string arguments)
    {
        using var proc = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = fileName,
                Arguments = arguments,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            }
        };
        proc.Start();
        proc.StandardInput.Close();
        var stdoutTask = proc.StandardOutput.ReadToEndAsync();
        var stderrTask = proc.StandardError.ReadToEndAsync();
        if (!proc.WaitForExit(15000))
        {
            try { proc.Kill(entireProcessTree: true); } catch { }
        }
        string stdout = stdoutTask.Wait(2000) ? stdoutTask.Result : "";
        string stderr = stderrTask.Wait(2000) ? stderrTask.Result : "";
        return (proc.HasExited ? proc.ExitCode : -1, stdout, stderr);
    }

    [GeneratedRegex(@"Current AC Power Setting Index:\s*0x([0-9a-fA-F]+)", RegexOptions.IgnoreCase)]
    private static partial Regex AcIndexRegex();

    [GeneratedRegex(@"Current DC Power Setting Index:\s*0x([0-9a-fA-F]+)", RegexOptions.IgnoreCase)]
    private static partial Regex DcIndexRegex();
}
