namespace EvgaZ20Controller.Protocol;

public enum FeatureReportId : byte
{
    Information = 3,
    GeneralUsb = 4,
    LedColorSetting = 6,
    ProfileInRam = 7,
    ProfileUsb = 8
}

public enum GeneralUsbMainCommand : byte
{
    ReadFirmwareVersion = 1,
    ResetKeyboard = 2,
    Profile = 6,
    ReloadCurrentProfile = 8,
    ResetProfile = 9,
    SaveProfile = 18,
    ReportRate = 27,
    ReadTofDistance = 65
}

public enum GeneralUsbSubCommand : byte
{
    None = 0,
    Write = 0,
    SetProfile = 0,
    Ap = 1,
    Read = 1,
    GetProfile = 1,
    Default = 2
}

public enum ResponseCommand : byte
{
    None = 0,
    Success = 0xC0,
    Fail = 0xC1,
    InProcess = 0xC2
}

public enum RamMainCommand : byte
{
    TofEnable = 3,
    TofDistanceSetting = 4,
    TofApproachingTime = 5,
    TofApproachingAction = 6,
    TofLeavingTime = 7,
    TofLeavingAction = 8,
    TofApproachingLedLightingEffect = 9,
    TofWelcomeTimeOfLedEffect = 10,
    KeyFunction = 11,
    LedLightingEffectMode = 12,
    LedStaticOnParameters = 13,
    LedBreathingParameters = 14,
    LedPulseParameters = 15,
    LedSpiralRainbowParameters = 16,
    LedRainbowWaveParameters = 17,
    LedTriggerParameters = 18,
    LedStarShiningParameters = 19,
    LedFadeInAndOutParameters = 20,
    LedByRowParameters = 21,
    LedExplosionParameters = 22,
    LedRainingParameters = 23,
    LedBarberLightParameters = 24,
    LedWaveLightBarParameters = 25,
    LedThunderParameters = 26
}

public enum RamSubCommand : ushort
{
    Write = 0,
    Read = 1,
    ReadDefault = 2
}

public enum LedMainMode : byte
{
    Off = 0,
    StaticOn = 1,
    Breathing = 2,
    Pulse = 3,
    SpiralRainbow = 4,
    RainbowWave = 5,
    StarShining = 6,
    Trigger = 7,
    FadeInOut = 16,
    ByRow = 17,
    Explosion = 18,
    Raining = 19,
    HairSalon = 20,
    WaveLightBar = 21,
    Thunder = 22
}

public enum LedSubMode : byte
{
    None = 0,
    Clockwise = 0,
    CounterClockwise = 1,
    Up = 0,
    Down = 1,
    Right = 2,
    Left = 3,
    Outward = 0,
    Inward = 1,
    BarberLeft = 0,
    BarberRight = 1
}

[Flags]
public enum LedZoneSelect : byte
{
    None = 0,
    NumpadKeys = 1,
    FnKeys = 2,
    NumberKeys = 4,
    ArrowKeys = 8,
    Wasd = 16,
    LightBars = 32,
    All = 128
}

public enum LedStartMode : byte
{
    WithProfile = 0,
    OnKeyPressed = 1
}

public enum LedStopMode : byte
{
    Never = 0,
    OnKeyPressed = 1,
    OnKeyReleased = 2
}

public enum TriggerSubMode : byte
{
    TypeLighting = 0,
    OneKey = 1,
    ThreeByThreeGrid = 2
}

public enum ApproachingAction : ushort
{
    TurnOn = 0,
    WakeUp = 1,
    Unlock = 2,
    NoAction = 0xFFFF
}

public enum LeavingAction : ushort
{
    TurnOff = 0,
    Sleep = 1,
    Lock = 2,
    Dark = 3,
    NoAction = 0xFFFF
}

public readonly record struct Z20Color(byte Brightness, byte R, byte G, byte B)
{
    public static Z20Color FromHex(string hex, byte brightness = 255)
    {
        if (string.IsNullOrWhiteSpace(hex))
            return new Z20Color(brightness, 255, 0, 0);

        var span = hex.AsSpan().Trim();
        if (span.StartsWith("#"))
            span = span[1..];

        if (span.Length == 6 &&
            byte.TryParse(span[..2], System.Globalization.NumberStyles.HexNumber, null, out var r) &&
            byte.TryParse(span[2..4], System.Globalization.NumberStyles.HexNumber, null, out var g) &&
            byte.TryParse(span[4..6], System.Globalization.NumberStyles.HexNumber, null, out var b))
        {
            return new Z20Color(brightness, r, g, b);
        }

        if (span.Length == 8 &&
            byte.TryParse(span[2..4], System.Globalization.NumberStyles.HexNumber, null, out var r8) &&
            byte.TryParse(span[4..6], System.Globalization.NumberStyles.HexNumber, null, out var g8) &&
            byte.TryParse(span[6..8], System.Globalization.NumberStyles.HexNumber, null, out var b8))
        {
            return new Z20Color(brightness, r8, g8, b8);
        }

        return new Z20Color(brightness, 255, 0, 0);
    }

    public string ToHex() => $"#{R:X2}{G:X2}{B:X2}";
}

public enum KeyFunction : byte
{
    KeyboardEmulation = 0,
    ConsumerDeviceEmulation = 2,
    MacroFunction = 3,
    FnKey = 4,
    EKey = 5,
    MouseWheelScroll = 6,
    MouseLeftClick = 7,
    MouseRightClick = 8,
    MouseWheelClick = 9,
    InformationReportKeyPosition = 11,
    Profile1 = 17,
    Profile2 = 18,
    Profile3 = 19,
    Profile4 = 20,
    Profile5 = 21,
    Profile6 = 22,
    Profile7 = 23,
    Profile8 = 24,
    Profile9 = 25,
    ProfileCyclePlus = 30,
    ProfileCycleMinus = 31,
    Disable = 255
}

public readonly record struct KeyDefine(KeyFunction Function, byte Param1, byte Param2, byte Param3)
{
    public bool IsDisabled => Function == KeyFunction.Disable;
    public static KeyDefine Disabled => new(KeyFunction.Disable, 0, 0, 0);

    public override string ToString() => IsDisabled
        ? "DISABLED (0xFF)"
        : $"{Function} (0x{Param1:X2}, 0x{Param2:X2}, 0x{Param3:X2})";
}
