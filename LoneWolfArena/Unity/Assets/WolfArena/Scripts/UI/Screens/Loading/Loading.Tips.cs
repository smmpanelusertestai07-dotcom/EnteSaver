// What the page before a match teaches (ours; the Godot game had twelve long tips in capitals, any of them under any drawing): one
// lesson with its drawing (Loading.TOPICS, TeachCard) and one short tip about it, in plain letters on one line, so that both are read
// in the two seconds the page stands. The lessons come in their order from a player's first match on, one a match, and each time
// round each has its next tip: nothing by chance, nothing twice in a row. The numbers in the tips are the rules' own (LoadingTests).
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace WolfArena.UI
{
    public sealed partial class Loading
    {
        /// <summary>The lessons (keys of TOPICS) in the order a new player needs them: how a match is won, what covers him, what closes
        /// in.</summary>
        public static readonly ReadOnlyCollection<string> LESSONS = Array.AsReadOnly(new[] { "rounds", "wall", "zone" });

        /// <summary>The tips of each lesson, the most useful one first; none longer than TIP_MOST signs.</summary>
        public static readonly ReadOnlyDictionary<string, ReadOnlyCollection<string>> TIPS =
            new ReadOnlyDictionary<string, ReadOnlyCollection<string>>(new Dictionary<string, ReadOnlyCollection<string>>(StringComparer.Ordinal)
            {
                { "rounds", Array.AsReadOnly(new[]
                {
                    "Crosshair red? Fire now.",
                    "Empty up close? Switch, do not reload.",
                    "A shot at the head counts twice or more.",
                    "Crouch or lie down: a smaller target.",
                }) },
                { "wall", Array.AsReadOnly(new[]
                {
                    "Wall first, then heal behind it.",
                    "One tap on WALL and your cover stands.",
                    "A medkit gives 75 HP in 4 seconds.",
                    "Firing stops your heal. Wait it out.",
                }) },
                { "zone", Array.AsReadOnly(new[]
                {
                    "Stay on dry ground. Water hurts.",
                    "It stays dry for the first 20 seconds.",
                    "The farther in the water, the more it hurts.",
                    "No medkit works in the water.",
                }) },
            });

        /// <summary>The lesson before a match on the big map: there are no rounds there and no ring, but cover and medkits count the
        /// same.</summary>
        public const string BAY_LESSON = "wall";

        /// <summary>The longest a tip may be, in signs, and its size (px): one line on the narrowest screen.</summary>
        public const int TIP_MOST = 45, TIP_SIZE = 24;

        static long turn;                       // the next card's (0: none since the app began)

        /// <summary>The turn of the card about to be shown for a player who has played `matches`: that many, but one more than the last
        /// card's where a match was not counted.</summary>
        static long TakeTurn(long matches)
        {
            long now = Math.Max(turn, matches);
            turn = now + 1;
            return now;
        }

        /// <summary>The lesson of the card's turn `n` (0 the first), and its tip.</summary>
        public static string LessonOf(long n) => LESSONS[(int)(n % LESSONS.Count)];

        public static string TipOf(string lesson, long n)
        {
            ReadOnlyCollection<string> tips = TIPS[lesson];
            return tips[(int)(n / LESSONS.Count % tips.Count)];
        }
    }
}
