// Combat lane STEP 2: WolfArena.Core.Rules.Combat.AimAssist (player.gd's assist_allowed, _column_yaw, _slowed_pitch and
// _climb_top on main 041233d) with hand-worked numbers: the Aim precision setting, the column's turn from the chest to
// the head, the drag regions (each takes its share of the screen in drag at any distance: the neck NECK_DRAG, the head
// band HEAD_DRAG, the lip LIP_DRAG; the body below at the friction, free air above) whatever the size of the touch
// events, and the top a held crosshair's climb may reach. Not a golden: the numbers are worked by hand from player.gd.
using System;
using NUnit.Framework;
using WolfArena.Core.Rules.Combat;

namespace WolfArena.Core.Rules.Tests
{
    [TestFixture]
    [Category("Golden")]
    public sealed class AimAssistTests
    {
        // A target's regions in aim pitch (radians) for a view whose screen height of drag turns 1 rad (perScreen 1) at
        // full strength (k 1): the friction 0.4 on the body; the neck 0.015 high takes 0.075 screen heights (0.2 a rad),
        // the head band 0.018 high 0.18 (0.1), the lip 0.012 high 0.06 (0.2).
        const double ChestP = 0.0, HeadLo = 0.015, HeadHi = 0.033, LipHi = 0.045;

        static double Slowed(double p, double dy, double k = 1.0, double restLift = 0.0) =>
            AimAssist.SlowedPitch(p, dy, 1.0, k, ChestP, restLift, HeadLo, HeadHi, LipHi);

        [Test]
        public void TheAimPrecisionSettingDecidesWhereTheAssistWorks()
        {
            Assert.That(AimAssist.Allowed(0, false), Is.True, "assisted");
            Assert.That(AimAssist.Allowed(0, true), Is.True);
            Assert.That(AimAssist.Allowed(1, false), Is.True, "manual while aiming down a sight: assisted from the hip");
            Assert.That(AimAssist.Allowed(1, true), Is.False);
            Assert.That(AimAssist.Allowed(2, false), Is.False, "fully manual");
            Assert.That(AimAssist.Allowed(2, true), Is.False);
        }

        [Test]
        public void TheColumnTurnsFromTheChestsYawToTheHeadsOverTheNeck()
        {
            Assert.That(AimAssist.ColumnYaw(-0.5, 0.0, 0.1, 1.0, 1.2), Is.EqualTo(1.0), "under the chest: the chest's");
            Assert.That(AimAssist.ColumnYaw(0.05, 0.0, 0.1, 1.0, 1.2), Is.EqualTo(1.1).Within(1e-12), "half way up the neck");
            Assert.That(AimAssist.ColumnYaw(0.3, 0.0, 0.1, 1.0, 1.2), Is.EqualTo(1.2).Within(1e-12), "over the neck: the head's");
            Assert.That(AimAssist.ColumnYaw(0.1, 0.0, 0.1, 3.1, -3.1), Is.EqualTo(3.1 + (2.0 * Math.PI - 6.2)).Within(1e-12),
                "the short way round");
        }

        [Test]
        public void EachRegionTakesItsShareOfTheScreenInDrag()
        {
            Assert.That(Slowed(0.0, AimAssist.NECK_DRAG), Is.EqualTo(HeadLo).Within(1e-12), "the neck: 0.075 of the screen");
            Assert.That(Slowed(0.0, AimAssist.NECK_DRAG + AimAssist.HEAD_DRAG), Is.EqualTo(HeadHi).Within(1e-12),
                "the head band, the stop: 0.18 more");
            Assert.That(Slowed(0.0, AimAssist.NECK_DRAG + AimAssist.HEAD_DRAG + AimAssist.LIP_DRAG), Is.EqualTo(LipHi).Within(1e-12),
                "the lip: 0.06 more");
            Assert.That(Slowed(0.0, AimAssist.NECK_DRAG + AimAssist.HEAD_DRAG + AimAssist.LIP_DRAG + 0.1), Is.EqualTo(LipHi + 0.1).Within(1e-12),
                "over the lip: free air at the full rate");
            Assert.That(Slowed(-0.1, 0.05), Is.EqualTo(-0.08).Within(1e-12), "the body under the chest: the friction (0.4)");
            Assert.That(Slowed(HeadHi, -AimAssist.HEAD_DRAG), Is.EqualTo(HeadLo).Within(1e-12), "down through the head band alike");
        }

        [Test]
        public void OneBigTouchEventGoesAsFarAsManySmallOnes()
        {
            double big = Slowed(-0.02, 0.3);
            double small = -0.02;
            for (int i = 0; i < 300; i++)
                small = Slowed(small, 0.001);
            Assert.That(big, Is.EqualTo(small).Within(1e-9), "exact for any event size: one big event can't skip the head");
            double down = Slowed(0.2, -0.4);
            double steps = 0.2;
            for (int i = 0; i < 40; i++)
                steps = Slowed(steps, -0.01);
            Assert.That(down, Is.EqualTo(steps).Within(1e-9));
        }

        [Test]
        public void WithoutTheAssistTheDragIsPlain()
        {
            Assert.That(Slowed(0.0, 0.2, 0.0), Is.EqualTo(0.2), "k 0");
            Assert.That(Slowed(0.0, 0.2, -1.0), Is.EqualTo(0.2), "k clamped to 0");
        }

        [Test]
        public void TheNeckStartsWhereTheCrosshairRestsAndKeepsSomeRateWhenThatIsAtTheHead()
        {
            // rested 0.01 up (the climb, the hold): the neck's 0.005 left takes the neck's share all the same
            double rest = 0.01;
            Assert.That(Slowed(rest, AimAssist.NECK_DRAG, 1.0, rest), Is.EqualTo(HeadLo).Within(1e-12));
            // rested at the head band (the neck starts 1e-4 under it): the neck keeps 0.02 of the rate
            double p = Slowed(HeadLo - 1e-4, 1e-3, 1.0, 1.0);
            Assert.That(p, Is.EqualTo(HeadLo - 1e-4 + 1e-3 * 0.02).Within(1e-12));
        }

        [Test]
        public void TheClimbStopsUnderTheHeadAndLowerWithTheSpread()
        {
            // chest 0, head band 0.1 .. 0.14: SHOW_TOP_F (0.8) of the neck at most, the spread round it up to the band's middle
            Assert.That(AimAssist.ClimbTop(0.0, 0.1, 0.14, 0.0, 1.0), Is.EqualTo(0.08).Within(1e-12));
            Assert.That(AimAssist.ClimbTop(0.0, 0.1, 0.14, 0.05, 1.0), Is.EqualTo(0.07).Within(1e-12));
            Assert.That(AimAssist.ClimbTop(0.0, 0.1, 0.14, 0.05, 0.5), Is.EqualTo(0.08).Within(1e-12), "the spread as the camera sees it");
            Assert.That(AimAssist.ClimbTop(0.0, 0.1, 0.14, 0.2, 1.0), Is.Zero, "a wide spread: none");
            Assert.That(AimAssist.ClimbTop(0.0, -0.05, -0.01, 0.0, 1.0), Is.Zero, "the head not over the chest (prone): none");
        }
    }
}
