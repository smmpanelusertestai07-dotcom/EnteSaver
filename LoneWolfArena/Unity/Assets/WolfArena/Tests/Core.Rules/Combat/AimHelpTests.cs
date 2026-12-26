// Lane aim: AimHelp, the aim help of the online match's controls and of the training ground's player, without the engine: a
// player with the camera behind his shoulder, enemies as straight lines from the feet to over the head, a thumb on the glass
// (LookStroke), at 20, 30, 60 and 120 pictures a second. What the two callers make of it: Tests/Game.Online/
// MatchControlsTests.cs, Tests/Game/Fighters/PlayerAimAssistTests.cs.
using System;
using System.Collections.Generic;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Core.Rules.Combat;

namespace WolfArena.Core.Rules.Tests
{
    [TestFixture]
    [Category("Golden")]
    public sealed class AimHelpTests
    {
        const double Deg = Math.PI / 180.0;
        const double Full = 180.2;                  // degrees a screen height at the full rate (LookTurnTests)
        static readonly double[] Rates = { 20.0, 30.0, 60.0, 120.0 };

        // ------------------------------------------------------------------ before FIRE

        [Test]
        public void BeforeFireNobodyTurnsTheView()
        {
            foreach (double rate in Rates)
            {
                var s = new Stand(rate);
                Enemy m = s.Add(-5.0, 15.0);
                s.AimAt(0.0, 1.3, 15.0);
                double yaw = s.Yaw, pitch = s.Pitch;
                bool red = false;
                for (double t = 0.0; t < 2.0; t += s.Dt)
                {
                    m.X += 5.0 * s.Dt;              // he walks right through the crosshair
                    s.Picture();
                    red |= s.Help.PullReady;
                }
                Assert.That(red, Is.True, "red while he is in reach");
                Assert.That(s.Yaw, Is.EqualTo(yaw), $"{rate}: not by a hair");
                Assert.That(s.Pitch, Is.EqualTo(pitch));
            }
        }

        [Test]
        public void ASlowThumbTurnsLessOnAMansOwnWidthAndAQuickOneDoesNot()
        {
            Assert.That(AimHelp.SlowShare(0.0, 1.0), Is.EqualTo(0.6).Within(1e-9));
            Assert.That(AimHelp.SlowShare(0.07, 1.0), Is.EqualTo(0.6).Within(1e-9));
            Assert.That(AimHelp.SlowShare(0.135, 1.0), Is.EqualTo(0.8).Within(1e-9));
            Assert.That(AimHelp.SlowShare(0.20, 1.0), Is.EqualTo(1.0).Within(1e-9));
            Assert.That(AimHelp.SlowShare(3.0, 1.0), Is.EqualTo(1.0).Within(1e-9));
            Assert.That(AimHelp.SlowShare(0.0, 0.5), Is.EqualTo(0.8).Within(1e-9), "a gun with half the help");
            Assert.That(AimHelp.SlowShare(0.0, 1.5), Is.EqualTo(0.6).Within(1e-9), "never more than that");
            foreach (double rate in Rates)
            {
                Assert.That(ShareOfADrag(rate, 0.05, 0.0), Is.EqualTo(0.6).Within(0.02), $"{rate}: slow, on him");
                Assert.That(ShareOfADrag(rate, 0.60, 0.0), Is.EqualTo(1.0).Within(0.02), $"{rate}: quick, on him");
                Assert.That(ShareOfADrag(rate, 0.05, 0.28), Is.EqualTo(0.6).Within(0.02), $"{rate}: slow, at his arm");
                Assert.That(ShareOfADrag(rate, 0.05, 0.36), Is.EqualTo(1.0).Within(1e-9), $"{rate}: slow, just beside his arm");
                Assert.That(ShareOfADrag(rate, 0.05, 1.0), Is.EqualTo(1.0).Within(1e-9), $"{rate}: slow, a metre beside him");
            }
        }

        // the turn of a drag up a body (`speed` screen heights a second), as a share of the same drag over nobody
        static double ShareOfADrag(double rate, double speed, double beside)
        {
            double Turn(bool man)
            {
                var s = new Stand(rate);
                if (man)
                    s.Add(beside, 10.0);
                s.AimAt(0.0, 0.5, 10.0);
                s.Picture();
                s.Finger(true);
                double from = s.Pitch;
                for (double gone = 0.0; gone < 0.05 - 1e-9; gone += speed * s.Dt)
                    s.Picture(0.0, -Math.Min(speed * s.Dt, 0.05 - gone));
                return s.Pitch - from;
            }
            return Turn(true) / Turn(false);
        }

        // ------------------------------------------------------------------ FIRE

        [Test]
        public void FireTurnsTheViewOntoTheNearestManAtOnce()
        {
            // the share of the way that is left once `t` seconds are over
            double[] share = { 1.0 - Math.Exp(-57.0 / 30.0), 1.0 - Math.Exp(-57.0 / 15.0) };
            Assert.That(share[0], Is.EqualTo(0.85).Within(0.005));
            Assert.That(share[1], Is.EqualTo(0.978).Within(0.001));
            foreach (double rate in new[] { 30.0, 60.0, 120.0 })
                for (int i = 0; i < 2; i++)
                {
                    var s = new Stand(rate);
                    s.Add(0.0, 15.0);
                    s.AimAt(0.0, 1.25, 15.0);
                    s.Yaw += s.TurnFor(5.0);
                    double off = s.Beside(0);
                    Assert.That(off, Is.EqualTo(5.0).Within(0.1), "on the screen");
                    s.Fire(true);
                    for (int k = 0; k < (i + 1) * rate / 30.0; k++)
                        s.Picture();
                    Assert.That(1.0 - s.Beside(0) / off, Is.EqualTo(share[i]).Within(0.02), $"{rate}: after {i + 1} of 30");
                }
        }

        [Test]
        public void TheSnapIsOnHimInTwoPicturesFromFiveMetresToForty()
        {
            foreach (double dist in new[] { 5.0, 8.0, 15.0, 25.0, 40.0 })
            {
                var s = new Stand(30.0);
                s.Add(0.0, dist);
                s.AimAt(0.0, 1.25, dist);
                s.Yaw += s.TurnFor(4.0);
                s.Fire(true);
                s.Picture();
                s.Picture();
                Assert.That(s.Beside(0), Is.LessThan(AimHelp.Width(dist + 3.0) / Deg), $"{dist} m");
                Assert.That(s.Help.Arrived, Is.True);
            }
        }

        [TestCase(15.0, 6.9, true)]
        [TestCase(15.0, 7.2, false)]
        [TestCase(47.0, 3.9, true)]
        [TestCase(47.0, 4.2, false)]
        [TestCase(51.0, 0.5, false)]
        public void FireCatchesThisFarFromTheCrosshair(double fromCamera, double offDeg, bool caught)
        {
            foreach (double rate in Rates)
            {
                var s = new Stand(rate);
                s.Add(0.0, s.FromCamera(fromCamera));
                s.AimAt(0.0, 1.0, s.FromCamera(fromCamera));
                s.Yaw += s.TurnFor(offDeg);
                s.Picture();
                Assert.That(s.Help.PullReady, Is.EqualTo(caught), "red says so before");
                double yaw = s.Yaw;
                s.Fire(true);
                s.Run(0.2);
                Assert.That(s.Help.Caught != null, Is.EqualTo(caught));
                Assert.That(s.Yaw != yaw, Is.EqualTo(caught));
            }
        }

