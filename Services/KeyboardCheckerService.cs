using System.Diagnostics;
using System.Runtime.InteropServices;
using EvgaZ20Controller.Models;
using EvgaZ20Controller.Protocol;

namespace EvgaZ20Controller.Services;

public sealed class KeyDiagnosticState
{
    public byte KeyPos { get; init; }
    public bool IsHeld { get; set; }
    public bool IsTested { get; set; }
    public bool IsStuck { get; set; }
    public bool IsChattering { get; set; }
    public bool IsHardwareDisabled { get; set; }
    public int PressCount { get; set; }
    public int RepeatCountDuringHold { get; set; }
    public long LastHoldMs { get; set; }
    public long MinRetriggerMs { get; set; } = long.MaxValue;
    public DateTime? HeldSinceUtc { get; set; }
    public DateTime? LastReleaseUtc { get; set; }
    public KeyDefine? CurrentFirmwareDefine { get; set; }
}

public sealed class KeyboardCheckerService : IDisposable
{
    private const int WhKeyboardLl = 13;
    private const int WmKeyDown = 0x0100;
    private const int WmKeyUp = 0x0101;
    private const int WmSysKeyDown = 0x0104;
    private const int WmSysKeyUp = 0x0105;
    private const uint LlkhfExtended = 0x01;
    private const uint LlkhfInjected = 0x10;

    private const uint InputKeyboard = 1;
    private const uint KeyeventfExtendedKey = 0x0001;
    private const uint KeyeventfKeyUp = 0x0002;

    private const long StuckHoldThresholdMs = 2500;
    private const int StuckRepeatThreshold = 15;
    private const long ChatterThresholdMs = 45;

    private readonly Dictionary<byte, KeyDiagnosticState> _states = [];
    private readonly LowLevelKeyboardProc _hookProc;
    private readonly Func<bool> _canSwallow;
    private IntPtr _hookHandle = IntPtr.Zero;
    private System.Threading.Timer? _stuckCheckTimer;
    private bool _disposed;

    public bool IsMonitoring => _hookHandle != IntPtr.Zero;
    public bool SwallowKeys { get; set; } = true;

    public event Action<byte>? KeyStateChanged;
    public event Action<byte>? KeyActivity;

    public KeyboardCheckerService(Func<bool> canSwallow)
    {
        _canSwallow = canSwallow;
        _hookProc = HookCallback;
        foreach (var k in Z20KeyCatalog.Keys)
            _states[k.KeyPos] = new KeyDiagnosticState { KeyPos = k.KeyPos };
    }

    public KeyDiagnosticState GetState(byte keyPos) =>
        _states.TryGetValue(keyPos, out var st)
            ? st
            : (_states[keyPos] = new KeyDiagnosticState { KeyPos = keyPos });

    public IReadOnlyCollection<KeyDiagnosticState> AllStates => _states.Values;

    public void Start()
    {
        if (_disposed || _hookHandle != IntPtr.Zero) return;

        using var proc = Process.GetCurrentProcess();
        using var mod = proc.MainModule;
        IntPtr hMod = mod is not null ? GetModuleHandle(mod.ModuleName) : IntPtr.Zero;
        _hookHandle = SetWindowsHookEx(WhKeyboardLl, _hookProc, hMod, 0);

        _stuckCheckTimer ??= new System.Threading.Timer(_ => CheckHeldKeysTimeout(), null, 250, 250);
        PollCurrentlyHeldKeys();
    }

    public void Stop()
    {
        if (_hookHandle != IntPtr.Zero)
        {
            UnhookWindowsHookEx(_hookHandle);
            _hookHandle = IntPtr.Zero;
        }
        _stuckCheckTimer?.Dispose();
        _stuckCheckTimer = null;
    }

    public void ClearAllTestStates()
    {
        foreach (var st in _states.Values)
        {
            st.IsHeld = false;
            st.IsTested = false;
            st.IsStuck = false;
            st.IsChattering = false;
            st.PressCount = 0;
            st.RepeatCountDuringHold = 0;
            st.LastHoldMs = 0;
            st.MinRetriggerMs = long.MaxValue;
            st.HeldSinceUtc = null;
            st.LastReleaseUtc = null;
            KeyStateChanged?.Invoke(st.KeyPos);
        }
    }

