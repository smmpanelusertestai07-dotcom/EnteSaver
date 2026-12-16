// The qa lane (STEP 2): scripts/autotest.gd (pin f469903) _run_aim, the engine-free half of the aim-assist checks: their
// tables (where the bot is stood, the thumbs, the slow thumbs, the look strokes), what each check reads from what it
// saw (the drag sweep's zones, the first bullet, the strafing target...), whether it fails, and the AIM lines it logs,
// byte for byte (GDScript's % is GStr.Format). The run itself, the engine's half: AimTour.cs. Engine-free: Unity
// compiles it into WolfArena.Tour.Tests, dotnet into Dotnet/WolfArena.Tour.Tests (AimRulesTests).
//
// The checks (autotest.gd's own words): a frozen bot stands 10-16 m in front of the player;
//  1. start 3 deg off the chest, hold FIRE: the pull must bring the crosshair onto the body;
//  2. a drag from the chest: tiny stays on the body, one of about the head's length (also slanted) stops on the head,
//     a long or huge one goes over it (the head stop is small: a headshot needs the crosshair on the head); a resting
//     thumb's jitter keeps the body; the first bullet follows the drag (through the head's middle);
//  3. the bot strafes: with assist the crosshair stays on target more often than without;
//  4. crosshair_on_target (red crosshair) is true on the body, false 8 deg away;
//  5. red just beside the body (the ray itself misses): a shot fired there hits the body;
//  6. the look response in free air (Player.LOOK) at the default General sensitivity.
// Each failed check adds one to the fails; the run exits 1 if a check failed.
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using WolfArena.Core;

namespace WolfArena.Tour.Tests
{
    public static class AimRules
    {
        // ------------------------------------------------------------------ the setup

        /// <summary>The distances (m) the bot is tried at, in order, and at each the angles (degrees off the player's aim).</summary>
        public static readonly ReadOnlyCollection<double> PLACE_DISTS = Array.AsReadOnly(new[] { 14.0, 12.0, 16.0, 10.0 });

        public static readonly ReadOnlyCollection<double> PLACE_ANGLES = Array.AsReadOnly(new[]
        {
            0.0, 12.0, -12.0, 25.0, -25.0, 40.0, -40.0, 60.0, -60.0, 90.0, -90.0, 180.0,
        });

        /// <summary>The bot settles on the floor this long (s) before the view is judged.</summary>
        public const double PLACE_SETTLE_S = 0.25;

        /// <summary>A place counts when the bot stands within this of the distance tried (the closest nav point moves it).</summary>
        public const double PLACE_SLACK = 3.0;

        /// <summary>
        /// Where the bot is tried (Godot space, from the player): Vector3(0, 0, -1).rotated(Vector3.UP, aim_yaw +
        /// deg_to_rad(angle)) (the angle cut to float32, as Godot's rotated takes it).
        /// </summary>
        public static GVec3 PlaceDir(double aimYaw, double angleDeg) =>
            new GVec3(0f, 0f, -1f).Rotated(GVec3.UP, (float)(aimYaw + GMath.DegToRad(angleDeg)));

        /// <summary>Whether the bot stands at about the distance tried.</summary>
        public static bool AtDistance(double distance, double tried) => Math.Abs(distance - tried) < PLACE_SLACK;

        public static string SetupLine(double distance, bool placed) =>
            GStr.Format("AIM setup: bot at %.1f m in clear view=%s", distance, placed);

        // ------------------------------------------------------------------ 1. the pull

        /// <summary>The aim starts this far (degrees, across) off the chest; the pull is watched this many ticks.</summary>
        public const double PULL_OFF_DEG = 3.0;
        public const int PULL_TICKS = 60;

        /// <summary>The pull must bring the crosshair on within this (s).</summary>
        public const double PULL_WANT_S = 0.6;

