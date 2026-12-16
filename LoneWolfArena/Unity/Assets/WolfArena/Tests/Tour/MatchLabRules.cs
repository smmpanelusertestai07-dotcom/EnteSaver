// The qa lane (STEP 4): tests/match_lab.gd (pin 0f78631), the engine-free half of MATCH LAB, a measuring tool (no pass /
// fail; tools/qa/run_checks.sh does not run it): whole offline matches flown by a pilot with a player's thumb against the
// game's own bots. Here: its options and refusals, the seed of each match (hash() of the seed array, as Godot's), the
// pilot's dice in the order Godot draws them (the shared numbers of the thumb and the pilot), its pure choices (which enemy
// it fights, which knocked teammate it goes to, where it walks, the prep's pick), the lines it logs byte for byte
// (GDScript's % is GStr.Format, str() GV.Str) and the summary line of a match's row (the row itself: MatchBook; JSON.stringify
// is GodotJson.Stringify). The run, tick by tick: MatchLab.cs. Engine-free: Unity compiles it into WolfArena.Tour.Tests,
// dotnet into Dotnet/WolfArena.Tour.Tests (MatchLabRulesTests).
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using WolfArena.Core;

namespace WolfArena.Tour.Tests
{
    public static class MatchLabRules
    {
        public const double TICK = 1.0 / 60.0;

        /// <summary>MODES' keys, in their order: solo (1 v 1), duo, squad.</summary>
        public static readonly ReadOnlyCollection<string> MODES = Array.AsReadOnly(new[] { "solo", "duo", "squad" });

        static readonly long[] ModeSizes = { 0, 2, 4 };

        /// <summary>The press families as players fight (WEIGHTS' keys, in their order) ...</summary>
        public static readonly ReadOnlyCollection<string> WEIGHTED = Array.AsReadOnly(new[]
            { "spray", "burst", "through", "sloppy", "flick", "fire_drag" });

        /// <summary>... and their weights.</summary>
        public static readonly ReadOnlyCollection<long> WEIGHTS = Array.AsReadOnly(new long[] { 30, 20, 15, 15, 10, 10 });

        public const double SEE_M = 70.0;

        /// <summary>The look drag is done this close to the chest (degrees) ...</summary>
        public const double AIM_OK_DEG = 1.5;

        /// <summary>... or after this long.</summary>
        public const double AIM_MAX_S = 1.5;

        public const double HEAL_BELOW = 150.0;
        public const double HEAL_QUIET_S = 2.0;
        public const double REVIVE_GO_M = 25.0;

        /// <summary>Out of sight this long: the enemy is lost (shorter: still the same fight).</summary>
        public const double LOST_S = 0.35;

        /// <summary>A fight goes on while the hits come at most this far apart.</summary>
        public const double FIGHT_GAP_S = 3.0;

        /// <summary>fighter.gd MAX_HP (a float).</summary>
        public const double MAX_HP = 200.0;

        /// <summary>The tick the numbers take for "long ago" (_hurt_last's start, _last_hit's default).</summary>
        public const long LONG_AGO = -100000;

        /// <summary>The ticks of a prep before the pick is made (the HUD's pick on the screen first).</summary>
        public const long PREP_TICKS = 6;

        /// <summary>The prep is cut to this much (s) once the pick is made.</summary>
        public const double PREP_LEFT = 0.6;

        /// <summary>The path to the walk's goal is asked for again this often (s); its corners closer than this (m) are passed.</summary>
        public const double PATH_EVERY_S = 0.5;

        public const double CORNER_M = 0.8;
        public const string DEFAULT_OUT = "user://match_lab.jsonl";

        /// <summary>MODES[mode]: the players a team (0: the 1 vs 1). An unknown mode is an error, as reading a missing key.</summary>
        public static long ModeSize(string mode)
        {
            int i = MODES.IndexOf(mode);
            if (i < 0)
                throw new KeyNotFoundException("MATCH LAB: no mode " + mode);
            return ModeSizes[i];
        }

        // ------------------------------------------------------------------ the options

