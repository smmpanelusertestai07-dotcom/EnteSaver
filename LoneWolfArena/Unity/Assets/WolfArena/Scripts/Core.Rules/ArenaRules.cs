// Foundation lane: Assets/WolfArena/Scripts/Core.Rules/ArenaRules.cs, assembly WolfArena.Core.Rules (engine-free).
// Ported from the Godot game at the pin 19eeff1: the functions of scripts/arena.gd (its last commit there: 86556a7)
// that need no scene (match_over_after, last_round, final_from, death_cause, zone_final_for, in_zone, the zone
// warning and damage of _update_zone) and the sums dummy_spot() does around its rays and its navigation, with two
// numbers of scripts/fighter.gd (CATCH-UP guns, below). Goldens/Rules/arena_rules.json (Goldens/Rules/make_rules.gd:
// the game's own code run by Godot 4.7.2) holds what Godot answers for each of them, at every boundary and at the
// edges (NaN, the infinities, -0.0, the int64 ends, obstacles' edges exactly on a spot): ArenaRulesGoldenTests checks
// each row, ArenaRulesTests holds tests/match_unit_check.gd's checks of match_over_after and final_from (_round_cap,
// _final_numbers) and tests/run_tests.gd's of death_cause (_test_release_fixes).
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using WolfArena.Core;

namespace WolfArena.Core.Rules
{
    /// What an arena (the 1 vs 1, and DUO / SQUAD's team arena, which extends it) works out without its scene, so the
    /// arena lane's Arena, both phones of an online match and the tests share one copy:
    ///  - the MATCH'S END: first to `goal` round wins, never past MAX_ROUNDS (MatchOverAfter, LastRound);
    ///  - the END-OF-MATCH NUMBERS the other phone sends ("fin": FinalFrom reads and bounds them);
    ///  - why a fighter went OUT (DeathCause: the kill feed's and the out banner's word);
    ///  - the SAFE ZONE's final spot for a round (ZoneFinalFor), who is inside it (InZone), the warning before it
    ///    closes (ZoneWarning) and its damage outside it (ZoneDps);
    ///  - the TRAINING GROUND's target dummy: the spots dummy_spot() tries in front of the player's spawn and the
    ///    points its rays aim at (Dummy*). The rays, the navigation's closest point and the loop that walks the
    ///    spots stay with the arena lane, which owns the physics and the navigation mesh.
    ///
    /// Godot's types: a GDScript float is a double here and an int a long, whose sums wrap around at the int64 ends
    /// as Godot's do; Vector3 is GVec3, Vector2 GVec2 and Rect2 GRect2 (float32 components and Godot's float32 maths:
    /// a double narrows to float32 where Godot narrows it).
    public static class ArenaRules
    {
        // --- constants -------------------------------------------------------------------------------------------

        /// A match never goes past this round, whatever its goal (a custom room's first to 7 is capped too).
        public const long MAX_ROUNDS = 9;
        /// m: the last zone circle stays this far inside the hall's walls (zone_final_for: MapBuilder.HX / HZ less
        /// this and a metre).
        public const double ZONE_EDGE = 4.0;
        /// The TRAINING GROUND's target dummy: how far (m) in front of the player's spawn dummy_spot() tries to put
        /// it, in this order, ...
        public static readonly ReadOnlyCollection<double> DUMMY_DISTS = Array.AsReadOnly(new[] { 10.0, 12.0, 8.0, 14.0 });
        /// ... and turned this many degrees off straight ahead (straight ahead first, then a little to the right, then
        /// to the left): every distance at each side before the next side. arena.gd: "negative is to the right: the
        /// camera looks over the right shoulder, so the player's own figure covers what stands a little to the left".
        public static readonly ReadOnlyCollection<double> DUMMY_SIDES =
            Array.AsReadOnly(new[] { 0.0, -6.0, -10.0, -14.0, -18.0, -22.0, 6.0, 10.0, 14.0, 18.0, 22.0 });

