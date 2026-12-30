using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Forms;
using System.Windows.Forms.Integration;
using System.Windows.Media;
using Windows.Foundation;
using Windows.Media.Editing;
using Windows.Media.Transcoding;
using Windows.Storage;

namespace SnipDog
{
    public static class VideoTrimmer
    {
        public static Task<string> TrimMp4Async(string inputPath, string outputPath, TimeSpan start, TimeSpan end)
        {
            return Task.Run(() => TrimMp4Sync(inputPath, outputPath, start, end));
        }

        public static TimeSpan ProbeDuration(string mp4Path)
        {
            StorageFile inFile = AwaitOp(StorageFile.GetFileFromPathAsync(Path.GetFullPath(mp4Path)));
            MediaClip clip = AwaitOp(MediaClip.CreateFromFileAsync(inFile));
            return clip.OriginalDuration;
        }

        private static string TrimMp4Sync(string inputPath, string outputPath, TimeSpan start, TimeSpan end)
        {
            if (string.IsNullOrEmpty(inputPath) || !File.Exists(inputPath))
                throw new FileNotFoundException("Source video not found.", inputPath);

            string fullIn = Path.GetFullPath(inputPath);
            string fullOut = Path.GetFullPath(outputPath);
            if (string.Equals(fullIn, fullOut, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Trim output must be a different file than the original.");

            string outDir = Path.GetDirectoryName(fullOut);
            if (!string.IsNullOrEmpty(outDir)) Directory.CreateDirectory(outDir);

            StorageFile inFile = AwaitOp(StorageFile.GetFileFromPathAsync(fullIn));
            MediaClip clip = AwaitOp(MediaClip.CreateFromFileAsync(inFile));
            TimeSpan total = clip.OriginalDuration;

            if (start < TimeSpan.Zero) start = TimeSpan.Zero;
            if (end <= TimeSpan.Zero || end > total) end = total;
            if (end - start < TimeSpan.FromMilliseconds(150))
                throw new InvalidOperationException("Selected clip must be at least 0.15 seconds long.");

            clip.TrimTimeFromStart = start;
            TimeSpan trimEnd = total - end;
            if (trimEnd < TimeSpan.Zero) trimEnd = TimeSpan.Zero;
            clip.TrimTimeFromEnd = trimEnd;

            var composition = new MediaComposition();
            composition.Clips.Add(clip);

            StorageFolder folder = AwaitOp(StorageFolder.GetFolderFromPathAsync(outDir));
            StorageFile outFile = AwaitOp(folder.CreateFileAsync(Path.GetFileName(fullOut), CreationCollisionOption.ReplaceExisting));

            TranscodeFailureReason reason = AwaitOpProgress(composition.RenderToFileAsync(outFile, MediaTrimmingPreference.Precise), 120000);
            if (reason != TranscodeFailureReason.None)
            {
                try { if (File.Exists(fullOut)) File.Delete(fullOut); } catch { }
                throw new InvalidOperationException("Trim failed: " + reason);
            }

            return fullOut;
        }

        private static T AwaitOp<T>(IAsyncOperation<T> op, int timeoutMs = 30000)
        {
            var done = new ManualResetEventSlim(false);
            op.Completed = (info, status) => done.Set();
            if (!done.Wait(timeoutMs))
            {
                op.Cancel();
                throw new TimeoutException("Video operation timed out.");
            }
            if (op.Status == AsyncStatus.Error)
                throw op.ErrorCode ?? new InvalidOperationException("Video operation failed.");
            return op.GetResults();
        }

        private static T AwaitOpProgress<T, P>(IAsyncOperationWithProgress<T, P> op, int timeoutMs = 120000)
        {
            var done = new ManualResetEventSlim(false);
            op.Completed = (info, status) => done.Set();
            if (!done.Wait(timeoutMs))
            {
                op.Cancel();
                throw new TimeoutException("Video trim timed out.");
            }
            if (op.Status == AsyncStatus.Error)
                throw op.ErrorCode ?? new InvalidOperationException("Video trim failed.");
            return op.GetResults();
        }
    }

    public sealed class VideoPreviewForm : Form
    {
        private readonly string _originalPath;
        private string _currentPath;
        private readonly string _saveFolder;
        private readonly ThemePalette _theme;
        private readonly bool _initialClipboardCopied;

        private readonly ElementHost _host;
        private readonly MediaElement _player;
        private readonly System.Windows.Forms.Timer _tickTimer;

        private readonly System.Windows.Forms.Button _playBtn;
        private readonly TrackBar _scrubber;
        private readonly System.Windows.Forms.Label _timeLbl;
        private readonly System.Windows.Forms.CheckBox _loopCheck;
        private readonly System.Windows.Forms.Label _infoLbl;
        private readonly System.Windows.Forms.Label _trimLbl;
        private readonly System.Windows.Forms.Label _statusLbl;

        private readonly System.Windows.Forms.Button _setStartBtn;
        private readonly System.Windows.Forms.Button _setEndBtn;
        private readonly System.Windows.Forms.Button _resetTrimBtn;
        private readonly System.Windows.Forms.Button _exportTrimBtn;

        private readonly System.Windows.Forms.Button _copyBtn;
        private readonly System.Windows.Forms.Button _openFolderBtn;
        private readonly System.Windows.Forms.Button _saveAsBtn;
        private readonly System.Windows.Forms.Button _discardBtn;
        private readonly System.Windows.Forms.Button _doneBtn;

        private bool _mediaLoaded;
        private bool _isPlaying;
        private bool _isDraggingScrubber;
        private bool _isTrimming;
        private TimeSpan _duration = TimeSpan.Zero;
        private TimeSpan _trimStart = TimeSpan.Zero;
        private TimeSpan _trimEnd = TimeSpan.Zero;

        public string CurrentVideoPath { get { return _currentPath; } }
        public bool WasDiscarded { get; private set; }

        public VideoPreviewForm(string videoPath, int framesCount, long approxDurationMs, bool clipboardCopied, string saveFolder, AppSettings settings)
        {
            _originalPath = videoPath;
            _currentPath = videoPath;
            _saveFolder = saveFolder;
            _initialClipboardCopied = clipboardCopied;
            _theme = ThemeManager.Resolve(settings != null ? settings.Theme : ThemeManager.ModeSystem);
            if (approxDurationMs > 0)
            {
                _duration = TimeSpan.FromMilliseconds(approxDurationMs);
                _trimEnd = _duration;
            }

            AutoScaleMode = AutoScaleMode.Dpi;
            Text = "SnipDog — Video Preview & Trim";
            Size = new System.Drawing.Size(880, 620);
            MinimumSize = new System.Drawing.Size(640, 460);
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Segoe UI", 9f);
            KeyPreview = true;
            BackColor = _theme.WindowBg;
            ForeColor = _theme.TextPrimary;

            var root = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 5,
                Padding = new Padding(12)
            };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));            // 0: Info header
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));       // 1: Video viewport
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));            // 2: Playback transport
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));            // 3: Trim controls
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));            // 4: Footer actions
            Controls.Add(root);

            // 0. Info header
            _infoLbl = new System.Windows.Forms.Label
            {
                Dock = DockStyle.Fill,
                AutoSize = true,
                Font = new Font("Segoe UI", 9.5f, System.Drawing.FontStyle.Bold),
                ForeColor = _theme.TextPrimary,
                Margin = new Padding(0, 0, 0, 8)
            };
            root.Controls.Add(_infoLbl, 0, 0);

            // 1. Embedded WPF MediaElement inside ElementHost
            var videoFrame = new System.Windows.Forms.Panel
            {
                Dock = DockStyle.Fill,
                BackColor = System.Drawing.Color.Black,
                Padding = new Padding(1),
                Margin = new Padding(0, 0, 0, 8)
            };
            _player = new MediaElement
            {
                LoadedBehavior = MediaState.Manual,
                UnloadedBehavior = MediaState.Manual,
                ScrubbingEnabled = true,
                Stretch = Stretch.Uniform,
                Volume = 0
            };
            _player.MediaOpened += OnMediaOpened;
            _player.MediaEnded += OnMediaEnded;
            _player.MediaFailed += (s, e) =>
            {
                _statusLbl.Text = "Preview error: " + (e.ErrorException != null ? e.ErrorException.Message : "Could not play MP4.");
            };
            _host = new ElementHost
            {
                Dock = DockStyle.Fill,
                BackColor = System.Drawing.Color.Black,
                Child = _player
            };
            videoFrame.Controls.Add(_host);
            root.Controls.Add(videoFrame, 0, 1);

            // 2. Playback transport bar
            var transport = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                AutoSize = true,
                ColumnCount = 4,
                RowCount = 1,
                Margin = new Padding(0, 0, 0, 6)
            };
            transport.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            transport.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            transport.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            transport.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            transport.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            _playBtn = MakeBtn("Play", true, (s, e) => TogglePlayPause());
            _playBtn.MinimumSize = new System.Drawing.Size(74, 32);

            _scrubber = new TrackBar
            {
                Dock = DockStyle.Fill,
                TickStyle = TickStyle.None,
                Minimum = 0,
                Maximum = 1000,
                Value = 0,
                AutoSize = false,
                Height = 28,
                Margin = new Padding(8, 2, 8, 2)
            };
            _scrubber.MouseDown += (s, e) => { _isDraggingScrubber = true; };
            _scrubber.MouseUp += (s, e) => { _isDraggingScrubber = false; SeekToScrubber(); };
            _scrubber.Scroll += (s, e) => { if (_isDraggingScrubber) UpdateTimeLabelOnly(ScrubberToTime()); };

            _timeLbl = new System.Windows.Forms.Label
            {
                Text = "00:00.0 / 00:00.0",
                AutoSize = true,
                Anchor = AnchorStyles.Right,
                Font = new Font("Consolas", 9f),
                ForeColor = _theme.TextPrimary,
                Margin = new Padding(0, 7, 10, 0)
            };

            _loopCheck = new System.Windows.Forms.CheckBox
            {
                Text = "Loop",
                AutoSize = true,
                Checked = true,
                ForeColor = _theme.TextPrimary,
                Anchor = AnchorStyles.Right,
                Margin = new Padding(0, 5, 0, 0)
            };

            transport.Controls.Add(_playBtn, 0, 0);
            transport.Controls.Add(_scrubber, 1, 0);
            transport.Controls.Add(_timeLbl, 2, 0);
            transport.Controls.Add(_loopCheck, 3, 0);
            root.Controls.Add(transport, 0, 2);

            // 3. Trim bar
            var trimBar = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                AutoSize = true,
                WrapContents = true,
                FlowDirection = System.Windows.Forms.FlowDirection.LeftToRight,
                BackColor = _theme.TopBarBg,
                Padding = new Padding(8, 6, 8, 6),
                Margin = new Padding(0, 0, 0, 8)
            };
            _setStartBtn = MakeBtn("Set Start", false, (s, e) => SetTrimStartHere());
            _setEndBtn = MakeBtn("Set End", false, (s, e) => SetTrimEndHere());
            _resetTrimBtn = MakeBtn("Reset Trim", false, (s, e) => ResetTrim());
            _exportTrimBtn = MakeBtn("Export Trim…", true, async (s, e) => await ExportTrimAsync());
            _exportTrimBtn.Enabled = false;

            _trimLbl = new System.Windows.Forms.Label
            {
                AutoSize = true,
                ForeColor = _theme.TextSecondary,
                Margin = new Padding(10, 8, 4, 0)
            };

            trimBar.Controls.AddRange(new System.Windows.Forms.Control[] { _setStartBtn, _setEndBtn, _resetTrimBtn, _exportTrimBtn, _trimLbl });
            root.Controls.Add(trimBar, 0, 3);

            // 4. Footer actions + status
            var footer = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                AutoSize = true,
                ColumnCount = 2,
                RowCount = 1,
                Margin = new Padding(0)
            };
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            footer.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            var leftBtns = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                AutoSize = true,
                WrapContents = true,
                FlowDirection = System.Windows.Forms.FlowDirection.LeftToRight,
                Margin = new Padding(0)
            };
            _copyBtn = MakeBtn("Copy File", false, (s, e) => CopyCurrentFile());
            _openFolderBtn = MakeBtn("Open Folder", false, (s, e) => OpenContainingFolder());
            _saveAsBtn = MakeBtn("Save As…", false, (s, e) => SaveAsCopy());
            _discardBtn = MakeBtn("Discard", false, (s, e) => DiscardRecording());
            _discardBtn.ForeColor = _theme.ErrorFg;
            _doneBtn = MakeBtn("Done", true, (s, e) => Close());
            leftBtns.Controls.AddRange(new System.Windows.Forms.Control[] { _copyBtn, _openFolderBtn, _saveAsBtn, _discardBtn });

            var rightFlow = new FlowLayoutPanel
            {
                AutoSize = true,
                WrapContents = false,
                FlowDirection = System.Windows.Forms.FlowDirection.RightToLeft,
                Margin = new Padding(0)
            };
            rightFlow.Controls.Add(_doneBtn);

            _statusLbl = new System.Windows.Forms.Label
            {
                AutoSize = true,
                ForeColor = _theme.TextSecondary,
                Margin = new Padding(4, 8, 8, 0),
                Text = clipboardCopied
                    ? "Saved MP4 and copied file to clipboard — ready to Ctrl+V."
                    : "Saved MP4 (clipboard busy — click Copy File to retry)."
            };
            leftBtns.Controls.Add(_statusLbl);

            footer.Controls.Add(leftBtns, 0, 0);
            footer.Controls.Add(rightFlow, 1, 0);
            root.Controls.Add(footer, 0, 4);

            _tickTimer = new System.Windows.Forms.Timer { Interval = 80 };
            _tickTimer.Tick += OnTick;

            UpdateHeaderInfo(framesCount);
            UpdateTrimSummary();
            LoadVideoSource(_currentPath);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Win32.EnableDarkTitleBar(Handle, _theme.IsDark);
        }

        private void LoadVideoSource(string path)
        {
            _mediaLoaded = false;
            _isPlaying = false;
            _playBtn.Text = "Play";
            try
            {
                _player.Stop();
                _player.Close();
                _player.Source = new Uri(path);
                // Start briefly then pause on first frame so user immediately sees thumbnail
                _player.Play();
                _player.Pause();
                _player.Position = TimeSpan.Zero;
            }
            catch (Exception ex)
            {
                _statusLbl.Text = "Could not load video preview: " + ex.Message;
            }
        }

        private void OnMediaOpened(object sender, RoutedEventArgs e)
        {
            _mediaLoaded = true;
            if (_player.NaturalDuration.HasTimeSpan)
            {
                _duration = _player.NaturalDuration.TimeSpan;
                _trimStart = TimeSpan.Zero;
                _trimEnd = _duration;
            }
            _player.Position = TimeSpan.Zero;
            _player.Pause();
            _isPlaying = false;
            _playBtn.Text = "Play";
            UpdateTimeLabelOnly(TimeSpan.Zero);
            UpdateTrimSummary();
            UpdateHeaderInfo(-1);
        }

        private void OnMediaEnded(object sender, RoutedEventArgs e)
        {
            if (_loopCheck.Checked)
            {
                _player.Position = _trimStart;
                _player.Play();
            }
            else
            {
                _player.Pause();
                _player.Position = _trimStart;
                _isPlaying = false;
                _playBtn.Text = "Play";
                _tickTimer.Stop();
                SyncScrubberTo(_trimStart);
            }
        }

        private void OnTick(object sender, EventArgs e)
        {
            if (!_mediaLoaded || _isDraggingScrubber) return;
            TimeSpan pos = _player.Position;
            if (_isPlaying && _trimEnd > _trimStart && pos >= _trimEnd)
            {
                if (_loopCheck.Checked)
                {
                    _player.Position = _trimStart;
                    pos = _trimStart;
                }
                else
                {
                    _player.Pause();
                    _isPlaying = false;
                    _playBtn.Text = "Play";
                    _tickTimer.Stop();
                }
            }
            SyncScrubberTo(pos);
        }

        private void TogglePlayPause()
        {
            if (!_mediaLoaded || _isTrimming) return;
            if (_isPlaying)
            {
                _player.Pause();
                _isPlaying = false;
                _playBtn.Text = "Play";
                _tickTimer.Stop();
            }
            else
            {
                if (_player.Position < _trimStart || _player.Position >= _trimEnd)
                    _player.Position = _trimStart;
                _player.Play();
                _isPlaying = true;
                _playBtn.Text = "Pause";
                _tickTimer.Start();
            }
        }

        private TimeSpan ScrubberToTime()
        {
            if (_duration.TotalMilliseconds <= 0) return TimeSpan.Zero;
            double frac = (double)_scrubber.Value / _scrubber.Maximum;
            return TimeSpan.FromMilliseconds(_duration.TotalMilliseconds * frac);
        }

        private void SeekToScrubber()
        {
            if (!_mediaLoaded) return;
            TimeSpan target = ScrubberToTime();
            _player.Position = target;
            UpdateTimeLabelOnly(target);
        }

        private void SyncScrubberTo(TimeSpan pos)
        {
            if (_duration.TotalMilliseconds > 0)
            {
                int val = (int)Math.Round(Math.Max(0, Math.Min(1, pos.TotalMilliseconds / _duration.TotalMilliseconds)) * _scrubber.Maximum);
                _scrubber.Value = val;
            }
            UpdateTimeLabelOnly(pos);
        }

        private void UpdateTimeLabelOnly(TimeSpan pos)
        {
            _timeLbl.Text = FormatTime(pos) + " / " + FormatTime(_duration);
        }

        private void SetTrimStartHere()
        {
            TimeSpan pos = _mediaLoaded ? _player.Position : ScrubberToTime();
            if (pos >= _trimEnd - TimeSpan.FromMilliseconds(150))
            {
                _statusLbl.Text = "Trim Start must stay at least 0.15s before Trim End.";
                return;
            }
            _trimStart = pos;
            UpdateTrimSummary();
        }

        private void SetTrimEndHere()
        {
            TimeSpan pos = _mediaLoaded ? _player.Position : ScrubberToTime();
            if (pos <= _trimStart + TimeSpan.FromMilliseconds(150))
            {
                _statusLbl.Text = "Trim End must stay at least 0.15s after Trim Start.";
                return;
            }
            _trimEnd = pos;
            UpdateTrimSummary();
        }

        private void ResetTrim()
        {
            _trimStart = TimeSpan.Zero;
            _trimEnd = _duration;
            UpdateTrimSummary();
        }

        private bool IsTrimmed()
        {
            return _duration.TotalMilliseconds > 200
                && (_trimStart.TotalMilliseconds > 50 || (_duration - _trimEnd).TotalMilliseconds > 50);
        }

        private void UpdateTrimSummary()
        {
            TimeSpan sel = _trimEnd > _trimStart ? (_trimEnd - _trimStart) : TimeSpan.Zero;
            _trimLbl.Text = string.Format("Selected: {0} → {1} ({2:0.0}s)",
                FormatTime(_trimStart), FormatTime(_trimEnd), sel.TotalSeconds);
            _exportTrimBtn.Enabled = !_isTrimming && IsTrimmed();
        }

        private async Task ExportTrimAsync()
        {
            if (!IsTrimmed() || _isTrimming) return;

            string suggestedDir = !string.IsNullOrEmpty(_saveFolder) && Directory.Exists(_saveFolder)
                ? _saveFolder
                : Path.GetDirectoryName(_currentPath);
            string stem = Path.GetFileNameWithoutExtension(_currentPath);
            if (!stem.EndsWith("_trimmed", StringComparison.OrdinalIgnoreCase)) stem += "_trimmed";

            string destPath;
            using (var dlg = new SaveFileDialog
            {
                Title = "Save Trimmed MP4",
                Filter = "MP4 Video (*.mp4)|*.mp4",
                InitialDirectory = suggestedDir,
                FileName = stem + ".mp4"
            })
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                destPath = dlg.FileName;
            }

            if (string.Equals(Path.GetFullPath(destPath), Path.GetFullPath(_currentPath), StringComparison.OrdinalIgnoreCase))
            {
                _statusLbl.Text = "Choose a new file name so the original recording stays safe.";
                return;
            }

            SetControlsEnabled(false);
            _isTrimming = true;
            _statusLbl.Text = "Trimming MP4…";

            if (_isPlaying) TogglePlayPause();
            string sourcePath = _currentPath;
            TimeSpan start = _trimStart;
            TimeSpan end = _trimEnd;

            try
            {
                string saved = await VideoTrimmer.TrimMp4Async(sourcePath, destPath, start, end);
                _currentPath = saved;
                bool copied = VideoRecorderController.CopyFileToClipboard(saved);
                _statusLbl.Text = copied
                    ? ("Saved trimmed MP4 & copied file: " + Path.GetFileName(saved))
                    : ("Saved trimmed MP4 (clipboard busy): " + Path.GetFileName(saved));
                LoadVideoSource(_currentPath);
            }
            catch (Exception ex)
            {
                _statusLbl.Text = "Trim error: " + ex.Message;
            }
            finally
            {
                _isTrimming = false;
                SetControlsEnabled(true);
                UpdateTrimSummary();
            }
        }

        private void CopyCurrentFile()
        {
            bool ok = VideoRecorderController.CopyFileToClipboard(_currentPath);
            _statusLbl.Text = ok
                ? ("Copied file to clipboard: " + Path.GetFileName(_currentPath))
                : "Clipboard busy — please try again.";
        }

        private void OpenContainingFolder()
        {
            try
            {
                if (File.Exists(_currentPath))
                {
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = "explorer.exe",
                        Arguments = "/select,\"" + _currentPath + "\"",
                        UseShellExecute = true
                    });
                }
                else
                {
                    string dir = Path.GetDirectoryName(_currentPath);
                    if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
                        Process.Start(new ProcessStartInfo { FileName = dir, UseShellExecute = true });
                }
            }
            catch (Exception ex)
            {
                _statusLbl.Text = "Could not open folder: " + ex.Message;
            }
        }

        private void SaveAsCopy()
        {
            using (var dlg = new SaveFileDialog
            {
                Title = "Save Video Copy As",
                Filter = "MP4 Video (*.mp4)|*.mp4",
                InitialDirectory = Path.GetDirectoryName(_currentPath),
                FileName = Path.GetFileName(_currentPath)
            })
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    File.Copy(_currentPath, dlg.FileName, true);
                    _statusLbl.Text = "Saved copy: " + Path.GetFileName(dlg.FileName);
                }
                catch (Exception ex)
                {
                    _statusLbl.Text = "Save As failed: " + ex.Message;
                }
            }
        }

        private void DiscardRecording()
        {
            var res = System.Windows.Forms.MessageBox.Show(
                this,
                "Delete this recording permanently?\n\n" + Path.GetFileName(_currentPath),
                "Discard Recording",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2);
            if (res != DialogResult.Yes) return;

            _tickTimer.Stop();
            try
            {
                _player.Stop();
                _player.Close();
                _player.Source = null;
            }
            catch { }

            try
            {
                if (File.Exists(_currentPath)) File.Delete(_currentPath);
                if (!string.Equals(_currentPath, _originalPath, StringComparison.OrdinalIgnoreCase) && File.Exists(_originalPath))
                {
                    var delOrig = System.Windows.Forms.MessageBox.Show(
                        this,
                        "Also delete the original untrimmed recording?\n\n" + Path.GetFileName(_originalPath),
                        "Delete Original?",
                        MessageBoxButtons.YesNo,
                        MessageBoxIcon.Question,
                        MessageBoxDefaultButton.Button2);
                    if (delOrig == DialogResult.Yes) File.Delete(_originalPath);
                }
                WasDiscarded = true;
                Close();
            }
            catch (Exception ex)
            {
                _statusLbl.Text = "Could not delete file: " + ex.Message;
            }
        }

        private void SetControlsEnabled(bool enabled)
        {
            _playBtn.Enabled = enabled;
            _scrubber.Enabled = enabled;
            _setStartBtn.Enabled = enabled;
            _setEndBtn.Enabled = enabled;
            _resetTrimBtn.Enabled = enabled;
            _exportTrimBtn.Enabled = enabled && IsTrimmed();
            _copyBtn.Enabled = enabled;
            _openFolderBtn.Enabled = enabled;
            _saveAsBtn.Enabled = enabled;
            _discardBtn.Enabled = enabled;
            _doneBtn.Enabled = enabled;
        }

        private void UpdateHeaderInfo(int framesCount)
        {
            try
            {
                var fi = new FileInfo(_currentPath);
                string sizeStr = fi.Exists
                    ? (fi.Length >= 1024 * 1024 ? string.Format("{0:0.0} MB", fi.Length / (1024.0 * 1024.0)) : string.Format("{0:0.0} KB", fi.Length / 1024.0))
                    : "";
                string dims = (_player.NaturalVideoWidth > 0 && _player.NaturalVideoHeight > 0)
                    ? (_player.NaturalVideoWidth + "×" + _player.NaturalVideoHeight)
                    : "";
                string extra = string.Join(" · ", new[] { dims, FormatTime(_duration), sizeStr, framesCount > 0 ? (framesCount + " frames") : "" });
                _infoLbl.Text = Path.GetFileName(_currentPath) + "  (" + extra.Replace(" ·  · ", " · ").Trim(' ', '·') + ")";
            }
            catch
            {
                _infoLbl.Text = Path.GetFileName(_currentPath);
            }
        }

        private System.Windows.Forms.Button MakeBtn(string text, bool isPrimary, EventHandler onClick)
        {
            var b = new System.Windows.Forms.Button
            {
                Text = text,
                UseMnemonic = false,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                MinimumSize = new System.Drawing.Size(0, 32),
                FlatStyle = FlatStyle.Flat,
                Padding = new Padding(10, 2, 10, 2),
                Margin = new Padding(2, 2, 4, 2),
                Cursor = Cursors.Hand,
                Font = new Font("Segoe UI", 9f, isPrimary ? System.Drawing.FontStyle.Bold : System.Drawing.FontStyle.Regular),
                BackColor = isPrimary ? _theme.PrimaryBg : _theme.ButtonBg,
                ForeColor = isPrimary ? _theme.PrimaryFg : _theme.ButtonFg
            };
            b.FlatAppearance.BorderSize = 1;
            b.FlatAppearance.BorderColor = isPrimary ? _theme.PrimaryBg : _theme.ButtonBorder;
            b.FlatAppearance.MouseOverBackColor = isPrimary ? _theme.PrimaryBg : _theme.ButtonHoverBg;
            b.Click += onClick;
            return b;
        }

        private static string FormatTime(TimeSpan ts)
        {
            if (ts < TimeSpan.Zero) ts = TimeSpan.Zero;
            return string.Format("{0:00}:{1:00}.{2}", (int)ts.TotalMinutes, ts.Seconds, ts.Milliseconds / 100);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Space && !_isTrimming)
            {
                TogglePlayPause();
                e.Handled = true;
                return;
            }
            if (e.KeyCode == Keys.Escape && !_isTrimming)
            {
                Close();
                e.Handled = true;
                return;
            }
            base.OnKeyDown(e);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (_isTrimming)
            {
                e.Cancel = true;
                return;
            }
            _tickTimer.Stop();
            try
            {
                _player.Stop();
                _player.Close();
                _player.Source = null;
            }
            catch { }
            base.OnFormClosing(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _tickTimer.Dispose();
                _host.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
