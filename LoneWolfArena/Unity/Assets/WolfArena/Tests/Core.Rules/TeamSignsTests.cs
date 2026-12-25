// The signs over the mates (Core.Rules TeamSigns): their size, their metres, their places.
using System;
using NUnit.Framework;
using WolfArena.Core.Rules;

namespace WolfArena.Core.Rules.Tests
{
    public sealed class TeamSignsTests
    {
        static TeamSign Sign(double x, double foot, double metres, bool named = true) =>
            new TeamSign { X = x, Foot = foot, W = 60.0, H = 20.0, NameW = 90.0, NameH = 20.0, Metres = metres, Named = named };

        [Test]
        public void ASignHasTwoSizesAndNoneBetween()
        {
            Assert.That(TeamSigns.Size(3.0), Is.EqualTo(1.0));
            Assert.That(TeamSigns.Size(25.0), Is.EqualTo(1.0));
            Assert.That(TeamSigns.Size(25.1), Is.EqualTo(0.9));
            Assert.That(TeamSigns.Size(300.0), Is.EqualTo(0.9));
        }

        [Test]
        public void TheMetresDoNotTrembleOnTheEdgeOfTwoNumbers()
        {
            int shown = TeamSigns.Metres(-1, 12.49);
            Assert.That(shown, Is.EqualTo(12));
            foreach (double at in new[] { 12.51, 12.49, 12.6, 12.4 })
                Assert.That(shown = TeamSigns.Metres(shown, at), Is.EqualTo(12), at.ToString());
            Assert.That(TeamSigns.Metres(shown, 12.8), Is.EqualTo(13), "he went on");
        }

        [Test]
        public void TheFartherOfTwoThatTouchIsLifted()
        {
            var signs = new[] { Sign(300.0, 200.0, 20.0), Sign(310.0, 210.0, 8.0) };
            TeamSigns.Settle(signs, 2, 45.0);
            Assert.That(signs[1].Foot, Is.EqualTo(210.0), "the nearer one keeps its place");
            Assert.That(signs[0].Foot, Is.EqualTo(155.0));
            Assert.That(signs[0].Named && signs[1].Named, "both keep their names");
            Assert.That(signs[0].All.Touches(signs[1].All), Is.False);
        }

        [Test]
        public void WhereALiftIsNotEnoughTheNameGoesAndTheNumberStays()
        {
            var signs = new[] { Sign(300.0, 200.0, 5.0), Sign(302.0, 200.0, 9.0), Sign(304.0, 200.0, 14.0), Sign(306.0, 200.0, 30.0) };
            TeamSigns.Settle(signs, 4, 22.5);
            for (int i = 0; i < 4; i++)
                for (int j = i + 1; j < 4; j++)
                    Assert.That(signs[i].All.Touches(signs[j].All), Is.False, i + " on " + j);
            Assert.That(signs[0].Named, "the nearest");
            Assert.That(signs[3].Named, Is.False);
            Assert.That(signs[3].Foot, Is.LessThan(signs[2].Foot), "farther is higher");
        }

        [Test]
        public void AKnockedMatesMarkerIsNotMoved()
        {
            TeamSign down = Sign(300.0, 200.0, 40.0, false);
            down.Fixed = true;
            var signs = new[] { Sign(300.0, 200.0, 5.0), down };
            TeamSigns.Settle(signs, 2, 45.0);
            Assert.That(signs[1].Foot, Is.EqualTo(200.0));
            Assert.That(signs[0].All.Touches(signs[1].All), Is.False);
        }

        /// Two who run side by side, now this one a hand's breadth nearer, now that one, their signs touching and parting with every step:
        /// each keeps its row. When they have parted for good the lifted one comes down once.
        [Test]
        public void WhoRunsSideBySideKeepsHisRow()
        {
            var signs = new TeamSign[2];
            var holds = new SignHold[2];
            int jumps = 0, last = -1;
            double time = 0.0;
            void Step(double apart, double a, double b)
            {
                time += 1.0 / 30.0;
                signs[0] = Sign(300.0, 200.0, holds[0].Metres(a));
                signs[1] = Sign(300.0 + apart, 200.0, holds[1].Metres(b));
                for (int i = 0; i < 2; i++)
                    signs[i].Row = holds[i].Row;
                TeamSigns.Settle(signs, 2, 45.0, 6.0);
                for (int i = 0; i < 2; i++)
                    holds[i].Took(signs[i].Row, time);
                int now = (signs[0].Foot < 200.0 ? 1 : 0) | (signs[1].Foot < 200.0 ? 2 : 0);
                jumps += last >= 0 && now != last ? 1 : 0;
                last = now;
            }
            for (int k = 0; k < 90; k++)
                Step(k % 2 == 0 ? 88.0 : 92.0, 9.0 + 0.4 * Math.Sin(k), 9.0 + 0.4 * Math.Cos(k * 1.3));
            Assert.That(last, Is.EqualTo(1).Or.EqualTo(2), "one of the two is lifted");
            Assert.That(jumps, Is.LessThanOrEqualTo(1), "and stays there");
            int before = jumps;
            for (int k = 0; k < 90; k++)
                Step(130.0, 9.0, 9.0);
            Assert.That(last, Is.EqualTo(0), "far from each other each is over its man");
            Assert.That(jumps, Is.EqualTo(before + 1));
        }

        [Test]
        public void HowFarHeIsIsHeldUntilHeHasGoneAMetre()
        {
            var hold = new SignHold();
            Assert.That(hold.Metres(24.8), Is.EqualTo(24.8));
            foreach (double at in new[] { 25.2, 24.7, 25.6, 24.0 })
                Assert.That(TeamSigns.Size(hold.Metres(at)), Is.EqualTo(1.0), "no growing and shrinking on the edge of the two sizes");
            Assert.That(hold.Metres(26.0), Is.EqualTo(26.0));
            Assert.That(TeamSigns.Size(hold.Metres(24.9)), Is.EqualTo(1.0));
            hold.Clear();
            Assert.That(hold.Metres(24.5), Is.EqualTo(24.5));
        }

        [Test]
        public void ASignAtTheEdgeSlidesUnderTheMapAndTheList()
        {
            var taken = new[] { new SignBox(0.0, 0.0, 200.0, 230.0), new SignBox(0.0, 231.0, 180.0, 330.0), new SignBox(500.0, 0.0, 900.0, 60.0) };
            TeamSign s = Sign(60.0, 100.0, 12.0, false);
            TeamSigns.SlideClear(ref s, taken, 3, 600.0);
            foreach (SignBox b in taken)
                Assert.That(s.All.Touches(b), Is.False);
            Assert.That(s.Foot, Is.LessThan(360.0), "no farther than it must");
            TeamSign free = Sign(1100.0, 300.0, 12.0, false);
            TeamSigns.SlideClear(ref free, taken, 3, 600.0);
            Assert.That(free.Foot, Is.EqualTo(300.0));
        }

        [Test]
        public void ASignOnTheCrosshairIsAShade()
        {
            Assert.That(TeamSigns.Fade(20.0, 30.0, 720.0), Is.EqualTo(TeamSigns.CROSS_FADE));
            Assert.That(TeamSigns.Fade(80.0, 0.0, 720.0), Is.EqualTo(1.0));
        }

        [Test]
        public void PlacingThemMakesNothing()
        {
            var signs = new[] { Sign(300.0, 200.0, 5.0), Sign(302.0, 200.0, 9.0), Sign(304.0, 200.0, 14.0) };
            Allocations.AssertNone("the mates' signs", () => TeamSigns.Settle(signs, 3, 22.5));
        }
    }
}
