// The qa lane (STEP 3): tests/aim_lab.gd (pin 0f78631), the engine-free half of AIM LAB, a measuring tool (no pass /
// fail on its numbers; tools/qa/run_checks.sh runs only its repeat check, LW_LAB_REPEAT): its options and refusals, the
// seeds of its cells and presses (hash() of the seed arrays, as Godot's), the shuffled order of a cell's presses, the
// strafing target's way, what a cell sums up (the row aim_lab_report.py reads: _summarise, _blank, _theory), and the
// lines it logs, byte for byte (GDScript's % is GStr.Format, str() GV.Str, JSON.stringify GodotJson.Stringify). The
// run itself, the engine's half: AimLab.cs. Engine-free: Unity compiles it into WolfArena.Tour.Tests, dotnet into
// Dotnet/WolfArena.Tour.Tests (AimLabRulesTests, ThumbGoldenTests).
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using WolfArena.Core;

namespace WolfArena.Tour.Tests
{
    public static class AimLabRules
    {
        public static readonly ReadOnlyCollection<string> TARGETS = Array.AsReadOnly(new[] { "stand", "crouch", "strafe" });
        public static readonly ReadOnlyCollection<string> ASSISTS = Array.AsReadOnly(new[] { "on", "off" });
        public static readonly ReadOnlyCollection<string> STARTS = Array.AsReadOnly(new[] { "chest", "look", "upper" });
        public static readonly ReadOnlyCollection<string> DISTS = Array.AsReadOnly(new[] { "5", "13", "25" });
        public const double TICK = 1.0 / 60.0;

        /// <summary>Where a press starts: the chest, off by up to this much (m) sideways, down and up (a Vector3: float32).</summary>
        public static readonly GVec3 CHEST_ERR = new GVec3(0.12f, 0.2f, 0.12f);

        public const double KILL_HP = 200.0;
        public const double STRAFE_M = 1.8;

        /// <summary>Screen heights: the drag sizes' bands.</summary>
        public const double SIZE_BAND = 0.05;

        /// <summary>LW_LAB_START upper: the head's middle this far over the crosshair (the upper chest of a standing body
        /// about 10 m away: the head 23-24 px over the crosshair on a 960 px high screen at FOV_HIP).</summary>
        public const double UPPER_DEG = 1.85;

        public static readonly ReadOnlyCollection<double> PAUSE_S = Array.AsReadOnly(new[] { 0.4, 0.55 });

        /// <summary>The longest wait for the arena's navigation map (wall clock).</summary>
        public const double NAV_WAIT_S = 60.0;

        /// <summary>The phone the gestures were recorded on: its screen's height (px), the unit of the view's rise.</summary>
        public const double PHONE_H = 960.0;

        public static readonly ReadOnlyCollection<double> ANGLES = Array.AsReadOnly(new[]
            { 0.0, 12.0, -12.0, 25.0, -25.0, 40.0, -40.0, 60.0, -60.0, 90.0, -90.0, 135.0, -135.0, 180.0 });

        /// <summary>More places to stand when neither the spawn nor the middle has a clear line that long (the hall is
        /// about 42 x 30 m between containers): a grid over the floor (m), every 15 degrees round.</summary>
        public static readonly ReadOnlyCollection<double> FLOOR_X = Array.AsReadOnly(new[]
            { -20.0, -16.0, -12.0, -8.0, -4.0, 0.0, 4.0, 8.0, 12.0, 16.0, 20.0 });

        public static readonly ReadOnlyCollection<double> FLOOR_Z = Array.AsReadOnly(new[]
            { -14.0, -10.0, -6.0, -2.0, 2.0, 6.0, 10.0, 14.0 });

        /// <summary>fighter.gd HEAD_RADIUS (m): the head hit sphere's radius. (The combat lane's FighterRules.HEAD_RADIUS
        /// is the same number.)</summary>
        public const double HEAD_RADIUS = 0.12;

        /// <summary>A head hit with the crosshair's ray farther than this (m) from the head's middle: the spread took it.</summary>
        public const double HEAD_OFF = HEAD_RADIUS + 0.05;

        public const string DEFAULT_OUT = "user://aim_lab.jsonl";

        // ------------------------------------------------------------------ the options

        /// <summary>The run's options (environment), read as run() reads them.</summary>
        public sealed class Options
        {
            public List<string> Guns;
            public List<string> Dists;
            public List<string> Targets;
            public List<string> Assists;
            public long Reps;
            public bool Gestures;
            public long Kills;
            public long SeedBase;
            public string OutPath;
            public bool Practice;
            public bool Repeat;
            public string Start;
        }

        /// <summary>_env(key, fallback): the variable, its edges stripped; `fallback` when that is empty.</summary>
        public static string Env(Func<string, string> env, string key, string fallback)
        {
            string v = GStr.StripEdges(env(key) ?? "");
            return v != "" ? v : fallback;
        }

