using System;
using System.Collections.Generic;
using System.Data.SQLite;
using System.IO;
using System.Linq;
using System.Windows.Forms;
namespace spiel
{
    public partial class Form1 : Form
    {
        private ComboBox difficultyBox;
        private Button restoreButton;
        private CheckBox onlineQuestionsBox;
        private bool isStarting;
        public Form1()
        {
            InitializeComponent();
            start.Enabled = false;
            result.Click += result_Click;
            stats.Click += stats_Click;
            backup.Click += backup_Click;
            var difficultyLabel = new Label
            {
                AutoSize = true, Text = "Schwierigkeitsgrad",
                Location = new System.Drawing.Point(370, 375),
                Font = new System.Drawing.Font("Microsoft Sans Serif", 10F, System.Drawing.FontStyle.Bold)
            };
            difficultyBox = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Location = new System.Drawing.Point(370, 405),
                Size = new System.Drawing.Size(185, 28),
                Font = new System.Drawing.Font("Microsoft Sans Serif", 10F)
            };
            difficultyBox.Items.AddRange(new object[] { "Leicht", "Mittel", "Schwer" });
            difficultyBox.SelectedItem = "Mittel";
            restoreButton = new Button
            {
                Text = "Backup wiederherstellen",
                Location = new System.Drawing.Point(390, 675),
                Size = new System.Drawing.Size(175, 42),
                Font = new System.Drawing.Font("Microsoft Sans Serif", 9F)
            };
            restoreButton.Click += restoreButton_Click;
            onlineQuestionsBox = new CheckBox
            {
                AutoSize = true,
                Text = "Online-Geografiefragen (Englisch) nutzen",
                Location = new System.Drawing.Point(370, 450),
                Font = new System.Drawing.Font("Microsoft Sans Serif", 9F),
                Checked = false
            };
            var onlineSourceLabel = new Label
            {
                AutoSize = true,
                Text = "Quelle: OpenTDB | CC BY-SA 4.0",
                Location = new System.Drawing.Point(370, 475),
                Font = new System.Drawing.Font("Microsoft Sans Serif", 8F)
            };
            onlineQuestionsBox.CheckedChanged += onlineQuestionsBox_CheckedChanged;
            UpdateQuestionSourceControls();
            Controls.Add(difficultyLabel);
            Controls.Add(difficultyBox);
            Controls.Add(onlineQuestionsBox);
            Controls.Add(onlineSourceLabel);
            Controls.Add(restoreButton);
        }
        private void onlineQuestionsBox_CheckedChanged(object sender, EventArgs e)
        {
            UpdateQuestionSourceControls();
        }

        private void UpdateQuestionSourceControls()
        {
            bool offlineSelectionEnabled = !isStarting && !onlineQuestionsBox.Checked;
            regionGroup.Enabled = offlineSelectionEnabled;
            typGroup.Enabled = offlineSelectionEnabled;
            label2.Enabled = offlineSelectionEnabled;
            label3.Enabled = offlineSelectionEnabled;
        }

