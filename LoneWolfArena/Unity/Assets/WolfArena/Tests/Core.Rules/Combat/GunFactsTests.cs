// Guns lane: what the page GUNS and the gun pick say of a gun is what a fight does with it. Nothing here names a gun's
// number: the tables may change, the answers follow them. (With real fighters: Tests/Game/Fighters/GunFactsFightTests.cs.)
using System;
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Core.Rules.Combat;
using WolfArena.Core.Rules.Motion;

namespace WolfArena.Core.Rules.Tests
{
    [TestFixture]
    [Category("Golden")]
    public sealed class GunFactsTests
    {
        [SetUp]
        public void SetUp() => Services.Reset();

        [TearDown]
        public void TearDown() => Services.Reset();

        static IEnumerable<string> Guns() => Weapons.GunIds();

        // one pellet into `zone` at `m` metres as FighterBase.FireShot and TakeDamage work it out
        static double Pellet(WeaponDef d, string zone, double m) =>
            FighterRules.HitPoints(Weapons.DamageAt(d, d.Damage, m) * Weapons.ZoneMult(d, zone, m) * Weapons.PenMult(d, zone), zone);

        // the trigger held, every shot a hit: ticks of 1/60 s until 200 HP are gone; the shots, and the time after the first
        static (int shots, double seconds) Duel(string id, string zone, double m)
        {
            var w = new WeaponState(id);
            double hp = FighterRules.MAX_HP;
            int shots = 0;
            double t = 0.0, first = -1.0;
            while (hp > 0.0)
            {
                Assert.That(t, Is.LessThan(60.0), id + " never brings anyone down");
                if (w.CanFire())
                {
                    if (first < 0.0)
                        first = t;
                    w.Ammo = w.Def.Mag;             // (a reload is the page's own line)
                    w.OnFire();
                    shots++;
                    for (int p = 0; p < w.Def.Pellets; p++)
                        hp -= Pellet(w.Def, zone, m);
                }
                if (hp > 0.0)
                {
                    w.Tick(FighterMotion.Dt);
                    t += FighterMotion.Dt;
                }
            }
            return (shots, t - first);
        }

        [Test]
        public void TheHitsAndTheTimeAreThoseOfAFight([ValueSource(nameof(Guns))] string id)
        {
            GunFacts f = GunFacts.For(id);
            for (int i = 0; i < GunFacts.DISTANCES.Count; i++)
            {
                double m = GunFacts.DISTANCES[i];
                (int shots, double seconds) = Duel(id, "body", m);
                Assert.That(f.Hits[i], Is.EqualTo(shots), id + " at " + m + " m");
                Assert.That(f.Damage[i], Is.EqualTo(f.Def.Pellets * Pellet(f.Def, "body", m)), id + " at " + m + " m");
                // (a shot waits for a tick: up to 1/60 s more for each)
                Assert.That(seconds, Is.InRange(f.Seconds[i] - 1e-6, f.Seconds[i] + shots * FighterMotion.Dt + 1e-6), id + " at " + m + " m");
            }
            Assert.That(f.HeadHits, Is.EqualTo(Duel(id, "head", GunFacts.DISTANCES[0]).shots));
        }

        [Test]
        public void ALongerBarIsAlwaysTheBetterGun()
        {
            var guns = new List<string>(Guns());
            foreach (string a in guns)
                foreach (string b in guns)
                {
                    GunFacts x = GunFacts.For(a), y = GunFacts.For(b);
                    string who = a + " and " + b;
                    if (x.Hits[0] < y.Hits[0]) Assert.That(x.Fill(GunFacts.HITS), Is.GreaterThanOrEqualTo(y.Fill(GunFacts.HITS)), who);
                    if (x.Seconds[0] < y.Seconds[0]) Assert.That(x.Fill(GunFacts.TIME), Is.GreaterThanOrEqualTo(y.Fill(GunFacts.TIME)), who);
                    if (x.Def.FalloffStart > y.Def.FalloffStart) Assert.That(x.Fill(GunFacts.REACH), Is.GreaterThanOrEqualTo(y.Fill(GunFacts.REACH)), who);
                    if (x.Steady > y.Steady) Assert.That(x.Fill(GunFacts.STEADY), Is.GreaterThanOrEqualTo(y.Fill(GunFacts.STEADY)), who);
                    if (x.Def.Reload < y.Def.Reload) Assert.That(x.Fill(GunFacts.RELOAD), Is.GreaterThanOrEqualTo(y.Fill(GunFacts.RELOAD)), who);
                }
        }

