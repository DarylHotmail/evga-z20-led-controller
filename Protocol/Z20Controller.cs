using System.Buffers.Binary;
using EvgaZ20Controller.Models;

namespace EvgaZ20Controller.Protocol;

public sealed class Z20Controller
{
    public const int GeneralReportLength = 17;
    public const int RamReportLength = 136;
    public const int ColorSettingReportLength = 792;
    public const int LedPositionCount = 196;

    private const byte Header1 = 0xEA;
    private const byte Header2 = 0x02;

    private readonly Z20HidTransport _transport;

    public Z20Controller(Z20HidTransport? transport = null)
    {
        _transport = transport ?? new Z20HidTransport();
    }

    public bool IsConnected => _transport.IsConnected;
    public ushort VendorId => _transport.VendorId;
    public ushort ProductId => _transport.ProductId;
    public string? DevicePath => _transport.DevicePath;
    public string? LastError => _transport.LastError;

    public bool Connect() => _transport.FindDevice();

    public static byte ComputeTwosComplementChecksum(ReadOnlySpan<byte> data)
    {
        byte sum = 0;
        for (int i = 0; i < data.Length; i++)
            sum = unchecked((byte)(sum + data[i]));
        return unchecked((byte)(0 - sum));
    }

    public static byte PercentToByte(int percent)
    {
        int clamped = Math.Clamp(percent, 0, 100);
        return (byte)Math.Round(clamped * 255.0 / 100.0);
    }

    public static byte[] BuildGeneralReport(GeneralUsbMainCommand mainCmd, byte subCmd1 = 0, byte subCmd2 = 0, byte payload0 = 0)
    {
        var buf = new byte[GeneralReportLength];
        buf[0] = (byte)FeatureReportId.GeneralUsb;
        buf[1] = Header1;
        buf[2] = Header2;
        buf[3] = (byte)mainCmd;
        buf[4] = subCmd1;
        buf[5] = subCmd2;
        buf[6] = 0;
        buf[7] = payload0;
        return buf;
    }

    public static byte[] BuildRamReport(RamMainCommand mainCmd, RamSubCommand subCmd, ReadOnlySpan<byte> data = default)
    {
        var buf = new byte[RamReportLength];
        buf[0] = (byte)FeatureReportId.ProfileInRam;
        buf[1] = Header1;
        buf[2] = Header2;
        buf[3] = (byte)mainCmd;
        BinaryPrimitives.WriteUInt16LittleEndian(buf.AsSpan(4, 2), (ushort)subCmd);
        buf[6] = 0;
        if (!data.IsEmpty)
            data[..Math.Min(data.Length, 128)].CopyTo(buf.AsSpan(8, 128));
        buf[7] = ComputeTwosComplementChecksum(buf.AsSpan(8, 128));
        return buf;
    }

    public static byte[] BuildColorSettingReport(bool enter, ReadOnlySpan<Z20Color> leds)
    {
        var buf = new byte[ColorSettingReportLength];
        buf[0] = (byte)FeatureReportId.LedColorSetting;
        buf[1] = Header1;
        buf[2] = Header2;
        buf[3] = enter ? (byte)1 : (byte)0;
        // [4..6] reserved = 0
        int count = Math.Min(leds.Length, LedPositionCount);
        for (int i = 0; i < count; i++)
        {
            int offset = 8 + i * 4;
            buf[offset] = leds[i].Brightness;
            buf[offset + 1] = leds[i].R;
            buf[offset + 2] = leds[i].G;
            buf[offset + 3] = leds[i].B;
        }
        buf[7] = ComputeTwosComplementChecksum(buf.AsSpan(8, ColorSettingReportLength - 8));
        return buf;
    }

    public string? ReadFirmwareVersion()
    {
        var buf = BuildGeneralReport(GeneralUsbMainCommand.ReadFirmwareVersion, (byte)GeneralUsbSubCommand.Ap);
        if (!_transport.SetAndGetFeature(buf, 20))
            return null;
        if (buf[6] != (byte)ResponseCommand.Success)
            return null;
        return $"{buf[8]}.{buf[7]:D2}";
    }

