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
                EnsureColumn(connection, "ergebnis", "difficulty", "TEXT NOT NULL DEFAULT 'Mittel'");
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
                // Apply additive question-bank updates on every launch. INSERT OR IGNORE keeps this idempotent.
                using (var transaction = connection.BeginTransaction())
                {
                    ExecuteResource(connection, "spiel.Data.seed_v2.sql", transaction);
                    transaction.Commit();
                }
                ValidateSeed(connection);
            }
        }

        private static void EnsureColumn(SQLiteConnection connection, string table, string column, string definition)
        {
            bool exists = false;
            using (var command = new SQLiteCommand("PRAGMA table_info(" + table + ");", connection))
            using (var reader = command.ExecuteReader())
                while (reader.Read())
                    if (string.Equals(reader.GetString(1), column, StringComparison.OrdinalIgnoreCase))
                        exists = true;
            if (!exists)
                using (var command = new SQLiteCommand("ALTER TABLE " + table + " ADD COLUMN " + column + " " + definition + ";", connection))
                    command.ExecuteNonQuery();
        }

        public static void ValidateBackup(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path) || new FileInfo(path).Length == 0)
                throw new InvalidOperationException("The selected backup is empty or missing.");
            using (var connection = new SQLiteConnection("Data Source=" + Path.GetFullPath(path) + ";Version=3;Read Only=True;"))
            {
                connection.Open();
                using (var command = new SQLiteCommand("PRAGMA integrity_check;", connection))
                    if (!string.Equals(Convert.ToString(command.ExecuteScalar()), "ok", StringComparison.OrdinalIgnoreCase))
                        throw new InvalidOperationException("Backup integrity check failed.");
                long questions, answers;
                using (var command = new SQLiteCommand("SELECT COUNT(*) FROM frage;", connection)) questions = Convert.ToInt64(command.ExecuteScalar());
                using (var command = new SQLiteCommand("SELECT COUNT(*) FROM antwort;", connection)) answers = Convert.ToInt64(command.ExecuteScalar());
                if (questions < 1 || answers != questions * 4)
                    throw new InvalidOperationException("Backup does not contain a complete question bank.");
                using (var command = new SQLiteCommand(
                    @"SELECT COUNT(*) FROM (SELECT f.id FROM frage f LEFT JOIN antwort a ON a.frage_id=f.id
                      GROUP BY f.id HAVING COUNT(a.id)<>4 OR SUM(a.richtige_antwort)<>1);", connection))
                    if (Convert.ToInt64(command.ExecuteScalar()) != 0)
                        throw new InvalidOperationException("Backup contains invalid questions or answer options.");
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

        public static void RunSelfTest()
        {
            using (var connection = OpenConnection())
            using (var transaction = connection.BeginTransaction())
            {
                int playerId;
                using (var insertPlayer = new SQLiteCommand(
                    "INSERT INTO spieler (name) VALUES (@name);", connection))
                {
                    insertPlayer.Transaction = transaction;
                    insertPlayer.Parameters.AddWithValue("@name", "__spiel_smoke_test__");
                    insertPlayer.ExecuteNonQuery();
                }

                using (var idCommand = new SQLiteCommand(
                    "SELECT id FROM spieler WHERE name = @name COLLATE NOCASE;", connection))
                {
                    idCommand.Transaction = transaction;
                    idCommand.Parameters.AddWithValue("@name", "__spiel_smoke_test__");
                    playerId = Convert.ToInt32(idCommand.ExecuteScalar());
                }

                using (var insertResult = new SQLiteCommand(
                    @"INSERT INTO ergebnis
                      (ergebnis, spieler_id, richtige_antworten, fragen_gesamt, beste_serie, achievement, region, typ)
                      VALUES (42, @playerId, 7, 10, 4, 'Wissensprofi', 'welt', 'land');", connection))
                {
                    insertResult.Transaction = transaction;
                    insertResult.Parameters.AddWithValue("@playerId", playerId);
                    insertResult.ExecuteNonQuery();
                }

                using (var statsCommand = new SQLiteCommand(
                    @"SELECT COUNT(*), MAX(e.ergebnis), SUM(e.richtige_antworten), SUM(e.fragen_gesamt)
                      FROM ergebnis e WHERE e.spieler_id = @playerId;", connection))
                {
                    statsCommand.Transaction = transaction;
                    statsCommand.Parameters.AddWithValue("@playerId", playerId);
                    using (var reader = statsCommand.ExecuteReader())
                    {
                        if (!reader.Read() || reader.GetInt32(0) != 1 ||
                            reader.GetInt32(1) != 42 || reader.GetInt64(2) != 7 ||
                            reader.GetInt64(3) != 10)
                            throw new InvalidOperationException("Der lokale Ergebnis-/Statistiktest ist fehlgeschlagen.");
                    }
                }

                using (var leaderboardCommand = new SQLiteCommand(
                    "SELECT MAX(ergebnis) FROM ergebnis WHERE spieler_id = @playerId;", connection))
                {
                    leaderboardCommand.Transaction = transaction;
                    leaderboardCommand.Parameters.AddWithValue("@playerId", playerId);
                    if (Convert.ToInt32(leaderboardCommand.ExecuteScalar()) != 42)
                        throw new InvalidOperationException("Der lokale Bestenlisten-Test ist fehlgeschlagen.");
                }

                transaction.Rollback();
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