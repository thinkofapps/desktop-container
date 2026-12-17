using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace DesktopContainer
{
    public sealed class DrawContainerOverlayForm : Form
    {
        private bool _isDrawing;
        private Point _startPt;
        private Point _currentPt;

        public Rectangle DrawnBounds { get; private set; }
        public bool HasResult { get; private set; }

        public DrawContainerOverlayForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            DoubleBuffered = true;
            Cursor = Cursors.Cross;
            BackColor = Color.FromArgb(18, 22, 30);
            Opacity = 0.35;
            KeyPreview = true;
            Bounds = SystemInformation.VirtualScreen;
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape)
            {
                HasResult = false;
                DialogResult = DialogResult.Cancel;
                Close();
                return;
            }
            base.OnKeyDown(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Right)
            {
                HasResult = false;
                DialogResult = DialogResult.Cancel;
                Close();
                return;
            }
            if (e.Button == MouseButtons.Left)
            {
                _isDrawing = true;
                _startPt = e.Location;
                _currentPt = e.Location;
                Invalidate();
            }
            base.OnMouseDown(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (_isDrawing)
            {
                _currentPt = e.Location;
                Invalidate();
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (_isDrawing && e.Button == MouseButtons.Left)
            {
                _isDrawing = false;
                _currentPt = e.Location;
                Rectangle localRect = MakeRect(_startPt, _currentPt);
                Rectangle screenRect = new Rectangle(
                    Bounds.Left + localRect.Left,
                    Bounds.Top + localRect.Top,
                    Math.Max(ContainerLayout.MinContainerWidth, localRect.Width),
                    Math.Max(ContainerLayout.MinContainerHeight, localRect.Height));

                if (localRect.Width >= 40 && localRect.Height >= 40)
                {
                    DrawnBounds = screenRect;
                    HasResult = true;
                    DialogResult = DialogResult.OK;
                }
                else
                {
                    HasResult = false;
                    DialogResult = DialogResult.Cancel;
                }
                Close();
            }
            base.OnMouseUp(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            using (Font hintFont = new Font("Segoe UI", 12f, FontStyle.Bold))
            using (SolidBrush hintBrush = new SolidBrush(Color.White))
            {
                string hint = "Drag on the desktop to create a Container container (Esc or Right-Click to cancel)";
                Rectangle primary = Screen.PrimaryScreen != null ? Screen.PrimaryScreen.Bounds : Bounds;
                float hx = (primary.Left - Bounds.Left) + primary.Width / 2f;
                float hy = (primary.Top - Bounds.Top) + 48f;
                using (StringFormat sf = new StringFormat())
                {
                    sf.Alignment = StringAlignment.Center;
                    g.DrawString(hint, hintFont, hintBrush, hx, hy, sf);
                }
            }

            if (_isDrawing)
            {
                Rectangle r = MakeRect(_startPt, _currentPt);
                using (SolidBrush fill = new SolidBrush(Color.FromArgb(110, 70, 140, 255)))
                using (Pen border = new Pen(Color.FromArgb(240, 140, 195, 255), 2f))
                {
                    g.FillRectangle(fill, r);
                    g.DrawRectangle(border, r);
                }
            }
        }

        private static Rectangle MakeRect(Point a, Point b)
        {
            int x = Math.Min(a.X, b.X);
            int y = Math.Min(a.Y, b.Y);
            int w = Math.Abs(a.X - b.X);
            int h = Math.Abs(a.Y - b.Y);
            return new Rectangle(x, y, w, h);
        }
    }
}
