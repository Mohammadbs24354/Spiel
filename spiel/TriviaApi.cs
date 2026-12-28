using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Threading;
using System.Threading.Tasks;

namespace spiel
{
    internal sealed class TriviaQuestion
    {
        public string Question { get; set; }
        public string CorrectAnswer { get; set; }
        public List<string> IncorrectAnswers { get; set; }
        public string Category { get; set; }
    }

    internal sealed class CachedTriviaQuestion
    {
        public int Id { get; set; }
        public string Question { get; set; }
    }

    internal static class TriviaApi
    {
        private const string Endpoint = "https://opentdb.com/api.php";
        private static readonly SemaphoreSlim RequestGate = new SemaphoreSlim(1, 1);
        private static DateTime lastRequestUtc = DateTime.MinValue;

        public static async Task<List<TriviaQuestion>> FetchGeographyQuestionsAsync(string difficulty, int amount)
        {
            if (amount < 1 || amount > 50)
                throw new ArgumentOutOfRangeException("amount", "OpenTDB erlaubt 1 bis 50 Fragen pro Anfrage.");

            string apiDifficulty = difficulty == "Leicht" ? "easy" :
                (difficulty == "Schwer" ? "hard" : "medium");
            string url = Endpoint + "?amount=" + amount +
                "&category=22&difficulty=" + apiDifficulty +
                "&type=multiple&encode=url3986";

            await RequestGate.WaitAsync();
            try
            {
                TimeSpan wait = lastRequestUtc.AddSeconds(5) - DateTime.UtcNow;
                if (wait > TimeSpan.Zero)
                    await Task.Delay(wait);
                lastRequestUtc = DateTime.UtcNow;

                var request = (HttpWebRequest)WebRequest.Create(url);
                request.Method = "GET";
                request.UserAgent = "Spiel-GeografieQuiz/1.0";
                request.Timeout = 12000;
                request.ReadWriteTimeout = 12000;

                Task<WebResponse> responseTask = request.GetResponseAsync();
                Task completed = await Task.WhenAny(responseTask, Task.Delay(12000));
                if (completed != responseTask)
                {
                    request.Abort();
                    try { await responseTask; } catch { }
                    throw new TimeoutException("Die Trivia-API hat nicht rechtzeitig geantwortet.");
                }

                string json;
                using (var response = (HttpWebResponse)await responseTask)
                using (var stream = response.GetResponseStream())
                using (var reader = new StreamReader(stream))
                {
                    Task<string> readTask = reader.ReadToEndAsync();
                    Task readCompleted = await Task.WhenAny(readTask, Task.Delay(12000));
                    if (readCompleted != readTask)
                    {
                        request.Abort();
                        try { await readTask; } catch { }
                        throw new TimeoutException("Die Antwort der Trivia-API konnte nicht vollständig gelesen werden.");
                    }
                    json = await readTask;
                }

                return ParseQuestions(json);
            }
            finally
            {
                RequestGate.Release();
            }
        }

        private static List<TriviaQuestion> ParseQuestions(string json)
        {
            var serializer = new DataContractJsonSerializer(typeof(OpenTdbResponse));
            OpenTdbResponse payload;
            using (var memory = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(json)))
                payload = (OpenTdbResponse)serializer.ReadObject(memory);

            if (payload == null)
                throw new InvalidDataException("Die Trivia-API hat eine leere Antwort geliefert.");
            if (payload.ResponseCode != 0)
                throw new InvalidOperationException("OpenTDB Fehlercode: " + payload.ResponseCode + ".");

            var questions = new List<TriviaQuestion>();
            if (payload.Results == null)
                return questions;

            foreach (OpenTdbQuestion item in payload.Results)
            {
                if (item == null || item.IncorrectAnswers == null || item.IncorrectAnswers.Length != 3)
                    continue;

                var question = new TriviaQuestion
                {
                    Question = Decode(item.Question),
                    CorrectAnswer = Decode(item.CorrectAnswer),
                    Category = Decode(item.Category),
                    IncorrectAnswers = new List<string>()
                };
                foreach (string answer in item.IncorrectAnswers)
                    question.IncorrectAnswers.Add(Decode(answer));

                if (string.IsNullOrWhiteSpace(question.Question) ||
                    string.IsNullOrWhiteSpace(question.CorrectAnswer) ||
                    question.IncorrectAnswers.Exists(string.IsNullOrWhiteSpace))
                    continue;

                var allAnswers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                bool validAnswers = allAnswers.Add(question.CorrectAnswer.Trim());
                foreach (string answer in question.IncorrectAnswers)
                    if (!allAnswers.Add(answer.Trim()))
                        validAnswers = false;

                if (!validAnswers || allAnswers.Count != 4)
                    continue;

                questions.Add(question);
            }

            if (questions.Count == 0)
                throw new InvalidDataException("Die API hat keine vollständig verwendbaren Multiple-Choice-Fragen geliefert.");
            return questions;
        }

        public static void RunParserSelfTest()
        {
            const string sample = @"{""response_code"":0,""results"":[{""category"":""Geography"",""question"":""What%20is%20the%20capital%20of%20Germany%3F"",""correct_answer"":""Berlin"",""incorrect_answers"":[""Paris"",""Rome"",""Madrid""]},{""category"":""Geography"",""question"":""Invalid%20duplicate%20answers"",""correct_answer"":""Berlin"",""incorrect_answers"":[""Paris"",""Paris"",""Madrid""]}]}";
            List<TriviaQuestion> questions = ParseQuestions(sample);
            if (questions.Count != 1 ||
                questions[0].Question != "What is the capital of Germany?" ||
                questions[0].CorrectAnswer != "Berlin" ||
                questions[0].IncorrectAnswers.Count != 3)
                throw new InvalidOperationException("Der OpenTDB-JSON-Parser-Selbsttest ist fehlgeschlagen.");

            bool rateLimitCodeHandled = false;
            try
            {
                ParseQuestions(@"{""response_code"":5,""results"":[]}");
            }
            catch (InvalidOperationException)
            {
                rateLimitCodeHandled = true;
            }
            if (!rateLimitCodeHandled)
                throw new InvalidOperationException("Der OpenTDB-Fehlercode-Selbsttest ist fehlgeschlagen.");
        }

        private static string Decode(string value)
        {
            return string.IsNullOrEmpty(value) ? string.Empty : Uri.UnescapeDataString(value);
        }

        [DataContract]
        private sealed class OpenTdbResponse
        {
            [DataMember(Name = "response_code")]
            public int ResponseCode { get; set; }

            [DataMember(Name = "results")]
            public OpenTdbQuestion[] Results { get; set; }
        }

        [DataContract]
        private sealed class OpenTdbQuestion
        {
            [DataMember(Name = "category")]
            public string Category { get; set; }

            [DataMember(Name = "question")]
            public string Question { get; set; }

            [DataMember(Name = "correct_answer")]
            public string CorrectAnswer { get; set; }

            [DataMember(Name = "incorrect_answers")]
            public string[] IncorrectAnswers { get; set; }
        }
    }
}
