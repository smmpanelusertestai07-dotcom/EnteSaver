using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using WolfArena.Core;
using WolfArena.Game;
using WolfArena.Game.World;
using static WolfArena.App.Tests.ArenaGolden;
using Object = UnityEngine.Object;

namespace WolfArena.App.Tests
{
    /// <summary>
    /// PlayMode (unity/arena STEP 2b): the TRAINING GROUND on the world lane's map, with the numbers the integrator asked
    /// for next to the greybox's (the log's "WolfArena test: ..." lines): the spawns (map_builder.gd's, as the greybox
    /// had them), the paths a bot gets on the arena's own baked navigation (the dump's spawn paths: spawn A to spawn B,
    /// spawn B to the centre; Godot's lengths from Goldens/World/nav_dump.json: Unity's path is Godot's, or shorter where
    /// Godot's search takes a longer way, as the world lane's MapNavMeshTests prove on the same mesh; then spawn B to the
    /// dummy's spot), the minimap left undrawn without
    /// graphics, and the Editor's frame time in this batch run with one physics tick a frame (no rendering: the scripts,
    /// the physics and the movement) on the map and then on the greybox. The phone's frame time, with the map's drawing,
    /// is the integrator's APK round.
    /// </summary>
    public class ArenaMapSceneTests
    {
        // the frames a measurement skips (the scene's first frames load and bake), then the frames it times
        const int WarmFrames = 30;
        const int TimedFrames = 240;

        static Dictionary<string, object> navDump;

        static Dictionary<string, object> NavDump => navDump ??= LoadWorld("nav_dump.json");

