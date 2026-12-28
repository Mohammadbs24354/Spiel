using System.Data.SQLite;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace spiel
{
    public partial class Form2 : Form
    {
        private const int QuestionsPerGame = 10;
        private int SecondsPerQuestion { get { return Options.difficulty == "Leicht" ? 30 : (Options.difficulty == "Schwer" ? 12 : 20); } }
        private readonly Random random = new Random();
        private readonly Button[] answerButtons;
        private readonly bool[] fiftyFiftyHidden = new bool[4];
        private readonly List<int> questionOrder = new List<int>();
        private readonly List<string> answerReview = new List<string>();
        private readonly Timer questionTimer = new Timer();
        private int currentQuestionIndex;
        private int correctAnswerIndex = -1;
        private int scoreNumber;
        private int currentStage;
        private int secondsRemaining;
        private int correctStreak;
        private int bestStreak;
        private bool fiftyFiftyUsed;
        private bool skipUsed;
        private bool gameFinished;
        private bool gamePaused;
        private int correctAnswers;
        private ProgressBar progressBar;
        private Button pauseButton;
        private Label stageLabel;
        private Label timerLabel;
        private Button fiftyFiftyButton;
        private Button skipButton;

        public Form2()
        {
            InitializeComponent();
            answerButtons = new[] { antwort1, antwort2, antwort3, antwort4 };

            stageLabel = new Label
            {
                AutoSize = true,
                Location = new Point(24, 19),
                Font = new Font("Microsoft Sans Serif", 11F, FontStyle.Bold),
                Text = "Stufe 1 | Frage 1/10"
            };
            timerLabel = new Label
            {
                AutoSize = true,
                Location = new Point(24, 48),
                Font = new Font("Microsoft Sans Serif", 10F, FontStyle.Bold)
            };
            fiftyFiftyButton = new Button
            {
                Text = "50:50 (1x)",
                Location = new Point(300, 184),
                Size = new Size(150, 42)
            };
            skipButton = new Button
            {
                Text = "Frage überspringen (1x)",
                Location = new Point(300, 236),
                Size = new Size(190, 42)
            };
            pauseButton = new Button
            {
                Text = "Pause",
                Location = new Point(300, 288),
                Size = new Size(150, 38)
            };
            progressBar = new ProgressBar
            {
                Location = new Point(24, 105),
                Size = new Size(730, 18),
                Minimum = 0,
                Maximum = Math.Max(1, Math.Min(QuestionsPerGame, Options.numberOfQuestions)),
                Value = 0
            };
            frage.Location = new Point(frage.Location.X, 135);
            Controls.Add(progressBar);
            Controls.Add(pauseButton);
            Controls.Add(stageLabel);
            Controls.Add(timerLabel);
            Controls.Add(fiftyFiftyButton);
            Controls.Add(skipButton);

            for (int i = 0; i < Options.numberOfQuestions; i++)
                questionOrder.Add(i);

            for (int i = questionOrder.Count - 1; i > 0; i--)
            {
                int j = random.Next(i + 1);
                int temp = questionOrder[i];
                questionOrder[i] = questionOrder[j];
                questionOrder[j] = temp;
            }

            foreach (Button button in answerButtons)
                button.Click += answerButton_Click;

            fiftyFiftyButton.Click += fiftyFiftyButton_Click;
            skipButton.Click += skipButton_Click;
            pauseButton.Click += pauseButton_Click;
            questionTimer.Interval = 1000;
            questionTimer.Tick += questionTimer_Tick;
            score.Text = "0";
            Text = "Spiel - " + Options.difficulty;
        }

        private void Form2_Load(object sender, EventArgs e)
        {
            LoadNextQuestion();
        }

        private void answerButton_Click(object sender, EventArgs e)
        {
            if (gameFinished || gamePaused || correctAnswerIndex < 0 || currentQuestionIndex > QuestionsPerGame)
                return;

            questionTimer.Stop();
            Button selectedButton = sender as Button;
            int selectedIndex = Array.IndexOf(answerButtons, selectedButton);
            int stageForQuestion = GetStageForQuestion(currentQuestionIndex);

            if (selectedIndex == correctAnswerIndex)
            {
                int points = stageForQuestion * (Options.difficulty == "Schwer" ? 2 : 1);
                correctStreak++;
                bestStreak = Math.Max(bestStreak, correctStreak);
                int comboBonus = correctStreak % 3 == 0 ? 2 : 0;
                scoreNumber += points + comboBonus;
                correctAnswers++;
                score.Text = scoreNumber.ToString();
                if (comboBonus > 0)
                    MessageBox.Show("Combo! Drei richtige Antworten in Folge: +2 Bonuspunkte.",
                        "Combo-Bonus", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            else
            {
                correctStreak = 0;
                answerReview.Add("Frage: " + frage.Text + Environment.NewLine + "Ihre Antwort: " +
                    (selectedButton == null ? "Keine Antwort" : selectedButton.Text) +
                    Environment.NewLine + "Richtige Antwort: " + answerButtons[correctAnswerIndex].Text);
            }

            LoadNextQuestion();
        }

        private void pauseButton_Click(object sender, EventArgs e)
        {
            if (gameFinished || correctAnswerIndex < 0)
                return;

            gamePaused = !gamePaused;
            questionTimer.Enabled = !gamePaused;
            
            if (gamePaused)
            {
                foreach (Button button in answerButtons)
                    button.Enabled = false;
                pauseButton.Text = "Weiter";
                timerLabel.Text = "Pausiert";
            }
            else
            {
                pauseButton.Text = "Pause";
                for (int i = 0; i < answerButtons.Length; i++)
                    answerButtons[i].Enabled = !fiftyFiftyHidden[i];
                UpdateTimerLabel();
            }
        }

        private void questionTimer_Tick(object sender, EventArgs e)
        {
            secondsRemaining--;
            UpdateTimerLabel();
            if (secondsRemaining <= 0)
            {
                questionTimer.Stop();
                correctStreak = 0;
                answerReview.Add("Frage: " + frage.Text + Environment.NewLine + "Ihre Antwort: Zeit abgelaufen" +
                    Environment.NewLine + "Richtige Antwort: " + answerButtons[correctAnswerIndex].Text);
                MessageBox.Show("Zeit abgelaufen! Die richtige Antwort wurde nicht gewertet.",
                    "Zeit vorbei", MessageBoxButtons.OK, MessageBoxIcon.Information);
                LoadNextQuestion();
            }
        }

        private void fiftyFiftyButton_Click(object sender, EventArgs e)
        {
            if (fiftyFiftyUsed || correctAnswerIndex < 0 || gameFinished || gamePaused)
                return;

            var wrongIndices = Enumerable.Range(0, answerButtons.Length)
                .Where(i => i != correctAnswerIndex && answerButtons[i].Enabled)
                .OrderBy(i => random.Next())
                .Take(2)
                .ToList();

            foreach (int index in wrongIndices)
            {
                fiftyFiftyHidden[index] = true;
                answerButtons[index].Enabled = false;
            }

            fiftyFiftyUsed = true;
            fiftyFiftyButton.Enabled = false;
        }

        private void skipButton_Click(object sender, EventArgs e)
        {
            if (skipUsed || correctAnswerIndex < 0 || gameFinished || gamePaused)
                return;

            skipUsed = true;
            skipButton.Enabled = false;
            questionTimer.Stop();
            answerReview.Add("Frage: " + frage.Text + Environment.NewLine + "Ihre Antwort: Übersprungen" +
                Environment.NewLine + "Richtige Antwort: " + answerButtons[correctAnswerIndex].Text);
            correctStreak = 0;
            LoadNextQuestion();
        }

        private void LoadNextQuestion()
        {
            questionTimer.Stop();
            if (currentQuestionIndex >= QuestionsPerGame ||
                currentQuestionIndex >= questionOrder.Count)
            {
                FinishGame();
                return;
            }

            int stage = GetStageForQuestion(currentQuestionIndex + 1);
            if (stage > currentStage)
            {
                currentStage = stage;
                MessageBox.Show("Glückwunsch! Stufe " + stage + " erreicht. Richtige Antworten bringen jetzt " +
                    stage + " Punkt(e).", "Neue Spielstufe", MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
            }

            int questionIndex = questionOrder[currentQuestionIndex];
            int questionId = Options.id[questionIndex];
            stageLabel.Text = Options.difficulty + " | Stufe " + stage + " | Frage " + (currentQuestionIndex + 1) +
                "/" + Math.Min(QuestionsPerGame, questionOrder.Count) + " | Punkte: " + scoreNumber;
            progressBar.Value = Math.Min(progressBar.Maximum, currentQuestionIndex + 1);
            frage.Text = Options.frage[questionIndex];
            correctAnswerIndex = -1;

            try
            {
                var answers = new List<KeyValuePair<string, bool>>();
                using (var connection = Database.OpenConnection())
                using (var command = new SQLiteCommand(
                    questionId < 0
                        ? @"SELECT antwort_text, richtige_antwort FROM online_antwort WHERE frage_id=@id ORDER BY id;"
                        : @"SELECT antwort_text, richtige_antwort FROM antwort WHERE frage_id=@id ORDER BY id;",
                    connection))
                {
                    command.Parameters.AddWithValue("@id", Math.Abs(questionId));
                    using (var reader = command.ExecuteReader())
                    {
                        while (reader.Read())
                            answers.Add(new KeyValuePair<string, bool>(
                                reader.GetString(0),
                                reader.GetBoolean(1)));
                    }
                }

                if (answers.Count != answerButtons.Length)
                    throw new InvalidOperationException(
                        "Die Frage " + questionId + " besitzt nicht genau vier Antworten.");

                for (int i = answers.Count - 1; i > 0; i--)
                {
                    int j = random.Next(i + 1);
                    var temp = answers[i];
                    answers[i] = answers[j];
                    answers[j] = temp;
                }

                if (answers.Count(a => a.Value) != 1)
                    throw new InvalidOperationException(
                        "Die Frage " + questionId + " muss genau eine richtige Antwort besitzen.");

                for (int i = 0; i < answerButtons.Length; i++)
                {
                    fiftyFiftyHidden[i] = false;
                    answerButtons[i].Text = answers[i].Key;
                    answerButtons[i].Enabled = true;
                    if (answers[i].Value)
                        correctAnswerIndex = i;
                }

                currentQuestionIndex++;
                secondsRemaining = SecondsPerQuestion;
                UpdateTimerLabel();
                questionTimer.Start();
            }
            catch (Exception ex)
            {
                questionTimer.Stop();
                MessageBox.Show("Die Frage konnte nicht geladen werden: " + ex.Message,
                    "Datenbankfehler", MessageBoxButtons.OK, MessageBoxIcon.Error);
                Close();
            }
        }

        private void UpdateTimerLabel()
        {
            timerLabel.Text = "Zeit: " + secondsRemaining + " Sek.";
        }

        private int GetStageForQuestion(int questionNumber)
        {
            if (questionNumber <= 3) return 1;
            if (questionNumber <= 6) return 2;
            return 3;
        }

        private string GetAchievement()
        {
            int total = Math.Min(QuestionsPerGame, Options.numberOfQuestions);
            if (total > 0 && correctAnswers == total) return "Geografie-Meister";
            if (bestStreak >= 5) return "Serien-Champion";
            if (correctAnswers >= 7) return "Wissensprofi";
            if (correctAnswers >= 4) return "Entdecker";
            return "Anfänger";
        }

        private void FinishGame()
        {
            if (gameFinished)
                return;

            gameFinished = true;
            questionTimer.Stop();
            foreach (Button button in answerButtons)
                button.Enabled = false;
            fiftyFiftyButton.Enabled = false;
            skipButton.Enabled = false;
            pauseButton.Enabled = false;

            try
            {
                using (var connection = Database.OpenConnection())
                using (var command = new SQLiteCommand(
                    @"INSERT INTO ergebnis (ergebnis, spieler_id, richtige_antworten, fragen_gesamt, beste_serie, achievement, region, typ, difficulty) VALUES (@ergebnis, @spielerId, @correctAnswers, @totalQuestions, @bestStreak, @achievement, @region, @typ, @difficulty);",
                    connection))
                {
                    command.Parameters.AddWithValue("@ergebnis", scoreNumber);
                    command.Parameters.AddWithValue("@spielerId", Options.playerId);
                    command.Parameters.AddWithValue("@correctAnswers", correctAnswers);
                    command.Parameters.AddWithValue("@totalQuestions", Math.Min(QuestionsPerGame, Options.numberOfQuestions));
                    command.Parameters.AddWithValue("@bestStreak", bestStreak);
                    command.Parameters.AddWithValue("@achievement", GetAchievement());
                    command.Parameters.AddWithValue("@region", Options.region ?? "");
                    command.Parameters.AddWithValue("@typ", Options.typ ?? "");
                    command.Parameters.AddWithValue("@difficulty", Options.difficulty ?? "Mittel");
                    command.ExecuteNonQuery();
                }

                MessageBox.Show("Spiel beendet! Ihr Ergebnis: " + scoreNumber + " Punkte.\n" +
                    "Absolvierte Fragen: " + Math.Min(QuestionsPerGame, Options.numberOfQuestions) +
                    "\nErreichte Stufe: " + Math.Max(1, currentStage) +
                    "\nBeste Serie: " + bestStreak +
                    "\nRichtige Antworten: " + correctAnswers + "/" + Math.Min(QuestionsPerGame, Options.numberOfQuestions) +
                    "\nSchwierigkeit: " + Options.difficulty +
                    "\nAuszeichnung: " + GetAchievement() +
                    (answerReview.Count == 0 ? "\n\nPerfekt! Keine Fehler oder übersprungenen Fragen." :
                        "\n\nFehler- und Übersprungene-Fragen-Review:\n" + string.Join("\n\n", answerReview)),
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

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            questionTimer.Stop();
            questionTimer.Dispose();
            base.OnFormClosed(e);
        }

        private void antwort1_Click(object sender, EventArgs e) { }
        private void antwort2_Click_1(object sender, EventArgs e) { }
        private void antwort3_Click_1(object sender, EventArgs e) { }
        private void antwort4_Click_1(object sender, EventArgs e) { }
        private void label1_Click(object sender, EventArgs e) { }
    }
}