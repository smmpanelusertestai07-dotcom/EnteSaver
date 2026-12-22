// sp-voice lane, tests only: TalkPulse, the speaking indicator's motion (Unity only): the level to its strength, the
// threshold, PUSH TO TALK's floor, the settle SETTLE_S after the voice stops, the mute rule, the calm look (Android's
// animation scale 0: no shake, a steady glow), the rings, and no allocation per frame (Allocations, as Core.Rules' other
// per-frame code is held).
using System;
using NUnit.Framework;
using WolfArena.Core.Rules.Net;

namespace WolfArena.Core.Rules.Tests
{
    [Category("Golden")]
    public sealed class TalkPulseTests
    {
        const double FRAME = 1.0 / 60.0;

        /// `seconds` of frames at 60 FPS with the same input.
        static void Run(TalkPulse p, double seconds, double level, bool held = false, bool muted = false)
        {
            int n = (int)Math.Round(seconds / FRAME);
            for (int i = 0; i < n; i++)
                p.Step(FRAME, level, held, muted);
        }

        [Test]
        public void ANewPulseShowsNothing()
        {
            var p = new TalkPulse();
            Assert.That(p.Active, Is.False);
            Assert.That(p.Talking, Is.False);
            Assert.That(p.Show, Is.EqualTo(0.0));
            p.Shake(false, out double x, out double y);
            Assert.That(new[] { x, y, p.Tilt(false), p.Glow(false) }, Is.EqualTo(new[] { 0.0, 0.0, 0.0, 0.0 }));
            p.Ring(0, false, out _, out double a);
            Assert.That(a, Is.EqualTo(0.0));
        }

        [Test]
        public void TheVoiceThresholdIsTheOpenMicrophonesGate()
        {
            Assert.That(TalkPulse.THRESHOLD, Is.EqualTo(0.02), "NetVoice.GATE_OPEN (net_voice.gd)");
            Assert.That(TalkPulse.FULL, Is.EqualTo(0.25), "the MIC TEST meter's full scale (voice_buttons.gd LevelMeter)");
            var p = new TalkPulse();
            p.Step(FRAME, 0.0199, false, false);
            Assert.That(p.Talking, Is.False, "under the threshold");
            Assert.That(p.Active, Is.False);
            p.Step(FRAME, 0.02, false, false);
            Assert.That(p.Talking, Is.True, "at the threshold");
            Assert.That(p.Active, Is.True);
        }

        [Test]
        public void TheStrengthFollowsTheLevel()
        {
            Assert.That(TalkPulse.Target(0.0, false), Is.EqualTo(0.0));
            Assert.That(TalkPulse.Target(0.01, false), Is.EqualTo(0.0), "under the threshold: nothing");
            Assert.That(TalkPulse.Target(0.25, false), Is.EqualTo(1.0));
            Assert.That(TalkPulse.Target(0.9, false), Is.EqualTo(1.0), "full from FULL on");
            Assert.That(TalkPulse.Target(0.0625, false), Is.EqualTo(0.5).Within(1e-12), "sqrt(0.0625 / 0.25)");
            Assert.That(TalkPulse.Target(double.NaN, false), Is.EqualTo(0.0));
            var quiet = new TalkPulse();
            var loud = new TalkPulse();
            Run(quiet, 0.5, 0.03);
            Run(loud, 0.5, 0.2);
            Assert.That(quiet.Strength, Is.EqualTo(TalkPulse.Target(0.03, false)).Within(1e-4), "settled on its level");
            Assert.That(loud.Strength, Is.EqualTo(TalkPulse.Target(0.2, false)).Within(1e-4));
            Assert.That(loud.Strength, Is.GreaterThan(quiet.Strength), "a louder voice shows stronger");
        }

        [Test]
        public void AWordShowsAtOnceAndSyllablesDoNotFlicker()
        {
            var p = new TalkPulse();
            p.Step(0.1, 0.25, false, false);                       // one 100 ms frame
            Assert.That(p.Strength, Is.GreaterThan(0.9), "attack: ATTACK_S");
            p.Step(0.05, 0.0, false, false);                       // a gap between syllables
            Assert.That(p.Strength, Is.GreaterThan(0.55), "release: RELEASE_S");
            Assert.That(p.Show, Is.GreaterThan(0.8));
        }

