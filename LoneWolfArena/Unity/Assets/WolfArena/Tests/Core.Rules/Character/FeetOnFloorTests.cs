// A foot that stands stays where it stands (FeetOnFloor; not in the Godot game: Tools/ported_from/body.txt): under a body
// that turns on the spot, that changes sides at a run, that runs off in the middle of a step, that is put somewhere else.
using System;
using NUnit.Framework;
using WolfArena.Core.Rules.Character;

namespace WolfArena.Core.Rules.Tests
{
    public sealed class FeetOnFloorTests
    {
        const double Dt = 1.0 / 60.0;
        const double Degree = Math.PI / 180.0;

        /// A body over two feet, as clips that stand or stride have them; the drawn feet are watched.
        sealed class Body
        {
            public readonly FeetOnFloor F = new FeetOnFloor();
            public double X, Z, Yaw, Turn, VX, VZ, Stride;      // Stride: m/s the clip's feet run (0: it stands)
            public double Low;                                  // how low in a crouch he walks (0..1)
            public double Behind;                               // the farthest a foot that stands was from the clip's place
            public double Phase;
            public bool OnFloor = true;
            public readonly double[] DrawnX = new double[2], DrawnZ = new double[2], DrawnYaw = new double[2];
            public readonly bool[] Stood = new bool[2];
            public double Slid;                                 // m the drawn feet moved on the floor while they stood
            public double MostStep;                             // the farthest a drawn foot went from one picture to the next
            public int Both;                                    // pictures with both feet in a step

            FootInClip InClip(int side)
            {
                double s = side == 0 ? -0.12 : 0.12, ahead = 0.0, height = 0.0;
                if (Stride > 0.0)
                {
                    // half a cycle on the floor going back under him at his speed, half in the air coming forward: it leaves
                    // the floor and comes down on it without a slide, as in the clips
                    double p = (Phase + side * 0.5) % 1.0, len = 0.3 * Stride / Math.Max(Stride / 4.6, 0.5), u = 2.0 * p - 1.0;
                    ahead = p < 0.5 ? len * (0.5 - 2.0 * p) : len * (-0.5 + 3.0 * u * u - 2.0 * u * u * u - (2.0 * u * u * u - 3.0 * u * u + u));
                    height = p < 0.5 ? 0.0 : 0.6 * u * (1.0 - u);
                }
                double speed = Math.Sqrt(VX * VX + VZ * VZ), dx = speed > 1e-9 ? VX / speed : 0.0, dz = speed > 1e-9 ? VZ / speed : 1.0;
                double sin = Math.Sin(Yaw), cos = Math.Cos(Yaw);
                return new FootInClip { X = X + s * cos + ahead * dx, Z = Z - s * sin + ahead * dz, Yaw = Yaw, Height = height };
            }

            public void Tick(double seconds)
            {
                for (int i = (int)Math.Round(seconds / Dt); i > 0; i--)
                    Picture(Dt);
            }

            /// One picture of `dt` s; put on by `metres` in it.
            public void Picture(double dt, double metres = 0.0)
            {
                Yaw += Turn * dt;
                X += VX * dt;
                Z += VZ * dt + metres;
                // (a slower run has slower strides: CharacterGait.GaitScale)
                Phase = (Phase + dt / 0.6 * Math.Max(Stride / 4.6, 0.5)) % 1.0;
                FootInClip l = InClip(0), r = InClip(1);
                F.Move(l, r, X, Z, Math.Sqrt(VX * VX + VZ * VZ), Turn, OnFloor, dt, Low);
                Both += F.Steps(0) && F.Steps(1) ? 1 : 0;
                for (int s = 0; s < 2; s++)
                {
                    FootInClip c = s == 0 ? l : r;
                    double x = c.X + F.OffX(s), z = c.Z + F.OffZ(s);
                    double d = Math.Sqrt((x - DrawnX[s]) * (x - DrawnX[s]) + (z - DrawnZ[s]) * (z - DrawnZ[s]));
                    if (F.Stands(s) && Stood[s])
                    {
                        Slid += d;
                        Behind = Math.Max(Behind, Math.Sqrt(F.OffX(s) * F.OffX(s) + F.OffZ(s) * F.OffZ(s)));
                    }
                    if (started)
                        MostStep = Math.Max(MostStep, d);
                    Stood[s] = F.Stands(s);
                    DrawnX[s] = x;
                    DrawnZ[s] = z;
                    DrawnYaw[s] = c.Yaw + F.OffYaw(s);
                }
                started = true;
            }

