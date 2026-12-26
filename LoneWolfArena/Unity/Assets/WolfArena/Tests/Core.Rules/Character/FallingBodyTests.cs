// The fall of a fighter who is out (FallingBody, FallingGun; not in the Godot game: Tools/ported_from/body.txt), from five
// poses of the real body (its joints as the game draws them), hit from every side, standing and at a run: four ways to go
// down, never a bone that gets longer, never a joint in the floor or in a wall, never a knee that bends the wrong way, down
// within a second, and no two falls alike.
using System;
using System.Collections.Generic;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Core.Rules.Character;
using B = WolfArena.Core.Rules.Character.FallingBody;

namespace WolfArena.Core.Rules.Tests
{
    public sealed class FallingBodyTests
    {
        const double Dt = 1.0 / 60.0;

        // x, y, z of the 18 joints
        static readonly float[] Stand =
        {
            -0.109f, 0.936f, 0.021f, 0.106f, 0.936f, -0.033f, -0.006f, 1.030f, -0.023f, -0.002f, 1.155f, -0.008f, -0.140f, 1.379f, 0.215f, 0.240f, 1.394f, -0.034f,
            0.038f, 1.495f, 0.078f, 0.056f, 1.690f, 0.117f, -0.261f, 1.146f, 0.202f, 0.287f, 1.145f, 0.036f, -0.105f, 1.024f, 0.388f, 0.118f, 1.195f, 0.243f,
            -0.156f, 0.516f, 0.168f, 0.195f, 0.504f, 0.044f, -0.202f, 0.073f, 0.088f, 0.124f, 0.073f, -0.072f, -0.179f, 0.008f, 0.216f, 0.196f, 0.008f, 0.036f,
        };
        static readonly float[] Run =
        {
            -0.092f, 0.952f, -0.073f, 0.130f, 0.959f, -0.062f, 0.017f, 1.051f, -0.077f, 0.012f, 1.173f, -0.049f, -0.185f, 1.358f, 0.167f, 0.241f, 1.416f, 0.020f,
            0.014f, 1.497f, 0.094f, 0.021f, 1.686f, 0.142f, -0.278f, 1.115f, 0.201f, 0.290f, 1.166f, 0.081f, -0.128f, 1.064f, 0.422f, 0.117f, 1.211f, 0.287f,
            -0.128f, 0.514f, 0.011f, 0.139f, 0.635f, 0.246f, -0.084f, 0.398f, -0.424f, 0.124f, 0.190f, 0.168f, -0.082f, 0.271f, -0.352f, 0.119f, 0.139f, 0.304f,
        };
        static readonly float[] Crouch =
        {
            -0.109f, 0.522f, -0.028f, 0.104f, 0.522f, -0.089f, -0.004f, 0.617f, -0.063f, 0.006f, 0.739f, -0.031f, -0.133f, 0.949f, 0.205f, 0.247f, 0.980f, -0.041f,
            0.045f, 1.074f, 0.076f, 0.058f, 1.268f, 0.101f, -0.242f, 0.714f, 0.249f, 0.280f, 0.749f, 0.080f, -0.114f, 0.776f, 0.482f, 0.118f, 0.843f, 0.278f,
            -0.110f, 0.481f, 0.418f, 0.307f, 0.229f, 0.182f, -0.168f, 0.073f, 0.231f, 0.114f, 0.140f, -0.216f, -0.149f, 0.008f, 0.360f, 0.141f, 0.008f, -0.160f,
        };
        static readonly float[] Prone =
        {
            -0.109f, 0.172f, -0.236f, 0.105f, 0.172f, -0.297f, 0.023f, 0.203f, -0.180f, 0.055f, 0.235f, -0.064f, -0.064f, 0.224f, 0.301f, 0.346f, 0.260f, 0.123f,
            0.148f, 0.329f, 0.264f, 0.179f, 0.472f, 0.378f, 0.041f, 0.233f, 0.542f, 0.521f, 0.179f, 0.300f, 0.217f, 0.287f, 0.742f, 0.310f, 0.249f, 0.457f,
            -0.163f, 0.072f, -0.669f, 0.161f, 0.072f, -0.730f, -0.200f, 0.155f, -1.111f, 0.200f, 0.155f, -1.172f, -0.202f, 0.010f, -1.119f, 0.202f, 0.010f, -1.180f,
        };
        static readonly float[] Air =
        {
            -0.107f, 0.992f, 0.026f, 0.112f, 0.992f, -0.013f, -0.000f, 1.086f, -0.009f, 0.002f, 1.211f, 0.005f, -0.141f, 1.438f, 0.222f, 0.238f, 1.455f, -0.027f,
            0.034f, 1.555f, 0.082f, 0.049f, 1.750f, 0.117f, -0.279f, 1.220f, 0.173f, 0.261f, 1.219f, 0.086f, -0.174f, 1.232f, 0.424f, 0.092f, 1.317f, 0.275f,
            -0.124f, 0.710f, 0.372f, 0.221f, 0.603f, 0.180f, -0.125f, 0.362f, 0.084f, 0.105f, 0.325f, -0.157f, -0.116f, 0.254f, 0.180f, 0.124f, 0.201f, -0.083f,
        };