    public byte? GetProfileNumber()
    {
        var buf = BuildGeneralReport(GeneralUsbMainCommand.Profile, (byte)GeneralUsbSubCommand.GetProfile);
        if (!_transport.SetAndGetFeature(buf, 20))
            return null;
        if (buf[6] != (byte)ResponseCommand.Success)
            return null;
        return buf[7];
    }

    public bool SetProfileNumber(byte profileNumber)
    {
        if (profileNumber < 1 || profileNumber > 9)
            return false;
        var buf = BuildGeneralReport(GeneralUsbMainCommand.Profile, (byte)GeneralUsbSubCommand.SetProfile, 0, profileNumber);
        return _transport.SetAndGetFeature(buf, 100) && buf[6] == (byte)ResponseCommand.Success;
    }

    public bool SaveProfile(byte profileNumber = 0)
    {
        if (profileNumber > 9)
            return false;
        var buf = BuildGeneralReport(GeneralUsbMainCommand.SaveProfile, 0, 0, profileNumber);
        return _transport.SetAndGetFeature(buf, 100) && buf[6] == (byte)ResponseCommand.Success;
    }

    public bool ReloadCurrentProfile()
    {
        var buf = BuildGeneralReport(GeneralUsbMainCommand.ReloadCurrentProfile);
        return _transport.SetAndGetFeature(buf, 100) && buf[6] == (byte)ResponseCommand.Success;
    }

    public ushort? ReadTofDistance()
    {
        var buf = BuildGeneralReport(GeneralUsbMainCommand.ReadTofDistance, (byte)GeneralUsbSubCommand.Read);
        if (!_transport.SetAndGetFeature(buf, 20) || buf[6] != (byte)ResponseCommand.Success)
            return null;
        return BinaryPrimitives.ReadUInt16LittleEndian(buf.AsSpan(7, 2));
    }

    public bool Ping() => GetProfileNumber().HasValue;

    public (LedMainMode MainMode, LedSubMode SubMode)? ReadLedMode()
    {
        var buf = BuildRamReport(RamMainCommand.LedLightingEffectMode, RamSubCommand.Read);
        if (!_transport.SetAndGetFeature(buf, 20) || buf[6] != (byte)ResponseCommand.Success)
            return null;
        return ((LedMainMode)buf[8], (LedSubMode)buf[9]);
    }

    public bool WriteLedMode(LedMainMode mainMode, LedSubMode subMode = LedSubMode.None)
    {
        Span<byte> data = stackalloc byte[128];
        data[0] = (byte)mainMode;
        data[1] = (byte)subMode;
        var buf = BuildRamReport(RamMainCommand.LedLightingEffectMode, RamSubCommand.Write, data);
        return _transport.SetFeature(buf, 15);
    }

    public bool TurnOff()
    {
        LeaveCustomColorMode();
        return WriteLedMode(LedMainMode.Off, LedSubMode.None);
    }

    public bool LeaveCustomColorMode()
    {
        var buf = BuildColorSettingReport(false, ReadOnlySpan<Z20Color>.Empty);
        return _transport.SetFeature(buf, 10);
    }

