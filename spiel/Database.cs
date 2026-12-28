using System;
using System.Data.SQLite;
using System.IO;
using System.Reflection;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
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
                EnsureOnlineQuestionTables(connection);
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

        private static void EnsureOnlineQuestionTables(SQLiteConnection connection)
        {
            using (var command = new SQLiteCommand(@"
                CREATE TABLE IF NOT EXISTS online_frage (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    external_id TEXT NOT NULL UNIQUE,
                    frage_text TEXT NOT NULL,
                    category TEXT NOT NULL,
                    difficulty TEXT NOT NULL,
                    source TEXT NOT NULL DEFAULT 'Open Trivia Database',
                    fetched_at TEXT NOT NULL
                );
                CREATE TABLE IF NOT EXISTS online_antwort (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    frage_id INTEGER NOT NULL,
                    antwort_text TEXT NOT NULL,
                    richtige_antwort INTEGER NOT NULL CHECK(richtige_antwort IN (0,1)),
                    FOREIGN KEY(frage_id) REFERENCES online_frage(id) ON DELETE CASCADE
                );
                CREATE INDEX IF NOT EXISTS idx_online_frage_difficulty ON online_frage(difficulty, fetched_at);
                CREATE INDEX IF NOT EXISTS idx_online_antwort_question ON online_antwort(frage_id);", connection))
                command.ExecuteNonQuery();
        }

        public static void SaveOnlineQuestions(IEnumerable<TriviaQuestion> questions, string difficulty)
        {
            if (questions == null)
                throw new ArgumentNullException("questions");
            if (difficulty != "Leicht" && difficulty != "Mittel" && difficulty != "Schwer")
                throw new ArgumentException("Ungültiger Schwierigkeitsgrad.", "difficulty");

            string fetchedAt = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ");
            using (var connection = OpenConnection())
            using (var transaction = connection.BeginTransaction())
            {
                foreach (TriviaQuestion question in questions)
                {
                    if (!IsValidOnlineQuestion(question))
                        continue;

                    string externalId;
                    using (var sha = SHA256.Create())
                    {
                        string identity = (question.Category ?? "Geography") + "|" +
                            question.Question + "|" + question.CorrectAnswer;
                        byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes(identity));
                        externalId = BitConverter.ToString(hash).Replace("-", "").ToLowerInvariant();
                    }

                    using (var command = new SQLiteCommand(
                        @"INSERT OR IGNORE INTO online_frage
                          (external_id, frage_text, category, difficulty, source, fetched_at)
                          VALUES (@externalId, @question, @category, @difficulty, 'Open Trivia Database', @fetchedAt);",
                        connection, transaction))
                    {
                        command.Parameters.AddWithValue("@externalId", externalId);
                        command.Parameters.AddWithValue("@question", question.Question.Trim());
                        command.Parameters.AddWithValue("@category", question.Category ?? "Geography");
                        command.Parameters.AddWithValue("@difficulty", difficulty);
                        command.Parameters.AddWithValue("@fetchedAt", fetchedAt);
                        command.ExecuteNonQuery();
                    }

                    int questionId;
                    using (var command = new SQLiteCommand(
                        "SELECT id FROM online_frage WHERE external_id=@externalId;",
                        connection, transaction))
                    {
                        command.Parameters.AddWithValue("@externalId", externalId);
                        questionId = Convert.ToInt32(command.ExecuteScalar());
                    }

                    int existingCount;
                    int existingCorrect;
                    int existingDistinct;
                    int existingEmpty;
                    using (var command = new SQLiteCommand(
                        @"SELECT COUNT(*), COALESCE(SUM(richtige_antwort), 0),
                                 COUNT(DISTINCT LOWER(TRIM(antwort_text))),
                                 COALESCE(SUM(CASE WHEN TRIM(antwort_text)='' THEN 1 ELSE 0 END), 0)
                          FROM online_antwort WHERE frage_id=@id;",
                        connection, transaction))
                    {
                        command.Parameters.AddWithValue("@id", questionId);
                        using (var reader = command.ExecuteReader())
                        {
                            reader.Read();
                            existingCount = reader.GetInt32(0);
                            existingCorrect = reader.GetInt32(1);
                            existingDistinct = reader.GetInt32(2);
                            existingEmpty = reader.GetInt32(3);
                        }
                    }

                    // Repair incomplete or malformed cached answer sets instead of letting gameplay crash.
                    if (existingCount != 4 || existingCorrect != 1 || existingDistinct != 4 || existingEmpty != 0)
                    {
                        using (var delete = new SQLiteCommand(
                            "DELETE FROM online_antwort WHERE frage_id=@id;",
                            connection, transaction))
                        {
                            delete.Parameters.AddWithValue("@id", questionId);
                            delete.ExecuteNonQuery();
                        }

                        using (var insert = new SQLiteCommand(
                            @"INSERT INTO online_antwort (frage_id, antwort_text, richtige_antwort)
                              VALUES (@id, @answer, @correct);",
                            connection, transaction))
                        {
                            insert.Parameters.AddWithValue("@id", questionId);
                            insert.Parameters.AddWithValue("@answer", question.CorrectAnswer.Trim());
                            insert.Parameters.AddWithValue("@correct", 1);
                            insert.ExecuteNonQuery();

                            foreach (string answer in question.IncorrectAnswers)
                            {
                                insert.Parameters["@answer"].Value = answer.Trim();
                                insert.Parameters["@correct"].Value = 0;
                                insert.ExecuteNonQuery();
                            }
                        }
                    }

                    using (var command = new SQLiteCommand(
                        @"UPDATE online_frage
                          SET fetched_at=@fetchedAt, difficulty=@difficulty
                          WHERE id=@id;",
                        connection, transaction))
                    {
                        command.Parameters.AddWithValue("@fetchedAt", fetchedAt);
                        command.Parameters.AddWithValue("@difficulty", difficulty);
                        command.Parameters.AddWithValue("@id", questionId);
                        command.ExecuteNonQuery();
                    }
                }
                transaction.Commit();
            }
        }

        private static bool IsValidOnlineQuestion(TriviaQuestion question)
        {
            if (question == null || string.IsNullOrWhiteSpace(question.Question) ||
                string.IsNullOrWhiteSpace(question.CorrectAnswer) ||
                question.IncorrectAnswers == null || question.IncorrectAnswers.Count != 3)
                return false;

            var answers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            answers.Add(question.CorrectAnswer.Trim());
            foreach (string answer in question.IncorrectAnswers)
            {
                if (string.IsNullOrWhiteSpace(answer) || !answers.Add(answer.Trim()))
                    return false;
            }
            return answers.Count == 4;
        }

        public static List<CachedTriviaQuestion> GetCachedOnlineQuestions(string difficulty, bool freshOnly)
        {
            var questions = new List<CachedTriviaQuestion>();
            string cutoff = DateTime.UtcNow.AddHours(-24).ToString("yyyy-MM-ddTHH:mm:ssZ");
            string sql = @"SELECT q.id, q.frage_text
                FROM online_frage q
                WHERE q.difficulty=@difficulty " +
                (freshOnly ? "AND q.fetched_at>=@cutoff " : "") +
                @"AND (SELECT COUNT(*) FROM online_antwort a WHERE a.frage_id=q.id)=4
                  AND (SELECT COALESCE(SUM(a.richtige_antwort),0) FROM online_antwort a WHERE a.frage_id=q.id)=1
                  AND (SELECT COUNT(DISTINCT LOWER(TRIM(a.antwort_text))) FROM online_antwort a WHERE a.frage_id=q.id)=4
                  AND NOT EXISTS (SELECT 1 FROM online_antwort a WHERE a.frage_id=q.id AND TRIM(a.antwort_text)='')
                ORDER BY q.fetched_at DESC, RANDOM()
                LIMIT 10;";
            using (var connection = OpenConnection())
            using (var command = new SQLiteCommand(sql, connection))
            {
                command.Parameters.AddWithValue("@difficulty", difficulty);
                if (freshOnly) command.Parameters.AddWithValue("@cutoff", cutoff);
                using (var reader = command.ExecuteReader())
                    while (reader.Read())
                        questions.Add(new CachedTriviaQuestion { Id = reader.GetInt32(0), Question = reader.GetString(1) });
            }
            return questions;
        }

        public static void CreateBackup(string destinationPath)
        {
            if (string.IsNullOrWhiteSpace(destinationPath))
                throw new ArgumentException("Ein Backup-Ziel ist erforderlich.", "destinationPath");

            string destination = Path.GetFullPath(destinationPath);
            if (string.Equals(destination, Path.GetFullPath(DatabasePath), StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Die aktive Datenbank kann nicht als eigenes Backup-Ziel verwendet werden.");

            string directory = Path.GetDirectoryName(destination);
            if (!string.IsNullOrEmpty(directory))
                Directory.CreateDirectory(directory);

            string temporary = destination + ".tmp-" + Guid.NewGuid().ToString("N");
            try
            {
                // VACUUM INTO creates a consistent SQLite snapshot, including committed data,
                // even if another Spiel process is writing to the source database.
                using (var connection = OpenConnection())
                using (var command = new SQLiteCommand("VACUUM INTO @destination;", connection))
                {
                    command.Parameters.AddWithValue("@destination", temporary);
                    command.ExecuteNonQuery();
                }

                ValidateBackup(temporary);
                if (File.Exists(destination))
                    File.Replace(temporary, destination, null);
                else
                    File.Move(temporary, destination);
            }
            finally
            {
                if (File.Exists(temporary))
                    File.Delete(temporary);
            }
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
            RunOnlineQuestionStorageSelfTest();
            RunBackupSelfTest();
            TriviaApi.RunParserSelfTest();
        }

        private static void RunBackupSelfTest()
        {
            string backupPath = Path.Combine(DatabaseDirectory,
                "spiel-self-test-backup-" + Guid.NewGuid().ToString("N") + ".db");
            try
            {
                CreateBackup(backupPath);
                ValidateBackup(backupPath);
            }
            finally
            {
                if (File.Exists(backupPath))
                    File.Delete(backupPath);
            }
        }

        private static void RunOnlineQuestionStorageSelfTest()
        {
            var sample = new TriviaQuestion
            {
                Question = "__spiel_online_storage_self_test__",
                CorrectAnswer = "Correct",
                Category = "Geography",
                IncorrectAnswers = new List<string> { "Wrong A", "Wrong B", "Wrong C" }
            };

            string externalId;
            using (var sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes(
                    sample.Category + "|" + sample.Question + "|" + sample.CorrectAnswer));
                externalId = BitConverter.ToString(hash).Replace("-", "").ToLowerInvariant();
            }

            try
            {
                SaveOnlineQuestions(new[] { sample }, "Mittel");

                int questionId;
                using (var connection = OpenConnection())
                using (var command = new SQLiteCommand(
                    "SELECT id FROM online_frage WHERE external_id=@externalId;", connection))
                {
                    command.Parameters.AddWithValue("@externalId", externalId);
                    questionId = Convert.ToInt32(command.ExecuteScalar());
                }

                // Simulate an interrupted/legacy cache write and verify that the production save path repairs it.
                using (var connection = OpenConnection())
                using (var command = new SQLiteCommand(
                    "DELETE FROM online_antwort WHERE frage_id=@id AND antwort_text='Wrong C';", connection))
                {
                    command.Parameters.AddWithValue("@id", questionId);
                    command.ExecuteNonQuery();
                }

                SaveOnlineQuestions(new[] { sample }, "Mittel");

                using (var connection = OpenConnection())
                using (var command = new SQLiteCommand(
                    @"SELECT COUNT(*), COALESCE(SUM(richtige_antwort),0),
                             COUNT(DISTINCT LOWER(TRIM(antwort_text)))
                      FROM online_antwort WHERE frage_id=@id;", connection))
                {
                    command.Parameters.AddWithValue("@id", questionId);
                    using (var reader = command.ExecuteReader())
                    {
                        if (!reader.Read() || reader.GetInt32(0) != 4 ||
                            reader.GetInt32(1) != 1 || reader.GetInt32(2) != 4)
                            throw new InvalidOperationException("Der Online-Fragen-Speichertest ist fehlgeschlagen.");
                    }
                }

                bool foundInCache = false;
                foreach (CachedTriviaQuestion cached in GetCachedOnlineQuestions("Mittel", false))
                    if (cached.Id == questionId)
                        foundInCache = true;
                if (!foundInCache)
                    throw new InvalidOperationException("Der Online-Fragen-Cache liefert gespeicherte Fragen nicht zurück.");
            }
            finally
            {
                using (var connection = OpenConnection())
                using (var command = new SQLiteCommand(
                    "DELETE FROM online_frage WHERE external_id=@externalId;", connection))
                {
                    command.Parameters.AddWithValue("@externalId", externalId);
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