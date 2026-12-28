using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

namespace MemoryBooster
{
    // 只编入测试程序。测试从不向全机发起清理请求。
    class Tests
    {
        static int count;
        internal static void Assert(bool ok, string name)
        {
            if (!ok) throw new Exception("FAILED: " + name);
            count++;
            Console.WriteLine("PASS " + name);
        }

        [STAThread]
        static int Main(string[] args)
        {
            if (args.Length == 1 && args[0] == "--child")
            {
                byte[] a = new byte[48 << 20];
                for (int n = 0; n < a.Length; n += 4096) a[n] = 1;
                Console.WriteLine("ready");
                Console.ReadLine();
                GC.KeepAlive(a);
                return 0;
            }
            string ini = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".ini");
            try
            {
                Native.SetProcessDPIAware();
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                CoreChecks();
                WorkerChecks();
                File.WriteAllLines(ini, new[] { "HotkeyKey=74", "AutoBoost=1", "AutoCooldown=4",
                    "AutoThreshold=80", "Whitelist=Editor|Player", "BallSize=-10", "BallOpacity=200", "Mode=90" });
                Settings s = Settings.Load(ini);
                Assert(s.AutoBoost && s.HotkeyKey == Keys.J && s.AutoCooldown == 4 && s.Whitelist.Contains("editor"), "legacy settings");
                Assert(s.BallSize == 64 && s.BallOpacity == 100 && s.Mode == 2, "settings limits");
                s.Whitelist.Add(@"C:\Test App\beta.exe");
                s.Appearance = 1; s.BallOpacity = 70; s.HistoryRange = 2; s.BallSize = 120;
                Assert(s.Save(), "atomic settings update");
                s = Settings.Load(ini);
                Assert(s.Appearance == 1 && s.BallOpacity == 70 && s.HistoryRange == 2 && s.Whitelist.Count == 3,
                    "settings round-trip");
                using (var ball = new BallTest()) ball.Test();
                MainForm.UiChecks(ini, args.Length == 2 && args[0] == "--render" ? args[1] : null);
                Console.WriteLine("All " + count + " checks passed.");
                return 0;
            }
            catch (Exception ex) { Console.WriteLine(ex); return 1; }
            finally
            {
                if (File.Exists(ini)) File.Delete(ini);
                if (File.Exists(ini + ".tmp")) File.Delete(ini + ".tmp");
            }
        }

        static void CoreChecks()
        {
            var m = MemoryInfo.Read();
            Assert(m.Valid && m.Total > m.Available && m.CommitTotal > 0 && m.CommitUsed > 0 && m.CommitUsed <= m.CommitTotal, "system memory and commit");
            m = new MemoryInfo { Total = 32UL << 30, Available = 5UL << 30 };
            Assert(!m.UnderPressure(80, false) && m.UnderPressure(80, true), "high percent with ample RAM");
            m.Available = 1UL << 30;
            Assert(m.UnderPressure(80, false) && !new MemoryInfo().UnderPressure(80, true), "pressure and failed readings");
            Assert(MemoryInfo.Change(16, 1).StartsWith("−") && MemoryInfo.Change(1, 16).StartsWith("+"), "signed changes");

            long now = DateTime.UtcNow.ToFileTimeUtc();
            long created = now - TimeSpan.FromMinutes(8).Ticks;
            var a = new ProcessTarget(51, "editor", @"C:\A\editor.exe", created, 0, 170UL << 20);
            var b = new ProcessTarget(52, "editor", @"C:\B\editor.exe", created, 0, 180UL << 20);
            var c = new ProcessTarget(53, "editor", @"c:\b\editor.exe", created, 0, 5UL << 20);
            var d = new ProcessTarget(54, "editor", null, 0, 0, 4UL << 20);
            var groups = ProcessList.Group(new[] { a, b, c, d });
            Assert(groups.Count == 3 && groups[0].Targets.Count == 2 && !groups[2].Actionable, "group by verified path, isolate unknowns");
            var req = new BoostRequest { Whitelist = new HashSet<string>(StringComparer.OrdinalIgnoreCase) };
            req.Whitelist.Add(a.Path);
            Assert(!Booster.Eligible(a, req, now) && Booster.Eligible(b, req, now), "path whitelist");
            req.Whitelist.Add("Editor");
            Assert(!Booster.Eligible(b, req, now), "legacy name whitelist");
            req.Whitelist.Clear();
            req.RecentlyActive = name => name == "editor";
            Assert(!Booster.Eligible(a, req, now), "recent foreground protection");
            req.Game = true;
            Assert(!Booster.Eligible(new ProcessTarget(58, "steam", @"D:\Game\steam.exe", created, 0, 200UL << 20), req, now), "game exclusions");
            req.RecentlyActive = null;
            Assert(!Booster.Eligible(c, req, now) && !Booster.Eligible(a, req, created + 100), "small and new processes");
            Assert(Booster.IsSystem("explorer", @"C:\test\explorer.exe") && Booster.IsSystem("example", null), "system and unverified exclusions");
            Console.WriteLine("Fullscreen state: " + Booster.IsFullscreenBusy());
        }

