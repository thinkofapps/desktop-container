using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Reflection;
using System.Runtime.InteropServices;

namespace DesktopContainer
{
    public sealed class DesktopManager : IDisposable
    {
        private static readonly Guid CLSID_ShellWindows = new Guid("9BA05972-F6A8-11CF-A442-00A0C90A8F39");
        private static readonly Guid SID_STopLevelBrowser = new Guid("4C96BE40-915C-11CF-99D3-00AA004AE837");
        private static readonly Guid IID_IShellBrowser = new Guid("000214E2-0000-0000-C000-000000000046");
        private static readonly Guid IID_IShellFolder = new Guid("000214E6-0000-0000-C000-000000000046");
        private static readonly Guid IID_IShellItem = new Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe");

        private IntPtr _hProgman;
        private IntPtr _hShellDefView;
        private IntPtr _hDefViewOwner;
        private IntPtr _hListView;
        private IntPtr _hDesktopHost;
        private IntPtr _hWallpaperWorkerW;

        public IntPtr ListViewHandle { get { return _hListView; } }
        public IntPtr DesktopHostHandle { get { return VeilHostHandle; } }
        public bool IsAvailable { get { return _hListView != IntPtr.Zero && Win32.IsWindow(_hListView); } }

        public IntPtr VeilHostHandle
        {
            get
            {
                if (_hDefViewOwner != IntPtr.Zero && Win32.IsWindow(_hDefViewOwner)) return _hDefViewOwner;
                return _hDesktopHost;
            }
        }

        public bool RefreshHandles()
        {
            _hProgman = Win32.FindWindow("Progman", null);
            _hShellDefView = IntPtr.Zero;
            _hDefViewOwner = IntPtr.Zero;
            _hListView = IntPtr.Zero;
            _hDesktopHost = IntPtr.Zero;
            _hWallpaperWorkerW = IntPtr.Zero;

            if (_hProgman == IntPtr.Zero)
            {
                return false;
            }

            IntPtr msgResult;
            Win32.SendMessageTimeout(_hProgman, 0x052C, new IntPtr(0x0D), new IntPtr(0x01), Win32.SMTO_ABORTIFHUNG, 200, out msgResult);

            IntPtr defViewUnderProgman = Win32.FindWindowEx(_hProgman, IntPtr.Zero, "SHELLDLL_DefView", null);
            if (defViewUnderProgman != IntPtr.Zero)
            {
                _hShellDefView = defViewUnderProgman;
                _hDefViewOwner = _hProgman;
                _hDesktopHost = _hProgman;
                _hWallpaperWorkerW = Win32.FindWindowEx(_hProgman, IntPtr.Zero, "WorkerW", null);
            }
            else
            {
                Win32.EnumWindows(delegate(IntPtr hWnd, IntPtr lParam)
                {
                    IntPtr sdv = Win32.FindWindowEx(hWnd, IntPtr.Zero, "SHELLDLL_DefView", null);
                    if (sdv != IntPtr.Zero)
                    {
                        _hShellDefView = sdv;
                        _hDefViewOwner = hWnd;
                        return false;
                    }
                    return true;
                }, IntPtr.Zero);

                if (_hDefViewOwner != IntPtr.Zero)
                {
                    _hDesktopHost = _hDefViewOwner;
                    _hWallpaperWorkerW = Win32.FindWindowEx(IntPtr.Zero, _hDefViewOwner, "WorkerW", null);
                }
            }

            if (_hShellDefView != IntPtr.Zero)
            {
                _hListView = Win32.FindWindowEx(_hShellDefView, IntPtr.Zero, "SysListView32", "FolderView");
                if (_hListView == IntPtr.Zero)
                {
                    _hListView = Win32.FindWindowEx(_hShellDefView, IntPtr.Zero, "SysListView32", null);
                }
            }

            return IsAvailable;
        }

        public bool IsDesktopWindow(IntPtr hwnd, ICollection<IntPtr> ownContainerHandles)
        {
            if (hwnd == IntPtr.Zero) return false;
            if (ownContainerHandles != null && ownContainerHandles.Contains(hwnd)) return true;
            if (hwnd == _hListView || hwnd == _hShellDefView || hwnd == _hProgman ||
                hwnd == _hDesktopHost || hwnd == _hWallpaperWorkerW || hwnd == _hDefViewOwner)
            {
                return true;
            }

            IntPtr root = Win32.GetAncestor(hwnd, Win32.GA_ROOT);
            if (ownContainerHandles != null && ownContainerHandles.Contains(root)) return true;
            if (root == _hProgman || root == _hDefViewOwner || root == _hDesktopHost || root == _hWallpaperWorkerW)
            {
                return true;
            }

            string cls = Win32.GetClassNameString(hwnd);
            if (cls == "SysListView32" || cls == "SHELLDLL_DefView" || cls == "Progman" || cls == "WorkerW")
            {
                if (root == _hProgman || root == _hDefViewOwner || root == _hDesktopHost)
                {
                    return true;
                }
            }
            return false;
        }

