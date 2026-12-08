using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using EvgaZ20Controller.Models;
using EvgaZ20Controller.Protocol;
using EvgaZ20Controller.Services;

namespace EvgaZ20Controller;

public partial class MainWindow : Window
{
    private sealed record PatternMeta(
        LedMainMode Mode,
        string Name,
        string Group,
        string Description,
        bool HasBrightness,
        bool HasSpeed,
        bool HasFadeOut,
        bool HasDirection,
        string DirectionLabel,
        string[] DirectionOptions,
        bool HasTriggerSubMode,
        bool HasZones,
        bool HasStartStop,
        int ColorSlots,
        bool HasRandomColors,
        bool HasBackgroundColor);

    private static readonly PatternMeta[] PatternCatalog =
    [
        new(LedMainMode.Off, "Off", "Standard", "Turn all keyboard and side-bar LEDs completely off.",
            false, false, false, false, "", [], false, false, false, 0, false, false),
        new(LedMainMode.StaticOn, "Static On", "Standard", "Solid steady color across selected zones.",
            true, false, false, false, "", [], false, true, true, 1, false, false),
        new(LedMainMode.Breathing, "Breathing", "Standard", "Smooth fade in and out between two colors.",
            true, true, false, false, "", [], false, true, true, 2, true, false),
        new(LedMainMode.Pulse, "Pulse", "Standard", "Pulsing multi-color cycle with background color.",
            true, true, false, false, "", [], false, true, true, 8, true, true),
        new(LedMainMode.SpiralRainbow, "Spiral Rainbow", "Standard", "Swirling 360-degree rainbow across the board.",
            true, true, false, true, "Rotation", ["Clockwise", "Counter-Clockwise"], false, true, true, 8, false, false),
        new(LedMainMode.RainbowWave, "Rainbow Wave", "Standard", "Flowing rainbow wave moving across keys.",
            true, true, false, true, "Direction", ["Up", "Down", "Right", "Left"], false, true, true, 8, true, false),
        new(LedMainMode.StarShining, "Star Shining", "Standard", "Twinkling starlight sparkles across the keys.",
            true, true, false, false, "", [], false, true, true, 0, false, false),
        new(LedMainMode.Trigger, "Trigger", "Standard", "Reactive lighting triggered when keys are pressed.",
            true, true, true, false, "", [], true, true, true, 8, true, false),

        new(LedMainMode.FadeInOut, "Fade In / Out", "Z20 Light Bar & Special", "Smooth ambient fade in/out across all zones.",
            true, false, false, false, "", [], false, false, false, 1, false, false),
        new(LedMainMode.ByRow, "By Row", "Z20 Light Bar & Special", "Row-by-row color bands across the keyboard.",
            true, false, false, false, "", [], false, false, false, 7, false, false),
        new(LedMainMode.Explosion, "Explosion", "Z20 Light Bar & Special", "Bursting wave radiating inward or outward.",
            true, false, false, true, "Burst Direction", ["Outward", "Inward"], false, false, false, 8, false, false),
        new(LedMainMode.Raining, "Raining", "Z20 Light Bar & Special", "Falling raindrop LED trails across columns.",
            true, false, false, false, "", [], false, false, false, 0, false, false),
        new(LedMainMode.HairSalon, "Barber Pole", "Z20 Light Bar & Special", "Classic rotating 3-color barber pole stripes.",
            true, true, false, true, "Direction", ["Left", "Right"], false, true, true, 3, false, false),
        new(LedMainMode.WaveLightBar, "Wave (Light Bar)", "Z20 Light Bar & Special", "Flowing wave highlight focused on light bars.",
            true, false, false, false, "", [], false, false, false, 1, false, false),
        new(LedMainMode.Thunder, "Thunder", "Z20 Light Bar & Special", "Electric lightning flash effect.",
            true, false, false, false, "", [], false, false, false, 1, false, false)
    ];

    private readonly Z20Controller _controller;
    private readonly SettingsService _settingsService;
    private readonly AppSettings _settings;
    private readonly KeepAwakeWatchdog _watchdog;
    private readonly TrayManager _trayManager;

    private readonly Dictionary<LedMainMode, System.Windows.Controls.Button> _patternButtons = [];
    private readonly List<System.Windows.Controls.Button> _colorSwatchButtons = [];
    private readonly Dictionary<byte, System.Windows.Controls.Button> _keyVisualButtons = [];
    private readonly KeyboardCheckerService _checker;
    private readonly DispatcherTimer _applyDebounceTimer;

    private bool _isLoadingUi;
    private bool _hasScannedFirmwareKeys;
    private byte? _selectedKeyPos = 67; // Default selection: A

    public bool AllowClose { get; set; }

    public MainWindow(
        Z20Controller controller,
        SettingsService settingsService,
        AppSettings settings,
        KeepAwakeWatchdog watchdog,
        TrayManager trayManager)
    {
        _controller = controller;
        _settingsService = settingsService;
        _settings = settings;
        _watchdog = watchdog;
        _trayManager = trayManager;

        _isLoadingUi = true;
        InitializeComponent();
        _isLoadingUi = false;

        string ver = GetAppVersionString();
        Title = $"EVGA Z20 LED & USB Controller {ver}";
        AppVersionText.Text = ver;

        _checker = new KeyboardCheckerService(() =>
            Dispatcher.Invoke(() => IsVisible && IsActive && MainTabs.SelectedItem == KeyCheckerTab));
        _checker.KeyStateChanged += pos =>
            Dispatcher.BeginInvoke(() =>
            {
                RefreshSingleKeyVisual(pos);
                RefreshKeyStatsAndInspector();
            });
        _checker.KeyActivity += pos =>
            Dispatcher.BeginInvoke(() =>
            {
                _selectedKeyPos = pos;
                RefreshAllKeySelectionRings();
                RefreshKeyStatsAndInspector();
            });

        _applyDebounceTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
        _applyDebounceTimer.Tick += (_, _) =>
        {
            _applyDebounceTimer.Stop();
            ApplyPatternToHardware(saveSettings: true);
        };

        _watchdog.ConnectionStateChanged += (connected, fw) =>
            Dispatcher.Invoke(() =>
            {
                RefreshHardwareBanner(fw);
                _trayManager.UpdateState(connected, _settings.LedsEnabled);
            });

        _watchdog.StatusMessage += msg =>
            Dispatcher.Invoke(() => SetStatus(msg));

        BuildPatternList();
        BuildVisualKeyboard();
        PopulateStaticDropdowns();
        LoadSettingsIntoUi();
        RefreshHardwareBanner();
        RefreshSystemStatus();
        RefreshKeyStatsAndInspector();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!AllowClose && _settings.MinimizeToTrayOnClose)
        {
            _checker.Stop();
            UpdateMonitorButtonText();
            e.Cancel = true;
            Hide();
            return;
        }
        _checker.Dispose();
        base.OnClosing(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        _checker.Dispose();
        base.OnClosed(e);
    }

    private void BuildPatternList()
    {
        PatternListPanel.Children.Clear();
        _patternButtons.Clear();

        string? lastGroup = null;
        foreach (var meta in PatternCatalog)
        {
            if (meta.Group != lastGroup)
            {
                lastGroup = meta.Group;
                PatternListPanel.Children.Add(new TextBlock
                {
                    Text = meta.Group.ToUpperInvariant(),
                    FontSize = 11,
                    FontWeight = FontWeights.Bold,
                    Foreground = (System.Windows.Media.Brush)FindResource("TextMuted"),
                    Margin = new Thickness(4, _patternButtons.Count == 0 ? 2 : 12, 4, 6)
                });
            }

            var btn = new System.Windows.Controls.Button
            {
                Content = meta.Name,
                HorizontalContentAlignment = System.Windows.HorizontalAlignment.Left,
                Margin = new Thickness(0, 0, 0, 5),
                Padding = new Thickness(12, 8, 12, 8),
                Tag = meta.Mode
            };
            btn.Click += (_, _) => SelectAndApplyPattern(meta.Mode);
            _patternButtons[meta.Mode] = btn;
            PatternListPanel.Children.Add(btn);
        }
    }

