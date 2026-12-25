// Foundation lane: Assets/WolfArena/Scripts/Core.Rules/RoundRules.cs, assembly WolfArena.Core.Rules (engine-free).
// Ported from the Godot game at the pin 19eeff1: scripts/round_rules.gd (its last commit there: cffc694).
// Goldens/Rules/round_rules.json (Goldens/Rules/make_rules.gd: the game's own code run by Godot 4.7.2) holds what
// Godot answers for every function here, at every boundary and at the edges (NaN, the infinities, -0.0, float32
// overflow in the zone's centre, the int64 ends): RoundRulesGoldenTests checks each row, RoundRulesTests holds
// tests/round_rules_unit.gd's checks of RoundRules.
using System;
using System.Collections.Generic;
using WolfArena.Core;

namespace WolfArena.Core.Rules
{
    /// The rules of a round that every arena (1 vs 1, DUO, SQUAD) and both phones of an online match work out alike,
    /// kept as pure functions so the unit tests can check them:
    ///  - the TWO-STAGE CLOCK: a round's fight is stage 1 (STAGE1_S) and then stage 2 (the arena's stage2 length:
    ///    STAGE2_S, SQUAD_STAGE2_S); fighting is allowed in both, the top clock counts each stage down on its own,
    ///    and at the end of stage 2 the time-out decides;
    ///  - the SAFE ZONE: through stage 1 it covers the whole hall and stays put; from the first second of stage 2 it
    ///    closes continuously and evenly to ZONE_FINAL_R exactly when stage 2 ends, its centre sliding from the map's
    ///    centre to the round's final centre;
    ///  - the BREAK between two rounds: one timer (s since the round was decided) that both phones run, BREAK_S
    ///    long, in steps: a beat (the elimination at normal speed: the kill feed line, a small badge, the tag over
    ///    the body; no slow motion, as the reference), the result band near the top, a dimmed screen with the two
    ///    score plates (the winner's number counts up from the old score at BREAK_TICK_AT), then the next round's
    ///    band; the prep follows (5 s, or the pick: 15 s at most, PICK_SEEN_S + 5 s once everyone has picked), so a
    ///    round without a pick starts about 11 s after the kill;
    ///  - the 1 vs 1 WEAPON COOLDOWN: a gun picked for a pair of rounds cannot be picked again for the next
    ///    COOLDOWN_ROUNDS rounds, whoever picks.
    ///
    /// Godot's types: a GDScript float is a double here and an int a long, whose sums wrap around at the int64 ends
    /// as Godot's do; Vector3 is GVec3 and Rect2 GRect2 (float32 components and Godot's float32 maths: a weight
    /// narrows to float32 where Godot narrows it). A picks dictionary (pick round -> the gun picked for that pair)
    /// is an IReadOnlyDictionary&lt;long, string&gt;: the arenas only ever put a round and a gun's id in it.
    /// Dictionaries come back in Godot's order (the order the keys came in; .NET's Dictionary keeps it while nothing
    /// is removed): PicksFromText's in the text's order, Cooldowns' in the options' order.
    public static class RoundRules
    {
        public const double STAGE1_S = 20.0;
        public const double STAGE2_S = 90.0;              // the 1 vs 1 and DUO
        public const double SQUAD_STAGE2_S = 120.0;
        public const double ZONE_FINAL_R = 0.5;           // m: the zone's radius when stage 2 ends
        public const long COOLDOWN_ROUNDS = 4;
        public const long PICK_ROUNDS = 2;                // one pick holds for this many rounds
        public const double BREAK_S = 6.0;                // the whole break, from the round's decision to the next prep
        // (the marks inside it are the phone's alone: a room knows the whole break, not its steps. Godot's: 1.2, 2.6, 3.3, 4.7)
        public const double BREAK_RESULT_AT = 0.9;        // the result band (ROUND WON / ROUND LOST / DRAW) near the top
        public const double BREAK_SCORE_AT = 2.2;         // the dimmed screen with the two score plates
        public const double BREAK_TICK_AT = 2.9;          // ... where the winner's number goes up
        public const double BREAK_BAND_AT = 4.2;          // the next round's band (ROUND n / AREA), to the end of the break