        [Test]
        public void TheReachAlongTheWay()
        {
            Assert.That(AimHelp.ReachDeg(3.0), Is.EqualTo(7.0));
            Assert.That(AimHelp.ReachDeg(20.0), Is.EqualTo(7.0));
            Assert.That(AimHelp.ReachDeg(30.0), Is.EqualTo(5.8).Within(1e-9));
            Assert.That(AimHelp.ReachDeg(45.0), Is.EqualTo(4.0).Within(1e-9));
            Assert.That(AimHelp.ReachDeg(50.0), Is.EqualTo(4.0).Within(1e-9));
            Assert.That(AimHelp.ReachDeg(50.1), Is.EqualTo(0.0));
        }

        [Test]
        public void AGunShorterThanThatAndTheFistsReachOnlyTheirOwnWay()
        {
            var s = new Stand(60.0) { Gun = "sg" };
            double far = Weapons.DEFS["sg"].Range * 1.6;
            Assert.That(far, Is.LessThan(50.0));
            s.Add(0.0, s.FromCamera(far + 1.0));
            s.AimAt(0.0, 1.0, s.FromCamera(far + 1.0));
            s.Picture();
            Assert.That(s.Help.PullReady, Is.False);
            s.Men[0].Z = s.FromCamera(far - 1.0);
            s.Picture();
            Assert.That(s.Help.PullReady, Is.True);

            s = new Stand(60.0) { Gun = "fists" };
            s.Add(0.0, 3.2);
            s.AimAt(0.0, 1.2, 3.2);
            s.Picture();
            Assert.That(s.Help.PullReady, Is.False, "3.2 m from the player");
            s.Men[0].Z = 2.9;
            s.Picture();
            Assert.That(s.Help.PullReady, Is.True);
        }

        [Test]
        public void ThroughASightTheReachIsTheSameWayOnTheScreen()
        {
            var s = new Stand(60.0) { Zoom = Math.Tan(20.0 * Deg) / Math.Tan(30.0 * Deg) };
            s.Add(0.0, 15.0);
            s.AimAt(0.0, 1.0, 15.0);
            s.Yaw += s.TurnFor(7.0 * s.Zoom - 0.1);
            s.Picture();
            Assert.That(s.Help.PullReady, Is.True);
            s.AimAt(0.0, 1.0, 15.0);
            s.Yaw += s.TurnFor(7.0 * s.Zoom + 0.1);
            s.Picture();
            Assert.That(s.Help.PullReady, Is.False);
        }

        [Test]
        public void OneOnHisFeetComesBeforeOneWhoIsDown()
        {
            var s = new Stand(60.0);
            Enemy down = s.Add(0.2, 12.0), up = s.Add(-1.0, 12.0);
            down.Knocked = true;
            s.AimAt(0.2, 1.0, 12.0);
            s.Fire(true);
            s.Picture();
            Assert.That(s.Help.Caught, Is.SameAs(up));
            s.Fire(false);
            s.Men.Remove(up);
            s.Fire(true);
            s.Picture();
            Assert.That(s.Help.Caught, Is.SameAs(down));
        }

        [Test]
        public void ACameraCloseBehindTheShoulderDoesNotJump()
        {
            // (so close a turn moves the crosshair over him by a third of it: he is 6 degrees beside it, and 20 of the view away)
            foreach (double rate in new[] { 20.0, 30.0, 60.0 })
            {
                var s = new Stand(rate);
                Enemy m = s.Add(0.5, 1.5);
                s.AimAt(0.0, 1.2, 1.5);
                double yaw = s.Yaw, pitch = s.Pitch, most = 0.0;
                s.Fire(true);
                for (int i = 0; i < 12; i++)
                {
                    s.Picture();
                    Assert.That(s.Help.Caught, Is.SameAs(m), $"{rate}");
                    Assert.That(Math.Abs(s.Yaw - yaw) / Deg, Is.LessThanOrEqualTo(10.0 + 1e-9));
                    Assert.That(Math.Abs(s.Pitch - pitch) / Deg, Is.LessThanOrEqualTo(10.0 + 1e-9));
                    most = Math.Max(most, Math.Abs(s.Yaw - yaw) / Deg);
                    yaw = s.Yaw;
                    pitch = s.Pitch;
                }
                Assert.That(most, Is.EqualTo(10.0).Within(1e-9), $"{rate}: as far as one picture may turn it");
            }
        }

        [Test]
        public void OneCloseBeforeUsIsNotLetGoOnTheWayToHisChest()
        {
            // close to the camera it is further from his feet to his chest, on the screen, than the reach
            foreach (double rate in Rates)
                foreach (double dist in new[] { 1.5, 2.0, 3.0, 5.0 })
                    foreach (string from in new[] { "the ground before his feet", "over his head", "beside the feet of one who lies" })
                    {
                        var s = new Stand(rate);
                        Enemy m = s.Add(0.0, dist);
                        m.Lies = from.EndsWith("lies");
                        s.AimAt(m.Lies ? m.FeetX : 0.0, from.StartsWith("over") ? m.TopY : 0.08, dist);
                        while (s.Beside(0) < 6.0)
                        {
                            s.Yaw += m.Lies ? 0.1 * Deg : 0.0;
                            s.Pitch += m.Lies ? 0.0 : from.StartsWith("over") ? 0.1 * Deg : -0.1 * Deg;
                        }
                        s.Picture();
                        Assert.That(s.Help.PullReady, Is.True);
                        s.Fire(true);
                        for (double t = 0.0; t < 0.6 - 1e-9; t += s.Dt)
                        {
                            s.Picture();
                            Assert.That(s.Help.Caught, Is.SameAs(m), $"{rate}, {dist} m, {from}, after {t + s.Dt:0.000} s");
                        }
                        s.Where(0, out double side, out double up);
                        Assert.That(side, Is.EqualTo(0.0).Within(0.02), $"{rate}, {dist} m, {from}");
                        Assert.That(up, Is.EqualTo(m.ChestY).Within(0.02), $"{rate}, {dist} m, {from}");
                    }
        }

        // ------------------------------------------------------------------ the hold

        [Test]
        public void WhileFiringItFollowsHimByItself()
        {
            var behind = new List<double>();
            foreach (double rate in Rates)
            {
                var s = new Stand(rate);
                s.Add(0.0, 10.0);
                s.AimAt(0.0, 1.25, 10.0);
                s.Fire(true);
                s.Run(0.3);
                for (double t = 0.0; t < 1.0 - 1e-9; t += s.Dt)
                {
                    s.X += 4.6 * s.Dt;              // the player runs to the side
                    s.Picture();
                }
                Assert.That(s.Beside(0), Is.InRange(0.6, 1.5), $"{rate}");
                behind.Add(s.Beside(0));
            }
            Alike(behind);
        }

        [Test]
        public void WhereThePlacesAreAPictureOldARunnerIsAsNearAtEveryRate()
        {
            foreach (double dist in new[] { 3.0, 8.0, 20.0 })
                foreach (double rate in Rates)
                {
                    var s = new Stand(rate) { Late = true, Vx = -4.6 };     // the player runs one way, he the other
                    Enemy m = s.Add(0.0, dist);
                    m.Vx = 4.6;
                    s.AimAt(0.0, Enemy.Chest, dist);
                    s.Fire(true);
                    s.Run(0.5);
                    s.Where(0, out double side, out _);
                    Assert.That(-side, Is.EqualTo(9.2 / AimHelp.HOLD).Within(0.015), $"{rate}, {dist} m: just behind him");
                }
        }

