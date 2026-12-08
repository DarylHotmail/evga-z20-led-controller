using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using EvgaZ20Controller.Models;
using EvgaZ20Controller.Protocol;
using EvgaZ20Controller.Services;

namespace EvgaZ20Controller;

public partial class App : System.Windows.Application
{
    private const string SingleInstanceMutexName = @"Local\EvgaZ20Controller_SingleInstance";
    private const string ShowWindowEventName = @"Local\EvgaZ20Controller_ShowWindow";

    private Mutex? _instanceMutex;
    private EventWaitHandle? _showWindowEvent;
    private SettingsService? _settingsService;
    private AppSettings? _settings;
    private Z20Controller? _controller;
    private KeepAwakeWatchdog? _watchdog;
    private TrayManager? _trayManager;
    private MainWindow? _mainWindow;

    [DllImport("kernel32.dll")]
    private static extern bool AttachConsole(int dwProcessId);

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        string[] args = e.Args;
        if (HasArg(args, "--self-test"))
        {
            if (!Console.IsOutputRedirected)
                AttachConsole(-1);
            int code = RunSelfTest();
            Console.Out.Flush();
            Environment.Exit(code);
            return;
        }

        if (HasArg(args, "--apply-usb-fix"))
        {
            var (ok, _) = UsbPowerService.ApplyNoSleepFix(allowUacPrompt: false);
            Environment.Exit(ok ? 0 : 1);
            return;
        }

        if (HasArg(args, "--restore-usb-default"))
        {
            var (ok, _) = UsbPowerService.RestoreDefaultUsbPower(allowUacPrompt: false);
            Environment.Exit(ok ? 0 : 1);
            return;
        }

        if (HasArg(args, "--install-startup"))
        {
            var (ok, _) = StartupTaskService.Install(allowUacPrompt: false);
            Environment.Exit(ok ? 0 : 1);
            return;
        }

        if (HasArg(args, "--remove-startup"))
        {
            var (ok, _) = StartupTaskService.Uninstall(allowUacPrompt: false);
            Environment.Exit(ok ? 0 : 1);
            return;
        }

        if (HasArg(args, "--setup-all"))
        {
            var (ok, _) = StartupTaskService.SetupAll(allowUacPrompt: false);
            Environment.Exit(ok ? 0 : 1);
            return;
        }

        _instanceMutex = new Mutex(initiallyOwned: true, SingleInstanceMutexName, out bool createdNew);
        if (!createdNew)
        {
            try
            {
                using var evt = EventWaitHandle.OpenExisting(ShowWindowEventName);
                evt.Set();
            }
            catch
            {
                // Best effort signal to running instance.
            }
            Shutdown(0);
            return;
        }

