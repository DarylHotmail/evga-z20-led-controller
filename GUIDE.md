# EVGA Z20 LED & USB Controller — User & Key Diagnostics Guide (`v1.2.0`)

Welcome! This guide walks through installing, updating, controlling RGB lighting, stopping USB/keyboard sleep, and using the **Key Checker & Stuck Key Fix** tool on your **EVGA Z20** keyboard.

---

## 1. Installing or Upgrading

1. Download **`EVGA-Z20-Controller-Setup.exe`** from the **[Latest Release](https://github.com/DarylHotmail/evga-z20-led-controller/releases/latest)** (or **`EvgaZ20Controller.exe`** for portable use).
2. **Close or uninstall EVGA Unleash RGB** so it does not conflict over the keyboard's USB HID connection.
3. Run **`EVGA-Z20-Controller-Setup.exe`** (approve UAC) and click **Install**.
   - If an older version (`v1.0.0` / `v1.1.0`) is running, the installer automatically stops it, updates `C:\Program Files\EVGA Z20 LED Controller\`, and updates your shortcuts.
4. Once open, check the **version badge** in the top bar (e.g. `v1.2.0`) and window title to confirm you are running the latest version.

---

## 2. Controlling RGB Lighting & Profiles

- **Top Quick Bar:**
  - **Connection Pill:** Confirms live connection, USB PID (`0x260A`), and keyboard firmware version (`FW 1.38`).
  - **Profile (`1–9`):** Switch onboard keyboard profiles.
  - **LEDs: ON / OFF:** Instantly turns all keyboard and side-bar LEDs on or off.
  - **Save to Keyboard Flash:** Writes your active lighting & ToF sensor configuration into the keyboard's permanent flash memory.
- **Tab 1 — Lighting Patterns:** Choose from all 15 EVGA hardware patterns (*Off, Static On, Breathing, Pulse, Spiral Rainbow, Rainbow Wave, Star Shining, Trigger, Fade In/Out, By Row, Explosion, Raining, Barber Pole, Wave Light Bar, Thunder*), adjust brightness, speed, direction, target zones (`WASD`, `Arrows`, `Numpad`, `Side Light Bars`, etc.), and pick custom colors or quick themes.
- **Tab 2 — Zone Customizer (Direct RGB):** Color Main Keys, WASD, Arrows, Function Row, Numpad, Macro Keys (`E1–E5`), Left & Right Side Light Bars, and EVGA Logo independently.
- **System Tray:** Closing the window minimizes to the system tray by default. Double-click the tray icon to reopen, or right-click for quick LED toggle, pattern switching, brightness presets, and USB sleep repair.

---

## 3. Stopping USB & Keyboard Sleep

In **Tab 3 — Sleep, USB Drivers & Startup**:
1. Click **"Enable Boot + Fix USB Drivers"** (or **"Fix USB Drivers (Stop Sleeping)"**).
   - Disables Windows **USB Selective Suspend** (AC & DC) on your active power plan.
   - Disables Windows Device Manager *"Allow the computer to turn off this device to save power"* on all Z20 USB interfaces (`MI_00`, `MI_01`, `MI_02`) and its parent USB Root Hub.
   - Registers a silent elevated **Task Scheduler** logon entry (`--minimized`) so the app starts with Windows without UAC popups.
2. **Disable ToF Proximity Sensor:** Keep **"Disable ToF Sensor"** checked so the keyboard's infrared proximity sensor doesn't darken or sleep your LEDs when you lean back or step away. Click **Save to Keyboard Flash** to persist it.
3. **HID Keep-Alive Watchdog:** Pings the keyboard every 30 seconds and automatically restores your lighting and anti-sleep settings after Windows wake, screen unlock, or USB reconnect.

---

## 4. How to Check Individual Keys & Fix Stuck Keys (Tab 4)

Open **Tab 4 — Key Checker & Stuck Key Fix**. Live monitoring starts automatically when you enter this tab (and stops cleanly when you leave it or minimize to tray).

### Key Color Legend

| Key Color | Meaning | What to Do |
| :--- | :--- | :--- |
| **Dark Slate** | Untested | Press the key physically to test it. |
| **Cyan** | Currently Held Down | Normal while holding a key; should turn **Green** when released. |
| **Green** | Working OK | Switch registered press & release cleanly. |
| **Amber** | Key Chatter (`< 45 ms`) | Switch bounced / double-typed quickly on release->press. |
| **Red** | Stuck / Repeating | Held `>= 2.5s` OR spamming `>= 15` repeats OR stuck in Windows. |
| **Purple** | Firmware Disabled (`0xFF`) | Key is disabled inside the keyboard's own onboard firmware. |

---

### Workflow A: Test Every Key on Your Keyboard
1. Make sure **"Capture test keys while this tab is focused"** is checked (prevents key presses from typing into other controls; `Ctrl+Alt+Del` and `Alt+F4` always remain unblocked).
2. Press every key across the keyboard one by one:
   - Each working key turns **Cyan** while pressed and **Green** when released.
   - Look at the **Tested: X / 109** counter at the top.
   - *Note:* Hardware-only keys (`GM` Game Mode, `FN`, and `E1–E5` if unbound) are handled internally by the keyboard firmware rather than standard Windows keycodes — you can click them in the visual map to inspect their firmware binding directly.
3. If any key **never lights up** when pressed, it may already be **Disabled in Firmware** (click **Scan Firmware States** to check for Purple keys) or the switch/PCB contact isn't registering.
4. Click **Clear Test Results** anytime to reset all test colors back to Untested (Purple firmware-disabled states remain shown).

---

### Workflow B: Find & Fix a Stuck or Spamming Key
If a key is typing repeatedly on its own or acting held down:
1. Open **Tab 4 — Key Checker & Stuck Key Fix**.
2. If the key is actively spamming, it will automatically turn **Red (`STUCK / REPEATING`)** after 15 repeats or 2.5 seconds.
   - Or click **Detect Stuck Keys** to immediately poll Windows key states (`GetAsyncKeyState`).
3. Click the **Red** key on the visual keyboard map (or wait for it to auto-select) and inspect it in the bottom panel.
4. Try fixing it in order:
   1. **Click `Reset Key (Unstick & Restore Default)`** *(try this first)*:
      - Sends a Windows `KEYUP` release signal (`SendInput`) to unstick Windows immediately, and re-writes the key's factory Primary & Secondary binding from the keyboard's ROM.
      - Test the key again — if it turns **Green** and stops spamming, you're done!
   2. **Click `Soft-Reset Keyboard MCU`** *(if multiple keys froze)*:
      - Reboots the EVGA Z20's onboard ARM microcontroller over USB (takes ~2 seconds).
   3. **Click `Disable Key in Firmware`** *(if the physical switch is broken and keeps getting stuck)*:
      - Writes `KeyFunction = Disable (0xFF)` directly into the keyboard's hardware key table for both Primary and Secondary/FN layers.
      - Keep **"Auto-save key disable/reset to Keyboard Flash"** checked so the broken key stays disabled permanently inside the keyboard — even after unplugging or rebooting Windows (and even without running this app!).

---

### Workflow C: Re-Enable Keys Later
1. Click **Scan Firmware States** to highlight any disabled keys in **Purple**.
2. Click a **Purple** key and click **Reset Key (Unstick & Restore Default)** to restore just that key, **or** click **Restore All Disabled Keys** in the toolbar to re-enable every disabled key at once.

---

## Support

If this project helped rescue your EVGA Z20 keyboard, consider buying me a coffee:

☕ **[https://buymeacoffee.com/jdcrysshinw](https://buymeacoffee.com/jdcrysshinw)**
