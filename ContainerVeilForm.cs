using System;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

namespace DesktopContainer
{
    public sealed class ContainerVeilForm : Form
    {
        private const double FadeOutDurationMs = 180.0;
        private const double FadeInDurationMs = 240.0;

        private readonly ContainerModel _model;
        private readonly Timer _animTimer;
        private DesktopManager _lastDesktop;

        private bool _hiddenByHover;
        private double _opacityFactor = 1.0;
        private double _animStartFactor = 1.0;
        private double _animTargetFactor = 1.0;
        private long _animStartTimestamp;
        private double _animDurationMs = FadeOutDurationMs;

        private bool _windowShown;
        private int _lastRegionW = -1;
        private int _lastRegionH = -1;
        private byte _lastAppliedAlpha;
        private Rectangle _lastAppliedBounds;
        private IconMetrics _metrics = new IconMetrics { CellWidth = 86, CellHeight = 96, AnchorOffsetX = 18, AnchorOffsetY = 4 };
        private int _iconPadding = 12;
        private bool _autoExpand;
        private byte _overlayAlpha = 153;
        private WallpaperProvider _wallpaper;
        private ContainerTheme _theme = ContainerTheme.Default;

        public ContainerModel Model { get { return _model; } }
        public Action<byte> EffectiveAlphaChanged;

        public byte EffectiveAlpha
        {
            get
            {
                byte baseAlpha = GetConfiguredVeilAlpha();
                int scaled = (int)Math.Round(baseAlpha * _opacityFactor);
                if (scaled < 0) scaled = 0;
                if (scaled > 255) scaled = 255;
                return (byte)scaled;
            }
        }

        public double CurrentOpacityFactor
        {
            get { return _opacityFactor; }
        }

        public bool IsAnimating
        {
            get { return _animTimer != null && _animTimer.Enabled; }
        }

        public bool IsEffectivelyVisible
        {
            get { return EffectiveAlpha > 0; }
        }

        public ContainerVeilForm(ContainerModel model)
        {
            _model = model;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw,
                true);
            DoubleBuffered = true;

            _animTimer = new Timer();
            _animTimer.Interval = 15; // ~60 FPS DWM alpha transition
            _animTimer.Tick += OnAnimTimerTick;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _animTimer != null)
            {
                _animTimer.Stop();
                _animTimer.Dispose();
            }
            base.Dispose(disposing);
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= Win32.WS_EX_LAYERED | Win32.WS_EX_TRANSPARENT | Win32.WS_EX_TOOLWINDOW | Win32.WS_EX_NOACTIVATE;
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
            if (m.Msg == Win32.WM_NCHITTEST)
            {
                m.Result = new IntPtr(Win32.HTTRANSPARENT);
                return;
            }
            base.WndProc(ref m);
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (_wallpaper != null && _wallpaper.HasContent)
            {
                Rectangle vb = GetCurrentVeilBounds();
                _wallpaper.PaintRegion(e.Graphics, vb);
                return;
            }

