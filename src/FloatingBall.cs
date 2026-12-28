using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Windows.Forms;

namespace MemoryBooster
{
    class FloatingBall : Form
    {
        public event Action Clicked;
        public event Action MiddleClicked;
        public event Action Moved;
        public event Action MenuRequested;

        public bool Locked { get; set; }
        int mode;
        public int Mode
        {
            get { return mode; }
            set
            {
                if (mode == value) return;
                mode = value;
                flash = null; flashTimer.Stop();
                Render();
            }
        }

        readonly float dpiScale;
        int size;
        int opacity = 100;
        bool snap;
        int percent;
        bool busy;
        float spin;
        string flash;
        bool hover;
        bool pressed, dragging;
        Point pressCursor, pressLoc;
        readonly Timer anim = new Timer();
        readonly Timer flashTimer = new Timer();

        public FloatingBall(float scale)
        {
            dpiScale = scale;
            size = (int)(96 * scale);
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            Size = new Size(size, size);
            Cursor = Cursors.Hand;
            Text = "内存加速悬浮球";

            anim.Interval = 30;
            anim.Tick += delegate { spin = (spin + 12) % 360; Render(); };
            flashTimer.Interval = 2200;
            flashTimer.Tick += delegate { flashTimer.Stop(); flash = null; Render(); };
        }

        public void Configure(Settings settings)
        {
            Mode = settings.Mode;
            Locked = settings.LockBall;
            snap = settings.SnapBall;
            opacity = settings.BallOpacity;
            int next = (int)Math.Round(settings.BallSize * dpiScale);
            if (size != next) { size = next; Size = new Size(size, size); }
            ClampToScreen();
            Render();
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= Native.WS_EX_LAYERED | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOPMOST;
                return cp;
            }
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (!Visible) anim.Stop();
            else { if (busy) anim.Start(); Render(); }
        }

        public void SetPercent(int p)
        {
            if (p == percent) return;
            percent = p;
            Render();
        }

        public void SetBusy(bool b)
        {
            busy = b;
            if (b) { flash = null; flashTimer.Stop(); if (Visible) anim.Start(); }
            else anim.Stop();
            Render();
        }

        public void Flash(string text)
        {
            flash = text;
            flashTimer.Stop();
            flashTimer.Start();
            Render();
        }

        void Render()
        {
            if (!IsHandleCreated || !Visible) return;
            using (var bmp = Draw()) Apply(bmp);
        }

        internal Bitmap Draw()
        {
            var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                g.ScaleTransform(size / 96f, size / 96f);

                var c = new PointF(48, 48);
                Color c1 = flash != null ? Theme.BallColor(0) : Theme.BallColor(percent);
                Color c2 = flash != null ? Color.FromArgb(45, 212, 191) : Theme.BallAccent(percent);

                if (flash == null && Mode == 1)
                {
                    c1 = Color.FromArgb(255, 176, 68);
                    c2 = Color.FromArgb(255, 66, 55);
                }
                else if (flash == null && Mode == 2)
                {
                    c1 = Color.FromArgb(197, 170, 255);
                    c2 = Color.FromArgb(105, 139, 255);
                }

                Theme.Glow(g, new PointF(48, 51), 45, Color.Black, 150);
                Theme.Glow(g, c, 48, c1, hover ? 110 : 60);

                var outer = new RectangleF(10, 10, 76, 76);
                using (var b = new LinearGradientBrush(outer, Color.FromArgb(250, 28, 36, 60), Color.FromArgb(250, 9, 12, 22), 90f))
                    g.FillEllipse(b, outer);

                using (var path = new GraphicsPath())
                {
                    path.AddEllipse(outer);
                    g.SetClip(path);
                    float top = outer.Bottom - outer.Height * (0.12f + 0.76f * percent / 100f);
                    if (Mode == 1)
                    {
                        using (var b = new LinearGradientBrush(outer, Theme.A(c1, 115), Theme.A(c2, 80), 90f))
                            g.FillRectangle(b, outer.X, top, outer.Width, outer.Bottom - top);
                        using (var line = new Pen(Theme.A(c1, 27), 2.5f))
                            for (int x = -35; x < 90; x += 8) g.DrawLine(line, x, 92, x + 53, 5);
                    }
                    else if (Mode == 2)
                    {
                        using (var tile = new SolidBrush(Theme.A(c1, 77)))
                            for (int i = 0; i < percent; i++)
                                g.FillRectangle(tile, 10 + i % 10 * 7.6f, 80 - i / 10 * 7.6f, 6, 6);
                    }
                    else using (var wave = new GraphicsPath())
                    {
                        wave.AddBezier(outer.Left, top, outer.Left + 20, top - 6, outer.Left + 30, top + 6, outer.Left + 40, top);
                        wave.AddBezier(outer.Left + 40, top, outer.Left + 50, top - 6, outer.Left + 62, top + 5, outer.Right, top);
                        wave.AddLine(outer.Right, top, outer.Right, outer.Bottom);
                        wave.AddLine(outer.Right, outer.Bottom, outer.Left, outer.Bottom);
                        wave.CloseFigure();
                        var wr = new RectangleF(outer.X, top - 8, outer.Width, outer.Bottom - top + 10);
                        using (var b = new LinearGradientBrush(wr, Theme.A(c1, 120), Theme.A(c2, 70), 90f))
                            g.FillPath(b, wave);
                    }
                    var shine = new RectangleF(outer.X + 10, outer.Y + 2, outer.Width - 20, outer.Height * 0.45f);
                    using (var b = new LinearGradientBrush(shine, Color.FromArgb(40, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90f))
                        g.FillEllipse(b, shine);
                    g.ResetClip();
                }

                using (var pen = new Pen(Color.FromArgb(50, 255, 255, 255), 1f)) g.DrawEllipse(pen, outer);

                var ring = RectangleF.Inflate(outer, -3, -3);
                using (var pen = new Pen(Color.FromArgb(26, 255, 255, 255), 4f)) g.DrawEllipse(pen, ring);
                if (busy) Theme.GradientArc(g, ring, spin, 120, 4f, c1, c2);
                else if (Mode == 1 && flash == null)
                {
                    for (int i = 0; i < 25; i++)
                        using (var p = new Pen(i * 4 < percent ? Theme.Mix(c1, c2, i / 24f) : Theme.A(Color.White, 21), 4))
                            g.DrawArc(p, ring, -90 + i * 14.4f, 11.2f);
                }
                else if (percent > 0) Theme.GradientArc(g, ring, -90, Math.Min(359.9f, 3.6f * percent), 4f, c1, c2);

                if (busy)
                {
                    using (var f = Theme.Font(12, FontStyle.Bold))
                        Theme.Str(g, "加速中", f, Color.White, outer, StringAlignment.Center);
                }
                else if (flash != null)
                {
                    string[] parts = flash.Split('\n');
                    using (var f = Theme.Font(10, FontStyle.Regular))
                        Theme.Str(g, parts[0], f, Theme.BallColor(0), new RectangleF(10, 28, 76, 16), StringAlignment.Center);
                    using (var f = Theme.Num(11, FontStyle.Bold))
                        Theme.Str(g, parts.Length > 1 ? parts[1] : "", f, Color.White, new RectangleF(10, 44, 76, 20), StringAlignment.Center);
                }
                else
                {
                    using (var f = Theme.Num(20, FontStyle.Bold))
                        Theme.Str(g, percent + "%", f, Color.White, new RectangleF(6, 28, 84, 28), StringAlignment.Center);
                    using (var f = Theme.Font(9.5f, FontStyle.Regular))
                        Theme.Str(g, hover ? (Mode == 2 ? "选择应用" : "点击加速") : (Mode == 0 ? "智能" : Mode == 1 ? "游戏" : "手动"), f, Color.FromArgb(220, 236, 241, 250), new RectangleF(10, 54, 76, 14), StringAlignment.Center);
                }
            }
            return bmp;
        }

