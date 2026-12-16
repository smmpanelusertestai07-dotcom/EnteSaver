// World lane (PLAN 7: tests/shots_map.gd -> world): STEP 1f's screenshot pair, its golden. tests/shots_map.gd's two
// views from spawn A (map_prep_a and map_fight_a) are Godot's frames; Goldens/World/spawn_pair.json keeps them as the
// mean colours of 20 regions, and Goldens/World/make_spawn_pair.py check holds the Arena scene's `uwrun shot` frames
// to them outside the Editor (its header says how both halves are made, and why the frames are not tested here: a
// graphics device's frames). What every test run checks: the golden is Godot's at the pin 19eeff1, and it was made
// from the files the lane's other goldens were made from (map_tour.json's tests/shots_map.gd, map_builder.gd and
// map_kit.gd, zone_dump.json's arena.gd, shared_art.json's textures): a pin that moves and changes one of them fails
// here until the pair is made again, as make_spawn_pair.py check does.
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using static WolfArena.Game.Tests.World.WorldJson;

namespace WolfArena.Game.Tests.World
{
    public class SpawnPairTests
    {
        const string REMAKE = ": make the pair again (Goldens/World/make_spawn_pair.py make, its header says how)";
        /// make_spawn_pair.py SCRIPTS: what makes the two views, with the textures map_kit.gd names.
        static readonly string[] SCRIPTS =
        {
            "tests/shots_map.gd", "scripts/map_builder.gd", "scripts/map_kit.gd", "scripts/arena.gd",
            "scripts/player.gd"
        };
        const string TEXTURES = "assets/textures/";
        /// make_spawn_pair.py TOLERANCE: how far Unity's frames may be from Godot's, per kind of region.
        static readonly Dictionary<string, double> TOLERANCE = new Dictionary<string, double>
            { { "lit", 6.0 }, { "fog", 16.0 }, { "barrier", 24.0 }, { "far", 10.0 } };

        static Dictionary<string, object> pair;

        static Dictionary<string, object> Pair => pair ?? (pair = LoadObject("World", "spawn_pair.json"));

        static Dictionary<string, string> Sources(Dictionary<string, object> golden) =>
            Obj(Obj(golden["meta"])["sources_sha256"]).ToDictionary(kv => kv.Key, kv => Str(kv.Value));

        [Test]
        public void Golden_IsGodotsAtThePin()
        {
            Dictionary<string, object> meta = Obj(Pair["meta"]);
            Assert.IsTrue(meta.ContainsKey("pin"), "the golden names no pin" + REMAKE);
            Assert.AreEqual("19eeff1", Str(meta["pin"]), "the pin the frames were made at" + REMAKE);
            Assert.IsTrue(meta.ContainsKey("godot"), "the golden names no Godot version" + REMAKE);
            Assert.That(Str(meta["godot"]), Does.StartWith("4.7.2"), "Godot's version" + REMAKE);
            Assert.AreEqual("Goldens/World/make_spawn_pair.py make", Str(meta["made_by"]));
            Assert.That(Str(meta["renderer"]), Does.StartWith("gl_compatibility"), "the game's renderer");
            Assert.IsTrue(meta.ContainsKey("sources_sha256"), "the golden names no sources" + REMAKE);
        }

        [Test]
        public void Golden_IsMadeFromTheFilesOfTheLanesOtherGoldens()
        {
            Dictionary<string, string> mine = Sources(Pair);
            // what the other goldens say each file is at the pin
            var known = new Dictionary<string, (string sha, string from)>();
            foreach (string file in new[] { "map_tour.json", "zone_dump.json" })
                foreach (KeyValuePair<string, string> kv in Sources(LoadObject("World", file)))
                    known[kv.Key] = (kv.Value, file);
            foreach (object o in Arr(LoadObject("World", "shared_art.json")["textures"]))
            {
                Dictionary<string, object> t = Obj(o);
                known[TEXTURES + Str(t["file"])] = (Str(t["sha256"]), "shared_art.json");
            }

            foreach (string s in SCRIPTS)
                Assert.IsTrue(mine.ContainsKey(s), s + " is not among the golden's sources" + REMAKE);
            List<string> textures = mine.Keys.Where(k => k.StartsWith(TEXTURES)).ToList();
            Assert.That(textures, Is.Not.Empty, "the textures map_kit.gd names");
            CollectionAssert.AreEquivalent(SCRIPTS.Concat(textures), mine.Keys,
                "the sources: the scripts and the textures");
            foreach (KeyValuePair<string, string> kv in mine)
            {
                Assert.That(kv.Value, Does.Match("^[0-9a-f]{64}$"), kv.Key + "'s SHA-256");
                if (kv.Key == "scripts/player.gd")
                    continue; // the player's camera: no other golden of the lane is made from it
                Assert.IsTrue(known.ContainsKey(kv.Key), kv.Key + ": no other golden says what it is at the pin");
                Assert.AreEqual(known[kv.Key].sha, kv.Value,
                    kv.Key + " is not the file " + known[kv.Key].from + " was made from" + REMAKE);
            }
        }

        [Test]
        public void Golden_HoldsTheRegionsOfBothViews()
        {
            Dictionary<string, double> tolerance =
                Obj(Pair["tolerance"]).ToDictionary(kv => kv.Key, kv => Num(kv.Value));
            Assert.That(tolerance, Is.EquivalentTo(TOLERANCE), "make_spawn_pair.py TOLERANCE");
            Dictionary<string, object> views = Obj(Pair["views"]);
            CollectionAssert.AreEquivalent(new[] { "prep", "fight" }, views.Keys, "map_prep_a and map_fight_a");
            int count = 0;
            foreach (KeyValuePair<string, object> v in views)
                foreach (object o in Arr(Obj(v.Value)["regions"]))
                {
                    Dictionary<string, object> r = Obj(o);
                    string name = v.Key + " " + Str(r["name"]);
                    Assert.IsTrue(TOLERANCE.ContainsKey(Str(r["kind"])), name + "'s kind");
                    List<double> box = Arr(r["box"]).Select(Num).ToList();
                    Assert.IsTrue(box.Count == 4 && box[0] >= 0 && box[1] >= 0 && box[2] <= 1560 && box[3] <= 720
                        && box[0] < box[2] && box[1] < box[3], name + "'s box in the 1560 x 720 frame");
                    List<double> rgb = Arr(r["godot"]).Select(Num).ToList();
                    Assert.IsTrue(rgb.Count == 3 && rgb.All(c => c >= 0.0 && c <= 255.0), name + "'s colour in bytes");
                    count++;
                }
            Assert.AreEqual(20, count, "the regions of both views");
        }
    }
}
