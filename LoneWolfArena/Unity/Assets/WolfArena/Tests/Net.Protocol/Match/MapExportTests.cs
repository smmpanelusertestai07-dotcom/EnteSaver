// mapslot lane, tests only: Assets/WolfArena/Tests/Net.Protocol/Match/MapExportTests.cs. THE SAME MAPS on the phone and on the
// match server, held file by file (MapExport writes them; WA_WRITE_FROM_UNITY=1 with these tests makes them again):
//   - the server's list of a map (server/match/src/core/gen/map_*.js) is the phone's (Core.Rules.Map.Maps): CARGO CAGE's, which
//     the Godot game wrote, box for box and in the exporter's own text byte for byte; every other map's, the file itself;
//   - the movement files (server/match/test/goldens/*_motion.json): the phone's movement (FighterMotion) follows each one within
//     a millimetre and a centimetre a second, as the server's motion.js does (server/match/test/motion.test.mjs).
// Ignored where the server's code is neither beside this Unity project nor named by LW_SERVER_CODE (ServerCode).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Core.Rules.Map;
using WolfArena.Core.Rules.Motion;

namespace WolfArena.Net.Protocol.Tests.Match
{
    [Category("Golden")]
    public class MapExportTests
    {
        const double Within = 0.001;            // m and, times ten, m/s: motion.test.mjs's POS and VEL

        /// Whether this runtime works a float sum out wider than single precision: the Editor's Mono does, .NET and the phone's
        /// own runtime do not (FighterMotionTests has the same). There some more runs that graze an edge part from their file.
        static readonly bool WideFloats = SumOf(16777216f, 1f) != 0f;

        [MethodImpl(MethodImplOptions.NoInlining)]
        static float SumOf(float a, float b) => a + b - a;

        /// A map of the game's own: its files on the server, the text over its list, and the runs of its movement file.
        sealed class Exported
        {
            public int Map;
            public string List, Motion, Source;
            public MapExport.Run[] Runs;
            /// The runs the Editor's wider sums tip (WideFloats), each with the most it may part from the file.
            public Dictionary<string, double[]> WideEdges;
        }

        static readonly Exported[] MAPS =
        {
            new Exported {
                Map = Maps.CoachShed, List = "map_coach.js", Motion = "coach_motion.json",
                Source = "Core.Rules/Map/CoachShed.cs: every box of the hall, a piece and then its copy turned by half a turn",
                Runs = CoachRuns(),
                WideEdges = new Dictionary<string, double[]>(StringComparer.Ordinal) {
                    ["deck_off"] = new[] { 0.005, 0.01 }, ["wander_4"] = new[] { 0.005, 0.2 },
                },
            },
        };

        /// Where COACH SHED has something to meet: its ramps, doors and window, the decks' edges, what stands about, the start
        /// rooms' mouths; some of them on the turned copies.
        static MapExport.Run[] CoachRuns()
        {
            const double East = -Math.PI * 0.5, West = Math.PI * 0.5, South = Math.PI, North = 0.0;
            object[] go = MapExport.In(0, "move", 0, 1), sprint = MapExport.In(0, "sprint", 1);
            return new[] {
                MapExport.At("ramp_up", -13.4, 0, 1.1, East, 120, go),
                MapExport.At("ramp_up_east", 13.4, 0, -1.6, West, 120, go),
                MapExport.At("ramp_sprint_jump", -13.8, 0, 0.4, East, 120, sprint, go, MapExport.In(22, "jump")),
                MapExport.At("ramp_down", 8.6, 1.2, -1.1, East, 120, sprint, go),
                MapExport.At("ramp_side", -11.3, 0, 3.6, North, 120, go),
                MapExport.At("coach_ramp_up", -2.5, 0, 9.6, North, 120, go),
                MapExport.At("coach_ramp_edge", 1.0, 0, -9.2, South - 0.35, 120, go),
                MapExport.At("coach_door", -7.5, 1.2, 0.9, South, 120, go),
                MapExport.At("coach_door_frame", 8.3, 1.2, -1.2, North + 0.12, 120, sprint, go),
                MapExport.At("coach_end_door", -4.2, 1.2, 4.9, East, 120, go),
                MapExport.At("coach_window", -7.4, 1.2, 4.4, South, 90, go, MapExport.In(8, "jump")),
                MapExport.At("deck_off", 3.2, 1.2, 3.4, East, 120, sprint, go),
                MapExport.At("deck_load_jump", 0.2, 1.2, 5.2, East, 120, go, MapExport.In(6, "jump")),
                MapExport.At("platform_off", 1.0, 1.2, 1.2, West + 0.5, 140, sprint, go, MapExport.In(70, "yaw", 2.6)),
                MapExport.At("bins_jump", -17.6, 0, -3.4, West, 120, go, MapExport.In(9, "jump"), MapExport.In(50, "jump")),
                MapExport.At("tractor_corner", -13.6, 0, 5.2, West - 0.55, 120, go),
                MapExport.At("wheel_frame_jump", 9.2, 0, 9.4, West, 120, go, MapExport.In(12, "jump")),
                MapExport.At("sleepers_prone", 0.9, 0, 10.4, West - 0.3, 120, MapExport.In(0, "prone"), go),
                MapExport.At("start_a_out", -23, 0, 11, East, 150, sprint, go, MapExport.In(60, "yaw", -Math.PI * 0.25)),
                MapExport.At("start_b_corner", 23, 0, -9.4, 0.9, 120, MapExport.In(0, "move", 0.3, 1)),
            };
        }