        /// fighter.gd's MAX_HP and EYE_HEIGHT, which final_from and dummy_spot read (Fighter.MAX_HP,
        /// Fighter.EYE_HEIGHT). CATCH-UP guns (PLAN 0.2): the guns lane is rewriting fighter.gd; when the pin moves
        /// past that merge, foundation STEP 3a's fighter.gd part ports its pure functions and these two point there
        /// (arena_rules.json's consts rows check them meanwhile; the arena lane's FighterMotion.EYE_HEIGHT is the
        /// same 1.6).
        public const double FIGHTER_MAX_HP = 200.0;
        public const double FIGHTER_EYE_HEIGHT = 1.6;

        // --- the match's end -------------------------------------------------------------------------------------

        /// match_over_after(r, mine, theirs, goal): whether the match ends after round `r` with these wins: either
        /// side has `goal` wins, or `r` reached the last round (the best-of, 2 x goal - 1, capped at MAX_ROUNDS; so
        /// rounds that keep ending in draws still end it). int64 sums as Godot's: 2 x goal - 1 wraps around at the
        /// ends.
        public static bool MatchOverAfter(long r, long mine, long theirs, long goal) =>
            mine >= goal || theirs >= goal || r >= GMath.Mini(unchecked(2 * goal - 1), MAX_ROUNDS);

        /// last_round(): the last round a match of `roundsToWin` can have (the arena's rounds_to_win).
        public static long LastRound(long roundsToWin) => GMath.Mini(unchecked(2 * roundsToWin - 1), MAX_ROUNDS);

        // --- the end-of-match numbers ----------------------------------------------------------------------------

        /// The numbers a "fin" message carries, in its order: the round count (read for its type only), the match's
        /// time, the host's and the guest's HP, the host's and the guest's score, then the sender's own kills,
        /// damage, headshots, shots and hits.
        public const int FINAL_FIELDS = 11;

        /// final_from(data, from_host): the other phone's end-of-match numbers (`data`, as the relay's event gives
        /// them: JSON-shaped values), or null where Godot gives {}: not FINAL_FIELDS numbers (a long or a double,
        /// finite; a bool, a text, a list or a NaN is none), or numbers no match can end with. Each whole number is
        /// the field's double rounded half away from zero (roundi). Everyone's kills (at most 2 x MAX_ROUNDS),
        /// damage (at most 100000), headshots, shots (at most 100000) and hits are bounded (no more hits than
        /// shots, no more headshots than hits); only the host's numbers carry the time (0 to 3600 s), the HP (0 to
        /// MAX_HP) and the scores (0 to MAX_ROUNDS), so a guest's -1 there passes as it is.
        public static FinalNumbers FinalFrom(IReadOnlyList<object> data, bool fromHost)
        {
            if (data == null || data.Count != FINAL_FIELDS)
                return null;
            foreach (object v in data)
            {
                if (!(v is long || v is double) || !double.IsFinite(Float(v)))
                    return null;
            }
            var f = new FinalNumbers(Float(data[1]), N(data, 2), N(data, 3), N(data, 4), N(data, 5), N(data, 6),
                                     N(data, 7), N(data, 8), N(data, 9), N(data, 10));
            bool ok = f.Kills >= 0 && f.Kills <= 2 * MAX_ROUNDS && f.Damage >= 0 && f.Damage <= 100000
                && f.Headshots >= 0 && f.Shots >= 0 && f.Shots <= 100000 && f.Hits >= 0
                && f.Hits <= f.Shots && f.Headshots <= f.Hits;
            if (fromHost)
            {
                const long maxHp = (long)FIGHTER_MAX_HP;    // int(Fighter.MAX_HP): 200
                ok = ok && f.Time >= 0.0 && f.Time <= 3600.0 && f.HostHp >= 0 && f.HostHp <= maxHp
                    && f.GuestHp >= 0 && f.GuestHp <= maxHp && f.HostScore >= 0
                    && f.HostScore <= MAX_ROUNDS && f.GuestScore >= 0 && f.GuestScore <= MAX_ROUNDS;
            }
            return ok ? f : null;
        }