        [Test]
        public void ItSettlesAboutThreeTenthsOfASecondAfterTheVoiceStops()
        {
            Assert.That(TalkPulse.SETTLE_S, Is.EqualTo(0.3), "the owner: settles about 0.3 s after they stop");
            var p = new TalkPulse();
            Run(p, 1.0, 0.1);
            Assert.That(p.Show, Is.EqualTo(1.0));
            Run(p, 0.25, 0.0);
            Assert.That(p.Active, Is.True, "still settling at 0.25 s");
            Assert.That(p.Show, Is.EqualTo(0.05 / 0.3).Within(1e-6), "down linearly");
            Assert.That(p.Talking, Is.False);
            Run(p, 0.05, 0.0);
            Assert.That(p.Active, Is.False, "settled at 0.3 s");
            Assert.That(p.Strength, Is.EqualTo(0.0));
            p.Shake(false, out double x, out double y);
            Assert.That(new[] { x, y }, Is.EqualTo(new[] { 0.0, 0.0 }), "still once settled");
        }

        [Test]
        public void TalkingAgainBeforeItSettledShowsFullyAgain()
        {
            var p = new TalkPulse();
            Run(p, 0.5, 0.1);
            Run(p, 0.2, 0.0);
            Assert.That(p.Show, Is.LessThan(1.0));
            p.Step(FRAME, 0.1, false, false);
            Assert.That(p.Show, Is.EqualTo(1.0));
            Run(p, 0.25, 0.0);
            Assert.That(p.Active, Is.True, "the settle starts again from the last voice");
        }

        [Test]
        public void PushToTalkHeldShowsEvenInSilence()
        {
            var p = new TalkPulse();
            Run(p, 0.5, 0.0, held: true);
            Assert.That(p.Talking, Is.True);
            Assert.That(p.Strength, Is.EqualTo(TalkPulse.HELD_FLOOR).Within(1e-4), "the floor while TALK is held");
            Run(p, 0.5, 0.25, held: true);
            Assert.That(p.Strength, Is.EqualTo(1.0).Within(1e-4), "a voice over the floor shows as it is");
            Run(p, TalkPulse.SETTLE_S, 0.0, held: false);
            Assert.That(p.Active, Is.False, "TALK let go: it settles");
        }

        [Test]
        public void AMutedPlayerNeverShowsIt()
        {
            var p = new TalkPulse();
            Run(p, 0.5, 0.2, muted: true);
            Assert.That(p.Active, Is.False);
            Assert.That(p.Talking, Is.False);
            Run(p, 0.5, 0.2, held: true, muted: true);
            Assert.That(p.Active, Is.False, "not even with TALK");
            Run(p, 0.5, 0.2);
            Assert.That(p.Active, Is.True);
            p.Step(FRAME, 0.2, false, true);
            Assert.That(p.Active, Is.False, "muted while talking: gone at once, no settle");
            Assert.That(p.Strength, Is.EqualTo(0.0));
        }

        [Test]
        public void TheShakeIsLightAndFollowsTheVoice()
        {
            var loud = new TalkPulse();
            var quiet = new TalkPulse();
            double maxLoud = 0.0, maxQuiet = 0.0;
            bool moved = false;
            double lastX = double.NaN;
            for (int i = 0; i < 120; i++)
            {
                loud.Step(FRAME, 0.25, false, false);
                quiet.Step(FRAME, 0.03, false, false);
                loud.Shake(false, out double lx, out double ly);
                quiet.Shake(false, out double qx, out double qy);
                maxLoud = Math.Max(maxLoud, Math.Max(Math.Abs(lx), Math.Abs(ly)));
                maxQuiet = Math.Max(maxQuiet, Math.Max(Math.Abs(qx), Math.Abs(qy)));
                if (!double.IsNaN(lastX) && lx != lastX)
                    moved = true;
                lastX = lx;
            }
            Assert.That(moved, Is.True, "it buzzes from frame to frame");
            Assert.That(maxLoud, Is.LessThanOrEqualTo(TalkPulse.SHAKE_PX), "light: SHAKE_PX at most");
            Assert.That(maxLoud, Is.GreaterThan(1.0), "a full voice shakes visibly");
            Assert.That(maxQuiet, Is.LessThan(maxLoud), "a quiet voice shakes less");
            Assert.That(maxQuiet, Is.GreaterThan(0.2), "but still shows");
            Assert.That(Math.Abs(loud.Tilt(false)), Is.LessThanOrEqualTo(TalkPulse.TILT_DEG));
        }

