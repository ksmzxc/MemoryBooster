using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace MemoryBooster
{
    // 快照建立后只传递这些不可变的实例标识，操作时不再按名称找进程。
    sealed class ProcessTarget
    {
        public readonly int Pid;
        public readonly string Name, Path;
        public readonly long Created, Cpu;
        public readonly ulong WorkingSet;

        public ProcessTarget(int pid, string name, string path, long created, long cpu, ulong memory)
        {
            Pid = pid; Name = name; Path = path; Created = created; Cpu = cpu; WorkingSet = memory;
        }

        public bool Identified { get { return Created > 0 && !string.IsNullOrEmpty(Path); } }
        public bool ProtectedBy(HashSet<string> rules)
        {
            return rules.Contains(Name) || (Path != null && rules.Contains(Path));
        }
    }

    class AppGroup
    {
        public string Name, Display, Path, Key;
        public ulong Memory;
        public readonly List<ProcessTarget> Targets = new List<ProcessTarget>();
        public Bitmap Icon;
        public bool Running { get { return Targets.Count > 0; } }
        public bool Actionable
        {
            get { return Running && Targets[0].Identified && !Booster.IsSystem(Name, Path); }
        }
    }

    sealed class AppMeta : IDisposable
    {
        public string Display;
        public Bitmap Icon;
        public void Dispose() { if (Icon != null) Icon.Dispose(); }
    }

    static class ProcessList
    {
        static readonly Dictionary<string, AppMeta> meta = new Dictionary<string, AppMeta>(StringComparer.OrdinalIgnoreCase);
        public static readonly int Self, Session;
        static readonly uint CounterSize = (uint)Marshal.SizeOf(typeof(Native.PROCESS_MEMORY_COUNTERS));

        static ProcessList()
        {
            using (var me = Process.GetCurrentProcess()) { Self = me.Id; Session = me.SessionId; }
        }

        internal static string ImagePath(IntPtr h)
        {
            var sb = new StringBuilder(512);
            int n = sb.Capacity;
            if (!Native.QueryFullProcessImageName(h, 0, sb, ref n))
            {
                if (Marshal.GetLastWin32Error() != 122) return null;
                sb = new StringBuilder(32768);
                n = sb.Capacity;
                if (!Native.QueryFullProcessImageName(h, 0, sb, ref n)) return null;
            }
            return Path.GetFullPath(sb.ToString());
        }

        public static bool ReadTimes(IntPtr h, out long created, out long cpu)
        {
            long exit, kernel, user;
            bool ok = Native.GetProcessTimes(h, out created, out exit, out kernel, out user);
            cpu = kernel + user;
            return ok;
        }

        public static bool ReadWorkingSet(IntPtr h, out ulong bytes)
        {
            Native.PROCESS_MEMORY_COUNTERS counters;
            bool ok = Native.GetProcessMemoryInfo(h, out counters, CounterSize);
            bytes = ok ? counters.WorkingSetSize.ToUInt64() : 0;
            return ok;
        }

        public static List<ProcessTarget> Targets(ulong minimum)
        {
            var targets = new List<ProcessTarget>();
            foreach (Process p in Process.GetProcesses())
            {
                using (p)
                {
                    try
                    {
                        if (p.Id <= 4 || p.Id == Self || p.SessionId != Session) continue;
                        ulong size = (ulong)Math.Max(0L, p.WorkingSet64);
                        if (size < minimum || Booster.IsProtected(p.ProcessName)) continue;
                        string name = p.ProcessName, path = null;
                        long created = 0, cpu = 0;
                        IntPtr h = Native.OpenProcess(Native.PROCESS_QUERY_LIMITED_INFORMATION, false, p.Id);
                        if (h != IntPtr.Zero)
                        {
                            try
                            {
                                if (ReadTimes(h, out created, out cpu))
                                {
                                    path = ImagePath(h);
                                    if (path != null) name = Path.GetFileNameWithoutExtension(path);
                                }
                            }
                            finally { Native.CloseHandle(h); }
                        }
                        if (!string.IsNullOrEmpty(name) && !Booster.IsProtected(name))
                            targets.Add(new ProcessTarget(p.Id, name, path, created, cpu, size));
                    }
                    catch (Exception ex) { Debug.WriteLine(ex.Message); }
                }
            }
            return targets;
        }

        // 验证和操作共用同一把句柄。进程退出、PID 复用或文件路径变化时一律跳过。
        public static IntPtr OpenVerified(ProcessTarget t, bool terminate, out long cpu, out bool failed)
        {
            cpu = 0; failed = false;
            if (!t.Identified || t.Pid <= 4 || t.Pid == Self || Booster.IsSystem(t.Name, t.Path)) return IntPtr.Zero;
            uint rights = Native.PROCESS_QUERY_LIMITED_INFORMATION | Native.SYNCHRONIZE |
                (terminate ? Native.PROCESS_TERMINATE : Native.PROCESS_SET_QUOTA);
            IntPtr h = Native.OpenProcess(rights, false, t.Pid);
            if (h == IntPtr.Zero) { failed = Marshal.GetLastWin32Error() != 87; return IntPtr.Zero; }
            bool keep = false;
            try
            {
                long created;
                if (Native.WaitForSingleObject(h, 0) != Native.WAIT_TIMEOUT ||
                    !ReadTimes(h, out created, out cpu) || created != t.Created ||
                    !String.Equals(ImagePath(h), t.Path, StringComparison.OrdinalIgnoreCase)) return IntPtr.Zero;
                bool critical;
                if (!Native.IsProcessCritical(h, out critical) || critical) return IntPtr.Zero;
                keep = true;
                return h;
            }
            catch (Exception ex) { Debug.WriteLine(ex.Message); failed = true; return IntPtr.Zero; }
            finally { if (!keep) Native.CloseHandle(h); }
        }

        // 每次只有一个快照任务。过期图标只在界面替换旧列表后释放。
        static AppMeta GetMeta(string path, string name)
        {
            AppMeta m;
            lock (meta) if (meta.TryGetValue(path, out m)) return m;
            m = new AppMeta { Display = name };
            if (!path.StartsWith(@"\\") && File.Exists(path))
            {
                try
                {
                    string d = FileVersionInfo.GetVersionInfo(path).FileDescription;
                    if (!string.IsNullOrWhiteSpace(d) && d.Length <= 60) m.Display = d.Trim();
                }
                catch (Exception ex) { Debug.WriteLine(ex.Message); }
                try
                {
                    using (var ic = Icon.ExtractAssociatedIcon(path))
                        if (ic != null) m.Icon = ic.ToBitmap();
                }
                catch (Exception ex) { Debug.WriteLine(ex.Message); }
            }
            lock (meta) meta[path] = m;
            return m;
        }

        public static void Prune(List<AppGroup> current)
        {
            var live = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var g in current) if (g.Path != null) live.Add(g.Path);
            lock (meta)
            {
                foreach (var key in new List<string>(meta.Keys))
                    if (!live.Contains(key)) { meta[key].Dispose(); meta.Remove(key); }
            }
        }

        public static List<AppGroup> Group(IEnumerable<ProcessTarget> targets)
        {
            var map = new Dictionary<string, AppGroup>(StringComparer.OrdinalIgnoreCase);
            foreach (var t in targets)
            {
                string key = t.Identified ? t.Path : "pid:" + t.Pid;
                AppGroup g;
                if (!map.TryGetValue(key, out g))
                {
                    g = new AppGroup { Name = t.Name, Key = key, Display = t.Name, Path = t.Path };
                    map.Add(key, g);
                }
                g.Memory += t.WorkingSet;
                g.Targets.Add(t);
            }
            var result = new List<AppGroup>(map.Values);
            result.Sort((a, b) => b.Memory.CompareTo(a.Memory));
            return result;
        }

        public static List<AppGroup> Snapshot()
        {
            var list = Group(Targets(0));
            foreach (var g in list)
            {
                if (g.Path == null) continue;
                var m = GetMeta(g.Path, g.Name);
                g.Display = m.Display; g.Icon = m.Icon;
            }
            return list;
        }
    }
}
