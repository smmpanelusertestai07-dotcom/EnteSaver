// How a bot fights from behind a cover (Core.Rules/BotPeek.cs), engine-free: what sends it there and how often, and the round of
// waiting, stepping out, shooting and going back, with everything that ends it.
using System;
using System.Collections.Generic;
using NUnit.Framework;

namespace WolfArena.Core.Rules.Tests
{
    public sealed class BotPeekTests
    {
        const double Dt = 1.0 / 60.0, Never = double.NegativeInfinity;
        static readonly GVec3 COVER = new GVec3(3f, 0f, 2f);

        // One it could go for: `n` guns that ran empty one after the other, `m` m away: how often it goes.
        static double Goes(double chance, double m, int n = 4000)
        {
            var rng = new Pcg32 { Seed = 5 };
            int went = 0;
            var p = new BotPeek();
            for (int i = 0; i < n; i++)
            {
                p.Wants(BotPeek.ASK_S, false, Never, m, chance, rng);
                if (p.Wants(BotPeek.ASK_S, true, Never, m, chance, rng))
                    went++;
            }
            return went / (double)n;
        }

        [Test]
        public void AnEmptyGunSendsItThere_AsOftenAsItsLevelSays_FromFarOnly()
        {
            Assert.That(BotPeek.CHANCE, Is.EqualTo(new[] { 0.25, 0.5, 0.8 }), "EASY, NORMAL, HARD");
            foreach (double chance in BotPeek.CHANCE)
                Assert.That(Goes(chance, 12.0), Is.EqualTo(chance).Within(0.03));
            Assert.That(Goes(0.8, 8.0), Is.EqualTo(0.0), "8 m off: it fights in the open");
            Assert.That(Goes(0.0, 12.0), Is.EqualTo(0.0), "the first bot of a new player");
        }

        [Test]
        public void TwoHitsInASecondSendItThere_OneDoesNot()
        {
            var rng = new Pcg32 { Seed = 5 };
            var p = new BotPeek();
            Assert.That(p.Wants(1.0, false, 10.0, 12.0, 1.0, rng), Is.False, "one hit");
            Assert.That(p.Wants(1.0, false, 10.0, 12.0, 1.0, rng), Is.False, "the same hit still");
            Assert.That(p.Wants(1.0, false, 11.1, 12.0, 1.0, rng), Is.False, "the next 1.1 s later");
            Assert.That(p.Wants(1.0, false, 11.9, 12.0, 1.0, rng), Is.True, "and one 0.8 s after that");
            Assert.That(p.Wants(1.0, false, 11.9, 12.0, 1.0, rng), Is.False, "asked once for each");
            Assert.That(p.Wants(0.1, false, 12.0, 12.0, 1.0, rng), Is.True, "another hit");
            Assert.That(p.Wants(0.1, false, 12.1, 12.0, 1.0, rng), Is.False, "0.1 s later: it asks the hall every 0.7 s at most");
        }

        [Test]
        public void AnEmptyGunIsOneMoment_NotEveryTickItStaysEmpty()
        {
            var rng = new Pcg32 { Seed = 5 };
            var p = new BotPeek();
            int asked = 0;
            for (double t = 0.0; t < 3.0; t += Dt)
            {
                ulong before = rng.State;
                p.Wants(Dt, true, Never, 12.0, 0.5, rng);
                asked += rng.State != before ? 1 : 0;
            }
            Assert.That(asked, Is.EqualTo(1), "one draw while it loads");
        }

        /// What it did in one stay behind a cover, tick by tick: `there` s after each step begins it has made it.
        sealed class Stay
        {
            public readonly BotPeek Peek = new BotPeek();
            public readonly List<BotPeek.P> Did = new List<BotPeek.P>();
            public readonly Pcg32 Rng = new Pcg32 { Seed = 7 };
            public double All, Hit = Never, Dist = 12.0, Way = 0.3;
            public Func<BotPeek.P, double, bool> Sees = (p, t) => p == BotPeek.P.FIRE || p == BotPeek.P.IN;
            public Func<BotPeek.P, double, bool> BurstOver = (p, t) => p == BotPeek.P.FIRE && t > 0.6 && (t - 0.6) % 0.6 < Dt;
            public Func<BotPeek.P, double, bool> Loads = (p, t) => false;
            public Func<BotPeek.P, double, bool> Empty = (p, t) => false;

            BotPeek.P last = BotPeek.P.NONE;
            double since;

            public Stay() => Peek.Go(COVER);

            public void Run(double seconds)
            {
                for (double t = 0.0; t < seconds && Peek.On; t += Dt, All += Dt)
                {
                    BotPeek.P p = Peek.Phase;
                    since = p == last ? since + Dt : 0.0;
                    if (p != last)
                        Did.Add(p);
                    last = p;
                    Peek.Step(Dt, p != BotPeek.P.BEHIND && p != BotPeek.P.FIRE && since >= Way, Sees(p, since), Loads(p, since),
                        Empty(p, since), Hit, BurstOver(p, since), Dist, Rng);
                }
            }
        }

