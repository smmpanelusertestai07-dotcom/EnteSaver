// How a bot looks for somebody it does not see (Core.Rules/BotHunt.cs), engine-free: by what it saw and heard, how far round it, how
// it looks to both sides, when it goes softly and when it loads.
using System;
using System.Collections.Generic;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Core.Rules.Tests
{
    public class BotHuntTests
    {
        const double Dt = 1.0 / 60.0;
        static readonly GVec3 HisStart = new GVec3(-23f, 0f, 0f), HisPlace = new GVec3(4f, 0f, 9f), Heard = new GVec3(10f, 0f, -6f);

        static void Wait(BotHunt h, double s)
        {
            for (double t = 0.0; t < s - 1e-9; t += Dt)
                h.Tick(Dt);
        }

        /// It does not know where he is: it goes toward the side he starts from, then where it saw or heard him last. Only when it has
        /// seen and heard nobody for long does it go near where he really is, so that a round does not run dry.
        [Test]
        public void ItSearchesByWhatItSawAndHeard()
        {
            var h = new BotHunt();
            Assert.That(h.Near(HisStart, HisPlace), Is.EqualTo(HisStart), "nobody seen or heard yet");
            h.Heard(Heard);
            Wait(h, 24.0);
            Assert.That(h.Near(HisStart, HisPlace), Is.EqualTo(Heard), "a sound: there");
            h.Saw(Heard * 2f);
            Wait(h, 24.9);
            Assert.That(h.Near(HisStart, HisPlace), Is.EqualTo(Heard * 2f), "seen: there");
            Wait(h, 0.2);
            Assert.That(h.Near(HisStart, HisPlace), Is.EqualTo(HisPlace), "nothing for 25 s: where he is");
            h.Heard(Heard);
            Assert.That(h.Near(HisStart, HisPlace), Is.EqualTo(Heard), "a sound again");
            h.ResetForRound();
            Assert.That(h.Near(HisStart, HisPlace), Is.EqualTo(HisStart), "a new round: it knows nothing");
            Assert.That(h.Last, Is.EqualTo(GVec3.INF));
            Wait(h, 25.1);
            Assert.That(h.Near(HisStart, HisPlace), Is.EqualTo(HisPlace), "and the first 25 s of a round count alike");
        }

        /// The better it is, the nearer to that place its next ones lie; EASY's are all over that side of the hall.
        [Test]
        public void ItsPlacesLieRoundThere_NearerTheBetterItIs()
        {
            double[] most = { 18.0, 12.0, 8.0 };
            var rng = new Pcg32 { Seed = 7 };
            for (int level = 0; level < 3; level++)
            {
                double far = 0.0, sum = 0.0;
                for (int i = 0; i < 400; i++)
                {
                    GVec3 p = BotHunt.Round(Heard, level, rng);
                    Assert.That(p.y, Is.EqualTo(Heard.y));
                    far = Math.Max(far, Math.Max(Math.Abs(p.x - Heard.x), Math.Abs(p.z - Heard.z)));
                    sum += p.x - Heard.x;
                }
                Assert.That(far, Is.LessThanOrEqualTo(most[level] + 1e-4).And.GreaterThan(most[level] * 0.95), "level " + level);
                Assert.That(Math.Abs(sum / 400.0), Is.LessThan(most[level] * 0.12), "to every side alike");
            }
        }

        /// It stands for a moment, turns to one side and then to the other, 60 to 110 degrees each.
        [Test]
        public void ItLooksToOneSideAndThenToTheOther([Values(BotHunt.PLACE_MIN_S, BotHunt.LAST_MIN_S)] double min)
        {
            double max = min == BotHunt.PLACE_MIN_S ? BotHunt.PLACE_MAX_S : BotHunt.LAST_MAX_S;
            var rng = new Pcg32 { Seed = 3 };
            var h = new BotHunt();
            int left = 0;
            double shortest = 99.0, longest = 0.0;
            for (int n = 0; n < 200; n++)
            {
                h.LookRound(1.0, min, max, rng);
                var turns = new List<double>();
                double s = 0.0;
                for (; h.Looking; s += Dt)
                {
                    double by = h.Look(Dt) - 1.0;
                    if (turns.Count == 0 || Math.Abs(turns[turns.Count - 1] - by) > 1e-9)
                        turns.Add(by);
                }
                Assert.That(turns, Has.Count.EqualTo(2));
                Assert.That(turns[0] * turns[1], Is.LessThan(0.0), "one side, then the other");
                foreach (double by in turns)
                    Assert.That(Math.Abs(by) * 180.0 / Math.PI, Is.InRange(60.0, 110.0));
                left += turns[0] > 0.0 ? 1 : 0;
                shortest = Math.Min(shortest, s);
                longest = Math.Max(longest, s);
            }
            Assert.That(left, Is.InRange(70, 130), "either side first");
            Assert.That(shortest, Is.InRange(min - Dt, min + 0.1));
            Assert.That(longest, Is.InRange(max - 0.1, max + Dt));
        }

        [Test]
        public void ASoundEndsItsLook()
        {
            var h = new BotHunt();
            h.LookRound(0.0, 1.0, 1.0, new Pcg32 { Seed = 1 });
            Assert.That(h.Looking, Is.True);
            h.Heard(Heard);
            Assert.That(h.Looking, Is.False);
        }

        [Test]
        public void NearASoundItGoesSoftly()
        {
            var h = new BotHunt();
            GVec3 near = Heard + new GVec3(8f, 0f, 8f), far = Heard + new GVec3(9f, 0f, 9f);
            Assert.That(h.Softly(near), Is.False, "nobody heard yet");
            h.Heard(Heard);
            Assert.That(h.Softly(near), Is.True, "11.3 m off");
            Assert.That(h.Softly(far), Is.False, "12.7 m off");
            Wait(h, 25.1);
            Assert.That(h.Softly(near), Is.False, "long ago");
        }

        /// It does not wait for the last round: out of sight for two seconds it loads a gun that is less than half full.
        [Test]
        public void InAQuietMomentItLoads()
        {
            var h = new BotHunt();
            h.Saw(Heard);
            Wait(h, 1.9);
            Assert.That(h.Loads(5, 30, 90), Is.False, "he may be back at once");
            Wait(h, 0.2);
            Assert.That(h.Loads(14, 30, 90), Is.True);
            Assert.That(h.Loads(15, 30, 90), Is.False, "half full");
            Assert.That(h.Loads(5, 30, 0), Is.False, "nothing to load");
            h.Heard(Heard);
            Assert.That(h.Loads(14, 30, 90), Is.True, "a sound is no sight");
            h.Saw(Heard);
            Assert.That(h.Loads(14, 30, 90), Is.False);
        }
    }
}
