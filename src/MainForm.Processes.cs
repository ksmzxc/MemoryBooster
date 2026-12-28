using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace MemoryBooster
{
    partial class MainForm
    {
        const float RowH = 62;
        static readonly RectangleF ListR = new RectangleF(28, 192, W - 56, 414);
        readonly Dictionary<string, List<ProcessTarget>> selectedApps =
            new Dictionary<string, List<ProcessTarget>>(StringComparer.OrdinalIgnoreCase);
        List<AppGroup> apps = new List<AppGroup>();
        bool loadingApps, onlyWhitelist;
        int sortMode;
        float scroll;
        ContextMenuStrip procMenu;
        readonly TextBox search = new TextBox();
        Font searchFont;
        string procText = "可按名称或路径搜索，点击「更多」查看文件位置";
        Color procColor = Theme.Muted;
        long procStatusUntil;

        void InitSearch()
        {
            searchFont = Theme.Font(12.5f * scale, FontStyle.Regular);
            search.Font = searchFont;
            search.BorderStyle = BorderStyle.None;
            search.Visible = false;
            search.BackColor = Theme.Input;
            search.ForeColor = Theme.Text;
            search.AccessibleName = "搜索进程名称或路径";
            search.MaxLength = 512;
            search.SetBounds(S(82), S(126) - search.PreferredHeight / 2, S(295), search.PreferredHeight);
            search.TextChanged += delegate { scroll = 0; Invalidate(); };
            search.GotFocus += delegate { Invalidate(); };
            search.LostFocus += delegate { Invalidate(); };
            search.MouseWheel += (s, e) => ScrollProcesses(-e.Delta / 120f * RowH);
            Controls.Add(search);
        }

        void RefreshProcesses()
        {
            if (loadingApps || exiting) return;
            loadingApps = true;
            Task.Factory.StartNew(() => ProcessList.Snapshot()).ContinueWith(t =>
            {
                SafeBeginInvoke(delegate
                {
                    loadingApps = false;
                    if (t.IsFaulted)
                    {
                        Debug.WriteLine(t.Exception);
                        SetProcStatus("更新进程失败，已保留上次列表", Theme.Warn);
                        return;
                    }
                    apps = t.Result;
                    ProcessList.Prune(apps);
                    // 只移除已经消失的实例，不向用户的选择补入新启动的 PID。
                    var live = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var a in apps)
                        foreach (var p in a.Targets) live.Add(Identity(p));
                    foreach (string key in new List<string>(selectedApps.Keys))
                    {
                        selectedApps[key].RemoveAll(p => !live.Contains(Identity(p)));
                        if (selectedApps[key].Count == 0) selectedApps.Remove(key);
                    }
                    ScrollProcesses(0);
                });
            });
        }

        static string Identity(ProcessTarget p) { return p.Pid + "/" + p.Created + "/" + p.Path; }

        string RuleFor(AppGroup a)
        {
            if (settings.Whitelist.Contains(a.Name)) return a.Name;
            return a.Key;
        }

        bool Whitelisted(AppGroup a) { return settings.Whitelist.Contains(RuleFor(a)); }

        List<AppGroup> VisibleApps()
        {
            string q = search.Text.Trim();
            var list = new List<AppGroup>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var a in apps)
            {
                if (onlyWhitelist && !Whitelisted(a)) continue;
                list.Add(a);
                seen.Add(a.Key); seen.Add(a.Name);
            }
            if (onlyWhitelist)
                foreach (string rule in settings.Whitelist)
                {
                    if (seen.Contains(rule)) continue;
                    bool path = rule.IndexOf('\\') >= 0;
                    string name = path ? Path.GetFileNameWithoutExtension(rule) : rule;
                    list.Add(new AppGroup { Name = name, Key = rule, Display = name, Path = path ? rule : null });
                }
            if (q.Length != 0)
                list.RemoveAll(a => a.Name.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0 &&
                    a.Display.IndexOf(q, StringComparison.CurrentCultureIgnoreCase) < 0 &&
                    a.Key.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0);
            list.Sort((a, b) =>
            {
                int c = sortMode == 1 ? string.Compare(a.Display, b.Display, StringComparison.CurrentCultureIgnoreCase)
                    : sortMode == 2 ? b.Targets.Count.CompareTo(a.Targets.Count) : b.Memory.CompareTo(a.Memory);
                return c != 0 ? c : string.Compare(a.Key, b.Key, StringComparison.OrdinalIgnoreCase);
            });
            return list;
        }

        void ShowProcessMenu(PointF logical, Point client)
        {
            var view = RectangleF.Inflate(ListR, -4, -4);
            if (!view.Contains(logical)) return;
            var list = VisibleApps();
            int idx = (int)((logical.Y - view.Y + scroll) / RowH);
            if (idx >= 0 && idx < list.Count) OpenMenu(list[idx], PointToScreen(client));
        }

        void OpenMenu(AppGroup a, Point location)
        {
            if (procMenu != null) procMenu.Dispose();
            procMenu = new ContextMenuStrip { Renderer = new DarkMenuRenderer(), Font = menuFont, BackColor = Theme.Panel };
            if (a.Path != null)
            {
                var item = procMenu.Items.Add("打开文件所在位置", null, delegate
                {
                    try { Process.Start("explorer.exe", "/select,\"" + a.Path + "\""); }
                    catch (Exception) { SetProcStatus("无法打开文件位置", Theme.Bad); }
                });
                item.ToolTipText = a.Path;
                procMenu.Items.Add("复制完整路径", null, delegate { CopyInfo(a.Path); });
            }
            procMenu.Items.Add("复制进程名 (" + a.Name + ")", null, delegate { CopyInfo(a.Name); });
            bool wl = Whitelisted(a);
            if (wl || a.Actionable)
                procMenu.Items.Add(wl ? "移出白名单" : "加入白名单", null, delegate { ToggleWhitelist(a); }).Enabled = !busy;
            if (a.Actionable)
            {
                procMenu.Items.Add(new ToolStripSeparator());
                procMenu.Items.Add("清理工作集", null, delegate { TrimApp(a); }).Enabled = !busy && !wl;
                procMenu.Items.Add("结束进程…", null, delegate { KillApp(a); }).Enabled = !busy && !wl;
            }
            foreach (ToolStripItem it in procMenu.Items)
                if (!(it is ToolStripSeparator)) it.Padding = new Padding(0, S(3), S(8), S(3));
            procMenu.Show(location);
        }

        void CopyInfo(string value)
        {
            try { Clipboard.SetText(value); SetProcStatus("已复制到剪贴板", Theme.Accent); }
            catch (Exception) { SetProcStatus("剪贴板正忙，请稍后重试", Theme.Warn); }
        }

        void ScrollProcesses(float d)
        {
            float max = Math.Max(0, VisibleApps().Count * RowH - (ListR.Height - 8));
            scroll = Math.Max(0, Math.Min(max, scroll + d));
            Invalidate();
        }

        void SetProcStatus(string text, Color color)
        {
            procText = text; procColor = color; procStatusUntil = uptime.ElapsedMilliseconds + 6000;
            Invalidate();
        }

        void DrawProcesses(Graphics g)
        {
            var find = new RectangleF(28, 109, W - 56, 34);
            Theme.FillRound(g, find, 10, Theme.Input);
            Theme.StrokeRound(g, find, 10, search.Focused ? Theme.Accent : Theme.Tint(32), 1);
            Zone("focus", find, delegate { search.Focus(); });
            Label(g, "搜索", 12, Theme.Muted, 34, 109, 44, 34);
            if (search.TextLength > 0)
            {
                var clear = new RectangleF(382, 110, 46, 32);
                bool hot = Zone("clear", clear, delegate { search.Clear(); search.Focus(); });
                Label(g, "清空", 11, hot ? Theme.Accent : Theme.Muted, 382, 110, 46, 32);
            }
            else Label(g, "Ctrl+F", 10, Theme.Faint, 380, 110, 44, 32);

            var list = VisibleApps();
            Segments(g, "proc-filter", new RectangleF(28, 151, 220, 32),
                new[] { "全部 " + apps.Count, "白名单 " + settings.Whitelist.Count }, onlyWhitelist ? 1 : 0,
                i => { onlyWhitelist = i == 1; scroll = 0; Invalidate(); });
            string[] sorts = { "内存", "名称", "进程数" };
            SmallButton(g, "sort", new RectangleF(256, 151, 106, 32), "排序 · " + sorts[sortMode], Theme.Muted, false,
                delegate { sortMode = (sortMode + 1) % 3; scroll = 0; Invalidate(); });
            SmallButton(g, "reload", new RectangleF(370, 151, 62, 32), loadingApps ? "读取中" : "刷新", Theme.Accent, false, RefreshProcesses);

            Theme.Card(g, ListR, 16);
            var view = RectangleF.Inflate(ListR, -4, -4);
            if (list.Count == 0)
            {
                string msg = loadingApps ? "正在读取进程…" : search.TextLength > 0 ? "没有匹配的应用" :
                    onlyWhitelist ? "白名单为空，可在全部应用中添加" : "暂时没有可显示的应用";
                Label(g, msg, 12, Theme.Muted, view.X, view.Y, view.Width, view.Height);
            }
            else
            {
                ulong top = 1;
                foreach (var a in list) top = Math.Max(top, a.Memory);
                var state = g.Save();
                using (var clip = Theme.Round(view, 12)) g.SetClip(clip);
                for (int i = (int)(scroll / RowH); i < list.Count; i++)
                {
                    var r = new RectangleF(view.X, view.Y + i * RowH - scroll, view.Width, RowH);
                    if (r.Top >= view.Bottom) break;
                    DrawAppRow(g, list[i], r, view, top);
                }
                g.Restore(state);
                float content = list.Count * RowH;
                if (content > view.Height)
                {
                    float th = Math.Max(25, view.Height * view.Height / content);
                    float ty = view.Y + (view.Height - th) * scroll / (content - view.Height);
                    Theme.FillRound(g, new RectangleF(ListR.Right - 6, ty, 3, th), 1.5f, Theme.Tint(70));
                }
            }
            int count = selectedApps.Count;
            Label(g, "共 " + list.Count + " 项   ·   已选 " + count, 11.5f, Theme.Muted, 28, 616, 145, 34, StringAlignment.Near);
            if (count > 0)
                SmallButton(g, "none", new RectangleF(174, 616, 94, 34), "清空选择", Theme.Muted, false,
                    delegate { if (!busy) { selectedApps.Clear(); Invalidate(); } });
            SmallButton(g, "apply", new RectangleF(278, 616, 154, 34), busy ? "正在处理…" : "清理所选 (" + count + ")",
                count > 0 && !busy ? Theme.Accent : Theme.Faint, count > 0 && !busy, TrimSelected);
            int row = (int)((mouse.Y - view.Top + scroll) / RowH);
            string path = !busy && uptime.ElapsedMilliseconds >= procStatusUntil && view.Contains(mouse) &&
                row >= 0 && row < list.Count ? list[row].Path : null;
            Label(g, path ?? procText, 11.5f, path == null ? procColor : Theme.Muted, 18, 656, W - 36, 24);
        }

        void DrawAppRow(Graphics g, AppGroup a, RectangleF r, RectangleF view, ulong top)
        {
            bool wl = Whitelisted(a);
            bool on = selectedApps.ContainsKey(a.Key);
            bool over = r.Contains(mouse) && view.Contains(mouse);
            if (on || over) Theme.FillRound(g, RectangleF.Inflate(r, -2, -2), 10, on ? Theme.A(Theme.Accent, 23) : Theme.Tint(10));
            int before = regions.Count;
            var check = new RectangleF(r.X + 10, r.Y + 23, 16, 16);
            if (a.Actionable && !wl)
            {
                Theme.StrokeRound(g, check, 4, on ? Theme.Accent : Theme.Tint(75), 1.2f);
                if (on) Theme.FillRound(g, RectangleF.Inflate(check, -3, -3), 2, Theme.Accent);
                Zone("check:" + a.Key, new RectangleF(r.X, r.Y, 223, r.Height), delegate
                {
                    if (busy) return;
                    if (!selectedApps.Remove(a.Key)) selectedApps[a.Key] = new List<ProcessTarget>(a.Targets);
                    Invalidate();
                });
            }
            var ic = new RectangleF(r.X + 35, r.Y + 16, 30, 30);
            if (a.Icon != null) g.DrawImage(a.Icon, ic);
            else
            {
                Theme.FillRound(g, ic, 9, Theme.A(Theme.Secondary, 50));
                Label(g, a.Name.Length > 0 ? a.Name.Substring(0, 1).ToUpper() : "?", 14, Theme.Text, ic.X, ic.Y, ic.Width, ic.Height);
            }
            float x = r.X + 73, width = 146;
            Label(g, a.Display, 12.5f, Theme.Text, x, r.Y + 8, width, 20, StringAlignment.Near);
            string sub = a.Running ? MemoryInfo.Format(a.Memory) + (a.Targets.Count > 1 ? " · " + a.Targets.Count + " 个进程" : "") : "未运行";
            Label(g, sub, 11, Theme.Muted, x, r.Y + 29, width, 16, StringAlignment.Near);
            if (a.Running)
            {
                var bar = new RectangleF(x + 2, r.Y + 49, width - 10, 3);
                Theme.FillRound(g, bar, 1.5f, Theme.Tint(22));
                Theme.FillRound(g, new RectangleF(bar.X, bar.Y, Math.Max(3, bar.Width * a.Memory / top), 3), 1.5f, Theme.Accent);
            }
            float by = r.Y + 18;
            if (a.Actionable || wl)
            {
                SmallButton(g, "wl:" + a.Key, new RectangleF(r.Right - 170, by, 59, 26),
                    wl ? "已保护" : "白名单", wl ? Theme.Good : Theme.Muted, wl, delegate { ToggleWhitelist(a); });
                if (a.Actionable && !wl)
                    SmallButton(g, "trim:" + a.Key, new RectangleF(r.Right - 105, by, 46, 26),
                        "清理", busy ? Theme.Faint : Theme.Accent, false, delegate { TrimApp(a); });
            }
            else Label(g, "仅查看", 11, Theme.Faint, r.Right - 159, by, 85, 26);
            SmallButton(g, "more:" + a.Key, new RectangleF(r.Right - 53, by, 44, 26),
                "更多", Theme.Muted, false, delegate { OpenMenu(a, Cursor.Position); });
            for (int i = regions.Count - 1; i >= before; i--)
            {
                var crop = RectangleF.Intersect(regions[i].R, view);
                if (crop.Width <= 0 || crop.Height <= 0) regions.RemoveAt(i);
                else regions[i].R = crop;
            }
        }

        void ToggleWhitelist(AppGroup a)
        {
            if (busy) return;
            string key = RuleFor(a);
            if (settings.Whitelist.Remove(key))
                SetProcStatus(key == a.Name ? "已移除旧版同名保护规则 · " + a.Name : "已移出白名单 · " + a.Display, Theme.Muted);
            else if (a.Actionable)
            {
                settings.Whitelist.Add(a.Path);
                selectedApps.Remove(a.Key);
                SetProcStatus("已保护此路径的应用 · " + a.Display, Theme.Good);
            }
            SaveSettings();
            ScrollProcesses(0);
        }

        void TrimSelected()
        {
            if (busy) return;
            var targets = new List<ProcessTarget>();
            foreach (var group in selectedApps.Values) targets.AddRange(group);
            if (targets.Count == 0) { SetProcStatus("请先勾选要清理的应用", Theme.Warn); return; }
            StartJob(targets, false, false);
        }

        void TrimApp(AppGroup a)
        {
            if (!busy && a.Actionable && !Whitelisted(a)) StartJob(new List<ProcessTarget>(a.Targets), false, false);
        }

        void KillApp(AppGroup a)
        {
            if (busy || !a.Actionable || Whitelisted(a)) return;
            var targets = new List<ProcessTarget>(a.Targets);
            busy = true;
            DialogResult answer;
            try
            {
                answer = MessageBox.Show(this, "确定强制结束 " + a.Display + " 的 " + targets.Count +
                    " 个进程吗？\n\n" + a.Path + "\n\n未保存的数据将会丢失。后来启动的实例不会被结束。",
                    "确认结束进程", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
            }
            finally { busy = false; Invalidate(); }
            if (answer == DialogResult.OK) StartJob(targets, true, false);
        }
    }
}
