using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;

namespace DesktopContainer
{
    public static class ContainerRenderer
    {
        public static Bitmap RenderContainer(ContainerModel model, HitZone hoverZone, bool isDraggingOrResizing)
        {
            IconMetrics defaultMetrics = new IconMetrics { CellWidth = 86, CellHeight = 96, AnchorOffsetX = 18, AnchorOffsetY = 4 };
            return RenderContainer(model, hoverZone, isDraggingOrResizing, defaultMetrics, 12, false);
        }

        public static Bitmap RenderContainer(ContainerModel model, HitZone hoverZone, bool isDraggingOrResizing, IconMetrics metrics, int iconPadding, bool autoExpand)
        {
            return RenderContainer(model, hoverZone, isDraggingOrResizing, metrics, iconPadding, autoExpand, ContainerTheme.Default);
        }

        public static Bitmap RenderContainer(ContainerModel model, HitZone hoverZone, bool isDraggingOrResizing, IconMetrics metrics, int iconPadding, bool autoExpand, ContainerTheme theme)
        {
            int width = Math.Max(ContainerLayout.MinContainerWidth, model.Width);
            int height = Math.Max(ContainerLayout.MinContainerHeight, model.Height);

            Bitmap bmp = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.Transparent);
                DrawContainer(g, width, height, model, hoverZone, isDraggingOrResizing, false, metrics, iconPadding, autoExpand, null, theme);
            }
            return bmp;
        }

        public static void DrawContainer(Graphics g, int width, int height, ContainerModel model, HitZone hoverZone, bool isDraggingOrResizing)
        {
            IconMetrics defaultMetrics = new IconMetrics { CellWidth = 86, CellHeight = 96, AnchorOffsetX = 18, AnchorOffsetY = 4 };
            DrawContainer(g, width, height, model, hoverZone, isDraggingOrResizing, true, defaultMetrics, 12, false, null, ContainerTheme.Default);
        }

        public static void DrawContainer(Graphics g, int width, int height, ContainerModel model, HitZone hoverZone, bool isDraggingOrResizing, bool opaqueSurface, IconMetrics metrics, int iconPadding, bool autoExpand)
        {
            DrawContainer(g, width, height, model, hoverZone, isDraggingOrResizing, opaqueSurface, metrics, iconPadding, autoExpand, null, ContainerTheme.Default);
        }

        public static void DrawContainer(Graphics g, int width, int height, ContainerModel model, HitZone hoverZone, bool isDraggingOrResizing, bool opaqueSurface, IconMetrics metrics, int iconPadding, bool autoExpand, WallpaperProvider wallpaper)
        {
            DrawContainer(g, width, height, model, hoverZone, isDraggingOrResizing, opaqueSurface, metrics, iconPadding, autoExpand, wallpaper, ContainerTheme.Default);
        }

        public static void DrawContainer(Graphics g, int width, int height, ContainerModel model, HitZone hoverZone, bool isDraggingOrResizing, bool opaqueSurface, IconMetrics metrics, int iconPadding, bool autoExpand, WallpaperProvider wallpaper, ContainerTheme theme)
        {
            ContainerTheme activeTheme = theme ?? ContainerTheme.Default;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

            int radius = 9;
            int titleH = ContainerLayout.TitleBarHeight;
            RectangleF fullRect = new RectangleF(0.5f, 0.5f, width - 1.5f, height - 1.5f);

            Color bgRaw = Color.FromArgb(activeTheme.BackgroundArgb);
            Color titleRaw = Color.FromArgb(activeTheme.TitleBarArgb);
            Color borderRaw = Color.FromArgb(activeTheme.BorderArgb);
            bool lightTitleBar = ((titleRaw.R * 299 + titleRaw.G * 587 + titleRaw.B * 114) / 1000) > 165;

            Color bgColor = opaqueSurface ? Color.FromArgb(255, bgRaw.R, bgRaw.G, bgRaw.B) : bgRaw;
            Color titleColor = opaqueSurface ? Color.FromArgb(255, titleRaw.R, titleRaw.G, titleRaw.B) : titleRaw;
            Color borderColor = opaqueSurface
                ? Color.FromArgb(255, borderRaw.R, borderRaw.G, borderRaw.B)
                : borderRaw;

            if (isDraggingOrResizing || hoverZone != HitZone.None)
            {
                borderColor = opaqueSurface
                    ? Color.FromArgb(255, Math.Min(255, borderRaw.R + 40), Math.Min(255, borderRaw.G + 40), Math.Min(255, borderRaw.B + 40))
                    : Color.FromArgb(Math.Min(255, borderRaw.A + 70), borderRaw.R, borderRaw.G, borderRaw.B);
            }

            if (opaqueSurface)
            {
                if (wallpaper != null && wallpaper.HasContent)
                {
                    wallpaper.PaintRegion(g, new Rectangle(model.X, model.Y, width, height));
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                }
                else
                {
                    g.Clear(titleColor);
                }
            }

            // 1. Body background
            using (GraphicsPath bodyPath = CreateRoundedRectPath(fullRect, radius))
            {
                if (!opaqueSurface)
                {
                    using (SolidBrush bgBrush = new SolidBrush(bgColor))
                    {
                        g.FillPath(bgBrush, bodyPath);
                    }
                }

                // 2. Title bar band clipped to rounded top
                Region savedClip = g.Clip;
                g.SetClip(bodyPath);
                RectangleF titleRect = new RectangleF(0, 0, width, titleH);
                using (SolidBrush titleBrush = new SolidBrush(titleColor))
                {
                    g.FillRectangle(titleBrush, titleRect);
                }

                // Subtle divider line under title bar
                Color divColor = lightTitleBar ? Color.FromArgb(45, 0, 0, 0) : Color.FromArgb(65, 255, 255, 255);
                using (Pen divPen = new Pen(divColor, 1f))
                {
                    g.DrawLine(divPen, 1, titleH, width - 2, titleH);
                }
                g.Clip = savedClip;

                // 3. Outer border
                float borderWidth = isDraggingOrResizing ? 2.2f : 1.5f;
                using (Pen borderPen = new Pen(borderColor, borderWidth))
                {
                    g.DrawPath(borderPen, bodyPath);
                }
            }

            // 4. Highlight active/hovered resize edge
            DrawResizeHighlight(g, width, height, hoverZone);

            // 4b. Scrollbar whenever container has overflow rows
            ContainerGridInfo grid = ContainerLayout.ComputeContainerGridInfo(model, metrics, iconPadding, autoExpand);
            if (grid.HasOverflow)
            {
                Rectangle trackRel = ToRelative(ContainerLayout.GetScrollBarTrackRect(model), model);
                Rectangle thumbRel = ToRelative(ContainerLayout.GetScrollBarThumbRect(model, grid), model);

                using (GraphicsPath trackPath = CreateRoundedRectPath(trackRel, 3))
                using (SolidBrush trackBrush = new SolidBrush(Color.FromArgb(45, 255, 255, 255)))
                {
                    g.FillPath(trackBrush, trackPath);
                }

                if (!thumbRel.IsEmpty)
                {
                    int thumbAlpha = (hoverZone == HitZone.ScrollBar) ? 225 : 155;
                    using (GraphicsPath thumbPath = CreateRoundedRectPath(thumbRel, 3))
                    using (SolidBrush thumbBrush = new SolidBrush(Color.FromArgb(thumbAlpha, 215, 228, 250)))
                    {
                        g.FillPath(thumbBrush, thumbPath);
                    }
                }
            }

            // 5. Titlebar buttons (relative to surface 0,0)
            Rectangle menuRel = ToRelative(ContainerLayout.GetMenuButtonRect(model), model);
            Rectangle starRel = ToRelative(ContainerLayout.GetFallbackButtonRect(model), model);

            DrawFallbackButton(g, starRel, model.IsFallback, hoverZone == HitZone.FallbackButton, lightTitleBar);
            DrawMenuButton(g, menuRel, hoverZone == HitZone.MenuButton, lightTitleBar);

            // 6. Title text + optional Fallback pill
            int textRightEdge = starRel.Left - 6;
            if (model.IsFallback && textRightEdge > 150)
            {
                using (Font badgeFont = new Font("Segoe UI", 7.5f, FontStyle.Bold))
                {
                    string badgeText = "FALLBACK";
                    SizeF badgeSize = g.MeasureString(badgeText, badgeFont);
                    int pillW = (int)Math.Ceiling(badgeSize.Width) + 10;
                    int pillH = 17;
                    int pillX = starRel.Left - pillW - 6;
                    int pillY = (titleH - pillH) / 2;

                    if (pillX > 70)
                    {
                        RectangleF pillRect = new RectangleF(pillX, pillY, pillW, pillH);
                        using (GraphicsPath pillPath = CreateRoundedRectPath(pillRect, 4))
                        using (SolidBrush pillFill = new SolidBrush(Color.FromArgb(70, 255, 196, 64)))
                        using (Pen pillBorder = new Pen(Color.FromArgb(165, 255, 204, 80), 1f))
                        {
                            g.FillPath(pillFill, pillPath);
                            g.DrawPath(pillBorder, pillPath);
                        }
                        using (SolidBrush pillTextBrush = new SolidBrush(Color.FromArgb(250, 255, 224, 130)))
                        using (StringFormat sfBadge = new StringFormat())
                        {
                            sfBadge.Alignment = StringAlignment.Center;
                            sfBadge.LineAlignment = StringAlignment.Center;
                            g.DrawString(badgeText, badgeFont, pillTextBrush, pillRect, sfBadge);
                        }
                        textRightEdge = pillX - 6;
                    }
                }
            }

            int textLeft = 12;
            int textWidth = Math.Max(20, textRightEdge - textLeft);
            RectangleF titleTextRect = new RectangleF(textLeft, 1, textWidth, titleH - 2);

            string displayTitle = model.Title;
            if (model.Icons != null && model.Icons.Count > 0)
            {
                displayTitle = string.Format("{0} ({1})", model.Title, model.Icons.Count);
            }

            Color titleInk = lightTitleBar
                ? Color.FromArgb(248, 22, 26, 34)
                : Color.FromArgb(248, 245, 250, 255);

            using (Font titleFont = new Font("Segoe UI", 9.5f, FontStyle.Bold))
            using (SolidBrush textBrush = new SolidBrush(titleInk))
            using (StringFormat sf = new StringFormat())
            {
                sf.Alignment = StringAlignment.Near;
                sf.LineAlignment = StringAlignment.Center;
                sf.Trimming = StringTrimming.EllipsisCharacter;
                sf.FormatFlags = StringFormatFlags.NoWrap;
                g.DrawString(displayTitle, titleFont, textBrush, titleTextRect, sf);
            }
        }

        private static void DrawFallbackButton(Graphics g, Rectangle rect, bool isFallback, bool isHovered, bool lightTitleBar)
        {
            if (isHovered || isFallback)
            {
                Color bg = isHovered
                    ? (lightTitleBar ? Color.FromArgb(35, 0, 0, 0) : Color.FromArgb(75, 255, 255, 255))
                    : (lightTitleBar ? Color.FromArgb(55, 235, 175, 30) : Color.FromArgb(30, 255, 210, 80));
                using (GraphicsPath p = CreateRoundedRectPath(rect, 4))
                using (SolidBrush b = new SolidBrush(bg))
                {
                    g.FillPath(b, p);
                }
            }

            Color starColor;
            if (isFallback)
            {
                starColor = lightTitleBar ? Color.FromArgb(255, 198, 134, 0) : Color.FromArgb(255, 255, 208, 72);
            }
            else if (isHovered)
            {
                starColor = lightTitleBar ? Color.FromArgb(230, 30, 35, 45) : Color.FromArgb(230, 235, 240, 250);
            }
            else
            {
                starColor = lightTitleBar ? Color.FromArgb(145, 45, 52, 65) : Color.FromArgb(130, 200, 210, 225);
            }

            DrawStar(g, rect, starColor, isFallback);
        }

        private static void DrawMenuButton(Graphics g, Rectangle rect, bool isHovered, bool lightTitleBar)
        {
            if (isHovered)
            {
                Color hoverBg = lightTitleBar ? Color.FromArgb(35, 0, 0, 0) : Color.FromArgb(75, 255, 255, 255);
                using (GraphicsPath p = CreateRoundedRectPath(rect, 4))
                using (SolidBrush b = new SolidBrush(hoverBg))
                {
                    g.FillPath(b, p);
                }
            }

            Color dotColor = isHovered
                ? (lightTitleBar ? Color.FromArgb(245, 20, 24, 32) : Color.FromArgb(245, 255, 255, 255))
                : (lightTitleBar ? Color.FromArgb(175, 42, 48, 60) : Color.FromArgb(165, 220, 228, 240));
            using (SolidBrush b = new SolidBrush(dotColor))
            {
                float cy = rect.Top + rect.Height / 2f;
                float cx = rect.Left + rect.Width / 2f;
                float r = 1.6f;
                g.FillEllipse(b, cx - 5.5f - r, cy - r, r * 2, r * 2);
                g.FillEllipse(b, cx - r, cy - r, r * 2, r * 2);
                g.FillEllipse(b, cx + 5.5f - r, cy - r, r * 2, r * 2);
            }
        }

        private static void DrawStar(Graphics g, Rectangle rect, Color color, bool filled)
        {
            float cx = rect.Left + rect.Width / 2f;
            float cy = rect.Top + rect.Height / 2f;
            float outerR = 6.2f;
            float innerR = 2.8f;

            PointF[] pts = new PointF[10];
            for (int i = 0; i < 10; i++)
            {
                double angle = -Math.PI / 2.0 + i * Math.PI / 5.0;
                float r = (i % 2 == 0) ? outerR : innerR;
                pts[i] = new PointF(cx + (float)(Math.Cos(angle) * r), cy + (float)(Math.Sin(angle) * r));
            }

            if (filled)
            {
                using (SolidBrush b = new SolidBrush(color))
                {
                    g.FillPolygon(b, pts);
                }
            }
            else
            {
                using (Pen p = new Pen(color, 1.3f))
                {
                    g.DrawPolygon(p, pts);
                }
            }
        }

        private static void DrawResizeHighlight(Graphics g, int width, int height, HitZone zone)
        {
            Color accent = Color.FromArgb(200, 110, 175, 255);
            using (Pen pen = new Pen(accent, 2.5f))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;

                switch (zone)
                {
                    case HitZone.ResizeLeft:
                        g.DrawLine(pen, 1.5f, 12, 1.5f, height - 12);
                        break;
                    case HitZone.ResizeRight:
                        g.DrawLine(pen, width - 2f, 12, width - 2f, height - 12);
                        break;
                    case HitZone.ResizeTop:
                        g.DrawLine(pen, 12, 1.5f, width - 12, 1.5f);
                        break;
                    case HitZone.ResizeBottom:
                        g.DrawLine(pen, 12, height - 2f, width - 12, height - 2f);
                        break;
                    case HitZone.ResizeTopLeft:
                        g.DrawLine(pen, 2, 18, 2, 6);
                        g.DrawLine(pen, 6, 2, 18, 2);
                        break;
                    case HitZone.ResizeTopRight:
                        g.DrawLine(pen, width - 18, 2, width - 6, 2);
                        g.DrawLine(pen, width - 2, 6, width - 2, 18);
                        break;
                    case HitZone.ResizeBottomLeft:
                        g.DrawLine(pen, 2, height - 18, 2, height - 6);
                        g.DrawLine(pen, 6, height - 2, 18, height - 2);
                        break;
                    case HitZone.ResizeBottomRight:
                        g.DrawLine(pen, width - 18, height - 2, width - 6, height - 2);
                        g.DrawLine(pen, width - 2, height - 18, width - 2, height - 6);
                        break;
                }
            }
        }

        private static Rectangle ToRelative(Rectangle screenRect, ContainerModel model)
        {
            return new Rectangle(screenRect.X - model.X, screenRect.Y - model.Y, screenRect.Width, screenRect.Height);
        }

        private static GraphicsPath CreateRoundedRectPath(RectangleF rect, float radius)
        {
            GraphicsPath path = new GraphicsPath();
            float d = radius * 2f;
            if (d > rect.Width) d = rect.Width;
            if (d > rect.Height) d = rect.Height;

            path.AddArc(rect.X, rect.Y, d, d, 180, 90);
            path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
            path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
            path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }
}
