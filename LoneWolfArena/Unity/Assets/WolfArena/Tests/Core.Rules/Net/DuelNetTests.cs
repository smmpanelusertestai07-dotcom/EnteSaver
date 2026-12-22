// duelnet lane (STEP 2), tests only: arena.gd's session sums that need no scene (DuelNet, NetRates): the other phone's
// numbers as points (_net_vec, _in_hall), the time a message takes (_one_way), the token buckets (_net_rate_ok), the
// bounds of a report (_max_remote_hit, the hit and shot rates, spawn_cap), the checks of a "sync" (_on_sync) and the
// host's word on a round (_net_decide). The arena that uses them: Tests/Game/Arena (SyncCheckTests, DropCheckTests).
using System;
using System.Collections.Generic;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Core.Rules.Combat;
using WolfArena.Core.Rules.Net;

namespace WolfArena.Core.Rules.Tests
{
    [Category("Golden")]
    public sealed class DuelNetTests
    {
        static readonly GRect2 Hall = new GRect2(-21f, -15f, 42f, 30f);

        [Test]
        public void AnEventsNumbersArePointsAndAnythingElseIsNaN()
        {
            var data = new List<object> { 1.5, 2L, -3.25, "x", null, true };
            GVec3 p = DuelNet.NetVec(data, 0);
            Assert.That(p.x, Is.EqualTo(1.5f));
            Assert.That(p.y, Is.EqualTo(2f), "a long from a local caller counts as the JSON's double");
            Assert.That(p.z, Is.EqualTo(-3.25f));
            GVec3 q = DuelNet.NetVec(data, 3);
            Assert.That(float.IsNaN(q.x) && float.IsNaN(q.y) && float.IsNaN(q.z), Is.True, "a text, nothing, a bool");
            GVec3 r = DuelNet.NetVec(data, 5);
            Assert.That(float.IsNaN(r.y) && float.IsNaN(r.z), Is.True, "past the end");
            Assert.That(r.IsFinite(), Is.False);
            Assert.That(DuelNet.NetVec(null, 0).IsFinite(), Is.False);
        }

        [Test]
        public void APointInTheHallIsInsideItsRectGrownAndNearItsFloor()
        {
            Assert.That(DuelNet.InHall(new GVec3(0f, 1f, 0f), Hall), Is.True);
            Assert.That(DuelNet.InHall(new GVec3(22.9f, 0f, 0f), Hall), Is.True, "the rect grown by 2 m");
            Assert.That(DuelNet.InHall(new GVec3(23.1f, 0f, 0f), Hall), Is.False);
            Assert.That(DuelNet.InHall(new GVec3(0f, 0f, -16.9f), Hall), Is.True);
            Assert.That(DuelNet.InHall(new GVec3(0f, 0f, -17.1f), Hall), Is.False);
            Assert.That(DuelNet.InHall(new GVec3(0f, -2.9f, 0f), Hall), Is.True);
            Assert.That(DuelNet.InHall(new GVec3(0f, -3f, 0f), Hall), Is.False, "y -3 is out");
            Assert.That(DuelNet.InHall(new GVec3(0f, 14.9f, 0f), Hall), Is.True);
            Assert.That(DuelNet.InHall(new GVec3(0f, 15f, 0f), Hall), Is.False, "y 15 is out");
            Assert.That(DuelNet.InHall(new GVec3(float.NaN, 0f, 0f), Hall), Is.False);
            Assert.That(DuelNet.InHall(new GVec3(0f, float.PositiveInfinity, 0f), Hall), Is.False);
        }

        [Test]
        public void TheOneWayTripIsHalfThePeersRoundTripElseTheRelaysElseAGuess()
        {
            Assert.That(DuelNet.OneWay(300, 40), Is.EqualTo(0.15).Within(1e-12));
            Assert.That(DuelNet.OneWay(80, -1), Is.EqualTo(0.04).Within(1e-12));
            Assert.That(DuelNet.OneWay(5000, -1), Is.EqualTo(0.5), "at most half a second");
            Assert.That(DuelNet.OneWay(-1, 120), Is.EqualTo(0.12).Within(1e-12), "phone, relay, phone");
            Assert.That(DuelNet.OneWay(-1, 900), Is.EqualTo(0.5));
            Assert.That(DuelNet.OneWay(-1, -1), Is.EqualTo(0.15));
            Assert.That(DuelNet.OneWay(0, 0), Is.EqualTo(0.15), "nothing measured yet");
        }

