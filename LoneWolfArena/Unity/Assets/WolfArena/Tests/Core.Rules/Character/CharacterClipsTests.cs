// Chars lane, tests only: the AnimationPlayer's playback of the clips outside the tree (CharacterClips): a clip played
// with nothing playing cuts in at its first frame, a clip that plays once holds its end, a play over a playing clip
// fades the old one out over the blend time, stop() forgets it all; the lobby's idle (STAND TALL holds, the gestures
// and the looks round take turns, no cheer under an aura).
using System;
using System.Collections.Generic;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Core.Rules.Character;
using C = WolfArena.Core.Rules.Character.CharacterClips;

namespace WolfArena.Core.Rules.Tests
{
    [Category("Golden")]
    public sealed class CharacterClipsTests
    {
        const double Dt = 1.0 / 60.0;

        static C NewClips()
        {
            var c = new C();
            for (int i = 0; i < C.ClipCount; i++)
                c.SetClipLength(i, C.DefaultLengths[i]);
            return c;
        }

        [Test]
        public void AClipWithNothingPlayingCutsInAtItsFirstFrame()
        {
            C c = NewClips();
            Assert.That(c.Enabled, Is.False);
            c.Play(C.Death, 0.15);
            Assert.That(c.Enabled, Is.True);
            Assert.That(c.Current, Is.EqualTo(C.Death));
            c.Process(Dt);
            Assert.That(c.Weight(C.Death), Is.EqualTo(1f), "no blend: nothing was playing");
            Assert.That(c.Time(C.Death), Is.EqualTo(0.0), "the first process after a play holds its start");
            c.Process(Dt);
            Assert.That(c.Time(C.Death), Is.EqualTo(Dt).Within(1e-12));
        }

        [Test]
        public void AClipThatPlaysOnceHoldsItsEnd()
        {
            C c = NewClips();
            c.Play(C.Death, 0.15);
            for (int i = 0; i < 120; i++)
                c.Process(Dt);
            Assert.That(c.Time(C.Death), Is.EqualTo(C.DefaultLengths[C.Death]));
            Assert.That(c.Weight(C.Death), Is.EqualTo(1f));
            Assert.That(c.Enabled, Is.True, "still the current clip, at its end");
        }

        [Test]
        public void APlayOverAPlayingClipFadesItOut()
        {
            C c = NewClips();
            c.Play(C.LobbyIdle, 0.2);
            for (int i = 0; i < 30; i++)
                c.Process(Dt);
            double idleAt = c.Time(C.LobbyIdle);
            c.Play(C.LobbyHip, 0.4);
            c.Process(Dt);
            // the old clip's blend_left falls by delta / blend_time from 1; the new one has the rest
            double left = 1.0 - Dt / 0.4;
            Assert.That(c.Weight(C.LobbyIdle), Is.EqualTo((float)left).Within(1e-6f));
            Assert.That(c.Weight(C.LobbyHip), Is.EqualTo(0f), "the current's weight: 1 less the old ones' blend_left before the step");
            Assert.That(c.Time(C.LobbyHip), Is.EqualTo(0.0));
            Assert.That(c.Time(C.LobbyIdle), Is.EqualTo(idleAt + Dt).Within(1e-12), "the old clip plays on while it fades");
            for (int i = 0; i < 12; i++)
                c.Process(Dt);
            Assert.That(c.Weight(C.LobbyIdle), Is.EqualTo((float)(1.0 - 13 * Dt / 0.4)).Within(1e-5f));
            Assert.That(c.Weight(C.LobbyHip), Is.EqualTo((float)(1.0 - (1.0 - 12 * Dt / 0.4))).Within(1e-5f));
            for (int i = 0; i < 30; i++)
                c.Process(Dt);
            Assert.That(c.Weight(C.LobbyIdle), Is.EqualTo(0f), "gone after the blend time");
            Assert.That(c.Weight(C.LobbyHip), Is.EqualTo(1f));
        }

        [Test]
        public void StopForgetsTheClips()
        {
            C c = NewClips();
            c.Play(C.Victory, 0.25);
            for (int i = 0; i < 10; i++)
                c.Process(Dt);
            c.Stop();
            Assert.That(c.Enabled, Is.False);
            Assert.That(c.Current, Is.EqualTo(-1));
            Assert.That(c.Weight(C.Victory), Is.EqualTo(0f));
            c.Play(C.Victory, 0.25);
            c.Process(Dt);
            Assert.That(c.Time(C.Victory), Is.EqualTo(0.0), "from the start again");
            Assert.That(c.Weight(C.Victory), Is.EqualTo(1f), "and with nothing to fade from");
        }

        // the lobby for `seconds`, frame by frame: when each act of his began (an act: another clip than the one he stands in, or
        // his head turned by itself), and which clip it was (-1: the head alone)
        static List<(double at, int clip)> Acts(C c, Pcg32 rng, double seconds, bool aura = false)
        {
            var acts = new List<(double at, int clip)>();
            int was = c.Current;
            bool turned = Math.Abs(c.Look) > 0.1;
            for (double t = Dt; t < seconds; t += Dt)
            {
                c.ProcessLobby(Dt, rng, aura);
                c.Process(Dt);
                bool turns = Math.Abs(c.Look) > 0.1;
                if (c.Current != was && c.Current != c.LobbyBase())
                    acts.Add((t, c.Current));
                else if (turns && !turned)
                    acts.Add((t, -1));
                was = c.Current;
                turned = turns;
            }
            return acts;
        }

