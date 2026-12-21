using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.Serialization;
using System.Security;
using System.Windows.Forms;
using System.Xml;

namespace DesktopContainer
{
    public sealed class ContainerCoordinator : ApplicationContext
    {
        private readonly string _configPath;
        private readonly Action<string> _showConfigWarning;
        private AppConfig _config;
        private readonly DesktopManager _desktop = new DesktopManager();
        private readonly WallpaperProvider _wallpaper = new WallpaperProvider();
        private IconSyncTracker _syncTracker = new IconSyncTracker();
        private readonly List<ContainerForm> _forms = new List<ContainerForm>();
        private readonly List<ContainerVeilForm> _veils = new List<ContainerVeilForm>();
        private readonly HashSet<IntPtr> _containerHandles = new HashSet<IntPtr>();
        private List<DesktopMonitor> _monitors;
        private bool _displayChangePending;

        private readonly Dictionary<string, int> _cachedKeyToIndex = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private IList<DesktopIconState> _cachedIcons;
        private IconMetrics _lastMetrics;
        private int _baselineDesktopIconSize = 48;
        private bool _capturedBaselineIconSize;

        private readonly EnvironmentMessageWindow _msgWindow;
        private readonly PopupMenuOwnerForm _menuOwnerForm;
        private readonly Timer _hoverTimer;
        private readonly Timer _syncTimer;
        private readonly Timer _postDropTimer;
        private readonly Timer _iconResizeSettleTimer;
        private readonly NotifyIcon _trayIcon;
        private readonly Icon _trayIconBitmap;

        // Active container drag/resize state
        private bool _isDragging;
        private int _dragContainerIndex = -1;
        private HitZone _dragZone = HitZone.None;
        private Point _dragStartMouse;
        private Rectangle _dragStartBounds;
        private int _lastDragIconSyncTick;
        private bool _wasLeftMouseDown;
        private MouseButtons _prevMouseButtons;
        private Point _lastIdleCursorPt;
        private bool _hasLastIdleCursorPt;
        private Point _mouseDragDownPt;
        private Point _recentUserDropScreenPt;
        private int _recentUserDropUntilTick;
        private bool _hasRecentUserDrop;
        private DesktopIconState _previewIcon;
        private Point _previewStart;
        private bool _previewDragConfirmed;
        private DropMarkerForm _dropMarker;

        private int _wallpaperPollCounter;
        private bool _notifiedOffscreenFallback;
        private bool _notifiedIncompleteDesktopRead;
        private bool _needsIconBaseline;
        private bool _iconConfigChangedOnRead;
        private bool _isContextMenuOpen;
        private ContextMenuStrip _activeContextMenu;
        private int _activeMenuContainerIdx = -1;
        private int _dismissedContainerIdxOnMouseDown = -1;
        private SettingsDialog _activeSettingsDialog;
        private AboutDialog _activeAboutDialog;
        private bool _hasForceRepositionWindow;
        private int _forceRepositionUntilTick;
        private bool _disposed;

        internal ContextMenuStrip TrayContextMenu
        {
            get { return _trayIcon != null ? _trayIcon.ContextMenuStrip : null; }
        }

        private sealed class PopupMenuOwnerForm : Form
        {
            public PopupMenuOwnerForm()
            {
                FormBorderStyle = FormBorderStyle.None;
                ShowInTaskbar = false;
                StartPosition = FormStartPosition.Manual;
                Bounds = new Rectangle(-32000, -32000, 1, 1);
                Opacity = 0.0;
            }

            protected override CreateParams CreateParams
            {
                get
                {
                    CreateParams cp = base.CreateParams;
                    cp.ExStyle |= Win32.WS_EX_TOOLWINDOW;
                    return cp;
                }
            }
        }

        private sealed class DropMarkerForm : Form
        {
            public DropMarkerForm()
            {
                FormBorderStyle = FormBorderStyle.None;
                ShowInTaskbar = false;
                StartPosition = FormStartPosition.Manual;
                TopMost = true;
                BackColor = Color.FromArgb(32, 32, 36);
                Opacity = 0.97;
            }

            protected override bool ShowWithoutActivation { get { return true; } }

            protected override CreateParams CreateParams
            {
                get
                {
                    CreateParams cp = base.CreateParams;
                    cp.ExStyle |= Win32.WS_EX_LAYERED | Win32.WS_EX_TRANSPARENT | Win32.WS_EX_TOOLWINDOW | Win32.WS_EX_NOACTIVATE;
                    return cp;
                }
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                e.Graphics.FillRectangle(Brushes.White, 1, 1, Math.Max(1, ClientSize.Width - 2), Math.Max(1, ClientSize.Height - 2));
            }
        }

        private sealed class EnvironmentMessageWindow : NativeWindow
        {
            private readonly ContainerCoordinator _owner;

            public EnvironmentMessageWindow(ContainerCoordinator owner)
            {
                _owner = owner;
                CreateParams cp = new CreateParams();
                cp.Caption = "DesktopContainerEnvMsg";
                CreateHandle(cp);
            }

            protected override void WndProc(ref Message m)
            {
                if (m.Msg == Win32.WM_SETTINGCHANGE || m.Msg == Win32.WM_DISPLAYCHANGE)
                {
                    if (m.Msg == Win32.WM_DISPLAYCHANGE)
                    {
                        _owner._displayChangePending = true;
                    }
                    else
                    {
                        _owner.OnDesktopSettingsChanged();
                    }
                }
                base.WndProc(ref m);
            }
        }

