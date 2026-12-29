using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace SnipDog
{
    public static class ScrollStitcher
    {
        public const int MaxScrollFrames = 25;
        public const int MaxStitchedHeight = 14000;
        public const int WheelDeltaStep = -360;
        public const int CaptureIntervalMs = 280;
        public const int StaleLimit = 2;

        public static unsafe byte[][] ExtractRowSignatures(Bitmap image)
        {
            if (image == null || image.Width <= 0 || image.Height <= 0)
                return new byte[0][];

            int w = image.Width;
            int h = image.Height;
            int x0 = (int)(w * 0.15);
            int x1 = Math.Max(x0 + 1, (int)(w * 0.85));
            int bandW = x1 - x0;
            int step = Math.Max(1, bandW / 180);
            int sampleLen = (bandW + step - 1) / step;

            byte[][] rows = new byte[h][];
            var rect = new Rectangle(0, 0, w, h);
            BitmapData data = null;
            Bitmap converted = null;
            Bitmap src = image;

            try
            {
                if (image.PixelFormat != PixelFormat.Format32bppArgb &&
                    image.PixelFormat != PixelFormat.Format32bppPArgb &&
                    image.PixelFormat != PixelFormat.Format32bppRgb)
                {
                    converted = image.Clone(rect, PixelFormat.Format32bppArgb);
                    src = converted;
                }

                data = src.LockBits(rect, ImageLockMode.ReadOnly, src.PixelFormat);
                byte* scan0 = (byte*)data.Scan0;
                int stride = data.Stride;

                for (int y = 0; y < h; y++)
                {
                    byte* rowPtr = scan0 + y * stride;
                    byte[] sig = new byte[sampleLen];
                    int si = 0;
                    for (int x = x0; x < x1; x += step)
                    {
                        byte* px = rowPtr + x * 4;
                        // Fast integer BT.601 luma from BGRA
                        sig[si++] = (byte)((px[2] * 77 + px[1] * 150 + px[0] * 29) >> 8);
                    }
                    rows[y] = sig;
                }
            }
            finally
            {
                if (data != null) src.UnlockBits(data);
                if (converted != null) converted.Dispose();
            }

            return rows;
        }

        public static double RowMad(byte[] a, byte[] b)
        {
            if (a == null || b == null || a.Length == 0 || a.Length != b.Length)
                return 255.0;
            int total = 0;
            for (int i = 0; i < a.Length; i++)
            {
                int diff = a[i] - b[i];
                total += diff >= 0 ? diff : -diff;
            }
            return (double)total / a.Length;
        }

        public static double RowDetail(byte[] row)
        {
            if (row == null || row.Length < 2) return 0.0;
            int total = 0;
            int prev = row[0];
            for (int i = 1; i < row.Length; i++)
            {
                int curr = row[i];
                int diff = curr - prev;
                total += diff >= 0 ? diff : -diff;
                prev = curr;
            }
            return (double)total / (row.Length - 1);
        }

        public static bool FramesDiffer(byte[][] rowsA, byte[][] rowsB)
        {
            int h = Math.Min(rowsA.Length, rowsB.Length);
            if (h == 0) return false;
            int stride = Math.Max(1, h / 32);
            for (int y = 0; y < h; y += stride)
            {
                if (RowMad(rowsA[y], rowsB[y]) > 2.0)
                    return true;
            }
            return false;
        }

        public static void DetectStickyMargins(byte[][] rowsA, byte[][] rowsB, out int headerH, out int footerH, double madThreshold = 2.0)
        {
            headerH = 0;
            footerH = 0;
            int h = Math.Min(rowsA.Length, rowsB.Length);
            if (h < 20) return;

            int maxHeader = Math.Min(h / 4, (int)(h * 0.25));
            for (int y = 0; y < maxHeader; y++)
            {
                if (RowMad(rowsA[y], rowsB[y]) <= madThreshold)
                    headerH = y + 1;
                else
                    break;
            }

            int maxFooter = Math.Min(h / 5, (int)(h * 0.20));
            for (int k = 0; k < maxFooter; k++)
            {
                int y = h - 1 - k;
                if (RowMad(rowsA[y], rowsB[y]) <= madThreshold)
                    footerH = k + 1;
                else
                    break;
            }

            if (headerH + footerH > (int)(h * 0.55))
            {
                headerH = Math.Min(headerH, h / 4);
                footerH = Math.Min(footerH, h / 5);
            }
        }

        private static int ChooseTemplateStart(byte[][] prevRows, int bodyTop, int bodyBot, int bandH)
        {
            int bestStart = Math.Max(bodyTop, bodyBot - bandH);
            double bestScore = -1.0;
            int step = Math.Max(4, bandH / 2);
            int pos = bodyBot - bandH;
            int minPos = bodyTop + Math.Min(12, Math.Max(0, (bodyBot - bodyTop - bandH) / 4));

            while (pos >= minPos)
            {
                double energy = 0.0;
                for (int y = pos; y < pos + bandH; y += 2)
                {
                    energy += RowDetail(prevRows[y]);
                }
                if (energy >= 4.0)
                    return pos;
                if (energy > bestScore)
                {
                    bestScore = energy;
                    bestStart = pos;
                }
                pos -= step;
            }
            return bestStart;
        }

        private static double BandMad(byte[][] prevRows, byte[][] currRows, int tStart, int cStart, int bandH)
        {
            double total = 0.0;
            int count = 0;
            for (int off = 0; off < bandH; off += 2)
            {
                total += RowMad(prevRows[tStart + off], currRows[cStart + off]);
                count++;
            }
            return count > 0 ? total / count : 255.0;
        }

        private static double OverlapMad(byte[][] prevRows, byte[][] currRows, int bodyTop, int bodyBot, int dy)
        {
            int overlapH = (bodyBot - bodyTop) - dy;
            if (overlapH <= 0) return 255.0;
            int sampleCount = Math.Min(24, overlapH);
            int step = Math.Max(1, overlapH / sampleCount);
            double total = 0.0;
            int count = 0;
            for (int off = 0; off < overlapH; off += step)
            {
                total += RowMad(prevRows[bodyTop + dy + off], currRows[bodyTop + off]);
                count++;
            }
            return count > 0 ? total / count : 255.0;
        }

        public static int EstimateScrollOffset(byte[][] prevRows, byte[][] currRows, int headerH, int footerH, out double bestMad, double maxMad = 12.0)
        {
            bestMad = 255.0;
            int h = Math.Min(prevRows.Length, currRows.Length);
            int bodyTop = headerH;
            int bodyBot = h - footerH;
            int bodyH = bodyBot - bodyTop;
            if (bodyH < 24) return 0;

            double zeroMad = OverlapMad(prevRows, currRows, bodyTop, bodyBot, 0);
            if (zeroMad <= 1.5)
            {
                bestMad = zeroMad;
                return 0;
            }

            int bandH = Math.Min(56, Math.Max(16, bodyH / 4));
            int tStart = ChooseTemplateStart(prevRows, bodyTop, bodyBot, bandH);
            int maxDy = tStart - bodyTop;
            if (maxDy < 4)
            {
                bestMad = zeroMad;
                return 0;
            }

            var coarseHits = new List<KeyValuePair<double, int>>();
            for (int dy = 4; dy <= maxDy; dy += 4)
            {
                int cStart = tStart - dy;
                double mad = BandMad(prevRows, currRows, tStart, cStart, bandH);
                coarseHits.Add(new KeyValuePair<double, int>(mad, dy));
            }
            coarseHits.Sort((a, b) => a.Key.CompareTo(b.Key));

            int bestDy = 0;
            double bestScore = 255.0;
            var tested = new HashSet<int>();
            int limit = Math.Min(6, coarseHits.Count);
            for (int i = 0; i < limit; i++)
            {
                int coarseDy = coarseHits[i].Value;
                int lo = Math.Max(1, coarseDy - 4);
                int hi = Math.Min(maxDy, coarseDy + 4);
                for (int dy = lo; dy <= hi; dy++)
                {
                    if (!tested.Add(dy)) continue;
                    double fullMad = OverlapMad(prevRows, currRows, bodyTop, bodyBot, dy);
                    if (fullMad < bestScore)
                    {
                        bestScore = fullMad;
                        bestDy = dy;
                    }
                }
            }

            bestMad = bestScore;
            if (bestDy > 0 && bestScore <= maxMad)
                return bestDy;
            return 0;
        }

        private struct Slice
        {
            public Bitmap Image;
            public int SrcY;
            public int SrcH;
        }

        public static Bitmap StitchFrames(IList<Bitmap> frames, int maxHeight = MaxStitchedHeight)
        {
            if (frames == null || frames.Count == 0) return null;

            var valid = new List<Bitmap>(frames.Count);
            foreach (var f in frames)
            {
                if (f != null && f.Width > 0 && f.Height > 0) valid.Add(f);
            }
            if (valid.Count == 0) return null;
            if (valid.Count == 1)
                return valid[0].Clone(new Rectangle(0, 0, valid[0].Width, valid[0].Height), PixelFormat.Format32bppArgb);

            int baseW = valid[0].Width;
            int baseH = valid[0].Height;
            var normalized = new List<Bitmap>(valid.Count);
            foreach (var f in valid)
            {
                if (f.Width == baseW && f.Height == baseH)
                    normalized.Add(f);
            }
            if (normalized.Count == 1)
                return normalized[0].Clone(new Rectangle(0, 0, baseW, baseH), PixelFormat.Format32bppArgb);

            var signatures = new byte[normalized.Count][][];
            for (int i = 0; i < normalized.Count; i++)
                signatures[i] = ExtractRowSignatures(normalized[i]);

            int headerH = 0, footerH = 0;
            for (int i = 0; i < signatures.Length - 1; i++)
            {
                if (FramesDiffer(signatures[i], signatures[i + 1]))
                {
                    DetectStickyMargins(signatures[i], signatures[i + 1], out headerH, out footerH);
                    break;
                }
            }

            var slices = new List<Slice>();
            int firstBodyH = baseH - footerH;
            slices.Add(new Slice { Image = normalized[0], SrcY = 0, SrcH = firstBodyH });
            int totalH = firstBodyH;
            Bitmap lastUsed = normalized[0];

            for (int i = 1; i < normalized.Count; i++)
            {
                double mad;
                int dy = EstimateScrollOffset(signatures[i - 1], signatures[i], headerH, footerH, out mad);
                if (dy <= 0) continue;

                int remaining = maxHeight - footerH - totalH;
                if (remaining <= 0) break;

                int stripH = Math.Min(dy, remaining);
                int srcY = baseH - footerH - dy;
                slices.Add(new Slice { Image = normalized[i], SrcY = srcY, SrcH = stripH });
                totalH += stripH;
                lastUsed = normalized[i];
            }

            if (slices.Count == 1)
                return normalized[0].Clone(new Rectangle(0, 0, baseW, baseH), PixelFormat.Format32bppArgb);

            if (footerH > 0)
            {
                slices.Add(new Slice { Image = lastUsed, SrcY = baseH - footerH, SrcH = footerH });
                totalH += footerH;
            }

            var result = new Bitmap(baseW, totalH, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(result))
            {
                g.CompositingMode = CompositingMode.SourceCopy;
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                int destY = 0;
                foreach (var s in slices)
                {
                    var dstRect = new Rectangle(0, destY, baseW, s.SrcH);
                    var srcRect = new Rectangle(0, s.SrcY, baseW, s.SrcH);
                    g.DrawImage(s.Image, dstRect, srcRect, GraphicsUnit.Pixel);
                    destY += s.SrcH;
                }
            }
            return result;
        }
    }

    public sealed class ScrollCaptureController : IDisposable
    {
        private readonly Timer _timer;
        private readonly List<Bitmap> _frames = new List<Bitmap>();
        private Rectangle _targetRect;
        private byte[][] _prevSig;
        private int _staleCount;
        private bool _active;
        private Form _badge;
        private Label _badgeLabel;

        public event Action<Bitmap> Completed;
        public event Action<string> Cancelled;

        public ScrollCaptureController()
        {
            _timer = new Timer { Interval = ScrollStitcher.CaptureIntervalMs };
            _timer.Tick += OnTick;
        }

        public bool IsActive { get { return _active; } }

        public void Start(Rectangle screenRect, Bitmap firstFrame)
        {
            StopInternal();
            _targetRect = screenRect;
            _active = true;
            _staleCount = 0;

            var initial = firstFrame.Clone(new Rectangle(0, 0, firstFrame.Width, firstFrame.Height), PixelFormat.Format32bppArgb);
            firstFrame.Dispose();
            _frames.Add(initial);
            _prevSig = ScrollStitcher.ExtractRowSignatures(initial);

            ShowBadge();
            Cursor.Position = new Point(screenRect.Left + screenRect.Width / 2, screenRect.Top + screenRect.Height / 2);
            Win32.SendMouseWheel(ScrollStitcher.WheelDeltaStep);
            _timer.Start();
        }

        private void OnTick(object sender, EventArgs e)
        {
            if (!_active) return;

            if (Win32.IsKeyDown(Win32.VK_ESCAPE))
            {
                Finish();
                return;
            }

            if (_frames.Count >= ScrollStitcher.MaxScrollFrames)
            {
                Finish();
                return;
            }

            Bitmap next = new Bitmap(_targetRect.Width, _targetRect.Height, PixelFormat.Format32bppArgb);
            try
            {
                using (var g = Graphics.FromImage(next))
                {
                    g.CopyFromScreen(_targetRect.Left, _targetRect.Top, 0, 0, _targetRect.Size, CopyPixelOperation.SourceCopy);
                }
            }
            catch
            {
                next.Dispose();
                Finish();
                return;
            }

            var sig = ScrollStitcher.ExtractRowSignatures(next);
            if (!ScrollStitcher.FramesDiffer(_prevSig, sig))
            {
                next.Dispose();
                _staleCount++;
                if (_staleCount >= ScrollStitcher.StaleLimit)
                {
                    Finish();
                    return;
                }
            }
            else
            {
                _staleCount = 0;
                _frames.Add(next);
                _prevSig = sig;
                UpdateBadge();
            }

            Win32.SendMouseWheel(ScrollStitcher.WheelDeltaStep);
        }

        public void Finish()
        {
            if (!_active) return;
            _active = false;
            _timer.Stop();
            HideBadge();

            Bitmap stitched = null;
            try
            {
                stitched = ScrollStitcher.StitchFrames(_frames);
            }
            finally
            {
                ClearFrames();
            }

            if (stitched != null)
            {
                if (Completed != null) Completed(stitched);
                else stitched.Dispose();
            }
            else
            {
                if (Cancelled != null) Cancelled("No frames captured.");
            }
        }

        public void Cancel()
        {
            StopInternal();
            if (Cancelled != null) Cancelled("Scroll capture cancelled.");
        }

        private void StopInternal()
        {
            _active = false;
            _timer.Stop();
            HideBadge();
            ClearFrames();
        }

        private void ClearFrames()
        {
            foreach (var f in _frames) f.Dispose();
            _frames.Clear();
            _prevSig = null;
        }

        private void ShowBadge()
        {
            HideBadge();
            _badge = new Form
            {
                FormBorderStyle = FormBorderStyle.None,
                StartPosition = FormStartPosition.Manual,
                TopMost = true,
                ShowInTaskbar = false,
                BackColor = ColorTranslator.FromHtml("#111827"),
                Size = new Size(270, 34),
            };
            _badge.Location = new Point(_targetRect.Left + Math.Max(0, (_targetRect.Width - 270) / 2), Math.Max(8, _targetRect.Top - 42));
            _badgeLabel = new Label
            {
                Dock = DockStyle.Fill,
                ForeColor = ColorTranslator.FromHtml("#F9FAFB"),
                Font = new Font("Segoe UI", 9f, FontStyle.Bold),
                TextAlign = ContentAlignment.MiddleCenter,
                Text = "Scrolling… 1 frame (Esc to stop)"
            };
            _badge.Controls.Add(_badgeLabel);
            _badge.Paint += (s, e) =>
            {
                using (var p = new Pen(ColorTranslator.FromHtml("#3B82F6"), 1.5f))
                {
                    e.Graphics.DrawRectangle(p, 0, 0, _badge.Width - 1, _badge.Height - 1);
                }
            };
            _badge.Show();
        }

        private void UpdateBadge()
        {
            if (_badgeLabel != null)
            {
                _badgeLabel.Text = string.Format("Scrolling… {0} frames (Esc to stop)", _frames.Count);
            }
        }

        private void HideBadge()
        {
            if (_badge != null)
            {
                _badge.Close();
                _badge.Dispose();
                _badge = null;
                _badgeLabel = null;
            }
        }

        public void Dispose()
        {
            StopInternal();
            _timer.Dispose();
        }
    }
}
