// Squad lane STEP 1: WolfArena.Core.Rules.Combat.TeamRules against Goldens/Team/team.json, which
// Goldens/Team/make_team.gd wrote with the Godot game's own team_arena.gd, fighter.gd, arena.gd and map_builder.gd on
// main (46a80e5, Godot 4.7.2): the constants, spawn_spot over the map's two spawns and other bases, a knocked Bot's
// bleed step by step, offline_match, link_match (sizes, coop, sides, seeds) and link_roster (good and refused rosters).
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Core.Rules.Combat;
using WolfArena.Core.Rules.Motion;

namespace WolfArena.Core.Rules.Tests
{
    [TestFixture]
    [Category("Golden")]
    public sealed class TeamRulesGoldenTests
    {
        const string Main = "46a80e5";
        /// float32 sums of a few products (a spawn spot: a basis turn and an add, up to ~25 m).
        const double F32 = 1e-5;
        /// GodotJson reads a number as Godot's JSON parser does: up to an ulp off the double written. "Exact" is within
        /// that of the golden's (WeaponsGoldenTests' GOLDEN_ULPS).
        const int GOLDEN_ULPS = 2;

        static GDict golden;

        static GDict Golden
        {
            get
            {
                if (golden != null)
                    return golden;
                string path = Find(Directory.GetCurrentDirectory()) ?? Find(TestContext.CurrentContext.TestDirectory);
                if (path == null)
                    throw new FileNotFoundException("no Goldens/Team/team.json above " + Directory.GetCurrentDirectory());
                bool parsed = GodotJson.TryParse(File.ReadAllText(path, Encoding.UTF8), out object data, out int line, out string error);
                Assert.That(parsed, Is.True, "team.json: not JSON at line " + GStr.Num(line) + ": " + error);
                golden = (GDict)data;
                return golden;
            }
        }

        static string Find(string start)
        {
            for (string dir = start; dir != null; dir = Path.GetDirectoryName(dir))
            {
                string path = Path.Combine(dir, "Goldens", "Team", "team.json");
                if (File.Exists(path))
                    return path;
            }
            return null;
        }

        static GDict Obj(object o) => (GDict)o;
        static List<object> List(object o) => (List<object>)o;
        static double D(object o) => (double)o;

        /// The same value as Godot's: numbers as numbers (the golden's are doubles, TeamRules' ints longs), texts and
        /// bools equal, dictionaries with the same keys in the same order, arrays element by element.
        static void Same(object want, object got, string where)
        {
            switch (want)
            {
                case double w:
                    Assert.That(GV.IsNum(got), Is.True, where + ": a number, got " + GV.Str(got));
                    Assert.That(GV.Float(got), Is.EqualTo(w), where);
                    return;
                case string s:
                    Assert.That(got, Is.EqualTo(s), where);
                    return;
                case bool b:
                    Assert.That(got, Is.EqualTo(b), where);
                    return;
                case GDict d:
                    Assert.That(got, Is.InstanceOf<GDict>(), where + ": a dictionary");
                    var g = (GDict)got;
                    Assert.That(g.Keys(), Is.EqualTo(d.Keys()), where + ": the keys");
                    foreach (string k in d.Keys())
                        Same(d[k], g[k], where + "." + k);
                    return;
                case List<object> l:
                    Assert.That(got, Is.InstanceOf<List<object>>(), where + ": an array");
                    var gl = (List<object>)got;
                    Assert.That(gl.Count, Is.EqualTo(l.Count), where + ": the size");
                    for (int i = 0; i < l.Count; i++)
                        Same(l[i], gl[i], where + "[" + GStr.Num(i) + "]");
                    return;
                default:
                    Assert.That(got, Is.Null, where);
                    return;
            }
        }

        [Test]
        public void TheGoldenWasMadeOnMainWithTheTeamSources()
        {
            Assert.That(Golden["main"], Is.EqualTo(Main));
            Assert.That((string)Golden["space"], Does.StartWith("godot"));
            Assert.That(List(Golden["sources"]), Does.Contain("scripts/team_arena.gd"));
        }