        /// GDScript's float(v) of a long or a double.
        static double Float(object v) => v is long l ? l : (double)v;

        /// final_from's n(i): roundi(float(data[i])).
        static long N(IReadOnlyList<object> data, int i) => GMath.Roundi(Float(data[i]));

        // --- why a fighter went out ------------------------------------------------------------------------------

        /// death_cause(victim, killer): "left", "zone", "fall" or "self" when the victim's last hit says so (its
        /// last_hit_cause), else "self" for its own frag (the killer is the victim), "zone" with no killer, and
        /// "frag" or "gun" by the last hit. A text compares exactly (ordinal: "Zone" is a gun's). Godot's
        /// is_instance_valid(killer) test is the caller's: a killer freed by then counts as none (`noKiller`).
        public static string DeathCause(string lastHitCause, bool killerIsVictim, bool noKiller)
        {
            string c = lastHitCause ?? "";
            if (Is(c, "left") || Is(c, "zone") || Is(c, "fall") || Is(c, "self"))
                return c;
            if (killerIsVictim)
                return "self";
            if (noKiller)
                return "zone";
            return Is(c, "frag") ? "frag" : "gun";
        }

        static bool Is(string a, string b) => string.Equals(a, b, StringComparison.Ordinal);

        // --- the safe zone ---------------------------------------------------------------------------------------

        /// The text zone_final_for(r) draws its seed from online (Cloud.match_seed of it: every phone of the match
        /// the same spot): "zone" and the round.
        public static string ZoneSeedKey(long r) => GStr.Format("zone%d", r);

        /// zone_final_for(r)'s spot, from the seed of its random numbers (`seed`: Cloud.match_seed(ZoneSeedKey(r))
        /// online, the arena's own _rng.randi() offline): up to 16 spots drawn evenly inside the hall less
        /// ZONE_EDGE and a metre (hx, hz: MapBuilder.HX and HZ), the first one a metre clear of every obstacle (the
        /// map's footprints, Rect2s in X / Z) taken; none clear: the map's zone centre on the floor (y 0).
        public static GVec3 ZoneFinalFor(long seed, double hx, double hz, IReadOnlyList<GRect2> obstacles, GVec3 mapZoneCenter)
        {
            var rng = new Pcg32(unchecked((ulong)seed));
            double mx = hx - ZONE_EDGE - 1.0;
            double mz = hz - ZONE_EDGE - 1.0;
            var best = new GVec3(mapZoneCenter.x, 0f, mapZoneCenter.z);
            for (int i = 0; i < 16; i++)
            {
                float x = (float)rng.RandfRange(-mx, mx);
                float z = (float)rng.RandfRange(-mz, mz);
                var p = new GVec3(x, 0f, z);
                bool free = true;
                if (obstacles != null)
                {
                    for (int o = 0; o < obstacles.Count; o++)
                    {
                        if (obstacles[o].Grow(1f).HasPoint(new GVec2(p.x, p.z)))
                        {
                            free = false;
                            break;
                        }
                    }
                }
                if (free)
                    return p;
            }
            return best;
        }

        /// in_zone(p): `p` within `zoneRadius` of the zone's centre on the floor (X / Z; the height does not count),
        /// the edge inside. The difference of each axis narrows to float32 as Godot's Vector2 narrows it.
        public static bool InZone(GVec3 p, GVec3 zoneCenter, double zoneRadius) =>
            new GVec2((float)((double)p.x - zoneCenter.x), (float)((double)p.z - zoneCenter.z)).Length() <= zoneRadius;

