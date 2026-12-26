// Foundation lane: Assets/WolfArena/Scripts/Core.Rules/BotRules.cs, assembly WolfArena.Core.Rules (engine-free).
// Ported from the Godot game at the pin 19eeff1: the decision maths of scripts/bot.gd (its last commit there: 3508844):
// its constants and levels (DIFF, configure's clamp), the distance it keeps with each gun class (_range_band), how
// it turns its aim (_face_point) and when and where it heads into the safe zone (_zone_pressure). Goldens/Rules/
// bot_rules.json (Goldens/Rules/make_rules.gd: a real Bot of the game run by Godot 4.7.2, its arena a stand-in) holds
// what Godot answers for each of them, at the boundaries and at the edges (NaN, the infinities, -0.0, aims far past
// +-PI, zones of radius 0 and below): BotRulesGoldenTests checks each row, BotRulesTests holds tests/
// match_unit_check.gd's checks of the levels (_bot_levels).
//
// The rest of bot.gd (perception, the state machine, moving along the navigation path, the sidestep around a snag,
// the aim error and the bursts, cover, the kit) is the arena lane's Bot, on the physics, the navigation mesh and the
// Fighter it extends: _zone_clamp_move and _set_move_world turn by a Basis (the arena lane's), _choose_arm reads the
// weapons' kit (CATCH-UP guns: after the guns lane's merge).
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using WolfArena.Core;

namespace WolfArena.Core.Rules
{
    /// The bot's numbers and the sums its decisions rest on, kept as pure functions so both the arena lane's Bot
    /// and the tests use one copy. Godot's types: a GDScript float is a double here and an int a long; Vector3 is
    /// GVec3 and Vector2 GVec2 (float32 components and Godot's float32 maths: a double narrows to float32 where
    /// Godot narrows it); the bot's RandomNumberGenerator (fighter.gd's rng) is a Pcg32.
    public static class BotRules
    {
        /// The bot's states (bot.gd's enum S): looking around, fighting the target in sight, going where it was last
        /// seen, going to cover to heal, healing.
        public enum S
        {
            SEARCH,
            ENGAGE,
            CHASE,
            COVER,
            HEAL,
        }

        /// s: how long a bot walks its sidestep when it gets stuck on cover (_start_detour).
        public const double DETOUR_S = 0.8;
        /// s without getting closer to the zone's centre before the bot tries another way in (ZonePressure).
        public const double ZONE_REROUTE_S = 2.5;

        /// The levels EASY, NORMAL, HARD (configure's `diff`: 0, 1, 2). NORMAL is for a casual player on a phone (one
        /// lost 0-5 in 2.5 minutes to its earlier, sharper numbers): it sits nearer EASY than HARD in reaction and
        /// aim. Every number keeps EASY &lt;= NORMAL &lt;= HARD in strength (tests/match_unit_check.gd). Head is the share
        /// of bursts aimed at the head: with the head's hit zone the size of the head, NORMAL's 0.3 and HARD's 0.45
        /// put about 6 % and 16 % of their hits on the head (tests/head_share_check.gd).
        public static readonly ReadOnlyCollection<BotLevel> DIFF = Array.AsReadOnly(new[] {
            new BotLevel(1.0, 11.0, 0.06, 2, 4, 1.0, 150.0, 0.55, 0.2, 0.0, 30.0, 5.0, 0.0, 0.0),
            new BotLevel(0.68, 7.6, 0.3, 3, 6, 0.6, 185.0, 0.65, 0.3, 0.08, 38.0, 6.0, 0.06, 0.2),
            new BotLevel(0.24, 5.0, 0.45, 6, 12, 0.28, 380.0, 1.0, 0.75, 0.35, 60.0, 9.0, 0.25, 0.6),
        });

        /// [Unity only] The bot a new player meets before EASY (BotLadder): slower to answer, wider, two or three shots at
        /// a time, never at the head; it turns and slides slowly, hears less and neither walls itself in nor throws. Its
        /// difficulty stays EASY's (0): it is no fourth level, no setting names it and the results say EASY. A hand that
        /// answers after a second and puts one bullet in five on the body wins about four rounds of five against it with
        /// an assault rifle at 8 m (two of three against EASY).
        public static readonly BotLevel FIRST =
            new BotLevel(1.15, 11.5, 0.0, 2, 3, 1.05, 110.0, 0.35, 0.0, 0.0, 24.0, 5.0, 0.0, 0.0);