        public void AttachContainerWindow(IntPtr hwndContainer, Rectangle screenBounds, byte alpha)
        {
            if (hwndContainer == IntPtr.Zero) return;

            IntPtr host = VeilHostHandle;
            if (host != IntPtr.Zero && Win32.IsWindow(host))
            {
                IntPtr currentParent = Win32.GetParent(hwndContainer);
                if (currentParent != host)
                {
                    long style = Win32.GetWindowLongPtr(hwndContainer, Win32.GWL_STYLE).ToInt64();
                    style = (style & ~(long)Win32.WS_POPUP) | Win32.WS_CHILD | Win32.WS_CLIPSIBLINGS | Win32.WS_VISIBLE;
                    Win32.SetWindowLongPtr(hwndContainer, Win32.GWL_STYLE, new IntPtr(style));

                    Win32.SetParent(hwndContainer, host);
                }

                long exStyle = Win32.GetWindowLongPtr(hwndContainer, Win32.GWL_EXSTYLE).ToInt64();
                exStyle |= Win32.WS_EX_LAYERED | Win32.WS_EX_TOOLWINDOW | Win32.WS_EX_NOACTIVATE;
                Win32.SetWindowLongPtr(hwndContainer, Win32.GWL_EXSTYLE, new IntPtr(exStyle));

                Win32.SetLayeredWindowAttributes(hwndContainer, 0, alpha, Win32.LWA_ALPHA);

                Win32.POINT pt = new Win32.POINT(screenBounds.X, screenBounds.Y);
                Win32.ScreenToClient(host, ref pt);

                Win32.SetWindowPos(
                    hwndContainer,
                    Win32.HWND_TOP,
                    pt.X,
                    pt.Y,
                    screenBounds.Width,
                    screenBounds.Height,
                    Win32.SWP_NOACTIVATE | Win32.SWP_SHOWWINDOW | Win32.SWP_FRAMECHANGED);
            }
            else
            {
                Win32.SetLayeredWindowAttributes(hwndContainer, 0, alpha, Win32.LWA_ALPHA);
                Win32.SetWindowPos(
                    hwndContainer,
                    Win32.HWND_BOTTOM,
                    screenBounds.X,
                    screenBounds.Y,
                    screenBounds.Width,
                    screenBounds.Height,
                    Win32.SWP_NOACTIVATE | Win32.SWP_SHOWWINDOW | Win32.SWP_FRAMECHANGED);
            }
        }

        public void PositionContainerWindow(IntPtr hwndContainer, Rectangle screenBounds)
        {
            if (hwndContainer == IntPtr.Zero) return;

            IntPtr host = VeilHostHandle;
            if (host != IntPtr.Zero && Win32.IsWindow(host))
            {
                Win32.POINT pt = new Win32.POINT(screenBounds.X, screenBounds.Y);
                Win32.ScreenToClient(host, ref pt);
                Win32.SetWindowPos(
                    hwndContainer,
                    IntPtr.Zero,
                    pt.X,
                    pt.Y,
                    screenBounds.Width,
                    screenBounds.Height,
                    Win32.SWP_NOZORDER | Win32.SWP_NOACTIVATE | Win32.SWP_SHOWWINDOW);
            }
            else
            {
                Win32.SetWindowPos(
                    hwndContainer,
                    Win32.HWND_BOTTOM,
                    screenBounds.X,
                    screenBounds.Y,
                    screenBounds.Width,
                    screenBounds.Height,
                    Win32.SWP_NOACTIVATE | Win32.SWP_SHOWWINDOW);
            }
        }

