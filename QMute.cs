using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace QMute
{
    delegate IntPtr KeyboardProc(int code, IntPtr wParam, IntPtr lParam);

    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            bool created;
            using (var mutex = new Mutex(true, "Local\\QMute_SingleInstance", out created))
            {
                if (!created)
                {
                    NativeMethods.PostMessage((IntPtr)0xFFFF, NativeMethods.WM_SHOWME, IntPtr.Zero, IntPtr.Zero);
                    return;
                }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new MainForm(Array.IndexOf(args, "/minimized") >= 0));
            }
        }
    }

    static class NativeMethods
    {
        public static readonly int WM_SHOWME = RegisterWindowMessage("QMute_Show");

        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int RegisterWindowMessage(string message);
        [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int vKey);
        [DllImport("user32.dll")] public static extern IntPtr SetWindowsHookEx(int hookType, KeyboardProc proc, IntPtr module, uint threadId);
        [DllImport("user32.dll")] public static extern bool UnhookWindowsHookEx(IntPtr hook);
        [DllImport("user32.dll")] public static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr wParam, IntPtr lParam);
        [DllImport("kernel32.dll")] public static extern IntPtr GetModuleHandle(string name);
        [DllImport("kernel32.dll")] public static extern bool Beep(uint frequency, uint duration);
    }

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    class MMDeviceEnumeratorCom { }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int dataFlow, int stateMask, out IntPtr devices);
        [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, int context, IntPtr parameters, [MarshalAs(UnmanagedType.IUnknown)] out object result);
    }

    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioEndpointVolume
    {
        [PreserveSig] int RegisterControlChangeNotify(IntPtr notify);
        [PreserveSig] int UnregisterControlChangeNotify(IntPtr notify);
        [PreserveSig] int GetChannelCount(out uint count);
        [PreserveSig] int SetMasterVolumeLevel(float levelDb, ref Guid context);
        [PreserveSig] int SetMasterVolumeLevelScalar(float level, ref Guid context);
        [PreserveSig] int GetMasterVolumeLevel(out float levelDb);
        [PreserveSig] int GetMasterVolumeLevelScalar(out float level);
        [PreserveSig] int SetChannelVolumeLevel(uint channel, float levelDb, ref Guid context);
        [PreserveSig] int SetChannelVolumeLevelScalar(uint channel, float level, ref Guid context);
        [PreserveSig] int GetChannelVolumeLevel(uint channel, out float levelDb);
        [PreserveSig] int GetChannelVolumeLevelScalar(uint channel, out float level);
        [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid context);
        [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
    }

    static class Mic
    {
        const int eCapture = 1;
        const int eConsole = 0;
        const int CLSCTX_ALL = 23;

        public static bool? Run(bool? set)
        {
            object enumeratorObj = null, deviceObj = null, volumeObj = null;
            try
            {
                var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
                enumeratorObj = enumerator;

                IMMDevice device;
                if (enumerator.GetDefaultAudioEndpoint(eCapture, eConsole, out device) != 0) return null;
                deviceObj = device;

                Guid iid = typeof(IAudioEndpointVolume).GUID;
                if (device.Activate(ref iid, CLSCTX_ALL, IntPtr.Zero, out volumeObj) != 0) return null;
                var volume = (IAudioEndpointVolume)volumeObj;

                Guid context = Guid.Empty;
                if (set.HasValue && volume.SetMute(set.Value, ref context) != 0) return null;

                bool muted;
                if (volume.GetMute(out muted) != 0) return null;
                return muted;
            }
            catch (Exception) { return null; }
            finally { Free(volumeObj); Free(deviceObj); Free(enumeratorObj); }
        }

        static void Free(object o)
        {
            if (o != null && Marshal.IsComObject(o)) Marshal.ReleaseComObject(o);
        }
    }

    class MainForm : Form
    {
        const uint MOD_ALT = 1, MOD_CTRL = 2, MOD_SHIFT = 4, MOD_WIN = 8;
        const string SettingsKey = @"Software\QMute";
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string AppName = "QMute";

        readonly bool startHidden;
        bool firstShowHandled, exiting, beep = true, pushToTalk, talking, held;
        int capturing = -1;
        int lastState = -2;
        uint pendingModifier;
        uint[] mods = { MOD_CTRL | MOD_ALT, MOD_CTRL | MOD_ALT };
        uint[] keys = { (uint)Keys.M, (uint)Keys.T };
        IntPtr hook;
        KeyboardProc keyboardProc;

        NotifyIcon tray;
        ToolStripItem trayToggle;
        Icon iconUnmuted, iconMuted;
        Label status;
        Button btnToggle, btnToggleKey, btnTalkKey;
        CheckBox chkTalk, chkStartup, chkBeep;
        System.Windows.Forms.Timer pollTimer;

        public MainForm(bool startHidden)
        {
            this.startHidden = startHidden;
            keyboardProc = OnKey;
            LoadSettings();

            Font = SystemFonts.MessageBoxFont;
            Text = "QMute";
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(250, 238);

            iconUnmuted = MakeIcon(false);
            iconMuted = MakeIcon(true);

            status = new Label();
            status.Font = new Font(Font.FontFamily, 14f, FontStyle.Bold);
            status.TextAlign = ContentAlignment.MiddleCenter;
            status.SetBounds(12, 10, 226, 38);

            btnToggle = new Button();
            btnToggle.Text = "Toggle mute";
            btnToggle.SetBounds(12, 54, 226, 28);
            btnToggle.Click += delegate { ToggleMute(); };

            btnToggleKey = new Button();
            btnToggleKey.SetBounds(12, 88, 226, 28);
            btnToggleKey.Click += delegate { BeginCapture(0); };

            chkTalk = new CheckBox();
            chkTalk.Text = "Push to talk (replaces toggle)";
            chkTalk.AutoSize = true;
            chkTalk.Location = new Point(14, 126);
            chkTalk.Checked = pushToTalk;
            chkTalk.CheckedChanged += delegate { SetPushToTalk(chkTalk.Checked); };

            btnTalkKey = new Button();
            btnTalkKey.SetBounds(12, 150, 226, 28);
            btnTalkKey.Click += delegate { BeginCapture(1); };

            chkStartup = new CheckBox();
            chkStartup.Text = "Start with Windows (minimized)";
            chkStartup.AutoSize = true;
            chkStartup.Location = new Point(14, 188);
            chkStartup.Checked = GetStartup();
            if (chkStartup.Checked) SetStartup(true);
            chkStartup.CheckedChanged += delegate { SetStartup(chkStartup.Checked); };

            chkBeep = new CheckBox();
            chkBeep.Text = "Beep?";
            chkBeep.AutoSize = true;
            chkBeep.Location = new Point(14, 212);
            chkBeep.Checked = beep;
            chkBeep.CheckedChanged += delegate { beep = chkBeep.Checked; SaveSettings(); };

            Controls.AddRange(new Control[] { status, btnToggle, btnToggleKey, chkTalk, btnTalkKey, chkStartup, chkBeep });

            var menu = new ContextMenuStrip();
            trayToggle = menu.Items.Add("Toggle mute", null, delegate { ToggleMute(); });
            menu.Items.Add("Open", null, delegate { ShowWindow(); });
            menu.Items.Add("Exit", null, delegate { exiting = true; Close(); });

            tray = new NotifyIcon();
            tray.ContextMenuStrip = menu;
            tray.Icon = iconUnmuted;
            tray.Visible = true;
            tray.MouseClick += (s, e) => { if (e.Button == MouseButtons.Left) ToggleMute(); };

            pollTimer = new System.Windows.Forms.Timer();
            pollTimer.Interval = 1500;
            pollTimer.Tick += delegate { Poll(); };
            pollTimer.Start();

            if (pushToTalk) Mic.Run(true);
            UpdateState(Mic.Run(null));
            UpdateControls();
            ShowKeys();
        }

        protected override void SetVisibleCore(bool value)
        {
            if (!firstShowHandled)
            {
                firstShowHandled = true;
                if (startHidden)
                {
                    value = false;
                    if (!IsHandleCreated) CreateHandle();
                }
            }
            base.SetVisibleCore(value);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            if (hook == IntPtr.Zero)
                hook = NativeMethods.SetWindowsHookEx(13, keyboardProc, NativeMethods.GetModuleHandle(null), 0);
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            if (hook != IntPtr.Zero)
            {
                NativeMethods.UnhookWindowsHookEx(hook);
                hook = IntPtr.Zero;
            }
            base.OnHandleDestroyed(e);
        }

        protected override void OnDeactivate(EventArgs e)
        {
            base.OnDeactivate(e);
            if (capturing >= 0) EndCapture(false);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == NativeMethods.WM_SHOWME)
            {
                ShowWindow();
                return;
            }
            base.WndProc(ref m);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (WindowState == FormWindowState.Minimized) Hide();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!exiting && e.CloseReason == CloseReason.UserClosing)
            {
                DialogResult result = AskClose();
                if (result == DialogResult.Abort) exiting = true;
                else
                {
                    e.Cancel = true;
                    if (result == DialogResult.OK) Hide();
                }
            }
            base.OnFormClosing(e);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            pollTimer.Stop();
            if (pushToTalk) Mic.Run(false);
            tray.Visible = false;
            tray.Dispose();
            base.OnFormClosed(e);
        }

        DialogResult AskClose()
        {
            using (var dialog = new Form())
            {
                dialog.Font = Font;
                dialog.Text = "QMute";
                dialog.FormBorderStyle = FormBorderStyle.FixedDialog;
                dialog.StartPosition = FormStartPosition.CenterParent;
                dialog.MinimizeBox = false;
                dialog.MaximizeBox = false;
                dialog.ShowInTaskbar = false;
                dialog.ClientSize = new Size(270, 104);

                var label = new Label();
                label.Text = "Keep the hotkey running in the tray,\nor exit completely?";
                label.AutoSize = true;
                label.Location = new Point(12, 12);

                var minimize = new Button();
                minimize.Text = "Minimize to tray";
                minimize.DialogResult = DialogResult.OK;
                minimize.SetBounds(12, 62, 120, 30);

                var exit = new Button();
                exit.Text = "Exit completely";
                exit.DialogResult = DialogResult.Abort;
                exit.SetBounds(138, 62, 120, 30);

                dialog.Controls.AddRange(new Control[] { label, minimize, exit });
                dialog.AcceptButton = minimize;
                return dialog.ShowDialog(this);
            }
        }

        void ShowWindow()
        {
            WindowState = FormWindowState.Normal;
            Show();
            Activate();
        }

        IntPtr OnKey(int code, IntPtr wParam, IntPtr lParam)
        {
            if (code >= 0)
            {
                uint vk = (uint)Marshal.ReadInt32(lParam);
                int message = wParam.ToInt32();
                bool down = message == 0x100 || message == 0x104;

                if (capturing >= 0)
                {
                    CaptureKey(vk, down);
                    return (IntPtr)1;
                }
                HandleKey(vk, down);
            }
            return NativeMethods.CallNextHookEx(IntPtr.Zero, code, wParam, lParam);
        }

        void HandleKey(uint vk, bool down)
        {
            int id = pushToTalk ? 1 : 0;
            if (vk != keys[id]) return;

            if (down)
            {
                if (held) return;
                if (ModifierName(vk) == null && HeldMods() != mods[id]) return;
                held = true;
                BeginInvoke((MethodInvoker)delegate { if (id == 0) ToggleMute(); else StartTalking(); });
            }
            else if (held)
            {
                held = false;
                if (id == 1) BeginInvoke((MethodInvoker)StopTalking);
            }
        }

        void CaptureKey(uint vk, bool down)
        {
            if (down)
            {
                if (vk == 0x1B) EndCapture(false);
                else if (ModifierName(vk) != null) { if (pendingModifier == 0) pendingModifier = vk; }
                else Bind(vk, HeldMods());
            }
            else if (vk == pendingModifier) Bind(vk, 0);
        }

        void Bind(uint vk, uint newMods)
        {
            mods[capturing] = newMods;
            keys[capturing] = vk;
            EndCapture(true);
        }

        void BeginCapture(int id)
        {
            capturing = id;
            pendingModifier = 0;
            held = false;
            (id == 0 ? btnToggleKey : btnTalkKey).Text = "Press any key...  (Esc = cancel)";
        }

        void EndCapture(bool apply)
        {
            capturing = -1;
            pendingModifier = 0;
            if (apply) SaveSettings();
            ShowKeys();
        }

        void SetMuted(bool muted)
        {
            bool? state = Mic.Run(muted);
            UpdateState(state);
            if (beep && state.HasValue) NativeMethods.Beep(state.Value ? 400u : 900u, 70);
        }

        void ToggleMute()
        {
            if (pushToTalk) return;
            bool? current = Mic.Run(null);
            if (current.HasValue) SetMuted(!current.Value);
        }

        void StartTalking()
        {
            if (!pushToTalk || talking) return;
            talking = true;
            SetMuted(false);
        }

        void StopTalking()
        {
            if (!talking) return;
            talking = false;
            SetMuted(true);
        }

        void Poll()
        {
            if (held && NativeMethods.GetAsyncKeyState((int)keys[pushToTalk ? 1 : 0]) >= 0)
            {
                held = false;
                StopTalking();
            }
            bool? state = Mic.Run(null);
            if (pushToTalk && !talking && state == false) state = Mic.Run(true);
            UpdateState(state);
        }

        void SetPushToTalk(bool on)
        {
            pushToTalk = on;
            talking = false;
            held = false;
            if (on) UpdateState(Mic.Run(true));
            SaveSettings();
            UpdateControls();
        }

        void UpdateControls()
        {
            btnToggle.Enabled = !pushToTalk;
            btnToggleKey.Enabled = !pushToTalk;
            trayToggle.Enabled = !pushToTalk;
            btnTalkKey.Enabled = pushToTalk;
        }

        void UpdateState(bool? muted)
        {
            int state = muted.HasValue ? (muted.Value ? 1 : 0) : -1;
            if (state == lastState) return;
            lastState = state;

            if (state == 1)
            {
                status.Text = "MUTED";
                status.ForeColor = Color.FromArgb(214, 48, 49);
                tray.Text = "QMute: muted";
                tray.Icon = iconMuted;
                Icon = iconMuted;
            }
            else if (state == 0)
            {
                status.Text = "UNMUTED";
                status.ForeColor = Color.FromArgb(39, 174, 96);
                tray.Text = "QMute: unmuted";
                tray.Icon = iconUnmuted;
                Icon = iconUnmuted;
            }
            else
            {
                status.Text = "No input device";
                status.ForeColor = SystemColors.GrayText;
                tray.Text = "QMute: no input device";
                tray.Icon = iconUnmuted;
                Icon = iconUnmuted;
            }
        }

        static bool IsDown(int vk)
        {
            return NativeMethods.GetAsyncKeyState(vk) < 0;
        }

        static uint HeldMods()
        {
            uint result = 0;
            if (IsDown(0x11)) result |= MOD_CTRL;
            if (IsDown(0x12)) result |= MOD_ALT;
            if (IsDown(0x10)) result |= MOD_SHIFT;
            if (IsDown(0x5B) || IsDown(0x5C)) result |= MOD_WIN;
            return result;
        }

        static string ModifierName(uint vk)
        {
            switch (vk)
            {
                case 0xA0: return "Left Shift";
                case 0xA1: return "Right Shift";
                case 0xA2: return "Left Ctrl";
                case 0xA3: return "Right Ctrl";
                case 0xA4: return "Left Alt";
                case 0xA5: return "Right Alt";
                case 0x5B: return "Left Win";
                case 0x5C: return "Right Win";
                default: return null;
            }
        }

        string Describe(int id)
        {
            string name = ModifierName(keys[id]);
            if (name != null) return name;

            string text = "";
            if ((mods[id] & MOD_CTRL) != 0) text += "Ctrl+";
            if ((mods[id] & MOD_ALT) != 0) text += "Alt+";
            if ((mods[id] & MOD_SHIFT) != 0) text += "Shift+";
            if ((mods[id] & MOD_WIN) != 0) text += "Win+";
            return text + (Keys)keys[id];
        }

        void ShowKeys()
        {
            btnToggleKey.Text = "Toggle: " + Describe(0);
            btnTalkKey.Text = "Talk: " + Describe(1);
        }

        static uint ReadUint(RegistryKey key, string name, uint fallback)
        {
            return Convert.ToUInt32(key.GetValue(name, (int)fallback));
        }

        void LoadSettings()
        {
            using (var key = Registry.CurrentUser.OpenSubKey(SettingsKey))
            {
                if (key == null) return;
                mods[0] = ReadUint(key, "ToggleMods", mods[0]);
                keys[0] = ReadUint(key, "ToggleKey", keys[0]);
                mods[1] = ReadUint(key, "TalkMods", mods[1]);
                keys[1] = ReadUint(key, "TalkKey", keys[1]);
                beep = ReadUint(key, "Beep", 1) != 0;
                pushToTalk = ReadUint(key, "PushToTalk", 0) != 0;
            }
        }

        void SaveSettings()
        {
            using (var key = Registry.CurrentUser.CreateSubKey(SettingsKey))
            {
                key.SetValue("ToggleMods", (int)mods[0]);
                key.SetValue("ToggleKey", (int)keys[0]);
                key.SetValue("TalkMods", (int)mods[1]);
                key.SetValue("TalkKey", (int)keys[1]);
                key.SetValue("Beep", beep ? 1 : 0);
                key.SetValue("PushToTalk", pushToTalk ? 1 : 0);
            }
        }

        static bool GetStartup()
        {
            using (var key = Registry.CurrentUser.OpenSubKey(RunKey))
                return key != null && key.GetValue(AppName) != null;
        }

        static void SetStartup(bool on)
        {
            using (var key = Registry.CurrentUser.CreateSubKey(RunKey))
            {
                if (on) key.SetValue(AppName, "\"" + Application.ExecutablePath + "\" /minimized");
                else key.DeleteValue(AppName, false);
            }
        }

        static Icon MakeIcon(bool muted)
        {
            Color color = muted ? Color.FromArgb(214, 48, 49) : Color.FromArgb(39, 174, 96);
            using (var bitmap = new Bitmap(32, 32))
            using (var g = Graphics.FromImage(bitmap))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (var background = new SolidBrush(color)) g.FillEllipse(background, 1, 1, 30, 30);
                using (var white = new SolidBrush(Color.White))
                {
                    g.FillEllipse(white, 12, 6, 8, 8);
                    g.FillRectangle(white, 12, 10, 8, 6);
                    g.FillEllipse(white, 12, 12, 8, 8);
                }
                using (var pen = new Pen(Color.White, 2f))
                {
                    g.DrawArc(pen, 8, 8, 16, 14, 0, 180);
                    g.DrawLine(pen, 16, 22, 16, 25);
                    g.DrawLine(pen, 12, 25, 20, 25);
                }
                if (muted)
                {
                    using (var edge = new Pen(color, 6f)) g.DrawLine(edge, 7, 7, 25, 25);
                    using (var slash = new Pen(Color.White, 3f)) g.DrawLine(slash, 7, 7, 25, 25);
                }
                return Icon.FromHandle(bitmap.GetHicon());
            }
        }
    }
}
