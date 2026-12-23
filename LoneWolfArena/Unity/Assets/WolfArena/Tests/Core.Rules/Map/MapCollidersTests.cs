// World lane: the map's static colliders as data (WolfArena.Core.Rules.Map.MapColliders) against the Godot dump
// Goldens/World/map_dump.json (made by Goldens/World/make_map_dump.gd with Godot 4.7.2 at the pin), and the match
// server's copy Goldens/World/map_colliders.json against the table: the phone and the server step the player's
// movement against the same boxes, number for number. Engine-free: runs under dotnet (Tools/dotnet_test.sh) and in
// Unity (EditMode). When a test here fails after the pin moved: regenerate map_dump.json, then run
// `python3 Goldens/World/make_map_colliders.py` (it rewrites MapColliders.cs and map_colliders.json).
using System;
using System.Collections.Generic;
using NUnit.Framework;
using WolfArena.Core.Rules.Map;

namespace WolfArena.Core.Rules.Tests.Map
{
    [Category("Golden")]
    public class MapCollidersTests
    {
        const string REGENERATE = " (regenerate: python3 Goldens/World/make_map_colliders.py)";

        static Dictionary<string, object> dump, server;

        static Dictionary<string, object> Dump => dump ??= MapJson.LoadObject("World", "map_dump.json");
        static Dictionary<string, object> Server => server ??= MapJson.LoadObject("World", "map_colliders.json");
        static List<object> DumpColliders => MapJson.Arr(Dump["colliders"]);

        static string At(int k) => "collider " + k.ToString(System.Globalization.CultureInfo.InvariantCulture);

        [Test]
        public void TheTableNamesThePinAndTheMapOfTheDump()
        {
            Assert.That(MapColliders.PIN, Is.EqualTo(MapJson.Str(MapJson.Obj(Dump["meta"])["pin"])), "the pin" + REGENERATE);
            Assert.That(MapColliders.MAP_NAME, Is.EqualTo(MapJson.Str(MapJson.Obj(Dump["api"])["map_name"])), "the map" + REGENERATE);
        }

        [Test]
        public void EveryGodotColliderIsInTheTableInGodotsOrderWithItsExactNumbers()
        {
            List<object> cols = DumpColliders;
            double layerWorld = MapJson.Num(MapJson.Obj(Dump["constants"])["Fighter.LAYER_WORLD"]);
            Assert.That(cols.Count, Is.EqualTo(MapJson.Num(MapJson.Obj(Dump["counts"])["colliders"])), "the dump itself");
            Assert.That(MapColliders.COUNT, Is.EqualTo(cols.Count), "COUNT" + REGENERATE);
            Assert.That(MapColliders.Boxes.Length, Is.EqualTo(cols.Count), "the boxes" + REGENERATE);
            for (int k = 0; k < cols.Count; k++)
            {
                Dictionary<string, object> c = MapJson.Obj(cols[k]);
                MapBox b = MapColliders.Boxes[k];
                double[] size = MapJson.Nums(c["size"]);
                Assert.That(MapJson.Num(c["i"]), Is.EqualTo(k), At(k) + ": the dump's order");
                Assert.That(b.Index, Is.EqualTo(k), At(k));
                // Exact: the table's literals are the dump's decimals, and half of a double is exact.
                Assert.That(new[] { b.Cx, b.Cy, b.Cz }, Is.EqualTo(MapJson.Nums(c["pos"])), At(k) + ": centre");
                Assert.That(new[] { b.Hx, b.Hy, b.Hz }, Is.EqualTo(new[] { size[0] * 0.5, size[1] * 0.5, size[2] * 0.5 }), At(k) + ": half size");
                Assert.That(new[] { b.Xx, b.Xy, b.Xz, b.Yx, b.Yy, b.Yz, b.Zx, b.Zy, b.Zz }, Is.EqualTo(MapJson.Nums(c["basis"])),
                    At(k) + ": axes (the basis columns)");
                // map_builder.gd _body(): every map collider is a box on Fighter.LAYER_WORLD that itself collides with nothing
                Assert.That(MapJson.Num(c["layer"]), Is.EqualTo(layerWorld), At(k) + ": layer");
                Assert.That(MapJson.Num(c["mask"]), Is.EqualTo(0.0), At(k) + ": mask");
            }
        }