            bool started;
        }

        [Test]
        public void TurningOnTheSpotHeStepsRoundOneFootAfterTheOther()
        {
            foreach (double turn in new[] { 180.0, -180.0 })
            {
                var b = new Body();
                b.Tick(0.5);
                Assert.That(b.F.Stands(0) && b.F.Stands(1), Is.True);
                b.Turn = turn * Degree;
                b.Tick(0.5);
                b.Turn = 0.0;
                Assert.That(b.Slid, Is.LessThan(0.002), "a foot that stands does not slide under him");
                b.Tick(1.5);
                Assert.That(b.Slid, Is.LessThan(0.002));
                Assert.That(b.Both, Is.LessThanOrEqualTo(3), "one foot after the other (pictures with both in a step, half a turn in half a second)");
                Assert.That(b.MostStep, Is.LessThan(0.06), "no foot jumps (m from one picture to the next)");
                for (int s = 0; s < 2; s++)
                {
                    Assert.That(Math.Sqrt(b.F.OffX(s) * b.F.OffX(s) + b.F.OffZ(s) * b.F.OffZ(s)), Is.LessThan(0.036), "both feet right again");
                    Assert.That(Math.Abs(b.F.OffYaw(s)), Is.LessThan(0.121));
                    Assert.That(b.F.Lift(s), Is.EqualTo(0.0));
                }
            }
        }

        [Test]
        public void ALittleTurnMovesNoFootUntilHeRests()
        {
            var b = new Body();
            b.Tick(0.3);
            double x = b.DrawnX[0], z = b.DrawnZ[0], yaw = b.DrawnYaw[0];
            b.Turn = 40.0 * Degree;
            b.Tick(0.5);
            b.Turn = -40.0 * Degree;
            b.Tick(0.5);
            Assert.That(b.DrawnX[0], Is.EqualTo(x).Within(1e-9));
            Assert.That(b.DrawnZ[0], Is.EqualTo(z).Within(1e-9));
            Assert.That(b.DrawnYaw[0], Is.EqualTo(yaw).Within(1e-9));
            // 20 degrees and staying there: after a rest he puts them right
            b.Turn = 40.0 * Degree;
            b.Tick(0.5);
            b.Turn = 0.0;
            b.Tick(FeetOnFloor.SETTLE - 0.1);
            Assert.That(b.DrawnYaw[0], Is.EqualTo(yaw).Within(1e-9));
            b.Tick(1.0);
            Assert.That(b.DrawnYaw[0], Is.EqualTo(b.Yaw).Within(0.121));
        }

        [Test]
        public void ASteadyRunIsTheClipsOwn()
        {
            var b = new Body { VZ = 4.6, Stride = 4.6 };
            b.Tick(3.0);
            for (int i = 0; i < 60; i++)
            {
                b.Tick(Dt);
                for (int s = 0; s < 2; s++)
                    Assert.That(Math.Abs(b.F.OffX(s)) + Math.Abs(b.F.OffZ(s)), Is.LessThan(0.07), "(its touchdown is a picture early)");
            }
            Assert.That(b.Slid, Is.LessThan(0.01));
        }

        [Test]
        public void ChangingSidesTheFootOnTheFloorHoldsAndTheNextOneGoesTheNewWay()
        {
            var b = new Body { VX = -4.6, Stride = 4.6 };
            b.Tick(1.03);
            b.Slid = 0.0;
            b.MostStep = 0.0;
            // from left to right in a quarter of a second
            for (int i = 0; i < 15; i++)
            {
                b.VX += 9.2 / 15.0;
                b.Stride = Math.Abs(b.VX);
                b.Tick(Dt);
            }
            b.Tick(0.5);
            Assert.That(b.Slid, Is.LessThan(0.13), "m both feet slid together while they stood (0.8 m without the hold)");
            Assert.That(b.MostStep, Is.LessThan(0.32), "no foot jumps");
            b.Tick(1.0);
            for (int s = 0; s < 2; s++)
                Assert.That(Math.Abs(b.F.OffX(s)) + Math.Abs(b.F.OffZ(s)), Is.LessThan(0.07), "the clip's own again");
        }

