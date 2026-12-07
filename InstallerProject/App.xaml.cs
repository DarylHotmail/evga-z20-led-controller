using System.Runtime.InteropServices;
using System.Windows;

namespace EvgaZ20Setup;

public partial class App : System.Windows.Application
{
    [DllImport("kernel32.dll")]
    private static extern bool AttachConsole(int dwProcessId);

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        if (e.Args.Any(a => string.Equals(a, "--verify-payload", StringComparison.OrdinalIgnoreCase)))
        {
            if (!Console.IsOutputRedirected)
                AttachConsole(-1);

            var (passed, logs) = InstallerEngine.VerifyPayload();
            foreach (string line in logs)
                Console.WriteLine(line);
            Console.Out.Flush();
            Environment.Exit(passed ? 0 : 1);
            return;
        }

        bool uninstallMode = e.Args.Any(a => string.Equals(a, "--uninstall", StringComparison.OrdinalIgnoreCase));
        var win = new SetupWindow(uninstallMode);
        MainWindow = win;
        win.Show();
    }
}