        [UnityTest]
        public IEnumerator TheTrainingGroundsSpawnsPathsAndFrameTimeOnTheMap()
        {
            ArenaEntry.NewHud = null;           // no HUD: the arena and its player go half way through
            yield return SceneManager.LoadSceneAsync(SceneNames.Arena, LoadSceneMode.Single);
            ArenaEntry entry = null;
            float until = Time.realtimeSinceStartup + 10f;
            while (entry == null || entry.Arena == null)
            {
                Assert.That(Time.realtimeSinceStartup, Is.LessThan(until), "ArenaEntry builds the TRAINING GROUND");
                yield return null;
                entry = Object.FindAnyObjectByType<ArenaEntry>();
            }
            var arena = entry.Arena;
            var map = (MapBuilder)arena.Map;

            // the spawns: map_builder.gd's spawn_a and spawn_b and their yaws, the greybox's too
            var greybox = new GreyboxMap();
            Assert.That(map.SpawnA, Is.EqualTo(GodotSpace.ToUnity(new GVec3(-23f, 0f, 0f))));
            Assert.That(map.SpawnB, Is.EqualTo(GodotSpace.ToUnity(new GVec3(23f, 0f, 0f))));
            Assert.That(map.SpawnA, Is.EqualTo(greybox.SpawnA), "where the greybox had spawn A");
            Assert.That(map.SpawnB, Is.EqualTo(greybox.SpawnB));
            Assert.That(map.SpawnAYaw, Is.EqualTo(greybox.SpawnAYaw));
            Assert.That(map.SpawnBYaw, Is.EqualTo(greybox.SpawnBYaw));
            Debug.Log("WolfArena test: the map's spawns: A " + V(GodotSpace.ToGodot(map.SpawnA)) + " yaw " + Num(map.SpawnAYaw)
                + ", B " + V(GodotSpace.ToGodot(map.SpawnB)) + " yaw " + Num(map.SpawnBYaw) + " (Godot space; the greybox's the same)");

            // the bake, then the paths on the arena's navigation
            until = Time.realtimeSinceStartup + 30f;
            while (!arena.NavReady)
            {
                Assert.That(Time.realtimeSinceStartup, Is.LessThan(until), "the navigation bakes within 30 s");
                yield return null;
            }
            var path = new NavMeshPath();
            var report = new StringBuilder();
            foreach (object o in (List<object>)NavDump["paths"])
            {
                var p = (Dictionary<string, object>)o;
                string from = (string)p["from"], to = (string)p["to"];
                bool spawns = from.StartsWith("spawn_", StringComparison.Ordinal) && (to.StartsWith("spawn_", StringComparison.Ordinal)
                    || string.Equals(to, "zone_center", StringComparison.Ordinal));
                if (!spawns)
                    continue;
                Vector3 a = arena.transform.TransformPoint(ToUnity(p["from_pos"]));
                Vector3 b = arena.transform.TransformPoint(ToUnity(p["to_pos"]));
                Assert.That(NavMesh.SamplePosition(a, out NavMeshHit start, 2f, NavMesh.AllAreas), Is.True, from + " on the mesh");
                Assert.That(NavMesh.SamplePosition(b, out NavMeshHit goal, 2f, NavMesh.AllAreas), Is.True, to + " on the mesh");
                Assert.That(NavMesh.CalculatePath(start.position, goal.position, NavMesh.AllAreas, path), Is.True, from + " to " + to);
                Assert.That(path.status, Is.EqualTo(NavMeshPathStatus.PathComplete), from + " to " + to + ": reached");
                double length = Length(path.corners);
                double godot = Convert.ToDouble(p["length"]);
                double straight = Vector3.Distance(a, b);
                string line = "the path " + from + " -> " + to + ": " + Num(length) + " m, " + path.corners.Length + " corners (Godot "
                    + Num(godot) + " m; straight " + Num(straight) + " m)";
                Debug.Log("WolfArena test: " + line);
                report.Append(line).Append('\n');
                Assert.That(length, Is.LessThanOrEqualTo(godot * 1.02), line + ": Godot's or shorter");
                Assert.That(length, Is.GreaterThanOrEqualTo(straight - 0.5), line + ": no shorter than the straight line");
            }
            Assert.That(report.Length, Is.GreaterThan(0), "the dump's spawn paths");
            Vector3 dummyFrom = arena.transform.TransformPoint(map.SpawnB);
            Vector3 dummyTo = arena.transform.TransformPoint(arena.DummySpot());
            Assert.That(NavMesh.SamplePosition(dummyFrom, out NavMeshHit dFrom, 2f, NavMesh.AllAreas), Is.True);
            Assert.That(NavMesh.SamplePosition(dummyTo, out NavMeshHit dTo, 2f, NavMesh.AllAreas), Is.True, "the dummy's spot is on the mesh");
            Assert.That(NavMesh.CalculatePath(dFrom.position, dTo.position, NavMesh.AllAreas, path), Is.True);
            Assert.That(path.status, Is.EqualTo(NavMeshPathStatus.PathComplete));
            Debug.Log("WolfArena test: the path spawn_b -> the dummy's spot: " + Num(Length(path.corners)) + " m, " + path.corners.Length
                + " corners");

            // no graphics in this batch run: nothing drawn, no minimap
            for (int i = 0; i < 3; i++)
                yield return null;
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
                Assert.That(arena.MinimapTexture, Is.Null, "no minimap without graphics");

            // the frame time on the map, then on the greybox (the scene's arena gone, a greybox arena in its place)
            yield return Measure("on the map");
            var camera = Camera.main;
            if (entry.Driver != null)
                entry.Driver.enabled = false;       // its player goes with the arena
            Object.Destroy(arena.gameObject);
            yield return null;
            Assert.That(map.Root == null, Is.True, "the map went with its arena (MapBuilder.Dispose)");
            var root = new GameObject("ArenaMapSceneTests greybox");
            var onGreybox = Arena.Create(root.transform, new GreyboxMap(), camera);
            Assert.That(onGreybox.Nav, Is.Null, "the greybox has no navigation");
            yield return Measure("on the greybox");
            foreach (var r in root.GetComponentsInChildren<Renderer>())
                Object.Destroy(r.sharedMaterial);
            Object.Destroy(root);
        }

        [TearDown]
        public void FreeTheClock()
        {
            Time.captureDeltaTime = 0f;        // (Measure's, should a measurement stop half way)
            ArenaEntry.NewHud = ArenaEntry.MatchHud;
        }