        void Apply(Bitmap bmp)
        {
            IntPtr screen = Native.GetDC(IntPtr.Zero);
            IntPtr mem = Native.CreateCompatibleDC(screen);
            IntPtr hbmp = bmp.GetHbitmap(Color.FromArgb(0));
            IntPtr old = Native.SelectObject(mem, hbmp);
            try
            {
                var sz = new Native.SIZE(size, size);
                var src = new Native.POINT(0, 0);
                var dst = new Native.POINT(Left, Top);
                var blend = new Native.BLENDFUNCTION { BlendOp = 0, SourceConstantAlpha = (byte)(hover ? 255 : opacity * 255 / 100), AlphaFormat = 1 };
                Native.UpdateLayeredWindow(Handle, screen, ref dst, ref sz, mem, ref src, 0, ref blend, 2);
            }
            finally
            {
                Native.SelectObject(mem, old);
                Native.DeleteObject(hbmp);
                Native.DeleteDC(mem);
                Native.ReleaseDC(IntPtr.Zero, screen);
            }
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Render(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Render(); base.OnMouseLeave(e); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            pressed = true;
            dragging = false;
            pressCursor = Cursor.Position;
            pressLoc = Location;
            Capture = true;
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (!Capture) { pressed = false; dragging = false; }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!pressed) return;
            Point cur = Cursor.Position;
            int dx = cur.X - pressCursor.X, dy = cur.Y - pressCursor.Y;
            if (!dragging && Math.Abs(dx) + Math.Abs(dy) > 6) dragging = true;
            if (dragging && !Locked) Location = new Point(pressLoc.X + dx, pressLoc.Y + dy);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button == MouseButtons.Right)
            {
                if (MenuRequested != null) MenuRequested();
                return;
            }
            if (e.Button == MouseButtons.Middle)
            {
                if (MiddleClicked != null) MiddleClicked();
                return;
            }
            if (e.Button != MouseButtons.Left || !pressed) return;
            // 释放捕获时，OnMouseCaptureChanged 会同步清空拖动状态。
            bool wasDragging = dragging;
            pressed = dragging = false;
            Capture = false;
            if (wasDragging)
            {
                if (Locked) return;
                ClampToScreen();
                if (snap)
                {
                    var wa = Screen.FromRectangle(Bounds).WorkingArea;
                    int edge = (int)(28 * dpiScale);
                    int x = Left, y = Top;
                    if (Left - wa.Left <= edge) x = wa.Left;
                    else if (wa.Right - Right <= edge) x = wa.Right - size;
                    if (Top - wa.Top <= edge) y = wa.Top;
                    else if (wa.Bottom - Bottom <= edge) y = wa.Bottom - size;
                    Location = new Point(x, y);
                }
                if (Moved != null) Moved();
            }
            else if (Clicked != null) Clicked();
        }

        public void ClampToScreen()
        {
            var wa = Screen.FromRectangle(Bounds).WorkingArea;
            int x = Math.Max(wa.Left, Math.Min(Left, wa.Right - size));
            int y = Math.Max(wa.Top, Math.Min(Top, wa.Bottom - size));
            Location = new Point(x, y);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { anim.Dispose(); flashTimer.Dispose(); }
            base.Dispose(disposing);
        }
    }
}