        static readonly (string Name, float[] At, GVec3 Run)[] Poses =
        {
            ("standing", Stand, GVec3.ZERO), ("running", Run, new GVec3(0f, 0f, 4.6f)), ("running back", Stand, new GVec3(0f, 0f, -4.6f)),
            ("running right", Stand, new GVec3(4.6f, 0f, 0f)), ("crouched", Crouch, GVec3.ZERO), ("lying", Prone, GVec3.ZERO), ("in the air", Air, new GVec3(0f, 0f, 3f)),
        };

        static readonly (string Name, GVec3 Way)[] Shots =
        {
            ("from the front", new GVec3(0f, 0f, -1f)), ("from behind", new GVec3(0f, 0f, 1f)), ("from his right", new GVec3(-1f, 0f, 0f)),
            ("from his left", new GVec3(1f, 0f, 0f)), ("from the front left", new GVec3(0.7071f, 0f, -0.7071f)), ("from nowhere", GVec3.ZERO),
        };

        static readonly int[,] Bones =
        {
            { B.HipL, B.HipR }, { B.Waist, B.Chest }, { B.Chest, B.Neck }, { B.Neck, B.Head }, { B.ShoulderL, B.ShoulderR }, { B.ShoulderL, B.ElbowL },
            { B.ShoulderR, B.ElbowR }, { B.ElbowL, B.HandL }, { B.ElbowR, B.HandR }, { B.HipL, B.KneeL }, { B.HipR, B.KneeR }, { B.KneeL, B.AnkleL }, { B.KneeR, B.AnkleR },
        };

        static B Fallen(float[] pose, GVec3 shot, GVec3 run, double chance, Action<B> about = null)
        {
            var b = new B();
            for (int i = 0; i < B.Points; i++)
                b.At[i] = new GVec3(pose[i * 3], pose[i * 3 + 1], pose[i * 3 + 2]);
            b.Clear(shot, run);
            about?.Invoke(b);
            b.Start(shot, run, chance);
            return b;
        }

        static float Bone(B b, int i) => b.At[Bones[i, 0]].DistanceTo(b.At[Bones[i, 1]]);

        static GVec3 Middle(B b) => (b.At[B.HipL] + b.At[B.HipR] + b.At[B.Chest]) * (1f / 3f);

        // how far an ankle stands behind the line of its thigh (m; below 0: the knee bends the wrong way)
        static float Knee(B b, int side)
        {
            GVec3 thigh = b.At[B.KneeL + side] - b.At[B.HipL + side], right = (b.At[B.HipR] - b.At[B.HipL]).Normalized();
            GVec3 front = thigh.Cross(right);
            return front.Length() < 0.35f * thigh.Length() ? 0f : (b.At[B.KneeL + side] - b.At[B.AnkleL + side]).Dot(front.Normalized());
        }

