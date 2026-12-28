using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace MemoryBooster
{
    partial class MainForm
    {
        // 随主题和页面缓存。计时采样和按钮动画不重新绘制这些图形。
        void DrawModeBackground(Graphics g, bool overview)
        {
            bool light = Theme.Light;
            if (settings.Mode == 1)
            {
                Theme.Glow(g, new PointF(357, 180), 275, Theme.Secondary, light ? 39 : 57);
                Theme.Glow(g, new PointF(-8, 478), 265, Theme.Highlight, light ? 12 : 27);
                using (var line = new Pen(Theme.A(Theme.Accent, light ? 10 : 11), 1))
                    for (int i = 140; i < W + H; i += 16) g.DrawLine(line, i, 0, i - 490, H);
                if (!overview) return;
                var state = g.Save();
                g.SetClip(new RectangleF(0, 98, W, 155));
                for (int i = 0; i < 8; i++)
                {
                    float x = 186 + i * 39;
                    using (var stroke = new Pen(Theme.A(Theme.Secondary, i % 3 == 0 ? 37 : 17), i % 3 == 0 ? 3 : 19))
                        g.DrawLine(stroke, x + 116, 95, x + 4, 254);
                }
                using (var ink = new LinearGradientBrush(new RectangleF(156, 105, 300, 138),
                    Theme.A(Theme.Accent, 0), Theme.A(Theme.Accent, 173), 0f))
                {
                    using (var line = new Pen(ink, 1.2f))
                        for (int i = 0; i < 10; i++)
                        {
                            float y = 146 + i * 10, x = 155 + (i * 37 % 83);
                            line.Width = i % 4 == 1 ? 3.3f : 1.1f;
                            g.DrawLine(line, x, y, 472 - (i * 23 % 77), y - 28);
                        }
                }
                Theme.Glow(g, new PointF(327, 178), 110, Theme.Secondary, light ? 105 : 130);
                g.TranslateTransform(328, 177);
                g.RotateTransform(-12);
                g.ScaleTransform(1.08f, 1.08f);
                DrawController(g);
                g.Restore(state);
            }
            else if (settings.Mode == 2)
            {
                Theme.Glow(g, new PointF(380, 135), 340, Theme.Secondary, light ? 28 : 45);
                Theme.Glow(g, new PointF(15, 585), 285, Theme.Highlight, light ? 23 : 24);
                using (var dot = new SolidBrush(Theme.A(Theme.Accent, light ? 22 : 28)))
                    for (int y = 6; y < H; y += 16)
                        for (int x = 6; x < W; x += 16) g.FillEllipse(dot, x, y, 1.3f, 1.3f);
            }
            else
            {
                Theme.Glow(g, new PointF(60, 40), 260, Theme.Secondary, light ? 24 : 60);
                Theme.Glow(g, new PointF(W - 20, 300), 240, Theme.Highlight, light ? 15 : 42);
                Theme.Glow(g, new PointF(40, H - 40), 220, Theme.Accent, light ? 12 : 22);
                if (!overview) return;
                // 仪表两侧的细线仅作装饰，底部曲线才是实时数据。
                for (int side = 0; side < 2; side++)
                {
                    var state = g.Save();
                    if (side == 1) { g.TranslateTransform(W, 0); g.ScaleTransform(-1, 1); }
                    for (int i = 0; i < 17; i++)
                    {
                        float t = i / 16f;
                        Color color = Theme.Mix(Theme.Accent, Theme.Secondary, side == 0 ? t : 1 - t);
                        using (var line = new Pen(Theme.A(color, light ? 36 : 47), .85f))
                            g.DrawBezier(line, -7, 155 + 79 * t, 59, 131 + 153 * t, 69, 263 - 64 * t, 137, 219 + 26 * t);
                    }
                    g.Restore(state);
                }
            }
        }

        static void DrawController(Graphics g)
        {
            Color edge = Color.FromArgb(255, 148, 67);
            Color ink = Color.FromArgb(25, 22, 32);
            var body = new RectangleF(-78, -45, 156, 100);
            using (var p = new GraphicsPath())
            {
                p.AddBezier(-75, 28, -72, 7, -69, -22, -60, -33);
                p.AddBezier(-60, -33, -53, -43, -34, -44, -24, -38);
                p.AddBezier(-24, -38, -12, -35, 12, -35, 24, -38);
                p.AddBezier(24, -38, 34, -44, 53, -43, 60, -33);
                p.AddBezier(60, -33, 69, -22, 72, 7, 75, 28);
                p.AddBezier(75, 28, 79, 52, 62, 55, 51, 43);
                p.AddBezier(51, 43, 44, 34, 38, 25, 31, 20);
                p.AddBezier(31, 20, 24, 15, -24, 15, -31, 20);
                p.AddBezier(-31, 20, -38, 25, -44, 34, -51, 43);
                p.AddBezier(-51, 43, -62, 55, -79, 52, -75, 28);
                p.CloseFigure();

                foreach (int x in new[] { -56, 30 })
                {
                    Theme.FillRound(g, new RectangleF(x, -46, 26, 14), 5, ink);
                    Theme.FillRound(g, new RectangleF(x + 2, -46, 22, 3), 1.5f, edge);
                }
                var shadow = g.Save();
                g.TranslateTransform(0, 4);
                using (var outline = new Pen(Color.FromArgb(230, 20, 16, 23), 4)) g.DrawPath(outline, p);
                using (var under = new SolidBrush(Color.FromArgb(33, 28, 43))) g.FillPath(under, p);
                g.Restore(shadow);
                using (var paint = new LinearGradientBrush(body, Color.FromArgb(87, 76, 82), Color.FromArgb(23, 20, 33), 68))
                {
                    var colors = new ColorBlend(4);
                    colors.Positions = new[] { 0f, .27f, .73f, 1f };
                    colors.Colors = new[] { Color.FromArgb(125, 103, 100), Color.FromArgb(62, 54, 66), Color.FromArgb(32, 28, 39), Color.FromArgb(67, 40, 44) };
                    paint.InterpolationColors = colors;
                    g.FillPath(paint, p);
                }
                using (var light = new LinearGradientBrush(body, Color.FromArgb(255, 227, 170), Color.FromArgb(232, 62, 22), 62))
                using (var rim = new Pen(light, 1.7f)) g.DrawPath(rim, p);
                foreach (int side in new[] { -1, 1 })
                {
                    var grip = g.Save();
                    g.ScaleTransform(side, 1);
                    using (var line = new Pen(Color.FromArgb(143, 9, 9, 15), 2))
                        g.DrawBezier(line, 67, -3, 43, 7, 43, 23, 59, 46);
                    using (var line = new Pen(edge, 1.25f)) g.DrawBezier(line, 69, -1, 54, 9, 47, 22, 59, 37);
                    using (var dot = new SolidBrush(Color.FromArgb(113, 150, 115, 100)))
                        for (int y = 12; y < 36; y += 4)
                            for (int x = 60; x <= 68; x += 4) g.FillEllipse(dot, x + (y % 8) / 2, y, 1.4f, 1.4f);
                    g.Restore(grip);
                }
            }

            Theme.FillRound(g, new RectangleF(-21, -32, 42, 27), 6, Color.FromArgb(26, 23, 32));
            Theme.StrokeRound(g, new RectangleF(-21, -32, 42, 27), 6, Color.FromArgb(109, 94, 98), 1);
            Theme.FillRound(g, new RectangleF(-14, -32, 28, 2), 1, edge);
            Theme.Bolt(g, new RectangleF(-6, -27, 12, 17), edge);
            using (var b = new SolidBrush(Color.FromArgb(27, 23, 30))) g.FillEllipse(b, -57, -27, 30, 30);
            foreach (int angle in new[] { 0, 90 })
            {
                var key = g.Save();
                g.TranslateTransform(-42, -12);
                g.RotateTransform(angle);
                Theme.FillRound(g, new RectangleF(-12, -4, 24, 8), 2, Color.FromArgb(210, 206, 207));
                Theme.FillRound(g, new RectangleF(-12, -4, 24, 7), 2, Color.FromArgb(245, 239, 225));
                g.Restore(key);
            }
            for (int i = 0; i < 4; i++)
            {
                float a = (float)(Math.PI / 2 * i);
                float x = 43 + (float)Math.Cos(a) * 11, y = -12 + (float)Math.Sin(a) * 11;
                using (var b = new SolidBrush(ink)) g.FillEllipse(b, x - 6, y - 5.5f, 12, 12);
                using (var b = new SolidBrush(i == 0 || i == 3 ? edge : Color.FromArgb(236, 88, 49)))
                    g.FillEllipse(b, x - 4.6f, y - 5, 9.2f, 9.2f);
                using (var p = new Pen(Color.FromArgb(185, 255, 231, 186), 1)) g.DrawArc(p, x - 3.6f, y - 4.1f, 7.2f, 7.2f, 195, 101);
            }
            foreach (int x in new[] { -22, 22 })
            {
                using (var b = new SolidBrush(Color.FromArgb(14, 13, 20))) g.FillEllipse(b, x - 14, -3, 28, 28);
                using (var pen = new Pen(edge, 1.4f)) g.DrawEllipse(pen, x - 12, -2, 24, 24);
                using (var b = new LinearGradientBrush(new RectangleF(x - 10, -3, 20, 24), Color.FromArgb(103, 94, 108), ink, 75))
                    g.FillEllipse(b, x - 10, -2, 20, 20);
                using (var b = new SolidBrush(Color.FromArgb(39, 36, 48))) g.FillEllipse(b, x - 7, 1, 14, 14);
            }
        }
    }
}
