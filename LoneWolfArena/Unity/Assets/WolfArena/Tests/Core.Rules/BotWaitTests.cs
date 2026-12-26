// What the bots of a team do until the doors open (Core.Rules/BotWait.cs), engine-free: which acts and how often, that they are home and
// face the way out in time, and that none leaves its place farther than it may, on the game's own legs in both halls' start rooms.
using System;
using System.Collections.Generic;
using NUnit.Framework;
using WolfArena.Core.Rules.Combat;
using WolfArena.Core.Rules.Map;
using WolfArena.Core.Rules.Motion;
using Act = WolfArena.Core.Rules.BotWait.Act;

namespace WolfArena.Core.Rules.Tests
{
    public sealed class BotWaitTests
    {
        const double Dt = FighterMotion.Dt, TURN = 185.0;

        sealed class Room : BotWait.IRoom
        {
            public Func<GVec3, GVec3, bool> IsFree = (a, b) => true;
            public Func<GVec3, bool> IsCrowded = at => false;
            public bool Free(GVec3 from, GVec3 to) => IsFree(from, to);
            public bool Crowded(GVec3 at) => IsCrowded(at);
        }

        static double Flat(GVec3 a, GVec3 b) => new GVec3(a.x - b.x, 0f, a.z - b.z).Length();
        static double Off(double a, double b) => Math.Abs(GMath.Wrapf(b - a, -Math.PI, Math.PI)) * 180.0 / Math.PI;

        /// One man of a team in his start room, on the game's legs.
        sealed class Man
        {
            public FighterMotionState Body;
            public readonly BotWait Wait = new BotWait();
            public double Farthest, First = -1.0;

            public void Tick(MotionWorld world, double doors, double now)
            {
                Wait.Tick(Dt, doors, Body.Position, TURN, ref Body.AimYaw);
                if (First < 0.0 && Wait.Acts > 0)
                    First = now;
                Body.MoveDir = BotSteer.MoveFor(Body.AimYaw, Wait.Way) * (float)Wait.Stick;
                Body.WantJump = Wait.Hop;
                FighterMotion.SetStance(ref Body, Wait.Knee ? Stance.Crouch : Stance.Stand, world);
                if (Body.OnFloor && !Wait.Hop && Wait.Way == GVec3.ZERO && Body.Velocity.Length() < 1e-4f)
                    return;                     // (he stands: a step would change nothing)
                Body = FighterMotion.Step(Body, world);
                Farthest = Math.Max(Farthest, Flat(Body.Position, Wait.Home));
            }
        }

        // the four of a team at their places in `map`'s first or second start room, its doors shut
        static Man[] Team(MapData map, MotionWorld world, bool second, ulong seed)
        {
            var men = new Man[4];
            double yaw = second ? map.SpawnBYaw : map.SpawnAYaw;
            for (int i = 0; i < men.Length; i++)
            {
                GVec3 at = TeamRules.SpawnSpot(second ? map.SpawnB : map.SpawnA, yaw, i);
                men[i] = new Man { Body = FighterMotion.Spawn(at, yaw, world) };
            }
            for (int i = 0; i < men.Length; i++)
            {
                Man me = men[i];
                bool Near(GVec3 at)
                {
                    foreach (Man m in men)
                        if (m != me && Math.Min(Flat(m.Body.Position, at), Math.Min(Flat(m.Wait.Goal, at), Flat(m.Wait.Home, at))) < BotWait.CLEAR_M)
                            return true;
                    return false;
                }
                me.Wait.Begin(me.Body.Position, yaw, 1.5 + i * 0.5, seed * 8UL + (ulong)i, new Room
                {
                    IsFree = (from, to) => !Near(to) && BotWait.Open(world, from, to),
                    IsCrowded = Near,
                });
            }
            return men;
        }