        [Test]
        public void WhereThePlacesAreAPictureOldSomebodyWhoFallsIsAsNearAtEveryRate()
        {
            foreach (double rate in Rates)
            {
                var s = new Stand(rate) { Late = true };
                Enemy m = s.Add(0.0, 8.0);
                m.Over = 3.0;
                s.AimAt(0.0, m.ChestY, 8.0);
                s.Fire(true);
                s.Run(0.3);
                m.Vy = -4.0;
                s.Run(0.5);
                s.Where(0, out _, out double up);
                Assert.That(up - m.ChestY, Is.EqualTo(4.0 / AimHelp.HOLD).Within(0.015), $"{rate}: just over him");
            }
        }

        [Test]
        public void ACrosshairAtHisArmIsHeldOnHisTorso()
        {
            foreach (double rate in Rates)
                foreach (double beside in new[] { -0.28, -0.12, 0.12, 0.28 })
                {
                    var s = new Stand(rate);
                    s.Add(0.0, 8.0);
                    s.AimAt(beside, 1.1, 8.0);
                    s.Fire(true);
                    s.Run(0.4);
                    s.Where(0, out double side, out double up);
                    Assert.That(side, Is.EqualTo(Math.Sign(beside) * Math.Min(Math.Abs(beside), 0.15)).Within(0.01), $"{rate}, {beside} m beside");
                    Assert.That(up, Is.EqualTo(1.1).Within(0.02), "as high as it was");
                }
        }

        [Test]
        public void ACrosshairOnTheHeadStaysOnTheHead()
        {
            foreach (double rate in Rates)
            {
                var s = new Stand(rate);
                Enemy m = s.Add(0.0, 12.0);
                s.AimAt(0.03, Enemy.Head + 0.02, 12.0);
                s.Picture();
                Assert.That(s.ZoneOn(0), Is.EqualTo("head"));
                s.Fire(true);
                int on = 0, all = 0;
                for (double t = 0.0; t < 1.0; t += s.Dt)
                {
                    m.X += 1.5 * s.Dt;              // he walks
                    s.Picture();
                    all++;
                    on += s.ZoneOn(0) == "head" ? 1 : 0;
                }
                Assert.That(s.Help.HoldsHead, Is.True);
                Assert.That(on / (double)all, Is.GreaterThanOrEqualTo(0.95), $"{rate}");
            }
        }

        [Test]
        public void ACrosshairOnTheBodyStaysWhereItIsAndOneBesideHimComesToTheChest()
        {
            foreach (double rate in Rates)
            {
                var s = new Stand(rate);
                s.Add(0.0, 12.0);
                s.AimAt(0.12, 0.7, 12.0);           // his thigh
                double yaw = s.Yaw, pitch = s.Pitch;
                s.Fire(true);
                s.Run(0.5);
                Assert.That(s.Yaw, Is.EqualTo(yaw).Within(0.02 * Deg), "there it stays");
                Assert.That(s.Pitch, Is.EqualTo(pitch).Within(0.02 * Deg));
                Assert.That(s.Help.HoldF, Is.LessThan(0.0));

                foreach (double y in new[] { 1.25, 2.3 })     // beside him; over his head
                {
                    s = new Stand(rate);
                    s.Add(0.0, 12.0);
                    s.AimAt(y > 2.0 ? 0.0 : 1.0, y, 12.0);
                    s.Fire(true);
                    s.Run(0.5);
                    s.Where(0, out double side, out double up);
                    Assert.That(side, Is.EqualTo(0.0).Within(0.01));
                    Assert.That(up, Is.EqualTo(Enemy.Chest).Within(0.01));
                }
            }
        }

        [Test]
        public void OnOneWhoLiesItStaysWhereItIsToo()
        {
            var s = new Stand(60.0);
            Enemy m = s.Add(0.0, 12.0);
            m.Lies = true;                          // along the x axis, his head to the right
            s.AimAt(-0.6, 0.2, 12.0);               // his legs
            double yaw = s.Yaw, pitch = s.Pitch;
            s.Fire(true);
            s.Run(0.5);
            Assert.That(s.Help.Caught, Is.SameAs(m));
            Assert.That(s.Yaw, Is.EqualTo(yaw).Within(0.02 * Deg));
            Assert.That(s.Pitch, Is.EqualTo(pitch).Within(0.02 * Deg));
            for (int i = 0; i < 60; i++)
            {
                m.X += 0.5 * s.Dt;                  // he crawls
                s.Picture();
            }
            s.Where(0, out double side, out double up);
            Assert.That(side, Is.EqualTo(-0.6).Within(0.05), "with him");
            Assert.That(up, Is.EqualTo(0.2).Within(0.02));
        }

        [Test]
        public void TheRecoilLiftsTheCrosshairOnlyWhereThereIsMoreOfHim()
        {
            // held on the chest: up to the top; higher on him: that much less; on the head: a little over its middle at most
            foreach ((double y, double least, double most) in new[]
            {
                (Enemy.Chest, 0.0999, 0.1001), (Enemy.Neck(0.5), 0.0, 0.0999), (Enemy.Head, 0.025, 0.031),
                (Enemy.Head - 0.08, 0.10, 0.112), (Enemy.Head + 0.08, 0.0, 0.0),
            })
            {
                var s = new Stand(60.0);
                s.Add(0.0, 12.0);
                s.AimAt(0.0, y, 12.0);
                s.Fire(true);
                s.Run(0.3);
                Assert.That(s.Help.HoldsHead, Is.EqualTo(y > Enemy.Neck(1.0)), $"{y}");
                double far = s.Help.Target.ChestFlat, room = Math.Tan(s.Help.ClimbRoom(Math.Atan(0.1 / far))) * far;
                Assert.That(room, Is.InRange(least, most), $"{y} m up");
            }
        }

        [Test]
        public void OnOneWhoLiesTheRecoilLiftsNothingHisHeadIsBesideHisChest([Values(0.0, 0.25)] double raised)
        {
            foreach ((double x, double y) in new[] { (0.0, 0.25), (0.48, 0.3 + raised), (0.48, 0.22 + raised) })
            {
                var s = new Stand(60.0);
                Enemy m = s.Add(0.0, 12.0);
                m.Lies = true;
                m.Raised = raised;
                s.AimAt(x, y, 12.0);
                s.Fire(true);
                s.Run(0.3);
                Assert.That(s.Help.HoldsHead, Is.EqualTo(x > 0.0));
                Assert.That(s.Help.ClimbRoom(0.01), Is.EqualTo(0.0), $"{x} m along, {y} m up");
            }
        }

        [Test]
        public void AThumbThatSlidesWhileFiringMovesItALittleAndItComesBack()
        {
            var furthest = new List<double>();
            foreach (double rate in Rates)
            {
                var s = new Stand(rate);
                s.Add(0.0, 15.0);
                s.AimAt(0.0, 1.25, 15.0);
                s.Finger(true);
                s.Fire(true);
                s.Run(0.2);
                double most = 0.0;
                for (double t = 0.0; t < 0.3 - 1e-9; t += s.Dt)
                {
                    s.Picture(0.20 / 0.3 * s.Dt, 0.0);
                    most = Math.Max(most, s.Beside(0));
                }
                Assert.That(most, Is.InRange(1.0, 2.0), $"{rate}: he is not torn loose");
                Assert.That(s.Help.Caught, Is.Not.Null);
                furthest.Add(most);
                s.Run(0.15);
                Assert.That(s.Beside(0), Is.LessThan(0.1), $"{rate}: back");
            }
            Alike(furthest, 0.05);
        }