        /// <summary>The run's options (environment), read as run() reads them.</summary>
        public sealed class Options
        {
            public string Mode;
            public long Level;
            public string Gun;
            public long Matches;
            public long SeedBase;
            public double MaxS;
            public string OutPath;
            public bool Trace;
        }

        /// <summary>run()'s options from `env` (OS.get_environment; _env: the edges stripped, the fallback when empty).</summary>
        public static Options Read(Func<string, string> env) => new Options
        {
            Mode = AimLabRules.Env(env, "LW_MATCH_MODE", "solo"),
            Level = GMath.Clampi(GStr.ToInt(AimLabRules.Env(env, "LW_MATCH_LEVEL", "1")), 0, 2),
            Gun = AimLabRules.Env(env, "LW_MATCH_GUN", ""),
            Matches = GMath.Maxi(GStr.ToInt(AimLabRules.Env(env, "LW_MATCH_MATCHES", "1")), 1),
            SeedBase = GStr.ToInt(AimLabRules.Env(env, "LW_MATCH_SEED", "1")),
            MaxS = GStr.ToFloat(AimLabRules.Env(env, "LW_MATCH_MAX_S", "900")),
            OutPath = AimLabRules.Env(env, "LW_MATCH_OUT", DEFAULT_OUT),
            Trace = AimLabRules.Env(env, "LW_MATCH_TRACE", "0") == "1",
        };

        public const string BAD_SETUP_LINE =
            "MATCH LAB: LW_MATCH_MODE solo, duo or squad; LW_MATCH_GUN a pickable gun; LW_MATCH_OUT outside the project";

        /// <summary>The run's refusal (exit 2): a mode it does not know, a gun no player can pick (`pickable`:
        /// Weapons.PICKABLE), the JSON lines inside the project.</summary>
        public static bool BadSetup(Options o, IEnumerable<string> pickable)
        {
            if (!MODES.Contains(o.Mode))
                return true;
            if (o.Gun != "")
            {
                bool known = false;
                foreach (string id in pickable)
                    known |= string.Equals(id, o.Gun, StringComparison.Ordinal);
                if (!known)
                    return true;
            }
            return o.OutPath.StartsWith("res://", StringComparison.Ordinal);
        }

        public static string CannotWriteLine(string outPath) => "MATCH LAB: cannot write " + outPath;

        /// <summary>The run's header line (`roundsToWin`: Game.rounds_to_win()).</summary>
        public static string HeaderLine(Options o, long roundsToWin) =>
            GStr.Format("MATCH LAB mode=%s level=%d gun=%s matches=%d seed=%d rounds_to_win=%d", o.Mode, o.Level,
                o.Gun != "" ? o.Gun : "picked", o.Matches, o.SeedBase, roundsToWin);

        /// <summary>Match m's seed: hash([seed_base, mode, level, gun, m]).</summary>
        public static long MatchSeed(Options o, long m) => GodotVariant.Hash(new List<object> { o.SeedBase, o.Mode, o.Level, o.Gun, m });

        public static string DoneLine(long matches, long bad) => GStr.Format("MATCH LAB DONE matches=%d bad=%d", matches, bad);

        public static string NoArenaLine(long index) => GStr.Format("MATCH %d: no arena", index);

        public static string WentAwayLine(long index) => GStr.Format("MATCH %d: the arena went away", index);

        public static string NoResultLine(long index, double gameS) => GStr.Format("MATCH %d: no result after %.0f game s", index, gameS);

        // ------------------------------------------------------------------ the trace (LW_MATCH_TRACE=1)

        /// <summary>_log(what): "MATCH t=&lt;the lab's game time&gt; &lt;what&gt;".</summary>
        public static string TraceLine(long tick, string what) => GStr.Format("MATCH t=%.2f %s", tick * TICK, what);

        public static string SeesWhat(string name, double distance, bool knocked, double hp) =>
            GStr.Format("sees %s %.1f m%s, hp %.0f", name, distance, knocked ? " (knocked)" : "", hp);