        static bool IsBig(int clip) => clip == C.Victory || clip == C.VictoryPose || clip == C.LobbyHip;

        [Test]
        public void HeDoesSomethingByHimselfInEveryPose()
        {
            foreach (string pose in new[] { C.STANCE, "", "lobby_hip", "lobby_shift", "lobby_look" })
                for (ulong seed = 1; seed <= 40; seed++)
                {
                    C c = NewClips();
                    c.PoseChoice = pose;
                    var rng = new Pcg32(seed);
                    c.PlayLobby(true, rng);
                    Assert.That(c.Current, Is.EqualTo(pose == C.STANCE ? C.LobbyStance : C.LobbyIdle), "how he stands");
                    string at = "pose \"" + pose + "\", seed " + seed;
                    Assert.That(Acts(c, rng, 20.0), Has.Count.GreaterThanOrEqualTo(2), at + ": two acts in the first 20 s");
                }
        }

        [Test]
        public void ABigActComesEvery15To20SecondsAndASmallOneBetween()
        {
            for (ulong seed = 1; seed <= 20; seed++)
            {
                C c = NewClips();
                c.PoseChoice = C.STANCE;
                var rng = new Pcg32(seed);
                c.PlayLobby(true, rng);
                List<(double at, int clip)> acts = Acts(c, rng, 180.0);
                Assert.That(acts[0].at, Is.InRange(3.0, 5.8), "the first one soon");
                for (int i = 0; i < acts.Count; i++)
                    Assert.That(IsBig(acts[i].clip), Is.EqualTo(i % 2 == 1), "a small one and a big one by turns");
                for (int i = 3; i < acts.Count; i += 2)
                {
                    Assert.That(acts[i].at - acts[i - 2].at, Is.InRange(14.7, 20.3), "from big to big (s)");
                    Assert.That(acts[i].clip, Is.Not.EqualTo(acts[i - 2].clip), "never the same twice running");
                }
            }
        }

        [Test]
        public void BetweenTwoActsHeStandsAsHePickedAndLooksToTheFront()
        {
            C c = NewClips();
            c.PoseChoice = C.STANCE;
            var rng = new Pcg32(3UL);
            c.PlayLobby(true, rng);
            Assert.That(c.InLobby, Is.True);
            double most = 0.0, calm = 0.0;
            for (int i = 0; i < 60 * 120; i++)
            {
                c.ProcessLobby(Dt, rng, false);
                c.Process(Dt);
                most = Math.Max(most, Math.Abs(c.Look));
                if (c.Current == C.LobbyStance && Math.Abs(c.Look) < 0.02)
                    calm += Dt;
                Assert.That(c.Current != C.LobbyIdle && c.Current != C.Idle, Is.True, "STAND TALL is how he stands");
                Assert.That(c.Acting, Is.EqualTo(c.Current != C.LobbyStance), "Acting: while another clip plays");
            }
            Assert.That(calm, Is.GreaterThan(60.0), "calm most of the time (s of 120)");
            Assert.That(most, Is.LessThanOrEqualTo(0.75), "a look round at most 0.75 rad");
            Assert.That(c.SpeedScale, Is.InRange(0.88, 1.1), "the weight shifts at a pace of its own");
            c.EndLobby();
            Assert.That(c.InLobby || c.Acting, Is.False);
            Assert.That(c.Look, Is.EqualTo(0.0));
            Assert.That(c.SpeedScale, Is.EqualTo(1.0));
        }

        [Test]
        public void NobodyRaisesHisArmsWithoutTheCheerOrUnderALobbyAura()
        {
            foreach (bool aura in new[] { false, true })
            {
                C c = NewClips();
                var rng = new Pcg32(5UL);
                c.PlayLobby(aura, rng);             // (with the cheer, under the aura; without it, in no aura)
                List<(double at, int clip)> acts = Acts(c, rng, 180.0, aura);
                Assert.That(acts.Exists(a => a.clip == C.Victory || a.clip == C.VictoryPose), Is.False);
                Assert.That(acts.Exists(a => a.clip == C.LobbyHip), Is.True, "his big act is the hand on the hip");
            }
        }

        [Test]
        public void TheVictoryPosesComeByTurnsWithoutAnAura()
        {
            C c = NewClips();
            var rng = new Pcg32(5UL);
            c.PlayLobby(true, rng);
            List<(double at, int clip)> acts = Acts(c, rng, 75.0);
            foreach (int clip in new[] { C.Victory, C.VictoryPose, C.LobbyHip, C.LobbyShift, C.LobbyLook, -1 })
                Assert.That(acts.Exists(a => a.clip == clip), Is.True, "clip " + clip + " in the first 75 s");
        }