        [Test]
        public void HoweverHeStandsAndWhereverTheShotComesFromHeFallsLikeABody()
        {
            var downs = new List<double>();
            foreach ((string pose, float[] at, GVec3 run) in Poses)
                foreach ((string from, GVec3 shot) in Shots)
                    for (int n = 0; n < 8; n++)
                    {
                        string say = $"{pose}, shot {from}, chance {n}/8";
                        float floor = at == Air ? -0.9f : 0f;
                        B b = Fallen(at, shot, run, n / 8.0 + 0.03, w => { for (int c = 0; c < B.Cells * B.Cells; c++) w.SetFloor(c, floor); });
                        var length = new float[Bones.GetLength(0)];
                        for (int i = 0; i < length.Length; i++)
                            length[i] = Bone(b, i);
                        var was = new GVec3[B.Points];
                        double downAt = -1.0;
                        double[] wrong = new double[2], strained = new double[length.Length];
                        while (!b.Still)
                        {
                            Array.Copy(b.At, was, B.Points);
                            b.Step(Dt);
                            float highest = 0f;
                            for (int i = 0; i < B.Points; i++)
                            {
                                // (Fail: a text for each of a million checks would take longer than the falls; he is down in a third
                                // of a second: his head goes up to 26 cm in a picture)
                                if (!b.At[i].IsFinite() || b.At[i].DistanceTo(was[i]) > 0.27f)
                                    Assert.Fail($"{say}: joint {i} at {b.Time:0.00} s: {b.At[i].DistanceTo(was[i]):0.000} m in one picture");
                                if (b.At[i].y - floor < -0.002f)
                                    Assert.Fail($"{say}: joint {i} at {b.Time:0.00} s: {b.At[i].y - floor:0.000} m over the floor");
                                // (on his side one shoulder lies over the other)
                                highest = Math.Max(highest, i <= B.Head && i != B.ShoulderL && i != B.ShoulderR ? b.At[i].y - floor : 0f);
                            }
                            // (as he strikes the floor a limb is short or long for a picture or two: the model draws the bones' ways, not
                            // their lengths, so nothing of him stretches; CharacterModel.Fall.cs)
                            for (int i = 0; i < length.Length; i++)
                            {
                                float off = Math.Abs(Bone(b, i) / length[i] - 1f);
                                strained[i] = off > 0.12f ? strained[i] + Dt : 0.0;
                                if (off > 0.35f || strained[i] > 0.11)
                                    Assert.Fail($"{say}: bone {i} at {b.Time:0.00} s: its length off by {off:P0}, wrong for {strained[i]:0.00} s");
                            }
                            // (a knee that gives way in the turn is right again at once)
                            for (int side = 0; side < 2; side++)
                            {
                                wrong[side] = Knee(b, side) < -0.15f ? wrong[side] + Dt : 0.0;
                                if (wrong[side] > 0.30)
                                    Assert.Fail($"{say}: knee {side} at {b.Time:0.00} s bends the wrong way for {wrong[side]:0.00} s");
                            }
                            if (highest < 0.42f && downAt < 0.0)
                                downAt = b.Time;
                            else if (highest > 0.50f)
                                downAt = -1.0;
                        }
                        for (int side = 0; side < 2; side++)
                            Assert.Greater(Knee(b, side), -0.15f, $"{say}: knee {side} as he lies");
                        double over = at == Air ? 0.4 : 0.0;    // (he has to come down first)
                        Assert.That(downAt, Is.InRange(0.0, 0.62 + over), $"{say}: the trunk and the head on the floor after s");
                        downs.Add(downAt - over);
                        Assert.LessOrEqual(b.Time, B.LONGEST + 0.02, say);
                        for (int i = 0; i < length.Length; i++)
                            Assert.AreEqual(1f, Bone(b, i) / length[i], 0.06f, $"{say}: bone {i} as he lies, its length");
                        Assert.Less(b.At[B.HipL].y - floor, 0.36f, $"{say}: the hips as he lies");
                        // he lies long, not in a heap
                        Assert.Greater(b.At[B.Head].DistanceTo((b.At[B.HipL] + b.At[B.HipR]) * 0.5f), 0.5f, $"{say}: head to hips");
                    }
            downs.Sort();
            Assert.That(downs[downs.Count / 2], Is.InRange(0.2, 0.36), "half of them are down after s");
            Assert.Less(downs[downs.Count * 9 / 10], 0.45, "nine of ten");
        }

