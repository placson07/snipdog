using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace SnipDog
{
    public static class ColorPickerHelper
    {
        public static string FormatHex(Color c)
        {
            return string.Format("#{0:X2}{1:X2}{2:X2}", c.R, c.G, c.B);
        }

        public static string FormatRgb(Color c)
        {
            return string.Format("rgb({0}, {1}, {2})", c.R, c.G, c.B);
        }

        public static Color SamplePixel(Bitmap bmp, int x, int y)
        {
            if (bmp == null) return Color.Black;
            int cx = Math.Max(0, Math.Min(bmp.Width - 1, x));
            int cy = Math.Max(0, Math.Min(bmp.Height - 1, y));
            return bmp.GetPixel(cx, cy);
        }

        public static Point ComputeLoupeLocation(Point cursorLocal, Size loupeSize, Size surfaceSize, int offset = 22)
        {
            int x = cursorLocal.X + offset;
            int y = cursorLocal.Y + offset;

            if (x + loupeSize.Width > surfaceSize.Width - 8)
                x = cursorLocal.X - loupeSize.Width - offset;
            if (y + loupeSize.Height > surfaceSize.Height - 8)
                y = cursorLocal.Y - loupeSize.Height - offset;

            if (x < 8) x = 8;
            if (y < 8) y = 8;
            if (x + loupeSize.Width > surfaceSize.Width - 8)
                x = Math.Max(0, surfaceSize.Width - loupeSize.Width - 8);
            if (y + loupeSize.Height > surfaceSize.Height - 8)
                y = Math.Max(0, surfaceSize.Height - loupeSize.Height - 8);

            return new Point(x, y);
        }

        public static bool CopyText(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            for (int attempt = 0; attempt < 3; attempt++)
            {
                try
                {
                    Clipboard.SetText(text);
                    return true;
                }
                catch
                {
                    if (attempt < 2) System.Threading.Thread.Sleep(25);
                }
            }
            return false;
        }
    }

    public sealed class ColorPickerOverlay : Form
    {
        private const int GridCount = 13;       // odd so center pixel sits in middle cell
        private const int BaseCellSize = 10;    // scaled by monitor DPI

        private Bitmap _desktop;
        private Rectangle _virtualRect;
        private Point _cursorLocal;
        private Color _currentColor = Color.Black;
        private bool _active;

        private readonly Font _monoFont = new Font("Consolas", 10f, FontStyle.Bold);
        private readonly Font _subFont = new Font("Segoe UI", 8f, FontStyle.Regular);
        private readonly Font _hintFont = new Font("Segoe UI", 9.5f, FontStyle.Bold);
        private readonly Brush _panelBg = new SolidBrush(Color.FromArgb(238, 17, 24, 39));
        private readonly Pen _panelBorder = new Pen(Color.FromArgb(140, 255, 255, 255), 1.5f);
        private readonly Pen _gridPen = new Pen(Color.FromArgb(55, 255, 255, 255), 1f);
        private readonly Pen _centerOuterPen = new Pen(Color.Black, 2.5f);
        private readonly Pen _centerInnerPen = new Pen(Color.White, 1.2f);
        private readonly Brush _textBrush = new SolidBrush(ColorTranslator.FromHtml("#F8FAFC"));
        private readonly Brush _mutedBrush = new SolidBrush(ColorTranslator.FromHtml("#CBD5E1"));

        // (color, formattedText, copiedRgb) — caller applies color BEFORE copying text so clipboard stays exact
        public event Action<Color, string, bool> ColorPicked;
        public event Action Cancelled;

        public ColorPickerOverlay()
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
                cp.ExStyle |= Win32.WS_EX_TOOLWINDOW;
                cp.ExStyle |= Win32.WS_EX_TOPMOST;
                return cp;
            }
        }

        public void StartPicker()
        {
            ReleaseDesktop();
            _desktop = CaptureOverlay.CaptureVirtualDesktop(out _virtualRect);
            _active = true;
            _cursorLocal = new Point(Cursor.Position.X - _virtualRect.Left, Cursor.Position.Y - _virtualRect.Top);
            _currentColor = ColorPickerHelper.SamplePixel(_desktop, _cursorLocal.X, _cursorLocal.Y);

            Bounds = _virtualRect;
            Show();
            BringToFront();
            Activate();
            Focus();
            Invalidate();
        }

        public void CancelPicker()
        {
            if (!_active) return;
            _active = false;
            Hide();
            ReleaseDesktop();
            if (Cancelled != null) Cancelled();
        }

        private void PickCurrent(bool copyRgb)
        {
            if (!_active || _desktop == null) return;
            Color c = ColorPickerHelper.SamplePixel(_desktop, _cursorLocal.X, _cursorLocal.Y);
            string formatted = copyRgb ? ColorPickerHelper.FormatRgb(c) : ColorPickerHelper.FormatHex(c);

            _active = false;
            Hide();
            ReleaseDesktop();

            if (ColorPicked != null) ColorPicked(c, formatted, copyRgb);
        }

        protected override void OnPaintBackground(PaintEventArgs e) { }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (_desktop == null) return;
            var g = e.Graphics;
            g.CompositingMode = CompositingMode.SourceCopy;
            g.DrawImageUnscaled(_desktop, 0, 0);
            g.CompositingMode = CompositingMode.SourceOver;

            // Top instruction pill on the active monitor
            var activeScreen = Screen.FromPoint(Cursor.Position) ?? Screen.PrimaryScreen;
            if (activeScreen != null)
            {
                string hint = "Click: Copy HEX  ·  Right-click / Shift+Click: Copy RGB  ·  Esc: Cancel";
                var sz = g.MeasureString(hint, _hintFont);
                float bw = sz.Width + 28f;
                float bh = sz.Height + 12f;
                float bx = (activeScreen.Bounds.Left - _virtualRect.Left) + (activeScreen.Bounds.Width - bw) * 0.5f;
                float by = (activeScreen.Bounds.Top - _virtualRect.Top) + 18f;
                var pill = new RectangleF(bx, by, bw, bh);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (var path = GeometryHelper.RoundedRectPath(pill, 8f))
                {
                    g.FillPath(_panelBg, path);
                    g.DrawPath(_panelBorder, path);
                }
                using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                {
                    g.DrawString(hint, _hintFont, _textBrush, pill, sf);
                }
            }

            // Magnifier loupe following cursor
            var screenLocal = activeScreen != null
                ? new Rectangle(activeScreen.Bounds.Left - _virtualRect.Left, activeScreen.Bounds.Top - _virtualRect.Top, activeScreen.Bounds.Width, activeScreen.Bounds.Height)
                : new Rectangle(0, 0, Width, Height);

            // DPI-aware dynamic loupe sizing so RGB/coords never clip at 125/150/200% scaling
            float dpiScale = Math.Max(1f, g.DpiX / 96f);
            int cellSize = Math.Max(BaseCellSize, (int)Math.Round(BaseCellSize * Math.Min(1.5f, dpiScale)));
            int gridSize = GridCount * cellSize;
            int pad = (int)Math.Round(10 * dpiScale);
            int swatchSize = (int)Math.Round(34 * dpiScale);

            string hex = ColorPickerHelper.FormatHex(_currentColor);
            string rgbText = "RGB " + string.Format("{0}, {1}, {2}", _currentColor.R, _currentColor.G, _currentColor.B);
            string coordText = string.Format("X {0} · Y {1}", _cursorLocal.X + _virtualRect.Left, _cursorLocal.Y + _virtualRect.Top);

            SizeF hexSz = g.MeasureString(hex, _monoFont);
            SizeF rgbSz = g.MeasureString("RGB 255, 255, 255", _subFont);
            SizeF coordSz = g.MeasureString(coordText, _subFont);
            float maxTextW = Math.Max(hexSz.Width, Math.Max(rgbSz.Width, coordSz.Width));
            int textColW = (int)Math.Ceiling(maxTextW);
            int infoRowW = pad + swatchSize + (int)Math.Round(8 * dpiScale) + textColW + pad;
            int loupeWidth = Math.Max(gridSize + pad * 2, infoRowW);
            int lineH1 = (int)Math.Ceiling(hexSz.Height);
            int lineH2 = (int)Math.Ceiling(rgbSz.Height);
            int infoRowH = Math.Max(swatchSize, lineH1 + lineH2 * 2);
            int loupeHeight = pad + gridSize + (int)Math.Round(8 * dpiScale) + infoRowH + pad;

            Point localInScreen = new Point(_cursorLocal.X - screenLocal.Left, _cursorLocal.Y - screenLocal.Top);
            Point relLoc = ColorPickerHelper.ComputeLoupeLocation(localInScreen, new Size(loupeWidth, loupeHeight), screenLocal.Size, (int)Math.Round(22 * dpiScale));
            int lx = screenLocal.Left + relLoc.X;
            int ly = screenLocal.Top + relLoc.Y;

            var cardRect = new RectangleF(lx, ly, loupeWidth, loupeHeight);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var cardPath = GeometryHelper.RoundedRectPath(cardRect, 10f))
            {
                g.FillPath(_panelBg, cardPath);
                g.DrawPath(_panelBorder, cardPath);
            }

            int gx = lx + (loupeWidth - gridSize) / 2;
            int gy = ly + pad;
            int half = GridCount / 2;

            g.SmoothingMode = SmoothingMode.None;
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = PixelOffsetMode.Half;

            for (int row = 0; row < GridCount; row++)
            {
                int sy = _cursorLocal.Y + (row - half);
                for (int col = 0; col < GridCount; col++)
                {
                    int sx = _cursorLocal.X + (col - half);
                    Color px = (sx >= 0 && sy >= 0 && sx < _desktop.Width && sy < _desktop.Height)
                        ? _desktop.GetPixel(sx, sy)
                        : Color.FromArgb(30, 41, 59);
                    using (var b = new SolidBrush(px))
                    {
                        g.FillRectangle(b, gx + col * cellSize, gy + row * cellSize, cellSize, cellSize);
                    }
                }
            }

            for (int i = 0; i <= GridCount; i++)
            {
                g.DrawLine(_gridPen, gx + i * cellSize, gy, gx + i * cellSize, gy + gridSize);
                g.DrawLine(_gridPen, gx, gy + i * cellSize, gx + gridSize, gy + i * cellSize);
            }

            // Center pixel reticle
            var centerCell = new Rectangle(gx + half * cellSize, gy + half * cellSize, cellSize, cellSize);
            g.DrawRectangle(_centerOuterPen, centerCell);
            g.DrawRectangle(_centerInnerPen, centerCell);
            g.DrawRectangle(_panelBorder, gx, gy, gridSize, gridSize);

            // Color swatch + HEX / RGB readout
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            int infoY = gy + gridSize + (int)Math.Round(8 * dpiScale);
            var swatchRect = new RectangleF(lx + pad, infoY + Math.Max(0, (infoRowH - swatchSize) / 2f), swatchSize, swatchSize);
            using (var swBrush = new SolidBrush(_currentColor))
            using (var swPath = GeometryHelper.RoundedRectPath(swatchRect, 6f))
            {
                g.FillPath(swBrush, swPath);
                g.DrawPath(_panelBorder, swPath);
            }

            int textX = lx + pad + swatchSize + (int)Math.Round(8 * dpiScale);
            g.DrawString(hex, _monoFont, _textBrush, textX, infoY);
            g.DrawString(rgbText, _subFont, _mutedBrush, textX, infoY + lineH1);
            g.DrawString(coordText, _subFont, _mutedBrush, textX, infoY + lineH1 + lineH2);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (!_active || _desktop == null) return;
            _cursorLocal = e.Location;
            _currentColor = ColorPickerHelper.SamplePixel(_desktop, _cursorLocal.X, _cursorLocal.Y);
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (!_active) return;
            if (e.Button == MouseButtons.Right)
            {
                PickCurrent(true);
                return;
            }
            if (e.Button == MouseButtons.Left)
            {
                bool shift = (ModifierKeys & Keys.Shift) != 0;
                PickCurrent(shift);
            }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape)
            {
                CancelPicker();
                e.Handled = true;
                return;
            }
            if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Return)
            {
                PickCurrent(e.Shift);
                e.Handled = true;
                return;
            }
            if (e.KeyCode == Keys.Left || e.KeyCode == Keys.Right || e.KeyCode == Keys.Up || e.KeyCode == Keys.Down)
            {
                int dx = e.KeyCode == Keys.Left ? -1 : (e.KeyCode == Keys.Right ? 1 : 0);
                int dy = e.KeyCode == Keys.Up ? -1 : (e.KeyCode == Keys.Down ? 1 : 0);
                Cursor.Position = new Point(Cursor.Position.X + dx, Cursor.Position.Y + dy);
                _cursorLocal = new Point(Cursor.Position.X - _virtualRect.Left, Cursor.Position.Y - _virtualRect.Top);
                _currentColor = ColorPickerHelper.SamplePixel(_desktop, _cursorLocal.X, _cursorLocal.Y);
                Invalidate();
                e.Handled = true;
            }
        }

        private void ReleaseDesktop()
        {
            if (_desktop != null)
            {
                _desktop.Dispose();
                _desktop = null;
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                ReleaseDesktop();
                _monoFont.Dispose();
                _subFont.Dispose();
                _hintFont.Dispose();
                _panelBg.Dispose();
                _panelBorder.Dispose();
                _gridPen.Dispose();
                _centerOuterPen.Dispose();
                _centerInnerPen.Dispose();
                _textBrush.Dispose();
                _mutedBrush.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