    public bool ApplyCustomZoneColors(CustomZoneState zones)
    {
        var leds = new Z20Color[LedPositionCount];
        byte br = PercentToByte(zones.BrightnessPercent);

        var mainColor = Z20Color.FromHex(zones.MainKeysHex, br);
        var wasdColor = Z20Color.FromHex(zones.WasdHex, br);
        var arrowColor = Z20Color.FromHex(zones.ArrowsHex, br);
        var fnColor = Z20Color.FromHex(zones.FunctionRowHex, br);
        var numpadColor = Z20Color.FromHex(zones.NumpadHex, br);
        var macroColor = Z20Color.FromHex(zones.MacroKeysHex, br);
        var leftBarColor = Z20Color.FromHex(zones.LeftLightBarHex, br);
        var rightBarColor = Z20Color.FromHex(zones.RightLightBarHex, br);
        var logoColor = Z20Color.FromHex(zones.LogoHex, br);

        // Function row (0..20)
        for (int i = 0; i <= 20; i++)
            leds[i] = fnColor;

        // Main keys (21..120)
        for (int i = 21; i <= 120; i++)
            leds[i] = mainColor;

        // Numpad
        int[] numpadIndices = [39, 40, 41, 42, 61, 62, 63, 64, 79, 80, 81, 98, 99, 100, 101, 114, 115];
        foreach (int idx in numpadIndices)
            leds[idx] = numpadColor;

        // Macro keys E1..E5 (plus E6=95, E7=97)
        int[] macroIndices = [21, 43, 65, 82, 95, 97, 102];
        foreach (int idx in macroIndices)
            leds[idx] = macroColor;

        // WASD
        int[] wasdIndices = [46, 67, 68, 69];
        foreach (int idx in wasdIndices)
            leds[idx] = wasdColor;

        // Arrow keys
        int[] arrowIndices = [96, 111, 112, 113];
        foreach (int idx in arrowIndices)
            leds[idx] = arrowColor;

        // Left side light bar (160..168)
        for (int i = 160; i <= 168; i++)
            leds[i] = leftBarColor;

        // Right side light bar (176..184)
        for (int i = 176; i <= 184; i++)
            leds[i] = rightBarColor;

        // EVGA logo (192..195)
        for (int i = 192; i <= 195; i++)
            leds[i] = logoColor;

        var buf = BuildColorSettingReport(true, leds);
        return _transport.SetFeature(buf, 10);
    }