        /// <summary>_env_list(key, fallback): the variable split at commas (no empty parts), each part's edges stripped;
        /// a copy of `fallback` when it is empty.</summary>
        public static List<string> EnvList(Func<string, string> env, string key, IEnumerable<string> fallback)
        {
            string raw = GStr.StripEdges(env(key) ?? "");
            if (raw == "")
                return new List<string>(fallback);
            var output = new List<string>();
            foreach (string part in GStr.Split(raw, ",", false))
                output.Add(GStr.StripEdges(part));
            return output;
        }

        /// <summary>run()'s options from `env` (OS.get_environment); the guns default to `pickable` (Weapons.PICKABLE).</summary>
        public static Options Read(Func<string, string> env, IEnumerable<string> pickable)
        {
            var o = new Options
            {
                Guns = EnvList(env, "LW_LAB_GUNS", pickable),
                Dists = EnvList(env, "LW_LAB_DISTS", DISTS),
                Targets = EnvList(env, "LW_LAB_TARGETS", TARGETS),
                Assists = EnvList(env, "LW_LAB_ASSIST", ASSISTS),
                Reps = Math.Max(GStr.ToInt(Env(env, "LW_LAB_REPS", "3")), 1),
                Gestures = Env(env, "LW_LAB_GESTURES", "0") == "1",
            };
            o.Kills = Math.Max(GStr.ToInt(Env(env, "LW_LAB_KILLS", o.Gestures ? "0" : "2")), 0);
            o.SeedBase = GStr.ToInt(Env(env, "LW_LAB_SEED", "1"));
            o.OutPath = Env(env, "LW_LAB_OUT", DEFAULT_OUT);
            o.Practice = Env(env, "LW_LAB_PRACTICE", "0") == "1";
            o.Repeat = Env(env, "LW_LAB_REPEAT", "0") == "1";
            o.Start = Env(env, "LW_LAB_START", o.Practice ? "look" : "chest");
            return o;
        }

        public const string BAD_SETUP_LINE =
            "AIM LAB: LW_LAB_OUT must be outside the project, LW_LAB_START chest, look or upper, LW_LAB_GUNS a gun";

        /// <summary>The run's first refusal (exit 2): the JSON lines inside the project, an unknown start, no gun.</summary>
        public static bool BadSetup(Options o) =>
            o.OutPath.StartsWith("res://", StringComparison.Ordinal) || !STARTS.Contains(o.Start) || o.Guns.Count == 0;

        /// <summary>
        /// The run's second refusal (exit 2): a gun that is no weapon (`isWeapon`: Weapons.DEFS.has), a distance that is
        /// no number of metres (not for the practice), a target or an assist it does not know; null when it knows them
        /// all. `weaponIds`: Weapons.DEFS.keys().
        /// </summary>
        public static string UnknownLine(Options o, Func<string, bool> isWeapon, IEnumerable<string> weaponIds)
        {
            var unknown = new List<string>();
            foreach (string gun in o.Guns)
                if (!isWeapon(gun))
                    unknown.Add("gun " + gun);
            if (!o.Practice)
                foreach (string d in o.Dists)
                    if (!GStr.IsValidFloat(d) || GStr.ToFloat(d) <= 0.0)
                        unknown.Add("distance " + d);
            foreach (string t in o.Targets)
                if (!TARGETS.Contains(t))
                    unknown.Add("target " + t);
            foreach (string a in o.Assists)
                if (!ASSISTS.Contains(a))
                    unknown.Add("assist " + a);
            if (unknown.Count == 0)
                return null;
            return GStr.Format("AIM LAB: no %s (LW_LAB_GUNS takes weapon ids: %s; LW_LAB_DISTS metres; LW_LAB_TARGETS %s; LW_LAB_ASSIST on, off)",
                string.Join(", ", unknown), string.Join(",", weaponIds), string.Join(",", TARGETS));
        }

        public static string CannotWriteLine(string outPath) => "AIM LAB: cannot write " + outPath;

        public const string NO_FIGHT_LINE = "AIM LAB: the arena never reached FIGHT";

        /// <summary>The run's header line (after the practice has taken the targets down to "stand").</summary>
        public static string HeaderLine(Options o, IList<string> targets, long viewWidth, long viewHeight) =>
            GStr.Format("AIM LAB guns=%s dists=%s targets=%s assist=%s reps=%d kills=%d seed=%d start=%s practice=%s gestures=%s repeat=%s screen %dx%d",
                string.Join(",", o.Guns), o.Practice ? "dummy" : string.Join(",", o.Dists), string.Join(",", targets),
                string.Join(",", o.Assists), o.Reps, o.Kills, o.SeedBase, o.Start, o.Practice, o.Gestures, o.Repeat, viewWidth, viewHeight);

        public static string NavLateLine() => GStr.Format("AIM LAB: the navigation map was not ready after %.0f s", NAV_WAIT_S);

        public static string NavReadyLine(long waitedMs) => GStr.Format("AIM LAB the navigation map was ready (waited %d ms)", waitedMs);

        /// <summary>The practice's only distance: str(roundi(the player's distance to the dummy)).</summary>
        public static string PracticeDist(double distance) => GMath.Roundi(distance).ToString(System.Globalization.CultureInfo.InvariantCulture);

