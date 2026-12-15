// Combat lane: scripts/player.gd's aim assist and drag headshot on main (041233d; the file's last commit 0e16f73),
// engine-free: ASSIST, DRAG_HEAD_*, HEAD_AFTER_F, DRAG_SHOT_*, HOLD_F_MIN, MAGNET_KEEP, assist_allowed(), and the maths of
// _slowed_pitch() (the drag regions on a target's column), _column_yaw() and _climb_top(). What needs the scene (the
// target, its zones, the camera, the pull, the magnet) is the player's: Scripts/Game/Fighters/Player.Assist.cs. Tests:
// Tests/Core.Rules/Combat/AimAssistTests.cs.
using System;
using WolfArena.Core;

namespace WolfArena.Core.Rules.Combat
{
    /// <summary>
    /// player.gd ASSIST: "the crosshair slows down and sticks to an enemy it is over and follows them when they strafe;
    /// firing pulls it sideways onto the body and holds it on the BODY against the recoil ...: on the chest after a plain
    /// press, and once the thumb has dragged, at the height the drag left it. Headshots come from a drag: an upward drag
    /// from the body meets the head as a stop that takes a fixed share of the screen in thumb travel at any distance
    /// (head_drag), with a lip over it (lip_drag) ...; only a very long drag goes over it. A quick upward drag (a flick)
    /// toward a body's head arms a DRAG HEADSHOT (DRAG_HEAD_*): ONE shot per flick ... goes to the head (a shotgun's
    /// centre pellets). Firing then holds the body again (HEAD_AFTER_F)." Angles in radians unless named _DEG.
    /// </summary>
    public static class AimAssist
    {
        public const double STRENGTH = 0.9;             // overall assist; each gun scales it by its "assist" factor
        public const double RANGE_HIP = 30.0;           // metres, hip fire / red dot
        public const double RANGE_SCOPE = 80.0;         // metres, sniper scope
        public const double CONE_DEG = 9.0;             // acquisition cone half-angle at 10 m (wider up close)
        public const double CONE_SCOPE_DEG = 2.5;
        public const double BUBBLE_DEG = 1.2;           // angular margin around the body that still counts as "on target"
        public const double TRACK_DEG = 3.0;            // tracking keeps following while the crosshair is this close to the body
        public const double FRICTION = 0.4;             // look sensitivity multiplier on the body (lower = stickier)
        public const double HEAD_BAND = FighterRules.HEAD_RADIUS;   // m around the head centre that counts as the head
        public const double NECK_DRAG = 0.075;          // screen heights of drag from the chest up to the head band
        public const double HEAD_DRAG = 0.18;           // screen heights of drag the head band takes up: the head "stop"
        public const double LIP = 0.3;                  // m over the head band that still slows a drag
        public const double LIP_DRAG = 0.06;            // ... and the lip's share; a longer drag goes over the head
        public const double DRAG_DEAD = 0.006;          // screen heights the thumb must travel before it counts as a drag
        public const double DRAG_SIDE = 0.35;           // sideways share an upward drag on the target keeps (the body lock)
        public const double TRACK = 1.0;                // share of the target's angular motion the aim follows on target
        public const double PULL_RATE = 20.0;           // 1/s exponential pull toward the aim point while firing
        public const double PULL_MAX_DEG = 160.0;       // deg/s cap of that pull
        public const double ON_TARGET_SPREAD = PlayerRecoil.ON_TARGET_SPREAD;
        public const double RECOIL_SHOW = PlayerRecoil.RECOIL_SHOW;

        public const double DRAG_HEAD_SPEED = 0.3;      // screen heights per second of upward thumb movement
        public const double DRAG_HEAD_MIN = 0.06;       // screen heights (x the gun's assist) of upward travel one movement needs
        public const double DRAG_HEAD_WINDOW = 0.15;    // s it stays armed after the last upward movement
        public const double DRAG_HEAD_REACH = 0.06;     // m under the head band a shot is still taken up to the head
        public const double DRAG_HEAD_SPREAD = 0.2;     // share of the spread a drag headshot keeps
        public const double DRAG_HEAD_PELLETS = 0.375;  // share of a shotgun's pellets that go to the head (3 of 8)
        public const double HEAD_AFTER_F = 0.6;         // where firing holds once the drag headshot is over (0 chest, 1 head band's bottom)
        public const double DRAG_SHOT_WINDOW = 0.15;    // s the first shot may wait for a drag that starts with the press
        public const double DRAG_SHOT_START = 0.04;     // no drag by then (or the drag paused): it fires
        public const double HOLD_F_MIN = -3.0;          // the lowest height firing holds on a body: the feet
        public const double MAGNET_KEEP = 0.1;          // m off the torso's line a shot on the red crosshair may stay

