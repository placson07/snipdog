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
        public const int MaxScrollFrames = 120;
        public const int MaxStitchedHeight = 14000;
        public const int WheelDeltaStep = -240;
        public const int CaptureIntervalMs = 140;
        public const int StaleLimit = 2;

        public static int ComputeWheelDelta(int viewportHeight)
        {
            return viewportHeight < 500 ? -120 : -240;
        }

        public static byte[][] ExtractRowSignatures(Bitmap image)
        {
            if (image == null || image.Width <= 0 || image.Height <= 0)
                return new byte[0][];
            int x0 = (int)(image.Width * 0.15);
            int x1 = Math.Max(x0 + 1, (int)(image.Width * 0.85));
            return ExtractRowSignatures(image, x0, x1);
        }

        public static unsafe byte[][] ExtractRowSignatures(Bitmap image, int x0, int x1)
        {
            if (image == null || image.Width <= 0 || image.Height <= 0)
                return new byte[0][];

            int w = image.Width;
            int h = image.Height;
            x0 = Math.Max(0, Math.Min(w - 1, x0));
            x1 = Math.Max(x0 + 1, Math.Min(w, x1));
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

        public static int RowMaxDiff(byte[] a, byte[] b)
        {
            if (a == null || b == null || a.Length == 0 || a.Length != b.Length)
                return 255;
            int best = 0;
            for (int i = 0; i < a.Length; i++)
            {
                int diff = a[i] - b[i];
                if (diff < 0) diff = -diff;
                if (diff > best) best = diff;
            }
            return best;
        }

        public static unsafe bool DetectActiveColumns(Bitmap a, Bitmap b, out int activeX0, out int activeX1)
        {
            activeX0 = 0;
            activeX1 = 0;
            if (a == null || b == null || a.Width != b.Width || a.Height != b.Height || a.Width < 100 || a.Height < 40)
                return false;

            int w = a.Width;
            int h = a.Height;
            int xLimit = Math.Max(1, w - 24); // ignore rightmost scrollbar strip
            int xStep = Math.Max(2, xLimit / 160);
            int yStep = Math.Max(2, h / 80);

            var rect = new Rectangle(0, 0, w, h);
            Bitmap convA = null, convB = null;
            Bitmap srcA = a, srcB = b;
            BitmapData dataA = null, dataB = null;
            int minX = int.MaxValue, maxX = -1;

            try
            {
                if (a.PixelFormat != PixelFormat.Format32bppArgb && a.PixelFormat != PixelFormat.Format32bppPArgb && a.PixelFormat != PixelFormat.Format32bppRgb)
                {
                    convA = a.Clone(rect, PixelFormat.Format32bppArgb);
                    srcA = convA;
                }
                if (b.PixelFormat != PixelFormat.Format32bppArgb && b.PixelFormat != PixelFormat.Format32bppPArgb && b.PixelFormat != PixelFormat.Format32bppRgb)
                {
                    convB = b.Clone(rect, PixelFormat.Format32bppArgb);
                    srcB = convB;
                }

                dataA = srcA.LockBits(rect, ImageLockMode.ReadOnly, srcA.PixelFormat);
                dataB = srcB.LockBits(rect, ImageLockMode.ReadOnly, srcB.PixelFormat);
                byte* ptrA = (byte*)dataA.Scan0;
                byte* ptrB = (byte*)dataB.Scan0;
                int strideA = dataA.Stride;
                int strideB = dataB.Stride;

                for (int x = 0; x < xLimit; x += xStep)
                {
                    int changedRows = 0;
                    for (int y = 0; y < h; y += yStep)
                    {
                        byte* pA = ptrA + y * strideA + x * 4;
                        byte* pB = ptrB + y * strideB + x * 4;
                        int lumA = (pA[2] * 77 + pA[1] * 150 + pA[0] * 29) >> 8;
                        int lumB = (pB[2] * 77 + pB[1] * 150 + pB[0] * 29) >> 8;
                        int diff = lumA - lumB;
                        if (diff < 0) diff = -diff;
                        if (diff > 12)
                        {
                            changedRows++;
                            if (changedRows >= 3)
                            {
                                if (x < minX) minX = x;
                                if (x > maxX) maxX = x;
                                break;
                            }
                        }
                    }
                }
            }
            finally
            {
                if (dataA != null) srcA.UnlockBits(dataA);
                if (dataB != null) srcB.UnlockBits(dataB);
                if (convA != null) convA.Dispose();
                if (convB != null) convB.Dispose();
            }

            if (maxX > minX && (maxX - minX) >= 60)
            {
                activeX0 = Math.Max(0, minX - 4);
                activeX1 = Math.Min(xLimit, maxX + 4);
                return true;
            }
            return false;
        }

        public static bool FramesDiffer(byte[][] rowsA, byte[][] rowsB)
        {
            int h = Math.Min(rowsA.Length, rowsB.Length);
            if (h == 0) return false;
            int stride = Math.Max(1, h / 48);
            for (int y = 0; y < h; y += stride)
            {
                if (RowMad(rowsA[y], rowsB[y]) > 1.5 || RowMaxDiff(rowsA[y], rowsB[y]) > 24)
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
                if (RowMad(rowsA[y], rowsB[y]) <= madThreshold && RowMaxDiff(rowsA[y], rowsB[y]) <= 24)
                    headerH = y + 1;
                else
                    break;
            }

            int maxFooter = (int)(h * 0.28);
            for (int k = 0; k < maxFooter; k++)
            {
                int y = h - 1 - k;
                if (RowMad(rowsA[y], rowsB[y]) <= madThreshold && RowMaxDiff(rowsA[y], rowsB[y]) <= 24)
                    footerH = k + 1;
                else
                    break;
            }

            if (headerH + footerH > (int)(h * 0.55))
            {
                headerH = Math.Min(headerH, h / 4);
                footerH = Math.Min(footerH, (int)(h * 0.28));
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
            if (zeroMad <= 0.4 && !FramesDiffer(prevRows, currRows))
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

            int firstDiffIdx = -1;
            for (int i = 0; i < signatures.Length - 1; i++)
            {
                if (FramesDiffer(signatures[i], signatures[i + 1]))
                {
                    firstDiffIdx = i;
                    break;
                }
            }

            if (firstDiffIdx >= 0)
            {
                int actX0, actX1;
                if (DetectActiveColumns(normalized[firstDiffIdx], normalized[firstDiffIdx + 1], out actX0, out actX1))
                {
                    for (int i = 0; i < normalized.Count; i++)
                        signatures[i] = ExtractRowSignatures(normalized[i], actX0, actX1);
                }
            }

            int headerH = 0, footerH = 0;
            if (firstDiffIdx >= 0)
            {
                DetectStickyMargins(signatures[firstDiffIdx], signatures[firstDiffIdx + 1], out headerH, out footerH);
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

    internal sealed class NonActivatingBorderForm : Form
    {
        public Color BorderColor { get; set; }

        public NonActivatingBorderForm()
        {
            BorderColor = ColorTranslator.FromHtml("#3B82F6");
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            ShowInTaskbar = false;
            BackColor = Color.Magenta;
            TransparencyKey = Color.Magenta;
            DoubleBuffered = true;
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= Win32.WS_EX_NOACTIVATE | Win32.WS_EX_TRANSPARENT | Win32.WS_EX_TOOLWINDOW | Win32.WS_EX_TOPMOST;
                return cp;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (var pen = new Pen(BorderColor, 3f))
            {
                e.Graphics.DrawRectangle(pen, 1, 1, Width - 3, Height - 3);
            }
        }
    }

    internal sealed class NonActivatingBadgeForm : Form
    {
        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= Win32.WS_EX_NOACTIVATE | Win32.WS_EX_TOOLWINDOW | Win32.WS_EX_TOPMOST;
                return cp;
            }
        }
    }

    public sealed class ScrollCaptureController : IDisposable
    {
        private readonly Timer _timer;
        private readonly List<Bitmap> _frames = new List<Bitmap>();
        private Rectangle _targetRect;
        private byte[][] _prevSig;
        private Bitmap _initialFallback;
        private bool _active;
        private bool _recording;
        private NonActivatingBorderForm _border;
        private NonActivatingBadgeForm _bar;
        private Label _statusLabel;
        private Button _primaryBtn;
        private Button _cancelBtn;

        public event Action<Bitmap> Completed;
        public event Action<string> Cancelled;

        public ScrollCaptureController()
        {
            _timer = new Timer { Interval = ScrollStitcher.CaptureIntervalMs };
            _timer.Tick += OnTick;
        }

        public bool IsActive { get { return _active; } }
        public bool IsRecording { get { return _recording; } }

        public void Start(Rectangle screenRect, Bitmap firstFrame, Point? scrollPoint = null)
        {
            StopInternal();
            _targetRect = screenRect;
            _active = true;
            _recording = false;
            _initialFallback = firstFrame != null
                ? firstFrame.Clone(new Rectangle(0, 0, firstFrame.Width, firstFrame.Height), PixelFormat.Format32bppArgb)
                : null;
            if (firstFrame != null) firstFrame.Dispose();

            Win32.ClearKeyState(Win32.VK_ESCAPE);
            Win32.ClearKeyState(Win32.VK_RETURN);

            ShowOverlayUi();
            _timer.Interval = 80;
            _timer.Start();
        }

        public void StartRecording()
        {
            if (!_active || _recording) return;
            _recording = true;
            ClearFrames();

            Win32.ClearKeyState(Win32.VK_ESCAPE);

            Bitmap first = CaptureTargetFrame();
            if (first == null && _initialFallback != null)
            {
                first = _initialFallback.Clone(new Rectangle(0, 0, _initialFallback.Width, _initialFallback.Height), PixelFormat.Format32bppArgb);
            }
            if (first != null)
            {
                _frames.Add(first);
                _prevSig = ScrollStitcher.ExtractRowSignatures(first);
            }

            if (_border != null)
            {
                _border.BorderColor = ColorTranslator.FromHtml("#E53935");
                _border.Invalidate();
            }
            if (_primaryBtn != null)
            {
                _primaryBtn.Text = "Stop (Esc)";
                _primaryBtn.BackColor = ColorTranslator.FromHtml("#DC2626");
            }
            UpdateStatus();

            _timer.Interval = ScrollStitcher.CaptureIntervalMs;
            if (!_timer.Enabled) _timer.Start();
        }

        private Bitmap CaptureTargetFrame()
        {
            Bitmap bmp = new Bitmap(_targetRect.Width, _targetRect.Height, PixelFormat.Format32bppArgb);
            try
            {
                using (var g = Graphics.FromImage(bmp))
                {
                    g.CopyFromScreen(_targetRect.Left, _targetRect.Top, 0, 0, _targetRect.Size, CopyPixelOperation.SourceCopy);
                }
                return bmp;
            }
            catch
            {
                bmp.Dispose();
                return null;
            }
        }

        private void OnTick(object sender, EventArgs e)
        {
            if (!_active) return;

            if (Win32.WasKeyPressedOrDown(Win32.VK_ESCAPE))
            {
                if (_recording) Finish();
                else Cancel();
                return;
            }

            if (!_recording)
            {
                if (Win32.WasKeyPressedOrDown(Win32.VK_RETURN))
                {
                    StartRecording();
                }
                return;
            }

            if (_frames.Count >= ScrollStitcher.MaxScrollFrames)
            {
                Finish();
                return;
            }

            Bitmap next = CaptureTargetFrame();
            if (next == null)
            {
                Finish();
                return;
            }

            var sig = ScrollStitcher.ExtractRowSignatures(next);
            if (_prevSig == null || ScrollStitcher.FramesDiffer(_prevSig, sig))
            {
                _frames.Add(next);
                _prevSig = sig;
                UpdateStatus();
            }
            else
            {
                next.Dispose();
            }
        }

        public void Finish()
        {
            if (!_active) return;
            _active = false;
            _recording = false;
            _timer.Stop();
            HideOverlayUi();

            if (_frames.Count == 0 && _initialFallback != null)
            {
                _frames.Add(_initialFallback);
                _initialFallback = null;
            }

            Bitmap stitched = null;
            try
            {
                stitched = ScrollStitcher.StitchFrames(_frames);
            }
            finally
            {
                ClearFrames();
                DisposeFallback();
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
            _recording = false;
            _timer.Stop();
            HideOverlayUi();
            ClearFrames();
            DisposeFallback();
        }

        private void DisposeFallback()
        {
            if (_initialFallback != null)
            {
                _initialFallback.Dispose();
                _initialFallback = null;
            }
        }

        private void ClearFrames()
        {
            foreach (var f in _frames) f.Dispose();
            _frames.Clear();
            _prevSig = null;
        }

        private void ShowOverlayUi()
        {
            HideOverlayUi();

            _border = new NonActivatingBorderForm
            {
                Location = new Point(_targetRect.Left - 3, _targetRect.Top - 3),
                Size = new Size(_targetRect.Width + 6, _targetRect.Height + 6),
                BorderColor = ColorTranslator.FromHtml("#3B82F6")
            };
            _border.Show();
            try { Win32.SetWindowDisplayAffinity(_border.Handle, Win32.WDA_EXCLUDEFROMCAPTURE); } catch { }

            const int barW = 430;
            const int barH = 44;
            var screen = Screen.FromRectangle(_targetRect).WorkingArea;
            int bx = _targetRect.Left + (_targetRect.Width - barW) / 2;
            if (bx < screen.Left + 8) bx = screen.Left + 8;
            if (bx + barW > screen.Right - 8) bx = screen.Right - barW - 8;

            int by = _targetRect.Bottom + 10;
            if (by + barH > screen.Bottom - 8)
            {
                by = _targetRect.Top - barH - 10;
                if (by < screen.Top + 8) by = screen.Bottom - barH - 12;
            }

            _bar = new NonActivatingBadgeForm
            {
                FormBorderStyle = FormBorderStyle.None,
                StartPosition = FormStartPosition.Manual,
                TopMost = true,
                ShowInTaskbar = false,
                BackColor = ColorTranslator.FromHtml("#111827"),
                Size = new Size(barW, barH),
                Location = new Point(bx, by)
            };

            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 3,
                RowCount = 1,
                Padding = new Padding(10, 6, 8, 6),
                BackColor = Color.Transparent
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

            _statusLabel = new Label
            {
                Dock = DockStyle.Fill,
                ForeColor = ColorTranslator.FromHtml("#F9FAFB"),
                Font = new Font("Segoe UI", 9f, FontStyle.Bold),
                TextAlign = ContentAlignment.MiddleLeft,
                Text = "Ready — click Start, then scroll down"
            };

            _primaryBtn = new Button
            {
                Text = "Start",
                AutoSize = true,
                MinimumSize = new Size(84, 30),
                FlatStyle = FlatStyle.Flat,
                BackColor = ColorTranslator.FromHtml("#2563EB"),
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 9f, FontStyle.Bold),
                Cursor = Cursors.Hand,
                Margin = new Padding(6, 0, 4, 0)
            };
            _primaryBtn.FlatAppearance.BorderSize = 0;
            _primaryBtn.Click += (s, e) =>
            {
                if (!_recording) StartRecording();
                else Finish();
            };

            _cancelBtn = new Button
            {
                Text = "Cancel",
                AutoSize = true,
                MinimumSize = new Size(64, 30),
                FlatStyle = FlatStyle.Flat,
                BackColor = ColorTranslator.FromHtml("#374151"),
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 8.5f),
                Cursor = Cursors.Hand,
                Margin = new Padding(2, 0, 0, 0)
            };
            _cancelBtn.FlatAppearance.BorderSize = 0;
            _cancelBtn.Click += (s, e) => Cancel();

            layout.Controls.Add(_statusLabel, 0, 0);
            layout.Controls.Add(_primaryBtn, 1, 0);
            layout.Controls.Add(_cancelBtn, 2, 0);
            _bar.Controls.Add(layout);
            _bar.Paint += (s, e) =>
            {
                using (var p = new Pen(ColorTranslator.FromHtml("#3B82F6"), 1.5f))
                {
                    e.Graphics.DrawRectangle(p, 0, 0, _bar.Width - 1, _bar.Height - 1);
                }
            };
            _bar.Show();
            try { Win32.SetWindowDisplayAffinity(_bar.Handle, Win32.WDA_EXCLUDEFROMCAPTURE); } catch { }
        }

        private void UpdateStatus()
        {
            if (_statusLabel != null)
            {
                _statusLabel.Text = string.Format("● {0} {1} — scroll slowly, then Stop",
                    _frames.Count, _frames.Count == 1 ? "frame" : "frames");
            }
        }

        private void HideOverlayUi()
        {
            if (_bar != null)
            {
                _bar.Close();
                _bar.Dispose();
                _bar = null;
                _statusLabel = null;
                _primaryBtn = null;
                _cancelBtn = null;
            }
            if (_border != null)
            {
                _border.Close();
                _border.Dispose();
                _border = null;
            }
        }

        public void Dispose()
        {
            StopInternal();
            _timer.Dispose();
        }
    }
}
