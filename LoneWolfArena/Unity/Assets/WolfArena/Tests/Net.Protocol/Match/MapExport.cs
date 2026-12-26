// mapslot lane, tests only: Assets/WolfArena/Tests/Net.Protocol/Match/MapExport.cs. THE ONE EXPORTER of a map of the game: from
// its data on the phone (Core.Rules.Map.Maps) to the match server's files,
//   server/match/src/core/gen/map_<name>.js      the map's list (world.js and rules.js read it): its boxes, spawn barriers,
//                                                starts, zone and the ground its covers stand on;
//   server/match/test/goldens/<name>_motion.json a fighter driven by fixed inputs through that map by the phone's own movement
//                                                (FighterMotion): its state after every tick, for the server's motion.js to
//                                                follow (server/match/test/motion.test.mjs).
// MapExportTests holds both files against the game, and with WA_WRITE_FROM_UNITY=1 writes them:
//   WA_WRITE_FROM_UNITY=1 Tools/dotnet_test.sh "FullyQualifiedName~MapExportTests"
// CARGO CAGE's two files stay the ones the Godot game itself wrote (tools/match/make_match_data.gd): this exporter's text of
// the same numbers is that list byte for byte, and the phone's movement follows its movement file too.
//
// The text is that generator's (_json, _plain): tabs, a list of plain values on one line, every number in the fewest digits
// that read back exactly; a movement file's rows to a micrometre.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using WolfArena.Core;
using WolfArena.Core.Rules.Map;
using WolfArena.Core.Rules.Motion;

namespace WolfArena.Net.Protocol.Tests.Match
{
    internal static class MapExport
    {
        /// What rules.js and world.js call the space of a list's numbers.
        const string SPACE = "godot (right-handed, -Z forward, Y up, metres, radians)";
        const string BOX_NOTE = "c: centre, h: half size along the box's own axes ax, ay, az (world space, single precision)";

        // ------------------------------------------------------------------------------------------- the list

        /// The match server's list of `map` as an object, its keys in the file's order.
        public static GDict List(MapData map, string source)
        {
            var o = new GDict();
            o["space"] = SPACE;
            o["source"] = source;
            o["box_note"] = BOX_NOTE;
            o["map"] = (long)map.Id;
            o["map_name"] = map.Name;
            o["constants"] = new GDict { ["HX"] = (double)map.HX, ["HZ"] = (double)map.HZ, ["ZONE_START_R"] = (double)map.ZoneStartRadius };
            o["map_rect"] = Row(map.Rect);
            o["spawn_a"] = Row(map.SpawnA);
            o["spawn_a_yaw"] = map.SpawnAYaw;
            o["spawn_b"] = Row(map.SpawnB);
            o["spawn_b_yaw"] = map.SpawnBYaw;
            o["zone_center"] = Row(map.ZoneCenter);
            o["zone_start_radius"] = (double)map.ZoneStartRadius;
            var obstacles = new List<object>();
            foreach (GRect2 r in map.Obstacles)
                obstacles.Add(Row(r));
            o["obstacles"] = obstacles;
            var boxes = new List<object>();
            var barriers = new List<object>();
            foreach (MapBox b in map.Boxes)
                (b.Barrier ? barriers : boxes).Add(new GDict {
                    ["c"] = Row(b.Cx, b.Cy, b.Cz), ["h"] = Row(b.Hx, b.Hy, b.Hz),
                    ["ax"] = Row(b.Xx, b.Xy, b.Xz), ["ay"] = Row(b.Yx, b.Yy, b.Yz), ["az"] = Row(b.Zx, b.Zy, b.Zz),
                });
            o["boxes"] = boxes;
            o["barriers"] = barriers;
            return o;
        }

        /// A module of the match server that exports `data`, under the comment lines `head`.
        public static string Module(string[] head, GDict data)
        {
            var text = new StringBuilder();
            foreach (string line in head)
                text.Append("// ").Append(line).Append('\n');
            text.Append("export default ");
            Write(text, data, "", false);
            return text.Append(";\n").ToString();
        }

