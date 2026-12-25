// The frame round a player's picture, by his level: this game's own (Tools/ported_from/growth.txt), without an engine. The highest one
// a level has shows by itself wherever his picture and his level are known; there is nothing to choose and nothing to send.
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace WolfArena.Core.Rules
{
    public static class LevelFrames
    {
        /// The levels that bring a frame, and the frames' names, in the order they lie on the sheet (Resources/Art/Look/level_frames.png).
        public static readonly ReadOnlyCollection<int> LEVELS = new List<int> { 2, 5, 10, 15, 20, 30, 40, 50 }.AsReadOnly();
        public static readonly ReadOnlyCollection<string> NAMES =
            new List<string> { "ROPE", "TIN", "BRASS", "TIDE MARK", "COPPER", "MONSOON", "LAMP LIGHT", "RIVER GOLD" }.AsReadOnly();

        /// Four in a row on the sheet; a frame's opening is this share of its side.
        public const int COLUMNS = 4, ROWS = 2;
        public const float OPENING = 0.75f;

        /// The frame of a level (its place in LEVELS), -1 below the first: a level nobody knows (0) has none.
        public static int Of(long level)
        {
            for (int i = LEVELS.Count - 1; i >= 0; i--)
            {
                if (level >= LEVELS[i])
                    return i;
            }
            return -1;
        }

        /// The next frame above a level (its place in LEVELS), -1 when there is none.
        public static int Next(long level)
        {
            for (int i = 0; i < LEVELS.Count; i++)
            {
                if (LEVELS[i] > level)
                    return i;
            }
            return -1;
        }

        /// The frame a player gets on the way from one level to another, "" when it is the same one.
        public static string New(long before, long after)
        {
            int now = Of(after);
            return now > Of(before) ? NAMES[now] : "";
        }
    }
}
