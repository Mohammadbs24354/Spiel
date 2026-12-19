using System;
using System.Windows.Forms;

namespace spiel
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            bool selfTest = Array.Exists(args, value =>
                string.Equals(value, "--self-test", StringComparison.OrdinalIgnoreCase));

            try
            {
                Database.Initialize();
                if (selfTest)
                {
                    Environment.ExitCode = 0;
                    return;
                }
            }
            catch (Exception ex)
            {
                if (selfTest)
                {
                    Environment.ExitCode = 1;
                    return;
                }

                MessageBox.Show(
                    "Die lokale Spieldatenbank konnte nicht initialisiert werden.\n\n" + ex.Message,
                    "Spiel - Startfehler",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
                return;
            }

            Application.Run(new Form1());
        }
    }
}