        /// <summary>Where the dummy stands (positions in Godot space, snapped to 0.1 m as str(v.snapped(ONE * 0.1)) writes them).</summary>
        public static string DummyLine(double distance, GVec3 dummy, GVec3 player) =>
            GStr.Format("AIM LAB the target dummy stands %.1f m away (at %s, the player at %s)", distance,
                GodotVariant.Vector3Str(GodotVariant.Snapped(dummy, 0.1f)), GodotVariant.Vector3Str(GodotVariant.Snapped(player, 0.1f)));

        public const string DUMMY_HIDDEN_LINE = "AIM LAB: the target dummy is out of sight";

        public static string NoSpotLine(double dist) => GStr.Format("AIM LAB: no clear spot %.0f m ahead", dist);

        public static string PlacedLine(double distance, double dist) =>
            GStr.Format("AIM LAB placed the target %.1f m away (wanted %.0f)", distance, dist);

        public static string DoneLine(long cells, long bad, bool repeat, long repeats, long mismatched) =>
            GStr.Format("AIM LAB DONE cells=%d bad=%d%s", cells, bad,
                repeat ? GStr.Format(" repeats=%d mismatched=%d", repeats, mismatched) : "");

        // ------------------------------------------------------------------ the seeds

        /// <summary>A cell's seed: hash([seed_base, gun, dist_s, target, assist]).</summary>
        public static long CellSeed(long seedBase, string gun, string distS, string target, string assist) =>
            GodotVariant.Hash(new List<object> { seedBase, gun, distS, target, assist });

        /// <summary>_begin_press: the thumb's numbers before press n (hash([cell_seed, n])).</summary>
        public static long PressSeed(long cellSeed, long n) => GodotVariant.Hash(new List<object> { cellSeed, n });

        /// <summary>_begin_press: the strafe's numbers before press n (hash([cell_seed, n, "strafe"])).</summary>
        public static long StrafeSeed(long cellSeed, long n) => GodotVariant.Hash(new List<object> { cellSeed, n, "strafe" });

        /// <summary>_seed_run: the thumb's numbers for the press itself (hash([cell_seed, n, "run"])).</summary>
        public static long RunSeed(long cellSeed, long n) => GodotVariant.Hash(new List<object> { cellSeed, n, "run" });

        /// <summary>_seed_run: the gun's spread, Player.rng (hash([cell_seed, n, "spread"])).</summary>
        public static long SpreadSeed(long cellSeed, long n) => GodotVariant.Hash(new List<object> { cellSeed, n, "spread" });

        /// <summary>
        /// The order of a cell's presses: each family (each gesture with LW_LAB_GESTURES) `reps` times, the sloppy drags
        /// twice as often, shuffled with `rng` (seeded with the cell's seed): for i from the last down to 1, swap with a
        /// randi_range(0, i).
        /// </summary>
        public static List<string> Order(Pcg32 rng, bool gestures, long reps)
        {
            var order = new List<string>();
            foreach (string fam in gestures ? ThumbCore.GESTURES : ThumbCore.FAMILIES)
                for (long r = 0; r < reps * (fam == "sloppy" ? 2 : 1); r++)
                    order.Add(fam);
            for (int i = order.Count - 1; i > 0; i--)
            {
                int j = (int)rng.RandiRange(0, i);
                (order[i], order[j]) = (order[j], order[i]);
            }
            return order;
        }

        // ------------------------------------------------------------------ the target

        /// <summary>The strafing target's run: which way it runs (+1 / -1 along the side) and the time to its next turn.</summary>
        public sealed class Strafe
        {
            public double Dir = 1.0;
            public double Left;

            /// <summary>
            /// _reset_target's numbers: which way it runs (strafe_rng.randf() &lt; 0.5: +1), and, strafing, where along its
            /// run it starts: `base` + `side` x randf_range(-STRAFE_M, STRAFE_M) (float32, as Vector3's), kept when the
            /// navigation's closest point (`closestNav`) is that floor (within 0.35 m across, 0.3 m up or down), else its
            /// spot. Returns where it stands (Godot space).
            /// </summary>
            public GVec3 Reset(Pcg32 strafeRng, string target, GVec3 spot, GVec3 side, Func<GVec3, GVec3> closestNav)
            {
                Dir = strafeRng.Randf() < 0.5 ? 1.0 : -1.0;
                Left = 0.0;
                if (target != "strafe")
                    return spot;
                GVec3 want = spot + side * (float)strafeRng.RandfRange(-STRAFE_M, STRAFE_M);
                GVec3 nav = closestNav(want);
                if (new GVec2((float)(nav.x - want.x), (float)(nav.z - want.z)).Length() < 0.35
                    && Math.Abs((double)nav.y - spot.y) < 0.3)
                    return want;
                return spot;
            }

            /// <summary>_set_target's start: running +1, no turn due.</summary>
            public void Clear()
            {
                Dir = 1.0;
                Left = 0.0;
            }