        static Process StartWorker()
        {
            var info = new ProcessStartInfo(Application.ExecutablePath, "--child")
            {
                UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true, CreateNoWindow = true
            };
            var child = Process.Start(info);
            if (child.StandardOutput.ReadLine() != "ready") throw new Exception("Worker did not start");
            return child;
        }

        static void WorkerChecks()
        {
            using (var a = StartWorker())
            {
                try
                {
                    var t = ProcessList.Targets(0).Find(p => p.Pid == a.Id);
                    Assert(t != null && t.Identified && t.Created == a.StartTime.ToFileTimeUtc() &&
                        string.Equals(t.Path, Application.ExecutablePath, StringComparison.OrdinalIgnoreCase), "identify private child");
                    var request = new BoostRequest { Selected = new List<ProcessTarget> { t },
                        Whitelist = new HashSet<string>(StringComparer.OrdinalIgnoreCase) };
                    var stale = new ProcessTarget(t.Pid, t.Name, t.Path, t.Created + 1, 0, 0);
                    var wrong = new ProcessTarget(t.Pid, t.Name, t.Path + ".invalid", t.Created, 0, 0);
                    long cpu; bool failed;
                    Assert(ProcessList.OpenVerified(stale, true, out cpu, out failed) == IntPtr.Zero, "refuse reused PID");
                    Assert(ProcessList.OpenVerified(wrong, false, out cpu, out failed) == IntPtr.Zero, "refuse changed executable");
                    request.Whitelist.Add(t.Path);
                    var result = Booster.Run(request, () => false);
                    Assert(result.Skipped == 1 && result.Done == 0, "enforce whitelist for direct actions");
                    request.Whitelist.Clear();
                    using (var later = StartWorker())
                    {
                        try
                        {
                            result = Booster.Run(request, () => false);
                            Assert(result.Done == 1 && result.Measured == 1 && result.WorkingBefore > result.WorkingAfter, "trim only selected private worker");
                            later.Refresh();
                            Assert(later.WorkingSet64 > (32L << 20) && !later.HasExited, "ignore later same-name instance");
                            // 结束范围仅限由本次测试启动并已核验路径、PID 和创建时间的子进程。
                            request.Terminate = true;
                            result = Booster.Run(request, () => false);
                            Assert(result.Done == 1 && a.WaitForExit(3000) && !later.HasExited, "terminate only confirmed private child");
                            request.Terminate = false;
                        }
                        finally { later.StandardInput.Close(); later.WaitForExit(3000); }
                    }
                    Assert(a.HasExited, "worker has exited");
                    result = Booster.Run(request, () => false);
                    Assert(result.Done == 0 && result.Skipped == 1, "ignore exited target");
                }
                finally { if (!a.HasExited) { a.StandardInput.Close(); a.WaitForExit(3000); } }
            }
        }
    }

    class BallTest : FloatingBall
    {
        public BallTest() : base(1) { }
        public void Test()
        {
            int clicks = 0, moves = 0;
            var hwnd = Handle;
            Clicked += delegate { clicks++; };
            Moved += delegate { moves++; };
            var e = new MouseEventArgs(MouseButtons.Left, 1, 32, 32, 0);
            OnMouseDown(e); OnMouseUp(e);
            Tests.Assert(clicks == 1 && moves == 0, "single click");
            for (int i = 0; i < 11; i++)
            {
                Locked = i == 10;
                OnMouseDown(e);
                var p = Cursor.Position;
                typeof(FloatingBall).GetField("pressCursor", BindingFlags.Instance | BindingFlags.NonPublic)
                    .SetValue(this, new Point(p.X - 40, p.Y));
                OnMouseMove(e); OnMouseUp(e);
            }
            Tests.Assert(clicks == 1 && moves == 10 && !Capture, "10 drags and one locked drag without boosting");
            Configure(new Settings { BallSize = 64, BallOpacity = 60 });
            using (var bmp = Draw()) Tests.Assert(bmp.Width == 64, "ball resize");
        }
    }

    partial class MainForm
    {
        public static void UiChecks(string ini, string render)
        {
            var options = new Settings { ShowBall = false, HotkeyMods = 7, HotkeyKey = Keys.F23 };
            using (var startup = new MainForm(options, true))
            {
                startup.refresh.Stop();
                MemoryInfo sample = startup.current;
                Tests.Assert(sample.Valid && !startup.ball.Visible && !startup.Visible, "tray startup sample");
                int length = startup.history.Count;
                startup.checkAt = 0; startup.checkBaseline = sample.Available;
                startup.UpdateMemory(false);
                Tests.Assert(startup.history.Count == length && startup.checkAt == -1 &&
                    startup.followup.Contains("30"), "follow-up without an extra chart sample");
                startup.OptionsSmokeTest();
                startup.Cleanup();
            }
            using (var f = new MainForm(ini))
            {
                f.SetupExamples();
                f.UpdateMemoryForTest();
                Tests.Assert(f.VisibleApps().Count == 36, "list beyond 30");
                f.search.Text = "app35.exe";
                Tests.Assert(f.VisibleApps().Count == 1, "search by path");
                f.search.Clear();
                f.onlyWhitelist = true;
                Tests.Assert(f.VisibleApps().Count == 1, "whitelist filter");
                f.onlyWhitelist = false;
                for (int theme = 0; theme < 2; theme++)
                {
                    f.settings.Appearance = theme;
                    f.ApplyAppearance();
                    using (var all = new Bitmap(W * 4, H))
                    using (var dest = Graphics.FromImage(all))
                    {
                        for (int page = 0; page < 4; page++)
                        {
                            f.tab = Math.Min(2, page);
                            f.settingsPage = Math.Max(0, page - 2);
                            using (var bmp = new Bitmap(W, H))
                            using (var g = Graphics.FromImage(bmp))
                            {
                                f.OnPaint(new PaintEventArgs(g, f.ClientRectangle));
                                dest.DrawImageUnscaled(bmp, W * page, 0);
                                Tests.Assert(f.regions.Count > 5, "draw theme " + theme + " page " + page);
                            }
                        }
                        if (render != null)
                        {
                            Directory.CreateDirectory(render);
                            all.Save(Path.Combine(render, theme == 0 ? "dark.png" : "light.png"), System.Drawing.Imaging.ImageFormat.Png);
                        }
                    }
                }
                f.CheckModeThemes(render);
                f.CheckVisibleActions();
                f.ball.Dispose();
                f.searchFont.Dispose();
                if (f.background != null) f.background.Dispose();
                f.menu.Dispose();
            }
        }

        void CheckModeThemes(string render)
        {
            tab = 0;
            ball.SetPercent(current.Percent);
            for (int theme = 0; theme <= 1; ++theme)
            {
                settings.Appearance = theme;
                ApplyAppearance();
                using (var all = new Bitmap(W * 3 + 32, H))
                using (var dest = Graphics.FromImage(all))
                using (var glyphs = new Bitmap(96 * 3, 96))
                using (var gg = Graphics.FromImage(glyphs))
                {
                    dest.Clear(Theme.Light ? Color.FromArgb(216, 222, 235) : Color.FromArgb(3, 5, 11));
                    for (int m = 0; m < 3; ++m)
                    {
                        using (var bmp = new Bitmap(W, H))
                        using (var g = Graphics.FromImage(bmp))
                        {
                            OnPaint(new PaintEventArgs(g, ClientRectangle));
                            var picker = regions.Find(z => z.Id == "mode" + m);
                            picker.Click();
                            Tests.Assert(settings.Mode == m && Theme.Mode == m && ball.Mode == m &&
                                Theme.Light == (theme == 1), "mode and theme " + m + "/" + theme);
                            g.ResetTransform();
                            OnPaint(new PaintEventArgs(g, ClientRectangle));
                            Tests.Assert(regions.Exists(z => z.Id == "boost") &&
                                regions.Exists(z => z.Id == (m == 2 ? "manual-whitelist" : "ov-auto")), "mode controls " + m);
                            dest.DrawImageUnscaled(bmp, (W + 16) * m, 0);
                        }
                        using (var preview = ball.Draw()) gg.DrawImageUnscaled(preview, m * 96, 0);
                    }
                    if (render != null)
                    {
                        all.Save(Path.Combine(render, theme == 0 ? "modes-dark.png" : "modes-light.png"), System.Drawing.Imaging.ImageFormat.Png);
                        if (theme == 0) glyphs.Save(Path.Combine(render, "balls.png"), System.Drawing.Imaging.ImageFormat.Png);
                    }
                }
            }
            SetMode(0);
            Tests.Assert(Theme.Mode == 0 && autoItem.Enabled, "return to smart mode");
        }

        void CheckVisibleActions()
        {
            tab = 1;
            using (var page = new Bitmap(W, H))
            using (var g = Graphics.FromImage(page))
                OnPaint(new PaintEventArgs(g, ClientRectangle));
            var first = apps[0];
            var check = regions.Find(z => z.Id == "check:" + first.Key);
            Tests.Assert(check != null && regions.Find(z => z.Id.StartsWith("kill:")) == null, "selection control, no one-click kill");
            check.Click();
            Tests.Assert(selectedApps.ContainsKey(first.Key), "checkbox captures selection");
            first.Targets.Add(new ProcessTarget(11111, first.Name, first.Path, 123L, 0, 10UL));
            Tests.Assert(selectedApps[first.Key].Count == 1, "selection snapshot remains frozen");
            ToggleWhitelist(first);
            Tests.Assert(Whitelisted(first) && !selectedApps.ContainsKey(first.Key), "adding protection clears selection");
            ToggleWhitelist(first);
            Tests.Assert(!Whitelisted(first), "remove protection");
        }

        void OptionsSmokeTest()
        {
            settings.AutoBoost = true;
            fullScreen = true;
            current.Available = 1;
            overSince = 0;
            CheckAutoBoost();
            Tests.Assert(!busy && overSince == -1, "fullscreen suspends auto");
            settings.SkipFullscreen = false;
            settings.Mode = 1;
            overSince = 0; CheckAutoBoost();
            Tests.Assert(!busy && overSince == -1, "game fullscreen always suspends auto");
            fullScreen = false;
            current.Available = 1;
            CheckAutoBoost();
            Tests.Assert(!busy && overSince >= 0, "sustain period");
            Tests.Assert(!AutoDue(9999, 0, -1, 4) && AutoDue(10000, 0, -1, 4), "10 second boundary");
            Tests.Assert(!AutoDue(240999, 0, 1000, 4) && AutoDue(241000, 0, 1000, 4), "4 minute cooldown boundary");
            settings.AutoBoost = false;
        }

        MainForm(string ini)
        {
            settings = Settings.Load(ini);
            settings.Appearance = 0;
            Theme.Apply(0);
            scale = 1;
            ClientSize = new Size(W, H);
            menu = new ContextMenuStrip();
            menu.Items.Add("立即加速");
            autoItem = new ToolStripMenuItem("自动加速");
            menu.Items.Add(autoItem);
            ball = new FloatingBall(1);
            InitSearch();
        }

        void SetupExamples()
        {
            settings.Whitelist.Clear();
            settings.Mode = 0; settings.HistoryRange = 0;
            hotkeyRegistered = true;
            hotkeyText = "已启用 · 点击右侧修改";
            hotkeyColor = Theme.Muted;
            resultText = ModeHint();
            current = new MemoryInfo { Total = 16UL << 30, Available = 7UL << 30, CommitTotal = 32UL << 30, CommitUsed = 14UL << 30 };
            shown = current.Percent;
            for (int i = 0; i < 60; i++) history.Add(new Sample { Seconds = i - 59, Value = 55 + (int)(Math.Sin(i / 7.0) * 4) });
            string[] names = { "浏览器", "编辑器", "终端", "笔记", "照片查看器", "某个名称超过二十个字的应用程序标题" };
            var items = new List<ProcessTarget>();
            for (int i = 0; i < 36; i++)
            {
                var t = new ProcessTarget(5000 + i, "app" + i, @"D:\Apps\app" + i + ".exe", 1000L + i, 0, (2048UL << 20) / (ulong)(i + 1));
                items.Add(t);
            }
            apps = ProcessList.Group(items);
            for (int i = 0; i < names.Length; i++) apps[i].Display = names[i];
            settings.Whitelist.Add(apps[1].Path);
            selectedApps[apps[2].Key] = new List<ProcessTarget>(apps[2].Targets);
        }

        void UpdateMemoryForTest()
        {
            settings.Mode = 2;
            lastRun = -1;
            current.Available = 1;
            overSince = 0;
            CheckAutoBoost();
            Tests.Assert(!busy && overSince == -1, "manual mode suppresses auto");
            current.Available = 7UL << 30;
            settings.Mode = 0;
        }
    }
}