        /// m: the zone keeps closing, so the bot stays this far inside the edge of where it will be ZONE_AHEAD_S from
        /// now (Arena.zone_at). The circles of stage 2 are nested, so a spot inside that one stays inside the zone
        /// meanwhile; the bot starts heading in that long before the closing begins.
        public const double ZONE_MARGIN = 2.5;
        /// m: EASY / NORMAL: how far over the chest point a chest-aimed shot may stray (under the head box).
        public const double HEAD_CLEAR_M = 0.12;
        /// s: how far ahead the bot looks at the zone (ZonePressure's centre and radius are zone_at(elapsed + this)).
        public const double ZONE_AHEAD_S = 8.0;
        /// m: where the zone is going is this small: the bot walks straight to its centre and stands there ...
        public const double ZONE_HOLD_R = 3.0;
        /// m: ... and walks the last this many metres straight (the navigation path ends 0.9 m short).
        public const double ZONE_STEP_M = 1.5;
        /// m: the sidearm (_choose_arm): drawn when the gun's magazine runs empty with the enemy in sight this close,
        /// instead of a reload in the open; put away for the gun past SIDEARM_KEEP_M.
        public const double SIDEARM_DRAW_M = 8.0;
        public const double SIDEARM_KEEP_M = 12.0;
        /// DUO / SQUAD: every RETARGET_S s the bot turns to the UP enemy it sees nearest, else the one that hit it in
        /// the last 3 s, else the nearest one left (a knocked enemy only when no UP one is in sight). With nobody in
        /// sight it revives a knocked teammate nearby (REVIVE_QUIET_S s of quiet, within REVIVE_SEEK_M m) and keeps
        /// near a human teammate (FOLLOW_M m), never while the zone presses.
        public const double RETARGET_S = 0.5;
        /// So long out of its sight (s) an enemy is before a bot that lay or crouched for him gets up again (the game's own). Under a
        /// second: a sound it hears counts as "seen a second ago".
        public const double UP_AGAIN_S = 0.9;
        public const double REVIVE_QUIET_S = 1.5;
        public const double REVIVE_SEEK_M = 15.0;
        public const double FOLLOW_M = 10.0;
        /// The game's own from here on. At the start of a round each bot of a team goes into the hall by a way of its own (MapData.Ways)
        /// for so long (s), or until it knows of somebody; and an enemy whom CROWD of its mates fight already counts CROWD_M m farther
        /// to it, so that a team does not shoot at one and leave the others alone.
        public const double WAY_S = 6.0;
        public const int CROWD = 2;
        public const double CROWD_M = 8.0;
        /// Who helps a knocked PLAYER of its team up: one bot and no other, the one with the shortest way to him, chosen again every HELPER_S s
        /// among those who have seen and felt nobody for HUMAN_QUIET_S s (a shot it only hears does not hold it back). It comes from as far as
        /// HUMAN_SEEK_M m when it gets there in time: its way at HELP_MPS m/s and HELP_LEFT_S s to spare before he has bled out.
        public const double HUMAN_QUIET_S = 0.8, HUMAN_SEEK_M = 25.0, HELPER_S = 0.5, HELP_MPS = 4.5, HELP_LEFT_S = 5.0;
        /// Beside him it first sets up a shield wall toward an enemy it knew of in the last HELP_WALL_S s, as often as its level says (EASY,
        /// NORMAL, HARD; a level that builds no wall in a fight builds none here), and not again for HELP_WALL_REST_S s.
        public const double HELP_WALL_S = 5.0, HELP_WALL_REST_S = 8.0;
        public static readonly ReadOnlyCollection<double> HELP_WALL = Array.AsReadOnly(new[] { 0.3, 0.6, 0.9 });

        /// Whether a bot with `way` m to go helps a player up who bleeds for `bleed` s more and lies `off` m from the centre of the circle,
        /// `radius` m wide, that the zone will be ZONE_AHEAD_S from now (outside of it the zone would drive the bot away again).
        public static bool HelpsInTime(double way, double bleed, double off, double radius) =>
            way <= HUMAN_SEEK_M && way / HELP_MPS + HELP_LEFT_S < bleed && off < radius - Math.Min(ZONE_MARGIN, radius * 0.3);