        // The real time of the scene's frames with one physics tick in each, as the game's 60 FPS has them (the arena's and
        // the fighters' ticks, Unity's physics, every script's Update and LateUpdate; the player and the dummy standing).
        // Time.captureDeltaTime moves the clock one fixed step a frame whatever the frame took: a batch frame with nothing
        // to draw is a fraction of a millisecond, so frames left to run free hold a tick only every few hundred of them
        // and would time an empty frame.
        static IEnumerator Measure(string where)
        {
            Time.captureDeltaTime = Time.fixedDeltaTime;
            try
            {
                for (int i = 0; i < WarmFrames; i++)
                    yield return null;
                double sum = 0.0, worst = 0.0;
                int fixedBefore = Mathf.RoundToInt((float)(Time.fixedTimeAsDouble / Time.fixedDeltaTime));
                double last = Time.realtimeSinceStartupAsDouble;
                for (int i = 0; i < TimedFrames; i++)
                {
                    yield return null;
                    double now = Time.realtimeSinceStartupAsDouble;
                    double dt = now - last;
                    last = now;
                    sum += dt;
                    worst = Math.Max(worst, dt);
                }
                int ticks = Mathf.RoundToInt((float)(Time.fixedTimeAsDouble / Time.fixedDeltaTime)) - fixedBefore;
                string line = "the Editor's batch frame time " + where + " (no rendering, one physics tick a frame): "
                    + Num(sum / TimedFrames * 1000.0) + " ms a frame on average, " + Num(worst * 1000.0) + " ms the longest, "
                    + TimedFrames + " frames, " + ticks + " physics ticks";
                Debug.Log("WolfArena test: " + line);
                TestContext.WriteLine(line);
                Assert.That(ticks, Is.InRange(TimedFrames - 2, TimedFrames + 2), where + ": one physics tick a frame");
                Assert.That(worst, Is.LessThan(1.0), where + ": no frame of a second or more");
            }
            finally
            {
                Time.captureDeltaTime = 0f;
            }
        }

        static double Length(Vector3[] corners)
        {
            double sum = 0.0;
            for (int i = 1; i < corners.Length; i++)
                sum += Vector3.Distance(corners[i - 1], corners[i]);
            return sum;
        }

        static Vector3 ToUnity(object g)
        {
            var v = (List<object>)g;
            return GodotSpace.ToUnity(new GVec3((float)Convert.ToDouble(v[0]), (float)Convert.ToDouble(v[1]), (float)Convert.ToDouble(v[2])));
        }

        static string V(GVec3 v) => "(" + Num(v.x) + ", " + Num(v.y) + ", " + Num(v.z) + ")";

        // Goldens/World/`fileName` (the world lane's), found as ArenaGolden finds Goldens/
        static Dictionary<string, object> LoadWorld(string fileName)
        {
            string dir = Directory.GetCurrentDirectory();
            while (dir != null && !Directory.Exists(Path.Combine(dir, "Goldens")))
                dir = Path.GetDirectoryName(dir);
            Assert.That(dir, Is.Not.Null, "a folder with Goldens/");
            string text = File.ReadAllText(Path.Combine(dir, "Goldens", "World", fileName), Encoding.UTF8);
            Assert.That(GodotJson.TryParse(text, out object data, out int line, out string error), Is.True,
                fileName + ": not JSON at line " + GStr.Num(line) + ": " + error);
            return ToPlain(data) as Dictionary<string, object>;
        }

        // GodotJson's objects (GDict) as plain dictionaries, its arrays as lists
        static object ToPlain(object o)
        {
            switch (o)
            {
                case GDict d:
                    var dict = new Dictionary<string, object>(StringComparer.Ordinal);
                    foreach (KeyValuePair<string, object> kv in d)
                        dict[kv.Key] = ToPlain(kv.Value);
                    return dict;
                case List<object> list:
                    var copy = new List<object>(list.Count);
                    foreach (object x in list)
                        copy.Add(ToPlain(x));
                    return copy;
                default:
                    return o;
            }
        }
    }
}