        [Test]
        public void AHardSwipeTearsHimLoose()
        {
            foreach (double rate in Rates)
            {
                var s = new Stand(rate);
                s.Add(0.0, 15.0);
                s.AimAt(0.0, 1.25, 15.0);
                s.Finger(true);
                s.Fire(true);
                s.Run(0.2);
                s.Drag(0.50, 0.0, 0.2);
                s.Picture();
                Assert.That(s.Help.Caught, Is.Null, $"{rate}");
                double yaw = s.Yaw;
                s.Run(0.3);
                Assert.That(s.Yaw, Is.EqualTo(yaw), "the view is the thumb's");
            }
        }

        [Test]
        public void AHardSwipeFreesTheViewAtOnceFromOneCloseBeforeUsToo()
        {
            foreach (double dist in new[] { 1.5, 2.0, 3.0, 8.0, 15.0 })
                foreach (double rate in Rates)
                {
                    var s = new Stand(rate);
                    s.Add(0.0, dist);
                    s.AimAt(0.0, Enemy.Chest, dist);
                    s.Finger(true);
                    s.Fire(true);
                    s.Run(0.2);
                    double yaw = s.Yaw;
                    s.Drag(0.50, 0.0, 0.2);
                    s.Run(0.3);
                    Assert.That(s.Help.Caught, Is.Null, $"{rate}, {dist} m: he is not caught again on the way");
                    Assert.That((yaw - s.Yaw) / Deg, Is.InRange(45.0, 62.0), $"{rate}, {dist} m: the rest of the swipe is the view's");
                }
        }

        [Test]
        public void AfterAHardSwipeHeIsCaughtAgainOnceTheThumbHasRestedATenthOfASecond()
        {
            foreach (double rate in Rates)
            {
                var s = new Stand(rate);
                s.Add(0.0, 15.0);
                s.AimAt(0.0, 1.25, 15.0);
                s.Finger(true);
                s.Fire(true);
                s.Run(0.2);
                s.Drag(0.50, 0.0, 0.2);
                Assert.That(s.Help.Caught, Is.Null, $"{rate}");
                s.AimAt(0.5, 1.25, 15.0);
                int rest = 0;
                for (s.Picture(); s.Help.Caught == null && rest < 60; s.Picture())
                    rest++;
                Assert.That(rest * s.Dt, Is.EqualTo(0.1).Within(1e-6), $"{rate}: the thumb still for {rest} pictures");
            }
        }

        [Test]
        public void FireUpLetsHimGo()
        {
            var s = new Stand(60.0);
            Enemy m = s.Add(0.0, 15.0);
            s.AimAt(0.5, 1.25, 15.0);
            s.Fire(true);
            s.Run(0.3);
            Assert.That(s.Help.Caught, Is.SameAs(m));
            s.Fire(false);
            s.Picture();
            double yaw = s.Yaw;
            for (int i = 0; i < 30; i++)
            {
                m.X += 0.05;
                s.Picture();
            }
            Assert.That(s.Help.Caught, Is.Null);
            Assert.That(s.Yaw, Is.EqualTo(yaw));
        }

        [Test]
        public void WhenHeIsOutTheNextOneIsCaughtSoftly()
        {
            var way = new List<double>();
            foreach (double rate in new[] { 30.0, 60.0, 120.0 })
            {
                var s = new Stand(rate);
                Enemy one = s.Add(0.0, 15.0), two = s.Add(1.0, 15.0);
                s.AimAt(0.0, 1.25, 15.0);
                s.Fire(true);
                s.Run(0.3);
                Assert.That(s.Help.Caught, Is.SameAs(one));
                double off = s.Beside(1);
                s.Men.Remove(one);
                s.Picture();                        // (let go)
                Assert.That(s.Help.Caught, Is.Null);
                for (int k = 0; k < rate / 30.0; k++)
                    s.Picture();
                Assert.That(s.Help.Caught, Is.SameAs(two));
                double share = 1.0 - s.Beside(0) / off;
                Assert.That(share, Is.EqualTo(1.0 - Math.Exp(-27.0 / 30.0)).Within(0.02), $"{rate}");
                way.Add(share);
            }
            Alike(way);
        }

        [Test]
        public void ATenthOfASecondBehindCoverLetsHimGo()
        {
            foreach (double rate in Rates)
            {
                var s = new Stand(rate);
                Enemy m = s.Add(0.0, 15.0);
                s.AimAt(0.3, 1.25, 15.0);
                s.Fire(true);
                s.Run(0.3);
                m.Hidden = true;
                s.Run(0.1 - s.Dt);
                Assert.That(s.Help.Caught, Is.SameAs(m), $"{rate}: a post between them does not end it");
                s.Picture();
                Assert.That(s.Help.Caught, Is.Null, $"{rate}");
                Assert.That(s.Help.PullReady, Is.False);
                m.Hidden = false;
                s.Picture();
                Assert.That(s.Help.Caught, Is.SameAs(m), "he is back, FIRE is still down");
            }
        }

        [Test]
        public void OneWhoWalksIntoTheReachWhileFireIsHeldIsCaught()
        {
            var s = new Stand(60.0);
            Enemy m = s.Add(6.0, 15.0);
            s.AimAt(0.0, 1.25, 15.0);
            s.Fire(true);
            s.Run(0.5);
            Assert.That(s.Help.Caught, Is.Null);
            for (int i = 0; i < 90 && s.Help.Caught == null; i++)
            {
                m.X -= 4.6 / 60.0;
                s.Picture();
            }
            Assert.That(s.Help.Caught, Is.SameAs(m));
            Assert.That(m.X, Is.GreaterThan(1.5));
            s.Run(0.1);
            Assert.That(s.Beside(0), Is.LessThan(0.2));
        }

        // FIRE has been down for half a second; somebody behind cover, the crosshair `x` m beside him
        static Stand Hides(double rate, double x, out Enemy m)
        {
            var s = new Stand(rate);
            m = s.Add(0.0, 15.0);
            m.Hidden = true;
            s.AimAt(x, 1.25, 15.0);
            s.Fire(true);
            s.Run(0.5);
            return s;
        }

        [Test]
        public void WithFireDownSomebodyWhoComesOutBesideTheCrosshairIsCaughtAMomentLater()
        {
            foreach (double rate in Rates)
            {
                Stand s = Hides(rate, 1.2, out Enemy m);
                double yaw = s.Yaw, pitch = s.Pitch;
                m.Hidden = false;
                for (int i = 0; i < (int)Math.Ceiling(AimHelp.FRESH_S * rate - 1e-6); i++)
                {
                    s.Picture();
                    Assert.That(s.Help.Caught, Is.Null, $"{rate}: nobody has seen him yet");
                    Assert.That(s.Help.PullReady, Is.False);
                }
                Assert.That(s.Yaw, Is.EqualTo(yaw));
                Assert.That(s.Pitch, Is.EqualTo(pitch));
                s.Picture();
                Assert.That(s.Help.Caught, Is.SameAs(m), $"{rate}");
                s.Run(0.15);
                Assert.That(s.Beside(0), Is.LessThan(0.2));
            }
        }

        [Test]
        public void ANewPressCatchesHimAtOnce()
        {
            foreach (double rate in Rates)
            {
                Stand s = Hides(rate, 1.2, out Enemy m);
                m.Hidden = false;
                s.Picture();
                Assert.That(s.Help.Caught, Is.Null, $"{rate}");
                s.Fire(false);
                s.Fire(true);
                s.Picture();
                Assert.That(s.Help.Caught, Is.SameAs(m), $"{rate}");
            }
        }

