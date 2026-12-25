// How the guns are loaded (GunLoading, GunLoads; not the Godot game's one clip for all: Tools/ported_from/body.txt): every gun
// of the game in its own way, in the seconds it is given, whatever they are; shells one by one; the bolt after a shot.
using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using WolfArena.Core.Rules.Character;
using WolfArena.Core.Rules.Combat;

namespace WolfArena.Core.Rules.Tests
{
    public sealed class GunLoadingTests
    {
        const double Dt = 1.0 / 60.0;

        static readonly double[] Seconds = { 0.8, 1.8, 2.5, 3.35, 5.0 };

        static IEnumerable<string> Models() => GunHold.Shapes.Select(s => s.Model);

        static IEnumerable<string> WithAMagazine() => GunLoads.All.Where(l => l.HasMagazine).Select(l => l.Model);

        static IEnumerable<TestCaseData> ModelsInAnyTime() => Models().SelectMany(m => Seconds.Select(s => new TestCaseData(m, s)));

        // the spots a hand comes to, one after the other
        static List<LoadSpot> Way(Func<double, HandMove> hand, double takes)
        {
            var spots = new List<LoadSpot>();
            for (double t = 0.0; t <= takes; t += Dt * 0.25)
            {
                HandMove m = hand(t);
                LoadSpot at = m.Share < 0.5f ? m.From : m.To;
                if (spots.Count == 0 || spots[spots.Count - 1] != at)
                    spots.Add(at);
            }
            return spots;
        }

        static GunLoading Begun(string model, double takes, out GunLoad load)
        {
            var g = new GunLoading();
            load = GunLoads.Of(model);
            g.Begin(load, takes, 0.0);
            return g;
        }

        [Test]
        public void EveryGunOfTheGameHasItsOwnOfFiveWays()
        {
            Assert.That(GunLoads.All.Select(l => l.Model), Is.EquivalentTo(Models()));
            string Those(LoadWay way) => string.Join(" ", GunLoads.All.Where(l => l.Way == way).Select(l => l.Model.Substring(7)).OrderBy(n => n));
            Assert.That(Those(LoadWay.Magazine), Is.EqualTo("ak ar bizon smg"));
            Assert.That(Those(LoadWay.BehindGrip), Is.EqualTo("groza"));
            Assert.That(Those(LoadWay.Shells), Is.EqualTo("lever sg"));
            Assert.That(Those(LoadWay.Bolt), Is.EqualTo("kar98k sks sniper"));
            Assert.That(Those(LoadWay.Handgun), Is.EqualTo("m1917 pistol sidearm"));
            Assert.That(GunLoads.All.Where(l => l.WorkedByHand).Select(l => l.Model), Is.EquivalentTo(new[] { "weapon_kar98k", "weapon_sniper" }));
            Assert.That(GunLoads.Of("weapon_other"), Is.SameAs(GunLoads.All[0]), "a model without its own borrows the first one's, as it does its shape");
            Assert.That(GunLoads.Of(""), Is.Null);
            foreach (GunLoad l in GunLoads.All)
                Assert.That(l.HasMagazine || l.HeldSize.x > 0f, Is.True, l.Model + ": something to put in");
        }

        [TestCaseSource(nameof(ModelsInAnyTime))]
        public void AReloadIsDoneInItsSecondsWhateverTheyAre(string model, double takes)
        {
            GunLoading g = Begun(model, takes, out GunLoad load);
            Assert.That(g.On, Is.True);
            Assert.That(g.Open(0.0), Is.EqualTo(0f), "shut");
            Assert.That(g.InHand(0.0), Is.False);
            double placed = 0.0, there = -1.0, open = 0.0, inHand = 0.0;
            int hands = 0;
            bool had = false;
            for (double t = Dt; t < takes; t += Dt)
            {
                g.Step(Dt, t, true);
                Assert.That(Math.Abs(g.Placed - placed), Is.LessThan(Math.Max(0.2, 0.36 / takes)), $"{t:0.00} s: the gun goes to its place, it does not jump");
                placed = g.Placed;
                if (placed >= 1.0 && there < 0.0)
                    there = t;
                for (int i = 0; i < 8; i++)
                    open = Math.Max(open, g.Open(t + Dt * i / 8.0));
                bool has = g.InHand(t);
                hands += has && !had ? 1 : 0;
                had = has;
                inHand += has ? Dt : 0.0;
                Assert.That(g.Looks(t), Is.InRange(0.0, 1.0));
            }
            Assert.That(there, Is.InRange(0.0, takes * 0.2), "before the hands have to be there");
            Assert.That(placed, Is.LessThan(0.35), "nearly back at the end");
            for (double t = takes; t < takes + 2.0 * Dt; t += Dt)
                g.Step(Dt, t + 1e-9, true);
            Assert.That(g.On, Is.False);
            Assert.That(g.Placed, Is.LessThan(1e-6), "the gun is held as always as the reload ends");
            Assert.That(g.Left(takes + 0.02).Home && g.Right(takes + 0.02).Home, Is.True, "both hands on it");
            Assert.That(g.Open(takes + 0.02), Is.EqualTo(0f));
            Assert.That(g.InHand(takes + 0.02), Is.False);
            Assert.That(open, Is.EqualTo(load.HasPart ? 1.0 : open).Within(0.02), "its bolt, slide, cylinder or lever went all the way");
            Assert.That(hands, Is.EqualTo(load.Way == LoadWay.Shells ? g.ShellsIn : 1), "what he puts in is in his hand once, each shell");
            Assert.That(inHand, Is.InRange(takes * 0.2, takes * 0.6));
        }

