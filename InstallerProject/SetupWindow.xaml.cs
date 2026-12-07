using System.Windows;

namespace EvgaZ20Setup;

public partial class SetupWindow : Window
{
    private readonly bool _uninstallMode;
    private bool _finished;
    private string _installedDir = InstallerEngine.DefaultInstallDir;

    public SetupWindow(bool uninstallMode)
    {
        _uninstallMode = uninstallMode;
        InitializeComponent();

        InstallPathBox.Text = InstallerEngine.GetInstalledPath() ?? InstallerEngine.DefaultInstallDir;

        if (_uninstallMode)
        {
            Title = "Uninstall EVGA Z20 LED Controller";
            HeaderTitleText.Text = "Uninstall EVGA Z20 LED Controller";
            HeaderSubtitleText.Text = "Remove program files, shortcuts, and scheduled startup task";
            InstallOptionsPanel.Visibility = Visibility.Collapsed;
            UninstallOptionsPanel.Visibility = Visibility.Visible;
            PrimaryButton.Content = "Uninstall";
            StatusText.Text = "Ready to uninstall.";
        }
    }

    private void BrowseButton_Click(object sender, RoutedEventArgs e)
    {
        using var dlg = new System.Windows.Forms.FolderBrowserDialog
        {
            Description = "Select installation folder for EVGA Z20 LED Controller",
            SelectedPath = InstallPathBox.Text,
            UseDescriptionForTitle = true
        };
        if (dlg.ShowDialog() == System.Windows.Forms.DialogResult.OK && !string.IsNullOrWhiteSpace(dlg.SelectedPath))
        {
            string selected = dlg.SelectedPath.Trim();
            if (!selected.EndsWith("EVGA Z20 LED Controller", StringComparison.OrdinalIgnoreCase))
                selected = System.IO.Path.Combine(selected, "EVGA Z20 LED Controller");
            InstallPathBox.Text = selected;
        }
    }

    private async void PrimaryButton_Click(object sender, RoutedEventArgs e)
    {
        if (_finished)
        {
            if (!_uninstallMode && LaunchOnFinishCheck.IsChecked == true)
                InstallerEngine.LaunchInstalledApp(_installedDir);
            Close();
            return;
        }

        PrimaryButton.IsEnabled = false;
        CancelButton.IsEnabled = false;
        InstallOptionsPanel.IsEnabled = false;

        try
        {
            if (_uninstallMode)
            {
                await Task.Run(() => InstallerEngine.Uninstall(ReportProgress));
            }
            else
            {
                var opts = new InstallOptions
                {
                    InstallDir = InstallPathBox.Text.Trim(),
                    CreateStartMenu = StartMenuCheck.IsChecked == true,
                    CreateDesktopShortcut = DesktopShortcutCheck.IsChecked == true,
                    EnableBootWithWindows = BootWithWindowsCheck.IsChecked == true,
                    ApplyUsbNoSleepFix = UsbFixCheck.IsChecked == true,
                    LaunchAfterFinish = LaunchOnFinishCheck.IsChecked == true
                };
                _installedDir = string.IsNullOrWhiteSpace(opts.InstallDir)
                    ? InstallerEngine.DefaultInstallDir
                    : opts.InstallDir;

                await Task.Run(() => InstallerEngine.Install(opts, ReportProgress));
            }

            _finished = true;
            PrimaryButton.Content = "Finish";
            PrimaryButton.IsEnabled = true;
        }
        catch (Exception ex)
        {
            StatusText.Text = $"Error: {ex.Message}";
            StatusText.Foreground = (System.Windows.Media.Brush)FindResource("DangerBrush");
            PrimaryButton.IsEnabled = true;
            CancelButton.IsEnabled = true;
            InstallOptionsPanel.IsEnabled = true;
        }
    }

    private void ReportProgress(string message, int percent)
    {
        Dispatcher.Invoke(() =>
        {
            StatusText.Text = message;
            Progress.Value = percent;
        });
    }

    private void CancelButton_Click(object sender, RoutedEventArgs e) => Close();
}