        [Test]
        public void SomebodyWhoComesOutRightUnderTheCrosshairIsHeldAtOnce()
        {
            foreach (double rate in Rates)
            {
                Stand s = Hides(rate, 0.1, out Enemy m);
                m.Hidden = false;
                s.Picture();
                Assert.That(s.Help.Caught, Is.SameAs(m), $"{rate}");
            }
        }

        [TestCase(0.5, true)]
        [TestCase(1.5, false)]
        public void BackFromBehindCoverHeIsCaughtAtOnceWhenHeWasGoneForAMomentOnly(double gone, bool atOnce)
        {
            foreach (double rate in Rates)
            {
                Stand s = Hides(rate, 1.2, out Enemy m);
                m.Hidden = false;
                s.Run(0.5);
                Assert.That(s.Help.Caught, Is.SameAs(m), $"{rate}");
                m.Hidden = true;
                s.Run(gone);
                Assert.That(s.Help.Caught, Is.Null, $"{rate}");
                m.X = 1.2;
                m.Hidden = false;
                s.Picture();
                Assert.That(s.Help.Caught, atOnce ? Is.SameAs(m) : Is.Null, $"{rate}");
            }
        }

        [Test]
        public void HeCountsAsGoneAfterTheSameTimeAtEveryPictureRate()
        {
            foreach (double rate in Rates)
                for (int more = 0; more < 12; more++)
                {
                    Stand s = Hides(rate, 1.2, out Enemy m);
                    m.Hidden = false;
                    s.Run(0.5);
                    for (int i = 0; i < more; i++)
                        s.Picture();
                    m.Hidden = true;
                    s.Run(AimHelp.GONE_S - s.Dt);
                    m.X = 1.2;
                    m.Hidden = false;
                    s.Picture();
                    Assert.That(s.Help.Caught, Is.Null, $"{rate}, {more} pictures later: last seen {AimHelp.GONE_S} s ago");
                }
        }

        [Test]
        public void OneInSightAllAlongIsCaughtAsSoonAsTheCrosshairIsNearHim()
        {
            foreach (double rate in Rates)
            {
                var s = new Stand(rate);
                Enemy m = s.Add(0.0, 15.0);
                s.AimAt(6.0, 1.25, 15.0);
                s.Fire(true);
                s.Run(0.5);
                Assert.That(s.Help.Caught, Is.Null, $"{rate}");
                s.AimAt(1.2, 1.25, 15.0);
                s.Picture();
                Assert.That(s.Help.Caught, Is.SameAs(m), $"{rate}");
            }
        }

        // ------------------------------------------------------------------ the flick up

        [Test]
        public void AFlickUpGoesOntoTheHeadAndComesBackAndTheNextOneWorksAgain()
        {
            foreach (double rate in Rates)
                foreach (double drag in new[] { 0.10, 0.12, 0.15, 0.20 })
                {
                    var s = new Stand(rate);
                    s.Add(0.0, 12.0);
                    s.AimAt(0.25, drag < 0.15 ? Enemy.Chest : 1.0, 12.0);       // (from the belly it takes a longer one)
                    s.Fire(true);
                    s.Run(0.3);
                    for (int go = 0; go < 2; go++)
                    {
                        s.Finger(true);
                        s.Shots = 0;
                        s.Drag(0.0, -drag, 0.12);
                        s.Finger(false);
                        s.Run(0.2);
                        Assert.That(s.Shots, Is.EqualTo(1), $"{rate}, {drag}: one headshot");
                        s.Run(0.1);
                        s.Where(0, out double side, out double up);
                        Assert.That(side, Is.EqualTo(0.0).Within(0.05));
                        Assert.That(up, Is.EqualTo(Enemy.Neck(AimAssist.HEAD_AFTER_F)).Within(0.03), $"{rate}, {drag}: back on the neck");
                        s.Run(0.2);
                    }
                }
        }

        [Test]
        public void AFlickOfAnUnevenThumbIsTheSameFlick()
        {
            // (the touch screen and the pictures do not keep step: one picture gets more of the way, the next one less)
            double Height(bool even)
            {
                var s = new Stand(120.0);
                s.Add(0.0, 12.0);
                s.AimAt(0.0, 1.0, 12.0);
                s.Fire(true);
                s.Run(0.3);
                s.Finger(true);
                for (int i = 0; i < 12; i++)
                    s.Picture(0.0, -(even ? 0.35 : i % 2 == 0 ? 0.50 : 0.20) * s.Dt);
                s.Where(0, out _, out double up);
                return up;
            }
            Assert.That(Height(true), Is.GreaterThan(1.1), "up with the thumb");
            Assert.That(Height(false), Is.EqualTo(Height(true)).Within(0.01));
        }

        [Test]
        public void AFlickThatStartsWithThePressGoesOntoTheHeadToo()
        {
            foreach (double rate in Rates)
                foreach (double drag in new[] { 0.10, 0.12, 0.15, 0.20 })
                    foreach (double beside in new[] { 0.0, 0.7 })
                    {
                        var s = new Stand(rate);
                        s.Add(0.0, 12.0);
                        s.AimAt(beside, drag < 0.15 ? Enemy.Chest : 1.1, 12.0);
                        s.Finger(true);
                        s.Fire(true);
                        s.Shots = 0;
                        s.Drag(0.0, -drag, 0.12);
                        s.Run(0.15);
                        Assert.That(s.Shots, Is.EqualTo(1), $"{rate}, {drag}, {beside} m beside him");
                    }
        }

        [Test]
        public void AFlickThatIsEarlierThanFireByAMomentGoesOntoTheHeadToo()
        {
            foreach (double rate in Rates)
                foreach (double drag in new[] { 0.10, 0.12, 0.15, 0.20 })
                    foreach (int early in new[] { 1, 2, 3 })                // FIRE after so many 25ths of a second of the flick's 3
                    {
                        var s = new Stand(rate);
                        s.Add(0.0, 12.0);
                        s.AimAt(0.2, Enemy.Chest, 12.0);
                        s.Picture();
                        s.Finger(true);
                        s.Drag(0.0, -drag * early / 3.0, 0.04 * early);
                        double flown = s.Pitch;
                        s.Fire(true);
                        if (early < 3)
                            s.Drag(0.0, -drag * (3 - early) / 3.0, 0.04 * (3 - early));
                        s.Run(0.15);
                        Assert.That(s.Shots, Is.EqualTo(1), $"{rate}, {drag}, FIRE after {early}");
                        if (early == 3)
                            Assert.That(flown, Is.GreaterThan(s.Pitch + 1.0 * Deg), "before FIRE nothing held the view");
                        s.Run(0.3);
                        s.Where(0, out _, out double up);
                        Assert.That(up, Is.EqualTo(Enemy.Neck(AimAssist.HEAD_AFTER_F)).Within(0.03), $"{rate}, {drag}: on the neck then");
                    }
        }