        [Test]
        public void TheThumbIsAnsweredAtOnceWithTheHeadAndThenWithASmallAct()
        {
            C c = NewClips();
            c.PoseChoice = C.STANCE;
            Assert.That(c.Answer(0.5), Is.False, "nobody is in the lobby");
            var rng = new Pcg32(3UL);
            c.PlayLobby(true, rng);
            var by = new List<int>();
            for (int tap = 0; tap < 6; tap++)
            {
                double side = tap % 2 == 0 ? 0.5 : -0.5;
                Assert.That(c.Answer(side), Is.True, "tap " + tap);
                double act = -1.0;
                for (double t = Dt; t < 5.0; t += Dt)
                {
                    c.ProcessLobby(Dt, rng, false);
                    c.Process(Dt);
                    if (t < 1.5 * Dt)
                        Assert.That(c.Look * side, Is.GreaterThan(0.0), "the head turns in the first frame");
                    if (Math.Abs(t - 0.1) < 0.6 * Dt)
                        Assert.That(c.Look / side, Is.GreaterThan(0.7), "and is nearly there after 0.1 s");
                    if (act < 0.0 && c.Current != C.LobbyStance)
                    {
                        act = t;
                        by.Add(c.Current);
                        Assert.That(c.Answer(side), Is.False, "one act at a time");
                    }
                    else if (act >= 0.0 && c.Acting)
                    {
                        Assert.That(c.Current, Is.EqualTo(by[by.Count - 1]), "no second one while it plays");
                    }
                }
                Assert.That(act, Is.InRange(0.09, 0.14), "his act after 0.1 s");
                Assert.That(c.Acting, Is.False, "over");
                Assert.That(c.Look, Is.EqualTo(0.0).Within(0.02), "his head to the front again");
            }
            Assert.That(by, Is.EqualTo(new[] { C.LobbyHip, C.LobbyShift, C.LobbyLook, C.LobbyHip, C.LobbyShift, C.LobbyLook }), "each in its turn");
        }

        [Test]
        public void ATapWhileHeActsTurnsHisHeadAlone()
        {
            C c = NewClips();
            c.PoseChoice = C.STANCE;
            var rng = new Pcg32(3UL);
            c.PlayLobby(true, rng);
            for (int i = 0; i < 60 * 60 && !(c.Acting && Math.Abs(c.Look) < 0.01); i++)
            {
                c.ProcessLobby(Dt, rng, false);
                c.Process(Dt);
            }
            int act = c.Current;
            Assert.That(c.Acting, Is.True);
            Assert.That(c.Answer(4.0), Is.False);
            for (int i = 0; i < 20; i++)
            {
                c.ProcessLobby(Dt, rng, false);
                c.Process(Dt);
                Assert.That(c.Current, Is.EqualTo(act), "he goes on with it");
            }
            Assert.That(c.Look, Is.EqualTo(C.ANSWER_LOOK).Within(0.03), "no further than a head turns");
        }

        [Test]
        public void HisOwnActsWaitAfterAnAnswer()
        {
            for (ulong seed = 1; seed <= 20; seed++)
            {
                C c = NewClips();
                c.PoseChoice = C.STANCE;
                var rng = new Pcg32(seed);
                c.PlayLobby(true, rng);
                Acts(c, rng, 2.9);
                Assert.That(c.Answer(0.0), Is.True);
                List<(double at, int clip)> acts = Acts(c, rng, 20.0);
                Assert.That(acts.Count, Is.GreaterThanOrEqualTo(2));
                Assert.That(acts[1].at - acts[0].at, Is.GreaterThan(7.4), "seed " + seed + ": from the answer to the next act (s)");
            }
        }

        [Test]
        public void APickedGestureIsTheOneTheLobbyPlays()
        {
            C c = NewClips();
            c.PoseChoice = "lobby_look";
            var rng = new Pcg32(9UL);
            c.PlayLobby(false, rng);
            Assert.That(c.Current, Is.EqualTo(C.LobbyIdle), "the gestures play over lobby_idle");
            for (int i = 0; i < 60 * 60; i++)
            {
                c.ProcessLobby(Dt, rng, false);
                c.Process(Dt);
                Assert.That(c.Current == C.LobbyIdle || c.Current == C.LobbyLook, Is.True);
            }
        }

        [Test]
        public void WithoutLobbyIdleTheLobbyIdlesOnIdle()
        {
            C c = NewClips();
            c.SetHas(C.LobbyIdle, false);
            Assert.That(c.LobbyBase(), Is.EqualTo(C.Idle));
            c.PoseChoice = C.STANCE;
            c.SetHas(C.LobbyStance, false);
            Assert.That(c.LobbyBase(), Is.EqualTo(C.Idle));
        }

        [Test]
        public void TheClipsAreTheGlbsNames()
        {
            Assert.That(C.ClipOf("victory_pose"), Is.EqualTo(C.VictoryPose));
            Assert.That(C.ClipOf("nope"), Is.EqualTo(-1));
            Assert.That(C.STANCE, Is.EqualTo(C.ClipNames[C.LobbyStance]));
            Assert.That(new C().Loops(C.LobbyIdle) && !new C().Loops(C.Death), Is.True, "LOOP_ANIMS");
        }
    }
}
