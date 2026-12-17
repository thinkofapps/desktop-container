using System;
using System.Threading;
using System.Windows.Forms;

namespace DesktopContainer
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            try
            {
                Win32.SetProcessDpiAwarenessContext(Win32.DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2);
            }
            catch
            {
                try { Win32.SetProcessDPIAware(); } catch { }
            }

            bool createdNew;
            using (Mutex mutex = new Mutex(true, "Local\\DesktopContainer_SingleInstance_Mutex", out createdNew))
            {
                if (!createdNew)
                {
                    MessageBox.Show(
                        "Desktop Container is already running in the system tray.",
                        "Desktop Container",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Information);
                    return;
                }

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);

                string configPath = ConfigStore.GetDefaultConfigPath();
                if (args != null && args.Length >= 2 && string.Equals(args[0], "--config", StringComparison.OrdinalIgnoreCase))
                {
                    configPath = args[1];
                }

                using (ContainerCoordinator coordinator = new ContainerCoordinator(configPath))
                {
                    Application.Run(coordinator);
                }
            }
        }
    }
}
