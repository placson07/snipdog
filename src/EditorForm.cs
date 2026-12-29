using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace SnipDog
{
    public static class ClipboardHelper
    {
        /// <summary>
        /// Builds a universal DataObject containing BOTH standard Bitmap (Word, Teams, Paint, Slack)
        /// and lossless PNG stream (Chrome, Edge, Google Docs, Google Chat, AI chat windows).
        /// </summary>
        public static DataObject BuildImageDataObject(Bitmap img)
        {
            var data = new DataObject();
            data.SetImage(img);
            var pngStream = new MemoryStream();
            img.Save(pngStream, ImageFormat.Png);
            pngStream.Position = 0;
            data.SetData("PNG", false, pngStream);
            return data;
        }

        public static bool CopyImage(Bitmap img)
        {
            if (img == null) return false;
            for (int attempt = 0; attempt < 3; attempt++)
            {
                try
                {
                    var data = BuildImageDataObject(img);
                    Clipboard.SetDataObject(data, true);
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

    public sealed class EditorForm : Form
    {
        public readonly SnipCanvas Canvas;

        private readonly TableLayoutPanel _topBar;
        private readonly Panel _rowDivider;
        private readonly FlowLayoutPanel _row1;
        private readonly FlowLayoutPanel _row2;
        private readonly List<Panel> _vDividers = new List<Panel>();
        private readonly List<Label> _groupCaptions = new List<Label>();
        private readonly List<Button> _standardBtns = new List<Button>();
        private readonly List<Button> _toolIdleBtns = new List<Button>();
        private readonly List<Button> _welcomeSecondaryBtns = new List<Button>();

        private readonly Panel _updateBanner;
        private readonly Label _updateBannerLabel;
        private readonly Button _bannerUpdateNow;
        private readonly Button _bannerLater;
        private readonly Panel _cropBar;
        private readonly Label _cropLbl;
        private readonly Button _cropApply;
        private readonly Button _cropCancel;
        private readonly Panel _welcomePane;
        private readonly Label _welcomeTitle;
        private readonly Label _welcomeSub;
        private readonly Button _welcomeSnipBtn;
        private readonly StatusStrip _statusStrip;
        private readonly ToolStripStatusLabel _lblDims;
        private readonly ToolStripStatusLabel _lblZoomOut;
        private readonly ToolStripStatusLabel _lblZoom;
        private readonly ToolStripStatusLabel _lblZoomIn;
        private readonly ToolStripStatusLabel _lblZoom100;
        private readonly ToolStripStatusLabel _lblZoomFit;
        private readonly ToolStripStatusLabel _lblMsg;
        private readonly Label _toastLabel;
        private readonly Timer _toastTimer;
        private readonly ToolTip _toolTip;
        private readonly Dictionary<Control, string> _hoverTips = new Dictionary<Control, string>();
        private readonly HashSet<Control> _hoverWired = new HashSet<Control>();
        private string _defaultStatusHint = "";

        public string StatusMessage { get { return _lblMsg != null ? _lblMsg.Text : ""; } }
        public bool IsCropBarVisible { get { return _cropBar != null && _cropBar.Visible; } }
        public string GetToolTipText(Control ctrl) { return (_toolTip != null && ctrl != null) ? _toolTip.GetToolTip(ctrl) : ""; }

        private readonly Button _newSnipBtn;
        private readonly Button _scrollBtn;
        private readonly Button _openBtn;
        private readonly Button _undoBtn;
        private readonly Button _redoBtn;
        private readonly Button _grabTextBtn;
        private readonly Button _copyBtn;
        private readonly Button _copySaveBtn;
        private readonly Button _settingsBtn;
        private readonly Button _updateBtn;

        private readonly Dictionary<SnipTool, Button> _toolButtons = new Dictionary<SnipTool, Button>();
        private readonly Dictionary<string, Button> _sizeButtons = new Dictionary<string, Button>();
        private readonly Dictionary<string, Button> _colorButtons = new Dictionary<string, Button>();

        private AppSettings _settings;
        private ThemePalette _theme;
        private UpdateInfo _pendingUpdate;
        private bool _forceClose;
        private bool _showWithoutActivation;

        protected override bool ShowWithoutActivation { get { return _showWithoutActivation; } }

        public event Action NewSnipRequested;
        public event Action ScrollSnipRequested;
        public event Action<AppSettings> SettingsChanged;
        public event Action<UpdateInfo> ApplyUpdateRequested;
        public event Func<string, Task<UpdateInfo>> CheckUpdateRequested;

        public EditorForm(AppSettings settings)
        {
            _settings = settings.Clone();
            _theme = ThemeManager.Resolve(_settings.Theme);

            AutoScaleMode = AutoScaleMode.Dpi;
            Text = "SnipDog — Fast Capture & Annotate";
            Size = new Size(1060, 720);
            MinimumSize = new Size(760, 480);
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Segoe UI", 9f);
            KeyPreview = true;
            AllowDrop = true;

            _toolTip = new ToolTip
            {
                InitialDelay = 300,
                AutoPopDelay = 7000,
                ReshowDelay = 150,
                ShowAlways = true
            };

            // Two-row structured toolbar (matches Astra 6.3 High audit: Row 1 Actions, Row 2 Tools + Style)
            _topBar = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 1,
                RowCount = 3,
                Padding = new Padding(8, 6, 8, 6),
                Margin = new Padding(0)
            };
            _topBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            _topBar.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            _topBar.RowStyles.Add(new RowStyle(SizeType.Absolute, 1f));
            _topBar.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            // Row 1: [New Snip] Scroll Open │ Undo Redo │ Grab Text Copy [Copy & Save] │ Settings [Update]
            _row1 = MakeRowPanel();
            var gCapture = MakeGroupFlow();
            _newSnipBtn = MakeBtn("New Snip", true, (s, e) => { if (NewSnipRequested != null) NewSnipRequested(); });
            _scrollBtn = MakeBtn("Scroll", false, (s, e) => { if (ScrollSnipRequested != null) ScrollSnipRequested(); });
            _openBtn = MakeBtn("Open", false, (s, e) => OpenImageDialog());
            _standardBtns.Add(_scrollBtn);
            _standardBtns.Add(_openBtn);
            gCapture.Controls.AddRange(new Control[] { _newSnipBtn, _scrollBtn, _openBtn });

            var gHistory = MakeGroupFlow();
            _undoBtn = MakeBtn("Undo", false, (s, e) => PerformUndo());
            _redoBtn = MakeBtn("Redo", false, (s, e) => PerformRedo());
            _standardBtns.Add(_undoBtn);
            _standardBtns.Add(_redoBtn);
            gHistory.Controls.AddRange(new Control[] { _undoBtn, _redoBtn });

            var gOutput = MakeGroupFlow();
            _grabTextBtn = MakeBtn("Grab Text", true, async (s, e) => await GrabTextAsync());
            _copyBtn = MakeBtn("Copy", false, (s, e) => CopyToClipboard());
            _copySaveBtn = MakeBtn("Copy & Save", true, (s, e) => CopyAndSave());
            _standardBtns.Add(_copyBtn);
            gOutput.Controls.AddRange(new Control[] { _grabTextBtn, _copyBtn, _copySaveBtn });

            var gApp = MakeGroupFlow();
            _settingsBtn = MakeBtn("Settings", false, (s, e) => OpenSettings());
            _standardBtns.Add(_settingsBtn);
            _updateBtn = MakeBtn("Update!", true, (s, e) => OnUpdateButtonClick());
            _updateBtn.Visible = false;
            gApp.Controls.AddRange(new Control[] { _settingsBtn, _updateBtn });

            _row1.Controls.Add(gCapture);
            _row1.Controls.Add(MakeVerticalDivider());
            _row1.Controls.Add(gHistory);
            _row1.Controls.Add(MakeVerticalDivider());
            _row1.Controls.Add(gOutput);
            _row1.Controls.Add(MakeVerticalDivider());
            _row1.Controls.Add(gApp);

            // Hairline horizontal row divider
            _rowDivider = new Panel
            {
                Dock = DockStyle.Fill,
                Height = 1,
                Margin = new Padding(0, 4, 0, 4)
            };

            // Row 2: Select Arrow Box Oval Step Blur Text Crop │ Size S M L │ Color ■ ■ ■ ■ ■ ■ ■
            _row2 = MakeRowPanel();
            var gTools = MakeGroupFlow();
            AddToolBtn(gTools, SnipTool.Select, "Select");
            AddToolBtn(gTools, SnipTool.Arrow, "Arrow");
            AddToolBtn(gTools, SnipTool.Box, "Box");
            AddToolBtn(gTools, SnipTool.Oval, "Oval");
            AddToolBtn(gTools, SnipTool.Step, "Step");
            AddToolBtn(gTools, SnipTool.Blur, "Blur");
            AddToolBtn(gTools, SnipTool.Text, "Text");
            AddToolBtn(gTools, SnipTool.Crop, "Crop");

            // Keep Size & Color together inside one unified style group so they never split across rows
            var gStyle = MakeGroupFlow();
            var sizeCap = MakeCaption("Size");
            gStyle.Controls.Add(sizeCap);
            foreach (var key in new[] { "S", "M", "L" })
            {
                string k = key;
                var b = MakeBtn(k, false, (s, e) => SelectSize(k));
                b.MinimumSize = new Size(34, 30);
                _sizeButtons[k] = b;
                gStyle.Controls.Add(b);
            }
            gStyle.Controls.Add(MakeVerticalDivider(22, 8));
            var colorCap = MakeCaption("Color");
            gStyle.Controls.Add(colorCap);
            foreach (var entry in AppConfig.Palette)
            {
                var pe = entry;
                var sw = new Button
                {
                    Width = 24,
                    Height = 24,
                    FlatStyle = FlatStyle.Flat,
                    BackColor = pe.Color,
                    Font = new Font("Segoe UI", 9f, FontStyle.Bold),
                    Margin = new Padding(2, 4, 2, 4),
                    Cursor = Cursors.Hand,
                    Tag = pe.Hex,
                    TextAlign = ContentAlignment.MiddleCenter
                };
                sw.FlatAppearance.BorderSize = 1;
                sw.Click += (s, e) => SelectColor(pe.Hex);
                _colorButtons[pe.Hex] = sw;
                BindHoverTip(sw, "Color: " + pe.Name + " (" + pe.Hex + ") — applies to new or selected items.");
                gStyle.Controls.Add(sw);
            }

            _row2.Controls.Add(gTools);
            _row2.Controls.Add(MakeVerticalDivider());
            _row2.Controls.Add(gStyle);

            _topBar.Controls.Add(_row1, 0, 0);
            _topBar.Controls.Add(_rowDivider, 0, 1);
            _topBar.Controls.Add(_row2, 0, 2);

            // Prominent top update banner
            _updateBanner = new Panel
            {
                Dock = DockStyle.Top,
                Height = 40,
                Visible = false,
                Padding = new Padding(12, 4, 12, 4)
            };
            _updateBannerLabel = new Label
            {
                Text = "Update available!",
                Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
                AutoSize = true,
                Dock = DockStyle.Left,
                TextAlign = ContentAlignment.MiddleLeft
            };
            _bannerLater = MakeBtn("Later", false, (s, e) => { _updateBanner.Visible = false; });
            _bannerLater.Dock = DockStyle.Right;
            _bannerUpdateNow = MakeBtn("Update Now", true, (s, e) => OnUpdateButtonClick());
            _bannerUpdateNow.Dock = DockStyle.Right;
            _updateBanner.Controls.Add(_bannerUpdateNow);
            _updateBanner.Controls.Add(_bannerLater);
            _updateBanner.Controls.Add(_updateBannerLabel);

            // Crop confirmation bar (left-aligned FlowLayoutPanel so buttons stay visible on ultrawide monitors)
            _cropBar = new Panel
            {
                Dock = DockStyle.Top,
                Height = 44,
                Visible = false,
                Padding = new Padding(10, 5, 10, 5)
            };
            var cropFlow = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                Margin = new Padding(0),
                Padding = new Padding(0)
            };
            _cropApply = MakeBtn("Apply Crop (Enter)", true, (s, e) => ApplyCropWithFeedback());
            _cropApply.Margin = new Padding(0, 0, 6, 0);
            _cropCancel = MakeBtn("Cancel Crop (Esc)", false, (s, e) => Canvas.ClearCropSelection());
            _cropCancel.Margin = new Padding(0, 0, 12, 0);
            _standardBtns.Add(_cropCancel);
            _cropLbl = new Label
            {
                Text = "Crop area selected:",
                AutoSize = true,
                Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
                Margin = new Padding(0, 7, 0, 0)
            };
            cropFlow.Controls.Add(_cropApply);
            cropFlow.Controls.Add(_cropCancel);
            cropFlow.Controls.Add(_cropLbl);
            _cropBar.Controls.Add(cropFlow);

            // Status bar
            _statusStrip = new StatusStrip { SizingGrip = true };
            _lblDims = new ToolStripStatusLabel("No image");
            _lblZoomOut = new ToolStripStatusLabel(" − ") { ToolTipText = "Zoom out (Ctrl+Wheel down)" };
            _lblZoomOut.Click += (s, e) => Canvas.ZoomBy(1f / 1.2f);
            _lblZoom = new ToolStripStatusLabel("100%") { ToolTipText = "Click to toggle 100% / Fit" };
            _lblZoom.Click += (s, e) =>
            {
                if (!Canvas.HasImage) return;
                if (Math.Abs(Canvas.Zoom - 1.0f) < 0.02f) Canvas.FitToWindow();
                else Canvas.SetZoom(1.0f);
            };
            _lblZoomIn = new ToolStripStatusLabel(" + ") { ToolTipText = "Zoom in (Ctrl+Wheel up)" };
            _lblZoomIn.Click += (s, e) => Canvas.ZoomBy(1.2f);
            _lblZoom100 = new ToolStripStatusLabel("100%") { ToolTipText = "Actual size (100%) — scroll with mouse wheel" };
            _lblZoom100.Click += (s, e) => Canvas.SetZoom(1.0f);
            _lblZoomFit = new ToolStripStatusLabel("Fit") { ToolTipText = "Fit entire image to window" };
            _lblZoomFit.Click += (s, e) => Canvas.FitToWindow();
            _lblMsg = new ToolStripStatusLabel("") { Spring = true, TextAlign = ContentAlignment.MiddleRight };
            _statusStrip.Items.AddRange(new ToolStripItem[]
            {
                _lblDims,
                new ToolStripSeparator(),
                _lblZoomOut, _lblZoom, _lblZoomIn,
                new ToolStripSeparator(),
                _lblZoom100, _lblZoomFit,
                _lblMsg
            });

            // Canvas
            Canvas = new SnipCanvas { Dock = DockStyle.Fill };
            Canvas.ImageChanged += (w, h) =>
            {
                bool has = w > 0 && h > 0;
                _welcomePane.Visible = !has;
                Canvas.Visible = has;
                _lblDims.Text = has ? (w + " × " + h + " px") : "No image";
                UpdateActionStates();
            };
            Canvas.ZoomChanged += z => { _lblZoom.Text = Math.Round(z * 100) + "%"; };
            Canvas.CropSelectionChanged += vis =>
            {
                _cropBar.Visible = vis;
                if (vis)
                {
                    _cropLbl.Text = string.Format("Crop area: {0} × {1} px — press Enter or click Apply Crop", Canvas.CropRect.Width, Canvas.CropRect.Height);
                }
                PerformLayout();
            };
            Canvas.UndoStack.Changed += () =>
            {
                UpdateActionStates();
                if (Canvas.HasImage && Canvas.UndoStack.Count > 0)
                {
                    using (var exp = Canvas.ExportImage())
                    {
                        ClipboardHelper.CopyImage(exp);
                    }
                }
            };

            // Welcome pane
            _welcomePane = BuildWelcomePane(out _welcomeTitle, out _welcomeSub, out _welcomeSnipBtn);

            // Toast overlay
            _toastLabel = new Label
            {
                AutoSize = true,
                Padding = new Padding(14, 8, 14, 8),
                Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
                BorderStyle = BorderStyle.FixedSingle,
                Visible = false
            };
            _toastTimer = new Timer { Interval = 2600 };
            _toastTimer.Tick += (s, e) => { _toastTimer.Stop(); _toastLabel.Visible = false; };

            Controls.Add(_toastLabel);
            Controls.Add(Canvas);
            Controls.Add(_welcomePane);
            Controls.Add(_cropBar);
            Controls.Add(_topBar);
            Controls.Add(_updateBanner);
            Controls.Add(_statusStrip);
            _toastLabel.BringToFront();

            // Apply initial state & theme
            RefreshShortcutHints();
            SelectTool(SnipTool.Arrow);
            SelectSize(AppConfig.DefaultSizeKey);
            SelectColor(AppConfig.DefaultColorHex);
            ApplyTheme(_theme);
            UpdateActionStates();
            Canvas.Visible = false;
            _welcomePane.Visible = true;

            DragEnter += OnDragEnter;
            DragDrop += OnDragDrop;
            Activated += (s, e) => RearmToolTips();
            Resize += (s, e) =>
            {
                if (WindowState != FormWindowState.Minimized) RearmToolTips();
            };
        }

        private void BindHoverTip(Control ctrl, string text)
        {
            if (ctrl == null) return;
            _hoverTips[ctrl] = text ?? "";
            if (_toolTip != null) _toolTip.SetToolTip(ctrl, text ?? "");
            if (_hoverWired.Add(ctrl))
            {
                ctrl.MouseEnter += (s, e) =>
                {
                    string tip;
                    if (_hoverTips.TryGetValue(ctrl, out tip) && !string.IsNullOrEmpty(tip) && _lblMsg != null)
                    {
                        _lblMsg.Text = tip;
                    }
                };
                ctrl.MouseLeave += (s, e) =>
                {
                    if (_lblMsg != null) _lblMsg.Text = _defaultStatusHint;
                };
            }
        }

        private void RearmToolTips()
        {
            if (_toolTip == null) return;
            _toolTip.Active = false;
            _toolTip.RemoveAll();
            _toolTip.Active = true;
            foreach (var kv in _hoverTips)
            {
                if (kv.Key != null && !kv.Key.IsDisposed)
                {
                    _toolTip.SetToolTip(kv.Key, kv.Value);
                }
            }
        }

        private void ApplyCropWithFeedback()
        {
            if (!Canvas.HasCropSelection) return;
            if (Canvas.ApplyCrop())
            {
                ShowToast(string.Format("Cropped to {0} × {1} px — copied to clipboard!", Canvas.ImageSize.Width, Canvas.ImageSize.Height), 3000);
            }
        }

        private string ShortcutText(string key)
        {
            string val;
            if (_settings.Shortcuts != null && _settings.Shortcuts.TryGetValue(key, out val) && !string.IsNullOrWhiteSpace(val))
                return val.Trim();
            return "";
        }

        private void RefreshShortcutHints()
        {
            string cap = ShortcutText("global_capture");
            string scr = ShortcutText("global_scroll_capture");
            string open = ShortcutText("open_image");
            string undo = ShortcutText("undo");
            string redo = ShortcutText("redo");
            string ocr = ShortcutText("grab_text");
            string copy = ShortcutText("copy");
            string save = ShortcutText("copy_save");

            BindHoverTip(_newSnipBtn, TipWithKey("New Snip", cap, "Drag to capture any screen region, or Enter for full screen."));
            BindHoverTip(_scrollBtn, TipWithKey("Scroll Capture", scr, "Drag a scrollable area, click Start, scroll manually, then click Stop (or Esc)."));
            BindHoverTip(_openBtn, TipWithKey("Open Image", open, "Load an existing PNG, JPG, BMP, or GIF file."));
            BindHoverTip(_undoBtn, TipWithKey("Undo", undo, "Revert the last change."));
            BindHoverTip(_redoBtn, TipWithKey("Redo", redo, "Re-apply an undone change."));
            BindHoverTip(_grabTextBtn, TipWithKey("Grab Text", ocr, "Copy text from the image using offline Windows OCR."));
            BindHoverTip(_copyBtn, TipWithKey("Copy", copy, "Copy the annotated image to your clipboard."));
            BindHoverTip(_copySaveBtn, TipWithKey("Copy & Save", save, "Copy to clipboard and save PNG to Pictures\\SnipDog."));
            BindHoverTip(_settingsBtn, "Settings: Theme (System/Light/Dark), post-snip behavior, shortcuts, and updates.");
            BindHoverTip(_updateBtn, "Update Available: Click to download, verify, swap, and restart.");
            BindHoverTip(_bannerLater, "Hide this banner for now (the Update button stays in the toolbar).");
            BindHoverTip(_bannerUpdateNow, "Download the latest release, replace in place, and restart.");
            BindHoverTip(_cropCancel, "Cancel crop selection (Esc) and keep the full image.");
            BindHoverTip(_cropApply, "Crop the screenshot (Enter) to the selected rectangle.");

            SetToolTipForTool(SnipTool.Select, "Select", "tool_select", "Move, resize corners, rotate arrows, or press Delete.");
            SetToolTipForTool(SnipTool.Arrow, "Arrow", "tool_arrow", "Draw an arrow. Hold Shift to snap to 45° angles.");
            SetToolTipForTool(SnipTool.Box, "Box", "tool_box", "Draw a rectangle. Hold Shift for a square.");
            SetToolTipForTool(SnipTool.Oval, "Oval", "tool_oval", "Draw an ellipse. Hold Shift for a circle.");
            SetToolTipForTool(SnipTool.Step, "Step", "tool_step", "Stamp numbered steps (1, 2, 3...).");
            SetToolTipForTool(SnipTool.Blur, "Blur", "tool_blur", "Drag over sensitive details to hide them.");
            SetToolTipForTool(SnipTool.Text, "Text", "tool_text", "Click inside the image to type a text label (Enter to save).");
            SetToolTipForTool(SnipTool.Crop, "Crop", "tool_crop", "Drag the area to keep, then press Enter or click Apply Crop.");

            foreach (var kv in _sizeButtons)
            {
                string desc = AppConfig.StrokeLabels.ContainsKey(kv.Key) ? AppConfig.StrokeLabels[kv.Key] : kv.Key;
                BindHoverTip(kv.Value, "Size " + kv.Key + " — " + desc + ": Also updates the selected annotation.");
            }

            _defaultStatusHint = string.Format("{0} to snip  ·  {1} for scroll  ·  v{2}",
                string.IsNullOrEmpty(cap) ? "Tray" : cap,
                string.IsNullOrEmpty(scr) ? "Scroll" : scr,
                AppConfig.Version);
            _lblMsg.Text = _defaultStatusHint;

            if (_welcomeSnipBtn != null)
            {
                _welcomeSnipBtn.Text = string.IsNullOrEmpty(cap) ? "New Snip" : "New Snip (" + cap + ")";
            }
            if (_welcomeSub != null)
            {
                _welcomeSub.Text = string.Format(
                    "Ultra-lean app (~140 KB, tiny RAM) with customizable shortcuts and System/Light/Dark themes.\nPress {0} to snip, {1} for scrolling capture, or drop any image here.\nEvery snip auto-copies to your clipboard — ready to Ctrl+V anywhere.",
                    string.IsNullOrEmpty(cap) ? "New Snip" : cap,
                    string.IsNullOrEmpty(scr) ? "Scroll" : scr);
            }
        }

        private void SetToolTipForTool(SnipTool tool, string name, string shortcutKey, string desc)
        {
            Button btn;
            if (_toolButtons.TryGetValue(tool, out btn))
            {
                BindHoverTip(btn, TipWithKey(name, ShortcutText(shortcutKey), desc));
            }
        }

        private static string TipWithKey(string title, string key, string desc)
        {
            return string.IsNullOrEmpty(key) ? (title + ": " + desc) : (title + " (" + key + "): " + desc);
        }

        private void UpdateActionStates()
        {
            bool has = Canvas.HasImage;
            _copyBtn.Enabled = has;
            _copySaveBtn.Enabled = has;
            _grabTextBtn.Enabled = has;
            _undoBtn.Enabled = has && Canvas.UndoStack.CanUndo;
            _redoBtn.Enabled = has && Canvas.UndoStack.CanRedo;
        }

        public void ApplyTheme(ThemePalette theme)
        {
            _theme = theme ?? ThemeManager.Resolve(ThemeManager.ModeSystem);

            BackColor = _theme.WindowBg;
            ForeColor = _theme.TextPrimary;
            _topBar.BackColor = _theme.TopBarBg;
            _row1.BackColor = _theme.TopBarBg;
            _row2.BackColor = _theme.TopBarBg;
            _rowDivider.BackColor = _theme.Divider;
            foreach (var d in _vDividers) d.BackColor = _theme.Divider;
            foreach (var c in _groupCaptions) c.ForeColor = _theme.TextSecondary;

            _statusStrip.BackColor = _theme.StatusBg;
            _statusStrip.ForeColor = _theme.StatusFg;
            _lblDims.ForeColor = _theme.TextPrimary;
            _lblZoomOut.ForeColor = _theme.TextPrimary;
            _lblZoom.ForeColor = _theme.SelectedFg;
            _lblZoomIn.ForeColor = _theme.TextPrimary;
            _lblZoom100.ForeColor = _theme.TextPrimary;
            _lblZoomFit.ForeColor = _theme.TextPrimary;
            _lblMsg.ForeColor = _theme.StatusFg;

            _welcomePane.BackColor = _theme.CanvasBg;
            _welcomeTitle.ForeColor = _theme.TextPrimary;
            _welcomeSub.ForeColor = _theme.TextSecondary;

            _toastLabel.BackColor = _theme.ToastBg;
            _toastLabel.ForeColor = _theme.ToastFg;

            _updateBanner.BackColor = _theme.BannerBg;
            _updateBannerLabel.ForeColor = _theme.BannerFg;
            _bannerUpdateNow.BackColor = _theme.BannerBtnBg;
            _bannerUpdateNow.ForeColor = _theme.BannerBtnFg;
            _bannerUpdateNow.FlatAppearance.BorderColor = _theme.BannerBtnBg;
            _bannerLater.BackColor = _theme.BannerBg;
            _bannerLater.ForeColor = _theme.BannerFg;
            _bannerLater.FlatAppearance.BorderColor = _theme.BannerFg;

            _cropBar.BackColor = _theme.BannerBg;
            _cropLbl.ForeColor = _theme.BannerFg;
            _cropApply.BackColor = _theme.BannerBtnBg;
            _cropApply.ForeColor = _theme.BannerBtnFg;
            _cropApply.FlatAppearance.BorderColor = _theme.BannerBtnBg;

            _newSnipBtn.BackColor = _theme.PrimaryBg;
            _newSnipBtn.ForeColor = _theme.PrimaryFg;
            _newSnipBtn.FlatAppearance.BorderColor = _theme.PrimaryBg;

            _welcomeSnipBtn.BackColor = _theme.PrimaryBg;
            _welcomeSnipBtn.ForeColor = _theme.PrimaryFg;
            _welcomeSnipBtn.FlatAppearance.BorderColor = _theme.PrimaryBg;

            _grabTextBtn.BackColor = _theme.AccentBg;
            _grabTextBtn.ForeColor = _theme.AccentFg;
            _grabTextBtn.FlatAppearance.BorderColor = _theme.AccentBg;

            _copySaveBtn.BackColor = _theme.SuccessBg;
            _copySaveBtn.ForeColor = _theme.SuccessFg;
            _copySaveBtn.FlatAppearance.BorderColor = _theme.SuccessBg;

            _updateBtn.BackColor = _theme.BannerBtnBg;
            _updateBtn.ForeColor = _theme.BannerBtnFg;
            _updateBtn.FlatAppearance.BorderColor = _theme.BannerBtnBg;

            foreach (var b in _standardBtns)
            {
                b.BackColor = _theme.ButtonBg;
                b.ForeColor = _theme.ButtonFg;
                b.FlatAppearance.BorderColor = _theme.ButtonBorder;
                b.FlatAppearance.MouseOverBackColor = _theme.ButtonHoverBg;
                b.FlatAppearance.MouseDownBackColor = _theme.ButtonDownBg;
            }
            foreach (var b in _welcomeSecondaryBtns)
            {
                b.BackColor = _theme.ButtonBg;
                b.ForeColor = _theme.ButtonFg;
                b.FlatAppearance.BorderColor = _theme.ButtonBorder;
                b.FlatAppearance.MouseOverBackColor = _theme.ButtonHoverBg;
                b.FlatAppearance.MouseDownBackColor = _theme.ButtonDownBg;
            }

            Canvas.ApplyTheme(_theme);
            RefreshToolStyles();
            RefreshSizeStyles();
            RefreshColorStyles();

            if (IsHandleCreated)
            {
                Win32.EnableDarkTitleBar(Handle, _theme.IsDark);
            }
            Invalidate(true);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Win32.EnableDarkTitleBar(Handle, _theme.IsDark);
        }

        public void SetForceClose()
        {
            _forceClose = true;
        }

        public void UpdateSettings(AppSettings settings)
        {
            _settings = settings.Clone();
            RefreshShortcutHints();
            ApplyTheme(ThemeManager.Resolve(_settings.Theme));
        }

        public void ShowImage(Bitmap bmp, bool takeOwnership = true, string afterSnipAction = "open")
        {
            Canvas.LoadImage(bmp, takeOwnership);
            if (Canvas.HasImage)
            {
                ClipboardHelper.CopyImage(Canvas.BaseImage);
            }
            string mode = (afterSnipAction ?? "open").Trim().ToLowerInvariant();
            if (mode == "tray")
            {
                return;
            }
            if (mode == "minimized")
            {
                ShowInTaskbar = true;
                if (!Visible)
                {
                    _showWithoutActivation = true;
                    try
                    {
                        WindowState = FormWindowState.Minimized;
                        Show();
                    }
                    finally
                    {
                        _showWithoutActivation = false;
                    }
                }
                else if (WindowState != FormWindowState.Minimized)
                {
                    Win32.ShowWindow(Handle, Win32.SW_SHOWMINNOACTIVE);
                }
                return;
            }
            ShowInTaskbar = true;
            if (!Visible) Show();
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            BringToFront();
            Activate();
            RearmToolTips();
            Canvas.Focus();
            ShowToast("Snipped & copied — ready to Ctrl+V anywhere!", 3000);
        }

        public void SetAvailableUpdate(UpdateInfo info)
        {
            if (info != null && info.UpdateAvailable)
            {
                _pendingUpdate = info;
                _updateBtn.Text = "Update " + info.TagName;
                _updateBtn.Visible = true;
                _updateBannerLabel.Text = "Update available: SnipDog " + info.TagName + " is ready to install!";
                _updateBanner.Visible = true;
                ShowToast("SnipDog " + info.TagName + " available! Click 'Update Now' to install.", 4000);
            }
        }

        public void ShowToast(string message, int durationMs = 2600)
        {
            if (string.IsNullOrEmpty(message)) return;
            _toastLabel.Text = message;
            _toastLabel.Location = new Point(
                Math.Max(12, (ClientSize.Width - _toastLabel.PreferredWidth) / 2),
                Math.Max(90, ClientSize.Height - 72));
            _toastLabel.Visible = true;
            _toastLabel.BringToFront();
            _toastTimer.Interval = Math.Max(1200, durationMs);
            _toastTimer.Stop();
            _toastTimer.Start();
        }

        private Panel BuildWelcomePane(out Label titleOut, out Label subOut, out Button snipBtnOut)
        {
            var pane = new Panel { Dock = DockStyle.Fill };
            var card = new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                AutoSize = true
            };
            titleOut = new Label
            {
                Text = "SnipDog  v" + AppConfig.Version,
                Font = new Font("Segoe UI", 20f, FontStyle.Bold),
                AutoSize = true,
                Margin = new Padding(0, 0, 0, 6)
            };
            subOut = new Label
            {
                Text = "",
                Font = new Font("Segoe UI", 10.5f),
                AutoSize = true,
                Margin = new Padding(0, 0, 0, 16)
            };
            var btnRow = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.LeftToRight };
            snipBtnOut = MakeBtn("New Snip", true, (s, e) => { if (NewSnipRequested != null) NewSnipRequested(); });
            var wScroll = MakeBtn("Scroll Capture", false, (s, e) => { if (ScrollSnipRequested != null) ScrollSnipRequested(); });
            var wOpen = MakeBtn("Open Image…", false, (s, e) => OpenImageDialog());
            _welcomeSecondaryBtns.Add(wScroll);
            _welcomeSecondaryBtns.Add(wOpen);
            btnRow.Controls.AddRange(new Control[] { snipBtnOut, wScroll, wOpen });
            card.Controls.Add(titleOut);
            card.Controls.Add(subOut);
            card.Controls.Add(btnRow);
            pane.Controls.Add(card);
            pane.Resize += (s, e) =>
            {
                card.Location = new Point(
                    Math.Max(20, (pane.Width - card.Width) / 2),
                    Math.Max(20, (pane.Height - card.Height) / 2));
            };
            return pane;
        }

        private static FlowLayoutPanel MakeRowPanel()
        {
            return new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = true,
                Margin = new Padding(0),
                Padding = new Padding(0)
            };
        }

        private static FlowLayoutPanel MakeGroupFlow()
        {
            return new FlowLayoutPanel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                Margin = new Padding(0),
                Padding = new Padding(0)
            };
        }

        private Panel MakeVerticalDivider(int height = 24, int sideMargin = 10)
        {
            var div = new Panel
            {
                Width = 1,
                Height = height,
                Margin = new Padding(sideMargin, 4, sideMargin, 4)
            };
            _vDividers.Add(div);
            return div;
        }

        private Label MakeCaption(string text)
        {
            var l = new Label
            {
                Text = text,
                AutoSize = true,
                Font = new Font("Segoe UI", 8.5f, FontStyle.Regular),
                Margin = new Padding(2, 8, 4, 2)
            };
            _groupCaptions.Add(l);
            return l;
        }

        private void AddToolBtn(FlowLayoutPanel group, SnipTool tool, string label)
        {
            var b = MakeBtn(label, false, (s, e) => SelectTool(tool));
            b.FlatAppearance.BorderSize = 0;
            _toolButtons[tool] = b;
            _toolIdleBtns.Add(b);
            group.Controls.Add(b);
        }

        private static Button MakeBtn(string text, bool isPrimary, EventHandler onClick)
        {
            var b = new Button
            {
                Text = text,
                UseMnemonic = false,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                MinimumSize = new Size(0, 32),
                FlatStyle = FlatStyle.Flat,
                Padding = new Padding(8, 2, 8, 2),
                Margin = new Padding(2, 1, 2, 1),
                Cursor = Cursors.Hand,
                Font = new Font("Segoe UI", 9f, isPrimary ? FontStyle.Bold : FontStyle.Regular)
            };
            b.FlatAppearance.BorderSize = 1;
            b.Click += onClick;
            return b;
        }

        public void SelectTool(SnipTool tool)
        {
            Canvas.SetTool(tool);
            RefreshToolStyles();
            if (Canvas.Visible) Canvas.Focus();
        }

        private void RefreshToolStyles()
        {
            foreach (var kv in _toolButtons)
            {
                bool active = kv.Key == Canvas.CurrentTool;
                kv.Value.BackColor = active ? _theme.SelectedBg : _theme.TopBarBg;
                kv.Value.ForeColor = active ? _theme.SelectedFg : _theme.ButtonFg;
                kv.Value.FlatAppearance.BorderSize = active ? 2 : 0;
                kv.Value.FlatAppearance.BorderColor = _theme.SelectedBorder;
                kv.Value.FlatAppearance.MouseOverBackColor = active ? _theme.SelectedBg : _theme.ButtonHoverBg;
                kv.Value.FlatAppearance.MouseDownBackColor = _theme.ButtonDownBg;
            }
        }

        public void SelectSize(string key)
        {
            Canvas.SetSizeKey(key);
            RefreshSizeStyles();
        }

        private void RefreshSizeStyles()
        {
            foreach (var kv in _sizeButtons)
            {
                bool active = kv.Key.Equals(Canvas.CurrentSizeKey, StringComparison.OrdinalIgnoreCase);
                kv.Value.BackColor = active ? _theme.SelectedBg : _theme.TopBarBg;
                kv.Value.ForeColor = active ? _theme.SelectedFg : _theme.ButtonFg;
                kv.Value.FlatAppearance.BorderSize = active ? 2 : 0;
                kv.Value.FlatAppearance.BorderColor = _theme.SelectedBorder;
                kv.Value.FlatAppearance.MouseOverBackColor = active ? _theme.SelectedBg : _theme.ButtonHoverBg;
                kv.Value.FlatAppearance.MouseDownBackColor = _theme.ButtonDownBg;
            }
        }

        public void SelectColor(string hex)
        {
            Canvas.SetColor(hex);
            RefreshColorStyles();
        }

        private void RefreshColorStyles()
        {
            foreach (var kv in _colorButtons)
            {
                bool active = kv.Key.Equals(Canvas.CurrentColorHex, StringComparison.OrdinalIgnoreCase);
                Color swatch = kv.Value.BackColor;
                kv.Value.Text = active ? "✓" : "";
                kv.Value.ForeColor = ThemeManager.IsLightColor(swatch) ? Color.FromArgb(17, 24, 39) : Color.White;
                kv.Value.FlatAppearance.BorderSize = active ? 2 : 1;
                kv.Value.FlatAppearance.BorderColor = active ? _theme.SelectedBorder : _theme.Divider;
            }
        }

        private void PerformUndo()
        {
            if (Canvas.HasImage && Canvas.UndoStack.CanUndo) Canvas.UndoStack.Undo();
        }

        private void PerformRedo()
        {
            if (Canvas.HasImage && Canvas.UndoStack.CanRedo) Canvas.UndoStack.Redo();
        }

        private void OpenImageDialog()
        {
            using (var dlg = new OpenFileDialog { Filter = "Images|*.png;*.jpg;*.jpeg;*.bmp;*.gif" })
            {
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    try
                    {
                        using (var bmp = new Bitmap(dlg.FileName))
                        {
                            Canvas.LoadImage(bmp, false);
                        }
                        ShowToast("Opened " + Path.GetFileName(dlg.FileName));
                    }
                    catch (Exception ex)
                    {
                        ShowToast("Open failed: " + ex.Message);
                    }
                }
            }
        }

        private void CopyToClipboard()
        {
            if (!Canvas.HasImage) return;
            bool ok;
            using (var img = Canvas.ExportImage())
            {
                ok = ClipboardHelper.CopyImage(img);
            }
            ShowToast(ok ? "Copied to clipboard — ready to Ctrl+V anywhere!" : "Clipboard busy — please try again.");
        }

        private void CopyAndSave()
        {
            if (!Canvas.HasImage) return;
            try
            {
                string dir = AppConfig.EnsureSaveDir();
                string file = Path.Combine(dir, AppConfig.MakeFilename(dir));
                using (var img = Canvas.ExportImage())
                {
                    ClipboardHelper.CopyImage(img);
                    img.Save(file, ImageFormat.Png);
                }
                ShowToast("Copied + Saved: " + Path.GetFileName(file));
            }
            catch (Exception ex)
            {
                ShowToast("Save failed: " + ex.Message);
            }
        }

        private async Task GrabTextAsync()
        {
            if (!Canvas.HasImage) { ShowToast("Capture or open an image first."); return; }
            ShowToast("Scanning text offline…", 10000);
            Bitmap snapshot = Canvas.ExportImage();
            OcrResultData res;
            try
            {
                res = await SnipDogOcr.RecognizeAsync(snapshot);
            }
            finally
            {
                snapshot.Dispose();
            }

            if (!res.Success)
            {
                ShowToast("OCR error: " + res.ErrorMessage, 4000);
                return;
            }
            if (string.IsNullOrWhiteSpace(res.Text))
            {
                ShowToast("No readable text found (" + res.ElapsedMs + " ms).");
                return;
            }

            Clipboard.SetText(res.Text);
            ShowToast(string.Format("Copied {0} line(s) via offline OCR ({1} ms)!", res.LineCount, res.ElapsedMs), 3500);
        }

        private void OpenSettings()
        {
            using (var dlg = new SettingsForm(_settings) { Icon = Icon })
            {
                dlg.CheckUpdatesRequested += async repo =>
                {
                    if (CheckUpdateRequested == null) return "Updater not wired.";
                    var info = await CheckUpdateRequested(repo);
                    if (!string.IsNullOrEmpty(info.ErrorMessage)) return info.ErrorMessage;
                    if (info.UpdateAvailable)
                    {
                        SetAvailableUpdate(info);
                        return "Update available: " + info.TagName + " (click Update button in editor!)";
                    }
                    return "You are on the latest version (v" + AppConfig.Version + ").";
                };

                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    _settings = dlg.ResultSettings.Clone();
                    RefreshShortcutHints();
                    ApplyTheme(ThemeManager.Resolve(_settings.Theme));
                    if (SettingsChanged != null) SettingsChanged(_settings.Clone());
                    ShowToast("Settings saved!");
                }
            }
        }

        private void OnUpdateButtonClick()
        {
            if (_pendingUpdate == null) return;
            var res = MessageBox.Show(
                this,
                string.Format("Update SnipDog from v{0} to {1}?\n\nAsset: {2}\nSnipDog will download, swap in place, and restart.",
                    AppConfig.Version, _pendingUpdate.TagName, _pendingUpdate.AssetName ?? "release"),
                "SnipDog Auto-Update",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Information);
            if (res == DialogResult.Yes && ApplyUpdateRequested != null)
            {
                ApplyUpdateRequested(_pendingUpdate);
            }
        }

        public static bool MatchesShortcut(KeyEventArgs e, string configured)
        {
            if (string.IsNullOrWhiteSpace(configured)) return false;
            string[] parts = configured.Split('+');
            bool needCtrl = false, needAlt = false, needShift = false;
            string keyToken = null;
            foreach (var raw in parts)
            {
                string t = raw.Trim();
                if (t.Length == 0) continue;
                if (t.Equals("Ctrl", StringComparison.OrdinalIgnoreCase) || t.Equals("Control", StringComparison.OrdinalIgnoreCase)) needCtrl = true;
                else if (t.Equals("Alt", StringComparison.OrdinalIgnoreCase)) needAlt = true;
                else if (t.Equals("Shift", StringComparison.OrdinalIgnoreCase)) needShift = true;
                else if (t.Equals("Win", StringComparison.OrdinalIgnoreCase) || t.Equals("Meta", StringComparison.OrdinalIgnoreCase)) continue;
                else keyToken = t;
            }
            if (keyToken == null) return false;
            if (e.Control != needCtrl || e.Alt != needAlt || e.Shift != needShift) return false;

            Keys parsed;
            if (keyToken.Length == 1 && keyToken[0] >= '0' && keyToken[0] <= '9')
                parsed = Keys.D0 + (keyToken[0] - '0');
            else if (!Enum.TryParse(keyToken, true, out parsed))
                return false;

            return e.KeyCode == parsed;
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (Canvas.IsEditingText)
            {
                return base.ProcessCmdKey(ref msg, keyData);
            }
            if (Canvas.HasCropSelection)
            {
                if (keyData == Keys.Enter || keyData == Keys.Return)
                {
                    ApplyCropWithFeedback();
                    return true;
                }
                if (keyData == Keys.Escape)
                {
                    Canvas.ClearCropSelection();
                    return true;
                }
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (ActiveControl is TextBox || Canvas.IsEditingText) return;

            if (Canvas.HasCropSelection)
            {
                if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Return) { ApplyCropWithFeedback(); e.Handled = true; return; }
                if (e.KeyCode == Keys.Escape) { Canvas.ClearCropSelection(); e.Handled = true; return; }
            }

            if (MatchesShortcut(e, ShortcutText("grab_text"))) { var _ = GrabTextAsync(); e.Handled = true; return; }
            if (MatchesShortcut(e, ShortcutText("scroll_snip"))) { if (ScrollSnipRequested != null) ScrollSnipRequested(); e.Handled = true; return; }
            if (MatchesShortcut(e, ShortcutText("new_snip"))) { if (NewSnipRequested != null) NewSnipRequested(); e.Handled = true; return; }
            if (MatchesShortcut(e, ShortcutText("open_image"))) { OpenImageDialog(); e.Handled = true; return; }
            if (MatchesShortcut(e, ShortcutText("copy"))) { CopyToClipboard(); e.Handled = true; return; }
            if (MatchesShortcut(e, ShortcutText("copy_save")) || (e.Control && e.KeyCode == Keys.Enter)) { CopyAndSave(); e.Handled = true; return; }
            if (MatchesShortcut(e, ShortcutText("undo"))) { PerformUndo(); e.Handled = true; return; }
            if (MatchesShortcut(e, ShortcutText("redo"))) { PerformRedo(); e.Handled = true; return; }
            if (e.Control && !e.Alt && e.KeyCode == Keys.D0) { Canvas.FitToWindow(); e.Handled = true; return; }

            if (MatchesShortcut(e, ShortcutText("tool_select"))) { SelectTool(SnipTool.Select); e.Handled = true; return; }
            if (MatchesShortcut(e, ShortcutText("tool_arrow"))) { SelectTool(SnipTool.Arrow); e.Handled = true; return; }
            if (MatchesShortcut(e, ShortcutText("tool_box"))) { SelectTool(SnipTool.Box); e.Handled = true; return; }
            if (MatchesShortcut(e, ShortcutText("tool_oval"))) { SelectTool(SnipTool.Oval); e.Handled = true; return; }
            if (MatchesShortcut(e, ShortcutText("tool_step"))) { SelectTool(SnipTool.Step); e.Handled = true; return; }
            if (MatchesShortcut(e, ShortcutText("tool_blur"))) { SelectTool(SnipTool.Blur); e.Handled = true; return; }
            if (MatchesShortcut(e, ShortcutText("tool_text"))) { SelectTool(SnipTool.Text); e.Handled = true; return; }
            if (MatchesShortcut(e, ShortcutText("tool_crop"))) { SelectTool(SnipTool.Crop); e.Handled = true; return; }

            if (!e.Control && !e.Alt && (e.KeyCode == Keys.Delete || e.KeyCode == Keys.Back))
            {
                Canvas.DeleteSelected();
                e.Handled = true;
                return;
            }
            base.OnKeyDown(e);
        }

        private void OnDragEnter(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
                e.Effect = DragDropEffects.Copy;
        }

        private void OnDragDrop(object sender, DragEventArgs e)
        {
            var files = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (files == null || files.Length == 0) return;
            try
            {
                using (var bmp = new Bitmap(files[0]))
                {
                    Canvas.LoadImage(bmp, false);
                }
                ShowToast("Opened " + Path.GetFileName(files[0]));
            }
            catch (Exception ex)
            {
                ShowToast("Could not open file: " + ex.Message);
            }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!_forceClose && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                Hide();
                Win32.TrimMemory();
                return;
            }
            base.OnFormClosing(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _toastTimer.Dispose();
                _toolTip.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