        static List<MapExport.Run> RunsOf(Exported x)
        {
            var runs = new List<MapExport.Run>(x.Runs);
            runs.AddRange(MapExport.Wanders(Maps.Of(x.Map)));
            return runs;
        }

        // ------------------------------------------------------------------------------------------- the files

        // (.NET alone writes them: it rounds as the phone does)
        static bool Writes => Environment.GetEnvironmentVariable("WA_WRITE_FROM_UNITY") == "1" && !WideFloats;

        /// server/match/`path` (Ignored where the server's code is not there).
        static string Server(string path)
        {
            string tree = ServerCode.Tree();
            if (tree == null || !Directory.Exists(Path.Combine(tree, "server", "match")))
                Assert.Ignore("the server's code (LoneWolfArena/server) is neither beside this Unity project nor named by " + ServerCode.EnvName);
            return Path.Combine(tree, "server", "match", path);
        }

        static string ListFile(string name) => Server(Path.Combine("src", "core", "gen", name));

        static string MotionFile(string name) => Server(Path.Combine("test", "goldens", name));

        static string Read(string path)
        {
            Assert.That(File.Exists(path), Is.True, Path.GetFileName(path) + ": WA_WRITE_FROM_UNITY=1 writes it");
            return File.ReadAllText(path, new UTF8Encoding(false, true));
        }

        static void Store(string path, string text) => File.WriteAllText(path, text, new UTF8Encoding(false));

        // a list's comment lines and its object
        static (string[] Head, GDict Data) ReadList(string name)
        {
            string text = Read(ListFile(name));
            const string export = "export default ";
            int at = text.IndexOf(export, StringComparison.Ordinal);
            Assert.That(at, Is.GreaterThan(0), name);
            Assert.That(text.EndsWith(";\n", StringComparison.Ordinal), Is.True, name);
            string[] head = text.Substring(0, at).Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries).Select(l => l.Substring("// ".Length)).ToArray();
            object data = MapExport.Parse(text, at + export.Length);
            Assert.That(data, Is.InstanceOf<GDict>(), name);
            return (head, (GDict)data);
        }

        static double[] Nums(object row) => ((List<object>)row).Select(GV.Float).ToArray();

        // ------------------------------------------------------------------------------------------- the lists

        [Test]
        public void TheFirstArenasListIsTheOneThePhoneMovesThroughAndTheExporterWritesItByteForByte()
        {
            (string[] head, GDict data) = ReadList("map_cargo.js");
            Assert.That(MapExport.Module(head, data), Is.EqualTo(Read(ListFile("map_cargo.js"))), "the exporter's own text of the same numbers");
            MapData cargo = Maps.Of(Maps.CargoCage);
            Same(cargo, data, 1.5e-6);        // (the phone's table is rounded to a micrometre)
            Assert.That(NamesOf(MapExport.List(cargo, "")), Is.EqualTo(NamesOf(data)), "a list the exporter makes has the same fields, in the same order");
        }

        // a list's fields from the map's name on (before it: where the list comes from)
        static string[] NamesOf(GDict list)
        {
            var names = new List<string>();
            foreach (KeyValuePair<string, object> kv in list)
                names.Add(kv.Key);
            return names.SkipWhile(n => !string.Equals(n, "map_name", StringComparison.Ordinal)).ToArray();
        }

        [Test]
        public void EveryOtherMapsListIsTheGamesOwn()
        {
            Assert.That(MAPS.Select(x => x.Map), Is.EquivalentTo(Maps.Ids.Where(id => id != Maps.CargoCage)), "every map of the game goes to the server");
            foreach (Exported x in MAPS)
            {
                MapData map = Maps.Of(x.Map);
                string text = MapExport.Module(new[] {
                    "GENERATED from the game (Unity/Assets/WolfArena/Tests/Net.Protocol/Match/MapExport.cs): " + map.Name + "'s boxes.",
                    "Do not edit: change the map there and write the list again (its header says how).",
                }, MapExport.List(map, x.Source));
                if (Writes)
                    Store(ListFile(x.List), text);
                Assert.That(Read(ListFile(x.List)), Is.EqualTo(text), x.List + ": the server's list of " + map.Name);
                Same(map, ReadList(x.List).Data, 0.0);
            }
        }

