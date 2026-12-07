using System.IO;
using System.Security;
using System.Security.Principal;

namespace EvgaZ20Controller.Services;

public static class StartupTaskService
{
    public const string TaskName = "EVGA Z20 LED Controller";

    public static bool IsInstalled()
    {
        var (code, _, _) = UsbPowerService.RunProcess("schtasks.exe", $"/Query /TN \"{TaskName}\"");
        return code == 0;
    }

    public static (bool Success, string Message) Install(string? exePath = null, bool allowUacPrompt = true)
    {
        if (!UsbPowerService.IsAdministrator())
        {
            if (!allowUacPrompt)
                return (false, "Administrator privileges are required to register the silent elevated startup task.");
            return UsbPowerService.RunSelfElevated("--install-startup");
        }

        string targetExe = exePath ?? Environment.ProcessPath ?? "";
        if (string.IsNullOrWhiteSpace(targetExe) || !File.Exists(targetExe))
            return (false, "Could not resolve executable path for startup task.");

        string currentUser = WindowsIdentity.GetCurrent().Name;
        string escapedUser = SecurityElement.Escape(currentUser) ?? currentUser;
        string escapedExe = SecurityElement.Escape(targetExe) ?? targetExe;
        string escapedDir = SecurityElement.Escape(Path.GetDirectoryName(targetExe) ?? "") ?? "";

        string xml = $@"<?xml version=""1.0"" encoding=""UTF-16""?>
<Task version=""1.4"" xmlns=""http://schemas.microsoft.com/windows/2004/02/mit/task"">
  <RegistrationInfo>
    <Description>Silent elevated startup for EVGA Z20 LED Controller and USB keep-awake service.</Description>
  </RegistrationInfo>
  <Triggers>
    <LogonTrigger>
      <Enabled>true</Enabled>
      <UserId>{escapedUser}</UserId>
    </LogonTrigger>
  </Triggers>
  <Principals>
    <Principal id=""Author"">
      <UserId>{escapedUser}</UserId>
      <LogonType>InteractiveToken</LogonType>
      <RunLevel>HighestAvailable</RunLevel>
    </Principal>
  </Principals>
  <Settings>
    <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
    <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
    <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
    <AllowHardTerminate>false</AllowHardTerminate>
    <StartWhenAvailable>true</StartWhenAvailable>
    <RunOnlyIfNetworkAvailable>false</RunOnlyIfNetworkAvailable>
    <IdleSettings>
      <StopOnIdleEnd>false</StopOnIdleEnd>
      <RestartOnIdle>false</RestartOnIdle>
    </IdleSettings>
    <AllowStartOnDemand>true</AllowStartOnDemand>
    <Enabled>true</Enabled>
    <Hidden>false</Hidden>
    <RunOnlyIfIdle>false</RunOnlyIfIdle>
    <DisallowStartOnRemoteAppSession>false</DisallowStartOnRemoteAppSession>
    <UseUnifiedSchedulingEngine>true</UseUnifiedSchedulingEngine>
    <WakeToRun>false</WakeToRun>
    <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>
    <Priority>7</Priority>
  </Settings>
  <Actions Context=""Author"">
    <Exec>
      <Command>{escapedExe}</Command>
      <Arguments>--minimized</Arguments>
      <WorkingDirectory>{escapedDir}</WorkingDirectory>
    </Exec>
  </Actions>
</Task>";

        string tempXml = Path.Combine(Path.GetTempPath(), $"evga_z20_task_{Guid.NewGuid():N}.xml");
        try
        {
            File.WriteAllText(tempXml, xml, System.Text.Encoding.Unicode);
            var (code, stdout, stderr) = UsbPowerService.RunProcess("schtasks.exe", $"/Create /TN \"{TaskName}\" /XML \"{tempXml}\" /F");
            if (code == 0)
                return (true, "Scheduled task registered for silent elevated boot with Windows.");
            return (false, $"schtasks failed ({code}): {stderr} {stdout}".Trim());
        }
        finally
        {
            try { if (File.Exists(tempXml)) File.Delete(tempXml); } catch { }
        }
    }

    public static (bool Success, string Message) Uninstall(bool allowUacPrompt = true)
    {
        if (!IsInstalled())
            return (true, "Startup task is not currently installed.");

        if (!UsbPowerService.IsAdministrator())
        {
            if (!allowUacPrompt)
                return (false, "Administrator privileges are required to remove the startup task.");
            return UsbPowerService.RunSelfElevated("--remove-startup");
        }

        var (code, stdout, stderr) = UsbPowerService.RunProcess("schtasks.exe", $"/Delete /TN \"{TaskName}\" /F");
        return code == 0
            ? (true, "Startup task removed.")
            : (false, $"schtasks delete failed ({code}): {stderr} {stdout}".Trim());
    }

    public static (bool Success, string Message) SetupAll(bool allowUacPrompt = true)
    {
        if (!UsbPowerService.IsAdministrator())
        {
            if (!allowUacPrompt)
                return (false, "Administrator privileges are required.");
            return UsbPowerService.RunSelfElevated("--setup-all");
        }

        var (usbOk, usbMsg) = UsbPowerService.ApplyNoSleepFix(allowUacPrompt: false);
        var (taskOk, taskMsg) = Install(allowUacPrompt: false);
        return (usbOk && taskOk, $"{usbMsg}\n{taskMsg}".Trim());
    }
}