        [TestCaseSource(nameof(Models))]
        public void TheLeftHandFetchesWhatGoesInAndTheRightOneWorksTheBoltOrKeepsTheGrip(string model)
        {
            GunLoading g = Begun(model, 2.5, out GunLoad load);
            string left = string.Join(" ", Way(g.Left, 2.5)), right = string.Join(" ", Way(g.Right, 2.5));
            switch (load.Way)
            {
                case LoadWay.Magazine:
                case LoadWay.BehindGrip:
                    Assert.That(left, Is.EqualTo("Gun Magazine Belt Magazine Part Gun"));
                    Assert.That(right, Is.EqualTo("Gun"));
                    break;
                case LoadWay.Handgun:
                    Assert.That(left, Is.EqualTo(load.HasMagazine ? "Gun Magazine Belt Magazine Part Gun" : "Gun Part Belt Port Part Gun"));
                    Assert.That(right, Is.EqualTo("Gun"));
                    break;
                case LoadWay.Bolt:
                    Assert.That(left, Is.EqualTo(load.HasMagazine ? "Gun Magazine Belt Magazine Gun" : "Gun Belt Port Gun"));
                    Assert.That(right, Is.EqualTo("Gun Part Gun"));
                    break;
                case LoadWay.Shells:
                    Assert.That(left, Is.EqualTo("Gun " + string.Concat(Enumerable.Repeat("Belt Port ", g.ShellsIn)) + "Gun"));
                    Assert.That(right, Is.EqualTo("Gun Part Gun"));
                    break;
            }
        }

        [TestCase("weapon_sg", 3.1, 6)]
        [TestCase("weapon_sg", 2.4, 6)]
        [TestCase("weapon_sg", 1.2, 3)]
        [TestCase("weapon_sg", 0.6, 2)]
        [TestCase("weapon_lever", 2.6, 2)]
        [TestCase("weapon_lever", 1.0, 2)]
        [TestCase("weapon_lever", 0.5, 1)]
        public void ShellsGoInOneByOneAsManyAsTheTimeAllows(string model, double takes, int shells)
        {
            GunLoading g = Begun(model, takes, out GunLoad load);
            Assert.That(g.ShellsIn, Is.EqualTo(shells));
            var goesIn = new List<double>();
            bool had = false;
            for (double t = 0.0; t < takes; t += Dt / 8.0)
            {
                bool has = g.InHand(t);
                if (had && !has)
                    goesIn.Add(t);
                had = has;
            }
            Assert.That(goesIn.Count, Is.EqualTo(shells));
            Assert.That(goesIn[shells - 1], Is.EqualTo(load.LastIn * takes).Within(0.01), "the last one on the beat of its sound");
            for (int i = 1; i < shells; i++)
                Assert.That(goesIn[i] - goesIn[i - 1], Is.InRange(GunLoading.SHELL_LEAST - 0.01, 0.9), "no hand faster than a hand");
        }

        [Test]
        public void ABoltGunsBoltIsWorkedAfterEachShotAndOthersKeepBothHands()
        {
            foreach (GunLoad load in GunLoads.All)
            {
                var g = new GunLoading();
                g.Shot(load, 10.0);
                double open = 0.0, end = 0.0;
                bool away = false;
                for (double t = 10.0; t < 12.0; t += Dt)
                {
                    g.Step(Dt, t, true);
                    open = Math.Max(open, g.Open(t));
                    away |= !g.Right(t).Home;
                    if (g.Cycling(t))
                        end = t - 10.0;
                    Assert.That(g.Left(t).Home, Is.True, "the left hand stays");
                    Assert.That(g.Placed, Is.EqualTo(0.0), "the gun stays at the shoulder");
                }
                Assert.That(away, Is.EqualTo(load.WorkedByHand), load.Model);
                Assert.That(open, load.WorkedByHand ? Is.GreaterThan(0.99) : Is.EqualTo(0.0), load.Model);
                if (!load.WorkedByHand)
                    continue;
                double next = Weapons.DEFS.Values.Single(d => d.Model == load.Model).Interval;
                Assert.That(end, Is.LessThan(next), load.Model + ": the hand is back before the next shot can go");
                Assert.That(g.Right(10.0 + 0.2).Home, Is.True, "the shot first");
            }
        }

