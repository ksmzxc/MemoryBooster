using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace MemoryBooster
{
    static class Program
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern int RegisterWindowMessage(string name);

        [DllImport("user32.dll")]
        static extern bool PostMessage(IntPtr hWnd, int msg, IntPtr w, IntPtr l);

        public static readonly int ShowMessage = RegisterWindowMessage("MemoryBooster.ShowMain");

        [STAThread]
        static void Main(string[] args)
        {
            bool created;
            using (var mutex = new Mutex(true, "Local\\MemoryBooster.SingleInstance", out created))
            {
                if (!created)
                {
                    PostMessage((IntPtr)0xFFFF, ShowMessage, IntPtr.Zero, IntPtr.Zero);
                    return;
                }

                Native.SetProcessDPIAware();
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                bool hidden = Array.IndexOf(args, "--tray") >= 0;
                Application.Run(new MainForm(Settings.Load(), hidden));
            }
        }
    }
}
