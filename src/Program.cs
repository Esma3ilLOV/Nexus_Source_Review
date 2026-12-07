using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace APlagueTaleArabicInstaller
{
    internal static class Program
    {
        [DllImport("user32.dll")]
        private static extern bool SetProcessDpiAwarenessContext(IntPtr dpiContext);

        [STAThread]
        private static int Main(string[] args)
        {
            // Enable Per-Monitor DPI Awareness V2 (-4) on Windows 10 1703+ / Windows 11
            try
            {
                SetProcessDpiAwarenessContext(new IntPtr(-4));
            }
            catch { }

            string initialDir = "";
            string autoInstallDir = "";
            string autoRestoreDir = "";
            string logFile = "";

            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "--dir" && i + 1 < args.Length)
                    initialDir = args[++i];
                else if (args[i] == "--auto-install" && i + 1 < args.Length)
                    autoInstallDir = args[++i];
                else if (args[i] == "--auto-restore" && i + 1 < args.Length)
                    autoRestoreDir = args[++i];
                else if (args[i] == "--log" && i + 1 < args.Length)
                    logFile = args[++i];
            }

            Action<string> cliLog = msg =>
            {
                if (!string.IsNullOrEmpty(logFile))
                    File.AppendAllText(logFile, msg + Environment.NewLine);
            };

            if (!string.IsNullOrEmpty(autoInstallDir))
            {
                string err;
                bool ok = InstallerEngine.InstallLocalization(autoInstallDir, p => { }, cliLog, out err);
                if (!ok) cliLog("ERROR: " + err);
                return ok ? 0 : 1;
            }

            if (!string.IsNullOrEmpty(autoRestoreDir))
            {
                string err;
                bool ok = InstallerEngine.RestoreBackup(autoRestoreDir, p => { }, cliLog, out err);
                if (!ok) cliLog("ERROR: " + err);
                return ok ? 0 : 1;
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm(initialDir));
            return 0;
        }
    }
}
