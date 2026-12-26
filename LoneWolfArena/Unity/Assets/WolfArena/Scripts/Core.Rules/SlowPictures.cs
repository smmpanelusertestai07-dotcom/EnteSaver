// speed lane: when a match's pictures stay too slow however small the 3D picture is drawn, the graphics level goes down
// between two rounds. The rule, without an engine: PerfGovernor counts for it, says its line and asks for the step
// (AutoGraphics.LowerForSlow). Unity's own: the Godot game lowers the 3D picture alone and leaves a player who picked a level
// too heavy for the phone with it (Tools/ported_from/world.txt has the reasons).
using System;

namespace WolfArena.Core.Rules
{
    /// <summary>One match's count of its slow pictures, and what follows from it. Down once a match, never up.</summary>
    public sealed class SlowPictures
    {
        /// <summary>What to do in this frame, between two rounds.</summary>
        public enum Act
        {
            Nothing,
            /// <summary>Say on the screen that the level goes down.</summary>
            Say,
            /// <summary>Now it does.</summary>
            Lower,
        }

        /// <summary>So long pictures may stay too slow with nothing left to draw smaller.</summary>
        public const double HOLD_S = 10.0;

        /// <summary>A level picked by hand that was too slow in so many runs of the app is not tried again.</summary>
        public const int TRIES = 2;

        /// <summary>The line comes right after the round is decided (it takes longer to read than the result's word), and the
        /// level goes down behind the dark screen with the scores, where a picture or two that take long are not seen
        /// (RoundRules' break).</summary>
        public const double SAY_AT = 0.2, LOWER_AT = RoundRules.BREAK_SCORE_AT + 0.4;

        /// <summary>How long the line stays: up to the dark screen.</summary>
        public const double SAY_S = RoundRules.BREAK_SCORE_AT - SAY_AT;

        // so many pictures a second are enough for a level the player or AUTO picked: an even 30, which a screen of 60 Hz shows
        // where the phone does not reach 60 (there is nothing between the two)
        const double GOOD_FPS = 29.0;

        // a graphics chip that works under this share of the processor's time is clearly not what a picture waits for (a phone that
        // counts the processor's wait for the chip as its work tells two times that are nearly the same)
        const double CLEARLY = 0.8;

        double slowFor;
        bool said, taken;

        /// <summary>Whether pictures of `averageS` seconds are too slow for the graphics level: fewer than an even 30 a second, or
        /// than the screen and the frame rate setting ask for where that is fewer (`targetS`). A player who picked HIGH and gets
        /// every other picture of his screen, 30 a second, keeps it: that is what a heavy level is meant to give on a small phone.
        /// LOW has none under it.</summary>
        public static bool TooSlow(int level, double averageS, double targetS) =>
            level > 0 && averageS > Math.Max(targetS, 1.0 / GOOD_FPS);

        /// <summary>Whether the processor is what makes the pictures late: the longer of the two works for a picture (`busyMs`) misses
        /// the target and the graphics chip's own (`chipMs`) is clearly shorter. The processor has as much to do at every level (19
        /// to 20 ms from LOW to EXTREME on the first phone that was measured), so a lower one would take the looks and give
        /// nothing. Not known (0): no.</summary>
        public static bool TheProcessorIsSlow(double busyMs, double chipMs, double targetS) =>
            chipMs > 0.0 && busyMs > targetS * 1000.0 && chipMs < busyMs * CLEARLY;

        /// <summary>The level a match goes down to from `level`: the next one that draws less on this phone, and at once what the
        /// phone can hold (`most`: PhoneHolds.Most) from a level above that. The step from EXTREME to HIGH alone changes hardly
        /// anything on a small phone (ArenaLookRules.DrawAlike), and the match would stay as slow as it is.</summary>
        public static int Under(int level, int most, int shortSide, bool bigShadow)
        {
            int to = level - 1;
            while (to > 0 && ArenaLookRules.DrawAlike(to, level, shortSide, bigShadow))
                to--;
            return Math.Max(Math.Min(to, most), 0);
        }

        /// <summary>`seconds` of a fight whose pictures were too slow with nothing left to draw smaller, or not.</summary>
        public void Fought(double seconds, bool tooSlow) =>
            slowFor = tooSlow ? slowFor + seconds : Math.Max(slowFor - seconds, 0.0);

        /// <summary>Another level is on (picked by hand, the phone's heat): what was counted was another's.</summary>
        public void AnotherLevel()
        {
            slowFor = 0.0;
            said = false;
        }

        /// <summary>A frame of the break between two rounds, `t` seconds into it.</summary>
        public Act InTheBreak(double t)
        {
            if (!said)
            {
                if (taken || slowFor < HOLD_S || t < SAY_AT || t >= LOWER_AT)
                    return Act.Nothing;
                said = true;
                return Act.Say;
            }
            return t < LOWER_AT ? Act.Nothing : Down();
        }

        /// <summary>A frame of the weapon pick before a round: a break that was cut short after its line gets its step here.</summary>
        public Act BeforeTheRound() => said ? Down() : Act.Nothing;

        /// <summary>The pause menu is open over a fight that has no break after it (the target dummy): whether the level goes down
        /// behind it.</summary>
        public bool WhilePaused() => !taken && slowFor >= HOLD_S && Down() == Act.Lower;

        Act Down()
        {
            said = false;
            taken = true;
            slowFor = 0.0;
            return Act.Lower;
        }
    }
}
