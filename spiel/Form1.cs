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
        public Form1() { InitializeComponent(); start.Enabled = false; result.Click += result_Click; stats.Click += stats_Click; backup.Click += backup_Click; }
        private void label1_Click(object sender, EventArgs e) { }
        private void label3_Click(object sender, EventArgs e) { }
        private void radioButton1_CheckedChanged(object sender, EventArgs e) { }
        private void land_CheckedChanged(object sender, EventArgs e) { }
        private void NordAmerika_CheckedChanged(object sender, EventArgs e) { }
        private void SudAmerika_CheckedChanged(object sender, EventArgs e) { }
        private void textBox1_TextChanged(object sender, EventArgs e) { start.Enabled = !string.IsNullOrWhiteSpace(name.Text); }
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
                        int games = reader.GetInt32(0);
                        if (games == 0)
                        {
                            MessageBox.Show("Für " + playerName + " gibt es noch keine gespeicherten Spiele.",
                                "Meine Statistik", MessageBoxButtons.OK, MessageBoxIcon.Information);
                            return;
                        }

                        int best = reader.GetInt32(1);
                        double average = reader.GetDouble(2);
                        long correct = reader.GetInt64(3);
                        long total = reader.GetInt64(4);
                        double accuracy = total == 0 ? 0 : (double)correct * 100.0 / total;
                        var recentGames = new List<string>();
                        using (var historyCommand = new SQLiteCommand(
                            @"SELECT e.created_at, e.ergebnis, e.richtige_antworten, e.fragen_gesamt, e.achievement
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
                                        historyReader.GetString(4));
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

                    File.Copy(source, destination, true);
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

        private void start_Click(object sender, EventArgs e)
        {
            string playerName = name.Text.Trim();
            if (playerName.Length == 0) { MessageBox.Show("Bitte geben Sie einen Namen ein."); return; }
            RadioButton selectedRegion = regionGroup.Controls.OfType<RadioButton>().FirstOrDefault(r => r.Checked);
            RadioButton selectedType = typGroup.Controls.OfType<RadioButton>().FirstOrDefault(r => r.Checked);
            if (selectedRegion == null || selectedType == null) { MessageBox.Show("Bitte wählen Sie Region und Fragetyp aus."); return; }
            start.Enabled = false; Options.Reset();
            try
            {
                using (var connection = Database.OpenConnection())
                {
                    Options.name = playerName; Options.region = selectedRegion.Name; Options.typ = selectedType.Name;
                    string sql = Options.region == "welt"
                        ? "SELECT id, frage_text FROM frage WHERE typ=@typ ORDER BY id;"
                        : @"SELECT f.id, f.frage_text FROM frage f INNER JOIN kontinent k ON k.id=f.kontinent_id WHERE f.typ=@typ AND k.name=@region ORDER BY f.id;";
                    using (var questionCommand = new SQLiteCommand(sql, connection))
                    {
                        questionCommand.Parameters.AddWithValue("@typ", Options.typ);
                        if (Options.region != "welt") questionCommand.Parameters.AddWithValue("@region", Options.region);
                        using (var reader = questionCommand.ExecuteReader())
                            while (reader.Read() && Options.numberOfQuestions < Options.id.Length)
                            { int index = Options.numberOfQuestions++; Options.id[index] = reader.GetInt32(0); Options.frage[index] = reader.GetString(1); }
                    }
                    if (Options.numberOfQuestions == 0) { MessageBox.Show("Für diese Auswahl wurden keine Fragen gefunden."); return; }
                    using (var insertPlayer = new SQLiteCommand("INSERT OR IGNORE INTO spieler (name) VALUES (@name);", connection))
                    { insertPlayer.Parameters.AddWithValue("@name", playerName); insertPlayer.ExecuteNonQuery(); }
                    using (var idCommand = new SQLiteCommand("SELECT id FROM spieler WHERE name=@name COLLATE NOCASE;", connection))
                    { idCommand.Parameters.AddWithValue("@name", playerName); Options.playerId = Convert.ToInt32(idCommand.ExecuteScalar()); }
                }
                using (var game = new Form2()) game.ShowDialog(this);
            }
            catch (Exception ex) { MessageBox.Show("Die Anwendung konnte das Spiel nicht starten: " + ex.Message, "Fehler", MessageBoxButtons.OK, MessageBoxIcon.Error); }
            finally { start.Enabled = !string.IsNullOrWhiteSpace(name.Text); }
        }
    }
}