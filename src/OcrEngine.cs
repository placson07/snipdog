using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Windows.Foundation;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;

namespace SnipDog
{
    public sealed class OcrWordBox
    {
        public string Text { get; set; }
        public RectangleF Bounds { get; set; }
    }

    public sealed class OcrResultData
    {
        public bool Success { get; set; }
        public string Text { get; set; }
        public int LineCount { get; set; }
        public long ElapsedMs { get; set; }
        public string ErrorMessage { get; set; }
        public List<OcrWordBox> Words { get; set; }

        public OcrResultData()
        {
            Text = "";
            ErrorMessage = "";
            Words = new List<OcrWordBox>();
        }
    }

    public sealed class RedactFinding
    {
        public string Category { get; set; }
        public RectangleF Bounds { get; set; }
    }

    public static class PiiDetector
    {
        private static readonly KeyValuePair<string, Regex>[] Patterns = new[]
        {
            new KeyValuePair<string, Regex>("Email", new Regex(@"[A-Za-z0-9._%+\-]+@[A-Za-z0-9.\-]+\.[A-Za-z]{2,}", RegexOptions.Compiled)),
            new KeyValuePair<string, Regex>("API Key", new Regex(@"\b(?:sk-[A-Za-z0-9_\-]{12,}|ghp_[A-Za-z0-9]{16,}|AIza[A-Za-z0-9_\-]{20,}|AKIA[0-9A-Z]{16}|xox[baprs]-[A-Za-z0-9\-]{10,})\b", RegexOptions.Compiled)),
            new KeyValuePair<string, Regex>("Bearer/JWT", new Regex(@"\beyJ[A-Za-z0-9_\-]{10,}\.[A-Za-z0-9_\-]{10,}", RegexOptions.Compiled)),
            new KeyValuePair<string, Regex>("Card/SSN", new Regex(@"\b(?:\d{4}[\s\-]\d{4}[\s\-]\d{4}[\s\-]\d{4}|\d{3}-\d{2}-\d{4})\b", RegexOptions.Compiled)),
            new KeyValuePair<string, Regex>("Phone", new Regex(@"(?:\+?\d{1,3}[\s\-]?)?(?:\(?\d{3,4}\)?[\s\-])\d{3,4}[\s\-]\d{3,4}", RegexOptions.Compiled)),
            new KeyValuePair<string, Regex>("IPv4", new Regex(@"\b(?:(?:25[0-5]|2[0-4]\d|1?\d?\d)\.){3}(?:25[0-5]|2[0-4]\d|1?\d?\d)\b", RegexOptions.Compiled)),
        };

        /// <summary>
        /// Match sensitive patterns on OCR word boxes and adjacent word spans (e.g. split emails/phones).
        /// </summary>
        public static List<RedactFinding> FindSensitiveRegions(IList<OcrWordBox> words, float padPx = 4f)
        {
            var findings = new List<RedactFinding>();
            if (words == null || words.Count == 0) return findings;

            // Check individual words
            for (int i = 0; i < words.Count; i++)
            {
                string t = (words[i].Text ?? "").Trim();
                if (t.Length < 4) continue;
                string cat = MatchCategory(t);
                if (cat != null)
                {
                    var r = words[i].Bounds;
                    r.Inflate(padPx, padPx);
                    findings.Add(new RedactFinding { Category = cat, Bounds = r });
                }
            }

            // Check 2-word and 3-word horizontal windows for spaced phone numbers / cards
            for (int i = 0; i < words.Count; i++)
            {
                for (int span = 2; span <= 4 && i + span <= words.Count; span++)
                {
                    var sb = new StringBuilder();
                    float top = words[i].Bounds.Top;
                    float bottom = words[i].Bounds.Bottom;
                    float left = words[i].Bounds.Left;
                    float right = words[i].Bounds.Right;
                    bool sameLine = true;
                    for (int k = 0; k < span; k++)
                    {
                        var wk = words[i + k];
                        if (k > 0)
                        {
                            var prev = words[i + k - 1].Bounds;
                            float dy = Math.Abs((wk.Bounds.Top + wk.Bounds.Bottom) * 0.5f - (prev.Top + prev.Bottom) * 0.5f);
                            float maxH = Math.Max(prev.Height, wk.Bounds.Height);
                            if (dy > maxH * 0.7f || wk.Bounds.Left < prev.Left - 8f || wk.Bounds.Left - prev.Right > maxH * 3.0f)
                            {
                                sameLine = false;
                                break;
                            }
                            sb.Append(' ');
                        }
                        sb.Append(wk.Text);
                        if (wk.Bounds.Top < top) top = wk.Bounds.Top;
                        if (wk.Bounds.Bottom > bottom) bottom = wk.Bounds.Bottom;
                        if (wk.Bounds.Left < left) left = wk.Bounds.Left;
                        if (wk.Bounds.Right > right) right = wk.Bounds.Right;
                    }
                    if (!sameLine) break;
                    string joined = sb.ToString();
                    string cat = MatchCategory(joined);
                    if (cat == "Phone" || cat == "Card/SSN")
                    {
                        var r = new RectangleF(left, top, right - left, bottom - top);
                        r.Inflate(padPx, padPx);
                        if (!ContainsOverlapping(findings, r))
                        {
                            findings.Add(new RedactFinding { Category = cat, Bounds = r });
                        }
                    }
                }
            }

            return findings;
        }

