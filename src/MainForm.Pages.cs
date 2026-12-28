using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace MemoryBooster
{
    partial class MainForm
    {
        void Label(Graphics g, string text, float size, Color color, float x, float y, float w, float h,
            StringAlignment align = StringAlignment.Center)
        {
            using (var f = Theme.Font(size, FontStyle.Regular))
                Theme.Str(g, text, f, color, new RectangleF(x, y, w, h), align);
        }

        void Segments(Graphics g, string key, RectangleF bounds, string[] labels, int active, Action<int> change)
        {
            Theme.FillRound(g, bounds, 10, Theme.Shade(80));
            float w = (bounds.Width - 6) / labels.Length;
            for (int i = 0; i < labels.Length; ++i)
            {
                int value = i;
                var r = new RectangleF(bounds.Left + 3 + i * w, bounds.Top + 3, w, bounds.Height - 6);
                bool hot = Zone(key + i, r, delegate { change(value); });
                if (i == active)
                {
                    Theme.FillRound(g, r, 8, Theme.A(Theme.Accent, Theme.Light ? 34 : 40));
                    Theme.StrokeRound(g, r, 8, Theme.A(Theme.Accent, 78), 1);
                }
                else if (hot) Theme.FillRound(g, r, 8, Theme.Tint(15));
                Label(g, labels[i], bounds.Height > 28 ? 12 : 10.5f,
                    i == active ? Theme.Accent : hot ? Theme.Text : Theme.Muted, r.X, r.Y, r.Width, r.Height);
            }
        }

        void DrawOverview(Graphics g)
        {
            if (settings.Mode == 1) DrawGameDashboard(g);
            else if (settings.Mode == 2) DrawManualDashboard(g);
            else
            {
                DrawGauge(g, new PointF(W / 2f, 213));
                DrawStats(g, 305);
            }
            DrawModePicker(g, new RectangleF(28, 378, W - 56, 35));
            var main = new RectangleF(28, 425, W - 56, 48);
            if (settings.Mode == 0) DrawSmartButton(g, main);
            else DrawModeButton(g, main);
            Label(g, samplingFailed ? "采样失败，暂时保留上次读数" : resultText, 12,
                samplingFailed ? Theme.Warn : resultColor, 14, 479, W - 28, 21);
            string hint = followup;
            if (hint.Length == 0)
                hint = settings.Mode == 2 ? "点击悬浮球或按快捷键打开应用选择" :
                    "快捷键  " + (hotkeyRegistered ? Settings.HotkeyText(settings.HotkeyMods, settings.HotkeyKey) : "未启用") +
                    "    ·    白名单 " + settings.Whitelist.Count + " 项";
            Label(g, hint, 11, Theme.Faint, 16, 500, W - 32, 18);
            DrawSparkline(g, new RectangleF(28, 526, W - 56, 84));
            var card = new RectangleF(28, 621, W - 56, 61);
            Theme.Card(g, card, 15);
            if (settings.Mode != 2)
                DrawRow(g, "ov-auto", card, "自动加速", AutoSummary(), settings.AutoBoost, delegate { SetAutoBoost(!settings.AutoBoost); });
            else
            {
                bool hot = Zone("manual-whitelist", card, delegate
                {
                    if (busy) return;
                    onlyWhitelist = true; scroll = 0; search.Clear();
                    SwitchTab(1);
                });
                DrawRowText(g, card, "白名单  ·  " + settings.Whitelist.Count + " 项", "已保护的应用不会被清理或结束", Theme.Muted);
                Label(g, "管理   ›", 12, hot ? Theme.Text : Theme.Accent, 343, card.Y, 76, card.Height);
            }
        }

        static readonly int[] Ranges = { 60, 300, 1800 };

        void DrawSparkline(Graphics g, RectangleF r)
        {
            Theme.Card(g, r, 13);
            string commit = current.CommitTotal > 0 ? "提交 " + MemoryInfo.Format(current.CommitUsed) +
                " / " + MemoryInfo.Format(current.CommitTotal) : "内存占用趋势";
            Label(g, commit, 11, Theme.Muted, r.X + 12, r.Y + 6, 204, 25, StringAlignment.Near);
            Segments(g, "range", new RectangleF(r.Right - 186, r.Y + 6, 176, 25),
                new[] { "1 分钟", "5 分钟", "30 分钟" }, settings.HistoryRange,
                i => { settings.HistoryRange = i; SaveSettings(); Invalidate(); });
            var plot = new RectangleF(r.X + 44, r.Y + 40, r.Width - 57, r.Height - 51);
            using (var p = new Pen(Theme.Tint(20)))
                for (int i = 0; i <= 2; i++) g.DrawLine(p, plot.Left, plot.Top + plot.Height * i / 2, plot.Right, plot.Top + plot.Height * i / 2);
            int range = Ranges[settings.HistoryRange];
            long now = uptime.ElapsedMilliseconds / 1000, from = now - range;
            int start = history.FindIndex(v => v.Seconds >= from);
            if (start < 0) return;
            int min = 100, max = 0;
            for (int i = start; i < history.Count; i++)
            {
                min = Math.Min(min, history[i].Value);
                max = Math.Max(max, history[i].Value);
            }
            if (max - min < 12)
            {
                int middle = (min + max) / 2;
                min = Math.Max(0, middle - 6);
                max = Math.Min(100, middle + 6);
            }
            Label(g, max + "%", 10, Theme.Faint, r.X + 4, plot.Top - 8, 33, 16, StringAlignment.Far);
            Label(g, min + "%", 10, Theme.Faint, r.X + 4, plot.Bottom - 8, 33, 16, StringAlignment.Far);
            var points = new PointF[history.Count - start];
            for (int i = start; i < history.Count; i++)
                points[i - start] = new PointF(plot.Left + (history[i].Seconds - from) * plot.Width / range,
                    plot.Bottom - (history[i].Value - min) * plot.Height / (max - min));
            Color color = settings.Mode == 0 ? Theme.Level(current.Percent) : Theme.Accent;
            if (points.Length >= 2)
            {
                using (var area = new GraphicsPath())
                {
                    area.AddLines(points);
                    area.AddLine(points[points.Length - 1].X, plot.Bottom, points[0].X, plot.Bottom);
                    area.CloseFigure();
                    using (var b = new LinearGradientBrush(plot, Theme.A(color, 68), Theme.A(color, 0), 90f)) g.FillPath(b, area);
                }
                if (settings.Mode == 1)
                {
                    float step = plot.Width / range;
                    int stride = Math.Max(1, (int)Math.Ceiling(4 / step));
                    using (var pen = new Pen(color, 2.2f))
                        for (int i = points.Length - 1; i >= 0; i -= stride)
                            g.DrawLine(pen, points[i], new PointF(points[i].X, plot.Bottom));
                }
                else
                {
                    using (var pen = new Pen(color, 1.7f))
                    {
                        pen.LineJoin = LineJoin.Round;
                        if (settings.Mode == 2)
                            for (int i = 1; i < points.Length; i++)
                            {
                                g.DrawLine(pen, points[i - 1].X, points[i - 1].Y, points[i].X, points[i - 1].Y);
                                g.DrawLine(pen, points[i].X, points[i - 1].Y, points[i].X, points[i].Y);
                            }
                        else g.DrawLines(pen, points);
                    }
                }
            }
            var last = points[points.Length - 1];
            using (var b = new SolidBrush(color)) g.FillEllipse(b, last.X - 2.5f, last.Y - 2.5f, 5, 5);
        }

        string AutoSummary()
        {
            if (!settings.AutoBoost) return "占用达 " + settings.AutoThreshold + "% 且余量偏低时整理后台";
            return "达 " + settings.AutoThreshold + "% 且余量偏低持续 " + AutoSustainSeconds + " 秒 · 冷却 " + settings.AutoCooldown + " 分钟";
        }

        void DrawGauge(Graphics g, PointF c)
        {
            const float R = 92;
            var ring = new RectangleF(c.X - R, c.Y - R, R * 2, R * 2);
            Color c1 = Theme.Level(current.Percent), c2 = Theme.Level2(current.Percent);

            Theme.Glow(g, c, 150, c1, 46);

            using (var pen = new Pen(Color.White, 1.2f))
            {
                for (int i = 0; i <= 50; i++)
                {
                    float deg = 135 + 270f * i / 50;
                    bool lit = i * 2 <= shown;
                    pen.Color = lit ? Theme.A(Theme.Mix(c1, c2, i / 50f), 150) : Theme.Tint(34);
                    float inner = i % 5 == 0 ? R + 13 : R + 16;
                    var a = Theme.OnCircle(new RectangleF(c.X - inner, c.Y - inner, inner * 2, inner * 2), deg);
                    var b = Theme.OnCircle(new RectangleF(c.X - R - 20, c.Y - R - 20, (R + 20) * 2, (R + 20) * 2), deg);
                    g.DrawLine(pen, a, b);
                }
            }

            var disc = RectangleF.Inflate(ring, -14, -14);
            using (var b = new LinearGradientBrush(disc, Theme.Light ? Color.White : Color.FromArgb(26, 34, 56), Theme.Light ? Theme.Bg2 : Color.FromArgb(12, 16, 28), 90f))
                g.FillEllipse(b, disc);
            using (var pen = new Pen(Theme.Tint(24), 1f)) g.DrawEllipse(pen, disc);

            using (var pen = new Pen(Theme.Tint(21), 12f))
            {
                pen.StartCap = pen.EndCap = LineCap.Round;
                g.DrawArc(pen, ring, 135, 270);
            }

            float sweep = 270f * shown / 100f;
            if (sweep > 0.5f)
            {
                using (var pen = new Pen(Theme.A(c1, 9), 26f))
                {
                    pen.StartCap = pen.EndCap = LineCap.Round;
                    for (int i = 0; i < 4; i++) { pen.Width = 26 - i * 4; g.DrawArc(pen, ring, 135, sweep); }
                }
                Theme.GradientArc(g, ring, 135, sweep, 12f, c1, Theme.Mix(c1, c2, shown / 100f));
                var tip = Theme.OnCircle(ring, 135 + sweep);
                Theme.Glow(g, tip, 18, Color.White, 90);
                g.FillEllipse(Brushes.White, tip.X - 3, tip.Y - 3, 6, 6);
            }

            if (settings.AutoBoost && settings.Mode != 2)
            {
                // 自动加速阈值标记
                float deg = 135 + 270f * settings.AutoThreshold / 100f;
                var a = Theme.OnCircle(RectangleF.Inflate(ring, -9, -9), deg);
                var b = Theme.OnCircle(RectangleF.Inflate(ring, 9, 9), deg);
                using (var pen = new Pen(Theme.Warn, 2.2f)) { pen.StartCap = pen.EndCap = LineCap.Round; g.DrawLine(pen, a, b); }
            }

            if (busy)
            {
                var orbit = RectangleF.Inflate(disc, -6, -6);
                Theme.GradientArc(g, orbit, spin, 110, 2.5f, Theme.Mix(Color.FromArgb(20, 26, 44), c1, 0.15f), c1);
            }

            string num = ((int)Math.Round(shown)).ToString();
            using (var f = Theme.Num(50, FontStyle.Bold))
            using (var pf = Theme.Num(20, FontStyle.Bold))
            using (var sf = StringFormat.GenericTypographic)
            {
                float nw = g.MeasureString(num, f, 1000, sf).Width;
                float pw = g.MeasureString("%", pf, 1000, sf).Width;
                float x = c.X - (nw + 3 + pw) / 2;
                using (var b = new SolidBrush(Theme.Text)) g.DrawString(num, f, b, x, c.Y - 38, sf);
                using (var b = new SolidBrush(Theme.Muted)) g.DrawString("%", pf, b, x + nw + 3, c.Y - 8, sf);
            }
            using (var f = Theme.Font(11.5f, FontStyle.Regular))
                Theme.Str(g, busy ? "正在处理" : "内存占用", f, Theme.Muted, new RectangleF(c.X - 60, c.Y - 60, 120, 20), StringAlignment.Center);

            var pill = new RectangleF(c.X - 38, c.Y + 30, 76, 22);
            Theme.FillRound(g, pill, 11, Theme.A(c1, 32));
            using (var b = new SolidBrush(c1)) g.FillEllipse(b, pill.X + 10, pill.Y + 8, 6, 6);
            using (var f = Theme.Font(11, FontStyle.Bold))
                Theme.Str(g, Theme.LevelText(current.Percent), f, c1, new RectangleF(pill.X + 18, pill.Y, 56, 22), StringAlignment.Center);
        }

        void DrawStats(Graphics g, float y)
        {
            string[] labels = { "已使用", "可用", "总内存" };
            ulong[] vals = { current.Used, current.Available, current.Total };
            Color[] dots = { Theme.Level(current.Percent), Theme.Good, Theme.Highlight };
            float gap = 10, w = (W - 56 - gap * 2) / 3;
            using (var lf = Theme.Font(11, FontStyle.Regular))
            using (var vf = Theme.Num(15, FontStyle.Bold))
            {
                for (int i = 0; i < 3; i++)
                {
                    var r = new RectangleF(28 + i * (w + gap), y, w, 62);
                    Theme.Card(g, r, 12);
                    using (var b = new SolidBrush(dots[i])) g.FillEllipse(b, r.X + 12, r.Y + 15, 6, 6);
                    Theme.Str(g, labels[i], lf, Theme.Muted, new RectangleF(r.X + 22, r.Y + 9, w - 26, 18), StringAlignment.Near);
                    Theme.Str(g, MemoryInfo.Format(vals[i]), vf, Theme.Text, new RectangleF(r.X + 10, r.Y + 30, w - 14, 24), StringAlignment.Near);
                }
            }
        }

        void DrawSmartButton(Graphics g, RectangleF r)
        {
            bool hot = Zone("boost", r, Boost) && !busy;
            if (pressed == "boost" && !busy) r.Inflate(-2, -1);

            for (int i = 4; i >= 1; i--)
            {
                var s = RectangleF.Inflate(r, i * 1.5f, i * 1.5f);
                s.Offset(0, 3);
                Theme.FillRound(g, s, s.Height / 2, Theme.A(Theme.Secondary, hot ? 16 : 10));
            }

            using (var b = new LinearGradientBrush(r, Theme.Accent, Theme.Highlight, 0f))
            {
                var cb = new ColorBlend(3);
                cb.Colors = new[] { Color.FromArgb(12, 148, 141), Color.FromArgb(45, 112, 228), Color.FromArgb(108, 77, 233) };
                cb.Positions = new[] { 0f, 0.5f, 1f };
                b.InterpolationColors = cb;
                Theme.FillRound(g, r, r.Height / 2, b);
            }
            using (var path = Theme.Round(r, r.Height / 2))
            {
                g.SetClip(path);
                var top = new RectangleF(r.X, r.Y, r.Width, r.Height / 2);
                using (var b = new LinearGradientBrush(new RectangleF(top.X, top.Y - 1, top.Width, top.Height + 2), Color.FromArgb(hot ? 70 : 45, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90f))
                    g.FillRectangle(b, top);
                if (busy)
                {
                    float x = r.X - 80 + (r.Width + 160) * (spin / 360f);
                    var band = new RectangleF(x, r.Y, 80, r.Height);
                    using (var b = new LinearGradientBrush(band, Color.Transparent, Color.Transparent, 0f))
                    {
                        var cb = new ColorBlend(3);
                        cb.Colors = new[] { Color.FromArgb(0, 255, 255, 255), Color.FromArgb(90, 255, 255, 255), Color.FromArgb(0, 255, 255, 255) };
                        cb.Positions = new[] { 0f, 0.5f, 1f };
                        b.InterpolationColors = cb;
                        g.FillRectangle(b, band);
                    }
                }
                g.ResetClip();
            }
            Theme.StrokeRound(g, r, r.Height / 2, Color.FromArgb(60, 255, 255, 255), 1f);

            string label = busy ? "正在处理…" : "智能加速";
            using (var f = Theme.Font(16, FontStyle.Bold))
            using (var sf = StringFormat.GenericTypographic)
            {
                float tw = g.MeasureString(label, f, 400, sf).Width;
                float x = r.X + (r.Width - (tw + 24)) / 2;
                Theme.Bolt(g, new RectangleF(x, r.Y + r.Height / 2 - 10, 17, 20), Color.White);
                Theme.Str(g, label, f, Color.White, new RectangleF(x + 22, r.Y, tw + 12, r.Height), StringAlignment.Near);
            }
        }

        // ---------- 设置页 ----------

        int settingsPage;

        void DrawSettings(Graphics g)
        {
            Segments(g, "options", new RectangleF(28, 110, W - 56, 34),
                new[] { "自动与常规", "悬浮球与外观" }, settingsPage, i => { settingsPage = i; Invalidate(); });
            if (settingsPage == 0) DrawGeneral(g);
            else DrawAppearance(g);
            var info = new RectangleF(28, 615, W - 56, 67);
            Theme.Card(g, info, 14);
            string last = lastBoost == DateTime.MinValue ? "尚未清理" : "上次清理 " + lastBoost.ToString("HH:mm:ss");
            Label(g, last + "   ·   自动 " + autoCount + " 次   ·   白名单 " + settings.Whitelist.Count + " 项",
                12, Theme.Text, info.X + 14, info.Y + 8, info.Width - 28, 24, StringAlignment.Near);
            string note = settings.Mode == 2 ? "手动模式下，自动加速会暂停" :
                "系统进程、白名单应用和近期活跃应用会自动跳过";
            bool issue = saveWarning || settings.LoadFailed;
            Label(g, issue ? "配置文件不可用，当前修改仅在本次运行生效" : note,
                11, issue ? Theme.Warn : Theme.Muted, info.X + 14, info.Y + 33, info.Width - 28, 24, StringAlignment.Near);
        }

        void DrawGeneral(Graphics g)
        {
            Section(g, "自动加速", 153);
            var a = new RectangleF(28, 178, W - 56, 216);
            Theme.Card(g, a, 16);
            if (settings.Mode == 2)
                DrawRowText(g, new RectangleF(a.X, a.Y, a.Width, 54), "自动加速已暂停", "请在概览切换到智能或游戏模式", Theme.Muted);
            else
                DrawRow(g, "auto", new RectangleF(a.X, a.Y, a.Width, 54), "启用自动加速", "达阈值且余量偏低持续 " + AutoSustainSeconds + " 秒才清理",
                    settings.AutoBoost, delegate { SetAutoBoost(!settings.AutoBoost); });
            Divider(g, a, a.Y + 54);
            DrawStepper(g, "thr", new RectangleF(a.X, a.Y + 54, a.Width, 54), "触发阈值", "可用 ≤ " + MemoryInfo.Format(current.Reserve) + " 或系统低内存", settings.AutoThreshold + "%",
                delegate { ChangeAuto(-5, 0); }, delegate { ChangeAuto(5, 0); });
            Divider(g, a, a.Y + 108);
            DrawStepper(g, "cd", new RectangleF(a.X, a.Y + 108, a.Width, 54), "冷却间隔", "下次自动加速前的等待时间", settings.AutoCooldown + " 分钟",
                delegate { ChangeAuto(0, -1); }, delegate { ChangeAuto(0, 1); });
            Divider(g, a, a.Y + 162);
            var fs = new RectangleF(a.X, a.Y + 162, a.Width, 54);
            if (settings.Mode == 1) DrawRowText(g, fs, "全屏勿扰 · 已开启", "游戏模式下全屏时始终暂停自动加速", Theme.Muted);
            else DrawRow(g, "fs", fs, "全屏勿扰", "全屏游戏或演示时暂停自动加速", settings.SkipFullscreen, delegate { SetSkipFullscreen(!settings.SkipFullscreen); });

            Section(g, "常规", 409);
            var c = new RectangleF(28, 434, W - 56, 162);
            Theme.Card(g, c, 16);
            DrawRow(g, "start", new RectangleF(c.X, c.Y, c.Width, 54), "开机自动启动", "登录后在托盘静默运行", autoStart, delegate { SetAutoStart(!autoStart); });
            Divider(g, c, c.Y + 54);
            DrawRow(g, "ball", new RectangleF(c.X, c.Y + 54, c.Width, 54), "桌面悬浮球", "单击执行当前模式，中键打开主界面", settings.ShowBall, delegate { SetBall(!settings.ShowBall); });
            Divider(g, c, c.Y + 108);

            var row = new RectangleF(c.X, c.Y + 108, c.Width, 54);
            DrawRowText(g, new RectangleF(row.X, row.Y, 250, row.Height), "加速快捷键", hotkeyText, hotkeyColor);
            var hk = new RectangleF(c.Right - 204, row.Y + 11, 140, 32);
            var rs = new RectangleF(c.Right - 56, row.Y + 11, 42, 32);
            bool hh = Zone("hotkey", hk, StartRecording);
            Color edge = recording ? Theme.Accent : hh ? Theme.Tint(70) : Theme.Tint(30);
            if (recording) Theme.FillRound(g, RectangleF.Inflate(hk, 3, 3), 11, Theme.A(Theme.Accent, 40));
            Theme.FillRound(g, hk, 9, Theme.Input);
            Theme.StrokeRound(g, hk, 9, edge, recording ? 1.4f : 1f);
            if (recording)
            {
                using (var f = Theme.Font(12, FontStyle.Regular))
                    Theme.Str(g, "按下组合键…", f, Theme.Accent, hk, StringAlignment.Center);
            }
            else DrawKeycaps(g, hk, Settings.HotkeyText(settings.HotkeyMods, settings.HotkeyKey));

            bool hr = Zone("reset", rs, delegate { ApplyHotkey(Native.MOD_CONTROL | Native.MOD_ALT, Keys.M); });
            if (hr) Theme.FillRound(g, rs, 9, Theme.Tint(22));
            using (var f = Theme.Font(11.5f, FontStyle.Regular))
                Theme.Str(g, "重置", f, hr ? Theme.Text : Theme.Muted, rs, StringAlignment.Center);

        }

        void UpdateBallOptions(int size, int opacity)
        {
            settings.BallSize = Math.Max(64, Math.Min(128, settings.BallSize + size));
            settings.BallOpacity = Math.Max(30, Math.Min(100, settings.BallOpacity + opacity));
            ball.Configure(settings);
            settings.BallPos = ball.Location;
            UpdateBallVisibility();
            SaveSettings();
            Invalidate();
        }

        void DrawAppearance(Graphics g)
        {
            Section(g, "桌面悬浮球", 153);
            var c = new RectangleF(28, 178, W - 56, 324);
            Theme.Card(g, c, 16);
            for (int i = 1; i < 6; ++i) Divider(g, c, c.Y + 54 * i);
            DrawRow(g, "show", new RectangleF(c.X, c.Y, c.Width, 54), "显示悬浮球", "右键打开快捷菜单", settings.ShowBall, delegate { SetBall(!settings.ShowBall); });
            DrawStepper(g, "size", new RectangleF(c.X, c.Y + 54, c.Width, 54), "悬浮球大小", "跟随系统显示缩放", settings.BallSize + " px",
                delegate { UpdateBallOptions(-8, 0); }, delegate { UpdateBallOptions(8, 0); });
            DrawStepper(g, "alpha", new RectangleF(c.X, c.Y + 108, c.Width, 54), "不透明度", "鼠标移入时恢复清晰显示", settings.BallOpacity + "%",
                delegate { UpdateBallOptions(0, -10); }, delegate { UpdateBallOptions(0, 10); });
            DrawRow(g, "lock", new RectangleF(c.X, c.Y + 162, c.Width, 54), "锁定位置", "防止拖动移位", settings.LockBall, delegate { SetLockBall(!settings.LockBall); });
            DrawRow(g, "snap", new RectangleF(c.X, c.Y + 216, c.Width, 54), "靠近边缘时吸附", "拖到屏幕边缘后松开即可贴边", settings.SnapBall,
                delegate { settings.SnapBall = !settings.SnapBall; UpdateBallOptions(0, 0); });
            DrawRow(g, "hide", new RectangleF(c.X, c.Y + 270, c.Width, 54), "全屏时隐藏", "退出游戏或演示后自动恢复", settings.HideBallFullscreen,
                delegate { settings.HideBallFullscreen = !settings.HideBallFullscreen; UpdateBallOptions(0, 0); });
            Section(g, "界面主题", 518);
            Segments(g, "theme", new RectangleF(28, 548, W - 56, 44), new[] { "深色", "浅色", "跟随系统" },
                settings.Appearance, i => { settings.Appearance = i; ApplyAppearance(); SaveSettings(); Invalidate(); });
        }

        void ChangeAuto(int thr, int cd)
        {
            if (automaticRunning) cancelBatch = true;
            settings.AutoThreshold = Math.Max(50, Math.Min(95, settings.AutoThreshold + thr));
            int step = settings.AutoCooldown >= 10 && cd > 0 || settings.AutoCooldown > 10 && cd < 0 ? 5 : 1;
            settings.AutoCooldown = Math.Max(1, Math.Min(60, settings.AutoCooldown + cd * step));
            overSince = -1;
            SaveSettings();
            Invalidate();
        }

        void DrawStepper(Graphics g, string id, RectangleF r, string title, string sub, string value, Action minus, Action plus)
        {
            DrawRowText(g, new RectangleF(r.X, r.Y, 312, r.Height), title, sub, Theme.Muted);
            var box = new RectangleF(r.Right - 156, r.Y + (r.Height - 32) / 2, 140, 32);
            Theme.FillRound(g, box, 9, Theme.Input);
            Theme.StrokeRound(g, box, 9, Theme.Tint(30), 1f);
            var m = new RectangleF(box.X, box.Y, 32, 32);
            var p = new RectangleF(box.Right - 32, box.Y, 32, 32);
            bool hm = Zone(id + "-", m, minus), hp = Zone(id + "+", p, plus);
            if (hm) Theme.FillRound(g, RectangleF.Inflate(m, -3, -3), 7, Theme.Tint(24));
            if (hp) Theme.FillRound(g, RectangleF.Inflate(p, -3, -3), 7, Theme.Tint(24));
            using (var pen = new Pen(Theme.Text, 1.6f))
            {
                g.DrawLine(pen, m.X + 11, m.Y + 16, m.X + 21, m.Y + 16);
                g.DrawLine(pen, p.X + 11, p.Y + 16, p.X + 21, p.Y + 16);
                g.DrawLine(pen, p.X + 16, p.Y + 11, p.X + 16, p.Y + 21);
            }
            using (var f = Theme.Font(12.5f, FontStyle.Bold))
                Theme.Str(g, value, f, Theme.Accent, new RectangleF(box.X + 30, box.Y, box.Width - 60, box.Height), StringAlignment.Center);
        }

        void DrawKeycaps(Graphics g, RectangleF r, string text)
        {
            string[] keys = text.Split(new[] { " + " }, StringSplitOptions.None);
            using (var f = Theme.Num(11.5f, FontStyle.Bold))
            using (var sf = StringFormat.GenericTypographic)
            {
                var ws = new float[keys.Length];
                float total = 0;
                for (int i = 0; i < keys.Length; i++) { ws[i] = Math.Max(20, g.MeasureString(keys[i], f, 500, sf).Width + 12); total += ws[i]; }
                total += (keys.Length - 1) * 4;
                if (total > r.Width - 8)
                {
                    Theme.Str(g, text.Replace(" + ", "+"), f, Theme.Text, r, StringAlignment.Center);
                    return;
                }
                float x = r.X + (r.Width - total) / 2;
                for (int i = 0; i < keys.Length; i++)
                {
                    var k = new RectangleF(x, r.Y + 6, ws[i], r.Height - 12);
                    Theme.FillRound(g, k, 5, Theme.Tint(30));
                    Theme.StrokeRound(g, k, 5, Theme.Tint(30), 1f);
                    Theme.Str(g, keys[i], f, Theme.Text, RectangleF.Inflate(k, 4, 0), StringAlignment.Center);
                    x += ws[i] + 4;
                }
            }
        }
    }
}
