// What the emotes sound like (Core.Rules/Character/EmoteSounds.cs): each has one and in its time, a dance's come again with
// each round, and none is as loud as a step of somebody who runs.
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using NUnit.Framework;
using WolfArena.Core.Rules.Character;
using WolfArena.Core.Rules.Motion;

namespace WolfArena.Core.Rules.Tests
{
    public class EmoteSoundsTests
    {
        const double Dt = 1.0 / 30.0;

        static string SoundFile(string name, [CallerFilePath] string here = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here),
            "..", "..", "..", "Resources", "Audio", name + ".wav"));

        // the loudest twentieth of a second of a mono 16 bit file (0 to 1), and how long it is (s)
        static double Loudest(string name, out double seconds)
        {
            byte[] b = File.ReadAllBytes(SoundFile(name));
            int rate = BitConverter.ToInt32(b, 24), at = 12;
            Assert.That(BitConverter.ToInt16(b, 22), Is.EqualTo(1), name + ": mono");
            while (b[at] != 'd' || b[at + 1] != 'a' || b[at + 2] != 't' || b[at + 3] != 'a')
                at += 8 + BitConverter.ToInt32(b, at + 4);
            int n = BitConverter.ToInt32(b, at + 4) / 2, k = rate / 20;
            seconds = n / (double)rate;
            double sum = 0.0, most = 0.0;
            for (int i = 0; i < n; i++)
            {
                double v = BitConverter.ToInt16(b, at + 8 + 2 * i) / 32768.0;
                sum += v * v;
                if (i >= k)
                {
                    double old = BitConverter.ToInt16(b, at + 8 + 2 * (i - k)) / 32768.0;
                    sum -= old * old;
                }
                most = Math.Max(most, sum / k);
            }
            return Math.Sqrt(most);
        }

        // how much of a sound arrives `metres` away (the attenuation of Audio.Gain3D: 8 m, then less, nothing at its reach)
        static double Arrives(double loud, double db, double reach, double metres) => metres >= reach ? 0.0
            : loud * (8.0 / metres) * Math.Pow(10.0, db / 20.0) * (1.0 - metres / reach);

        [Test]
        public void EachHasOneAndInItsTime()
        {
            for (int e = 0; e < Emotes.Count; e++)
            {
                Assert.That(EmoteSounds.Count(e), Is.GreaterThan(0), Emotes.Name(e));
                double last = -1.0;
                for (int i = 0; i < EmoteSounds.Count(e); i++)
                {
                    EmoteSounds.Beat b = EmoteSounds.At(e, i);
                    Assert.That(b.At, Is.GreaterThanOrEqualTo(last).And.LessThan(Emotes.Seconds(e)), Emotes.Name(e));
                    Assert.That(b.Pitch, Is.InRange(0.7, 1.4));
                    last = b.At;
                }
            }
            Assert.That(EmoteSounds.Count(Emotes.None), Is.Zero);
            Assert.That(EmoteSounds.Count(99), Is.Zero);
        }

        [TestCase(Emotes.Clap, 3)]
        [TestCase(Emotes.Dhol, 30)]
        [TestCase(Emotes.Salute, 1)]
        [TestCase(Emotes.Sixer, 2)]
        [TestCase(Emotes.KickStart, 3)]
        [TestCase(Emotes.TaalThok, 4)]
        [TestCase(Emotes.Swag, 3)]
        public void EachSoundComesOnceARound(int e, int sounds)
        {
            Assert.That(EmoteSounds.Count(e), Is.EqualTo(sounds));
            var p = new EmotePlay();
            p.Play(e);
            double before = -1.0, length = Emotes.Seconds(e);
            int rounds = Emotes.Loops(e) ? 3 : 1, heard = 0;
            for (double t = 0.0; t < rounds * length - 0.5 * Dt; t += Dt)
            {
                p.Step(Dt);
                for (int i = 0; i < EmoteSounds.Count(e); i++)
                    heard += EmoteSounds.Falls(EmoteSounds.At(e, i).At, before, p.Time) ? 1 : 0;
                before = p.Time;
            }
            // (with the last picture of a dance its next round has begun)
            Assert.That(heard, Is.InRange(rounds * sounds, rounds * sounds + (Emotes.Loops(e) ? 1 : 0)));
        }

        [Test]
        public void NoneIsAsLoudAsAStep()
        {
            double step = 1.0;
            for (int i = 1; i <= 4; i++)
                step = Math.Min(step, Loudest("footstep_" + i, out _));
            var names = new HashSet<string>();
            for (int e = 0; e < Emotes.Count; e++)
            {
                for (int i = 0; i < EmoteSounds.Count(e); i++)
                {
                    EmoteSounds.Beat b = EmoteSounds.At(e, i);
                    names.Add(b.Sound);
                    double loud = Loudest(b.Sound, out double s);
                    Assert.That(s, Is.LessThan(1.6), b.Sound + " is short");
                    foreach (double metres in new[] { 5.0, 10.0, 15.0, 25.0, 40.0 })
                        Assert.That(Arrives(loud, EmoteSounds.DB + b.Db, EmoteSounds.REACH, metres),
                            Is.LessThan(0.6 * Arrives(step, FighterSteps.LOUD_DB, FighterSteps.LOUD_REACH, metres)), b.Sound + " at " + metres);
                }
            }
            Assert.That(names.Count, Is.EqualTo(11));
        }
    }
}