        public static string PressWhat(string family, bool crouched, double strafe, double degOff) =>
            GStr.Format("press %s%s%s, %.1f deg off", family, crouched ? " crouched" : "", strafe == 0.0 ? "" : " strafing", degOff);

        public static string PressOverWhat(long shots, long heads) => GStr.Format("press over: %d shots, %d on the head", shots, heads);

        public const string LOSES_SIGHT = "loses sight";

        public static string HealsWhat(double hp) => GStr.Format("heals at %.0f hp", hp);

        public static string HitByWhat(string name, double amount, bool head, double hp) =>
            GStr.Format("hit by %s for %.0f%s, hp %.0f", name, amount, head ? " (head)" : "", hp);

        // ------------------------------------------------------------------ the pilot's dice (in Godot's order)

        /// <summary>_pick_family: a family by WEIGHTS (randi_range(1, the weights' sum)).</summary>
        public static string PickFamily(Pcg32 rng)
        {
            long total = 0;
            foreach (long w in WEIGHTS)
                total += w;
            long x = rng.RandiRange(1, total);
            for (int i = 0; i < WEIGHTED.Count; i++)
            {
                x -= WEIGHTS[i];
                if (x <= 0)
                    return WEIGHTED[i];
            }
            return "spray";
        }

        /// <summary>_prep's random gun: PICKABLE[rng.randi() % PICKABLE.size()] (drawn once a prep, used or not).</summary>
        public static string AnyGun(Pcg32 rng, IReadOnlyList<string> pickable) => pickable[(int)(rng.Randi() % (uint)pickable.Count)];

        /// <summary>A sighting's reaction time: 0.25-0.4 s for the first enemy, 0.12-0.2 s for another one met in a fight.</summary>
        public static double ReactTime(Pcg32 rng, bool fighting) => fighting ? rng.RandfRange(0.12, 0.2) : rng.RandfRange(0.25, 0.4);

        /// <summary>The look drag done: the thumb on FIRE this much later (s).</summary>
        public static double AimGap(Pcg32 rng) => rng.RandfRange(0.05, 0.15);

        /// <summary>A press over: the next one this much later (s).</summary>
        public static double PressGap(Pcg32 rng) => rng.RandfRange(0.05, 0.25);

        /// <summary>
        /// _start_press's crouch (one randf): standing, now and then (15 %) it crouches; crouched, half the time it stands
        /// up. `setStance(true)`: p.set_stance(CROUCH), `setStance(false)`: STAND (true: the fighter stands so now).
        /// Returns whether it is crouched.
        /// </summary>
        public static bool CrouchDraw(Pcg32 rng, bool crouched, Func<bool, bool> setStance)
        {
            if (!crouched && rng.Randf() < 0.15)
                return setStance(true);
            if (crouched && rng.Randf() < 0.5)
                return !setStance(false);
            return crouched;
        }

        /// <summary>_start_press's strafe: none (35 %), else right or left (one randf more).</summary>
        public static double StrafeDraw(Pcg32 rng) => rng.Randf() < 0.35 ? 0.0 : (rng.Randf() < 0.5 ? 1.0 : -1.0);

        /// <summary>The time to the strafe's next turn (s).</summary>
        public static double StrafeTime(Pcg32 rng) => rng.RandfRange(0.35, 1.2);

        /// <summary>_fight_moves' turn: strafing, at the turn's time a new one, and 70 % of them the other way. Returns
        /// the stick's x (the player's move_dir is (strafe, 0)).</summary>
        public static double StrafeTick(Pcg32 rng, ref double strafe, ref double strafeT)
        {
            if (strafe != 0.0)
            {
                strafeT -= TICK;
                if (strafeT <= 0.0)
                {
                    strafeT = StrafeTime(rng);
                    if (rng.Randf() < 0.7)
                        strafe = -strafe;
                }
            }
            return strafe;
        }

        // ------------------------------------------------------------------ the prep

        /// <summary>What _prep does with the pick once it is on the screen.</summary>
        public enum PrepMove
        {
            /// <summary>Nothing (the 1 v 1's other rounds: the bot's pick stands).</summary>
            None,