    public bool ApplyLightingEffect(LightingState state)
    {
        // Ensure direct per-key sync mode is exited before running hardware presets.
        LeaveCustomColorMode();

        if (state.MainMode == LedMainMode.Off)
            return WriteLedMode(LedMainMode.Off, LedSubMode.None);

        byte br = PercentToByte(state.BrightnessPercent);
        ushort speed = (ushort)Math.Clamp(state.SpeedPercent, 0, 100);
        ushort fadeOutUi = (ushort)Math.Clamp(state.FadeOutPercent, 0, 100);
        var zone = state.ZoneSelect == LedZoneSelect.None ? LedZoneSelect.All : state.ZoneSelect;
        byte startMode = (byte)state.StartMode;
        byte stopMode = (byte)state.StopMode;
        byte randomMode = state.RandomColors ? (byte)1 : (byte)0;

        Z20Color[] colors = new Z20Color[8];
        for (int i = 0; i < 8; i++)
        {
            string hex = i < state.Colors.Count ? state.Colors[i] : "#FF0000";
            colors[i] = Z20Color.FromHex(hex, br);
        }

        LedSubMode subMode = GetSubModeForEffect(state);
        if (!WriteLedMode(state.MainMode, subMode))
            return false;

        Span<byte> data = stackalloc byte[128];
        switch (state.MainMode)
        {
            case LedMainMode.StaticOn:
                data[0] = (byte)zone;
                data[1] = startMode;
                data[2] = stopMode;
                data[3] = 0;
                WriteArgb(data.Slice(16, 4), colors[0]);
                return _transport.SetFeature(BuildRamReport(RamMainCommand.LedStaticOnParameters, RamSubCommand.Write, data));

            case LedMainMode.Breathing:
                ushort breathCycle = unchecked((ushort)(5000 - 40 * speed));
                data[0] = (byte)zone;
                data[1] = startMode;
                data[2] = stopMode;
                data[3] = randomMode;
                BinaryPrimitives.WriteUInt16LittleEndian(data.Slice(16, 2), breathCycle);
                WriteHoldArgb(data.Slice(18, 5), 10, colors[0]);
                WriteHoldArgb(data.Slice(23, 5), 10, colors[1]);
                return _transport.SetFeature(BuildRamReport(RamMainCommand.LedBreathingParameters, RamSubCommand.Write, data));

            case LedMainMode.Pulse:
                ushort pulseCycle = speed > 50
                    ? unchecked((ushort)(21000 - speed * 175))
                    : unchecked((ushort)(21000 - speed * 180));
                var bg = Z20Color.FromHex(state.BackgroundColorHex, 255);
                data[0] = (byte)zone;
                data[1] = startMode;
                data[2] = stopMode;
                data[3] = randomMode;
                BinaryPrimitives.WriteUInt16LittleEndian(data.Slice(16, 2), pulseCycle);
                data[18] = 7;
                data[19] = 10;
                data[20] = 10;
                WriteArgb(data.Slice(21, 4), bg);
                for (int i = 0; i < 8; i++)
                    WriteArgb(data.Slice(25 + i * 4, 4), colors[i]);
                return _transport.SetFeature(BuildRamReport(RamMainCommand.LedPulseParameters, RamSubCommand.Write, data));

            case LedMainMode.SpiralRainbow:
                ushort spiralCycle = unchecked((ushort)(5000 - 40 * speed));
                data[0] = (byte)zone;
                data[1] = startMode;
                data[2] = stopMode;
                data[3] = (byte)subMode;
                BinaryPrimitives.WriteUInt16LittleEndian(data.Slice(16, 2), spiralCycle);
                data[18] = 7;
                for (int i = 0; i < 8; i++)
                    WriteArgb(data.Slice(19 + i * 4, 4), colors[i]);
                return _transport.SetFeature(BuildRamReport(RamMainCommand.LedSpiralRainbowParameters, RamSubCommand.Write, data));

            case LedMainMode.RainbowWave:
                ushort waveCycle = unchecked((ushort)(5000 - 40 * speed));
                data[0] = (byte)zone;
                data[1] = startMode;
                data[2] = stopMode;
                data[3] = randomMode;
                data[4] = (byte)subMode;
                BinaryPrimitives.WriteUInt16LittleEndian(data.Slice(16, 2), waveCycle);
                data[18] = 7;
                for (int i = 0; i < 8; i++)
                    WriteArgb(data.Slice(19 + i * 4, 4), colors[i]);
                return _transport.SetFeature(BuildRamReport(RamMainCommand.LedRainbowWaveParameters, RamSubCommand.Write, data));

            case LedMainMode.StarShining:
                ushort starCycle = speed > 50
                    ? unchecked((ushort)(2000 - (speed - 50) * 30))
                    : unchecked((ushort)(2000 + (50 - speed) * 40));
                data[0] = (byte)zone;
                data[1] = startMode;
                data[2] = stopMode;
                BinaryPrimitives.WriteUInt16LittleEndian(data.Slice(16, 2), starCycle);
                data[18] = br;
                return _transport.SetFeature(BuildRamReport(RamMainCommand.LedStarShiningParameters, RamSubCommand.Write, data));

            case LedMainMode.Trigger:
                ushort triggerFadeOut = fadeOutUi > 50
                    ? (ushort)((100 - fadeOutUi) / 1.56)
                    : (ushort)Math.Max(0, 82 - fadeOutUi);
                ushort colorShift = speed >= 50
                    ? (ushort)(150 - speed)
                    : (ushort)(1000 - speed * 18);
                data[0] = (byte)zone;
                data[1] = startMode;
                data[2] = stopMode;
                data[3] = randomMode;
                data[4] = (byte)state.TriggerSubMode;
                BinaryPrimitives.WriteUInt16LittleEndian(data.Slice(5, 2), 0);
                BinaryPrimitives.WriteUInt16LittleEndian(data.Slice(7, 2), triggerFadeOut);
                BinaryPrimitives.WriteUInt16LittleEndian(data.Slice(16, 2), colorShift);
                data[18] = 7;
                for (int i = 0; i < 8; i++)
                    WriteArgb(data.Slice(19 + i * 4, 4), colors[i]);
                return _transport.SetFeature(BuildRamReport(RamMainCommand.LedTriggerParameters, RamSubCommand.Write, data));

            case LedMainMode.FadeInOut:
                data[0] = (byte)LedZoneSelect.All;
                data[1] = 0;
                data[2] = 0;
                data[3] = 0;
                WriteArgb(data.Slice(16, 4), colors[0]);
                return _transport.SetFeature(BuildRamReport(RamMainCommand.LedFadeInAndOutParameters, RamSubCommand.Write, data));

            case LedMainMode.ByRow:
                data[0] = (byte)LedZoneSelect.All;
                data[16] = 7;
                for (int i = 0; i < 7; i++)
                    WriteArgb(data.Slice(17 + i * 4, 4), colors[i]);
                return _transport.SetFeature(BuildRamReport(RamMainCommand.LedByRowParameters, RamSubCommand.Write, data));

            case LedMainMode.Explosion:
                data[0] = (byte)LedZoneSelect.All;
                data[1] = 0;
                data[2] = 0;
                data[3] = (byte)subMode;
                BinaryPrimitives.WriteUInt16LittleEndian(data.Slice(16, 2), 3000);
                data[18] = 7;
                for (int i = 0; i < 8; i++)
                    WriteArgb(data.Slice(19 + i * 4, 4), colors[i]);
                return _transport.SetFeature(BuildRamReport(RamMainCommand.LedExplosionParameters, RamSubCommand.Write, data));

            case LedMainMode.Raining:
                data[0] = (byte)LedZoneSelect.All;
                data[1] = 0;
                data[2] = 0;
                BinaryPrimitives.WriteUInt16LittleEndian(data.Slice(16, 2), 2000);
                data[18] = br;
                return _transport.SetFeature(BuildRamReport(RamMainCommand.LedRainingParameters, RamSubCommand.Write, data));

            case LedMainMode.HairSalon:
                ushort barberCycle = unchecked((ushort)(5000 - 40 * speed));
                data[0] = (byte)zone;
                data[1] = startMode;
                data[2] = stopMode;
                data[3] = 0;
                data[4] = (byte)Math.Clamp(state.DirectionIndex, 0, 1);
                BinaryPrimitives.WriteUInt16LittleEndian(data.Slice(16, 2), barberCycle);
                for (int i = 0; i < 3; i++)
                    WriteArgb(data.Slice(18 + i * 4, 4), colors[i]);
                return _transport.SetFeature(BuildRamReport(RamMainCommand.LedBarberLightParameters, RamSubCommand.Write, data));

            case LedMainMode.WaveLightBar:
                data[0] = (byte)LedZoneSelect.All;
                BinaryPrimitives.WriteUInt16LittleEndian(data.Slice(16, 2), 3000);
                WriteArgb(data.Slice(18, 4), colors[0]);
                return _transport.SetFeature(BuildRamReport(RamMainCommand.LedWaveLightBarParameters, RamSubCommand.Write, data));

            case LedMainMode.Thunder:
                data[0] = (byte)LedZoneSelect.All;
                BinaryPrimitives.WriteUInt16LittleEndian(data.Slice(16, 2), 2000);
                WriteArgb(data.Slice(18, 4), colors[0]);
                return _transport.SetFeature(BuildRamReport(RamMainCommand.LedThunderParameters, RamSubCommand.Write, data));

            default:
                return false;
        }
    }