        [Test]
        public void ABucketTakesItsBurstThenItsRate()
        {
            var rates = new NetRates();
            Assert.That(rates.Tokens("hit"), Is.EqualTo(-1.0), "never asked");
            Assert.That(rates.Ok("hit", 2.0, 3.0, 1000), Is.True, "the first finds a full bucket");
            Assert.That(rates.Ok("hit", 2.0, 3.0, 1000), Is.True);
            Assert.That(rates.Ok("hit", 2.0, 3.0, 1000), Is.True);
            Assert.That(rates.Ok("hit", 2.0, 3.0, 1000), Is.False, "the burst is spent");
            Assert.That(rates.Ok("hit", 2.0, 3.0, 1250), Is.False, "half a token back");
            Assert.That(rates.Ok("hit", 2.0, 3.0, 1500), Is.True, "a whole one");
            Assert.That(rates.Tokens("hit"), Is.EqualTo(0.0).Within(1e-12));
            Assert.That(rates.Ok("shot", 2.0, 3.0, 1500), Is.True, "each kind has its own bucket");
            Assert.That(rates.Ok("hit", 2.0, 3.0, 60000), Is.True);
            Assert.That(rates.Tokens("hit"), Is.EqualTo(2.0).Within(1e-12), "never more than the burst");
        }

        [Test]
        public void AReportedHitIsBoundByTheWeaponsItMayHoldAndOnTheBodyByAFrag()
        {
            var pistol = new List<WeaponDef> { Weapons.Def(Weapons.SIDEARM), Weapons.Def("fists") };
            var shotgun = new List<WeaponDef> { Weapons.Def("sg"), Weapons.Def("fists") };
            foreach (string zone in new[] { "head", "body", "limb" })
            {
                Assert.That(DuelNet.MaxRemoteHit(pistol, zone), Is.GreaterThanOrEqualTo(Weapons.HitCap(pistol, zone)), zone);
                Assert.That(DuelNet.MaxRemoteHit(shotgun, zone), Is.GreaterThanOrEqualTo(Weapons.HitCap(shotgun, zone)), zone);
            }
            Assert.That(DuelNet.MaxRemoteHit(pistol, "body"), Is.GreaterThanOrEqualTo(GrenadeRules.BlastAt(0.0)),
                "a frag's blast lands on the body");
            Assert.That(DuelNet.MaxRemoteHit(pistol, "head"), Is.LessThan(GrenadeRules.BlastAt(0.0) + Weapons.HitCap(pistol, "head")));
            GVec2 rate = DuelNet.HitRate(pistol);
            Assert.That(rate, Is.EqualTo(Weapons.HitRate(pistol)));
            DuelNet.ShotRate(pistol, out double r, out double burst);
            Assert.That(r, Is.GreaterThan(1.0 / Weapons.MinInterval(pistol)), "headroom over the fastest trigger");
            Assert.That(burst, Is.GreaterThan(1.0));
        }

        [Test]
        public void AFighterUsesItsRoundsItemsOrACustomRoomsUpToTheCap()
        {
            var today = new RoomRules();
            Assert.That(DuelNet.SpawnCap(today, "wall"), Is.EqualTo((long)FighterRules.START_SHIELDS));
            Assert.That(DuelNet.SpawnCap(today, "grenade"), Is.EqualTo((long)FighterRules.START_GRENADES));
            var noThrows = new RoomRules(new GDict { { "throw", false } });
            Assert.That(DuelNet.SpawnCap(noThrows, "wall"), Is.Zero);
            Assert.That(DuelNet.SpawnCap(noThrows, "grenade"), Is.Zero);
            var walls = new RoomRules(new GDict { { "walls", true } });
            Assert.That(DuelNet.SpawnCap(walls, "wall"), Is.EqualTo(DuelNet.ROOM_SPAWN_CAP));
            Assert.That(DuelNet.SpawnCap(walls, "grenade"), Is.EqualTo((long)FighterRules.START_GRENADES));
            Assert.Throws<ArgumentNullException>(() => DuelNet.SpawnCap(null, "wall"));
        }

        static List<object> Sync() => new List<object>
        {
            3.0, 1.0, 12.5, 1.0, 2.0, 150.0, true, 1.0, 0.0, -2.0, "ar", "", "1:ar",
        };

