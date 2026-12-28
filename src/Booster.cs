using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace MemoryBooster
{
    struct MemoryInfo
    {
        public ulong Total, Available, CommitTotal, CommitUsed;
        public bool Valid { get { return Total != 0 && Available <= Total; } }
        public ulong Used { get { return Total > Available ? Total - Available : 0; } }
        public int Percent { get { return Total == 0 ? 0 : (int)Math.Round(Used * 100.0 / Total); } }

        public static MemoryInfo Read()
        {
            var m = new MemoryInfo();
            Native.PERFORMANCE_INFORMATION p;
            if (Native.GetPerformanceInfo(out p, (uint)Marshal.SizeOf(typeof(Native.PERFORMANCE_INFORMATION))))
            {
                ulong page = p.PageSize.ToUInt64();
                m.Total = p.PhysicalTotal.ToUInt64() * page;
                m.Available = p.PhysicalAvailable.ToUInt64() * page;
                m.CommitTotal = p.CommitLimit.ToUInt64() * page;
                m.CommitUsed = p.CommitTotal.ToUInt64() * page;
            }
            if (!m.Valid)
            {
                var s = new Native.MEMORYSTATUSEX();
                if (!Native.GlobalMemoryStatusEx(s)) return new MemoryInfo();
                m.Total = s.ullTotalPhys; m.Available = s.ullAvailPhys;
            }
            return m;
        }

        public ulong Reserve { get { return Math.Max(768UL << 20, Math.Min(2UL << 30, Total / 10)); } }

        public bool UnderPressure(int threshold, bool lowSignal)
        {
            if (!Valid || Used * 100.0 < threshold * (double)Total) return false;
            return lowSignal || Available <= Reserve;
        }

        public static string Format(ulong bytes)
        {
            double mb = bytes / 1048576.0;
            if (mb >= 1024) return (mb / 1024).ToString("0.00") + " GiB";
            if (mb > 0 && mb < 1) return "<1 MiB";
            return mb.ToString("0") + " MiB";
        }

        public static string Change(ulong before, ulong after)
        {
            if (before == after) return "0 MiB";
            return after > before ? "+" + Format(after - before) : "−" + Format(before - after);
        }
    }

    sealed class BoostResult
    {
        public MemoryInfo Before, After;
        public int Done, Skipped, Failed, Measured;
        public ulong WorkingBefore, WorkingAfter;
        public bool Manual, Terminate;
        public string Counts
        {
            get
            {
                return (Terminate ? "已结束 " : "已整理 ") + Done + " 个进程" +
                    (Skipped > 0 ? " · 跳过 " + Skipped : "") + (Failed > 0 ? " · 失败 " + Failed : "");
            }
        }
    }

    sealed class BoostRequest
    {
        public bool Game, Automatic, Terminate, SkipFullscreen;
        public int Threshold;
        public List<ProcessTarget> Selected;
        public HashSet<string> Whitelist;
        public Func<string, bool> RecentlyActive;
    }

    static class Booster
    {
        static readonly HashSet<string> Protected = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Idle", "System", "Registry", "Memory Compression", "smss", "csrss", "wininit",
            "winlogon", "services", "lsass", "LsaIso", "dwm", "audiodg", "fontdrvhost",
            "MsMpEng", "NisSrv", "SecurityHealthService", "vmmem", "vmmemWSL", "svchost"
        };

        static readonly HashSet<string> ShellApps = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "explorer", "sihost", "ctfmon", "StartMenuExperienceHost", "SearchHost", "ShellExperienceHost",
            "TextInputHost", "ApplicationFrameHost", "RuntimeBroker", "ShellHost", "conhost"
        };

        static readonly HashSet<string> GameApps = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "steam", "steamwebhelper", "EpicGamesLauncher", "EpicWebHelper", "Battle.net", "Agent",
            "RiotClientServices", "RiotClientUx", "RiotClientUxRender", "WeGame", "UbisoftConnect",
            "EADesktop", "GalaxyClient", "XboxPcApp", "GameBar", "GameBarFTServer", "Discord",
            "DiscordCanary", "DiscordPTB", "Teamspeak", "ts3client_win64", "YY", "QQ", "Weixin", "WeChat",
            "KOOK", "obs32", "obs64", "NVIDIA Share", "NVIDIA Overlay", "Overwolf"
        };

        static readonly string WindowsDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows).TrimEnd('\\') + "\\";
        public static bool IsProtected(string name) { return Protected.Contains(name); }
        public static bool IsSystem(string name, string path)
        {
            return IsProtected(name) || ShellApps.Contains(name) || string.IsNullOrEmpty(path)
                || path.StartsWith(WindowsDir, StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsFullscreenBusy()
        {
            Native.QUERY_USER_NOTIFICATION_STATE state;
            return Native.SHQueryUserNotificationState(out state) == 0 &&
                (state == Native.QUERY_USER_NOTIFICATION_STATE.QUNS_BUSY ||
                 state == Native.QUERY_USER_NOTIFICATION_STATE.QUNS_RUNNING_D3D_FULL_SCREEN ||
                 state == Native.QUERY_USER_NOTIFICATION_STATE.QUNS_PRESENTATION_MODE);
        }

        public static string Foreground(out int pid)
        {
            Native.GetWindowThreadProcessId(Native.GetForegroundWindow(), out pid);
            if (pid <= 0 || pid == ProcessList.Self) return null;
            IntPtr h = Native.OpenProcess(Native.PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
            if (h == IntPtr.Zero) return null;
            try { return Path.GetFileNameWithoutExtension(ProcessList.ImagePath(h)); }
            catch (Exception) { return null; }
            finally { Native.CloseHandle(h); }
        }

        internal static bool Eligible(ProcessTarget t, BoostRequest request, long now)
        {
            if (!t.Identified || IsSystem(t.Name, t.Path) || t.ProtectedBy(request.Whitelist)) return false;
            if (request.Selected != null) return true;
            if (request.Game && GameApps.Contains(t.Name)) return false;
            if (request.RecentlyActive != null && request.RecentlyActive(t.Name)) return false;
            return t.WorkingSet >= (request.Game ? 128UL : 64UL) * 1048576 &&
                now - t.Created >= TimeSpan.FromMinutes(request.Game ? 3 : 1).Ticks;
        }

        public static BoostResult Run(BoostRequest req, Func<bool> cancel)
        {
            var result = new BoostResult { Manual = req.Selected != null, Terminate = req.Terminate };
            if (req.Terminate && (req.Selected == null || req.Automatic)) throw new InvalidOperationException("必须明确选择要结束的进程");
            var candidates = new List<ProcessTarget>();
            long now = DateTime.UtcNow.ToFileTimeUtc();
            foreach (var t in req.Selected ?? ProcessList.Targets(64UL << 20))
            {
                if (Eligible(t, req, now)) candidates.Add(t);
                else if (result.Manual) result.Skipped++;
            }
            if (!result.Manual)
            {
                candidates.Sort((x, y) => y.WorkingSet.CompareTo(x.WorkingSet));
                // 两次 CPU 时间采样相隔至少 600 ms，跳过持续工作的进程。
                if (candidates.Count > 0) Thread.Sleep(600);
            }
            result.Before = MemoryInfo.Read();
            if (!result.Before.Valid && !result.Manual) throw new InvalidOperationException("内存数据不可用");
            if (req.Automatic && (!result.Before.UnderPressure(req.Threshold, LowMemorySignaled()) ||
                (req.SkipFullscreen && IsFullscreenBusy()))) return result;

            var measured = new List<KeyValuePair<IntPtr, ulong>>();
            try
            {
                int cap = req.Game ? 4 : 8;
                foreach (var t in candidates)
                {
                    if (cancel() || (!result.Manual && result.Done >= cap)) break;
                    if (req.Automatic)
                    {
                        if (req.SkipFullscreen && IsFullscreenBusy()) break;
                        if (result.Done > 0 && !MemoryInfo.Read().UnderPressure(req.Threshold, LowMemorySignaled())) break;
                    }
                    int pid;
                    string foreground = Foreground(out pid);
                    if (t.Pid == pid || string.Equals(t.Name, foreground, StringComparison.OrdinalIgnoreCase) ||
                        (!result.Manual && (pid == 0 || (pid != ProcessList.Self && foreground == null) ||
                        (req.RecentlyActive != null && req.RecentlyActive(t.Name)))))
                    { result.Skipped++; continue; }
                    long cpu; bool failed;
                    IntPtr h = ProcessList.OpenVerified(t, req.Terminate, out cpu, out failed);
                    if (h == IntPtr.Zero) { if (failed) result.Failed++; else result.Skipped++; continue; }
                    try
                    {
                        if (req.Terminate)
                        {
                            if (Native.TerminateProcess(h, 1) && Native.WaitForSingleObject(h, 1000) == 0)
                                result.Done++;
                            else result.Failed++;
                            continue;
                        }
                        if (!result.Manual && (cpu < t.Cpu || cpu - t.Cpu > (req.Game ? 0 : 100000)))
                        { result.Skipped++; continue; }
                        ulong size;
                        bool known = ProcessList.ReadWorkingSet(h, out size);
                        if (!result.Manual && (!known || size < (req.Game ? 128UL : 64UL) * 1048576))
                        { result.Skipped++; continue; }
                        if (!Native.EmptyWorkingSet(h)) { result.Failed++; continue; }
                        result.Done++;
                        if (known && result.Manual)
                        {
                            measured.Add(new KeyValuePair<IntPtr, ulong>(h, size));
                            h = IntPtr.Zero;
                        }
                    }
                    finally { if (h != IntPtr.Zero) Native.CloseHandle(h); }
                }
                if (result.Done > 0 && !req.Terminate) Thread.Sleep(400);
                result.After = MemoryInfo.Read();
                foreach (var pair in measured)
                {
                    ulong after;
                    if (Native.WaitForSingleObject(pair.Key, 0) == Native.WAIT_TIMEOUT &&
                        ProcessList.ReadWorkingSet(pair.Key, out after))
                    {
                        result.Measured++;
                        result.WorkingBefore += pair.Value;
                        result.WorkingAfter += after;
                    }
                }
                return result;
            }
            finally { foreach (var pair in measured) Native.CloseHandle(pair.Key); }
        }

        public static bool LowMemorySignaled()
        {
            IntPtr h = Native.CreateMemoryResourceNotification(0);
            if (h == IntPtr.Zero) return false;
            try { bool low; return Native.QueryMemoryResourceNotification(h, out low) && low; }
            finally { Native.CloseHandle(h); }
        }
    }
}