            ContainerTheme activeTheme = _theme ?? ContainerTheme.Default;
            Color raw = Color.FromArgb(activeTheme.BackgroundArgb);
            e.Graphics.Clear(Color.FromArgb(255, raw.R, raw.G, raw.B));
        }

        public void SetWallpaperProvider(WallpaperProvider wallpaper)
        {
            _wallpaper = wallpaper;
        }

        public void SetTheme(ContainerTheme theme)
        {
            _theme = theme ?? ContainerTheme.Default;
        }

        public void SetLayoutParams(IconMetrics metrics, int iconPadding, bool autoExpand)
        {
            _metrics = metrics;
            _iconPadding = iconPadding;
            _autoExpand = autoExpand;
        }

        public void SetOverlayAlpha(byte overlayAlpha)
        {
            _overlayAlpha = overlayAlpha;
        }

        public Rectangle GetCurrentVeilBounds()
        {
            return ContainerLayout.GetVeilBounds(_model, _metrics, _iconPadding, _autoExpand);
        }

        public void AttachToDesktop(DesktopManager desktop)
        {
            _lastDesktop = desktop;
            if (!IsHandleCreated) CreateHandle();

            Rectangle vb = GetCurrentVeilBounds();
            byte alpha = EffectiveAlpha;
            _lastAppliedAlpha = alpha;
            _lastAppliedBounds = vb;
            bool vis = alpha > 0;
            _windowShown = vis;

            if (desktop != null)
            {
                desktop.AttachVeilWindow(Handle, vb, alpha, vis);
            }
            else
            {
                Win32.SetLayeredWindowAttributes(Handle, 0, alpha, Win32.LWA_ALPHA);
            }

            ApplyVeilRegion(vb.Width, vb.Height);
            if (vis)
            {
                Invalidate();
                Update();
            }
            NotifyEffectiveAlphaChanged(alpha);
        }

        public void SetHiddenByHover(bool hidden, DesktopManager desktop)
        {
            SetHiddenByHover(hidden, desktop, true);
        }

        public void SetHiddenByHover(bool hidden, DesktopManager desktop, bool animate)
        {
            _lastDesktop = desktop;
            if (_hiddenByHover == hidden) return;
            _hiddenByHover = hidden;

            double target = hidden ? 0.0 : 1.0;

            if (!animate || GetConfiguredVeilAlpha() == 0 || !IsHandleCreated)
            {
                _animTimer.Stop();
                _opacityFactor = target;
                _animStartFactor = target;
                _animTargetFactor = target;
                UpdateVisual(desktop);
                return;
            }

            // If fading in from completely hidden, prime alpha to 1 before showing window to avoid a 1-frame full-alpha flash
            if (!hidden && !_windowShown)
            {
                Rectangle vb = GetCurrentVeilBounds();
                ApplyVeilRegion(vb.Width, vb.Height);
                _lastAppliedAlpha = 1;
                Win32.SetLayeredWindowAttributes(Handle, 0, 1, Win32.LWA_ALPHA);
                ShowOrPositionWindow(desktop, vb, true);
                Invalidate();
                Update();
            }

            _animStartFactor = _opacityFactor;
            _animTargetFactor = target;
            _animDurationMs = hidden ? FadeOutDurationMs : FadeInDurationMs;
            _animStartTimestamp = Stopwatch.GetTimestamp();

            if (!_animTimer.Enabled)
            {
                _animTimer.Start();
            }
        }

        private void OnAnimTimerTick(object sender, EventArgs e)
        {
            double elapsedMs = (Stopwatch.GetTimestamp() - _animStartTimestamp) * 1000.0 / Stopwatch.Frequency;
            double progress = _animDurationMs > 0.0 ? (elapsedMs / _animDurationMs) : 1.0;
            ApplyAnimationProgress(progress, _lastDesktop);
        }

        public void ApplyAnimationProgress(double progress, DesktopManager desktop)
        {
            if (progress >= 1.0)
            {
                _animTimer.Stop();
                _opacityFactor = _animTargetFactor;
            }
            else
            {
                if (progress < 0.0) progress = 0.0;
                // Hermite smoothstep easing: 3t^2 - 2t^3
                double eased = progress * progress * (3.0 - 2.0 * progress);
                _opacityFactor = _animStartFactor + (_animTargetFactor - _animStartFactor) * eased;
            }

            ApplyAnimatedAlphaOnly(desktop);
            NotifyEffectiveAlphaChanged(EffectiveAlpha);
        }

        private void ApplyAnimatedAlphaOnly(DesktopManager desktop)
        {
            if (!IsHandleCreated) return;

            byte alpha = EffectiveAlpha;
            if (alpha == 0)
            {
                if (_windowShown)
                {
                    Rectangle vb = GetCurrentVeilBounds();
                    ShowOrPositionWindow(desktop, vb, false);
                }
                _lastAppliedAlpha = 0;
                return;
            }

            if (!_windowShown)
            {
                Rectangle vb = GetCurrentVeilBounds();
                ApplyVeilRegion(vb.Width, vb.Height);
                _lastAppliedAlpha = alpha;
                Win32.SetLayeredWindowAttributes(Handle, 0, alpha, Win32.LWA_ALPHA);
                ShowOrPositionWindow(desktop, vb, true);
                Invalidate();
                Update();
                return;
            }

            if (alpha != _lastAppliedAlpha)
            {
                _lastAppliedAlpha = alpha;
                Win32.SetLayeredWindowAttributes(Handle, 0, alpha, Win32.LWA_ALPHA);
            }
        }

        public void UpdateVisual(DesktopManager desktop)
        {
            _lastDesktop = desktop;
            if (!IsHandleCreated) CreateHandle();

            Rectangle vb = GetCurrentVeilBounds();
            byte alpha = EffectiveAlpha;
            bool vis = alpha > 0;

            if (alpha != _lastAppliedAlpha)
            {
                _lastAppliedAlpha = alpha;
                Win32.SetLayeredWindowAttributes(Handle, 0, alpha, Win32.LWA_ALPHA);
            }

            bool boundsChanged = (vb != _lastAppliedBounds);
            bool visChanged = (vis != _windowShown);
            if (boundsChanged || visChanged)
            {
                ShowOrPositionWindow(desktop, vb, vis);
            }

            ApplyVeilRegion(vb.Width, vb.Height);
            if (vis)
            {
                Invalidate();
                Update();
            }
            NotifyEffectiveAlphaChanged(alpha);
        }

        private void NotifyEffectiveAlphaChanged(byte alpha)
        {
            if (EffectiveAlphaChanged != null)
            {
                EffectiveAlphaChanged(alpha);
            }
        }

        private void ShowOrPositionWindow(DesktopManager desktop, Rectangle vb, bool vis)
        {
            _windowShown = vis;
            _lastAppliedBounds = vb;
            if (desktop != null)
            {
                desktop.PositionVeilWindow(Handle, vb, vis);
            }
            else
            {
                Bounds = vb;
                Visible = vis;
            }
        }

        private byte GetConfiguredVeilAlpha()
        {
            return _overlayAlpha;
        }

        private void ApplyVeilRegion(int w, int h)
        {
            if (w == _lastRegionW && h == _lastRegionH) return;
            _lastRegionW = w;
            _lastRegionH = h;

            IntPtr hrgnRound = Win32.CreateRoundRectRgn(0, 0, w + 1, h + 1, 14, 14);
            if (hrgnRound != IntPtr.Zero)
            {
                IntPtr hrgnTopSquare = Win32.CreateRectRgn(0, 0, w + 1, Math.Min(10, h));
                if (hrgnTopSquare != IntPtr.Zero)
                {
                    Win32.CombineRgn(hrgnRound, hrgnRound, hrgnTopSquare, Win32.RGN_OR);
                    Win32.DeleteObject(hrgnTopSquare);
                }
                Win32.SetWindowRgn(Handle, hrgnRound, true);
            }
        }
    }
}