        /// <summary>
        /// The pull's time after tick `i` (0..59): the first tick past the first (a tick's state shows from the next tick
        /// on: tick 0 still shows the aim before the offset) the crosshair is on target, i / 60 s; -1 until then.
        /// </summary>
        public static double Acquire(double acquired, int i, bool onTarget) =>
            i > 0 && onTarget && acquired < 0.0 ? i / 60.0 : acquired;

        public static string PullLine(double acquired) => GStr.Format("AIM pull: on target after %.2fs (want < 0.6s)", acquired);

        public static bool PullFails(double acquired) => acquired < 0.0 || acquired > PULL_WANT_S;

        // ------------------------------------------------------------------ 2. the drag sweep

        /// <summary>The sweep's longest run of ticks.</summary>
        public const int SWEEP_TICKS = 400;

        /// <summary>The sweep's step up each tick: at least 2 px, else a 320th of the view's height (px).</summary>
        public static double StepPx(double vh) => GMath.Maxf(2.0, vh / 320.0);

        /// <summary>A tick's zone as the sweep keeps it: player.gd aim_zone ("body", "head"), "-" for none.</summary>
        public static string Zone(string aimZone) => string.IsNullOrEmpty(aimZone) ? "-" : aimZone;

        /// <summary>The sweep ends once past 8 ticks, the head seen and the last 8 ticks on nothing (over the head).</summary>
        public static bool SweepDone(IReadOnlyList<string> zones)
        {
            if (zones.Count <= 8 || IndexOf(zones, "head") < 0)
                return false;
            return Count(zones, zones.Count - 8, zones.Count, "-") == 8;
        }

        /// <summary>What a drag sweep from the chest saw (in the order of its ticks).</summary>
        public sealed class Sweep
        {
            /// <summary>The first and the last tick on the head (-1: never), and the run between them.</summary>
            public int FirstHead, LastHead, HeadRun;

            /// <summary>It ended over the head (on nothing), after the head.</summary>
            public bool Over;

            /// <summary>The body first (every tick before the head, at least one), then the head only, unbroken.</summary>
            public bool Clean;

            /// <summary>The share of the view's height the drag spent on the head, and on the body before it.</summary>
            public double HeadShare, BodyShare;
        }

        /// <summary>The sweep's reading: its zones, `stepPx` px a tick, on a view `vh` px high.</summary>
        public static Sweep Analyse(IReadOnlyList<string> zones, double stepPx, double vh)
        {
            var s = new Sweep
            {
                FirstHead = IndexOf(zones, "head"),
                LastHead = LastIndexOf(zones, "head"),
            };
            s.HeadRun = s.FirstHead >= 0 ? s.LastHead - s.FirstHead + 1 : 0;
            s.Over = s.FirstHead >= 0 && zones[zones.Count - 1] == "-";
            s.Clean = s.FirstHead > 0 && Count(zones, 0, s.FirstHead, "body") == s.FirstHead
                && Count(zones, s.FirstHead, s.LastHead + 1, "head") == s.HeadRun;
            s.HeadShare = s.HeadRun * stepPx / vh;
            s.BodyShare = Math.Max(s.FirstHead, 0) * stepPx / vh;
            return s;
        }

        public static string SweepLine(Sweep s) =>
            GStr.Format("AIM drag sweep: body for %.1f%% of the screen, head for %.1f%%, then over the head=%s (want >=5, 15-20, true)",
                s.BodyShare * 100.0, s.HeadShare * 100.0, s.Over);

        /// <summary>The body for a while (5 % of the screen at least: a small drag does not take the head), then the head
        /// band (a stop you can find, not a lock: 15-20 % of the screen), then over the head.</summary>
        public static bool SweepFails(Sweep s) =>
            !s.Clean || s.BodyShare < 0.05 || s.HeadShare < 0.15 || s.HeadShare > 0.2 || !s.Over;

        // ------------------------------------------------------------------ 2b. thumbs while firing

        /// <summary>A thumb's stroke while firing: [name, up, sideways, zone after, drag headshot].</summary>
        public sealed class ThumbCase
        {
            public readonly string Name;