        [Test]
        public void EveryBarHasItsNumberAndTellsTheGunsApart()
        {
            for (int bar = 0; bar < GunFacts.BARS.Count; bar++)
            {
                float least = 1f, most = 0f;
                foreach (string id in Guns())
                {
                    float k = GunFacts.For(id).Fill(bar);
                    Assert.That(k, Is.InRange(0.03f, 1f), GunFacts.BARS[bar] + " of " + id);
                    least = Math.Min(least, k);
                    most = Math.Max(most, k);
                    Assert.That(GunFacts.For(id).Value(bar), Is.Not.Empty, GunFacts.BARS[bar] + " of " + id);
                }
                Assert.That(most - least, Is.GreaterThan(0.3f), GunFacts.BARS[bar] + " looks the same for every gun");
            }
        }

        [Test]
        public void TheNumbersAreTheTablesOwn([ValueSource(nameof(Guns))] string id)
        {
            CultureInfo was = CultureInfo.CurrentCulture;
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            try
            {
                GunFacts f = GunFacts.For(id);
                Assert.That(f.Value(GunFacts.HITS), Is.EqualTo(f.Hits[0].ToString(CultureInfo.InvariantCulture)));
                Assert.That(GunFacts.Seconds1(f.Def.Reload), Is.EqualTo(f.Def.Reload.ToString("0.0", CultureInfo.InvariantCulture) + " s"));
                Assert.That(f.Value(GunFacts.RELOAD), Is.EqualTo(GunFacts.Seconds1(f.Def.Reload)));
                Assert.That(f.Value(GunFacts.TIME), Does.Not.Contain(","));
                Assert.That(f.Value(GunFacts.REACH), Is.EqualTo(((int)f.Def.FalloffStart).ToString(CultureInfo.InvariantCulture) + " m"));
                Assert.That(f.LastFact, Is.EqualTo(f.Def.Auto ? "STRAIGHT BULLETS" : "KICK"));
            }
            finally
            {
                CultureInfo.CurrentCulture = was;
            }
        }

        [Test]
        public void ABurstIsAsSteadyAsItsConeAndItsFirstBulletsGoStraight([ValueSource(nameof(Guns))] string id)
        {
            GunFacts f = GunFacts.For(id);
            Assert.That(f.Steady, Is.InRange(0.0, GunFacts.STEADY_SHOTS));
            if (f.Def.SpreadPerShot > 0.0 && f.Def.Auto)
                Assert.That(f.Straight, Is.EqualTo(Math.Max(1, Math.Min(f.Def.SpreadFree, GunFacts.STEADY_SHOTS))), id);
            if (f.Def.SpreadAds <= 0.0 && f.Def.SpreadPerShot <= 0.0)
                Assert.That(f.Steady, Is.EqualTo(GunFacts.STEADY_SHOTS), id);
        }

        [Test]
        public void AGunIsWeakWhereItNeedsHalfAgainAsManyHits([ValueSource(nameof(Guns))] string id)
        {
            GunFacts f = GunFacts.For(id);
            Assert.That(f.WeakAt(0), Is.False);
            for (int i = 1; i < 3; i++)
                Assert.That(f.WeakAt(i), Is.EqualTo(f.Hits[i] * 2 >= f.Hits[0] * 3), id);
        }

        [Test]
        public void AnUnknownGunReadsAsTheDefaultPickAndAKnownOneIsWorkedOutOnce()
        {
            Assert.That(GunFacts.For("no such gun"), Is.SameAs(GunFacts.For(Weapons.DEFAULT_PICK)));
            Assert.That(GunFacts.For(null), Is.SameAs(GunFacts.For(Weapons.DEFAULT_PICK)));
        }
    }
}