        [Test]
        public void TheConstantsAreGodots()
        {
            GDict c = Obj(Golden["constants"]);
            Assert.That(TeamRules.KNOCK_HP, Is.EqualTo(D(c["KNOCK_HP"])));
            Assert.That(TeamRules.BLEED_S, Is.EqualTo(D(c["BLEED_S"])));
            Assert.That(TeamRules.KNOCK_SPEED, Is.EqualTo(D(c["KNOCK_SPEED"])));
            Assert.That(TeamRules.REVIVE_S, Is.EqualTo(D(c["REVIVE_S"])));
            Assert.That(TeamRules.REVIVE_HP, Is.EqualTo(D(c["REVIVE_HP"])));
            Assert.That(TeamRules.REVIVE_RANGE, Is.EqualTo(D(c["REVIVE_RANGE"])));
            Assert.That(TeamRules.TEAM_ROUNDS_TO_WIN, Is.EqualTo(D(c["TEAM_ROUNDS_TO_WIN"])));
            Assert.That(TeamRules.TEAM_PREP_S, Is.EqualTo(D(c["TEAM_PREP_S"])));
            Assert.That(TeamRules.REVIVE_CANCEL_M, Is.EqualTo(D(c["REVIVE_CANCEL_M"])));
            Assert.That(TeamRules.SPAWN_SIDE, Is.EqualTo(D(c["SPAWN_SIDE"])));
            Assert.That(TeamRules.SPAWN_BACK, Is.EqualTo(D(c["SPAWN_BACK"])));
            Assert.That(TeamRules.ENEMY_TEAM_NAME, Is.EqualTo(c["ENEMY_TEAM_NAME"]));
            Assert.That(TeamRules.SHADOW_CUT_M, Is.EqualTo(D(c["SHADOW_CUT_M"])));
            Assert.That(TeamRules.SHADOW_CUT_S, Is.EqualTo(D(c["SHADOW_CUT_S"])));
            Assert.That(TeamRules.BOT_OUTFITS, Is.EqualTo(List(c["BOT_OUTFITS"])));
        }

        [Test]
        public void SpawnSpotIsGodots()
        {
            List<object> rows = List(Obj(Golden["spawns"])["rows"]);
            Assert.That(rows.Count, Is.EqualTo(24));
            foreach (object r in rows)
            {
                List<object> row = List(r);
                var basePoint = new GVec3((float)D(row[0]), (float)D(row[1]), (float)D(row[2]));
                int index = (int)D(row[4]);
                GVec3 got = TeamRules.SpawnSpot(basePoint, D(row[3]), index);
                string what = "spawn_spot(" + GV.Str(r) + ")";
                Assert.That(got.x, Is.EqualTo(D(row[5])).Within(F32), what + " x");
                Assert.That(got.y, Is.EqualTo(D(row[6])).Within(F32), what + " y");
                Assert.That(got.z, Is.EqualTo(D(row[7])).Within(F32), what + " z");
            }
        }

        /// team_rules_unit.gd _test_spawns: each team's four spots inside its alcove (0.5 m clear of its walls) and at
        /// least 1 m apart (the map's spawns and sizes as map_builder.gd gives them).
        [Test]
        public void TeamSpawnsAreInsideTheirAlcoveAndApart()
        {
            GDict spawns = Obj(Golden["spawns"]);
            GDict map = Obj(spawns["map"]);
            double hx = D(map["HX"]), alD = D(map["AL_D"]), alHw = D(map["AL_HW"]);
            List<object> rows = List(spawns["rows"]);
            for (int side = 0; side < 2; side++)
            {
                List<object> first = List(rows[side * 4]);
                var basePoint = new GVec3((float)D(first[0]), (float)D(first[1]), (float)D(first[2]));
                double yaw = D(first[3]);
                var spots = new GVec3[4];
                bool inside = true;
                for (int i = 0; i < 4; i++)
                {
                    spots[i] = TeamRules.SpawnSpot(basePoint, yaw, i);
                    double depth = Math.Abs(spots[i].x) - hx;
                    inside = inside && depth > 0.5 && depth < alD - 0.5 && Math.Abs(spots[i].z) < alHw - 0.5;
                }
                bool apart = true;
                for (int i = 0; i < 4; i++)
                {
                    for (int j = i + 1; j < 4; j++)
                        apart = apart && spots[i].DistanceTo(spots[j]) >= 1.0f;
                }
                Assert.That(inside, Is.True, "team " + GStr.Num(side) + " spawns inside its alcove");
                Assert.That(apart, Is.True, "team " + GStr.Num(side) + " spawns at least 1 m apart");
            }
        }