            /// <summary>The stroke's height and width as shares of the view's height (6 moves, one a tick).</summary>
            public readonly double Up, Side;

            /// <summary>The zone it must end on ("" over the head) and whether it takes a drag headshot (null: either).</summary>
            public readonly string Zone;
            public readonly bool? DragHeadshot;

            public ThumbCase(string name, double up, double side, string zone, bool? dragHeadshot)
            {
                Name = name;
                Up = up;
                Side = side;
                Zone = zone;
                DragHeadshot = dragHeadshot;
            }
        }

        /// <summary>
        /// Real thumbs while firing: a resting thumb's jitter, a tiny and a short flick keep the body (no drag headshot:
        /// the head takes the right amount of drag); flicks of the right length (also slanted) take a drag headshot and
        /// then firing holds the body again (no lasting head lock); a long one (too much) and a huge one go over the lip,
        /// miss the head and stay there (nothing pulls them back down).
        /// </summary>
        public static readonly ReadOnlyCollection<ThumbCase> THUMBS = Array.AsReadOnly(new[]
        {
            new ThumbCase("jitter", 0.0, 0.0, "body", false),
            new ThumbCase("tiny", 0.015, 0.0, "body", false),
            new ThumbCase("short", 0.045, 0.0, "body", false),
            new ThumbCase("normal", 0.15, 0.0, "body", true),
            new ThumbCase("slanted", 0.2, 0.1, "body", true),
            new ThumbCase("long", 0.34, 0.0, "", false),
            new ThumbCase("huge", 0.6, 0.0, "", false),
        });

        /// <summary>The jitter's ticks, and the flicks' moves (one a tick) and the wait after them (s).</summary>
        public const int JITTER_TICKS = 60;
        public const int FLICK_MOVES = 6;
        public const double FLICK_SETTLE_S = 0.5;

        /// <summary>The magazine each thumb starts with (the gun made ready: no reload, no cool-down).</summary>
        public const int THUMB_AMMO = 30;

        /// <summary>The jitter's move at tick `i` (px, y down): (1.5, -2) and (-1.5, 2) by turns.</summary>
        public static (double x, double y) Jitter(int i) => i % 2 == 0 ? (1.5, -2.0) : (-1.5, 2.0);

        /// <summary>A flick's move each tick (px, y down) on a view `vh` px high: a sixth of its width and height.</summary>
        public static (double x, double y) Flick(ThumbCase c, double vh) => (c.Side * vh / 6.0, -c.Up * vh / 6.0);

        /// <summary>A thumb's result: "&lt;name&gt;=&lt;zone or over&gt;[ after drag headshots]".</summary>
        public static string ThumbResult(string name, string zone, bool dragHit) =>
            GStr.Format("%s=%s%s", name, string.IsNullOrEmpty(zone) ? "over" : zone, dragHit ? " after drag headshots" : "");

        public static bool ThumbFails(ThumbCase c, string zone, bool dragHit) =>
            (zone ?? "") != c.Zone || (c.DragHeadshot != null && dragHit != c.DragHeadshot.Value);

        public static string ThumbsLine(IEnumerable<string> got) =>
            GStr.Format("AIM thumbs: %s (want jitter, tiny, short = body; normal, slanted = body after drag headshots; long, huge = over)",
                string.Join(", ", got));

        // ------------------------------------------------------------------ 2b2. slow and uneven thumbs

        /// <summary>A slow drag while firing: [name, share of the view's height (up positive), ticks (0: stepped), zone after].</summary>
        public sealed class SlowCase
        {
            public readonly string Name;
            public readonly double Share;
            public readonly int Ticks;
            public readonly string Zone;

            public SlowCase(string name, double share, int ticks, string zone)
            {
                Name = name;
                Share = share;
                Ticks = ticks;
                Zone = zone;
            }
        }