        /// <summary>
        /// assist_allowed(precision, aiming): the Aim precision setting: 0 assisted (always), 1 manual while aiming down
        /// a sight (assisted from the hip), 2 fully manual.
        /// </summary>
        public static bool Allowed(long precision, bool aiming) => precision <= 0 || (precision == 1 && !aiming);

        /// <summary>
        /// _column_yaw(p): the aim yaw of the target's column at pitch `p`: the chest's (`colYaw`) up to the chest
        /// (`chestP`), turning to the head's (`headYaw`) over the neck (to `headLo`, the head band's bottom).
        /// </summary>
        public static double ColumnYaw(double p, double chestP, double headLo, double colYaw, double headYaw)
        {
            double t = GMath.Clampf((p - chestP) / GMath.Maxf(headLo - chestP, 1e-4), 0.0, 1.0);
            return colYaw + GMath.Wrapf(headYaw - colYaw, -Math.PI, Math.PI) * t;
        }

        /// <summary>
        /// _slowed_pitch(p, dy, per_screen): moves the pitch `p` by `dy` (radians, + = up) through the target's regions.
        /// `perScreen` is the raw pitch one screen height of drag gives, `k` the assist's strength (clamped to 0..1);
        /// each region takes its share of the screen in drag whatever the distance (scaled by k): the neck from where the
        /// crosshair rests (`chestP` + `restLift`, under `headLo`) to the head band (`headLo`..`headHi`), the head band
        /// (the stop), the lip over it (to `lipHi`). The body below has the plain friction and free air is above the lip.
        /// Exact for any event size: one big touch event can't skip the head.
        /// </summary>
        public static double SlowedPitch(double p, double dy, double perScreen, double k, double chestP, double restLift,
            double headLo, double headHi, double lipHi)
        {
            k = GMath.Clampf(k, 0.0, 1.0);
            if (k <= 0.0)
                return p + dy;
            double fBody = GMath.Lerp(1.0, FRICTION, k);
            double e0 = GMath.Minf(chestP + restLift, headLo - 1e-4), e1 = headLo, e2 = headHi, e3 = lipHi;
            double f0 = fBody, f4 = 1.0;
            double f1 = GMath.Clampf((e1 - e0) / GMath.Maxf(NECK_DRAG * k * perScreen, 1e-6), 0.02, fBody);
            double f2 = GMath.Clampf((e2 - e1) / GMath.Maxf(HEAD_DRAG * k * perScreen, 1e-6), 0.02, fBody);
            double f3 = GMath.Clampf((e3 - e2) / GMath.Maxf(LIP_DRAG * k * perScreen, 1e-6), 0.02, 1.0);
            double left = dy;
            for (int step = 0; step < 6; step++)
            {
                if (Math.Abs(left) < 1e-7)
                    break;
                double probe = p + Math.Sign(left) * 1e-6;
                int region = 0;
                while (region < 4 && probe > Edge(region, e0, e1, e2, e3))
                    region++;
                double fr = region == 0 ? f0 : region == 1 ? f1 : region == 2 ? f2 : region == 3 ? f3 : f4;
                double edge = left > 0.0 ? double.PositiveInfinity : double.NegativeInfinity;
                if (left > 0.0 && region < 4)
                    edge = Edge(region, e0, e1, e2, e3);
                else if (left < 0.0 && region > 0)
                    edge = Edge(region - 1, e0, e1, e2, e3);
                if (double.IsInfinity(edge) || Math.Abs(left * fr) <= Math.Abs(edge - p))
                    return p + left * fr;
                left -= (edge - p) / fr;
                p = edge;
            }
            return p;
        }

        static double Edge(int i, double e0, double e1, double e2, double e3) => i == 0 ? e0 : i == 1 ? e1 : i == 2 ? e2 : e3;

        /// <summary>
        /// _climb_top(): the highest the climb may take a held crosshair over the chest (radians of aim): SHOW_TOP_F of the
        /// way to the head band, and never so high that the gun's spread round it (`spreadRad`, the next shot's, as the
        /// camera sees it: x `spreadScale`) reaches more than SHOW_HEAD of the head band up; 0 when the head band is not
        /// over the chest on screen.
        /// </summary>
        public static double ClimbTop(double chestP, double headLo, double headHi, double spreadRad, double spreadScale)
        {
            double neck = GMath.Maxf(headLo - chestP, 0.0);
            double reach = headLo + PlayerRecoil.SHOW_HEAD * (headHi - headLo) - chestP - spreadRad * spreadScale;
            return GMath.Clampf(reach, 0.0, PlayerRecoil.SHOW_TOP_F * neck);
        }
    }
}
