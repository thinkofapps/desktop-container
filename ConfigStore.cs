using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security;
using System.Text;
using System.Windows.Forms;
using System.Xml;

namespace DesktopContainer
{
    public static class ConfigStore
    {
        [DataContract]
        private sealed class LayoutExport
        {
            [DataMember(IsRequired = true, Order = 1)]
            public int LayoutExportVersion;

            [DataMember(IsRequired = true, Order = 2)]
            public AppConfig Configuration;
        }

        public static string GetDefaultConfigPath()
        {
            return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "containers.json");
        }

        public static AppConfig Load(string filePath)
        {
            string warning;
            AppConfig config = Load(filePath, out warning);
            if (warning != null) System.Diagnostics.Trace.TraceWarning("{0}", warning);
            return config;
        }

        internal static AppConfig Load(string filePath, out string warning)
        {
            warning = null;
            if (string.IsNullOrEmpty(filePath)) return CreateDefaultConfig();

            AppConfig config;
            Exception primaryError;
            if (TryReadConfig(filePath, out config, out primaryError)) return config;

            Exception backupError;
            if (TryReadConfig(filePath + ".bak", out config, out backupError))
            {
                warning = "The main configuration could not be read. The backup was loaded instead.\n\n" + primaryError.Message;
                return config;
            }

            if (!IsMissing(primaryError) || !IsMissing(backupError))
            {
                warning = "Neither the main configuration nor its backup could be read. Default settings were loaded.\n\n" +
                    primaryError.Message + "\n" + backupError.Message;
            }
            return CreateDefaultConfig();
        }

        private static bool IsMissing(Exception error)
        {
            return error is FileNotFoundException || error is DirectoryNotFoundException;
        }

        private static bool TryReadConfig(string filePath, out AppConfig config, out Exception error)
        {
            config = null;
            try
            {
                using (FileStream stream = File.OpenRead(filePath))
                {
                    if (stream.Length == 0) throw new InvalidDataException("The configuration file is empty: " + filePath);
                    AppConfig loaded = CreateSerializer().ReadObject(stream) as AppConfig;
                    if (loaded == null)
                    {
                        throw new InvalidDataException("The configuration does not contain a layout: " + filePath);
                    }
                    NormalizeConfig(loaded);
                    config = loaded;
                }
                error = null;
                return true;
            }
            catch (InvalidDataException ex) { error = ex; }
            catch (SerializationException ex) { error = ex; }
            catch (XmlException ex) { error = ex; }
            catch (IOException ex) { error = ex; }
            catch (UnauthorizedAccessException ex) { error = ex; }
            catch (SecurityException ex) { error = ex; }
            return false;
        }

        public static void Save(string filePath, AppConfig config)
        {
            if (string.IsNullOrEmpty(filePath) || config == null)
            {
                return;
            }

            NormalizeConfig(config);

            string dir = Path.GetDirectoryName(filePath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }

            DataContractJsonSerializer serializer = CreateSerializer();
            string tempPath = filePath + ".tmp";
            string backupPath = filePath + ".bak";

            AppConfig previous;
            Exception readError;
            bool primaryIsValid = TryReadConfig(filePath, out previous, out readError);
            bool primaryIsMissing = IsMissing(readError);
            if (!primaryIsValid && !primaryIsMissing &&
                !(readError is InvalidDataException || readError is SerializationException || readError is XmlException))
            {
                throw new IOException("Cannot safely replace the current configuration: " + filePath, readError);
            }

            using (MemoryStream stream = new MemoryStream())
            {
                WriteJson(stream, serializer, config);
                File.WriteAllBytes(tempPath, stream.ToArray());
            }

            if (!primaryIsMissing)
            {
                File.Replace(tempPath, filePath, primaryIsValid ? backupPath : null, true);
            }
            else
            {
                File.Move(tempPath, filePath);
            }
        }