        /// <summary>
        /// Slow and uneven thumbs while firing (a careful drag; a touch screen that reports a slow finger in whole pixels
        /// or in steps): every bit of height adds up, so the top of the body is held all the same (too slow for a drag
        /// headshot: no lasting head lock); and a slow drag DOWN from the chest stays down (firing holds the height the
        /// drag left, not the chest). The height is the hold's: the crosshair less the gun's climb it lets show.
        /// </summary>
        public static readonly ReadOnlyCollection<SlowCase> SLOW = Array.AsReadOnly(new[]
        {
            new SlowCase("slow 2 s", 0.06, 120, "body"),
            new SlowCase("stepped", 0.06, 0, "body"),
            new SlowCase("down", -0.03, 60, "body"),
        });

        /// <summary>One step of a slow drag: a move of `Px` px (y down; 0: no move this step), then `Ticks` physics ticks.</summary>
        public readonly struct SlowStep
        {
            public readonly double Px;
            public readonly int Ticks;

            public SlowStep(double px, int ticks)
            {
                Px = px;
                Ticks = ticks;
            }
        }

        /// <summary>
        /// A slow drag's steps on a view `vh` px high: stepped (Ticks 0), 5 px every 5 ticks; else whole pixels as they add
        /// up over its ticks (a tick without a whole pixel moves nothing). Up is a negative drag.
        /// </summary>
        public static List<SlowStep> SlowSteps(SlowCase sc, double vh)
        {
            var steps = new List<SlowStep>();
            double total = Math.Abs(sc.Share) * vh;
            double dir = -GMath.Signf(sc.Share);
            if (sc.Ticks == 0)
            {
                double done = 0.0;
                while (done < total)
                {
                    steps.Add(new SlowStep(dir * 5.0, 5));
                    done += 5.0;
                }
                return steps;
            }
            double acc = 0.0;
            for (int i = 0; i < sc.Ticks; i++)
            {
                acc += total / sc.Ticks;
                double whole = Math.Floor(acc);
                if (whole >= 1.0)
                {
                    steps.Add(new SlowStep(dir * whole, 1));
                    acc -= whole;
                }
                else
                {
                    steps.Add(new SlowStep(0.0, 1));
                }
            }
            return steps;
        }

        /// <summary>A slow thumb's result: its zone and the hold's height (0 the chest, 1 the head's centre), and the
        /// crosshair's.</summary>
        public static string SlowResult(string name, string zone, double height, double crosshair) =>
            GStr.Format("%s=%s at %.1f (the crosshair %.1f)", name, string.IsNullOrEmpty(zone) ? "over" : zone, height, crosshair);

        /// <summary>The zone must be the case's; a drag down must stay below the chest, the others at 0.2 or over.</summary>
        public static bool SlowFails(SlowCase sc, string zone, double height) =>
            (zone ?? "") != sc.Zone || (sc.Name == "down" && height > 0.0) || (sc.Name != "down" && height < 0.2);

        public static string SlowLine(IEnumerable<string> slow) =>
            GStr.Format("AIM slow thumbs: %s (want slow 2 s, stepped = body at 0.2 or over; down = body, below 0: 0 the chest, 1 the head)",
                string.Join(", ", slow));

        // ------------------------------------------------------------------ 2c. the first bullet

        /// <summary>The two trials: a flick that began with the press, and none.</summary>
        public static readonly ReadOnlyCollection<string> FIRST_TRIALS = Array.AsReadOnly(new[] { "drag", "still" });

        /// <summary>The flick: 4 moves of 3.6 % of the view's height up, one a tick (14.4 %: the AR's head's middle).</summary>
        public const int FIRST_FLICK_MOVES = 4;
        public const double FIRST_FLICK_SHARE = 0.036;

        /// <summary>The first shot is waited for at most this many ticks; the magazine each trial starts with.</summary>
        public const int FIRST_SHOT_TICKS = 30;
        public const int FIRST_AMMO = 20;

