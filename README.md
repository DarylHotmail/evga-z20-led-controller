# EVGA Z20 LED & USB Keep-Awake Controller

[![Latest Release v1.2.0](https://img.shields.io/badge/Release-v1.2.0-38BDF8?style=flat-square&logo=github)](https://github.com/DarylHotmail/evga-z20-led-controller/releases/latest)
[![Windows 10/11](https://img.shields.io/badge/Windows-10%20%2F%2011%20x64-0078D6?style=flat-square&logo=windows)](https://github.com/DarylHotmail/evga-z20-led-controller/releases/latest)
[![.NET 10](https://img.shields.io/badge/.NET-10%20Desktop-512BD4?style=flat-square&logo=dotnet)](https://dotnet.microsoft.com/en-us/download/dotnet/10.0)
[![License: MIT](https://img.shields.io/badge/License-MIT-22C55E?style=flat-square)](LICENSE)
[![Buy Me a Coffee](https://img.shields.io/badge/Buy%20Me%20a%20Coffee-jdcrysshinw-FFDD00?style=flat-square&logo=buy-me-a-coffee&logoColor=black)](https://buymeacoffee.com/jdcrysshinw)

A lightweight, open-source Windows desktop & system tray replacement for EVGA's discontinued **Unleash RGB** software, built specifically for the **EVGA Z20 RGB Optical Mechanical Gaming Keyboard**.

📖 **[Read the Full User & Key Checker Guide (GUIDE.md)](GUIDE.md)**

> ☕ **Found this helpful?** If this saved your EVGA Z20 from going back in the closet, consider supporting development: **[Buy Me a Coffee](https://buymeacoffee.com/jdcrysshinw)**

---

## Why This Exists

EVGA's official **Unleash RGB** software is no longer actively maintained and often suffers from:
- Keyboard RGB lighting turning off or freezing when Windows idles or wakes from sleep
- Windows **USB Selective Suspend** and Device Manager power-saving shutting down the Z20's USB interfaces (`MI_00`, `MI_01`, `MI_02`)
- The built-in **Time-of-Flight (ToF) proximity sensor** darkening or sleeping the keyboard unexpectedly
- Heavy background services or settings failing to persist across reboots

**EVGA Z20 LED Controller** talks directly to the keyboard over native Windows USB HID (`VID 0x3842`, Usage Page `0x0008`, Usage `0x004B`) — no EVGA background bloat required.

---

## Supported Hardware & Requirements

- **Keyboard:** EVGA Z20 RGB Optical Mechanical Gaming Keyboard
  - USB Vendor ID: `0x3842`
  - Supported Product IDs: `0x260A` (Z20 Elite US — tested on FW `1.38`), `0x260C` (Z20 RGB US), `0x2610` (Z20 Elite UK), `0x2617` (Z20 RGB UK)
- **OS:** Windows 10 / Windows 11 (64-bit)
- **Runtime:** [.NET 10 Desktop Runtime (x64)](https://dotnet.microsoft.com/en-us/download/dotnet/10.0)

---

## Quick Install (Recommended)

1. Download **`EVGA-Z20-Controller-Setup.exe`** from the **[Latest Release](https://github.com/DarylHotmail/evga-z20-led-controller/releases/latest)** (or grab **`EvgaZ20Controller.exe`** if you prefer a portable single-file executable).
2. **Close or uninstall EVGA Unleash RGB** if it is still running so both apps do not compete over the keyboard's USB HID interface.
3. Double-click **`EVGA-Z20-Controller-Setup.exe`** and accept the Windows UAC prompt.
4. Click **Install** — the installer will:
   - Install to `C:\Program Files\EVGA Z20 LED Controller\`
   - Create **Start Menu** shortcuts and a **Desktop** shortcut
   - Register in **Windows Apps & Features** with a clean `Uninstall.exe`
   - Disable Windows **USB Selective Suspend** (AC & DC) and Device Manager power-off on your Z20 USB interfaces & parent USB Root Hub
   - Register a silent elevated **Task Scheduler** entry so the app boots with Windows (`--minimized`) without repeated UAC prompts

---

## How to Use

### Top Quick Bar
- **Connection Pill:** Shows live USB HID connection status, detected Product ID, and keyboard firmware version (e.g., `FW 1.38`).
- **Profile (`1–9`):** Switch between the Z20's 9 onboard hardware profiles.
- **Version Badge (`v1.2.0`):** Shown in the top bar, window title, and tray tooltip so you can immediately verify which version is installed.
- **LEDs: ON / OFF:** Master toggle to turn all keyboard & side-bar lighting on or off.
- **Save to Keyboard Flash:** Commits your current lighting & ToF sensor settings permanently to the keyboard's onboard memory.

### Tab 1 — Lighting Patterns
Full access to all **15 EVGA Unleash RGB hardware lighting modes**:
- **Standard Effects:** `Off`, `Static On`, `Breathing`, `Pulse`, `Spiral Rainbow`, `Rainbow Wave`, `Star Shining`, `Trigger` (*Typing Lighting*, *One Key Ripple*, *3x3 Grid* + fade-out speed)
- **Z20 Light Bar & Special:** `Fade In / Out`, `By Row`, `Explosion`, `Raining`, `Barber Pole`, `Wave (Light Bar)`, `Thunder`
- Adjust **Brightness (0–100%)**, **Animation Speed**, **Direction**, **Start/Stop triggers**, **Target Zones** (`All`, `WASD`, `Arrows`, `Number Keys`, `Numpad`, `FN Keys`, `Side Light Bars`), custom **Color Slots**, and **Quick Color Themes** (*EVGA Red*, *Cyan Ice*, *Rainbow*, *Cyberpunk*, *Warm White*, *Matrix Green*).

### Tab 2 — Zone Customizer (Direct RGB)
Independently color each physical zone of the Z20 at the same time:
- Main Keys, WASD Cluster, Arrow Keys, Function Row (`Esc–F12`), Numpad, Macro Keys (`E1–E5`), Left Side Light Bar, Right Side Light Bar, and EVGA Logo.

### Tab 3 — Sleep, USB Drivers & Startup
- **One-Click Full Setup:** Applies both the Windows USB anti-sleep fix and silent elevated Boot with Windows in a single UAC prompt (also available anytime via the **Fix USB Drivers** button).
- **USB Driver Power Management:** Live readout of Windows USB Selective Suspend (AC/DC) and `MSPower_DeviceEnable` status on `MI_00`, `MI_01`, `MI_02`, and the parent USB Root Hub — plus a **Restore Windows Defaults** option.
- **ToF Proximity Sensor:** View live sensor distance (`cm`) and disable the sensor's auto-darkening/sleep behavior directly in keyboard RAM/flash.
- **Keep-Awake Watchdog:** Sends a lightweight read-only HID heartbeat every 30 seconds and automatically restores your lighting & anti-sleep state after Windows sleep resume, screen unlock, or USB reconnect.

### Tab 4 — How to Check Keys & Fix Stuck Keys
See **[GUIDE.md](GUIDE.md)** for the full visual walkthrough (also accessible via the **How to Use / Guide** button inside the app):

| Color | Meaning | Action |
| :--- | :--- | :--- |
| **Dark** | Untested | Press the key to test it. |
| **Cyan** | Held Down | Normal while pressed; turns **Green** on release. |
| **Green** | Working OK | Registered press & release cleanly. |
| **Amber** | Key Chatter (`<45 ms`) | Switch bounced / double-typed quickly. |
| **Red** | Stuck / Repeating | Held `>= 2.5s` or `>= 15` repeats — fix below. |
| **Purple** | FW Disabled (`0xFF`) | Disabled directly in keyboard firmware. |

1. **Test all keys:** Open **Tab 4**, keep **Capture test keys** checked so typing won't interfere with other windows, and press every key on your keyboard. Click **Scan Firmware States** to see any keys already disabled in hardware.
2. **Detect an already-stuck key:** Click **Detect Stuck Keys** to poll Windows key states right now, or watch for any key turning **Red**.
3. **Fix a stuck key:**
   - **Reset Key (try first):** Sends a Windows `KEYUP` release and restores the key's factory Primary & Secondary bindings from keyboard ROM.
   - **Soft-Reset Keyboard MCU:** Reboots the keyboard microcontroller over USB if multiple keys freeze.
   - **Disable Key in Firmware (permanent kill switch):** Writes `KeyFunction = Disable (0xFF)` directly into the keyboard's onboard firmware (with **Auto-save to Keyboard Flash** checked, it stays disabled even after rebooting or unplugging).
4. **Re-enable disabled keys:** Select any **Purple** key and click **Reset Key**, or click **Restore All Disabled Keys**.

### System Tray & CLI Flags
- **Tray Icon:** Double-click to open the window; right-click for `Toggle LEDs`, `Quick Pattern`, `Brightness` presets, `Fix USB Sleep Now`, and `Exit`.
- **Supported CLI Flags:**
  - `--minimized` — Start hidden in the system tray
  - `--self-test` — Run protocol checksum & live keyboard HID diagnostics
  - `--apply-usb-fix` / `--restore-usb-default` — Apply or revert Windows USB power settings (requires elevation)
  - `--install-startup` / `--remove-startup` — Register or remove the silent elevated Windows logon task
  - `--setup-all` — Apply USB fix + register startup task together

---

## Building from Source

Requires the **.NET 10 SDK** on Windows x64:

```powershell
git clone https://github.com/DarylHotmail/evga-z20-led-controller.git
cd evga-z20-led-controller
.\build.ps1
```

Outputs:
- Portable app: `publish-single\EvgaZ20Controller.exe`
- Windows installer: `dist\EVGA-Z20-Controller-Setup.exe`
- Checksums: `dist\SHA256SUMS.txt`

*(Optional local signing: `.\build.ps1 -SignCertThumbprint "<SHA1>"` or `.\build.ps1 -SignPfxPath "cert.pfx" -SignPfxPassword "..."`)*

---

## Code Signing Policy

Free open-source code signing provided by **[SignPath.io](https://signpath.io/)**, certificate by **[SignPath Foundation](https://signpath.org/)**.

- Official tagged CI releases built by [`.github/workflows/release.yml`](.github/workflows/release.yml) are designed to be signed via SignPath Foundation so Windows SmartScreen recognizes the verified publisher.
- See **[CODE_SIGNING.md](CODE_SIGNING.md)** for full details on signed artifacts, build integrity, team roles, and signature verification.

---

## Troubleshooting

- **Windows SmartScreen ("Windows protected your PC"):** For unsigned builds prior to SignPath onboarding (or local self-builds), click **More info → Run anyway** or verify hashes against `SHA256SUMS.txt` / build directly from source with `.\build.ps1`.
- **App won't open:** Install the [.NET 10 Desktop Runtime (x64)](https://dotnet.microsoft.com/en-us/download/dotnet/10.0).
- **Lights revert back after changing them:** Check the warning banner at the top of the app and close **EVGA Unleash RGB** (or click **Close Unleash RGB**).

---

## Support

If this tool keeps your EVGA Z20 lighting alive and working smoothly, you can support me here:

☕ **[https://buymeacoffee.com/jdcrysshinw](https://buymeacoffee.com/jdcrysshinw)**

---

*Disclaimer: Independent open-source project, not affiliated with or endorsed by EVGA Corporation.*
