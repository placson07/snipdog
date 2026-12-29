using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace SnipDog
{
    public enum SnipTool
    {
        Select,
        Arrow,
        Box,
        Oval,
        Step,
        Blur,
        Text,
        Crop
    }

    public sealed class SnipCanvas : Control
    {
        public readonly UndoStack UndoStack = new UndoStack();
        public readonly List<AnnotationItem> Items = new List<AnnotationItem>();

        private Bitmap _baseImage;
        private Color _frameBorderColor = ColorTranslator.FromHtml("#334155");
        private SnipTool _tool = SnipTool.Arrow;
        private string _colorHex = AppConfig.DefaultColorHex;
        private string _sizeKey = AppConfig.DefaultSizeKey;
        private int _stepCounter = 1;
        private float _zoom = 1f;
        private bool _autoFit = true;
        private bool _readOnly;
        private PointF _panOffset = PointF.Empty;

        // Drag / interaction state
        private bool _drawing;
        private bool _moving;
        private bool _panning;
        private PointF _dragStartImg;
        private PointF _dragCurrentImg;
        private PointF _lastMoveImg;
        private Point _panStartScreen;
        private PointF _panStartOffset;
        private AnnotationItem _previewItem;
        private AnnotationItem _activeItem;
        private string _activeHandle;
        private PointF _moveAccumStart;
        private PointF _handleOldStart, _handleOldEnd;
        private RectangleF _handleOldRect;
        private PointF _handleAnchor;
        private Rectangle _cropRect = Rectangle.Empty;

        // Inline text editor
        private TextBox _textEdit;
        private PointF _textEditPos;

        public event Action<int, int> ImageChanged;
        public event Action<bool> CropSelectionChanged;
        public event Action<float> ZoomChanged;
        public event Action<int> StepCounterChanged;
        public event Action<bool> ReadOnlyChanged;

        public SnipCanvas()
        {
            BackColor = ColorTranslator.FromHtml("#111317");
            DoubleBuffered = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Selectable, true);
            UndoStack.Changed += () => Invalidate();
        }

        public void ApplyTheme(ThemePalette theme)
        {
            if (theme == null) return;
            BackColor = theme.CanvasBg;
            _frameBorderColor = theme.CanvasFrame;
            Invalidate();
        }

        public bool HasImage { get { return _baseImage != null; } }
        public Bitmap BaseImage { get { return _baseImage; } }
        public Size ImageSize { get { return _baseImage != null ? _baseImage.Size : Size.Empty; } }
        public SnipTool CurrentTool { get { return _tool; } }
        public string CurrentColorHex { get { return _colorHex; } }
        public string CurrentSizeKey { get { return _sizeKey; } }
        public int StepCounter { get { return _stepCounter; } }
        public float Zoom { get { return _zoom; } }
        public Rectangle CropRect { get { return _cropRect; } }
        public bool ReadOnly
        {
            get { return _readOnly; }
            set { SetReadOnly(value); }
        }

        public void SetReadOnly(bool readOnly)
        {
            if (_readOnly == readOnly) return;
            _readOnly = readOnly;
            if (_readOnly)
            {
                CancelTextEdit();
                ClearSelection();
                ClearCropSelection();
                _drawing = false;
                _moving = false;
                _activeItem = null;
                _activeHandle = null;
                _previewItem = null;
                Cursor = Cursors.Hand;
            }
            else
            {
                Cursor = _tool == SnipTool.Select ? Cursors.Default : Cursors.Cross;
            }
            if (ReadOnlyChanged != null) ReadOnlyChanged(_readOnly);
            Invalidate();
        }

        public void LoadImage(Bitmap image, bool takeOwnership = false)
        {
            CommitTextEdit();
            ClearSelection();
            Items.Clear();
            UndoStack.Clear();
            _cropRect = Rectangle.Empty;
            if (CropSelectionChanged != null) CropSelectionChanged(false);

            if (_baseImage != null)
            {
                _baseImage.Dispose();
                _baseImage = null;
            }

            if (image != null)
            {
                _baseImage = takeOwnership
                    ? image
                    : image.Clone(new Rectangle(0, 0, image.Width, image.Height), PixelFormat.Format32bppArgb);
            }

            _stepCounter = 1;
            if (StepCounterChanged != null) StepCounterChanged(_stepCounter);
            _autoFit = true;
            _panOffset = PointF.Empty;
            RecalcFitZoom();

            if (ImageChanged != null)
            {
                ImageChanged(_baseImage != null ? _baseImage.Width : 0, _baseImage != null ? _baseImage.Height : 0);
            }
            Invalidate();
        }

        public void SetTool(SnipTool tool)
        {
            CommitTextEdit();
            _tool = tool;
            if (tool != SnipTool.Crop)
            {
                ClearCropSelection();
            }
            if (tool != SnipTool.Select)
            {
                ClearSelection();
            }
            Cursor = _readOnly ? Cursors.Hand : (tool == SnipTool.Select ? Cursors.Default : Cursors.Cross);
            Invalidate();
        }

        public void SetColor(string hex)
        {
            _colorHex = hex;
            if (_readOnly) { Invalidate(); return; }
            var sel = GetSelectedItems();
            foreach (var it in sel)
            {
                UndoStack.Push(new StyleChangeCommand(it, hex, null));
            }
            Invalidate();
        }

        public void SetSizeKey(string sizeKey)
        {
            if (!AppConfig.StrokeSizes.ContainsKey(sizeKey)) return;
            _sizeKey = sizeKey.ToUpperInvariant();
            if (_readOnly) { Invalidate(); return; }
            int stroke = AppConfig.StrokeSizes[_sizeKey];
            var sel = GetSelectedItems();
            foreach (var it in sel)
            {
                UndoStack.Push(new StyleChangeCommand(it, null, stroke));
            }
            Invalidate();
        }

        public void ResetStepCounter(int value = 1)
        {
            _stepCounter = Math.Max(1, value);
            if (StepCounterChanged != null) StepCounterChanged(_stepCounter);
        }

        public void FitToWindow()
        {
            _autoFit = true;
            _panOffset = PointF.Empty;
            RecalcFitZoom();
            Invalidate();
        }

        public void RecalcFitZoom()
        {
            if (_baseImage == null || Width <= 20 || Height <= 20)
            {
                _zoom = 1f;
                if (ZoomChanged != null) ZoomChanged(_zoom);
                return;
            }
            float pad = 32f;
            float zx = (Width - pad) / _baseImage.Width;
            float zy = (Height - pad) / _baseImage.Height;
            _zoom = Math.Max(0.1f, Math.Min(1.0f, Math.Min(zx, zy)));
            if (ZoomChanged != null) ZoomChanged(_zoom);
        }

        public void ZoomBy(float factor)
        {
            _autoFit = false;
            _zoom = Math.Max(0.1f, Math.Min(8f, _zoom * factor));
            if (ZoomChanged != null) ZoomChanged(_zoom);
            Invalidate();
        }

        public List<AnnotationItem> GetSelectedItems()
        {
            var list = new List<AnnotationItem>();
            foreach (var it in Items)
            {
                if (it.Selected) list.Add(it);
            }
            return list;
        }

        public void ClearSelection()
        {
            foreach (var it in Items) it.Selected = false;
        }

        public void DeleteSelected()
        {
            if (_readOnly) return;
            var sel = GetSelectedItems();
            if (sel.Count == 0) return;
            UndoStack.Push(new RemoveItemsCommand(Items, sel, "Delete"));
            Invalidate();
        }

        public void ClearCropSelection()
        {
            _cropRect = Rectangle.Empty;
            if (CropSelectionChanged != null) CropSelectionChanged(false);
            Invalidate();
        }

        public bool ApplyCrop()
        {
            if (_readOnly) return false;
            if (_baseImage == null || _cropRect.Width < 4 || _cropRect.Height < 4) return false;
            var clipped = Rectangle.Intersect(_cropRect, new Rectangle(0, 0, _baseImage.Width, _baseImage.Height));
            if (clipped.Width < 4 || clipped.Height < 4) return false;

            // Bake flattened old snapshot for undo
            var oldBase = _baseImage.Clone(new Rectangle(0, 0, _baseImage.Width, _baseImage.Height), PixelFormat.Format32bppArgb);
            var newBase = ExportImage().Clone(clipped, PixelFormat.Format32bppArgb);
            var oldItems = new List<AnnotationItem>(Items);

            UndoStack.Push(new CropCommand(this, clipped, oldBase, newBase, oldItems));
            ClearCropSelection();
            return true;
        }

        internal void ApplyCropState(Bitmap newBase, int offsetX, int offsetY, bool clearItems)
        {
            _baseImage = newBase;
            if (clearItems)
            {
                Items.Clear();
            }
            else
            {
                foreach (var it in Items) it.Translate(-offsetX, -offsetY);
            }
            FitToWindow();
            if (ImageChanged != null) ImageChanged(_baseImage.Width, _baseImage.Height);
            Invalidate();
        }

        internal void RestoreCropState(Bitmap oldBase, List<AnnotationItem> oldItems)
        {
            _baseImage = oldBase;
            Items.Clear();
            Items.AddRange(oldItems);
            foreach (var it in Items)
            {
                var b = it as BlurItem;
                if (b != null) b.InvalidateCache();
            }
            FitToWindow();
            if (ImageChanged != null) ImageChanged(_baseImage.Width, _baseImage.Height);
            Invalidate();
        }

        public void AddAutoRedactRegions(IEnumerable<RectangleF> regions)
        {
            if (_readOnly) return;
            if (_baseImage == null || regions == null) return;
            int added = 0;
            foreach (var r in regions)
            {
                var clipped = RectangleF.Intersect(r, new RectangleF(0, 0, _baseImage.Width, _baseImage.Height));
                if (clipped.Width >= 6 && clipped.Height >= 6)
                {
                    var blur = new BlurItem(clipped, () => _baseImage, AppConfig.BlurStrengths["M"]);
                    UndoStack.Push(new AddItemCommand(Items, blur, "Auto-redact"));
                    added++;
                }
            }
            if (added > 0) Invalidate();
        }

        public Bitmap ExportImage()
        {
            if (_baseImage == null) return null;
            var output = new Bitmap(_baseImage.Width, _baseImage.Height, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(output))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImageUnscaled(_baseImage, 0, 0);
                foreach (var it in Items)
                {
                    it.Draw(g, 1f, false);
                }
            }
            return output;
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (_autoFit) RecalcFitZoom();
            Invalidate();
        }

        private RectangleF GetImageDrawRect()
        {
            if (_baseImage == null) return RectangleF.Empty;
            float w = _baseImage.Width * _zoom;
            float h = _baseImage.Height * _zoom;
            float x = (Width - w) * 0.5f + _panOffset.X;
            float y = (Height - h) * 0.5f + _panOffset.Y;
            return new RectangleF(x, y, w, h);
        }

        private PointF ScreenToImage(Point pt)
        {
            var r = GetImageDrawRect();
            return new PointF((pt.X - r.X) / _zoom, (pt.Y - r.Y) / _zoom);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(BackColor);
            if (_baseImage == null) return;

            var dst = GetImageDrawRect();
            // Frame shadow behind screenshot
            using (var frameBg = new SolidBrush(BackColor))
            using (var frameBorder = new Pen(_frameBorderColor, 1f))
            {
                g.FillRectangle(frameBg, dst.X - 1f, dst.Y - 1f, dst.Width + 2f, dst.Height + 2f);
                g.DrawRectangle(frameBorder, dst.X - 1f, dst.Y - 1f, dst.Width + 2f, dst.Height + 2f);
            }

            g.InterpolationMode = _zoom > 1.5f ? InterpolationMode.NearestNeighbor : InterpolationMode.HighQualityBilinear;
            g.DrawImage(_baseImage, dst);

            var state = g.Save();
            g.TranslateTransform(dst.X, dst.Y);
            g.ScaleTransform(_zoom, _zoom);
            g.SmoothingMode = SmoothingMode.AntiAlias;

            foreach (var it in Items)
            {
                it.Draw(g, _zoom, false);
            }
            if (_previewItem != null)
            {
                _previewItem.Draw(g, _zoom, true);
            }

            // 4-strip crop overlay (zero tessellation)
            if (_cropRect.Width > 0 && _cropRect.Height > 0)
            {
                int iw = _baseImage.Width;
                int ih = _baseImage.Height;
                using (var shade = new SolidBrush(Color.FromArgb(130, 0, 0, 0)))
                {
                    if (_cropRect.Top > 0) g.FillRectangle(shade, 0, 0, iw, _cropRect.Top);
                    if (_cropRect.Bottom < ih) g.FillRectangle(shade, 0, _cropRect.Bottom, iw, ih - _cropRect.Bottom);
                    if (_cropRect.Left > 0) g.FillRectangle(shade, 0, _cropRect.Top, _cropRect.Left, _cropRect.Height);
                    if (_cropRect.Right < iw) g.FillRectangle(shade, _cropRect.Right, _cropRect.Top, iw - _cropRect.Right, _cropRect.Height);
                }
                using (var pen = new Pen(ColorTranslator.FromHtml("#E53935"), 2f / _zoom) { DashStyle = DashStyle.Dash })
                {
                    g.DrawRectangle(pen, _cropRect);
                }
            }

            g.Restore(state);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            Focus();
            if (_baseImage == null) return;

            if (e.Button == MouseButtons.Middle || (_readOnly && e.Button == MouseButtons.Left))
            {
                _panning = true;
                _panStartScreen = e.Location;
                _panStartOffset = _panOffset;
                Cursor = Cursors.SizeAll;
                return;
            }

            if (e.Button != MouseButtons.Left) return;

            CommitTextEdit();
            PointF imgPt = ScreenToImage(e.Location);
            float tol = GeometryHelper.HandleHitRadius / Math.Max(0.25f, _zoom);

            if (_tool == SnipTool.Select)
            {
                // 1. Check handles of currently selected item first
                for (int i = Items.Count - 1; i >= 0; i--)
                {
                    var it = Items[i];
                    if (!it.Selected) continue;
                    string h = it.HitTestHandle(imgPt, tol);
                    if (h != null)
                    {
                        _activeItem = it;
                        _activeHandle = h;
                        if (it is ArrowItem)
                        {
                            var a = (ArrowItem)it;
                            _handleOldStart = a.Start;
                            _handleOldEnd = a.End;
                        }
                        else if (it is ResizableRectItem)
                        {
                            var r = (ResizableRectItem)it;
                            _handleOldRect = r.Rect;
                            _handleAnchor = GetOppositeCorner(r.Rect, h);
                        }
                        Capture = true;
                        return;
                    }
                }

                // 2. Hit-test item body top-to-bottom
                AnnotationItem hit = null;
                for (int i = Items.Count - 1; i >= 0; i--)
                {
                    if (Items[i].HitTest(imgPt, tol))
                    {
                        hit = Items[i];
                        break;
                    }
                }

                ClearSelection();
                if (hit != null)
                {
                    hit.Selected = true;
                    _moving = true;
                    _activeItem = hit;
                    _lastMoveImg = imgPt;
                    _moveAccumStart = imgPt;
                    Capture = true;
                }
                Invalidate();
                return;
            }

            if (_tool == SnipTool.Step)
            {
                var badge = new StepBadgeItem(_stepCounter, imgPt, _colorHex, AppConfig.StepRadii[_sizeKey]);
                _stepCounter++;
                if (StepCounterChanged != null) StepCounterChanged(_stepCounter);
                UndoStack.Push(new AddItemCommand(Items, badge, "Add step"));
                Invalidate();
                return;
            }

            if (_tool == SnipTool.Text)
            {
                BeginTextEdit(e.Location, imgPt);
                return;
            }

            // Start drag for Arrow / Box / Oval / Blur / Crop
            _drawing = true;
            _dragStartImg = imgPt;
            _dragCurrentImg = imgPt;
            Capture = true;
            UpdatePreviewItem(imgPt, (ModifierKeys & Keys.Shift) != 0);
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (_panning)
            {
                _panOffset = new PointF(
                    _panStartOffset.X + (e.X - _panStartScreen.X),
                    _panStartOffset.Y + (e.Y - _panStartScreen.Y));
                Invalidate();
                return;
            }

            if (_baseImage == null) return;
            PointF imgPt = ScreenToImage(e.Location);
            bool shift = (ModifierKeys & Keys.Shift) != 0;

            if (_activeHandle != null && _activeItem != null)
            {
                if (_activeItem is ArrowItem)
                {
                    var a = (ArrowItem)_activeItem;
                    if (_activeHandle == "start")
                        a.Start = shift ? GeometryHelper.SnapArrowEnd(a.End, imgPt) : imgPt;
                    else
                        a.End = shift ? GeometryHelper.SnapArrowEnd(a.Start, imgPt) : imgPt;
                }
                else if (_activeItem is ResizableRectItem)
                {
                    var r = (ResizableRectItem)_activeItem;
                    r.Rect = shift ? GeometryHelper.ConstrainSquare(_handleAnchor, imgPt) : GeometryHelper.NormalizeRect(_handleAnchor, imgPt);
                    var b = r as BlurItem;
                    if (b != null) b.InvalidateCache();
                }
                Invalidate();
                return;
            }

            if (_moving && _activeItem != null)
            {
                float dx = imgPt.X - _lastMoveImg.X;
                float dy = imgPt.Y - _lastMoveImg.Y;
                _activeItem.Translate(dx, dy);
                var b = _activeItem as BlurItem;
                if (b != null) b.InvalidateCache();
                _lastMoveImg = imgPt;
                Invalidate();
                return;
            }

            if (_drawing)
            {
                _dragCurrentImg = imgPt;
                UpdatePreviewItem(imgPt, shift);
                Invalidate();
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (_panning && (e.Button == MouseButtons.Middle || (_readOnly && e.Button == MouseButtons.Left)))
            {
                _panning = false;
                Cursor = _readOnly ? Cursors.Hand : (_tool == SnipTool.Select ? Cursors.Default : Cursors.Cross);
                return;
            }

            if (e.Button != MouseButtons.Left) return;
            Capture = false;

            if (_activeHandle != null && _activeItem != null)
            {
                if (_activeItem is ArrowItem)
                {
                    var a = (ArrowItem)_activeItem;
                    if (a.Start != _handleOldStart || a.End != _handleOldEnd)
                    {
                        UndoStack.Push(new ModifyArrowCommand(a, _handleOldStart, _handleOldEnd, a.Start, a.End));
                    }
                }
                else if (_activeItem is ResizableRectItem)
                {
                    var r = (ResizableRectItem)_activeItem;
                    if (r.Rect != _handleOldRect)
                    {
                        UndoStack.Push(new ModifyRectCommand(r, _handleOldRect, r.Rect));
                    }
                }
                _activeHandle = null;
                _activeItem = null;
                Invalidate();
                return;
            }

            if (_moving && _activeItem != null)
            {
                float totalDx = _lastMoveImg.X - _moveAccumStart.X;
                float totalDy = _lastMoveImg.Y - _moveAccumStart.Y;
                if (Math.Abs(totalDx) > 0.5f || Math.Abs(totalDy) > 0.5f)
                {
                    // Revert visual translation so UndoStack.Push applies it cleanly once
                    _activeItem.Translate(-totalDx, -totalDy);
                    UndoStack.Push(new MoveItemCommand(_activeItem, totalDx, totalDy));
                }
                _moving = false;
                _activeItem = null;
                Invalidate();
                return;
            }

            if (_drawing)
            {
                _drawing = false;
                var item = _previewItem;
                _previewItem = null;

                if (_tool == SnipTool.Crop)
                {
                    if (_cropRect.Width >= 4 && _cropRect.Height >= 4)
                    {
                        if (CropSelectionChanged != null) CropSelectionChanged(true);
                    }
                    else
                    {
                        ClearCropSelection();
                    }
                }
                else if (item != null)
                {
                    bool valid = false;
                    if (item is ArrowItem)
                    {
                        var a = (ArrowItem)item;
                        valid = GeometryHelper.DistanceToPoint(a.Start, a.End) >= 6f;
                    }
                    else if (item is ResizableRectItem)
                    {
                        var r = (ResizableRectItem)item;
                        valid = r.Rect.Width >= 6f && r.Rect.Height >= 6f;
                    }
                    if (valid)
                    {
                        UndoStack.Push(new AddItemCommand(Items, item, "Add " + _tool.ToString()));
                    }
                }
                Invalidate();
            }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if ((ModifierKeys & Keys.Control) != 0)
            {
                ZoomBy(e.Delta > 0 ? 1.15f : 1f / 1.15f);
            }
            else
            {
                base.OnMouseWheel(e);
            }
        }

        private void UpdatePreviewItem(PointF curImg, bool shift)
        {
            int stroke = AppConfig.StrokeSizes[_sizeKey];
            switch (_tool)
            {
                case SnipTool.Arrow:
                    var end = shift ? GeometryHelper.SnapArrowEnd(_dragStartImg, curImg) : curImg;
                    _previewItem = new ArrowItem(_dragStartImg, end, _colorHex, stroke);
                    break;
                case SnipTool.Box:
                    var br = shift ? GeometryHelper.ConstrainSquare(_dragStartImg, curImg) : GeometryHelper.NormalizeRect(_dragStartImg, curImg);
                    _previewItem = new RectItem(br, _colorHex, stroke);
                    break;
                case SnipTool.Oval:
                    var or = shift ? GeometryHelper.ConstrainSquare(_dragStartImg, curImg) : GeometryHelper.NormalizeRect(_dragStartImg, curImg);
                    _previewItem = new EllipseItem(or, _colorHex, stroke);
                    break;
                case SnipTool.Blur:
                    var blr = GeometryHelper.NormalizeRect(_dragStartImg, curImg);
                    _previewItem = new BlurItem(blr, () => _baseImage, AppConfig.BlurStrengths[_sizeKey]);
                    break;
                case SnipTool.Crop:
                    var cr = GeometryHelper.NormalizeRect(_dragStartImg, curImg);
                    var intR = Rectangle.Round(cr);
                    _cropRect = Rectangle.Intersect(intR, new Rectangle(0, 0, _baseImage.Width, _baseImage.Height));
                    _previewItem = null;
                    break;
            }
        }

        private void BeginTextEdit(Point screenPt, PointF imgPt)
        {
            _textEditPos = imgPt;
            int fontSize = AppConfig.TextSizes[_sizeKey];
            Color fg = ColorTranslator.FromHtml(_colorHex);
            // High-contrast backdrop matched to chosen annotation color (fixes Slate 1.18:1 bug!)
            Color bg = ThemeManager.IsLightColor(fg)
                ? ColorTranslator.FromHtml("#111827")
                : ColorTranslator.FromHtml("#FFFFFF");
            _textEdit = new TextBox
            {
                Location = screenPt,
                Width = 180,
                Font = new Font("Segoe UI", Math.Max(10f, fontSize * _zoom), FontStyle.Bold, GraphicsUnit.Pixel),
                BackColor = bg,
                ForeColor = fg,
                BorderStyle = BorderStyle.FixedSingle
            };
            _textEdit.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter)
                {
                    e.SuppressKeyPress = true;
                    CommitTextEdit();
                }
                else if (e.KeyCode == Keys.Escape)
                {
                    e.SuppressKeyPress = true;
                    CancelTextEdit();
                }
            };
            _textEdit.LostFocus += (s, e) => CommitTextEdit();
            Controls.Add(_textEdit);
            _textEdit.Focus();
        }

        private void CommitTextEdit()
        {
            if (_textEdit == null) return;
            var tb = _textEdit;
            _textEdit = null;
            string txt = tb.Text.Trim();
            Controls.Remove(tb);
            tb.Dispose();
            if (txt.Length > 0)
            {
                var item = new TextItem(_textEditPos, txt, _colorHex, AppConfig.TextSizes[_sizeKey]);
                UndoStack.Push(new AddItemCommand(Items, item, "Add text"));
                Invalidate();
            }
        }

        private void CancelTextEdit()
        {
            if (_textEdit == null) return;
            var tb = _textEdit;
            _textEdit = null;
            Controls.Remove(tb);
            tb.Dispose();
        }

        private static PointF GetOppositeCorner(RectangleF r, string handle)
        {
            switch (handle)
            {
                case "tl": return new PointF(r.Right, r.Bottom);
                case "tr": return new PointF(r.Left, r.Bottom);
                case "bl": return new PointF(r.Right, r.Top);
                default: return new PointF(r.Left, r.Top);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                CancelTextEdit();
                if (_baseImage != null) { _baseImage.Dispose(); _baseImage = null; }
            }
            base.Dispose(disposing);
        }
    }
}