        /// <summary>Where the first bullet went: "head", "body", "miss" (a shot, no hit) or "no shot".</summary>
        public static string FirstOutcome(ShotCount before, ShotCount after) =>
            after.Headshots > before.Headshots ? "head"
                : (after.Hits > before.Hits ? "body" : (after.Shots > before.Shots ? "miss" : "no shot"));

        /// <summary>Where the first hit landed: its part and its height off the head's centre (m).</summary>
        public static string Landed(bool headHit, double dy) =>
            GStr.Format("%s %+.2f m from the head centre", headHit ? "head" : "body", dy);

        public static string LandedLine(string trial, string landed) => GStr.Format("AIM first bullet (%s) landed: %s", trial, landed);

        /// <summary>
        /// How far the drag's shot passes beside the head's centre (m, across: an aiming stance holds the head off to one
        /// side of the chest): the ray (origin `o`, direction `dv`) at its closest to the head's centre `hc`, measured along
        /// dv x UP. Godot's Vector3 maths (float32: GVec3), Godot space.
        /// </summary>
        public static double SideOff(GVec3 o, GVec3 dv, GVec3 hc) =>
            Math.Abs((o + dv * (hc - o).Dot(dv) - hc).Dot(dv.Cross(GVec3.UP).Normalized()));

        /// <summary>The side offset before the drag's first shot measured it.</summary>
        public const double SIDE_OFF_NONE = 1.0;

        public static string FirstLine(string drag, string still, double sideOff) =>
            GStr.Format("AIM first bullet: with a drag=%s, no drag=%s (want head, body); the drag's shot passes %.3f m beside the head centre (want < 0.07)",
                drag, still, sideOff);

        public static bool FirstFails(string drag, string still, double sideOff) => drag != "head" || still != "body" || sideOff >= 0.07;

        // ------------------------------------------------------------------ 3. tracking a strafing target

        /// <summary>The strafe's ticks: the bot swings across the camera's view, 1.2 m each way.</summary>
        public const int TRACK_TICKS = 90;
        public const float STRAFE_M = 1.2f;

        /// <summary>The strafe's sine at tick `i` (sin(i / 60 * 5)).</summary>
        public static double Strafe(int i) => Math.Sin(i / 60.0 * 5.0);

        public static string TrackingLine(double withAssist, double without) =>
            GStr.Format("AIM tracking: on-target %.0f%% with assist vs %.0f%% without (want more with)", withAssist * 100.0, without * 100.0);

        public static bool TrackingFails(double withAssist, double without) => withAssist <= without;

        // ------------------------------------------------------------------ 4. the red crosshair

        /// <summary>The red crosshair is checked again this far (degrees, across) off the body.</summary>
        public const double RED_OFF_DEG = 8.0;

        public static string RedLine(bool onBody, bool away) => GStr.Format("AIM red crosshair: on body=%s, 8 deg away=%s", onBody, away);

        public static bool RedFails(bool onBody, bool away) => !onBody || away;

        // ------------------------------------------------------------------ 5. red just beside the body

        /// <summary>The offsets (degrees, across) tried until the crosshair is red while its ray misses the body.</summary>
        public static readonly ReadOnlyCollection<double> BESIDE_OFFS = Array.AsReadOnly(new[] { 1.5, 2.0, 2.5, 3.0, 3.5 });

        public const string BESIDE_NONE = "not found";

        public static string BesideResult(double off, bool hit) => GStr.Format("%.1f deg off: %s", off, hit ? "body hit" : "missed");

        public static string BesideLine(string beside) => GStr.Format("AIM red beside the body: %s (want a body hit)", beside);

        public static bool BesideFails(string beside) => !(beside ?? "").EndsWith("body hit", StringComparison.Ordinal);

        // ------------------------------------------------------------------ 6. the look response