        // --- the level -------------------------------------------------------------------------------------------

        /// configure(diff, ...)'s difficulty: `diff` held to 0 (EASY) .. 2 (HARD).
        public static long Difficulty(long diff) => GMath.Clampi(diff, 0, 2);

        /// The numbers a bot fights with: FIRST's for the first bot of a new player, whose `diff` is EASY, else the
        /// level's (an own level above EASY is never softened).
        public static BotLevel Level(long diff, bool first) => first && Difficulty(diff) == 0 ? FIRST : Level(diff);

        /// configure's p: the level's numbers for `diff` (held to 0 .. 2).
        public static BotLevel Level(long diff) => DIFF[(int)Difficulty(diff)];

        // --- the distance it keeps ---------------------------------------------------------------------------------

        /// _range_band(): the distances (x: nearest, y: farthest, m) the bot keeps from its target with a gun of
        /// this class (the gun's def "class"; an unknown class keeps a rifle's 9 to 22 m). Classes compare exactly.
        public static GVec2 RangeBand(string gunClass)
        {
            switch (gunClass)
            {
                case "SG":
                    return new GVec2(2.5f, 7f);
                case "SMG":
                    return new GVec2(4f, 12f);
                case "PISTOL":
                    return new GVec2(7f, 18f);
                case "DMR":
                    return new GVec2(12f, 26f);
                case "SNIPER":
                    return new GVec2(16f, 32f);
                case "MELEE":
                    return new GVec2(0.8f, 1.6f);
            }
            return new GVec2(9f, 22f);
        }

        // --- turning the aim -------------------------------------------------------------------------------------

        /// m: a point this close to the eye is faced already (no direction to turn to).
        public const double FACE_NEAR_M = 0.05;
        /// Degrees: within this of the point in yaw and pitch, the bot faces it (it may fire).
        public const double FACE_ON_DEG = 6.0;

        /// _face_point(point, delta, speed_mult) from the eye `eye` (eye_position()): turns the aim (aimYaw,
        /// aimPitch: the fighter's aim_yaw and aim_pitch, radians) toward `point` by at most the level's `turn`
        /// (degrees per second) x `speedMult` x `delta` on each axis, the yaw the short way round; true when the
        /// aim is then within FACE_ON_DEG of it on both axes, or the point is within FACE_NEAR_M of the eye (the
        /// aim left as it was). A point that is not finite: Godot's warning for its direction, which counts as
        /// (0, 0, 0), so the aim turns toward yaw PI (+Z) and pitch 0.
        public static bool FacePoint(GVec3 eye, GVec3 point, double turn, double speedMult, double delta,
                                     ref double aimYaw, ref double aimPitch)
        {
            GVec3 dir = point - eye;
            if (dir.Length() < FACE_NEAR_M)
                return true;
            dir = dir.Normalized();
            double wantYaw = Math.Atan2(-(double)dir.x, -(double)dir.z);
            double wantPitch = Math.Asin(GMath.Clampf(dir.y, -1.0, 1.0));
            double rate = GMath.DegToRad(turn * speedMult) * delta;
            double dy = GMath.Wrapf(wantYaw - aimYaw, -Math.PI, Math.PI);
            aimYaw += GMath.Clampf(dy, -rate, rate);
            aimPitch += GMath.Clampf(wantPitch - aimPitch, -rate, rate);
            double on = GMath.DegToRad(FACE_ON_DEG);
            return Math.Abs(GMath.Wrapf(wantYaw - aimYaw, -Math.PI, Math.PI)) < on && Math.Abs(wantPitch - aimPitch) < on;
        }

        // --- heading into the zone -------------------------------------------------------------------------------