        /// A movement file's text.
        public static string Json(GDict data)
        {
            var text = new StringBuilder();
            Write(text, data, "", false);
            return text.Append('\n').ToString();
        }

        // ------------------------------------------------------------------------------------------- reading them again

        /// The data of such a file (from `at` on): objects as GDict, lists as List, texts, a number without a point as long and
        /// every other as the double it was written from. (Godot's own reader, GodotJson, may be one off in a number's last place.)
        public static object Parse(string text, int at = 0)
        {
            object v = Value(text, ref at);
            Space(text, ref at);
            if (at < text.Length && text[at] != ';')
                throw new FormatException("more after the data, at " + GV.Str((long)at));
            return v;
        }

        static void Space(string s, ref int at)
        {
            while (at < s.Length && (s[at] == ' ' || s[at] == '\n' || s[at] == '\t'))
                at++;
        }

        static object Value(string s, ref int at)
        {
            Space(s, ref at);
            if (s[at] == '{' || s[at] == '[')
            {
                bool named = s[at] == '{';
                var o = new GDict();
                var list = new List<object>();
                at++;
                for (Space(s, ref at); s[at] != '}' && s[at] != ']'; Space(s, ref at))
                {
                    if (s[at] == ',')
                    {
                        at++;
                        continue;
                    }
                    if (!named)
                    {
                        list.Add(Value(s, ref at));
                        continue;
                    }
                    var name = (string)Value(s, ref at);
                    Space(s, ref at);
                    if (s[at++] != ':')
                        throw new FormatException("no value for " + name);
                    o[name] = Value(s, ref at);
                }
                at++;
                return named ? (object)o : list;
            }
            int from = at;
            if (s[at] == '"')
            {
                at = s.IndexOf('"', at + 1) + 1;
                return s.Substring(from + 1, at - from - 2);
            }
            while (at < s.Length && (char.IsDigit(s[at]) || s[at] == '-' || s[at] == '+' || s[at] == '.' || s[at] == 'e'))
                at++;
            return Number(s.Substring(from, at - from));
        }

        static object Number(string t)
        {
            if (t.IndexOf('.') < 0 && t.IndexOf('e') < 0)
                return long.Parse(t, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
            double v = double.Parse(t, NumberStyles.Float, CultureInfo.InvariantCulture);
            // (a runtime's reader may be one off in the last place too: the number is the one that is written so)
            foreach (long off in new long[] { 0, 1, -1 })
            {
                double near = v == 0.0 ? v : BitConverter.Int64BitsToDouble(BitConverter.DoubleToInt64Bits(v) + off);
                if (Plain(near, false) == t)
                    return near;
            }
            return v;
        }

        static List<object> Row(params double[] v)
        {
            var row = new List<object>(v.Length);
            foreach (double x in v)
                row.Add((double)(float)x);
            return row;
        }

        static List<object> Row(GVec3 v) => Row(v.x, v.y, v.z);

        static List<object> Row(GRect2 r) => Row(r.position.x, r.position.y, r.size.x, r.size.y);

        // make_match_data.gd _json: `rounded` under "first" and "ticks"
        static void Write(StringBuilder text, object v, string indent, bool rounded)
        {
            string inner = indent + "\t";
            if (v is GDict o)
            {
                bool first = true;
                foreach (KeyValuePair<string, object> kv in o)
                {
                    text.Append(first ? "{\n" : ",\n").Append(inner).Append('"').Append(kv.Key).Append("\": ");
                    first = false;
                    Write(text, kv.Value, inner, rounded || kv.Key == "first" || kv.Key == "ticks");
                }
                text.Append(first ? "{}" : "\n" + indent + "}");
                return;
            }
            if (v is List<object> list)
            {
                if (!list.Exists(e => e is GDict || e is List<object>))
                {
                    text.Append('[');
                    for (int i = 0; i < list.Count; i++)
                        text.Append(i == 0 ? "" : ", ").Append(Plain(list[i], rounded));
                    text.Append(']');
                    return;
                }
                for (int i = 0; i < list.Count; i++)
                {
                    text.Append(i == 0 ? "[\n" : ",\n").Append(inner);
                    Write(text, list[i], inner, rounded);
                }
                text.Append('\n').Append(indent).Append(']');
                return;
            }
            text.Append(Plain(v, rounded));
        }