        // every number the server reads of a map is the phone's, within `within`
        static void Same(MapData map, GDict list, double within)
        {
            void Near(double[] server, double[] phone, string what)
            {
                Assert.That(server.Length, Is.EqualTo(phone.Length), what);
                for (int i = 0; i < server.Length; i++)
                    Assert.That(server[i], Is.EqualTo(phone[i]).Within(within), map.Name + ": " + what);
            }
            Assert.That(list["map_name"], Is.EqualTo(map.Name));
            var constants = (GDict)list["constants"];
            Near(new[] { GV.Float(constants["HX"]), GV.Float(constants["HZ"]) }, new double[] { map.HX, map.HZ }, "the hall");
            Near(Nums(list["map_rect"]), new double[] { map.Rect.position.x, map.Rect.position.y, map.Rect.size.x, map.Rect.size.y }, "map_rect");
            Near(Nums(list["spawn_a"]), new double[] { map.SpawnA.x, map.SpawnA.y, map.SpawnA.z }, "spawn_a");
            Near(Nums(list["spawn_b"]), new double[] { map.SpawnB.x, map.SpawnB.y, map.SpawnB.z }, "spawn_b");
            Near(new[] { GV.Float(list["spawn_a_yaw"]), GV.Float(list["spawn_b_yaw"]) }, new[] { map.SpawnAYaw, map.SpawnBYaw }, "the starts' looks");
            Near(Nums(list["zone_center"]), new double[] { map.ZoneCenter.x, map.ZoneCenter.y, map.ZoneCenter.z }, "zone_center");
            Near(new[] { GV.Float(list["zone_start_radius"]) }, new double[] { map.ZoneStartRadius }, "zone_start_radius");
            var boxes = new List<object>((List<object>)list["boxes"]);
            int first = boxes.Count;
            boxes.AddRange((List<object>)list["barriers"]);
            Assert.That(boxes.Count, Is.EqualTo(map.Boxes.Length), map.Name + ": boxes and barriers");
            for (int i = 0; i < boxes.Count; i++)
            {
                MapBox b = map.Boxes[i];
                var o = (GDict)boxes[i];
                Assert.That(b.Barrier, Is.EqualTo(i >= first), map.Name + ": box " + i);
                Near(Nums(o["c"]), new[] { b.Cx, b.Cy, b.Cz }, "box " + i + "'s centre");
                Near(Nums(o["h"]), new[] { b.Hx, b.Hy, b.Hz }, "box " + i + "'s half size");
                Near(Nums(o["ax"]), new[] { b.Xx, b.Xy, b.Xz }, "box " + i + "'s x axis");
                Near(Nums(o["ay"]), new[] { b.Yx, b.Yy, b.Yz }, "box " + i + "'s y axis");
                Near(Nums(o["az"]), new[] { b.Zx, b.Zy, b.Zz }, "box " + i + "'s z axis");
            }
        }

        // ------------------------------------------------------------------------------------------- the movement files

        [Test]
        public void ThePhoneFollowsTheFirstArenasMovementFile()
        {
            // the runs that ride a box's edge or corner: the engine's own rounding tips them (motion.test.mjs EDGE_RUNS)
            var edges = new Dictionary<string, double[]>(StringComparer.Ordinal) {
                ["ramp_west_across"] = new[] { 0.005, 0.05 }, ["lean_north"] = new[] { 0.005, 0.2 }, ["lean_south"] = new[] { 0.005, 0.1 },
                ["pallet_low"] = new[] { 0.005, 0.05 }, ["pallet_cross"] = new[] { 0.05, 0.2 }, ["wander_2"] = new[] { 0.005, 0.05 },
                ["wander_7"] = new[] { 0.005, 0.1 },
                // and those where the phone's table, which is rounded to a micrometre, lands a step a tick earlier or later
                ["ramp_west_up"] = new[] { 0.005, 0.01 }, ["ramp_west_sprint_jump"] = new[] { 0.005, 0.01 }, ["container_top_off"] = new[] { 0.005, 0.01 },
                ["wander_0"] = new[] { 0.005, 0.01 },
            };
            if (WideFloats)
            {
                edges["ramp_east_up"] = new[] { 0.005, 0.01 };
                edges["pallet_low"] = new[] { 0.005, 0.1 };
                edges["pallet_cross"] = new[] { 0.05, 0.5 };
            }
            // (Godot's own runs, on its map without the pallets' steps, at the speeds of that day: motion_vectors.json's constants)
            var data = (GDict)MapExport.Parse(Read(MotionFile("map_motion.json")));
            data["constants"] = new GDict { ["RUN_SPEED"] = 4.6, ["SPRINT_SPEED"] = 5.5, ["CROUCH_SPEED"] = 1.6, ["PRONE_SPEED"] = 0.7, ["ADS_MULT"] = 0.7 };
            Follow(Maps.CargoCage, "map_motion.json", data, edges, steps: false);
        }