        /// Once everyone who picks has picked, nobody waits for the rest of the pick's time: the prep goes on as a round's
        /// without a pick this long after the last SELECT (one sees what was taken). Unity's own; in a room the server does it.
        public const double PICK_SEEN_S = 0.6;

        /// The whole fight of a round (s): both stages.
        public static double FightTime(double stage2) => STAGE1_S + stage2;

        /// The stage (1 or 2) at `elapsed` s into the fight.
        public static long StageAt(double elapsed) => elapsed < STAGE1_S ? 1 : 2;

        /// What the top clock shows at `elapsed` s into the fight: the seconds left of the current stage.
        public static double StageLeft(double elapsed, double stage2)
        {
            if (elapsed < STAGE1_S)
                return STAGE1_S - elapsed;
            return GMath.Maxf(STAGE1_S + stage2 - elapsed, 0.0);
        }

        /// How far the zone has closed at `elapsed` (0 through stage 1, 1 when stage 2 ends).
        public static double ZoneT(double elapsed, double stage2) =>
            GMath.Clampf((elapsed - STAGE1_S) / GMath.Maxf(stage2, 0.01), 0.0, 1.0);

        /// The zone's starting radius on a map: just beyond its farthest floor, so that the flood is in the hall a few
        /// seconds after stage 2 begins (Godot: 0.58 x the diagonal of map_rect, half a minute after its horn;
        /// Tools/ported_from/flood_ring.txt). 0.457 x the diagonal, or ZONE_BEYOND beyond `farthest` where that is more
        /// (MapData.FarthestFloor, m from the zone's first middle; 0: not known): a hall with its start rooms in the
        /// corners is dry in them until the horn too. `fallback` (the map's own, MapBuilder.ZONE_START_R) for a map
        /// without a rect, and ONLINE from phone to phone (cloud or local), where each phone works the zone out itself; a
        /// match server's room does it with the same reach (rules.js zoneStartFor) and tells its phones in ROUND.
        public const double ZONE_START_DIAG = 0.457;
        /// m: how far beyond the farthest floor.
        public const double ZONE_BEYOND = 1.8;

        public static double ZoneStartFor(GRect2 mapRect, double fallback, bool online = false, double farthest = 0.0)
        {
            if (online || !mapRect.HasArea())
                return fallback;
            double start = ZONE_START_DIAG * mapRect.size.Length();      // (the diagonal in float32, as Godot's length())
            return farthest > 0.0 ? Math.Max(start, farthest + ZONE_BEYOND) : start;
        }

        /// The zone's radius at `elapsed`: `start` (the whole hall) through stage 1, then evenly down to ZONE_FINAL_R
        /// at the end of stage 2.
        public static double ZoneRadiusAt(double elapsed, double start, double stage2) =>
            GMath.Lerp(start, ZONE_FINAL_R, ZoneT(elapsed, stage2));

        /// The zone's centre at `elapsed`: `from` (the map's centre) through stage 1, then evenly to `to`.
        public static GVec3 ZoneCenterAt(double elapsed, GVec3 from, GVec3 to, double stage2) =>
            from.Lerp(to, (float)ZoneT(elapsed, stage2));        // (Vector3.lerp's weight is a float32)

        /// Seconds until the zone changes state: to the start of the closing in stage 1, to the end of the closing in
        /// stage 2, 0 once closed.
        public static double ZoneNext(double elapsed, double stage2)
        {
            if (elapsed < STAGE1_S)
                return STAGE1_S - elapsed;
            return GMath.Maxf(STAGE1_S + stage2 - elapsed, 0.0);
        }