        /// _update_zone's warning at `elapsed` s of the fight: in stage 1's last 10 s the whole seconds left, rounded
        /// up ("FLOOD IN 8s" at 12.5 s), else "". An arena that changes stages quietly (`quiet`: the 1 vs 1) says it for
        /// the last QUIET_WARN_S alone and has no line across the middle when stage 2 begins: there WATER RISING stands in
        /// the same place for RISING_S (Godot's 1 vs 1 says nothing; Tools/ported_from/flood_ring.txt). A room without the
        /// zone (its rules' zone() false) shows "" before this. It runs on every physics tick and allocates nothing: the
        /// seconds left are 1 to 10 (a time strictly between 0 and 10 s, rounded up), whose texts are formatted once
        /// (ZoneWarningTexts).
        public static string ZoneWarning(double elapsed, bool quiet)
        {
            double toStart = RoundRules.STAGE1_S - elapsed;
            if (toStart > 0.0)
                return toStart < (quiet ? QUIET_WARN_S : 10.0) ? ZoneWarningTexts[(int)GMath.Ceili(toStart)] : "";
            return quiet && toStart > -RISING_S ? FloodRises : "";
        }

        /// s: how long before stage 2 the 1 vs 1 says it, and how long WATER RISING stands once it has begun.
        public const double QUIET_WARN_S = 5.0, RISING_S = 2.0;

        /// ZoneWarning's texts by the whole seconds left, 1 to 10 (index 0 unused): _update_zone's
        /// warning % ceili(to_start), formatted by GStr.Format as Godot formats it. The words are the flood's
        /// (Tools/ported_from/flood_ring.txt).
        static readonly string[] ZoneWarningTexts = MakeZoneWarningTexts();

        /// The warning's words, the line where stage 2 begins, and the 1 vs 1's words for that.
        public const string FloodIn = "FLOOD IN %ds", FloodComes = "THE FLOOD IS COMING", FloodRises = "WATER RISING";

        static string[] MakeZoneWarningTexts()
        {
            var texts = new string[11];
            texts[0] = "";
            for (int s = 1; s <= 10; s++)
                texts[s] = GStr.Format(FloodIn, (long)s);
            return texts;
        }

        /// _update_zone's damage per second to a fighter `outside` s outside the zone (in a row): 5, from 10 s 10,
        /// from 20 s 20.
        public static double ZoneDps(double outside) => outside < 10.0 ? 5.0 : (outside < 20.0 ? 10.0 : 20.0);

        // --- the TRAINING GROUND's target dummy (dummy_spot) -----------------------------------------------------

        /// m: a spot the navigation's closest point moved farther than this (on the floor) has no room to stand.
        public const double DUMMY_ROOM = 0.35;
        /// m: the floor under a spot must be within this of the spawn's own level (never a ramp or a roof).
        public const double DUMMY_FLOOR = 0.03;
        /// m: the ray for the floor under a spot starts this far above it ...
        public const double DUMMY_RAY_UP = 1.2;
        /// ... and ends this far below it.
        public const double DUMMY_RAY_DOWN = 1.8;
        /// The heights (m over its feet) and the sideways offsets (m, along DummyAcross) of the points the player's
        /// eye must see: the whole figure, not a sliver of it past a crate; heights first, each across the three.
        public static readonly ReadOnlyCollection<double> DUMMY_SIGHT_HEIGHTS =
            Array.AsReadOnly(new[] { 0.25, 0.9, FIGHTER_EYE_HEIGHT, FIGHTER_EYE_HEIGHT + 0.25 });
        public static readonly ReadOnlyCollection<double> DUMMY_SIGHT_ACROSS = Array.AsReadOnly(new[] { -0.4, 0.0, 0.4 });

        /// The player's eye at the spawn `from` (the start of every sight ray).
        public static GVec3 DummyEye(GVec3 from) => from + GVec3.UP * (float)FIGHTER_EYE_HEIGHT;

        /// Straight ahead from the spawn turned `yaw` (map.spawn_a_yaw): -Z turned about the up axis.
        public static GVec3 DummyAhead(double yaw) => GVec3.FORWARD.Rotated(GVec3.UP, (float)yaw);