            /// <summary>The player's pick (the 1 v 1): the HUD's pick closed, the bot's timer off, the gun applied.</summary>
            PlayerPicks,

            /// <summary>The bot's turn (the 1 v 1): it picks now (_bot_pick_t 0.05).</summary>
            BotPicks,

            /// <summary>A team match: the HUD's pick closed, the player's gun picked (the bots pick theirs).</summary>
            TeamPick,
        }

        /// <summary>
        /// _prep's pick for round `round`: in the 1 v 1 the odd rounds are the pick's (round - 1 even): the player's when
        /// LW_MATCH_GUN names a gun or the round is its turn (`iPick`: arena._i_pick(), asked only without a gun), else the
        /// bot's; a team match picks the player's gun at once.
        /// </summary>
        public static PrepMove Prep(string mode, long round, string gun, Func<bool> iPick)
        {
            if (mode != "solo")
                return PrepMove.TeamPick;
            if ((round - 1) % 2 != 0)
                return PrepMove.None;
            return gun != "" || iPick() ? PrepMove.PlayerPicks : PrepMove.BotPicks;
        }

        // ------------------------------------------------------------------ the pilot's choices

        /// <summary>
        /// _visible_foe: the nearest enemy in sight (within SEE_M, its chest or head seen) that is up, the one already
        /// fought (`current`) while it stays in sight and up; else the nearest knocked one in sight. `enemyUp`: an enemy
        /// and alive; `seen` is asked only within SEE_M.
        /// </summary>
        public static T VisibleFoe<T>(IReadOnlyList<T> fighters, T current, Func<T, bool> enemyUp, Func<T, double> distance,
            Func<T, bool> seen, Func<T, bool> knocked) where T : class
        {
            T best = null;
            double bestD = SEE_M;
            T down = null;
            double downD = SEE_M;
            for (int i = 0; i < fighters.Count; i++)
            {
                T f = fighters[i];
                if (!enemyUp(f))
                    continue;
                double d = distance(f);
                if (d > SEE_M || !seen(f))
                    continue;
                if (ReferenceEquals(f, current) && !knocked(f))
                    return f;
                if (knocked(f))
                {
                    if (d < downD)
                    {
                        down = f;
                        downD = d;
                    }
                }
                else if (d < bestD)
                {
                    best = f;
                    bestD = d;
                }
            }
            return best ?? down;
        }

        /// <summary>
        /// _knocked_mate: the nearest knocked teammate within REVIVE_GO_M that nobody else revives. `mate`: not the
        /// player and no enemy; `nobodyElse`: revived_by is null or the player.
        /// </summary>
        public static T KnockedMate<T>(IReadOnlyList<T> fighters, Func<T, bool> mate, Func<T, bool> alive, Func<T, bool> knocked,
            Func<T, bool> nobodyElse, Func<T, double> distance) where T : class
        {
            T best = null;
            double bestD = REVIVE_GO_M;
            for (int i = 0; i < fighters.Count; i++)
            {
                T f = fighters[i];
                if (mate(f) && alive(f) && knocked(f) && nobodyElse(f))
                {
                    double d = distance(f);
                    if (d < bestD)
                    {
                        best = f;
                        bestD = d;
                    }
                }
            }
            return best;
        }

        /// <summary>_roam's goal: the safe zone's centre; in the zone, the nearest enemy that is up (where it stands).</summary>
        public static GVec3 RoamGoal<T>(IReadOnlyList<T> fighters, GVec3 zoneCenter, bool inZone, GVec3 from, Func<T, bool> enemyUp,
            Func<T, GVec3> position)
        {
            GVec3 goal = zoneCenter;
            if (!inZone)
                return goal;
            double bestD = double.PositiveInfinity;
            for (int i = 0; i < fighters.Count; i++)
            {
                T f = fighters[i];
                if (!enemyUp(f))
                    continue;
                GVec3 at = position(f);
                double d = from.DistanceTo(at);
                if (d < bestD)
                {
                    bestD = d;
                    goal = at;
                }
            }
            return goal;
        }

