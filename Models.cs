using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.Serialization;

namespace DesktopContainer
{
    [DataContract]
    public class SavedPoint
    {
        [DataMember(Order = 1)]
        public int X { get; set; }

        [DataMember(Order = 2)]
        public int Y { get; set; }

        public SavedPoint() { }

        public SavedPoint(int x, int y)
        {
            X = x;
            Y = y;
        }
    }

    [DataContract]
    public class ContainerModel
    {
        [DataMember(Order = 1)]
        public string Id { get; set; }

        [DataMember(Order = 2)]
        public string Title { get; set; }

        [DataMember(Order = 3)]
        public int X { get; set; }

        [DataMember(Order = 4)]
        public int Y { get; set; }

        [DataMember(Order = 5)]
        public int Width { get; set; }

        [DataMember(Order = 6)]
        public int Height { get; set; }

        [DataMember(Order = 7)]
        public bool IsFallback { get; set; }

        [DataMember(Order = 8)]
        public List<string> Icons { get; set; }

        [DataMember(Order = 9)]
        public int ScrollRow { get; set; }

        public ContainerModel()
        {
            ApplyContainerDefaults();
        }

        [OnDeserializing]
        private void OnContainerDeserializing(StreamingContext context)
        {
            ApplyContainerDefaults();
        }

        private void ApplyContainerDefaults()
        {
            Id = Guid.NewGuid().ToString("N");
            Title = "New Container";
            Width = 320;
            Height = 240;
            Icons = new List<string>();
        }

        public Rectangle Bounds
        {
            get { return new Rectangle(X, Y, Width, Height); }
        }
    }

    [DataContract]
    public class AppConfig
    {
        [DataMember(Order = 1)]
        public int Version { get; set; }

        [DataMember(Order = 2)]
        public bool LockLayout { get; set; }

        [DataMember(Order = 3)]
        public bool AutoDisableSnapToGrid { get; set; }

        [DataMember(Order = 4)]
        public int IconPadding { get; set; }

        [DataMember(Order = 5)]
        public List<ContainerModel> Containers { get; set; }

        [DataMember(Order = 6)]
        public Dictionary<string, SavedPoint> KnownIcons { get; set; }

        [DataMember(Order = 7)]
        public bool AutoExpandContainers { get; set; }

        [DataMember(Order = 8)]
        public bool SnapContainers { get; set; }

        [DataMember(Order = 9)]
        public int SnapDistance { get; set; }

        [DataMember(Order = 10)]
        public bool HideVeilOnHover { get; set; }

        [DataMember(Order = 11)]
        public int OverlayAlpha { get; set; }

        [DataMember(Order = 12)]
        public int BackgroundArgb { get; set; }

        [DataMember(Order = 13)]
        public int BorderArgb { get; set; }

        [DataMember(Order = 14)]
        public int TitleBarArgb { get; set; }

        [DataMember(Order = 15)]
        public bool UseCustomTheme { get; set; }

        [DataMember(Order = 16)]
        public int CustomBackgroundArgb { get; set; }

        [DataMember(Order = 17)]
        public int CustomBorderArgb { get; set; }

        [DataMember(Order = 18)]
        public int CustomTitleBarArgb { get; set; }

        [DataMember(Order = 19)]
        public int DesktopIconSize { get; set; }

        [DataMember(Order = 20)]
        public bool StartOnWindowsLogin { get; set; }

        [DataMember(Order = 21)]
        public int IconSpacingPercent { get; set; }

        [DataMember(Order = 22)]
        public Dictionary<string, string> PreferredMonitorBySetup { get; set; }

        [DataMember(Order = 23)]
        public bool ResizeInIconSteps { get; set; }

        internal AppConfig SnapshotIconPositions(IList<DesktopIconState> icons)
        {
            AppConfig snapshot = (AppConfig)MemberwiseClone();
            snapshot.KnownIcons = new Dictionary<string, SavedPoint>(KnownIcons, StringComparer.OrdinalIgnoreCase);
            foreach (DesktopIconState icon in icons)
                snapshot.KnownIcons[icon.Key] = new SavedPoint(icon.X, icon.Y);
            return snapshot;
        }