        [Test]
        public void CalmShowsASteadyGlowInsteadOfTheShake()
        {
            var p = new TalkPulse();
            double firstAlpha = -1.0, firstGrow = -1.0;
            for (int i = 0; i < 90; i++)
            {
                p.Step(FRAME, i % 2 == 0 ? 0.25 : 0.05, false, false);
                p.Shake(true, out double x, out double y);
                Assert.That(new[] { x, y, p.Tilt(true) }, Is.EqualTo(new[] { 0.0, 0.0, 0.0 }), "nothing moves when calm");
                p.Ring(0, true, out double grow, out double alpha);
                p.Ring(1, true, out _, out double other);
                Assert.That(other, Is.EqualTo(0.0), "one ring only");
                if (firstAlpha < 0.0)
                {
                    firstAlpha = alpha;
                    firstGrow = grow;
                }
                Assert.That(alpha, Is.EqualTo(firstAlpha), "steady: the level does not pulse it");
                Assert.That(grow, Is.EqualTo(firstGrow), "steady: it does not grow");
                Assert.That(p.Glow(true), Is.EqualTo(TalkPulse.CALM_GLOW * 0.5));
            }
            Assert.That(firstAlpha, Is.EqualTo(TalkPulse.CALM_GLOW));
            Assert.That(1.0 + TalkPulse.RING_GROW * firstGrow, Is.EqualTo(TalkPulse.CALM_RING).Within(1e-12));
            Run(p, TalkPulse.SETTLE_S, 0.0);
            p.Ring(0, true, out _, out double gone);
            Assert.That(gone, Is.EqualTo(0.0), "gone once settled");
            Assert.That(p.Glow(true), Is.EqualTo(0.0));
        }

        [Test]
        public void TheRingsGrowOutAndFadeInTurn()
        {
            Assert.That(TalkPulse.RINGS, Is.EqualTo(2));
            var p = new TalkPulse();
            p.Step(FRAME, 0.25, false, false);
            double prevGrow = -1.0;
            int wraps = 0;
            for (int i = 0; i < 120; i++)
            {
                p.Step(FRAME, 0.25, false, false);
                p.Ring(0, false, out double g0, out double a0);
                p.Ring(1, false, out double g1, out _);
                Assert.That(g0, Is.InRange(0.0, 1.0));
                Assert.That(a0, Is.EqualTo((1.0 - g0) * (0.35 + 0.65 * p.Strength)).Within(1e-9), "fades as it grows");
                double apart = Math.Abs(g1 - g0);
                Assert.That(Math.Min(apart, 1.0 - apart), Is.EqualTo(0.5).Within(1e-9), "evenly spaced in time");
                if (g0 < prevGrow)
                    wraps++;
                prevGrow = g0;
            }
            Assert.That(wraps, Is.EqualTo(2), "two seconds: a new ring every RING_S");
        }

        [Test]
        public void AViewWithoutTheLevelShowsTheSpeakingMark()
        {
            Assert.That(TalkPulse.LevelOr(0.07, false), Is.EqualTo(0.07), "the level when there is one");
            Assert.That(TalkPulse.LevelOr(-1.0, true), Is.EqualTo(TalkPulse.FALLBACK_LEVEL));
            Assert.That(TalkPulse.LevelOr(-1.0, false), Is.EqualTo(0.0));
            Assert.That(TalkPulse.FALLBACK_LEVEL, Is.GreaterThanOrEqualTo(TalkPulse.THRESHOLD), "a speaker shows as talking");
        }

        [Test]
        public void ABadFrameTimeChangesNothing()
        {
            var p = new TalkPulse();
            Run(p, 0.5, 0.1);
            double t = p.Time;
            p.Step(double.NaN, 0.1, false, false);
            p.Step(-1.0, 0.1, false, false);
            Assert.That(p.Time, Is.EqualTo(t));
            Assert.That(p.Show, Is.EqualTo(1.0));
        }

        [Test, Category("NotOnThePhone")]   // (IL2CPP counts no thread's allocations)
        public void AFrameAllocatesNothing()
        {
            var p = new TalkPulse();
            double sink = 0.0;
            Allocations.AssertNone("TalkPulse: 600 frames of Step, Shake, Tilt, Ring and Glow", () =>
            {
                for (int i = 0; i < 600; i++)
                {
                    p.Step(FRAME, (i / 30) % 3 == 0 ? 0.0 : 0.12, i % 200 < 20, false);
                    p.Shake(i % 2 == 0, out double x, out double y);
                    p.Ring(i % TalkPulse.RINGS, false, out double g, out double a);
                    sink += x + y + p.Tilt(false) + g + a + p.Glow(false);
                }
            });
            Assert.That(double.IsNaN(sink), Is.False);
        }
    }
}