        /// _zone_pressure(delta) of a bot at `position` (its global_position): true while it should head into the
        /// safe zone, keeping `zone.Goal` (a navigation point well inside the circle the zone will be ZONE_AHEAD_S
        /// from now, on the bot's own side of its centre). `center` and `radius` are that circle (the arena's
        /// zone_at(elapsed + ZONE_AHEAD_S)); `closestNavPoint` is the arena's closest_nav_point; `rng` the bot's
        /// own generator (a new goal draws two numbers from it). The caller answers false itself, before this,
        /// while there is no arena or its phase is not the fight (bot.gd's first test).
        ///  - The last seconds (radius &lt;= ZONE_HOLD_R): the zone ends on a spot, so the bot goes and stands on it:
        ///    along the navigation path (around the cover) until it is ZONE_STEP_M away, then straight onto it
        ///    (zone.Hold).
        ///  - Otherwise it heads in while it is farther from the centre than the radius less ZONE_MARGIN (less 30 %
        ///    of a small radius), and forgets its goal once inside.
        ///  - Moving about without getting closer to the centre (a snag the path keeps leading into): after
        ///    ZONE_REROUTE_S it aims for a spot turned around the centre (zone.Turn: 0.4 PI, then the other way
        ///    0.4 PI farther each time, at most PI) so the path takes another way.
        ///  - A new goal every 2 s, when the old one is reached (1.2 m) or after a reroute.
        public static bool ZonePressure(BotZone zone, GVec3 position, double delta, GVec3 center, double radius,
                                        Func<GVec3, GVec3> closestNavPoint, Pcg32 rng)
        {
            double flat = new GVec2((float)((double)position.x - center.x), (float)((double)position.z - center.z)).Length();
            if (radius <= ZONE_HOLD_R)
            {
                bool close = flat < ZONE_STEP_M;
                if (close || flat > radius - GMath.Minf(ZONE_MARGIN, radius * 0.3))
                {
                    zone.Goal = close ? new GVec3(center.x, position.y, center.z) : closestNavPoint(center);
                    zone.Hold = close;
                    return true;
                }
            }
            bool need = flat > radius - GMath.Minf(ZONE_MARGIN, radius * 0.3);
            zone.Hold = false;
            if (!need)
            {
                zone.Goal = GVec3.INF;
                zone.Best = double.PositiveInfinity;
                zone.Turn = 0.0;
                return false;
            }
            if (flat < zone.Best - 0.5)
            {
                zone.Best = flat;
                zone.ProgressT = 0.0;
            }
            else
            {
                zone.ProgressT += delta;
                if (zone.ProgressT > ZONE_REROUTE_S)
                {
                    zone.ProgressT = 0.0;
                    zone.Best = flat;
                    zone.Turn = zone.Turn == 0.0
                        ? 0.4 * Math.PI
                        : -GMath.Signf(zone.Turn) * GMath.Minf(Math.Abs(zone.Turn) + 0.4 * Math.PI, Math.PI);
                    zone.GoalTimer = 0.0;
                }
            }
            zone.GoalTimer -= delta;
            if (zone.Goal == GVec3.INF || zone.GoalTimer <= 0.0 || position.DistanceTo(zone.Goal) < 1.2)
            {
                zone.GoalTimer = 2.0;
                // A spot inside on the bot's own side of the centre (no detours around central cover).
                var away = new GVec3((float)((double)position.x - center.x), 0f, (float)((double)position.z - center.z));
                if (zone.Turn != 0.0)
                    away = away.Rotated(GVec3.UP, (float)zone.Turn);
                double keep = GMath.Clampf(radius * 0.45, 0.5, 8.0);
                GVec3 spot = center + (away.Length() > 0.1 ? away.Normalized() * (float)keep : GVec3.ZERO);
                float jx = (float)rng.RandfRange(-1.0, 1.0);
                float jz = (float)rng.RandfRange(-1.0, 1.0);
                spot += new GVec3(jx, 0f, jz) * (float)GMath.Minf(keep * 0.3, 2.0);
                zone.Goal = closestNavPoint(spot);
            }
            return true;
        }
    }

    /// One level of BotRules.DIFF (a dictionary in bot.gd: KEYS, in its order).
    public sealed class BotLevel
    {
        /// The keys of bot.gd's dictionary, in its order.
        public static readonly ReadOnlyCollection<string> KEYS = Array.AsReadOnly(new[] {
            "reaction", "error", "head", "burst_min", "burst_max", "pause", "turn", "strafe", "shield", "crouch", "hear",
            "sg_range", "jump", "grenade",
        });