        [Test]
        public void ALookUpAndFireIsNoFlickOntoTheHead()
        {
            foreach (double rate in Rates)
            {
                // far over his head
                var s = new Stand(rate);
                s.Add(0.0, 12.0);
                s.AimAt(0.0, Enemy.Chest, 12.0);
                s.Picture();
                s.Finger(true);
                s.Drag(0.0, -0.40, 0.15);
                double pitch = s.Pitch;
                s.Fire(true);
                s.Run(0.3);
                Assert.That(s.Help.Caught, Is.Null, $"{rate}: he is out of reach");
                Assert.That(s.Pitch, Is.EqualTo(pitch));
                Assert.That(s.Shots, Is.Zero);

                // a moment too long ago
                s = new Stand(rate);
                s.Add(0.0, 12.0);
                s.AimAt(0.0, Enemy.Chest, 12.0);
                s.Picture();
                s.Finger(true);
                s.Drag(0.0, -0.18, 0.12);
                s.Run(0.2);
                pitch = s.Pitch;
                s.Fire(true);
                s.Run(0.3);
                Assert.That(s.Help.Caught, Is.Null, $"{rate}: the flick was over");
                Assert.That(s.Pitch, Is.EqualTo(pitch));

                // onto another one, up there
                s = new Stand(rate);
                s.Add(0.0, 12.0);
                Enemy high = s.Add(0.0, 12.0);
                high.Over = 3.0;
                s.AimAt(0.0, Enemy.Chest, 12.0);
                s.Picture();
                s.Finger(true);
                s.Drag(0.0, -0.17, 0.12);
                s.Fire(true);
                s.Picture();
                Assert.That(s.Help.Caught, Is.SameAs(high), $"{rate}: the one the crosshair is near now");
            }
        }

        [Test]
        public void ADragThatLeavesHimToTheSideIsNoFlickOntoTheHead()
        {
            foreach (double rate in Rates)
                foreach (double dist in new[] { 3.0, 12.0, 30.0 })
                {
                    var s = new Stand(rate);
                    s.Add(0.0, dist);
                    s.AimAt(0.0, Enemy.Chest, dist);
                    s.Picture();
                    s.Finger(true);
                    s.Drag(0.25, -0.14, 0.1);
                    double yaw = s.Yaw, pitch = s.Pitch;
                    s.Fire(true);
                    s.Run(0.3);
                    Assert.That(s.Help.Caught, Is.Null, $"{rate}, {dist} m");
                    Assert.That(s.Yaw, Is.EqualTo(yaw), $"{rate}, {dist} m: the view stays where the thumb took it");
                    Assert.That(s.Pitch, Is.EqualTo(pitch));
                }
        }

        [Test]
        public void ASlowDragUpDoesNotLeaveTheBody()
        {
            foreach (double rate in Rates)
            {
                var s = new Stand(rate);
                s.Add(0.0, 12.0);
                s.AimAt(0.0, 1.25, 12.0);
                s.Finger(true);
                s.Fire(true);
                s.Run(0.2);
                for (double t = 0.0; t < 1.0; t += s.Dt)
                {
                    s.Picture(0.0, -0.2 * s.Dt);
                    Assert.That(s.ZoneOn(0), Is.EqualTo("body"));
                }
                s.Run(0.2);
                s.Where(0, out _, out double up);
                Assert.That(up, Is.EqualTo(Enemy.Chest).Within(0.01), $"{rate}: back on the chest");
            }
        }

        // ------------------------------------------------------------------ who gets none, the sight, the first bullet

        [Test]
        public void TheSignInASnipersScopeIsRedOnlyWhereTheBulletHits()
        {
            Assert.That(AimHelp.ScopeRed(0.0), Is.True, "through a hit zone");
            Assert.That(AimHelp.ScopeRed(0.02), Is.True, "so much he may stand otherwise in the room");
            Assert.That(AimHelp.ScopeRed(0.1), Is.False, "a hand beside him");
            Assert.That(AimHelp.ScopeRed(0.3), Is.False);
        }

        [Test]
        public void ASniperRifleIsNeverPulled()
        {
            foreach (double rate in Rates)
            {
                var s = new Stand(rate) { Gun = "sniper" };
                s.Add(0.0, 15.0);
                s.AimAt(0.6, 1.25, 15.0);
                double yaw = s.Yaw, pitch = s.Pitch;
                s.Fire(true);
                s.Run(0.5);
                s.Fire(false);
                s.Help.OpenSight();
                s.Run(0.5);
                Assert.That(s.Yaw, Is.EqualTo(yaw));
                Assert.That(s.Pitch, Is.EqualTo(pitch));
                Assert.That(s.Help.PullReady, Is.False);
                Assert.That(s.Help.Arrived, Is.True, "its bullet waits for nothing");
            }
        }

        [Test]
        public void WithTheHelpOffNothingTurnsAndNothingIsSlowed()
        {
            var s = new Stand(60.0) { Active = false };
            s.Add(0.0, 15.0);
            s.AimAt(0.1, 1.25, 15.0);
            double yaw = s.Yaw, pitch = s.Pitch;
            s.Fire(true);
            s.Run(0.5);
            Assert.That(s.Yaw, Is.EqualTo(yaw));
            Assert.That(s.Pitch, Is.EqualTo(pitch));
            Assert.That(s.Help.PullReady || s.Help.Slows, Is.False);
            Assert.That(s.Help.Target.Who, Is.SameAs(s.Men[0]), "the crosshair is on him all the same");
            s.Fire(false);
            s.Finger(true);
            for (int i = 0; i < 60; i++)
                s.Picture(0.05 / 60.0, 0.0);
            Assert.That((yaw - s.Yaw) / Deg, Is.EqualTo(Full * LookTurn.Side(0.05)).Within(1e-6));
        }

        [Test]
        public void ASightThatOpensTurnsOntoHimOnceAndIsFreeThen()
        {
            foreach (double rate in Rates)
            {
                var s = new Stand(rate);
                Enemy m = s.Add(0.0, 15.0);
                s.AimAt(0.8, 1.25, 15.0);
                s.Picture();
                s.Help.OpenSight();
                s.Run(0.15);
                Assert.That(s.Beside(0), Is.LessThan(0.2), $"{rate}");
                double yaw = s.Yaw;
                for (int i = 0; i < 20; i++)
                {
                    m.X += 0.03;
                    s.Picture();
                }
                Assert.That(s.Yaw, Is.EqualTo(yaw), "he walks on, the view stays");
                Assert.That(s.Help.Caught, Is.Null);
            }
        }

        [Test]
        public void ASightThatOpensWhileFiringKeepsTheSpotOnHim()
        {
            foreach (double rate in Rates)
                foreach (double y in new[] { Enemy.Head, 0.7 })         // his head; his thigh
                {
                    var s = new Stand(rate);
                    Enemy m = s.Add(0.0, 10.0);
                    s.AimAt(0.0, y, 10.0);
                    s.Fire(true);
                    s.Picture();
                    for (double t = 0.0; t < 0.6 - 1e-9; t += s.Dt)
                    {
                        m.X += 3.0 * s.Dt;          // he walks, the crosshair a little behind him
                        if (t > 0.3 - 1e-9 && t < 0.3 + s.Dt - 1e-9)
                        {
                            s.Help.OpenSight();
                            s.Zoom = 0.7;
                        }
                        s.Picture();
                        Assert.That(s.Help.Caught, Is.SameAs(m), $"{rate}, {y} m up, {t:0.000} s");
                    }
                    Assert.That(s.Help.HoldsHead, Is.EqualTo(y > 1.0), $"{rate}");
                    s.Where(0, out _, out double up);
                    Assert.That(up, Is.EqualTo(y).Within(0.02), $"{rate}: as high on him as before");
                }
        }

