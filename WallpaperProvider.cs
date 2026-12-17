using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

namespace DesktopContainer
{
    public enum WallpaperPosition
    {
        Center = 0,
        Tile = 1,
        Stretch = 2,
        Fit = 3,
        Fill = 4,
        Span = 5
    }

    [ComImport]
    [Guid("B92B56A9-8B55-4E14-9A89-0199BBB6F93B")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IDesktopWallpaper
    {
        [PreserveSig] int SetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string monitorID, [MarshalAs(UnmanagedType.LPWStr)] string wallpaper);
        [PreserveSig] int GetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string monitorID, [MarshalAs(UnmanagedType.LPWStr)] out string wallpaper);
        [PreserveSig] int GetMonitorDevicePathAt(uint monitorIndex, [MarshalAs(UnmanagedType.LPWStr)] out string monitorID);
        [PreserveSig] int GetMonitorDevicePathCount(out uint count);
        [PreserveSig] int GetMonitorRECT([MarshalAs(UnmanagedType.LPWStr)] string monitorID, out Win32.RECT displayRect);
        [PreserveSig] int SetBackgroundColor(uint color);
        [PreserveSig] int GetBackgroundColor(out uint color);
        [PreserveSig] int SetPosition(int position);
        [PreserveSig] int GetPosition(out int position);
        // Remaining methods (slideshow etc.) are not needed and intentionally omitted.
    }

    /// <summary>
    /// Reproduces the visible Windows desktop wallpaper (per monitor, honoring Fill/Fit/Stretch/Tile/Center/Span)
    /// so click-through overlays can show the exact slice of the background behind each container.
    /// </summary>
    public sealed class WallpaperProvider : IDisposable
    {
        private sealed class MonitorWallpaper
        {
            public Rectangle Bounds;
            public Bitmap Image;
        }

        private sealed class SnapshotEntry
        {
            public Rectangle Bounds;
            public string Path;
        }

        private sealed class Snapshot
        {
            public readonly List<SnapshotEntry> Entries = new List<SnapshotEntry>();
            public WallpaperPosition Position = WallpaperPosition.Fill;
            public Color Background = Color.Black;
            public string Signature = string.Empty;
        }

        private static readonly Guid CLSID_DesktopWallpaper = new Guid("C2CF3110-460E-4fc1-B9D0-8A1C0C9CC4BD");

        private readonly List<MonitorWallpaper> _monitors = new List<MonitorWallpaper>();
        private Color _background = Color.Black;
        private string _signature = string.Empty;

        public bool HasContent { get { return _monitors.Count > 0; } }
        public Color BackgroundColor { get { return _background; } }

        /// <summary>Re-reads wallpaper settings; rebuilds cached monitor images only when something changed.</summary>
        public bool RefreshIfChanged()
        {
            Snapshot snap;
            try
            {
                snap = ReadSnapshot();
            }
            catch
            {
                return false;
            }

            if (snap.Signature == _signature && HasContent)
            {
                return false;
            }

            try
            {
                Build(snap);
                _signature = snap.Signature;
                return true;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>Copies the exact wallpaper pixels located at <paramref name="screenRect"/> into the graphics target at (0,0).</summary>
        public void PaintRegion(Graphics g, Rectangle screenRect)
        {
            CompositingMode oldMode = g.CompositingMode;
            InterpolationMode oldInterp = g.InterpolationMode;
            PixelOffsetMode oldOffset = g.PixelOffsetMode;
            try
            {
                g.CompositingMode = CompositingMode.SourceCopy;
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.None;

                using (SolidBrush bg = new SolidBrush(Color.FromArgb(255, _background)))
                {
                    g.FillRectangle(bg, 0, 0, screenRect.Width, screenRect.Height);
                }

                for (int i = 0; i < _monitors.Count; i++)
                {
                    MonitorWallpaper m = _monitors[i];
                    Rectangle inter = Rectangle.Intersect(m.Bounds, screenRect);
                    if (inter.Width <= 0 || inter.Height <= 0) continue;

                    Rectangle src = new Rectangle(inter.X - m.Bounds.X, inter.Y - m.Bounds.Y, inter.Width, inter.Height);
                    Rectangle dest = new Rectangle(inter.X - screenRect.X, inter.Y - screenRect.Y, inter.Width, inter.Height);
                    g.DrawImage(m.Image, dest, src, GraphicsUnit.Pixel);
                }
            }
            finally
            {
                g.CompositingMode = oldMode;
                g.InterpolationMode = oldInterp;
                g.PixelOffsetMode = oldOffset;
            }
        }

        /// <summary>Where Windows draws an image of size <paramref name="img"/> for a monitor (screen coordinates).</summary>
        public static Rectangle ComputeImageDestRect(WallpaperPosition pos, Size img, Rectangle monitor, Rectangle span)
        {
            Rectangle target = pos == WallpaperPosition.Span ? span : monitor;
            if (img.Width <= 0 || img.Height <= 0) return target;

            switch (pos)
            {
                case WallpaperPosition.Stretch:
                    return target;

                case WallpaperPosition.Center:
                    return new Rectangle(
                        target.X + (target.Width - img.Width) / 2,
                        target.Y + (target.Height - img.Height) / 2,
                        img.Width,
                        img.Height);

                case WallpaperPosition.Tile:
                    return new Rectangle(target.X, target.Y, img.Width, img.Height);

                case WallpaperPosition.Fit:
                {
                    double s = Math.Min((double)target.Width / img.Width, (double)target.Height / img.Height);
                    int w = (int)Math.Round(img.Width * s);
                    int h = (int)Math.Round(img.Height * s);
                    return new Rectangle(target.X + (target.Width - w) / 2, target.Y + (target.Height - h) / 2, w, h);
                }

                default: // Fill and Span
                {
                    double s = Math.Max((double)target.Width / img.Width, (double)target.Height / img.Height);
                    int w = (int)Math.Round(img.Width * s);
                    int h = (int)Math.Round(img.Height * s);
                    return new Rectangle(target.X + (target.Width - w) / 2, target.Y + (target.Height - h) / 2, w, h);
                }
            }
        }

        public static WallpaperProvider CreateForTesting(IList<KeyValuePair<Rectangle, Bitmap>> monitors, Color background)
        {
            WallpaperProvider p = new WallpaperProvider();
            p._background = background;
            for (int i = 0; i < monitors.Count; i++)
            {
                p._monitors.Add(new MonitorWallpaper { Bounds = monitors[i].Key, Image = monitors[i].Value });
            }
            p._signature = "test";
            return p;
        }

        private void Build(Snapshot snap)
        {
            List<MonitorWallpaper> built = new List<MonitorWallpaper>();
            Dictionary<string, Image> loaded = new Dictionary<string, Image>(StringComparer.OrdinalIgnoreCase);

            try
            {
                Rectangle span = Rectangle.Empty;
                for (int i = 0; i < snap.Entries.Count; i++)
                {
                    span = span.IsEmpty ? snap.Entries[i].Bounds : Rectangle.Union(span, snap.Entries[i].Bounds);
                }

                for (int i = 0; i < snap.Entries.Count; i++)
                {
                    SnapshotEntry e = snap.Entries[i];
                    if (e.Bounds.Width <= 0 || e.Bounds.Height <= 0) continue;

                    Image src = null;
                    if (!string.IsNullOrEmpty(e.Path) && !loaded.TryGetValue(e.Path, out src))
                    {
                        src = LoadImageUnlocked(e.Path);
                        loaded[e.Path] = src;
                    }

                    Bitmap bmp = new Bitmap(e.Bounds.Width, e.Bounds.Height, PixelFormat.Format32bppPArgb);
                    using (Graphics g = Graphics.FromImage(bmp))
                    {
                        g.Clear(Color.FromArgb(255, snap.Background));
                        if (src != null)
                        {
                            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                            g.SmoothingMode = SmoothingMode.HighQuality;

                            if (snap.Position == WallpaperPosition.Tile)
                            {
                                using (TextureBrush tb = new TextureBrush(src, WrapMode.Tile))
                                {
                                    g.FillRectangle(tb, 0, 0, bmp.Width, bmp.Height);
                                }
                            }
                            else
                            {
                                Rectangle destScreen = ComputeImageDestRect(snap.Position, src.Size, e.Bounds, span);
                                Rectangle destLocal = new Rectangle(destScreen.X - e.Bounds.X, destScreen.Y - e.Bounds.Y, destScreen.Width, destScreen.Height);
                                using (ImageAttributes ia = new ImageAttributes())
                                {
                                    ia.SetWrapMode(WrapMode.TileFlipXY); // avoids soft edge artifacts when scaling
                                    g.DrawImage(src, destLocal, 0, 0, src.Width, src.Height, GraphicsUnit.Pixel, ia);
                                }
                            }
                        }
                    }

                    built.Add(new MonitorWallpaper { Bounds = e.Bounds, Image = bmp });
                }
            }
            finally
            {
                foreach (Image img in loaded.Values)
                {
                    if (img != null) img.Dispose();
                }
            }

            DisposeMonitors();
            _monitors.AddRange(built);
            _background = snap.Background;
        }

        private static Image LoadImageUnlocked(string path)
        {
            try
            {
                if (!File.Exists(path)) return null;
                byte[] bytes = File.ReadAllBytes(path);
                using (MemoryStream ms = new MemoryStream(bytes))
                using (Image tmp = Image.FromStream(ms))
                {
                    // Copy into a standalone bitmap so the stream can be released.
                    Bitmap copy = new Bitmap(tmp.Width, tmp.Height, PixelFormat.Format32bppPArgb);
                    using (Graphics g = Graphics.FromImage(copy))
                    {
                        g.DrawImage(tmp, 0, 0, tmp.Width, tmp.Height);
                    }
                    return copy;
                }
            }
            catch
            {
                return null;
            }
        }

        private static Snapshot ReadSnapshot()
        {
            Snapshot snap = new Snapshot();
            bool fromCom = TryReadViaDesktopWallpaperCom(snap);

            if (!fromCom || snap.Entries.Count == 0)
            {
                snap.Entries.Clear();
                string path = GetSystemWallpaperPath();
                Screen[] screens = Screen.AllScreens;
                for (int i = 0; i < screens.Length; i++)
                {
                    snap.Entries.Add(new SnapshotEntry { Bounds = screens[i].Bounds, Path = path });
                }
                snap.Position = ReadPositionFromRegistry();
                snap.Background = ReadBackgroundFromRegistry();
            }

            // Slideshow / Spotlight paths may point to files Windows already removed; fall back to the transcoded copy.
            string transcoded = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                @"Microsoft\Windows\Themes\TranscodedWallpaper");
            for (int i = 0; i < snap.Entries.Count; i++)
            {
                SnapshotEntry e = snap.Entries[i];
                if (!string.IsNullOrEmpty(e.Path) && !File.Exists(e.Path) && File.Exists(transcoded))
                {
                    e.Path = transcoded;
                }
            }

            StringBuilder sig = new StringBuilder();
            sig.Append((int)snap.Position).Append('|').Append(snap.Background.ToArgb()).Append('|');
            for (int i = 0; i < snap.Entries.Count; i++)
            {
                SnapshotEntry e = snap.Entries[i];
                sig.Append(e.Bounds.X).Append(',').Append(e.Bounds.Y).Append(',')
                   .Append(e.Bounds.Width).Append(',').Append(e.Bounds.Height).Append('=')
                   .Append(e.Path ?? string.Empty).Append('@');
                try
                {
                    if (!string.IsNullOrEmpty(e.Path) && File.Exists(e.Path))
                    {
                        FileInfo fi = new FileInfo(e.Path);
                        sig.Append(fi.LastWriteTimeUtc.Ticks).Append(':').Append(fi.Length);
                    }
                }
                catch
                {
                }
                sig.Append(';');
            }
            snap.Signature = sig.ToString();
            return snap;
        }

        private static bool TryReadViaDesktopWallpaperCom(Snapshot snap)
        {
            object comObj = null;
            try
            {
                Type t = Type.GetTypeFromCLSID(CLSID_DesktopWallpaper);
                if (t == null) return false;
                comObj = Activator.CreateInstance(t);
                IDesktopWallpaper dw = comObj as IDesktopWallpaper;
                if (dw == null) return false;

                uint count;
                if (dw.GetMonitorDevicePathCount(out count) < 0) return false;

                for (uint i = 0; i < count; i++)
                {
                    string id;
                    if (dw.GetMonitorDevicePathAt(i, out id) < 0 || string.IsNullOrEmpty(id)) continue;

                    Win32.RECT r;
                    if (dw.GetMonitorRECT(id, out r) < 0) continue; // inactive / disconnected monitor
                    Rectangle bounds = Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom);
                    if (bounds.Width <= 0 || bounds.Height <= 0) continue;

                    string wp;
                    if (dw.GetWallpaper(id, out wp) < 0) wp = null;
                    snap.Entries.Add(new SnapshotEntry { Bounds = bounds, Path = wp });
                }

                int pos;
                if (dw.GetPosition(out pos) >= 0 && pos >= 0 && pos <= 5)
                {
                    snap.Position = (WallpaperPosition)pos;
                }
                else
                {
                    snap.Position = ReadPositionFromRegistry();
                }

                uint colorRef;
                if (dw.GetBackgroundColor(out colorRef) >= 0)
                {
                    snap.Background = Color.FromArgb(255, (int)(colorRef & 0xFF), (int)((colorRef >> 8) & 0xFF), (int)((colorRef >> 16) & 0xFF));
                }
                else
                {
                    snap.Background = ReadBackgroundFromRegistry();
                }
                return true;
            }
            catch
            {
                return false;
            }
            finally
            {
                if (comObj != null && Marshal.IsComObject(comObj))
                {
                    Marshal.ReleaseComObject(comObj);
                }
            }
        }

        private static string GetSystemWallpaperPath()
        {
            StringBuilder sb = new StringBuilder(1024);
            if (Win32.SystemParametersInfo(Win32.SPI_GETDESKWALLPAPER, (uint)sb.Capacity, sb, 0))
            {
                return sb.ToString();
            }
            return null;
        }

        private static WallpaperPosition ReadPositionFromRegistry()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop"))
                {
                    if (key == null) return WallpaperPosition.Fill;
                    string style = Convert.ToString(key.GetValue("WallpaperStyle", "10"));
                    string tile = Convert.ToString(key.GetValue("TileWallpaper", "0"));
                    if (tile == "1") return WallpaperPosition.Tile;
                    switch (style)
                    {
                        case "0": return WallpaperPosition.Center;
                        case "2": return WallpaperPosition.Stretch;
                        case "6": return WallpaperPosition.Fit;
                        case "22": return WallpaperPosition.Span;
                        default: return WallpaperPosition.Fill;
                    }
                }
            }
            catch
            {
                return WallpaperPosition.Fill;
            }
        }

        private static Color ReadBackgroundFromRegistry()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Control Panel\Colors"))
                {
                    string val = key != null ? Convert.ToString(key.GetValue("Background", "0 0 0")) : "0 0 0";
                    string[] parts = val.Split(' ');
                    if (parts.Length == 3)
                    {
                        return Color.FromArgb(255, int.Parse(parts[0]), int.Parse(parts[1]), int.Parse(parts[2]));
                    }
                }
            }
            catch
            {
            }
            return Color.Black;
        }

        private void DisposeMonitors()
        {
            for (int i = 0; i < _monitors.Count; i++)
            {
                if (_monitors[i].Image != null) _monitors[i].Image.Dispose();
            }
            _monitors.Clear();
        }

        public void Dispose()
        {
            DisposeMonitors();
        }
    }
}
