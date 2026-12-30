using System;
using System.Collections.Specialized;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace SnipDog
{
    internal static class MediaFoundation
    {
        public const uint MF_VERSION = 0x00020070;
        public const uint MFSTARTUP_NOSOCKET = 0x1;
        public const uint MFVideoInterlace_Progressive = 2;

        // Verified directly against Windows SDK 10.0.26100.0 headers
        public static readonly Guid MFMediaType_Video = new Guid(0x73646976, 0x0000, 0x0010, 0x80, 0x00, 0x00, 0xAA, 0x00, 0x38, 0x9B, 0x71);
        public static readonly Guid MFVideoFormat_H264 = new Guid(0x34363248, 0x0000, 0x0010, 0x80, 0x00, 0x00, 0xAA, 0x00, 0x38, 0x9B, 0x71);
        public static readonly Guid MFVideoFormat_RGB32 = new Guid(0x00000016, 0x0000, 0x0010, 0x80, 0x00, 0x00, 0xAA, 0x00, 0x38, 0x9B, 0x71);

        public static readonly Guid MF_MT_MAJOR_TYPE = new Guid(0x48eba18e, 0xf8c9, 0x4687, 0xbf, 0x11, 0x0a, 0x74, 0xc9, 0xf9, 0x6a, 0x8f);
        public static readonly Guid MF_MT_SUBTYPE = new Guid(0xf7e34c9a, 0x42e8, 0x4714, 0xb7, 0x4b, 0xcb, 0x29, 0xd7, 0x2c, 0x35, 0xe5);
        public static readonly Guid MF_MT_AVG_BITRATE = new Guid(0x20332624, 0xfb0d, 0x4d9e, 0xbd, 0x0d, 0xcb, 0xf6, 0x78, 0x6c, 0x10, 0x2e);
        public static readonly Guid MF_MT_INTERLACE_MODE = new Guid(0xe2724bb8, 0xe676, 0x4806, 0xb4, 0xb2, 0xa8, 0xd6, 0xef, 0xb4, 0x4c, 0xcd);
        public static readonly Guid MF_MT_FRAME_SIZE = new Guid(0x1652c33d, 0xd6b2, 0x4012, 0xb8, 0x34, 0x72, 0x03, 0x08, 0x49, 0xa3, 0x7d);
        public static readonly Guid MF_MT_FRAME_RATE = new Guid(0xc459a2e8, 0x3d2c, 0x4e44, 0xb1, 0x32, 0xfe, 0xe5, 0x15, 0x6c, 0x7b, 0xb0);
        public static readonly Guid MF_MT_PIXEL_ASPECT_RATIO = new Guid(0xc6376a1e, 0x8d0a, 0x4027, 0xbe, 0x45, 0x6d, 0x9a, 0x0a, 0xd3, 0x9b, 0xb6);
        public static readonly Guid MF_MT_DEFAULT_STRIDE = new Guid(0x644b4e48, 0x1e02, 0x4516, 0xb0, 0xeb, 0xc0, 0x1c, 0xa9, 0xd4, 0x9a, 0xc6);
        public static readonly Guid MF_MT_ALL_SAMPLES_INDEPENDENT = new Guid(0xc9173739, 0x5e56, 0x461c, 0xb7, 0x13, 0x46, 0xfb, 0x99, 0x5c, 0xb9, 0x5f);
        public static readonly Guid MF_READWRITE_ENABLE_HARDWARE_TRANSFORMS = new Guid(0xa634a91c, 0x822b, 0x41b9, 0xa4, 0x94, 0x4d, 0xe4, 0x64, 0x36, 0x12, 0xb0);
        public static readonly Guid MF_SINK_WRITER_DISABLE_THROTTLING = new Guid(0x08b845d8, 0x2b74, 0x4afe, 0x9d, 0x53, 0xbe, 0x16, 0xd2, 0xd5, 0xae, 0x4f);

        public static ulong PackRatio(uint high, uint low)
        {
            return ((ulong)high << 32) | low;
        }

        [DllImport("mfplat.dll", ExactSpelling = true, PreserveSig = true)]
        public static extern int MFStartup(uint version, uint dwFlags);

        [DllImport("mfplat.dll", ExactSpelling = true, PreserveSig = true)]
        public static extern int MFShutdown();

        [DllImport("mfplat.dll", ExactSpelling = true, PreserveSig = true)]
        public static extern int MFCreateMediaType(out IMFMediaType ppMFType);

        [DllImport("mfplat.dll", ExactSpelling = true, PreserveSig = true)]
        public static extern int MFCreateAttributes(out IMFAttributes ppMFAttributes, uint cInitialSize);

        [DllImport("mfplat.dll", ExactSpelling = true, PreserveSig = true)]
        public static extern int MFCreateMemoryBuffer(uint cbMaxLength, out IMFMediaBuffer ppBuffer);

        [DllImport("mfplat.dll", ExactSpelling = true, PreserveSig = true)]
        public static extern int MFCreateSample(out IMFSample ppIMFSample);

        [DllImport("mfreadwrite.dll", ExactSpelling = true, PreserveSig = true)]
        public static extern int MFCreateSinkWriterFromURL(
            [MarshalAs(UnmanagedType.LPWStr)] string pwszOutputURL,
            IntPtr pByteStream,
            IMFAttributes pAttributes,
            out IMFSinkWriter ppSinkWriter);

        // Verified against Windows SDK 10.0.26100.0 mfobjects.h (slots 0..32)
        [ComImport]
        [Guid("2cd2d921-c447-44a7-a13c-4adabfc247e3")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IMFAttributes
        {
            [PreserveSig] int _GetItem();
            [PreserveSig] int _GetItemType();
            [PreserveSig] int _CompareItem();
            [PreserveSig] int _Compare();
            [PreserveSig] int _GetUINT32();
            [PreserveSig] int _GetUINT64();
            [PreserveSig] int _GetDouble();
            [PreserveSig] int _GetGUID();
            [PreserveSig] int _GetStringLength();
            [PreserveSig] int _GetString();
            [PreserveSig] int _GetAllocatedString();
            [PreserveSig] int _GetBlobSize();
            [PreserveSig] int _GetBlob();
            [PreserveSig] int _GetAllocatedBlob();
            [PreserveSig] int _GetUnknown();
            [PreserveSig] int _SetItem();
            [PreserveSig] int _DeleteItem();
            [PreserveSig] int _DeleteAllItems();
            [PreserveSig] int SetUINT32([In, MarshalAs(UnmanagedType.LPStruct)] Guid guidKey, uint unValue);
            [PreserveSig] int SetUINT64([In, MarshalAs(UnmanagedType.LPStruct)] Guid guidKey, ulong unValue);
            [PreserveSig] int SetDouble([In, MarshalAs(UnmanagedType.LPStruct)] Guid guidKey, double fValue);
            [PreserveSig] int SetGUID([In, MarshalAs(UnmanagedType.LPStruct)] Guid guidKey, [In, MarshalAs(UnmanagedType.LPStruct)] Guid guidValue);
            [PreserveSig] int _SetString();
            [PreserveSig] int _SetBlob();
            [PreserveSig] int _SetUnknown();
            [PreserveSig] int _LockStore();
            [PreserveSig] int _UnlockStore();
            [PreserveSig] int _GetCount();
            [PreserveSig] int _GetItemByIndex();
            [PreserveSig] int _CopyAllItems();
        }

        // Verified against Windows SDK 10.0.26100.0 mfobjects.h (GUID only; attributes accessed via IMFAttributes QI)
        [ComImport]
        [Guid("44ae0fa8-ea31-4109-8d2e-4cae4997c555")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IMFMediaType
        {
        }

        // Verified against Windows SDK 10.0.26100.0 mfobjects.h (slots 3..46)
        [ComImport]
        [Guid("c40a00f2-b93a-4d80-ae8c-5a1c634f58e4")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IMFSample
        {
            [PreserveSig] int _a03(); [PreserveSig] int _a04(); [PreserveSig] int _a05();
            [PreserveSig] int _a06(); [PreserveSig] int _a07(); [PreserveSig] int _a08();
            [PreserveSig] int _a09(); [PreserveSig] int _a10(); [PreserveSig] int _a11();
            [PreserveSig] int _a12(); [PreserveSig] int _a13(); [PreserveSig] int _a14();
            [PreserveSig] int _a15(); [PreserveSig] int _a16(); [PreserveSig] int _a17();
            [PreserveSig] int _a18(); [PreserveSig] int _a19(); [PreserveSig] int _a20();
            [PreserveSig] int _a21(); [PreserveSig] int _a22(); [PreserveSig] int _a23();
            [PreserveSig] int _a24(); [PreserveSig] int _a25(); [PreserveSig] int _a26();
            [PreserveSig] int _a27(); [PreserveSig] int _a28(); [PreserveSig] int _a29();
            [PreserveSig] int _a30(); [PreserveSig] int _a31(); [PreserveSig] int _a32();

            [PreserveSig] int GetSampleFlags(out uint pdwSampleFlags);
            [PreserveSig] int SetSampleFlags(uint dwSampleFlags);
            [PreserveSig] int GetSampleTime(out long phnsSampleTime);
            [PreserveSig] int SetSampleTime(long hnsSampleTime);
            [PreserveSig] int GetSampleDuration(out long phnsSampleDuration);
            [PreserveSig] int SetSampleDuration(long hnsSampleDuration);
            [PreserveSig] int GetBufferCount(out uint pcBuffers);
            [PreserveSig] int GetBufferByIndex(uint dwIndex, out IMFMediaBuffer ppBuffer);
            [PreserveSig] int ConvertToContiguousBuffer(out IMFMediaBuffer ppBuffer);
            [PreserveSig] int AddBuffer(IMFMediaBuffer pBuffer);
            [PreserveSig] int RemoveBufferByIndex(uint dwIndex);
            [PreserveSig] int RemoveAllBuffers();
            [PreserveSig] int GetTotalLength(out uint pcbTotalLength);
            [PreserveSig] int CopyToBuffer(IMFMediaBuffer pBuffer);
        }

        // Verified against Windows SDK 10.0.26100.0 mfobjects.h (slots 3..7)
        [ComImport]
        [Guid("045FA593-8799-42b8-BC8D-8968C6453507")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IMFMediaBuffer
        {
            [PreserveSig] int Lock(out IntPtr ppbBuffer, out uint pcbMaxLength, out uint pcbCurrentLength);
            [PreserveSig] int Unlock();
            [PreserveSig] int GetCurrentLength(out uint pcbCurrentLength);
            [PreserveSig] int SetCurrentLength(uint cbCurrentLength);
            [PreserveSig] int GetMaxLength(out uint pcbMaxLength);
        }

        // Verified against Windows SDK 10.0.26100.0 mfreadwrite.h (slots 3..13)
        [ComImport]
        [Guid("3137f1cd-fe5e-4805-a5d8-fb477448cb3d")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IMFSinkWriter
        {
            [PreserveSig] int AddStream(IMFMediaType pTargetMediaType, out uint pdwStreamIndex);
            [PreserveSig] int SetInputMediaType(uint dwStreamIndex, IMFMediaType pInputMediaType, IntPtr pEncodingParameters);
            [PreserveSig] int BeginWriting();
            [PreserveSig] int WriteSample(uint dwStreamIndex, IMFSample pSample);
            [PreserveSig] int SendStreamTick(uint dwStreamIndex, long llTimestamp);
            [PreserveSig] int PlaceMarker(uint dwStreamIndex, IntPtr pContext);
            [PreserveSig] int NotifyEndOfSegment(uint dwStreamIndex);
            [PreserveSig] int Flush(uint dwStreamIndex);
            [PreserveSig] int FinalizeWriting();
            [PreserveSig] int GetServiceForStream(uint dwStreamIndex, [In, MarshalAs(UnmanagedType.LPStruct)] Guid guidService, [In, Out] ref Guid riid, out IntPtr ppvObject);
            [PreserveSig] int GetStatistics(uint dwStreamIndex, IntPtr pStats);
        }

        public static void CheckHr(int hr, string context)
        {
            if (hr < 0)
            {
                throw new COMException(context + " failed (HRESULT 0x" + hr.ToString("X8") + ")", hr);
            }
        }
    }

    public sealed class Mp4VideoWriter : IDisposable
    {
        private bool _mfStarted;
        private MediaFoundation.IMFSinkWriter _writer;
        private uint _streamIndex;
        private readonly int _width;
        private readonly int _height;
        private readonly uint _fps;
        private readonly long _frameDurationHns;
        private bool _finalized;

        public int Width { get { return _width; } }
        public int Height { get { return _height; } }
        public uint Fps { get { return _fps; } }
        public string OutputPath { get; private set; }
        public int FramesWritten { get; private set; }

        public static Size NormalizeEvenSize(Size raw)
        {
            int w = Math.Max(16, raw.Width & ~1);
            int h = Math.Max(16, raw.Height & ~1);
            return new Size(w, h);
        }

        public static uint ComputeRecommendedBitrate(int width, int height, uint fps)
        {
            // Balanced crisp UI text recording bitrate (roughly 1.5 - 8 Mbps)
            double pixelsPerSec = (double)width * height * fps;
            double bits = pixelsPerSec * 0.14;
            if (bits < 1200000) bits = 1200000;
            if (bits > 8000000) bits = 8000000;
            return (uint)bits;
        }

        public Mp4VideoWriter(string outputPath, int width, int height, uint fps = 15, bool enableHardware = true)
        {
            OutputPath = outputPath;
            var norm = NormalizeEvenSize(new Size(width, height));
            _width = norm.Width;
            _height = norm.Height;
            _fps = Math.Max(1u, Math.Min(60u, fps));
            _frameDurationHns = 10000000L / _fps;

            int hr = MediaFoundation.MFStartup(MediaFoundation.MF_VERSION, MediaFoundation.MFSTARTUP_NOSOCKET);
            MediaFoundation.CheckHr(hr, "MFStartup");
            _mfStarted = true;

            try
            {
                InitWriter(outputPath, enableHardware);
            }
            catch
            {
                if (enableHardware)
                {
                    // Retry with pure software MFT (handles VMs / flaky GPU drivers)
                    ReleaseWriter();
                    InitWriter(outputPath, false);
                }
                else
                {
                    Dispose();
                    throw;
                }
            }
        }

        private void InitWriter(string outputPath, bool enableHardware)
        {
            MediaFoundation.IMFAttributes writerAttrs = null;
            MediaFoundation.IMFMediaType outType = null;
            MediaFoundation.IMFMediaType inType = null;
            try
            {
                MediaFoundation.CheckHr(MediaFoundation.MFCreateAttributes(out writerAttrs, 2), "MFCreateAttributes");
                MediaFoundation.CheckHr(writerAttrs.SetUINT32(MediaFoundation.MF_READWRITE_ENABLE_HARDWARE_TRANSFORMS, enableHardware ? 1u : 0u), "SetHWTransforms");
                MediaFoundation.CheckHr(writerAttrs.SetUINT32(MediaFoundation.MF_SINK_WRITER_DISABLE_THROTTLING, 1u), "SetDisableThrottling");

                MediaFoundation.CheckHr(MediaFoundation.MFCreateSinkWriterFromURL(outputPath, IntPtr.Zero, writerAttrs, out _writer), "MFCreateSinkWriterFromURL");

                // Output: H.264 MP4
                MediaFoundation.CheckHr(MediaFoundation.MFCreateMediaType(out outType), "MFCreateMediaType(out)");
                var outAttr = (MediaFoundation.IMFAttributes)outType;
                MediaFoundation.CheckHr(outAttr.SetGUID(MediaFoundation.MF_MT_MAJOR_TYPE, MediaFoundation.MFMediaType_Video), "out.MajorType");
                MediaFoundation.CheckHr(outAttr.SetGUID(MediaFoundation.MF_MT_SUBTYPE, MediaFoundation.MFVideoFormat_H264), "out.Subtype");
                MediaFoundation.CheckHr(outAttr.SetUINT32(MediaFoundation.MF_MT_AVG_BITRATE, ComputeRecommendedBitrate(_width, _height, _fps)), "out.Bitrate");
                MediaFoundation.CheckHr(outAttr.SetUINT32(MediaFoundation.MF_MT_INTERLACE_MODE, MediaFoundation.MFVideoInterlace_Progressive), "out.Interlace");
                MediaFoundation.CheckHr(outAttr.SetUINT64(MediaFoundation.MF_MT_FRAME_SIZE, MediaFoundation.PackRatio((uint)_width, (uint)_height)), "out.FrameSize");
                MediaFoundation.CheckHr(outAttr.SetUINT64(MediaFoundation.MF_MT_FRAME_RATE, MediaFoundation.PackRatio(_fps, 1u)), "out.FrameRate");
                MediaFoundation.CheckHr(outAttr.SetUINT64(MediaFoundation.MF_MT_PIXEL_ASPECT_RATIO, MediaFoundation.PackRatio(1u, 1u)), "out.PAR");

                MediaFoundation.CheckHr(_writer.AddStream(outType, out _streamIndex), "AddStream");

                // Input: RGB32 top-down (matches GDI Format32bppRgb / Argb with positive stride)
                MediaFoundation.CheckHr(MediaFoundation.MFCreateMediaType(out inType), "MFCreateMediaType(in)");
                var inAttr = (MediaFoundation.IMFAttributes)inType;
                MediaFoundation.CheckHr(inAttr.SetGUID(MediaFoundation.MF_MT_MAJOR_TYPE, MediaFoundation.MFMediaType_Video), "in.MajorType");
                MediaFoundation.CheckHr(inAttr.SetGUID(MediaFoundation.MF_MT_SUBTYPE, MediaFoundation.MFVideoFormat_RGB32), "in.Subtype");
                MediaFoundation.CheckHr(inAttr.SetUINT32(MediaFoundation.MF_MT_INTERLACE_MODE, MediaFoundation.MFVideoInterlace_Progressive), "in.Interlace");
                MediaFoundation.CheckHr(inAttr.SetUINT32(MediaFoundation.MF_MT_ALL_SAMPLES_INDEPENDENT, 1u), "in.AllIndependent");
                MediaFoundation.CheckHr(inAttr.SetUINT64(MediaFoundation.MF_MT_FRAME_SIZE, MediaFoundation.PackRatio((uint)_width, (uint)_height)), "in.FrameSize");
                MediaFoundation.CheckHr(inAttr.SetUINT64(MediaFoundation.MF_MT_FRAME_RATE, MediaFoundation.PackRatio(_fps, 1u)), "in.FrameRate");
                MediaFoundation.CheckHr(inAttr.SetUINT64(MediaFoundation.MF_MT_PIXEL_ASPECT_RATIO, MediaFoundation.PackRatio(1u, 1u)), "in.PAR");
                // Negative stride signals bottom-up DIB (default RGB32 expectation across Windows MFTs)
                MediaFoundation.CheckHr(inAttr.SetUINT32(MediaFoundation.MF_MT_DEFAULT_STRIDE, unchecked((uint)(-_width * 4))), "in.DefaultStride");

                MediaFoundation.CheckHr(_writer.SetInputMediaType(_streamIndex, inType, IntPtr.Zero), "SetInputMediaType");
                MediaFoundation.CheckHr(_writer.BeginWriting(), "BeginWriting");
            }
            finally
            {
                ReleaseCom(inType);
                ReleaseCom(outType);
                ReleaseCom(writerAttrs);
            }
        }

        public unsafe void WriteFrame(Bitmap frame, long timestampHns, long durationHns = 0)
        {
            if (_writer == null || _finalized || frame == null) return;
            long dur = durationHns > 0 ? durationHns : _frameDurationHns;
            uint rowBytes = (uint)(_width * 4);
            uint totalBytes = rowBytes * (uint)_height;

            BitmapData data = frame.LockBits(
                new Rectangle(0, 0, Math.Min(frame.Width, _width), Math.Min(frame.Height, _height)),
                ImageLockMode.ReadOnly,
                PixelFormat.Format32bppRgb);

            MediaFoundation.IMFMediaBuffer buffer = null;
            MediaFoundation.IMFSample sample = null;
            try
            {
                MediaFoundation.CheckHr(MediaFoundation.MFCreateMemoryBuffer(totalBytes, out buffer), "MFCreateMemoryBuffer");
                IntPtr dstPtr;
                uint maxLen, curLen;
                MediaFoundation.CheckHr(buffer.Lock(out dstPtr, out maxLen, out curLen), "Buffer.Lock");
                try
                {
                    int copyRowBytes = Math.Min((int)rowBytes, Math.Abs(data.Stride));
                    byte* srcBase = (byte*)data.Scan0;
                    byte* dstBase = (byte*)dstPtr;
                    // Flip top-down GDI rows into bottom-up RGB32 buffer for universal H.264 MFT compatibility
                    for (int y = 0; y < _height; y++)
                    {
                        byte* srcRow = srcBase + (y < data.Height ? y : data.Height - 1) * data.Stride;
                        byte* dstRow = dstBase + (_height - 1 - y) * rowBytes;
                        CopyRow(srcRow, dstRow, copyRowBytes);
                    }
                }
                finally
                {
                    buffer.Unlock();
                }
                MediaFoundation.CheckHr(buffer.SetCurrentLength(totalBytes), "Buffer.SetCurrentLength");

                MediaFoundation.CheckHr(MediaFoundation.MFCreateSample(out sample), "MFCreateSample");
                MediaFoundation.CheckHr(sample.AddBuffer(buffer), "Sample.AddBuffer");
                MediaFoundation.CheckHr(sample.SetSampleTime(timestampHns), "Sample.SetSampleTime");
                MediaFoundation.CheckHr(sample.SetSampleDuration(dur), "Sample.SetSampleDuration");

                MediaFoundation.CheckHr(_writer.WriteSample(_streamIndex, sample), "WriteSample");
                FramesWritten++;
            }
            finally
            {
                frame.UnlockBits(data);
                ReleaseCom(sample);
                ReleaseCom(buffer);
            }
        }

        private static unsafe void CopyRow(byte* src, byte* dst, int byteCount)
        {
            long* sl = (long*)src;
            long* dl = (long*)dst;
            int qwords = byteCount >> 3;
            for (int i = 0; i < qwords; i++) dl[i] = sl[i];
            int rem = qwords << 3;
            for (int i = rem; i < byteCount; i++) dst[i] = src[i];
        }

        public void FinalizeVideo()
        {
            if (_writer == null || _finalized) return;
            _finalized = true;
            MediaFoundation.CheckHr(_writer.FinalizeWriting(), "FinalizeWriting");
        }

        private void ReleaseWriter()
        {
            if (_writer != null)
            {
                ReleaseCom(_writer);
                _writer = null;
            }
        }

        private static void ReleaseCom(object obj)
        {
            if (obj != null && Marshal.IsComObject(obj))
            {
                try { Marshal.ReleaseComObject(obj); } catch { }
            }
        }

        public void Dispose()
        {
            try
            {
                if (_writer != null && !_finalized && FramesWritten > 0)
                {
                    _finalized = true;
                    _writer.FinalizeWriting();
                }
            }
            catch { }
            ReleaseWriter();
            if (_mfStarted)
            {
                _mfStarted = false;
                try { MediaFoundation.MFShutdown(); } catch { }
            }
        }
    }

    public sealed class VideoRecorderController : IDisposable
    {
        private const int TargetFps = 15;
        private readonly System.Windows.Forms.Timer _uiTimer;
        private Rectangle _targetRect;
        private string _outputPath;
        private bool _active;
        private bool _recording;
        private bool _paused;
        private volatile bool _stopRequested;
        private volatile bool _cancelRequested;
        private volatile bool _pausedFlag;
        private bool _finalizing;
        private long _elapsedMs;
        private int _framesCount;
        private Thread _worker;
        private string _workerError;

        private BorderOverlayForm _border;
        private ControlBarForm _bar;
        private Label _statusLbl;
        private Button _primaryBtn;
        private Button _pauseBtn;
        private Button _cancelBtn;

        public bool IsActive { get { return _active; } }
        // path, frames, durationMs, clipboardCopied
        public event Action<string, int, long, bool> RecordingCompleted;
        public event Action<string> RecordingCancelled;
        public event Action<string> RecordingFailed;

        public VideoRecorderController()
        {
            _uiTimer = new System.Windows.Forms.Timer { Interval = 100 };
            _uiTimer.Tick += OnUiTick;
        }

        public static bool CopyFileToClipboard(string filePath)
        {
            if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath)) return false;
            for (int attempt = 0; attempt < 3; attempt++)
            {
                try
                {
                    var list = new StringCollection();
                    list.Add(filePath);
                    Clipboard.SetFileDropList(list);
                    return true;
                }
                catch
                {
                    if (attempt < 2) Thread.Sleep(25);
                }
            }
            return false;
        }

        public void Prepare(Rectangle rawRegion, string targetDirectory, string filenameFormat = null)
        {
            StopInternal();
            var even = Mp4VideoWriter.NormalizeEvenSize(rawRegion.Size);
            _targetRect = new Rectangle(rawRegion.Left, rawRegion.Top, even.Width, even.Height);
            _outputPath = Path.Combine(targetDirectory, AppConfig.MakeVideoFilename(targetDirectory, null, filenameFormat));
            _active = true;
            _recording = false;
            _paused = false;
            _pausedFlag = false;
            _stopRequested = false;
            _cancelRequested = false;
            _finalizing = false;
            _elapsedMs = 0;
            _framesCount = 0;
            _workerError = null;

            Win32.ClearKeyState(Win32.VK_ESCAPE);
            Win32.ClearKeyState(Win32.VK_RETURN);

            ShowOverlayUi();
            _uiTimer.Start();
        }

        public void StartRecording()
        {
            if (!_active || _recording) return;
            _recording = true;
            _paused = false;
            _pausedFlag = false;
            _stopRequested = false;
            _cancelRequested = false;
            _workerError = null;

            Win32.ClearKeyState(Win32.VK_ESCAPE);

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
            if (_pauseBtn != null)
            {
                _pauseBtn.Visible = true;
                _pauseBtn.Text = "Pause";
            }
            if (_cancelBtn != null)
            {
                _cancelBtn.Text = "Discard";
            }
            UpdateStatus();

            var rect = _targetRect;
            string outPath = _outputPath;
            _worker = new Thread(() => WorkerLoop(rect, outPath))
            {
                IsBackground = true,
                Name = "SnipDog-Mp4Recorder"
            };
            _worker.SetApartmentState(ApartmentState.MTA);
            _worker.Start();
        }

        private void TogglePause()
        {
            if (!_recording) return;
            _paused = !_paused;
            _pausedFlag = _paused;
            if (_pauseBtn != null) _pauseBtn.Text = _paused ? "Resume" : "Pause";
            if (_border != null)
            {
                _border.BorderColor = _paused ? ColorTranslator.FromHtml("#F59E0B") : ColorTranslator.FromHtml("#E53935");
                _border.Invalidate();
            }
            UpdateStatus();
        }

        private void WorkerLoop(Rectangle rect, string outPath)
        {
            Mp4VideoWriter writer = null;
            Bitmap frame = null;
            try
            {
                writer = new Mp4VideoWriter(outPath, rect.Width, rect.Height, TargetFps, true);
                frame = new Bitmap(rect.Width, rect.Height, PixelFormat.Format32bppRgb);
                var sw = new Stopwatch();
                long totalPausedMs = 0;
                long pauseStartMs = 0;
                long targetIntervalMs = Math.Max(30, 1000 / TargetFps);
                long lastTimestampHns = -1;
                long frameDurHns = 10000000L / TargetFps;

                sw.Start();
                while (!_stopRequested && !_cancelRequested)
                {
                    if (_pausedFlag)
                    {
                        if (pauseStartMs == 0) pauseStartMs = sw.ElapsedMilliseconds;
                        Thread.Sleep(25);
                        continue;
                    }
                    else if (pauseStartMs != 0)
                    {
                        totalPausedMs += (sw.ElapsedMilliseconds - pauseStartMs);
                        pauseStartMs = 0;
                    }

                    long loopStart = sw.ElapsedMilliseconds;
                    long activeMs = Math.Max(0, loopStart - totalPausedMs);

                    using (var g = Graphics.FromImage(frame))
                    {
                        g.CopyFromScreen(rect.Left, rect.Top, 0, 0, rect.Size, CopyPixelOperation.SourceCopy);

                        // Subtle cursor ring indicator when cursor is inside the recorded area
                        var cur = Cursor.Position;
                        if (rect.Contains(cur))
                        {
                            int cx = cur.X - rect.Left;
                            int cy = cur.Y - rect.Top;
                            g.SmoothingMode = SmoothingMode.AntiAlias;
                            using (var halo = new SolidBrush(Color.FromArgb(75, 253, 224, 71)))
                            using (var ring = new Pen(Color.FromArgb(190, 17, 24, 39), 1.5f))
                            {
                                g.FillEllipse(halo, cx - 8, cy - 8, 16, 16);
                                g.DrawEllipse(ring, cx - 8, cy - 8, 16, 16);
                            }
                        }
                    }

                    long tsHns = activeMs * 10000L;
                    if (tsHns <= lastTimestampHns) tsHns = lastTimestampHns + frameDurHns;
                    writer.WriteFrame(frame, tsHns, frameDurHns);
                    lastTimestampHns = tsHns;

                    Interlocked.Exchange(ref _elapsedMs, activeMs);
                    Interlocked.Increment(ref _framesCount);

                    long spent = sw.ElapsedMilliseconds - loopStart;
                    int sleepMs = (int)(targetIntervalMs - spent);
                    if (sleepMs > 0) Thread.Sleep(sleepMs);
                }

                if (!_cancelRequested && writer.FramesWritten > 0)
                {
                    writer.FinalizeVideo();
                }
            }
            catch (Exception ex)
            {
                _workerError = ex.Message;
            }
            finally
            {
                if (frame != null) frame.Dispose();
                if (writer != null) writer.Dispose();
            }
        }

        private void OnUiTick(object sender, EventArgs e)
        {
            if (!_active) return;

            if (_finalizing)
            {
                if (_worker == null || !_worker.IsAlive)
                {
                    CompleteFinalization();
                }
                return;
            }

            if (Win32.WasKeyPressedOrDown(Win32.VK_ESCAPE))
            {
                if (_recording) Finish();
                else Cancel();
                return;
            }

            if (!_recording && Win32.WasKeyPressedOrDown(Win32.VK_RETURN))
            {
                StartRecording();
                return;
            }

            if (_recording)
            {
                if (!string.IsNullOrEmpty(_workerError))
                {
                    string err = _workerError;
                    StopInternal();
                    TryDelete(_outputPath);
                    if (RecordingFailed != null) RecordingFailed("Video error: " + err);
                    return;
                }
                UpdateStatus();
            }
        }

        public void Finish()
        {
            if (!_active || _finalizing) return;
            if (!_recording) { Cancel(); return; }

            _finalizing = true;
            _stopRequested = true;
            if (_statusLbl != null) _statusLbl.Text = "Saving MP4…";
            if (_primaryBtn != null) _primaryBtn.Enabled = false;
            if (_pauseBtn != null) _pauseBtn.Enabled = false;
            if (_cancelBtn != null) _cancelBtn.Enabled = false;

            if (_worker == null || !_worker.IsAlive)
            {
                CompleteFinalization();
            }
        }

        private void CompleteFinalization()
        {
            _uiTimer.Stop();
            string path = _outputPath;
            int frames = _framesCount;
            long durMs = _elapsedMs;
            string err = _workerError;

            HideOverlayUi();
            _active = false;
            _recording = false;
            _finalizing = false;
            _worker = null;

            if (!string.IsNullOrEmpty(err))
            {
                TryDelete(path);
                if (RecordingFailed != null) RecordingFailed("Video error: " + err);
                return;
            }

            if (frames == 0 || !File.Exists(path))
            {
                TryDelete(path);
                if (RecordingCancelled != null) RecordingCancelled("No video frames recorded.");
                return;
            }

            bool clipboardOk = CopyFileToClipboard(path);
            if (RecordingCompleted != null) RecordingCompleted(path, frames, durMs, clipboardOk);
        }

        public void Cancel()
        {
            if (_finalizing) return;
            if (_recording)
            {
                bool wasPaused = _paused;
                _pausedFlag = true;
                var res = MessageBox.Show(
                    _bar,
                    "Discard this recording permanently?",
                    "Discard Recording",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning,
                    MessageBoxDefaultButton.Button2);
                if (res != DialogResult.Yes)
                {
                    _pausedFlag = wasPaused;
                    return;
                }
            }
            bool wasRecording = _recording;
            string path = _outputPath;
            StopInternal();
            if (wasRecording) TryDelete(path);
            if (RecordingCancelled != null) RecordingCancelled(wasRecording ? "Recording discarded." : "Video recording cancelled.");
        }

        private void StopInternal()
        {
            _cancelRequested = true;
            _stopRequested = true;
            _uiTimer.Stop();
            if (_worker != null && _worker.IsAlive)
            {
                _worker.Join(2500);
            }
            _worker = null;
            _active = false;
            _recording = false;
            _paused = false;
            _pausedFlag = false;
            _finalizing = false;
            HideOverlayUi();
        }

        private static void TryDelete(string path)
        {
            try
            {
                if (!string.IsNullOrEmpty(path) && File.Exists(path)) File.Delete(path);
            }
            catch { }
        }

        private void UpdateStatus()
        {
            if (_statusLbl == null) return;
            if (!_recording)
            {
                _statusLbl.Text = string.Format("Ready {0}×{1} · No audio", _targetRect.Width, _targetRect.Height);
                return;
            }
            long ms = Interlocked.Read(ref _elapsedMs);
            var ts = TimeSpan.FromMilliseconds(ms);
            string timeText = string.Format("{0:00}:{1:00}", (int)ts.TotalMinutes, ts.Seconds);
            _statusLbl.Text = _paused
                ? ("⏸ PAUSED · " + timeText)
                : ("● REC " + timeText + " · " + _targetRect.Width + "×" + _targetRect.Height);
        }

        private void ShowOverlayUi()
        {
            HideOverlayUi();

            _border = new BorderOverlayForm
            {
                Location = new Point(_targetRect.Left - 3, _targetRect.Top - 3),
                Size = new Size(_targetRect.Width + 6, _targetRect.Height + 6),
                BorderColor = ColorTranslator.FromHtml("#3B82F6")
            };
            _border.Show();
            try { Win32.SetWindowDisplayAffinity(_border.Handle, Win32.WDA_EXCLUDEFROMCAPTURE); } catch { }

            var screen = Screen.FromRectangle(_targetRect).WorkingArea;

            _bar = new ControlBarForm
            {
                FormBorderStyle = FormBorderStyle.None,
                StartPosition = FormStartPosition.Manual,
                TopMost = true,
                ShowInTaskbar = false,
                BackColor = ColorTranslator.FromHtml("#181B20"),
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink
            };

            var statusFont = new Font("Segoe UI", 9f, FontStyle.Bold);
            // Measure worst-case text width at current monitor DPI so Ready / REC labels never clip at 125–200%
            Size measuredReady = TextRenderer.MeasureText("Ready 3840×2160 · No audio", statusFont);
            Size measuredRec = TextRenderer.MeasureText("● REC 59:59 · 3840×2160", statusFont);
            int statusW = Math.Max(measuredReady.Width, measuredRec.Width) + 12;
            int btnH = Math.Max(30, TextRenderer.MeasureText("Start (Enter)", statusFont).Height + 12);

            var row = new FlowLayoutPanel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                Padding = new Padding(10, 6, 8, 6),
                Margin = new Padding(0),
                BackColor = ColorTranslator.FromHtml("#181B20")
            };

            _statusLbl = new Label
            {
                AutoSize = false,
                Size = new Size(statusW, btnH),
                TextAlign = ContentAlignment.MiddleLeft,
                ForeColor = ColorTranslator.FromHtml("#F3F4F6"),
                Font = statusFont,
                Margin = new Padding(0, 0, 8, 0)
            };

            _primaryBtn = MakeBarBtn("Start (Enter)", "#2563EB", btnH, (s, e) =>
            {
                if (_recording) Finish();
                else StartRecording();
            });
            _pauseBtn = MakeBarBtn("Pause", "#475569", btnH, (s, e) => TogglePause());
            _pauseBtn.Visible = false;
            _cancelBtn = MakeBarBtn("Cancel", "#374151", btnH, (s, e) => Cancel());

            row.Controls.Add(_statusLbl);
            row.Controls.Add(_primaryBtn);
            row.Controls.Add(_pauseBtn);
            row.Controls.Add(_cancelBtn);
            _bar.Controls.Add(row);

            UpdateStatus();
            Size barSize = _bar.GetPreferredSize(Size.Empty);
            int bx = _targetRect.Left + (_targetRect.Width - barSize.Width) / 2;
            if (bx < screen.Left + 8) bx = screen.Left + 8;
            if (bx + barSize.Width > screen.Right - 8) bx = screen.Right - barSize.Width - 8;

            int by = _targetRect.Bottom + 10;
            if (by + barSize.Height > screen.Bottom - 8)
            {
                by = _targetRect.Top - barSize.Height - 10;
                if (by < screen.Top + 8) by = screen.Bottom - barSize.Height - 12;
            }
            _bar.Location = new Point(bx, by);
            _bar.Show();
            try { Win32.SetWindowDisplayAffinity(_bar.Handle, Win32.WDA_EXCLUDEFROMCAPTURE); } catch { }
        }

        private static Button MakeBarBtn(string text, string hexBg, int height, EventHandler onClick)
        {
            var b = new Button
            {
                Text = text,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                MinimumSize = new Size(72, height),
                Padding = new Padding(10, 2, 10, 2),
                FlatStyle = FlatStyle.Flat,
                BackColor = ColorTranslator.FromHtml(hexBg),
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
                Cursor = Cursors.Hand,
                Margin = new Padding(2, 0, 2, 0)
            };
            b.FlatAppearance.BorderSize = 0;
            b.Click += onClick;
            return b;
        }

        private void HideOverlayUi()
        {
            if (_bar != null) { try { _bar.Close(); _bar.Dispose(); } catch { } _bar = null; }
            if (_border != null) { try { _border.Close(); _border.Dispose(); } catch { } _border = null; }
            _statusLbl = null;
            _primaryBtn = null;
            _pauseBtn = null;
            _cancelBtn = null;
        }

        public void Dispose()
        {
            StopInternal();
            _uiTimer.Dispose();
        }

        private sealed class BorderOverlayForm : Form
        {
            public Color BorderColor = ColorTranslator.FromHtml("#3B82F6");

            public BorderOverlayForm()
            {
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
                    cp.ExStyle |= Win32.WS_EX_TOOLWINDOW | Win32.WS_EX_TOPMOST | Win32.WS_EX_NOACTIVATE | Win32.WS_EX_TRANSPARENT;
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

        private sealed class ControlBarForm : Form
        {
            protected override bool ShowWithoutActivation { get { return true; } }

            protected override CreateParams CreateParams
            {
                get
                {
                    var cp = base.CreateParams;
                    cp.ExStyle |= Win32.WS_EX_TOOLWINDOW | Win32.WS_EX_TOPMOST | Win32.WS_EX_NOACTIVATE;
                    return cp;
                }
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                base.OnPaint(e);
                using (var p = new Pen(Color.FromArgb(65, 255, 255, 255), 1f))
                {
                    e.Graphics.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
                }
            }
        }
    }
}
