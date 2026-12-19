using System;

namespace spiel
{
    public static class Options
    {
        public static string region;
        public static string name;
        public static string typ;
        public static int playerId;
        public static readonly string[] frage = new string[50];
        public static readonly int[] id = new int[50];
        public static int numberOfQuestions;

        public static void Reset()
        {
            region = null;
            name = null;
            typ = null;
            playerId = 0;
            numberOfQuestions = 0;
            Array.Clear(frage, 0, frage.Length);
            Array.Clear(id, 0, id.Length);
        }
    }
}