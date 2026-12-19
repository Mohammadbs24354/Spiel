using MySql.Data.MySqlClient;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;

namespace spiel
{
    public partial class Form2 : Form
    {
        private const string ConnectionString = "server=127.0.0.1;uid=root;pwd=;database=spiel;";
        private const int QuestionsPerGame = 10;

        private readonly Random random = new Random();
        private readonly Button[] answerButtons;
        private readonly List<int> questionOrder = new List<int>();
        private int currentQuestionIndex;
        private int correctAnswerIndex = -1;
        private int scoreNumber;

        public Form2()
        {
            InitializeComponent();
            answerButtons = new[] { antwort1, antwort2, antwort3, antwort4 };
            for (int i = 0; i < Options.numberOfQuestions; i++)
                questionOrder.Add(i);

            // Shuffle questions once so that a question cannot appear twice in one game.
            for (int i = questionOrder.Count - 1; i > 0; i--)
            {
                int j = random.Next(i + 1);
                int temp = questionOrder[i];
                questionOrder[i] = questionOrder[j];
                questionOrder[j] = temp;
            }

            foreach (Button button in answerButtons)
                button.Click += answerButton_Click;
            score.Text = "0";
        }

        private void Form2_Load(object sender, EventArgs e)
        {
            LoadNextQuestion();
        }

        private void answerButton_Click(object sender, EventArgs e)
        {
            if (correctAnswerIndex < 0 || currentQuestionIndex >= QuestionsPerGame)
                return;

            Button selectedButton = sender as Button;
            int selectedIndex = Array.IndexOf(answerButtons, selectedButton);
            if (selectedIndex == correctAnswerIndex)
            {
                scoreNumber++;
                score.Text = scoreNumber.ToString();
            }

            LoadNextQuestion();
        }

        private void LoadNextQuestion()
        {
            if (currentQuestionIndex >= QuestionsPerGame ||
                currentQuestionIndex >= questionOrder.Count)
            {
                FinishGame();
                return;
            }

            int questionIndex = questionOrder[currentQuestionIndex];
            int questionId = Options.id[questionIndex];
            frage.Text = Options.frage[questionIndex];
            correctAnswerIndex = -1;

            try
            {
                var answers = new List<KeyValuePair<string, bool>>();
                using (var connection = new MySqlConnection(ConnectionString))
                using (var command = new MySqlCommand(
                    @"SELECT antwort_text, richtige_antwort
                      FROM antwort
                      WHERE frage_id = @id
                      ORDER BY id;", connection))
                {
                    command.Parameters.AddWithValue("@id", questionId);
                    connection.Open();
                    using (var reader = command.ExecuteReader())
                    {
                        while (reader.Read())
                            answers.Add(new KeyValuePair<string, bool>(
                                reader.GetString("antwort_text"),
                                reader.GetBoolean("richtige_antwort")));
                    }
                }

                if (answers.Count != answerButtons.Length)
                    throw new InvalidOperationException(
                        "Die Frage " + questionId + " besitzt nicht genau vier Antworten.");

                // Shuffle answers while keeping the correct-answer flag attached.
                for (int i = answers.Count - 1; i > 0; i--)
                {
                    int j = random.Next(i + 1);
                    var temp = answers[i];
                    answers[i] = answers[j];
                    answers[j] = temp;
                }

                int correctCount = answers.Count(a => a.Value);
                if (correctCount != 1)
                    throw new InvalidOperationException(
                        "Die Frage " + questionId + " muss genau eine richtige Antwort besitzen.");

                for (int i = 0; i < answerButtons.Length; i++)
                {
                    answerButtons[i].Text = answers[i].Key;
                    answerButtons[i].Enabled = true;
                    if (answers[i].Value)
                        correctAnswerIndex = i;
                }

                currentQuestionIndex++;
            }
            catch (Exception ex)
            {
                MessageBox.Show("Die Frage konnte nicht geladen werden: " + ex.Message,
                    "Datenbankfehler", MessageBoxButtons.OK, MessageBoxIcon.Error);
                Close();
            }
        }

        private void FinishGame()
        {
            foreach (Button button in answerButtons)
                button.Enabled = false;

            try
            {
                using (var connection = new MySqlConnection(ConnectionString))
                using (var command = new MySqlCommand(
                    "INSERT INTO ergebnis (ergebnis, spieler_id) VALUES (@ergebnis, @spielerId);",
                    connection))
                {
                    command.Parameters.AddWithValue("@ergebnis", scoreNumber);
                    command.Parameters.AddWithValue("@spielerId", Options.playerId);
                    connection.Open();
                    command.ExecuteNonQuery();
                }

                MessageBox.Show("Spiel beendet! Ihr Ergebnis: " + scoreNumber + " von " +
                    Math.Min(QuestionsPerGame, Options.numberOfQuestions),
                    "Spiel beendet", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show("Das Ergebnis konnte nicht gespeichert werden: " + ex.Message,
                    "Speicherfehler", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                Close();
            }
        }

        private void antwort1_Click(object sender, EventArgs e) { }
        private void antwort2_Click_1(object sender, EventArgs e) { }
        private void antwort3_Click_1(object sender, EventArgs e) { }
        private void antwort4_Click_1(object sender, EventArgs e) { }
        private void label1_Click(object sender, EventArgs e) { }
    }
}