        /// <summary>
        /// The bleed runs the same double arithmetic as Godot's at the same physics step (1.0 / 60.0: make_team.gd's
        /// BLEED_STEP, FighterMotion.Dt), so every knock_hp is the double Godot wrote: within the ulps GodotJson may read
        /// it off by, as WeaponsGoldenTests checks combat.json.
        /// </summary>
        [Test]
        public void TheBleedIsGodots()
        {
            GDict b = Obj(Golden["bleed"]);
            const double step = 1.0 / 60.0;
            Assert.That(step, Is.EqualTo(FighterMotion.Dt), "the fighters' physics step");
            Assert.That(step, Is.EqualTo(D(b["step_s"])).Within(GOLDEN_ULPS).Ulps, "the golden's step");
            List<object> hps = List(b["knock_hp"]);
            double hp = TeamRules.KNOCK_HP;
            int at = 0;
            for (int i = 0; i < hps.Count; i++)
            {
                hp = TeamRules.Bleed(hp, step);
                Assert.That(hp, Is.EqualTo(D(hps[i])).Within(GOLDEN_ULPS).Ulps, "knock_hp after step " + GStr.Num(i + 1));
                if (hp <= 0.0 && at == 0)
                    at = i + 1;
            }
            Assert.That(at, Is.EqualTo((int)D(b["out_at_step"])), "out after BLEED_S at 60 steps a second");
            Assert.That(b["cause"], Is.EqualTo("bleed"));
            Assert.That(D(b["finished"]), Is.EqualTo(1.0), "knock_finished once");
            Assert.That(b["alive"], Is.EqualTo(true), "a bled-out fighter stays down until the referee's word");
        }

        [Test]
        public void OfflineMatchIsGodots()
        {
            List<object> rows = List(Golden["offline"]);
            Assert.That(rows.Count, Is.EqualTo(12));
            foreach (object r in rows)
            {
                GDict row = Obj(r);
                GDict profile = Obj(row["profile"]);
                GDict got = TeamRules.OfflineMatch((int)D(row["players_a_team"]), (string)row["mode_id"], (int)D(row["diff"]),
                    (string)profile["name"], (string)profile["bundle"]);
                Same(row["match"], got, "offline_match(" + GV.Str(row["players_a_team"]) + ", " + GV.Str(row["diff"]) + ")");
            }
        }

        [Test]
        public void LinkMatchIsGodots()
        {
            List<string> botNames = new List<string>();
            foreach (object n in List(Obj(Golden["constants"])["BOT_NAMES"]))
                botNames.Add((string)n);
            List<object> rows = List(Golden["link"]);
            Assert.That(rows.Count, Is.EqualTo(33));
            foreach (object r in rows)
            {
                GDict row = Obj(r);
                GDict got = TeamRules.LinkMatch((int)D(row["size"]), (bool)row["coop"], Obj(row["host"]), Obj(row["guest"]),
                    (bool)row["am_host"], (long)D(row["seed"]), botNames, (int)D(row["diff"]));
                Same(row["match"], got, "link_match(" + GV.Str(row["size"]) + ", " + GV.Str(row["coop"]) + ", "
                    + GV.Str(row["am_host"]) + ", " + GV.Str(row["seed"]) + ")");
            }
        }

        [Test]
        public void LinkRosterIsGodots()
        {
            List<object> rows = List(Golden["link_roster"]);
            Assert.That(rows.Count, Is.EqualTo(11));
            int played = 0;
            for (int i = 0; i < rows.Count; i++)
            {
                GDict row = Obj(rows[i]);
                GDict got = TeamRules.LinkRoster((int)D(row["size"]), List(row["roster"]), (string)row["my_id"],
                    (string)row["host_id"], (long)D(row["seed"]));
                Same(row["match"], got, "link_roster case " + GStr.Num(i));
                if (!got.IsEmpty())
                    played++;
            }
            Assert.That(played, Is.EqualTo(2), "two rosters can be played, the rest are refused");
        }
    }
}