        [Test]
        public void TheFirstBulletWaitsUntilTheCrosshairIsOnHimAndNoLongerThanATenthOfASecond()
        {
            foreach (double rate in Rates)
            {
                var s = new Stand(rate);
                s.Add(0.0, 15.0);
                s.AimAt(0.0, 1.25, 15.0);
                s.Picture();
                s.Fire(true);
                s.Picture();
                Assert.That(s.Help.Arrived, Is.True, "on him already");

                s = new Stand(rate);
                s.Add(0.0, 15.0);
                s.AimAt(0.0, 1.25, 15.0);
                s.Yaw += s.TurnFor(6.5);
                s.Fire(true);
                double waited = 0.0;
                do
                {
                    s.Picture();
                    waited += s.Dt;
                }
                while (!s.Help.Arrived);
                Assert.That(waited, Is.LessThanOrEqualTo(Math.Max(0.05, s.Dt) + 1e-9), $"{rate}");
                Assert.That(waited, Is.LessThanOrEqualTo(AimHelp.SHOT_S));
            }
        }

        [Test]
        public void ANewPressLooksAfresh()
        {
            var s = new Stand(60.0);
            Enemy m = s.Add(0.0, 12.0);
            s.AimAt(0.0, 0.6, 12.0);
            s.Fire(true);
            s.Run(0.2);
            s.Where(0, out _, out double up);
            Assert.That(up, Is.EqualTo(0.6).Within(0.02));
            s.Fire(false);
            s.Picture();
            s.AimAt(0.9, 1.1, 12.0);
            s.Fire(true);
            s.Run(0.3);
            s.Where(0, out double side, out up);
            Assert.That(side, Is.EqualTo(0.0).Within(0.01));
            Assert.That(up, Is.EqualTo(Enemy.Chest).Within(0.01), "the chest this time");
            s.Help.Clear();
            Assert.That(s.Help.Caught, Is.Null);
            Assert.That(s.Help.Target.Who, Is.Null);
            Assert.That(m.X, Is.EqualTo(0.0));
        }

        [Test, Category("NotOnThePhone")]   // (IL2CPP counts no thread's allocations)
        public void APictureAllocatesNothing()
        {
            // a fight's pictures, one a call: a drag of 6 and a rest of 34, over and over
            static Action Pictures()
            {
                var s = new Stand(60.0);
                s.Add(0.0, 15.0);
                s.Add(1.5, 18.0);
                s.AimAt(0.5, 1.25, 15.0);
                s.Finger(true);
                s.Fire(true);
                s.Run(0.5);
                int i = 0;
                return () => s.Picture(0.0005, i++ % 40 < 6 ? -0.02 : 0.0);
            }
            Action before = Pictures();
            for (int k = 0; k < 40; k++) before();      // (a fight before this one: what the program makes once is no picture's)
            Allocations.AssertNone("500 pictures", Pictures(), 500, warm: false);
        }

        // the same number at every rate
        static void Alike(List<double> values, double share = 0.02)
        {
            double lo = double.PositiveInfinity, hi = double.NegativeInfinity;
            foreach (double v in values)
            {
                lo = Math.Min(lo, v);
                hi = Math.Max(hi, v);
            }
            Assert.That(hi - lo, Is.LessThanOrEqualTo(share * Math.Abs(hi)), string.Join(" ", values));
        }

        // ------------------------------------------------------------------ the stand

        sealed class Enemy
        {
            public const double Chest = 1.25, Head = 1.58, Band = AimAssist.HEAD_BAND;
            public double X, Z, Over;               // (Over: m the floor he stands on is higher)
            public bool Knocked, Hidden, Lies;
            public double Raised;                   // m one who lies holds his head up
            public double Vx, Vy;                   // m/s along x and up (Stand.Late)

            // his line, the chest's and the head's middle: upright, or along the x axis on the floor
            public double FeetX => Lies ? X - 1.1 : X;
            public double TopX => Lies ? X + 0.6 : X;
            public double HeadX => Lies ? X + 0.48 : X;
            public double ChestY => Over + (Lies ? 0.25 : Chest);
            public double HeadY => Over + (Lies ? 0.3 + Raised : Head);
            public double TopY => Over + (Lies ? 0.3 + Raised : Head + 0.12);

            // the height at `f` of the way from the chest to the head band's bottom
            public static double Neck(double f) => Chest + (Head - Band - Chest) * f;
        }

        // Metres; the player looks along +Z at yaw 0, his right is +X (yaw grows to the left, pitch up).
        sealed class Stand
        {
            const double Arm = 3.25, Shoulder = 0.55, Raise = 0.2, Eyes = 1.6;
            public readonly AimHelp Help = new AimHelp();
            public readonly List<Enemy> Men = new List<Enemy>();
            public readonly double Dt;
            public string Gun = "ar";
            public bool Active = true;
            public double Zoom = 1.0;
            public double X, Yaw, Pitch;            // the player's place to the side; his aim
            public bool Late;                       // everybody moves on after the picture, before the shot leaves (the online match's)
            public double Vx;                       // m/s, the player's then
            public int Shots;                       // the shots that went to the head by a flick
            LookStroke stroke;
            bool firing;
            // the drag headshot's own rule, as the two callers have it (_update_drag_head), in short
            double live, run, still = 99.0, up, side;
            bool spent;

            public Stand(double rate) => Dt = 1.0 / rate;

            public Enemy Add(double x, double z)
            {
                var m = new Enemy { X = x, Z = z };
                Men.Add(m);
                return m;
            }

            public void Fire(bool on)
            {
                if (on && !firing)
                    Help.Press();
                firing = on;
            }

            public void Finger(bool down) => stroke.Begin(false);

            public void Run(double seconds)
            {
                for (int i = 0; i < (int)Math.Round(seconds / Dt); i++)
                    Picture();
            }

            // the finger goes (x, y) screen heights in `seconds`, evenly
            public void Drag(double x, double y, double seconds)
            {
                for (double left = seconds; left > 1e-9; left -= Dt)
                    Picture(x * Math.Min(left, Dt) / seconds, y * Math.Min(left, Dt) / seconds);
            }

            // one picture: the finger moves by (moveX, moveY) screen heights (y down), then the help
            public void Picture(double moveX = 0.0, double moveY = 0.0)
            {
                if (moveX != 0.0 || moveY != 0.0)
                {
                    stroke.Move(moveX, moveY, out double sideways, out double down);
                    Help.Look(moveX, moveY, sideways * Full * Deg, down * Full * Deg, 0.51 * Full * Deg, 0.9, firing, live > 0.0, spent,
                        0.0, ref Yaw, ref Pitch);
                    up -= moveY;
                    side += Math.Abs(moveX);
                }
                Help.Begin(Dt, Active, Weapons.DEFS[Gun], Zoom, firing, live > 0.0, spent);
                for (int i = 0; i < Men.Count; i++)
                    Show(Men[i]);
                Help.Decide(firing, Yaw, ref Pitch, 0.0, 0.0);
                Help.Turn(firing, 0.0, 0.0, ref Yaw, ref Pitch);
                Flick();
                if (!Late)
                    return;
                X += Vx * Dt;
                foreach (Enemy m in Men)
                {
                    m.X += m.Vx * Dt;
                    m.Over += m.Vy * Dt;
                }
            }