        [Test]
        public void ItWaitsLooksOutShootsAndGoesBack_ThreeTimesAtMost()
        {
            var s = new Stay();
            s.Run(60.0);
            var round = new[] { BotPeek.P.BEHIND, BotPeek.P.OUT, BotPeek.P.FIRE, BotPeek.P.BACK };
            var all = new List<BotPeek.P> { BotPeek.P.IN };
            for (int i = 0; i < 3; i++)
                all.AddRange(round);
            all.Add(BotPeek.P.BEHIND);
            Assert.That(s.Did, Is.EqualTo(all.GetRange(0, s.Did.Count)), "in this order");
            Assert.That(s.Peek.On, Is.False, "and it is done with the place");
            Assert.That(s.All, Is.LessThanOrEqualTo(BotPeek.ALL_S + 2 * Dt), "after nine seconds at most");
            Assert.That(s.Did.Count, Is.GreaterThan(5), "it has looked out more than once");
            Assert.That(s.Peek.Wants(1.0, false, 100.0, 12.0, 1.0, s.Rng) || s.Peek.Wants(1.0, false, 100.5, 12.0, 1.0, s.Rng), Is.False,
                "two seconds later it does not go behind the next one yet");
        }

        [Test]
        public void ItStaysBehindTheCoverWhileItLoads()
        {
            var s = new Stay { Loads = (p, t) => p == BotPeek.P.BEHIND && t < 2.4 };
            s.Run(0.3 + 2.3);
            Assert.That(s.Did, Is.EqualTo(new[] { BotPeek.P.IN, BotPeek.P.BEHIND }), "2.3 s behind it: longer than it waits else");
            s.Run(0.5);
            Assert.That(s.Did, Does.Contain(BotPeek.P.OUT), "loaded: it looks out");
        }

        [Test]
        public void AnEmptyGunAndTwoHitsSendItBack()
        {
            var s = new Stay { Empty = (p, t) => p == BotPeek.P.FIRE && t > 0.2 };
            s.Run(2.2);
            Assert.That(s.Did, Does.Contain(BotPeek.P.BACK), "empty: back");

            s = new Stay();
            for (int i = 0; i < 600 && s.Peek.Phase != BotPeek.P.FIRE; i++)
                s.Run(Dt);
            Assert.That(s.Peek.Phase, Is.EqualTo(BotPeek.P.FIRE));
            s.Hit = 50.0;
            s.Run(Dt);
            Assert.That(s.Peek.Phase, Is.EqualTo(BotPeek.P.FIRE), "one hit");
            s.Hit = 50.4;
            s.Run(Dt);
            Assert.That(s.Peek.Phase, Is.EqualTo(BotPeek.P.BACK), "and another");
        }

        [Test]
        public void ItGivesTheCoverUp_WhenHeIsNear_WhenHeSeesItThere_AndWhenHeIsGone()
        {
            var near = new Stay();
            near.Run(0.5);
            near.Dist = 5.5;
            near.Run(Dt);
            Assert.That(near.Peek.On, Is.False, "he is 5.5 m off");

            var seen = new Stay { Sees = (p, t) => true };
            seen.Run(0.3 + 0.3);
            Assert.That(seen.Peek.Phase, Is.EqualTo(BotPeek.P.BEHIND));
            Assert.That(seen.Peek.Hidden, Is.False, "he sees it there");
            seen.Run(0.2);
            Assert.That(seen.Peek.On, Is.False, "for 0.4 s: it is no cover");

            var gone = new Stay { Sees = (p, t) => false, BurstOver = (p, t) => false };
            for (int i = 0; i < 600 && gone.Peek.Phase != BotPeek.P.FIRE; i++)
                gone.Run(Dt);
            Assert.That(gone.Peek.Phase, Is.EqualTo(BotPeek.P.FIRE), "it has stepped out");
            gone.Run(0.9);
            Assert.That(gone.Peek.On, Is.True, "it looks for him a second long");
            gone.Run(0.3);
            Assert.That(gone.Peek.On, Is.False, "nobody there: it goes after him");

            var far = new Stay { Way = 99.0 };
            far.Run(BotPeek.IN_S + 2 * Dt);
            Assert.That(far.Peek.On, Is.False, "a cover it does not come to in two seconds");
        }

        [Test]
        public void ANewRoundForgetsIt()
        {
            var s = new Stay();
            s.Run(1.0);
            s.Peek.ResetForRound();
            Assert.That(s.Peek.On, Is.False);
            Assert.That(s.Peek.Wants(Dt, true, Never, 12.0, 1.0, s.Rng), Is.True, "and the next empty gun may send it at once");
        }
    }
}
