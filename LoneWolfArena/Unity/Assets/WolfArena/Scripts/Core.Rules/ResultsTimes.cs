using System;
using System.Globalization;

namespace WolfArena.Core.Rules
{
    /// <summary>
    /// When what comes in on the page after a match (not in the Godot game, whose page only fades in and swells its medal;
    /// Tools/ported_from/ui3.txt): the ground and the man at once, the title from the left, the medal, the numbers from the right,
    /// counted up with the level's bar, and on a win one light over the medal. Each is a function of the page's own seconds: every
    /// phone ends at the same moment, and a tap can show the end at once. The page's buttons work from its first moment. A win gives its
    /// hero the page alone first (WIN_LEAD).
    /// </summary>
    public static class ResultsTimes
    {
        public const double PAGE_S = 0.15, TITLE_AT = 0.10, TITLE_S = 0.22, MEDAL_AT = 0.25, MEDAL_S = 0.50, NUMBERS_AT = 0.45,
            NUMBERS_S = 0.30, COUNT_S = 0.60, LIGHT_AT = 0.60, LIGHT_S = 0.35;

        /// <summary>Everything stands.</summary>
        public const double END = NUMBERS_AT + COUNT_S;

        /// <summary>A win: for so long (s) there is the hero in the hall and nothing else, and all of the above comes so much later. The other
        /// ends have none of it.</summary>
        public const double WIN_LEAD = 1.3;

        /// <summary>Meanwhile he comes from GROWN times his size to his own, in MOVE_S (then he takes the pose that stays), round this
        /// point of the page, shares of its width and height.</summary>
        public const double MOVE_S = 1.4;
        public const float GROWN = 1.15f, PIVOT_X = 0.50f, PIVOT_Y = 0.45f;

        /// <summary>How many times his own size he has at `t`.</summary>
        public static float Grown(double t) => GROWN + (1f - GROWN) * Out(t, 0.0, MOVE_S);

        /// <summary>A round's tile swells as it comes: up to POP in POP_UP s, back in POP_DOWN, and the second one POP_NEXT after the
        /// first.</summary>
        public const double POP_UP = 0.08, POP_DOWN = 0.18, POP_NEXT = 0.12;
        public const float POP = 1.3f;

        /// <summary>Its size `t` s after it began (1 before and after).</summary>
        public static float Popped(double t)
        {
            if (t <= 0.0 || t >= POP_UP + POP_DOWN)
                return 1f;
            return t < POP_UP ? 1f + (POP - 1f) * (float)(t / POP_UP) : POP + (1f - POP) * Back((float)((t - POP_UP) / POP_DOWN));
        }

        /// <summary>Godot's back ease-out for `k` from 0 to 1: a little over its end, then home.</summary>
        public static float Back(float k)
        {
            float b = k - 1f;
            return 1f + 2.70158f * b * b * b + 1.70158f * b * b;
        }

        /// <summary>The way (units) of the title, from the left, and of the numbers, from the right.</summary>
        public const float TITLE_WAY = -45f, NUMBERS_WAY = 60f;

        /// <summary>A number that is counted changes this often a second at most; a soft click goes with it every CLICK_S.</summary>
        public const double CHANGES = 20.0, CLICK_S = 0.08;

        /// <summary>One frame counts for no more than this: a page that was slow to build still shows how it comes in.</summary>
        public const double LONGEST = 0.1;

        /// <summary>How much (0 to 1) of what begins at `at` and takes `length` is over at `t`.</summary>
        public static float Part(double t, double at, double length) => (float)Math.Clamp((t - at) / length, 0.0, 1.0);

        /// <summary>The same for a thing that moves: quick at first, soft at its end.</summary>
        public static float Out(double t, double at, double length)
        {
            float left = 1f - Part(t, at, length);
            return 1f - left * left * left;
        }

        /// <summary>What a number that ends at `whole` says at `t`.</summary>
        public static long Counted(long whole, double t)
        {
            if (t >= END)
                return whole;
            double steps = Math.Floor((t - NUMBERS_AT) * CHANGES + 1e-6);
            return steps <= 0.0 ? 0L : (long)(whole * (double)Out(NUMBERS_AT + steps / CHANGES, NUMBERS_AT, COUNT_S));
        }

        /// <summary>The first whole number in what a label says ("+250 XP": 250, from 1 to 4), which the label counts up to. False: it says
        /// none above 0.</summary>
        public static bool NumberIn(string text, out int from, out int to, out long number)
        {
            from = 0;
            number = 0L;
            while (from < text.Length && !IsDigit(text[from]))
                from++;
            to = from;
            while (to < text.Length && IsDigit(text[to]))
                to++;
            return long.TryParse(text.Substring(from, to - from), NumberStyles.None, CultureInfo.InvariantCulture, out number) && number > 0L;
        }

        static bool IsDigit(char c) => c >= '0' && c <= '9';
    }
}