        public static string MatchCategory(string text)
        {
            if (string.IsNullOrEmpty(text)) return null;
            foreach (var p in Patterns)
            {
                if (p.Value.IsMatch(text)) return p.Key;
            }
            return null;
        }

        private static bool ContainsOverlapping(List<RedactFinding> existing, RectangleF candidate)
        {
            foreach (var f in existing)
            {
                var inter = RectangleF.Intersect(f.Bounds, candidate);
                if (!inter.IsEmpty && inter.Width * inter.Height > candidate.Width * candidate.Height * 0.6f)
                    return true;
            }
            return false;
        }
    }

    public static class SnipDogOcr
    {
        public static bool IsEngineAvailable(out string languageOrError)
        {
            try
            {
                var engine = OcrEngine.TryCreateFromUserProfileLanguages();
                if (engine == null)
                {
                    languageOrError = "No Windows OCR language pack installed.";
                    return false;
                }
                languageOrError = engine.RecognizerLanguage != null ? engine.RecognizerLanguage.LanguageTag : "default";
                return true;
            }
            catch (Exception ex)
            {
                languageOrError = ex.Message;
                return false;
            }
        }

        public static Task<OcrResultData> RecognizeAsync(Bitmap bitmap)
        {
            return Task.Run(() => RecognizeSync(bitmap));
        }

        public static OcrResultData RecognizeSync(Bitmap bitmap)
        {
            var sw = Stopwatch.StartNew();
            var result = new OcrResultData();
            if (bitmap == null || bitmap.Width < 2 || bitmap.Height < 2)
            {
                result.ErrorMessage = "No image to scan.";
                return result;
            }

            try
            {
                var engine = OcrEngine.TryCreateFromUserProfileLanguages();
                if (engine == null)
                {
                    result.ErrorMessage = "No Windows OCR language pack is installed on this PC.";
                    return result;
                }

                // Upscale small images lightly only if tiny? Keep 1:1 to preserve word boxes accurately.
                byte[] pngBytes;
                using (var ms = new MemoryStream())
                {
                    bitmap.Save(ms, ImageFormat.Png);
                    pngBytes = ms.ToArray();
                }

                using (var ras = new InMemoryRandomAccessStream())
                {
                    using (var writer = new DataWriter(ras))
                    {
                        writer.WriteBytes(pngBytes);
                        AwaitOp(writer.StoreAsync());
                        AwaitOp(writer.FlushAsync());
                        writer.DetachStream();
                    }
                    ras.Seek(0);

                    BitmapDecoder decoder = AwaitOp(BitmapDecoder.CreateAsync(ras));
                    SoftwareBitmap softwareBitmap = AwaitOp(decoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied));
                    try
                    {
                        OcrResult ocrResult = AwaitOp(engine.RecognizeAsync(softwareBitmap));
                        var sb = new StringBuilder();
                        int lines = 0;
                        foreach (var line in ocrResult.Lines)
                        {
                            if (lines > 0) sb.AppendLine();
                            sb.Append(line.Text);
                            lines++;
                            foreach (var word in line.Words)
                            {
                                var wr = word.BoundingRect;
                                result.Words.Add(new OcrWordBox
                                {
                                    Text = word.Text,
                                    Bounds = new RectangleF((float)wr.X, (float)wr.Y, (float)wr.Width, (float)wr.Height)
                                });
                            }
                        }

                        result.Text = sb.ToString();
                        result.LineCount = lines;
                        result.Success = true;
                    }
                    finally
                    {
                        softwareBitmap.Dispose();
                    }
                }
            }
            catch (Exception ex)
            {
                result.Success = false;
                result.ErrorMessage = ex.Message;
            }
            finally
            {
                sw.Stop();
                result.ElapsedMs = sw.ElapsedMilliseconds;
            }

            return result;
        }

        private static T AwaitOp<T>(IAsyncOperation<T> op, int timeoutMs = 15000)
        {
            var done = new ManualResetEventSlim(false);
            op.Completed = (info, status) => done.Set();
            if (!done.Wait(timeoutMs))
            {
                op.Cancel();
                throw new TimeoutException("Windows OCR operation timed out.");
            }
            if (op.Status == AsyncStatus.Error)
            {
                throw op.ErrorCode ?? new InvalidOperationException("Windows OCR failed.");
            }
            return op.GetResults();
        }
    }
}
