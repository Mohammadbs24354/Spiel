using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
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

        public static async Task<List<TriviaQuestion>> FetchGeographyQuestionsAsync(string difficulty, int amount)
        {
            if (amount < 1 || amount > 50)
                throw new ArgumentOutOfRangeException("amount", "OpenTDB erlaubt 1 bis 50 Fragen pro Anfrage.");

            string apiDifficulty = difficulty == "Leicht" ? "easy" :
                (difficulty == "Schwer" ? "hard" : "medium");
            string url = Endpoint + "?amount=" + amount +
                "&category=22&difficulty=" + apiDifficulty +
                "&type=multiple&encode=url3986";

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
                throw new TimeoutException("Die Trivia-API hat nicht rechtzeitig geantwortet.");
            }

            string json;
            using (var response = (HttpWebResponse)await responseTask)
            using (var stream = response.GetResponseStream())
            using (var reader = new StreamReader(stream))
                json = await reader.ReadToEndAsync();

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

                var allAnswers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                allAnswers.Add(question.CorrectAnswer);
                foreach (string answer in question.IncorrectAnswers)
                    allAnswers.Add(answer);

                if (string.IsNullOrWhiteSpace(question.Question) ||
                    string.IsNullOrWhiteSpace(question.CorrectAnswer) ||
                    allAnswers.Count != 4)
                    continue;

                questions.Add(question);
            }

            if (questions.Count == 0)
                throw new InvalidDataException("Die API hat keine vollständig verwendbaren Multiple-Choice-Fragen geliefert.");

            return questions;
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
