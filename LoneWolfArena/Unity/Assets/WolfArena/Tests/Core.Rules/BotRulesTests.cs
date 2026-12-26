// Foundation lane: tests/match_unit_check.gd (the Godot game at the pin 19eeff1, its last commit there ec25bb8), its
// checks of bot.gd's levels (BotRules.DIFF: _bot_levels), each _check an assertion with Godot's own words; then the
// port's own checks of what no golden row holds (a new bot's zone state and reset_for_round's part of it, a bot's
// ticks allocating nothing).
using System;
using System.Collections.Generic;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Core.Rules.Tests
{
    [TestFixture]
    [Category("Golden")]
    public sealed class BotRulesTests
    {
        /// match_unit_check.gd _bot_levels: every number keeps EASY &lt;= NORMAL &lt;= HARD in strength (lower is harder
        /// for reaction, error and pause), strictly for reaction, error and head; NORMAL nearer EASY than HARD in
        /// reaction and aim: how many times as slow, how many times as wide (a cone's width is felt by its share).
        [Test]
        public void BotLevels()
        {
            var lowerIsHarder = new[] { "reaction", "error", "pause" };
            var strict = new[] { "reaction", "error", "head" };
            var bad = new List<string>();
            foreach (string k in BotLevel.KEYS)
            {
                double e = Number(BotRules.DIFF[0].Get(k));
                double n = Number(BotRules.DIFF[1].Get(k));
                double h = Number(BotRules.DIFF[2].Get(k));
                double sgn = Array.IndexOf(lowerIsHarder, k) >= 0 ? -1.0 : 1.0;
                if (sgn * (n - e) < 0.0 || sgn * (h - n) < 0.0
                    || (Array.IndexOf(strict, k) >= 0 && (sgn * (n - e) <= 0.0 || sgn * (h - n) <= 0.0)))
                    bad.Add(k);
            }
            Assert.That(bad.Count == 0 && BotRules.DIFF[0].ToDict().Count == BotRules.DIFF[1].ToDict().Count
                && BotRules.DIFF[2].ToDict().Count == BotRules.DIFF[1].ToDict().Count, Is.True,
                "the bot's levels go EASY < NORMAL < HARD [" + string.Join(", ", bad) + "]");
            bool nearEasy = true;
            foreach (string k in new[] { "reaction", "error" })
            {
                nearEasy = nearEasy && Number(BotRules.DIFF[0].Get(k)) / Number(BotRules.DIFF[1].Get(k))
                    < Number(BotRules.DIFF[1].Get(k)) / Number(BotRules.DIFF[2].Get(k));
            }
            Assert.That(nearEasy, Is.True, "NORMAL is nearer EASY than HARD in reaction and aim");
        }

        /// GDScript's float(v) of a level's number (a double, or a long for the burst sizes).
        static double Number(object v) => v is long l ? l : (double)v;

        // --- the port's own -------------------------------------------------------------------------------------

        [Test]
        public void ANewBotHoldsBotGdsZoneState()
        {
            var z = new BotZone();
            Assert.That(z.Goal == GVec3.INF && !z.Hold && double.IsPositiveInfinity(z.Best) && z.ProgressT == 0.0
                && z.Turn == 0.0 && z.GoalTimer == 0.0, Is.True, "bot.gd's initial values");
        }

        [Test]
        public void ResetForRoundForgetsTheZoneButTheHold()
        {
            var z = new BotZone {
                Goal = new GVec3(1f, 2f, 3f), Hold = true, Best = 4.0, ProgressT = 1.5, Turn = Math.PI, GoalTimer = 0.25,
            };
            z.ResetForRound();
            Assert.That(z.Goal == GVec3.INF && double.IsPositiveInfinity(z.Best) && z.ProgressT == 0.0 && z.Turn == 0.0
                && z.GoalTimer == 0.0, Is.True, "reset_for_round sets the zone's fields back");
            Assert.That(z.Hold, Is.True, "reset_for_round leaves _zone_hold (the next _zone_pressure sets it)");
        }

        [Test, Category("NotOnThePhone")]   // (IL2CPP counts no thread's allocations)
        public void TheBotsSumsAllocateNothingPerTick()
        {
            // _face_point and _zone_pressure run on every tick of the bot's _think, _range_band on every tick it fights
            // (AGENTS.txt: per-frame code allocates nothing). Allocations.AssertNone runs the ticks twice: the first
            // makes what is made once (the JIT's work); the second must allocate nothing, under dotnet and in Unity's
            // Editor alike (which may measure again).
            var zone = new BotZone();
            var rng = new Pcg32(404UL);
            Func<GVec3, GVec3> closestNavPoint = p => p + new GVec3(0.25f, 0f, -0.125f);
            var eye = new GVec3(0f, 1.6f, 0f);
            var position = new GVec3(30f, 0f, 8f);
            double yaw = 0.0, pitch = 0.0, far = 0.0;
            long pressed = 0, runs = 0;
            Allocations.AssertNone("10 s of a bot's ticks", () =>
            {
                runs++;
                for (int tick = 0; tick < 600; tick++)
                {
                    var target = new GVec3((float)(tick % 40) - 20f, 1.4f, -12f);
                    BotRules.FacePoint(eye, target, BotRules.DIFF[1].Turn, 1.0, 1.0 / 60.0, ref yaw, ref pitch);
                    if (BotRules.ZonePressure(zone, position, 1.0 / 60.0, GVec3.ZERO, 20.0, closestNavPoint, rng))
                        pressed++;
                    far += BotRules.RangeBand(tick % 2 == 0 ? "SMG" : "SNIPER").y;
                }
            });
            Assert.That(runs, Is.GreaterThanOrEqualTo(2L));
            Assert.That(pressed, Is.EqualTo(runs * 600), "a bot far outside the zone heads in on every tick");
            Assert.That(zone.Goal != GVec3.INF && far > 0.0 && !double.IsNaN(yaw + pitch), Is.True);
        }

        [Test]
        public void ALevelIsReadByItsKeys()
        {
            BotLevel normal = BotRules.Level(1);
            Assert.That(normal.ToDict().Keys(), Is.EqualTo(BotLevel.KEYS), "bot.gd's keys in its order");
            Assert.That(normal.Get("burst_max"), Is.TypeOf<long>().And.EqualTo(6L));
            Assert.That(normal.Get("turn"), Is.TypeOf<double>().And.EqualTo(185.0));
            Assert.That(() => normal.Get("aim"), Throws.InstanceOf<KeyNotFoundException>());
            Assert.That(BotRules.Level(-1), Is.SameAs(BotRules.DIFF[0]));
            Assert.That(BotRules.Level(long.MaxValue), Is.SameAs(BotRules.DIFF[2]));
        }

        [Test]
        public void ABotHelpsAKnockedPlayerOnlyInTime_AndWhereTheZoneLetsIt()
        {
            Assert.That(BotRules.HelpsInTime(9.0, 7.1, 0.0, 30.0), Is.True, "2 s to walk and 5 to spare");
            Assert.That(BotRules.HelpsInTime(9.0, 6.9, 0.0, 30.0), Is.False);
            Assert.That(BotRules.HelpsInTime(25.0, 30.0, 0.0, 30.0), Is.True);
            Assert.That(BotRules.HelpsInTime(25.1, 30.0, 0.0, 30.0), Is.False, "too far");
            Assert.That(BotRules.HelpsInTime(double.PositiveInfinity, 30.0, 0.0, 30.0), Is.False, "no way leads there");
            Assert.That(BotRules.HelpsInTime(3.0, 30.0, 27.4, 30.0), Is.True);
            Assert.That(BotRules.HelpsInTime(3.0, 30.0, 27.6, 30.0), Is.False, "the zone would drive it away from him");
            Assert.That(BotRules.HelpsInTime(3.0, 30.0, 2.0, 3.0), Is.True, "the last circle: as near its edge as the bots stand");
            Assert.That(BotRules.HelpsInTime(3.0, 30.0, 2.2, 3.0), Is.False);
            Assert.That(BotRules.HELP_WALL, Is.EqualTo(new[] { 0.3, 0.6, 0.9 }), "EASY, NORMAL, HARD");
        }
    }
}