        /// s before the bot answers a target it starts to see ("reaction", drawn 0.8 to 1.25 times it).
        public double Reaction { get; }
        /// Degrees: its aim error on a target it has tracked a while, standing ("error"; more while it starts
        /// tracking and on a moving target).
        public double Error { get; }
        /// The share of bursts aimed at the head ("head").
        public double Head { get; }
        /// Shots in a burst: from BurstMin to BurstMax ("burst_min", "burst_max").
        public long BurstMin { get; }
        public long BurstMax { get; }
        /// s between bursts ("pause", drawn 0.7 to 1.4 times it).
        public double Pause { get; }
        /// Degrees per second its aim turns ("turn": FacePoint).
        public double Turn { get; }
        /// How much of its move in a fight is sideways ("strafe").
        public double Strafe { get; }
        /// Its chance to drop a shield wall and heal behind it when low ("shield"; a third of it under fire in the
        /// open).
        public double Shield { get; }
        /// Its chance to crouch or stand up at each turn of its strafe ("crouch"; 1.5 times it to go prone with a
        /// sniper rifle past 18 m).
        public double Crouch { get; }
        /// m: how far it hears a shot of loudness 1 ("hear").
        public double Hear { get; }
        /// m: "sg_range" (bot.gd reads it nowhere at the pin; kept with the levels).
        public double SgRange { get; }
        /// Its chance to jump-strafe at each turn of its strafe ("jump").
        public double Jump { get; }
        /// Its chance to throw a frag where it last saw its target ("grenade").
        public double Grenade { get; }

        public BotLevel(double reaction, double error, double head, long burstMin, long burstMax, double pause, double turn,
                        double strafe, double shield, double crouch, double hear, double sgRange, double jump, double grenade)
        {
            Reaction = reaction;
            Error = error;
            Head = head;
            BurstMin = burstMin;
            BurstMax = burstMax;
            Pause = pause;
            Turn = turn;
            Strafe = strafe;
            Shield = shield;
            Crouch = crouch;
            Hear = hear;
            SgRange = sgRange;
            Jump = jump;
            Grenade = grenade;
        }

        /// p[key] as Godot holds it: a double, or a long for burst_min and burst_max; a key bot.gd's levels do not
        /// have throws.
        public object Get(string key)
        {
            switch (key)
            {
                case "reaction": return Reaction;
                case "error": return Error;
                case "head": return Head;
                case "burst_min": return BurstMin;
                case "burst_max": return BurstMax;
                case "pause": return Pause;
                case "turn": return Turn;
                case "strafe": return Strafe;
                case "shield": return Shield;
                case "crouch": return Crouch;
                case "hear": return Hear;
                case "sg_range": return SgRange;
                case "jump": return Jump;
                case "grenade": return Grenade;
            }
            throw new KeyNotFoundException("a bot level has no key " + (key ?? "null"));
        }

        /// Godot's dictionary of the level (KEYS' order).
        public GDict ToDict()
        {
            var d = new GDict(KEYS.Count);
            foreach (string k in KEYS)
                d[k] = Get(k);
            return d;
        }
    }

    /// A bot's zone state (bot.gd's _zone_* fields), which BotRules.ZonePressure keeps; a new one holds bot.gd's
    /// initial values.
    public sealed class BotZone
    {
        /// _zone_goal: where the bot heads (GVec3.INF: nowhere).
        public GVec3 Goal { get; set; } = GVec3.INF;
        /// _zone_hold: Goal is the zone's last spot, walked to straight.
        public bool Hold { get; set; }
        /// _zone_best: the closest the bot got to the centre (m, on the floor).
        public double Best { get; set; } = double.PositiveInfinity;
        /// _zone_progress_t: s it has not got closer.
        public double ProgressT { get; set; }
        /// _zone_turn: radians its goal is turned around the centre to try another way in.
        public double Turn { get; set; }
        /// _zone_goal_timer: s until it picks a fresh goal (_check_stuck zeroes it: a fresh spot when stuck).
        public double GoalTimer { get; set; }

        /// reset_for_round's part: every field back to its initial value but Hold (bot.gd leaves _zone_hold; the
        /// next ZonePressure sets it).
        public void ResetForRound()
        {
            Goal = GVec3.INF;
            GoalTimer = 0.0;
            Best = double.PositiveInfinity;
            ProgressT = 0.0;
            Turn = 0.0;
        }
    }
}
