using System;
using System.Data.SQLite;
using System.IO;
using System.Reflection;
namespace spiel
{
    internal static class Database
    {
        private static readonly string DatabaseDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Spiel");
        public static string DatabasePath { get { return Path.Combine(DatabaseDirectory, "spiel.db"); } }
        public static SQLiteConnection OpenConnection()
        {
            var connection = new SQLiteConnection("Data Source=" + DatabasePath + ";Version=3;");
            connection.Open();
            using (var command = new SQLiteCommand("PRAGMA foreign_keys = ON;", connection)) command.ExecuteNonQuery();
            return connection;
        }
        public static void Initialize()
        {
            Directory.CreateDirectory(DatabaseDirectory);
            if (!File.Exists(DatabasePath)) File.WriteAllBytes(DatabasePath, new byte[0]);
            using (var connection = OpenConnection())
            {
                ExecuteResource(connection, "spiel.Data.schema.sql");
                long questionCount;
                using (var command = new SQLiteCommand("SELECT COUNT(*) FROM frage;", connection)) questionCount = Convert.ToInt64(command.ExecuteScalar());
                if (questionCount == 0)
                {
                    using (var transaction = connection.BeginTransaction())
                    {
                        ExecuteResource(connection, "spiel.Data.seed.sql", transaction);
                        transaction.Commit();
                    }
                }
                ValidateSeed(connection);
            }
        }
        private static void ExecuteResource(SQLiteConnection connection, string resourceName, SQLiteTransaction transaction = null)
        {
            using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(resourceName))
            {
                if (stream == null) throw new InvalidOperationException("Die Datenbankressource fehlt: " + resourceName);
                using (var reader = new StreamReader(stream))
                using (var command = new SQLiteCommand(reader.ReadToEnd(), connection))
                {
                    if (transaction != null) command.Transaction = transaction;
                    command.ExecuteNonQuery();
                }
            }
        }
        private static void ValidateSeed(SQLiteConnection connection)
        {
            long questions, answers;
            using (var command = new SQLiteCommand("SELECT COUNT(*) FROM frage;", connection)) questions = Convert.ToInt64(command.ExecuteScalar());
            using (var command = new SQLiteCommand("SELECT COUNT(*) FROM antwort;", connection)) answers = Convert.ToInt64(command.ExecuteScalar());
            long invalidQuestions;
            using (var command = new SQLiteCommand(
                @"SELECT COUNT(*) FROM (
                    SELECT f.id
                    FROM frage f LEFT JOIN antwort a ON a.frage_id = f.id
                    GROUP BY f.id
                    HAVING COUNT(a.id) <> 4 OR SUM(a.richtige_antwort) <> 1
                );", connection))
                invalidQuestions = Convert.ToInt64(command.ExecuteScalar());

            if (questions == 0 || answers != questions * 4 || invalidQuestions != 0)
                throw new InvalidOperationException("Die lokale Fragen-Datenbank ist unvollständig oder enthält ungültige Antworten. Bitte installieren Sie die Anwendung erneut.");
        }
    }
}