            /// <summary>
            /// _drive_target's run for one tick, strafing: a turn every 0.35-1.2 s (70 % of them a change of way), back
            /// toward the spot past STRAFE_M; the velocity across (x, z) at the run's speed (`runSpeed` x the gun's
            /// move_mult) and 38 m/s a second more (a frozen fighter eases its velocity to 0 by that much on the floor).
            /// `off`: (position - spot) . side.
            /// </summary>
            public void Drive(Pcg32 strafeRng, double off, GVec3 side, double runSpeed, double moveMult, out double vx, out double vz)
            {
                Left -= TICK;
                if (Left <= 0.0)
                {
                    Left = strafeRng.RandfRange(0.35, 1.2);
                    if (strafeRng.Randf() < 0.7)
                        Dir = -Dir;
                }
                if (off > STRAFE_M)
                    Dir = -1.0;
                else if (off < -STRAFE_M)
                    Dir = 1.0;
                GVec3 want = side * (float)Dir * (float)runSpeed * (float)moveMult;
                double extra = 38.0 * TICK;
                vx = want.x + GMath.Signf(want.x) * extra;
                vz = want.z + GMath.Signf(want.z) * extra;
            }
        }

        /// <summary>_drive_target: the target faces the player (aim_yaw from it to the player, Godot space).</summary>
        public static double FaceYaw(GVec3 target, GVec3 player)
        {
            GVec3 to = player - target;
            return Math.Atan2(-to.x, -to.z);
        }

        /// <summary>_set_target: the side the target strafes along, UP x the way from the player to it (flat).</summary>
        public static GVec3 SideOf(GVec3 target, GVec3 player)
        {
            GVec3 to = target - player;
            to.y = 0f;
            return GVec3.UP.Cross(to.Normalized());
        }

        /// <summary>_target_start: [where the target stands along its run (m from its spot, snapped to 0.001), its way].</summary>
        public static List<object> TargetStart(GVec3 pos, GVec3 spot, GVec3 side, double dir) =>
            new List<object> { GMath.Snapped((pos - spot).Dot(side), 0.001), dir };

        // ------------------------------------------------------------------ before a press

        /// <summary>_ready_press's pause: roundi(randf_range(PAUSE_S) * 60) ticks.</summary>
        public static long PauseTicks(Pcg32 rng) => GMath.Roundi(rng.RandfRange(PAUSE_S[0], PAUSE_S[1]) * 60.0);

        /// <summary>
        /// _ready_press's error off the chest (LW_LAB_START chest; else none, the numbers drawn all the same): `right`
        /// x randf_range(-CHEST_ERR.x, CHEST_ERR.x) + UP x randf_range(-CHEST_ERR.y, CHEST_ERR.z).
        /// </summary>
        public static GVec3 ChestError(Pcg32 rng, GVec3 right, string start)
        {
            GVec3 off = right * (float)rng.RandfRange(-CHEST_ERR.x, CHEST_ERR.x) + GVec3.UP * (float)rng.RandfRange(-CHEST_ERR.y, CHEST_ERR.z);
            return start == "chest" ? off : GVec3.ZERO;
        }

        /// <summary>_ready_press's right of the camera's way to the chest: UP x -(chest - camera, flat).normalized().</summary>
        public static GVec3 RightOf(GVec3 chest, GVec3 camera)
        {
            GVec3 to = chest - camera;
            to.y = 0f;
            return GVec3.UP.Cross(-to.Normalized());
        }

        /// <summary>_ready_press with LW_LAB_START look: the view turned away (yaw: 5-20 degrees to a random side) and
        /// a little up or down (pitch), in radians, drawn in GDScript's order.</summary>
        public static void LookAway(Pcg32 rng, out double yaw, out double pitch)
        {
            double deg = GMath.DegToRad(rng.RandfRange(5.0, 20.0));
            yaw = deg * (rng.Randf() < 0.5 ? 1.0 : -1.0);
            pitch = GMath.DegToRad(rng.RandfRange(-5.0, 5.0));
        }

        // ------------------------------------------------------------------ the view's rise

        /// <summary>
        /// _rise_px: how far the view has risen since `from` (radians), in pixels of a PHONE_H high screen at the camera's
        /// field of view `fovDeg`: how far a point in the middle of the screen moved down. `viewPitch`: the aim, its
        /// climb and the kick (_view_pitch).
        /// </summary>
        public static double RisePx(double fovDeg, double viewPitch, double from) =>
            PHONE_H * 0.5 / Math.Tan(GMath.DegToRad(fovDeg) * 0.5) * Math.Tan(viewPitch - from);

        /// <summary>_view_pitch: aim_pitch + deg_to_rad(recoil_pitch + _punch).</summary>
        public static double ViewPitch(double aimPitch, double recoilPitch, double punch) => aimPitch + GMath.DegToRad(recoilPitch + punch);

        // ------------------------------------------------------------------ the shots and a cell's numbers

        /// <summary>One shot (a shotgun's shell: all its pellets): _on_fired's record.</summary>
        public sealed class Shot
        {
            public string F = "";       // the family
            public long P;              // the press's id
            public long I;              // its number in the press
            public long T;              // the tick
            public string Z = "miss";   // "head", "body" or "miss"
            public double D;            // the damage it did
            public bool G;              // a drag headshot (Player.drag_shots went up with it)
            public double Y;            // where the crosshair's ray passed the head: m over its middle
            public double X;            // ... and m from it
        }