            void Flick()
            {
                still = up > 1e-5 ? 0.0 : still + Dt;
                run = up > 1e-5 ? run + up : still > 0.1 ? 0.0 : run;
                spent &= still <= 0.1;
                live = Math.Max(live - Dt, 0.0);
                if (!spent && run >= AimAssist.DRAG_HEAD_MIN * 0.9 && Help.Target.Who != null
                    && (Help.FlickCaught || (up / Dt >= AimAssist.DRAG_HEAD_SPEED && side <= up * 2.0 && Pitch <= Help.Target.LipHi)))
                    live = AimAssist.DRAG_HEAD_WINDOW;
                up = side = 0.0;
                if (!firing || live <= 0.0 || !(Help.Target.Who is Enemy) || !OntoTheHead(Help.Target))
                    return;
                Shots++;
                live = 0.0;
                spent = true;
                Help.HeadshotGone();
            }

            // a shot fired now would go to the head (_drag_head_dir): just under it to the lip's top, near his column
            bool OntoTheHead(in AimHelp.Man m) =>
                Pitch >= m.HeadLo - AimAssist.DRAG_HEAD_REACH / m.HeadFlat && Pitch <= m.LipHi
                && Math.Abs(m.HeadYaw - Yaw) <= Math.Atan((AimAssist.HEAD_BAND + 0.15) / m.HeadFlat) + Deg;

            void Camera(out double cx, out double cy, out double cz, out double fx, out double fy, out double fz)
            {
                fx = -Math.Sin(Yaw) * Math.Cos(Pitch);
                fy = Math.Sin(Pitch);
                fz = Math.Cos(Yaw) * Math.Cos(Pitch);
                cx = X + Shoulder * Math.Cos(Yaw) - fx * Arm;
                cy = Eyes + Raise - fy * Arm;
                cz = Shoulder * Math.Sin(Yaw) - fz * Arm;
            }

            // where along +Z somebody straight ahead is `dist` m from the camera
            public double FromCamera(double dist) => Math.Sqrt(dist * dist - Shoulder * Shoulder - 0.6 * 0.6) - Arm;

            // the turn that moves the crosshair by `deg` on the screen over the first man
            public double TurnFor(double deg)
            {
                double was = Yaw, lo = 0.0, hi = 60.0 * Deg;
                for (int i = 0; i < 60; i++)
                {
                    double mid = (lo + hi) * 0.5;
                    Yaw = was + mid;
                    if (Beside(0) < deg)
                        lo = mid;
                    else
                        hi = mid;
                }
                Yaw = was;
                return lo;
            }

            public void AimAt(double x, double y, double z)
            {
                for (int i = 0; i < 100; i++)
                {
                    Camera(out double cx, out double cy, out double cz, out _, out _, out _);
                    Yaw = Math.Atan2(-(x - cx), z - cz);
                    Pitch = Math.Atan2(y - cy, Math.Sqrt((x - cx) * (x - cx) + (z - cz) * (z - cz)));
                }
            }

            // the crosshair's angle to man `i`'s middle line, degrees on the screen
            public double Beside(int i)
            {
                Measure(Men[i], out _, out double gap, out _);
                return gap / Deg;
            }

            // where the crosshair is at man `i`'s depth: m to his side, m over the ground
            public void Where(int i, out double sideways, out double height)
            {
                Camera(out double cx, out double cy, out double cz, out double fx, out double fy, out double fz);
                double t = (Men[i].Z - cz) / fz;
                sideways = cx + fx * t - Men[i].X;
                height = cy + fy * t;
            }

            public string ZoneOn(int i) => ZoneOn(Men[i]);

            string ZoneOn(Enemy m)
            {
                Measure(m, out _, out _, out string zone);
                return zone;
            }

            static double Angle(double ax, double ay, double az, double bx, double by, double bz)
            {
                double x = ay * bz - az * by, y = az * bx - ax * bz, z = ax * by - ay * bx;
                return Math.Atan2(Math.Sqrt(x * x + y * y + z * z), ax * bx + ay * by + az * bz);
            }

            void Measure(Enemy m, out double dist, out double gap, out string zone)
            {
                Camera(out double cx, out double cy, out double cz, out double fx, out double fy, out double fz);
                // (the point of his line, feet to over the head, nearest to the ray)
                double ax = m.FeetX - cx, ay = m.Over + 0.08 - cy, z = m.Z - cz, sx = m.TopX - m.FeetX, sy = m.TopY - m.Over - 0.08;
                double aa = sx * sx + sy * sy, ab = sx * fx + sy * fy, d = sx * ax + sy * ay, e = fx * ax + fy * ay + fz * z;
                double t = GMath.Clampf((ab * e - d) / (aa - ab * ab), 0.0, 1.0);
                double x = ax + sx * t, y = ay + sy * t;
                dist = Math.Sqrt(x * x + y * y + z * z);
                gap = Angle(fx, fy, fz, x, y, z);
                double hx = m.HeadX - cx, hy = m.HeadY - cy, hd = Math.Sqrt(hx * hx + hy * hy + z * z), toHead = Angle(fx, fy, fz, hx, hy, z);
                double ty = hy + Enemy.Band;
                if (toHead <= Math.Atan(Enemy.Band / hd))
                    zone = "head";
                else if (fy > ty / Math.Sqrt(hx * hx + ty * ty + z * z) && toHead < 25.0 * Deg)
                    zone = "";
                else
                    zone = gap - Math.Atan(0.32 / dist) <= AimAssist.BUBBLE_DEG * Deg ? "body" : "";
            }

            void Show(Enemy m)
            {
                Measure(m, out double dist, out double gap, out string zone);
                double near = Math.Sqrt((m.X - X) * (m.X - X) + m.Z * m.Z);
                if (!Help.Asks(m, zone, dist, gap, near))
                    return;
                Camera(out double cx, out double cy, out double cz, out double fx, out double fy, out double fz);
                double x = m.X - cx, z = m.Z - cz, flat = Math.Sqrt(x * x + z * z);
                double hx = m.HeadX - cx, hy = m.HeadY - cy, headFlat = Math.Sqrt(hx * hx + z * z), hd = Math.Sqrt(headFlat * headFlat + hy * hy);
                double toEye = (X - cx) * fx + (Eyes - cy) * fy - cz * fz;
                double on = Late ? x + (m.Vx - Vx) * Dt : x, up = m.ChestY - cy, upOn = Late ? up + m.Vy * Dt : up;
                var told = new AimHelp.Man
                {
                    Who = m,
                    Knocked = m.Knocked,
                    Lies = m.HeadY - m.ChestY < Math.Abs(m.HeadX - m.X),
                    Zone = zone,
                    Dist = dist,
                    Gap = gap,
                    Near = near,
                    ChestYaw = Math.Atan2(-x, z),
                    ChestPitch = Math.Atan2(m.ChestY - cy, flat),
                    HeadYaw = Math.Atan2(-hx, z),
                    HeadPitch = Math.Atan2(hy, headFlat),
                    HeadLo = Math.Atan2(hy - Enemy.Band, headFlat),
                    HeadHi = Math.Atan2(hy + Enemy.Band, headFlat),
                    LipHi = Math.Atan2(hy + Enemy.Band + AimAssist.LIP, headFlat),
                    ChestFlat = flat,
                    HeadFlat = headFlat,
                    Swing = GMath.Clampf(1.0 - Math.Max(toEye, 0.0) / Math.Max(hd, 0.5), 0.0, 1.0),
                    LeadYaw = Math.Atan2(-on, z) - Math.Atan2(-x, z),
                    LeadPitch = Math.Atan2(upOn, Math.Sqrt(on * on + z * z)) - Math.Atan2(up, flat),
                };
                Help.Tell(told, !m.Hidden);
            }
        }
    }
}
