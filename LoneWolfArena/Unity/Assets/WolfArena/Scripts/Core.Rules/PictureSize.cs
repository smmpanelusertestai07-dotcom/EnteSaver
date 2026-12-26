// speed lane: how many pixels the 3D picture has, without an engine. Unity's own: the Godot game draws a share of the screen
// at each graphics level, however many pixels the screen has (Tools/ported_from/world.txt has the reason and the numbers).
using System;

namespace WolfArena.Core.Rules
{
    /// <summary>The 3D picture's size on a screen: a graphics level's own, and how small a slow phone may draw it. Sizes are
    /// lines: pixels along the screen's short side, whatever its shape.</summary>
    public static class PictureSize
    {
        /// <summary>A slow phone draws the 3D picture with no fewer lines than this (unless its level or its screen has fewer).</summary>
        public const int LEAST_LINES = 400;

        /// <summary>A level's own 3D scale: `share` of the screen, and at most `lines` lines of it. 0 for a short side that is not
        /// known: the share alone.</summary>
        public static float Scale(float share, int lines, int shortSide) =>
            shortSide > 0 ? Math.Min(share, lines / (float)shortSide) : share;

        /// <summary>The smallest 3D scale of a level whose own is `own`, a whole number of steps of `step` of it below: to
        /// `least` of it, and never under LEAST_LINES. (A last step that is only a bit of one would change next to nothing, and
        /// the governor takes back a step that did not help.)</summary>
        public static double Floor(double own, double least, double step, int shortSide)
        {
            double floor = own * least;
            if (shortSide > 0)
                floor = Math.Max(floor, LEAST_LINES / (double)shortSide);
            if (floor >= own)
                return own;
            return own - Math.Floor((own - floor) / (own * step) + 1e-6) * own * step;
        }
    }
}