        _showWindowEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowWindowEventName);
        StartShowWindowListener();

        _settingsService = new SettingsService();
        _settings = _settingsService.Load();
        _controller = new Z20Controller();

        if (_settings.AutoEnforceUsbNoSleepOnBoot && UsbPowerService.IsAdministrator())
        {
            Task.Run(() => UsbPowerService.ApplyNoSleepFix(allowUacPrompt: false));
        }

        _watchdog = new KeepAwakeWatchdog(_controller, () => _settings);
        _trayManager = new TrayManager(
            showWindow: ShowMainWindow,
            toggleLeds: ToggleLedsFromTray,
            applyQuickPattern: ApplyQuickPatternFromTray,
            setBrightness: SetBrightnessFromTray,
            fixUsbSleep: FixUsbSleepFromTray,
            exitApp: ExitApplication);

        _mainWindow = new MainWindow(_controller, _settingsService, _settings, _watchdog, _trayManager);

        // Initialize hardware state asynchronously so UI shows immediately.
        Task.Run(() =>
        {
            if (_controller.Connect())
            {
                if (_settings.AutoDisableTofSleep)
                    _controller.DisableTofSleep();

                if (_settings.RestoreLightingOnWakeAndReconnect)
                {
                    if (!_settings.LedsEnabled)
                        _controller.TurnOff();
                    else if (_settings.CustomZoneModeActive)
                        _controller.ApplyCustomZoneColors(_settings.CustomZones);
                    else
                        _controller.ApplyLightingEffect(_settings.Lighting);
                }
            }

            Dispatcher.Invoke(() =>
            {
                _mainWindow.RefreshHardwareBanner();
                _trayManager.UpdateState(_controller.IsConnected, _settings.LedsEnabled);
            });
        });

        _watchdog.Start();

        bool startMinimized = HasArg(args, "--minimized");
        if (!startMinimized)
        {
            _mainWindow.Show();
            _mainWindow.Activate();
        }
    }

    private void StartShowWindowListener()
    {
        var thread = new Thread(() =>
        {
            while (_showWindowEvent is not null)
            {
                try
                {
                    _showWindowEvent.WaitOne();
                    Dispatcher.Invoke(ShowMainWindow);
                }
                catch (ObjectDisposedException)
                {
                    break;
                }
                catch
                {
                    break;
                }
            }
        })
        {
            IsBackground = true,
            Name = "ShowWindowListener"
        };
        thread.Start();
    }

    public void ShowMainWindow()
    {
        if (_mainWindow is null) return;
        if (!_mainWindow.IsVisible)
            _mainWindow.Show();
        if (_mainWindow.WindowState == WindowState.Minimized)
            _mainWindow.WindowState = WindowState.Normal;
        _mainWindow.Activate();
        _mainWindow.Topmost = true;
        _mainWindow.Topmost = false;
        _mainWindow.Focus();
    }

    private void ToggleLedsFromTray()
    {
        if (_mainWindow is null) return;
        Dispatcher.Invoke(() => _mainWindow.ToggleMasterLeds());
    }

    private void ApplyQuickPatternFromTray(LedMainMode mode)
    {
        if (_mainWindow is null) return;
        Dispatcher.Invoke(() => _mainWindow.SelectAndApplyPattern(mode));
    }

    private void SetBrightnessFromTray(int percent)
    {
        if (_mainWindow is null) return;
        Dispatcher.Invoke(() => _mainWindow.SetMasterBrightness(percent));
    }

    private void FixUsbSleepFromTray()
    {
        if (_mainWindow is null) return;
        Dispatcher.Invoke(() => _mainWindow.RunUsbSleepFix());
    }

    public void ExitApplication()
    {
        _watchdog?.Dispose();
        _trayManager?.Dispose();
        if (_mainWindow is not null)
        {
            _mainWindow.AllowClose = true;
            _mainWindow.Close();
        }
        _showWindowEvent?.Dispose();
        _showWindowEvent = null;
        try { _instanceMutex?.ReleaseMutex(); } catch { }
        _instanceMutex?.Dispose();
        Shutdown(0);
    }

    private static bool HasArg(string[] args, string flag) =>
        args.Any(a => string.Equals(a, flag, StringComparison.OrdinalIgnoreCase));

    private static int RunSelfTest()
    {
        var lines = new List<string>();
        bool allPassed = true;

        void Check(string name, bool condition, string detail)
        {
            string tag = condition ? "PASS" : "FAIL";
            string line = $"[{tag}] {name}: {detail}";
            lines.Add(line);
            Console.WriteLine(line);
            if (!condition) allPassed = false;
        }

        var ver = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version;
        string verStr = ver is not null ? $"v{ver.Major}.{ver.Minor}.{ver.Build}" : "v1.2.0";
        Check("AppVersion", ver is not null && ver.Major == 1 && ver.Minor == 2, verStr);

        // 1. Protocol unit assertions (report lengths & two's complement checksums)
        var genReport = Z20Controller.BuildGeneralReport(GeneralUsbMainCommand.ReadFirmwareVersion, 1);
        Check("GeneralReportLength", genReport.Length == 17, $"length={genReport.Length}");

        var ramData = new byte[128];
        ramData[0] = 1;
        ramData[1] = 2;
        var ramReport = Z20Controller.BuildRamReport(RamMainCommand.LedLightingEffectMode, RamSubCommand.Write, ramData);
        byte expectedRamChk = unchecked((byte)(0 - 3));
        Check("RamReportFormat", ramReport.Length == 136 && ramReport[4] == 0 && ramReport[5] == 0 && ramReport[7] == expectedRamChk,
            $"len={ramReport.Length}, sub=({ramReport[4]},{ramReport[5]}), chk=0x{ramReport[7]:X2} (expected 0x{expectedRamChk:X2})");

        var leds = new Z20Color[Z20Controller.LedPositionCount];
        leds[0] = new Z20Color(255, 1, 2, 3);
        var colorReport = Z20Controller.BuildColorSettingReport(true, leds);
        byte expectedColorChk = unchecked((byte)(0 - (255 + 1 + 2 + 3)));
        Check("ColorSettingReportFormat", colorReport.Length == 792 && colorReport[7] == expectedColorChk,
            $"len={colorReport.Length}, chk=0x{colorReport[7]:X2} (expected 0x{expectedColorChk:X2})");

        // 2. Live HID device verification
        var ctrl = new Z20Controller();
        bool connected = ctrl.Connect();
        Check("LiveHidConnect", connected, connected
            ? $"VID=0x{ctrl.VendorId:X4} PID=0x{ctrl.ProductId:X4} Path={ctrl.DevicePath}"
            : (ctrl.LastError ?? "Not connected"));

        if (connected)
        {
            string? fw = ctrl.ReadFirmwareVersion();
            Check("ReadFirmwareVersion", !string.IsNullOrEmpty(fw), $"FW={fw ?? "null"}");

            byte? profile = ctrl.GetProfileNumber();
            Check("GetProfileNumber", profile is >= 1 and <= 9, $"Profile={profile?.ToString() ?? "null"}");

            var originalMode = ctrl.ReadLedMode();
            Check("ReadLedMode", originalMode.HasValue, originalMode.HasValue
                ? $"Main={originalMode.Value.MainMode} ({(byte)originalMode.Value.MainMode}), Sub={originalMode.Value.SubMode} ({(byte)originalMode.Value.SubMode})"
                : "Failed to read LED mode");

            var testStatic = new LightingState
            {
                MainMode = LedMainMode.StaticOn,
                BrightnessPercent = 100,
                ZoneSelect = LedZoneSelect.All,
                Colors = ["#00C8FF", "#FFFFFF", "#FFFFFF", "#FFFFFF", "#FFFFFF", "#FFFFFF", "#FFFFFF", "#FFFFFF"]
            };
            bool writeStatic = ctrl.ApplyLightingEffect(testStatic);
            var afterStatic = ctrl.ReadLedMode();
            Check("WriteAndVerifyStaticOn", writeStatic && afterStatic?.MainMode == LedMainMode.StaticOn,
                $"write={writeStatic}, readMain={afterStatic?.MainMode}");

            bool writeOff = ctrl.TurnOff();
            var afterOff = ctrl.ReadLedMode();
            Check("WriteAndVerifyOff", writeOff && afterOff?.MainMode == LedMainMode.Off,
                $"write={writeOff}, readMain={afterOff?.MainMode}");

            bool writeCustomZones = ctrl.ApplyCustomZoneColors(new CustomZoneState());
            bool leaveCustomZones = ctrl.LeaveCustomColorMode();
            Check("WriteCustomZonesAndLeave", writeCustomZones && leaveCustomZones,
                $"enter={writeCustomZones}, leave={leaveCustomZones}");

            // Restore original lighting mode (fallback to SpiralRainbow CW if original was Off)
            var restoreMode = originalMode?.MainMode ?? LedMainMode.SpiralRainbow;
            if (restoreMode == LedMainMode.Off)
                restoreMode = LedMainMode.SpiralRainbow;

            var restoreState = new LightingState
            {
                MainMode = restoreMode,
                DirectionIndex = (int)(originalMode?.SubMode ?? LedSubMode.Clockwise),
                BrightnessPercent = 100,
                SpeedPercent = 50,
                ZoneSelect = LedZoneSelect.All
            };
            bool restored = ctrl.ApplyLightingEffect(restoreState);
            Check("RestoreLightingState", restored, $"restored={restoreMode}");

            var tofState = ctrl.ReadTofState();
            Check("ReadTofState", tofState is not null, tofState is not null
                ? $"Enabled={tofState.TofEnabled}, Dist={tofState.DistanceCm}cm, App={tofState.ApproachingAction}, Leave={tofState.LeavingAction}"
                : "Failed to read ToF state");

            var keyA = ctrl.ReadKeyFunction(67);
            var defA = ctrl.ReadKeyFunction(67, secondary: false, readDefault: true);
            Check("ReadKeyFunctionA", keyA.HasValue && defA.HasValue && defA.Value.Function == KeyFunction.KeyboardEmulation && defA.Value.Param2 == 0x04,
                $"current={keyA}, default={defA}");

            var origScrLk = ctrl.ReadKeyFunction(15);
            bool disScrLk = ctrl.DisableKey(15);
            var afterDis = ctrl.ReadKeyFunction(15);
            bool rstScrLk = ctrl.ResetKeyToDefault(15);
            var afterRst = ctrl.ReadKeyFunction(15);
            if (origScrLk.HasValue && origScrLk.Value != afterRst)
                ctrl.WriteKeyFunction(15, origScrLk.Value);
            Check("KeyDisableAndResetRoundTrip", disScrLk && afterDis?.IsDisabled == true && rstScrLk && afterRst?.IsDisabled == false,
                $"disable={disScrLk} ({afterDis}), reset={rstScrLk} ({afterRst})");
        }

        // 3. USB Power inspection
        var usbStatus = UsbPowerService.GetStatus();
        Check("UsbPowerInspection", string.IsNullOrEmpty(usbStatus.Error) && usbStatus.Entries.Count > 0,
            $"Admin={usbStatus.IsElevated}, SelSuspAC={usbStatus.SelectiveSuspendAcEnabled}, SelSuspDC={usbStatus.SelectiveSuspendDcEnabled}, Entries={usbStatus.Entries.Count}");

        try
        {
            string logDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "EvgaZ20Controller");
            Directory.CreateDirectory(logDir);
            File.WriteAllLines(Path.Combine(logDir, "self-test.log"), lines);
        }
        catch { }

        return allPassed ? 0 : 1;
    }
}