        [Test]
        public void In200Waits_EachStaysNearItsPlace_AndStandsThereFacingTheWayOutAsTheDoorsOpen()
        {
            int men = 0, acts = 0, walked = 0;
            foreach (int id in new[] { Maps.CargoCage, Maps.CoachShed })
            {
                MapData map = Maps.Of(id);
                MotionWorld world = MapWorld.Build(map, true);
                for (int k = 0; k < 25; k++)
                {
                    Man[] team = Team(map, world, k % 2 == 1, (ulong)(k + 1));
                    double doors = TeamRules.TEAM_PREP_S;
                    for (; doors > 0.0; doors -= Dt)
                    {
                        foreach (Man m in team)
                            m.Tick(world, doors, TeamRules.TEAM_PREP_S - doors);
                        if (doors > BotWait.LAST_S - 0.2)
                            continue;
                        foreach (Man m in team)
                        {
                            string who = map.Name + " " + k + ", " + doors.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + " s before";
                            Assert.That(Flat(m.Body.Position, m.Wait.Home), Is.LessThan(0.08), who + ": home");
                            Assert.That(Off(m.Body.AimYaw, m.Wait.HomeYaw), Is.LessThan(1.0), who + ": it faces the way out");
                            Assert.That(m.Body.OnFloor && m.Body.Stance == Stance.Stand, Is.True, who + ": on its feet");
                        }
                    }
                    foreach (Man m in team)
                    {
                        men++;
                        acts += m.Wait.Acts;
                        if (m.Farthest > 0.7)
                            walked++;
                        Assert.That(m.Farthest, Is.LessThan(BotWait.FAR_M), map.Name + " " + k);
                        Assert.That(m.Wait.Acts, Is.GreaterThan(0), map.Name + " " + k + ": none stands like a doll");
                        Assert.That(m.First, Is.GreaterThan(1.5), "the first after its own pick");
                    }
                }
            }
            Assert.That(men, Is.EqualTo(200));
            TestContext.WriteLine(acts + " acts, " + walked + " men who walked");
            Assert.That(acts / (double)men, Is.InRange(2.0, 4.0), "acts a man");
            Assert.That(walked / (double)men, Is.InRange(0.25, 0.75), "men who took a walk");
        }

        [Test]
        public void TheyLookWalkHopAndCrouchAsOftenAsTheyShould_EachAfterAPause()
        {
            var n = new Dictionary<Act, int>();
            double yaw = 0.0, began = -9.0, least = 99.0, most = 0.0;
            var w = new BotWait();
            GVec3 at = GVec3.ZERO;
            w.Begin(at, yaw, 2.0, 7UL, new Room());
            int acts = 0;
            for (double t = 0.0; t < 6000.0; t += 0.05)
            {
                w.Tick(0.05, 1000.0, at, TURN, ref yaw);
                at += w.Way.LimitLength(1f) * (float)Math.Min(w.Stick * 0.4, w.Way.Length());
                if (w.Acts == acts)
                    continue;
                acts = w.Acts;
                n[w.Now] = (n.TryGetValue(w.Now, out int k) ? k : 0) + 1;
                if (began >= 0.0)
                {
                    least = Math.Min(least, t - began);
                    most = Math.Max(most, t - began);
                }
                began = t;
            }
            TestContext.WriteLine(acts + " acts in 6000 s, " + least + " to " + most + " s apart");
            Assert.That(acts, Is.InRange(2000, 3000));
            Assert.That(n[Act.LOOK] / (double)acts, Is.EqualTo(BotWait.LOOKS).Within(0.04));
            Assert.That(n[Act.ASIDE] / (double)acts, Is.EqualTo(BotWait.WALKS).Within(0.04));
            Assert.That(n[Act.JUMP] / (double)acts, Is.EqualTo(BotWait.HOPS).Within(0.03));
            Assert.That(n[Act.CROUCH] / (double)acts, Is.EqualTo(1.0 - BotWait.LOOKS - BotWait.WALKS - BotWait.HOPS).Within(0.03));
            Assert.That(least, Is.GreaterThan(BotWait.GAP_MIN_S - 0.06));
            Assert.That(most, Is.LessThan(5.5), "the longest walk and a pause");
        }

        [Test]
        public void ItLooksFortyToNinetyDegreesAside_AtHalfTheTurnOfAFight()
        {
            var w = new BotWait();
            double yaw = 0.0, far = 0.0;
            var looks = new List<double>();
            w.Begin(GVec3.ZERO, 0.0, 0.0, 3UL, new Room { IsFree = (a, b) => false });
            for (double t = 0.0; t < 400.0; t += Dt)
            {
                double before = yaw;
                w.Tick(Dt, 1000.0, GVec3.ZERO, TURN, ref yaw);
                Assert.That(Off(before, yaw), Is.LessThanOrEqualTo(TURN * BotWait.LOOK_TURN * Dt + 1e-6));
                Assert.That(w.Way, Is.EqualTo(GVec3.ZERO), "no room for a step: it stays");
                far = w.Now == Act.LOOK ? Math.Max(far, Off(0.0, yaw)) : 0.0;
                if (w.Now == Act.LOOK && Off(before, yaw) < 1e-9)
                    looks.Add(Off(0.0, yaw));
            }
            Assert.That(looks, Is.Not.Empty);
            Assert.That(looks, Has.All.InRange(BotWait.LOOK_MIN_DEG - 0.01, BotWait.LOOK_MAX_DEG + 0.01));
        }