        // make_match_data.gd _plain: JSON.stringify in full precision, a row's number to six places
        static string Plain(object v, bool rounded)
        {
            if (!rounded || !(v is double d))
                return GodotJson.Stringify(v, "", false, true);
            string t = GStr.Num(d, 6);
            return t == "-0" ? "0" : t;
        }

        // ------------------------------------------------------------------------------------------- the movement

        /// A movement file's columns (make_match_data.gd ROW_COLUMNS, which replay.mjs reads).
        static readonly string[] COLUMNS = { "x", "y", "z", "vx", "vy", "vz", "floor", "fnx", "fny", "fnz", "stance", "sprint" };
        const int SETTLE = 20;                  // ticks at the start before a run's first row
        const int WANDER_TICKS = 200;           // each wandering run
        const int WANDERS = 8;
        const ulong SEED = 20261225;

        /// One run of a movement file: a start on the floor, a look, and inputs, each [tick, kind, args...] just before that tick
        /// (the match server's kinds: move x y, sprint 0/1, jump, crouch, prone, yaw a).
        public sealed class Run
        {
            public string Name;
            public GVec3 Start;
            public double Yaw;
            public int Ticks;
            public List<object[]> Inputs = new List<object[]>();
        }

        /// A run by its place: it looks along `yaw` and does `inputs`.
        public static Run At(string name, double x, double y, double z, double yaw, int ticks, params object[][] inputs) =>
            new Run { Name = name, Start = new GVec3((float)x, (float)y, (float)z), Yaw = yaw, Ticks = ticks, Inputs = new List<object[]>(inputs) };

        public static object[] In(int tick, string kind, params double[] args)
        {
            var e = new object[2 + args.Length];
            e[0] = (long)tick;
            e[1] = kind;
            for (int i = 0; i < args.Length; i++)
                e[2 + i] = args[i];
            return e;
        }

        /// Runs that wander over the hall's floor, drawn from a fixed seed (make_match_data.gd's draws).
        public static List<Run> Wanders(MapData map)
        {
            var rng = new Pcg32(SEED);
            var runs = new List<Run>();
            MotionWorld world = MapWorld.Build(map);
            for (int tries = 0; runs.Count < WANDERS && tries < 400; tries++)
            {
                var run = new Run { Name = "wander_" + GV.Str((long)runs.Count), Ticks = WANDER_TICKS };
                run.Start = new GVec3((float)rng.RandfRange(-map.HX + 1.0, map.HX - 1.0), 0f, (float)rng.RandfRange(-map.HZ + 1.0, map.HZ - 1.0));
                if (!Clear(world, run.Start))
                    continue;
                for (int t = 0; t < WANDER_TICKS; t += (int)rng.RandiRange(25, 60))
                {
                    double a = rng.Randf() * Math.PI * 2.0;
                    double push = rng.Randf() < 0.6 ? 1.0 : rng.RandfRange(0.2, 0.9);
                    run.Inputs.Add(In(t, "move", Milli(Math.Sin(a) * push), Milli(Math.Cos(a) * push)));
                    if (rng.Randf() < 0.35)
                        run.Inputs.Add(In(t, "yaw", Milli(rng.RandfRange(-Math.PI, Math.PI))));
                    if (rng.Randf() < 0.3)
                        run.Inputs.Add(In(t, "sprint", rng.Randf() < 0.7 ? 1.0 : 0.0));
                    double extra = rng.Randf();
                    int at = t + (int)rng.RandiRange(0, 20);
                    if (at < WANDER_TICKS && extra < 0.40)
                        run.Inputs.Add(In(at, extra < 0.25 ? "jump" : extra < 0.35 ? "crouch" : "prone"));
                }
                run.Yaw = Milli(rng.RandfRange(-Math.PI, Math.PI));
                runs.Add(run);
            }
            return runs;
        }

