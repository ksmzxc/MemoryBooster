using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace MemoryBooster
{
    partial class MainForm
    {
        readonly Dictionary<string, long> activeApps = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        long checkAt = -1;
        ulong checkBaseline;
        int ticks;
        volatile bool cancelBatch;
        bool automaticRunning;

        void ObserveForeground()
        {
            int pid;
            string name = Booster.Foreground(out pid);
            long now = uptime.ElapsedMilliseconds;
            lock (activeApps)
            {
                if (name != null) activeApps[name] = now;
                if (ticks % 60 == 0)
                {
                    foreach (var key in new List<string>(activeApps.Keys))
                        if (now - activeApps[key] > 300000) activeApps.Remove(key);
                }
            }
        }

        bool WasActive(string name, bool game)
        {
            lock (activeApps)
            {
                long last;
                return activeApps.TryGetValue(name, out last) && uptime.ElapsedMilliseconds - last < (game ? 300000 : 90000);
            }
        }

        void SaveSettings()
        {
            bool ok = settings.Save();
            if (!ok && !saveWarning)
                tray.ShowBalloonTip(4000, Text, "配置未能写入，本次修改仅在当前运行期间有效。", ToolTipIcon.Warning);
            saveWarning = !ok;
        }

        void ApplyAppearance()
        {
            if (!Theme.Apply(settings.Appearance, settings.Mode)) return;
            BackColor = Theme.Bg;
            if (background != null) { background.Dispose(); background = null; }
            resultColor = procColor = Theme.Muted;
            hotkeyColor = hotkeyRegistered ? Theme.Muted : Theme.Bad;
            search.BackColor = Theme.Input;
            search.ForeColor = Theme.Text;
            menu.BackColor = Theme.Panel;
            if (IsHandleCreated)
            {
                try
                {
                    int border = ColorTranslator.ToWin32(Theme.Mix(Theme.Bg, Theme.Accent, .23f));
                    Native.DwmSetWindowAttribute(Handle, 34, ref border, 4);
                }
                catch (Exception) { }
            }
            if (tray != null)
            {
                Icon old = Icon;
                Icon = MakeIcon();
                tray.Icon = Icon;
                if (old != null) old.Dispose();
            }
            Invalidate();
        }

        void UpdateBallVisibility()
        {
            bool show = settings.ShowBall && !(fullScreen && settings.HideBallFullscreen);
            if (ball.Visible != show) { if (show) ball.ClampToScreen(); ball.Visible = show; }
        }

        void Tick()
        {
            ticks++;
            ObserveForeground();
            fullScreen = Booster.IsFullscreenBusy();
            UpdateBallVisibility();
            if (settings.Appearance == 2 && ticks % 5 == 0) ApplyAppearance();
            UpdateMemory(true);
            CheckAutoBoost();
            if (Visible && WindowState != FormWindowState.Minimized && tab == 1 &&
                ticks % 4 == 0 && !ListR.Contains(mouse) && !busy && (procMenu == null || !procMenu.Visible))
                RefreshProcesses();
        }

        void UpdateMemory(bool sample)
        {
            MemoryInfo next = MemoryInfo.Read();
            samplingFailed = !next.Valid;
            if (next.Valid)
            {
                current = next;
                if (sample)
                {
                    long seconds = uptime.ElapsedMilliseconds / 1000;
                    var point = new Sample { Seconds = seconds, Value = current.Percent };
                    if (history.Count > 0 && history[history.Count - 1].Seconds == seconds)
                        history[history.Count - 1] = point;
                    else history.Add(point);
                    int start = 0;
                    while (start < history.Count && history[start].Seconds < seconds - 1800) start++;
                    if (start > 0) history.RemoveRange(0, start);
                }
                if (checkAt >= 0 && uptime.ElapsedMilliseconds >= checkAt)
                {
                    followup = "30 秒后 · 可用内存较操作前 " + MemoryInfo.Change(checkBaseline, current.Available);
                    checkAt = -1;
                }
                ball.SetPercent(current.Percent);
            }
            string info = samplingFailed ? "采样失败" : "占用 " + current.Percent + "% · 可用 " + MemoryInfo.Format(current.Available);
            string caption = "内存加速 · " + info;
            if (caption != tray.Text) tray.Text = caption;
            if (Visible && WindowState != FormWindowState.Minimized)
            {
                if (tab == 0 && Math.Abs(shown - current.Percent) > 0.05f) Kick();
                else if (tab == 0) Invalidate();
            }
        }

        string ModeHint()
        {
            if (settings.Mode == 2) return "勾选要整理的应用，自动加速已暂停";
            if (settings.Mode == 1) return "保护近 5 分钟使用的应用、常见启动器和语音软件";
            return "跳过最近 90 秒使用的应用，优先整理空闲后台";
        }

        void SetMode(int mode)
        {
            if (mode == settings.Mode || busy) return;
            settings.Mode = mode;
            ApplyAppearance();
            ball.Mode = mode;
            menu.Items[0].Text = mode == 2 ? "选择应用" : "立即加速";
            autoItem.Enabled = mode != 2;
            autoItem.Checked = mode != 2 && settings.AutoBoost;
            overSince = -1;
            SaveSettings();
            if (checkAt < 0) followup = "";
            SetResult(ModeHint(), Theme.Muted);
            Kick();
        }

        static bool AutoDue(long now, long sustainedFrom, long previous, int cooldownMinutes)
        {
            return sustainedFrom >= 0 && now - sustainedFrom >= AutoSustainSeconds * 1000 &&
                (previous < 0 || now - previous >= cooldownMinutes * 60000L);
        }

        long lastAutoSample = -1;
        void CheckAutoBoost()
        {
            bool avoidFull = settings.SkipFullscreen || settings.Mode == 1;
            if (!settings.AutoBoost || settings.Mode == 2 || busy || samplingFailed ||
                (avoidFull && fullScreen) || current.Percent < settings.AutoThreshold ||
                !current.UnderPressure(settings.AutoThreshold, Booster.LowMemorySignaled()))
            { overSince = -1; return; }

            long now = uptime.ElapsedMilliseconds;
            // 睡眠唤醒或长时间卡顿后重新观察，不把缺失的采样视为持续高压。
            if (overSince < 0 || now - lastAutoSample > 3000) overSince = now;
            lastAutoSample = now;
            if (!AutoDue(now, overSince, lastRun, settings.AutoCooldown)) return;
            overSince = -1;
            StartJob(null, false, true);
        }

        void Boost()
        {
            if (busy || exiting || recording) return;
            if (settings.Mode == 2)
            {
                ShowMain();
                SwitchTab(1);
                onlyWhitelist = false;
                scroll = 0; search.Clear();
                SetProcStatus("勾选应用后点击「清理所选」，白名单应用会跳过", Theme.Muted);
                return;
            }
            StartJob(null, false, false);
        }

        void StartJob(List<ProcessTarget> selected, bool terminate, bool automatic)
        {
            if (busy || exiting) return;
            busy = true; automaticRunning = automatic; cancelBatch = false; overSince = -1;
            bool game = settings.Mode == 1;
            ObserveForeground();
            var req = new BoostRequest
            {
                Selected = selected, Game = game, Automatic = automatic, Terminate = terminate,
                Threshold = settings.AutoThreshold, SkipFullscreen = settings.SkipFullscreen || game,
                Whitelist = settings.WhitelistCopy(), RecentlyActive = name => WasActive(name, game)
            };
            if (selected == null) lastRun = uptime.ElapsedMilliseconds;
            string message = terminate ? "正在结束选中的实例…" : selected != null ? "正在清理所选应用…" :
                automatic ? "内存余量较低，正在检查后台应用…" : "正在检查后台应用的活动情况…";
            SetResult(message, Theme.Muted);
            SetProcStatus(message, Theme.Muted);
            followup = ""; checkAt = -1;
            ball.SetBusy(!terminate);
            Kick();
            Task.Factory.StartNew(() => Booster.Run(req, () => exiting || cancelBatch)).ContinueWith(t =>
                SafeBeginInvoke(delegate { FinishJob(t, automatic); }));
        }

        void FinishJob(Task<BoostResult> task, bool automatic)
        {
            busy = false;
            automaticRunning = false;
            ball.SetBusy(false);
            if (task.IsFaulted)
            {
                string error = "操作失败 · " + task.Exception.GetBaseException().Message;
                SetResult(error, Theme.Bad); SetProcStatus(error, Theme.Bad);
                return;
            }
            var r = task.Result;
            string text = r.Counts;
            if (cancelBatch && r.Done == 0) text = "自动加速已取消";
            else if (r.Done == 0 && r.Failed == 0)
                text = r.Manual ? "目标已退出或受保护，已跳过 " + r.Skipped + " 个进程" : "暂无需要整理的空闲后台进程";
            else if (r.Done > 0 && !r.Terminate)
            {
                lastRun = uptime.ElapsedMilliseconds;
                lastBoost = DateTime.Now;
                if (automatic) autoCount++;
                if (r.Manual && r.Measured > 0)
                    text += " · 工作集 " + MemoryInfo.Change(r.WorkingBefore, r.WorkingAfter);
                else if (!r.Manual && r.Before.Valid && r.After.Valid)
                    text += " · 可用 " + MemoryInfo.Change(r.Before.Available, r.After.Available);
                if (r.Before.Valid && r.After.Valid)
                {
                    checkBaseline = r.Before.Available;
                    checkAt = uptime.ElapsedMilliseconds + 30000;
                    followup = "全机可用 " + MemoryInfo.Format(r.Before.Available) + " → " + MemoryInfo.Format(r.After.Available) + " · 30 秒后复查";
                }
            }
            Color color = r.Failed > 0 ? Theme.Warn : r.Done > 0 ? Theme.Good : Theme.Muted;
            SetResult(text, color);
            SetProcStatus(text, color);
            if (r.Manual && !r.Terminate) selectedApps.Clear();
            if (!r.Terminate)
            {
                string flash = r.Done > 0 ? "已整理\n" + r.Done + " 个进程" : r.Failed > 0 ? "未完成\n请查看" : "无需清理\n已跳过";
                ball.Flash(flash);
            }
            UpdateMemory(false);
            if (tab == 1 && Visible) RefreshProcesses();
            if (!automatic && !ball.Visible && !Visible) tray.ShowBalloonTip(2500, Text, text, ToolTipIcon.Info);
        }
    }
}
