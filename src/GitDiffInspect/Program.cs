using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using GitDiffInspect.Ui;

namespace GitDiffInspect
{
    internal static class Program
    {
        [DllImport("kernel32.dll")]
        private static extern bool AttachConsole(int dwProcessId);
        private const int ATTACH_PARENT_PROCESS = -1;

        [STAThread]
        private static int Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            if (args != null && args.Length > 0)
            {
                string mode = args[0].Trim().ToLowerInvariant();
                if (mode == "--selftest")
                {
                    try { AttachConsole(ATTACH_PARENT_PROCESS); } catch { }
                    return SelfTest.Run();
                }
                if (mode == "--smoke")
                {
                    string repo = args.Length > 1 ? args[1] : null;
                    string[] smokeArgs = new string[Math.Max(0, args.Length - 2)];
                    Array.Copy(args, 2, smokeArgs, 0, smokeArgs.Length);
                    return RunSmoke(repo, smokeArgs);
                }
            }

            Application.Run(new MainForm());
            return 0;
        }

        private static int RunSmoke(string repo, string[] smokeArgs)
        {
            try
            {
                using (var form = new MainForm(repo, smokeArgs))
                {
                    Application.Run(form);
                }
                return 0;
            }
            catch (Exception ex)
            {
                string errorFile = Path.Combine(Environment.CurrentDirectory, "smoke-error.txt");
                File.WriteAllText(errorFile, ex.ToString(), new System.Text.UTF8Encoding(false));
                Console.Error.WriteLine("UI 冒烟启动失败：" + ex.Message);
                return 2;
            }
        }
    }
}