    public void ResetSingleState(byte keyPos)
    {
        var st = GetState(keyPos);
        st.IsHeld = false;
        st.IsStuck = false;
        st.IsChattering = false;
        st.RepeatCountDuringHold = 0;
        st.HeldSinceUtc = null;
        KeyStateChanged?.Invoke(keyPos);
    }

    public void SetHardwareDisabled(byte keyPos, bool disabled, KeyDefine? def = null)
    {
        var st = GetState(keyPos);
        st.IsHardwareDisabled = disabled;
        if (def.HasValue)
            st.CurrentFirmwareDefine = def;
        if (disabled)
        {
            st.IsHeld = false;
            st.IsStuck = false;
        }
        KeyStateChanged?.Invoke(keyPos);
    }

    public List<byte> PollCurrentlyHeldKeys()
    {
        var newlyStuck = new List<byte>();
        var now = DateTime.UtcNow;

        foreach (var k in Z20KeyCatalog.Keys)
        {
            if (k.IsHardwareOnly || k.VkCode == 0) continue;

            short asyncState = GetAsyncKeyState(k.VkCode);
            bool down = (asyncState & 0x8000) != 0;
            if (!down) continue;

            // Avoid double-flagging Enter vs Numpad Enter or Nav vs Numpad when polling generic VK
            if (k.KeyPos is 101) continue;

            var st = GetState(k.KeyPos);
            if (!st.IsHeld)
            {
                st.IsHeld = true;
                st.IsTested = true;
                st.HeldSinceUtc = now;
            }
            if ((now - (st.HeldSinceUtc ?? now)).TotalMilliseconds >= StuckHoldThresholdMs || st.PressCount == 0)
            {
                // If already held down when polling on user's explicit "Detect Stuck Keys", flag as held/suspect
                if (st.HeldSinceUtc.HasValue && (now - st.HeldSinceUtc.Value).TotalMilliseconds >= StuckHoldThresholdMs)
                {
                    st.IsStuck = true;
                    newlyStuck.Add(k.KeyPos);
                }
            }
            KeyStateChanged?.Invoke(k.KeyPos);
        }
        return newlyStuck;
    }

    public static void SendKeyUp(Z20KeySpec key)
    {
        if (key.IsHardwareOnly || key.VkCode == 0)
            return;

        uint flags = KeyeventfKeyUp;
        if (key.ExtendedFlag == true)
            flags |= KeyeventfExtendedKey;

        var input = new Input
        {
            type = InputKeyboard,
            U = new InputUnion
            {
                ki = new KeybdInput
                {
                    wVk = (ushort)key.VkCode,
                    wScan = 0,
                    dwFlags = flags,
                    time = 0,
                    dwExtraInfo = IntPtr.Zero
                }
            }
        };

        _ = SendInput(1, [input], Marshal.SizeOf<Input>());
    }

    private void CheckHeldKeysTimeout()
    {
        if (_disposed) return;
        var now = DateTime.UtcNow;

        foreach (var st in _states.Values)
        {
            if (!st.IsHeld || !st.HeldSinceUtc.HasValue)
                continue;

            double heldMs = (now - st.HeldSinceUtc.Value).TotalMilliseconds;
            st.LastHoldMs = (long)heldMs;
            if (heldMs >= StuckHoldThresholdMs && !st.IsStuck)
            {
                st.IsStuck = true;
                KeyStateChanged?.Invoke(st.KeyPos);
            }
        }
    }

