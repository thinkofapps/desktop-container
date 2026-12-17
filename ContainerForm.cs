using System;
using System.Drawing;
using System.Windows.Forms;

namespace DesktopContainer
{
    public sealed class ContainerForm : Form
    {
        private readonly ContainerModel _model;
        private HitZone _hoverZone = HitZone.None;
        private bool _isDraggingOrResizing;
        private bool _activeMouseCapture;
        private int _lastRegionWidth = -1;
        private int _lastRegionHeight = -1;
        private int _lastCutoutW = -1;
        private int _lastCutoutH = -1;
        private byte _lastAlpha = 255;
        private bool _alphaInitialized;
        private byte _effectiveOverlayAlpha = 153;
        private IconMetrics _metrics = new IconMetrics { CellWidth = 86, CellHeight = 96, AnchorOffsetX = 14, AnchorOffsetY = 4 };
        private int _iconPadding = 12;
        private bool _autoExpand;
        private bool _lockLayout;
        private WallpaperProvider _wallpaper;
        private ContainerTheme _theme = ContainerTheme.Default;

        public ContainerModel Model { get { return _model; } }
        public bool LockLayout { get { return _lockLayout; } set { _lockLayout = value; } }
        public byte EffectiveOverlayAlpha { get { return _effectiveOverlayAlpha; } }
        public byte EffectiveFrameAlpha { get { return GetFrameAlpha(); } }

        public Action<ContainerForm> MouseDownOccurred;
        public Action<ContainerForm> FallbackClicked;
        public Action<ContainerForm, Point> MenuRequested;
        public Action<ContainerForm> RenameRequested;
        public Action<ContainerForm, HitZone, Point> InteractionStarted;
        public Action<ContainerForm, Point> InteractionMoved;
        public Action<ContainerForm, Point> InteractionEnded;
        public Action<ContainerForm> InteractionCancelled;
        public Action<ContainerForm, int> WheelScrolled;