        public void AttachVeilWindow(IntPtr hwndVeil, Rectangle screenBounds, byte alpha, bool visible)
        {
            if (hwndVeil == IntPtr.Zero) return;

            IntPtr veilHost = VeilHostHandle;
            uint visFlag = (visible && alpha > 0) ? Win32.SWP_SHOWWINDOW : Win32.SWP_HIDEWINDOW;

            if (veilHost != IntPtr.Zero && Win32.IsWindow(veilHost))
            {
                IntPtr currentParent = Win32.GetParent(hwndVeil);
                if (currentParent != veilHost)
                {
                    long style = Win32.GetWindowLongPtr(hwndVeil, Win32.GWL_STYLE).ToInt64();
                    style = (style & ~(long)Win32.WS_POPUP) | Win32.WS_CHILD | Win32.WS_CLIPSIBLINGS;
                    if (visible && alpha > 0) style |= Win32.WS_VISIBLE;
                    else style &= ~(long)Win32.WS_VISIBLE;
                    Win32.SetWindowLongPtr(hwndVeil, Win32.GWL_STYLE, new IntPtr(style));

                    Win32.SetParent(hwndVeil, veilHost);
                }

                long exStyle = Win32.GetWindowLongPtr(hwndVeil, Win32.GWL_EXSTYLE).ToInt64();
                exStyle |= Win32.WS_EX_LAYERED | Win32.WS_EX_TRANSPARENT | Win32.WS_EX_TOOLWINDOW | Win32.WS_EX_NOACTIVATE;
                Win32.SetWindowLongPtr(hwndVeil, Win32.GWL_EXSTYLE, new IntPtr(exStyle));

                Win32.SetLayeredWindowAttributes(hwndVeil, 0, alpha, Win32.LWA_ALPHA);

                Win32.POINT pt = new Win32.POINT(screenBounds.X, screenBounds.Y);
                Win32.ScreenToClient(veilHost, ref pt);

                Win32.SetWindowPos(
                    hwndVeil,
                    Win32.HWND_TOP,
                    pt.X,
                    pt.Y,
                    screenBounds.Width,
                    screenBounds.Height,
                    Win32.SWP_NOACTIVATE | Win32.SWP_FRAMECHANGED | visFlag);
            }
            else
            {
                long exStyle = Win32.GetWindowLongPtr(hwndVeil, Win32.GWL_EXSTYLE).ToInt64();
                exStyle |= Win32.WS_EX_LAYERED | Win32.WS_EX_TRANSPARENT | Win32.WS_EX_TOOLWINDOW | Win32.WS_EX_NOACTIVATE;
                Win32.SetWindowLongPtr(hwndVeil, Win32.GWL_EXSTYLE, new IntPtr(exStyle));
                Win32.SetLayeredWindowAttributes(hwndVeil, 0, alpha, Win32.LWA_ALPHA);

                Win32.SetWindowPos(
                    hwndVeil,
                    Win32.HWND_BOTTOM,
                    screenBounds.X,
                    screenBounds.Y,
                    screenBounds.Width,
                    screenBounds.Height,
                    Win32.SWP_NOACTIVATE | Win32.SWP_FRAMECHANGED | visFlag);
            }
        }

        public void PositionVeilWindow(IntPtr hwndVeil, Rectangle screenBounds, bool visible)
        {
            if (hwndVeil == IntPtr.Zero) return;

            IntPtr veilHost = VeilHostHandle;
            uint visFlag = visible ? Win32.SWP_SHOWWINDOW : Win32.SWP_HIDEWINDOW;

            if (veilHost != IntPtr.Zero && Win32.IsWindow(veilHost))
            {
                Win32.POINT pt = new Win32.POINT(screenBounds.X, screenBounds.Y);
                Win32.ScreenToClient(veilHost, ref pt);
                Win32.SetWindowPos(
                    hwndVeil,
                    IntPtr.Zero,
                    pt.X,
                    pt.Y,
                    screenBounds.Width,
                    screenBounds.Height,
                    Win32.SWP_NOZORDER | Win32.SWP_NOACTIVATE | visFlag);
            }
            else
            {
                Win32.SetWindowPos(
                    hwndVeil,
                    Win32.HWND_BOTTOM,
                    screenBounds.X,
                    screenBounds.Y,
                    screenBounds.Width,
                    screenBounds.Height,
                    Win32.SWP_NOACTIVATE | visFlag);
            }
        }

        public void RestackDesktopLayers(IList<IntPtr> containerHandles, IList<IntPtr> visibleVeilHandles)
        {
            IntPtr host = VeilHostHandle;
            if (host != IntPtr.Zero && Win32.IsWindow(host))
            {
                // Order inside Progman / DefView host from top to bottom:
                // 1. ContainerForm hollow frames (titlebar + resize borders + scrollbar)
                // 2. Visible ContainerVeilForm click-through wallpaper overlays
                // 3. SHELLDLL_DefView (SysListView32 desktop icons)
                // 4. WorkerW (desktop wallpaper)
                IntPtr prev = Win32.HWND_TOP;

                if (containerHandles != null)
                {
                    for (int i = 0; i < containerHandles.Count; i++)
                    {
                        IntPtr fh = containerHandles[i];
                        if (fh != IntPtr.Zero && Win32.IsWindow(fh))
                        {
                            Win32.SetWindowPos(fh, prev, 0, 0, 0, 0, Win32.SWP_NOMOVE | Win32.SWP_NOSIZE | Win32.SWP_NOACTIVATE | Win32.SWP_SHOWWINDOW);
                            prev = fh;
                        }
                    }
                }

                if (visibleVeilHandles != null)
                {
                    for (int i = 0; i < visibleVeilHandles.Count; i++)
                    {
                        IntPtr vh = visibleVeilHandles[i];
                        if (vh != IntPtr.Zero && Win32.IsWindow(vh))
                        {
                            Win32.SetWindowPos(vh, prev, 0, 0, 0, 0, Win32.SWP_NOMOVE | Win32.SWP_NOSIZE | Win32.SWP_NOACTIVATE | Win32.SWP_SHOWWINDOW);
                            prev = vh;
                        }
                    }
                }
            }
            else if (containerHandles != null)
            {
                for (int i = 0; i < containerHandles.Count; i++)
                {
                    IntPtr fh = containerHandles[i];
                    if (fh != IntPtr.Zero && Win32.IsWindow(fh))
                    {
                        Win32.SetWindowPos(fh, Win32.HWND_BOTTOM, 0, 0, 0, 0, Win32.SWP_NOMOVE | Win32.SWP_NOSIZE | Win32.SWP_NOACTIVATE);
                    }
                }
            }
        }

