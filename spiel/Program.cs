using System;
using System.IO;
using System.Windows.Forms;

namespace spiel
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            bool selfTest = Array.Exists(args, value =>
                string.Equals(value, "--self-test", StringComparison.OrdinalIgnoreCase));

            if (selfTest)
            {
                try
                {
                    Database.Initialize();
                    File.WriteAllText(Path.Combine(Path.GetTempPath(), "Spiel-self-test-success.txt"),
                        "SQLite initialization completed.");
                    Environment.ExitCode = 0;
                }
                catch (Exception ex)
                {
                    File.WriteAllText(Path.Combine(Path.GetTempPath(), "Spiel-self-test-error.txt"),
                        ex.ToString());
                    Environment.ExitCode = 1;
                }
                return;
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            try
            {
                Database.Initialize();
            }
            catch (Exception ex)
            {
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