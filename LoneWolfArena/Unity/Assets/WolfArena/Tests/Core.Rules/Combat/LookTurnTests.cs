// Lane aim: LookTurn and LookStroke, how far a drag of the thumb turns the view. The numbers are worked out from the two
// tables by hand (a straight line's area). The training ground's player and the online controls each hold these strokes:
// Tests/Game/Fighters/PlayerLookTests.cs, Tests/Game.Online/MatchControlsTests.cs.
using System;
using NUnit.Framework;
using WolfArena.Core.Rules.Combat;

namespace WolfArena.Core.Rules.Tests
{
    [TestFixture]
    [Category("Golden")]
    public sealed class LookTurnTests
    {
        // the full rate at the general sensitivity a new install has (65): 136 x 1.325 degrees a screen height
        const double Full = 180.2;

        [TearDown]
        public void TheGameAsItIs() => Feel.All(false);

        static double Sideways(double share) => Full * LookTurn.Side(share);
        static double Up(double share) => Full * LookTurn.Height(share);

        [TestCase(0.05, 3.17)]
        [TestCase(0.10, 9.76)]
        [TestCase(0.15, 17.78)]
        [TestCase(0.20, 27.22)]
        [TestCase(0.25, 38.10)]
        [TestCase(0.30, 50.41)]
        [TestCase(0.40, 79.31)]
        [TestCase(0.50, 113.94)]
        public void ADragToTheSideTurnsMoreForEachBitItIsLonger(double share, double degrees)
        {
            Assert.That(Sideways(share), Is.EqualTo(degrees).Within(0.01));
            Assert.That(Sideways(-share), Is.EqualTo(-degrees).Within(0.01), "the other way alike");
        }

        [TestCase(0.05, 3.03)]
        [TestCase(0.10, 7.63)]
        [TestCase(0.15, 12.22)]
        [TestCase(0.20, 16.82)]
        [TestCase(0.25, 21.41)]
        [TestCase(0.30, 26.01)]
        public void ADragUpOrDownTurnsTheSameForEachBit(double share, double degrees)
        {
            Assert.That(Up(share), Is.EqualTo(degrees).Within(0.01));
            Assert.That(Up(-share), Is.EqualTo(-degrees).Within(0.01));
        }

        [Test]
        public void PastHalfAScreenTheLastRateGoesOn()
        {
            Assert.That(Sideways(0.6) - Sideways(0.5), Is.EqualTo(Full * 2.08 * 0.1).Within(1e-9));
            Assert.That(Sideways(0.9) - Sideways(0.8), Is.EqualTo(Full * 2.08 * 0.1).Within(1e-9));
        }

        [Test]
        public void AThumbThatOnlySettlesTurnsNothing()
        {
            Assert.That(LookTurn.Side(0.0), Is.Zero);
            Assert.That(LookTurn.Side(0.021), Is.Zero);
            Assert.That(LookTurn.Height(0.017), Is.Zero);
            Assert.That(LookTurn.Side(0.022), Is.GreaterThan(0.0), "and from there it turns");
            Assert.That(LookTurn.Height(0.018), Is.GreaterThan(0.0));
        }

        [Test]
        public void ADragOutAndBackEndsWhereItBegan()
        {
            var finger = new LookStroke();
            finger.Begin(false);
            double side = 0.0, down = 0.0;
            var way = new Random(7);
            double x = 0.0, y = 0.0;
            for (int i = 0; i < 200; i++)
            {
                double mx = way.NextDouble() * 0.1 - 0.05, my = way.NextDouble() * 0.1 - 0.05;
                if (i == 199)
                {
                    mx = -x;                    // home
                    my = -y;
                }
                x += mx;
                y += my;
                finger.Move(mx, my, out double s, out double d);
                side += s;
                down += d;
            }
            Assert.That(Full * side, Is.EqualTo(0.0).Within(1e-9));
            Assert.That(Full * down, Is.EqualTo(0.0).Within(1e-9));
        }

        [Test]
        public void OneTouchEventOrTwentyTurnTheSame([Values(1, 3, 20, 77)] int events)
        {
            var finger = new LookStroke();
            finger.Begin(false);
            double side = 0.0, down = 0.0;
            for (int i = 0; i < events; i++)
            {
                finger.Move(0.2 / events, -0.1 / events, out double s, out double d);
                side += s;
                down += d;
            }
            Assert.That(Full * side, Is.EqualTo(27.22).Within(0.01), "a fifth of the screen to the right");
            Assert.That(Full * down, Is.EqualTo(-7.63).Within(0.01), "and a tenth up, each as if it were alone");
        }

        [Test]
        public void ANewStrokeStartsWhereTheFingerGoesDown()
        {
            var finger = new LookStroke();
            finger.Begin(false);
            finger.Move(0.3, 0.0, out _, out _);
            finger.Begin(false);
            finger.Move(0.1, 0.0, out double side, out _);
            Assert.That(Full * side, Is.EqualTo(9.76).Within(0.01));
        }

        [Test]
        public void AnEvenStrokeTurnsAtTheFullRateAllAlong()
        {
            var finger = new LookStroke();
            finger.Begin(true);
            for (int i = 0; i < 5; i++)
            {
                finger.Move(0.01, -0.02, out double side, out double down);
                Assert.That(side, Is.EqualTo(0.01).Within(1e-15));
                Assert.That(down, Is.EqualTo(-0.02 * 0.72).Within(1e-15));
            }
        }

        [Test]
        public void OnlyTheTwoTimesSightTurnsFinerThanItsZoom()
        {
            Assert.That(LookTurn.SightShare("2x"), Is.EqualTo(0.73));
            foreach (string sight in new[] { "reddot", "none", "sniper", "" })
                Assert.That(LookTurn.SightShare(sight), Is.EqualTo(1.0), sight);
            Feel.OldLook = true;
            Assert.That(LookTurn.SightShare("2x"), Is.EqualTo(1.0), "the old look: the zoom's rate alone");
        }

        [Test]
        public void TheOldLookTurnsByTheFingersWayFromWhereItWentDown()
        {
            Feel.OldLook = true;
            var finger = new LookStroke();
            finger.Begin(false);
            // LOOK.curve: 0.26 for the first twelfth of the screen, then the full rate; up and down 0.72 of it (the way a float's sum)
            finger.Move(0.05, 0.0, out double side, out double down);
            Assert.That(side, Is.EqualTo(0.05 * 0.26).Within(1e-7));
            Assert.That(down, Is.Zero);
            finger.Move(0.15, 0.0, out side, out down);
            Assert.That(side, Is.EqualTo(0.0333 * 0.26 + 0.1167).Within(1e-7));
            finger.Begin(false);
            finger.Move(0.0, -0.2, out side, out down);
            Assert.That(side, Is.Zero);
            Assert.That(down, Is.EqualTo(-(0.0833 * 0.26 + 0.1167) * 0.72).Within(1e-7));
        }

        [Test]
        [Category("NotOnThePhone")]
        public void AStrokeAllocatesNothing()
        {
            Allocations.AssertNone("a second of a stroke's moves", () =>
            {
                var finger = new LookStroke();
                finger.Begin(false);
                double sum = 0.0;
                for (int i = 0; i < 120; i++)
                {
                    finger.Move(0.004, 0.002, out double side, out double down);
                    sum += side + down + LookTurn.SightShare("2x");
                }
                if (sum < 0.0)
                    throw new InvalidOperationException();
            });
        }
    }
}
