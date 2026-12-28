using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using Microsoft.Win32;

namespace MemoryBooster
{
    class Settings
    {
        public bool ShowBall = true;
        public bool LockBall;
        public int BallSize = 96, BallOpacity = 100;
        public bool SnapBall = true, HideBallFullscreen = true;
        public int Mode, Appearance, HistoryRange;
        public bool LoadFailed;
        public Point BallPos = new Point(int.MinValue, int.MinValue);
        public uint HotkeyMods = Native.MOD_CONTROL | Native.MOD_ALT;
        public Keys HotkeyKey = Keys.M;
        public bool AutoBoost;
        public bool SkipFullscreen = true;
        public int AutoThreshold = 80;
        public int AutoCooldown = 5; // 分钟
        public HashSet<string> Whitelist = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public HashSet<string> WhitelistCopy() { return new HashSet<string>(Whitelist, StringComparer.OrdinalIgnoreCase); }

        static string DefaultFile
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MemoryBooster", "settings.ini"); }
        }

        string FilePath = DefaultFile;

        public static Settings Load() { return Load(DefaultFile); }

        internal static Settings Load(string filePath)
        {
            var s = new Settings { FilePath = filePath };
            try
            {
                if (!File.Exists(filePath)) return s;
                var map = new Dictionary<string, string>();
                foreach (string line in File.ReadAllLines(filePath))
                {
                    int i = line.IndexOf('=');
                    if (i > 0) map[line.Substring(0, i)] = line.Substring(i + 1);
                }
                s.ShowBall = Get(map, "ShowBall", 1) != 0;
                s.LockBall = Get(map, "LockBall", 0) != 0;
                s.BallPos = new Point(Get(map, "BallX", int.MinValue), Get(map, "BallY", int.MinValue));
                s.HotkeyMods = (uint)Get(map, "HotkeyMods", (int)s.HotkeyMods);
                s.HotkeyKey = (Keys)Get(map, "HotkeyKey", (int)s.HotkeyKey);
                s.AutoBoost = Get(map, "AutoBoost", 0) != 0;
                s.SkipFullscreen = Get(map, "SkipFullscreen", 1) != 0;
                s.AutoThreshold = Math.Max(50, Math.Min(95, Get(map, "AutoThreshold", 80)));
                s.AutoCooldown = Math.Max(1, Math.Min(60, Get(map, "AutoCooldown", 5)));
                s.BallSize = Math.Max(64, Math.Min(128, Get(map, "BallSize", 96)));
                s.BallOpacity = Math.Max(30, Math.Min(100, Get(map, "BallOpacity", 100)));
                s.SnapBall = Get(map, "SnapBall", 1) != 0;
                s.HideBallFullscreen = Get(map, "HideBallFullscreen", 1) != 0;
                s.Mode = Math.Max(0, Math.Min(2, Get(map, "Mode", 0)));
                s.Appearance = Math.Max(0, Math.Min(2, Get(map, "Appearance", 0)));
                s.HistoryRange = Math.Max(0, Math.Min(2, Get(map, "HistoryRange", 0)));
                string wl;
                if (map.TryGetValue("Whitelist", out wl))
                    foreach (string n in wl.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries))
                        if (n.IndexOfAny(Path.GetInvalidPathChars()) < 0 && !string.IsNullOrWhiteSpace(n)) s.Whitelist.Add(n);
            }
            catch (Exception) { s.LoadFailed = true; s.AutoBoost = false; }
            return s;
        }

        static int Get(Dictionary<string, string> map, string key, int def)
        {
            string v; int n;
            return map.TryGetValue(key, out v) && int.TryParse(v, out n) ? n : def;
        }

        public bool Save()
        {
            if (LoadFailed) return false;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                string tmp = FilePath + ".tmp";
                File.WriteAllLines(tmp, new[]
                {
                    "Mode=" + Mode, "Appearance=" + Appearance, "HistoryRange=" + HistoryRange,
                    "BallSize=" + BallSize, "BallOpacity=" + BallOpacity,
                    "SnapBall=" + (SnapBall ? 1 : 0),
                    "HideBallFullscreen=" + (HideBallFullscreen ? 1 : 0),
                    "ShowBall=" + (ShowBall ? 1 : 0),
                    "LockBall=" + (LockBall ? 1 : 0),
                    "BallX=" + BallPos.X,
                    "BallY=" + BallPos.Y,
                    "HotkeyMods=" + HotkeyMods,
                    "HotkeyKey=" + (int)HotkeyKey,
                    "AutoBoost=" + (AutoBoost ? 1 : 0),
                    "SkipFullscreen=" + (SkipFullscreen ? 1 : 0),
                    "AutoThreshold=" + AutoThreshold,
                    "AutoCooldown=" + AutoCooldown,
                    "Whitelist=" + string.Join("|", Whitelist)
                });
                if (File.Exists(FilePath)) File.Replace(tmp, FilePath, null);
                else File.Move(tmp, FilePath);
                return true;
            }
            catch (Exception) { return false; }
        }

        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

        public static bool AutoStart
        {
            get
            {
                using (var k = Registry.CurrentUser.OpenSubKey(RunKey))
                    return k != null && k.GetValue("MemoryBooster") != null;
            }
            set
            {
                using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (value) k.SetValue("MemoryBooster", "\"" + Application.ExecutablePath + "\" --tray");
                    else k.DeleteValue("MemoryBooster", false);
                }
            }
        }

        public static string HotkeyText(uint mods, Keys key)
        {
            var parts = new List<string>();
            if ((mods & Native.MOD_CONTROL) != 0) parts.Add("Ctrl");
            if ((mods & Native.MOD_ALT) != 0) parts.Add("Alt");
            if ((mods & Native.MOD_SHIFT) != 0) parts.Add("Shift");
            if ((mods & Native.MOD_WIN) != 0) parts.Add("Win");
            string k = key.ToString();
            if (key >= Keys.D0 && key <= Keys.D9) k = k.Substring(1);
            parts.Add(k);
            return string.Join(" + ", parts);
        }
    }
}