        [Test]
        public void ASyncIsTwelveOrThirteenValuesOfTheirTypes()
        {
            Assert.That(DuelNet.SyncSizeOk(Sync()), Is.True);
            Assert.That(DuelNet.SyncOk(Sync(), 9), Is.True);
            List<object> twelve = Sync();
            twelve.RemoveAt(12);
            Assert.That(DuelNet.SyncOk(twelve, 9), Is.True, "an older build sends no picks");
            List<object> eleven = Sync();
            eleven.RemoveRange(11, 2);
            Assert.That(DuelNet.SyncSizeOk(eleven), Is.False);
            Assert.That(DuelNet.SyncOk(eleven, 9), Is.False);
            List<object> fourteen = Sync();
            fourteen.Add("x");
            Assert.That(DuelNet.SyncSizeOk(fourteen), Is.False);
            Assert.That(DuelNet.SyncSizeOk(null), Is.False);
            var bad = new Dictionary<int, object>
            {
                { 0, "3" }, { 1, null }, { 2, double.NaN }, { 3, double.PositiveInfinity }, { 5, new List<object>() },
                { 6, 1.0 }, { 7, false }, { 9, "0" }, { 10, 4.0 }, { 11, null }, { 12, 7L },
            };
            foreach (KeyValuePair<int, object> kv in bad)
            {
                List<object> d = Sync();
                d[kv.Key] = kv.Value;
                Assert.That(DuelNet.SyncOk(d, 9), Is.False, "value " + GStr.Num(kv.Key));
            }
        }

        [Test]
        public void ASyncsRoundAndPhaseAreTheMatchs()
        {
            List<object> d = Sync();
            d[0] = 0.0;
            Assert.That(DuelNet.SyncOk(d, 9), Is.False, "round 0");
            d[0] = 9.0;
            Assert.That(DuelNet.SyncOk(d, 9), Is.True);
            d[0] = 10.0;
            Assert.That(DuelNet.SyncOk(d, 9), Is.False, "past the last round");
            d = Sync();
            d[1] = 3.0;
            Assert.That(DuelNet.SyncOk(d, 9), Is.True, "BREAK");
            d[1] = 4.0;
            Assert.That(DuelNet.SyncOk(d, 9), Is.False);
            d[1] = -1.0;
            Assert.That(DuelNet.SyncOk(d, 9), Is.False);
        }

        [Test]
        public void TheHostsWordOnARound()
        {
            bool timedOut = false;
            Assert.That(DuelNet.Decide(true, 10.0, false, 0.0, 0.0, 120.0, ref timedOut, out int lostBy), Is.EqualTo(-1));
            Assert.That(lostBy, Is.EqualTo(1), "the host's player went down: the guest's round");
            Assert.That(DuelNet.Decide(false, 0.0, true, 10.0, 80.0, 0.0, ref timedOut, out lostBy), Is.EqualTo(1));
            Assert.That(lostBy, Is.EqualTo(-1));
            Assert.That(DuelNet.Decide(true, 10.0, true, 10.0 + DuelNet.DEATH_SETTLE_S * 0.9, 0.0, 0.0, ref timedOut,
                out lostBy), Is.Zero, "two deaths that close: a draw");
            Assert.That(lostBy, Is.Zero);
            Assert.That(DuelNet.Decide(true, 10.0, true, 10.0 + DuelNet.DEATH_SETTLE_S * 1.5, 0.0, 0.0, ref timedOut,
                out lostBy), Is.EqualTo(-1), "further apart: the first one down loses");
            Assert.That(lostBy, Is.EqualTo(1));
            Assert.That(DuelNet.Decide(true, 12.0, true, 11.0, 0.0, 0.0, ref timedOut, out lostBy), Is.EqualTo(1));
            Assert.That(lostBy, Is.EqualTo(-1));
            timedOut = true;
            Assert.That(DuelNet.Decide(false, 0.0, false, 0.0, 150.0, 100.0, ref timedOut, out lostBy), Is.EqualTo(1));
            Assert.That(timedOut, Is.True, "the time-out by HP");
            Assert.That(DuelNet.Decide(false, 0.0, false, 0.0, 100.0, 100.4, ref timedOut, out lostBy), Is.Zero,
                "within half a point: a draw");
            Assert.That(DuelNet.Decide(false, 0.0, false, 0.0, 100.0, 100.5, ref timedOut, out lostBy), Is.EqualTo(-1));
            Assert.That(DuelNet.Decide(true, 5.0, false, 0.0, 0.0, 30.0, ref timedOut, out lostBy), Is.EqualTo(-1));
            Assert.That(timedOut, Is.False, "a death decides it, not the clock");
            timedOut = true;
            DuelNet.Decide(true, 5.0, true, 5.1, 0.0, 0.0, ref timedOut, out _);
            Assert.That(timedOut, Is.False, "a draw of two deaths is no time-out either");
        }
    }
}
