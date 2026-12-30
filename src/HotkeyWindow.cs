using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace SnipDog
{
    public sealed class SingleInstanceGuard : IDisposable
    {
#if STORE_BUILD
        public const string DefaultMutexName = "Local\\SnipDog_Store_SingleInstance_v1";
        public const string WakeMessageName = "SnipDogStoreWakeMessage";
#else
        public const string DefaultMutexName = "Local\\SnipDog_SingleInstance_v1";
        public const string WakeMessageName = "SnipDogWakeMessage";
#endif

        private readonly string _mutexName;
        private IntPtr _handle = IntPtr.Zero;
        public uint WakeMessageId { get; private set; }

        public SingleInstanceGuard(string mutexName = DefaultMutexName)
        {
            _mutexName = string.IsNullOrEmpty(mutexName) ? DefaultMutexName : mutexName;
            try
            {
                WakeMessageId = Win32.RegisterWindowMessageW(WakeMessageName);
            }
            catch
            {
                WakeMessageId = 0;
            }
        }

        public bool Acquire()
        {
            if (_handle != IntPtr.Zero) return true;
            try
            {
                IntPtr h = Win32.CreateMutexW(IntPtr.Zero, true, _mutexName);
                int err = Marshal.GetLastWin32Error();
                if (h == IntPtr.Zero) return true;
                if (err == Win32.ERROR_ALREADY_EXISTS)
                {
                    Win32.CloseHandle(h);
                    return false;
                }
                _handle = h;
                return true;
            }
            catch
            {
                return true;
            }
        }

        public void NotifyExisting()
        {
            if (WakeMessageId == 0) return;
            try
            {
                Win32.PostMessageW(new IntPtr(Win32.HWND_BROADCAST), WakeMessageId, IntPtr.Zero, IntPtr.Zero);
            }
            catch { }
        }

        public void Release()
        {
            if (_handle == IntPtr.Zero) return;
            try { Win32.CloseHandle(_handle); } catch { }
            _handle = IntPtr.Zero;
        }

        public void Dispose()
        {
            Release();
        }
    }

    public sealed class HotkeyWindow : NativeWindow, IDisposable
    {
        public const int HotkeyCaptureId = 0x51A7;
        public const int HotkeyScrollId = 0x51A8;
        public const int HotkeyRecordId = 0x51A9;
        public const int HotkeyColorPickerId = 0x51AA;

        private readonly uint _wakeMessageId;
        private readonly HashSet<int> _registeredIds = new HashSet<int>();

        public event Action CaptureTriggered;
        public event Action ScrollTriggered;
        public event Action RecordTriggered;
        public event Action ColorPickerTriggered;
        public event Action WakeRequested;

        public HotkeyWindow(uint wakeMessageId = 0)
        {
            _wakeMessageId = wakeMessageId;
            var cp = new CreateParams
            {
                Caption = "SnipDogHotkeySink",
                Style = 0,
                ExStyle = 0,
                X = 0,
                Y = 0,
                Width = 0,
                Height = 0
            };
            CreateHandle(cp);
        }

        public bool IsRegistered { get { return _registeredIds.Count > 0; } }

        public bool RegisterAll(string captureSeq, string scrollSeq, string recordSeq = null, string colorPickerSeq = null)
        {
            List<string> failed;
            return RegisterAll(captureSeq, scrollSeq, recordSeq, colorPickerSeq, out failed);
        }

        public bool RegisterAll(string captureSeq, string scrollSeq, string recordSeq, string colorPickerSeq, out List<string> failedLabels)
        {
            UnregisterAll();
            failedLabels = new List<string>();
            bool ok1 = RegisterChecked(HotkeyCaptureId, captureSeq, "Capture Region", failedLabels);
            bool ok2 = RegisterChecked(HotkeyScrollId, scrollSeq, "Scroll Capture", failedLabels);
            bool ok3 = RegisterChecked(HotkeyRecordId, recordSeq, "Record Video", failedLabels);
            bool ok4 = RegisterChecked(HotkeyColorPickerId, colorPickerSeq, "Color Picker", failedLabels);
            return ok1 || ok2 || ok3 || ok4;
        }

        private bool RegisterChecked(int id, string seq, string label, List<string> failedLabels)
        {
            if (string.IsNullOrWhiteSpace(seq)) return false;
            if (RegisterOne(id, seq)) return true;
            failedLabels.Add(label + " (" + seq.Trim() + ")");
            return false;
        }

        public bool RegisterOne(int id, string seq)
        {
            if (Handle == IntPtr.Zero) return false;
            var spec = AppConfig.ParseHotkey(seq);
            if (!spec.IsValid) return false;
            if (Win32.RegisterHotKey(Handle, id, spec.Modifiers, spec.VirtualKey))
            {
                _registeredIds.Add(id);
                return true;
            }
            return false;
        }

        public void UnregisterAll()
        {
            if (Handle != IntPtr.Zero)
            {
                foreach (int id in _registeredIds)
                {
                    try { Win32.UnregisterHotKey(Handle, id); } catch { }
                }
            }
            _registeredIds.Clear();
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Win32.WM_HOTKEY)
            {
                int id = m.WParam.ToInt32();
                if (id == HotkeyCaptureId && CaptureTriggered != null)
                {
                    CaptureTriggered();
                    return;
                }
                if (id == HotkeyScrollId && ScrollTriggered != null)
                {
                    ScrollTriggered();
                    return;
                }
                if (id == HotkeyRecordId && RecordTriggered != null)
                {
                    RecordTriggered();
                    return;
                }
                if (id == HotkeyColorPickerId && ColorPickerTriggered != null)
                {
                    ColorPickerTriggered();
                    return;
                }
            }
            else if (_wakeMessageId != 0 && (uint)m.Msg == _wakeMessageId)
            {
                if (WakeRequested != null)
                {
                    WakeRequested();
                    return;
                }
            }
            base.WndProc(ref m);
        }

        public void Dispose()
        {
            UnregisterAll();
            if (Handle != IntPtr.Zero)
            {
                DestroyHandle();
            }
        }
    }
}