        /// THE MATCH'S END (round 8), `t` s after the deciding round: the beat (the kill), the result band at y 0.15
        /// from MATCH_BAND_AT; a win then turns it into a big glowing gold VICTORY! across the middle
        /// (VICTORY_WORD_AT, VICTORY_WORD_S long) and moves the band to the top with the score band under it
        /// (VICTORY_TOP_AT) until the results open (RESULTS_WIN_AT); a loss or a draw keeps the band and opens the
        /// results RESULTS_LOSS_AFTER s after it came.
        public const double MATCH_BAND_AT = 2.5;
        public const double VICTORY_WORD_AT = 3.3;
        public const double VICTORY_WORD_S = 1.5;
        public const double VICTORY_TOP_AT = VICTORY_WORD_AT + VICTORY_WORD_S;
        public const double RESULTS_WIN_AT = 6.0;
        public const double RESULTS_LOSS_AFTER = 1.6;

        /// When the results open after the match's last round (s): a win after its VICTORY! sequence, a loss or a
        /// draw 1-2 s after its band.
        public static double ResultsAt(bool won) => won ? RESULTS_WIN_AT : MATCH_BAND_AT + RESULTS_LOSS_AFTER;

        /// The match end's step `t` s after the deciding round: "beat", "band", (a win:) "word", "top", then
        /// "results".
        public static string MatchEndStep(double t, bool won)
        {
            if (t >= ResultsAt(won))
                return "results";
            if (t < MATCH_BAND_AT)
                return "beat";
            if (!won || t < VICTORY_WORD_AT)
                return "band";
            return t < VICTORY_TOP_AT ? "word" : "top";
        }

        /// The step of the break `t` s after the round was decided: "beat", "result", "score", "band", then "done"
        /// (the next prep).
        public static string BreakStep(double t)
        {
            if (t < BREAK_RESULT_AT)
                return "beat";
            if (t < BREAK_SCORE_AT)
                return "result";
            if (t < BREAK_BAND_AT)
                return "score";
            return t < BREAK_S ? "band" : "done";
        }

        /// What a score plate shows `t` s into the break: the score before the round until BREAK_TICK_AT, then the
        /// one after it.
        public static long BreakScore(double t, long before, long after) => t < BREAK_TICK_AT ? before : after;

        /// The sub-line of round `r`'s band: "FINAL ROUND" (the match's last possible round), "MATCH POINT!" (a side
        /// is one round from `goal`), else "" (the band names the area).
        public static string RoundSub(long r, long last, long mine, long theirs, long goal)
        {
            if (goal <= 1)
                return "";
            if (r >= last)
                return "FINAL ROUND";
            return GMath.Maxi(mine, theirs) == goal - 1 ? "MATCH POINT!" : "";
        }

        /// The round that opens the pick pair round `r` belongs to (1, 3, 5, ...).
        public static long PickRoundOf(long r) => unchecked(r - (r - 1) % PICK_ROUNDS);

        /// The rounds the pick of round `r` holds for, as the pick panel's header names them: "ROUNDS 3-4", or
        /// "ROUND 9" when the pair's second round would be past the match's `last` round.
        public static string PickSpan(long r, long last)
        {
            long first = PickRoundOf(r);
            long second = GMath.Mini(unchecked(first + PICK_ROUNDS - 1), GMath.Maxi(last, first));
            return second <= first ? GStr.Format("ROUND %d", first) : GStr.Format("ROUNDS %d-%d", first, second);
        }

        /// Rounds a gun still waits before it can be picked again, at the pick of round `r`: `picks` maps each earlier
        /// pick round to the gun picked for it. A gun picked for rounds p and p + 1 is out for rounds
        /// p + 2 .. p + 1 + COOLDOWN_ROUNDS (shown as 4 ROUNDS at the next pick, 2 at the one after).
        public static long CooldownLeft(string gun, long r, IReadOnlyDictionary<long, string> picks)
        {
            long left = 0;
            foreach (KeyValuePair<long, string> pick in picks)
            {
                long p = pick.Key;
                if (!string.Equals(pick.Value, gun, StringComparison.Ordinal) || p >= r)
                    continue;
                long lastOut = unchecked(p + PICK_ROUNDS - 1 + COOLDOWN_ROUNDS);
                if (r <= lastOut)
                    left = GMath.Maxi(left, unchecked(lastOut - r + 1));
            }
            return left;
        }