        [Test]
        public void LowInACrouchAFootLeftBehindIsPickedUpSooner()
        {
            foreach (double low in new[] { 0.0, 1.0 })
            {
                double behind = 0.0, far = 0.0;
                for (int i = 0; i < 16; i++)
                {
                    var b = new Body { VX = -2.35, Stride = 2.35, Low = low };
                    b.Tick(1.0 + i * 0.6 / 16.0);
                    b.MostStep = b.Behind = 0.0;
                    for (int k = 14; k >= 0; k--)                    // (he goes round to the other way without a stop)
                    {
                        b.VX = 2.35 * Math.Cos(Math.PI * k / 15.0);
                        b.VZ = 2.35 * Math.Sin(Math.PI * k / 15.0);
                        b.Tick(Dt);
                    }
                    b.Tick(1.0);
                    behind = Math.Max(behind, b.Behind);
                    far = Math.Max(far, b.MostStep);
                }
                double most = low > 0.0 ? FeetOnFloor.FAR_LOW : FeetOnFloor.FAR_RUN;
                Assert.That(behind, Is.InRange(most * 0.8, most + 0.001), $"low {low}: m a standing foot was behind");
                Assert.That(far, Is.LessThan(0.36), $"low {low}: no foot jumps");
            }
        }

        [Test]
        public void WhereverHisStrideIsWhenHeTurnsBackNoFootIsDraggedAlongTheFloor()
        {
            double most = 0.0, all = 0.0, far = 0.0;
            for (int i = 0; i < 16; i++)
            {
                var b = new Body { VX = -4.6, Stride = 4.6 };
                b.Tick(1.0 + i * 0.6 / 16.0);
                b.Slid = 0.0;
                b.MostStep = 0.0;
                for (int k = 0; k < 15; k++)
                {
                    b.VX += 9.2 / 15.0;
                    b.Stride = Math.Abs(b.VX);
                    b.Tick(Dt);
                }
                b.Tick(0.5);
                all += b.Slid / 16.0;
                most = Math.Max(most, b.Slid);
                far = Math.Max(far, b.MostStep);
                b.Tick(1.0);
                for (int s = 0; s < 2; s++)
                    Assert.That(Math.Abs(b.F.OffX(s)) + Math.Abs(b.F.OffZ(s)), Is.LessThan(0.07), $"stride {i} of 16: the clip's own again");
            }
            Assert.That(most, Is.LessThan(0.15), $"m both feet slid together while they stood, in the worst part of the stride (mean {all:F3})");
            Assert.That(far, Is.LessThan(0.36), "no foot jumps (m from one picture to the next; at a run the clip's own goes 0.25)");
        }

        [Test]
        public void RunningOffInTheMiddleOfAStepTheFootComesDownSoftly()
        {
            var b = new Body();
            b.Tick(0.3);
            b.Turn = 300.0 * Degree;
            for (int i = 0; i < 60 && !(b.F.Lift(0) > 0.04 || b.F.Lift(1) > 0.04); i++)
                b.Tick(Dt);
            int side = b.F.Lift(0) > 0.04 ? 0 : 1;
            Assert.That(b.F.Lift(side), Is.GreaterThan(0.04), "in the middle of a step");
            b.Turn = 0.0;
            b.VZ = 3.0;
            b.Stride = 3.0;
            double was = b.F.Lift(side);
            for (int i = 0; i < 30; i++)
            {
                b.Tick(Dt);
                // (no faster than the quick step of a run comes down)
                Assert.That(was - b.F.Lift(side), Is.LessThan(0.025), "the foot's height from one picture to the next (m)");
                was = b.F.Lift(side);
            }
            Assert.That(was, Is.EqualTo(0.0).Within(1e-3));
        }