        public bool IsZOrderHealthy(IList<IntPtr> containerHandles, IList<IntPtr> visibleVeilHandles)
        {
            IntPtr host = VeilHostHandle;
            if (host == IntPtr.Zero || !Win32.IsWindow(host)) return true;

            HashSet<IntPtr> mustBeAboveDefView = new HashSet<IntPtr>();

            if (containerHandles != null)
            {
                for (int i = 0; i < containerHandles.Count; i++)
                {
                    IntPtr fh = containerHandles[i];
                    if (fh == IntPtr.Zero || !Win32.IsWindow(fh)) return false;
                    if (Win32.GetParent(fh) != host) return false;
                    if (!Win32.IsWindowVisible(fh)) return false;
                    mustBeAboveDefView.Add(fh);
                }
            }

            if (visibleVeilHandles != null)
            {
                for (int i = 0; i < visibleVeilHandles.Count; i++)
                {
                    IntPtr vh = visibleVeilHandles[i];
                    if (vh == IntPtr.Zero || !Win32.IsWindow(vh)) return false;
                    if (Win32.GetParent(vh) != host) return false;
                    if (!Win32.IsWindowVisible(vh)) return false;
                    mustBeAboveDefView.Add(vh);
                }
            }

            if (mustBeAboveDefView.Count > 0 && _hShellDefView != IntPtr.Zero)
            {
                bool seenDefView = false;
                IntPtr cur = Win32.GetWindow(host, Win32.GW_CHILD);
                while (cur != IntPtr.Zero)
                {
                    if (cur == _hShellDefView)
                    {
                        seenDefView = true;
                    }
                    else if (mustBeAboveDefView.Contains(cur) && seenDefView)
                    {
                        return false;
                    }
                    cur = Win32.GetWindow(cur, Win32.GW_HWNDNEXT);
                }
            }

            return true;
        }

        public void EnsureDesktopArrangementMode(bool disableSnapToGrid)
        {
            const uint FWF_AUTOARRANGE = 0x00000001;
            const uint FWF_SNAPTOGRID = 0x00000004;
            const int CMD_TOGGLE_AUTOARRANGE = 0x7051;
            const int CMD_TOGGLE_SNAPTOGRID = 0x7052;

            if (_hListView != IntPtr.Zero && Win32.IsWindow(_hListView) &&
                _hShellDefView != IntPtr.Zero && Win32.IsWindow(_hShellDefView))
            {
                long style = Win32.GetWindowLongPtr(_hListView, Win32.GWL_STYLE).ToInt64();
                if ((style & Win32.LVS_AUTOARRANGE) != 0)
                {
                    Win32.SendMessage(_hShellDefView, Win32.WM_COMMAND, new IntPtr(CMD_TOGGLE_AUTOARRANGE), IntPtr.Zero);
                }

                if (disableSnapToGrid)
                {
                    int exStyle = Win32.SendMessage(_hListView, Win32.LVM_GETEXTENDEDLISTVIEWSTYLE, IntPtr.Zero, IntPtr.Zero).ToInt32();
                    if ((exStyle & Win32.LVS_EX_SNAPTOGRID) != 0)
                    {
                        Win32.SendMessage(_hShellDefView, Win32.WM_COMMAND, new IntPtr(CMD_TOGGLE_SNAPTOGRID), IntPtr.Zero);
                    }
                }
            }

            try
            {
                Type shellWindowsType = Type.GetTypeFromCLSID(CLSID_ShellWindows);
                if (shellWindowsType != null)
                {
                    object shellWindows = Activator.CreateInstance(shellWindowsType);
                    if (shellWindows != null)
                    {
                        try
                        {
                            object[] args = new object[] { null, null, 8 /* SWC_DESKTOP */, 0, 1 /* SWFO_NEEDDISPATCH */ };
                            ParameterModifier pm = new ParameterModifier(5);
                            pm[0] = true;
                            pm[1] = true;
                            pm[3] = true;
                            object desktopWindow = shellWindowsType.InvokeMember(
                                "FindWindowSW",
                                BindingFlags.InvokeMethod,
                                null,
                                shellWindows,
                                args,
                                new ParameterModifier[] { pm },
                                null,
                                null);

                            if (desktopWindow != null)
                            {
                                try
                                {
                                    object doc = desktopWindow.GetType().InvokeMember("Document", BindingFlags.GetProperty, null, desktopWindow, null);
                                    if (doc != null)
                                    {
                                        try
                                        {
                                            object flagsObj = doc.GetType().InvokeMember("FolderFlags", BindingFlags.GetProperty, null, doc, null);
                                            uint currentFlags = Convert.ToUInt32(flagsObj);
                                            uint desiredFlags = currentFlags & ~FWF_AUTOARRANGE;
                                            if (disableSnapToGrid)
                                            {
                                                desiredFlags &= ~FWF_SNAPTOGRID;
                                            }
                                            if (desiredFlags != currentFlags)
                                            {
                                                doc.GetType().InvokeMember("FolderFlags", BindingFlags.SetProperty, null, doc, new object[] { unchecked((int)desiredFlags) });
                                            }
                                        }
                                        finally
                                        {
                                            if (Marshal.IsComObject(doc)) Marshal.ReleaseComObject(doc);
                                        }
                                    }
                                }
                                finally
                                {
                                    if (Marshal.IsComObject(desktopWindow)) Marshal.ReleaseComObject(desktopWindow);
                                }
                            }
                        }
                        finally
                        {
                            if (Marshal.IsComObject(shellWindows)) Marshal.ReleaseComObject(shellWindows);
                        }
                    }
                }
            }
            catch
            {
            }

            if (_hListView != IntPtr.Zero && Win32.IsWindow(_hListView))
            {
                long style = Win32.GetWindowLongPtr(_hListView, Win32.GWL_STYLE).ToInt64();
                if ((style & Win32.LVS_AUTOARRANGE) != 0)
                {
                    Win32.SetWindowLongPtr(_hListView, Win32.GWL_STYLE, new IntPtr(style & ~Win32.LVS_AUTOARRANGE));
                }

                if (disableSnapToGrid)
                {
                    int exStyle = Win32.SendMessage(_hListView, Win32.LVM_GETEXTENDEDLISTVIEWSTYLE, IntPtr.Zero, IntPtr.Zero).ToInt32();
                    if ((exStyle & Win32.LVS_EX_SNAPTOGRID) != 0)
                    {
                        Win32.SendMessage(
                            _hListView,
                            Win32.LVM_SETEXTENDEDLISTVIEWSTYLE,
                            new IntPtr(Win32.LVS_EX_SNAPTOGRID),
                            IntPtr.Zero);
                    }
                }
            }
        }

