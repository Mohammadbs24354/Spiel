using MySql.Data.MySqlClient;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;

namespace spiel
{
    public partial class Form1 : Form
    {
        private const string ConnectionString = "server=127.0.0.1;uid=root;pwd=;database=spiel;";

        public Form1()
        {
            InitializeComponent();
            start.Enabled = false;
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
            try
            {
                using (var connection = new MySqlConnection(ConnectionString))
                {
                    connection.Open();

                    using (var playerCommand = new MySqlCommand(
                        "INSERT INTO spieler (name) VALUES (@name); SELECT LAST_INSERT_ID();", connection))
                    {
                        playerCommand.Parameters.AddWithValue("@name", playerName);
                        Options.playerId = Convert.ToInt32(playerCommand.ExecuteScalar());
                    }

                    Options.Reset();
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