        [Test]
        public void InTheAirTheFeetAreTheClipsAndSomewhereElseNothingIsLeft()
        {
            var b = new Body();
            b.Tick(0.3);
            b.Turn = 60.0 * Degree;
            b.Tick(0.5);
            b.Turn = 0.0;
            Assert.That(Math.Abs(b.F.OffYaw(0)), Is.GreaterThan(0.3));
            b.OnFloor = false;
            b.Tick(0.4);
            Assert.That(Math.Abs(b.F.OffYaw(0)) + Math.Abs(b.F.OffX(0)), Is.LessThan(0.01));
            Assert.That(b.F.Stands(0), Is.False);
            b.OnFloor = true;
            b.Turn = 60.0 * Degree;
            b.Tick(0.5);
            b.Turn = 0.0;
            b.X += 20.0;                // put on another place (a round's start)
            b.Tick(Dt);
            Assert.That(b.F.OffX(0), Is.EqualTo(0.0));
            Assert.That(b.F.OffYaw(0), Is.EqualTo(0.0));
            b.F.Let();
            Assert.That(b.F.Still, Is.True);
        }

        [Test]
        public void JumpingOffOrLyingDownInTheMiddleOfAStepTheFootGoesOnFromWhereItIs()
        {
            double most = 0.0, far = 0.0;
            for (int phase = 0; phase < 18; phase++)
                for (int late = 0; late < 8; late++)
                {
                    // (he turns back at a run: he picks up the foot he stands on, half a stride off the clip's)
                    var b = new Body { VX = 4.6, Stride = 4.6 };
                    b.Tick(0.6 + phase / 30.0);
                    b.VX = -4.6;
                    for (int i = 0; i < 30 && !b.F.Steps(0) && !b.F.Steps(1); i++)
                        b.Tick(Dt);
                    int side = b.F.Steps(0) ? 0 : 1;
                    b.Tick(late * Dt);
                    if (!b.F.Steps(side))
                        continue;                       // (both were in the air as he turned, or it is down again)
                    double was = b.F.OffX(side), lift = b.F.Lift(side);
                    far = Math.Max(far, Math.Abs(was));
                    b.OnFloor = false;
                    b.Tick(Dt);
                    if (Math.Abs(was) > 0.1)
                        most = Math.Max(most, Math.Abs(b.F.OffX(side) - was) / Math.Abs(was));
                    Assert.That(Math.Abs(b.F.Lift(side) - lift), Is.LessThan(0.03), "the foot's height from one picture to the next (m)");
                }
            Assert.That(far, Is.GreaterThan(0.3), "how far off a foot was (m)");
            Assert.That(most, Is.LessThan(0.25), "the share of its way back it went in one picture");
        }

        // where another phone's man is shown can go on in one picture (his room's word came late): he is put there with his
        // feet, no leg is left behind; what he can run himself, however slow the phone draws, is a run
        [TestCase(4.6, 0.7, 60.0)]
        [TestCase(4.6, -0.5, 60.0)]
        [TestCase(0.0, 0.5, 60.0)]
        [TestCase(4.6, 0.9, 20.0)]
        public void PutOnInOnePictureHisFeetGoWithHim(double speed, double metres, double pictures)
        {
            for (int phase = 0; phase < 24; phase++)
            {
                var b = new Body { VZ = speed, Stride = speed, Turn = speed > 0.0 ? 0.0 : 90.0 * Degree };
                b.Tick(0.5 + phase / 40.0);
                b.Turn = 0.0;
                double dt = 1.0 / pictures;
                var was = new double[4];
                for (int i = 0; i < 6; i++)
                {
                    b.Picture(dt, i == 3 ? metres : 0.0);
                    for (int s = 0; s < 2; s++)
                    {
                        double x = b.DrawnX[s] - b.X, z = b.DrawnZ[s] - b.Z;
                        if (i >= 3)
                            Assert.That(Math.Sqrt((x - was[2 * s]) * (x - was[2 * s]) + (z - was[2 * s + 1]) * (z - was[2 * s + 1])),
                                Is.LessThan(speed > 0.0 ? 0.26 * 60.0 / pictures : 0.05), "a foot under him from one picture to the next (m)");
                        was[2 * s] = x;
                        was[2 * s + 1] = z;
                    }
                }
            }
        }

        [Test]
        public void HoldingTheFeetAllocatesNothing()
        {
            var b = new Body { Turn = 4.0 };
            b.Tick(0.1);
            var c = new FootInClip { X = 0.1, Z = 0.2, Yaw = 0.3 };
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 200; i++)
                b.F.Move(c, c, 0.0, 0.0, 0.0, 3.0, true, Dt);
            Assert.That(GC.GetAllocatedBytesForCurrentThread() - before, Is.EqualTo(0L));
        }
    }
}