        [Test]
        public void YawIsTheHeadingAndOnlyTheLeaningBoxesAreTilted()
        {
            List<object> cols = DumpColliders;
            int tilted = 0;
            for (int k = 0; k < cols.Count; k++)
            {
                double[] m = MapJson.Nums(MapJson.Obj(cols[k])["basis"]);
                MapBox b = MapColliders.Boxes[k];
                // Godot's Basis(Vector3.UP, a) has the y column (0, 1, 0) and level x and z columns, exactly.
                bool turnedAboutYOnly = m[1] == 0.0 && m[3] == 0.0 && m[4] == 1.0 && m[5] == 0.0 && m[7] == 0.0;
                Assert.That(b.Tilted, Is.EqualTo(!turnedAboutYOnly), At(k) + ": tilted");
                // (+ 0.0 turns a -0.0 into 0.0, as the generator does: a heading of PI, never -PI, for a level -Z axis)
                Assert.That(b.Yaw, Is.EqualTo(Math.Atan2(m[6] + 0.0, m[8] + 0.0)).Within(1e-12), At(k) + ": yaw = atan2(Z.x, Z.z)");
                Assert.That(b.Zy, Is.EqualTo(0.0), At(k) + ": the Z axis is level (MapBox says so)");
                // the axes are unit length and at right angles (the dump rounds to 1e-6)
                Assert.That(Dot(b.Xx, b.Xy, b.Xz, b.Xx, b.Xy, b.Xz), Is.EqualTo(1.0).Within(5e-6), At(k) + ": |X|");
                Assert.That(Dot(b.Yx, b.Yy, b.Yz, b.Yx, b.Yy, b.Yz), Is.EqualTo(1.0).Within(5e-6), At(k) + ": |Y|");
                Assert.That(Dot(b.Zx, b.Zy, b.Zz, b.Zx, b.Zy, b.Zz), Is.EqualTo(1.0).Within(5e-6), At(k) + ": |Z|");
                Assert.That(Dot(b.Xx, b.Xy, b.Xz, b.Yx, b.Yy, b.Yz), Is.EqualTo(0.0).Within(5e-6), At(k) + ": X.Y");
                Assert.That(Dot(b.Yx, b.Yy, b.Yz, b.Zx, b.Zy, b.Zz), Is.EqualTo(0.0).Within(5e-6), At(k) + ": Y.Z");
                Assert.That(Dot(b.Xx, b.Xy, b.Xz, b.Zx, b.Zy, b.Zz), Is.EqualTo(0.0).Within(5e-6), At(k) + ": X.Z");
                if (b.Tilted)
                {
                    tilted++;
                    continue;
                }
                // untilted: exactly Basis(Vector3.UP, Yaw) up to the dump's rounding
                double cos = Math.Cos(b.Yaw), sin = Math.Sin(b.Yaw);
                Assert.That(new[] { b.Xx, b.Xy, b.Xz, b.Yx, b.Yy, b.Yz, b.Zx, b.Zy, b.Zz },
                    Is.EqualTo(new[] { cos, 0.0, -sin, 0.0, 1.0, 0.0, sin, 0.0, cos }).Within(2e-6), At(k) + ": Basis(UP, yaw)");
            }
            // map_builder.gd _ramp() (one ramp in each half) and the leaning container with the box under it
            Assert.That(tilted, Is.GreaterThan(0), "the map's ramps lean");
        }

        [Test]
        public void TheTwoSpawnBarriersAreSolidOnlyWhileTheBarriersAreOn()
        {
            Dictionary<string, object> barriers = MapJson.Obj(Dump["barriers"]);
            List<object> bodies = MapJson.Arr(barriers["bodies"]);
            Assert.That(MapJson.Arr(barriers["barrier_bodies"]), Is.EqualTo(bodies), "barrier_bodies() names the barrier shapes' bodies");
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (object n in bodies)
                names.Add(MapJson.Str(n));
            List<object> cols = DumpColliders;
            int count = 0;
            for (int k = 0; k < cols.Count; k++)
            {
                Dictionary<string, object> c = MapJson.Obj(cols[k]);
                MapBox b = MapColliders.Boxes[k];
                bool barrier = names.Contains(MapJson.Str(c["body"]));
                Assert.That(b.Barrier, Is.EqualTo(barrier), At(k) + ": barrier");
                // Godot builds the barriers disabled (under Decor: the navmesh is baked with the mouths open), every
                // other box enabled under the navigation region
                Assert.That(MapJson.Bool(c["disabled"]), Is.EqualTo(barrier), At(k) + ": disabled right after build");
                Assert.That(MapJson.Str(c["parent"]), Is.EqualTo(barrier ? "Decor" : "Navigation"), At(k) + ": parent");
                Assert.That(b.Solid(true), Is.True, At(k) + ": solid while the barriers are on");
                Assert.That(b.Solid(false), Is.EqualTo(!barrier), At(k) + ": solid while the barriers are off");
                if (barrier)
                    count++;
            }
            Assert.That(count, Is.EqualTo(2), "one barrier at each spawn alcove");
            Assert.That(MapColliders.BARRIER_COUNT, Is.EqualTo(count), "BARRIER_COUNT" + REGENERATE);
            // set_barriers(true) enables both shapes, set_barriers(false) disables both (as Godot ran it)
            Assert.That(MapJson.Arr(MapJson.Obj(barriers["after_build"])["disabled"]), Is.EqualTo(new object[] { true, true }), "after build");
            Assert.That(MapJson.Arr(MapJson.Obj(barriers["on"])["disabled"]), Is.EqualTo(new object[] { false, false }), "set_barriers(true)");
            Assert.That(MapJson.Arr(MapJson.Obj(barriers["off"])["disabled"]), Is.EqualTo(new object[] { true, true }), "set_barriers(false)");
        }