        public void EnsureArrangementFlagsIfNeeded(bool disableSnapToGrid)
        {
            if (_hListView == IntPtr.Zero || !Win32.IsWindow(_hListView)) return;

            bool needsUpdate = false;
            long style = Win32.GetWindowLongPtr(_hListView, Win32.GWL_STYLE).ToInt64();
            if ((style & Win32.LVS_AUTOARRANGE) != 0) needsUpdate = true;

            if (disableSnapToGrid)
            {
                int exStyle = Win32.SendMessage(_hListView, Win32.LVM_GETEXTENDEDLISTVIEWSTYLE, IntPtr.Zero, IntPtr.Zero).ToInt32();
                if ((exStyle & Win32.LVS_EX_SNAPTOGRID) != 0) needsUpdate = true;
            }

            if (needsUpdate)
            {
                EnsureDesktopArrangementMode(disableSnapToGrid);
            }
        }

        private static bool TryAcquireDesktopFolderView(out IFolderViewCom folderView, List<object> comToRelease)
        {
            folderView = null;
            try
            {
                Type shellWindowsType = Type.GetTypeFromCLSID(CLSID_ShellWindows);
                if (shellWindowsType == null) return false;

                object shellWindows = Activator.CreateInstance(shellWindowsType);
                if (shellWindows == null) return false;
                comToRelease.Add(shellWindows);

                object[] args = new object[] { null, null, 8 /* SWC_DESKTOP */, 0, 1 /* SWFO_NEEDDISPATCH */ };
                ParameterModifier pm = new ParameterModifier(5);
                pm[0] = true;
                pm[1] = true;
                pm[3] = true;

                object desktopDisp = shellWindowsType.InvokeMember(
                    "FindWindowSW",
                    BindingFlags.InvokeMethod,
                    null,
                    shellWindows,
                    args,
                    new ParameterModifier[] { pm },
                    null,
                    null);

                if (desktopDisp == null) return false;
                comToRelease.Add(desktopDisp);

                IServiceProviderCom sp = desktopDisp as IServiceProviderCom;
                if (sp == null) return false;

                Guid sid = SID_STopLevelBrowser;
                Guid iidBrowser = IID_IShellBrowser;
                object browserObj;
                if (sp.QueryService(ref sid, ref iidBrowser, out browserObj) < 0 || browserObj == null) return false;
                comToRelease.Add(browserObj);

                IShellBrowserCom sb = browserObj as IShellBrowserCom;
                if (sb == null) return false;

                object shellViewObj;
                if (sb.QueryActiveShellView(out shellViewObj) < 0 || shellViewObj == null) return false;
                comToRelease.Add(shellViewObj);

                folderView = shellViewObj as IFolderViewCom;
                return folderView != null;
            }
            catch
            {
                folderView = null;
                return false;
            }
        }

        private static void ReleaseComList(List<object> list)
        {
            for (int i = list.Count - 1; i >= 0; i--)
            {
                object obj = list[i];
                if (obj != null && Marshal.IsComObject(obj))
                {
                    try { Marshal.ReleaseComObject(obj); } catch { }
                }
            }
            list.Clear();
        }

