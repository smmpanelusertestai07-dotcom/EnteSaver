// What a match on MONSOON BAY is worth to the player: XP, never coins. The same for a match against bots and one online.
using System;

namespace WolfArena.Core.Rules.Bay
{
    public static class BayXp
    {
        /// s ashore from which on the match counts as played, and from which on it is worth something to have been there.
        public const double COUNTS_S = 10.0, STAYED_S = 60.0;
        /// For having stayed, for each one he outlived, for the first place, for each man put out (the hall's own number, so many of them
        /// at most) and for each 4 of damage (at most so much).
        public const int STAYED = 40, OUTLIVED = 6, FIRST = 120, KILL = 30, KILLS = 9, HIT = 4, HITS = 250;

        /// XP of the one who ended as number `place` of `men`, `seconds` after the landing.
        public static int Of(int place, int men, int kills, double damage, double seconds)
        {
            men = Math.Max(men, 1);
            place = Math.Max(1, Math.Min(place, men));
            return (seconds >= STAYED_S ? STAYED : 0) + OUTLIVED * (men - place) + (place == 1 && men > 1 ? FIRST : 0)
                + KILL * Math.Max(0, Math.Min(kills, KILLS)) + (damage > 0.0 ? (int)Math.Min(damage / HIT, HITS) : 0);
        }
    }
}
