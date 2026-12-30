using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace SnipDog.Tests
{
    internal static class TestRunner
    {
        private static int _passed;
        private static int _failed;
        private static readonly List<string> _failures = new List<string>();

        [STAThread]
        static int Main()
        {
            Console.WriteLine("=== SnipDog C# Rigorous Test Suite ===");
            var totalSw = Stopwatch.StartNew();

            // 1. Config & Hotkey tests
            Run("Config: Palette has 7 exact entries", TestPalette);
            Run("Config: Stroke/Step/Text/Blur size maps", TestSizeMaps);
            Run("Config: ParseHotkey valid Alt+Shift+S", () =>
            {
                var hk = AppConfig.ParseHotkey("Alt+Shift+S");
                Assert(hk.IsValid, "expected valid");
                Assert((hk.Modifiers & Win32.MOD_ALT) != 0, "expected MOD_ALT");
                Assert((hk.Modifiers & Win32.MOD_SHIFT) != 0, "expected MOD_SHIFT");
                Assert((hk.Modifiers & Win32.MOD_NOREPEAT) != 0, "expected MOD_NOREPEAT");
                Assert(hk.VirtualKey == (uint)'S', "expected VK 'S'");
            });
            Run("Config: ParseHotkey valid Ctrl+Alt+F9", () =>
            {
                var hk = AppConfig.ParseHotkey("Ctrl+Alt+F9");
                Assert(hk.IsValid, "expected valid");
                Assert(hk.VirtualKey == 0x78, "expected F9 (0x78)");
            });
            Run("Config: ParseHotkey valid Win+PrintScreen", () =>
            {
                var hk = AppConfig.ParseHotkey("Win+PrintScreen");
                Assert(hk.IsValid, "expected valid");
                Assert((hk.Modifiers & Win32.MOD_WIN) != 0, "expected MOD_WIN");
                Assert(hk.VirtualKey == Win32.VK_SNAPSHOT, "expected VK_SNAPSHOT");
            });
            Run("Config: ParseHotkey valid Ctrl+Shift+Space", () =>
            {
                var hk = AppConfig.ParseHotkey("Ctrl+Shift+Space");
                Assert(hk.IsValid && hk.VirtualKey == Win32.VK_SPACE, "expected VK_SPACE");
            });
            Run("Config: ParseHotkey rejects bare key 'A'", () => Assert(!AppConfig.ParseHotkey("A").IsValid, "should reject"));
            Run("Config: ParseHotkey rejects empty/null", () => Assert(!AppConfig.ParseHotkey("").IsValid && !AppConfig.ParseHotkey(null).IsValid, "should reject"));
            Run("Config: ParseHotkey rejects double non-mod 'Ctrl+A+B'", () => Assert(!AppConfig.ParseHotkey("Ctrl+A+B").IsValid, "should reject"));
            Run("Config: ParseHotkey rejects invalid F25", () => Assert(!AppConfig.ParseHotkey("Ctrl+F25").IsValid, "should reject"));
            Run("Config: SettingsStore round-trip persistence", TestSettingsRoundTrip);
            Run("Config: SettingsStore auto-migrates legacy private repo placson07/snipdog", TestSettingsLegacyRepoMigration);
            Run("Config: SettingsStore corrupt JSON falls back to defaults", TestSettingsCorruptFallback);
            Run("Config: MakeFilename collision-safe naming", TestMakeFilenameCollisions);

            // 2. SingleInstanceGuard tests
            Run("SingleInstance: Acquire, reject duplicate, release, re-acquire", TestSingleInstanceMutex);

            // 3. Geometry tests
            Run("Geometry: SnapArrowEnd snaps to all 8 compass angles", TestSnapArrowAngles);
            Run("Geometry: ConstrainSquare works in all 4 quadrants", TestConstrainSquareQuadrants);
            Run("Geometry: DistanceToSegment projection accuracy", () =>
            {
                float d = GeometryHelper.DistanceToSegment(new PointF(50, 10), new PointF(0, 0), new PointF(100, 0));
                Assert(Math.Abs(d - 10f) < 0.01f, "expected 10, got " + d);
            });

            // 4. Annotation items, Canvas & Export tests
            Run("Canvas: LoadImage exact dimensions and export", TestCanvasLoadAndExport);
            Run("Canvas: ArrowItem renders red pixels on shaft + handle hit-test", TestArrowDrawAndHitTest);
            Run("Canvas: RectItem & EllipseItem draw and corner resize hit-test", TestRectAndEllipseItems);
            Run("Canvas: StepBadgeItem auto-increments and resets on load", TestStepBadgeIncrement);
            Run("Canvas: TextItem renders pill backdrop and updates style", TestTextItemDrawAndStyle);
            Run("FastBlur: Modifies checkerboard inside ONLY, preserves outside byte-for-byte", TestFastBlurInsideOnly);
            Run("FastBlur: Performance benchmark (400x300 < 25ms)", TestFastBlurPerformance);
            Run("UndoStack: Push, Undo, Redo, branch truncation", TestUndoStackLifecycle);
            Run("Canvas: Crop flattens cleanly and Undo restores full image + items", TestCropAndUndo);
            Run("Canvas: StyleChangeCommand updates color/stroke and undoes cleanly", TestStyleChangeUndo);
            Run("Canvas: DeleteSelected and Undo restores item", TestDeleteAndUndo);
            Run("Canvas: MoveItemCommand translates and undoes cleanly", TestMoveUndo);
            Run("Canvas: ModifyArrowCommand rotates endpoints and undoes", TestModifyArrowUndo);
            Run("Canvas: ModifyRectCommand resizes and invalidates blur cache", TestModifyRectUndo);
            Run("Canvas: ScrollBy auto-zooms tall image and clamps vertical scroll", TestCanvasScrollTallImage);
            Run("Canvas: SetZoom(1.0f) and FitToWindow() update Zoom accurately", TestCanvasSetZoomAndFit);
            Run("Canvas: ClampToImage keeps coordinates strictly inside image bounds", TestCanvasClampToImage);
            Run("Canvas: Text tool stays open on click, accepts shortcut letters, commits on Enter", TestCanvasTextToolInteraction);
            Run("Editor: Crop bar appears, Enter applies crop, Undo restores full image", TestEditorCropWorkflow);
            Run("Editor: Hover descriptions survive editing via ToolTip and live status bar", TestEditorHoverTips);
            Run("Editor: Minimized-mode ShowImage creates real TextBox and CropBar handles after restore", TestMinimizedModeHandles);

            // 5. ScrollStitcher tests
            Run("Scroll: Single frame passthrough", TestScrollSingleFrame);
            Run("Scroll: Seamless multi-frame stitch with exact pixel height", TestScrollBasicStitch);
            Run("Scroll: Preserves sticky top header and bottom footer ONCE", TestScrollStickyHeaderFooter);
            Run("Scroll: Ignores moving right-edge scrollbar", TestScrollScrollbarImmunity);
            Run("Scroll: Drops duplicate trailing frames at bottom of page", TestScrollDropsDuplicateTail);
            Run("Scroll: Uniform blank band does not falsely match", TestScrollBlankBandSafety);
            Run("Scroll: HitTestWindowRect selects topmost matching window", TestScrollHitTestWindowRect);
            Run("Win32: FindVisibleWindowRects returns valid non-empty rects", TestFindVisibleWindowRects);

            // 6. Offline Windows OCR & PII Auto-Redact tests
            Run("PiiDetector: Detects Email, API Key, JWT, Phone, Card, IPv4", TestPiiDetectorPatterns);
            Run("PiiDetector: Detects multi-word spaced phone number", TestPiiDetectorSpacedPhone);
            Run("OCR: Offline Windows OCR recognizes rendered text", TestOfflineOcr);

            // 7. GitHub Auto-Updater tests
            Run("Updater: SemVer comparisons (v-prefix, minor, major, pre-release)", TestUpdaterSemVer);
            Run("Updater: ParseReleaseJson prefers SnipDog.exe over zip", TestUpdaterParsePrefersExe);
            Run("Updater: ParseReleaseJson falls back to zip when no exe", TestUpdaterParseFallbackZip);
            Run("Updater: ParseReleaseJson handles empty/invalid JSON gracefully", TestUpdaterParseInvalid);
            Run("Updater: CheckForUpdateAsync mock HTTP detects newer release", TestUpdaterMockHttpNewer);
            Run("Updater: CheckForUpdateAsync skips draft/prerelease", TestUpdaterMockHttpSkipsPrerelease);
            Run("Updater: IsValidPeHeader accepts MZ and rejects junk bytes", TestUpdaterPeHeaderValidation);
            Run("Updater: BuildApplyScript includes PID wait, backup, rollback, relaunch", TestUpdaterApplyScript);

            // 8. IconFactory, Clipboard, Theme, Settings Layout & Read-Only tests
            Run("Theme: Resolve returns Light and Dark palettes with distinct colors", TestThemePalettes);
            Run("Editor: MatchesShortcut honors custom rebound shortcuts", TestMatchesShortcut);
            Run("ClipboardHelper: DataObject includes both Bitmap and PNG formats", TestClipboardDataObject);
            Run("SettingsForm: No clipped buttons or overflowing controls", TestSettingsFormLayout);
            Run("ReadOnly: Blocks delete, crop, and auto-redact while allowing export", TestReadOnlyMode);
            Run("IconFactory: Generates crisp 32px tray icon", () =>
            {
                using (var icon = IconFactory.BuildTrayIcon(32))
                {
                    Assert(icon != null && icon.Width == 32 && icon.Height == 32, "expected 32x32 icon");
                }
            });
            Run("IconFactory: Option C renders white badge and red collar", TestOptionCIconColors);
            Run("IconFactory: Update badge draws red dot in top-right corner", TestUpdateBadgeIcon);

            // 9. Save Folder, Color Picker & Silent MP4 Video tests
            Run("SaveFolder: ResolveSaveDir default and custom + SettingsStore round-trip", TestSaveFolderPersistence);
            Run("SaveFolder: EnsureSaveDirWithFallback handles invalid path", TestSaveFolderFallback);
            Run("SaveFolder: MakeVideoFilename collision-safe .mp4 naming", TestMakeVideoFilenameCollisions);
            Run("ColorPicker: FormatHex, FormatRgb, SamplePixel clamping, Loupe edge flip", TestColorPickerHelpers);
            Run("Video: NormalizeEvenSize and ComputeRecommendedBitrate", TestVideoMathHelpers);
            Run("Video: Media Foundation encodes valid 15-frame H.264 MP4 with ftyp header", TestMp4WriterEndToEnd);
            Run("Video: VideoTrimmer trims 2.0s MP4 down to ~1.0s keeping original safe", TestVideoTrimmerEndToEnd);
            Run("Editor: Color Picker lives inside Row 2 Color options and ApplyPickedColor shows custom swatch", TestColorPickerInsideStyleRow);
            Run("VideoPreviewForm: Opens cleanly with MP4 metadata and disposes without error", TestVideoPreviewFormLifecycle);
            Run("HotkeyWindow: Reports failed invalid hotkey labels individually", TestHotkeyFailureReporting);
            Run("FilenameFormat: Tokens, sanitization, PNG/MP4, and SettingsStore round-trip", TestFilenameFormat);
            Run("Highlight: Translucent alpha blending and OpacityChangeCommand undo/redo", TestHighlightItemAndOpacity);
            Run("Editor: Contextual style swaps Size <-> Opacity when switching to Highlight", TestContextualOpacitySwap);
            Run("StyleChangeCommand: Recoloring Text and Step preserves large sizes + Undo", TestRecolorPreservesTextAndStepSize);
            Run("Editor: Pending crop disables Copy/Save/GrabText and Color slot never shifts", TestCropLocksOutputAndZeroColorShift);
            Run("Editor: Initial load disables all annotation tools and style until image loads", TestInitialLoadDisablesEditTools);

            totalSw.Stop();
            Console.WriteLine();
            Console.WriteLine(string.Format("Results: {0} passed, {1} failed  ({2} ms)", _passed, _failed, totalSw.ElapsedMilliseconds));
            if (_failed > 0)
            {
                Console.WriteLine("Failures:");
                foreach (var f in _failures) Console.WriteLine("  - " + f);
                return 1;
            }
            return 0;
        }

        private static void Run(string name, Action test)
        {
            try
            {
                test();
                _passed++;
                Console.WriteLine("  [PASS] " + name);
            }
            catch (Exception ex)
            {
                _failed++;
                string msg = name + " => " + ex.Message;
                _failures.Add(msg);
                Console.WriteLine("  [FAIL] " + msg);
            }
        }

        private static void Assert(bool cond, string msg)
        {
            if (!cond) throw new Exception(msg);
        }

        private static Bitmap MakeSampleImage(int w = 400, int h = 300)
        {
            var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(ColorTranslator.FromHtml("#F8FAFC"));
                for (int y = 40; y < 160; y += 10)
                {
                    for (int x = 40; x < 200; x += 10)
                    {
                        var brush = ((x / 10) + (y / 10)) % 2 == 0 ? Brushes.Black : Brushes.White;
                        g.FillRectangle(brush, x, y, 10, 10);
                    }
                }
                using (var blue = new SolidBrush(ColorTranslator.FromHtml("#1E88E5")))
                {
                    g.FillRectangle(blue, 300, 200, 60, 60);
                }
            }
            return bmp;
        }

        private static void TestPalette()
        {
            Assert(AppConfig.Palette.Length == 7, "expected 7 colors");
            Assert(AppConfig.Palette[0].Hex == "#E53935", "expected Red first");
        }

        private static void TestSizeMaps()
        {
            Assert(AppConfig.StrokeSizes["S"] == 2 && AppConfig.StrokeSizes["M"] == 5 && AppConfig.StrokeSizes["L"] == 9, "stroke mismatch");
            Assert(AppConfig.StepRadii["S"] == 13 && AppConfig.StepRadii["L"] == 22, "step radius mismatch");
            Assert(AppConfig.TextSizes["M"] == 20, "text size mismatch");
            Assert(AppConfig.BlurStrengths["M"] == 14, "blur strength mismatch");
        }

        private static void TestSettingsRoundTrip()
        {
            string tmp = Path.Combine(Path.GetTempPath(), "snipdog_test_" + Guid.NewGuid().ToString("N") + ".json");
            try
            {
                var store = new SettingsStore(tmp);
                var s = store.Load();
                Assert(s.AfterSnipAction == "minimized", "AfterSnipAction should default to minimized");
                Assert(s.Theme == "system", "Theme should default to system");
                s.Shortcuts["global_capture"] = "Ctrl+Alt+X";
                s.UpdateRepo = "org/custom-repo";
                s.AutoCheckUpdates = false;
                s.AfterSnipAction = "tray";
                s.Theme = "light";
                s.LastUpdateCheckUtc = "2026-12-29T00:00:00Z";
                store.Save(s);

                var loaded = store.Load();
                Assert(loaded.Shortcuts["global_capture"] == "Ctrl+Alt+X", "shortcut did not persist");
                Assert(loaded.UpdateRepo == "org/custom-repo", "repo did not persist");
                Assert(!loaded.AutoCheckUpdates, "autoCheck did not persist");
                Assert(loaded.AfterSnipAction == "tray", "AfterSnipAction did not persist");
                Assert(loaded.Theme == "light", "Theme did not persist");
                Assert(loaded.LastUpdateCheckUtc == "2026-12-29T00:00:00Z", "lastCheck did not persist");
            }
            finally
            {
                if (File.Exists(tmp)) File.Delete(tmp);
            }
        }

        private static void TestSettingsLegacyRepoMigration()
        {
            string tmp = Path.Combine(Path.GetTempPath(), "snipdog_legacy_" + Guid.NewGuid().ToString("N") + ".json");
            try
            {
                File.WriteAllText(tmp, "{\"update_repo\":\"placson07/snipdog-releases\",\"auto_check_updates\":true}");
                var loaded = new SettingsStore(tmp).Load();
                Assert(AppConfig.DefaultUpdateRepo == "placson07/snipdog", "expected DefaultUpdateRepo to be placson07/snipdog, got " + AppConfig.DefaultUpdateRepo);
                Assert(loaded.UpdateRepo == "placson07/snipdog", "expected auto-migration to placson07/snipdog, got " + loaded.UpdateRepo);
            }
            finally
            {
                if (File.Exists(tmp)) File.Delete(tmp);
            }
        }

        private static void TestSettingsCorruptFallback()
        {
            string tmp = Path.Combine(Path.GetTempPath(), "snipdog_corrupt_" + Guid.NewGuid().ToString("N") + ".json");
            try
            {
                File.WriteAllText(tmp, "{not valid json!!!");
                var loaded = new SettingsStore(tmp).Load();
                Assert(loaded.Shortcuts["global_capture"] == "Alt+Shift+S", "should fall back to defaults");
            }
            finally
            {
                if (File.Exists(tmp)) File.Delete(tmp);
            }
        }

        private static void TestMakeFilenameCollisions()
        {
            string dir = Path.Combine(Path.GetTempPath(), "snipdog_fn_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                var dt = new DateTime(2026, 12, 29, 16, 45, 0);
                string f1 = AppConfig.MakeFilename(dir, dt);
                Assert(f1 == "SnipDog_20261229_164500.png", "unexpected f1: " + f1);
                File.WriteAllText(Path.Combine(dir, f1), "x");

                string f2 = AppConfig.MakeFilename(dir, dt);
                Assert(f2 == "SnipDog_20261229_164500_2.png", "unexpected f2: " + f2);
                File.WriteAllText(Path.Combine(dir, f2), "x");

                string f3 = AppConfig.MakeFilename(dir, dt);
                Assert(f3 == "SnipDog_20261229_164500_3.png", "unexpected f3: " + f3);
            }
            finally
            {
                Directory.Delete(dir, true);
            }
        }

        private static void TestSingleInstanceMutex()
        {
            string name = "Local\\SnipDog_TestMutex_" + Guid.NewGuid().ToString("N");
            using (var g1 = new SingleInstanceGuard(name))
            using (var g2 = new SingleInstanceGuard(name))
            {
                Assert(g1.Acquire(), "first acquire should succeed");
                Assert(!g2.Acquire(), "second acquire should fail");
                g1.Release();
                Assert(g2.Acquire(), "acquire after release should succeed");
                g2.Release();
            }
        }

        private static void TestSnapArrowAngles()
        {
            var start = new PointF(100, 100);
            for (int deg = 0; deg < 360; deg += 45)
            {
                double rad = (deg + 10) * Math.PI / 180.0;
                var end = new PointF(100 + (float)(Math.Cos(rad) * 80), 100 + (float)(Math.Sin(rad) * 80));
                var snapped = GeometryHelper.SnapArrowEnd(start, end);
                double actualDeg = Math.Atan2(snapped.Y - start.Y, snapped.X - start.X) * 180.0 / Math.PI;
                double norm = (actualDeg + 360.0) % 360.0;
                double diff = Math.Abs(norm - deg);
                if (diff > 180) diff = 360 - diff;
                Assert(diff < 0.5, "angle snap failed for " + deg + ", got " + norm);
            }
        }

        private static void TestConstrainSquareQuadrants()
        {
            var o = new PointF(100, 100);
            var q1 = GeometryHelper.ConstrainSquare(o, new PointF(160, 130));
            var q2 = GeometryHelper.ConstrainSquare(o, new PointF(40, 130));
            var q3 = GeometryHelper.ConstrainSquare(o, new PointF(40, 70));
            var q4 = GeometryHelper.ConstrainSquare(o, new PointF(160, 70));
            Assert(Math.Abs(q1.Width - 60) < 0.01 && Math.Abs(q1.Height - 60) < 0.01, "Q1 failed");
            Assert(Math.Abs(q2.Width - 60) < 0.01 && Math.Abs(q2.Height - 60) < 0.01 && Math.Abs(q2.Left - 40) < 0.01, "Q2 failed");
            Assert(Math.Abs(q3.Width - 60) < 0.01 && Math.Abs(q3.Top - 40) < 0.01, "Q3 failed");
            Assert(Math.Abs(q4.Width - 60) < 0.01 && Math.Abs(q4.Top - 40) < 0.01, "Q4 failed");
        }

        private static void TestCanvasLoadAndExport()
        {
            using (var canvas = new SnipCanvas())
            using (var img = MakeSampleImage(420, 280))
            {
                canvas.LoadImage(img, false);
                Assert(canvas.HasImage, "expected HasImage");
                Assert(canvas.ImageSize.Width == 420 && canvas.ImageSize.Height == 280, "size mismatch");
                using (var exp = canvas.ExportImage())
                {
                    Assert(exp.Width == 420 && exp.Height == 280, "export size mismatch");
                }
            }
        }

        private static void TestArrowDrawAndHitTest()
        {
            using (var canvas = new SnipCanvas())
            using (var img = MakeSampleImage())
            {
                canvas.LoadImage(img, false);
                var arrow = new ArrowItem(new PointF(20, 20), new PointF(180, 180), "#E53935", 5);
                canvas.UndoStack.Push(new AddItemCommand(canvas.Items, arrow));

                Assert(arrow.HitTestHandle(new PointF(20, 20), 12f) == "start", "start handle hit failed");
                Assert(arrow.HitTestHandle(new PointF(180, 180), 12f) == "end", "end handle hit failed");
                Assert(arrow.HitTest(new PointF(100, 100), 12f), "body hit failed");

                using (var exp = canvas.ExportImage())
                {
                    var px = exp.GetPixel(100, 100);
                    Assert(px.R > 180 && px.G < 100, "expected red shaft pixel, got " + px);
                }
            }
        }

        private static void TestRectAndEllipseItems()
        {
            using (var canvas = new SnipCanvas())
            using (var img = MakeSampleImage())
            {
                canvas.LoadImage(img, false);
                var rect = new RectItem(new RectangleF(210, 30, 120, 80), "#2E7D32", 4);
                var oval = new EllipseItem(new RectangleF(40, 200, 100, 70), "#1E88E5", 4);
                canvas.UndoStack.Push(new AddItemCommand(canvas.Items, rect));
                canvas.UndoStack.Push(new AddItemCommand(canvas.Items, oval));

                Assert(rect.HitTestHandle(new PointF(210, 30), 12f) == "tl", "rect tl handle failed");
                Assert(rect.HitTestHandle(new PointF(330, 110), 12f) == "br", "rect br handle failed");
                Assert(oval.HitTest(new PointF(90, 200), 12f), "oval top hit failed");

                using (var exp = canvas.ExportImage())
                {
                    var px = exp.GetPixel(260, 30);
                    Assert(px.G > 100 && px.R < 90, "expected green rect edge, got " + px);
                }
            }
        }

        private static void TestStepBadgeIncrement()
        {
            using (var canvas = new SnipCanvas())
            using (var img = MakeSampleImage())
            {
                canvas.LoadImage(img, false);
                Assert(canvas.StepCounter == 1, "expected step 1");
                canvas.ResetStepCounter(4);
                Assert(canvas.StepCounter == 4, "expected step 4");
                canvas.LoadImage(img, false);
                Assert(canvas.StepCounter == 1, "expected reset to 1 on load");
            }
        }

        private static void TestTextItemDrawAndStyle()
        {
            using (var canvas = new SnipCanvas())
            using (var img = MakeSampleImage())
            {
                canvas.LoadImage(img, false);
                var ti = new TextItem(new PointF(200, 220), "BUG #42", "#E53935", 20);
                canvas.UndoStack.Push(new AddItemCommand(canvas.Items, ti));
                var bounds = ti.GetBounds();
                Assert(bounds.Width > 50 && bounds.Height > 20, "bad text bounds");
                ti.ApplyStyle("#1E88E5", 9);
                Assert(ti.ColorHex == "#1E88E5" && ti.FontSize == AppConfig.TextSizes["L"], "style update failed");
                using (var exp = canvas.ExportImage())
                {
                    Assert(exp.Width == 400, "export failed");
                }
            }
        }

        private static void TestFastBlurInsideOnly()
        {
            using (var canvas = new SnipCanvas())
            using (var orig = MakeSampleImage())
            {
                canvas.LoadImage(orig, false);
                var blur = new BlurItem(new RectangleF(40, 40, 160, 120), () => canvas.BaseImage, 14);
                canvas.UndoStack.Push(new AddItemCommand(canvas.Items, blur));

                using (var exp = canvas.ExportImage())
                {
                    int changedInside = 0;
                    for (int y = 55; y < 145; y += 5)
                    {
                        for (int x = 55; x < 185; x += 5)
                        {
                            if (exp.GetPixel(x, y).ToArgb() != orig.GetPixel(x, y).ToArgb())
                                changedInside++;
                        }
                    }
                    Assert(changedInside > 50, "expected blur to heavily modify checkerboard, changed=" + changedInside);

                    // Outside blur box must remain byte-for-byte identical
                    Assert(exp.GetPixel(320, 220).ToArgb() == orig.GetPixel(320, 220).ToArgb(), "outside blue marker was altered!");
                    Assert(exp.GetPixel(10, 10).ToArgb() == orig.GetPixel(10, 10).ToArgb(), "outside corner was altered!");
                }
            }
        }

        private static void TestFastBlurPerformance()
        {
            using (var orig = MakeSampleImage(400, 300))
            {
                // Warmup JIT
                using (var w = FastBlur.Apply(orig, new Rectangle(0, 0, 400, 300), 14)) { }
                var sw = Stopwatch.StartNew();
                using (var res = FastBlur.Apply(orig, new Rectangle(0, 0, 400, 300), 14))
                {
                    sw.Stop();
                    Assert(res != null && res.Width == 400, "blur failed");
                    Assert(sw.ElapsedMilliseconds < 25, "blur too slow: " + sw.ElapsedMilliseconds + "ms");
                }
            }
        }

        private static void TestUndoStackLifecycle()
        {
            var stack = new UndoStack();
            var list = new List<AnnotationItem>();
            var a = new ArrowItem(new PointF(0, 0), new PointF(50, 50));
            var b = new RectItem(new RectangleF(10, 10, 50, 50));
            var c = new EllipseItem(new RectangleF(20, 20, 50, 50));
            stack.Push(new AddItemCommand(list, a));
            stack.Push(new AddItemCommand(list, b));
            Assert(list.Count == 2 && stack.CanUndo && !stack.CanRedo, "after 2 pushes");
            stack.Undo();
            Assert(list.Count == 1 && stack.CanRedo, "after undo");
            stack.Redo();
            Assert(list.Count == 2 && !stack.CanRedo, "after redo");
            stack.Undo();
            stack.Push(new AddItemCommand(list, c));
            Assert(list.Count == 2 && !stack.CanRedo, "new branch should truncate redo");
        }

        private static void TestCropAndUndo()
        {
            using (var canvas = new SnipCanvas())
            using (var img = MakeSampleImage(400, 300))
            {
                canvas.LoadImage(img, false);
                var arrow = new ArrowItem(new PointF(10, 10), new PointF(90, 90));
                canvas.UndoStack.Push(new AddItemCommand(canvas.Items, arrow));

                var oldBase = canvas.BaseImage.Clone(new Rectangle(0, 0, 400, 300), PixelFormat.Format32bppArgb);
                var cropRect = new Rectangle(50, 40, 200, 150);
                var newBase = canvas.ExportImage().Clone(cropRect, PixelFormat.Format32bppArgb);
                var oldItems = new List<AnnotationItem>(canvas.Items);
                canvas.UndoStack.Push(new CropCommand(canvas, cropRect, oldBase, newBase, oldItems));

                Assert(canvas.ImageSize.Width == 200 && canvas.ImageSize.Height == 150, "cropped size wrong");
                Assert(canvas.Items.Count == 0, "items should be flattened on crop");

                canvas.UndoStack.Undo();
                Assert(canvas.ImageSize.Width == 400 && canvas.ImageSize.Height == 300, "undo crop size wrong");
                Assert(canvas.Items.Count == 1, "undo crop should restore items");
            }
        }

        private static void TestStyleChangeUndo()
        {
            var arrow = new ArrowItem(new PointF(0, 0), new PointF(50, 50), "#E53935", 5);
            var stack = new UndoStack();
            stack.Push(new StyleChangeCommand(arrow, "#1E88E5", 9));
            Assert(arrow.ColorHex == "#1E88E5" && arrow.StrokeWidth == 9, "style not applied");
            stack.Undo();
            Assert(arrow.ColorHex == "#E53935" && arrow.StrokeWidth == 5, "style not undone");
        }

        private static void TestDeleteAndUndo()
        {
            var list = new List<AnnotationItem>();
            var r = new RectItem(new RectangleF(10, 10, 50, 50)) { Selected = true };
            var stack = new UndoStack();
            stack.Push(new AddItemCommand(list, r));
            stack.Push(new RemoveItemsCommand(list, new[] { r }));
            Assert(list.Count == 0, "should be removed");
            stack.Undo();
            Assert(list.Count == 1, "should be restored");
        }

        private static void TestMoveUndo()
        {
            var r = new RectItem(new RectangleF(10, 20, 50, 50));
            var stack = new UndoStack();
            stack.Push(new MoveItemCommand(r, 30, -5));
            Assert(Math.Abs(r.Rect.X - 40) < 0.01 && Math.Abs(r.Rect.Y - 15) < 0.01, "move failed");
            stack.Undo();
            Assert(Math.Abs(r.Rect.X - 10) < 0.01 && Math.Abs(r.Rect.Y - 20) < 0.01, "move undo failed");
        }

        private static void TestModifyArrowUndo()
        {
            var a = new ArrowItem(new PointF(0, 0), new PointF(50, 50));
            var stack = new UndoStack();
            stack.Push(new ModifyArrowCommand(a, a.Start, a.End, new PointF(10, 10), new PointF(90, 20)));
            Assert(a.End.X == 90, "arrow modify failed");
            stack.Undo();
            Assert(a.End.X == 50, "arrow modify undo failed");
        }

        private static void TestModifyRectUndo()
        {
            using (var orig = MakeSampleImage())
            {
                var b = new BlurItem(new RectangleF(40, 40, 80, 80), () => orig, 10);
                var stack = new UndoStack();
                stack.Push(new ModifyRectCommand(b, b.Rect, new RectangleF(40, 40, 120, 100)));
                Assert(b.Rect.Width == 120, "rect modify failed");
                stack.Undo();
                Assert(b.Rect.Width == 80, "rect modify undo failed");
            }
        }

        private static Bitmap MakeLongDoc(int width, int totalH)
        {
            var doc = new Bitmap(width, totalH, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(doc))
            {
                g.Clear(Color.White);
                using (var font = new Font("Consolas", 14f, FontStyle.Bold))
                {
                    for (int y = 0; y < totalH; y += 28)
                    {
                        var rowColor = Color.FromArgb((y * 13) % 200 + 20, (y * 7) % 180 + 30, (y * 29) % 180 + 30);
                        using (var br = new SolidBrush(rowColor))
                        {
                            g.FillRectangle(br, 24, y + 4, 30, 18);
                        }
                        g.DrawString(string.Format("ROW {0:000} :: SnipDog Scroll Test Data #{1}", y / 28, y * 3), font, Brushes.Black, 64, y + 3);
                    }
                }
            }
            return doc;
        }

        private static Bitmap CropFrame(Bitmap doc, int y, int h, int headerH = 0, int footerH = 0, int scrollbarThumbY = -1)
        {
            var frame = new Bitmap(doc.Width, h, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(frame))
            {
                g.DrawImage(doc, new Rectangle(0, 0, doc.Width, h), new Rectangle(0, y, doc.Width, h), GraphicsUnit.Pixel);
                if (headerH > 0)
                {
                    using (var hb = new SolidBrush(ColorTranslator.FromHtml("#1E293B")))
                        g.FillRectangle(hb, 0, 0, doc.Width, headerH);
                    using (var font = new Font("Segoe UI", 12f, FontStyle.Bold))
                        g.DrawString("STICKY HEADER BAR", font, Brushes.White, 16, 8);
                }
                if (footerH > 0)
                {
                    using (var fb = new SolidBrush(ColorTranslator.FromHtml("#334155")))
                        g.FillRectangle(fb, 0, h - footerH, doc.Width, footerH);
                    using (var font = new Font("Segoe UI", 10f, FontStyle.Bold))
                        g.DrawString("STICKY FOOTER", font, Brushes.White, 16, h - footerH + 6);
                }
                if (scrollbarThumbY >= 0)
                {
                    g.FillRectangle(Brushes.LightGray, doc.Width - 14, 0, 14, h);
                    g.FillRectangle(Brushes.DimGray, doc.Width - 12, scrollbarThumbY, 10, 40);
                }
            }
            return frame;
        }

        private static void TestScrollSingleFrame()
        {
            using (var doc = MakeLongDoc(360, 260))
            using (var f0 = CropFrame(doc, 0, 260))
            using (var stitched = ScrollStitcher.StitchFrames(new[] { f0 }))
            {
                Assert(stitched != null && stitched.Width == 360 && stitched.Height == 260, "single frame mismatch");
            }
        }

        private static void TestScrollBasicStitch()
        {
            using (var doc = MakeLongDoc(360, 560))
            using (var f0 = CropFrame(doc, 0, 240))
            using (var f1 = CropFrame(doc, 100, 240))
            using (var f2 = CropFrame(doc, 200, 240))
            using (var stitched = ScrollStitcher.StitchFrames(new[] { f0, f1, f2 }))
            {
                Assert(stitched != null, "stitched null");
                Assert(stitched.Width == 360, "width mismatch");
                Assert(Math.Abs(stitched.Height - 440) <= 2, "expected height ~440, got " + stitched.Height);
            }
        }

        private static void TestScrollStickyHeaderFooter()
        {
            using (var doc = MakeLongDoc(380, 620))
            using (var f0 = CropFrame(doc, 0, 280, headerH: 36, footerH: 28))
            using (var f1 = CropFrame(doc, 90, 280, headerH: 36, footerH: 28))
            using (var f2 = CropFrame(doc, 180, 280, headerH: 36, footerH: 28))
            using (var stitched = ScrollStitcher.StitchFrames(new[] { f0, f1, f2 }))
            {
                Assert(stitched != null, "stitched null");
                Assert(Math.Abs(stitched.Height - 460) <= 3, "expected height ~460 (sticky once), got " + stitched.Height);
            }
        }

        private static void TestScrollScrollbarImmunity()
        {
            using (var doc = MakeLongDoc(400, 560))
            using (var f0 = CropFrame(doc, 0, 240, scrollbarThumbY: 10))
            using (var f1 = CropFrame(doc, 80, 240, scrollbarThumbY: 70))
            using (var f2 = CropFrame(doc, 160, 240, scrollbarThumbY: 140))
            using (var stitched = ScrollStitcher.StitchFrames(new[] { f0, f1, f2 }))
            {
                Assert(stitched != null && Math.Abs(stitched.Height - 400) <= 2, "expected ~400, got " + (stitched != null ? stitched.Height : -1));
            }
        }

        private static void TestScrollDropsDuplicateTail()
        {
            using (var doc = MakeLongDoc(360, 480))
            using (var f0 = CropFrame(doc, 0, 240))
            using (var f1 = CropFrame(doc, 100, 240))
            using (var f2 = CropFrame(doc, 100, 240))
            using (var f3 = CropFrame(doc, 100, 240))
            using (var stitched = ScrollStitcher.StitchFrames(new[] { f0, f1, f2, f3 }))
            {
                Assert(stitched != null && Math.Abs(stitched.Height - 340) <= 2, "expected ~340, got " + (stitched != null ? stitched.Height : -1));
            }
        }

        private static void TestScrollBlankBandSafety()
        {
            using (var blank1 = new Bitmap(300, 240, PixelFormat.Format32bppArgb))
            using (var blank2 = new Bitmap(300, 240, PixelFormat.Format32bppArgb))
            {
                using (var g = Graphics.FromImage(blank1)) g.Clear(Color.White);
                using (var g = Graphics.FromImage(blank2)) g.Clear(Color.White);
                using (var stitched = ScrollStitcher.StitchFrames(new[] { blank1, blank2 }))
                {
                    Assert(stitched != null && stitched.Height == 240, "uniform blank frames must not grow height");
                }
            }
        }

        private static void TestPiiDetectorPatterns()
        {
            Assert(PiiDetector.MatchCategory("jane.doe@example.com") == "Email", "email failed");
            Assert(PiiDetector.MatchCategory("sk-abc1234567890XYZ") == "API Key", "openai key failed");
            Assert(PiiDetector.MatchCategory("ghp_1234567890abcdef1234") == "API Key", "ghp token failed");
            Assert(PiiDetector.MatchCategory("eyJhbGciOiJIUzI1NiJ9.eyJzdWIiOiIxMjM0NTY3ODkwIn0") == "Bearer/JWT", "jwt failed");
            Assert(PiiDetector.MatchCategory("192.168.10.25") == "IPv4", "ipv4 failed");
            Assert(PiiDetector.MatchCategory("4111-1111-1111-1111") == "Card/SSN", "card failed");
            Assert(PiiDetector.MatchCategory("hello") == null, "false positive on hello");
        }

        private static void TestPiiDetectorSpacedPhone()
        {
            var words = new List<OcrWordBox>
            {
                new OcrWordBox { Text = "Call", Bounds = new RectangleF(10, 10, 30, 16) },
                new OcrWordBox { Text = "+63", Bounds = new RectangleF(46, 10, 28, 16) },
                new OcrWordBox { Text = "917", Bounds = new RectangleF(78, 10, 28, 16) },
                new OcrWordBox { Text = "555", Bounds = new RectangleF(110, 10, 28, 16) },
                new OcrWordBox { Text = "1234", Bounds = new RectangleF(142, 10, 36, 16) },
            };
            var found = PiiDetector.FindSensitiveRegions(words);
            Assert(found.Count >= 1 && found[0].Category == "Phone", "expected spaced phone detection");
        }

        private static void TestOfflineOcr()
        {
            string lang;
            if (!SnipDogOcr.IsEngineAvailable(out lang))
            {
                Console.WriteLine("    (skipped OCR assertion: " + lang + ")");
                return;
            }

            using (var bmp = new Bitmap(600, 140, PixelFormat.Format32bppArgb))
            {
                using (var g = Graphics.FromImage(bmp))
                {
                    g.Clear(Color.White);
                    using (var font = new Font("Segoe UI", 28f, FontStyle.Bold))
                    {
                        g.DrawString("SNIPDOG OCR TEST 2026", font, Brushes.Black, 24, 42);
                    }
                }
                var res = SnipDogOcr.RecognizeSync(bmp);
                Assert(res.Success, "OCR failed: " + res.ErrorMessage);
                string upper = res.Text.ToUpperInvariant();
                Assert(upper.Contains("SNIPDOG") && upper.Contains("2026"), "unexpected OCR text: '" + res.Text + "'");
                Assert(res.Words.Count >= 3, "expected word bounding boxes");
            }
        }

        private static void TestUpdaterSemVer()
        {
            Assert(GitHubUpdater.CompareSemVer("1.0.0", "1.0.1") < 0, "patch upgrade failed");
            Assert(GitHubUpdater.CompareSemVer("1.0.0", "v1.1.0") < 0, "minor v-prefix failed");
            Assert(GitHubUpdater.CompareSemVer("1.9.9", "2.0.0") < 0, "major upgrade failed");
            Assert(GitHubUpdater.CompareSemVer("v1.0.0", "1.0.0") == 0, "equal version failed");
            Assert(GitHubUpdater.CompareSemVer("2.0.0", "1.9.9") > 0, "downgrade check failed");
            Assert(GitHubUpdater.CompareSemVer("1.0.0-beta", "1.0.0") < 0, "prerelease check failed");
            Assert(GitHubUpdater.CompareSemVer("1.0.0", "not-a-ver") == 0, "invalid tag check failed");
        }

        private static void TestUpdaterParsePrefersExe()
        {
            string json = "{\"tag_name\":\"v1.2.3\",\"html_url\":\"https://github.com/a/b/releases/v1.2.3\",\"body\":\"Faster!\",\"draft\":false,\"prerelease\":false,\"assets\":["
                + "{\"name\":\"SnipDog-Portable.zip\",\"browser_download_url\":\"https://dl/SnipDog-Portable.zip\",\"size\":5000},"
                + "{\"name\":\"SnipDog.exe\",\"browser_download_url\":\"https://dl/SnipDog.exe\",\"size\":1200}]}";
            var info = GitHubUpdater.ParseReleaseJson(json);
            Assert(string.IsNullOrEmpty(info.ErrorMessage), "unexpected error: " + info.ErrorMessage);
            Assert(info.TagName == "v1.2.3", "tag mismatch");
            Assert(info.AssetName == "SnipDog.exe", "should prefer exe over zip");
            Assert(info.AssetSize == 1200, "size mismatch");
        }

        private static void TestUpdaterParseFallbackZip()
        {
            string json = "{\"tag_name\":\"v1.3.0\",\"assets\":[{\"name\":\"SnipDog-v1.3.0.zip\",\"browser_download_url\":\"https://dl/SnipDog.zip\",\"size\":9000}]}";
            var info = GitHubUpdater.ParseReleaseJson(json);
            Assert(info.AssetName == "SnipDog-v1.3.0.zip", "should fallback to zip");
        }

        private static void TestUpdaterParseInvalid()
        {
            Assert(!string.IsNullOrEmpty(GitHubUpdater.ParseReleaseJson("").ErrorMessage), "empty should error");
            Assert(!string.IsNullOrEmpty(GitHubUpdater.ParseReleaseJson("{broken").ErrorMessage), "invalid should error");
        }

        private static void TestUpdaterMockHttpNewer()
        {
            string json = "{\"tag_name\":\"v1.5.0\",\"assets\":[{\"name\":\"SnipDog.exe\",\"browser_download_url\":\"https://dl/SnipDog.exe\",\"size\":1000}]}";
            var info = GitHubUpdater.CheckForUpdateAsync("placson07/snipdog", "1.0.0", url => Task.FromResult(json)).GetAwaiter().GetResult();
            Assert(info.UpdateAvailable && info.TagName == "v1.5.0", "expected update available");
        }

        private static void TestUpdaterMockHttpSkipsPrerelease()
        {
            string json = "{\"tag_name\":\"v2.0.0-rc1\",\"prerelease\":true,\"assets\":[]}";
            var info = GitHubUpdater.CheckForUpdateAsync("placson07/snipdog", "1.0.0", url => Task.FromResult(json)).GetAwaiter().GetResult();
            Assert(!info.UpdateAvailable, "should skip prerelease");
        }

        private static void TestUpdaterPeHeaderValidation()
        {
            byte[] good = new byte[64];
            good[0] = (byte)'M'; good[1] = (byte)'Z';
            byte[] bad = new byte[64];
            bad[0] = (byte)'P'; bad[1] = (byte)'K';
            Assert(GitHubUpdater.IsValidPeHeader(good), "expected MZ valid");
            Assert(!GitHubUpdater.IsValidPeHeader(bad), "expected PK invalid");
            Assert(!GitHubUpdater.IsValidPeHeader(new byte[10]), "expected short buffer invalid");
        }

        private static void TestUpdaterApplyScript()
        {
            string s = GitHubUpdater.BuildApplyScript(1234, @"C:\tmp\new.exe", @"C:\app\SnipDog.exe", @"C:\app\SnipDog.exe.bak");
            Assert(s.Contains("1234"), "missing PID");
            Assert(s.Contains(@"C:\app\SnipDog.exe.bak"), "missing backup");
            Assert(s.Contains("if errorlevel 1"), "missing rollback guard");
            Assert(s.Contains("--updated"), "missing --updated relaunch");
        }

        private static void TestThemePalettes()
        {
            var light = ThemeManager.CreateLight();
            var dark = ThemeManager.CreateDark();
            Assert(!light.IsDark && dark.IsDark, "IsDark flags wrong");
            Assert(light.WindowBg.ToArgb() != dark.WindowBg.ToArgb(), "Light/Dark backgrounds must differ");
            Assert(light.TextPrimary.ToArgb() != light.WindowBg.ToArgb(), "Light text must contrast bg");
            Assert(dark.TextPrimary.ToArgb() != dark.WindowBg.ToArgb(), "Dark text must contrast bg");
            Assert(ThemeManager.NormalizeMode("LIGHT") == "light", "normalize light failed");
            Assert(ThemeManager.NormalizeMode("bogus") == "system", "normalize fallback failed");
            Assert(ThemeManager.IsLightColor(Color.White) && !ThemeManager.IsLightColor(ColorTranslator.FromHtml("#1F2937")),
                "IsLightColor check failed");
        }

        private static void TestMatchesShortcut()
        {
            var q = new System.Windows.Forms.KeyEventArgs(System.Windows.Forms.Keys.Q);
            var ctrlShiftO = new System.Windows.Forms.KeyEventArgs(
                System.Windows.Forms.Keys.O | System.Windows.Forms.Keys.Control | System.Windows.Forms.Keys.Shift);
            Assert(EditorForm.MatchesShortcut(q, "Q"), "single key Q should match");
            Assert(!EditorForm.MatchesShortcut(q, "A"), "Q must not match A");
            Assert(EditorForm.MatchesShortcut(ctrlShiftO, "Ctrl+Shift+O"), "Ctrl+Shift+O should match");
            Assert(!EditorForm.MatchesShortcut(ctrlShiftO, "Ctrl+O"), "Ctrl+Shift+O must not match Ctrl+O");
        }

        private static void TestClipboardDataObject()
        {
            using (var bmp = MakeSampleImage(120, 80))
            {
                var data = ClipboardHelper.BuildImageDataObject(bmp);
                Assert(data.GetDataPresent(System.Windows.Forms.DataFormats.Bitmap), "missing Bitmap format");
                Assert(data.GetDataPresent("PNG"), "missing PNG format");
                var pngObj = data.GetData("PNG") as MemoryStream;
                Assert(pngObj != null && pngObj.Length > 8, "PNG stream empty");
                byte[] header = new byte[8];
                pngObj.Position = 0;
                int read = pngObj.Read(header, 0, 8);
                Assert(read == 8 && header[0] == 0x89 && header[1] == (byte)'P' && header[2] == (byte)'N' && header[3] == (byte)'G',
                    "invalid PNG magic header in clipboard stream");
            }
        }

        private static void TestSettingsFormLayout()
        {
            using (var dlg = new SettingsForm(new AppSettings()))
            {
                dlg.CreateControl();
                dlg.PerformLayout();
                CheckButtonsNotClipped(dlg);
                CheckControlsInsideGroupBoxes(dlg);
            }
        }

        private static void CheckButtonsNotClipped(System.Windows.Forms.Control parent)
        {
            foreach (System.Windows.Forms.Control c in parent.Controls)
            {
                var btn = c as System.Windows.Forms.Button;
                if (btn != null && !string.IsNullOrEmpty(btn.Text))
                {
                    var textSz = System.Windows.Forms.TextRenderer.MeasureText(btn.Text, btn.Font);
                    Assert(btn.Width >= textSz.Width,
                        string.Format("Button '{0}' clipped: width={1} < text={2}", btn.Text, btn.Width, textSz.Width));
                    Assert(btn.Height >= textSz.Height,
                        string.Format("Button '{0}' vertically clipped: height={1} < text={2}", btn.Text, btn.Height, textSz.Height));
                }
                CheckButtonsNotClipped(c);
            }
        }

        private static void CheckControlsInsideGroupBoxes(System.Windows.Forms.Control parent)
        {
            foreach (System.Windows.Forms.Control c in parent.Controls)
            {
                var gb = c as System.Windows.Forms.GroupBox;
                if (gb != null)
                {
                    foreach (System.Windows.Forms.Control child in gb.Controls)
                    {
                        Assert(child.Right <= gb.ClientSize.Width + 2,
                            string.Format("Child in GroupBox '{0}' overflows: right={1} > width={2}",
                                gb.Text, child.Right, gb.ClientSize.Width));
                    }
                }
                CheckControlsInsideGroupBoxes(c);
            }
        }

        private static void TestReadOnlyMode()
        {
            using (var canvas = new SnipCanvas())
            using (var img = MakeSampleImage(320, 240))
            {
                canvas.LoadImage(img, false);
                var arrow = new ArrowItem(new PointF(10, 10), new PointF(90, 90), "#E53935", 5) { Selected = true };
                canvas.UndoStack.Push(new AddItemCommand(canvas.Items, arrow));

                bool eventFired = false;
                canvas.ReadOnlyChanged += locked => { if (locked) eventFired = true; };
                canvas.SetReadOnly(true);

                Assert(canvas.ReadOnly && eventFired, "expected ReadOnly enabled and event fired");
                Assert(!arrow.Selected, "entering ReadOnly should clear selection");

                // Attempt blocked mutations
                arrow.Selected = true;
                canvas.DeleteSelected();
                Assert(canvas.Items.Count == 1, "ReadOnly must block DeleteSelected");

                canvas.AddAutoRedactRegions(new[] { new RectangleF(20, 20, 60, 40) });
                Assert(canvas.Items.Count == 1, "ReadOnly must block AddAutoRedactRegions");

                Assert(!canvas.ApplyCrop(), "ReadOnly must block ApplyCrop");

                // Export must still work
                using (var exp = canvas.ExportImage())
                {
                    Assert(exp != null && exp.Width == 320 && exp.Height == 240, "ReadOnly must allow ExportImage");
                }
            }
        }

        private static void TestOptionCIconColors()
        {
            using (var bmp = IconFactory.BuildPoodleBitmap(64, false))
            {
                var bg = bmp.GetPixel(10, 10);
                var collar = bmp.GetPixel(24, 51);
                Assert(bg.R > 240 && bg.G > 240 && bg.B > 240, "expected white badge background, got " + bg);
                Assert(collar.R > 200 && collar.G < 90 && collar.B < 90, "expected red collar at (24,51), got " + collar);
            }
        }

        private static void TestUpdateBadgeIcon()
        {
            using (var plain = IconFactory.BuildPoodleBitmap(64, false))
            using (var badged = IconFactory.BuildPoodleBitmap(64, true))
            {
                var pPlain = plain.GetPixel(50, 14);
                var pBadge = badged.GetPixel(50, 14);
                Assert(pBadge.R > 200 && pBadge.G < 100 && pBadge.B < 100, "expected red dot at (50,14), got " + pBadge);
                Assert(pBadge.ToArgb() != pPlain.ToArgb(), "badged icon should differ from plain icon");
            }
        }

        private static void TestScrollHitTestWindowRect()
        {
            var rects = new List<Rectangle>
            {
                new Rectangle(100, 100, 300, 200),
                new Rectangle(50, 50, 600, 400),
            };
            var hitTop = CaptureOverlay.HitTestWindowRect(rects, new Point(150, 150));
            Assert(hitTop == rects[0], "expected topmost window rect");
            var hitOuter = CaptureOverlay.HitTestWindowRect(rects, new Point(60, 60));
            Assert(hitOuter == rects[1], "expected outer window rect");
            var hitMiss = CaptureOverlay.HitTestWindowRect(rects, new Point(10, 10));
            Assert(hitMiss.IsEmpty, "expected empty rect on miss");
        }

        private static void TestFindVisibleWindowRects()
        {
            var rects = Win32.FindVisibleWindowRects(System.Diagnostics.Process.GetCurrentProcess().Id);
            Assert(rects != null, "rects list should not be null");
            foreach (var r in rects)
            {
                Assert(r.Width >= 80 && r.Height >= 80, "expected non-tiny rect, got " + r);
            }
        }

        private static void TestCanvasScrollTallImage()
        {
            using (var host = new Form { StartPosition = FormStartPosition.Manual, Location = new Point(-3000, -3000), ClientSize = new Size(600, 500), ShowInTaskbar = false })
            using (var canvas = new SnipCanvas { Dock = DockStyle.Fill })
            using (var tall = new Bitmap(800, 2400, PixelFormat.Format32bppArgb))
            {
                host.Controls.Add(canvas);
                host.Show();
                Application.DoEvents();

                canvas.LoadImage(tall, false);
                float fitZoom = canvas.Zoom;
                Assert(fitZoom < 0.35f, "expected small fit zoom for tall image, got " + fitZoom);
                Assert(!canvas.IsVScrollVisible, "expected vertical scrollbar hidden on Fit");

                canvas.ScrollBy(0f, -120f);
                Application.DoEvents();
                Assert(canvas.Zoom > fitZoom, "expected ScrollBy on tall fit-to-window image to zoom in, got " + canvas.Zoom);
                Assert(canvas.IsVScrollVisible, "expected vertical scrollbar visible when tall image is zoomed in");

                canvas.ScrollBy(0f, -20000f);
                canvas.ScrollBy(0f, 20000f);

                canvas.FitToWindow();
                Application.DoEvents();
                Assert(!canvas.IsVScrollVisible, "expected vertical scrollbar hidden again after FitToWindow");
                host.Close();
            }
        }

        private static void TestCanvasSetZoomAndFit()
        {
            using (var canvas = new SnipCanvas { Size = new Size(600, 500) })
            using (var bmp = new Bitmap(1200, 2000, PixelFormat.Format32bppArgb))
            {
                canvas.LoadImage(bmp, false);
                float fitZoom = canvas.Zoom;
                canvas.SetZoom(1.0f);
                Assert(Math.Abs(canvas.Zoom - 1.0f) < 0.001f, "expected zoom=1.0, got " + canvas.Zoom);
                canvas.FitToWindow();
                Assert(Math.Abs(canvas.Zoom - fitZoom) < 0.001f, "expected zoom back to fitZoom " + fitZoom + ", got " + canvas.Zoom);
            }
        }

        private static void TestCanvasClampToImage()
        {
            using (var canvas = new SnipCanvas { Size = new Size(600, 500) })
            using (var bmp = new Bitmap(400, 300, PixelFormat.Format32bppArgb))
            {
                canvas.LoadImage(bmp, false);
                var p1 = canvas.ClampToImage(new PointF(-50f, -20f));
                var p2 = canvas.ClampToImage(new PointF(999f, 777f));
                var p3 = canvas.ClampToImage(new PointF(120f, 150f));
                Assert(p1.X == 0f && p1.Y == 0f, "expected clamped (0,0), got " + p1);
                Assert(p2.X == 400f && p2.Y == 300f, "expected clamped (400,300), got " + p2);
                Assert(p3.X == 120f && p3.Y == 150f, "expected unchanged (120,150), got " + p3);
            }
        }

        private static void InvokeMouse(Control ctrl, string methodName, MouseButtons btn, int x, int y)
        {
            var mi = typeof(Control).GetMethod(methodName, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            mi.Invoke(ctrl, new object[] { new MouseEventArgs(btn, 1, x, y, 0) });
        }

        private static void TestCanvasTextToolInteraction()
        {
            using (var host = new Form { StartPosition = FormStartPosition.Manual, Location = new Point(-3000, -3000), ClientSize = new Size(700, 500), ShowInTaskbar = false })
            using (var canvas = new SnipCanvas { Dock = DockStyle.Fill })
            using (var bmp = new Bitmap(500, 350, PixelFormat.Format32bppArgb))
            {
                host.Controls.Add(canvas);
                host.Show();
                canvas.LoadImage(bmp, false);
                canvas.SetTool(SnipTool.Text);
                Application.DoEvents();

                // Click inside the image (center)
                InvokeMouse(canvas, "OnMouseDown", MouseButtons.Left, 350, 250);
                InvokeMouse(canvas, "OnMouseUp", MouseButtons.Left, 350, 250);
                Application.DoEvents();

                Assert(canvas.IsEditingText, "expected inline TextBox to stay open after click+mouseup");
                TextBox tb = null;
                foreach (Control c in canvas.Controls) { tb = c as TextBox; if (tb != null) break; }
                Assert(tb != null, "expected TextBox child inside SnipCanvas");

                tb.Text = "Hello a r o n b t c v";
                var keyDown = typeof(Control).GetMethod("OnKeyDown", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                keyDown.Invoke(tb, new object[] { new KeyEventArgs(Keys.Enter) });
                Application.DoEvents();

                Assert(!canvas.IsEditingText, "expected TextBox closed after Enter");
                Assert(canvas.Items.Count == 1 && canvas.Items[0] is TextItem, "expected committed TextItem");
                host.Close();
            }
        }

        private static void TestEditorCropWorkflow()
        {
            using (var form = new EditorForm(new AppSettings { Theme = "dark" }) { StartPosition = FormStartPosition.Manual, Location = new Point(-3000, -3000), Size = new Size(900, 650), ShowInTaskbar = false })
            using (var bmp = new Bitmap(600, 400, PixelFormat.Format32bppArgb))
            {
                form.Show();
                form.ShowImage(bmp, false, "open");
                form.SelectTool(SnipTool.Crop);
                Application.DoEvents();

                // Compute screen coordinates inside centered image
                var cw = form.Canvas.Width;
                var ch = form.Canvas.Height;
                InvokeMouse(form.Canvas, "OnMouseDown", MouseButtons.Left, cw / 2 - 120, ch / 2 - 80);
                InvokeMouse(form.Canvas, "OnMouseMove", MouseButtons.Left, cw / 2 + 120, ch / 2 + 80);
                InvokeMouse(form.Canvas, "OnMouseUp", MouseButtons.Left, cw / 2 + 120, ch / 2 + 80);
                Application.DoEvents();

                Assert(form.Canvas.HasCropSelection, "expected CropSelection active after drag");
                Assert(form.IsCropBarVisible, "expected high-contrast CropBar visible");

                // Apply crop via Enter key
                var keyDown = typeof(Control).GetMethod("OnKeyDown", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                keyDown.Invoke(form, new object[] { new KeyEventArgs(Keys.Enter) });
                Application.DoEvents();

                Assert(!form.IsCropBarVisible, "expected CropBar hidden after Enter apply");
                Assert(form.Canvas.ImageSize.Width < 600 && form.Canvas.ImageSize.Height < 400, "expected image shrunk after crop, got " + form.Canvas.ImageSize);

                // Undo restores original 600x400
                form.Canvas.UndoStack.Undo();
                Application.DoEvents();
                Assert(form.Canvas.ImageSize.Width == 600 && form.Canvas.ImageSize.Height == 400, "expected Undo to restore 600x400, got " + form.Canvas.ImageSize);
                form.SetForceClose();
                form.Close();
            }
        }

        private static void TestEditorHoverTips()
        {
            using (var form = new EditorForm(new AppSettings { Theme = "dark" }) { StartPosition = FormStartPosition.Manual, Location = new Point(-3000, -3000), Size = new Size(900, 650), ShowInTaskbar = false })
            using (var bmp = new Bitmap(400, 300, PixelFormat.Format32bppArgb))
            {
                form.Show();
                form.ShowImage(bmp, false, "open");
                form.SelectTool(SnipTool.Arrow);
                Application.DoEvents();

                // Verify toolbar buttons retain tooltip text even after editing starts
                var onEnter = typeof(Control).GetMethod("OnMouseEnter", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                int verified = 0;
                foreach (Control c in GetAllDescendants(form))
                {
                    var btn = c as Button;
                    if (btn != null && (btn.Text == "Arrow" || btn.Text == "Crop…" || btn.Text == "Text"))
                    {
                        string tip = form.GetToolTipText(btn);
                        Assert(!string.IsNullOrEmpty(tip), "missing ToolTip for button " + btn.Text);
                        onEnter.Invoke(btn, new object[] { EventArgs.Empty });
                        Assert(form.StatusMessage == tip, "expected live status bar tip for " + btn.Text + ", got " + form.StatusMessage);
                        verified++;
                    }
                }
                Assert(verified == 3, "expected to verify Arrow, Crop, and Text buttons, got " + verified);
                form.SetForceClose();
                form.Close();
            }
        }

        private static void TestMinimizedModeHandles()
        {
            using (var form = new EditorForm(new AppSettings { Theme = "dark" }) { StartPosition = FormStartPosition.Manual, Location = new Point(-3000, -3000), Size = new Size(900, 650) })
            using (var bmp = new Bitmap(600, 400, PixelFormat.Format32bppArgb))
            {
                // Mimic real-life cold snip in default minimized mode (NO prior form.Show()!)
                form.ShowImage(bmp, false, "minimized");
                Application.DoEvents();
                Assert(form.Visible, "expected form.Visible == true after minimized ShowImage");

                // Restore like clicking the taskbar icon
                form.WindowState = FormWindowState.Normal;
                form.BringToFront();
                form.Activate();
                Application.DoEvents();

                // 1. Test Text tool creates a real, visible Win32 TextBox handle
                form.SelectTool(SnipTool.Text);
                int cx = form.Canvas.Width / 2;
                int cy = form.Canvas.Height / 2;
                InvokeMouse(form.Canvas, "OnMouseDown", MouseButtons.Left, cx, cy);
                InvokeMouse(form.Canvas, "OnMouseUp", MouseButtons.Left, cx, cy);
                Application.DoEvents();

                TextBox tb = null;
                foreach (Control c in form.Canvas.Controls) { tb = c as TextBox; if (tb != null) break; }
                Assert(tb != null && tb.IsHandleCreated && tb.Visible, "expected TextBox with live Win32 handle after minimized restore");
                tb.Text = "Minimized Mode OK";
                var keyDown = typeof(Control).GetMethod("OnKeyDown", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                keyDown.Invoke(tb, new object[] { new KeyEventArgs(Keys.Enter) });
                Application.DoEvents();
                Assert(form.Canvas.Items.Count == 1 && form.Canvas.Items[0] is TextItem, "expected committed TextItem in minimized-restored editor");

                // 2. Test Crop tool creates real, visible Apply Crop button handle
                form.SelectTool(SnipTool.Crop);
                InvokeMouse(form.Canvas, "OnMouseDown", MouseButtons.Left, cx - 100, cy - 80);
                InvokeMouse(form.Canvas, "OnMouseMove", MouseButtons.Left, cx + 100, cy + 80);
                InvokeMouse(form.Canvas, "OnMouseUp", MouseButtons.Left, cx + 100, cy + 80);
                Application.DoEvents();

                Assert(form.IsCropBarVisible, "expected CropBar visible");
                Button applyBtn = null;
                foreach (Control c in GetAllDescendants(form))
                {
                    var b = c as Button;
                    if (b != null && b.Text.StartsWith("Apply Crop")) { applyBtn = b; break; }
                }
                Assert(applyBtn != null && applyBtn.IsHandleCreated && applyBtn.Visible, "expected Apply Crop button with live Win32 handle");

                var pck = typeof(Form).GetMethod("ProcessCmdKey", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                var msg = new Message();
                bool handled = (bool)pck.Invoke(form, new object[] { msg, Keys.Enter });
                Application.DoEvents();
                Assert(handled && form.Canvas.ImageSize.Width < 600, "expected Enter to apply crop in minimized-restored editor");

                form.SetForceClose();
                form.Close();
            }
        }

        private static IEnumerable<Control> GetAllDescendants(Control root)
        {
            foreach (Control c in root.Controls)
            {
                yield return c;
                foreach (var child in GetAllDescendants(c)) yield return child;
            }
        }

        private static void TestSaveFolderPersistence()
        {
            string def = AppConfig.ResolveSaveDir("");
            Assert(def.EndsWith("SnipDog", StringComparison.OrdinalIgnoreCase), "default should end with SnipDog, got " + def);

            string tmpDir = Path.Combine(Path.GetTempPath(), "snipdog_test_cfg_" + Guid.NewGuid().ToString("N"));
            string customOut = Path.Combine(tmpDir, "MyCaptures");
            string cfgPath = Path.Combine(tmpDir, "settings.json");
            try
            {
                var store = new SettingsStore(cfgPath);
                var s = new AppSettings { SaveFolder = customOut };
                store.Save(s);
                var loaded = store.Load();
                Assert(string.Equals(loaded.SaveFolder, customOut, StringComparison.OrdinalIgnoreCase), "expected saved SaveFolder to round-trip");
                Assert(string.Equals(AppConfig.ResolveSaveDir(loaded.SaveFolder), Path.GetFullPath(customOut), StringComparison.OrdinalIgnoreCase), "expected ResolveSaveDir to return custom path");
            }
            finally
            {
                if (Directory.Exists(tmpDir)) Directory.Delete(tmpDir, true);
            }
        }

        private static void TestSaveFolderFallback()
        {
            bool usedFallback;
            string warning;
            string resolved = AppConfig.EnsureSaveDirWithFallback("Z:\\invalid?*path\\SnipDog", out usedFallback, out warning);
            Assert(usedFallback, "expected fallback for invalid path");
            Assert(!string.IsNullOrEmpty(warning), "expected warning message on fallback");
            Assert(Directory.Exists(resolved), "expected fallback dir to exist");
        }

        private static void TestMakeVideoFilenameCollisions()
        {
            string tmpDir = Path.Combine(Path.GetTempPath(), "snipdog_vidname_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tmpDir);
            try
            {
                var ts = new DateTime(2026, 12, 30, 14, 30, 0);
                string f1 = AppConfig.MakeVideoFilename(tmpDir, ts);
                Assert(f1 == "SnipDog_20261230_143000.mp4", "unexpected f1: " + f1);
                File.WriteAllText(Path.Combine(tmpDir, f1), "x");
                string f2 = AppConfig.MakeVideoFilename(tmpDir, ts);
                Assert(f2 == "SnipDog_20261230_143000_2.mp4", "unexpected f2: " + f2);
            }
            finally
            {
                if (Directory.Exists(tmpDir)) Directory.Delete(tmpDir, true);
            }
        }

        private static void TestColorPickerHelpers()
        {
            var red = Color.FromArgb(229, 57, 53);
            Assert(ColorPickerHelper.FormatHex(red) == "#E53935", "bad hex");
            Assert(ColorPickerHelper.FormatRgb(red) == "rgb(229, 57, 53)", "bad rgb");

            using (var bmp = new Bitmap(10, 10, PixelFormat.Format32bppArgb))
            {
                bmp.SetPixel(0, 0, Color.FromArgb(12, 34, 56));
                bmp.SetPixel(9, 9, Color.FromArgb(200, 100, 50));
                var c0 = ColorPickerHelper.SamplePixel(bmp, -5, -5);
                var c9 = ColorPickerHelper.SamplePixel(bmp, 99, 99);
                Assert(c0.R == 12 && c0.G == 34 && c0.B == 56, "expected top-left clamp");
                Assert(c9.R == 200 && c9.G == 100 && c9.B == 50, "expected bottom-right clamp");
            }

            Point flipped = ColorPickerHelper.ComputeLoupeLocation(new Point(990, 790), new Size(176, 204), new Size(1000, 800), 22);
            Assert(flipped.X < 990 && flipped.Y < 790, "expected loupe to flip away from bottom-right edge");
            Assert(flipped.X >= 8 && flipped.Y >= 8, "expected loupe inside surface bounds");
        }

        private static void TestVideoMathHelpers()
        {
            var s = Mp4VideoWriter.NormalizeEvenSize(new Size(301, 203));
            Assert(s.Width == 300 && s.Height == 202, "expected even rounding down, got " + s);
            var tiny = Mp4VideoWriter.NormalizeEvenSize(new Size(5, 7));
            Assert(tiny.Width == 16 && tiny.Height == 16, "expected min 16x16");
            uint br = Mp4VideoWriter.ComputeRecommendedBitrate(1280, 720, 15);
            Assert(br >= 1200000 && br <= 8000000, "bitrate out of bounds: " + br);
        }

        private static void TestMp4WriterEndToEnd()
        {
            string tmpFile = Path.Combine(Path.GetTempPath(), "snipdog_test_" + Guid.NewGuid().ToString("N") + ".mp4");
            try
            {
                using (var writer = new Mp4VideoWriter(tmpFile, 321, 241, 15, true))
                using (var frame = new Bitmap(320, 240, PixelFormat.Format32bppRgb))
                {
                    Assert(writer.Width == 320 && writer.Height == 240, "expected normalized 320x240");
                    for (int i = 0; i < 15; i++)
                    {
                        using (var g = Graphics.FromImage(frame))
                        {
                            // Top stripe RED, middle GREEN, bottom BLUE + moving white square
                            g.FillRectangle(Brushes.Red, 0, 0, 320, 80);
                            g.FillRectangle(Brushes.Lime, 0, 80, 320, 80);
                            g.FillRectangle(Brushes.Blue, 0, 160, 320, 80);
                            g.FillRectangle(Brushes.White, 20 + i * 16, 100, 32, 32);
                        }
                        long tsHns = i * (10000000L / 15);
                        writer.WriteFrame(frame, tsHns);
                    }
                    writer.FinalizeVideo();
                    Assert(writer.FramesWritten == 15, "expected 15 frames written");
                }

                Assert(File.Exists(tmpFile), "expected mp4 file to exist");
                byte[] bytes = File.ReadAllBytes(tmpFile);
                Assert(bytes.Length > 1024, "expected non-trivial mp4 size, got " + bytes.Length);
                string box = System.Text.Encoding.ASCII.GetString(bytes, 4, 4);
                Assert(box == "ftyp", "expected ISO MP4 ftyp header, got '" + box + "'");
            }
            finally
            {
                if (File.Exists(tmpFile)) File.Delete(tmpFile);
            }
        }

        private static void TestVideoTrimmerEndToEnd()
        {
            string tmpDir = Path.Combine(Path.GetTempPath(), "snipdog_trim_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tmpDir);
            string srcFile = Path.Combine(tmpDir, "src.mp4");
            string outFile = Path.Combine(tmpDir, "trimmed.mp4");
            try
            {
                using (var writer = new Mp4VideoWriter(srcFile, 320, 240, 15, true))
                using (var frame = new Bitmap(320, 240, PixelFormat.Format32bppRgb))
                {
                    for (int i = 0; i < 30; i++)
                    {
                        using (var g = Graphics.FromImage(frame))
                        {
                            g.Clear(i < 10 ? Color.Red : (i < 20 ? Color.Green : Color.Blue));
                            g.FillRectangle(Brushes.White, 10 + i * 8, 100, 24, 24);
                        }
                        writer.WriteFrame(frame, i * (10000000L / 15));
                    }
                    writer.FinalizeVideo();
                }

                string trimmed = VideoTrimmer.TrimMp4Async(srcFile, outFile, TimeSpan.FromMilliseconds(400), TimeSpan.FromMilliseconds(1400)).GetAwaiter().GetResult();
                Assert(File.Exists(srcFile), "original MP4 must remain untouched");
                Assert(File.Exists(trimmed), "trimmed MP4 must exist");
                byte[] bytes = File.ReadAllBytes(trimmed);
                Assert(bytes.Length > 1024, "trimmed MP4 too small: " + bytes.Length);
                string box = System.Text.Encoding.ASCII.GetString(bytes, 4, 4);
                Assert(box == "ftyp", "expected ftyp header in trimmed MP4");

                double durSec = VideoTrimmer.ProbeDuration(trimmed).TotalSeconds;
                Assert(durSec >= 0.7 && durSec <= 1.35, "expected trimmed duration ~1.0s, got " + durSec.ToString("0.000") + "s");
            }
            finally
            {
                if (Directory.Exists(tmpDir)) Directory.Delete(tmpDir, true);
            }
        }

        private static void TestColorPickerInsideStyleRow()
        {
            using (var form = new EditorForm(new AppSettings()) { StartPosition = FormStartPosition.Manual, Location = new Point(-3000, -3000) })
            using (var bmp = new Bitmap(300, 200, PixelFormat.Format32bppArgb))
            {
                form.ShowImage(bmp, false, "open");
                Application.DoEvents();
                Assert(form.ColorPickerIsInsideStyleRow, "expected Pick button inside Row 2 Color options group");
                Assert(form.CustomSwatchButton != null && !form.CustomSwatchButton.Enabled, "custom swatch slot should start disabled/empty");

                // Add a selected arrow so UndoStack.Changed fires on color apply
                var arrow = new ArrowItem(new PointF(20, 20), new PointF(120, 80)) { Selected = true };
                form.Canvas.Items.Add(arrow);

                Color custom = Color.FromArgb(0x12, 0xAB, 0xCD);
                form.ApplyPickedColor(custom);
                bool copied = ColorPickerHelper.CopyText(ColorPickerHelper.FormatHex(custom));
                Assert(form.CustomSwatchButton.Enabled, "expected custom swatch slot to enable after picking non-palette color");
                Assert(string.Equals(form.Canvas.CurrentColorHex, "#12ABCD", StringComparison.OrdinalIgnoreCase), "expected Canvas.CurrentColorHex=#12ABCD");
                if (copied)
                {
                    Assert(Clipboard.GetText() == "#12ABCD", "expected HEX text to remain on clipboard after applying color");
                }

                form.SetForceClose();
                form.Close();
            }
        }

        private static void TestVideoPreviewFormLifecycle()
        {
            string tmpFile = Path.Combine(Path.GetTempPath(), "snipdog_prev_" + Guid.NewGuid().ToString("N") + ".mp4");
            try
            {
                using (var writer = new Mp4VideoWriter(tmpFile, 320, 240, 15, true))
                using (var frame = new Bitmap(320, 240, PixelFormat.Format32bppRgb))
                {
                    using (var g = Graphics.FromImage(frame)) g.Clear(Color.SteelBlue);
                    for (int i = 0; i < 6; i++) writer.WriteFrame(frame, i * (10000000L / 15));
                    writer.FinalizeVideo();
                }

                using (var prev = new VideoPreviewForm(tmpFile, 6, 400, true, Path.GetDirectoryName(tmpFile), new AppSettings()))
                {
                    prev.StartPosition = FormStartPosition.Manual;
                    prev.Location = new Point(-3000, -3000);
                    prev.Show();
                    Application.DoEvents();
                    Assert(prev.CurrentVideoPath == tmpFile, "expected CurrentVideoPath to match");
                    Assert(!prev.WasDiscarded, "should not be discarded");
                    prev.Close();
                }
            }
            finally
            {
                if (File.Exists(tmpFile)) File.Delete(tmpFile);
            }
        }

        private static void TestHotkeyFailureReporting()
        {
            using (var hw = new HotkeyWindow())
            {
                List<string> failed;
                hw.RegisterAll("INVALID_KEY", "", "", "", out failed);
                Assert(failed.Count == 1 && failed[0].Contains("Capture Region"), "expected failed label for invalid hotkey, got " + string.Join(", ", failed));
            }
        }

        private static void TestFilenameFormat()
        {
            var ts = new DateTime(2026, 12, 30, 15, 4, 5);
            Assert(AppConfig.FormatFilenameStem("", ts) == "SnipDog_20261230_150405", "default stem mismatch");
            Assert(AppConfig.FormatFilenameStem("Shot_{date}_{time}.png", ts) == "Shot_2026-12-30_15-04-05", "token + ext strip mismatch");
            Assert(AppConfig.FormatFilenameStem("Bug:{yyyy}/{MM}-{dd}", ts) == "Bug_2026_12-30", "invalid char sanitization mismatch");
            Assert(AppConfig.MakeVideoFilename(null, ts, "Clip_{date}_{time}") == "Clip_2026-12-30_15-04-05.mp4", "video format mismatch");

            string tmpDir = Path.Combine(Path.GetTempPath(), "snipdog_fmt_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tmpDir);
            string cfgPath = Path.Combine(tmpDir, "settings.json");
            try
            {
                var store = new SettingsStore(cfgPath);
                store.Save(new AppSettings { FilenameFormat = "Cap_{date}_{time}" });
                var loaded = store.Load();
                Assert(loaded.FilenameFormat == "Cap_{date}_{time}", "expected FilenameFormat round-trip, got " + loaded.FilenameFormat);
            }
            finally
            {
                if (Directory.Exists(tmpDir)) Directory.Delete(tmpDir, true);
            }
        }

        private static void TestHighlightItemAndOpacity()
        {
            using (var bmp = new Bitmap(120, 80, PixelFormat.Format32bppArgb))
            {
                using (var g = Graphics.FromImage(bmp)) g.Clear(Color.White);
                var hl = new HighlightItem(new RectangleF(20, 20, 60, 30), "#FDD835", 40);
                using (var g = Graphics.FromImage(bmp)) hl.Draw(g, 1f, false);

                // Inside highlight on white background: yellow blended at 40% should tint blue channel significantly down without hitting 0
                Color inside = bmp.GetPixel(50, 35);
                Color outside = bmp.GetPixel(5, 5);
                Assert(outside.R == 255 && outside.G == 255 && outside.B == 255, "outside must stay pure white");
                Assert(inside.R > 240 && inside.G > 230 && inside.B > 100 && inside.B < 210, "expected translucent yellow blend, got " + inside);

                // Test OpacityChangeCommand undo/redo
                var stack = new UndoStack();
                stack.Push(new OpacityChangeCommand(hl, 75));
                Assert(hl.OpacityPercent == 75, "expected 75% after push");
                stack.Undo();
                Assert(hl.OpacityPercent == 40, "expected 40% after undo");
                stack.Redo();
                Assert(hl.OpacityPercent == 75, "expected 75% after redo");
            }
        }

        private static void TestContextualOpacitySwap()
        {
            using (var form = new EditorForm(new AppSettings()) { StartPosition = FormStartPosition.Manual, Location = new Point(-3000, -3000) })
            using (var bmp = new Bitmap(300, 200, PixelFormat.Format32bppArgb))
            {
                form.ShowImage(bmp, false, "open");
                Application.DoEvents();

                form.SelectTool(SnipTool.Arrow);
                Assert(form.IsSizeControlVisible && !form.IsOpacityControlVisible, "Arrow should show Size and hide Opacity");

                form.SelectTool(SnipTool.Highlight);
                Assert(form.IsOpacityControlVisible && !form.IsSizeControlVisible, "Highlight should show Opacity and hide Size");

                form.SelectTool(SnipTool.Text);
                Assert(form.IsSizeControlVisible && !form.IsOpacityControlVisible, "Text should restore Size and hide Opacity");

                form.SelectTool(SnipTool.Select);
                Assert(!form.IsSizeControlVisible && !form.IsOpacityControlVisible && !form.IsColorSlotVisible, "Select with no item should hide Style controls");

                // Verify opacity dropdown NEVER lies after selecting a 100% highlight then switching back to Highlight tool
                var hl = new HighlightItem(new RectangleF(20, 20, 80, 30), "#FDD835", 100) { Selected = true };
                form.Canvas.Items.Add(hl);
                var ev = typeof(SnipCanvas).GetField("SelectionChanged", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                var dlg = ev.GetValue(form.Canvas) as Action<AnnotationItem>;
                if (dlg != null) dlg(hl);
                Assert(form.DisplayedOpacityText == "100%", "Select on 100% highlight should display 100%");

                form.SelectTool(SnipTool.Highlight);
                Assert(form.DisplayedOpacityText == "40%" && form.Canvas.CurrentHighlightOpacity == 40,
                    "Highlight tool must display its actual 40% draw opacity, got " + form.DisplayedOpacityText);

                form.SetForceClose();
                form.Close();
            }
        }

        private static void TestRecolorPreservesTextAndStepSize()
        {
            var txt = new TextItem(new PointF(10, 10), "Hello", "#E53935", 28);
            var step = new StepBadgeItem(1, new PointF(50, 50), "#E53935", 22f);
            var stack = new UndoStack();

            stack.Push(new StyleChangeCommand(txt, "#1E88E5", null));
            stack.Push(new StyleChangeCommand(step, "#1E88E5", null));
            Assert(txt.FontSize == 28 && txt.ColorHex == "#1E88E5", "recoloring Text must preserve FontSize=28, got " + txt.FontSize);
            Assert(Math.Abs(step.Radius - 22f) < 0.01f && step.ColorHex == "#1E88E5", "recoloring Step must preserve Radius=22, got " + step.Radius);

            stack.Undo();
            stack.Undo();
            Assert(txt.FontSize == 28 && txt.ColorHex == "#E53935", "undo must restore Text color & size");
            Assert(Math.Abs(step.Radius - 22f) < 0.01f && step.ColorHex == "#E53935", "undo must restore Step color & radius");
        }

        private static void TestCropLocksOutputAndZeroColorShift()
        {
            using (var form = new EditorForm(new AppSettings()) { StartPosition = FormStartPosition.Manual, Location = new Point(-3000, -3000), Size = new Size(1120, 720) })
            using (var bmp = new Bitmap(400, 250, PixelFormat.Format32bppArgb))
            {
                form.ShowImage(bmp, false, "open");
                Application.DoEvents();
                Assert(form.CropButtonInRow1, "Crop button must live in Row 1");

                form.SelectTool(SnipTool.Arrow);
                Application.DoEvents();
                int xArrow = form.ColorSlotLeftX;

                // Ensure S, M, and L buttons all fit cleanly inside _styleSlot without clipping
                var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                var styleSlot = (Control)typeof(EditorForm).GetField("_styleSlot", flags).GetValue(form);
                var sizeBtns = (Dictionary<string, Button>)typeof(EditorForm).GetField("_sizeButtons", flags).GetValue(form);
                foreach (string k in new[] { "S", "M", "L" })
                {
                    form.SelectSize(k);
                    Application.DoEvents();
                    Assert(sizeBtns.ContainsKey(k), "Missing size button " + k);
                    var b = sizeBtns[k];
                    Assert(b.Right <= styleSlot.ClientSize.Width && b.Bottom <= styleSlot.ClientSize.Height,
                        string.Format("Size button {0} clipped inside _styleSlot: btn={1} slot={2}", k, b.Bounds, styleSlot.ClientSize));
                }
                form.SelectSize("M");
                Application.DoEvents();
                Assert(form.ColorSlotLeftX == xArrow, "Color swatches must NOT jump horizontally across S/M/L selection");

                form.SelectTool(SnipTool.Highlight);
                Application.DoEvents();
                int xHighlight = form.ColorSlotLeftX;
                Assert(xArrow == xHighlight, "Color swatches must NOT jump horizontally: Arrow=" + xArrow + " Highlight=" + xHighlight);

                // Start a pending crop selection and confirm Copy/Save/Grab Text disable immediately
                form.SelectTool(SnipTool.Crop);
                int cx = form.Canvas.Width / 2;
                int cy = form.Canvas.Height / 2;
                InvokeMouse(form.Canvas, "OnMouseDown", MouseButtons.Left, cx - 80, cy - 60);
                InvokeMouse(form.Canvas, "OnMouseMove", MouseButtons.Left, cx + 80, cy + 60);
                InvokeMouse(form.Canvas, "OnMouseUp", MouseButtons.Left, cx + 80, cy + 60);
                Application.DoEvents();

                Assert(!form.IsCopyEnabled && !form.IsCopySaveEnabled && !form.IsGrabTextEnabled,
                    "Copy Image, Copy & Save, and Grab Text must be disabled while a crop is pending");

                form.Canvas.ClearCropSelection();
                Application.DoEvents();
                Assert(form.IsCopyEnabled && form.IsCopySaveEnabled && form.IsGrabTextEnabled,
                    "Copy Image, Copy & Save, and Grab Text must re-enable after cancelling crop");

                form.SetForceClose();
                form.Close();
            }
        }

        private static void TestInitialLoadDisablesEditTools()
        {
            using (var form = new EditorForm(new AppSettings()) { StartPosition = FormStartPosition.Manual, Location = new Point(-3000, -3000), Size = new Size(1120, 720) })
            {
                form.Show();
                Application.DoEvents();
                string bugUrl = AppConfig.BuildBugReportUrl();
                Assert(bugUrl.StartsWith("https://github.com/placson07/snipdog/issues/new?", StringComparison.Ordinal)
                    && bugUrl.Contains("labels=bug")
                    && bugUrl.Contains(Uri.EscapeDataString(AppConfig.Version))
                    && !bugUrl.Contains(" "),
                    "Invalid bug report URL: " + bugUrl);
                var bugLink = (LinkLabel)typeof(EditorForm)
                    .GetField("_welcomeBugLink", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                    .GetValue(form);
                Assert(bugLink != null && bugLink.Visible && bugLink.Text == "Report a bug",
                    "Welcome screen must show 'Report a bug' link");
                // Verify SetAvailableUpdate works safely even before the hidden editor has a handle created
                using (var hiddenForm = new EditorForm(new AppSettings()))
                {
                    Assert(!hiddenForm.IsHandleCreated, "Fresh EditorForm should not have handle yet");
                    hiddenForm.SetAvailableUpdate(new UpdateInfo
                    {
                        TagName = "v9.9.9",
                        Version = "9.9.9",
                        UpdateAvailable = true
                    });
                    hiddenForm.SetForceClose();
                }
                Assert(!form.AreAnnotationToolsEnabled, "Row 2 annotation tools must be disabled on initial load");
                Assert(!form.IsSizeControlVisible && !form.IsOpacityControlVisible && !form.IsColorSlotVisible, "Style controls must be hidden on initial load");
                Assert(!form.IsCopyEnabled && !form.IsCopySaveEnabled && !form.IsGrabTextEnabled, "Output actions must be disabled on initial load");

                using (var bmp = new Bitmap(300, 200, PixelFormat.Format32bppArgb))
                {
                    form.ShowImage(bmp, false, "open");
                    Application.DoEvents();
                    Assert(form.AreAnnotationToolsEnabled, "Row 2 annotation tools must enable once an image is loaded");
                    Assert(form.IsSizeControlVisible && form.IsColorSlotVisible, "Style controls must appear once an image is loaded");
                }

                form.SetForceClose();
                form.Close();
            }
        }
    }
}