    public TofState? ReadTofState()
    {
        var enBuf = BuildRamReport(RamMainCommand.TofEnable, RamSubCommand.Read);
        if (!_transport.SetAndGetFeature(enBuf, 15) || enBuf[6] != (byte)ResponseCommand.Success)
            return null;

        var distBuf = BuildRamReport(RamMainCommand.TofDistanceSetting, RamSubCommand.Read);
        var appTimeBuf = BuildRamReport(RamMainCommand.TofApproachingTime, RamSubCommand.Read);
        var appActBuf = BuildRamReport(RamMainCommand.TofApproachingAction, RamSubCommand.Read);
        var lvTimeBuf = BuildRamReport(RamMainCommand.TofLeavingTime, RamSubCommand.Read);
        var lvActBuf = BuildRamReport(RamMainCommand.TofLeavingAction, RamSubCommand.Read);

        _transport.SetAndGetFeature(distBuf, 15);
        _transport.SetAndGetFeature(appTimeBuf, 15);
        _transport.SetAndGetFeature(appActBuf, 15);
        _transport.SetAndGetFeature(lvTimeBuf, 15);
        _transport.SetAndGetFeature(lvActBuf, 15);

        return new TofState
        {
            TofEnabled = enBuf[8] != 0,
            DistanceCm = BinaryPrimitives.ReadUInt16LittleEndian(distBuf.AsSpan(8, 2)),
            ApproachingTime = BinaryPrimitives.ReadUInt16LittleEndian(appTimeBuf.AsSpan(8, 2)),
            ApproachingAction = (ApproachingAction)BinaryPrimitives.ReadUInt16LittleEndian(appActBuf.AsSpan(8, 2)),
            LeavingTime = BinaryPrimitives.ReadUInt16LittleEndian(lvTimeBuf.AsSpan(8, 2)),
            LeavingAction = (LeavingAction)BinaryPrimitives.ReadUInt16LittleEndian(lvActBuf.AsSpan(8, 2))
        };
    }