        [Test]
        public void TheDoorsOpenSoonerThanTheySaid_ItIsHomeAllTheSame()
        {
            // (a counter closes three seconds after everybody is ready)
            MapData map = Maps.Of(Maps.CargoCage);
            MotionWorld world = MapWorld.Build(map, true);
            for (int k = 0; k < 20; k++)
            {
                Man[] team = Team(map, world, false, (ulong)(100 + k));
                double doors = 12.0, cut = 4.0 + k * 0.2;
                for (double t = 0.0; doors > 0.0; doors -= Dt, t += Dt)
                {
                    if (t >= cut && doors > 3.0)
                        doors = 3.0;
                    foreach (Man m in team)
                        m.Tick(world, doors, t);
                }
                foreach (Man m in team)
                {
                    Assert.That(Flat(m.Body.Position, m.Wait.Home), Is.LessThan(0.08), "home");
                    Assert.That(Off(m.Body.AimYaw, m.Wait.HomeYaw), Is.LessThan(1.0), "facing the way out");
                }
            }
        }

        [Test]
        public void SomebodyInItsWay_ItTurnsBack_AndNeverStandsInHim()
        {
            GVec3 him = new GVec3(500f, 0f, 0f);
            var room = new Room { IsCrowded = at => Flat(at, him) < BotWait.CLEAR_M };
            room.IsFree = (from, to) => !room.IsCrowded(to);
            var world = new MotionWorld();
            world.AddBox(new GVec3(0f, -0.5f, 0f), new GVec3(50f, 0.5f, 50f), 0f);
            var m = new Man { Body = FighterMotion.Spawn(GVec3.ZERO, 0.0, world) };
            m.Wait.Begin(GVec3.ZERO, 0.0, 0.0, 11UL, room);
            int turned = 0;
            for (double t = 0.0; t < 600.0; t += Dt)
            {
                Act before = m.Wait.Now;
                m.Tick(world, 1000.0, t);
                if (before != Act.ASIDE && m.Wait.Now == Act.ASIDE)
                    him = m.Wait.Goal;                          // he walks to where it is going
                else if (before == Act.ASIDE && m.Wait.Now == Act.HOME)
                    turned++;
                if (m.Wait.Now == Act.STAND)
                    him = new GVec3(500f, 0f, 0f);
                Assert.That(m.Wait.Now, Is.Not.EqualTo(Act.REST), "it never stops beside him");
            }
            Assert.That(turned, Is.GreaterThan(20));

            // he stands on its own place: it waits where it is, and goes home once he is gone
            while (m.Wait.Now != Act.REST)
            {
                him = new GVec3(500f, 0f, 0f);
                m.Tick(world, 1000.0, 0.0);
            }
            him = GVec3.ZERO;
            for (int i = 0; i < 600; i++)
            {
                m.Tick(world, 5.0 - i * Dt, 0.0);
                Assert.That(Flat(m.Body.Position, him), Is.GreaterThan(BotWait.WALK_MIN_M - 0.1));
            }
            him = new GVec3(500f, 0f, 0f);
            for (int i = 0; i < 120; i++)
                m.Tick(world, 1.0, 0.0);
            Assert.That(Flat(m.Body.Position, GVec3.ZERO), Is.LessThan(0.08));
        }

        [Test]
        public void TheSameSeedTheSameActs_AndNothingIsAllocated()
        {
            var a = new BotWait();
            var b = new BotWait();
            double ya = 0.0, yb = 0.0;
            var room = new Room();
            a.Begin(GVec3.ZERO, 0.0, 1.0, 42UL, room);
            b.Begin(GVec3.ZERO, 0.0, 1.0, 42UL, room);
            for (int i = 0; i < 6000; i++)
            {
                a.Tick(Dt, 1000.0, GVec3.ZERO, TURN, ref ya);
                b.Tick(Dt, 1000.0, GVec3.ZERO, TURN, ref yb);
                Assert.That(a.Now == b.Now && ya == yb && a.Goal == b.Goal, Is.True);
            }
            double y = 0.0;
            Allocations.AssertNone("a bot's wait", () =>
            {
                for (int i = 0; i < 6000; i++)
                    a.Tick(Dt, 1000.0, GVec3.ZERO, TURN, ref y);
            });
            a.End();
            Assert.That(a.On, Is.False);
            a.Tick(Dt, 1000.0, GVec3.ZERO, TURN, ref y);
            Assert.That(a.Way == GVec3.ZERO && !a.Hop && !a.Knee, Is.True, "over: no more of it");
        }
    }
}
