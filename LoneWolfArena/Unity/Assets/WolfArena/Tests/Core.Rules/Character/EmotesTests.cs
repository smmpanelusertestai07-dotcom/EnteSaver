// The twelve emotes, without Unity: the file of their keys is whole and is what the table says; on the characters' skeleton the
// feet that stand on the floor stay where they stand, none goes under it, and the hands stay out of the trunk and the head; a
// dance ends where it begins; and how one comes into a body and goes out of it (EmotePlay).
using System;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using NUnit.Framework;
using WolfArena.Core.Rules.Character;

namespace WolfArena.Core.Rules.Tests
{
    public sealed class EmotesTests
    {
        const double Dt = 1.0 / 60.0;

        static EmoteMoves moves;
        static readonly float[] turns = new float[53 * 4];
        static readonly double[] at = new double[53 * 3], turned = new double[53 * 4];

        static string FileOfKeys([CallerFilePath] string here = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here),
            "..", "..", "..", "Resources", "Art", "character", "emotes.bytes"));

        static EmoteMoves Moves => moves ??= EmoteMoves.Read(File.ReadAllBytes(FileOfKeys()));

        static int Bone(string name) => Array.IndexOf(Moves.Bones, name);

        // the whole skeleton `t` s into emote `e`: each bone's place (m; y up, his front +z, his left -x) in `at`
        static void Stand(int e, double t)
        {
            Moves.Sample(e, t, turns, out float x, out float y, out float z);
            for (int b = 0; b < 53; b++)
            {
                double lx = Moves.Rest[b * 3], ly = Moves.Rest[b * 3 + 1], lz = Moves.Rest[b * 3 + 2];
                if (b == Moves.Hips)
                {
                    lx = x;
                    ly = y;
                    lz = z;
                }
                double qx = turns[b * 4], qy = turns[b * 4 + 1], qz = turns[b * 4 + 2], qw = turns[b * 4 + 3];
                int p = Moves.Parents[b];
                if (p < 0)
                {
                    Put(b, lx, ly, lz, qx, qy, qz, qw);
                    continue;
                }
                double px = turned[p * 4], py = turned[p * 4 + 1], pz = turned[p * 4 + 2], pw = turned[p * 4 + 3];
                double tx = 2.0 * (py * lz - pz * ly), ty = 2.0 * (pz * lx - px * lz), tz = 2.0 * (px * ly - py * lx);
                Put(b, at[p * 3] + lx + pw * tx + py * tz - pz * ty, at[p * 3 + 1] + ly + pw * ty + pz * tx - px * tz,
                    at[p * 3 + 2] + lz + pw * tz + px * ty - py * tx,
                    pw * qx + px * qw + py * qz - pz * qy, pw * qy - px * qz + py * qw + pz * qx,
                    pw * qz + px * qy - py * qx + pz * qw, pw * qw - px * qx - py * qy - pz * qz);
            }
        }

        static void Put(int b, double x, double y, double z, double qx, double qy, double qz, double qw)
        {
            at[b * 3] = x;
            at[b * 3 + 1] = y;
            at[b * 3 + 2] = z;
            turned[b * 4] = qx;
            turned[b * 4 + 1] = qy;
            turned[b * 4 + 2] = qz;
            turned[b * 4 + 3] = qw;
        }

        // how far point `p` is from the line between the places of two bones
        static double FromLine(int p, int a, int b)
        {
            double ux = at[b * 3] - at[a * 3], uy = at[b * 3 + 1] - at[a * 3 + 1], uz = at[b * 3 + 2] - at[a * 3 + 2];
            double vx = at[p * 3] - at[a * 3], vy = at[p * 3 + 1] - at[a * 3 + 1], vz = at[p * 3 + 2] - at[a * 3 + 2];
            double k = Math.Min(Math.Max((ux * vx + uy * vy + uz * vz) / (ux * ux + uy * uy + uz * uz), 0.0), 1.0);
            vx -= ux * k;
            vy -= uy * k;
            vz -= uz * k;
            return Math.Sqrt(vx * vx + vy * vy + vz * vz);
        }

        [Test]
        public void TheFileHoldsAllOfThemAsTheTableHasThem()
        {
            Assert.That(Moves, Is.Not.Null, "emotes.bytes reads");
            Assert.That(Moves.Bones.Length, Is.EqualTo(53), "the characters' skeleton");
            Assert.That(Moves.Count, Is.EqualTo(Emotes.Count));
            for (int e = 0; e < Emotes.Count; e++)
            {
                Assert.That(Moves.Name(e), Is.EqualTo("emote_" + Emotes.Id(e)));
                Assert.That(Moves.Seconds(e), Is.EqualTo(Emotes.Seconds(e)).Within(1e-9), Emotes.Id(e));
                Assert.That(Emotes.Seconds(e), Is.InRange(1.6, 6.0), Emotes.Id(e));
                Assert.That(Emotes.Of(Emotes.Id(e)), Is.EqualTo(e));
                Assert.That(Emotes.Name(e), Is.EqualTo(Emotes.Name(e).ToUpperInvariant()));
                Assert.That(Emotes.Name(e).Length, Is.InRange(3, 10), "it fits its field on the wheel");
            }
            Assert.That(new FileInfo(FileOfKeys()).Length, Is.LessThan(Emotes.Count * 37500), "one weighs less than a shot's sound");
        }

        [TestCase("")]
        [TestCase(null)]
        [TestCase("Wave")]
        [TestCase("moonwalk")]
        public void AnUnknownIdIsNoEmote(string id) => Assert.That(Emotes.Of(id), Is.EqualTo(Emotes.None));

        [Test]
        public void TheOnesThatWereThereKeepTheirNumbers() =>          // (they are in saves and on the wire)
            Assert.That(Enumerable.Range(0, Emotes.Count).Select(Emotes.Id), Is.EqualTo(new[]
                { "wave", "come", "clap", "laugh", "salute", "dhol", "rain", "champion", "sixer", "kick", "thok", "swag" }));

        [Test]
        public void AFileThatIsCutOrNotOneIsNull()
        {
            byte[] data = File.ReadAllBytes(FileOfKeys());
            Assert.That(EmoteMoves.Read(null), Is.Null);
            Assert.That(EmoteMoves.Read(new byte[3]), Is.Null);
            Assert.That(EmoteMoves.Read(new byte[64]), Is.Null);
            foreach (int n in new[] { 9, 300, 2000, data.Length / 2, data.Length - 1 })
                Assert.That(EmoteMoves.Read(data.AsSpan(0, n).ToArray()), Is.Null, "the first " + n + " bytes");
        }

        [Test]
        public void AFootThatStandsOnTheFloorStaysWhereItStands()
        {
            int[] balls = { Bone("ball_l"), Bone("ball_r") }, ankles = { Bone("foot_l"), Bone("foot_r") };
            for (int e = 0; e < Emotes.Count; e++)
            {
                var from = new double[2][];
                double most = 0.0, lowest = 1.0, stood = 0.0;
                for (double t = 0.0; t <= Emotes.Seconds(e) + 1e-9; t += Dt)
                {
                    Stand(e, t);
                    for (int s = 0; s < 2; s++)
                    {
                        double y = at[balls[s] * 3 + 1], x = at[balls[s] * 3], z = at[balls[s] * 3 + 2];
                        lowest = Math.Min(lowest, y);
                        // (the ball of a shoe that stands is this high: with the heel up too)
                        if (y > BallStands + 0.002)
                        {
                            from[s] = null;
                            continue;
                        }
                        from[s] ??= new[] { x, z };
                        stood += Dt;
                        most = Math.Max(most, Math.Sqrt(Math.Pow(x - from[s][0], 2.0) + Math.Pow(z - from[s][1], 2.0)));
                    }
                    Assert.That(at[ankles[0] * 3 + 1], Is.GreaterThan(0.07), Emotes.Id(e) + ": an ankle is never lower than on a flat foot");
                }
                TestContext.Out.WriteLine(Emotes.Id(e) + ": slides " + (most * 1000.0).ToString("0.0") + " mm, lowest ball "
                    + (lowest * 1000.0).ToString("0.0") + " mm, stands " + (stood / Emotes.Seconds(e) * 50.0).ToString("0") + " %");
                Assert.That(most, Is.LessThan(0.003), Emotes.Id(e) + ": a standing foot slides");
                Assert.That(lowest, Is.GreaterThan(BallStands - 0.004), Emotes.Id(e) + ": a foot under the floor");
                Assert.That(stood, Is.GreaterThan(0.4 * Emotes.Seconds(e)), Emotes.Id(e) + ": he stands on something");
            }
        }

        const double BallStands = 0.008;             // (emotes.py: FLOOR)

        [Test]
        public void TheHandsStayOutOfTheTrunkAndTheHead()
        {
            int pelvis = Bone("pelvis"), low = Bone("spine_01"), chest = Bone("spine_03"), neck = Bone("neck_01"), head = Bone("head");
            string[] parts = { "hand", "middle_01", "middle_03", "index_03", "pinky_03", "thumb_03" };
            for (int e = 0; e < Emotes.Count; e++)
            {
                double trunk = 1.0, face = 1.0;
                for (double t = 0.0; t <= Emotes.Seconds(e) + 1e-9; t += Dt)
                {
                    Stand(e, t);
                    foreach (string part in parts)
                        foreach (string side in new[] { "_l", "_r" })
                        {
                            int b = Bone(part + side);
                            trunk = Math.Min(trunk, Math.Min(FromLine(b, pelvis, low), Math.Min(FromLine(b, low, chest), FromLine(b, chest, neck))));
                            face = Math.Min(face, FromLine(b, neck, head));
                        }
                }
                TestContext.Out.WriteLine(Emotes.Id(e) + ": trunk " + (trunk * 100.0).ToString("0.0") + " cm, head " + (face * 100.0).ToString("0.0") + " cm");
                Assert.That(trunk, Is.GreaterThan(0.10), Emotes.Id(e) + ": a hand in the trunk");
                Assert.That(face, Is.GreaterThan(0.10), Emotes.Id(e) + ": a hand in the neck or the head");
            }
        }

        [Test]
        public void ADanceEndsWhereItBeginsAndTheOthersOnBothFeet()
        {
            var first = new double[53 * 3];
            for (int e = 0; e < Emotes.Count; e++)
            {
                Stand(e, 0.0);
                Array.Copy(at, first, first.Length);
                Stand(e, Emotes.Seconds(e));
                double most = 0.0;
                string[] all = Emotes.Loops(e) ? Moves.Bones : new[] { "ball_l", "ball_r", "foot_l", "foot_r", "pelvis" };
                foreach (string b in all)
                {
                    int i = Bone(b) * 3;
                    most = Math.Max(most, Math.Sqrt(Math.Pow(at[i] - first[i], 2.0) + Math.Pow(at[i + 1] - first[i + 1], 2.0) + Math.Pow(at[i + 2] - first[i + 2], 2.0)));
                }
                Assert.That(most, Is.LessThan(Emotes.Loops(e) ? 0.002 : e == Emotes.Champion ? 0.10 : 0.03), Emotes.Id(e) + ": the last picture against the first (m)");
            }
        }

        [Test]
        public void NoBoneJumpsFromOnePictureToTheNext()
        {
            var last = new double[53 * 3];
            for (int e = 0; e < Emotes.Count; e++)
            {
                double fastest = 0.0;
                string which = "";
                for (double t = 0.0; t <= Emotes.Seconds(e) + 1e-9; t += Dt)
                {
                    Stand(e, t);
                    for (int b = 0; b < 53 && t > 0.0; b++)
                    {
                        double way = Math.Sqrt(Math.Pow(at[b * 3] - last[b * 3], 2.0) + Math.Pow(at[b * 3 + 1] - last[b * 3 + 1], 2.0)
                            + Math.Pow(at[b * 3 + 2] - last[b * 3 + 2], 2.0));
                        if (way / Dt <= fastest)
                            continue;
                        fastest = way / Dt;
                        which = Moves.Bones[b] + " at " + t.ToString("0.00") + " s";
                    }
                    Array.Copy(at, last, last.Length);
                }
                TestContext.Out.WriteLine(Emotes.Id(e) + ": the fastest point goes " + fastest.ToString("0.0") + " m/s: " + which);
                Assert.That(fastest, Is.LessThan(13.0), Emotes.Id(e) + ": faster than a man's fingertips");
            }
        }

        [Test]
        public void NoBoneTurnsRoundFromOnePictureToTheNext()
        {
            var last = new float[turns.Length];
            for (int e = 0; e < Emotes.Count; e++)
            {
                double most = 0.0;
                string which = "";
                for (int n = 0; n <= Math.Round(Emotes.Seconds(e) * 30.0); n++)
                {
                    Moves.Sample(e, n / 30.0, turns, out _, out _, out _);
                    for (int b = 0; b < 53 && n > 0; b++)
                    {
                        double dot = 0.0;
                        for (int k = 0; k < 4; k++)
                            dot += turns[b * 4 + k] * (double)last[b * 4 + k];
                        double turn = 2.0 * Math.Acos(Math.Min(Math.Abs(dot), 1.0)) * 180.0 / Math.PI;
                        if (turn <= most)
                            continue;
                        most = turn;
                        which = Moves.Bones[b] + " at " + (n / 30.0).ToString("0.00") + " s";
                    }
                    Array.Copy(turns, last, last.Length);
                }
                Assert.That(most, Is.LessThan(55.0), Emotes.Id(e) + ": " + which + " (degrees in a thirtieth of a second)");
            }
        }

        [Test]
        public void ReadingAPoseAllocatesNothing()
        {
            _ = Moves;
            Allocations.AssertNone("300 poses", () =>
            {
                for (int i = 0; i < 300; i++)
                    Moves.Sample(i % Emotes.Count, i * 0.013, turns, out _, out _, out _);
            });
        }

        [Test]
        public void OneComesInAndGoesOutInItsTime()
        {
            var p = new EmotePlay();
            Assert.That(p.Shown, Is.False);
            p.Step(Dt);
            Assert.That(p.Play(Emotes.None), Is.False);
            Assert.That(p.Play(Emotes.Count), Is.False);
            Assert.That(p.Emote, Is.EqualTo(Emotes.None));

            Assert.That(p.Play(Emotes.Wave), Is.True);
            Assert.That(p.Weight, Is.EqualTo(0.0), "nothing of it in the first moment");
            double t = 0.0;
            for (; p.Weight < 1.0; t += Dt)
                p.Step(Dt);
            Assert.That(t, Is.InRange(EmotePlay.IN - 1e-9, EmotePlay.IN + Dt), "the way in");
            Assert.That(p.Mix, Is.EqualTo(1.0), "nothing before it to come from");

            p.End();
            Assert.That(p.Running, Is.False, "over at once");
            Assert.That(p.Emote, Is.EqualTo(Emotes.Wave), "the body is still on its way out");
            for (t = 0.0; p.Shown; t += Dt)
                p.Step(Dt);
            Assert.That(t, Is.InRange(EmotePlay.OUT - 1e-9, EmotePlay.OUT + Dt), "the way out");
            Assert.That(p.Emote, Is.EqualTo(Emotes.None));
        }

        [Test]
        public void OneThatPlaysOnceIsOutOfTheBodyWhenItsTimeIsUp()
        {
            for (int e = 0; e < Emotes.Count; e++)
            {
                if (Emotes.Loops(e))
                    continue;
                var p = new EmotePlay();
                p.Play(e);
                double t = 0.0;
                for (; p.Emote != Emotes.None && t < 10.0; t += Dt)
                    p.Step(Dt);
                Assert.That(t, Is.InRange(Emotes.Seconds(e) - Dt, Emotes.Seconds(e) + 2.0 * Dt), Emotes.Id(e));
            }
        }

        [Test]
        public void ADanceGoesOnUntilSomethingEndsIt()
        {
            var p = new EmotePlay();
            p.Play(Emotes.Dhol);
            for (double t = 0.0; t < 60.0; t += Dt)
            {
                p.Step(Dt);
                Assert.That(p.Running && p.Time >= 0.0 && p.Time < Emotes.Seconds(Emotes.Dhol), Is.True);
            }
            Assert.That(p.Weight, Is.EqualTo(1.0));
            p.Cut();
            Assert.That(p.Shown || p.Running || p.Emote != Emotes.None, Is.False, "gone in this moment");
        }

        [Test]
        public void InTheMenusADanceIsOverAfterItsRounds()
        {
            var p = new EmotePlay { Rounds = EmotePlay.MENU_ROUNDS };
            p.Play(Emotes.Dhol);
            double t = 0.0, length = Emotes.Seconds(Emotes.Dhol);
            while (p.Shown || t < 1.0)
            {
                p.Step(Dt);
                t += Dt;
                Assert.That(t, Is.LessThan(60.0));
            }
            Assert.That(t, Is.EqualTo(EmotePlay.MENU_ROUNDS * length).Within(2.0 * Dt), "out of the body with the last round");
            Assert.That(p.Emote, Is.EqualTo(Emotes.None));
            p.Play(Emotes.Dhol);
            for (int i = 0; i < 10; i++)
                p.Step(length / 8.0);
            Assert.That(p.Running, Is.True, "the next one has its own rounds");
        }

        [Test]
        public void AnotherOneComesOutOfThePoseOfTheOneBefore()
        {
            var p = new EmotePlay();
            p.Play(Emotes.Dhol);
            for (int i = 0; i < 60; i++)
                p.Step(Dt);
            int begun = p.Begun;
            Assert.That(p.Play(Emotes.Clap), Is.True);
            Assert.That(p.Begun, Is.EqualTo(begun + 1));
            Assert.That(p.Weight, Is.EqualTo(1.0), "the body stays in emotes");
            Assert.That(p.Mix, Is.EqualTo(0.0), "all of it still the pose before");
            for (int i = 0; i < 8; i++)
                p.Step(Dt);
            Assert.That(p.Mix, Is.EqualTo(1.0));
            Assert.That(p.Time, Is.EqualTo(8.0 * Dt).Within(1e-9));
        }
    }
}