        public AppConfig()
        {
            ApplyDefaults();
        }

        [OnDeserializing]
        private void OnDeserializing(StreamingContext context)
        {
            ApplyDefaults();
        }

        private void ApplyDefaults()
        {
            Version = 1;
            LockLayout = false;
            AutoDisableSnapToGrid = true;
            AutoExpandContainers = false;
            SnapContainers = true;
            SnapDistance = 10;
            HideVeilOnHover = true;
            OverlayAlpha = 153; // 60% default overlay opacity
            ContainerTheme defTheme = ContainerTheme.Default;
            BackgroundArgb = defTheme.BackgroundArgb;
            TitleBarArgb = defTheme.TitleBarArgb;
            BorderArgb = defTheme.BorderArgb;
            UseCustomTheme = false;
            CustomBackgroundArgb = defTheme.BackgroundArgb;
            CustomTitleBarArgb = defTheme.TitleBarArgb;
            CustomBorderArgb = defTheme.BorderArgb;
            DesktopIconSize = 0; // 0 = keep current Windows desktop icon size
            StartOnWindowsLogin = false;
            IconSpacingPercent = 100; // 100% = compact gap proportional to icon size
            IconPadding = 12;
            Containers = new List<ContainerModel>();
            KnownIcons = new Dictionary<string, SavedPoint>(StringComparer.OrdinalIgnoreCase);
            PreferredMonitorBySetup = new Dictionary<string, string>();
        }

        public ContainerTheme GetTheme()
        {
            if (UseCustomTheme)
            {
                return new ContainerTheme(ContainerTheme.CustomThemeName, BackgroundArgb, TitleBarArgb, BorderArgb);
            }
            ContainerTheme match = ContainerTheme.FindMatchingPreset(BackgroundArgb, TitleBarArgb, BorderArgb);
            if (match != null) return match;
            return new ContainerTheme(ContainerTheme.CustomThemeName, BackgroundArgb, TitleBarArgb, BorderArgb);
        }
    }

    public class DesktopIconState
    {
        public int Index { get; set; }
        public string Key { get; set; }
        public string Label { get; set; }
        internal string ShellParsingName { get; set; }
        public int X { get; set; }
        public int Y { get; set; }
        public Rectangle Bounds { get; set; }
        public bool IsSelected { get; set; }
        public bool HasSelectionState { get; set; }

        public Point Center
        {
            get
            {
                if (Bounds.Width > 0 && Bounds.Height > 0)
                {
                    return new Point(Bounds.Left + Bounds.Width / 2, Bounds.Top + Bounds.Height / 2);
                }
                return new Point(X + 32, Y + 32);
            }
        }
    }

    public struct IconMetrics
    {
        public int CellWidth;
        public int CellHeight;
        public int AnchorOffsetX;
        public int AnchorOffsetY;
        public int LogicalIconSize;
        public int PhysicalIconSize;
        public int ListViewInsetX;
        public int ListViewInsetY;
    }

    public enum HitZone
    {
        None = 0,
        Body = 1,
        TitleBar = 2,
        FallbackButton = 3,
        MenuButton = 4,
        ResizeLeft = 5,
        ResizeRight = 6,
        ResizeTop = 7,
        ResizeBottom = 8,
        ResizeTopLeft = 9,
        ResizeTopRight = 10,
        ResizeBottomLeft = 11,
        ResizeBottomRight = 12,
        ScrollBar = 13
    }

    public struct ContainerGridInfo
    {
        public int Columns;
        public int VisibleRows;
        public int TotalRows;
        public int ClampedScrollRow;
        public int MaxScrollRow;
        public bool HasOverflow { get { return TotalRows > VisibleRows; } }
    }
}