        public bool TryReadDesktopIcons(int configuredIconSizePx, int spacingPercent, out List<DesktopIconState> icons)
        {
            icons = null;
            if (!IsAvailable) return false;

            List<object> comCleanup = new List<object>();
            try
            {
                IFolderViewCom fv;
                if (!TryAcquireDesktopFolderView(out fv, comCleanup))
                {
                    return false;
                }

                int count;
                if (fv.ItemCount(Win32.SVGIO_ALLVIEW, out count) < 0 || count < 0 || count > 4096)
                {
                    return false;
                }
                if (count == 0)
                {
                    icons = new List<DesktopIconState>();
                    return true;
                }

                Guid iidFolder = IID_IShellFolder;
                object folderObj;
                if (fv.GetFolder(ref iidFolder, out folderObj) < 0 || folderObj == null) return false;
                comCleanup.Add(folderObj);

                int effectiveLogicalSize = configuredIconSizePx;
                if (effectiveLogicalSize <= 0)
                {
                    IFolderView2Com fv2 = fv as IFolderView2Com;
                    int vm;
                    int liveSz;
                    if (fv2 != null && fv2.GetViewModeAndIconSize(out vm, out liveSz) >= 0 && liveSz >= 16 && liveSz <= 256)
                    {
                        effectiveLogicalSize = liveSz;
                    }
                    else
                    {
                        effectiveLogicalSize = 48;
                    }
                }

                double dpiScale = Win32.GetDpiScaleForWindow(_hListView);
                IconMetrics propMetrics = ContainerLayout.ComputeProportionalIconMetrics(effectiveLogicalSize, dpiScale, spacingPercent);
                int excessInsetX;
                int insetY;
                MeasureLiveListViewIconInsets(propMetrics, dpiScale, out excessInsetX, out insetY);
                int cellBoxW = Math.Max(28, propMetrics.CellWidth);
                int boxH = Math.Max(32, propMetrics.CellHeight - 4);

                List<DesktopIconState> rawItems = new List<DesktopIconState>(count);
                for (int i = 0; i < count; i++)
                {
                    IntPtr pidl;
                    if (fv.Item(i, out pidl) < 0 || pidl == IntPtr.Zero) return false;

                    try
                    {
                        DesktopIconState item = new DesktopIconState();
                        if (!TryReadItemIdentity(folderObj, pidl, item)) return false;

                        Win32.POINT pos;
                        if (fv.GetItemPosition(pidl, out pos) < 0 ||
                            !Win32.ClientToScreen(_hListView, ref pos)) return false;

                        IntPtr itemState;
                        if (Win32.SendMessageTimeout(
                            _hListView,
                            Win32.LVM_GETITEMSTATE,
                            new IntPtr(i),
                            new IntPtr(Win32.LVIS_SELECTED),
                            Win32.SMTO_ABORTIFHUNG, 200, out itemState) == IntPtr.Zero) return false;

                        item.Index = i;
                        item.X = pos.X;
                        item.Y = pos.Y;
                        item.Bounds = new Rectangle(pos.X + excessInsetX, pos.Y + insetY, cellBoxW, boxH);
                        item.IsSelected = (itemState.ToInt32() & Win32.LVIS_SELECTED) != 0;
                        item.HasSelectionState = true;
                        rawItems.Add(item);
                    }
                    finally
                    {
                        Marshal.FreeCoTaskMem(pidl);
                    }
                }

                int finalCount;
                if (fv.ItemCount(Win32.SVGIO_ALLVIEW, out finalCount) < 0 ||
                    !TryFinalizeIconSnapshot(rawItems, finalCount)) return false;
                icons = rawItems;
                return true;
            }
            catch (COMException ex)
            {
                Trace.TraceWarning("Could not read the desktop icons: {0}", ex.Message);
                return false;
            }
            finally
            {
                ReleaseComList(comCleanup);
            }

        }

        internal static bool TryFinalizeIconSnapshot(List<DesktopIconState> items, int expectedCount)
        {
            if (items.Count != expectedCount) return false;

            var duplicateKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (DesktopIconState item in items)
            {
                if (!keys.Add(item.Key)) duplicateKeys.Add(item.Key);
            }
            if (duplicateKeys.Count == 0) return true;

            // Hard links share a file ID, but Explorer displays them as separate entries.
            keys.Clear();
            foreach (DesktopIconState item in items)
            {
                if (duplicateKeys.Contains(item.Key)) item.Key = "shell:" + item.ShellParsingName;
                if (!keys.Add(item.Key)) return false;
            }
            return true;
        }

        private static bool TryReadItemIdentity(object parentShellFolder, IntPtr childPidl, DesktopIconState item)
        {
            Guid iidItem = IID_IShellItem;
            IShellItemCom shellItem;
            int hr = Win32.SHCreateItemWithParent(IntPtr.Zero, parentShellFolder, childPidl, ref iidItem, out shellItem);
            if (hr < 0 || shellItem == null) return false;

            try
            {
                string displayName;
                string parsingName;
                if (shellItem.GetDisplayName(Win32.SIGDN_NORMALDISPLAY, out displayName) < 0 ||
                    string.IsNullOrEmpty(displayName) ||
                    shellItem.GetDisplayName(Win32.SIGDN_DESKTOPABSOLUTEPARSING, out parsingName) < 0 ||
                    string.IsNullOrEmpty(parsingName)) return false;

                item.Label = displayName;
                item.ShellParsingName = parsingName;
                string filePath;
                string fileKey;
                item.Key = shellItem.GetDisplayName(Win32.SIGDN_FILESYSPATH, out filePath) >= 0 &&
                    !string.IsNullOrEmpty(filePath) && TryGetFileIconKey(filePath, out fileKey)
                    ? fileKey : "shell:" + parsingName;
                return true;
            }
            finally
            {
                if (Marshal.IsComObject(shellItem))
                {
                    Marshal.ReleaseComObject(shellItem);
                }
            }
        }