        public ContainerCoordinator(string configPath)
            : this(configPath, delegate(string warning)
            {
                MessageBox.Show(warning, "Desktop Container", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            })
        {
        }

        internal ContainerCoordinator(string configPath, Action<string> showConfigWarning)
        {
            _configPath = string.IsNullOrEmpty(configPath) ? ConfigStore.GetDefaultConfigPath() : configPath;
            _showConfigWarning = showConfigWarning;
            string configWarning;
            _config = ConfigStore.Load(_configPath, out configWarning);
            if (configWarning != null) _showConfigWarning(configWarning);
            _needsIconBaseline = _config.KnownIcons.Count == 0;
            _monitors = DesktopMonitor.ReadActive();

            _msgWindow = new EnvironmentMessageWindow(this);
            _menuOwnerForm = new PopupMenuOwnerForm();
            _menuOwnerForm.CreateControl();

            _trayIconBitmap = TrayIconFactory.CreateTrayIcon();
            _trayIcon = new NotifyIcon();
            _trayIcon.Icon = _trayIconBitmap;
            _trayIcon.Text = "Desktop Container (Portable)";
            _trayIcon.ContextMenuStrip = BuildTrayMenu();
            _trayIcon.MouseUp += OnTrayMouseUp;
            _trayIcon.Visible = true;

            InitializeDesktopAndContainers();

            _hoverTimer = new Timer();
            _hoverTimer.Interval = 30;
            _hoverTimer.Tick += OnHoverTimerTick;
            _hoverTimer.Start();

            _syncTimer = new Timer();
            _syncTimer.Interval = 350;
            _syncTimer.Tick += OnSyncTimerTick;
            _syncTimer.Start();

            _postDropTimer = new Timer();
            _postDropTimer.Interval = 140;
            _postDropTimer.Tick += OnPostDropTimerTick;

            _iconResizeSettleTimer = new Timer();
            _iconResizeSettleTimer.Interval = 140;
            _iconResizeSettleTimer.Tick += OnIconResizeSettleTimerTick;
        }

        private int GetEffectiveIconSizeForLayout()
        {
            if (_lastMetrics.LogicalIconSize > 0) return _lastMetrics.LogicalIconSize;
            return _config.DesktopIconSize > 0 ? _config.DesktopIconSize : _baselineDesktopIconSize;
        }

        private int GetEffectivePadding()
        {
            return ContainerLayout.ComputeEffectiveIconPadding(
                _config.IconPadding,
                GetEffectiveIconSizeForLayout(),
                _config.IconSpacingPercent);
        }

        private void TriggerImmediateAndSettledIconReposition()
        {
            _hasForceRepositionWindow = true;
            _forceRepositionUntilTick = unchecked(Environment.TickCount + 1200);
            RunSync(true);
            UpdateAllFormVisuals();
            _iconResizeSettleTimer.Stop();
            _iconResizeSettleTimer.Start();
        }

        private void OnIconResizeSettleTimerTick(object sender, EventArgs e)
        {
            _iconResizeSettleTimer.Stop();
            if (_disposed || !_desktop.IsAvailable) return;
            RunSync(true);
            UpdateAllFormVisuals();
        }

        private void InitializeDesktopAndContainers(bool restoreImportedLayout = false)
        {
            _wallpaper.RefreshIfChanged();
            _desktop.RefreshHandles();

            _lastMetrics = ContainerLayout.ComputeProportionalIconMetrics(_config.DesktopIconSize, 1.0, _config.IconSpacingPercent);
            if (_desktop.IsAvailable)
            {
                int liveSize;
                if (!_capturedBaselineIconSize && _desktop.TryGetDesktopIconSize(out liveSize))
                {
                    _baselineDesktopIconSize = liveSize;
                    _capturedBaselineIconSize = true;
                }
                if (_config.DesktopIconSize > 0)
                {
                    _desktop.SetDesktopIconSize(_config.DesktopIconSize, _config.AutoDisableSnapToGrid);
                }
                _desktop.EnsureDesktopArrangementMode(_config.AutoDisableSnapToGrid);
                List<DesktopIconState> initialIcons;
                if (TryReadDesktopIcons(out initialIcons) && restoreImportedLayout)
                {
                    foreach (DesktopIconState icon in initialIcons)
                    {
                        if (!_config.KnownIcons.ContainsKey(icon.Key))
                            _config.KnownIcons.Add(icon.Key, new SavedPoint(icon.X, icon.Y));
                    }
                    _iconConfigChangedOnRead = true;
                }
            }

            bool appliedMonitor = !restoreImportedLayout && ApplyPreferredMonitor(_monitors);
            if (appliedMonitor || ContainerLayout.SanitizeContainerPlacements(_config.Containers, ContainerLayout.GetDesktopAreasSafe()))
            {
                ConfigStore.Save(_configPath, _config);
            }

            RebuildContainerForms();

            if (_desktop.IsAvailable)
            {
                RunSync(true, !appliedMonitor);
                UpdateAllFormVisuals();
            }
        }

        private void RebuildContainerForms()
        {
            for (int i = 0; i < _veils.Count; i++)
            {
                if (_veils[i].IsHandleCreated)
                {
                    Win32.SetParent(_veils[i].Handle, IntPtr.Zero);
                }
                _veils[i].Close();
                _veils[i].Dispose();
            }
            _veils.Clear();

            for (int i = 0; i < _forms.Count; i++)
            {
                if (_forms[i].IsHandleCreated)
                {
                    Win32.SetParent(_forms[i].Handle, IntPtr.Zero);
                }
                _forms[i].Close();
                _forms[i].Dispose();
            }
            _forms.Clear();
            _containerHandles.Clear();

            ContainerTheme activeTheme = _config.GetTheme();
            int effectivePad = GetEffectivePadding();
            for (int i = 0; i < _config.Containers.Count; i++)
            {
                ContainerModel c = _config.Containers[i];
                ContainerForm f = new ContainerForm(c);
                f.LockLayout = _config.LockLayout;
                f.SetWallpaperProvider(_wallpaper);
                f.SetTheme(activeTheme);
                f.SetEffectiveOverlayAlpha((byte)_config.OverlayAlpha);
                f.SetLayoutParams(_lastMetrics, effectivePad, _config.AutoExpandContainers);
                WireFormEvents(f);
                f.CreateControl();
                f.AttachToDesktop(_desktop);
                f.UpdateVisual(_desktop);
                _forms.Add(f);
                _containerHandles.Add(f.Handle);

                ContainerVeilForm v = new ContainerVeilForm(c);
                v.SetWallpaperProvider(_wallpaper);
                v.SetTheme(activeTheme);
                v.SetOverlayAlpha((byte)_config.OverlayAlpha);
                v.SetLayoutParams(_lastMetrics, effectivePad, _config.AutoExpandContainers);
                ContainerForm pairedForm = f;
                v.EffectiveAlphaChanged = delegate(byte veilAlpha)
                {
                    pairedForm.SetEffectiveOverlayAlpha(veilAlpha);
                };
                v.CreateControl();
                v.AttachToDesktop(_desktop);
                v.UpdateVisual(_desktop);
                f.SetEffectiveOverlayAlpha(v.EffectiveAlpha);
                _veils.Add(v);
                _containerHandles.Add(v.Handle);
            }

            RefreshVeilHoverAtCurrentCursor();
            RestackAllContainers();
        }

        private void WireFormEvents(ContainerForm form)
        {
            form.MouseDownOccurred = delegate(ContainerForm sender)
            {
                _dismissedContainerIdxOnMouseDown = -1;
                if (_activeContextMenu != null && _activeContextMenu.Visible)
                {
                    int openIdx = _activeMenuContainerIdx;
                    if (TryDismissActiveMenuOnOutsideClick(Cursor.Position))
                    {
                        _dismissedContainerIdxOnMouseDown = openIdx;
                    }
                }
            };
            form.FallbackClicked = delegate(ContainerForm sender)
            {
                int idx = _forms.IndexOf(sender);
                if (idx >= 0) ToggleFallback(idx);
            };
            form.MenuRequested = delegate(ContainerForm sender, Point screenPt)
            {
                int idx = _forms.IndexOf(sender);
                int justDismissed = _dismissedContainerIdxOnMouseDown;
                _dismissedContainerIdxOnMouseDown = -1;
                if (idx >= 0 && idx != justDismissed)
                {
                    ShowContainerContextMenu(idx, screenPt);
                }
            };
            form.RenameRequested = delegate(ContainerForm sender)
            {
                int idx = _forms.IndexOf(sender);
                if (idx >= 0) RenameContainer(idx);
            };
            form.InteractionStarted = delegate(ContainerForm sender, HitZone zone, Point screenPt)
            {
                int idx = _forms.IndexOf(sender);
                if (idx >= 0) HandleStartDrag(idx, zone, screenPt);
            };
            form.InteractionMoved = delegate(ContainerForm sender, Point screenPt)
            {
                HandleUpdateDrag(screenPt);
            };
            form.InteractionEnded = delegate(ContainerForm sender, Point screenPt)
            {
                HandleEndDrag(screenPt);
            };
            form.InteractionCancelled = delegate(ContainerForm sender)
            {
                HandleCancelDrag();
            };
            form.WheelScrolled = delegate(ContainerForm sender, int delta)
            {
                int idx = _forms.IndexOf(sender);
                if (idx >= 0) HandleMouseWheelScroll(idx, delta);
            };
        }

        private void RestackAllContainers()
        {
            List<IntPtr> frameHandles = new List<IntPtr>(_forms.Count);
            for (int i = 0; i < _forms.Count; i++)
            {
                frameHandles.Add(_forms[i].Handle);
            }

            List<IntPtr> visibleVeilHandles = new List<IntPtr>(_veils.Count);
            for (int i = 0; i < _veils.Count; i++)
            {
                if (_veils[i].IsEffectivelyVisible)
                {
                    visibleVeilHandles.Add(_veils[i].Handle);
                }
            }

            _desktop.RestackDesktopLayers(frameHandles, visibleVeilHandles);
        }

        private void OnHoverTimerTick(object sender, EventArgs e)
        {
            if (_disposed) return;

            MouseButtons nowButtons = Control.MouseButtons;
            MouseButtons newlyPressed = nowButtons & ~_prevMouseButtons;
            _prevMouseButtons = nowButtons;

            if (newlyPressed != MouseButtons.None && _activeContextMenu != null && _activeContextMenu.Visible)
            {
                TryDismissActiveMenuOnOutsideClick(Cursor.Position);
            }

            bool leftDown = (nowButtons & MouseButtons.Left) != 0;
            Point curPt = Cursor.Position;
            if (!leftDown && !_wasLeftMouseDown)
            {
                _lastIdleCursorPt = curPt;
                _hasLastIdleCursorPt = true;
            }
            else if (!_wasLeftMouseDown && leftDown)
            {
                _mouseDragDownPt = _hasLastIdleCursorPt ? _lastIdleCursorPt : curPt;
                BeginDropPreview(_mouseDragDownPt);
                if (_previewIcon == null && curPt != _mouseDragDownPt) BeginDropPreview(curPt);
            }
            else if (_wasLeftMouseDown && !leftDown && !_isDragging && !_isContextMenuOpen)
            {
                RecordUserMouseRelease(curPt);
                _postDropTimer.Stop();
                _postDropTimer.Start();
            }
            _wasLeftMouseDown = leftDown;
            UpdateDropPreview(curPt, leftDown);

            if (!_isContextMenuOpen)
            {
                RefreshVeilHoverAtCurrentCursor();
            }
        }

        private void BeginDropPreview(Point cursor)
        {
            if (_isDragging || _isContextMenuOpen || _activeSettingsDialog != null || _cachedIcons == null ||
                !_desktop.IsAvailable || Win32.WindowFromPoint(new Win32.POINT(cursor.X, cursor.Y)) != _desktop.ListViewHandle)
                return;

            foreach (DesktopIconState icon in _cachedIcons)
            {
                if (icon.Bounds.Contains(cursor) && !ContainerLayout.IsParkedPosition(icon.X, icon.Y))
                {
                    _previewIcon = icon;
                    _previewStart = cursor;
                    return;
                }
            }
        }

        private void UpdateDropPreview(Point cursor, bool leftDown)
        {
            if (!leftDown || _isDragging || _isContextMenuOpen || _activeSettingsDialog != null ||
                _previewIcon == null || (_previewDragConfirmed && !_desktop.HasDesktopMouseCapture()))
            {
                _previewIcon = null;
                _previewDragConfirmed = false;
                SetDropMarker(Rectangle.Empty);
                return;
            }

            int dx = cursor.X - _previewStart.X;
            int dy = cursor.Y - _previewStart.Y;
            if (!_previewDragConfirmed)
            {
                Size drag = SystemInformation.DragSize;
                if (Math.Abs(dx) <= drag.Width / 2 && Math.Abs(dy) <= drag.Height / 2) return;
                if (!_desktop.HasDesktopMouseCapture()) return;
                if (!_desktop.IsOnlySelectedIcon(_previewIcon.Index))
                {
                    _previewIcon = null;
                    return;
                }
                _previewDragConfirmed = true;
            }

            Point originalCenter = _previewIcon.Center;
            ContainerModel target = ContainerLayout.FindContainerAtPoint(_config.Containers,
                new Point(originalCenter.X + dx, originalCenter.Y + dy));
            int pad = GetEffectivePadding();
            if (target == null || !ContainerLayout.GetVeilBounds(target, _lastMetrics, pad, _config.AutoExpandContainers).Contains(cursor) ||
                !_desktop.IsDesktopWindow(Win32.WindowFromPoint(new Win32.POINT(cursor.X, cursor.Y)), _containerHandles))
            {
                SetDropMarker(Rectangle.Empty);
                return;
            }

            // While Explorer is dragging, it has not yet written the icon's new position.
            Point projected = new Point(_previewIcon.X + dx, _previewIcon.Y + dy);
            SetDropMarker(ContainerLayout.ComputeDropMarker(target, projected, _previewIcon.Key,
                _lastMetrics, pad, _config.AutoExpandContainers));
        }

        private void SetDropMarker(Rectangle marker)
        {
            if (marker.Width <= 0 || marker.Height <= 0)
            {
                if (_dropMarker != null && _dropMarker.Visible) _dropMarker.Hide();
                return;
            }
            if (_dropMarker == null) _dropMarker = new DropMarkerForm();
            if (_dropMarker.Bounds != marker) _dropMarker.Bounds = marker;
            if (!_dropMarker.Visible) _dropMarker.Show();
        }

        private void RecordUserMouseRelease(Point releasePt)
        {
            if (Math.Abs(releasePt.X - _mouseDragDownPt.X) > 4 || Math.Abs(releasePt.Y - _mouseDragDownPt.Y) > 4)
            {
                _recentUserDropScreenPt = releasePt;
                _recentUserDropUntilTick = unchecked(Environment.TickCount + 1800);
                _hasRecentUserDrop = true;
            }
            _lastIdleCursorPt = releasePt;
            _hasLastIdleCursorPt = true;
        }

        private Point? GetActiveRecentUserDropPoint()
        {
            if (!_hasRecentUserDrop) return null;
            if (unchecked(_recentUserDropUntilTick - Environment.TickCount) > 0)
            {
                return _recentUserDropScreenPt;
            }
            _hasRecentUserDrop = false;
            return null;
        }

        public static bool IsPointInsideMenuTree(ToolStripDropDown menu, Point screenPt)
        {
            if (menu == null || !menu.Visible) return false;
            Rectangle paddedBounds = Rectangle.Inflate(menu.Bounds, 2, 2);
            if (paddedBounds.Contains(screenPt)) return true;

            for (int i = 0; i < menu.Items.Count; i++)
            {
                ToolStripDropDownItem ddItem = menu.Items[i] as ToolStripDropDownItem;
                if (ddItem != null && ddItem.HasDropDownItems && ddItem.DropDown != null && ddItem.DropDown.Visible)
                {
                    if (IsPointInsideMenuTree(ddItem.DropDown, screenPt))
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        internal bool TryDismissActiveMenuOnOutsideClick(Point screenPt)
        {
            ContextMenuStrip active = _activeContextMenu;
            if (active == null || !active.Visible) return false;
            if (IsPointInsideMenuTree(active, screenPt)) return false;

            active.Close(ToolStripDropDownCloseReason.AppClicked);
            if (_activeContextMenu == active)
            {
                _activeContextMenu = null;
                _activeMenuContainerIdx = -1;
                _isContextMenuOpen = false;
            }
            return true;
        }

        private void RefreshVeilHoverAtCurrentCursor()
        {
            Point pt = Cursor.Position;
            UpdateVeilHoverState(pt);
        }

        private void UpdateVeilHoverState(Point pt)
        {
            Win32.POINT wpt = new Win32.POINT(pt.X, pt.Y);
            IntPtr hwnd = Win32.WindowFromPoint(wpt);
            bool onDesktop = _desktop.IsDesktopWindow(hwnd, _containerHandles);

            for (int i = 0; i < _veils.Count && i < _config.Containers.Count; i++)
            {
                ContainerModel c = _config.Containers[i];
                bool hide;
                if (_isDragging && _dragContainerIndex == i)
                {
                    hide = _config.HideVeilOnHover;
                }
                else
                {
                    hide = _config.HideVeilOnHover && onDesktop && c.Bounds.Contains(pt);
                }
                _veils[i].SetHiddenByHover(hide, _desktop);
            }
        }

        private void HandleStartDrag(int containerIdx, HitZone zone, Point pt)
        {
            if (containerIdx < 0 || containerIdx >= _config.Containers.Count) return;
            ContainerModel c = _config.Containers[containerIdx];

            if (zone == HitZone.ScrollBar)
            {
                _isDragging = true;
                _dragContainerIndex = containerIdx;
                _dragZone = HitZone.ScrollBar;
                _dragStartMouse = pt;
                _dragStartBounds = c.Bounds;
                _lastDragIconSyncTick = Environment.TickCount;
                ApplyScrollFromPoint(containerIdx, pt);
                return;
            }

            if (_config.LockLayout) return;

            _isDragging = true;
            _dragContainerIndex = containerIdx;
            _dragZone = zone;
            _dragStartMouse = pt;
            _dragStartBounds = c.Bounds;
            _lastDragIconSyncTick = Environment.TickCount;

            if (containerIdx < _forms.Count)
            {
                _forms[containerIdx].SetDragging(true, _desktop);
            }
            RefreshVeilHoverAtCurrentCursor();
        }

        private void HandleUpdateDrag(Point pt)
        {
            if (!_isDragging || _dragContainerIndex < 0 || _dragContainerIndex >= _config.Containers.Count) return;

            if (_dragZone == HitZone.ScrollBar)
            {
                ApplyScrollFromPoint(_dragContainerIndex, pt);
                return;
            }

            int dx = pt.X - _dragStartMouse.X;
            int dy = pt.Y - _dragStartMouse.Y;
            ContainerModel c = _config.Containers[_dragContainerIndex];
            Rectangle oldBounds = c.Bounds;
            List<Rectangle> desktopAreas = ContainerLayout.GetDesktopAreasSafe();
            Rectangle resolved;

            int effectivePad = GetEffectivePadding();
            if (_dragZone == HitZone.TitleBar)
            {
                Rectangle rawDesired = new Rectangle(_dragStartBounds.X + dx, _dragStartBounds.Y + dy, _dragStartBounds.Width, _dragStartBounds.Height);
                resolved = ContainerLayout.ResolveMoveBounds(
                    oldBounds,
                    rawDesired,
                    _config.Containers,
                    c.Id,
                    desktopAreas,
                    _config.SnapContainers,
                    _config.SnapDistance);
            }
            else
            {
                resolved = ContainerLayout.ResolveResizeBounds(
                    oldBounds,
                    _dragStartBounds,
                    _dragZone,
                    dx,
                    dy,
                    c,
                    _config.Containers,
                    _lastMetrics,
                    effectivePad,
                    _config.AutoExpandContainers,
                    desktopAreas,
                    _config.SnapContainers,
                    _config.SnapDistance,
                    _config.ResizeInIconSteps);
            }

            if (resolved == oldBounds) return;

            c.X = resolved.X;
            c.Y = resolved.Y;
            c.Width = resolved.Width;
            c.Height = resolved.Height;

            if (_dragContainerIndex < _forms.Count)
            {
                _forms[_dragContainerIndex].SetLayoutParams(_lastMetrics, effectivePad, _config.AutoExpandContainers);
                _forms[_dragContainerIndex].UpdateVisual(_desktop);
            }
            if (_dragContainerIndex < _veils.Count)
            {
                _veils[_dragContainerIndex].SetOverlayAlpha((byte)_config.OverlayAlpha);
                _veils[_dragContainerIndex].SetLayoutParams(_lastMetrics, effectivePad, _config.AutoExpandContainers);
                _veils[_dragContainerIndex].UpdateVisual(_desktop);
            }

            int now = Environment.TickCount;
            if (unchecked(now - _lastDragIconSyncTick) >= 25)
            {
                _lastDragIconSyncTick = now;
                RepositionContainerIconsFast(c);
            }
        }

        private void HandleEndDrag(Point pt)
        {
            if (!_isDragging) return;
            HandleUpdateDrag(pt);

            int idx = _dragContainerIndex;
            _isDragging = false;
            _dragContainerIndex = -1;
            _dragZone = HitZone.None;

            if (idx >= 0 && idx < _forms.Count)
            {
                _forms[idx].SetDragging(false, _desktop);
                if (idx < _veils.Count) _veils[idx].UpdateVisual(_desktop);
                RefreshVeilHoverAtCurrentCursor();
                RestackAllContainers();
                RepositionContainerIconsOnly(_config.Containers[idx]);
                ConfigStore.Save(_configPath, _config);
                RefreshCachedIcons();
            }
        }

        private void HandleCancelDrag()
        {
            if (!_isDragging) return;
            int idx = _dragContainerIndex;
            _isDragging = false;
            _dragContainerIndex = -1;
            _dragZone = HitZone.None;

            if (idx >= 0 && idx < _config.Containers.Count)
            {
                ContainerModel c = _config.Containers[idx];
                c.X = _dragStartBounds.X;
                c.Y = _dragStartBounds.Y;
                c.Width = _dragStartBounds.Width;
                c.Height = _dragStartBounds.Height;
                if (idx < _forms.Count)
                {
                    _forms[idx].SetDragging(false, _desktop);
                    _forms[idx].UpdateVisual(_desktop);
                }
                if (idx < _veils.Count)
                {
                    _veils[idx].UpdateVisual(_desktop);
                }
                RefreshVeilHoverAtCurrentCursor();
                RepositionContainerIconsOnly(c);
            }
        }

        private void HandleMouseWheelScroll(int containerIdx, int delta)
        {
            if (containerIdx < 0 || containerIdx >= _config.Containers.Count) return;
            ContainerModel c = _config.Containers[containerIdx];
            int effectivePad = GetEffectivePadding();
            ContainerGridInfo grid = ContainerLayout.ComputeContainerGridInfo(c, _lastMetrics, effectivePad, _config.AutoExpandContainers);
            if (!grid.HasOverflow) return;

            int step = delta > 0 ? -1 : 1;
            int targetRow = Math.Max(0, Math.Min(grid.MaxScrollRow, grid.ClampedScrollRow + step));
            if (targetRow == c.ScrollRow) return;

            c.ScrollRow = targetRow;
            if (containerIdx < _forms.Count)
            {
                _forms[containerIdx].SetLayoutParams(_lastMetrics, effectivePad, _config.AutoExpandContainers);
                _forms[containerIdx].UpdateVisual(_desktop);
            }
            if (containerIdx < _veils.Count)
            {
                _veils[containerIdx].SetOverlayAlpha((byte)_config.OverlayAlpha);
                _veils[containerIdx].SetLayoutParams(_lastMetrics, effectivePad, _config.AutoExpandContainers);
                _veils[containerIdx].UpdateVisual(_desktop);
            }
            RepositionContainerIconsOnly(c);
            RefreshCachedIcons();
            ConfigStore.Save(_configPath, _config);
        }

        private void ApplyScrollFromPoint(int containerIdx, Point pt)
        {
            if (containerIdx < 0 || containerIdx >= _config.Containers.Count) return;
            ContainerModel c = _config.Containers[containerIdx];
            int effectivePad = GetEffectivePadding();
            ContainerGridInfo grid = ContainerLayout.ComputeContainerGridInfo(c, _lastMetrics, effectivePad, _config.AutoExpandContainers);
            if (!grid.HasOverflow || grid.MaxScrollRow <= 0) return;

            Rectangle track = ContainerLayout.GetScrollBarTrackRect(c);
            float ratio = (float)(pt.Y - track.Top) / Math.Max(1, track.Height);
            if (ratio < 0f) ratio = 0f;
            if (ratio > 1f) ratio = 1f;
            int targetRow = (int)Math.Round(ratio * grid.MaxScrollRow);

            if (targetRow != c.ScrollRow)
            {
                c.ScrollRow = targetRow;
                if (containerIdx < _forms.Count)
                {
                    _forms[containerIdx].SetLayoutParams(_lastMetrics, effectivePad, _config.AutoExpandContainers);
                    _forms[containerIdx].UpdateVisual(_desktop);
                }
                if (containerIdx < _veils.Count)
                {
                    _veils[containerIdx].SetOverlayAlpha((byte)_config.OverlayAlpha);
                    _veils[containerIdx].SetLayoutParams(_lastMetrics, effectivePad, _config.AutoExpandContainers);
                    _veils[containerIdx].UpdateVisual(_desktop);
                }
                int now = Environment.TickCount;
                if (unchecked(now - _lastDragIconSyncTick) >= 25)
                {
                    _lastDragIconSyncTick = now;
                    RepositionContainerIconsFast(c);
                }
            }
        }

        private void ToggleFallback(int containerIdx)
        {
            if (containerIdx < 0 || containerIdx >= _config.Containers.Count) return;
            ContainerModel c = _config.Containers[containerIdx];

            bool enable = !c.IsFallback;
            ContainerLayout.SetFallbackContainer(_config.Containers, c.Id, enable);
            UpdateAllFormVisuals();
            ConfigStore.Save(_configPath, _config);
            if (enable)
            {
                _trayIcon.ShowBalloonTip(2000, "Fallback Container Set",
                    string.Format("New desktop icons will automatically go into \"{0}\".", c.Title), ToolTipIcon.Info);
            }
        }

        private bool ApplyIconPositionChecked(int index, int screenX, int screenY)
        {
            bool rejected;
            _desktop.SetIconPosition(index, screenX, screenY, out rejected);
            if (rejected && !_config.AutoExpandContainers)
            {
                _config.AutoExpandContainers = true;
                ConfigStore.Save(_configPath, _config);
                if (!_notifiedOffscreenFallback)
                {
                    _notifiedOffscreenFallback = true;
                    _trayIcon.ShowBalloonTip(3000, "Switched to Auto-Expand Mode",
                        "Windows Explorer blocked off-screen icon coordinates, so containers switched to Auto-Expand.", ToolTipIcon.Info);
                }
                return true;
            }
            return false;
        }

        private void RepositionContainerIconsFast(ContainerModel c)
        {
            if (!_desktop.IsAvailable || c == null || c.Icons.Count == 0) return;
            _desktop.EnsureArrangementFlagsIfNeeded(_config.AutoDisableSnapToGrid);

            int effectivePad = GetEffectivePadding();
            Dictionary<string, Point> slots = ContainerLayout.ComputeContainerIconSlots(
                c, _lastMetrics, effectivePad, _config.AutoExpandContainers, _config.Containers, ContainerLayout.GetDesktopAreasSafe());
            bool switchedMode = false;
            foreach (KeyValuePair<string, Point> kvp in slots)
            {
                int idx;
                if (_cachedKeyToIndex.TryGetValue(kvp.Key, out idx))
                {
                    if (ApplyIconPositionChecked(idx, kvp.Value.X, kvp.Value.Y))
                    {
                        switchedMode = true;
                        break;
                    }
                    _config.KnownIcons[kvp.Key] = new SavedPoint(kvp.Value.X, kvp.Value.Y);
                }
            }
            if (switchedMode)
            {
                RunSync(true);
                UpdateAllFormVisuals();
            }
        }

        private void RepositionContainerIconsOnly(ContainerModel c)
        {
            if (!_desktop.IsAvailable || c == null || c.Icons.Count == 0) return;
            _desktop.EnsureArrangementFlagsIfNeeded(_config.AutoDisableSnapToGrid);

            List<DesktopIconState> icons;
            if (!TryReadDesktopIcons(out icons)) return;

            Dictionary<string, DesktopIconState> byKey = new Dictionary<string, DesktopIconState>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < icons.Count; i++)
            {
                byKey[icons[i].Key] = icons[i];
            }

            int effectivePad = GetEffectivePadding();
            Dictionary<string, Point> slots = ContainerLayout.ComputeContainerIconSlots(
                c, _lastMetrics, effectivePad, _config.AutoExpandContainers, _config.Containers, ContainerLayout.GetDesktopAreasSafe());
            bool switchedMode = false;
            foreach (KeyValuePair<string, Point> kvp in slots)
            {
                DesktopIconState icon;
                if (byKey.TryGetValue(kvp.Key, out icon))
                {
                    if (ApplyIconPositionChecked(icon.Index, kvp.Value.X, kvp.Value.Y))
                    {
                        switchedMode = true;
                        break;
                    }
                    _config.KnownIcons[kvp.Key] = new SavedPoint(kvp.Value.X, kvp.Value.Y);
                }
            }
            if (switchedMode)
            {
                RunSync(true);
                UpdateAllFormVisuals();
            }
        }

        private void OnSyncTimerTick(object sender, EventArgs e)
        {
            if (_isDragging || _isContextMenuOpen) return;

            if ((Control.MouseButtons & MouseButtons.Left) != 0)
            {
                return;
            }

            if (_wasLeftMouseDown || _postDropTimer.Enabled)
            {
                if (_wasLeftMouseDown && !_postDropTimer.Enabled)
                {
                    _wasLeftMouseDown = false;
                    RecordUserMouseRelease(Cursor.Position);
                    _postDropTimer.Start();
                }
                return;
            }

            if (_displayChangePending)
            {
                _displayChangePending = false;
                OnDisplayChanged();
                return;
            }

            if (!_desktop.IsAvailable)
            {
                _cachedKeyToIndex.Clear();
                if (_desktop.RefreshHandles())
                {
                    int liveSize;
                    if (!_capturedBaselineIconSize && _desktop.TryGetDesktopIconSize(out liveSize))
                    {
                        _baselineDesktopIconSize = liveSize;
                        _capturedBaselineIconSize = true;
                    }
                    if (_config.DesktopIconSize > 0)
                    {
                        _desktop.SetDesktopIconSize(_config.DesktopIconSize, _config.AutoDisableSnapToGrid);
                    }
                    _desktop.EnsureDesktopArrangementMode(_config.AutoDisableSnapToGrid);
                    if (ContainerLayout.SanitizeContainerPlacements(_config.Containers, ContainerLayout.GetDesktopAreasSafe()))
                    {
                        ConfigStore.Save(_configPath, _config);
                    }
                    RebuildContainerForms();
                    RunSync(true);
                }
                return;
            }

            _wallpaperPollCounter++;
            if (_wallpaperPollCounter >= 20)
            {
                _wallpaperPollCounter = 0;
                if (_wallpaper.RefreshIfChanged())
                {
                    UpdateAllFormVisuals();
                }
            }

            List<IntPtr> frameHandles = new List<IntPtr>(_forms.Count);
            for (int i = 0; i < _forms.Count; i++) frameHandles.Add(_forms[i].Handle);

            List<IntPtr> visibleVeilHandles = new List<IntPtr>(_veils.Count);
            for (int i = 0; i < _veils.Count; i++)
            {
                if (_veils[i].IsEffectivelyVisible)
                {
                    visibleVeilHandles.Add(_veils[i].Handle);
                }
            }

            if (!_desktop.IsZOrderHealthy(frameHandles, visibleVeilHandles))
            {
                for (int i = 0; i < _forms.Count; i++)
                {
                    _forms[i].AttachToDesktop(_desktop);
                }
                for (int i = 0; i < _veils.Count; i++)
                {
                    _veils[i].AttachToDesktop(_desktop);
                }
                RestackAllContainers();
            }

            bool forceReposition = false;
            if (_hasForceRepositionWindow)
            {
                if (unchecked(_forceRepositionUntilTick - Environment.TickCount) > 0)
                {
                    forceReposition = true;
                }
                else
                {
                    _hasForceRepositionWindow = false;
                }
            }

            RunSync(forceReposition);
        }

        private void OnPostDropTimerTick(object sender, EventArgs e)
        {
            _postDropTimer.Stop();
            if (!_isDragging && !_isContextMenuOpen && _desktop.IsAvailable)
            {
                if ((Control.MouseButtons & MouseButtons.Left) == 0)
                {
                    RunSync(false);
                }
            }
        }

        private void RunSync(bool forceRepositionAll, bool restoreLooseIcons = true)
        {
            if (!_desktop.IsAvailable) return;

            _desktop.EnsureArrangementFlagsIfNeeded(_config.AutoDisableSnapToGrid);
            List<DesktopIconState> icons;
            if (!TryReadDesktopIcons(out icons)) return;

            Dictionary<string, int> oldCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < _config.Containers.Count; i++)
            {
                oldCounts[_config.Containers[i].Id] = _config.Containers[i].Icons.Count;
            }

            Point? recentDropPt = forceRepositionAll ? null : GetActiveRecentUserDropPoint();
            SyncPlan plan = _syncTracker.Reconcile(_config, icons, _lastMetrics, forceRepositionAll, recentDropPt, restoreLooseIcons);

            if (plan.IconMoves.Count > 0)
            {
                _desktop.EnsureArrangementFlagsIfNeeded(_config.AutoDisableSnapToGrid);
                bool switchedMode = false;
                foreach (KeyValuePair<int, Point> move in plan.IconMoves)
                {
                    if (ApplyIconPositionChecked(move.Key, move.Value.X, move.Value.Y))
                    {
                        switchedMode = true;
                        break;
                    }
                }
                if (switchedMode)
                {
                    RunSync(true, restoreLooseIcons);
                    UpdateAllFormVisuals();
                    return;
                }
                RefreshCachedIcons();
            }

            ContainerTheme activeTheme = _config.GetTheme();
            int effectivePad = GetEffectivePadding();
            for (int i = 0; i < _config.Containers.Count; i++)
            {
                ContainerModel c = _config.Containers[i];
                int prevCount;
                oldCounts.TryGetValue(c.Id, out prevCount);
                bool changed = (c.Icons.Count != prevCount || plan.AffectedContainers.Contains(c.Id));
                if (i < _forms.Count)
                {
                    _forms[i].LockLayout = _config.LockLayout;
                    _forms[i].SetTheme(activeTheme);
                    _forms[i].SetLayoutParams(_lastMetrics, effectivePad, _config.AutoExpandContainers);
                    if (changed) _forms[i].UpdateVisual(_desktop);
                }
                if (i < _veils.Count)
                {
                    _veils[i].SetTheme(activeTheme);
                    _veils[i].SetOverlayAlpha((byte)_config.OverlayAlpha);
                    _veils[i].SetLayoutParams(_lastMetrics, effectivePad, _config.AutoExpandContainers);
                    if (changed) _veils[i].UpdateVisual(_desktop);
                }
            }

            if (plan.ConfigChanged || _iconConfigChangedOnRead)
            {
                ConfigStore.Save(_configPath, _config);
                _iconConfigChangedOnRead = false;
            }
        }

        private void RefreshCachedIcons()
        {
            List<DesktopIconState> icons;
            TryReadDesktopIcons(out icons);
        }

        private bool TryReadDesktopIcons(out List<DesktopIconState> icons)
        {
            IconMetrics metrics;
            if (!_desktop.TryReadDesktopIcons(_config.DesktopIconSize, _config.IconSpacingPercent, out icons, out metrics))
            {
                UpdateCachedIconIndices(null);
                if (!_notifiedIncompleteDesktopRead)
                {
                    _notifiedIncompleteDesktopRead = true;
                    Trace.TraceWarning("Explorer did not provide a complete desktop icon list.");
                    if (!_disposed)
                    {
                        _trayIcon.ShowBalloonTip(5000, "Desktop Container",
                            "Explorer did not provide a complete icon list. Icon changes are paused until it responds.", ToolTipIcon.Warning);
                    }
                }
                return false;
            }
            _lastMetrics = metrics;
            _notifiedIncompleteDesktopRead = false;
            _iconConfigChangedOnRead |= IconSyncTracker.MigrateLegacyIconKeys(_config, icons);
            if (_needsIconBaseline)
            {
                _needsIconBaseline = false;
                if (_config.KnownIcons.Count == 0 && icons.Count > 0)
                {
                    IconSyncTracker.SeedBaseline(_config, icons);
                    _iconConfigChangedOnRead = true;
                }
            }
            UpdateCachedIconIndices(icons);
            return true;
        }

        private void UpdateCachedIconIndices(IList<DesktopIconState> icons)
        {
            _cachedIcons = icons;
            _cachedKeyToIndex.Clear();
            if (icons == null) return;
            for (int i = 0; i < icons.Count; i++)
            {
                if (!string.IsNullOrEmpty(icons[i].Key))
                {
                    _cachedKeyToIndex[icons[i].Key] = icons[i].Index;
                }
            }
        }

        private void OnDesktopSettingsChanged()
        {
            if (!_disposed && _wallpaper.RefreshIfChanged())
            {
                UpdateAllFormVisuals();
            }
        }

        private void OnDisplayChanged()
        {
            List<DesktopMonitor> previousMonitors = _monitors;
            _monitors = DesktopMonitor.ReadActive();
            _wallpaper.RefreshIfChanged();
            if (ApplyPreferredMonitor(previousMonitors) ||
                ContainerLayout.SanitizeContainerPlacements(_config.Containers, ContainerLayout.GetDesktopAreasSafe()))
            {
                ConfigStore.Save(_configPath, _config);
            }
            RunSync(true, false);
            UpdateAllFormVisuals();
        }

        private bool ApplyPreferredMonitor(IList<DesktopMonitor> sourceMonitors)
        {
            DesktopMonitor preferred = DesktopMonitor.GetPreferred(_config, _monitors);
            return preferred != null && MoveContainersToMonitor(preferred, sourceMonitors);
        }

        private bool MoveContainersToMonitor(DesktopMonitor monitor, IList<DesktopMonitor> sourceMonitors)
        {
            if (DesktopMonitor.TryMoveContainers(_config.Containers, sourceMonitors, monitor.WorkArea))
            {
                return true;
            }
            _trayIcon.ShowBalloonTip(5000, "Container Monitor",
                "There is not enough room to place all containers on " + monitor.Name + ".", ToolTipIcon.Warning);
            return false;
        }

        private void UpdateAllFormVisuals()
        {
            ContainerTheme activeTheme = _config.GetTheme();
            int effectivePad = GetEffectivePadding();
            for (int i = 0; i < _veils.Count; i++)
            {
                _veils[i].SetTheme(activeTheme);
                _veils[i].SetOverlayAlpha((byte)_config.OverlayAlpha);
                _veils[i].SetLayoutParams(_lastMetrics, effectivePad, _config.AutoExpandContainers);
                _veils[i].UpdateVisual(_desktop);
            }
            for (int i = 0; i < _forms.Count; i++)
            {
                _forms[i].LockLayout = _config.LockLayout;
                _forms[i].SetTheme(activeTheme);
                if (i < _veils.Count)
                {
                    _forms[i].SetEffectiveOverlayAlpha(_veils[i].EffectiveAlpha);
                }
                else
                {
                    _forms[i].SetEffectiveOverlayAlpha((byte)_config.OverlayAlpha);
                }
                _forms[i].SetLayoutParams(_lastMetrics, effectivePad, _config.AutoExpandContainers);
                _forms[i].UpdateVisual(_desktop);
            }
            RefreshVeilHoverAtCurrentCursor();
            RestackAllContainers();
        }

        internal ContextMenuStrip BuildContainerContextMenu(int containerIdx)
        {
            ContextMenuStrip menu = new ContextMenuStrip();
            if (containerIdx < 0 || containerIdx >= _config.Containers.Count)
            {
                Win11MenuStyler.Apply(menu);
                return menu;
            }
            ContainerModel c = _config.Containers[containerIdx];

            ToolStripMenuItem renameItem = new ToolStripMenuItem("Rename Container...");
            renameItem.Click += delegate { RenameContainer(containerIdx); };
            menu.Items.Add(renameItem);

            ToolStripMenuItem fallbackItem = new ToolStripMenuItem("Mark as Fallback Container");
            fallbackItem.Checked = c.IsFallback;
            fallbackItem.Click += delegate
            {
                ContainerLayout.SetFallbackContainer(_config.Containers, c.Id, !c.IsFallback);
                UpdateAllFormVisuals();
                ConfigStore.Save(_configPath, _config);
            };
            menu.Items.Add(fallbackItem);

            menu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem newItem = new ToolStripMenuItem("New Container Container...");
            newItem.Click += delegate { CreateNewContainerPrompt(); };
            menu.Items.Add(newItem);

            ToolStripMenuItem drawItem = new ToolStripMenuItem("Draw New Container on Desktop...");
            drawItem.Click += delegate { StartDrawNewContainer(); };
            menu.Items.Add(drawItem);

            menu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem deleteItem = new ToolStripMenuItem("Delete Container (Keep Icons)");
            deleteItem.Click += delegate { DeleteContainer(containerIdx); };
            menu.Items.Add(deleteItem);

            Win11MenuStyler.Apply(menu);
            return menu;
        }

        private void ShowContainerContextMenu(int containerIdx, Point screenPt)
        {
            if (containerIdx < 0 || containerIdx >= _config.Containers.Count) return;

            if (_activeContextMenu != null && _activeContextMenu.Visible)
            {
                _activeContextMenu.Close(ToolStripDropDownCloseReason.AppClicked);
            }

            _isContextMenuOpen = true;
            try
            {
                ContextMenuStrip menu = BuildContainerContextMenu(containerIdx);
                _activeContextMenu = menu;
                _activeMenuContainerIdx = containerIdx;
                menu.Closed += delegate
                {
                    if (_activeContextMenu == menu)
                    {
                        _activeContextMenu = null;
                        _activeMenuContainerIdx = -1;
                        _isContextMenuOpen = false;
                    }
                    if (_menuOwnerForm != null && _menuOwnerForm.IsHandleCreated)
                    {
                        Win32.PostMessage(_menuOwnerForm.Handle, Win32.WM_NULL, IntPtr.Zero, IntPtr.Zero);
                    }
                };

                if (!_menuOwnerForm.Visible)
                {
                    _menuOwnerForm.Show();
                }
                Win32.SetForegroundWindow(_menuOwnerForm.Handle);
                menu.Show(screenPt);
            }
            catch
            {
                _activeContextMenu = null;
                _activeMenuContainerIdx = -1;
                _isContextMenuOpen = false;
            }
        }

        private ContextMenuStrip BuildTrayMenu()
        {
            ContextMenuStrip menu = new ContextMenuStrip();
            PopulateTrayMenuItems(menu);

            menu.Opening += delegate(object sender, CancelEventArgs e)
            {
                if (_activeContextMenu != null && _activeContextMenu != menu && _activeContextMenu.Visible)
                {
                    _activeContextMenu.Close(ToolStripDropDownCloseReason.AppClicked);
                }
                PopulateTrayMenuItems(menu);
                e.Cancel = false;
                _activeContextMenu = menu;
                _activeMenuContainerIdx = -1;
                _isContextMenuOpen = true;
            };

            menu.Closed += delegate
            {
                if (_activeContextMenu == menu)
                {
                    _activeContextMenu = null;
                    _activeMenuContainerIdx = -1;
                    _isContextMenuOpen = false;
                }
            };

            return menu;
        }

        internal void PopulateTrayMenuItems(ContextMenuStrip menu)
        {
            menu.Items.Clear();

            ToolStripMenuItem newItem = new ToolStripMenuItem("New Container Container...");
            newItem.Click += delegate { CreateNewContainerPrompt(); };
            menu.Items.Add(newItem);

            ToolStripMenuItem drawItem = new ToolStripMenuItem("Draw New Container on Desktop...");
            drawItem.Click += delegate { StartDrawNewContainer(); };
            menu.Items.Add(drawItem);

            ToolStripMenuItem listMenu = new ToolStripMenuItem("Containers");
            if (_config.Containers.Count == 0)
            {
                ToolStripMenuItem empty = new ToolStripMenuItem("(None)");
                empty.Enabled = false;
                listMenu.DropDownItems.Add(empty);
            }
            else
            {
                for (int i = 0; i < _config.Containers.Count; i++)
                {
                    int idx = i;
                    ContainerModel c = _config.Containers[i];
                    string label = c.IsFallback ? string.Format("★ {0} [Fallback] ({1})", c.Title, c.Icons.Count) : string.Format("{0} ({1})", c.Title, c.Icons.Count);
                    ToolStripMenuItem sub = new ToolStripMenuItem(label);

                    ToolStripMenuItem rItem = new ToolStripMenuItem("Rename...");
                    rItem.Click += delegate { RenameContainer(idx); };
                    sub.DropDownItems.Add(rItem);

                    ToolStripMenuItem fItem = new ToolStripMenuItem("Mark as Fallback");
                    fItem.Checked = c.IsFallback;
                    fItem.Click += delegate
                    {
                        ContainerLayout.SetFallbackContainer(_config.Containers, c.Id, !c.IsFallback);
                        UpdateAllFormVisuals();
                        ConfigStore.Save(_configPath, _config);
                    };
                    sub.DropDownItems.Add(fItem);

                    ToolStripMenuItem dItem = new ToolStripMenuItem("Delete (Keep Icons)");
                    dItem.Click += delegate { DeleteContainer(idx); };
                    sub.DropDownItems.Add(dItem);

                    listMenu.DropDownItems.Add(sub);
                }
            }
            menu.Items.Add(listMenu);
            menu.Items.Add(BuildMonitorMenu());

            menu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem collectItem = new ToolStripMenuItem("Collect Loose Icons to Fallback");
            collectItem.Enabled = ContainerLayout.FindFallbackContainer(_config.Containers) != null;
            collectItem.Click += delegate
            {
                List<DesktopIconState> icons;
                if (TryReadDesktopIcons(out icons))
                {
                    IconSyncTracker.CollectUnassignedToFallback(_config, icons);
                    RunSync(true);
                    ConfigStore.Save(_configPath, _config);
                    UpdateAllFormVisuals();
                }
            };
            menu.Items.Add(collectItem);

            ToolStripMenuItem restoreItem = new ToolStripMenuItem("Re-apply Saved Icon Positions");
            restoreItem.Click += delegate { RunSync(true); };
            menu.Items.Add(restoreItem);

            ToolStripMenuItem unparkItem = new ToolStripMenuItem("Un-hide All Parked Icons to Desktop");
            unparkItem.Click += delegate { UnparkAllIconsToDesktop(); };
            menu.Items.Add(unparkItem);

            menu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem settingsItem = new ToolStripMenuItem("Settings");
            settingsItem.Click += delegate { ShowSettingsDialog(); };
            menu.Items.Add(settingsItem);

            ToolStripMenuItem openFolderItem = new ToolStripMenuItem("Open Portable Data Folder");
            openFolderItem.Click += delegate
            {
                string dir = Path.GetDirectoryName(_configPath);
                if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
                {
                    Process.Start("explorer.exe", dir);
                }
            };
            menu.Items.Add(openFolderItem);

            ToolStripMenuItem aboutItem = new ToolStripMenuItem("About");
            aboutItem.Click += delegate { ShowAboutDialog(); };
            menu.Items.Add(aboutItem);

            menu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem exitItem = new ToolStripMenuItem("Exit Desktop Container");
            exitItem.Click += delegate { ExitThread(); };
            menu.Items.Add(exitItem);

            Win11MenuStyler.Apply(menu);
        }

        private void OnTrayMouseUp(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && _trayIcon.ContextMenuStrip != null)
            {
                try
                {
                    typeof(NotifyIcon).InvokeMember("ShowContextMenu",
                        System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.InvokeMethod,
                        null, _trayIcon, null);
                }
                catch
                {
                }
            }
        }

        private ToolStripMenuItem BuildMonitorMenu()
        {
            ToolStripMenuItem menu = new ToolStripMenuItem("Container Monitor");
            string setupKey = DesktopMonitor.GetSetupKey(_monitors);
            if (setupKey == null)
            {
                menu.DropDownItems.Add(new ToolStripMenuItem("Monitor IDs unavailable for this setup") { Enabled = false });
                return menu;
            }

            DesktopMonitor preferred = DesktopMonitor.GetPreferred(_config, _monitors);
            ToolStripMenuItem automatic = new ToolStripMenuItem("No monitor preference") { Checked = preferred == null };
            automatic.Click += delegate
            {
                if (_config.PreferredMonitorBySetup.Remove(setupKey)) ConfigStore.Save(_configPath, _config);
            };
            menu.DropDownItems.Add(automatic);
            menu.DropDownItems.Add(new ToolStripSeparator());

            foreach (DesktopMonitor monitor in _monitors)
            {
                Rectangle area = monitor.WorkArea;
                string label = string.Format("{0} ({1} x {2} at {3}, {4}){5}", monitor.Name,
                    area.Width, area.Height, area.Left, area.Top, monitor.IsPrimary ? " - Primary" : "");
                ToolStripMenuItem item = new ToolStripMenuItem(label) { Checked = monitor == preferred };
                item.Click += delegate
                {
                    if (_displayChangePending)
                    {
                        _trayIcon.ShowBalloonTip(5000, "Container Monitor", "Displays have changed. Reopen this menu to select a monitor.", ToolTipIcon.Info);
                        return;
                    }
                    if (!MoveContainersToMonitor(monitor, _monitors)) return;
                    _config.PreferredMonitorBySetup[setupKey] = monitor.Id;
                    ConfigStore.Save(_configPath, _config);
                    RunSync(true, false);
                    UpdateAllFormVisuals();
                };
                menu.DropDownItems.Add(item);
            }
            return menu;
        }

        private void CreateNewContainerPrompt()
        {
            DesktopMonitor preferred = DesktopMonitor.GetPreferred(_config, _monitors);
            Screen primary = Screen.PrimaryScreen;
            Rectangle wa = preferred != null ? preferred.WorkArea :
                (primary != null ? primary.WorkingArea : new Rectangle(0, 0, 1280, 720));
            int offset = (_config.Containers.Count % 6) * 28;
            Rectangle bounds = new Rectangle(wa.Left + 80 + offset, wa.Top + 80 + offset, 320, 240);
            CreateContainerWithDialog(bounds, "New Container", false);
        }

        private void StartDrawNewContainer()
        {
            using (DrawContainerOverlayForm overlay = new DrawContainerOverlayForm())
            {
                if (overlay.ShowDialog() == DialogResult.OK && overlay.HasResult)
                {
                    CreateContainerWithDialog(overlay.DrawnBounds, "New Container", false);
                }
            }
        }

        private void ShowAboutDialog()
        {
            if (_activeAboutDialog != null && !_activeAboutDialog.IsDisposed)
            {
                _activeAboutDialog.Activate();
                Win32.SetForegroundWindow(_activeAboutDialog.Handle);
                return;
            }

            using (AboutDialog dlg = new AboutDialog())
            {
                _activeAboutDialog = dlg;
                try
                {
                    dlg.ShowDialog();
                }
                finally
                {
                    _activeAboutDialog = null;
                }
            }
        }

        private void ShowSettingsDialog()
        {
            if (_activeAboutDialog != null && !_activeAboutDialog.IsDisposed)
            {
                try { _activeAboutDialog.Close(); } catch { }
                _activeAboutDialog = null;
            }
            if (_activeSettingsDialog != null && !_activeSettingsDialog.IsDisposed)
            {
                _activeSettingsDialog.Activate();
                Win32.SetForegroundWindow(_activeSettingsDialog.Handle);
                return;
            }

            // Snapshot current global settings so Cancel reverts any live preview changes cleanly
            int origBg = _config.BackgroundArgb;
            int origTitle = _config.TitleBarArgb;
            int origBorder = _config.BorderArgb;
            bool origUseCustom = _config.UseCustomTheme;
            int origCustomBg = _config.CustomBackgroundArgb;
            int origCustomTitle = _config.CustomTitleBarArgb;
            int origCustomBorder = _config.CustomBorderArgb;
            int origIconSize = _config.DesktopIconSize;
            int origIconSpacing = _config.IconSpacingPercent;
            int origLiveIconSize = _baselineDesktopIconSize;
            int queriedLiveSize;
            if (_desktop.IsAvailable && _desktop.TryGetDesktopIconSize(out queriedLiveSize))
            {
                origLiveIconSize = queriedLiveSize;
            }
            int origAlpha = _config.OverlayAlpha;
            bool origHideHover = _config.HideVeilOnHover;
            bool origSnap = _config.SnapContainers;
            int origSnapDist = _config.SnapDistance;
            bool origResizeInIconSteps = _config.ResizeInIconSteps;
            bool origAutoExpand = _config.AutoExpandContainers;
            bool origLock = _config.LockLayout;
            bool origAutoDisableGrid = _config.AutoDisableSnapToGrid;
            bool origStartOnWindowsLogin = _config.StartOnWindowsLogin;

            using (SettingsDialog dlg = new SettingsDialog(_config, origLiveIconSize))
            {
                _activeSettingsDialog = dlg;
                try
                {
                    bool imported = false;
                    dlg.ImportLayoutRequested = delegate
                    {
                        imported = ImportLayout(dlg);
                        if (imported) dlg.DialogResult = DialogResult.OK;
                    };
                    dlg.ExportLayoutRequested = delegate { ExportLayout(dlg); };
                    dlg.LivePreviewChanged = delegate
                    {
                        ApplyGlobalSettingsFromDialog(dlg, false, origLiveIconSize);
                    };

                    DialogResult result = dlg.ShowDialog();
                    if (imported) return;
                    if (result == DialogResult.OK)
                    {
                        ApplyGlobalSettingsFromDialog(dlg, true, origLiveIconSize, true, origStartOnWindowsLogin);
                        if (_desktop.IsAvailable && (_config.DesktopIconSize != origIconSize || _config.IconSpacingPercent != origIconSpacing))
                        {
                            TriggerImmediateAndSettledIconReposition();
                        }
                    }
                    else
                    {
                        bool autoExpandChanged = (_config.AutoExpandContainers != origAutoExpand);
                        bool gridSettingChanged = (_config.AutoDisableSnapToGrid != origAutoDisableGrid);
                        bool iconSizeChanged = (_config.DesktopIconSize != origIconSize);
                        bool iconSpacingChanged = (_config.IconSpacingPercent != origIconSpacing);

                        _config.BackgroundArgb = origBg;
                        _config.TitleBarArgb = origTitle;
                        _config.BorderArgb = origBorder;
                        _config.UseCustomTheme = origUseCustom;
                        _config.CustomBackgroundArgb = origCustomBg;
                        _config.CustomTitleBarArgb = origCustomTitle;
                        _config.CustomBorderArgb = origCustomBorder;
                        _config.DesktopIconSize = origIconSize;
                        _config.IconSpacingPercent = origIconSpacing;
                        _config.OverlayAlpha = origAlpha;
                        _config.HideVeilOnHover = origHideHover;
                        _config.SnapContainers = origSnap;
                        _config.SnapDistance = origSnapDist;
                        _config.ResizeInIconSteps = origResizeInIconSteps;
                        _config.AutoExpandContainers = origAutoExpand;
                        _config.LockLayout = origLock;
                        _config.AutoDisableSnapToGrid = origAutoDisableGrid;
                        _config.StartOnWindowsLogin = origStartOnWindowsLogin;

                        if (iconSizeChanged && _desktop.IsAvailable)
                        {
                            int restorePx = origIconSize > 0 ? origIconSize : origLiveIconSize;
                            _desktop.SetDesktopIconSize(restorePx, _config.AutoDisableSnapToGrid);
                        }
                        if (gridSettingChanged && _desktop.IsAvailable)
                        {
                            _desktop.EnsureDesktopArrangementMode(_config.AutoDisableSnapToGrid);
                        }
                        if (autoExpandChanged || iconSizeChanged || iconSpacingChanged)
                        {
                            if (autoExpandChanged && _config.AutoExpandContainers)
                            {
                                UnparkAllIconsToDesktop();
                            }
                            if (_desktop.IsAvailable)
                            {
                                TriggerImmediateAndSettledIconReposition();
                            }
                            else
                            {
                                _lastMetrics = ContainerLayout.ComputeProportionalIconMetrics(_config.DesktopIconSize, 1.0, _config.IconSpacingPercent);
                            }
                        }
                        UpdateAllFormVisuals();
                    }
                }
                finally
                {
                    _activeSettingsDialog = null;
                }
            }
        }

        private const string LayoutFileFilter = "Desktop Container layout (*.json)|*.json";
        private string ImportBackupPath { get { return _configPath + ".before-import.json"; } }

        private void ExportLayout(SettingsDialog owner)
        {
            using (SaveFileDialog file = new SaveFileDialog { Filter = LayoutFileFilter, FileName = "Desktop Container layout.json", DefaultExt = "json" })
            {
                if (file.ShowDialog(owner) != DialogResult.OK) return;
                TryLayoutFileOperation(owner, "export", delegate
                {
                    string path = Path.GetFullPath(file.FileName);
                    string activePath = Path.GetFullPath(_configPath);
                    if (string.Equals(path, activePath, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(path, activePath + ".bak", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(path, activePath + ".tmp", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(path, Path.GetFullPath(ImportBackupPath), StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("Choose a filename other than the active configuration or its backup.");

                    List<DesktopIconState> icons;
                    IconMetrics metrics;
                    if (!_desktop.TryReadDesktopIcons(_config.DesktopIconSize, _config.IconSpacingPercent, out icons, out metrics))
                        throw new InvalidDataException("Explorer did not provide the desktop icon positions. Try again when the desktop is available.");
                    ConfigStore.ExportLayout(path, _config.SnapshotIconPositions(icons));
                });
            }
        }

        private bool ImportLayout(SettingsDialog owner)
        {
            using (OpenFileDialog file = new OpenFileDialog { Filter = LayoutFileFilter })
            {
                if (file.ShowDialog(owner) != DialogResult.OK) return false;
                AppConfig imported = null;
                if (!TryLayoutFileOperation(owner, "read", delegate { imported = ConfigStore.ImportLayout(file.FileName); }))
                    return false;
                if (MessageBox.Show(owner,
                    "Replace the current settings and layout? Matching desktop icons will be repositioned.\n\n" +
                    "The current layout will be backed up to:\n" + Path.GetFullPath(ImportBackupPath),
                    "Import Desktop Container layout", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                    return false;

                List<DesktopIconState> icons;
                if (!TryReadDesktopIcons(out icons)) return false;
                ContainerLayout.SanitizeContainerPlacements(imported.Containers, ContainerLayout.GetDesktopAreasSafe());
                if (!TryLayoutFileOperation(owner, "import", delegate
                {
                    ConfigStore.ExportLayout(ImportBackupPath, _config.SnapshotIconPositions(icons));
                    ConfigStore.Save(_configPath, imported);
                })) return false;

                foreach (KeyValuePair<int, Point> move in IconSyncTracker.ComputeUnparkOnExitMoves(_config, icons, _lastMetrics))
                    ApplyIconPositionChecked(move.Key, move.Value.X, move.Value.Y);

                bool previousStartupSetting = _config.StartOnWindowsLogin;
                _config = imported;
                _syncTracker = new IconSyncTracker();
                _needsIconBaseline = false;
                _hasRecentUserDrop = false;
                _hasForceRepositionWindow = false;
                _postDropTimer.Stop();
                _iconResizeSettleTimer.Stop();
                UpdateStartupRegistration(owner, previousStartupSetting);
                TryLayoutFileOperation(owner, "apply", delegate { InitializeDesktopAndContainers(true); });
                return true;
            }
        }

        private static bool TryLayoutFileOperation(IWin32Window owner, string action, Action operation)
        {
            Exception error;
            try
            {
                operation();
                return true;
            }
            catch (InvalidDataException ex) { error = ex; }
            catch (IOException ex) { error = ex; }
            catch (UnauthorizedAccessException ex) { error = ex; }
            catch (SecurityException ex) { error = ex; }
            catch (SerializationException ex) { error = ex; }
            catch (XmlException ex) { error = ex; }
            Trace.TraceWarning("Could not {0} the layout: {1}", action, error);
            MessageBox.Show(owner, "Could not " + action + " the layout.\n\n" + error.Message,
                "Desktop Container", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return false;
        }

        internal void ApplyGlobalSettingsFromDialog(SettingsDialog dlg, bool saveToDisk)
        {
            ApplyGlobalSettingsFromDialog(dlg, saveToDisk, _baselineDesktopIconSize);
        }

        internal void ApplyGlobalSettingsFromDialog(SettingsDialog dlg, bool saveToDisk, int fallbackLiveIconSize)
        {
            ApplyGlobalSettingsFromDialog(dlg, saveToDisk, fallbackLiveIconSize, false, false);
        }

        private void ApplyGlobalSettingsFromDialog(
            SettingsDialog dlg,
            bool saveToDisk,
            int fallbackLiveIconSize,
            bool syncStartupRegistration,
            bool originalStartOnWindowsLogin)
        {
            if (dlg == null) return;

            bool prevAutoExpand = _config.AutoExpandContainers;
            bool prevAutoDisableGrid = _config.AutoDisableSnapToGrid;
            int prevIconSize = _config.DesktopIconSize;
            int prevIconSpacing = _config.IconSpacingPercent;
            dlg.ApplyValuesTo(_config);

            bool iconSizeChanged = (_config.DesktopIconSize != prevIconSize);
            bool iconSpacingChanged = (_config.IconSpacingPercent != prevIconSpacing);

            if (iconSizeChanged && _desktop.IsAvailable)
            {
                int targetPx = _config.DesktopIconSize > 0
                    ? _config.DesktopIconSize
                    : (fallbackLiveIconSize > 0 ? fallbackLiveIconSize : _baselineDesktopIconSize);
                _desktop.SetDesktopIconSize(targetPx, _config.AutoDisableSnapToGrid);
            }

            if (_config.AutoDisableSnapToGrid != prevAutoDisableGrid && _desktop.IsAvailable)
            {
                _desktop.EnsureDesktopArrangementMode(_config.AutoDisableSnapToGrid);
            }

            if (_config.AutoExpandContainers != prevAutoExpand || iconSizeChanged || iconSpacingChanged)
            {
                if (_config.AutoExpandContainers != prevAutoExpand && _config.AutoExpandContainers)
                {
                    UnparkAllIconsToDesktop();
                }

                if (_desktop.IsAvailable)
                {
                    TriggerImmediateAndSettledIconReposition();
                }
                else
                {
                    _lastMetrics = ContainerLayout.ComputeProportionalIconMetrics(_config.DesktopIconSize, 1.0, _config.IconSpacingPercent);
                }
            }

            UpdateAllFormVisuals();

            if (saveToDisk)
            {
                if (syncStartupRegistration)
                {
                    UpdateStartupRegistration(dlg, originalStartOnWindowsLogin);
                }
                ConfigStore.Save(_configPath, _config);
            }
        }

        private void UpdateStartupRegistration(IWin32Window owner, bool originalSetting)
        {
            Exception error;
            try
            {
                StartupRegistration.SetEnabled(_config.StartOnWindowsLogin, _configPath);
                return;
            }
            catch (IOException ex) { error = ex; }
            catch (UnauthorizedAccessException ex) { error = ex; }
            catch (SecurityException ex) { error = ex; }
            catch (InvalidOperationException ex) { error = ex; }
            _config.StartOnWindowsLogin = originalSetting;
            _iconConfigChangedOnRead = true;
            MessageBox.Show(owner, "Could not update the Windows sign-in startup setting.\r\n\r\n" + error.Message,
                "Desktop Container", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }

        private void CreateContainerWithDialog(Rectangle bounds, string defaultTitle, bool defaultFallback)
        {
            Rectangle validBounds;
            if (!ContainerLayout.FindNonOverlappingPlacement(bounds, _config.Containers, null, ContainerLayout.GetDesktopAreasSafe(), out validBounds))
            {
                MessageBox.Show(
                    "There is not enough free space on the desktop to place a new container without overlapping (5 px minimum gap required).",
                    "Desktop Container",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
                return;
            }

            using (RenameContainerDialog dlg = new RenameContainerDialog(defaultTitle, defaultFallback, "Create Container Container"))
            {
                if (dlg.ShowDialog() == DialogResult.OK)
                {
                    ContainerModel c = new ContainerModel();
                    c.Title = string.IsNullOrEmpty(dlg.ContainerTitle) ? "Container" : dlg.ContainerTitle;
                    c.X = validBounds.X;
                    c.Y = validBounds.Y;
                    c.Width = Math.Max(ContainerLayout.MinContainerWidth, validBounds.Width);
                    c.Height = Math.Max(ContainerLayout.MinContainerHeight, validBounds.Height);
                    _config.Containers.Add(c);

                    if (dlg.IsFallback)
                    {
                        ContainerLayout.SetFallbackContainer(_config.Containers, c.Id, true);
                    }

                    List<DesktopIconState> icons;
                    if (TryReadDesktopIcons(out icons))
                    {
                        for (int i = 0; i < icons.Count; i++)
                        {
                            if (c.Bounds.Contains(icons[i].Center) && !IsIconAssignedAnywhere(icons[i].Key))
                            {
                                c.Icons.Add(icons[i].Key);
                            }
                        }
                    }

                    if (ContainerLayout.SanitizeContainerPlacements(_config.Containers, ContainerLayout.GetDesktopAreasSafe()))
                    {
                        ConfigStore.Save(_configPath, _config);
                    }

                    RebuildContainerForms();
                    RunSync(true);
                    ConfigStore.Save(_configPath, _config);
                }
            }
        }

        private bool IsIconAssignedAnywhere(string key)
        {
            for (int i = 0; i < _config.Containers.Count; i++)
            {
                if (_config.Containers[i].Icons.Contains(key)) return true;
            }
            return false;
        }

        private void RenameContainer(int containerIdx)
        {
            if (containerIdx < 0 || containerIdx >= _config.Containers.Count) return;
            ContainerModel c = _config.Containers[containerIdx];

            using (RenameContainerDialog dlg = new RenameContainerDialog(c.Title, c.IsFallback, "Edit Container"))
            {
                if (dlg.ShowDialog() == DialogResult.OK)
                {
                    if (!string.IsNullOrEmpty(dlg.ContainerTitle))
                    {
                        c.Title = dlg.ContainerTitle;
                    }
                    ContainerLayout.SetFallbackContainer(_config.Containers, c.Id, dlg.IsFallback);
                    UpdateAllFormVisuals();
                    ConfigStore.Save(_configPath, _config);
                }
            }
        }

        private void UnparkAllIconsToDesktop(bool resetScroll = true)
        {
            List<DesktopIconState> icons;
            if (!TryReadDesktopIcons(out icons)) return;
            Dictionary<int, Point> moves = IconSyncTracker.ComputeUnparkOnExitMoves(_config, icons, _lastMetrics);
            foreach (KeyValuePair<int, Point> move in moves)
            {
                _desktop.SetIconPosition(move.Key, move.Value.X, move.Value.Y);
            }
            if (!resetScroll) return;
            for (int i = 0; i < _config.Containers.Count; i++)
            {
                _config.Containers[i].ScrollRow = 0;
            }
            RefreshCachedIcons();
        }

        private void DeleteContainer(int containerIdx)
        {
            if (containerIdx < 0 || containerIdx >= _config.Containers.Count) return;

            ContainerModel victim = _config.Containers[containerIdx];
            if (victim.Icons.Count > 0)
            {
                List<DesktopIconState> icons;
                if (!TryReadDesktopIcons(out icons)) return;
                AppConfig single = new AppConfig();
                single.IconPadding = _config.IconPadding;
                single.DesktopIconSize = _config.DesktopIconSize;
                single.IconSpacingPercent = _config.IconSpacingPercent;
                single.Containers.Add(victim);
                Dictionary<int, Point> moves = IconSyncTracker.ComputeUnparkOnExitMoves(single, icons, _lastMetrics);
                foreach (KeyValuePair<int, Point> move in moves)
                {
                    _desktop.SetIconPosition(move.Key, move.Value.X, move.Value.Y);
                }
            }

            _config.Containers.RemoveAt(containerIdx);
            if (ContainerLayout.SanitizeContainerPlacements(_config.Containers, ContainerLayout.GetDesktopAreasSafe()))
            {
                ConfigStore.Save(_configPath, _config);
            }
            RebuildContainerForms();
            ConfigStore.Save(_configPath, _config);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                DisposeResources();
            }
            base.Dispose(disposing);
        }

        protected override void ExitThreadCore()
        {
            try
            {
                DisposeResources();
            }
            finally
            {
                base.ExitThreadCore();
            }
        }

        private void DisposeResources()
        {
            if (_disposed) return;
            _disposed = true;

            _hoverTimer.Stop();
            _hoverTimer.Dispose();
            _syncTimer.Stop();
            _syncTimer.Dispose();
            _postDropTimer.Stop();
            _postDropTimer.Dispose();
            _iconResizeSettleTimer.Stop();
            _iconResizeSettleTimer.Dispose();

            Exception saveError;
            try
            {
                try
                {
                    if (_desktop.IsAvailable)
                    {
                        UnparkAllIconsToDesktop(false);
                    }
                }
                finally
                {
                    saveError = SaveConfigOnExit();
                }
            }
            finally
            {
                DisposeDesktopResources();
            }

            if (saveError != null)
            {
                Trace.TraceError("Could not save the Desktop Container layout: {0}", saveError);
                _showConfigWarning("Could not save your layout before exiting.\n\n" + saveError.Message);
            }
        }

        private Exception SaveConfigOnExit()
        {
            try
            {
                ConfigStore.Save(_configPath, _config);
                return null;
            }
            catch (IOException ex) { return ex; }
            catch (UnauthorizedAccessException ex) { return ex; }
            catch (SecurityException ex) { return ex; }
            catch (SerializationException ex) { return ex; }
        }

        private void DisposeDesktopResources()
        {
            if (_dropMarker != null) _dropMarker.Dispose();

            for (int i = 0; i < _veils.Count; i++)
            {
                if (_veils[i].IsHandleCreated)
                {
                    Win32.SetParent(_veils[i].Handle, IntPtr.Zero);
                }
                _veils[i].Close();
                _veils[i].Dispose();
            }
            _veils.Clear();

            for (int i = 0; i < _forms.Count; i++)
            {
                if (_forms[i].IsHandleCreated)
                {
                    Win32.SetParent(_forms[i].Handle, IntPtr.Zero);
                }
                _forms[i].Close();
                _forms[i].Dispose();
            }
            _forms.Clear();
            _containerHandles.Clear();

            if (_activeAboutDialog != null && !_activeAboutDialog.IsDisposed)
            {
                try { _activeAboutDialog.Close(); } catch { }
                _activeAboutDialog = null;
            }
            if (_activeSettingsDialog != null && !_activeSettingsDialog.IsDisposed)
            {
                try { _activeSettingsDialog.Close(); } catch { }
                _activeSettingsDialog = null;
            }
            if (_activeContextMenu != null)
            {
                try { _activeContextMenu.Close(); } catch { }
                _activeContextMenu = null;
            }
            if (_menuOwnerForm != null)
            {
                _menuOwnerForm.Close();
                _menuOwnerForm.Dispose();
            }
            _trayIcon.Visible = false;
            _trayIcon.Dispose();
            _trayIconBitmap.Dispose();
            _msgWindow.DestroyHandle();
            _wallpaper.Dispose();
            _desktop.Dispose();
        }
    }
}
