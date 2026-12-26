// Foundation lane: WolfArena.Core.Rules.ArenaRules against Goldens/Rules/arena_rules.json, which
// Goldens/Rules/make_rules.gd wrote with the Godot game's own scripts/arena.gd and scripts/team_arena.gd at the pin
// 19eeff1 (Godot 4.7.2): the match's end at every side of the round cap and the best-of and at the int64 ends, the
// end-of-match numbers at each field's bounds and past them (as ints and as floats, every JSON-shaped kind, NaN, the
// infinities, -0.0, the wrong sizes), every death cause, dummy_spot()'s spots and sight points for the map's spawns
// and others (yaws at the turns' edges, far off the origin), zone_final_for on obstacles whose grown edges lie exactly
// on the spot tried, in_zone at the edge and around it, and the zone warning of both arenas; value for value, type
// for type and bit for bit, with what Godot reported while computing them.
using System;
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Core.Rules.Tests
{
    [TestFixture]
    [Category("Golden")]
    public sealed class ArenaRulesGoldenTests
    {
        const string FILE = "arena_rules.json";
        const string SCRIPT = "res://scripts/arena.gd";

        static readonly string[] Sections = {
            "consts", "facts", "match_over_after", "last_round", "final_from", "death_cause", "dummy", "dummy_room",
            "dummy_floor", "zone_final_for", "in_zone", "zone_warning",
        };

        RulesLog log;

        [SetUp]
        public void SetUp()
        {
            log = new RulesLog();
            Services.Reset();
            Services.Register<ILog>(log);
        }

        [TearDown]
        public void TearDown() => Services.Reset();

        [Test]
        public void EveryRowOfTheGoldenIsATestCase()
        {
            // A section make_rules.gd adds (a new pin: PLAN 0.1) fails here until a test below checks it.
            Dictionary<string, object> top = RulesGolden.Load(FILE);
            var keys = new List<string>(top.Keys);
            keys.Sort(StringComparer.Ordinal);
            var want = new List<string>(Sections) { "about", "godot", "pin", "maker" };
            want.Sort(StringComparer.Ordinal);
            Assert.That(keys, Is.EqualTo(want));
            Assert.That(top["pin"], Is.EqualTo("19eeff1"));
            Assert.That(top["maker"], Is.EqualTo("Goldens/Rules/make_rules.gd"));
            long rows = 0;
            foreach (string s in Sections)
                rows += RulesGolden.Rows(FILE, s).Count;
            Assert.That(rows, Is.EqualTo(RulesGolden.IndexCount(FILE)), "index.json's count of " + FILE);
        }

        [Test]
        public void TheGoldenHoldsZeroAndMinusZeroApart()
        {
            // The times, yaws and centres the functions take, each of both signs (RulesGolden.ZeroSigns: GDScript
            // would have made the two one constant).
            var arguments = new (string section, int column)[] {
                ("final_from", 0), ("dummy", 1), ("zone_final_for", 3), ("zone_warning", 1),
            };
            foreach (var (section, column) in arguments)
                Assert.That(RulesGolden.ZeroSigns(FILE, section, column), Is.EqualTo("+-"),
                            section + "'s argument " + column.ToString(CultureInfo.InvariantCulture));
        }

        [Test]
        public void ConstantsAreGodots()
        {
            var m = new RulesMismatches(FILE);
            var rows = RulesGolden.Rows(FILE, "consts");
            var ours = new Dictionary<string, object>(StringComparer.Ordinal) {
                { "MAX_ROUNDS", ArenaRules.MAX_ROUNDS }, { "ZONE_EDGE", ArenaRules.ZONE_EDGE },
                { "DUMMY_DISTS", new List<object>(Boxed(ArenaRules.DUMMY_DISTS)) },
                { "DUMMY_SIDES", new List<object>(Boxed(ArenaRules.DUMMY_SIDES)) },
                { "fighter.MAX_HP", ArenaRules.FIGHTER_MAX_HP }, { "fighter.EYE_HEIGHT", ArenaRules.FIGHTER_EYE_HEIGHT },
            };
            foreach (List<object> row in rows)
            {
                string name = (string)row[0];
                Assert.That(ours.ContainsKey(name), Is.True, "a constant the port does not have: " + name);
                m.Value(name, "value", RulesGolden.Value(row[1]), ours[name]);
            }
            Assert.That(rows.Count, Is.EqualTo(ours.Count));
            m.AssertNone(rows.Count, rows.Count);
        }

        [Test]
        public void TheFactsAreTheOnesTheTestsRead()
        {
            // arena_rules.json's facts are map_builder.gd's numbers these tests feed the functions (the world lane's
            // MapBuilder holds them in the game): each one once, nothing else.
            var names = new List<string>();
            foreach (List<object> row in RulesGolden.Rows(FILE, "facts"))
                names.Add((string)row[0]);
            Assert.That(names, Is.EqualTo(new[] {
                "map_builder.HX", "map_builder.HZ", "map_builder.spawn_a", "map_builder.spawn_a_yaw", "map_builder.spawn_b",
                "map_builder.spawn_b_yaw", "map_builder.zone_center",
            }));
        }

        [Test]
        public void TheMatchEndsWhereGodotsDoes()
        {
            var m = new RulesMismatches(FILE);
            int n = 0, all = 0;
            var rows = RulesGolden.Rows(FILE, "match_over_after");
            all += rows.Count;
            foreach (List<object> row in rows)
            {
                long r = (long)RulesGolden.Value(row[0]), mine = (long)RulesGolden.Value(row[1]);
                long theirs = (long)RulesGolden.Value(row[2]), goal = (long)RulesGolden.Value(row[3]);
                string label = "match_over_after(" + RulesGolden.Show(r) + ", " + RulesGolden.Show(mine) + ", " +
                               RulesGolden.Show(theirs) + ", " + RulesGolden.Show(goal) + ")";
                m.Value(label, "out", RulesGolden.Value(row[4]), ArenaRules.MatchOverAfter(r, mine, theirs, goal));
                m.Log(label, RulesGolden.Log(row[5], SCRIPT), log.Take());
                n++;
            }
            rows = RulesGolden.Rows(FILE, "last_round");
            all += rows.Count;
            foreach (List<object> row in rows)
            {
                long goal = (long)RulesGolden.Value(row[0]);
                string label = "last_round() at rounds_to_win " + RulesGolden.Show(goal);
                m.Value(label, "out", RulesGolden.Value(row[1]), ArenaRules.LastRound(goal));
                m.Log(label, RulesGolden.Log(row[2], SCRIPT), log.Take());
                n++;
            }
            m.AssertNone(n, all);
        }

        [Test]
        public void TheEndOfMatchNumbersAreReadAsGodotReadsThem()
        {
            var m = new RulesMismatches(FILE);
            int n = 0;
            var rows = RulesGolden.Rows(FILE, "final_from");
            foreach (List<object> row in rows)
            {
                var data = (List<object>)RulesGolden.Value(row[0]);
                bool fromHost = (bool)RulesGolden.Value(row[1]);
                string label = "final_from(" + RulesGolden.Show(data) + ", " + (fromHost ? "true" : "false") + ")";
                FinalNumbers f = ArenaRules.FinalFrom(data, fromHost);
                m.Value(label, "out", RulesGolden.Value(row[2]), f == null ? new GDict() : f.ToDict());
                m.Log(label, RulesGolden.Log(row[3], SCRIPT), log.Take());
                n++;
            }
            m.AssertNone(n, rows.Count);
        }

        [Test]
        public void DeathCausesAreGodots()
        {
            var m = new RulesMismatches(FILE);
            int n = 0;
            var rows = RulesGolden.Rows(FILE, "death_cause");
            foreach (List<object> row in rows)
            {
                string cause = RulesGolden.Text(row[0]);
                string killer = (string)row[1];
                Assert.That(new[] { "other", "victim", "none" }, Has.Member(killer), "the killer kinds make_rules.gd writes");
                string label = "death_cause(last_hit_cause " + RulesGolden.Quote(cause) + ", killer " + killer + ")";
                string got = ArenaRules.DeathCause(cause, string.Equals(killer, "victim", StringComparison.Ordinal),
                                                   string.Equals(killer, "none", StringComparison.Ordinal));
                m.Value(label, "out", RulesGolden.Value(row[2]), got);
                m.Log(label, RulesGolden.Log(row[3], SCRIPT), log.Take());
                n++;
            }
            m.AssertNone(n, rows.Count);
        }

        [Test]
        public void TheDummysSpotsAreGodots()
        {
            var m = new RulesMismatches(FILE);
            int n = 0, all = 0;
            var rows = RulesGolden.Rows(FILE, "dummy");
            all += rows.Count;
            foreach (List<object> row in rows)
            {
                var from = (GVec3)RulesGolden.Value(row[0]);
                double yaw = (double)RulesGolden.Value(row[1]);
                string label = "dummy_spot from " + RulesGolden.Show(from) + " yaw " + RulesGolden.Show(yaw);
                m.Value(label, "eye", RulesGolden.Value(row[2]), ArenaRules.DummyEye(from));
                GVec3 ahead = ArenaRules.DummyAhead(yaw);
                m.Value(label, "ahead", RulesGolden.Value(row[3]), ahead);
                GVec3 across = ArenaRules.DummyAcross(ahead);
                m.Value(label, "across", RulesGolden.Value(row[4]), across);
                var wants = new List<object>();
                foreach (double side in ArenaRules.DUMMY_SIDES)
                {
                    foreach (double dist in ArenaRules.DUMMY_DISTS)
                        wants.Add(ArenaRules.DummyWant(from, ahead, side, dist));
                }
                m.Value(label, "wants", RulesGolden.Value(row[5]), wants);
                // the ray down through the first spot, as if the navigation gave that spot itself
                var at = (GVec3)((List<object>)RulesGolden.Value(row[5]))[0];
                m.Value(label, "ray from", RulesGolden.Value(row[6]), ArenaRules.DummyRayFrom(at));
                m.Value(label, "ray to", RulesGolden.Value(row[7]), ArenaRules.DummyRayTo(at));
                var feet = (GVec3)RulesGolden.Value(row[8]);
                var sight = new List<object>();
                foreach (double h in ArenaRules.DUMMY_SIGHT_HEIGHTS)
                {
                    foreach (double w in ArenaRules.DUMMY_SIGHT_ACROSS)
                        sight.Add(ArenaRules.DummySightPoint(feet, across, h, w));
                }
                m.Value(label, "sight", RulesGolden.Value(row[9]), sight);
                n++;
            }
            rows = RulesGolden.Rows(FILE, "dummy_room");
            all += rows.Count;
            foreach (List<object> row in rows)
            {
                var at = (GVec3)RulesGolden.Value(row[0]);
                var want = (GVec3)RulesGolden.Value(row[1]);
                string label = "no room at " + RulesGolden.Show(at) + " for " + RulesGolden.Show(want);
                m.Value(label, "out", RulesGolden.Value(row[2]), ArenaRules.DummyNoRoom(at, want));
                n++;
            }
            rows = RulesGolden.Rows(FILE, "dummy_floor");
            all += rows.Count;
            foreach (List<object> row in rows)
            {
                double floorY = (double)RulesGolden.Value(row[0]), spawnY = (double)RulesGolden.Value(row[1]);
                string label = "off the floor " + RulesGolden.Show(floorY) + " at the spawn's " + RulesGolden.Show(spawnY);
                m.Value(label, "out", RulesGolden.Value(row[2]), ArenaRules.DummyOffFloor(floorY, spawnY));
                n++;
            }
            Assert.That(log.Take(), Is.Empty, "dummy_spot's sums report nothing");
            m.AssertNone(n, all);
        }

        [Test]
        public void TheDummysFirstSpotIsTenMetresAheadOfThePlayersSpawn()
        {
            // map_builder.gd's spawn_a (x -23, facing +x: its yaw -PI / 2) puts the TRAINING GROUND's first spot at
            // x -13; the float32 turn leaves a crumb of z (4.4e-7 m), as Godot's does.
            GVec3 from = Fact<GVec3>("map_builder.spawn_a");
            GVec3 ahead = ArenaRules.DummyAhead(Fact<double>("map_builder.spawn_a_yaw"));
            GVec3 want = ArenaRules.DummyWant(from, ahead, ArenaRules.DUMMY_SIDES[0], ArenaRules.DUMMY_DISTS[0]);
            Assert.That(want.x == -13f && want.y == 0f && GMath.IsEqualApprox(want.z, 0.0) && want.z != 0f, Is.True,
                RulesGolden.Show(want));
        }

        [Test]
        public void TheZoneClosesOnGodotsSpot()
        {
            var m = new RulesMismatches(FILE);
            int n = 0;
            double hx = Fact<double>("map_builder.HX"), hz = Fact<double>("map_builder.HZ");
            var rows = RulesGolden.Rows(FILE, "zone_final_for");
            foreach (List<object> row in rows)
            {
                long rngSeed = (long)RulesGolden.Value(row[0]);
                long seed = (long)RulesGolden.Value(row[1]);
                var obstacles = new List<GRect2>();
                foreach (object o in (List<object>)RulesGolden.Value(row[2]))
                    obstacles.Add((GRect2)o);
                var center = (GVec3)RulesGolden.Value(row[3]);
                string label = "zone_final_for(1) offline, the arena's _rng seeded " + RulesGolden.Show(rngSeed) + ", " +
                               obstacles.Count.ToString(CultureInfo.InvariantCulture) + " obstacles, centre " + RulesGolden.Show(center);
                // the seed zone_final_for draws from the arena's own generator
                m.Value(label, "seed", seed, (long)new Pcg32(unchecked((ulong)rngSeed)).Randi());
                m.Value(label, "out", RulesGolden.Value(row[4]), ArenaRules.ZoneFinalFor(seed, hx, hz, obstacles, center));
                m.Log(label, RulesGolden.Log(row[5], SCRIPT), log.Take());
                n++;
            }
            m.AssertNone(n, rows.Count);
        }

        [Test]
        public void InZoneIsGodots()
        {
            var m = new RulesMismatches(FILE);
            int n = 0;
            var rows = RulesGolden.Rows(FILE, "in_zone");
            foreach (List<object> row in rows)
            {
                var p = (GVec3)RulesGolden.Value(row[0]);
                var center = (GVec3)RulesGolden.Value(row[1]);
                double radius = (double)RulesGolden.Value(row[2]);
                string label = "in_zone(" + RulesGolden.Show(p) + ") in " + RulesGolden.Show(center) + " r " + RulesGolden.Show(radius);
                m.Value(label, "out", RulesGolden.Value(row[3]), ArenaRules.InZone(p, center, radius));
                m.Log(label, RulesGolden.Log(row[4], SCRIPT), log.Take());
                n++;
            }
            m.AssertNone(n, rows.Count);
        }

        [Test]
        public void TheZoneWarningIsGodots()
        {
            // team_arena.gd shows the warning, whose words are the flood's here; arena.gd changes stages quietly
            // (quiet_stage_change() true) and says nothing, where the 1 vs 1 here says it for its last 5 s. Then, in both, WATER
            // RISING stands for 2 s where Godot's warning is empty (Tools/ported_from/flood_ring.txt).
            var m = new RulesMismatches(FILE);
            int n = 0;
            var rows = RulesGolden.Rows(FILE, "zone_warning");
            foreach (List<object> row in rows)
            {
                string arena = (string)row[0];
                Assert.That(new[] { "arena", "team" }, Has.Member(arena), "the arenas make_rules.gd writes");
                double elapsed = (double)RulesGolden.Value(row[1]);
                string label = arena + " _update_zone at " + RulesGolden.Show(elapsed);
                bool quiet = string.Equals(arena, "arena", StringComparison.Ordinal);
                string want = RulesGolden.Text(row[2]).Replace("SAFE ZONE SHRINKS IN ", "FLOOD IN ", StringComparison.Ordinal);
                double left = RoundRules.STAGE1_S - elapsed;
                if (quiet)
                {
                    m.Value(label, "Godot's quiet arena", "", want);
                    want = left > 0.0 && left < 5.0 ? "FLOOD IN " + ((int)Math.Ceiling(left)).ToString(CultureInfo.InvariantCulture) + "s" : "";
                }
                if (left <= 0.0 && left > -2.0)
                {
                    m.Value(label, "Godot's first seconds of stage 2", "", want);
                    want = "WATER RISING";
                }
                m.Value(label, "zone_warning", want, ArenaRules.ZoneWarning(elapsed, quiet));
                m.Log(label, RulesGolden.Log(row[3], SCRIPT), log.Take());
                n++;
            }
            m.AssertNone(n, rows.Count);
        }

        // --- the facts --------------------------------------------------------------------------------------------

        /// A fact of arena_rules.json (map_builder.gd's numbers) as Godot gave it.
        static T Fact<T>(string name)
        {
            foreach (List<object> row in RulesGolden.Rows(FILE, "facts"))
            {
                if (string.Equals((string)row[0], name, StringComparison.Ordinal))
                    return (T)RulesGolden.Value(row[1]);
            }
            throw new KeyNotFoundException("arena_rules.json has no fact " + name);
        }

        static IEnumerable<object> Boxed(IEnumerable<double> values)
        {
            foreach (double v in values)
                yield return v;
        }
    }
}
