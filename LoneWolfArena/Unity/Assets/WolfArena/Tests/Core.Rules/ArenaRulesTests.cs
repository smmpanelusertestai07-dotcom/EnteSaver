// Foundation lane: tests/match_unit_check.gd (the Godot game at the pin 19eeff1, its last commit there ec25bb8), its
// checks of arena.gd's match_over_after and final_from (ArenaRules), one [Test] per Godot function, each _check an
// assertion with Godot's own words, and tests/run_tests.gd's checks of arena.gd's death_cause (its last commit there
// ab0fb96: _test_release_fixes's loop); then the port's own checks of what no golden row holds (the zone's damage
// steps, the seed's text, a fight's ticks of the zone allocating nothing). Not here, with the lanes that port what
// they check: _out_banner (hud.gd: hud), _switch_place (hud), _challenge_rows (cloud.gd: social); _bot_levels is
// BotRulesTests'; _test_release_fixes's first 13 checks (the clear colour, the version and the screens that show
// it: core's and ui's; PauseMenu's quit questions: pause_menu.gd, ui's).
using System;
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Core.Rules.Tests
{
    [TestFixture]
    [Category("Golden")]
    public sealed class ArenaRulesTests
    {
        /// match_unit_check.gd _round_cap: first to 5, all draws end after round 9; a lead at round 9 wins it; 5 wins
        /// end it early; a custom room's first to 7 is capped too (its best-of would be 13 rounds).
        [Test]
        public void RoundCap()
        {
            long ends = -1;
            for (long r = 1; r < 20; r++)
            {
                if (ArenaRules.MatchOverAfter(r, 0, 0, 5))
                {
                    ends = r;
                    break;
                }
            }
            Assert.That(ends == 9, Is.True, GStr.Format(
                "first to 5: rounds that keep ending in draws still end the match after round 9 (got %d)", ends));
            Assert.That(!ArenaRules.MatchOverAfter(8, 4, 4, 5) && ArenaRules.MatchOverAfter(9, 4, 3, 5) && ArenaRules.MatchOverAfter(6, 5, 1, 5),
                Is.True, "round 9 is the last one; five wins end the match before it");
            Assert.That(ArenaRules.MatchOverAfter(ArenaRules.MAX_ROUNDS, 6, 3, 7) && !ArenaRules.MatchOverAfter(ArenaRules.MAX_ROUNDS - 1, 6, 2, 7),
                Is.True, GStr.Format("first to 7 still ends at round %d", ArenaRules.MAX_ROUNDS));
            Assert.That(ArenaRules.MatchOverAfter(1, 0, 0, 1) && !ArenaRules.MatchOverAfter(2, 1, 1, 2) && ArenaRules.MatchOverAfter(3, 1, 1, 2),
                Is.True, "first to 1 is one round; first to 2 three at most");
        }

        /// match_unit_check.gd _final_numbers: the host's end-of-match numbers read field by field; a guest's carry
        /// no time, HP or score; numbers that cannot be are dropped.
        [Test]
        public void EndOfMatchNumbers()
        {
            var host = new List<object> { 9L, 312.5, 140L, 0L, 4L, 3L, 4L, 1210L, 5L, 96L, 41L };
            FinalNumbers f = ArenaRules.FinalFrom(host, true);
            Assert.That(f != null && GMath.IsEqualApprox(f.Time, 312.5) && f.HostHp == 140 && f.GuestHp == 0
                && f.HostScore == 4 && f.GuestScore == 3 && f.Kills == 4 && f.Damage == 1210
                && f.Headshots == 5 && f.Shots == 96 && f.Hits == 41, Is.True, "the host's end-of-match numbers are read field by field");
            var guest = new List<object> { 9L, -1L, -1L, -1L, -1L, -1L, 3L, 880L, 2L, 70L, 30L };
            Assert.That(ArenaRules.FinalFrom(guest, false) != null && ArenaRules.FinalFrom(guest, true) == null, Is.True,
                "a guest's numbers carry no time, HP or score (only the host's count for those)");
            long bad = 0;
            var broken = new List<List<object>> {
                host.GetRange(0, 10),
                new List<object> { 9L, 312.5, 140L, 0L, 4L, 3L, 4L, 1210L, 5L, 96L, 97L },
                new List<object> { 9L, 312.5, 260L, 0L, 4L, 3L, 4L, 1210L, 5L, 96L, 41L },
                new List<object> { 9L, 312.5, 140L, 0L, 4L, 3L, 4L, 1210L, 50L, 96L, 41L },
                new List<object> { 9L, "x", 140L, 0L, 4L, 3L, 4L, 1210L, 5L, 96L, 41L },
                new List<object> { 9L, 312.5, 140L, 0L, 4L, 3L, -1L, 1210L, 5L, 96L, 41L },
                new List<object> { 9L, double.NaN, 140L, 0L, 4L, 3L, 4L, 1210L, 5L, 96L, 41L },
                new List<object> { 9L, 312.5, 140L, 0L, 40L, 3L, 4L, 1210L, 5L, 96L, 41L },
            };
            foreach (List<object> b in broken)
            {
                if (ArenaRules.FinalFrom(b, true) != null)
                    bad++;
            }
            Assert.That(bad == 0, Is.True, GStr.Format(
                "numbers that cannot be (more hits than shots, HP over 200, text, NaN, a missing field) are dropped (%d got through)", bad));
        }

        /// run_tests.gd _test_release_fixes, its death_cause check (the last of its 14, a loop over 7 cases): the word
        /// a fighter's way out gets from its last hit and its killer. Godot sets the victim's last_hit_cause and calls
        /// the arena script's death_cause(victim, killer) with another bot as the killer, none (null) or the victim.
        [Test]
        public void TestReleaseFixes_DeathCause()
        {
            // [the victim's last_hit_cause, the killer: "k" another fighter, null none, "v" the victim; the death]
            var cases = new (string cause, string killer, string death)[] {
                ("zone", null, "zone"), ("fall", null, "fall"), ("left", null, "left"), ("frag", "k", "frag"), ("", "k", "gun"),
                ("", null, "zone"), ("frag", "v", "self"),
            };
            foreach (var (cause, killer, death) in cases)
            {
                string got = ArenaRules.DeathCause(cause, string.Equals(killer, "v", StringComparison.Ordinal), killer == null);
                Assert.That(string.Equals(got, death, StringComparison.Ordinal), Is.True,
                    GStr.Format("a death by %s is a %s death (%s)", cause, death, got));
            }
        }

        // --- the port's own -------------------------------------------------------------------------------------

        [Test]
        public void FinalNumbersGoBackToGodotsDictionary()
        {
            FinalNumbers f = ArenaRules.FinalFrom(new List<object> { 9L, 312.5, 140.5, 0L, 4L, 3L, 4L, 1210L, 5L, 96L, 41L }, true);
            GDict d = f.ToDict();
            Assert.That(d.Keys(), Is.EqualTo(FinalNumbers.KEYS), "Godot's keys in Godot's order");
            Assert.That(d["time"], Is.TypeOf<double>().And.EqualTo(312.5));
            Assert.That(d["host_hp"], Is.TypeOf<long>().And.EqualTo(141L), "140.5 rounds half away from zero");
            Assert.That(ArenaRules.FinalFrom(null, true), Is.Null, "no numbers: none");
            Assert.That(ArenaRules.FinalFrom(new List<object> { 9, 312.5, 140L, 0L, 4L, 3L, 4L, 1210L, 5L, 96L, 41L }, true), Is.Null,
                "a C# int is not one of Godot's numbers (the relay's events hold longs and doubles)");
        }

        [Test]
        public void TheZoneHurtsMoreTheLongerAFighterStaysOutside()
        {
            // _update_zone: 5 HP/s for the first 10 s outside, 10 to 20 s, then 20.
            var steps = new (double outside, double dps)[] {
                (0.0, 5.0), (9.999, 5.0), (10.0, 10.0), (19.999, 10.0), (20.0, 20.0), (1e9, 20.0), (double.NegativeInfinity, 5.0),
                (double.PositiveInfinity, 20.0), (double.NaN, 20.0),
            };
            foreach (var (outside, dps) in steps)
                Assert.That(ArenaRules.ZoneDps(outside), Is.EqualTo(dps), outside.ToString("R", CultureInfo.InvariantCulture));
        }

        [Test]
        public void TheOneVsOneSaysTheFloodShortlyAndTheTeamsAsLongAsBefore()
        {
            // elapsed s, the 1 vs 1's words, a team arena's
            var steps = new (double at, string quiet, string team)[] {
                (0.0, "", ""), (10.0, "", ""), (10.001, "", "FLOOD IN 10s"), (15.0, "", "FLOOD IN 5s"), (15.001, "FLOOD IN 5s", "FLOOD IN 5s"),
                (16.5, "FLOOD IN 4s", "FLOOD IN 4s"), (19.999, "FLOOD IN 1s", "FLOOD IN 1s"), (20.0, "WATER RISING", "WATER RISING"),
                (21.999, "WATER RISING", "WATER RISING"), (22.0, "", ""), (60.0, "", ""), (double.NaN, "", ""),
            };
            foreach (var (at, quiet, team) in steps)
            {
                string s = at.ToString("R", CultureInfo.InvariantCulture);
                Assert.That(ArenaRules.ZoneWarning(at, true), Is.EqualTo(quiet), "1 vs 1 at " + s);
                Assert.That(ArenaRules.ZoneWarning(at, false), Is.EqualTo(team), "teams at " + s);
            }
        }

        [Test, Category("NotOnThePhone")]   // (IL2CPP counts no thread's allocations)
        public void TheZoneAllocatesNothingPerTick()
        {
            // _update_zone runs on every physics tick of the fight (AGENTS.txt: per-frame code allocates nothing): a team
            // arena's warning through stage 1's last 10 s, the 1 vs 1's short one, who is inside and the damage outside.
            // Allocations.AssertNone runs the ticks twice: the first makes what is made once (the JIT's work, the
            // warning's texts); the second must allocate nothing, under dotnet and in Unity's Editor alike (which may
            // measure again).
            var center = new GVec3(1.5f, 0f, -2f);
            var fighter = new GVec3(19f, 0.5f, 7f);
            const double delta = 1.0 / 60.0;
            long shown = 0, shownQuiet = 0, runs = 0;
            double hurt = 0.0;
            Allocations.AssertNone("22 s of a fight's ticks", () =>
            {
                runs++;
                double outside = 0.0;
                for (int tick = 0; tick < 1320; tick++)
                {
                    double elapsed = tick * delta;
                    if (ArenaRules.ZoneWarning(elapsed, false).Length > 0)
                        shown++;
                    if (ArenaRules.ZoneWarning(elapsed, true).Length > 0)
                        shownQuiet++;
                    if (!ArenaRules.InZone(fighter, center, 15.0))
                    {
                        outside += delta;
                        hurt += ArenaRules.ZoneDps(outside) * delta;
                    }
                }
            });
            Assert.That(runs, Is.GreaterThanOrEqualTo(2L));
            Assert.That(shown, Is.EqualTo(runs * (599 + 120)), "the team arena's warning shows between 10 s and 22 s");
            Assert.That(shownQuiet, Is.EqualTo(runs * (299 + 120)), "the 1 vs 1's between 15 s and 22 s");
            Assert.That(hurt, Is.GreaterThan(0.0), "the fighter outside the zone is hurt");
        }

        [Test]
        public void TheZoneSeedTextIsZoneAndTheRound()
        {
            Assert.That(ArenaRules.ZoneSeedKey(1), Is.EqualTo("zone1"));
            Assert.That(ArenaRules.ZoneSeedKey(9), Is.EqualTo("zone9"));
            Assert.That(ArenaRules.ZoneSeedKey(-3), Is.EqualTo("zone-3"));
            Assert.That(ArenaRules.ZoneSeedKey(long.MinValue), Is.EqualTo("zone-9223372036854775808"));
        }

        [Test]
        public void TheDummyLooksForTheWholeFigure()
        {
            // dummy_spot's sight points: 4 heights (the eye's among them) across 3 offsets; every spot's distances
            // at a side before the next side.
            Assert.That(ArenaRules.DUMMY_SIGHT_HEIGHTS, Is.EqualTo(new[] { 0.25, 0.9, 1.6, 1.6 + 0.25 }));
            Assert.That(ArenaRules.DUMMY_SIGHT_ACROSS, Is.EqualTo(new[] { -0.4, 0.0, 0.4 }));
            Assert.That(ArenaRules.DummyRayFrom(new GVec3(1f, 0f, 2f)) == new GVec3(1f, 1.2f, 2f), Is.True);
            Assert.That(ArenaRules.DummyRayTo(new GVec3(1f, 0f, 2f)) == new GVec3(1f, -1.8f, 2f), Is.True);
            Assert.That(ArenaRules.DummyOffFloor(double.NaN, 0.0), Is.False, "a NaN floor is on the level (no comparison holds)");
        }
    }
}