        private void label1_Click(object sender, EventArgs e) { }
        private void label3_Click(object sender, EventArgs e) { }
        private void radioButton1_CheckedChanged(object sender, EventArgs e) { }
        private void land_CheckedChanged(object sender, EventArgs e) { }
        private void NordAmerika_CheckedChanged(object sender, EventArgs e) { }
        private void SudAmerika_CheckedChanged(object sender, EventArgs e) { }
        private void textBox1_TextChanged(object sender, EventArgs e) { start.Enabled = !isStarting && !string.IsNullOrWhiteSpace(name.Text); }
        private void result_Click(object sender, EventArgs e)
        {
            try
            {
                var lines = new List<string>();
                using (var connection = Database.OpenConnection())
                using (var command = new SQLiteCommand(@"SELECT s.name, MAX(e.ergebnis) AS best_score
                      FROM ergebnis e INNER JOIN spieler s ON s.id=e.spieler_id
                      GROUP BY s.id, s.name
                      ORDER BY best_score DESC, MIN(e.created_at) ASC
                      LIMIT 10;", connection))
                using (var reader = command.ExecuteReader())
                {
                    int position = 1;
                    while (reader.Read()) { lines.Add(position++ + ". " + reader.GetString(0) + " - " + reader.GetInt32(1) + " Punkte"); }
                }
                MessageBox.Show(lines.Count == 0 ? "Es liegen noch keine Ergebnisse vor." : string.Join(Environment.NewLine, lines), "Lokale Top 10", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex) { MessageBox.Show("Die Ergebnisse konnten nicht geladen werden: " + ex.Message, "Speicherfehler", MessageBoxButtons.OK, MessageBoxIcon.Error); }
        }

        private void stats_Click(object sender, EventArgs e)
        {
            string playerName = name.Text.Trim();
            if (playerName.Length == 0)
            {
                MessageBox.Show("Bitte geben Sie zuerst Ihren Spielernamen ein.", "Meine Statistik",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                name.Focus();
                return;
            }

            try
            {
                using (var connection = Database.OpenConnection())
                {
                    int games;
                    int best;
                    double average;
                    long correct;
                    long total;

                    using (var command = new SQLiteCommand(
                        @"SELECT COUNT(*), COALESCE(MAX(e.ergebnis), 0), COALESCE(AVG(e.ergebnis), 0),
                                 COALESCE(SUM(e.richtige_antworten), 0), COALESCE(SUM(e.fragen_gesamt), 0)
                          FROM ergebnis e
                          INNER JOIN spieler s ON s.id = e.spieler_id
                          WHERE s.name = @name COLLATE NOCASE;", connection))
                    {
                        command.Parameters.AddWithValue("@name", playerName);
                        using (var reader = command.ExecuteReader())
                        {
                            reader.Read();
                            games = reader.GetInt32(0);
                            best = reader.GetInt32(1);
                            average = reader.GetDouble(2);
                            correct = reader.GetInt64(3);
                            total = reader.GetInt64(4);
                        }
                    }

                    if (games == 0)
                    {
                        MessageBox.Show("Für " + playerName + " gibt es noch keine gespeicherten Spiele.",
                            "Meine Statistik", MessageBoxButtons.OK, MessageBoxIcon.Information);
                        return;
                    }

                    double accuracy = total == 0 ? 0 : (double)correct * 100.0 / total;
                    var recentGames = new List<string>();
                    using (var historyCommand = new SQLiteCommand(
                        @"SELECT e.created_at, e.ergebnis, e.richtige_antworten, e.fragen_gesamt, e.achievement, e.difficulty
                          FROM ergebnis e
                          INNER JOIN spieler s ON s.id = e.spieler_id
                          WHERE s.name = @name COLLATE NOCASE
                          ORDER BY e.created_at DESC, e.id DESC
                          LIMIT 5;", connection))
                    {
                        historyCommand.Parameters.AddWithValue("@name", playerName);
                        using (var historyReader = historyCommand.ExecuteReader())
                        {
                            while (historyReader.Read())
                                recentGames.Add(historyReader.GetString(0) + " | " +
                                    historyReader.GetInt32(1) + " Punkte | " +
                                    historyReader.GetInt32(2) + "/" +
                                    historyReader.GetInt32(3) + " richtig | " +
                                    historyReader.GetString(4) + " | " + historyReader.GetString(5));
                        }
                    }

                    MessageBox.Show(
                        "Spieler: " + playerName + Environment.NewLine +
                        "Gespielte Runden: " + games + Environment.NewLine +
                        "Beste Punktzahl: " + best + Environment.NewLine +
                        "Durchschnitt: " + average.ToString("0.0") + Environment.NewLine +
                        "Richtige Antworten: " + correct + "/" + total + Environment.NewLine +
                        "Trefferquote: " + accuracy.ToString("0.0") + "%" +
                        Environment.NewLine + Environment.NewLine + "Letzte Runden:" +
                        Environment.NewLine + string.Join(Environment.NewLine, recentGames),
                        "Meine Statistik", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("Die Statistik konnte nicht geladen werden: " + ex.Message,
                    "Speicherfehler", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void backup_Click(object sender, EventArgs e)
        {
            try
            {
                using (var dialog = new SaveFileDialog())
                {
                    dialog.Title = "Spielstand sichern";
                    dialog.Filter = "Spiel SQLite Backup (*.db)|*.db|Alle Dateien (*.*)|*.*";
                    dialog.FileName = "Spiel-Backup-" + DateTime.Now.ToString("yyyyMMdd-HHmm") + ".db";
                    if (dialog.ShowDialog(this) != DialogResult.OK)
                        return;

                    string destination = Path.GetFullPath(dialog.FileName);
                    string source = Path.GetFullPath(Database.DatabasePath);
                    if (string.Equals(destination, source, StringComparison.OrdinalIgnoreCase))
                    {
                        MessageBox.Show("Bitte wählen Sie einen anderen Speicherort für das Backup.",
                            "Spielstand sichern", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return;
                    }

                    Database.CreateBackup(destination);
                    MessageBox.Show("Der Spielstand wurde erfolgreich gesichert:\n" + destination,
                        "Backup erstellt", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("Das Backup konnte nicht erstellt werden: " + ex.Message,
                    "Backup-Fehler", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }


        private void restoreButton_Click(object sender, EventArgs e)
        {
            using (var dialog = new OpenFileDialog())
            {
                dialog.Title = "Spielstand-Backup auswählen";
                dialog.Filter = "Spiel SQLite Backup (*.db)|*.db|Alle Dateien (*.*)|*.*";
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                string selected = Path.GetFullPath(dialog.FileName);
                string current = Path.GetFullPath(Database.DatabasePath);
                if (string.Equals(selected, current, StringComparison.OrdinalIgnoreCase))
                {
                    MessageBox.Show("Diese Datei ist bereits die aktive Datenbank.", "Backup wiederherstellen",
                        MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                if (MessageBox.Show("Der aktuelle Spielstand wird vor der Wiederherstellung automatisch gesichert. Fortfahren?",
                    "Backup wiederherstellen", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
                    return;
                string temporary = current + ".restore";
                string safety = current + ".before-restore-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".db";
                try
                {
                    Database.ValidateBackup(selected);
                    Database.CreateBackup(safety);
                    File.Copy(selected, temporary, true);
                    using (var replacement = new System.Data.SQLite.SQLiteConnection("Data Source=" + temporary + ";Version=3;"))
                    {
                        replacement.Open();
                        using (var command = new System.Data.SQLite.SQLiteCommand("PRAGMA integrity_check;", replacement))
                            if (!string.Equals(Convert.ToString(command.ExecuteScalar()), "ok", StringComparison.OrdinalIgnoreCase))
                                throw new InvalidOperationException("Die temporäre Wiederherstellung ist beschädigt.");
                    }
                    File.Replace(temporary, current, null);
                    MessageBox.Show("Der Spielstand wurde wiederhergestellt. Die vorherige Datenbank liegt als Sicherheitskopie hier:\n" + safety +
                        "\n\nDie Anwendung wird jetzt geschlossen. Bitte starten Sie sie erneut.",
                        "Wiederherstellung erfolgreich", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    Application.Exit();
                }
                catch (Exception ex)
                {
                    try
                    {
                        if (File.Exists(temporary))
                            File.Delete(temporary);
                    }
                    catch (IOException)
                    {
                        // Preserve the original restore error; a leftover temporary file is harmless.
                    }
                    MessageBox.Show("Das Backup konnte nicht wiederhergestellt werden: " + ex.Message,
                        "Wiederherstellungsfehler", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        private async void start_Click(object sender, EventArgs e)
        {
            if (isStarting)
                return;

            string playerName = name.Text.Trim();
            if (playerName.Length == 0) { MessageBox.Show("Bitte geben Sie einen Namen ein."); return; }
            RadioButton selectedRegion = regionGroup.Controls.OfType<RadioButton>().FirstOrDefault(r => r.Checked);
            RadioButton selectedType = typGroup.Controls.OfType<RadioButton>().FirstOrDefault(r => r.Checked);
            if (!onlineQuestionsBox.Checked && (selectedRegion == null || selectedType == null))
            {
                MessageBox.Show("Bitte wählen Sie Region und Fragetyp aus.");
                return;
            }

            isStarting = true;
            start.Enabled = false;
            name.Enabled = false;
            difficultyBox.Enabled = false;
            onlineQuestionsBox.Enabled = false;
            UpdateQuestionSourceControls();
            Options.Reset();
            Options.name = playerName;
            Options.difficulty = Convert.ToString(difficultyBox.SelectedItem) ?? "Mittel";

            try
            {
                if (onlineQuestionsBox.Checked)
                {
                    List<CachedTriviaQuestion> onlineQuestions =
                        Database.GetCachedOnlineQuestions(Options.difficulty, true);

                    if (onlineQuestions.Count < 10)
                    {
                        try
                        {
                            List<TriviaQuestion> downloaded =
                                await TriviaApi.FetchGeographyQuestionsAsync(Options.difficulty, 10);
                            Database.SaveOnlineQuestions(downloaded, Options.difficulty);
                            onlineQuestions = Database.GetCachedOnlineQuestions(Options.difficulty, false);
                        }
                        catch (Exception apiError)
                        {
                            onlineQuestions = Database.GetCachedOnlineQuestions(Options.difficulty, false);
                            string fallbackMessage = onlineQuestions.Count > 0
                                ? "Die Online-API ist derzeit nicht erreichbar. Es werden gespeicherte Online-Fragen verwendet."
                                : "Die Online-API ist derzeit nicht erreichbar. Es werden die eingebauten Offline-Fragen verwendet.";
                            MessageBox.Show(fallbackMessage + Environment.NewLine + "Details: " + apiError.Message,
                                "Online-Fragen", MessageBoxButtons.OK, MessageBoxIcon.Information);
                        }
                    }

                    if (onlineQuestions.Count > 0)
                    {
                        foreach (CachedTriviaQuestion question in onlineQuestions)
                        {
                            int index = Options.numberOfQuestions++;
                            Options.id[index] = -question.Id;
                            Options.frage[index] = question.Question;
                        }
                        Options.onlineMode = true;
                        Options.region = "Online-Geografie";
                        Options.typ = "Trivia";
                    }
                }

                if (!Options.onlineMode)
                {
                    if (selectedRegion == null || selectedType == null)
                    {
                        MessageBox.Show("Die Online-Fragen konnten nicht geladen werden. Bitte wählen Sie für den Offline-Modus eine Region und einen Fragetyp.",
                            "Offline-Modus", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return;
                    }
                    Options.region = selectedRegion.Name;
                    Options.typ = selectedType.Name;
                    using (var connection = Database.OpenConnection())
                    {
                        string sql = Options.region == "welt"
                            ? "SELECT id, frage_text FROM frage WHERE typ=@typ ORDER BY id;"
                            : @"SELECT f.id, f.frage_text FROM frage f INNER JOIN kontinent k ON k.id=f.kontinent_id WHERE f.typ=@typ AND k.name=@region ORDER BY f.id;";
                        using (var questionCommand = new SQLiteCommand(sql, connection))
                        {
                            questionCommand.Parameters.AddWithValue("@typ", Options.typ);
                            if (Options.region != "welt") questionCommand.Parameters.AddWithValue("@region", Options.region);
                            using (var reader = questionCommand.ExecuteReader())
                                while (reader.Read() && Options.numberOfQuestions < Options.id.Length)
                                {
                                    int index = Options.numberOfQuestions++;
                                    Options.id[index] = reader.GetInt32(0);
                                    Options.frage[index] = reader.GetString(1);
                                }
                        }
                    }
                }

                if (Options.numberOfQuestions == 0)
                {
                    MessageBox.Show("Für diese Auswahl wurden keine Fragen gefunden.");
                    return;
                }

                using (var connection = Database.OpenConnection())
                {
                    using (var insertPlayer = new SQLiteCommand("INSERT OR IGNORE INTO spieler (name) VALUES (@name);", connection))
                    {
                        insertPlayer.Parameters.AddWithValue("@name", playerName);
                        insertPlayer.ExecuteNonQuery();
                    }
                    using (var idCommand = new SQLiteCommand("SELECT id FROM spieler WHERE name=@name COLLATE NOCASE;", connection))
                    {
                        idCommand.Parameters.AddWithValue("@name", playerName);
                        Options.playerId = Convert.ToInt32(idCommand.ExecuteScalar());
                    }
                }

                using (var game = new Form2()) game.ShowDialog(this);
            }
            catch (Exception ex)
            {
                MessageBox.Show("Die Anwendung konnte das Spiel nicht starten: " + ex.Message,
                    "Fehler", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                isStarting = false;
                name.Enabled = true;
                difficultyBox.Enabled = true;
                onlineQuestionsBox.Enabled = true;
                UpdateQuestionSourceControls();
                start.Enabled = !string.IsNullOrWhiteSpace(name.Text);
            }
        }
    }
}