    private IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0)
        {
            int msg = wParam.ToInt32();
            bool isDown = msg is WmKeyDown or WmSysKeyDown;
            bool isUp = msg is WmKeyUp or WmSysKeyUp;

            if (isDown || isUp)
            {
                var hookStruct = Marshal.PtrToStructure<KbdLlHookStruct>(lParam);
                bool isInjected = (hookStruct.flags & LlkhfInjected) != 0;
                bool isExtended = (hookStruct.flags & LlkhfExtended) != 0;

                if (!isInjected)
                {
                    var keySpec = Z20KeyCatalog.FindByHook((int)hookStruct.vkCode, (int)hookStruct.scanCode, isExtended);
                    if (keySpec is not null)
                    {
                        ProcessHookEvent(keySpec, isDown);

                        if (SwallowKeys && _canSwallow() && !IsProtectedSystemChord((int)hookStruct.vkCode))
                            return new IntPtr(1);
                    }
                }
            }
        }

        return CallNextHookEx(_hookHandle, nCode, wParam, lParam);
    }

    private static bool IsProtectedSystemChord(int vkCode)
    {
        // Never block Ctrl+Alt+Del or Alt+F4 safety chords
        bool altDown = (GetAsyncKeyState(0x12) & 0x8000) != 0;
        bool ctrlDown = (GetAsyncKeyState(0x11) & 0x8000) != 0;
        if (ctrlDown && altDown && vkCode == 0x2E) return true; // Ctrl+Alt+Del
        if (altDown && vkCode == 0x73) return true; // Alt+F4
        return false;
    }

    private void ProcessHookEvent(Z20KeySpec key, bool isDown)
    {
        var st = GetState(key.KeyPos);
        var now = DateTime.UtcNow;

        if (isDown)
        {
            if (st.IsHeld)
            {
                st.RepeatCountDuringHold++;
                if (st.HeldSinceUtc.HasValue)
                    st.LastHoldMs = (long)(now - st.HeldSinceUtc.Value).TotalMilliseconds;

                if (st.RepeatCountDuringHold >= StuckRepeatThreshold || st.LastHoldMs >= StuckHoldThresholdMs)
                    st.IsStuck = true;
            }
            else
            {
                if (st.LastReleaseUtc.HasValue)
                {
                    long dt = (long)(now - st.LastReleaseUtc.Value).TotalMilliseconds;
                    if (dt >= 0 && dt < st.MinRetriggerMs)
                        st.MinRetriggerMs = dt;
                    if (dt >= 0 && dt < ChatterThresholdMs)
                        st.IsChattering = true;
                }

                st.IsHeld = true;
                st.IsTested = true;
                st.PressCount++;
                st.RepeatCountDuringHold = 0;
                st.HeldSinceUtc = now;
            }
        }
        else
        {
            if (st.HeldSinceUtc.HasValue)
                st.LastHoldMs = (long)(now - st.HeldSinceUtc.Value).TotalMilliseconds;
            st.IsHeld = false;
            st.IsTested = true;
            st.RepeatCountDuringHold = 0;
            st.HeldSinceUtc = null;
            st.LastReleaseUtc = now;
        }

        KeyStateChanged?.Invoke(key.KeyPos);
        KeyActivity?.Invoke(key.KeyPos);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Stop();
    }

    private delegate IntPtr LowLevelKeyboardProc(int nCode, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    private struct KbdLlHookStruct
    {
        public uint vkCode;
        public uint scanCode;
        public uint flags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Input
    {
        public uint type;
        public InputUnion U;
    }

    [StructLayout(LayoutKind.Explicit)]
    private struct InputUnion
    {
        [FieldOffset(0)] public KeybdInput ki;
        [FieldOffset(0)] public MouseInput mi;
        [FieldOffset(0)] public HardwareInput hi;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KeybdInput
    {
        public ushort wVk;
        public ushort wScan;
        public uint dwFlags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MouseInput
    {
        public int dx;
        public int dy;
        public uint mouseData;
        public uint dwFlags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct HardwareInput
    {
        public uint uMsg;
        public ushort wParamL;
        public ushort wParamR;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetWindowsHookEx(int idHook, LowLevelKeyboardProc lpfn, IntPtr hMod, uint dwThreadId);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnhookWindowsHookEx(IntPtr hhk);

    [DllImport("user32.dll")]
    private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

    [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    private static extern IntPtr GetModuleHandle(string lpModuleName);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int vKey);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint nInputs, Input[] pInputs, int cbSize);
}