        /// <summary>
        /// _on_fired's record of a shot: `head` and `body` are the damage the hits since the last shot did (on the head,
        /// on the body: _on_hit), `o` and `f` the shot's ray, `hc` the head's middle (Godot space).
        /// </summary>
        public static Shot ShotOf(string family, long press, long index, long tick, double head, double body, GVec3 o, GVec3 f, GVec3 hc)
        {
            GVec3 off = o + f * (hc - o).Dot(f) - hc;
            return new Shot
            {
                F = family, P = press, I = index, T = tick,
                Z = head > 0.0 ? "head" : (body > 0.0 ? "body" : "miss"),
                D = head + body, G = false, Y = off.y, X = off.Length(),
            };
        }

        /// <summary>_blank(): a family's (or all the presses') numbers.</summary>
        public sealed class Tally
        {
            public long Presses, Shots, Hits, Heads, DragHeads, HeadsAim, HeadsOff;
            public double Dealt;
            public long FirstShots, FirstHits, FirstHeads, LaterShots, LaterHits, LaterHeads, Head1, MaxHeads;
            public readonly long[] Hist = new long[4];
            public readonly GDict Bands = new GDict();          // band -> [presses, with a head hit, head hits]
            public readonly List<object> Rises = new List<object>();

            public GDict ToVariant()
            {
                var hist = new List<object>();
                foreach (long h in Hist)
                    hist.Add(h);
                return new GDict
                {
                    { "presses", Presses }, { "shots", Shots }, { "hits", Hits }, { "heads", Heads }, { "drag_heads", DragHeads },
                    { "heads_aim", HeadsAim }, { "heads_off", HeadsOff }, { "dealt", Dealt },
                    { "first_shots", FirstShots }, { "first_hits", FirstHits }, { "first_heads", FirstHeads },
                    { "later_shots", LaterShots }, { "later_hits", LaterHits }, { "later_heads", LaterHeads },
                    { "head1", Head1 }, { "max_heads", MaxHeads }, { "hist", hist }, { "bands", Bands }, { "rises", Rises },
                };
            }
        }

        /// <summary>_blank() as its Dictionary.</summary>
        public static GDict Blank() => new Tally().ToVariant();

        /// <summary>What a cell is made of: its shots, its presses (id -> family; the timed kills are not among them),
        /// the drags' sizes (id -> screen heights) and the gestures' rises (id -> [most, at the lift, 0.3 s after]).</summary>
        public sealed class Cell
        {
            public readonly List<Shot> Shots = new List<Shot>();
            public readonly List<KeyValuePair<long, string>> Presses = new List<KeyValuePair<long, string>>();
            public readonly Dictionary<long, double> Sizes = new Dictionary<long, double>();
            public readonly Dictionary<long, List<object>> Rises = new Dictionary<long, List<object>>();

            public bool HasPress(long id)
            {
                foreach (KeyValuePair<long, string> kv in Presses)
                    if (kv.Key == id)
                        return true;
                return false;
            }

            public void Clear()
            {
                Shots.Clear();
                Presses.Clear();
                Sizes.Clear();
                Rises.Clear();
            }
        }

