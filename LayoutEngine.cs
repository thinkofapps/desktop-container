using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace DesktopContainer
{
    public static class ContainerLayout
    {
        public const int TitleBarHeight = 32;
        public const int ResizeBorderThickness = 7;
        public const int MinContainerWidth = 160;
        public const int MinContainerHeight = 140;
        public const int TitleButtonSize = 22;
        public const int TitleButtonGap = 4;
        public const int ScrollBarWidth = 8;
        public const int MinContainerGap = 5;
        public const int FrameBorderThickness = 6;

        public static IconMetrics ComputeProportionalIconMetrics(int logicalIconSizePx, double dpiScale, int spacingPercent)
        {
            int logical = logicalIconSizePx > 0 ? Math.Max(16, Math.Min(256, logicalIconSizePx)) : 48;
            double scale = (dpiScale > 0.5 && dpiScale <= 6.0) ? dpiScale : 1.0;
            int pct = spacingPercent > 0 ? Math.Max(60, Math.Min(160, spacingPercent)) : 100;
            double gapFactor = pct / 100.0;

            int physIcon = Math.Max(16, (int)Math.Round(logical * scale));

            // Horizontal and vertical gaps scale proportionally with icon size
            int horizGap = Math.Max((int)Math.Round(8.0 * scale), (int)Math.Round((20.0 + logical * 0.28) * scale * gapFactor));
            int vertLabelAndGap = Math.Max((int)Math.Round(16.0 * scale), (int)Math.Round((30.0 + logical * 0.24) * scale * gapFactor));

            int cellW = Math.Max(28, physIcon + horizGap);
            int cellH = Math.Max(32, physIcon + vertLabelAndGap);

            IconMetrics m = new IconMetrics();
            m.CellWidth = cellW;
            m.CellHeight = cellH;
            m.AnchorOffsetX = Math.Max(2, (cellW - physIcon) / 2);
            m.AnchorOffsetY = Math.Max(2, (int)Math.Round((2.0 + logical * 0.04) * scale));
            m.LogicalIconSize = logical;
            m.PhysicalIconSize = physIcon;
            m.ListViewInsetX = 0;
            m.ListViewInsetY = 0;
            return m;
        }

        public const int LeftBorderStrokeInset = 2;

        public static int ComputeLeftCellMargin(int pad)
        {
            int clampedPad = Math.Max(4, pad);
            // proportional clearance
            // return FrameBorderThickness + Math.Max(4, (clampedPad + 1) / 2);
            // fixed clearance
            return FrameBorderThickness + 20;
        }

        public static int ComputeEffectiveIconPadding(int basePadding, int logicalIconSizePx, int spacingPercent)
        {
            int padBase = basePadding > 0 ? basePadding : 14;
            if (logicalIconSizePx <= 0 && (spacingPercent <= 0 || spacingPercent == 100))
            {
                return Math.Max(4, Math.Min(32, padBase));
            }
            int logical = logicalIconSizePx > 0 ? Math.Max(16, Math.Min(256, logicalIconSizePx)) : 48;
            int pct = spacingPercent > 0 ? Math.Max(60, Math.Min(160, spacingPercent)) : 100;
            // Match the proportional icon gap (e.g. 24px -> 10px, 32px -> 12px, 48px -> 14px, 64px -> 18px, 96px -> 24px)
            double baseAtSize = 6.0 + logical * 0.18;
            double userScale = (padBase / 12.0) * (pct / 100.0);
            int scaled = (int)Math.Round(baseAtSize * userScale);
            return Math.Max(4, Math.Min(32, scaled));
        }

        public static Rectangle GetVeilBounds(ContainerModel c, IconMetrics metrics, int padding, bool autoExpand)
        {
            int w = Math.Max(MinContainerWidth, c.Width);
            int h = Math.Max(MinContainerHeight, c.Height);
            ContainerGridInfo grid = ComputeContainerGridInfo(c, metrics, padding, autoExpand);
            int rightMargin = grid.HasOverflow ? (ResizeBorderThickness + ScrollBarWidth + 4) : FrameBorderThickness;
            int innerX = c.X + FrameBorderThickness;
            int innerY = c.Y + TitleBarHeight + 1;
            int innerW = Math.Max(8, w - FrameBorderThickness - rightMargin);
            int innerH = Math.Max(8, h - TitleBarHeight - 1 - FrameBorderThickness);
            return new Rectangle(innerX, innerY, innerW, innerH);
        }

        public static List<Rectangle> GetDesktopAreasSafe()
        {
            List<Rectangle> areas = new List<Rectangle>();
            try
            {
                Screen[] screens = Screen.AllScreens;
                if (screens != null)
                {
                    for (int i = 0; i < screens.Length; i++)
                    {
                        Rectangle wa = screens[i].WorkingArea;
                        if (wa.Width > 0 && wa.Height > 0)
                        {
                            areas.Add(wa);
                        }
                    }
                }
            }
            catch
            {
            }
            if (areas.Count == 0)
            {
                areas.Add(new Rectangle(0, 0, 1920, 1040));
            }
            return areas;
        }

        public static Rectangle SelectDesktopArea(Point targetCenter, IList<Rectangle> desktopAreas)
        {
            if (desktopAreas == null || desktopAreas.Count == 0)
            {
                return GetDesktopAreasSafe()[0];
            }

            for (int i = 0; i < desktopAreas.Count; i++)
            {
                if (desktopAreas[i].Contains(targetCenter))
                {
                    return desktopAreas[i];
                }
            }

            Rectangle best = desktopAreas[0];
            long bestDistSq = long.MaxValue;
            for (int i = 0; i < desktopAreas.Count; i++)
            {
                Rectangle a = desktopAreas[i];
                int cx = Math.Max(a.Left, Math.Min(a.Right, targetCenter.X));
                int cy = Math.Max(a.Top, Math.Min(a.Bottom, targetCenter.Y));
                long dx = (long)targetCenter.X - cx;
                long dy = (long)targetCenter.Y - cy;
                long distSq = dx * dx + dy * dy;
                if (distSq < bestDistSq)
                {
                    bestDistSq = distSq;
                    best = a;
                }
            }
            return best;
        }

        public static Rectangle ClampToArea(Rectangle rect, Rectangle area)
        {
            int w = Math.Min(rect.Width, area.Width);
            int h = Math.Min(rect.Height, area.Height);
            int x = Math.Max(area.Left, Math.Min(area.Right - w, rect.X));
            int y = Math.Max(area.Top, Math.Min(area.Bottom - h, rect.Y));
            return new Rectangle(x, y, w, h);
        }

        public static bool ViolatesGap(Rectangle a, Rectangle b, int minGap)
        {
            Rectangle expandedB = new Rectangle(b.X - minGap, b.Y - minGap, b.Width + minGap * 2, b.Height + minGap * 2);
            return a.IntersectsWith(expandedB);
        }

        public static bool IsValidPlacement(Rectangle candidate, IList<ContainerModel> containers, string ignoreId, Rectangle desktopArea, int minGap)
        {
            if (candidate.Width <= 0 || candidate.Height <= 0) return false;
            if (candidate.Left < desktopArea.Left || candidate.Top < desktopArea.Top ||
                candidate.Right > desktopArea.Right || candidate.Bottom > desktopArea.Bottom)
            {
                return false;
            }

            if (containers != null)
            {
                for (int i = 0; i < containers.Count; i++)
                {
                    ContainerModel other = containers[i];
                    if (other == null) continue;
                    if (!string.IsNullOrEmpty(ignoreId) && string.Equals(other.Id, ignoreId, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }
                    if (ViolatesGap(candidate, other.Bounds, minGap))
                    {
                        return false;
                    }
                }
            }
            return true;
        }

        public static Rectangle GetVirtualScreenSafe()
        {
            try
            {
                Rectangle vs = SystemInformation.VirtualScreen;
                if (vs.Width > 0 && vs.Height > 0) return vs;
            }
            catch
            {
            }
            return new Rectangle(0, 0, 1920, 1080);
        }

        public static Point GetParkPosition()
        {
            Rectangle vs = GetVirtualScreenSafe();
            int px = Math.Min(28000, Math.Max(12000, vs.Right + 4000));
            int py = Math.Min(28000, Math.Max(12000, vs.Bottom + 4000));
            return new Point(px, py);
        }

        public static bool IsParkedPosition(int x, int y)
        {
            Rectangle vs = GetVirtualScreenSafe();
            return x >= vs.Right + 1500 || y >= vs.Bottom + 1500 ||
                   x <= vs.Left - 1500 || y <= vs.Top - 1500;
        }

        public static Rectangle GetTitleBarRect(ContainerModel container)
        {
            return new Rectangle(container.X, container.Y, container.Width, Math.Min(TitleBarHeight, container.Height));
        }

        public static Rectangle GetMenuButtonRect(ContainerModel container)
        {
            int rightPad = 8;
            int y = container.Y + (TitleBarHeight - TitleButtonSize) / 2;
            int x = container.X + container.Width - rightPad - TitleButtonSize;
            return new Rectangle(x, y, TitleButtonSize, TitleButtonSize);
        }

        public static Rectangle GetFallbackButtonRect(ContainerModel container)
        {
            Rectangle menuRect = GetMenuButtonRect(container);
            return new Rectangle(menuRect.Left - TitleButtonGap - TitleButtonSize, menuRect.Top, TitleButtonSize, TitleButtonSize);
        }

        public static Rectangle GetScrollBarTrackRect(ContainerModel container)
        {
            int x = container.X + container.Width - ResizeBorderThickness - ScrollBarWidth - 2;
            int y = container.Y + TitleBarHeight + 8;
            int h = Math.Max(20, container.Height - TitleBarHeight - 16);
            return new Rectangle(x, y, ScrollBarWidth, h);
        }

        public static Rectangle GetScrollBarThumbRect(ContainerModel container, ContainerGridInfo grid)
        {
            if (!grid.HasOverflow || grid.TotalRows <= 0) return Rectangle.Empty;

            Rectangle track = GetScrollBarTrackRect(container);
            float ratio = Math.Min(1f, Math.Max(0.15f, (float)grid.VisibleRows / grid.TotalRows));
            int thumbH = Math.Max(20, (int)Math.Round(track.Height * ratio));
            if (thumbH >= track.Height) thumbH = track.Height;

            int travel = Math.Max(0, track.Height - thumbH);
            int thumbY = track.Top;
            if (grid.MaxScrollRow > 0 && travel > 0)
            {
                thumbY = track.Top + (int)Math.Round(travel * ((double)grid.ClampedScrollRow / grid.MaxScrollRow));
            }
            return new Rectangle(track.Left + 1, thumbY, Math.Max(4, track.Width - 2), thumbH);
        }

        public static ContainerGridInfo ComputeContainerGridInfo(ContainerModel container, IconMetrics metrics, int padding, bool autoExpand)
        {
            ContainerGridInfo info = new ContainerGridInfo();
            if (container == null) return info;

            int pad = Math.Max(4, padding);
            int edgeMargin = ComputeLeftCellMargin(pad);
            int cellW = Math.Max(28, metrics.CellWidth);
            int cellH = Math.Max(32, metrics.CellHeight);

            int iconCount = container.Icons != null ? container.Icons.Count : 0;

            int usableWidth = Math.Max(cellW, container.Width - edgeMargin * 2);
            int cols = Math.Max(1, usableWidth / cellW);
            int interiorHeight = Math.Max(0, container.Height - TitleBarHeight - pad - FrameBorderThickness);
            int visibleRows = Math.Max(1, interiorHeight / cellH);

            int totalRows = iconCount > 0 ? (iconCount + cols - 1) / cols : 0;

            if (totalRows > visibleRows)
            {
                int usableWidthWithBar = Math.Max(cellW, container.Width - edgeMargin * 2 - ScrollBarWidth - 4);
                cols = Math.Max(1, usableWidthWithBar / cellW);
                totalRows = iconCount > 0 ? (iconCount + cols - 1) / cols : 0;
            }

            int maxScrollRow = Math.Max(0, totalRows - visibleRows);
            int clampedScroll = Math.Max(0, Math.Min(maxScrollRow, container.ScrollRow));

            info.Columns = cols;
            info.VisibleRows = visibleRows;
            info.TotalRows = totalRows;
            info.MaxScrollRow = maxScrollRow;
            info.ClampedScrollRow = clampedScroll;
            return info;
        }

        public static ContainerGridInfo ComputeContainerGridInfo(ContainerModel container, IconMetrics metrics, int padding)
        {
            return ComputeContainerGridInfo(container, metrics, padding, false);
        }

        public static HitZone HitTestContainer(ContainerModel container, Point screenPt, bool lockLayout, IconMetrics metrics, int padding, bool autoExpand)
        {
            if (container == null) return HitZone.None;
            Rectangle r = container.Bounds;
            if (!r.Contains(screenPt)) return HitZone.None;

            if (!lockLayout)
            {
                bool onLeft = screenPt.X <= r.Left + ResizeBorderThickness;
                bool onRight = screenPt.X >= r.Right - ResizeBorderThickness;
                bool onTop = screenPt.Y <= r.Top + ResizeBorderThickness;
                bool onBottom = screenPt.Y >= r.Bottom - ResizeBorderThickness;

                if (onTop && onLeft) return HitZone.ResizeTopLeft;
                if (onTop && onRight) return HitZone.ResizeTopRight;
                if (onBottom && onLeft) return HitZone.ResizeBottomLeft;
                if (onBottom && onRight) return HitZone.ResizeBottomRight;
                if (onLeft) return HitZone.ResizeLeft;
                if (onRight) return HitZone.ResizeRight;
                if (onTop) return HitZone.ResizeTop;
                if (onBottom) return HitZone.ResizeBottom;
            }

            if (screenPt.Y <= r.Top + TitleBarHeight)
            {
                if (GetMenuButtonRect(container).Contains(screenPt)) return HitZone.MenuButton;
                if (GetFallbackButtonRect(container).Contains(screenPt)) return HitZone.FallbackButton;
                return HitZone.TitleBar;
            }

            ContainerGridInfo grid = ComputeContainerGridInfo(container, metrics, padding, autoExpand);
            if (grid.HasOverflow)
            {
                Rectangle hitTrack = GetScrollBarTrackRect(container);
                hitTrack.Inflate(3, 0);
                if (hitTrack.Contains(screenPt))
                {
                    return HitZone.ScrollBar;
                }
            }

            return HitZone.Body;
        }

        public static HitZone HitTestContainer(ContainerModel container, Point screenPt, bool lockLayout)
        {
            IconMetrics fallbackMetrics = new IconMetrics { CellWidth = 86, CellHeight = 96, AnchorOffsetX = 18, AnchorOffsetY = 4 };
            return HitTestContainer(container, screenPt, lockLayout, fallbackMetrics, 12, false);
        }

        public static int ComputeRequiredWidth(ContainerModel container, IconMetrics metrics, int padding)
        {
            int pad = Math.Max(4, padding);
            int edgeMargin = ComputeLeftCellMargin(pad);
            int cellW = Math.Max(28, metrics.CellWidth);
            if (container != null && container.Icons != null && container.Icons.Count > 0)
            {
                return Math.Max(MinContainerWidth, cellW + edgeMargin * 2);
            }
            return MinContainerWidth;
        }

        public static int ComputeSingleRowMinHeight(ContainerModel container, IconMetrics metrics, int padding)
        {
            int pad = Math.Max(4, padding);
            int cellH = Math.Max(32, metrics.CellHeight);
            if (container != null && container.Icons != null && container.Icons.Count > 0)
            {
                return Math.Max(MinContainerHeight, TitleBarHeight + pad + cellH + FrameBorderThickness);
            }
            return MinContainerHeight;
        }

        public static int ComputeRequiredHeight(ContainerModel container, int width, IconMetrics metrics, int padding)
        {
            int pad = Math.Max(4, padding);
            int edgeMargin = ComputeLeftCellMargin(pad);
            int cellW = Math.Max(28, metrics.CellWidth);
            int cellH = Math.Max(32, metrics.CellHeight);
            int iconCount = (container != null && container.Icons != null) ? container.Icons.Count : 0;

            int usableWidth = Math.Max(cellW, width - edgeMargin * 2);
            int cols = Math.Max(1, usableWidth / cellW);
            int rows = iconCount > 0 ? (iconCount + cols - 1) / cols : 0;

            return Math.Max(MinContainerHeight, TitleBarHeight + pad + FrameBorderThickness + rows * cellH);
        }

        public static bool EnsureContainerFitsIcons(ContainerModel container, IconMetrics metrics, int padding, bool autoExpand)
        {
            return EnsureContainerFitsIcons(container, metrics, padding, autoExpand, null, null);
        }

        public static bool EnsureContainerFitsIcons(
            ContainerModel container,
            IconMetrics metrics,
            int padding,
            bool autoExpand,
            IList<ContainerModel> allContainers,
            IList<Rectangle> desktopAreas)
        {
            if (container == null) return false;
            bool changed = false;

            Rectangle area = desktopAreas != null && desktopAreas.Count > 0
                ? SelectDesktopArea(new Point(container.X + container.Width / 2, container.Y + container.Height / 2), desktopAreas)
                : new Rectangle(-100000, -100000, 200000, 200000);

            int maxAllowedW = ComputeMaxAllowedRight(container.X, container.Y, container.Height, allContainers, container.Id, area) - container.X;
            int minW = Math.Min(Math.Max(MinContainerWidth, maxAllowedW), ComputeRequiredWidth(container, metrics, padding));
            if (container.Width < minW)
            {
                container.Width = minW;
                changed = true;
            }

            int desiredMinH = autoExpand
                ? ComputeRequiredHeight(container, container.Width, metrics, padding)
                : ComputeSingleRowMinHeight(container, metrics, padding);

            int maxAllowedH = ComputeMaxAllowedBottom(container.X, container.Y, container.Width, allContainers, container.Id, area) - container.Y;
            int cappedMinH = allContainers != null || desktopAreas != null
                ? Math.Min(desiredMinH, Math.Max(MinContainerHeight, maxAllowedH))
                : desiredMinH;

            if (container.Height < cappedMinH)
            {
                container.Height = cappedMinH;
                changed = true;
            }
            return changed;
        }

        private static int ComputeMaxAllowedRight(int x, int y, int height, IList<ContainerModel> containers, string ignoreId, Rectangle area)
        {
            int maxRight = area.Right;
            if (containers != null)
            {
                for (int i = 0; i < containers.Count; i++)
                {
                    ContainerModel other = containers[i];
                    if (other == null || string.Equals(other.Id, ignoreId, StringComparison.OrdinalIgnoreCase)) continue;
                    bool verticalOverlap = y < other.Bounds.Bottom + MinContainerGap && (y + height + MinContainerGap) > other.Bounds.Top;
                    if (verticalOverlap && other.Bounds.Left >= x + MinContainerWidth + MinContainerGap)
                    {
                        maxRight = Math.Min(maxRight, other.Bounds.Left - MinContainerGap);
                    }
                }
            }
            return maxRight;
        }

        private static int ComputeMaxAllowedBottom(int x, int y, int width, IList<ContainerModel> containers, string ignoreId, Rectangle area)
        {
            int maxBottom = area.Bottom;
            if (containers != null)
            {
                for (int i = 0; i < containers.Count; i++)
                {
                    ContainerModel other = containers[i];
                    if (other == null || string.Equals(other.Id, ignoreId, StringComparison.OrdinalIgnoreCase)) continue;
                    bool horizontalOverlap = x < other.Bounds.Right + MinContainerGap && (x + width + MinContainerGap) > other.Bounds.Left;
                    if (horizontalOverlap && other.Bounds.Top >= y + MinContainerHeight + MinContainerGap)
                    {
                        maxBottom = Math.Min(maxBottom, other.Bounds.Top - MinContainerGap);
                    }
                }
            }
            return maxBottom;
        }

        public static Rectangle ApplyResize(Rectangle startBounds, HitZone zone, int dx, int dy)
        {
            return ApplyResize(startBounds, zone, dx, dy, MinContainerWidth, MinContainerHeight);
        }

        public static Rectangle ApplyResize(Rectangle startBounds, HitZone zone, int dx, int dy, int minWidth, int minHeight)
        {
            int left = startBounds.Left;
            int top = startBounds.Top;
            int right = startBounds.Right;
            int bottom = startBounds.Bottom;

            switch (zone)
            {
                case HitZone.ResizeLeft:
                    left += dx;
                    if (right - left < minWidth) left = right - minWidth;
                    break;
                case HitZone.ResizeRight:
                    right += dx;
                    if (right - left < minWidth) right = left + minWidth;
                    break;
                case HitZone.ResizeTop:
                    top += dy;
                    if (bottom - top < minHeight) top = bottom - minHeight;
                    break;
                case HitZone.ResizeBottom:
                    bottom += dy;
                    if (bottom - top < minHeight) bottom = top + minHeight;
                    break;
                case HitZone.ResizeTopLeft:
                    left += dx;
                    top += dy;
                    if (right - left < minWidth) left = right - minWidth;
                    if (bottom - top < minHeight) top = bottom - minHeight;
                    break;
                case HitZone.ResizeTopRight:
                    right += dx;
                    top += dy;
                    if (right - left < minWidth) right = left + minWidth;
                    if (bottom - top < minHeight) top = bottom - minHeight;
                    break;
                case HitZone.ResizeBottomLeft:
                    left += dx;
                    bottom += dy;
                    if (right - left < minWidth) left = right - minWidth;
                    if (bottom - top < minHeight) bottom = top + minHeight;
                    break;
                case HitZone.ResizeBottomRight:
                    right += dx;
                    bottom += dy;
                    if (right - left < minWidth) right = left + minWidth;
                    if (bottom - top < minHeight) bottom = top + minHeight;
                    break;
            }

            return new Rectangle(left, top, right - left, bottom - top);
        }

        public static Rectangle ApplyResizeForMode(Rectangle startBounds, HitZone zone, int dx, int dy, ContainerModel container, IconMetrics metrics, int padding, bool autoExpand)
        {
            int minW = ComputeRequiredWidth(container, metrics, padding);
            int baseMinH = ComputeSingleRowMinHeight(container, metrics, padding);
            Rectangle resized = ApplyResize(startBounds, zone, dx, dy, minW, baseMinH);

            if (autoExpand)
            {
                int reqH = ComputeRequiredHeight(container, resized.Width, metrics, padding);
                if (resized.Height < reqH)
                {
                    bool resizingTop = (zone == HitZone.ResizeTop || zone == HitZone.ResizeTopLeft || zone == HitZone.ResizeTopRight);
                    if (resizingTop)
                    {
                        resized = new Rectangle(resized.X, resized.Bottom - reqH, resized.Width, reqH);
                    }
                    else
                    {
                        resized = new Rectangle(resized.X, resized.Y, resized.Width, reqH);
                    }
                }
            }
            return resized;
        }

        public static Rectangle ResolveMoveBounds(
            Rectangle currentValid,
            Rectangle rawDesired,
            IList<ContainerModel> containers,
            string selfId,
            IList<Rectangle> desktopAreas,
            bool snapEnabled,
            int snapDistance)
        {
            Point desiredCenter = new Point(rawDesired.X + rawDesired.Width / 2, rawDesired.Y + rawDesired.Height / 2);
            Rectangle area = SelectDesktopArea(desiredCenter, desktopAreas);

            Rectangle snapped = snapEnabled && snapDistance > 0
                ? SnapMoveRect(rawDesired, containers, selfId, area, snapDistance)
                : rawDesired;

            Rectangle target = ClampToArea(snapped, area);

            if (IsValidPlacement(target, containers, selfId, area, MinContainerGap))
            {
                return target;
            }

            // If target collides with another container, slide smoothly from currentValid along X then Y
            Point curCenter = new Point(currentValid.X + currentValid.Width / 2, currentValid.Y + currentValid.Height / 2);
            Rectangle curArea = SelectDesktopArea(curCenter, desktopAreas);
            if (!IsValidPlacement(currentValid, containers, selfId, curArea, MinContainerGap))
            {
                Rectangle fallbackPlaced;
                if (FindNonOverlappingPlacement(target, containers, selfId, desktopAreas, out fallbackPlaced))
                {
                    return fallbackPlaced;
                }
                return ClampToArea(currentValid, curArea);
            }

            // Slide along curArea if cross-monitor jump collided
            Rectangle slideArea = curArea;
            Rectangle slideTarget = ClampToArea(snapped, slideArea);

            int candX = slideTarget.X;
            if (containers != null)
            {
                for (int i = 0; i < containers.Count; i++)
                {
                    ContainerModel other = containers[i];
                    if (other == null || string.Equals(other.Id, selfId, StringComparison.OrdinalIgnoreCase)) continue;
                    Rectangle ob = other.Bounds;
                    bool vertOverlap = currentValid.Top < ob.Bottom + MinContainerGap && currentValid.Bottom + MinContainerGap > ob.Top;
                    if (!vertOverlap) continue;

                    if (currentValid.Right + MinContainerGap <= ob.Left && candX + currentValid.Width + MinContainerGap > ob.Left)
                    {
                        candX = Math.Min(candX, ob.Left - MinContainerGap - currentValid.Width);
                    }
                    else if (currentValid.Left >= ob.Right + MinContainerGap && candX < ob.Right + MinContainerGap)
                    {
                        candX = Math.Max(candX, ob.Right + MinContainerGap);
                    }
                }
            }
            candX = Math.Max(slideArea.Left, Math.Min(slideArea.Right - currentValid.Width, candX));
            Rectangle afterX = new Rectangle(candX, currentValid.Y, currentValid.Width, currentValid.Height);
            if (!IsValidPlacement(afterX, containers, selfId, slideArea, MinContainerGap))
            {
                afterX = currentValid;
            }

            int candY = slideTarget.Y;
            if (containers != null)
            {
                for (int i = 0; i < containers.Count; i++)
                {
                    ContainerModel other = containers[i];
                    if (other == null || string.Equals(other.Id, selfId, StringComparison.OrdinalIgnoreCase)) continue;
                    Rectangle ob = other.Bounds;
                    bool horizOverlap = afterX.Left < ob.Right + MinContainerGap && afterX.Right + MinContainerGap > ob.Left;
                    if (!horizOverlap) continue;

                    if (afterX.Bottom + MinContainerGap <= ob.Top && candY + afterX.Height + MinContainerGap > ob.Top)
                    {
                        candY = Math.Min(candY, ob.Top - MinContainerGap - afterX.Height);
                    }
                    else if (afterX.Top >= ob.Bottom + MinContainerGap && candY < ob.Bottom + MinContainerGap)
                    {
                        candY = Math.Max(candY, ob.Bottom + MinContainerGap);
                    }
                }
            }
            candY = Math.Max(slideArea.Top, Math.Min(slideArea.Bottom - afterX.Height, candY));
            Rectangle afterXY = new Rectangle(afterX.X, candY, afterX.Width, afterX.Height);
            if (IsValidPlacement(afterXY, containers, selfId, slideArea, MinContainerGap))
            {
                return afterXY;
            }

            return afterX;
        }

        public static Rectangle ResolveResizeBounds(
            Rectangle currentValid,
            Rectangle startBounds,
            HitZone zone,
            int dx,
            int dy,
            ContainerModel self,
            IList<ContainerModel> containers,
            IconMetrics metrics,
            int padding,
            bool autoExpand,
            IList<Rectangle> desktopAreas,
            bool snapEnabled,
            int snapDistance)
        {
            string selfId = self != null ? self.Id : null;
            Point center = new Point(startBounds.X + startBounds.Width / 2, startBounds.Y + startBounds.Height / 2);
            Rectangle area = SelectDesktopArea(center, desktopAreas);

            bool moveL = (zone == HitZone.ResizeLeft || zone == HitZone.ResizeTopLeft || zone == HitZone.ResizeBottomLeft);
            bool moveR = (zone == HitZone.ResizeRight || zone == HitZone.ResizeTopRight || zone == HitZone.ResizeBottomRight);
            bool moveT = (zone == HitZone.ResizeTop || zone == HitZone.ResizeTopLeft || zone == HitZone.ResizeTopRight);
            bool moveB = (zone == HitZone.ResizeBottom || zone == HitZone.ResizeBottomLeft || zone == HitZone.ResizeBottomRight);

            int left = moveL ? startBounds.Left + dx : startBounds.Left;
            int right = moveR ? startBounds.Right + dx : startBounds.Right;
            int top = moveT ? startBounds.Top + dy : startBounds.Top;
            int bottom = moveB ? startBounds.Bottom + dy : startBounds.Bottom;

            if (snapEnabled && snapDistance > 0)
            {
                if (moveL) left = SnapEdgeX(left, true, containers, selfId, area, snapDistance);
                if (moveR) right = SnapEdgeX(right, false, containers, selfId, area, snapDistance);
                if (moveT) top = SnapEdgeY(top, true, containers, selfId, area, snapDistance);
                if (moveB) bottom = SnapEdgeY(bottom, false, containers, selfId, area, snapDistance);
            }

            // Clamp active edges to desktop bounds
            if (moveL) left = Math.Max(area.Left, left);
            if (moveR) right = Math.Min(area.Right, right);
            if (moveT) top = Math.Max(area.Top, top);
            if (moveB) bottom = Math.Min(area.Bottom, bottom);

            int minW = ComputeRequiredWidth(self, metrics, padding);
            int baseMinH = ComputeSingleRowMinHeight(self, metrics, padding);

            if (right - left < minW)
            {
                if (moveL) left = right - minW;
                else right = left + minW;
            }
            if (bottom - top < baseMinH)
            {
                if (moveT) top = bottom - baseMinH;
                else bottom = top + baseMinH;
            }

            // Clamp active edges against neighbor containers maintaining MinContainerGap (5px)
            if (containers != null)
            {
                for (int i = 0; i < containers.Count; i++)
                {
                    ContainerModel other = containers[i];
                    if (other == null || string.Equals(other.Id, selfId, StringComparison.OrdinalIgnoreCase)) continue;
                    Rectangle ob = other.Bounds;

                    bool vertOverlap = top < ob.Bottom + MinContainerGap && bottom + MinContainerGap > ob.Top;
                    if (vertOverlap)
                    {
                        if (moveR && startBounds.Right + MinContainerGap <= ob.Left && right + MinContainerGap > ob.Left)
                        {
                            right = Math.Min(right, ob.Left - MinContainerGap);
                        }
                        if (moveL && startBounds.Left >= ob.Right + MinContainerGap && left < ob.Right + MinContainerGap)
                        {
                            left = Math.Max(left, ob.Right + MinContainerGap);
                        }
                    }

                    bool horizOverlap = left < ob.Right + MinContainerGap && right + MinContainerGap > ob.Left;
                    if (horizOverlap)
                    {
                        if (moveB && startBounds.Bottom + MinContainerGap <= ob.Top && bottom + MinContainerGap > ob.Top)
                        {
                            bottom = Math.Min(bottom, ob.Top - MinContainerGap);
                        }
                        if (moveT && startBounds.Top >= ob.Bottom + MinContainerGap && top < ob.Bottom + MinContainerGap)
                        {
                            top = Math.Max(top, ob.Bottom + MinContainerGap);
                        }
                    }
                }
            }

            if (right - left < minW)
            {
                if (moveL) left = right - minW;
                else right = left + minW;
            }
            if (bottom - top < baseMinH)
            {
                if (moveT) top = bottom - baseMinH;
                else bottom = top + baseMinH;
            }

            if (autoExpand && self != null)
            {
                int reqH = ComputeRequiredHeight(self, right - left, metrics, padding);
                if (bottom - top < reqH)
                {
                    if (moveT)
                    {
                        int minAllowedTop = area.Top;
                        if (containers != null)
                        {
                            for (int i = 0; i < containers.Count; i++)
                            {
                                ContainerModel other = containers[i];
                                if (other == null || string.Equals(other.Id, selfId, StringComparison.OrdinalIgnoreCase)) continue;
                                bool horizOverlap = left < other.Bounds.Right + MinContainerGap && right + MinContainerGap > other.Bounds.Left;
                                if (horizOverlap && other.Bounds.Bottom + MinContainerGap <= bottom - baseMinH)
                                {
                                    minAllowedTop = Math.Max(minAllowedTop, other.Bounds.Bottom + MinContainerGap);
                                }
                            }
                        }
                        top = Math.Max(minAllowedTop, bottom - reqH);
                    }
                    else
                    {
                        int maxAllowedBottom = ComputeMaxAllowedBottom(left, top, right - left, containers, selfId, area);
                        bottom = Math.Min(maxAllowedBottom, top + reqH);
                    }
                }
            }

            Rectangle candidate = new Rectangle(left, top, Math.Max(MinContainerWidth, right - left), Math.Max(MinContainerHeight, bottom - top));
            if (IsValidPlacement(candidate, containers, selfId, area, MinContainerGap))
            {
                return candidate;
            }
            return currentValid;
        }

        private static Rectangle SnapMoveRect(Rectangle raw, IList<ContainerModel> containers, string selfId, Rectangle area, int snapDist)
        {
            List<int> xTargets = new List<int>();
            List<int> yTargets = new List<int>();

            xTargets.Add(area.Left);
            xTargets.Add(area.Right - raw.Width);
            yTargets.Add(area.Top);
            yTargets.Add(area.Bottom - raw.Height);

            if (containers != null)
            {
                for (int i = 0; i < containers.Count; i++)
                {
                    ContainerModel other = containers[i];
                    if (other == null || string.Equals(other.Id, selfId, StringComparison.OrdinalIgnoreCase)) continue;
                    Rectangle ob = other.Bounds;

                    xTargets.Add(ob.Right + MinContainerGap);
                    xTargets.Add(ob.Left - MinContainerGap - raw.Width);
                    xTargets.Add(ob.Left);
                    xTargets.Add(ob.Right - raw.Width);

                    yTargets.Add(ob.Bottom + MinContainerGap);
                    yTargets.Add(ob.Top - MinContainerGap - raw.Height);
                    yTargets.Add(ob.Top);
                    yTargets.Add(ob.Bottom - raw.Height);
                }
            }

            int snappedX = SnapCoordinate(raw.X, xTargets, area.Left, snapDist);
            int snappedY = SnapCoordinate(raw.Y, yTargets, area.Top, snapDist);
            return new Rectangle(snappedX, snappedY, raw.Width, raw.Height);
        }

        private static int SnapEdgeX(int val, bool isLeftEdge, IList<ContainerModel> containers, string selfId, Rectangle area, int snapDist)
        {
            List<int> targets = new List<int>();
            targets.Add(isLeftEdge ? area.Left : area.Right);
            if (containers != null)
            {
                for (int i = 0; i < containers.Count; i++)
                {
                    ContainerModel other = containers[i];
                    if (other == null || string.Equals(other.Id, selfId, StringComparison.OrdinalIgnoreCase)) continue;
                    Rectangle ob = other.Bounds;
                    if (isLeftEdge)
                    {
                        targets.Add(ob.Right + MinContainerGap);
                        targets.Add(ob.Left);
                    }
                    else
                    {
                        targets.Add(ob.Left - MinContainerGap);
                        targets.Add(ob.Right);
                    }
                }
            }
            return SnapCoordinate(val, targets, area.Left, snapDist);
        }

        private static int SnapEdgeY(int val, bool isTopEdge, IList<ContainerModel> containers, string selfId, Rectangle area, int snapDist)
        {
            List<int> targets = new List<int>();
            targets.Add(isTopEdge ? area.Top : area.Bottom);
            if (containers != null)
            {
                for (int i = 0; i < containers.Count; i++)
                {
                    ContainerModel other = containers[i];
                    if (other == null || string.Equals(other.Id, selfId, StringComparison.OrdinalIgnoreCase)) continue;
                    Rectangle ob = other.Bounds;
                    if (isTopEdge)
                    {
                        targets.Add(ob.Bottom + MinContainerGap);
                        targets.Add(ob.Top);
                    }
                    else
                    {
                        targets.Add(ob.Top - MinContainerGap);
                        targets.Add(ob.Bottom);
                    }
                }
            }
            return SnapCoordinate(val, targets, area.Top, snapDist);
        }

        private static int SnapCoordinate(int raw, IList<int> magneticTargets, int gridOrigin, int snapDist)
        {
            int bestTarget = raw;
            int bestDiff = snapDist + 1;
            for (int i = 0; i < magneticTargets.Count; i++)
            {
                int diff = Math.Abs(raw - magneticTargets[i]);
                if (diff <= snapDist && diff < bestDiff)
                {
                    bestDiff = diff;
                    bestTarget = magneticTargets[i];
                }
            }

            if (bestDiff <= snapDist)
            {
                return bestTarget;
            }

            // Grid snap in open space using snapDist increments
            int rel = raw - gridOrigin;
            int snappedRel = (int)Math.Round((double)rel / snapDist) * snapDist;
            return gridOrigin + snappedRel;
        }

        public static bool FindNonOverlappingPlacement(
            Rectangle desired,
            IList<ContainerModel> containers,
            string ignoreId,
            IList<Rectangle> desktopAreas,
            out Rectangle placed)
        {
            Point center = new Point(desired.X + desired.Width / 2, desired.Y + desired.Height / 2);
            Rectangle primaryArea = SelectDesktopArea(center, desktopAreas);

            if (TryFindSpotInArea(desired, containers, ignoreId, primaryArea, out placed))
            {
                return true;
            }

            if (desktopAreas != null)
            {
                for (int i = 0; i < desktopAreas.Count; i++)
                {
                    if (desktopAreas[i] == primaryArea) continue;
                    if (TryFindSpotInArea(desired, containers, ignoreId, desktopAreas[i], out placed))
                    {
                        return true;
                    }
                }
            }

            placed = ClampToArea(desired, primaryArea);
            return false;
        }

        private static bool TryFindSpotInArea(
            Rectangle desired,
            IList<ContainerModel> containers,
            string ignoreId,
            Rectangle area,
            out Rectangle placed)
        {
            int w = Math.Max(MinContainerWidth, Math.Min(desired.Width, area.Width));
            int h = Math.Max(MinContainerHeight, Math.Min(desired.Height, area.Height));
            if (w > area.Width || h > area.Height)
            {
                placed = Rectangle.Empty;
                return false;
            }

            Rectangle clamped = ClampToArea(new Rectangle(desired.X, desired.Y, w, h), area);
            if (IsValidPlacement(clamped, containers, ignoreId, area, MinContainerGap))
            {
                placed = clamped;
                return true;
            }

            // Try shrinking drawn rectangle to fit available space around clamped top-left before relocating
            int maxR = ComputeMaxAllowedRight(clamped.X, clamped.Y, MinContainerHeight, containers, ignoreId, area);
            int maxB = ComputeMaxAllowedBottom(clamped.X, clamped.Y, Math.Min(w, Math.Max(MinContainerWidth, maxR - clamped.X)), containers, ignoreId, area);
            if (maxR - clamped.X >= MinContainerWidth && maxB - clamped.Y >= MinContainerHeight)
            {
                Rectangle fitted = new Rectangle(clamped.X, clamped.Y, Math.Min(w, maxR - clamped.X), Math.Min(h, maxB - clamped.Y));
                if (IsValidPlacement(fitted, containers, ignoreId, area, MinContainerGap))
                {
                    placed = fitted;
                    return true;
                }
            }

            // Scan candidate positions across the desktop work area (preferring closest to desired)
            int step = 20;
            Rectangle best = Rectangle.Empty;
            long bestDistSq = long.MaxValue;

            for (int y = area.Top; y <= area.Bottom - h; y += step)
            {
                for (int x = area.Left; x <= area.Right - w; x += step)
                {
                    Rectangle cand = new Rectangle(x, y, w, h);
                    if (IsValidPlacement(cand, containers, ignoreId, area, MinContainerGap))
                    {
                        long dx = (long)x - clamped.X;
                        long dy = (long)y - clamped.Y;
                        long d2 = dx * dx + dy * dy;
                        if (d2 < bestDistSq)
                        {
                            bestDistSq = d2;
                            best = cand;
                        }
                    }
                }
            }

            if (!best.IsEmpty)
            {
                placed = best;
                return true;
            }

            // Last try with minimum container dimensions if desired size didn't fit anywhere
            if (w > MinContainerWidth || h > MinContainerHeight)
            {
                for (int y = area.Top; y <= area.Bottom - MinContainerHeight; y += step)
                {
                    for (int x = area.Left; x <= area.Right - MinContainerWidth; x += step)
                    {
                        Rectangle cand = new Rectangle(x, y, MinContainerWidth, MinContainerHeight);
                        if (IsValidPlacement(cand, containers, ignoreId, area, MinContainerGap))
                        {
                            placed = cand;
                            return true;
                        }
                    }
                }
            }

            placed = Rectangle.Empty;
            return false;
        }

        public static bool SanitizeContainerPlacements(IList<ContainerModel> containers, IList<Rectangle> desktopAreas)
        {
            if (containers == null || containers.Count == 0) return false;
            bool changed = false;
            List<ContainerModel> placedSoFar = new List<ContainerModel>();

            for (int i = 0; i < containers.Count; i++)
            {
                ContainerModel c = containers[i];
                if (c == null) continue;

                Rectangle desired = new Rectangle(
                    c.X,
                    c.Y,
                    Math.Max(MinContainerWidth, c.Width),
                    Math.Max(MinContainerHeight, c.Height));

                Rectangle validRect;
                if (FindNonOverlappingPlacement(desired, placedSoFar, c.Id, desktopAreas, out validRect))
                {
                    if (validRect != c.Bounds)
                    {
                        c.X = validRect.X;
                        c.Y = validRect.Y;
                        c.Width = validRect.Width;
                        c.Height = validRect.Height;
                        changed = true;
                    }
                }
                placedSoFar.Add(c);
            }
            return changed;
        }

        public static Dictionary<string, Point> ComputeContainerIconSlots(
            ContainerModel container,
            IconMetrics metrics,
            int padding,
            bool autoExpand,
            IList<ContainerModel> allContainers,
            IList<Rectangle> desktopAreas)
        {
            Dictionary<string, Point> slots = new Dictionary<string, Point>(StringComparer.OrdinalIgnoreCase);
            if (container == null || container.Icons == null || container.Icons.Count == 0)
            {
                if (container != null) container.ScrollRow = 0;
                return slots;
            }

            EnsureContainerFitsIcons(container, metrics, padding, autoExpand, allContainers, desktopAreas);

            ContainerGridInfo grid = ComputeContainerGridInfo(container, metrics, padding, autoExpand);
            container.ScrollRow = grid.ClampedScrollRow;

            int pad = Math.Max(4, padding);
            int leftMargin = ComputeLeftCellMargin(pad);
            int cellW = Math.Max(28, metrics.CellWidth);
            int cellH = Math.Max(32, metrics.CellHeight);

            // Anchor the icon cell grid at the top-left of the container interior with full frame-border + label clearance,
            // compensating only for any excess Explorer cell width beyond our proportional cellW.
            int startX = container.X + leftMargin - metrics.ListViewInsetX;
            int startY = container.Y + TitleBarHeight + pad - metrics.ListViewInsetY;
            Point parkPt = GetParkPosition();

            int visibleIdx = 0;
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < container.Icons.Count; i++)
            {
                string key = container.Icons[i];
                if (string.IsNullOrEmpty(key) || !seen.Add(key)) continue;

                int col = visibleIdx % grid.Columns;
                int row = visibleIdx / grid.Columns;
                visibleIdx++;

                if (row >= grid.ClampedScrollRow && row < grid.ClampedScrollRow + grid.VisibleRows)
                {
                    int visRow = row - grid.ClampedScrollRow;
                    int slotX = startX + col * cellW;
                    int slotY = startY + visRow * cellH;

                    slots[key] = new Point(slotX, slotY);
                }
                else
                {
                    slots[key] = parkPt;
                }
            }

            return slots;
        }

        public static Dictionary<string, Point> ComputeContainerIconSlots(ContainerModel container, IconMetrics metrics, int padding, bool autoExpand)
        {
            return ComputeContainerIconSlots(container, metrics, padding, autoExpand, null, null);
        }

        public static Dictionary<string, Point> ComputeContainerIconSlots(ContainerModel container, IconMetrics metrics, int padding)
        {
            return ComputeContainerIconSlots(container, metrics, padding, false);
        }

        public static ContainerModel FindContainerAtPoint(IList<ContainerModel> containers, Point screenPt)
        {
            if (containers == null) return null;
            for (int i = containers.Count - 1; i >= 0; i--)
            {
                ContainerModel c = containers[i];
                if (c != null && c.Bounds.Contains(screenPt))
                {
                    return c;
                }
            }
            return null;
        }

        public static ContainerModel FindFallbackContainer(IList<ContainerModel> containers)
        {
            if (containers == null) return null;
            for (int i = 0; i < containers.Count; i++)
            {
                if (containers[i] != null && containers[i].IsFallback)
                {
                    return containers[i];
                }
            }
            return null;
        }

        public static void SetFallbackContainer(IList<ContainerModel> containers, string containerId, bool enable)
        {
            if (containers == null) return;
            for (int i = 0; i < containers.Count; i++)
            {
                ContainerModel c = containers[i];
                if (c == null) continue;
                if (string.Equals(c.Id, containerId, StringComparison.OrdinalIgnoreCase))
                {
                    c.IsFallback = enable;
                }
                else if (enable)
                {
                    c.IsFallback = false;
                }
            }
        }
    }

    public class SyncPlan
    {
        public bool ConfigChanged;
        public Dictionary<int, Point> IconMoves = new Dictionary<int, Point>();
        public HashSet<string> AffectedContainers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    }

    public class IconSyncTracker
    {
        private readonly Dictionary<string, int> _missingPolls = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private const int MissingGracePolls = 2;

        public SyncPlan Reconcile(AppConfig config, IList<DesktopIconState> currentIcons, IconMetrics metrics, bool forceRepositionAll)
        {
            SyncPlan plan = new SyncPlan();
            if (config == null || currentIcons == null) return plan;

            Dictionary<string, DesktopIconState> currentByKey = new Dictionary<string, DesktopIconState>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < currentIcons.Count; i++)
            {
                DesktopIconState icon = currentIcons[i];
                if (!string.IsNullOrEmpty(icon.Key))
                {
                    currentByKey[icon.Key] = icon;
                    _missingPolls.Remove(icon.Key);
                }
            }

            Dictionary<string, ContainerModel> assignedMap = new Dictionary<string, ContainerModel>(StringComparer.OrdinalIgnoreCase);
            for (int ci = 0; ci < config.Containers.Count; ci++)
            {
                ContainerModel c = config.Containers[ci];
                for (int ii = c.Icons.Count - 1; ii >= 0; ii--)
                {
                    string key = c.Icons[ii];
                    if (string.IsNullOrEmpty(key) || assignedMap.ContainsKey(key))
                    {
                        c.Icons.RemoveAt(ii);
                        plan.ConfigChanged = true;
                        plan.AffectedContainers.Add(c.Id);
                        continue;
                    }
                    assignedMap[key] = c;
                }
            }

            List<string> knownKeys = new List<string>(config.KnownIcons.Keys);
            for (int i = 0; i < knownKeys.Count; i++)
            {
                string key = knownKeys[i];
                if (!currentByKey.ContainsKey(key))
                {
                    int misses;
                    _missingPolls.TryGetValue(key, out misses);
                    misses++;
                    if (misses >= MissingGracePolls)
                    {
                        _missingPolls.Remove(key);
                        config.KnownIcons.Remove(key);
                        ContainerModel owner;
                        if (assignedMap.TryGetValue(key, out owner))
                        {
                            owner.Icons.Remove(key);
                            assignedMap.Remove(key);
                            plan.AffectedContainers.Add(owner.Id);
                        }
                        plan.ConfigChanged = true;
                    }
                    else
                    {
                        _missingPolls[key] = misses;
                    }
                }
            }

            ContainerModel fallbackContainer = ContainerLayout.FindFallbackContainer(config.Containers);
            int effectiveIconSize = config.DesktopIconSize > 0 ? config.DesktopIconSize : metrics.LogicalIconSize;
            int effectivePad = ContainerLayout.ComputeEffectiveIconPadding(config.IconPadding, effectiveIconSize, config.IconSpacingPercent);

            for (int i = 0; i < currentIcons.Count; i++)
            {
                DesktopIconState icon = currentIcons[i];
                bool currentlyParked = ContainerLayout.IsParkedPosition(icon.X, icon.Y);
                Point center = icon.Center;
                ContainerModel containerAtDrop = currentlyParked
                    ? null
                    : ContainerLayout.FindContainerAtPoint(config.Containers, center);

                SavedPoint previousSaved;
                bool isKnown = config.KnownIcons.TryGetValue(icon.Key, out previousSaved);

                if (!isKnown)
                {
                    if (containerAtDrop != null)
                    {
                        AddIconToContainer(assignedMap, icon.Key, containerAtDrop, plan);
                        ScrollToShowLastIcon(containerAtDrop, metrics, effectivePad, config.AutoExpandContainers);
                        plan.ConfigChanged = true;
                    }
                    else if (fallbackContainer != null && !currentlyParked)
                    {
                        AddIconToContainer(assignedMap, icon.Key, fallbackContainer, plan);
                        ScrollToShowLastIcon(fallbackContainer, metrics, effectivePad, config.AutoExpandContainers);
                        plan.ConfigChanged = true;
                    }
                    else
                    {
                        config.KnownIcons[icon.Key] = new SavedPoint(icon.X, icon.Y);
                        plan.ConfigChanged = true;
                    }
                }
                else
                {
                    bool wasParked = ContainerLayout.IsParkedPosition(previousSaved.X, previousSaved.Y);
                    int dx = Math.Abs(icon.X - previousSaved.X);
                    int dy = Math.Abs(icon.Y - previousSaved.Y);
                    bool movedByUser = !wasParked && (dx > 6 || dy > 6);

                    if (movedByUser && !forceRepositionAll)
                    {
                        ContainerModel currentOwner;
                        assignedMap.TryGetValue(icon.Key, out currentOwner);

                        if (containerAtDrop != null)
                        {
                            if (currentOwner != containerAtDrop)
                            {
                                AddIconToContainer(assignedMap, icon.Key, containerAtDrop, plan);
                                ScrollToShowLastIcon(containerAtDrop, metrics, effectivePad, config.AutoExpandContainers);
                                plan.ConfigChanged = true;
                            }
                        }
                        else
                        {
                            if (currentOwner != null)
                            {
                                currentOwner.Icons.Remove(icon.Key);
                                assignedMap.Remove(icon.Key);
                                plan.AffectedContainers.Add(currentOwner.Id);
                                plan.ConfigChanged = true;
                            }
                            config.KnownIcons[icon.Key] = new SavedPoint(icon.X, icon.Y);
                            plan.ConfigChanged = true;
                        }
                    }
                }
            }

            List<Rectangle> desktopAreas = ContainerLayout.GetDesktopAreasSafe();
            for (int ci = 0; ci < config.Containers.Count; ci++)
            {
                ContainerModel c = config.Containers[ci];
                int prevW = c.Width;
                int prevH = c.Height;
                int prevScroll = c.ScrollRow;
                Dictionary<string, Point> slots = ContainerLayout.ComputeContainerIconSlots(c, metrics, effectivePad, config.AutoExpandContainers, config.Containers, desktopAreas);
                if (c.Width != prevW || c.Height != prevH || c.ScrollRow != prevScroll)
                {
                    plan.AffectedContainers.Add(c.Id);
                    plan.ConfigChanged = true;
                }

                foreach (KeyValuePair<string, Point> kvp in slots)
                {
                    DesktopIconState icon;
                    if (!currentByKey.TryGetValue(kvp.Key, out icon)) continue;

                    Point target = kvp.Value;
                    if (forceRepositionAll || Math.Abs(icon.X - target.X) > 2 || Math.Abs(icon.Y - target.Y) > 2)
                    {
                        plan.IconMoves[icon.Index] = target;
                    }

                    SavedPoint sp;
                    if (!config.KnownIcons.TryGetValue(kvp.Key, out sp) || sp.X != target.X || sp.Y != target.Y)
                    {
                        config.KnownIcons[kvp.Key] = new SavedPoint(target.X, target.Y);
                        plan.ConfigChanged = true;
                    }
                }
            }

            if (forceRepositionAll)
            {
                for (int i = 0; i < currentIcons.Count; i++)
                {
                    DesktopIconState icon = currentIcons[i];
                    if (assignedMap.ContainsKey(icon.Key)) continue;
                    SavedPoint saved;
                    if (config.KnownIcons.TryGetValue(icon.Key, out saved) && !ContainerLayout.IsParkedPosition(saved.X, saved.Y))
                    {
                        if (Math.Abs(icon.X - saved.X) > 2 || Math.Abs(icon.Y - saved.Y) > 2)
                        {
                            plan.IconMoves[icon.Index] = new Point(saved.X, saved.Y);
                        }
                    }
                }
            }

            return plan;
        }

        public static Dictionary<int, Point> ComputeUnparkOnExitMoves(AppConfig config, IList<DesktopIconState> currentIcons, IconMetrics metrics)
        {
            Dictionary<int, Point> moves = new Dictionary<int, Point>();
            if (config == null || currentIcons == null) return moves;

            Dictionary<string, DesktopIconState> currentByKey = new Dictionary<string, DesktopIconState>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < currentIcons.Count; i++)
            {
                currentByKey[currentIcons[i].Key] = currentIcons[i];
            }

            int effectiveUnparkSize = config.DesktopIconSize > 0 ? config.DesktopIconSize : metrics.LogicalIconSize;
            int pad = ContainerLayout.ComputeEffectiveIconPadding(config.IconPadding, effectiveUnparkSize, config.IconSpacingPercent);
            int cellW = Math.Max(28, metrics.CellWidth);
            int cellH = Math.Max(32, metrics.CellHeight);

            for (int ci = 0; ci < config.Containers.Count; ci++)
            {
                ContainerModel c = config.Containers[ci];
                ContainerGridInfo grid = ContainerLayout.ComputeContainerGridInfo(c, metrics, pad, false);
                int cols = Math.Max(1, grid.Columns);
                int leftMargin = ContainerLayout.ComputeLeftCellMargin(pad);
                int startX = c.X + leftMargin - metrics.ListViewInsetX;
                int startY = c.Y + ContainerLayout.TitleBarHeight + pad - metrics.ListViewInsetY;

                for (int ii = 0; ii < c.Icons.Count; ii++)
                {
                    DesktopIconState icon;
                    if (!currentByKey.TryGetValue(c.Icons[ii], out icon)) continue;
                    if (!ContainerLayout.IsParkedPosition(icon.X, icon.Y)) continue;

                    int col = ii % cols;
                    int row = ii / cols;
                    int targetX = startX + col * cellW;
                    int targetY = startY + row * cellH;
                    moves[icon.Index] = new Point(targetX, targetY);
                }
            }

            int fallbackX = 40;
            int fallbackY = 40;
            for (int i = 0; i < currentIcons.Count; i++)
            {
                DesktopIconState icon = currentIcons[i];
                if (ContainerLayout.IsParkedPosition(icon.X, icon.Y) && !moves.ContainsKey(icon.Index))
                {
                    moves[icon.Index] = new Point(fallbackX, fallbackY);
                    fallbackX += cellW;
                }
            }

            return moves;
        }

        private static void ScrollToShowLastIcon(ContainerModel c, IconMetrics metrics, int padding, bool autoExpand)
        {
            if (c == null || autoExpand) return;
            ContainerGridInfo grid = ContainerLayout.ComputeContainerGridInfo(c, metrics, padding, false);
            c.ScrollRow = grid.MaxScrollRow;
        }

        public static void SeedBaseline(AppConfig config, IList<DesktopIconState> currentIcons)
        {
            if (config == null || currentIcons == null) return;
            for (int i = 0; i < currentIcons.Count; i++)
            {
                DesktopIconState icon = currentIcons[i];
                if (string.IsNullOrEmpty(icon.Key)) continue;

                ContainerModel containerAtPos = ContainerLayout.IsParkedPosition(icon.X, icon.Y)
                    ? null
                    : ContainerLayout.FindContainerAtPoint(config.Containers, icon.Center);
                if (containerAtPos != null)
                {
                    if (!containerAtPos.Icons.Contains(icon.Key))
                    {
                        containerAtPos.Icons.Add(icon.Key);
                    }
                }
                config.KnownIcons[icon.Key] = new SavedPoint(icon.X, icon.Y);
            }
        }

        public static void CollectUnassignedToFallback(AppConfig config, IList<DesktopIconState> currentIcons)
        {
            if (config == null || currentIcons == null) return;
            ContainerModel fallback = ContainerLayout.FindFallbackContainer(config.Containers);
            if (fallback == null) return;

            HashSet<string> assigned = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int ci = 0; ci < config.Containers.Count; ci++)
            {
                ContainerModel c = config.Containers[ci];
                for (int ii = 0; ii < c.Icons.Count; ii++)
                {
                    assigned.Add(c.Icons[ii]);
                }
            }

            for (int i = 0; i < currentIcons.Count; i++)
            {
                string key = currentIcons[i].Key;
                if (!string.IsNullOrEmpty(key) && !assigned.Contains(key))
                {
                    fallback.Icons.Add(key);
                    assigned.Add(key);
                }
            }
        }

        private static void AddIconToContainer(Dictionary<string, ContainerModel> assignedMap, string key, ContainerModel target, SyncPlan plan)
        {
            ContainerModel oldOwner;
            if (assignedMap.TryGetValue(key, out oldOwner) && oldOwner != null)
            {
                oldOwner.Icons.Remove(key);
                plan.AffectedContainers.Add(oldOwner.Id);
            }
            if (!target.Icons.Contains(key))
            {
                target.Icons.Add(key);
            }
            assignedMap[key] = target;
            plan.AffectedContainers.Add(target.Id);
        }
    }
}
