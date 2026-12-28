using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace MemoryBooster
{
    static class Theme
    {
        public static bool Light { get; private set; }
        public static int Mode { get; private set; }
        public static Color Bg, Bg2, Text, Muted, Faint, Accent, Secondary, Highlight, Good, Warn, Bad;
        public static Color Panel { get { return Light ? Color.White : Bg2; } }
        public static Color Input { get { return Light ? Mix(Bg, Color.White, .28f) : Mix(Bg, Bg2, .35f); } }
        public static Color Tint(int a) { return A(Light ? Color.FromArgb(22, 48, 86) : Color.White, a); }
        public static Color Shade(int a) { return A(Light ? Color.FromArgb(119, 143, 177) : Color.Black, Light ? a / 2 : a); }

        static Theme() { Apply(0); }

        public static bool Apply(int appearance, int mode = 0)
        {
            bool light = appearance == 1;
            if (appearance == 2)
            {
                try { light = Convert.ToInt32(Microsoft.Win32.Registry.GetValue(
                    @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1)) != 0; }
                catch (Exception) { light = false; }
            }
            bool changed = light != Light || mode != Mode;
            Mode = mode;
            Light = light;
            Bg = light ? Color.FromArgb(232, 240, 249) : Color.FromArgb(9, 12, 22);
            Bg2 = light ? Color.FromArgb(247, 250, 255) : Color.FromArgb(14, 19, 34);
            Text = light ? Color.FromArgb(24, 39, 70) : Color.FromArgb(236, 241, 250);
            Muted = light ? Color.FromArgb(66, 84, 113) : Color.FromArgb(164, 179, 205);
            Faint = light ? Color.FromArgb(83, 100, 124) : Color.FromArgb(133, 150, 179);
            Accent = light ? Color.FromArgb(0, 114, 111) : Color.FromArgb(45, 212, 191);
            Secondary = light ? Color.FromArgb(38, 100, 208) : Color.FromArgb(59, 130, 246);
            Highlight = light ? Color.FromArgb(102, 68, 203) : Color.FromArgb(147, 117, 255);
            Good = light ? Color.FromArgb(4, 119, 80) : Color.FromArgb(52, 211, 153);
            Warn = light ? Color.FromArgb(163, 86, 0) : Color.FromArgb(251, 191, 36);
            Bad = light ? Color.FromArgb(185, 36, 62) : Color.FromArgb(255, 130, 143);
            if (Mode == 1)
            {
                Bg = light ? Color.FromArgb(249, 241, 234) : Color.FromArgb(18, 15, 21);
                Bg2 = light ? Color.FromArgb(255, 249, 242) : Color.FromArgb(31, 22, 27);
                Text = light ? Color.FromArgb(50, 32, 29) : Color.FromArgb(255, 246, 237);
                Muted = light ? Color.FromArgb(99, 72, 65) : Color.FromArgb(210, 187, 181);
                Faint = light ? Color.FromArgb(122, 92, 81) : Color.FromArgb(179, 154, 152);
                Accent = light ? Color.FromArgb(179, 57, 10) : Color.FromArgb(255, 149, 68);
                Secondary = light ? Color.FromArgb(221, 79, 16) : Color.FromArgb(255, 94, 36);
                Highlight = light ? Color.FromArgb(177, 32, 56) : Color.FromArgb(255, 62, 92);
            }
            else if (Mode == 2)
            {
                Bg = light ? Color.FromArgb(238, 237, 249) : Color.FromArgb(17, 16, 31);
                Bg2 = light ? Color.FromArgb(250, 248, 255) : Color.FromArgb(29, 26, 47);
                Text = light ? Color.FromArgb(39, 33, 69) : Color.FromArgb(246, 243, 255);
                Muted = light ? Color.FromArgb(83, 76, 117) : Color.FromArgb(190, 184, 219);
                Faint = light ? Color.FromArgb(104, 96, 139) : Color.FromArgb(161, 154, 194);
                Accent = light ? Color.FromArgb(93, 63, 186) : Color.FromArgb(194, 165, 255);
                Secondary = light ? Color.FromArgb(111, 79, 221) : Color.FromArgb(135, 103, 255);
                Highlight = light ? Color.FromArgb(67, 87, 183) : Color.FromArgb(108, 141, 255);
            }
            return changed;
        }

        public static Color BallColor(int p)
        {
            return p < 60 ? Color.FromArgb(45, 212, 191) : p < 80 ? Color.FromArgb(251, 191, 36) : Color.FromArgb(248, 113, 113);
        }
        public static Color BallAccent(int p)
        {
            return p < 60 ? Color.FromArgb(59, 130, 246) : p < 80 ? Color.FromArgb(249, 115, 22) : Color.FromArgb(236, 72, 153);
        }

        public const string UiFont = "Microsoft YaHei UI";
        public const string NumFont = "Segoe UI";

        public static Color A(Color c, int a) { return Color.FromArgb(Math.Max(0, Math.Min(255, a)), c); }

        public static Color Mix(Color a, Color b, float t)
        {
            return Color.FromArgb(
                (int)(a.A + (b.A - a.A) * t), (int)(a.R + (b.R - a.R) * t),
                (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
        }

        public static Color Level(int p)
        {
            if (p < 60) return Accent;
            if (p < 80) return Warn;
            return Bad;
        }

        public static Color Level2(int p)
        {
            if (p < 60) return Secondary;
            if (p < 80) return Color.FromArgb(249, 115, 22);
            return Color.FromArgb(236, 72, 153);
        }

        public static string LevelText(int p)
        {
            if (p < 60) return "占用较低";
            if (p < 80) return "占用适中";
            return "占用较高";
        }

        public static Font Font(float px, FontStyle style) { return new Font(UiFont, px, style, GraphicsUnit.Pixel); }
        public static Font Num(float px, FontStyle style) { return new Font(NumFont, px, style, GraphicsUnit.Pixel); }

        public static GraphicsPath Round(RectangleF r, float rad)
        {
            var p = new GraphicsPath();
            float d = Math.Min(rad * 2, Math.Min(r.Width, r.Height));
            if (d <= 0) { p.AddRectangle(r); return p; }
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        public static void FillRound(Graphics g, RectangleF r, float rad, Brush b)
        {
            using (var p = Round(r, rad)) g.FillPath(b, p);
        }

        public static void FillRound(Graphics g, RectangleF r, float rad, Color c)
        {
            using (var b = new SolidBrush(c)) FillRound(g, r, rad, b);
        }

        public static void StrokeRound(Graphics g, RectangleF r, float rad, Color c, float w)
        {
            using (var p = Round(r, rad))
            using (var pen = new Pen(c, w)) g.DrawPath(pen, p);
        }

        public static GraphicsPath Cut(RectangleF r, float cut)
        {
            var p = new GraphicsPath();
            cut = Math.Min(cut, Math.Min(r.Width, r.Height) / 2);
            p.AddPolygon(new[] { new PointF(r.X + cut, r.Y), new PointF(r.Right, r.Y),
                new PointF(r.Right, r.Bottom - cut), new PointF(r.Right - cut, r.Bottom),
                new PointF(r.X, r.Bottom), new PointF(r.X, r.Y + cut) });
            return p;
        }

        public static GraphicsPath Surface(RectangleF r, float radius)
        {
            return Mode == 1 ? Cut(r, radius) : Round(r, Mode == 2 ? Math.Min(10, radius) : radius);
        }

        public static void Card(Graphics g, RectangleF r, float rad)
        {
            using (var path = Surface(r, rad))
            using (var b = new LinearGradientBrush(r, A(Color.White, Light ? 228 : 17), A(Color.White, Light ? 171 : 7), 90f))
            using (var p = new Pen(Mode == 1 ? A(Accent, 48) : Tint(23)))
            {
                g.FillPath(b, path);
                g.DrawPath(p, path);
            }
        }

        public static void Glow(Graphics g, PointF c, float radius, Color color, int alpha)
        {
            var r = new RectangleF(c.X - radius, c.Y - radius, radius * 2, radius * 2);
            using (var path = new GraphicsPath())
            {
                path.AddEllipse(r);
                using (var b = new PathGradientBrush(path))
                {
                    b.CenterPoint = c;
                    b.CenterColor = A(color, alpha);
                    b.SurroundColors = new[] { A(color, 0) };
                    var blend = new Blend(3);
                    blend.Positions = new[] { 0f, 0.55f, 1f };
                    blend.Factors = new[] { 0f, 0.35f, 1f };
                    b.Blend = blend;
                    g.FillPath(b, path);
                }
            }
        }

        public static void Str(Graphics g, string s, Font f, Color c, RectangleF r, StringAlignment h)
        {
            using (var sf = new StringFormat(StringFormatFlags.NoWrap))
            using (var b = new SolidBrush(c))
            {
                sf.Alignment = h;
                sf.LineAlignment = StringAlignment.Center;
                sf.Trimming = StringTrimming.EllipsisCharacter;
                g.DrawString(s, f, b, r, sf);
            }
        }

        public static void Bolt(Graphics g, RectangleF r, Color c)
        {
            float[][] pts = { new[] { .58f, 0f }, new[] { .14f, .58f }, new[] { .46f, .58f }, new[] { .38f, 1f }, new[] { .86f, .40f }, new[] { .54f, .40f } };
            var p = new PointF[pts.Length];
            for (int i = 0; i < pts.Length; i++) p[i] = new PointF(r.X + pts[i][0] * r.Width, r.Y + pts[i][1] * r.Height);
            using (var b = new SolidBrush(c)) g.FillPolygon(b, p);
        }

        public static void Logo(Graphics g, RectangleF r)
        {
            using (var b = new LinearGradientBrush(r, Accent, Highlight, 45f))
            {
                var cb = new ColorBlend(3);
                cb.Colors = new[] { Accent, Secondary, Highlight };
                cb.Positions = new[] { 0f, 0.5f, 1f };
                b.InterpolationColors = cb;
                FillRound(g, r, r.Width * 0.28f, b);
            }
            Bolt(g, RectangleF.Inflate(r, -r.Width * 0.2f, -r.Height * 0.18f), Color.White);
        }

        // 用分段圆弧模拟沿圆周的渐变
        public static void GradientArc(Graphics g, RectangleF r, float start, float sweep, float width, Color c1, Color c2)
        {
            if (sweep <= 0) return;
            int n = Math.Max(2, (int)(sweep / 4));
            float step = sweep / n;
            using (var pen = new Pen(c1, width))
            {
                for (int i = 0; i < n; i++)
                {
                    pen.Color = Mix(c1, c2, i / (float)(n - 1));
                    g.DrawArc(pen, r, start + i * step, Math.Min(step + 0.8f, sweep - i * step));
                }
            }
            Cap(g, r, start, width, c1);
            Cap(g, r, start + sweep, width, c2);
        }

        public static PointF OnCircle(RectangleF r, float deg)
        {
            double a = deg * Math.PI / 180;
            return new PointF(r.X + r.Width / 2 + (float)Math.Cos(a) * r.Width / 2, r.Y + r.Height / 2 + (float)Math.Sin(a) * r.Height / 2);
        }

        static void Cap(Graphics g, RectangleF r, float deg, float w, Color c)
        {
            var p = OnCircle(r, deg);
            using (var b = new SolidBrush(c)) g.FillEllipse(b, p.X - w / 2, p.Y - w / 2, w, w);
        }
    }

    class DarkMenuRenderer : ToolStripProfessionalRenderer
    {
        public DarkMenuRenderer() : base(new DarkColors()) { RoundedEdges = false; }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Enabled ? Theme.Text : Theme.Faint;
            base.OnRenderItemText(e);
        }

        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            var r = e.ImageRectangle;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var pen = new Pen(Theme.Accent, 2f))
            {
                pen.StartCap = pen.EndCap = LineCap.Round;
                e.Graphics.DrawLines(pen, new[]
                {
                    new PointF(r.X + r.Width * .2f, r.Y + r.Height * .52f),
                    new PointF(r.X + r.Width * .42f, r.Y + r.Height * .74f),
                    new PointF(r.X + r.Width * .82f, r.Y + r.Height * .28f)
                });
            }
        }

        class DarkColors : ProfessionalColorTable
        {
            static Color Bg { get { return Theme.Panel; } }
            static Color Sel { get { return Theme.Light ? Theme.Input : Color.FromArgb(34, 44, 68); } }
            static Color Line { get { return Theme.Light ? Color.FromArgb(205, 212, 229) : Color.FromArgb(40, 48, 68); } }
            public override Color ToolStripDropDownBackground { get { return Bg; } }
            public override Color ImageMarginGradientBegin { get { return Bg; } }
            public override Color ImageMarginGradientMiddle { get { return Bg; } }
            public override Color ImageMarginGradientEnd { get { return Bg; } }
            public override Color MenuBorder { get { return Line; } }
            public override Color MenuItemBorder { get { return Sel; } }
            public override Color MenuItemSelected { get { return Sel; } }
            public override Color MenuItemSelectedGradientBegin { get { return Sel; } }
            public override Color MenuItemSelectedGradientEnd { get { return Sel; } }
            public override Color SeparatorDark { get { return Line; } }
            public override Color SeparatorLight { get { return Bg; } }
            public override Color CheckBackground { get { return Bg; } }
            public override Color CheckSelectedBackground { get { return Sel; } }
            public override Color CheckPressedBackground { get { return Sel; } }
        }
    }
}
