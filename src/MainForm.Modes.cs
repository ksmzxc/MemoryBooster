using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace MemoryBooster
{
    partial class MainForm
    {
        void DrawModePicker(Graphics g, RectangleF r)
        {
            string[] labels = { "智能模式", "游戏模式", "手动模式" };
            float width = (r.Width - 6) / 3;
            using (var shape = Theme.Surface(r, 11))
            using (var back = new SolidBrush(Theme.Shade(83))) g.FillPath(back, shape);
            for (int i = 0; i < 3; i++)
            {
                int target = i;
                bool active = target == settings.Mode;
                var cell = new RectangleF(r.X + 3 + i * width, r.Y + 3, width, r.Height - 6);
                bool hot = Zone("mode" + i, cell, delegate { SetMode(target); });
                Color color = active ? Theme.Accent : hot ? Theme.Text : Theme.Muted;
                if (active || hot)
                {
                    using (var p = Theme.Surface(cell, 8))
                    using (var fill = new SolidBrush(active ? Theme.A(Theme.Accent, Theme.Light ? 34 : 43) : Theme.Tint(15)))
                    using (var pen = new Pen(Theme.A(Theme.Accent, 105)))
                    {
                        g.FillPath(fill, p);
                        if (active) g.DrawPath(pen, p);
                    }
                }
                float center = cell.X + cell.Width / 2;
                ModeGlyph(g, i, center - 30, cell.Top + cell.Height / 2, color);
                using (var f = Theme.Font(12, active ? FontStyle.Bold : FontStyle.Regular))
                    Theme.Str(g, labels[i], f, color, new RectangleF(center - 22, cell.Y, 66, cell.Height), StringAlignment.Center);
            }
        }

        static void ModeGlyph(Graphics g, int mode, float x, float y, Color color)
        {
            var state = g.Save();
            g.TranslateTransform(x, y);
            using (var p = new Pen(color, 1.4f))
            using (var b = new SolidBrush(color))
            {
                p.StartCap = p.EndCap = LineCap.Round;
                p.LineJoin = LineJoin.Round;
                if (mode == 0)
                {
                    g.DrawPolygon(p, new[] { new PointF(-1,-6), new PointF(.9f,-1.1f), new PointF(5.5f,.6f),
                        new PointF(.9f,2.4f), new PointF(-1,7), new PointF(-2.9f,2.4f), new PointF(-7.5f,.6f), new PointF(-2.9f,-1.1f) });
                    g.DrawLine(p, 4.7f,-7,4.7f,-3.5f); g.DrawLine(p, 3,-5.25f,6.4f,-5.25f);
                }
                else if (mode == 1)
                {
                    using (var pad = new GraphicsPath())
                    {
                        pad.AddBezier(-7,3,-6,-6,-5,-5,0,-4);
                        pad.AddBezier(0,-4,5,-5,6,-6,7,3);
                        pad.AddBezier(7,3,7,7,4,5,2,2);
                        pad.AddLine(2,2,-2,2);
                        pad.AddBezier(-2,2,-4,5,-7,7,-7,3);
                        g.DrawPath(p,pad);
                    }
                    g.DrawLine(p,-4.5f,-1,-1.5f,-1); g.DrawLine(p,-3,-2.5f,-3,.5f);
                    g.FillEllipse(b,1,-1,1.8f,1.8f); g.FillEllipse(b,3,-3,1.8f,1.8f);
                }
                else
                {
                    for (int i = -1; i <= 1; i++)
                    {
                        int cx = i == 0 ? 3 : -3;
                        g.DrawLine(p, -6, i * 5, cx - 1.6f, i * 5);
                        g.DrawLine(p, cx + 1.6f, i * 5, 6, i * 5);
                        g.DrawEllipse(p, cx - 1.6f, i * 5 - 1.6f, 3.2f, 3.2f);
                    }
                }
            }
            g.Restore(state);
        }

        void DrawGameDashboard(Graphics g)
        {
            using (var f = Theme.Font(13, FontStyle.Bold))
                Theme.Str(g, "内存占用", f, Theme.Muted, new RectangleF(40, 119, 100, 24), StringAlignment.Near);
            using (var f = Theme.Num(68, FontStyle.Bold | FontStyle.Italic))
            using (var pct = Theme.Num(28, FontStyle.Bold | FontStyle.Italic))
            using (var sf = StringFormat.GenericTypographic)
            using (var number = new SolidBrush(Theme.Text))
            using (var accent = new SolidBrush(Theme.Accent))
            {
                string value = Math.Round(shown).ToString();
                float width = g.MeasureString(value, f, 500, sf).Width;
                g.DrawString(value, f, number, 35, 126, sf);
                g.DrawString("%", pct, accent, 42 + width, 169, sf);
            }
            using (var shield = new Pen(Theme.Accent, 1.5f))
            {
                shield.LineJoin = LineJoin.Round;
                g.DrawPolygon(shield, new[] { new PointF(43,217), new PointF(50,214), new PointF(57,217),
                    new PointF(56,224), new PointF(50,229), new PointF(44,224) });
                g.DrawLines(shield, new[] { new PointF(47,221), new PointF(49,223), new PointF(53,219) });
            }
            Label(g, "全屏勿扰已开启", 12, Theme.Accent, 62, 209, 146, 25, StringAlignment.Near);
            const float start = 31, span = 392;
            for (int i = 0; i < 40; i++)
            {
                float x = start + span * i / 40, width = span / 40 - 2.4f;
                var pts = new[] { new PointF(x + 6, 252), new PointF(x + width + 6, 252),
                    new PointF(x + width, 276), new PointF(x, 276) };
                Color color = Theme.Tint(33);
                if (i * 2.5f + 1.25f <= shown)
                    color = Theme.Mix(Theme.Light ? Color.FromArgb(230, 122, 8) : Color.FromArgb(255, 185, 77), Theme.Highlight, i / 39f);
                using (var b = new SolidBrush(color)) g.FillPolygon(b, pts);
            }
            if (settings.AutoBoost)
            {
                float x = start + span * settings.AutoThreshold / 100 + 5;
                using (var b = new SolidBrush(Theme.Text))
                    g.FillPolygon(b, new[] { new PointF(x - 4, 242), new PointF(x + 4, 242), new PointF(x, 248) });
            }
            using (var p = new Pen(Theme.Tint(74)))
                for (int i = 0; i <= 20; i++)
                {
                    float x = start + span * i / 20;
                    g.DrawLine(p, x, 281, x, i % 5 == 0 ? 288 : 284);
                }
            var bar = new RectangleF(28, 301, W - 56, 65);
            Theme.Card(g, bar, 10);
            string[] labels = { "已使用", "可用", "总内存" };
            ulong[] vals = { current.Used, current.Available, current.Total };
            using (var f = Theme.Num(17.5f, FontStyle.Bold | FontStyle.Italic))
            using (var rule = new Pen(Theme.A(Theme.Accent, 85), 1.2f))
                for (int i = 0; i < 3; i++)
                {
                    float x = bar.X + bar.Width * i / 3;
                    if (i != 0) g.DrawLine(rule, x + 5, 316, x - 5, 351);
                    Label(g, labels[i], 11.5f, Theme.Muted, x, 308, bar.Width / 3, 20);
                    Theme.Str(g, MemoryInfo.Format(vals[i]), f, i == 1 ? Theme.Accent : Theme.Text,
                        new RectangleF(x, 328, bar.Width / 3, 27), StringAlignment.Center);
                }
        }

        void DrawManualDashboard(Graphics g)
        {
            var card = new RectangleF(28, 111, W - 56, 180);
            Theme.Card(g, card, 11);
            Label(g, "内存占用", 12.5f, Theme.Muted, 45, 126, 125, 21, StringAlignment.Near);
            using (var font = Theme.Num(45, FontStyle.Bold))
                Theme.Str(g, Math.Round(shown) + "%", font, Theme.Text, new RectangleF(42, 143, 165, 61), StringAlignment.Near);
            var values = new[] { current.Used, current.Available, current.Total };
            var names = new[] { "已使用", "可用", "总内存" };
            using (var f = Theme.Num(13, FontStyle.Bold))
                for (int i = 0; i < 3; i++)
                {
                    float y = 202 + 23 * i;
                    Color color = i == 0 ? Theme.Accent : i == 1 ? Theme.Tint(64) : Theme.Muted;
                    if (i != 2) Theme.FillRound(g, new RectangleF(48, y + 6, 9, 9), 2, color);
                    else Theme.StrokeRound(g, new RectangleF(48, y + 6, 9, 9), 2, color, 1);
                    Label(g, names[i], 11.5f, Theme.Muted, 63, y, 58, 21, StringAlignment.Near);
                    Theme.Str(g, MemoryInfo.Format(values[i]), f, Theme.Text, new RectangleF(119, y, 83, 21), StringAlignment.Far);
                }

            // 每行十格，从左下角开始填充，每格代表约 1% 的物理内存。
            for (int i = 0; i < 100; ++i)
            {
                int col = i % 10, row = i / 10;
                RectangleF cell = new RectangleF(238 + col * 18, 258 - row * 14.2f, 14, 10.6f);
                Color color = Theme.Tint(31);
                if (i < Math.Round(shown))
                    color = Theme.Mix(Theme.Highlight, Theme.Accent, (col + 2 * row) / 27f);
                Theme.FillRound(g, cell, 2.3f, color);
            }

            var selected = new RectangleF(28, 302, W - 56, 64);
            Theme.Card(g, selected, 11);
            int n = selectedApps.Count, processes = 0;
            foreach (var pair in selectedApps) processes += pair.Value.Count;
            Theme.FillRound(g, new RectangleF(45, 316, 36, 36), 9, Theme.A(Theme.Accent, 35));
            DrawCheckList(g, 63, 334, Theme.Accent);
            using (var f = Theme.Font(13, FontStyle.Bold))
                Theme.Str(g, n == 0 ? "尚未选择应用" : "已选 " + n + " 个应用", f, Theme.Text,
                    new RectangleF(90, 311, 210, 22), StringAlignment.Near);
            Label(g, n == 0 ? "勾选应用后再清理" : "已勾选 " + processes + " 个进程", 11.5f, Theme.Muted,
                90, 334, 221, 20, StringAlignment.Near);
            if (n != 0)
                SmallButton(g, "clear-selection", new RectangleF(342, 320, 72, 28), "清空选择", Theme.Accent, false,
                    delegate { if (!busy) { selectedApps.Clear(); Invalidate(); } });
            else Label(g, "自动已暂停", 11.5f, Theme.Faint, 318, 316, 97, 36, StringAlignment.Far);
        }

        static void DrawCheckList(Graphics g, float x, float y, Color color)
        {
            using (var p = new Pen(color, 1.65f))
            {
                p.StartCap = p.EndCap = LineCap.Round;
                p.LineJoin = LineJoin.Round;
                for (int i = -1; i <= 1; i++)
                {
                    float yy = y + 6 * i;
                    g.DrawLines(p, new[] { new PointF(x - 8, yy), new PointF(x - 6.5f, yy + 1.5f), new PointF(x - 4, yy - 1.5f) });
                    g.DrawLine(p, x, yy, x + 8, yy);
                }
            }
        }

        void DrawModeButton(Graphics g, RectangleF r)
        {
            bool hot = Zone("boost", r, Boost) && !busy;
            bool game = settings.Mode == 1;
            if (pressed == "boost" && !busy) r.Inflate(-2, -1);
            using (var path = Theme.Surface(r, game ? 13 : 10))
            using (var fill = new LinearGradientBrush(r,
                game ? Color.FromArgb(241, 96, 9) : Color.FromArgb(112, 72, 213),
                game ? Color.FromArgb(209, 43, 48) : Color.FromArgb(77, 92, 212), 0f))
            using (var edge = new Pen(Color.FromArgb(hot ? 175 : 85, 255, 255, 255), 1))
            {
                g.FillPath(fill, path);
                if (hot) using (var over = new SolidBrush(Color.FromArgb(24, Color.White))) g.FillPath(over, path);
                var state = g.Save();
                g.SetClip(path);
                if (game)
                {
                    using (var p = new Pen(Color.FromArgb(33, Color.White), 4))
                        for (int i = 0; i < 8; ++i)
                        {
                            float x = r.X + 10 * i;
                            g.DrawLine(p, x - 17, r.Bottom, x + 12, r.Top);
                            g.DrawLine(p, r.Right - i * 10 - 12, r.Bottom, r.Right - i * 10 + 17, r.Top);
                        }
                }
                if (busy)
                {
                    float x = r.X - 44 + (r.Width + 88) * spin / 360;
                    using (var p = new Pen(Color.FromArgb(52, Color.White), 39)) g.DrawLine(p, x, r.Top, x - 21, r.Bottom);
                }
                g.Restore(state);
                g.DrawPath(edge, path);
            }
            string label = busy ? "正在处理…" : game ? "游戏加速" : selectedApps.Count == 0 ? "选择应用" : "调整选择";
            if (game)
            {
                using (var pen = new Pen(Color.White, 2.8f))
                    for (int i = 0; i < 2; i++)
                    {
                        float x = W / 2 - 42 + 7 * i;
                        g.DrawLines(pen, new[] { new PointF(x, r.Y + 17), new PointF(x + 5, r.Y + 24), new PointF(x, r.Y + 31) });
                    }
            }
            else DrawCheckList(g, W / 2 - 36, r.Y + 24, Color.White);
            using (var f = Theme.Font(16, FontStyle.Bold))
                Theme.Str(g, label, f, Color.White, new RectangleF(W / 2 - 28, r.Y, 84, r.Height), StringAlignment.Center);
        }
    }
}