    public bool ApplyTofSettings(TofState tof)
    {
        Span<byte> data = stackalloc byte[128];

        data.Clear();
        data[0] = tof.TofEnabled ? (byte)1 : (byte)0;
        if (!_transport.SetFeature(BuildRamReport(RamMainCommand.TofEnable, RamSubCommand.Write, data)))
            return false;

        data.Clear();
        BinaryPrimitives.WriteUInt16LittleEndian(data, tof.DistanceCm);
        _transport.SetFeature(BuildRamReport(RamMainCommand.TofDistanceSetting, RamSubCommand.Write, data));

        data.Clear();
        BinaryPrimitives.WriteUInt16LittleEndian(data, tof.ApproachingTime);
        _transport.SetFeature(BuildRamReport(RamMainCommand.TofApproachingTime, RamSubCommand.Write, data));

        data.Clear();
        BinaryPrimitives.WriteUInt16LittleEndian(data, (ushort)tof.ApproachingAction);
        _transport.SetFeature(BuildRamReport(RamMainCommand.TofApproachingAction, RamSubCommand.Write, data));

        data.Clear();
        BinaryPrimitives.WriteUInt16LittleEndian(data, tof.LeavingTime);
        _transport.SetFeature(BuildRamReport(RamMainCommand.TofLeavingTime, RamSubCommand.Write, data));

        data.Clear();
        BinaryPrimitives.WriteUInt16LittleEndian(data, (ushort)tof.LeavingAction);
        return _transport.SetFeature(BuildRamReport(RamMainCommand.TofLeavingAction, RamSubCommand.Write, data));
    }

    public bool DisableTofSleep()
    {
        Span<byte> data = stackalloc byte[128];
        data[0] = 0; // Disable ToF
        bool ok = _transport.SetFeature(BuildRamReport(RamMainCommand.TofEnable, RamSubCommand.Write, data));

        data.Clear();
        BinaryPrimitives.WriteUInt16LittleEndian(data, (ushort)ApproachingAction.NoAction);
        ok &= _transport.SetFeature(BuildRamReport(RamMainCommand.TofApproachingAction, RamSubCommand.Write, data));

        data.Clear();
        BinaryPrimitives.WriteUInt16LittleEndian(data, (ushort)LeavingAction.NoAction);
        ok &= _transport.SetFeature(BuildRamReport(RamMainCommand.TofLeavingAction, RamSubCommand.Write, data));

        return ok;
    }