        /// <summary>
        /// One stroke of each length (px of a 720 px high view) from where the finger goes down, at the default General
        /// sensitivity, and the turn (degrees) it must give: the reference turned 2.0, 3.9, 13.4, 36, 63, 131 and 218
        /// degrees for these strokes whatever their speed: a slow first stretch, the full rate, then faster and faster.
        /// </summary>
        public static readonly ReadOnlyCollection<(double px, double deg)> LOOK_WANTS = Array.AsReadOnly(new[]
        {
            (30.0, 2.0), (60.0, 3.9), (100.0, 13.9), (200.0, 38.9), (300.0, 66.0), (450.0, 131.4), (600.0, 216.1),
        });

        /// <summary>A finger's worth of small moves (px, across) for a stroke of `px` (of 720) on a view `vh` px high: 7
        /// (of 720) at most each.</summary>
        public static List<double> LookMoves(double px, double vh)
        {
            var moves = new List<double>();
            double left = px * vh / 720.0;
            while (left > 0.0)
            {
                double step = Math.Min(left, 7.0 * vh / 720.0);
                moves.Add(step);
                left -= step;
            }
            return moves;
        }

        /// <summary>The out and back stroke: one big move out (100 of 720), then 20 small ones back (5 of 720 each): the
        /// view turns back where it was. And one move up at the full rate (100 of 720).</summary>
        public const double OUT_PX = 100.0;
        public const double BACK_PX = 5.0;
        public const int BACK_MOVES = 20;
        public const double UP_PX = 100.0;

        /// <summary>The turn (degrees, unsigned) from yaw `from` to yaw `to` (radians), wrapped to half a turn.</summary>
        public static double TurnDeg(double from, double to) => Math.Abs(GMath.RadToDeg(GMath.Wrapf(to - from, -Math.PI, Math.PI)));

        /// <summary>The signed turn (degrees) from `from` to `to` (radians), wrapped to half a turn.</summary>
        public static double SignedTurnDeg(double from, double to) => GMath.RadToDeg(GMath.Wrapf(to - from, -Math.PI, Math.PI));

        public static string LookItem(double px, double turned) => GStr.Format("%d px=%.1f", (long)px, turned);

        /// <summary>A stroke's turn is off by more than 3 % of what it must be (0.3 degrees at least).</summary>
        public static bool LookMiss(double turned, double want) => Math.Abs(turned - want) > Math.Max(0.3, want * 0.03);

        public static string LookLine(IEnumerable<string> look, double back, double up) =>
            GStr.Format("AIM look response: %s deg; out and back 100 px ends %.2f deg off; 100 px up at the full rate = %.1f deg (want 2.0, 3.9, 13.9, 38.9, 66.0, 131.4, 216.1 within 3%%; 0; about 18)",
                string.Join(", ", look), Math.Abs(back), up);

        public static bool LookFails(bool lookOk, double back, double up) => !lookOk || Math.Abs(back) > 0.05 || Math.Abs(up - 18.0) > 1.0;

        // ------------------------------------------------------------------ the result

        public static string ResultLine(int fails) => GStr.Format("AIM RESULT fails=%d", (long)fails);

        /// <summary>The run's exit code: 1 if a check failed, else 0.</summary>
        public static int ExitCode(int fails) => fails > 0 ? 1 : 0;

        // ------------------------------------------------------------------ PackedStringArray's find / rfind / count

        static int IndexOf(IReadOnlyList<string> list, string what)
        {
            for (int i = 0; i < list.Count; i++)
                if (string.Equals(list[i], what, StringComparison.Ordinal))
                    return i;
            return -1;
        }

        static int LastIndexOf(IReadOnlyList<string> list, string what)
        {
            for (int i = list.Count - 1; i >= 0; i--)
                if (string.Equals(list[i], what, StringComparison.Ordinal))
                    return i;
            return -1;
        }

        // slice(from, to).count(what)
        static int Count(IReadOnlyList<string> list, int from, int to, string what)
        {
            int n = 0;
            for (int i = Math.Max(from, 0); i < Math.Min(to, list.Count); i++)
                if (string.Equals(list[i], what, StringComparison.Ordinal))
                    n++;
            return n;
        }
    }
}
