// How far a drag of the thumb turns the view (lane aim): one place for the training ground's player and the online match's
// controls. Engine-free, allocates nothing.
using System;

namespace WolfArena.Core.Rules.Combat
{
    /// <summary>
    /// The look's response. How far the view has turned depends only on WHERE the finger is, counted from where it went down in
    /// screen heights, each axis alone: a drag out and back gives nothing, a slow and a fast one, or one told in one piece and in
    /// twenty, turn as far. A thumb that settles on the glass turns nothing (the first two hundredths), a short drag aims finely,
    /// and sideways every further bit turns more than the one before, so that one long drag turns right round; up and down it is
    /// the same all the way, since nobody looks further than the sky. The travels are in screen heights of drag at the full rate:
    /// x the full rate (Player.LOOK_YAW x Player.SensGain, degrees a screen height) they are the turn.
    /// </summary>
    public static class LookTurn
    {
        /// <summary>A finger this near to where it went down turns nothing, up or down (screen heights), and further off this share
        /// of the full rate.</summary>
        public const double UP_STILL = 0.017, UP = 0.51;

        // [the finger's distance from where it went down (screen heights), the share of the full rate there], straight lines
        // between; past the last point its rate goes on
        static readonly double[,] SideRate = { { 0.0, 0.0 }, { 0.021, 0.0 }, { 0.021, 0.56 }, { 0.5, 2.08 } };
        static readonly double[,] HeightRate = { { 0.0, 0.0 }, { UP_STILL, 0.0 }, { UP_STILL, UP } };

        /// <summary>An even stroke's and the eye button's share of the full rate up and down (player.gd LOOK.pitch).</summary>
        public const double EVEN_PITCH = 0.72;

        /// <summary>
        /// The 2x sight turns at this share of the rate its zoom gives (Player.LookDegPerPx): the aim through it is finer than
        /// through a red dot. Every other sight: the zoom's rate alone.
        /// </summary>
        public const double SIGHT_2X = 0.73;

        /// <summary>How far a finger `d` screen heights to the right of where it went down has turned the view (left: less than 0).</summary>
        public static double Side(double d) => d < 0.0 ? -Sum(SideRate, -d) : Sum(SideRate, d);

        /// <summary>The same up or down.</summary>
        public static double Height(double d) => d < 0.0 ? -Sum(HeightRate, -d) : Sum(HeightRate, d);

        /// <summary>The share of the zoom's rate the look has through this sight ("2x", "reddot", "sniper", "none").</summary>
        public static double SightShare(string sight) => sight == "2x" && !Feel.OldLook ? SIGHT_2X : 1.0;

        // a table summed up from 0 to `d` (at least 0)
        static double Sum(double[,] rate, double d)
        {
            int last = rate.GetLength(0) - 1;
            double sum = 0.0;
            for (int i = 0; i < last; i++)
            {
                double a = rate[i, 0], b = rate[i + 1, 0];
                if (d <= a)
                    return sum;
                if (b > a)
                {
                    double x = Math.Min(d, b);
                    double atX = rate[i, 1] + (rate[i + 1, 1] - rate[i, 1]) * ((x - a) / (b - a));
                    sum += (x - a) * (rate[i, 1] + atX) * 0.5;
                }
            }
            return sum + Math.Max(d - rate[last, 0], 0.0) * rate[last, 1];
        }

        // ------------------------------------------------------------------ the old look (Feel.OldLook)

        // LOOK.curve: "the rate as a share of the full one at each distance (screen heights) of the finger from where it
        // went down, straight lines between: a slow first stretch (fine aim, and a thumb settling on FIRE does not shake
        // the view), the full rate from there, and faster and faster past a third of the screen (a long swipe turns right
        // round)". [distance, rate]
        static readonly double[,] CurveOld =
        {
            { 0.0, 0.26 }, { 0.0833, 0.26 }, { 0.0833, 1.0 }, { 0.347, 1.0 }, { 0.521, 1.8 }, { 0.729, 2.32 },
        };

        /// <summary>The number of LOOK.curve's points, and each point's distance (screen heights) and rate.</summary>
        public static int CurveOldPoints => CurveOld.GetLength(0);

        public static double CurveOldDistance(int i) => CurveOld[i, 0];

        public static double CurveOldRate(int i) => CurveOld[i, 1];

        /// <summary>
        /// player.gd look_travel(): LOOK.curve summed up from 0 to `d` (screen heights from where the finger went down, any way):
        /// the drag at the full rate that turns the view as far.
        /// </summary>
        public static double TravelOld(double d) => Sum(CurveOld, d);

        /// <summary>
        /// player.gd _stroke_rate(): the rate (a share of the full one) of a move that takes the finger from `d0` to `d1` (screen
        /// heights) from where it went down: exact for any size of move.
        /// </summary>
        public static double RateOld(double d0, double d1)
        {
            if (Math.Abs(d1 - d0) < 1e-5)
                return (TravelOld(d0 + 0.001) - TravelOld(Math.Max(d0 - 0.001, 0.0))) / (0.001 + Math.Min(d0, 0.001));
            return (TravelOld(d1) - TravelOld(d0)) / (d1 - d0);
        }
    }

    /// <summary>One finger's stroke over the glass: where it is, from where it went down (screen heights, y down).</summary>
    public struct LookStroke
    {
        double x, y;
        bool even;

        /// <summary>What a whole screen height up turns once the finger is off its still first bit, as a share of the full rate.</summary>
        public double UpRate => even || Feel.OldLook ? LookTurn.EVEN_PITCH : LookTurn.UP;

        /// <summary>The finger goes down here. `plain`: this stroke turns at the full rate all along (a test's even turn).</summary>
        public void Begin(bool plain)
        {
            x = 0.0;
            y = 0.0;
            even = plain;
        }

        /// <summary>
        /// The finger moves by (moveX, moveY), screen heights, y down: how far that turns the view to the side it went and down, in
        /// screen heights of drag at the full rate (LookTurn).
        /// </summary>
        public void Move(double moveX, double moveY, out double side, out double down)
        {
            double fromX = x, fromY = y;
            if (even)
            {
                side = moveX;
                down = moveY * LookTurn.EVEN_PITCH;
                return;
            }
            if (Feel.OldLook)
            {
                // (in floats, as player.gd's Vector2 sums the stroke: across a step of its curve the last digit shows)
                x = (float)(fromX + (float)moveX);
                y = (float)(fromY + (float)moveY);
                double rate = LookTurn.RateOld((float)Math.Sqrt(fromX * fromX + fromY * fromY), (float)Math.Sqrt(x * x + y * y));
                side = moveX * rate;
                down = moveY * LookTurn.EVEN_PITCH * rate;
                return;
            }
            x += moveX;
            y += moveY;
            side = LookTurn.Side(x) - LookTurn.Side(fromX);
            down = LookTurn.Height(y) - LookTurn.Height(fromY);
        }
    }
}