        [Test]
        public void AMovementFileTheExporterWritesReadsBackAsItWasDriven()
        {
            MapData map = Maps.Of(Maps.CargoCage);
            List<MapExport.Run> runs = MapExport.Wanders(map);
            string text = MapExport.Json(MapExport.Movement(map, "map_cargo.js", runs));
            List<GDict> back = Follow(map.Id, "the exporter's own", (GDict)MapExport.Parse(text), new Dictionary<string, double[]>());
            Assert.That(back.Select(run => (string)run["name"]), Is.EqualTo(runs.Select(run => run.Name)));
            Assert.That(MapExport.Json(MapExport.Movement(map, "map_cargo.js", MapExport.Wanders(map))), Is.EqualTo(text), "the same runs every time");
        }

        [Test]
        public void ThePhoneFollowsEveryOtherMapsMovementFileWhoseRunsAreTheGamesOwn()
        {
            foreach (Exported x in MAPS)
            {
                MapData map = Maps.Of(x.Map);
                List<MapExport.Run> runs = RunsOf(x);
                if (Writes)
                    Store(MotionFile(x.Motion), MapExport.Json(MapExport.Movement(map, x.List, runs)));
                List<GDict> written = Follow(x.Map, x.Motion, (GDict)MapExport.Parse(Read(MotionFile(x.Motion))), WideFloats ? x.WideEdges : new Dictionary<string, double[]>());
                Assert.That(written.Select(r => (string)r["name"]), Is.EqualTo(runs.Select(r => r.Name)), x.Motion);
                for (int i = 0; i < runs.Count; i++)
                {
                    Assert.That(Nums(written[i]["start"]), Is.EqualTo(new double[] { runs[i].Start.x, runs[i].Start.y, runs[i].Start.z }), runs[i].Name);
                    Assert.That(GV.Float(written[i]["yaw"]), Is.EqualTo(runs[i].Yaw), runs[i].Name);
                    Assert.That(((List<object>)written[i]["ticks"]).Count, Is.EqualTo(runs[i].Ticks), runs[i].Name);
                    Assert.That(((List<object>)written[i]["inputs"]).Count, Is.EqualTo(runs[i].Inputs.Count), runs[i].Name);
                }
            }
        }

        // the phone drives the runs of the movement file `data` (`file`) again, on the map as a match plays it (`steps`: with the
        // low steps round its pallets): within a millimetre of every row but for `edges`
        static List<GDict> Follow(int id, string file, GDict data, Dictionary<string, double[]> edges, bool steps = true)
        {
            using IDisposable speeds = MapExport.SpeedsOf(data);
            MotionWorld world = MapWorld.Build(Maps.Of(id), false, steps);
            var runs = ((List<object>)data["runs"]).Cast<GDict>().ToList();
            var problems = new List<string>();
            foreach (GDict run in runs)
            {
                string name = (string)run["name"];
                List<double[]> mine = MapExport.Replay(world, run);
                var rows = (List<object>)run["ticks"];
                double place = 0.0, speed = 0.0;
                int apart = -1;
                for (int t = 0; t < rows.Count; t++)
                {
                    double[] row = Nums(rows[t]);
                    double p = 0.0, v = 0.0;
                    for (int k = 0; k < 3; k++)
                    {
                        p = Math.Max(p, Math.Abs(row[k] - mine[t][k]));
                        v = Math.Max(v, Math.Abs(row[3 + k] - mine[t][3 + k]));
                    }
                    place = Math.Max(place, p);
                    speed = Math.Max(speed, v);
                    bool same = row[6] == mine[t][6] && row[10] == mine[t][10] && row[11] == mine[t][11];
                    if (apart < 0 && (p > Within || v > Within * 10.0 || !same))
                        apart = t;
                }
                double[] limit = edges.TryGetValue(name, out double[] e) ? e : new[] { Within, Within * 10.0 };
                if (place > limit[0] || speed > limit[1] || (e == null && apart >= 0))
                    problems.Add(name + ": " + GStr.Num(place, 5) + " m and " + GStr.Num(speed, 4) + " m/s apart, from tick " + GV.Str((long)apart));
            }
            Assert.That(problems, Is.Empty, file + " on " + Maps.Of(id).Name);
            return runs;
        }
    }
}