        public ContainerForm(ContainerModel model)
        {
            _model = model;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            Bounds = model.Bounds;
            SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw |
                ControlStyles.StandardClick |
                ControlStyles.StandardDoubleClick,
                true);
            DoubleBuffered = true;
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= Win32.WS_EX_LAYERED | Win32.WS_EX_TOOLWINDOW | Win32.WS_EX_NOACTIVATE;
                return cp;
            }
        }

        protected override bool ShowWithoutActivation
        {
            get { return true; }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Win32.WM_MOUSEACTIVATE)
            {
                m.Result = new IntPtr(Win32.MA_NOACTIVATE);
                return;
            }
            base.WndProc(ref m);
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            int w = Math.Max(ContainerLayout.MinContainerWidth, _model.Width);
            int h = Math.Max(ContainerLayout.MinContainerHeight, _model.Height);
            ContainerRenderer.DrawContainer(e.Graphics, w, h, _model, _hoverZone, _isDraggingOrResizing, true, _metrics, _iconPadding, _autoExpand, _wallpaper, _theme);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            Point screenPt = Cursor.Position;

            if (_activeMouseCapture)
            {
                if (InteractionMoved != null) InteractionMoved(this, screenPt);
                return;
            }

            HitZone zone = ContainerLayout.HitTestContainer(_model, screenPt, _lockLayout, _metrics, _iconPadding, _autoExpand);
            UpdateCursorForZone(zone);
            SetHoverZone(zone, null);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (!_activeMouseCapture)
            {
                SetHoverZone(HitZone.None, null);
                Cursor = Cursors.Default;
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (MouseDownOccurred != null) MouseDownOccurred(this);
            Point screenPt = Cursor.Position;

            if (_activeMouseCapture && e.Button == MouseButtons.Right)
            {
                _activeMouseCapture = false;
                Capture = false;
                if (InteractionCancelled != null) InteractionCancelled(this);
                return;
            }

            if (e.Button == MouseButtons.Left)
            {
                HitZone zone = ContainerLayout.HitTestContainer(_model, screenPt, _lockLayout, _metrics, _iconPadding, _autoExpand);
                if (zone == HitZone.FallbackButton)
                {
                    if (FallbackClicked != null) FallbackClicked(this);
                    return;
                }
                if (zone == HitZone.MenuButton)
                {
                    if (MenuRequested != null) MenuRequested(this, screenPt);
                    return;
                }
                if (zone == HitZone.TitleBar && e.Clicks >= 2)
                {
                    if (RenameRequested != null) RenameRequested(this);
                    return;
                }
                if (zone == HitZone.TitleBar || zone == HitZone.ScrollBar || IsResizeZone(zone))
                {
                    if (!_lockLayout || zone == HitZone.ScrollBar)
                    {
                        _activeMouseCapture = true;
                        Capture = true;
                        if (InteractionStarted != null) InteractionStarted(this, zone, screenPt);
                    }
                }
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            Point screenPt = Cursor.Position;

            if (_activeMouseCapture && e.Button == MouseButtons.Left)
            {
                _activeMouseCapture = false;
                Capture = false;
                if (InteractionEnded != null) InteractionEnded(this, screenPt);
                return;
            }

            if (!_activeMouseCapture && e.Button == MouseButtons.Right)
            {
                HitZone zone = ContainerLayout.HitTestContainer(_model, screenPt, _lockLayout, _metrics, _iconPadding, _autoExpand);
                if (zone == HitZone.TitleBar || zone == HitZone.FallbackButton || zone == HitZone.MenuButton)
                {
                    if (MenuRequested != null) MenuRequested(this, screenPt);
                }
            }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (e.Delta != 0 && (Control.ModifierKeys & Keys.Control) == 0)
            {
                if (WheelScrolled != null) WheelScrolled(this, e.Delta);
            }
        }

        private void UpdateCursorForZone(HitZone zone)
        {
            switch (zone)
            {
                case HitZone.ResizeTopLeft:
                case HitZone.ResizeBottomRight:
                    Cursor = Cursors.SizeNWSE;
                    break;
                case HitZone.ResizeTopRight:
                case HitZone.ResizeBottomLeft:
                    Cursor = Cursors.SizeNESW;
                    break;
                case HitZone.ResizeLeft:
                case HitZone.ResizeRight:
                    Cursor = Cursors.SizeWE;
                    break;
                case HitZone.ResizeTop:
                case HitZone.ResizeBottom:
                    Cursor = Cursors.SizeNS;
                    break;
                case HitZone.FallbackButton:
                case HitZone.MenuButton:
                case HitZone.ScrollBar:
                    Cursor = Cursors.Hand;
                    break;
                case HitZone.TitleBar:
                    Cursor = _lockLayout ? Cursors.Default : Cursors.SizeAll;
                    break;
                default:
                    Cursor = Cursors.Default;
                    break;
            }
        }

        private static bool IsResizeZone(HitZone zone)
        {
            return zone >= HitZone.ResizeLeft && zone <= HitZone.ResizeBottomRight;
        }

        public void SetWallpaperProvider(WallpaperProvider wallpaper)
        {
            _wallpaper = wallpaper;
        }

        public void SetTheme(ContainerTheme theme)
        {
            _theme = theme ?? ContainerTheme.Default;
        }

        public void SetEffectiveOverlayAlpha(byte effectiveOverlayAlpha)
        {
            _effectiveOverlayAlpha = effectiveOverlayAlpha;
            if (IsHandleCreated)
            {
                byte alpha = GetFrameAlpha();
                if (!_alphaInitialized || alpha != _lastAlpha)
                {
                    _lastAlpha = alpha;
                    _alphaInitialized = true;
                    Win32.SetLayeredWindowAttributes(Handle, 0, alpha, Win32.LWA_ALPHA);
                }
            }
        }

        public void SetLayoutParams(IconMetrics metrics, int iconPadding, bool autoExpand)
        {
            _metrics = metrics;
            _iconPadding = iconPadding;
            _autoExpand = autoExpand;
        }

        public void AttachToDesktop(DesktopManager desktop)
        {
            if (!IsHandleCreated) CreateHandle();
            byte alpha = GetFrameAlpha();
            _lastAlpha = alpha;
            _alphaInitialized = true;
            if (desktop != null)
            {
                desktop.AttachContainerWindow(Handle, _model.Bounds, alpha);
            }
            else
            {
                Win32.SetLayeredWindowAttributes(Handle, 0, alpha, Win32.LWA_ALPHA);
            }
            ApplyHollowFrameRegion();
            Invalidate();
            Update();
        }

        public void SetHoverZone(HitZone zone, DesktopManager desktop)
        {
            if (_hoverZone == zone) return;
            _hoverZone = zone;
            Invalidate();
            Update();
        }

        public void SetDragging(bool dragging, DesktopManager desktop)
        {
            if (_isDraggingOrResizing == dragging) return;
            _isDraggingOrResizing = dragging;
            Invalidate();
            Update();
        }

        public void UpdateVisual(DesktopManager desktop)
        {
            if (!IsHandleCreated) CreateHandle();

            if (desktop != null)
            {
                desktop.PositionContainerWindow(Handle, _model.Bounds);
            }
            else
            {
                Bounds = _model.Bounds;
            }

            byte alpha = GetFrameAlpha();
            if (!_alphaInitialized || alpha != _lastAlpha)
            {
                _lastAlpha = alpha;
                _alphaInitialized = true;
                Win32.SetLayeredWindowAttributes(Handle, 0, alpha, Win32.LWA_ALPHA);
            }

            ApplyHollowFrameRegion();
            Invalidate();
            Update();
        }

        private byte GetFrameAlpha()
        {
            ContainerTheme activeTheme = _theme ?? ContainerTheme.Default;
            int baseAlpha = Color.FromArgb(activeTheme.TitleBarArgb).A;
            if (baseAlpha < 225) baseAlpha = 225;
            if (baseAlpha > 248) baseAlpha = 248;

            int scaled = (int)Math.Round(baseAlpha * (255 - _effectiveOverlayAlpha) / 255.0);
            if (scaled < 0) scaled = 0;
            if (scaled > 255) scaled = 255;
            return (byte)scaled;
        }

        private void ApplyHollowFrameRegion()
        {
            int w = Math.Max(ContainerLayout.MinContainerWidth, _model.Width);
            int h = Math.Max(ContainerLayout.MinContainerHeight, _model.Height);
            Rectangle veilScreen = ContainerLayout.GetVeilBounds(_model, _metrics, _iconPadding, _autoExpand);
            int cutX = veilScreen.X - _model.X;
            int cutY = veilScreen.Y - _model.Y;
            int cutW = veilScreen.Width;
            int cutH = veilScreen.Height;

            if (w == _lastRegionWidth && h == _lastRegionHeight && cutW == _lastCutoutW && cutH == _lastCutoutH)
            {
                return;
            }

            _lastRegionWidth = w;
            _lastRegionHeight = h;
            _lastCutoutW = cutW;
            _lastCutoutH = cutH;

            IntPtr hrgnOuter = Win32.CreateRoundRectRgn(0, 0, w + 1, h + 1, 18, 18);
            if (hrgnOuter != IntPtr.Zero)
            {
                IntPtr hrgnCutout = Win32.CreateRoundRectRgn(cutX, cutY, cutX + cutW + 1, cutY + cutH + 1, 14, 14);
                if (hrgnCutout != IntPtr.Zero)
                {
                    IntPtr hrgnTopSquare = Win32.CreateRectRgn(cutX, cutY, cutX + cutW + 1, cutY + Math.Min(10, cutH));
                    if (hrgnTopSquare != IntPtr.Zero)
                    {
                        Win32.CombineRgn(hrgnCutout, hrgnCutout, hrgnTopSquare, Win32.RGN_OR);
                        Win32.DeleteObject(hrgnTopSquare);
                    }
                    Win32.CombineRgn(hrgnOuter, hrgnOuter, hrgnCutout, Win32.RGN_DIFF);
                    Win32.DeleteObject(hrgnCutout);
                }

                Win32.SetWindowRgn(Handle, hrgnOuter, true);
            }
        }
    }
}