    private void PopulateStaticDropdowns()
    {
        _isLoadingUi = true;
        ProfileCombo.Items.Clear();
        for (byte i = 1; i <= 9; i++)
            ProfileCombo.Items.Add(i);

        StartModeCombo.ItemsSource = new[]
        {
            new KeyValuePair<LedStartMode, string>(LedStartMode.WithProfile, "With Profile (Always)"),
            new KeyValuePair<LedStartMode, string>(LedStartMode.OnKeyPressed, "On Key Pressed")
        };
        StartModeCombo.DisplayMemberPath = "Value";
        StartModeCombo.SelectedValuePath = "Key";

        StopModeCombo.ItemsSource = new[]
        {
            new KeyValuePair<LedStopMode, string>(LedStopMode.Never, "Never"),
            new KeyValuePair<LedStopMode, string>(LedStopMode.OnKeyPressed, "On Key Pressed"),
            new KeyValuePair<LedStopMode, string>(LedStopMode.OnKeyReleased, "On Key Released")
        };
        StopModeCombo.DisplayMemberPath = "Value";
        StopModeCombo.SelectedValuePath = "Key";

        TofApproachingCombo.ItemsSource = new[]
        {
            new KeyValuePair<ApproachingAction, string>(ApproachingAction.NoAction, "No Action"),
            new KeyValuePair<ApproachingAction, string>(ApproachingAction.TurnOn, "Turn On LEDs"),
            new KeyValuePair<ApproachingAction, string>(ApproachingAction.WakeUp, "Wake PC"),
            new KeyValuePair<ApproachingAction, string>(ApproachingAction.Unlock, "Unlock PC")
        };
        TofApproachingCombo.DisplayMemberPath = "Value";
        TofApproachingCombo.SelectedValuePath = "Key";

        TofLeavingCombo.ItemsSource = new[]
        {
            new KeyValuePair<LeavingAction, string>(LeavingAction.NoAction, "No Action"),
            new KeyValuePair<LeavingAction, string>(LeavingAction.TurnOff, "Turn Off LEDs"),
            new KeyValuePair<LeavingAction, string>(LeavingAction.Dark, "Darken LEDs"),
            new KeyValuePair<LeavingAction, string>(LeavingAction.Sleep, "Sleep PC"),
            new KeyValuePair<LeavingAction, string>(LeavingAction.Lock, "Lock PC")
        };
        TofLeavingCombo.DisplayMemberPath = "Value";
        TofLeavingCombo.SelectedValuePath = "Key";

        _isLoadingUi = false;
    }

    private void LoadSettingsIntoUi()
    {
        _isLoadingUi = true;
        try
        {
            ProfileCombo.SelectedItem = _settings.SelectedProfile;
            UpdateMasterLedButton();

            var ls = _settings.Lighting;
            BrightnessSlider.Value = Math.Clamp(ls.BrightnessPercent, 0, 100);
            BrightnessValueText.Text = $"{(int)BrightnessSlider.Value}%";
            SpeedSlider.Value = Math.Clamp(ls.SpeedPercent, 0, 100);
            SpeedValueText.Text = $"{(int)SpeedSlider.Value}%";
            FadeOutSlider.Value = Math.Clamp(ls.FadeOutPercent, 0, 100);
            FadeOutValueText.Text = $"{(int)FadeOutSlider.Value}%";

            StartModeCombo.SelectedValue = ls.StartMode;
            StopModeCombo.SelectedValue = ls.StopMode;
            RandomColorsCheck.IsChecked = ls.RandomColors;

            LoadZonesIntoCheckboxes(ls.ZoneSelect);
            LoadPatternUiForMode(ls.MainMode);

            // Custom zones tab
            var cz = _settings.CustomZones;
            CustomBrightnessSlider.Value = Math.Clamp(cz.BrightnessPercent, 0, 100);
            CustomBrightnessText.Text = $"{(int)CustomBrightnessSlider.Value}%";
            RefreshCustomZoneButtons();

            // Sleep & startup tab
            AutoEnforceUsbCheck.IsChecked = _settings.AutoEnforceUsbNoSleepOnBoot;
            DisableTofSleepCheck.IsChecked = _settings.AutoDisableTofSleep;
            EnableKeepAliveCheck.IsChecked = _settings.EnableHidKeepAlive;
            RestoreOnWakeCheck.IsChecked = _settings.RestoreLightingOnWakeAndReconnect;
            MinimizeToTrayCheck.IsChecked = _settings.MinimizeToTrayOnClose;

            TofApproachingCombo.SelectedValue = _settings.Tof.ApproachingAction;
            TofLeavingCombo.SelectedValue = _settings.Tof.LeavingAction;
            if (_settings.AutoDisableTofSleep)
            {
                TofApproachingCombo.SelectedValue = ApproachingAction.NoAction;
                TofLeavingCombo.SelectedValue = LeavingAction.NoAction;
            }
        }
        finally
        {
            _isLoadingUi = false;
        }
    }

    private void LoadPatternUiForMode(LedMainMode mode)
    {
        var meta = PatternCatalog.FirstOrDefault(p => p.Mode == mode) ?? PatternCatalog[0];

        foreach (var kv in _patternButtons)
        {
            bool selected = kv.Key == mode;
            kv.Value.Style = selected
                ? (Style)FindResource("AccentButton")
                : (Style)FindResource(typeof(System.Windows.Controls.Button));
            kv.Value.HorizontalContentAlignment = System.Windows.HorizontalAlignment.Left;
        }

        PatternTitleText.Text = meta.Name;
        PatternDescText.Text = meta.Description;

        BrightnessRow.Visibility = meta.HasBrightness ? Visibility.Visible : Visibility.Collapsed;
        SpeedRow.Visibility = meta.HasSpeed ? Visibility.Visible : Visibility.Collapsed;
        FadeOutRow.Visibility = meta.HasFadeOut ? Visibility.Visible : Visibility.Collapsed;
        StartStopRow.Visibility = meta.HasStartStop ? Visibility.Visible : Visibility.Collapsed;
        ZoneRow.Visibility = meta.HasZones ? Visibility.Visible : Visibility.Collapsed;

        bool prevLoading = _isLoadingUi;
        _isLoadingUi = true;
        if (meta.HasDirection)
        {
            DirectionRow.Visibility = Visibility.Visible;
            DirectionLabel.Text = meta.DirectionLabel;
            DirectionCombo.ItemsSource = meta.DirectionOptions;
            DirectionCombo.SelectedIndex = Math.Clamp(_settings.Lighting.DirectionIndex, 0, meta.DirectionOptions.Length - 1);
        }
        else if (meta.HasTriggerSubMode)
        {
            DirectionRow.Visibility = Visibility.Visible;
            DirectionLabel.Text = "Trigger Mode";
            DirectionCombo.ItemsSource = new[] { "Typing Lighting", "One Key Ripple", "3x3 Grid" };
            DirectionCombo.SelectedIndex = Math.Clamp((int)_settings.Lighting.TriggerSubMode, 0, 2);
        }
        else
        {
            DirectionRow.Visibility = Visibility.Collapsed;
        }
        _isLoadingUi = prevLoading;

        ColorsSection.Visibility = meta.ColorSlots > 0 ? Visibility.Visible : Visibility.Collapsed;
        RandomColorsCheck.Visibility = meta.HasRandomColors ? Visibility.Visible : Visibility.Collapsed;
        BackgroundColorRow.Visibility = meta.HasBackgroundColor ? Visibility.Visible : Visibility.Collapsed;
        ColorsHeaderText.Text = meta.ColorSlots == 1 ? "Color" : $"Color Slots ({meta.ColorSlots})";

        BuildColorSwatches(meta.ColorSlots);
        StyleColorButton(BackgroundColorButton, _settings.Lighting.BackgroundColorHex);
    }