        /// <summary>_walk_to's way ahead: from corner `i` of the path, the first one CORNER_M or more away across (the
        /// passed ones skipped: `i` moves on); false when the path is done.</summary>
        public static bool NextCorner(IReadOnlyList<GVec3> path, ref int i, GVec3 position, out GVec3 to)
        {
            while (i < path.Count)
            {
                GVec3 t = path[i] - position;
                t.y = 0f;
                if (t.Length() < CORNER_M)
                {
                    i += 1;
                    continue;
                }
                to = t;
                return true;
            }
            to = GVec3.ZERO;
            return false;
        }

        /// <summary>_walk_to's view: the yaw turns 15 % of the way toward the way ahead a tick ...</summary>
        public static double WalkYaw(double aimYaw, GVec3 to) => GMath.LerpAngle(aimYaw, Math.Atan2(-to.x, -to.z), 0.15);

        /// <summary>... and the pitch 10 % back to level.</summary>
        public static double WalkPitch(double aimPitch) => GMath.Lerp(aimPitch, 0.0, 0.1);

        /// <summary>A round's end for the player's side: 1 won (its score went up), -1 lost (the other side's did), 0 neither.</summary>
        public static long RoundWon(long[] score, long[] atStart) => score[0] > atStart[0] ? 1 : (score[1] > atStart[1] ? -1 : 0);

        // ------------------------------------------------------------------ a match's line

        /// <summary>_log_match: a match's row (MatchBook.Row) in one line.</summary>
        public static string MatchLine(GDict row)
        {
            var all = (GDict)row["all"];
            var en = (GDict)row["enemies"];
            var ttk = new List<string>();
            foreach (object k in (List<object>)row["ttk"])
                ttk.Add(KillTime((GDict)k));
            var ttd = new List<string>();
            foreach (object k in (List<object>)row["ttd"])
                ttd.Add(KillTime((GDict)k));
            var guns = new List<string>();
            foreach (object o in (List<object>)row["rounds"])
            {
                var r = (GDict)o;
                long won = GV.Int(r["won"]);
                guns.Add(GStr.Format("%s%s", GV.Str(r["gun"]), won > 0 ? "+" : (won < 0 ? "-" : "=")));
            }
            var fam = (GDict)row["fam"];
            var sloppy = fam.Get("sloppy") as GDict;
            return GStr.Format("MATCH %s level %d #%d: %s %s in %.0f s (x%.2f); rounds %s; player %d shots %d hits %d head (%.1f %% of hits), " +
                               "sloppy %d/%d with a head hit; ttk %s; killed in %s; enemies %d shots %d hits %d head (%.1f %%)",
                row["mode"], GV.Int(row["level"]), GV.Int(row["match"]), GV.Truthy(row["won"]) ? "WON" : "LOST", GV.Str(row["score"]),
                GV.Float(row["game_s"]), GV.Float(row["speed"]), string.Join(" ", guns), GV.Int(all["shots"]), GV.Int(all["hits"]),
                GV.Int(all["heads"]), 100.0 * GV.Int(all["heads"]) / GMath.Maxf(GV.Int(all["hits"]), 1.0),
                sloppy == null ? 0L : GV.Int(sloppy["head1"]), sloppy == null ? 0L : GV.Int(sloppy["presses"]), string.Join(",", ttk),
                string.Join(",", ttd), GV.Int(en["shots"]), GV.Int(en["hits"]), GV.Int(en["heads"]),
                100.0 * GV.Int(en["heads"]) / GMath.Maxf(GV.Int(en["hits"]), 1.0));
        }

        static string KillTime(GDict k) => GStr.Format("%.2f%s", GV.Float(k["s"]), GV.Truthy(k["head"]) ? "h" : "");

        /// <summary>The JSON line of a match's row (JSON.stringify: sorted keys, Godot's numbers).</summary>
        public static string JsonLine(GDict row) => GodotJson.Stringify(row);
    }
}
