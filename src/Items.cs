using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace SnipDog
{
    public static class GeometryHelper
    {
        public const float HandleRadius = 6f;
        public const float HandleHitRadius = 12f;

        public static PointF SnapArrowEnd(PointF start, PointF end)
        {
            double dx = end.X - start.X;
            double dy = end.Y - start.Y;
            double dist = Math.Sqrt(dx * dx + dy * dy);
            if (dist < 1.0) return end;
            double angle = Math.Atan2(dy, dx);
            double snapped = Math.Round(angle / (Math.PI / 4.0)) * (Math.PI / 4.0);
            return new PointF(
                (float)(start.X + Math.Cos(snapped) * dist),
                (float)(start.Y + Math.Sin(snapped) * dist));
        }

        public static RectangleF ConstrainSquare(PointF origin, PointF target)
        {
            float dx = target.X - origin.X;
            float dy = target.Y - origin.Y;
            float side = Math.Max(Math.Abs(dx), Math.Abs(dy));
            float ex = origin.X + (dx >= 0 ? side : -side);
            float ey = origin.Y + (dy >= 0 ? side : -side);
            return NormalizeRect(origin, new PointF(ex, ey));
        }

        public static RectangleF NormalizeRect(PointF a, PointF b)
        {
            float x = Math.Min(a.X, b.X);
            float y = Math.Min(a.Y, b.Y);
            float w = Math.Abs(b.X - a.X);
            float h = Math.Abs(b.Y - a.Y);
            return new RectangleF(x, y, w, h);
        }

        public static float DistanceToPoint(PointF a, PointF b)
        {
            float dx = a.X - b.X;
            float dy = a.Y - b.Y;
            return (float)Math.Sqrt(dx * dx + dy * dy);
        }

        public static float DistanceToSegment(PointF p, PointF a, PointF b)
        {
            float dx = b.X - a.X;
            float dy = b.Y - a.Y;
            float lenSq = dx * dx + dy * dy;
            if (lenSq < 1e-4f) return DistanceToPoint(p, a);
            float t = ((p.X - a.X) * dx + (p.Y - a.Y) * dy) / lenSq;
            if (t < 0f) t = 0f;
            else if (t > 1f) t = 1f;
            var proj = new PointF(a.X + t * dx, a.Y + t * dy);
            return DistanceToPoint(p, proj);
        }

        public static GraphicsPath RoundedRectPath(RectangleF rect, float radius)
        {
            float r = Math.Min(radius, Math.Min(rect.Width, rect.Height) * 0.5f);
            float d = r * 2f;
            var path = new GraphicsPath();
            if (d <= 0.1f)
            {
                path.AddRectangle(rect);
                return path;
            }
            path.AddArc(rect.X, rect.Y, d, d, 180, 90);
            path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
            path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
            path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }

    public static class FastBlur
    {
        /// <summary>
        /// Ultra-fast 3-pass separable sliding-window box blur using unsafe LockBits (O(W*H)).
        /// Approximates a smooth Gaussian blur with zero GetPixel/SetPixel overhead.
        /// </summary>
        public static unsafe Bitmap Apply(Bitmap source, Rectangle region, int radius)
        {
            if (source == null) return null;
            var bounds = new Rectangle(0, 0, source.Width, source.Height);
            var clipped = Rectangle.Intersect(region, bounds);
            if (clipped.Width <= 0 || clipped.Height <= 0) return null;

            int w = clipped.Width;
            int h = clipped.Height;
            int rad = Math.Max(1, Math.Min(40, radius));

            var patch = source.Clone(clipped, PixelFormat.Format32bppArgb);
            var rect = new Rectangle(0, 0, w, h);
            BitmapData data = patch.LockBits(rect, ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
            try
            {
                int stride = data.Stride;
                int len = Math.Abs(stride) * h;
                byte[] src = new byte[len];
                byte[] tmp = new byte[len];
                System.Runtime.InteropServices.Marshal.Copy(data.Scan0, src, 0, len);

                // 3-pass box blur approximates Gaussian nicely
                for (int pass = 0; pass < 3; pass++)
                {
                    BoxBlurH(src, tmp, w, h, stride, rad);
                    BoxBlurV(tmp, src, w, h, stride, rad);
                }

                System.Runtime.InteropServices.Marshal.Copy(src, 0, data.Scan0, len);
            }
            finally
            {
                patch.UnlockBits(data);
            }
            return patch;
        }

        private static void BoxBlurH(byte[] src, byte[] dst, int w, int h, int stride, int r)
        {
            int diam = r * 2 + 1;
            float inv = 1f / diam;
            for (int y = 0; y < h; y++)
            {
                int row = y * stride;
                int bSum = 0, gSum = 0, rSum = 0, aSum = 0;
                int first = row;
                int last = row + (w - 1) * 4;

                bSum += src[first] * (r + 1);
                gSum += src[first + 1] * (r + 1);
                rSum += src[first + 2] * (r + 1);
                aSum += src[first + 3] * (r + 1);

                for (int j = 1; j <= r; j++)
                {
                    int idx = row + Math.Min(w - 1, j) * 4;
                    bSum += src[idx];
                    gSum += src[idx + 1];
                    rSum += src[idx + 2];
                    aSum += src[idx + 3];
                }

                for (int x = 0; x < w; x++)
                {
                    int dstIdx = row + x * 4;
                    dst[dstIdx] = (byte)(bSum * inv);
                    dst[dstIdx + 1] = (byte)(gSum * inv);
                    dst[dstIdx + 2] = (byte)(rSum * inv);
                    dst[dstIdx + 3] = (byte)(aSum * inv);

                    int removeX = x - r;
                    int addX = x + r + 1;
                    int remIdx = removeX < 0 ? first : row + removeX * 4;
                    int addIdx = addX >= w ? last : row + addX * 4;

                    bSum += src[addIdx] - src[remIdx];
                    gSum += src[addIdx + 1] - src[remIdx + 1];
                    rSum += src[addIdx + 2] - src[remIdx + 2];
                    aSum += src[addIdx + 3] - src[remIdx + 3];
                }
            }
        }

        private static void BoxBlurV(byte[] src, byte[] dst, int w, int h, int stride, int r)
        {
            int diam = r * 2 + 1;
            float inv = 1f / diam;
            for (int x = 0; x < w; x++)
            {
                int col = x * 4;
                int bSum = 0, gSum = 0, rSum = 0, aSum = 0;
                int first = col;
                int last = (h - 1) * stride + col;

                bSum += src[first] * (r + 1);
                gSum += src[first + 1] * (r + 1);
                rSum += src[first + 2] * (r + 1);
                aSum += src[first + 3] * (r + 1);

                for (int j = 1; j <= r; j++)
                {
                    int idx = Math.Min(h - 1, j) * stride + col;
                    bSum += src[idx];
                    gSum += src[idx + 1];
                    rSum += src[idx + 2];
                    aSum += src[idx + 3];
                }

                for (int y = 0; y < h; y++)
                {
                    int dstIdx = y * stride + col;
                    dst[dstIdx] = (byte)(bSum * inv);
                    dst[dstIdx + 1] = (byte)(gSum * inv);
                    dst[dstIdx + 2] = (byte)(rSum * inv);
                    dst[dstIdx + 3] = (byte)(aSum * inv);

                    int removeY = y - r;
                    int addY = y + r + 1;
                    int remIdx = removeY < 0 ? first : removeY * stride + col;
                    int addIdx = addY >= h ? last : addY * stride + col;

                    bSum += src[addIdx] - src[remIdx];
                    gSum += src[addIdx + 1] - src[remIdx + 1];
                    rSum += src[addIdx + 2] - src[remIdx + 2];
                    aSum += src[addIdx + 3] - src[remIdx + 3];
                }
            }
        }
    }

    public abstract class AnnotationItem
    {
        public string ColorHex { get; set; }
        public int StrokeWidth { get; set; }
        public bool Selected { get; set; }

        protected AnnotationItem(string colorHex, int strokeWidth)
        {
            ColorHex = string.IsNullOrEmpty(colorHex) ? AppConfig.DefaultColorHex : colorHex;
            StrokeWidth = Math.Max(1, strokeWidth);
        }

        public Color GetColor()
        {
            return ColorTranslator.FromHtml(ColorHex);
        }

        public abstract RectangleF GetBounds();
        public abstract void Draw(Graphics g, float viewScale, bool isPreview);
        public abstract bool HitTest(PointF pt, float tolerance);
        public abstract void Translate(float dx, float dy);

        public virtual string HitTestHandle(PointF pt, float tolerance)
        {
            return null;
        }

        public virtual void ApplyStyle(string colorHex, int? strokeWidth)
        {
            if (colorHex != null) ColorHex = colorHex;
            if (strokeWidth.HasValue) StrokeWidth = Math.Max(1, strokeWidth.Value);
        }

        protected static void DrawHandle(Graphics g, PointF pt, float viewScale)
        {
            float r = GeometryHelper.HandleRadius / Math.Max(0.25f, viewScale);
            float lw = 2f / Math.Max(0.25f, viewScale);
            var rect = new RectangleF(pt.X - r, pt.Y - r, r * 2f, r * 2f);
            using (var b = new SolidBrush(Color.White))
            using (var p = new Pen(ColorTranslator.FromHtml("#2563EB"), lw))
            {
                g.FillEllipse(b, rect);
                g.DrawEllipse(p, rect);
            }
        }

        protected static void DrawSelectionBox(Graphics g, RectangleF rect, float viewScale)
        {
            float lw = 1.25f / Math.Max(0.25f, viewScale);
            using (var p = new Pen(ColorTranslator.FromHtml("#60A5FA"), lw) { DashStyle = DashStyle.Dash })
            {
                g.DrawRectangle(p, rect.X, rect.Y, rect.Width, rect.Height);
            }
        }
    }

    public sealed class ArrowItem : AnnotationItem
    {
        public PointF Start { get; set; }
        public PointF End { get; set; }

        public ArrowItem(PointF start, PointF end, string colorHex = AppConfig.DefaultColorHex, int strokeWidth = 5)
            : base(colorHex, strokeWidth)
        {
            Start = start;
            End = end;
        }

        public override RectangleF GetBounds()
        {
            float pad = 16f + StrokeWidth * 3f;
            var r = GeometryHelper.NormalizeRect(Start, End);
            r.Inflate(pad, pad);
            return r;
        }

        public override void Translate(float dx, float dy)
        {
            Start = new PointF(Start.X + dx, Start.Y + dy);
            End = new PointF(End.X + dx, End.Y + dy);
        }

        public override string HitTestHandle(PointF pt, float tolerance)
        {
            float dStart = GeometryHelper.DistanceToPoint(pt, Start);
            float dEnd = GeometryHelper.DistanceToPoint(pt, End);
            if (dEnd <= tolerance && dEnd <= dStart) return "end";
            if (dStart <= tolerance) return "start";
            return null;
        }

        public override bool HitTest(PointF pt, float tolerance)
        {
            return GeometryHelper.DistanceToSegment(pt, Start, End) <= Math.Max(tolerance, StrokeWidth + 6f);
        }

        public override void Draw(Graphics g, float viewScale, bool isPreview)
        {
            float dx = End.X - Start.X;
            float dy = End.Y - Start.Y;
            float len = (float)Math.Sqrt(dx * dx + dy * dy);
            if (len < 1f) return;

            float headLen = 12f + StrokeWidth * 2.4f;
            float halfW = 5.5f + StrokeWidth * 1.35f;
            float actualHead = Math.Min(headLen, len * 0.65f);
            float scale = headLen > 0f ? actualHead / headLen : 1f;
            float actualHalfW = halfW * scale;

            float ux = dx / len;
            float uy = dy / len;
            float px = -uy;
            float py = ux;

            var basePt = new PointF(End.X - ux * actualHead, End.Y - uy * actualHead);
            var left = new PointF(basePt.X + px * actualHalfW, basePt.Y + py * actualHalfW);
            var right = new PointF(basePt.X - px * actualHalfW, basePt.Y - py * actualHalfW);
            var shaftEnd = new PointF(End.X - ux * actualHead * 0.72f, End.Y - uy * actualHead * 0.72f);

            var headPoly = new[] { End, left, right };
            var col = GetColor();

            g.SmoothingMode = SmoothingMode.AntiAlias;
            // Subtle white halo for contrast over dark/busy backgrounds
            using (var haloPen = new Pen(Color.FromArgb(140, 255, 255, 255), StrokeWidth + 2.5f) { StartCap = LineCap.Round, EndCap = LineCap.Flat })
            {
                g.DrawLine(haloPen, Start, shaftEnd);
            }
            using (var shaftPen = new Pen(col, StrokeWidth) { StartCap = LineCap.Round, EndCap = LineCap.Flat })
            using (var headBrush = new SolidBrush(col))
            using (var headHalo = new Pen(Color.FromArgb(160, 255, 255, 255), 1.5f) { LineJoin = LineJoin.Round })
            {
                g.DrawLine(shaftPen, Start, shaftEnd);
                g.DrawPolygon(headHalo, headPoly);
                g.FillPolygon(headBrush, headPoly);
            }

            if (Selected && !isPreview)
            {
                DrawHandle(g, Start, viewScale);
                DrawHandle(g, End, viewScale);
            }
        }
    }

    public abstract class ResizableRectItem : AnnotationItem
    {
        public RectangleF Rect { get; set; }

        protected ResizableRectItem(RectangleF rect, string colorHex, int strokeWidth)
            : base(colorHex, strokeWidth)
        {
            Rect = GeometryHelper.NormalizeRect(rect.Location, new PointF(rect.Right, rect.Bottom));
        }

        public override RectangleF GetBounds()
        {
            var r = Rect;
            r.Inflate(StrokeWidth + 6f, StrokeWidth + 6f);
            return r;
        }

        public override void Translate(float dx, float dy)
        {
            Rect = new RectangleF(Rect.X + dx, Rect.Y + dy, Rect.Width, Rect.Height);
        }

        public override string HitTestHandle(PointF pt, float tolerance)
        {
            var corners = new[]
            {
                new KeyValuePair<string, PointF>("tl", new PointF(Rect.Left, Rect.Top)),
                new KeyValuePair<string, PointF>("tr", new PointF(Rect.Right, Rect.Top)),
                new KeyValuePair<string, PointF>("bl", new PointF(Rect.Left, Rect.Bottom)),
                new KeyValuePair<string, PointF>("br", new PointF(Rect.Right, Rect.Bottom)),
            };
            string best = null;
            float bestDist = tolerance;
            foreach (var c in corners)
            {
                float d = GeometryHelper.DistanceToPoint(pt, c.Value);
                if (d <= bestDist)
                {
                    bestDist = d;
                    best = c.Key;
                }
            }
            return best;
        }

        protected void DrawCornerHandles(Graphics g, float viewScale)
        {
            DrawSelectionBox(g, Rect, viewScale);
            DrawHandle(g, new PointF(Rect.Left, Rect.Top), viewScale);
            DrawHandle(g, new PointF(Rect.Right, Rect.Top), viewScale);
            DrawHandle(g, new PointF(Rect.Left, Rect.Bottom), viewScale);
            DrawHandle(g, new PointF(Rect.Right, Rect.Bottom), viewScale);
        }
    }

    public sealed class RectItem : ResizableRectItem
    {
        public RectItem(RectangleF rect, string colorHex = AppConfig.DefaultColorHex, int strokeWidth = 5)
            : base(rect, colorHex, strokeWidth) { }

        public override bool HitTest(PointF pt, float tolerance)
        {
            var outer = Rect; outer.Inflate(tolerance, tolerance);
            if (!outer.Contains(pt)) return false;
            var inner = Rect;
            float shrink = Math.Max(0f, tolerance);
            if (inner.Width > shrink * 2 && inner.Height > shrink * 2)
            {
                inner.Inflate(-shrink, -shrink);
                return !inner.Contains(pt);
            }
            return true;
        }

        public override void Draw(Graphics g, float viewScale, bool isPreview)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var p = new Pen(GetColor(), StrokeWidth) { LineJoin = LineJoin.Round })
            {
                g.DrawRectangle(p, Rect.X, Rect.Y, Rect.Width, Rect.Height);
            }
            if (Selected && !isPreview) DrawCornerHandles(g, viewScale);
        }
    }

    public sealed class HighlightItem : ResizableRectItem
    {
        public int OpacityPercent { get; set; }

        public HighlightItem(RectangleF rect, string colorHex = "#FDD835", int opacityPercent = 40)
            : base(rect, colorHex, 1)
        {
            OpacityPercent = ClampOpacity(opacityPercent);
        }

        public static int ClampOpacity(int percent)
        {
            return Math.Max(10, Math.Min(100, percent));
        }

        public override bool HitTest(PointF pt, float tolerance)
        {
            var outer = Rect;
            outer.Inflate(Math.Max(2f, tolerance * 0.5f), Math.Max(2f, tolerance * 0.5f));
            return outer.Contains(pt);
        }

        public override void Draw(Graphics g, float viewScale, bool isPreview)
        {
            if (Rect.Width <= 0.5f || Rect.Height <= 0.5f) return;
            Color baseColor = GetColor();
            int alpha = (int)Math.Round(255.0 * ClampOpacity(OpacityPercent) / 100.0);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var fill = new SolidBrush(Color.FromArgb(alpha, baseColor.R, baseColor.G, baseColor.B)))
            {
                g.FillRectangle(fill, Rect);
            }
            if (Selected && !isPreview) DrawCornerHandles(g, viewScale);
        }
    }

    public sealed class OpacityChangeCommand : IUndoCommand
    {
        private readonly HighlightItem _item;
        private readonly int _oldOpacity;
        private readonly int _newOpacity;
        public string Description { get { return "Change highlight opacity"; } }

        public OpacityChangeCommand(HighlightItem item, int newOpacity)
        {
            _item = item;
            _oldOpacity = item.OpacityPercent;
            _newOpacity = HighlightItem.ClampOpacity(newOpacity);
        }

        public void Redo() { _item.OpacityPercent = _newOpacity; }
        public void Undo() { _item.OpacityPercent = _oldOpacity; }
    }

    public sealed class EllipseItem : ResizableRectItem
    {
        public EllipseItem(RectangleF rect, string colorHex = AppConfig.DefaultColorHex, int strokeWidth = 5)
            : base(rect, colorHex, strokeWidth) { }

        public override bool HitTest(PointF pt, float tolerance)
        {
            float rx = Rect.Width * 0.5f;
            float ry = Rect.Height * 0.5f;
            if (rx < 1f || ry < 1f) return false;
            float cx = Rect.X + rx;
            float cy = Rect.Y + ry;
            float nx = (pt.X - cx) / (rx + tolerance);
            float ny = (pt.Y - cy) / (ry + tolerance);
            if (nx * nx + ny * ny > 1f) return false;
            if (rx > tolerance && ry > tolerance)
            {
                float ix = (pt.X - cx) / (rx - tolerance);
                float iy = (pt.Y - cy) / (ry - tolerance);
                if (ix * ix + iy * iy < 1f) return false;
            }
            return true;
        }

        public override void Draw(Graphics g, float viewScale, bool isPreview)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var p = new Pen(GetColor(), StrokeWidth))
            {
                g.DrawEllipse(p, Rect);
            }
            if (Selected && !isPreview) DrawCornerHandles(g, viewScale);
        }
    }

    public sealed class BlurItem : ResizableRectItem
    {
        private readonly Func<Bitmap> _baseImageProvider;
        private Bitmap _cachedPatch;
        private Rectangle _cachedRect;
        private int _cachedStrength;

        public int Strength { get; set; }

        public BlurItem(RectangleF rect, Func<Bitmap> baseImageProvider, int strength = 14)
            : base(rect, "#FFFFFF", 2)
        {
            _baseImageProvider = baseImageProvider;
            Strength = Math.Max(2, strength);
        }

        public override void ApplyStyle(string colorHex, int? strokeWidth)
        {
            if (strokeWidth.HasValue)
            {
                if (strokeWidth.Value <= 2) Strength = AppConfig.BlurStrengths["S"];
                else if (strokeWidth.Value <= 5) Strength = AppConfig.BlurStrengths["M"];
                else Strength = AppConfig.BlurStrengths["L"];
                InvalidateCache();
            }
        }

        public void InvalidateCache()
        {
            if (_cachedPatch != null)
            {
                _cachedPatch.Dispose();
                _cachedPatch = null;
            }
        }

        public override bool HitTest(PointF pt, float tolerance)
        {
            var r = Rect;
            r.Inflate(tolerance, tolerance);
            return r.Contains(pt);
        }

        public override void Draw(Graphics g, float viewScale, bool isPreview)
        {
            var intRect = Rectangle.Round(Rect);
            if (intRect.Width < 2 || intRect.Height < 2) return;

            if (isPreview)
            {
                using (var shade = new SolidBrush(Color.FromArgb(90, 30, 41, 59)))
                using (var border = new Pen(ColorTranslator.FromHtml("#60A5FA"), 1.5f) { DashStyle = DashStyle.Dash })
                {
                    g.FillRectangle(shade, Rect);
                    g.DrawRectangle(border, Rect.X, Rect.Y, Rect.Width, Rect.Height);
                }
                return;
            }

            if (_cachedPatch == null || _cachedRect != intRect || _cachedStrength != Strength)
            {
                InvalidateCache();
                var baseImg = _baseImageProvider != null ? _baseImageProvider() : null;
                if (baseImg != null)
                {
                    _cachedPatch = FastBlur.Apply(baseImg, intRect, Strength);
                    _cachedRect = intRect;
                    _cachedStrength = Strength;
                }
            }

            if (_cachedPatch != null)
            {
                var clipped = Rectangle.Intersect(intRect, new Rectangle(0, 0, _baseImageProvider().Width, _baseImageProvider().Height));
                if (clipped.Width > 0 && clipped.Height > 0)
                {
                    g.DrawImageUnscaled(_cachedPatch, clipped.Location);
                }
            }

            if (Selected)
            {
                DrawCornerHandles(g, viewScale);
            }
        }
    }

    public sealed class StepBadgeItem : AnnotationItem
    {
        public int Number { get; private set; }
        public PointF Center { get; set; }
        public float Radius { get; set; }

        public StepBadgeItem(int number, PointF center, string colorHex = AppConfig.DefaultColorHex, float radius = 17f)
            : base(colorHex, 2)
        {
            Number = number;
            Center = center;
            Radius = Math.Max(10f, radius);
        }

        public override void ApplyStyle(string colorHex, int? strokeWidth)
        {
            if (colorHex != null) ColorHex = colorHex;
            if (strokeWidth.HasValue)
            {
                if (strokeWidth.Value <= 2) Radius = AppConfig.StepRadii["S"];
                else if (strokeWidth.Value <= 5) Radius = AppConfig.StepRadii["M"];
                else Radius = AppConfig.StepRadii["L"];
            }
        }

        public override RectangleF GetBounds()
        {
            return new RectangleF(Center.X - Radius - 3f, Center.Y - Radius - 3f, Radius * 2f + 6f, Radius * 2f + 6f);
        }

        public override void Translate(float dx, float dy)
        {
            Center = new PointF(Center.X + dx, Center.Y + dy);
        }

        public override bool HitTest(PointF pt, float tolerance)
        {
            return GeometryHelper.DistanceToPoint(pt, Center) <= Radius + tolerance;
        }

        public override void Draw(Graphics g, float viewScale, bool isPreview)
        {
            var r = new RectangleF(Center.X - Radius, Center.Y - Radius, Radius * 2f, Radius * 2f);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var shadow = new SolidBrush(Color.FromArgb(90, 0, 0, 0)))
            {
                g.FillEllipse(shadow, r.X + 1f, r.Y + 2f, r.Width, r.Height);
            }
            using (var fill = new SolidBrush(GetColor()))
            using (var ring = new Pen(Color.White, 2f))
            {
                g.FillEllipse(fill, r);
                g.DrawEllipse(ring, r);
            }

            string text = Number.ToString();
            float fontSize = Math.Max(9f, Radius * 0.85f);
            Color fg = ColorHex.Equals("#FFFFFF", StringComparison.OrdinalIgnoreCase) || ColorHex.Equals("#FDD835", StringComparison.OrdinalIgnoreCase)
                ? ColorTranslator.FromHtml("#111827")
                : Color.White;
            using (var font = new Font("Segoe UI", fontSize, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var brush = new SolidBrush(fg))
            using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            {
                g.DrawString(text, font, brush, r, sf);
            }

            if (Selected && !isPreview)
            {
                DrawSelectionBox(g, r, viewScale);
            }
        }
    }

    public sealed class TextItem : AnnotationItem
    {
        public PointF Position { get; set; }
        public string Text { get; set; }
        public int FontSize { get; set; }

        public TextItem(PointF position, string text, string colorHex = AppConfig.DefaultColorHex, int fontSize = 20)
            : base(colorHex, 2)
        {
            Position = position;
            Text = text ?? "";
            FontSize = Math.Max(10, fontSize);
        }

        public override void ApplyStyle(string colorHex, int? strokeWidth)
        {
            if (colorHex != null) ColorHex = colorHex;
            if (strokeWidth.HasValue)
            {
                if (strokeWidth.Value <= 2) FontSize = AppConfig.TextSizes["S"];
                else if (strokeWidth.Value <= 5) FontSize = AppConfig.TextSizes["M"];
                else FontSize = AppConfig.TextSizes["L"];
            }
        }

        public SizeF MeasureContent()
        {
            string display = string.IsNullOrEmpty(Text) ? "Text" : Text;
            using (var bmp = new Bitmap(1, 1))
            using (var g = Graphics.FromImage(bmp))
            using (var font = new Font("Segoe UI", FontSize, FontStyle.Bold, GraphicsUnit.Pixel))
            {
                var sz = g.MeasureString(display, font);
                return new SizeF(sz.Width + 14f, sz.Height + 8f);
            }
        }

        public override RectangleF GetBounds()
        {
            var sz = MeasureContent();
            return new RectangleF(Position.X, Position.Y, sz.Width, sz.Height);
        }

        public override void Translate(float dx, float dy)
        {
            Position = new PointF(Position.X + dx, Position.Y + dy);
        }

        public override bool HitTest(PointF pt, float tolerance)
        {
            var b = GetBounds();
            b.Inflate(tolerance, tolerance);
            return b.Contains(pt);
        }

        public override void Draw(Graphics g, float viewScale, bool isPreview)
        {
            if (string.IsNullOrEmpty(Text)) return;
            var b = GetBounds();
            g.SmoothingMode = SmoothingMode.AntiAlias;

            bool isLight = ColorHex.Equals("#FFFFFF", StringComparison.OrdinalIgnoreCase) || ColorHex.Equals("#FDD835", StringComparison.OrdinalIgnoreCase);
            Color pillBg = isLight ? Color.FromArgb(205, 17, 24, 39) : Color.FromArgb(228, 255, 255, 255);

            using (var path = GeometryHelper.RoundedRectPath(b, 6f))
            using (var bg = new SolidBrush(pillBg))
            using (var border = new Pen(GetColor(), 1.5f))
            {
                g.FillPath(bg, path);
                g.DrawPath(border, path);
            }

            using (var font = new Font("Segoe UI", FontSize, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var fg = new SolidBrush(GetColor()))
            using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            {
                g.DrawString(Text, font, fg, b, sf);
            }

            if (Selected && !isPreview)
            {
                DrawSelectionBox(g, b, viewScale);
            }
        }
    }

    public interface IUndoCommand
    {
        string Description { get; }
        void Redo();
        void Undo();
    }

    public sealed class UndoStack
    {
        private readonly List<IUndoCommand> _commands = new List<IUndoCommand>();
        private int _index = -1;

        public event Action Changed;

        public bool CanUndo { get { return _index >= 0; } }
        public bool CanRedo { get { return _index + 1 < _commands.Count; } }
        public int Count { get { return _commands.Count; } }

        public void Push(IUndoCommand cmd)
        {
            if (cmd == null) return;
            if (_index + 1 < _commands.Count)
            {
                _commands.RemoveRange(_index + 1, _commands.Count - (_index + 1));
            }
            cmd.Redo();
            _commands.Add(cmd);
            _index = _commands.Count - 1;
            RaiseChanged();
        }

        public void Undo()
        {
            if (!CanUndo) return;
            _commands[_index].Undo();
            _index--;
            RaiseChanged();
        }

        public void Redo()
        {
            if (!CanRedo) return;
            _index++;
            _commands[_index].Redo();
            RaiseChanged();
        }

        public void Clear()
        {
            _commands.Clear();
            _index = -1;
            RaiseChanged();
        }

        private void RaiseChanged()
        {
            if (Changed != null) Changed();
        }
    }

    public sealed class AddItemCommand : IUndoCommand
    {
        private readonly IList<AnnotationItem> _items;
        private readonly AnnotationItem _item;
        public string Description { get; private set; }

        public AddItemCommand(IList<AnnotationItem> items, AnnotationItem item, string description = "Add annotation")
        {
            _items = items;
            _item = item;
            Description = description;
        }

        public void Redo()
        {
            if (!_items.Contains(_item)) _items.Add(_item);
        }

        public void Undo()
        {
            _items.Remove(_item);
        }
    }

    public sealed class RemoveItemsCommand : IUndoCommand
    {
        private readonly IList<AnnotationItem> _items;
        private readonly List<AnnotationItem> _removed;
        public string Description { get; private set; }

        public RemoveItemsCommand(IList<AnnotationItem> items, IEnumerable<AnnotationItem> toRemove, string description = "Delete")
        {
            _items = items;
            _removed = new List<AnnotationItem>(toRemove);
            Description = description;
        }

        public void Redo()
        {
            foreach (var it in _removed)
            {
                it.Selected = false;
                _items.Remove(it);
            }
        }

        public void Undo()
        {
            foreach (var it in _removed)
            {
                if (!_items.Contains(it)) _items.Add(it);
            }
        }
    }

    public sealed class MoveItemCommand : IUndoCommand
    {
        private readonly AnnotationItem _item;
        private readonly float _dx;
        private readonly float _dy;
        public string Description { get { return "Move"; } }

        public MoveItemCommand(AnnotationItem item, float dx, float dy)
        {
            _item = item;
            _dx = dx;
            _dy = dy;
        }

        public void Redo() { _item.Translate(_dx, _dy); }
        public void Undo() { _item.Translate(-_dx, -_dy); }
    }

    public sealed class ModifyArrowCommand : IUndoCommand
    {
        private readonly ArrowItem _arrow;
        private readonly PointF _oldStart, _oldEnd, _newStart, _newEnd;
        public string Description { get { return "Adjust arrow"; } }

        public ModifyArrowCommand(ArrowItem arrow, PointF oldStart, PointF oldEnd, PointF newStart, PointF newEnd)
        {
            _arrow = arrow;
            _oldStart = oldStart; _oldEnd = oldEnd;
            _newStart = newStart; _newEnd = newEnd;
        }

        public void Redo() { _arrow.Start = _newStart; _arrow.End = _newEnd; }
        public void Undo() { _arrow.Start = _oldStart; _arrow.End = _oldEnd; }
    }

    public sealed class ModifyRectCommand : IUndoCommand
    {
        private readonly ResizableRectItem _item;
        private readonly RectangleF _oldRect, _newRect;
        public string Description { get { return "Resize"; } }

        public ModifyRectCommand(ResizableRectItem item, RectangleF oldRect, RectangleF newRect)
        {
            _item = item;
            _oldRect = oldRect;
            _newRect = newRect;
        }

        public void Redo()
        {
            _item.Rect = _newRect;
            var b = _item as BlurItem;
            if (b != null) b.InvalidateCache();
        }

        public void Undo()
        {
            _item.Rect = _oldRect;
            var b = _item as BlurItem;
            if (b != null) b.InvalidateCache();
        }
    }

    public sealed class StyleChangeCommand : IUndoCommand
    {
        private readonly AnnotationItem _item;
        private readonly string _oldColor, _newColor;
        private readonly int? _oldStroke, _newStroke;
        private readonly int? _oldFontSize;
        private readonly float? _oldRadius;
        public string Description { get { return "Change style"; } }

        public StyleChangeCommand(AnnotationItem item, string newColor, int? newStroke)
        {
            _item = item;
            _oldColor = item.ColorHex;
            _newColor = newColor ?? _oldColor;
            _oldStroke = newStroke.HasValue ? (int?)item.StrokeWidth : null;
            _newStroke = newStroke;

            var ti = item as TextItem;
            if (ti != null && newStroke.HasValue) _oldFontSize = ti.FontSize;
            var si = item as StepBadgeItem;
            if (si != null && newStroke.HasValue) _oldRadius = si.Radius;
        }

        public void Redo()
        {
            _item.ApplyStyle(_newColor, _newStroke);
        }

        public void Undo()
        {
            _item.ApplyStyle(_oldColor, null);
            if (_oldStroke.HasValue)
            {
                _item.StrokeWidth = Math.Max(1, _oldStroke.Value);
                var ti = _item as TextItem;
                var si = _item as StepBadgeItem;
                if (ti != null && _oldFontSize.HasValue) ti.FontSize = _oldFontSize.Value;
                else if (si != null && _oldRadius.HasValue) si.Radius = _oldRadius.Value;
                else _item.ApplyStyle(null, _oldStroke);
            }
        }
    }

    public sealed class CropCommand : IUndoCommand
    {
        private readonly SnipCanvas _canvas;
        private readonly Bitmap _oldBase;
        private readonly Bitmap _newBase;
        private readonly List<AnnotationItem> _oldItems;
        private readonly Rectangle _cropRect;
        public string Description { get { return "Crop"; } }

        public CropCommand(SnipCanvas canvas, Rectangle cropRect, Bitmap oldBase, Bitmap newBase, List<AnnotationItem> oldItems)
        {
            _canvas = canvas;
            _cropRect = cropRect;
            _oldBase = oldBase;
            _newBase = newBase;
            _oldItems = oldItems;
        }

        public void Redo()
        {
            _canvas.ApplyCropState(_newBase, _cropRect.X, _cropRect.Y, true);
        }

        public void Undo()
        {
            _canvas.RestoreCropState(_oldBase, _oldItems);
        }
    }
}