        /// <summary>
        /// _summarise: the cell's numbers, for each family and for all the presses together (the kills apart); for the drag
        /// families also by the drag's size (SIZE_BAND bands: [presses, with a head hit, head hits]). `k`: the assist's
        /// strength in the row (0 with it off), `interval` and `auto` the gun's.
        /// </summary>
        public static GDict Summarise(Cell cell, string gun, string distS, double realD, string target, string assist,
            double k, double interval, bool auto)
        {
            var fam = new Dictionary<string, Tally>();
            var famOrder = new List<string>();
            foreach (IList<string> names in new IList<string>[] { ThumbCore.FAMILIES, ThumbCore.KILL_FAMILIES, ThumbCore.GESTURES })
                foreach (string f in names)
                {
                    fam[f] = new Tally();
                    famOrder.Add(f);
                }
            var all = new Tally();
            var perPress = new Dictionary<long, long[]>();           // press id -> [shots, heads]
            var perPressFam = new Dictionary<long, string>();
            var perPressOrder = new List<long>();
            foreach (Shot s in cell.Shots)
            {
                Tally[] rows = cell.HasPress(s.P) ? new[] { fam[s.F], all } : new[] { fam[s.F] };
                bool hit = s.Z != "miss";
                bool head = s.Z == "head";
                foreach (Tally r in rows)
                {
                    r.Shots += 1;
                    r.Hits += hit ? 1 : 0;
                    r.Heads += head ? 1 : 0;
                    r.DragHeads += s.G ? 1 : 0;
                    r.Dealt += s.D;
                    if (s.I == 0)
                    {
                        r.FirstShots += 1;
                        r.FirstHits += hit ? 1 : 0;
                        r.FirstHeads += head ? 1 : 0;
                    }
                    else
                    {
                        r.LaterShots += 1;
                        r.LaterHits += hit ? 1 : 0;
                        r.LaterHeads += head ? 1 : 0;
                    }
                    if (head && s.G)
                    {
                        // (the drag headshot's: drag_heads)
                    }
                    else if (head && s.X > HEAD_OFF)
                        r.HeadsOff += 1;            // a head hit with the crosshair's ray clear of the head: the spread
                    else if (head)
                        r.HeadsAim += 1;            // a head hit with the crosshair's ray on the head
                }
                if (!perPress.TryGetValue(s.P, out long[] pp))
                {
                    pp = new long[2];
                    perPress[s.P] = pp;
                    perPressFam[s.P] = s.F;
                    perPressOrder.Add(s.P);
                }
                pp[0] += 1;
                pp[1] += head ? 1 : 0;
            }
            foreach (KeyValuePair<long, string> press in cell.Presses)
            {
                string f = press.Value;
                long h = perPress.TryGetValue(press.Key, out long[] pp) ? pp[1] : 0;
                foreach (Tally r in new[] { fam[f], all })
                {
                    r.Presses += 1;
                    r.Hist[Math.Min(h, 3)] += 1;
                    r.Head1 += h >= 1 ? 1 : 0;
                    r.MaxHeads = Math.Max(r.MaxHeads, h);
                }
                if (cell.Rises.TryGetValue(press.Key, out List<object> rise))
                    fam[f].Rises.Add(rise);
                double size = cell.Sizes.TryGetValue(press.Key, out double sz) ? sz : 0.0;
                if (size > 0.0)
                {
                    string key = BandKey(size);
                    var band = (List<object>)fam[f].Bands.Get(key, null) ?? new List<object> { 0L, 0L, 0L };
                    band[0] = (long)band[0] + 1;
                    band[1] = (long)band[1] + (h >= 1 ? 1 : 0);
                    band[2] = (long)band[2] + h;
                    fam[f].Bands[key] = band;
                }
            }
            foreach (long pid in perPressOrder)
            {
                if (cell.HasPress(pid))
                    continue;
                Tally r = fam[perPressFam[pid]];
                r.Presses += 1;
                r.Head1 += perPress[pid][1] >= 1 ? 1 : 0;
            }
            var famOut = new GDict();
            foreach (string f in famOrder)
                if (fam[f].Shots != 0 || fam[f].Presses != 0)
                    famOut.Add(f, fam[f].ToVariant());
            return new GDict
            {
                { "gun", gun }, { "dist", GStr.ToFloat(distS) }, { "real_d", GMath.Snapped(realD, 0.1) }, { "target", target },
                { "assist", assist }, { "k", GMath.Snapped(k, 0.001) }, { "interval", interval }, { "auto", auto },
                { "all", all.ToVariant() }, { "fam", famOut },
            };
        }

        /// <summary>A drag's band: str(int(size / SIZE_BAND) * roundi(SIZE_BAND * 100)), "15" for 0.15-0.2.</summary>
        public static string BandKey(double size) =>
            ((long)(size / SIZE_BAND) * GMath.Roundi(SIZE_BAND * 100.0)).ToString(System.Globalization.CultureInfo.InvariantCulture);

        /// <summary>The row's "k": the assist's strength, clamped to 0..1, with the assist on; 0 with it off.</summary>
        public static double RowK(bool assistOn, double strength) => assistOn ? GMath.Clampf(strength, 0.0, 1.0) : 0.0;

        /// <summary>
        /// _theory for one zone: the fewest shots (a shell's pellets all on) that take KILL_HP through the armour (`cut`:
        /// HELMET_REDUCTION on the head, VEST_REDUCTION on the body) when one pellet does `damageAt` x `zoneMult` x
        /// `penMult`, and how long they take from the first (reloads included): [shots, seconds, a shot's damage].
        /// </summary>
        public static void TheoryZone(double damageAt, double zoneMult, double penMult, double cut, long pellets, long mag,
            double interval, double reload, out long shots, out double seconds, out double dmg)
        {
            double per = GMath.Roundf(damageAt * zoneMult * penMult * (1.0 - cut));
            double hit = per * pellets;
            long n = (long)Math.Ceiling(KILL_HP / Math.Max(hit, 1.0));
            long magazine = Math.Max(mag, 1);
            shots = n;
            seconds = GMath.Snapped((n - 1) * interval + Math.Floor((n - 1) / (double)magazine) * reload, 0.001);
            dmg = hit;
        }

        /// <summary>_theory's Dictionary from both zones' numbers.</summary>
        public static GDict Theory(long bodyShots, double bodyS, double bodyDmg, long headShots, double headS, double headDmg) =>
            new GDict
            {
                { "body_shots", bodyShots }, { "body_s", bodyS }, { "body_dmg", bodyDmg },
                { "head_shots", headShots }, { "head_s", headS }, { "head_dmg", headDmg },
            };

        /// <summary>A timed kill's time: snappedf((the tick the damage reached KILL_HP - the first shot's) / 60, 0.001).</summary>
        public static double KillTime(long firstTick, long killedTick) => GMath.Snapped((killedTick - firstTick) / 60.0, 0.001);

        /// <summary>The row's "speed": game seconds a wall second (snapped to 0.01).</summary>
        public static double Speed(double gameS, double wallS) => GMath.Snapped(gameS / Math.Max(wallS, 0.001), 0.01);

