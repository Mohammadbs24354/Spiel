using MySql.Data.MySqlClient;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;

namespace spiel
{
    public partial class Form1 : Form
    {
        public Form1()
        {
            InitializeComponent();
            start.Enabled = false;
            result.Click += result_Click;
        }

        private void label1_Click(object sender, EventArgs e) { }
        private void label3_Click(object sender, EventArgs e) { }
        private void radioButton1_CheckedChanged(object sender, EventArgs e) { }
        private void land_CheckedChanged(object sender, EventArgs e) { }
        private void NordAmerika_CheckedChanged(object sender, EventArgs e) { }
        private void SudAmerika_CheckedChanged(object sender, EventArgs e) { }

        private void textBox1_TextChanged(object sender, EventArgs e)
        {
            start.Enabled = !string.IsNullOrWhiteSpace(name.Text);
        }

        private void result_Click(object sender, EventArgs e)
        {
            try
            {
                var lines = new List<string>();
                using (var connection = new MySqlConnection(Options.ConnectionString))
                using (var command = new MySqlCommand(
                    @"SELECT s.name, e.ergebnis
                      FROM ergebnis e
                      INNER JOIN spieler s ON s.id = e.spieler_id
                      ORDER BY e.ergebnis DESC, e.id ASC
                      LIMIT 10;", connection))
                {
                    connection.Open();
                    using (var reader = command.ExecuteReader())
                    {
                        int position = 1;
                        while (reader.Read())
                        {
                            lines.Add(position + ". " + reader.GetString("name") +
                                " - " + reader.GetInt32("ergebnis") + " Punkte");
                            position++;
                        }
                    }
                }

                MessageBox.Show(lines.Count == 0
                    ? "Es liegen noch keine Ergebnisse vor."
                    : string.Join(Environment.NewLine, lines),
                    "Top 10 Ergebnisse", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show("Die Ergebnisse konnten nicht geladen werden: " + ex.Message,
                    "Datenbankfehler", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void start_Click(object sender, EventArgs e)
        {
            string playerName = name.Text.Trim();
            if (playerName.Length == 0)
            {
                MessageBox.Show("Bitte geben Sie einen Namen ein.");
                return;
            }

            RadioButton selectedRegion = regionGroup.Controls.OfType<RadioButton>().FirstOrDefault(r => r.Checked);
            RadioButton selectedType = typGroup.Controls.OfType<RadioButton>().FirstOrDefault(r => r.Checked);
            if (selectedRegion == null || selectedType == null)
            {
                MessageBox.Show("Bitte wählen Sie Region und Fragetyp aus.");
                return;
            }

            start.Enabled = false;
            Options.Reset();
            try
            {
                using (var connection = new MySqlConnection(Options.ConnectionString))
                {
                    connection.Open();

                    using (var insertPlayer = new MySqlCommand(
                        "INSERT INTO spieler (name) VALUES (@name);", connection))
                    {
                        insertPlayer.Parameters.AddWithValue("@name", playerName);
                        insertPlayer.ExecuteNonQuery();
                    }

                    using (var idCommand = new MySqlCommand("SELECT LAST_INSERT_ID();", connection))
                        Options.playerId = Convert.ToInt32(idCommand.ExecuteScalar());

                    Options.name = playerName;
                    Options.region = selectedRegion.Name;
                    Options.typ = selectedType.Name;

                    string sql = Options.region == "welt"
                        ? "SELECT id, frage_text FROM frage WHERE typ = @typ ORDER BY id;"
                        : @"SELECT f.id, f.frage_text
                            FROM frage f
                            INNER JOIN kontinent k ON k.id = f.kontinent_id
                            WHERE f.typ = @typ AND k.name = @region
                            ORDER BY f.id;";

                    using (var questionCommand = new MySqlCommand(sql, connection))
                    {
                        questionCommand.Parameters.AddWithValue("@typ", Options.typ);
                        if (Options.region != "welt")
                            questionCommand.Parameters.AddWithValue("@region", Options.region);

                        using (var reader = questionCommand.ExecuteReader())
                        {
                            while (reader.Read())
                            {
                                if (Options.numberOfQuestions >= Options.id.Length)
                                    break;

                                int index = Options.numberOfQuestions++;
                                Options.id[index] = reader.GetInt32("id");
                                Options.frage[index] = reader.GetString("frage_text");
                            }
                        }
                    }
                }

                if (Options.numberOfQuestions == 0)
                {
                    MessageBox.Show("Für diese Auswahl wurden keine Fragen gefunden.");
                    return;
                }

                using (var game = new Form2())
                    game.ShowDialog(this);
            }
            catch (MySqlException ex)
            {
                MessageBox.Show("Datenbankfehler: " + ex.Message, "Fehler",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            catch (Exception ex)
            {
                MessageBox.Show("Die Anwendung konnte das Spiel nicht starten: " + ex.Message,
                    "Fehler", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                start.Enabled = !string.IsNullOrWhiteSpace(name.Text);
            }
        }
    }
}