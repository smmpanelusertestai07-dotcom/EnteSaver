// Brain lane: Assets/WolfArena/Tests/Core.Rules/BotSteerTests.cs. The port's own checks of BotSteer, the sums of
// scripts/bot.gd (main b2353d6, the file's last commit 3508844) that its brain does on the bot's own frame: the facing
// _perceive reads, _perceive's range, field of view and alert, hear's range, _set_move_world's stick and
// _zone_clamp_move's stick (no golden rows hold these; each case is worked out by hand from bot.gd's lines).
using System;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Core.Rules.Tests
{
    [TestFixture]
    [Category("Golden")]
    public sealed class BotSteerTests
    {
        const float Tol = 1e-5f;

        static readonly double[] Yaws = { 0.0, 0.3, Math.PI / 2, 2.0, Math.PI, -1.1, -Math.PI / 2, 5.5 };

        static void Near(GVec3 actual, GVec3 expected, string what, float tol = Tol)
        {
            Assert.That(actual.x, Is.EqualTo(expected.x).Within(tol), what + " x");
            Assert.That(actual.y, Is.EqualTo(expected.y).Within(tol), what + " y");
            Assert.That(actual.z, Is.EqualTo(expected.z).Within(tol), what + " z");
        }

        static void Near(GVec2 actual, GVec2 expected, string what, float tol = Tol)
        {
            Assert.That(actual.x, Is.EqualTo(expected.x).Within(tol), what + " x");
            Assert.That(actual.y, Is.EqualTo(expected.y).Within(tol), what + " y");
        }

        // --- the facing and the turn ----------------------------------------------------------------------------

        [Test]
        public void TheBotFacesMinusZTurnedByItsYaw()
        {
            Near(BotSteer.Facing(0.0), GVec3.FORWARD, "yaw 0 faces -z");
            Near(BotSteer.Facing(Math.PI / 2), GVec3.LEFT, "yaw pi/2 faces -x");
            Near(BotSteer.Facing(Math.PI), GVec3.BACK, "yaw pi faces +z");
            Near(BotSteer.Facing(-Math.PI / 2), GVec3.RIGHT, "yaw -pi/2 faces +x");
            foreach (double yaw in Yaws)
            {
                Near(BotSteer.Facing(yaw), BotSteer.RotY(yaw, GVec3.FORWARD), "Facing is the basis turning -z, yaw " + yaw);
                Assert.That(BotSteer.Facing(yaw).Length(), Is.EqualTo(1f).Within(Tol), "a unit facing");
            }
        }

        [Test]
        public void TheInverseTurnUndoesTheTurn()
        {
            var vs = new[] { new GVec3(1f, 0f, 0f), new GVec3(0.3f, 2f, -4f), new GVec3(-7f, 0.5f, 1.25f) };
            foreach (double yaw in Yaws)
            foreach (GVec3 v in vs)
            {
                Near(BotSteer.InvRotY(yaw, BotSteer.RotY(yaw, v)), v, "InvRotY(RotY(v)), yaw " + yaw, 1e-4f);
                Near(BotSteer.RotY(yaw, BotSteer.InvRotY(yaw, v)), v, "RotY(InvRotY(v)), yaw " + yaw, 1e-4f);
                Assert.That(BotSteer.RotY(yaw, v).y, Is.EqualTo(v.y), "the turn keeps the height");
            }
        }

        // --- _set_move_world ------------------------------------------------------------------------------------

        [Test]
        public void TheStickMovesTheBotAlongTheWorldDirection()
        {
            Near(BotSteer.MoveFor(0.0, new GVec3(0f, 0f, -5f)), new GVec2(0f, 1f), "yaw 0, ahead: forward");
            Near(BotSteer.MoveFor(0.0, new GVec3(3f, 0f, 0f)), new GVec2(1f, 0f), "yaw 0, +x: right");
            Near(BotSteer.MoveFor(0.0, new GVec3(0f, 0f, 2f)), new GVec2(0f, -1f), "yaw 0, behind: back");
            Near(BotSteer.MoveFor(Math.PI / 2, new GVec3(-1f, 0f, 0f)), new GVec2(0f, 1f), "yaw pi/2 faces -x: forward");
            Near(BotSteer.MoveFor(Math.PI / 2, new GVec3(0f, 0f, -1f)), new GVec2(1f, 0f), "yaw pi/2, -z is its right");
            foreach (double yaw in Yaws)
            {
                var dir = new GVec3(2f, 0f, -0.7f);
                GVec2 m = BotSteer.MoveFor(yaw, dir);
                Assert.That(m.Length(), Is.EqualTo(1f).Within(Tol), "a full stick whatever the length");
                Near(BotSteer.RotY(yaw, new GVec3(m.x, 0f, -m.y)), dir.Normalized(), "the stick turned back, yaw " + yaw);
            }
        }

        [Test]
        public void AShortMoveStandsStill()
        {
            Assert.That(BotSteer.MoveFor(0.7, new GVec3(0.03f, 0f, -0.03f)), Is.EqualTo(GVec2.ZERO), "under MOVE_MIN");
            Assert.That(BotSteer.MoveFor(0.7, GVec3.ZERO), Is.EqualTo(GVec2.ZERO), "nothing");
            Assert.That(BotSteer.MoveFor(0.0, new GVec3(0f, 0f, -0.06f)).Length(), Is.EqualTo(1f).Within(Tol),
                "just over MOVE_MIN moves at full stick");
        }

        // --- _zone_clamp_move -----------------------------------------------------------------------------------

        [Test]
        public void TheClampLeavesAStickAloneAwayFromTheEdge()
        {
            var c = new GVec3(10f, 0f, -4f);
            var back = new GVec2(0f, -1f);
            Assert.That(BotSteer.ZoneClamp(new GVec2(0.03f, -0.03f), 0.0, new GVec3(10f, 0f, 15.5f), c, 20.0),
                Is.EqualTo(new GVec2(0.03f, -0.03f)), "a stick under CLAMP_STICK_MIN");
            Assert.That(BotSteer.ZoneClamp(back, 0.0, new GVec3(10.05f, 3f, -4f), c, 20.0), Is.EqualTo(back),
                "nearer the centre than CLAMP_CENTRE_M");
            Assert.That(BotSteer.ZoneClamp(back, 0.0, new GVec3(10f, 0f, 13.9f), c, 20.0), Is.EqualTo(back),
                "more than ZONE_CLAMP_IN inside the edge");
            Assert.That(BotSteer.ZoneClamp(new GVec2(0f, 1f), 0.0, new GVec3(10f, 0f, 15f), c, 20.0),
                Is.EqualTo(new GVec2(0f, 1f)), "near the edge but moving in");
            Assert.That(BotSteer.ZoneClamp(new GVec2(1f, 0f), 0.0, new GVec3(10f, 0f, 15f), c, 20.0),
                Is.EqualTo(new GVec2(1f, 0f)), "near the edge, along it");
        }

        [Test]
        public void TheClampDropsTheOutwardPartAndLeansBackIn()
        {
            // the bot 19 m out along +z from the centre, the zone 20 m: its stick's outward (+z) part goes, then 0.35 in
            var c = new GVec3(0f, 0f, 0f);
            var p = new GVec3(0f, 0f, 19f);
            Near(BotSteer.ZoneClamp(new GVec2(0f, -1f), 0.0, p, c, 20.0), new GVec2(0f, 0.35f), "straight back out: a lean in");
            Near(BotSteer.ZoneClamp(new GVec2(0.6f, -0.8f), 0.0, p, c, 20.0), new GVec2(0.6f, 0.35f), "back and right: the right stays");
            GVec2 big = BotSteer.ZoneClamp(new GVec2(1f, -1f), 0.0, p, c, 20.0);
            Assert.That(big.Length(), Is.EqualTo(1f).Within(Tol), "held to length 1");
            Near(big, new GVec2(1f, 0.35f).Normalized(), "held to length 1, its direction kept");
            Near(BotSteer.ZoneClamp(new GVec2(0f, -1f), 0.0, new GVec3(0f, 0f, 30f), c, 20.0), new GVec2(0f, 0.35f),
                "past the edge, the same");
            // turned: the bot faces +x (yaw -pi/2) on the zone's +x side; its back is the way in, forward the way out
            Near(BotSteer.ZoneClamp(new GVec2(0f, 1f), -Math.PI / 2, new GVec3(19f, 0f, 0f), c, 20.0),
                new GVec2(0f, -0.35f), "facing out, forward becomes a lean back in");
        }

        // --- _perceive's range, field of view and alert, and hear ----------------------------------------------

        [Test]
        public void TheBotLooksAheadWithinItsRange()
        {
            var eye = new GVec3(0f, 1.5f, 0f);
            Assert.That(BotSteer.Looks(0.0, eye, new GVec3(0f, 1.2f, -30f), 99.0, 99.0), Is.True, "ahead, 30 m");
            Assert.That(BotSteer.Looks(0.0, eye, new GVec3(0f, 1.2f, -84f), 99.0, 99.0), Is.True, "ahead, 84 m");
            Assert.That(BotSteer.Looks(0.0, eye, new GVec3(0f, 1.5f, -85.5f), 0.0, 0.0), Is.False, "past SIGHT_M even alerted");
            Assert.That(BotSteer.Looks(0.0, eye, new GVec3(0f, 1.2f, 30f), 99.0, 99.0), Is.False, "behind, 30 m");
            Assert.That(BotSteer.Looks(Math.PI, eye, new GVec3(0f, 1.2f, 30f), 99.0, 99.0), Is.True, "turned round");
        }

        [Test]
        public void TheFieldOfViewIsSeventyDegreesEachSide()
        {
            var eye = new GVec3(0f, 1.5f, 0f);
            foreach (double deg in new[] { 69.0, -69.0 })
            {
                double a = deg * Math.PI / 180.0;
                var chest = new GVec3((float)(-Math.Sin(a) * 20.0), 1.5f, (float)(-Math.Cos(a) * 20.0));
                Assert.That(BotSteer.Looks(0.0, eye, chest, 99.0, 99.0), Is.True, deg + " degrees off");
            }
            foreach (double deg in new[] { 71.0, -71.0, 120.0 })
            {
                double a = deg * Math.PI / 180.0;
                var chest = new GVec3((float)(-Math.Sin(a) * 20.0), 1.5f, (float)(-Math.Cos(a) * 20.0));
                Assert.That(BotSteer.Looks(0.0, eye, chest, 99.0, 99.0), Is.False, deg + " degrees off");
            }
        }

        [Test]
        public void AnAlertOrNearBotLooksEveryWay()
        {
            var eye = new GVec3(0f, 1.5f, 0f);
            var behind = new GVec3(0f, 1.2f, 30f);
            Assert.That(BotSteer.Looks(0.0, eye, behind, 3.9, 99.0), Is.True, "saw it 3.9 s ago");
            Assert.That(BotSteer.Looks(0.0, eye, behind, 4.0, 99.0), Is.False, "saw it 4 s ago");
            Assert.That(BotSteer.Looks(0.0, eye, behind, 99.0, 2.9), Is.True, "hit 2.9 s ago");
            Assert.That(BotSteer.Looks(0.0, eye, behind, 99.0, 3.0), Is.False, "hit 3 s ago");
            Assert.That(BotSteer.Looks(0.0, eye, new GVec3(0f, 1.5f, 5.9f), 99.0, 99.0), Is.True, "behind, 5.9 m");
            Assert.That(BotSteer.Looks(0.0, eye, new GVec3(0f, 1.5f, 6.1f), 99.0, 99.0), Is.False, "behind, 6.1 m");
            Assert.That(BotSteer.Looks(0.0, eye, eye, 99.0, 99.0), Is.True, "on top of it");
        }

        [Test]
        public void TheBotHearsWithinItsRangeTimesTheLoudness()
        {
            var me = new GVec3(1f, 0f, 1f);
            Assert.That(BotSteer.Hears(me, new GVec3(1f, 0f, 41f), 40.0, 1.0), Is.True, "a shot at 40 m");
            Assert.That(BotSteer.Hears(me, new GVec3(1f, 0f, 41.1f), 40.0, 1.0), Is.False, "a shot at 40.1 m");
            Assert.That(BotSteer.Hears(me, new GVec3(1f, 0f, 14.9f), 40.0, 0.35), Is.True, "a step at 13.9 m");
            Assert.That(BotSteer.Hears(me, new GVec3(1f, 0f, 15.1f), 40.0, 0.35), Is.False, "a step at 14.1 m");
            Assert.That(BotSteer.Hears(me, new GVec3(1f, 0f, 41f), BotSteer.HEAR_DEFAULT_M, 1.0), Is.True, "before configure");
            Assert.That(BotSteer.Hears(me, new GVec3(1f, 0f, 61f), BotRules.Level(2).Hear, 1.0),
                Is.EqualTo(60.0 <= BotRules.Level(2).Hear), "HARD's ear");
        }
    }
}
