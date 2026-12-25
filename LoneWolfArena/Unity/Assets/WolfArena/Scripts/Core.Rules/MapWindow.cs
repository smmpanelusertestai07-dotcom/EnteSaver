// The small map in the corner: how many metres it shows, where a mate outside it stands on its edge, and when the last dry place is
// shown. The HUD draws it (UI.Hud/HudMinimap.cs). A hall is shown whole; a map too big for that through a window round the player,
// which opens wider while the flood's edge is out of its sight. Unity's own: the Godot game's window was 28 m on every such map.
using System;

namespace WolfArena.Core.Rules
{
    public sealed class MapWindow
    {
        /// A map up to this long is shown whole (m).
        public const double WHOLE_MAX = 80.0;
        /// The window on a longer one, and while the flood's edge lies outside it (m); how long it takes to open (s).
        public const double NEAR = 120.0, WIDE = 160.0, EASE_S = 0.4;
        /// It closes again when the edge is this much nearer than it has to be: nobody walks on the line between the two.
        const double BACK = 0.85;
        /// From the flood's start back: the last dry place is shown from here on (s).
        public const double GOAL_S = 10.0;
        /// On a map that is not shown whole a shot is heard so far (m).
        public const double SHOT_M = 100.0;

        /// The metres the window shows now (0: not looked yet).
        public double View { get; private set; }

        public static bool Whole(double longest) => longest * 1.05 > 1.0 && longest * 1.05 <= WHOLE_MAX;

        /// The metres shown of a map `longest` long while nothing opens the window.
        public static double Rest(double longest) => Whole(longest) ? longest * 1.05 : NEAR;

        /// `delta` seconds later; `gap`: how far from the player the flood's edge is (m; negative: no flood).
        public void Step(double longest, double gap, double delta)
        {
            double want = Rest(longest);
            if (!Whole(longest) && gap > NEAR * 0.5 * (View > NEAR ? BACK : 1.0))
                want = WIDE;
            double step = (WIDE - NEAR) / EASE_S * delta;
            View = View <= 0.0 || Whole(longest) ? want : View + Math.Min(Math.Max(want - View, -step), step);
        }

        /// A point of the map's square (`side` long) that would lie nearer than `margin` to its edge, or outside, is moved to the
        /// line `margin` inside, toward the middle. True: it was outside.
        public static bool Clamp(ref double x, ref double y, double side, double margin)
        {
            double half = side * 0.5, dx = x - half, dy = y - half, far = Math.Max(Math.Abs(dx), Math.Abs(dy)), room = half - margin;
            if (far <= room)
                return false;
            x = half + dx * room / far;
            y = half + dy * room / far;
            return far > half;
        }

        /// The last dry place is shown: from GOAL_S before the flood starts to move until it is closed.
        public static bool GoalShown(int phase, int stage, string zone, double next) =>
            phase == 1 && (zone == "shrinking" || zone == "stationary" && stage == 1 && next <= GOAL_S);
    }
}
