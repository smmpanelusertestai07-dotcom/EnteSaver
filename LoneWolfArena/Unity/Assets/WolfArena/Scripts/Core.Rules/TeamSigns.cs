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

        /// The box `up` higher and larger by `gap` on each side.
        public SignBox Moved(double up, double gap) => new SignBox(X0 - gap, Y0 - up - gap, X1 + gap, Y1 - up + gap);
    }

    /// One mate's sign: its plate (the number's box and the metres) `W` x `H` with its middle at `X` and its lower edge at `Foot`,
    /// over it the name, `NameW` x `NameH`.
    public struct TeamSign
    {
        public double X, Foot, W, H, NameW, NameH;
        public double Metres;           // (who is nearer keeps his place)
        public bool Named, Fixed;       // the name stands there; its place is not to be changed (a knocked mate's)
        /// Its row: over its man (0), one higher (1), without its name over the others (2). Before Settle the one it is held in, after it
        /// the one it needs.
        public int Row;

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

    /// What a mate's sign had a moment ago. Two who run side by side are nearer in turns and their signs touch and part with every step:
    /// without this both would jump.
    public struct SignHold
    {
        double metres, needed;
        bool known;

        /// The row it is held in.
        public int Row { get; private set; }

        /// How far he is taken to be: what he was until he is HOLD_M from it.
        public double Metres(double now)
        {
            if (!known || Math.Abs(now - metres) >= TeamSigns.HOLD_M)
                metres = now;
            known = true;
            return metres;
        }

        /// Its sign needs `row` at `time` (s): it goes up at once, down when it has not needed the higher one for HOLD_S.
        public void Took(int row, double time)
        {
            if (row < Row && time - needed < TeamSigns.HOLD_S)
                return;
            Row = row;
            needed = time;
        }

        public void Clear() => this = default;
    }

    public static class TeamSigns
    {
        /// How long a sign stays in its higher row (s), and how far a mate goes before he counts as nearer or farther (m).
        public const double HOLD_S = 0.5, HOLD_M = 1.0;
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
        /// `lift`; where that is not enough it loses its name and goes up over the other's plate. One that is held in a higher row
        /// stays there, and needs it until there is `gap` between it and the others.
        public static void Settle(TeamSign[] signs, int n, double lift, double gap = 0.0)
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
                    int held = signs[i].Row;
                    SignBox own = signs[i].All;
                    int row = Under(signs, n, done, own.Moved(0.0, held > 0 ? gap : 0.0)) < 0 ? 0
                        : Under(signs, n, done, own.Moved(lift, held > 1 ? gap : 0.0)) < 0 ? 1 : 2;
                    signs[i].Row = row;
                    row = Math.Max(row, held);
                    if (row > 0)
                        signs[i].Foot -= lift;
                    if (row > 1)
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
