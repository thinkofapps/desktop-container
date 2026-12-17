using System;
using System.IO;
using Microsoft.Win32;
using System.Windows.Forms;

namespace DesktopContainer
{
    internal static class StartupRegistration
    {
        private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string ValueName = "Desktop Container";

        public static void SetEnabled(bool enabled, string configPath)
        {
            if (enabled)
            {
                using (RegistryKey runKey = Registry.CurrentUser.CreateSubKey(RunKeyPath))
                {
                    if (runKey == null)
                    {
                        throw new InvalidOperationException("The Windows startup registry key could not be opened.");
                    }
                    runKey.SetValue(ValueName, BuildCommandLine(Application.ExecutablePath, configPath), RegistryValueKind.String);
                }
                return;
            }

            using (RegistryKey runKey = Registry.CurrentUser.OpenSubKey(RunKeyPath, true))
            {
                if (runKey != null)
                {
                    runKey.DeleteValue(ValueName, false);
                }
            }
        }

        internal static string BuildCommandLine(string executablePath, string configPath)
        {
            string commandLine = "\"" + executablePath + "\"";
            string defaultConfigPath = ConfigStore.GetDefaultConfigPath();
            if (!string.IsNullOrEmpty(configPath) &&
                !string.Equals(
                    Path.GetFullPath(configPath),
                    Path.GetFullPath(defaultConfigPath),
                    StringComparison.OrdinalIgnoreCase))
            {
                commandLine += " --config \"" + configPath + "\"";
            }
            return commandLine;
        }
    }
}