        /// <summary>A cell's JSON line (JSON.stringify(row): keys sorted, 14 digits).</summary>
        public static string JsonLine(GDict row) => GodotJson.Stringify(row);

        /// <summary>The LAB line of a played cell (`realD`: the distance as measured, before the row's snap).</summary>
        public static string LabLine(GDict row, string distS, double realD, long kills)
        {
            var all = (GDict)row["all"];
            var fam = (GDict)row["fam"];
            var sl = (GDict)fam.Get("sloppy", null) ?? Blank();
            var ttk = (GDict)row["ttk"];
            var theory = (GDict)row["theory"];
            var hold = (List<object>)ttk["hold"];
            var drag = (List<object>)ttk["drag"];
            return GStr.Format("LAB %s %sm(%.1f) %s assist=%s: %d shots %d hits %d head (%.1f %%); first %d/%d head, later %d/%d hits (%.1f %%); sloppy >=1 head %d/%d, %.2f head/press; drag headshots %d; ttk hold %s drag %s (kills %d/%d, %d/%d); theory body %.2f s head %.2f s; speed x%.1f",
                row["gun"], distS, realD, row["target"], row["assist"], all["shots"], all["hits"], all["heads"],
                100.0 * GV.Int(all["heads"]) / Math.Max(GV.Int(all["hits"]), 1.0),
                all["first_heads"], all["first_shots"], all["later_heads"], all["later_hits"],
                100.0 * GV.Int(all["later_heads"]) / Math.Max(GV.Int(all["later_hits"]), 1.0),
                sl["head1"], sl["presses"], GV.Float(sl["heads"]) / Math.Max(GV.Float(sl["presses"]), 1.0),
                all["drag_heads"], GV.Str(hold), GV.Str(drag), (long)hold.Count, kills, (long)drag.Count, kills,
                GV.Float(theory["body_s"]), GV.Float(theory["head_s"]), GV.Float(row["speed"]));
        }

        /// <summary>A press's entry in a cell's fingerprint: [number in the cell, family, its plan's hash, where the target
        /// stood along its run, which way it ran, its shots (-1 for a timed kill)].</summary>
        public static List<object> FpEntry(long n, string family, long plan, List<object> start, long shots) =>
            new List<object> { n, family, plan, start[0], start[1], shots };

        /// <summary>_compare's verdict on a cell's second play: the first press that differs (its first five entries; -1:
        /// none; a missing press differs) and how many presses had other shots.</summary>
        public static void Compare(List<object> fa, List<object> fb, out int diff, out int shotsDiff)
        {
            diff = -1;
            shotsDiff = 0;
            int n = Math.Max(fa.Count, fb.Count);
            for (int i = 0; i < n; i++)
            {
                if (i >= fa.Count || i >= fb.Count)
                {
                    diff = diff < 0 ? i : diff;
                    break;
                }
                var a = (List<object>)fa[i];
                var b = (List<object>)fb[i];
                if (!SameHead(a, b) && diff < 0)
                    diff = i;
                if (GV.Int(a[5]) != GV.Int(b[5]))
                    shotsDiff += 1;
            }
        }

        // (Array == Array on slice(0, 5): the same types and values, item by item)
        static bool SameHead(List<object> a, List<object> b)
        {
            for (int i = 0; i < 5; i++)
                if (!Equals(a[i], b[i]))
                    return false;
            return true;
        }

        /// <summary>The LAB REPEAT line: a cell's two plays side by side.</summary>
        public static string RepeatLine(string gun, string distS, string target, string assist, int presses, int diff,
            int shotsDiff, GDict first, GDict again)
        {
            var ra = (GDict)first["all"];
            var rb = (GDict)again["all"];
            var ta = (GDict)first["ttk"];
            var tb = (GDict)again["ttk"];
            return GStr.Format("LAB REPEAT %s %sm %s assist=%s: %s; presses with other shots %d; shots %d/%d hits %d/%d head %d/%d; ttk hold %s/%s drag %s/%s",
                gun, distS, target, assist,
                diff < 0 ? GStr.Format("the same %d presses", (long)presses) : GStr.Format("PRESS %d DIFFERS", (long)diff), (long)shotsDiff,
                GV.Int(ra["shots"]), GV.Int(rb["shots"]), GV.Int(ra["hits"]), GV.Int(rb["hits"]), GV.Int(ra["heads"]), GV.Int(rb["heads"]),
                GV.Str(ta["hold"]), GV.Str(tb["hold"]), GV.Str(ta["drag"]), GV.Str(tb["drag"]));
        }

        /// <summary>The LAB REPEAT MISMATCH line: the first press that differs, as each play had it ("-": none).</summary>
        public static string MismatchLine(int diff, List<object> fa, List<object> fb) =>
            GStr.Format("LAB REPEAT MISMATCH press %d: first %s, again %s", (long)diff,
                diff < fa.Count ? GV.Str(fa[diff]) : "-", diff < fb.Count ? GV.Str(fb[diff]) : "-");
    }