        internal static bool TryGetFileIconKey(string path, out string key)
        {
            const uint shareAll = 0x7;
            const uint openExisting = 3;
            const uint openDirectoryOrReparsePoint = 0x02200000;
            const int fileIdInfo = 18;
            key = null;
            using (var handle = Win32.CreateFile(path, 0, shareAll, IntPtr.Zero, openExisting,
                openDirectoryOrReparsePoint, IntPtr.Zero))
            {
                Win32.FILE_ID_INFO info;
                if (handle.IsInvalid || !Win32.GetFileInformationByHandleEx(handle, fileIdInfo,
                    out info, (uint)Marshal.SizeOf(typeof(Win32.FILE_ID_INFO))) ||
                    (info.FileIdLow == 0 && info.FileIdHigh == 0)) return false;

                key = string.Format("file:{0:X16}:{1:X16}{2:X16}", info.VolumeSerialNumber, info.FileIdHigh, info.FileIdLow);
                return true;
            }
        }

        public bool SetIconPosition(int index, int screenX, int screenY)
        {
            bool rejected;
            return SetIconPosition(index, screenX, screenY, out rejected);
        }

        public bool SetIconPosition(int index, int screenX, int screenY, out bool offscreenRejected)
        {
            offscreenRejected = false;
            if (!IsAvailable) return false;

            bool wantsOffscreen = ContainerLayout.IsParkedPosition(screenX, screenY);
            if (wantsOffscreen)
            {
                EnsureArrangementFlagsIfNeeded(true);
            }

            SendPositionByValue(index, screenX, screenY);

            if (wantsOffscreen)
            {
                Point actual;
                if (TryReadItemScreenPositionCom(index, out actual) && !ContainerLayout.IsParkedPosition(actual.X, actual.Y))
                {
                    TryPositionViaFolderViewCom(index, screenX, screenY);
                    if (TryReadItemScreenPositionCom(index, out actual) && !ContainerLayout.IsParkedPosition(actual.X, actual.Y))
                    {
                        Rectangle vs = ContainerLayout.GetVirtualScreenSafe();
                        int negX = Math.Max(-16000, vs.Left - 4000);
                        int negY = Math.Max(-16000, vs.Top - 4000);
                        SendPositionByValue(index, negX, negY);

                        if (TryReadItemScreenPositionCom(index, out actual) && !ContainerLayout.IsParkedPosition(actual.X, actual.Y))
                        {
                            offscreenRejected = true;
                        }
                    }
                }
            }

            return true;
        }

        private void SendPositionByValue(int index, int screenX, int screenY)
        {
            Win32.POINT clientPt = new Win32.POINT(screenX, screenY);
            Win32.ScreenToClient(_hListView, ref clientPt);
            int clampedX = Math.Max(-30000, Math.Min(30000, clientPt.X));
            int clampedY = Math.Max(-30000, Math.Min(30000, clientPt.Y));
            Win32.SendMessage(_hListView, Win32.LVM_SETITEMPOSITION, new IntPtr(index), Win32.MakePointLParam(clampedX, clampedY));
        }

        private void TryPositionViaFolderViewCom(int index, int screenX, int screenY)
        {
            List<object> comCleanup = new List<object>();
            try
            {
                IFolderViewCom fv;
                if (!TryAcquireDesktopFolderView(out fv, comCleanup)) return;

                IntPtr pidl;
                if (fv.Item(index, out pidl) < 0 || pidl == IntPtr.Zero) return;
                try
                {
                    Win32.POINT clientPt = new Win32.POINT(screenX, screenY);
                    Win32.ScreenToClient(_hListView, ref clientPt);
                    fv.SelectAndPositionItems(1, new IntPtr[] { pidl }, new Win32.POINT[] { clientPt }, Win32.SVSI_POSITIONITEM);
                }
                finally
                {
                    Marshal.FreeCoTaskMem(pidl);
                }
            }
            finally
            {
                ReleaseComList(comCleanup);
            }
        }

        private bool TryReadItemScreenPositionCom(int index, out Point screenPos)
        {
            screenPos = Point.Empty;
            List<object> comCleanup = new List<object>();
            try
            {
                IFolderViewCom fv;
                if (!TryAcquireDesktopFolderView(out fv, comCleanup)) return false;

                IntPtr pidl;
                if (fv.Item(index, out pidl) < 0 || pidl == IntPtr.Zero) return false;
                try
                {
                    Win32.POINT pos;
                    if (fv.GetItemPosition(pidl, out pos) < 0) return false;
                    Win32.ClientToScreen(_hListView, ref pos);
                    screenPos = new Point(pos.X, pos.Y);
                    return true;
                }
                finally
                {
                    Marshal.FreeCoTaskMem(pidl);
                }
            }
            finally
            {
                ReleaseComList(comCleanup);
            }
        }