        /// With rounds left a new magazine is all it needs: the reload an empty gun gets, until that is in; then the hand goes back to
        /// the gun, nobody pulls the bolt, and he may shoot.
        [TestCaseSource(nameof(WithAMagazine))]
        public void WithRoundsLeftItIsOverOnceTheMagazineIsInAndNobodyPullsTheBolt(string model)
        {
            const double over = 0.76;
            foreach (double takes in new[] { 1.15, 1.6, 2.7 })
            {
                GunLoading all = Begun(model, takes, out GunLoad load), g = new GunLoading();
                g.Begin(load, takes, 0.0, over);
                double placed = 0.0, t = Dt;
                LoadSpot at = LoadSpot.Gun;
                for (; t < takes * over; t += Dt)
                {
                    string when = $"{t:0.00} of {takes} s: ";
                    all.Step(Dt, t, true);
                    g.Step(Dt, t, true);
                    Assert.That(g.On, Is.True, when);
                    Assert.That(Math.Abs(g.Placed - placed), Is.LessThan(Math.Max(0.2, 0.36 / takes)), when + "the gun goes to its place and back, it does not jump");
                    placed = g.Placed;
                    Assert.That(g.InHand(t), Is.EqualTo(all.InHand(t)), when + "the new magazine in his hand");
                    Assert.That(g.Right(t).Home, Is.True, when + "the firing hand keeps the grip");
                    Assert.That(g.Open(t), Is.EqualTo(0f), when + "the bolt stays shut");
                    HandMove m = g.Left(t), full = all.Left(t);
                    if (t < takes * 0.73)
                        Assert.That((m.From, m.To, m.Share), Is.EqualTo((full.From, full.To, full.Share)), when + "the same way as an empty gun's");
                    at = m.From;
                }
                Assert.That(at, Is.EqualTo(LoadSpot.Magazine), "it is in");
                Assert.That(g.InHand(t), Is.False);
                Assert.That(placed, Is.LessThan(0.35), "nearly at the shoulder again");
                double home = -1.0;
                float share = g.Left(t - Dt).Share;
                for (; home < 0.0 && t < takes; t += Dt)
                {
                    g.Step(Dt, t, true);
                    Assert.That(g.On, Is.False, $"over at {over} of {takes} s");
                    HandMove m = g.Left(t);
                    Assert.That((m.Home ? 1f : m.Share) - share, Is.LessThan(0.75f), "the hand goes back to the gun, it does not jump");
                    share = m.Share;
                    home = m.Home ? t : -1.0;
                }
                Assert.That(home, Is.InRange(takes * over, takes * over + 0.17), "both hands on it");
                Assert.That(g.Placed, Is.LessThan(0.02));
            }
        }

        [Test]
        public void GivenUpTheGunIsHeldAgainAtOnce()
        {
            GunLoading g = Begun("weapon_ak", 2.7, out _);
            double t = 0.0;
            for (; t < 1.0; t += Dt)
                g.Step(Dt, t, true);
            Assert.That(g.InHand(t), Is.True);
            g.Stop();
            Assert.That(g.On || g.InHand(t), Is.False);
            Assert.That(g.Left(t).Home, Is.True);
            for (double end = t + GunLoading.DROP + Dt; t < end; t += Dt)
                g.Step(Dt, t, true);
            Assert.That(g.Placed, Is.EqualTo(0.0));
            g = Begun("weapon_ak", 2.7, out _);
            g.Shot(GunLoads.Of("weapon_ak"), 1.0);
            Assert.That(g.On, Is.False, "a shot ends it too");
        }

        /// (a revolver's muzzle, up for the empty rounds to fall out, was level in one picture)
        [TestCaseSource(nameof(Models))]
        public void GivenUpAtAnyMomentItGoesBackFromWhereItIs(string model)
        {
            for (double at = 0.1; at < 2.4; at += 0.1)
            {
                GunLoading g = Begun(model, 2.5, out _);
                double t = 0.0;
                float left = 0f, down = 0f, roll = 0f;
                for (; t < at; t += Dt)
                    Go();
                g.Stop();
                for (int i = 0; i < 12; i++, t += Dt)
                    Go();
                Assert.That(g.Placed, Is.EqualTo(0.0));

                void Go()
                {
                    g.Step(Dt, t, true);
                    GunPlace m = g.Moves(t);
                    float k = (float)g.Placed;
                    Assert.That(Math.Abs(m.Left * k - left) + Math.Abs(m.Down * k - down) + Math.Abs(m.Roll * k - roll), Is.LessThan(12f),
                        $"given up at {at:0.0} s, {t:0.00} s: degrees the gun turns in one picture");
                    (left, down, roll) = (m.Left * k, m.Down * k, m.Roll * k);
                }
            }
        }

        [Test]
        public void AThrowInItsMiddleTakesTheGunBackAndItGoesOnAfterwards()
        {
            GunLoading g = Begun("weapon_ar", 3.0, out _);
            double t = 0.0;
            void Go(double seconds, bool free)
            {
                for (double end = t + seconds; t < end - 1e-9; t += Dt)
                    g.Step(Dt, t, free);
            }

            Go(0.6, true);
            Assert.That(g.Placed, Is.EqualTo(1.0));
            Go(0.4, false);
            Assert.That(g.Placed, Is.EqualTo(0.0), "the throw has the gun");
            Assert.That(g.On, Is.True);
            Go(0.5, true);
            Assert.That(g.Placed, Is.EqualTo(1.0), "back at the reload");
        }
    }
}