    /// <summary>
    /// tools/qa/aim_lab.sh (pin 0f78631), its engine-free half: the lab gun by gun, each in its own run (a run that
    /// breaks costs one gun), its line for each gun and its verdict, then the tables (tools/qa/aim_lab_report.py, the
    /// Godot tree's tool) over the guns' JSON lines. A measuring tool: it fails only on a run that breaks (a script error,
    /// a crash, no DONE line, a run that measured no cell), never on the numbers. The runs: AimLabTests.EveryGunInItsOwnRun.
    /// </summary>
    public static class AimLabSh
    {
        /// <summary>LW_LAB_TIMEOUT's default: `timeout "${LW_LAB_TIMEOUT:-3600}"` (s, per gun).</summary>
        public const double TIMEOUT_S = 3600.0;

        /// <summary>The guns: the ones given (aim_lab.sh's arguments, here a blank-separated list), else every pickable
        /// gun (`grep -m1 '^const PICKABLE' scripts/weapons.gd`).</summary>
        public static List<string> Guns(string given, IEnumerable<string> pickable)
        {
            var guns = new List<string>();
            if (!string.IsNullOrEmpty(given))
                guns.AddRange(given.Split(new[] { ' ', '\t', '\n' }, StringSplitOptions.RemoveEmptyEntries));
            if (guns.Count == 0)
                guns.AddRange(pickable);
            return guns;
        }

        /// <summary>
        /// timeout(1)'s duration from LW_LAB_TIMEOUT (unset or empty: TIMEOUT_S): seconds, or a number with s, m, h or d;
        /// 0 is no limit. Null for what timeout(1) refuses ("invalid time interval": every gun's run fails).
        /// </summary>
        public static double? Timeout(string given)
        {
            if (string.IsNullOrEmpty(given))
                return TIMEOUT_S;
            double unit = 1.0;
            string n = given;
            switch (given[given.Length - 1])
            {
                case 's': unit = 1.0; n = given.Substring(0, given.Length - 1); break;
                case 'm': unit = 60.0; n = given.Substring(0, given.Length - 1); break;
                case 'h': unit = 3600.0; n = given.Substring(0, given.Length - 1); break;
                case 'd': unit = 86400.0; n = given.Substring(0, given.Length - 1); break;
            }
            if (n.Length == 0 || !GStr.IsValidFloat(n) || n.IndexOf('e') >= 0 || n.IndexOf('E') >= 0)
                return null;
            double v = GStr.ToFloat(n);
            if (double.IsNaN(v) || double.IsInfinity(v) || v < 0.0)
                return null;
            return v * unit;
        }

        /// <summary>`grep -c "SCRIPT ERROR"` over the gun's log: the lines that hold it.</summary>
        public static int ScriptErrors(IEnumerable<string> log)
        {
            int n = 0;
            foreach (string line in log)
                if (line != null && line.IndexOf("SCRIPT ERROR", StringComparison.Ordinal) >= 0)
                    n++;
            return n;
        }

        /// <summary>`grep -o "AIM LAB DONE.*" | tail -1`: in the last line that holds it, the text from there to the
        /// line's end; null when no line does (the gun's line then says NO DONE LINE).</summary>
        public static string DoneLine(IEnumerable<string> log)
        {
            string done = null;
            foreach (string line in log)
            {
                int at = line == null ? -1 : line.IndexOf("AIM LAB DONE", StringComparison.Ordinal);
                if (at >= 0)
                    done = line.Substring(at);
            }
            return done;
        }

        /// <summary>The gun's line: "$gun: exit=$rc script_errors=$errs ${done_line:-NO DONE LINE} ($secs s)".</summary>
        public static string GunLine(string gun, int rc, int errs, string doneLine, long secs) =>
            GStr.Format("%s: exit=%d script_errors=%d %s (%d s)", gun, (long)rc, (long)errs,
                string.IsNullOrEmpty(doneLine) ? "NO DONE LINE" : doneLine, secs);

        /// <summary>The gun's run broke: it did not exit 0, a SCRIPT ERROR is in its log, or it has no DONE line.</summary>
        public static bool Broke(int rc, int errs, string doneLine) => rc != 0 || errs != 0 || string.IsNullOrEmpty(doneLine);

        /// <summary>`case "$done_line" in *"cells=0 "*)`: the run measured no cell (its own line, and a fail).</summary>
        public static bool NoCell(string doneLine) => doneLine != null && doneLine.IndexOf("cells=0 ", StringComparison.Ordinal) >= 0;

        public static string NoCellLine(string gun) => gun + ": no cell measured";

        /// <summary>
        /// The last line: with JSON lines in the folder, where the tables go (aim_lab.sh writes them with
        /// tools/qa/aim_lab_report.py, the Godot tree's tool, which the port does not run: the line says how);
        /// else "report: none (no gun wrote a row)", a fail.
        /// </summary>
        public static string ReportLine(string outDir, bool rows) => rows
            ? "report: " + outDir + "/report.txt (python3 tools/qa/aim_lab_report.py " + outDir + "/*.jsonl > " + outDir + "/report.txt)"
            : "report: none (no gun wrote a row)";
    }
}
