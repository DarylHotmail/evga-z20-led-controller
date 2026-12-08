using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using EvgaZ20Controller.Protocol;

namespace EvgaZ20Controller;

public sealed class TrayManager : IDisposable
{
    private readonly NotifyIcon _notifyIcon;
    private readonly ToolStripMenuItem _toggleItem;
    private readonly string _version;
    private Icon? _currentIcon;
    private bool _disposed;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    public TrayManager(
        Action showWindow,
        Action toggleLeds,
        Action<LedMainMode> applyQuickPattern,
        Action<int> setBrightness,
        Action fixUsbSleep,
        Action exitApp)
    {
        var menu = new ContextMenuStrip();

        var openItem = new ToolStripMenuItem("Open EVGA Z20 Controller");
        openItem.Font = new Font(openItem.Font, FontStyle.Bold);
        openItem.Click += (_, _) => showWindow();
        menu.Items.Add(openItem);

        _toggleItem = new ToolStripMenuItem("Turn LEDs Off");
        _toggleItem.Click += (_, _) => toggleLeds();
        menu.Items.Add(_toggleItem);

        var patternMenu = new ToolStripMenuItem("Quick Pattern");
        (string Label, LedMainMode Mode)[] quickPatterns =
        [
            ("Spiral Rainbow", LedMainMode.SpiralRainbow),
            ("Rainbow Wave", LedMainMode.RainbowWave),
            ("Static On", LedMainMode.StaticOn),
            ("Breathing", LedMainMode.Breathing),
            ("Pulse", LedMainMode.Pulse),
            ("Star Shining", LedMainMode.StarShining),
            ("Trigger", LedMainMode.Trigger),
            ("Wave (Light Bar)", LedMainMode.WaveLightBar),
            ("Off", LedMainMode.Off)
        ];
        foreach (var (label, mode) in quickPatterns)
        {
            var item = new ToolStripMenuItem(label);
            item.Click += (_, _) => applyQuickPattern(mode);
            patternMenu.DropDownItems.Add(item);
        }
        menu.Items.Add(patternMenu);

        var brightnessMenu = new ToolStripMenuItem("Brightness");
        foreach (int pct in new[] { 100, 75, 50, 25, 0 })
        {
            var item = new ToolStripMenuItem($"{pct}%");
            item.Click += (_, _) => setBrightness(pct);
            brightnessMenu.DropDownItems.Add(item);
        }
        menu.Items.Add(brightnessMenu);

        menu.Items.Add(new ToolStripSeparator());

        var fixUsbItem = new ToolStripMenuItem("Fix USB Sleep Now");
        fixUsbItem.Click += (_, _) => fixUsbSleep();
        menu.Items.Add(fixUsbItem);

        menu.Items.Add(new ToolStripSeparator());

        var exitItem = new ToolStripMenuItem("Exit");
        exitItem.Click += (_, _) => exitApp();
        menu.Items.Add(exitItem);

        var ver = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version;
        _version = ver is not null ? $"v{ver.Major}.{ver.Minor}.{ver.Build}" : "v1.2.0";

        _notifyIcon = new NotifyIcon
        {
            Text = $"EVGA Z20 Controller {_version}",
            ContextMenuStrip = menu,
            Visible = true
        };
        _notifyIcon.DoubleClick += (_, _) => showWindow();

        UpdateState(connected: false, ledsOn: false);
    }

    public void UpdateState(bool connected, bool ledsOn)
    {
        if (_disposed) return;

        _toggleItem.Text = ledsOn ? "Turn LEDs Off" : "Turn LEDs On";
        _notifyIcon.Text = connected
            ? (ledsOn ? $"EVGA Z20 Controller {_version} — Connected (LEDs On)" : $"EVGA Z20 Controller {_version} — Connected (LEDs Off)")
            : $"EVGA Z20 Controller {_version} — Disconnected";

        var oldIcon = _currentIcon;
        _currentIcon = BuildStatusIcon(connected, ledsOn);
        _notifyIcon.Icon = _currentIcon;
        if (oldIcon is not null)
        {
            DestroyIcon(oldIcon.Handle);
            oldIcon.Dispose();
        }
    }

    private static Icon BuildStatusIcon(bool connected, bool ledsOn)
    {
        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);

            Color bg = Color.FromArgb(20, 24, 34);
            Color border = !connected
                ? Color.FromArgb(148, 163, 184)
                : (ledsOn ? Color.FromArgb(56, 189, 248) : Color.FromArgb(71, 85, 105));

            using (var bgBrush = new SolidBrush(bg))
                g.FillEllipse(bgBrush, 1, 1, 30, 30);

            using (var pen = new Pen(border, 2.2f))
                g.DrawEllipse(pen, 2, 2, 28, 28);

            // Stylized keyboard silhouette
            using (var kbBrush = new SolidBrush(Color.FromArgb(35, 42, 58)))
                g.FillRectangle(kbBrush, 6, 11, 20, 10);

            if (!connected)
            {
                using var errPen = new Pen(Color.FromArgb(239, 68, 68), 2.5f);
                g.DrawLine(errPen, 10, 10, 22, 22);
                g.DrawLine(errPen, 22, 10, 10, 22);
            }
            else if (ledsOn)
            {
                // Glowing RGB key dots
                Color[] dots =
                [
                    Color.FromArgb(239, 68, 68),
                    Color.FromArgb(250, 204, 21),
                    Color.FromArgb(34, 197, 94),
                    Color.FromArgb(56, 189, 248),
                    Color.FromArgb(168, 85, 247)
                ];
                for (int i = 0; i < dots.Length; i++)
                {
                    using var dotBrush = new SolidBrush(dots[i]);
                    g.FillRectangle(dotBrush, 7 + i * 4, 13, 3, 2.5f);
                    g.FillRectangle(dotBrush, 7 + i * 4, 17, 3, 2.5f);
                }
            }
            else
            {
                using var dimBrush = new SolidBrush(Color.FromArgb(100, 116, 139));
                for (int i = 0; i < 5; i++)
                {
                    g.FillRectangle(dimBrush, 7 + i * 4, 13, 3, 2.5f);
                    g.FillRectangle(dimBrush, 7 + i * 4, 17, 3, 2.5f);
                }
            }
        }

        IntPtr hIcon = bmp.GetHicon();
        return Icon.FromHandle(hIcon);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
        if (_currentIcon is not null)
        {
            DestroyIcon(_currentIcon.Handle);
            _currentIcon.Dispose();
            _currentIcon = null;
        }
    }
}