        static double Milli(double v) => Math.Round(v * 1000.0) / 1000.0;

        // whether a standing body has room at `at`: it settles there and stays
        static bool Clear(MotionWorld world, GVec3 at)
        {
            FighterMotionState s = Settled(world, at, 0.0);
            return s.OnFloor && Math.Abs(s.Position.y - at.y) < 0.02 && Math.Abs(s.Position.x - at.x) + Math.Abs(s.Position.z - at.z) < 0.001;
        }

        static FighterMotionState Settled(MotionWorld world, GVec3 at, double yaw)
        {
            FighterMotionState s = FighterMotion.Spawn(new GVec3(at.x, at.y + 0.02f, at.z), yaw, world);
            for (int i = 0; i < SETTLE; i++)
                s = FighterMotion.Step(s, world);
            return s;
        }

        /// `run` on `world`: its first row (after the settling) and the rows it goes through from there. The first row is the
        /// file's, six places: what is written is what the run was driven from.
        public static (double[] First, List<double[]> Ticks) Drive(MotionWorld world, Run run)
        {
            double[] first = Array.ConvertAll(RowOf(Settled(world, run.Start, run.Yaw)), v => Math.Round(v * 1e6) / 1e6);
            FighterMotionState s = From(first, run.Yaw, world);
            return (first, Drive(world, ref s, run.Inputs, run.Ticks));
        }

        // the state of a file's first row
        static FighterMotionState From(double[] first, double yaw, MotionWorld world)
        {
            var s = FighterMotion.Spawn(new GVec3((float)first[0], (float)first[1], (float)first[2]), yaw, world);
            s.Velocity = new GVec3((float)first[3], (float)first[4], (float)first[5]);
            s.OnFloor = first[6] == 1.0;
            s.FloorNormal = new GVec3((float)first[7], (float)first[8], (float)first[9]);
            if (first[10] != 0.0)
                throw new ArgumentException("a run starts standing");
            s.Sprinting = first[11] == 1.0;
            s.PeakY = s.Position.y;
            s.WasAir = !s.OnFloor;
            return s;
        }

        /// A fighter moves at the speeds the movement file `data` was recorded with, until the answer is disposed.
        public static IDisposable SpeedsOf(GDict data)
        {
            var c = (GDict)data["constants"];
            return FighterMotion.Speeds(GV.Float(c["RUN_SPEED"]), GV.Float(c["SPRINT_SPEED"]), GV.Float(c["CROUCH_SPEED"]),
                GV.Float(c["PRONE_SPEED"]), GV.Float(c["ADS_MULT"]), GV.Float(c.Get("WALK_DEFLECT", 0.45)));    // (the older files do not name it)
        }

        /// A run of a movement file driven again on `world` from its own first row, as the match server's replay.mjs does it.
        public static List<double[]> Replay(MotionWorld world, GDict run)
        {
            FighterMotionState s = From(((List<object>)run["first"]).ConvertAll(GV.Float).ToArray(), GV.Float(run["yaw"]), world);
            var inputs = new List<object[]>();
            foreach (object e in (List<object>)run["inputs"])
            {
                object[] input = ((List<object>)e).ToArray();
                for (int i = 2; i < input.Length; i++)
                    input[i] = GV.Float(input[i]);
                inputs.Add(input);
            }
            return Drive(world, ref s, inputs, ((List<object>)run["ticks"]).Count);
        }

        /// The rows of `ticks` ticks from `s` on, as the match server's replay.mjs makes them: one tick with nothing asked,
        /// then each tick's inputs and its step.
        public static List<double[]> Drive(MotionWorld world, ref FighterMotionState s, List<object[]> inputs, int ticks)
        {
            var rows = new List<double[]>(ticks);
            s = FighterMotion.Step(s, world);
            for (int t = 0; t < ticks; t++)
            {
                foreach (object[] e in inputs)
                    if ((long)e[0] == t)
                        Apply(ref s, world, e);
                s = FighterMotion.Step(s, world);
                rows.Add(RowOf(s));
            }
            return rows;
        }