        [Test]
        public void TheServersJsonHoldsTheTablesNumbersExactly()
        {
            Assert.That(MapJson.Str(Server["pin"]), Is.EqualTo(MapColliders.PIN), "pin" + REGENERATE);
            Assert.That(MapJson.Str(MapJson.Obj(Server["api"])["map_name"]), Is.EqualTo(MapColliders.MAP_NAME), "api.map_name" + REGENERATE);
            Assert.That(MapJson.Num(Server["count"]), Is.EqualTo(MapColliders.COUNT), "count" + REGENERATE);
            Assert.That(MapJson.Num(Server["barrier_count"]), Is.EqualTo(MapColliders.BARRIER_COUNT), "barrier_count" + REGENERATE);
            List<object> boxes = MapJson.Arr(Server["boxes"]);
            Assert.That(boxes.Count, Is.EqualTo(MapColliders.Boxes.Length), "boxes" + REGENERATE);
            for (int k = 0; k < boxes.Count; k++)
            {
                Dictionary<string, object> j = MapJson.Obj(boxes[k]);
                MapBox b = MapColliders.Boxes[k];
                Assert.That(j.Keys, Is.EquivalentTo(new[] { "i", "center", "half", "axes", "yaw", "tilted", "barrier" }), At(k) + ": keys");
                Assert.That(MapJson.Num(j["i"]), Is.EqualTo(b.Index), At(k));
                Assert.That(MapJson.Nums(j["center"]), Is.EqualTo(new[] { b.Cx, b.Cy, b.Cz }), At(k) + ": center");
                Assert.That(MapJson.Nums(j["half"]), Is.EqualTo(new[] { b.Hx, b.Hy, b.Hz }), At(k) + ": half");
                Assert.That(MapJson.Nums(j["axes"]), Is.EqualTo(new[] { b.Xx, b.Xy, b.Xz, b.Yx, b.Yy, b.Yz, b.Zx, b.Zy, b.Zz }), At(k) + ": axes");
                Assert.That(MapJson.Num(j["yaw"]), Is.EqualTo(b.Yaw), At(k) + ": yaw");
                Assert.That(MapJson.Bool(j["tilted"]), Is.EqualTo(b.Tilted), At(k) + ": tilted");
                Assert.That(MapJson.Bool(j["barrier"]), Is.EqualTo(b.Barrier), At(k) + ": barrier");
            }
        }

        [Test]
        public void TheServersJsonCarriesWhatArenaGdReadsFromTheMap()
        {
            // map_name, the spawns and their yaws, map_rect, the zone: as the dump has them, Godot's own values
            Dictionary<string, object> api = MapJson.Obj(Dump["api"]);
            Dictionary<string, object> copy = MapJson.Obj(Server["api"]);
            Assert.That(copy.Keys, Is.EquivalentTo(api.Keys), "api keys" + REGENERATE);
            foreach (KeyValuePair<string, object> kv in api)
            {
                if (kv.Value is string s)
                    Assert.That(MapJson.Str(copy[kv.Key]), Is.EqualTo(s), kv.Key);
                else if (kv.Value is List<object>)
                    Assert.That(MapJson.Nums(copy[kv.Key]), Is.EqualTo(MapJson.Nums(kv.Value)), kv.Key);
                else
                    Assert.That(MapJson.Num(copy[kv.Key]), Is.EqualTo(MapJson.Num(kv.Value)), kv.Key);
            }
            // ... not a rounded copy of them. map_builder.gd's spawn_a_yaw := -PI * 0.5 and spawn_b_yaw := PI * 0.5 are
            // doubles (GDScript floats), and the server starts a player at them: a 6-decimal -1.570796 would be 3 float
            // ulps off the phone's heading. The spawns and map_rect are Godot's Vector3s and Rect2 (32-bit floats),
            // written as the doubles they widen to (55.2 as 55.20000076293945, never a 6-decimal 55.200001).
            Assert.That(MapJson.Num(copy["spawn_a_yaw"]), Is.EqualTo(-Math.PI * 0.5), "spawn_a_yaw: Godot's -PI * 0.5" + REGENERATE);
            Assert.That(MapJson.Num(copy["spawn_b_yaw"]), Is.EqualTo(Math.PI * 0.5), "spawn_b_yaw: Godot's PI * 0.5" + REGENERATE);
            foreach (string key in new[] { "spawn_a", "spawn_b", "map_rect", "zone_center" })
                foreach (double v in MapJson.Nums(copy[key]))
                    Assert.That((double)(float)v, Is.EqualTo(v), key + ": a 32-bit float of Godot's, in full" + REGENERATE);
        }

        static double Dot(double ax, double ay, double az, double bx, double by, double bz) => ax * bx + ay * by + az * bz;
    }
}