        /// Across: `ahead` turned a quarter to the left (the dummy's width).
        public static GVec3 DummyAcross(GVec3 ahead) => ahead.Rotated(GVec3.UP, (float)(Math.PI * 0.5));

        /// The spot dummy_spot() wants `dist` m from the spawn `from`, `side` degrees off `ahead` (DUMMY_SIDES,
        /// DUMMY_DISTS).
        public static GVec3 DummyWant(GVec3 from, GVec3 ahead, double side, double dist) =>
            from + ahead.Rotated(GVec3.UP, (float)GMath.DegToRad(side)) * (float)dist;

        /// Whether the navigation's closest point `at` to the spot `want` moved more than DUMMY_ROOM on the floor:
        /// no room to stand there (a crate, a wall); dummy_spot() tries the next spot.
        public static bool DummyNoRoom(GVec3 at, GVec3 want) =>
            new GVec2((float)((double)at.x - want.x), (float)((double)at.z - want.z)).Length() > DUMMY_ROOM;

        /// The start and the end of the ray down for the floor under `at` (the navigation mesh floats above it).
        public static GVec3 DummyRayFrom(GVec3 at) => at + GVec3.UP * (float)DUMMY_RAY_UP;
        public static GVec3 DummyRayTo(GVec3 at) => at + GVec3.DOWN * (float)DUMMY_RAY_DOWN;

        /// Whether the floor the ray found (its y) is off the spawn's level by more than DUMMY_FLOOR (a NaN is not).
        public static bool DummyOffFloor(double floorY, double spawnY) => Math.Abs(floorY - spawnY) > DUMMY_FLOOR;

        /// A point of the figure standing on `feet` that the eye must see: `h` m up (DUMMY_SIGHT_HEIGHTS) and `w` m
        /// along `across` (DUMMY_SIGHT_ACROSS).
        public static GVec3 DummySightPoint(GVec3 feet, GVec3 across, double h, double w) =>
            feet + GVec3.UP * (float)h + across * (float)w;
    }

    /// final_from's numbers (ArenaRules.FinalFrom): what one phone tells the other at the end of a match.
    public sealed class FinalNumbers
    {
        /// The keys of Godot's dictionary, in its order.
        public static readonly ReadOnlyCollection<string> KEYS = Array.AsReadOnly(new[] {
            "time", "host_hp", "guest_hp", "host_score", "guest_score", "kills", "damage", "headshots", "shots", "hits",
        });

        /// s: the match's time (the host's; a guest's says nothing here).
        public double Time { get; }
        /// The host's and the guest's HP at the end, their scores (the host's; a guest's say nothing here).
        public long HostHp { get; }
        public long GuestHp { get; }
        public long HostScore { get; }
        public long GuestScore { get; }
        /// The sender's own kills, damage, headshots, shots and hits.
        public long Kills { get; }
        public long Damage { get; }
        public long Headshots { get; }
        public long Shots { get; }
        public long Hits { get; }

        public FinalNumbers(double time, long hostHp, long guestHp, long hostScore, long guestScore, long kills, long damage,
                            long headshots, long shots, long hits)
        {
            Time = time;
            HostHp = hostHp;
            GuestHp = guestHp;
            HostScore = hostScore;
            GuestScore = guestScore;
            Kills = kills;
            Damage = damage;
            Headshots = headshots;
            Shots = shots;
            Hits = hits;
        }

        /// Godot's dictionary of them (KEYS' order; the time a double, the rest longs).
        public GDict ToDict()
        {
            var d = new GDict(KEYS.Count);
            d["time"] = Time;
            d["host_hp"] = HostHp;
            d["guest_hp"] = GuestHp;
            d["host_score"] = HostScore;
            d["guest_score"] = GuestScore;
            d["kills"] = Kills;
            d["damage"] = Damage;
            d["headshots"] = Headshots;
            d["shots"] = Shots;
            d["hits"] = Hits;
            return d;
        }
    }
}