        static void Apply(ref FighterMotionState s, MotionWorld world, object[] e)
        {
            switch ((string)e[1])
            {
                case "move": s.MoveDir = new GVec2((float)(double)e[2], (float)(double)e[3]); break;
                case "sprint": FighterMotion.SetSprint(ref s, (double)e[2] != 0.0, false); break;
                case "jump": FighterMotion.DoJump(ref s); break;
                case "crouch": FighterMotion.ToggleCrouch(ref s, world); break;
                case "prone": FighterMotion.ToggleProne(ref s, world); break;
                case "yaw": s.AimYaw = (double)e[2]; break;
                default: throw new ArgumentException("an input no run knows: " + e[1]);
            }
        }

        static double[] RowOf(in FighterMotionState s) => new double[] {
            s.Position.x, s.Position.y, s.Position.z, s.Velocity.x, s.Velocity.y, s.Velocity.z, s.OnFloor ? 1 : 0,
            s.OnFloor ? s.FloorNormal.x : 0, s.OnFloor ? s.FloorNormal.y : 0, s.OnFloor ? s.FloorNormal.z : 0, (int)s.Stance, s.Sprinting ? 1 : 0,
        };

        /// A movement file of `runs` on `map` as the phone moves (the spawn barriers down).
        public static GDict Movement(MapData map, string list, IReadOnlyList<Run> runs)
        {
            MotionWorld world = MapWorld.Build(map);
            var o = new GDict();
            o["space"] = SPACE;
            o["source"] = "Core.Rules/Motion/FighterMotion.cs, the phone's own movement, on " + map.Name + " (" + list + "'s boxes; the barriers off)";
            o["input_note"] = "inputs: [tick, kind, args...], applied in order just before tick `tick`: move x y = the stick; sprint 0/1; jump; crouch and prone, each on and off; yaw a = the look";
            // (played again at these, whatever the game's speeds are by then: SpeedsOf, the server's replay.mjs)
            o["constants"] = new GDict {
                ["RUN_SPEED"] = FighterMotion.RUN_SPEED, ["SPRINT_SPEED"] = FighterMotion.SPRINT_SPEED, ["CROUCH_SPEED"] = FighterMotion.CROUCH_SPEED,
                ["PRONE_SPEED"] = FighterMotion.PRONE_SPEED, ["ADS_MULT"] = FighterMotion.ADS_MULT, ["WALK_DEFLECT"] = FighterMotion.WALK_DEFLECT,
            };
            var columns = new List<object>();
            columns.AddRange(COLUMNS);
            o["row_columns"] = columns;
            o["row_note"] = "first: after " + GV.Str((long)SETTLE) + " settling ticks at the start; ticks[i]: after tick i; floor = on a floor, fn = its normal (0 off the floor), stance 0 STAND 1 CROUCH 2 PRONE, sprint = sprinting";
            var list2 = new List<object>();
            foreach (Run run in runs)
            {
                (double[] first, List<double[]> ticks) = Drive(world, run);
                var inputs = new List<object>();
                foreach (object[] e in run.Inputs)
                    inputs.Add(new List<object>(e));
                var rows = new List<object>();
                foreach (double[] r in ticks)
                    rows.Add(Whole(r));
                list2.Add(new GDict {
                    ["name"] = run.Name, ["start"] = Row(run.Start), ["yaw"] = run.Yaw, ["inputs"] = inputs, ["first"] = Whole(first), ["ticks"] = rows,
                });
            }
            o["runs"] = list2;
            return o;
        }

        // a row's flags are whole numbers in the file
        static List<object> Whole(double[] row)
        {
            var o = new List<object>(row.Length);
            for (int i = 0; i < row.Length; i++)
                o.Add(i == 6 || i >= 10 ? (object)(long)row[i] : row[i]);
            return o;
        }
    }
}