    private void BuildColorSwatches(int slotCount)
    {
        ColorSwatchesPanel.Children.Clear();
        _colorSwatchButtons.Clear();

        for (int i = 0; i < slotCount; i++)
        {
            int idx = i;
            string hex = idx < _settings.Lighting.Colors.Count ? _settings.Lighting.Colors[idx] : "#FF0000";
            var btn = new System.Windows.Controls.Button
            {
                Content = slotCount > 1 ? $"#{idx + 1}  {hex}" : hex,
                MinWidth = 108,
                Margin = new Thickness(0, 0, 8, 8),
                Padding = new Thickness(10, 7, 10, 7)
            };
            StyleColorButton(btn, hex);
            btn.Click += (_, _) => PickPatternColor(idx);
            _colorSwatchButtons.Add(btn);
            ColorSwatchesPanel.Children.Add(btn);
        }
    }

    private static void StyleColorButton(System.Windows.Controls.Button btn, string hex)
    {
        var c = Z20Color.FromHex(hex);
        var mediaColor = System.Windows.Media.Color.FromRgb(c.R, c.G, c.B);
        double luminance = (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) / 255.0;
        btn.Background = new SolidColorBrush(mediaColor);
        btn.Foreground = luminance > 0.55
            ? System.Windows.Media.Brushes.Black
            : System.Windows.Media.Brushes.White;
        btn.BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(120, 130, 150));
    }

    private static string? OpenColorDialog(string initialHex)
    {
        var c = Z20Color.FromHex(initialHex);
        using var dlg = new System.Windows.Forms.ColorDialog
        {
            FullOpen = true,
            AnyColor = true,
            Color = System.Drawing.Color.FromArgb(c.R, c.G, c.B)
        };
        if (dlg.ShowDialog() == System.Windows.Forms.DialogResult.OK)
            return $"#{dlg.Color.R:X2}{dlg.Color.G:X2}{dlg.Color.B:X2}";
        return null;
    }

    private void PickPatternColor(int slotIndex)
    {
        string current = _settings.Lighting.Colors[slotIndex];
        string? picked = OpenColorDialog(current);
        if (picked is null) return;

        _settings.Lighting.Colors[slotIndex] = picked;
        if (slotIndex < _colorSwatchButtons.Count)
        {
            _colorSwatchButtons[slotIndex].Content = _colorSwatchButtons.Count > 1 ? $"#{slotIndex + 1}  {picked}" : picked;
            StyleColorButton(_colorSwatchButtons[slotIndex], picked);
        }
        ApplyPatternToHardware(saveSettings: true);
    }

    private void BackgroundColorButton_Click(object sender, RoutedEventArgs e)
    {
        string? picked = OpenColorDialog(_settings.Lighting.BackgroundColorHex);
        if (picked is null) return;

        _settings.Lighting.BackgroundColorHex = picked;
        BackgroundColorButton.Content = picked;
        StyleColorButton(BackgroundColorButton, picked);
        ApplyPatternToHardware(saveSettings: true);
    }

    private void ThemePreset_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Button { Tag: string tag }) return;

        string[] palette = tag switch
        {
            "EvgaRed" => ["#FF1A1A", "#CC0000", "#FF4500", "#FFFFFF", "#FF1A1A", "#990000", "#FF3333", "#FFFFFF"],
            "CyanIce" => ["#00E5FF", "#38BDF8", "#0284C7", "#E0F2FE", "#00E5FF", "#38BDF8", "#0284C7", "#E0F2FE"],
            "Cyberpunk" => ["#FF007F", "#00F0FF", "#9D00FF", "#FFE600", "#FF007F", "#00F0FF", "#9D00FF", "#FFE600"],
            "WarmWhite" => ["#FFE8C8", "#FFD8A8", "#FFF3E0", "#FFC98B", "#FFE8C8", "#FFD8A8", "#FFF3E0", "#FFC98B"],
            "MatrixGreen" => ["#00FF41", "#00C832", "#39FF14", "#008F11", "#00FF41", "#00C832", "#39FF14", "#008F11"],
            _ => ["#FF0000", "#FF7F00", "#FFFF00", "#00FF00", "#00FFFF", "#0000FF", "#8B00FF", "#FF00FF"]
        };

        for (int i = 0; i < 8; i++)
            _settings.Lighting.Colors[i] = palette[i];

        var meta = PatternCatalog.FirstOrDefault(p => p.Mode == _settings.Lighting.MainMode);
        BuildColorSwatches(meta?.ColorSlots ?? 8);
        ApplyPatternToHardware(saveSettings: true);
        SetStatus($"Applied color theme: {tag}.");
    }

    public void SelectAndApplyPattern(LedMainMode mode)
    {
        _settings.Lighting.MainMode = mode;
        _settings.CustomZoneModeActive = false;
        _settings.LedsEnabled = mode != LedMainMode.Off;
        UpdateMasterLedButton();

        _isLoadingUi = true;
        LoadPatternUiForMode(mode);
        _isLoadingUi = false;

        ApplyPatternToHardware(saveSettings: true);
    }

    public void ToggleMasterLeds()
    {
        _settings.LedsEnabled = !_settings.LedsEnabled;
        UpdateMasterLedButton();
        _settingsService.Save(_settings);

        Task.Run(() =>
        {
            bool ok;
            if (!_settings.LedsEnabled)
                ok = _controller.TurnOff();
            else if (_settings.CustomZoneModeActive)
                ok = _controller.ApplyCustomZoneColors(_settings.CustomZones);
            else
            {
                if (_settings.Lighting.MainMode == LedMainMode.Off)
                    _settings.Lighting.MainMode = LedMainMode.SpiralRainbow;
                ok = _controller.ApplyLightingEffect(_settings.Lighting);
            }

            Dispatcher.Invoke(() =>
            {
                LoadPatternUiForMode(_settings.Lighting.MainMode);
                _trayManager.UpdateState(_controller.IsConnected, _settings.LedsEnabled);
                SetStatus(ok
                    ? (_settings.LedsEnabled ? "Keyboard LEDs turned ON." : "Keyboard LEDs turned OFF.")
                    : $"Failed to toggle LEDs: {_controller.LastError}");
            });
        });
    }

    public void SetMasterBrightness(int percent)
    {
        int clamped = Math.Clamp(percent, 0, 100);
        _isLoadingUi = true;
        BrightnessSlider.Value = clamped;
        BrightnessValueText.Text = $"{clamped}%";
        CustomBrightnessSlider.Value = clamped;
        CustomBrightnessText.Text = $"{clamped}%";
        _isLoadingUi = false;

        _settings.Lighting.BrightnessPercent = clamped;
        _settings.CustomZones.BrightnessPercent = clamped;
        if (clamped > 0 && !_settings.LedsEnabled)
        {
            _settings.LedsEnabled = true;
            UpdateMasterLedButton();
        }
        _settingsService.Save(_settings);

        if (_settings.CustomZoneModeActive)
            ApplyCustomZonesToHardware();
        else
            ApplyPatternToHardware(saveSettings: true);
    }

    private void UpdateMasterLedButton()
    {
        if (_settings.LedsEnabled)
        {
            MasterLedButton.Content = "LEDs: ON";
            MasterLedButton.Style = (Style)FindResource("SuccessButton");
        }
        else
        {
            MasterLedButton.Content = "LEDs: OFF";
            MasterLedButton.Style = (Style)FindResource(typeof(System.Windows.Controls.Button));
        }
    }

    private void ApplyPatternToHardware(bool saveSettings)
    {
        _settings.CustomZoneModeActive = false;
        _settings.LedsEnabled = _settings.Lighting.MainMode != LedMainMode.Off;
        UpdateMasterLedButton();

        if (saveSettings)
            _settingsService.Save(_settings);

        var snapshot = _settings.Lighting.Clone();
        Task.Run(() =>
        {
            bool ok = _controller.ApplyLightingEffect(snapshot);
            Dispatcher.Invoke(() =>
            {
                _trayManager.UpdateState(_controller.IsConnected, _settings.LedsEnabled);
                SetStatus(ok
                    ? $"Applied {snapshot.MainMode} ({snapshot.BrightnessPercent}% brightness)."
                    : $"HID apply failed: {_controller.LastError}");
            });
        });
    }

    private void PatternSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_isLoadingUi || !IsLoaded) return;

        _settings.Lighting.BrightnessPercent = (int)Math.Round(BrightnessSlider.Value);
        _settings.Lighting.SpeedPercent = (int)Math.Round(SpeedSlider.Value);
        _settings.Lighting.FadeOutPercent = (int)Math.Round(FadeOutSlider.Value);

        BrightnessValueText.Text = $"{_settings.Lighting.BrightnessPercent}%";
        SpeedValueText.Text = $"{_settings.Lighting.SpeedPercent}%";
        FadeOutValueText.Text = $"{_settings.Lighting.FadeOutPercent}%";

        _applyDebounceTimer.Stop();
        _applyDebounceTimer.Start();
    }

    private void PatternOption_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isLoadingUi) return;

        var meta = PatternCatalog.FirstOrDefault(p => p.Mode == _settings.Lighting.MainMode);
        if (meta?.HasDirection == true && DirectionCombo.SelectedIndex >= 0)
            _settings.Lighting.DirectionIndex = DirectionCombo.SelectedIndex;
        else if (meta?.HasTriggerSubMode == true && DirectionCombo.SelectedIndex >= 0)
            _settings.Lighting.TriggerSubMode = (TriggerSubMode)DirectionCombo.SelectedIndex;

        if (StartModeCombo.SelectedValue is LedStartMode sm)
            _settings.Lighting.StartMode = sm;
        if (StopModeCombo.SelectedValue is LedStopMode st)
            _settings.Lighting.StopMode = st;

        ApplyPatternToHardware(saveSettings: true);
    }

    private void RandomColorsCheck_Click(object sender, RoutedEventArgs e)
    {
        if (_isLoadingUi) return;
        _settings.Lighting.RandomColors = RandomColorsCheck.IsChecked == true;
        ApplyPatternToHardware(saveSettings: true);
    }

    private void ZoneCheck_Click(object sender, RoutedEventArgs e)
    {
        if (_isLoadingUi) return;

        if (ReferenceEquals(sender, ZoneAllCheck) && ZoneAllCheck.IsChecked == true)
        {
            _isLoadingUi = true;
            ZoneWasdCheck.IsChecked = false;
            ZoneArrowsCheck.IsChecked = false;
            ZoneNumberCheck.IsChecked = false;
            ZoneNumpadCheck.IsChecked = false;
            ZoneFnCheck.IsChecked = false;
            ZoneLightBarsCheck.IsChecked = false;
            _isLoadingUi = false;
            _settings.Lighting.ZoneSelect = LedZoneSelect.All;
        }
        else
        {
            LedZoneSelect z = LedZoneSelect.None;
            if (ZoneWasdCheck.IsChecked == true) z |= LedZoneSelect.Wasd;
            if (ZoneArrowsCheck.IsChecked == true) z |= LedZoneSelect.ArrowKeys;
            if (ZoneNumberCheck.IsChecked == true) z |= LedZoneSelect.NumberKeys;
            if (ZoneNumpadCheck.IsChecked == true) z |= LedZoneSelect.NumpadKeys;
            if (ZoneFnCheck.IsChecked == true) z |= LedZoneSelect.FnKeys;
            if (ZoneLightBarsCheck.IsChecked == true) z |= LedZoneSelect.LightBars;

            if (z == LedZoneSelect.None)
            {
                z = LedZoneSelect.All;
                _isLoadingUi = true;
                ZoneAllCheck.IsChecked = true;
                _isLoadingUi = false;
            }
            else
            {
                _isLoadingUi = true;
                ZoneAllCheck.IsChecked = false;
                _isLoadingUi = false;
            }

            _settings.Lighting.ZoneSelect = z;
        }

        ApplyPatternToHardware(saveSettings: true);
    }

    private void LoadZonesIntoCheckboxes(LedZoneSelect zone)
    {
        bool all = zone == LedZoneSelect.None || zone.HasFlag(LedZoneSelect.All);
        ZoneAllCheck.IsChecked = all;
        ZoneWasdCheck.IsChecked = !all && zone.HasFlag(LedZoneSelect.Wasd);
        ZoneArrowsCheck.IsChecked = !all && zone.HasFlag(LedZoneSelect.ArrowKeys);
        ZoneNumberCheck.IsChecked = !all && zone.HasFlag(LedZoneSelect.NumberKeys);
        ZoneNumpadCheck.IsChecked = !all && zone.HasFlag(LedZoneSelect.NumpadKeys);
        ZoneFnCheck.IsChecked = !all && zone.HasFlag(LedZoneSelect.FnKeys);
        ZoneLightBarsCheck.IsChecked = !all && zone.HasFlag(LedZoneSelect.LightBars);
    }

    private void ApplyPatternNow_Click(object sender, RoutedEventArgs e) =>
        ApplyPatternToHardware(saveSettings: true);

    private void MasterLedButton_Click(object sender, RoutedEventArgs e) =>
        ToggleMasterLeds();

    private void ProfileCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isLoadingUi || ProfileCombo.SelectedItem is not byte prof) return;
        _settings.SelectedProfile = prof;
        _settingsService.Save(_settings);

        Task.Run(() =>
        {
            bool ok = _controller.SetProfileNumber(prof);
            if (ok)
            {
                if (_settings.AutoDisableTofSleep) _controller.DisableTofSleep();
                if (_settings.LedsEnabled) _controller.ApplyLightingEffect(_settings.Lighting);
            }
            Dispatcher.Invoke(() => SetStatus(ok ? $"Switched to keyboard Profile {prof}." : "Failed to switch profile."));
        });
    }

    private void SaveFlashButton_Click(object sender, RoutedEventArgs e)
    {
        byte prof = _settings.SelectedProfile;
        Task.Run(() =>
        {
            bool ok = _controller.SaveProfile(prof);
            Dispatcher.Invoke(() => SetStatus(ok
                ? $"Saved current lighting & ToF settings to keyboard flash (Profile {prof})."
                : "Failed to save profile to keyboard flash."));
        });
    }

    // Custom Zone Colorizer
    private void CustomBrightnessSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_isLoadingUi || !IsLoaded) return;
        _settings.CustomZones.BrightnessPercent = (int)Math.Round(CustomBrightnessSlider.Value);
        CustomBrightnessText.Text = $"{_settings.CustomZones.BrightnessPercent}%";
        _settingsService.Save(_settings);
    }

    private void CustomZoneColor_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Button { Tag: string propName } btn) return;

        var prop = typeof(CustomZoneState).GetProperty(propName);
        if (prop is null) return;

        string current = (string?)prop.GetValue(_settings.CustomZones) ?? "#00C8FF";
        string? picked = OpenColorDialog(current);
        if (picked is null) return;

        prop.SetValue(_settings.CustomZones, picked);
        btn.Content = picked;
        StyleColorButton(btn, picked);
        ApplyCustomZonesToHardware();
    }

    private void RefreshCustomZoneButtons()
    {
        var cz = _settings.CustomZones;
        SetZoneBtn(ZoneBtnMain, cz.MainKeysHex);
        SetZoneBtn(ZoneBtnWasd, cz.WasdHex);
        SetZoneBtn(ZoneBtnArrows, cz.ArrowsHex);
        SetZoneBtn(ZoneBtnFn, cz.FunctionRowHex);
        SetZoneBtn(ZoneBtnNumpad, cz.NumpadHex);
        SetZoneBtn(ZoneBtnMacro, cz.MacroKeysHex);
        SetZoneBtn(ZoneBtnLeftBar, cz.LeftLightBarHex);
        SetZoneBtn(ZoneBtnRightBar, cz.RightLightBarHex);
        SetZoneBtn(ZoneBtnLogo, cz.LogoHex);
    }

    private static void SetZoneBtn(System.Windows.Controls.Button btn, string hex)
    {
        btn.Content = hex;
        StyleColorButton(btn, hex);
    }

    private void ApplyCustomZones_Click(object sender, RoutedEventArgs e) =>
        ApplyCustomZonesToHardware();

    private void ApplyCustomZonesToHardware()
    {
        _settings.CustomZoneModeActive = true;
        _settings.LedsEnabled = _settings.CustomZones.BrightnessPercent > 0;
        UpdateMasterLedButton();
        _settingsService.Save(_settings);

        var snapshot = _settings.CustomZones.Clone();
        Task.Run(() =>
        {
            bool ok = _controller.ApplyCustomZoneColors(snapshot);
            Dispatcher.Invoke(() =>
            {
                _trayManager.UpdateState(_controller.IsConnected, _settings.LedsEnabled);
                SetStatus(ok
                    ? "Applied direct per-zone custom colors."
                    : $"Failed to apply custom zones: {_controller.LastError}");
            });
        });
    }

    private void ExitCustomZones_Click(object sender, RoutedEventArgs e)
    {
        _settings.CustomZoneModeActive = false;
        ApplyPatternToHardware(saveSettings: true);
    }

    // System, USB Power, ToF & Startup Tab
    public void RefreshHardwareBanner(string? knownFw = null)
    {
        if (_controller.IsConnected)
        {
            string fw = knownFw ?? _controller.ReadFirmwareVersion() ?? "Unknown";
            ConnectionPill.Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(18, 41, 33));
            ConnectionPill.BorderBrush = (System.Windows.Media.Brush)FindResource("SuccessBrush");
            ConnectionDot.Fill = (System.Windows.Media.Brush)FindResource("SuccessBrush");
            ConnectionText.Text = $"Connected • EVGA Z20 (0x{_controller.ProductId:X4}) • FW {fw}";
        }
        else
        {
            ConnectionPill.Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(48, 22, 26));
            ConnectionPill.BorderBrush = (System.Windows.Media.Brush)FindResource("DangerBrush");
            ConnectionDot.Fill = (System.Windows.Media.Brush)FindResource("DangerBrush");
            ConnectionText.Text = "Disconnected • Searching for EVGA Z20...";
        }

        FooterPathText.Text = System.IO.Path.GetDirectoryName(Environment.ProcessPath) ?? "";
    }

    public void RefreshSystemStatus()
    {
        Task.Run(() =>
        {
            var usb = UsbPowerService.GetStatus();
            bool taskInstalled = StartupTaskService.IsInstalled();
            ushort? tofDist = _controller.IsConnected ? _controller.ReadTofDistance() : null;

            Dispatcher.Invoke(() =>
            {
                UnleashWarningBanner.Visibility = usb.UnleashRgbRunning ? Visibility.Visible : Visibility.Collapsed;

                AdminBadgeText.Text = usb.IsElevated ? "Elevated (Administrator)" : "Standard User (UAC on change)";
                AdminBadgeText.Foreground = (System.Windows.Media.Brush)FindResource(usb.IsElevated ? "SuccessBrush" : "WarningBrush");

                string acText = usb.SelectiveSuspendAcEnabled switch
                {
                    false => "Disabled (Good)",
                    true => "ENABLED (May sleep USB)",
                    null => "Unknown"
                };
                string dcText = usb.SelectiveSuspendDcEnabled switch
                {
                    false => "Disabled (Good)",
                    true => "ENABLED (May sleep USB)",
                    null => "Unknown"
                };
                SelectiveSuspendStatusText.Text = $"USB Selective Suspend — AC: {acText}   |   DC: {dcText}";

                UsbEntriesPanel.Children.Clear();
                if (!string.IsNullOrEmpty(usb.Error))
                {
                    UsbEntriesPanel.Children.Add(new TextBlock
                    {
                        Text = $"WMI query error: {usb.Error}",
                        Foreground = (System.Windows.Media.Brush)FindResource("DangerBrush")
                    });
                }
                else if (usb.Entries.Count == 0)
                {
                    UsbEntriesPanel.Children.Add(new TextBlock
                    {
                        Text = "No EVGA Z20 USB power entries found.",
                        Foreground = (System.Windows.Media.Brush)FindResource("TextMuted")
                    });
                }
                else
                {
                    foreach (var entry in usb.Entries)
                    {
                        var row = new Grid { Margin = new Thickness(0, 2, 0, 2) };
                        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                        var lbl = new TextBlock
                        {
                            Text = entry.Label,
                            Foreground = (System.Windows.Media.Brush)FindResource("TextPrimary")
                        };
                        var state = new TextBlock
                        {
                            Text = entry.PowerOffAllowed ? "Power-off ALLOWED (Needs Fix)" : "Power-off DISABLED (Awake)",
                            FontWeight = FontWeights.SemiBold,
                            Foreground = (System.Windows.Media.Brush)FindResource(entry.PowerOffAllowed ? "DangerBrush" : "SuccessBrush")
                        };
                        Grid.SetColumn(state, 1);
                        row.Children.Add(lbl);
                        row.Children.Add(state);
                        UsbEntriesPanel.Children.Add(row);
                    }
                }

                StartupTaskStatusText.Text = taskInstalled ? "Boot Task: Installed (Silent Elevated)" : "Boot Task: Not Installed";
                StartupTaskStatusText.Foreground = (System.Windows.Media.Brush)FindResource(taskInstalled ? "SuccessBrush" : "WarningBrush");
                StartupToggleButton.Content = taskInstalled
                    ? "Remove Boot with Windows Task"
                    : "Enable Boot with Windows (Silent Elevated)";

                if (usb.IsFullyFixed && taskInstalled)
                {
                    OneClickTitleText.Text = "All Set: USB Keep-Awake & Elevated Boot Enabled";
                    OneClickDescText.Text = "USB Selective Suspend is disabled, all Z20 USB drivers stay awake, and this app boots silently with Windows.";
                    OneClickSetupBanner.BorderBrush = (System.Windows.Media.Brush)FindResource("SuccessBrush");
                    OneClickSetupBanner.Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(18, 41, 33));
                    OneClickSetupButton.Content = "Re-Run Full Setup";
                }
                else
                {
                    OneClickTitleText.Text = "Recommended: Full Anti-Sleep & Boot Setup";
                    OneClickDescText.Text = "Disables Windows USB Selective Suspend, turns off Device Manager sleep on all Z20 USB drivers + root hub, and registers a silent elevated Boot with Windows task in one UAC prompt.";
                    OneClickSetupBanner.BorderBrush = (System.Windows.Media.Brush)FindResource("AccentBrush");
                    OneClickSetupBanner.Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(19, 35, 58));
                    OneClickSetupButton.Content = "Enable Boot + Fix USB Drivers";
                }

                if (tofDist.HasValue)
                    TofLiveDistanceText.Text = $"Sensor: {tofDist.Value} cm";
            });
        });
    }

    public void RunUsbSleepFix()
    {
        Task.Run(() =>
        {
            var (ok, msg) = UsbPowerService.ApplyNoSleepFix(allowUacPrompt: true);
            Dispatcher.Invoke(() =>
            {
                RefreshSystemStatus();
                SetStatus(ok ? "USB drivers configured to stay awake." : $"USB fix failed: {msg}");
            });
        });
    }

    private void FixUsbDrivers_Click(object sender, RoutedEventArgs e) => RunUsbSleepFix();

    private void RestoreUsbDefaults_Click(object sender, RoutedEventArgs e)
    {
        Task.Run(() =>
        {
            var (ok, msg) = UsbPowerService.RestoreDefaultUsbPower(allowUacPrompt: true);
            Dispatcher.Invoke(() =>
            {
                RefreshSystemStatus();
                SetStatus(ok ? "Restored default Windows USB power settings." : $"Restore failed: {msg}");
            });
        });
    }

    private void OneClickSetup_Click(object sender, RoutedEventArgs e)
    {
        Task.Run(() =>
        {
            var (ok, msg) = StartupTaskService.SetupAll(allowUacPrompt: true);
            Dispatcher.Invoke(() =>
            {
                RefreshSystemStatus();
                SetStatus(ok ? "Boot with Windows + USB keep-awake fix applied." : $"Setup failed: {msg}");
            });
        });
    }

    private void StartupToggle_Click(object sender, RoutedEventArgs e)
    {
        Task.Run(() =>
        {
            bool installed = StartupTaskService.IsInstalled();
            var (ok, msg) = installed
                ? StartupTaskService.Uninstall(allowUacPrompt: true)
                : StartupTaskService.Install(allowUacPrompt: true);
            Dispatcher.Invoke(() =>
            {
                RefreshSystemStatus();
                SetStatus(ok ? msg : $"Startup task error: {msg}");
            });
        });
    }

    private void RefreshSystemStatus_Click(object sender, RoutedEventArgs e)
    {
        RefreshSystemStatus();
        SetStatus("Refreshed USB driver & startup status.");
    }

    private void CloseUnleashButton_Click(object sender, RoutedEventArgs e)
    {
        int count = UsbPowerService.StopUnleashRgbIfRunning();
        RefreshSystemStatus();
        SetStatus(count > 0 ? $"Closed EVGA Unleash RGB ({count} process)." : "Could not close Unleash RGB (may require Administrator).");
    }

    private void DisableTofSleepCheck_Click(object sender, RoutedEventArgs e)
    {
        bool disableTof = DisableTofSleepCheck.IsChecked == true;
        _settings.AutoDisableTofSleep = disableTof;
        _settings.Tof.TofEnabled = !disableTof;
        if (disableTof)
        {
            _settings.Tof.ApproachingAction = ApproachingAction.NoAction;
            _settings.Tof.LeavingAction = LeavingAction.NoAction;
            TofApproachingCombo.SelectedValue = ApproachingAction.NoAction;
            TofLeavingCombo.SelectedValue = LeavingAction.NoAction;
        }
        _settingsService.Save(_settings);

        Task.Run(() =>
        {
            bool ok = disableTof ? _controller.DisableTofSleep() : _controller.ApplyTofSettings(_settings.Tof);
            Dispatcher.Invoke(() => SetStatus(ok
                ? (disableTof ? "ToF proximity sleep sensor disabled." : "ToF sensor enabled.")
                : "Failed to update ToF sensor."));
        });
    }

    private void ApplyTof_Click(object sender, RoutedEventArgs e)
    {
        bool disableTof = DisableTofSleepCheck.IsChecked == true;
        _settings.AutoDisableTofSleep = disableTof;
        _settings.Tof.TofEnabled = !disableTof;
        if (TofApproachingCombo.SelectedValue is ApproachingAction aa)
            _settings.Tof.ApproachingAction = aa;
        if (TofLeavingCombo.SelectedValue is LeavingAction la)
            _settings.Tof.LeavingAction = la;
        _settingsService.Save(_settings);

        Task.Run(() =>
        {
            bool ok = _controller.ApplyTofSettings(_settings.Tof);
            Dispatcher.Invoke(() => SetStatus(ok ? "Applied ToF sensor settings." : "Failed to apply ToF settings."));
        });
    }

    private void ReadTofDistance_Click(object sender, RoutedEventArgs e)
    {
        Task.Run(() =>
        {
            ushort? d = _controller.ReadTofDistance();
            Dispatcher.Invoke(() =>
            {
                TofLiveDistanceText.Text = d.HasValue ? $"Sensor: {d.Value} cm" : "Sensor: N/A";
                SetStatus(d.HasValue ? $"Live ToF distance: {d.Value} cm." : "Failed to read ToF distance.");
            });
        });
    }

    private void SettingsCheck_Click(object sender, RoutedEventArgs e)
    {
        if (_isLoadingUi) return;
        _settings.AutoEnforceUsbNoSleepOnBoot = AutoEnforceUsbCheck.IsChecked == true;
        _settings.EnableHidKeepAlive = EnableKeepAliveCheck.IsChecked == true;
        _settings.RestoreLightingOnWakeAndReconnect = RestoreOnWakeCheck.IsChecked == true;
        _settings.MinimizeToTrayOnClose = MinimizeToTrayCheck.IsChecked == true;
        _settingsService.Save(_settings);
        _watchdog.UpdateInterval();
        SetStatus("Saved watchdog & tray preferences.");
    }

    private static string GetAppVersionString()
    {
        var v = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version;
        return v is not null ? $"v{v.Major}.{v.Minor}.{v.Build}" : "v1.2.0";
    }

    private void SetStatus(string text) => FooterStatusText.Text = text;

    // ==================== Tab 4: Key Checker & Stuck Key Fix ====================

    private void MainTabs_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isLoadingUi || !IsLoaded || e.Source != MainTabs) return;

        if (MainTabs.SelectedItem == KeyCheckerTab)
        {
            if (!_checker.IsMonitoring)
            {
                _checker.SwallowKeys = CaptureTestKeysCheck.IsChecked == true;
                _checker.Start();
                UpdateMonitorButtonText();
            }

            if (!_hasScannedFirmwareKeys && _controller.IsConnected)
            {
                _hasScannedFirmwareKeys = true;
                ScanFirmwareKeysAsync(silent: true);
            }
        }
        else if (_checker.IsMonitoring)
        {
            _checker.Stop();
            UpdateMonitorButtonText();
        }
    }

    private void BuildVisualKeyboard()
    {
        KeyboardVisualRows.Children.Clear();
        _keyVisualButtons.Clear();

        const double unitPx = 42.0;
        const double keyHeight = 38.0;
        const double keyGap = 3.0;

        for (int row = 0; row <= 5; row++)
        {
            var rowPanel = new StackPanel
            {
                Orientation = System.Windows.Controls.Orientation.Horizontal,
                Margin = new Thickness(0, row == 0 ? 0 : (row == 1 ? 8 : 3), 0, 0)
            };

            foreach (var key in Z20KeyCatalog.Keys.Where(k => k.Row == row))
            {
                double leftMargin = key.LeftGapUnits * (unitPx + keyGap);
                double width = key.WidthUnits * unitPx + (key.WidthUnits - 1.0) * keyGap;

                var btn = new System.Windows.Controls.Button
                {
                    Content = key.ShortLabel,
                    ToolTip = $"{key.FullName} (LKP {key.KeyPos})",
                    Width = Math.Max(28, width),
                    Height = keyHeight,
                    Margin = new Thickness(leftMargin, 0, keyGap, 0),
                    Padding = new Thickness(2, 1, 2, 1),
                    FontSize = key.ShortLabel.Length > 3 ? 10.5 : 12,
                    FontWeight = FontWeights.SemiBold,
                    Tag = key.KeyPos
                };
                btn.Click += (_, _) => SelectKeyForInspector(key.KeyPos);
                _keyVisualButtons[key.KeyPos] = btn;
                rowPanel.Children.Add(btn);
                RefreshSingleKeyVisual(key.KeyPos);
            }

            KeyboardVisualRows.Children.Add(rowPanel);
        }
    }

    private void SelectKeyForInspector(byte keyPos)
    {
        _selectedKeyPos = keyPos;
        RefreshAllKeySelectionRings();
        RefreshKeyStatsAndInspector();

        if (_controller.IsConnected)
        {
            Task.Run(() =>
            {
                var def = _controller.ReadKeyFunction(keyPos, secondary: false, readDefault: false);
                if (def.HasValue)
                {
                    var st = _checker.GetState(keyPos);
                    st.CurrentFirmwareDefine = def.Value;
                    st.IsHardwareDisabled = def.Value.IsDisabled;
                }
                Dispatcher.Invoke(() =>
                {
                    RefreshSingleKeyVisual(keyPos);
                    RefreshKeyStatsAndInspector();
                });
            });
        }
    }

    private void RefreshAllKeySelectionRings()
    {
        foreach (byte pos in _keyVisualButtons.Keys)
            RefreshSingleKeyVisual(pos);
    }

    private void RefreshSingleKeyVisual(byte keyPos)
    {
        if (!_keyVisualButtons.TryGetValue(keyPos, out var btn)) return;

        var st = _checker.GetState(keyPos);
        bool isSelected = _selectedKeyPos == keyPos;

        System.Windows.Media.Color bg;
        System.Windows.Media.Color border;

        if (st.IsHardwareDisabled)
        {
            bg = System.Windows.Media.Color.FromRgb(46, 16, 101);
            border = System.Windows.Media.Color.FromRgb(168, 85, 247);
        }
        else if (st.IsStuck)
        {
            bg = System.Windows.Media.Color.FromRgb(127, 29, 29);
            border = System.Windows.Media.Color.FromRgb(239, 68, 68);
        }
        else if (st.IsHeld)
        {
            bg = System.Windows.Media.Color.FromRgb(2, 132, 199);
            border = System.Windows.Media.Color.FromRgb(56, 189, 248);
        }
        else if (st.IsChattering)
        {
            bg = System.Windows.Media.Color.FromRgb(120, 53, 15);
            border = System.Windows.Media.Color.FromRgb(245, 158, 11);
        }
        else if (st.IsTested)
        {
            bg = System.Windows.Media.Color.FromRgb(20, 83, 45);
            border = System.Windows.Media.Color.FromRgb(34, 197, 94);
        }
        else
        {
            bg = System.Windows.Media.Color.FromRgb(31, 37, 51);
            border = System.Windows.Media.Color.FromRgb(51, 65, 85);
        }

        if (isSelected)
            border = System.Windows.Media.Color.FromRgb(248, 250, 252);

        btn.Background = new SolidColorBrush(bg);
        btn.BorderBrush = new SolidColorBrush(border);
        btn.BorderThickness = new Thickness(isSelected ? 2.2 : 1.0);
        btn.Foreground = System.Windows.Media.Brushes.White;
    }

    private void RefreshKeyStatsAndInspector()
    {
        var all = _checker.AllStates;
        int tested = all.Count(s => s.IsTested);
        int stuck = all.Count(s => s.IsStuck);
        int disabled = all.Count(s => s.IsHardwareDisabled);

        KeyStatsTestedText.Text = $"Tested: {tested} / {Z20KeyCatalog.Keys.Length}";
        KeyStatsStuckText.Text = $"Stuck: {stuck}";
        KeyStatsDisabledText.Text = $"Disabled in FW: {disabled}";

        if (!_selectedKeyPos.HasValue)
        {
            SelectedKeyTitleText.Text = "Select a key or press any key on your EVGA Z20";
            SelectedKeyHardwarePosText.Text = "";
            SelectedKeyDiagText.Text = "Diagnostic: --   |   Presses: 0   |   Last Hold: --   |   Min Retrigger: --";
            SelectedKeyFirmwareText.Text = "Firmware Binding: --";
            return;
        }

        var spec = Z20KeyCatalog.FindByKeyPos(_selectedKeyPos.Value);
        var st = _checker.GetState(_selectedKeyPos.Value);
        KeyStatsLastText.Text = spec is not null ? $"Last Key: {spec.FullName}" : "Last Key: --";

        SelectedKeyTitleText.Text = spec?.FullName ?? $"Key {_selectedKeyPos.Value}";
        SelectedKeyHardwarePosText.Text = $"(LKP {_selectedKeyPos.Value}{(spec?.IsHardwareOnly == true ? " • Hardware/FN key" : "")})";

        string diagState = st.IsHardwareDisabled ? "DISABLED IN FIRMWARE"
            : st.IsStuck ? "STUCK / REPEATING"
            : st.IsChattering ? "CHATTER DETECTED (<45ms)"
            : st.IsHeld ? "CURRENTLY HELD DOWN"
            : st.IsTested ? "OK / WORKING"
            : "Untested";

        string holdStr = st.LastHoldMs > 0 ? $"{st.LastHoldMs} ms" : "--";
        string retriggerStr = st.MinRetriggerMs < long.MaxValue ? $"{st.MinRetriggerMs} ms" : "--";
        SelectedKeyDiagText.Text = $"Status: {diagState}   |   Presses: {st.PressCount}   |   Last Hold: {holdStr}   |   Min Retrigger: {retriggerStr}";

        if (st.CurrentFirmwareDefine.HasValue)
        {
            var def = st.CurrentFirmwareDefine.Value;
            SelectedKeyFirmwareText.Text = $"Firmware Binding: {def}";
            SelectedKeyFirmwareText.Foreground = (System.Windows.Media.Brush)FindResource(def.IsDisabled ? "DangerBrush" : "AccentBrush");
        }
        else
        {
            SelectedKeyFirmwareText.Text = st.IsHardwareDisabled
                ? "Firmware Binding: DISABLED (0xFF)"
                : "Firmware Binding: Active (click key or Scan Firmware States to read exact bytes)";
            SelectedKeyFirmwareText.Foreground = (System.Windows.Media.Brush)FindResource(st.IsHardwareDisabled ? "DangerBrush" : "TextMuted");
        }
    }

    private void UpdateMonitorButtonText()
    {
        if (_checker.IsMonitoring)
        {
            ToggleMonitorButton.Content = "Stop Live Monitor";
            ToggleMonitorButton.Style = (Style)FindResource("SuccessButton");
        }
        else
        {
            ToggleMonitorButton.Content = "Start Live Monitor";
            ToggleMonitorButton.Style = (Style)FindResource("AccentButton");
        }
    }

    private void ToggleMonitorButton_Click(object sender, RoutedEventArgs e)
    {
        if (_checker.IsMonitoring)
        {
            _checker.Stop();
            SetStatus("Stopped live key monitor.");
        }
        else
        {
            _checker.SwallowKeys = CaptureTestKeysCheck.IsChecked == true;
            _checker.Start();
            SetStatus("Live key monitor active — press any keys to test or detect stuck keys.");
        }
        UpdateMonitorButtonText();
    }

    private void CaptureTestKeysCheck_Click(object sender, RoutedEventArgs e)
    {
        _checker.SwallowKeys = CaptureTestKeysCheck.IsChecked == true;
    }

    private void DetectStuckKeys_Click(object sender, RoutedEventArgs e)
    {
        var held = _checker.PollCurrentlyHeldKeys();
        int totalHeldOrStuck = _checker.AllStates.Count(s => s.IsHeld || s.IsStuck);
        if (totalHeldOrStuck > 0)
        {
            var first = _checker.AllStates.First(s => s.IsStuck || s.IsHeld);
            first.IsStuck = true;
            _selectedKeyPos = first.KeyPos;
            RefreshSingleKeyVisual(first.KeyPos);
            RefreshAllKeySelectionRings();
            RefreshKeyStatsAndInspector();
            var spec = Z20KeyCatalog.FindByKeyPos(first.KeyPos);
            SetStatus($"Detected {totalHeldOrStuck} held/stuck key(s): {spec?.FullName ?? first.KeyPos.ToString()}. Use Reset Key or Disable Key in Firmware.");
        }
        else
        {
            SetStatus($"No stuck keys currently detected ({held.Count} polled).");
        }
    }

    private void ClearKeyTests_Click(object sender, RoutedEventArgs e)
    {
        _checker.ClearAllTestStates();
        RefreshKeyStatsAndInspector();
        SetStatus("Cleared key test results.");
    }

    private void ScanFirmwareKeys_Click(object sender, RoutedEventArgs e) =>
        ScanFirmwareKeysAsync(silent: false);

    private void ScanFirmwareKeysAsync(bool silent)
    {
        if (!_controller.IsConnected)
        {
            if (!silent) SetStatus("Keyboard not connected.");
            return;
        }

        if (!silent) SetStatus("Scanning onboard firmware key states (109 keys)...");
        Task.Run(() =>
        {
            var disabled = _controller.ScanDisabledKeys(Z20KeyCatalog.Keys.Select(k => k.KeyPos));
            Dispatcher.Invoke(() =>
            {
                foreach (var k in Z20KeyCatalog.Keys)
                {
                    bool isDis = disabled.Contains(k.KeyPos);
                    _checker.SetHardwareDisabled(k.KeyPos, isDis, isDis ? KeyDefine.Disabled : null);
                }
                RefreshKeyStatsAndInspector();
                if (!silent || disabled.Count > 0)
                    SetStatus($"Firmware scan complete: {disabled.Count} key(s) disabled in hardware.");
            });
        });
    }

    private void ResetSelectedKey_Click(object sender, RoutedEventArgs e)
    {
        if (!_selectedKeyPos.HasValue) return;
        byte keyPos = _selectedKeyPos.Value;
        var spec = Z20KeyCatalog.FindByKeyPos(keyPos);
        bool saveFlash = AutoSaveKeyFixCheck.IsChecked == true;
        byte profile = _settings.SelectedProfile;

        if (spec is not null)
            KeyboardCheckerService.SendKeyUp(spec);

        Task.Run(() =>
        {
            bool ok = _controller.ResetKeyToDefault(keyPos);
            KeyDefine? after = ok ? _controller.ReadKeyFunction(keyPos) : null;
            if (ok && saveFlash)
                _controller.SaveProfile(profile);

            Dispatcher.Invoke(() =>
            {
                if (ok)
                {
                    _checker.SetHardwareDisabled(keyPos, after?.IsDisabled == true, after);
                    _checker.ResetSingleState(keyPos);
                    RefreshSingleKeyVisual(keyPos);
                    RefreshKeyStatsAndInspector();
                    SetStatus($"Reset {spec?.FullName ?? $"Key {keyPos}"} to factory default{(saveFlash ? $" & saved to Profile {profile} flash" : "")}.");
                }
                else
                {
                    SetStatus($"Failed to reset key {keyPos}: {_controller.LastError}");
                }
            });
        });
    }

    private void DisableSelectedKey_Click(object sender, RoutedEventArgs e)
    {
        if (!_selectedKeyPos.HasValue) return;
        byte keyPos = _selectedKeyPos.Value;
        var spec = Z20KeyCatalog.FindByKeyPos(keyPos);
        bool saveFlash = AutoSaveKeyFixCheck.IsChecked == true;
        byte profile = _settings.SelectedProfile;

        if (spec is not null)
            KeyboardCheckerService.SendKeyUp(spec);

        Task.Run(() =>
        {
            bool ok = _controller.DisableKey(keyPos);
            KeyDefine? after = ok ? _controller.ReadKeyFunction(keyPos) : null;
            if (ok && saveFlash)
                _controller.SaveProfile(profile);

            Dispatcher.Invoke(() =>
            {
                if (ok)
                {
                    _checker.SetHardwareDisabled(keyPos, true, after ?? KeyDefine.Disabled);
                    RefreshSingleKeyVisual(keyPos);
                    RefreshKeyStatsAndInspector();
                    SetStatus($"Disabled {spec?.FullName ?? $"Key {keyPos}"} in keyboard firmware{(saveFlash ? $" & saved to Profile {profile} flash" : "")}.");
                }
                else
                {
                    SetStatus($"Failed to disable key {keyPos}: {_controller.LastError}");
                }
            });
        });
    }

    private void RestoreAllDisabledKeys_Click(object sender, RoutedEventArgs e)
    {
        if (!_controller.IsConnected)
        {
            SetStatus("Keyboard not connected.");
            return;
        }

        bool saveFlash = AutoSaveKeyFixCheck.IsChecked == true;
        byte profile = _settings.SelectedProfile;
        SetStatus("Scanning and restoring all disabled keys to factory defaults...");

        Task.Run(() =>
        {
            var disabled = _controller.ScanDisabledKeys(Z20KeyCatalog.Keys.Select(k => k.KeyPos));
            int restored = 0;
            foreach (byte pos in disabled)
            {
                if (_controller.ResetKeyToDefault(pos))
                    restored++;
            }
            if (restored > 0 && saveFlash)
                _controller.SaveProfile(profile);

            Dispatcher.Invoke(() =>
            {
                foreach (byte pos in disabled)
                {
                    _checker.SetHardwareDisabled(pos, false, null);
                    _checker.ResetSingleState(pos);
                }
                RefreshKeyStatsAndInspector();
                SetStatus(disabled.Count == 0
                    ? "No firmware-disabled keys were found."
                    : $"Restored {restored} disabled key(s) to factory default{(saveFlash ? " & saved to flash" : "")}.");
            });
        });
    }

    private void SoftResetMcu_Click(object sender, RoutedEventArgs e)
    {
        var result = System.Windows.MessageBox.Show(
            "This will reboot the EVGA Z20 keyboard's onboard microcontroller (takes ~2 seconds). Continue?",
            "Soft-Reset Keyboard MCU",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        if (result != MessageBoxResult.Yes) return;

        Task.Run(() =>
        {
            bool ok = _controller.SoftResetKeyboard();
            Dispatcher.Invoke(() => SetStatus(ok
                ? "Sent MCU soft-reset command to EVGA Z20; keyboard will re-enumerate momentarily."
                : "Failed to soft-reset keyboard MCU."));
        });
    }

    private void KeyCheckerGuide_Click(object sender, RoutedEventArgs e)
    {
        string guide =
            "HOW TO TEST KEYS & FIX STUCK KEYS\n\n" +
            "1. TEST ALL KEYS:\n" +
            "   • Live Monitor starts automatically when you open this tab.\n" +
            "   • Keep 'Capture test keys' checked so typing won't activate other controls.\n" +
            "   • Press every key on your EVGA Z20:\n" +
            "     - Dark = Untested\n" +
            "     - Cyan = Currently Held Down\n" +
            "     - Green = Working OK\n" +
            "     - Amber = Key Chatter (<45 ms bounce/double-typing)\n" +
            "     - Red = Stuck (>= 2.5s held or >= 15 auto-repeats)\n" +
            "     - Purple = Disabled in Keyboard Firmware (0xFF)\n\n" +
            "2. CHECK IF A KEY IS ALREADY STUCK:\n" +
            "   • Click 'Detect Stuck Keys' to poll Windows key states right now.\n" +
            "   • Any key spamming or stuck down highlights in Red.\n\n" +
            "3. FIX A STUCK KEY (TWO OPTIONS):\n" +
            "   • Reset Key (Try First): Sends a Windows key-up release and restores the key's factory firmware binding from ROM.\n" +
            "   • Soft-Reset Keyboard MCU: Reboots the keyboard controller if multiple keys freeze.\n" +
            "   • Disable Key in Firmware (Permanent Hardware Kill Switch): If a switch is physically broken and won't stop spamming, click 'Disable Key in Firmware'. With 'Auto-save to Keyboard Flash' checked, the key stays disabled even across PC reboots.\n\n" +
            "4. RE-ENABLE KEYS LATER:\n" +
            "   • Click 'Scan Firmware States', then select a Purple key and click 'Reset Key' (or click 'Restore All Disabled Keys').";

        System.Windows.MessageBox.Show(
            this,
            guide,
            $"Key Checker & Stuck Key Guide ({GetAppVersionString()})",
            MessageBoxButton.OK,
            MessageBoxImage.Information);
    }
}