    public KeyDefine? ReadKeyFunction(byte keyPosition, bool secondary = false, bool readDefault = false)
    {
        Span<byte> data = stackalloc byte[128];
        data[0] = secondary ? (byte)1 : (byte)0;
        data[1] = keyPosition;
        var buf = BuildRamReport(
            RamMainCommand.KeyFunction,
            readDefault ? RamSubCommand.ReadDefault : RamSubCommand.Read,
            data);

        if (!_transport.SetAndGetFeature(buf, 15) || buf[6] != (byte)ResponseCommand.Success)
            return null;

        return new KeyDefine((KeyFunction)buf[10], buf[11], buf[12], buf[13]);
    }

    public bool WriteKeyFunction(byte keyPosition, KeyDefine def, bool secondary = false)
    {
        Span<byte> data = stackalloc byte[128];
        data[0] = secondary ? (byte)1 : (byte)0;
        data[1] = keyPosition;
        data[2] = (byte)def.Function;
        data[3] = def.Param1;
        data[4] = def.Param2;
        data[5] = def.Param3;

        var buf = BuildRamReport(RamMainCommand.KeyFunction, RamSubCommand.Write, data);
        return _transport.SetFeature(buf, 15);
    }

    public bool DisableKey(byte keyPosition)
    {
        bool okPrimary = WriteKeyFunction(keyPosition, KeyDefine.Disabled, secondary: false);
        bool okSecondary = WriteKeyFunction(keyPosition, KeyDefine.Disabled, secondary: true);
        return okPrimary && okSecondary;
    }

    public bool ResetKeyToDefault(byte keyPosition)
    {
        var defPrimary = ReadKeyFunction(keyPosition, secondary: false, readDefault: true);
        if (!defPrimary.HasValue)
            return false;

        bool okPrimary = WriteKeyFunction(keyPosition, defPrimary.Value, secondary: false);

        var defSecondary = ReadKeyFunction(keyPosition, secondary: true, readDefault: true);
        if (defSecondary.HasValue)
            WriteKeyFunction(keyPosition, defSecondary.Value, secondary: true);

        return okPrimary;
    }

    public HashSet<byte> ScanDisabledKeys(IEnumerable<byte> keyPositions)
    {
        var disabled = new HashSet<byte>();
        foreach (byte pos in keyPositions)
        {
            var def = ReadKeyFunction(pos, secondary: false, readDefault: false);
            if (def?.IsDisabled == true)
                disabled.Add(pos);
        }
        return disabled;
    }

    public bool SoftResetKeyboard()
    {
        var buf = BuildGeneralReport(GeneralUsbMainCommand.ResetKeyboard);
        return _transport.SetFeature(buf, 100);
    }

    private static LedSubMode GetSubModeForEffect(LightingState state) => state.MainMode switch
    {
        LedMainMode.SpiralRainbow => (LedSubMode)Math.Clamp(state.DirectionIndex, 0, 1),
        LedMainMode.RainbowWave => (LedSubMode)Math.Clamp(state.DirectionIndex, 0, 3),
        LedMainMode.Explosion => (LedSubMode)Math.Clamp(state.DirectionIndex, 0, 1),
        LedMainMode.Trigger => (LedSubMode)state.TriggerSubMode,
        _ => LedSubMode.None
    };

    private static void WriteArgb(Span<byte> dst, Z20Color c)
    {
        dst[0] = c.Brightness;
        dst[1] = c.R;
        dst[2] = c.G;
        dst[3] = c.B;
    }

    private static void WriteHoldArgb(Span<byte> dst, byte holdPct, Z20Color c)
    {
        dst[0] = holdPct;
        dst[1] = c.Brightness;
        dst[2] = c.R;
        dst[3] = c.G;
        dst[4] = c.B;
    }
}