        /// The guns of `options` on cooldown at the pick of round `r`: gun -> rounds left (in the options' order).
        public static Dictionary<string, long> Cooldowns(IReadOnlyList<string> options, long r, IReadOnlyDictionary<long, string> picks)
        {
            var output = new Dictionary<string, long>(StringComparer.Ordinal);
            for (int i = 0; i < options.Count; i++)
            {
                long n = CooldownLeft(options[i], r, picks);
                if (n > 0)
                    output[options[i]] = n;
            }
            return output;
        }

        /// The first gun of `options` that is free at round `r` (the first option if none is).
        public static string FirstFree(IReadOnlyList<string> options, long r, IReadOnlyDictionary<long, string> picks)
        {
            for (int i = 0; i < options.Count; i++)
            {
                if (CooldownLeft(options[i], r, picks) == 0)
                    return options[i];
            }
            return options.Count > 0 ? options[0] : "";
        }

        /// The gun a pick of `gun` for round `r` gives: itself when it is one of `options` and free, else the first
        /// free one (both phones replace a pick that breaks the cooldown alike).
        public static string LegalPick(string gun, IReadOnlyList<string> options, long r, IReadOnlyDictionary<long, string> picks)
        {
            if (Has(options, gun) && CooldownLeft(gun, r, picks) == 0)
                return gun;
            return FirstFree(options, r, picks);
        }

        /// The rounds strip of the pick panel: for each round of the match (up to `last`), whether this player picks
        /// its gun, given whether it picks for the first pair (the picks alternate by pair).
        public static List<bool> PickerRows(long last, bool iPickFirst)
        {
            var output = new List<bool>();
            long end = unchecked(last + 1);      // range(1, last + 1): none when it wraps around
            for (long r = 1; r < end; r++)
            {
                bool firstPair = ((r - 1) / PICK_ROUNDS) % 2 == 0;
                output.Add(firstPair == iPickFirst);
            }
            return output;
        }

        /// "a:b,c:d" of a picks dictionary (pick round -> gun), for the online "sync".
        public static string PicksText(IReadOnlyDictionary<long, string> picks)
        {
            var keys = new List<long>(picks.Count);
            foreach (KeyValuePair<long, string> pick in picks)
                keys.Add(pick.Key);
            GV.Sort(keys);    // (keys.sort(): Godot's own sort, as every ported sort() is)
            var parts = new List<string>(keys.Count);
            foreach (long p in keys)
                parts.Add(GStr.Format("%d:%s", p, picks[p]));
            return string.Join(",", parts);
        }

        /// The picks dictionary back from PicksText; entries that are not a round and a known gun of `options` are
        /// left out.
        public static Dictionary<long, string> PicksFromText(string text, IReadOnlyList<string> options)
        {
            var output = new Dictionary<long, string>();
            foreach (string part in GStr.Split(text, ",", false))
            {
                List<string> kv = GStr.Split(part, ":");
                if (kv.Count == 2 && GStr.IsValidInt(kv[0]) && Has(options, kv[1]))
                {
                    long p = GStr.ToInt(kv[0]);       // (past int64: Godot's error, and the end it clamps to)
                    if (p >= 1 && p <= 99)
                        output[p] = kv[1];
                }
            }
            return output;
        }

        // Array.has(gun) of the options (Godot's == of two Strings: code point for code point).
        static bool Has(IReadOnlyList<string> options, string gun)
        {
            for (int i = 0; i < options.Count; i++)
            {
                if (string.Equals(options[i], gun, StringComparison.Ordinal))
                    return true;
            }
            return false;
        }
    }
}