        [TestCase(0f, -1f, FallWay.Back)]
        [TestCase(0f, 1f, FallWay.Forward)]
        [TestCase(1f, 0f, FallWay.Side)]
        [TestCase(-1f, 0f, FallWay.Side)]
        public void HeGoesTheWayTheShotFlies(float x, float z, FallWay way)
        {
            var shot = new GVec3(x, 0f, z);
            for (int n = 0; n < 6; n++)
            {
                double chance = 0.36 + n * 0.1;                 // (one in three of those hit from the front goes down on his knees)
                B b = Fallen(Stand, shot, GVec3.ZERO, chance);
                Assert.AreEqual(way, b.Way);
                GVec3 at = Middle(b);
                while (!b.Still)
                    b.Step(Dt);
                Assert.Greater((Middle(b) - at).Dot(shot), 0.30f, $"chance {chance:0.00}: m he went with it");
                Assert.Greater((b.At[B.Head] - (b.At[B.AnkleL] + b.At[B.AnkleR]) * 0.5f).Dot(shot), 0.55f, $"chance {chance:0.00}: his head beyond his feet");
            }
        }

        [Test]
        public void WhoStandsAndIsHitFromTheFrontMayGoDownOnHisKneesAndSoDoesOneNobodyShot()
        {
            Assert.AreEqual(FallWay.Knees, B.WayOf(new GVec3(0f, 0f, -1f), GVec3.ZERO, 0.2));
            Assert.AreEqual(FallWay.Back, B.WayOf(new GVec3(0f, 0f, -1f), GVec3.ZERO, 0.4));
            Assert.AreEqual(FallWay.Knees, B.WayOf(GVec3.ZERO, GVec3.ZERO, 0.9));
            Assert.AreEqual(FallWay.Forward, B.WayOf(GVec3.ZERO, new GVec3(0f, 0f, 4.6f), 0.9), "his run carries him on");
            B b = Fallen(Stand, GVec3.ZERO, GVec3.ZERO, 0.6);
            float knees = 1f;
            while (!b.Still)
            {
                b.Step(Dt);
                if (b.At[B.KneeL].y < 0.09f && b.At[B.KneeR].y < 0.09f && knees == 1f)
                    knees = b.At[B.Chest].y - Math.Max(b.At[B.HipL].y, b.At[B.HipR].y);
            }
            Assert.That(knees, Is.InRange(0.10f, 0.5f), "on both knees with the trunk still over the hips (m)");
        }

        [Test]
        public void AtAWallHeSlidesDownBeforeItAndNoLimbGoesIntoItOrGetsLong()
        {
            for (int side = 0; side < 4; side++)
                for (int n = 0; n < 8; n++)
                {
                    double a = side * Math.PI / 2.0;
                    var into = new GVec3((float)Math.Sin(a), 0f, (float)Math.Cos(a));
                    B b = Fallen(Stand, into, GVec3.ZERO, n / 8.0 + 0.03, w =>
                    {
                        // (as the rays find it that look about him: straight ahead and half to both sides)
                        for (int k = -1; k <= 1; k++)
                            w.AddWall(into * 0.5f + new GVec3(into.z, 0f, -into.x) * (0.5f * k), into * -1f, 9f);
                    });
                    Assert.AreEqual(FallWay.Knees, b.Way);
                    float arm = b.At[B.ShoulderR].DistanceTo(b.At[B.ElbowR]);
                    while (!b.Still)
                    {
                        b.Step(Dt);
                        for (int i = 0; i < B.Points; i++)
                            if (b.Time > 0.1 && b.At[i].Dot(into) >= 0.5f)
                                Assert.Fail($"side {side}, chance {n}/8: joint {i} at {b.Time:0.00} s is {b.At[i].Dot(into):0.000} m ahead, the wall at 0.5 m");
                        Assert.AreEqual(arm, b.At[B.ShoulderR].DistanceTo(b.At[B.ElbowR]), arm * 0.09f);
                    }
                }
        }

        [Test]
        public void HeFallsOffACrateOntoTheFloorBesideItAndLiesOnASlope()
        {
            // a crate's edge 0.3 m behind him, the floor 1 m lower there
            B b = Fallen(Stand, new GVec3(0f, 0f, -1f), GVec3.ZERO, 0.5, w =>
            {
                for (int c = 0; c < B.Cells * B.Cells; c++)
                    w.SetFloor(c, w.CellAt(c).z < -0.3f ? -1f : 0f);
            });
            while (!b.Still)
                b.Step(Dt);
            for (int i = 0; i < B.Points; i++)
                Assert.Greater(b.At[i].y, b.FloorAt(b.At[i].x, b.At[i].z) - 0.01f, $"joint {i}");
            Assert.Less(b.At[B.Head].y, 0.2f);

            // a slope of one in four, up ahead of him
            b = Fallen(Stand, new GVec3(0f, 0f, 1f), GVec3.ZERO, 0.5, w =>
            {
                for (int c = 0; c < B.Cells * B.Cells; c++)
                    w.SetFloor(c, w.CellAt(c).z * 0.25f);
            });
            while (!b.Still)
                b.Step(Dt);
            Assert.That(b.At[B.Head].y - b.At[B.Head].z * 0.25f, Is.InRange(0.05f, 0.35f), "his head on the slope");
            Assert.Greater(b.At[B.Head].y, 0.25f);
        }

