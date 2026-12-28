using System;
namespace spiel
{
    public static class Options
    {
        public static string region;
        public static string name;
        public static string typ;
        public static string difficulty = "Mittel";
        public static bool onlineMode;
        public static int playerId;
        // Capacity for the full bundled question bank and future additions.
        public static readonly string[] frage = new string[500];
        public static readonly int[] id = new int[500];
        public static int numberOfQuestions;
        public static void Reset()
        {
            region = null; name = null; typ = null; playerId = 0; numberOfQuestions = 0; onlineMode = false;
            Array.Clear(frage, 0, frage.Length); Array.Clear(id, 0, id.Length);
        }
    }
}