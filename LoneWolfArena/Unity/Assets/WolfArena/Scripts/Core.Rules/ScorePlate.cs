// The score plate at the top of a match, as rules without a picture: what its clock counts, when that clock is red, each side's
// fighters as pieces of one line, the moment a side falls to its last man, whose match point it is. The HUD draws it
// (UI.Hud/HUD.Info.cs, HUD.Bands.cs). Unity's own: the Godot game's strip had a clock without a word and one line a team.
// Every word is a constant or made once: nothing is allocated in a picture.

namespace WolfArena.Core.Rules
{
    public static class ScorePlate
    {
        /// What the clock counts, in one word under it.
        public const string PREPARE = "PREPARE", RUN_IN = "RUN IN", RISING = "FLOOD RISING", FULL = "FLOOD FULL", TIME = "TIME LEFT";

        /// The clock is red in the last seconds before a round and of a stage, and at no other time (s).
        public const double RED_PREP_S = 5.0, RED_STAGE_S = 10.0;

        static readonly string[] FirstTo = new string[32], Against = new string[16];

        /// The word for a match in `phase` (IArenaView: prep 0, fight 1, over 2, break 3), in `stage` 1 or 2 of the fight with the
        /// zone's state `zone` and `goal` rounds to win. A room without the flood has none to name in stage 2.
        public static string Word(int phase, int stage, string zone, int goal)
        {
            if (phase == 0)
                return PREPARE;
            if (phase != 1)
                return FirstToText(goal);
            if (stage < 2)
                return RUN_IN;
            return zone == "shrinking" ? RISING : zone == "closed" ? FULL : TIME;
        }

        /// FIRST TO n: the rounds that win the match.
        public static string FirstToText(int goal)
        {
            if (goal < 1 || goal >= FirstTo.Length)
                return "FIRST TO " + GV.Str(goal);
            return FirstTo[goal] ??= "FIRST TO " + GV.Str(goal);
        }

        /// Whether the clock is red with `left` s on it. A break has time, and before an online match has all its players nothing
        /// counts down.
        public static bool Red(int phase, double left) =>
            phase == 0 ? left > 0.0 && left <= RED_PREP_S : phase == 1 && left <= RED_STAGE_S;

        /// Who wins the match with the next round.
        public enum Point { None, Ours, Theirs, Both }

        public static Point MatchPoint(int ours, int theirs, int goal)
        {
            if (goal < 2)
                return Point.None;
            bool a = ours == goal - 1, b = theirs == goal - 1;
            return a && b ? Point.Both : a ? Point.Ours : b ? Point.Theirs : Point.None;
        }

        /// How long the line about a side's last man stands (s), and its words: ours is ALONE: 1 AGAINST n, theirs ONE LEFT.
        public const double LAST_MAN_S = 1.6;
        public const string ALONE = "ALONE: ", ONE_LEFT = "ONE LEFT";

        public static string AgainstText(int n)
        {
            if (n < 0 || n >= Against.Length)
                return "1 AGAINST " + GV.Str(n);
            return Against[n] ??= "1 AGAINST " + GV.Str(n);
        }
    }

    /// One side's fighters as the pieces of its line, counted from the clock outwards: who stands first, then who is down, then
    /// who is out. A piece that falls is lit for FLASH_S.
    public sealed class SidePieces
    {
        public const int UP = 0, DOWN = 1, OUT = 2;
        public const int MOST = 8;
        public const double FLASH_S = 0.2;

        readonly int[] now = new int[MOST];
        readonly double[] lit = new double[MOST];

        public int Count { get; private set; }

        /// How many of them stand.
        public int Standing { get; private set; }

        /// The side has `up` standing, `down` knocked and `all` fighters, `delta` s after the last look at it.
        public void Take(int up, int down, int all, double delta)
        {
            all = all < 0 ? 0 : all > MOST ? MOST : all;
            bool same = all == Count;              // (another room's side is not one that fell)
            Count = all;
            Standing = up < all ? up : all;
            for (int i = 0; i < all; i++)
            {
                int state = i < up ? UP : i < up + down ? DOWN : OUT;
                lit[i] = same && state > now[i] ? FLASH_S : lit[i] > delta && state >= now[i] ? lit[i] - delta : 0.0;
                now[i] = state;
            }
        }

        public int Of(int i) => i >= 0 && i < Count ? now[i] : OUT;

        public bool Lit(int i) => i >= 0 && i < Count && lit[i] > 0.0;

        public void Clear()
        {
            Count = Standing = 0;
            for (int i = 0; i < MOST; i++)
                lit[i] = 0.0;
        }
    }

    /// Says once a round for each side of a team fight that it has one man standing.
    public sealed class LastMan
    {
        public enum Say { Nothing, Alone, OneLeft }

        int round = int.MinValue;
        bool ours, theirs;

        public Say Look(int roundIndex, bool fight, int oursUp, int oursAll, int theirsUp, int theirsAll)
        {
            if (roundIndex != round)
            {
                round = roundIndex;
                ours = theirs = false;
            }
            if (!fight || oursUp < 1 || theirsUp < 1)
                return Say.Nothing;
            bool we = !ours && oursAll > 1 && oursUp == 1, they = !theirs && theirsAll > 1 && theirsUp == 1;
            ours |= we;
            theirs |= they;
            return we ? Say.Alone : they ? Say.OneLeft : Say.Nothing;
        }
    }
}
