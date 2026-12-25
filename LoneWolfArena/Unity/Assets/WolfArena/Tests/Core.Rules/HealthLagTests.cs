// What a hit has just taken, on the health line (Core.Rules HealthLag).
using System;
using NUnit.Framework;
using WolfArena.Core.Rules;

namespace WolfArena.Core.Rules.Tests
{
    public sealed class HealthLagTests
    {
        const double FULL = 200.0;

        [Test]
        public void OneHitsPartStandsAMomentAndGoes()
        {
            var lag = new HealthLag();
            lag.Set(FULL);
            lag.Step(140.0, FULL, 0.02);
            Assert.That(lag.Hp, Is.EqualTo(FULL), "it stands");
            for (double t = 0.02; t < HealthLag.HOLD_S - 0.03; t += 0.02)
                lag.Step(140.0, FULL, 0.02);
            Assert.That(lag.Hp, Is.EqualTo(FULL));
            double before = FULL;
            for (int i = 0; i < 40; i++)
            {
                lag.Step(140.0, FULL, 0.02);
                Assert.That(lag.Hp, Is.LessThanOrEqualTo(before).And.GreaterThanOrEqualTo(140.0));
                before = lag.Hp;
            }
            Assert.That(lag.Hp, Is.EqualTo(140.0), "gone, and never under the health");
        }

        /// Hit after hit the line must not say more than there is: only the first hit's part waits.
        [TestCase(0.30, 30.0)]
        [TestCase(0.30, 50.0)]
        [TestCase(0.20, 20.0)]
        [TestCase(0.10, 14.0)]
        [TestCase(0.45, 40.0)]
        public void UnderSteadyDamageItKeepsUp(double every, double damage)
        {
            foreach (double tick in new[] { 1.0 / 60.0, 1.0 / 30.0, 1.0 / 20.0 })
            {
                var lag = new HealthLag();
                lag.Set(FULL);
                double hp = FULL, next = 0.0, over = 0.0;
                for (double t = 0.0; t < 6.0; t += tick)
                {
                    if (t >= next)
                    {
                        hp = Math.Max(hp - damage, 1.0);
                        next += every;
                    }
                    lag.Step(hp, FULL, tick);
                    over = lag.Hp - hp > FULL * 0.10 ? over + tick : 0.0;
                    Assert.That(over, Is.LessThan(0.5), "at " + t + " s: " + lag.Hp + " drawn, " + hp + " left");
                }
                Assert.That(lag.Hp, Is.EqualTo(1.0));
            }
        }

        [Test]
        public void AHealAndASmallerRoomEndIt()
        {
            var lag = new HealthLag();
            lag.Set(FULL);
            lag.Step(60.0, FULL, 0.02);
            lag.Step(205.0, 205.0, 0.02);
            Assert.That(lag.Hp, Is.EqualTo(205.0), "healed over it");
            lag.Step(90.0, 100.0, 0.02);
            Assert.That(lag.Hp, Is.EqualTo(100.0), "never more than a full line");
            // the next hit after the last one's part has gone waits again
            for (int i = 0; i < 60; i++)
                lag.Step(90.0, 100.0, 0.02);
            lag.Step(70.0, 100.0, 0.02);
            lag.Step(70.0, 100.0, 0.1);
            Assert.That(lag.Hp, Is.EqualTo(90.0));
        }
    }
}
