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
            string[] commandLine = Environment.GetCommandLineArgs();
            bool selfTest = Array.Exists(commandLine, value =>
                string.Equals(value, "--self-test", StringComparison.OrdinalIgnoreCase));

            if (selfTest)
            {
                string applicationDirectory = AppDomain.CurrentDomain.BaseDirectory;
                File.WriteAllText(Path.Combine(applicationDirectory, "self-test-command-line.txt"),
                    string.Join("|", commandLine));
                try
                {
                    InitializeDatabase();
                    RunDatabaseSelfTest();
                    File.WriteAllText(Path.Combine(applicationDirectory, "self-test-success.txt"),
                        "SQLite initialization completed.");
                    Environment.Exit(0);
                }
                catch (Exception ex)
                {
                    File.WriteAllText(Path.Combine(applicationDirectory, "self-test-error.txt"),
                        ex.ToString());
                    Environment.Exit(1);
                }
                return;
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            try
            {
                InitializeDatabase();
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

        private static void InitializeDatabase()
        {
            Database.Initialize();
        }

        private static void RunDatabaseSelfTest()
        {
            Database.RunSelfTest();
        }
    }
}