        [Test]
        public void NoTwoFallsAreAlikeAndTheSameOneIsTheSame()
        {
            for (int s = 0; s < 4; s++)
            {
                B a = Fallen(Stand, Shots[s].Way, GVec3.ZERO, 0.45), b = Fallen(Stand, Shots[s].Way, GVec3.ZERO, 0.85), c = Fallen(Stand, Shots[s].Way, GVec3.ZERO, 0.45);
                while (!a.Still || !b.Still || !c.Still)
                {
                    a.Step(Dt);
                    b.Step(Dt);
                    c.Step(Dt);
                }
                float most = 0f;
                for (int i = 0; i < B.Points; i++)
                {
                    most = Math.Max(most, a.At[i].DistanceTo(b.At[i]));
                    Assert.AreEqual(0f, a.At[i].DistanceTo(c.At[i]), 1e-6f);
                }
                Assert.Greater(most, 0.25f, Shots[s].Name);
            }
        }

        [Test]
        public void TheGunStaysInHisHandAtFirstThenLiesFlatBesideHim()
        {
            foreach ((string from, GVec3 shot) in Shots)
            {
                B b = Fallen(Stand, shot, GVec3.ZERO, 0.5);
                var g = new FallingGun();
                g.At[FallingGun.Muzzle] = new GVec3(0.05f, 1.15f, 0.75f);
                g.At[FallingGun.Butt] = new GVec3(0.2f, 1.35f, 0.05f);
                g.At[FallingGun.Grip] = b.At[B.HandR];
                g.Start(GVec3.ZERO);
                float muzzle = g.At[0].DistanceTo(g.At[1]);
                for (int i = 0; i < 150; i++)
                {
                    GVec3 was = g.At[FallingGun.Grip];
                    b.Step(Dt);
                    g.Step(Dt, b.At[B.HandR], new GVec3(0.7f, 0.2f, 0.1f), b);
                    if ((i + 1) * Dt < FallingGun.HELD)
                        Assert.Less(g.At[FallingGun.Grip].DistanceTo(b.At[B.HandR]), 0.05f, $"{from}: picture {i}: in his hand");
                    Assert.Less(g.At[FallingGun.Grip].DistanceTo(was), 0.22f, $"{from}: picture {i}: m in one picture");
                    for (int k = 0; k < 3; k++)
                        Assert.Greater(g.At[k].y, 0.0f, $"{from}: picture {i}: over the floor");
                    Assert.AreEqual(1f, g.At[0].DistanceTo(g.At[1]) / muzzle, 0.05f);
                }
                Assert.IsTrue(g.Still, from);
                for (int k = 0; k < 3; k++)
                    Assert.Less(g.At[k].y, 0.05f, $"{from}: it lies flat");
            }
        }

        [Test]
        public void NothingIsAllocatedOnceItIsMade()
        {
            B b = Fallen(Stand, Shots[0].Way, GVec3.ZERO, 0.5);
            var g = new FallingGun();
            g.At[0] = new GVec3(0f, 1f, 0.7f);
            g.At[1] = new GVec3(0f, 1.2f, 0f);
            g.At[2] = new GVec3(0f, 1f, 0.2f);
            g.Start(GVec3.ZERO);
            b.Step(Dt);
            g.Step(Dt, b.At[B.HandR], GVec3.ZERO, b);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 90; i++)
            {
                b.Step(Dt);
                g.Step(Dt, b.At[B.HandR], GVec3.ZERO, b);
            }
            b.Clear(Shots[1].Way, GVec3.ZERO);
            b.Start(Shots[1].Way, GVec3.ZERO, 0.3);
            long made = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.AreEqual(0L, made);
        }
    }
}
