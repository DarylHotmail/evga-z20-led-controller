using EvgaZ20Controller.Models;
using EvgaZ20Controller.Protocol;
using Microsoft.Win32;

namespace EvgaZ20Controller.Services;

public sealed class KeepAwakeWatchdog : IDisposable
{
    private readonly Z20Controller _controller;
    private readonly Func<AppSettings> _getSettings;
    private readonly object _tickLock = new();
    private System.Threading.Timer? _timer;
    private bool _lastConnected;
    private bool _disposed;

    public event Action<bool, string?>? ConnectionStateChanged;
    public event Action<string>? StatusMessage;

    public KeepAwakeWatchdog(Z20Controller controller, Func<AppSettings> getSettings)
    {
        _controller = controller;
        _getSettings = getSettings;
    }

    public void Start()
    {
        SystemEvents.PowerModeChanged += OnPowerModeChanged;
        SystemEvents.SessionSwitch += OnSessionSwitch;

        int intervalMs = Math.Max(5, _getSettings().KeepAliveSeconds) * 1000;
        _lastConnected = _controller.IsConnected;
        _timer = new System.Threading.Timer(_ => OnTick(), null, intervalMs, intervalMs);
    }

    public void UpdateInterval()
    {
        if (_timer is null || _disposed) return;
        int intervalMs = Math.Max(5, _getSettings().KeepAliveSeconds) * 1000;
        _timer.Change(intervalMs, intervalMs);
    }

    public void RestoreActiveHardwareState()
    {
        var settings = _getSettings();
        if (!_controller.Connect())
            return;

        if (settings.AutoDisableTofSleep)
            _controller.DisableTofSleep();

        if (!settings.LedsEnabled)
        {
            _controller.TurnOff();
        }
        else if (settings.CustomZoneModeActive)
        {
            _controller.ApplyCustomZoneColors(settings.CustomZones);
        }
        else
        {
            _controller.ApplyLightingEffect(settings.Lighting);
        }
    }

    private void OnPowerModeChanged(object? sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode != PowerModes.Resume) return;

        Task.Run(async () =>
        {
            await Task.Delay(1200);
            var settings = _getSettings();
            if (settings.AutoEnforceUsbNoSleepOnBoot && UsbPowerService.IsAdministrator())
                UsbPowerService.ApplyNoSleepFix(allowUacPrompt: false);

            if (settings.RestoreLightingOnWakeAndReconnect)
            {
                RestoreActiveHardwareState();
                StatusMessage?.Invoke("Restored keyboard lighting and anti-sleep state after Windows resume.");
            }
            NotifyConnectionState();
        });
    }

    private void OnSessionSwitch(object? sender, SessionSwitchEventArgs e)
    {
        if (e.Reason != SessionSwitchReason.SessionUnlock) return;

        Task.Run(async () =>
        {
            await Task.Delay(500);
            if (_getSettings().RestoreLightingOnWakeAndReconnect)
            {
                RestoreActiveHardwareState();
                StatusMessage?.Invoke("Re-applied keyboard lighting after unlock.");
            }
            NotifyConnectionState();
        });
    }

    private void OnTick()
    {
        if (_disposed) return;
        if (!Monitor.TryEnter(_tickLock)) return;
        try
        {
            var settings = _getSettings();
            if (!settings.EnableHidKeepAlive)
                return;

            bool alive = _controller.Ping();
            if (!alive)
            {
                alive = _controller.Connect() && _controller.Ping();
                if (alive && settings.RestoreLightingOnWakeAndReconnect)
                {
                    RestoreActiveHardwareState();
                    StatusMessage?.Invoke("Keyboard reconnected — restored lighting and anti-sleep settings.");
                }
            }

            if (alive != _lastConnected)
            {
                _lastConnected = alive;
                NotifyConnectionState();
            }
        }
        finally
        {
            Monitor.Exit(_tickLock);
        }
    }

    private void NotifyConnectionState()
    {
        string? fw = _controller.IsConnected ? _controller.ReadFirmwareVersion() : null;
        _lastConnected = _controller.IsConnected;
        ConnectionStateChanged?.Invoke(_controller.IsConnected, fw);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        SystemEvents.PowerModeChanged -= OnPowerModeChanged;
        SystemEvents.SessionSwitch -= OnSessionSwitch;
        _timer?.Dispose();
    }
}
