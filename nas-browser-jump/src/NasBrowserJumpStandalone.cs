using System;
using System.Linq;
using System.Windows.Forms;

namespace FileEfficiencySuite
{
    internal static class NasBrowserJumpStandalone
    {
        [STAThread]
        private static void Main(string[] args)
        {
            if (args != null && args.Contains("--self-test"))
            {
                try { NasBrowserPath.SelfTest(); }
                catch (Exception ex) { Console.Error.WriteLine(ex); Environment.ExitCode = 1; }
                return;
            }
            bool smokeMode = args != null && args.Contains("--smoke-test");
            if (smokeMode) Environment.ExitCode = 1;
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new NasBrowserJumpForm(args != null && args.Length > 0 && !smokeMode ? args[0] : "", smokeMode));
        }
    }
}
