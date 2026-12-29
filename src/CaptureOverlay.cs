using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace SnipDog
{
    public sealed class CaptureOverlay : Form
    {
        public const int MinSelectionSize = 4;

        private Bitmap _desktop;
        private Bitmap _dimmed;
        private Rectangle _virtualRect;
        private bool _dragging;
        private Point _origin;
        private Point _current;
        private Point _cursorPos;
        private string _hintText = "Drag to select  ·  Enter for full screen  ·  Esc to cancel";

        private readonly Pen _borderPen = new Pen(ColorTranslator.FromHtml("#E53935"), 2f);
        private readonly Pen _hoverPen = new Pen(ColorTranslator.FromHtml("#3B82F6"), 3f);
        private readonly Pen _guidePen = new Pen(Color.FromArgb(115, 255, 255, 255), 1f) { DashStyle = DashStyle.Dash };
        private readonly Font _pillFont = new Font("Segoe UI", 9f, FontStyle.Bold);
        private readonly Font _hintFont = new Font("Segoe UI", 10f, FontStyle.Bold);
        private readonly Brush _pillBg = new SolidBrush(Color.FromArgb(220, 17, 24, 39));
        private readonly Brush _badgeBlueBg = new SolidBrush(ColorTranslator.FromHtml("#2563EB"));
        private readonly Brush _hintBg = new SolidBrush(Color.FromArgb(228, 24, 27, 32));
        private readonly Pen _hintBorder = new Pen(Color.FromArgb(45, 255, 255, 255), 1f);
        private readonly Brush _textBrush = new SolidBrush(ColorTranslator.FromHtml("#F3F4F6"));

        public event Action<Bitmap> Captured;
        public event Action<Rectangle, Bitmap> RegionSelected;
        public event Action<Rectangle, Bitmap, Point> ScrollRegionSelected;
        public event Action Cancelled;

        private bool _emitRegionOnly;
        private readonly List<Rectangle> _windowRects = new List<Rectangle>();
        private Rectangle _hoveredWindowRect = Rectangle.Empty;

        public static Rectangle HitTestWindowRect(IList<Rectangle> rects, Point pt)
        {
            if (rects == null) return Rectangle.Empty;
            for (int i = 0; i < rects.Count; i++)
            {
                if (rects[i].Contains(pt)) return rects[i];
            }
            return Rectangle.Empty;
        }

        public CaptureOverlay()
        {
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            ShowInTaskbar = false;
            KeyPreview = true;
            Cursor = Cursors.Cross;
            DoubleBuffered = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= 0x00000080; // WS_EX_TOOLWINDOW
                cp.ExStyle |= 0x00000008; // WS_EX_TOPMOST
                return cp;
            }
        }

        public static Bitmap CaptureVirtualDesktop(out Rectangle virtualRect)
        {
            virtualRect = SystemInformation.VirtualScreen;
            int w = Math.Max(1, virtualRect.Width);
            int h = Math.Max(1, virtualRect.Height);

            var bmp = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.CopyFromScreen(virtualRect.Left, virtualRect.Top, 0, 0, new Size(w, h), CopyPixelOperation.SourceCopy);
            }
            return bmp;
        }

        private Bitmap BuildDimmedBackdrop()
        {
            var dimmed = new Bitmap(_desktop.Width, _desktop.Height, PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(dimmed))
            {
                g.CompositingMode = CompositingMode.SourceCopy;
                g.DrawImageUnscaled(_desktop, 0, 0);
                g.CompositingMode = CompositingMode.SourceOver;
                using (var shade = new SolidBrush(Color.FromArgb(125, 0, 0, 0)))
                {
                    g.FillRectangle(shade, 0, 0, dimmed.Width, dimmed.Height);
                }

                var active = Screen.FromPoint(Cursor.Position) ?? Screen.PrimaryScreen;
                if (active != null)
                {
                    var bounds = active.Bounds;
                    int localLeft = bounds.Left - _virtualRect.Left;
                    int localTop = bounds.Top - _virtualRect.Top;
                    var sz = g.MeasureString(_hintText, _hintFont);
                    float bw = sz.Width + 28f;
                    float bh = sz.Height + 14f;
                    float bx = localLeft + (bounds.Width - bw) * 0.5f;
                    float by = localTop + 18f;
                    var banner = new RectangleF(bx, by, bw, bh);

                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    using (var path = RoundedRect(banner, 8f))
                    {
                        g.FillPath(_hintBg, path);
                        g.DrawPath(_hintBorder, path);
                    }
                    using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                    {
                        g.DrawString(_hintText, _hintFont, _textBrush, banner, sf);
                    }
                }
            }
            return dimmed;
        }

        public void StartCapture(string hintText = null, bool emitRegionOnly = false)
        {
            ReleaseBitmaps();
            _emitRegionOnly = emitRegionOnly;
            Cursor = Cursors.Cross;
            _hintText = string.IsNullOrEmpty(hintText)
                ? "Drag to select  ·  Enter for full screen  ·  Esc to cancel"
                : hintText;

            _desktop = CaptureVirtualDesktop(out _virtualRect);
            _dimmed = BuildDimmedBackdrop();
            _dragging = false;
            _origin = Point.Empty;
            _current = Point.Empty;
            _cursorPos = new Point(Cursor.Position.X - _virtualRect.Left, Cursor.Position.Y - _virtualRect.Top);
            _windowRects.Clear();
            _hoveredWindowRect = Rectangle.Empty;

            Bounds = _virtualRect;
            Show();
            BringToFront();
            Activate();
            Focus();
            Invalidate();
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            // Prevent flicker; OnPaint covers 100% of surface.
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (_dimmed == null || _desktop == null) return;
            var g = e.Graphics;
            g.CompositingMode = CompositingMode.SourceCopy;
            g.DrawImageUnscaled(_dimmed, 0, 0);
            g.CompositingMode = CompositingMode.SourceOver;

            if (_dragging)
            {
                var sel = NormalizedRect(_origin, _current);
                if (sel.Width > 0 && sel.Height > 0)
                {
                    var clipped = Rectangle.Intersect(sel, new Rectangle(0, 0, _desktop.Width, _desktop.Height));
                    if (!clipped.IsEmpty)
                    {
                        g.CompositingMode = CompositingMode.SourceCopy;
                        g.DrawImage(_desktop, clipped, clipped, GraphicsUnit.Pixel);
                        g.CompositingMode = CompositingMode.SourceOver;
                    }
                    g.DrawRectangle(_borderPen, sel.X, sel.Y, Math.Max(1, sel.Width - 1), Math.Max(1, sel.Height - 1));

                    string label = sel.Width + " × " + sel.Height;
                    var sz = g.MeasureString(label, _pillFont);
                    float pw = sz.Width + 14f;
                    float ph = sz.Height + 6f;
                    float px = sel.Left;
                    float py = sel.Top - ph - 6f;
                    if (py < 4f) py = sel.Bottom + 6f;
                    if (px + pw > Width - 4f) px = Width - pw - 4f;
                    if (px < 4f) px = 4f;
                    var pillRect = new RectangleF(px, py, pw, ph);
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    using (var path = RoundedRect(pillRect, 5f))
                    {
                        g.FillPath(_pillBg, path);
                    }
                    using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                    {
                        g.DrawString(label, _pillFont, _textBrush, pillRect, sf);
                    }
                    g.SmoothingMode = SmoothingMode.None;
                }
            }
            else
            {
                g.DrawLine(_guidePen, _cursorPos.X, 0, _cursorPos.X, Height);
                g.DrawLine(_guidePen, 0, _cursorPos.Y, Width, _cursorPos.Y);
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Right)
            {
                CancelCapture();
                return;
            }
            if (e.Button == MouseButtons.Left)
            {
                _dragging = true;
                _origin = e.Location;
                _current = e.Location;
                Capture = true;
                Invalidate();
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            _cursorPos = e.Location;
            if (_dragging)
            {
                _current = e.Location;
            }
            Invalidate();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left || !_dragging) return;
            _dragging = false;
            Capture = false;
            var sel = NormalizedRect(_origin, e.Location);
            if (sel.Width < MinSelectionSize || sel.Height < MinSelectionSize)
            {
                Invalidate();
                return;
            }
            var centerPt = new Point(
                sel.Left + _virtualRect.Left + sel.Width / 2,
                sel.Top + _virtualRect.Top + sel.Height / 2);
            FinishSelection(sel, _emitRegionOnly ? (Point?)centerPt : null);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape)
            {
                CancelCapture();
                e.Handled = true;
                return;
            }
            if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Return)
            {
                if (_emitRegionOnly)
                {
                    e.Handled = true;
                    return;
                }
                var active = Screen.FromPoint(Cursor.Position) ?? Screen.PrimaryScreen;
                if (active != null)
                {
                    var local = new Rectangle(
                        active.Bounds.Left - _virtualRect.Left,
                        active.Bounds.Top - _virtualRect.Top,
                        active.Bounds.Width,
                        active.Bounds.Height);
                    FinishSelection(local);
                }
                e.Handled = true;
            }
        }

        private void FinishSelection(Rectangle localRect, Point? scrollPoint = null)
        {
            var clipped = Rectangle.Intersect(localRect, new Rectangle(0, 0, _desktop.Width, _desktop.Height));
            if (clipped.Width < MinSelectionSize || clipped.Height < MinSelectionSize)
            {
                CancelCapture();
                return;
            }

            Bitmap crop = _desktop.Clone(clipped, PixelFormat.Format32bppArgb);
            var screenRect = new Rectangle(
                clipped.Left + _virtualRect.Left,
                clipped.Top + _virtualRect.Top,
                clipped.Width,
                clipped.Height);

            Hide();
            ReleaseBitmaps();

            if (_emitRegionOnly)
            {
                var pt = scrollPoint ?? new Point(screenRect.Left + screenRect.Width / 2, screenRect.Top + screenRect.Height / 2);
                if (ScrollRegionSelected != null)
                {
                    ScrollRegionSelected(screenRect, crop, pt);
                }
                else if (RegionSelected != null)
                {
                    RegionSelected(screenRect, crop);
                }
                else
                {
                    crop.Dispose();
                }
            }
            else
            {
                if (Captured != null) Captured(crop);
                else crop.Dispose();
            }
        }

        public void CancelCapture()
        {
            _dragging = false;
            Capture = false;
            Hide();
            ReleaseBitmaps();
            if (Cancelled != null) Cancelled();
        }

        private void ReleaseBitmaps()
        {
            if (_dimmed != null) { _dimmed.Dispose(); _dimmed = null; }
            if (_desktop != null) { _desktop.Dispose(); _desktop = null; }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                ReleaseBitmaps();
                _borderPen.Dispose();
                _hoverPen.Dispose();
                _guidePen.Dispose();
                _pillFont.Dispose();
                _hintFont.Dispose();
                _pillBg.Dispose();
                _badgeBlueBg.Dispose();
                _hintBg.Dispose();
                _hintBorder.Dispose();
                _textBrush.Dispose();
            }
            base.Dispose(disposing);
        }

        private static Rectangle NormalizedRect(Point a, Point b)
        {
            int x = Math.Min(a.X, b.X);
            int y = Math.Min(a.Y, b.Y);
            int w = Math.Abs(b.X - a.X);
            int h = Math.Abs(b.Y - a.Y);
            return new Rectangle(x, y, w, h);
        }

        private static GraphicsPath RoundedRect(RectangleF r, float radius)
        {
            float d = radius * 2f;
            var path = new GraphicsPath();
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }
}