        internal static void ExportLayout(string filePath, AppConfig config)
        {
            string tempPath = filePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (FileStream stream = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    WriteJson(stream, CreateSerializer(typeof(LayoutExport)),
                        new LayoutExport { LayoutExportVersion = 1, Configuration = config });
                }
                if (File.Exists(filePath))
                    File.Replace(tempPath, filePath, null);
                else
                    File.Move(tempPath, filePath);
            }
            finally
            {
                if (File.Exists(tempPath)) File.Delete(tempPath);
            }
        }

        internal static AppConfig ImportLayout(string filePath)
        {
            using (FileStream stream = File.OpenRead(filePath))
            {
                LayoutExport export = CreateSerializer(typeof(LayoutExport)).ReadObject(stream) as LayoutExport;
                if (export == null || export.LayoutExportVersion != 1 || export.Configuration == null)
                    throw new InvalidDataException("This file is not a supported Desktop Container layout export.");
                NormalizeConfig(export.Configuration);
                return export.Configuration;
            }
        }

        private static void WriteJson(Stream stream, DataContractJsonSerializer serializer, object value)
        {
            using (var writer = JsonReaderWriterFactory.CreateJsonWriter(stream, Encoding.UTF8, false, true, "  "))
            {
                serializer.WriteObject(writer, value);
            }
        }

        public static void NormalizeConfig(AppConfig config)
        {
            if (config.Version <= 0) config.Version = 1;
            if (config.IconPadding < 4 || config.IconPadding > 64) config.IconPadding = 12;
            if (config.SnapDistance < 1 || config.SnapDistance > 200) config.SnapDistance = 10;
            if (config.OverlayAlpha < 0) config.OverlayAlpha = 0;
            if (config.OverlayAlpha > 255) config.OverlayAlpha = 255;
            if (config.DesktopIconSize != 0 && (config.DesktopIconSize < 16 || config.DesktopIconSize > 256))
            {
                config.DesktopIconSize = 0;
            }
            if (config.IconSpacingPercent <= 0)
            {
                config.IconSpacingPercent = 100;
            }
            else if (config.IconSpacingPercent < 60)
            {
                config.IconSpacingPercent = 60;
            }
            else if (config.IconSpacingPercent > 160)
            {
                config.IconSpacingPercent = 160;
            }
            if (config.BackgroundArgb == 0 && config.TitleBarArgb == 0 && config.BorderArgb == 0)
            {
                ContainerTheme defTheme = ContainerTheme.Default;
                config.BackgroundArgb = defTheme.BackgroundArgb;
                config.TitleBarArgb = defTheme.TitleBarArgb;
                config.BorderArgb = defTheme.BorderArgb;
            }
            if (config.CustomBackgroundArgb == 0 && config.CustomTitleBarArgb == 0 && config.CustomBorderArgb == 0)
            {
                config.CustomBackgroundArgb = config.BackgroundArgb;
                config.CustomTitleBarArgb = config.TitleBarArgb;
                config.CustomBorderArgb = config.BorderArgb;
            }
            if (!config.UseCustomTheme &&
                ContainerTheme.FindMatchingPreset(config.BackgroundArgb, config.TitleBarArgb, config.BorderArgb) == null)
            {
                config.UseCustomTheme = true;
                config.CustomBackgroundArgb = config.BackgroundArgb;
                config.CustomTitleBarArgb = config.TitleBarArgb;
                config.CustomBorderArgb = config.BorderArgb;
            }
            if (config.Containers == null) config.Containers = new List<ContainerModel>();
            config.Containers.RemoveAll(delegate(ContainerModel c) { return c == null; });
            if (config.PreferredMonitorBySetup == null) config.PreferredMonitorBySetup = new Dictionary<string, string>();
            if (config.KnownIcons == null)
            {
                config.KnownIcons = new Dictionary<string, SavedPoint>(StringComparer.OrdinalIgnoreCase);
            }
            else
            {
                // Ensure case-insensitive dictionary after deserialization
                Dictionary<string, SavedPoint> normalized = new Dictionary<string, SavedPoint>(StringComparer.OrdinalIgnoreCase);
                foreach (KeyValuePair<string, SavedPoint> kvp in config.KnownIcons)
                {
                    if (!string.IsNullOrEmpty(kvp.Key) && kvp.Value != null)
                    {
                        normalized[kvp.Key] = kvp.Value;
                    }
                }
                config.KnownIcons = normalized;
            }

            bool seenFallback = false;
            HashSet<string> seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (ContainerModel c in config.Containers)
            {
                if (string.IsNullOrEmpty(c.Id) || !seenIds.Add(c.Id))
                {
                    c.Id = Guid.NewGuid().ToString("N");
                    seenIds.Add(c.Id);
                }
                if (string.IsNullOrEmpty(c.Title)) c.Title = "Container";
                if (c.Width < 160) c.Width = 160;
                if (c.Height < 110) c.Height = 110;
                if (c.Icons == null) c.Icons = new List<string>();
                if (c.IsFallback)
                {
                    if (seenFallback) c.IsFallback = false;
                    else seenFallback = true;
                }
            }
        }

        public static AppConfig CreateDefaultConfig()
        {
            Rectangle workArea;
            try
            {
                workArea = Screen.PrimaryScreen != null ? Screen.PrimaryScreen.WorkingArea : new Rectangle(0, 0, 1280, 720);
            }
            catch
            {
                workArea = new Rectangle(0, 0, 1280, 720);
            }

            int margin = 32;
            int w = Math.Min(360, Math.Max(240, workArea.Width / 4));
            int h = Math.Min(320, Math.Max(220, workArea.Height / 3));

            AppConfig config = new AppConfig();

            ContainerModel main = new ContainerModel();
            main.Title = "Programs & Shortcuts";
            main.X = workArea.Left + margin;
            main.Y = workArea.Top + margin;
            main.Width = w;
            main.Height = h;
            main.IsFallback = false;
            config.Containers.Add(main);

            ContainerModel fallback = new ContainerModel();
            fallback.Title = "Inbox (New Icons)";
            fallback.X = Math.Max(workArea.Left + margin + w + 24, workArea.Right - w - margin);
            fallback.Y = workArea.Top + margin;
            fallback.Width = w;
            fallback.Height = h;
            fallback.IsFallback = true;
            config.Containers.Add(fallback);

            return config;
        }

        private static DataContractJsonSerializer CreateSerializer(Type type = null)
        {
            DataContractJsonSerializerSettings settings = new DataContractJsonSerializerSettings();
            settings.UseSimpleDictionaryFormat = true;
            return new DataContractJsonSerializer(type ?? typeof(AppConfig), settings);
        }
    }
}