        public bool TryGetDesktopIconSize(out int iconSizePx)
        {
            iconSizePx = 0;
            if (!IsAvailable) return false;

            List<object> comCleanup = new List<object>();
            try
            {
                IFolderViewCom fv;
                if (!TryAcquireDesktopFolderView(out fv, comCleanup)) return false;

                IFolderView2Com fv2 = fv as IFolderView2Com;
                if (fv2 == null) return false;

                int viewMode;
                int imageSize;
                if (fv2.GetViewModeAndIconSize(out viewMode, out imageSize) >= 0 &&
                    imageSize >= 16 && imageSize <= 256)
                {
                    iconSizePx = imageSize;
                    return true;
                }
                return false;
            }
            catch
            {
                iconSizePx = 0;
                return false;
            }
            finally
            {
                ReleaseComList(comCleanup);
            }
        }

        public bool SetDesktopIconSize(int iconSizePx, bool disableSnapToGrid)
        {
            if (iconSizePx <= 0 || !IsAvailable) return false;

            int clampedSize = Math.Max(16, Math.Min(256, iconSizePx));
            bool applied = false;

            List<object> comCleanup = new List<object>();
            try
            {
                IFolderViewCom fv;
                if (!TryAcquireDesktopFolderView(out fv, comCleanup)) return false;

                IFolderView2Com fv2 = fv as IFolderView2Com;
                if (fv2 == null) return false;

                int curMode;
                int curSize;
                if (fv2.GetViewModeAndIconSize(out curMode, out curSize) >= 0 &&
                    curMode == Win32.FVM_ICON &&
                    curSize == clampedSize)
                {
                    applied = true;
                }
                else
                {
                    int hr = fv2.SetViewModeAndIconSize(Win32.FVM_ICON, clampedSize);
                    applied = (hr >= 0);
                }
            }
            catch
            {
                applied = false;
            }
            finally
            {
                ReleaseComList(comCleanup);
            }

            if (applied)
            {
                EnsureDesktopArrangementMode(disableSnapToGrid);
            }

            return applied;
        }

        public void ApplyDesktopIconSpacing(int cellWidth, int cellHeight, bool forceApply)
        {
            // Intentionally do not send LVM_SETICONSPACING to Explorer's desktop SysListView32:
            // mutating global ListView icon spacing causes comctl32 / CDefView to rescale and displace
            // existing desktop icons between sync polls. Container icon spacing is positioned directly
            // with 1px precision via LVM_SETITEMPOSITION while Auto-Arrange and Snap-to-Grid are off.
        }

        public IconMetrics MeasureIconMetrics(IList<DesktopIconState> currentIcons)
        {
            return MeasureIconMetrics(currentIcons, 0, 100, false);
        }

        public IconMetrics MeasureIconMetrics(IList<DesktopIconState> currentIcons, int configuredIconSizePx, int spacingPercent, bool forceApplyListViewSpacing)
        {
            int effectiveLogicalSize = configuredIconSizePx;
            if (effectiveLogicalSize <= 0)
            {
                int liveSize;
                if (IsAvailable && TryGetDesktopIconSize(out liveSize))
                {
                    effectiveLogicalSize = liveSize;
                }
                else
                {
                    effectiveLogicalSize = 48;
                }
            }

            double dpiScale = IsAvailable ? Win32.GetDpiScaleForWindow(_hListView) : 1.0;
            IconMetrics metrics = ContainerLayout.ComputeProportionalIconMetrics(effectiveLogicalSize, dpiScale, spacingPercent);

            if (IsAvailable)
            {
                int insetX;
                int insetY;
                MeasureLiveListViewIconInsets(metrics, dpiScale, out insetX, out insetY);
                metrics.ListViewInsetX = insetX;
                metrics.ListViewInsetY = insetY;
            }

            return metrics;
        }

        private void MeasureLiveListViewIconInsets(IconMetrics propMetrics, double dpiScale, out int insetX, out int insetY)
        {
            int targetCellW = Math.Max(28, propMetrics.CellWidth);
            int actualSpacingX = targetCellW;
            if (IsAvailable)
            {
                int rawSpacing = Win32.SendMessage(_hListView, Win32.LVM_GETITEMSPACING, IntPtr.Zero, IntPtr.Zero).ToInt32();
                int sx = rawSpacing & 0xFFFF;
                if (sx > targetCellW && sx <= 400)
                {
                    actualSpacingX = sx;
                }
            }
            // Only subtract excess Explorer cell width beyond our proportional cellW, preserving the icon's own label/hover-box margin
            insetX = Math.Max(0, (actualSpacingX - targetCellW) / 2);
            insetY = 0;
        }

        public void Dispose()
        {
        }
    }
}
