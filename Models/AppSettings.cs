using EvgaZ20Controller.Protocol;

namespace EvgaZ20Controller.Models;

public sealed class AppSettings
{
    public bool LedsEnabled { get; set; } = true;
    public bool CustomZoneModeActive { get; set; } = false;
    public byte SelectedProfile { get; set; } = 1;
    public LightingState Lighting { get; set; } = new();
    public CustomZoneState CustomZones { get; set; } = new();
    public TofState Tof { get; set; } = new();

    public bool AutoDisableTofSleep { get; set; } = true;
    public bool AutoEnforceUsbNoSleepOnBoot { get; set; } = true;
    public bool EnableHidKeepAlive { get; set; } = true;
    public int KeepAliveSeconds { get; set; } = 30;
    public bool MinimizeToTrayOnClose { get; set; } = true;
    public bool RestoreLightingOnWakeAndReconnect { get; set; } = true;
}

public sealed class LightingState
{
    public LedMainMode MainMode { get; set; } = LedMainMode.SpiralRainbow;
    public int BrightnessPercent { get; set; } = 100;
    public int SpeedPercent { get; set; } = 50;
    public int FadeOutPercent { get; set; } = 50;
    public int DirectionIndex { get; set; } = 0;
    public TriggerSubMode TriggerSubMode { get; set; } = TriggerSubMode.TypeLighting;
    public LedZoneSelect ZoneSelect { get; set; } = LedZoneSelect.All;
    public LedStartMode StartMode { get; set; } = LedStartMode.WithProfile;
    public LedStopMode StopMode { get; set; } = LedStopMode.Never;
    public bool RandomColors { get; set; } = false;

    public List<string> Colors { get; set; } =
    [
        "#FF0000", "#FF7F00", "#FFFF00", "#00FF00",
        "#00FFFF", "#0000FF", "#8B00FF", "#FF00FF"
    ];

    public string BackgroundColorHex { get; set; } = "#000000";

    public LightingState Clone() => new()
    {
        MainMode = MainMode,
        BrightnessPercent = BrightnessPercent,
        SpeedPercent = SpeedPercent,
        FadeOutPercent = FadeOutPercent,
        DirectionIndex = DirectionIndex,
        TriggerSubMode = TriggerSubMode,
        ZoneSelect = ZoneSelect,
        StartMode = StartMode,
        StopMode = StopMode,
        RandomColors = RandomColors,
        Colors = [.. Colors],
        BackgroundColorHex = BackgroundColorHex
    };
}

public sealed class CustomZoneState
{
    public int BrightnessPercent { get; set; } = 100;
    public string MainKeysHex { get; set; } = "#00C8FF";
    public string WasdHex { get; set; } = "#FF2828";
    public string ArrowsHex { get; set; } = "#FF2828";
    public string FunctionRowHex { get; set; } = "#38BDF8";
    public string NumpadHex { get; set; } = "#00C8FF";
    public string MacroKeysHex { get; set; } = "#F59E0B";
    public string LeftLightBarHex { get; set; } = "#38BDF8";
    public string RightLightBarHex { get; set; } = "#38BDF8";
    public string LogoHex { get; set; } = "#FF2828";

    public CustomZoneState Clone() => new()
    {
        BrightnessPercent = BrightnessPercent,
        MainKeysHex = MainKeysHex,
        WasdHex = WasdHex,
        ArrowsHex = ArrowsHex,
        FunctionRowHex = FunctionRowHex,
        NumpadHex = NumpadHex,
        MacroKeysHex = MacroKeysHex,
        LeftLightBarHex = LeftLightBarHex,
        RightLightBarHex = RightLightBarHex,
        LogoHex = LogoHex
    };
}

public sealed class TofState
{
    public bool TofEnabled { get; set; } = false;
    public ushort DistanceCm { get; set; } = 80;
    public ushort ApproachingTime { get; set; } = 1;
    public ApproachingAction ApproachingAction { get; set; } = ApproachingAction.NoAction;
    public ushort LeavingTime { get; set; } = 5;
    public LeavingAction LeavingAction { get; set; } = LeavingAction.NoAction;
}
