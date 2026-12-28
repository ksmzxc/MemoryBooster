using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace MemoryBooster
{
    partial class MainForm : Form
    {
        const int HotkeyId = 1;
        const int W = 460, H = 700;

        class HotZone
        {
            public string Id;
            public RectangleF R;
            public Action Click;
        }

        readonly Settings settings;
        readonly float scale;
        readonly FloatingBall ball;
        readonly NotifyIcon tray;
        readonly ContextMenuStrip menu;
        readonly Font menuFont;
        readonly ToolStripMenuItem ballItem, lockBallItem, autoItem;
        readonly Timer refresh = new Timer();
        readonly Timer anim = new Timer();

        MemoryInfo current;
        readonly Stopwatch uptime = Stopwatch.StartNew();
        readonly List<Sample> history = new List<Sample>();
        struct Sample { public long Seconds; public int Value; }
        float shown, spin;
        readonly Dictionary<string, float> knobs = new Dictionary<string, float>();
        readonly Dictionary<string, float> knobTargets = new Dictionary<string, float>();
        bool busy, startHidden, hotkeyRegistered, autoStart, recording;
        volatile bool exiting;
        int tab;
        List<HotZone> regions = new List<HotZone>();
        string hover, pressed;
        PointF mouse = new PointF(-1, -1);

        string resultText = "优先整理空闲后台应用，跳过近期使用的程序";
        string followup = "";
        bool saveWarning, fullScreen, samplingFailed;
        Color resultColor = Theme.Muted;
        string hotkeyText = "";
        Color hotkeyColor = Theme.Muted;
        Bitmap background;
        bool backgroundOverview;

        // 自动加速与统计
        const int AutoSustainSeconds = 10;
        long overSince = -1, lastRun = -1;
        DateTime lastBoost = DateTime.MinValue;
        int autoCount;

        public MainForm(Settings settings, bool startHidden)
        {
            this.settings = settings;
            Theme.Apply(settings.Appearance, settings.Mode);
            resultColor = procColor = Theme.Muted;
            resultText = ModeHint();
            this.startHidden = startHidden;
            using (var g = CreateGraphics()) scale = g.DpiX / 96f;
            float ballScale = scale;
            int avail = Screen.PrimaryScreen.WorkingArea.Height - 20;
            if (H * scale > avail) scale = avail / (float)H;
            scale = Math.Min(scale, (Screen.PrimaryScreen.WorkingArea.Width - 10) / (float)W);

            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Text = "内存加速";
            FormBorderStyle = FormBorderStyle.None;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.None;
            ClientSize = new Size(S(W), S(H));
            BackColor = Theme.Bg;
            Icon = MakeIcon();
            KeyPreview = true;
            InitSearch();

            try { autoStart = Settings.AutoStart; } catch (Exception) { }

            menuFont = new Font(Theme.UiFont, 9.5f);
            menu = new ContextMenuStrip { Renderer = new DarkMenuRenderer(), Font = menuFont, BackColor = Theme.Panel };
            menu.Items.Add("立即加速", null, delegate { Boost(); });
            menu.Items.Add("打开主界面", null, delegate { ShowMain(); });
            ballItem = new ToolStripMenuItem("显示悬浮球", null, delegate { SetBall(!settings.ShowBall); });
            menu.Items.Add(ballItem);
            lockBallItem = new ToolStripMenuItem("锁定悬浮球位置", null, delegate { SetLockBall(!settings.LockBall); });
            menu.Items.Add(lockBallItem);
            autoItem = new ToolStripMenuItem("自动加速", null, delegate { SetAutoBoost(!settings.AutoBoost); });
            menu.Items.Add(autoItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("退出", null, delegate { Exit(); });
            foreach (ToolStripItem it in menu.Items)
                if (!(it is ToolStripSeparator)) it.Padding = new Padding(0, S(3), S(8), S(3));

            tray = new NotifyIcon { Icon = Icon, Text = "内存加速", ContextMenuStrip = menu, Visible = true };
            tray.MouseClick += (s, e) => { if (e.Button == MouseButtons.Left) ShowMain(); };

            ball = new FloatingBall(ballScale);
            ball.Configure(settings);
            if (settings.BallPos.X == int.MinValue)
            {
                var wa = Screen.PrimaryScreen.WorkingArea;
                ball.Location = new Point(wa.Right - ball.Width - S(24), wa.Top + wa.Height / 3);
            }
            else ball.Location = settings.BallPos;
            ball.ClampToScreen();
            ball.Clicked += Boost;
            ball.MiddleClicked += ShowMain;
            ball.Moved += delegate { settings.BallPos = ball.Location; SaveSettings(); };
            ball.MenuRequested += delegate
            {
                Native.SetForegroundWindow(Handle);
                menu.Show(Cursor.Position);
            };
            ballItem.Checked = settings.ShowBall;
            lockBallItem.Checked = settings.LockBall;
            autoItem.Checked = settings.Mode != 2 && settings.AutoBoost;
            menu.Items[0].Text = settings.Mode == 2 ? "选择应用" : "立即加速";

            autoItem.Enabled = settings.Mode != 2;
            RegisterCurrentHotkey();

            anim.Interval = 16;
            anim.Tick += delegate { Animate(); };

            refresh.Interval = 1000;
            refresh.Tick += delegate { Tick(); };
            refresh.Start();
            ObserveForeground();
            UpdateMemory(true);
            fullScreen = Booster.IsFullscreenBusy();
            UpdateBallVisibility();
            if (settings.LoadFailed) tray.ShowBalloonTip(5000, Text, "读取配置失败，自动加速已暂停，原文件将保留。", ToolTipIcon.Warning);
        }

        int S(int v) { return (int)Math.Round(v * scale); }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.Style |= 0x20000;      // WS_MINIMIZEBOX，允许从任务栏最小化
                cp.ClassStyle |= 0x20000; // CS_DROPSHADOW
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try
            {
                int round = 2;
                Native.DwmSetWindowAttribute(Handle, 33, ref round, 4);
                int border = ColorTranslator.ToWin32(Theme.Mix(Theme.Bg, Theme.Accent, .23f));
                Native.DwmSetWindowAttribute(Handle, 34, ref border, 4);
            }
            catch (Exception) { }
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (Visible) { ObserveForeground(); shown = 0; anim.Start(); if (tab == 1) RefreshProcesses(); }
            else { anim.Stop(); StopRecording(); }
        }

        protected override void OnDeactivate(EventArgs e)
        {
            base.OnDeactivate(e);
            StopRecording();
        }

        void Animate()
        {
            bool moving = false;
            float target = current.Percent;
            if (Math.Abs(shown - target) > 0.05f) { shown += (target - shown) * 0.12f; moving = true; }
            else shown = target;

            foreach (var id in new List<string>(knobs.Keys))
            {
                float v = knobs[id], t = knobTargets[id];
                if (Math.Abs(v - t) < 0.01f) knobs[id] = t;
                else { knobs[id] = v + (t - v) * 0.25f; moving = true; }
            }

            if (busy && tab == 0 && WindowState != FormWindowState.Minimized) { spin = (spin + 7) % 360; moving = true; }
            Invalidate();
            if (!moving) anim.Stop();
        }

        void Kick() { if (Visible && !anim.Enabled) anim.Start(); Invalidate(); }

        void SetBall(bool on)
        {
            settings.ShowBall = on;
            ballItem.Checked = on;
            UpdateBallVisibility();
            SaveSettings();
            Invalidate();
        }

        void SetLockBall(bool on)
        {
            settings.LockBall = on;
            ball.Locked = on;
            lockBallItem.Checked = on;
            SaveSettings();
            Invalidate();
        }

        void SetSkipFullscreen(bool on)
        {
            if (automaticRunning) cancelBatch = true;
            settings.SkipFullscreen = on;
            overSince = -1;
            SaveSettings();
            Invalidate();
        }

        void SafeBeginInvoke(Action action)
        {
            if (exiting || IsDisposed || !IsHandleCreated) return;
            try { BeginInvoke(action); }
            catch (ObjectDisposedException) { }
            catch (InvalidOperationException) { }
        }

        void SetAutoStart(bool on)
        {
            try { Settings.AutoStart = on; autoStart = on; }
            catch (Exception ex) { MessageBox.Show(this, "设置开机启动失败：" + ex.Message, Text); }
            Invalidate();
        }

        void SetAutoBoost(bool on)
        {
            if (settings.Mode == 2) return;
            if (!on && automaticRunning) cancelBatch = true;
            settings.AutoBoost = on;
            autoItem.Checked = on;
            overSince = -1;
            SaveSettings();
            Invalidate();
        }

        void SwitchTab(int t)
        {
            if (tab == t) return;
            StopRecording();
            tab = t;
            search.Visible = t == 1;
            if (t == 1) RefreshProcesses();
            else { Focus(); if (t == 0) Kick(); }
            Invalidate();
        }

        // ---------- 绘制框架 ----------

        void BuildBackground()
        {
            if (background != null) background.Dispose();
            backgroundOverview = tab == 0;
            background = new Bitmap(ClientSize.Width, ClientSize.Height);
            using (var g = Graphics.FromImage(background))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.ScaleTransform(scale, scale);
                var all = new RectangleF(0, 0, W, H);
                using (var b = new LinearGradientBrush(all, Theme.Bg2, Theme.Bg, 90f)) g.FillRectangle(b, all);
                DrawModeBackground(g, backgroundOverview);
            }
        }

        protected override void OnPaintBackground(PaintEventArgs e) { }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (ClientSize.Width <= 0 || ClientSize.Height <= 0) return;
            if (background == null || background.Size != ClientSize || backgroundOverview != (tab == 0)) BuildBackground();
            var g = e.Graphics;
            g.DrawImageUnscaled(background, 0, 0);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.ScaleTransform(scale, scale);

            regions = new List<HotZone>();
            DrawTitle(g);
            DrawTabs(g);
            if (tab == 0) DrawOverview(g);
            else if (tab == 1) DrawProcesses(g);
            else DrawSettings(g);
        }

        bool Zone(string id, RectangleF r, Action click)
        {
            regions.Add(new HotZone { Id = id, R = r, Click = click });
            return hover == id;
        }

        void DrawTitle(Graphics g)
        {
            Theme.Logo(g, new RectangleF(20, 15, 24, 24));
            using (var f = Theme.Font(14, FontStyle.Bold))
                Theme.Str(g, "内存加速", f, Theme.Text, new RectangleF(52, 15, 120, 24), StringAlignment.Near);
            using (var f = Theme.Num(9.5f, FontStyle.Bold))
                Theme.Str(g, "MEMORY BOOSTER   v" + typeof(MainForm).Assembly.GetName().Version.ToString(3), f, Theme.Faint, new RectangleF(116, 16, 190, 24), StringAlignment.Near);

            var minR = new RectangleF(W - 84, 12, 34, 30);
            var closeR = new RectangleF(W - 46, 12, 34, 30);
            bool hm = Zone("min", minR, delegate { WindowState = FormWindowState.Minimized; });
            bool hc = Zone("close", closeR, Close);
            if (hm) Theme.FillRound(g, minR, 8, Theme.Tint(22));
            if (hc) Theme.FillRound(g, closeR, 8, Color.FromArgb(220, 225, 60, 80));
            using (var pen = new Pen(hm ? Theme.Text : Theme.Muted, 1.4f))
                g.DrawLine(pen, minR.X + 12, minR.Y + 15, minR.X + 22, minR.Y + 15);
            using (var pen = new Pen(hc ? Color.White : Theme.Muted, 1.4f))
            {
                float cx = closeR.X + 17, cy = closeR.Y + 15;
                g.DrawLine(pen, cx - 5, cy - 5, cx + 5, cy + 5);
                g.DrawLine(pen, cx + 5, cy - 5, cx - 5, cy + 5);
            }
        }

        void DrawTabs(Graphics g)
        {
            string[] names = { "概览", "进程管理", "设置" };
            var bar = new RectangleF(28, 58, W - 56, 38);
            if (settings.Mode == 0)
            {
                Theme.FillRound(g, bar, 12, Theme.Shade(90));
                Theme.StrokeRound(g, bar, 12, Theme.Tint(18), 1f);
            }
            else if (settings.Mode == 1)
            {
                using (var path = Theme.Cut(bar, 10))
                using (var fill = new SolidBrush(Theme.Shade(90)))
                using (var edge = new Pen(Theme.A(Theme.Accent, 48)))
                { g.FillPath(fill, path); g.DrawPath(edge, path); }
            }
            else
            {
                using (var edge = new Pen(Theme.Tint(36)))
                    g.DrawLine(edge, bar.X, bar.Bottom, bar.Right, bar.Bottom);
            }
            float w = (bar.Width - 8) / names.Length;
            using (var f = Theme.Font(12.5f, FontStyle.Bold))
            {
                for (int i = 0; i < names.Length; i++)
                {
                    int idx = i;
                    var r = new RectangleF(bar.X + 4 + i * w, bar.Y + 4, w, bar.Height - 8);
                    bool hot = Zone("tab" + i, r, delegate { SwitchTab(idx); });
                    if (tab == i && settings.Mode == 2)
                    {
                        using (var line = new Pen(Theme.Accent, 2.5f))
                        {
                            line.StartCap = line.EndCap = LineCap.Round;
                            g.DrawLine(line, r.X + 20, bar.Bottom, r.Right - 20, bar.Bottom);
                        }
                    }
                    else if (tab == i)
                    {
                        using (var path = Theme.Surface(r, 9))
                        using (var b = new LinearGradientBrush(r, Theme.A(Theme.Accent, Theme.Light ? 38 : 70), Theme.A(Theme.Highlight, Theme.Light ? 30 : 60), 0f))
                        using (var line = new Pen(Theme.Tint(40)))
                        { g.FillPath(b, path); g.DrawPath(line, path); }
                    }
                    else if (hot) Theme.FillRound(g, r, 9, Theme.Tint(12));
                    var color = tab == i && settings.Mode == 2 ? Theme.Accent : tab == i || hot ? Theme.Text : Theme.Muted;
                    Theme.Str(g, names[i], f, color, r, StringAlignment.Center);
                }
            }
        }

        // ---------- 通用控件 ----------

        void DrawSwitch(Graphics g, string id, RectangleF sw, bool on)
        {
            float t = on ? 1 : 0;
            float knob;
            if (!knobs.TryGetValue(id, out knob)) knob = knobs[id] = t;
            knobTargets[id] = t;
            if (knob != t && Visible && !anim.Enabled) anim.Start();

            Theme.FillRound(g, sw, sw.Height / 2, Theme.Tint(40));
            if (knob > 0.01f)
            {
                int a = (int)(255 * knob);
                using (var b = new LinearGradientBrush(sw, Theme.A(Theme.Accent, a), Theme.A(Theme.Secondary, a), 0f))
                    Theme.FillRound(g, sw, sw.Height / 2, b);
            }
            float d = sw.Height - 6;
            g.FillEllipse(Brushes.White, sw.X + 3 + knob * (sw.Width - d - 6), sw.Y + 3, d, d);
        }

        void DrawRow(Graphics g, string id, RectangleF r, string title, string sub, bool on, Action click)
        {
            if (Zone(id, r, click)) Theme.FillRound(g, RectangleF.Inflate(r, -4, -4), 12, Theme.Tint(8));
            DrawRowText(g, r, title, sub, Theme.Muted);
            DrawSwitch(g, id, new RectangleF(r.Right - 60, r.Y + (r.Height - 24) / 2, 44, 24), on);
        }

        void DrawRowText(Graphics g, RectangleF r, string title, string sub, Color subColor)
        {
            using (var tf = Theme.Font(13, FontStyle.Regular))
            using (var sf = Theme.Font(11.5f, FontStyle.Regular))
            {
                float y = r.Y + (r.Height - 39) / 2;
                Theme.Str(g, title, tf, Theme.Text, new RectangleF(r.X + 16, y, r.Width - 90, 20), StringAlignment.Near);
                Theme.Str(g, sub, sf, subColor, new RectangleF(r.X + 16, y + 21, r.Width - 90, 18), StringAlignment.Near);
            }
        }

        void Divider(Graphics g, RectangleF card, float y)
        {
            using (var pen = new Pen(Theme.Tint(14), 1f))
                g.DrawLine(pen, card.X + 16, y, card.Right - 16, y);
        }

        void Section(Graphics g, string text, float y)
        {
            using (var f = Theme.Font(11.5f, FontStyle.Bold))
                Theme.Str(g, text, f, Theme.Muted, new RectangleF(32, y, 300, 20), StringAlignment.Near);
        }

        void SmallButton(Graphics g, string id, RectangleF r, string text, Color color, bool active, Action click)
        {
            bool hot = Zone(id, r, click);
            Theme.FillRound(g, r, 8, Theme.A(color, active ? 60 : hot ? 44 : 20));
            Theme.StrokeRound(g, r, 8, Theme.A(color, active || hot ? 120 : 50), 1f);
            using (var f = Theme.Font(11, FontStyle.Regular))
                Theme.Str(g, text, f, active ? Theme.Text : color, r, StringAlignment.Center);
        }

        // ---------- 交互 ----------

        HotZone HitTest(PointF q)
        {
            for (int i = regions.Count - 1; i >= 0; i--)
                if (regions[i].R.Contains(q)) return regions[i];
            return null;
        }

        PointF Logical(Point p) { return new PointF(p.X / scale, p.Y / scale); }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            PointF prev = mouse;
            mouse = Logical(e.Location);
            float y0 = ListR.Top + 4;
            if (tab == 1 && (ListR.Contains(prev) != ListR.Contains(mouse) ||
                Math.Floor((prev.Y - y0 + scroll) / RowH) != Math.Floor((mouse.Y - y0 + scroll) / RowH))) Invalidate();
            var h = HitTest(mouse);
            string id = h == null ? null : h.Id;
            if (id == hover) return;
            hover = id;
            Cursor = id == null ? Cursors.Default : Cursors.Hand;
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            hover = null;
            pressed = null;
            mouse = new PointF(-1, -1);
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            var h = HitTest(Logical(e.Location));
            if (h == null || h.Id != "hotkey") StopRecording();
            if (tab == 1 && search.Focused) Focus();
            if (h == null)
            {
                if (tab == 1 && ListR.Contains(Logical(e.Location))) { Focus(); return; }
                Native.ReleaseCapture();
                Native.SendMessage(Handle, 0xA1, (IntPtr)2, IntPtr.Zero);
                return;
            }
            pressed = h.Id;
            Invalidate();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button == MouseButtons.Right && tab == 1)
            {
                ShowProcessMenu(Logical(e.Location), e.Location);
                return;
            }
            if (e.Button != MouseButtons.Left) return;
            var h = HitTest(Logical(e.Location));
            string p = pressed;
            pressed = null;
            Invalidate();
            if (h != null && h.Id == p) h.Click();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (tab == 1) ScrollProcesses(-e.Delta / 120f * RowH);
        }

        // 采样、自动调度与操作结果见 MainForm.Actions.cs。
        void SetResult(string t, Color c) { resultText = t; resultColor = c; Invalidate(); }
        void SetHotkeyStatus(string t, Color c) { hotkeyText = t; hotkeyColor = c; Invalidate(); }

        void StartRecording()
        {
            if (recording) return;
            recording = true;
            // 录制时暂停当前快捷键，避免误触发
            UnregisterHotkey();
            SetHotkeyStatus("按 Esc 取消", Theme.Accent);
        }

        void StopRecording()
        {
            if (!recording) return;
            recording = false;
            if (!hotkeyRegistered && !exiting) RegisterCurrentHotkey();
            Invalidate();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (tab == 1 && keyData == (Keys.Control | Keys.F)) { search.Focus(); search.SelectAll(); return true; }
            if (tab == 1 && keyData == Keys.Escape && search.TextLength > 0) { search.Clear(); return true; }
            if (!recording) return base.ProcessCmdKey(ref msg, keyData);

            Keys k = keyData & Keys.KeyCode;
            Keys m = keyData & Keys.Modifiers;
            if (k == Keys.ControlKey || k == Keys.ShiftKey || k == Keys.Menu || k == Keys.LWin || k == Keys.RWin) return true;
            if (k == Keys.Escape && m == Keys.None) { StopRecording(); return true; }

            uint mods = 0;
            if ((m & Keys.Control) != 0) mods |= Native.MOD_CONTROL;
            if ((m & Keys.Alt) != 0) mods |= Native.MOD_ALT;
            if ((m & Keys.Shift) != 0) mods |= Native.MOD_SHIFT;

            bool isF = k >= Keys.F1 && k <= Keys.F24;
            if (mods == 0 && !isF)
            {
                SetHotkeyStatus("需配合 Ctrl/Alt/Shift", Theme.Warn);
                return true;
            }
            recording = false;
            ApplyHotkey(mods, k);
            return true;
        }

        void ApplyHotkey(uint mods, Keys key)
        {
            uint oldMods = settings.HotkeyMods;
            Keys oldKey = settings.HotkeyKey;
            UnregisterHotkey();
            settings.HotkeyMods = mods;
            settings.HotkeyKey = key;
            if (RegisterCurrentHotkey())
            {
                SaveSettings();
                return;
            }
            settings.HotkeyMods = oldMods;
            settings.HotkeyKey = oldKey;
            RegisterCurrentHotkey();
            SetHotkeyStatus("该组合已被占用", Theme.Bad);
        }

        bool RegisterCurrentHotkey()
        {
            UnregisterHotkey();
            hotkeyRegistered = Native.RegisterHotKey(Handle, HotkeyId, settings.HotkeyMods | Native.MOD_NOREPEAT, (uint)settings.HotkeyKey);
            if (hotkeyRegistered) SetHotkeyStatus("已启用 · 点击右侧修改", Theme.Muted);
            else SetHotkeyStatus("注册失败，可能已被占用", Theme.Bad);
            return hotkeyRegistered;
        }

        void UnregisterHotkey()
        {
            if (hotkeyRegistered) Native.UnregisterHotKey(Handle, HotkeyId);
            hotkeyRegistered = false;
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Native.WM_HOTKEY && m.WParam.ToInt32() == HotkeyId) Boost();
            else if (m.Msg == Program.ShowMessage) ShowMain();
            base.WndProc(ref m);
        }

        protected override void SetVisibleCore(bool value)
        {
            if (startHidden)
            {
                startHidden = false;
                if (!IsHandleCreated) CreateHandle();
                value = false;
            }
            base.SetVisibleCore(value);
        }

        public void ShowMain()
        {
            Show();
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            Activate();
            Native.SetForegroundWindow(Handle);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!exiting && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                Hide();
                tray.ShowBalloonTip(2000, "内存加速仍在运行", "可在托盘图标右键菜单中退出", ToolTipIcon.Info);
                return;
            }
            Cleanup();
            base.OnFormClosing(e);
        }

        void Exit()
        {
            exiting = true;
            Close();
        }

        void Cleanup()
        {
            exiting = true;
            refresh.Stop();
            anim.Stop();
            UnregisterHotkey();
            tray.Visible = false;
            tray.Dispose();
            ball.Close();
            menu.Dispose();
            if (procMenu != null) { procMenu.Dispose(); procMenu = null; }
            menuFont.Dispose();
            ProcessList.Prune(new List<AppGroup>());
            refresh.Dispose(); anim.Dispose();
            if (searchFont != null) searchFont.Dispose();
            if (background != null) { background.Dispose(); background = null; }
        }

        static Icon MakeIcon()
        {
            using (var bmp = new Bitmap(64, 64))
            {
                using (var g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    Theme.Logo(g, new RectangleF(2, 2, 60, 60));
                }
                IntPtr h = bmp.GetHicon();
                var icon = (Icon)Icon.FromHandle(h).Clone();
                Native.DestroyIcon(h);
                return icon;
            }
        }
    }
}
