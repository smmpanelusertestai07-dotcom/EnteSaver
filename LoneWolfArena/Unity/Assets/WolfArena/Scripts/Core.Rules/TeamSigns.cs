// The signs over the mates in DUO / SQUAD, as boxes without a picture: how large one is, when it has a name, the number of its
// metres, and where they stand so that no two lie on each other and none on the map, the score, the gun's panel or the list. The HUD
// draws them (UI.Hud/HudTeam.cs). Unity's own: the Godot game's tags grew and shrank with every step and lay on each other.
using System;

namespace WolfArena.Core.Rules
{
    /// A box on the canvas (y down).
    public struct SignBox
    {
        public double X0, Y0, X1, Y1;

        public SignBox(double x0, double y0, double x1, double y1)
        {
            X0 = x0;
            Y0 = y0;
            X1 = x1;
            Y1 = y1;
        }

        public bool Touches(in SignBox b) => X0 < b.X1 && b.X0 < X1 && Y0 < b.Y1 && b.Y0 < Y1;
    }

    /// One mate's sign: its plate (the number's box and the metres) `W` x `H` with its middle at `X` and its lower edge at `Foot`,
    /// over it the name, `NameW` x `NameH`.
    public struct TeamSign
    {
        public double X, Foot, W, H, NameW, NameH;
        public double Metres;           // (who is nearer keeps his place)
        public bool Named, Fixed;       // the name stands there; its place is not to be changed (a knocked mate's)

        public SignBox Plate => new SignBox(X - W * 0.5, Foot - H, X + W * 0.5, Foot);

        /// The plate and the name over it.
        public SignBox All
        {
            get
            {
                double w = Named ? Math.Max(W, NameW) : W;
                return new SignBox(X - w * 0.5, Foot - H - (Named ? NameH : 0.0), X + w * 0.5, Foot);
            }
        }
    }

    public static class TeamSigns
    {
        /// Full size up to here, a little smaller beyond (m): one step, no growing and shrinking while someone walks.
        public const double FAR_M = 25.0, FAR_SIZE = 0.9;
        /// Nearer than this a mate is known without his name (m).
        public const double NEAR_M = 6.0;
        /// Round the crosshair a sign is a shade (of the screen's unit), so that it hides nobody.
        public const double CROSS_R = 90.0 / 960.0, CROSS_FADE = 0.45;
        /// The metres on a sign change once the mate is this far from what it says (m): a man who stands on the edge of two
        /// numbers does not make it tremble.
        public const double STEP_M = 0.7;

        public static double Size(double metres) => metres > FAR_M ? FAR_SIZE : 1.0;

        public static int Metres(int shown, double metres) =>
            shown < 0 || Math.Abs(metres - shown) > STEP_M ? (int)Math.Floor(metres + 0.5) : shown;

        public static double Fade(double dx, double dy, double unit)
        {
            double r = CROSS_R * unit;
            return dx * dx + dy * dy < r * r ? CROSS_FADE : 1.0;
        }

        /// Puts the first `n` signs so that no two touch: the nearest keeps its place, a farther one that touches it is lifted by
        /// `lift`; where that is not enough it loses its name and goes up over the other's plate.
        public static void Settle(TeamSign[] signs, int n, double lift)
        {
            int done = 0;                    // (a bit for each sign that has its place)
            for (int k = 0; k < n; k++)
            {
                int i = -1;
                for (int j = 0; j < n; j++)
                    if ((done & 1 << j) == 0 && (i < 0 || Before(signs[j], signs[i])))
                        i = j;
                if (!signs[i].Fixed)
                {
                    if (Under(signs, n, done, signs[i].All) >= 0)
                        signs[i].Foot -= lift;
                    if (Under(signs, n, done, signs[i].All) >= 0)
                        signs[i].Named = false;
                    for (int tries = 0; tries < n; tries++)
                    {
                        int other = Under(signs, n, done, signs[i].All);
                        if (other < 0)
                            break;
                        signs[i].Foot = signs[other].All.Y0 - 1.0;
                    }
                }
                done |= 1 << i;
            }
        }

        static bool Before(in TeamSign a, in TeamSign b) => a.Fixed != b.Fixed ? a.Fixed : a.Metres < b.Metres;

        static int Under(TeamSign[] signs, int n, int done, in SignBox box)
        {
            for (int j = 0; j < n; j++)
                if ((done & 1 << j) != 0 && signs[j].All.Touches(box))
                    return j;
            return -1;
        }

        /// A sign at the screen's edge slides down until it is clear of the first `n` of `taken` (the map, the list under it, the
        /// score, the gun's panel: all of them hang from the top); at most to `lowest`.
        public static void SlideClear(ref TeamSign s, SignBox[] taken, int n, double lowest)
        {
            for (int tries = 0; tries < n; tries++)
            {
                bool moved = false;
                for (int i = 0; i < n; i++)
                {
                    SignBox all = s.All;
                    if (!taken[i].Touches(all))
                        continue;
                    s.Foot += taken[i].Y1 - all.Y0 + 1.0;
                    moved = true;
                }
                if (!moved)
                    break;
            }
            s.Foot = Math.Min(s.Foot, lowest);
        }
    }
}
