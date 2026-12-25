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

        // ------------------------------------------------------------------ the game's own stand, and his emotes among his acts

        static C Easy(ulong seed, out Pcg32 rng, bool cheer = true, ActTurns turns = null)
        {
            C c = NewClips();
            c.PoseChoice = C.EASY;
            c.MakesEmotes = true;
            c.Turns = turns;
            rng = new Pcg32(seed);
            c.PlayLobby(cheer, rng);
            return c;
        }

        // what begins in the next `seconds`: 100 and more an emote, less a clip, and how long each went on (s)
        static List<(double at, int act, double goes)> Made(C c, Pcg32 rng, double seconds, bool aura = false)
        {
            var acts = new List<(double at, int act, double goes)>();
            int before = c.Current;
            bool dances = c.EmoteAct != Emotes.None;
            for (double t = 0.0; t < seconds; t += Dt)
            {
                c.ProcessLobby(Dt, rng, aura);
                c.Process(Dt);
                int e = c.TakeEmote();
                if (e != Emotes.None)
                {
                    Assert.That(dances, Is.False, "one at a time");
                    Assert.That(c.TakeEmote(), Is.EqualTo(Emotes.None), "it is given once");
                    Assert.That(c.EmoteAct, Is.EqualTo(e));
                    dances = true;
                    acts.Add((t, 100 + e, -1.0));
                }
                else if (c.Current != before && c.Current != C.LobbyEasy)
                {
                    acts.Add((t, c.Current, -1.0));
                }
                before = c.Current;
                if (c.TakeEmoteEnd())
                {
                    Assert.That(dances, Is.True);
                    dances = false;
                    if (acts.Count > 0)
                        acts[acts.Count - 1] = (acts[acts.Count - 1].at, acts[acts.Count - 1].act, t - acts[acts.Count - 1].at);
                }
                if (dances)
                    Assert.That(c.Acting && c.Current == C.LobbyEasy, Is.True, "an emote goes over the loop he stands in");
            }
            return acts;
        }

        [Test]
        public void HeStandsEasyUnlessThePlayerPickedAnotherPose()
        {
            Assert.That(C.EASY, Is.EqualTo(C.ClipNames[C.LobbyEasy]));
            C c = Easy(1UL, out _);
            Assert.That(c.LobbyBase(), Is.EqualTo(C.LobbyEasy));
            Assert.That(c.Current, Is.EqualTo(C.LobbyEasy));
            Assert.That(c.Loops(C.LobbyEasy), Is.True);
            c.SetHas(C.LobbyEasy, false);
            Assert.That(c.LobbyBase(), Is.EqualTo(C.LobbyIdle), "a body without the loop stands as before");
        }

        [Test]
        public void HisBigActsAreHisEmotesByTurnsEachForOneRound()
        {
            C c = Easy(7UL, out Pcg32 rng);
            List<(double at, int act, double goes)> big = Made(c, rng, 200.0).FindAll(a => a.act >= 100 || a.act == C.LobbyHip || a.act == C.Victory);
            int[] turn = { 100 + Emotes.RainDance, C.LobbyHip, 100 + Emotes.Champion, 100 + Emotes.Dhol, C.Victory, 100 + Emotes.Sixer };
            int first = Array.IndexOf(turn, big[0].act);
            Assert.That(big, Has.Count.GreaterThanOrEqualTo(9));
            for (int i = 0; i < big.Count; i++)
            {
                Assert.That(big[i].act, Is.EqualTo(turn[(first + i) % turn.Length]), "big act " + i);
                if (big[i].act >= 100 && i < big.Count - 1)
                    Assert.That(big[i].goes, Is.EqualTo(Emotes.Seconds(big[i].act - 100) - EmotePlay.OUT).Within(0.05), "a dance goes round once");
            }
        }

        [Test]
        public void UnderAnAuraAndBesideTheOwnManNobodysArmsStayUp()
        {
            foreach (bool aura in new[] { true, false })
            {
                C c = Easy(3UL, out Pcg32 rng, cheer: aura);
                var seen = new HashSet<int>();
                foreach ((double at, int act, double goes) in Made(c, rng, 200.0, aura))
                    seen.Add(act);
                seen.ExceptWith(new[] { C.LobbyShift, C.LobbyLook });
                Assert.That(seen, Is.EquivalentTo(new[] { 100 + Emotes.Wave, 100 + Emotes.Salute, C.LobbyHip }));
            }
        }

        [Test]
        public void ATapHasHimWaveSaluteLaughAndCallAndADanceGivesWay()
        {
            C c = Easy(2UL, out Pcg32 rng);
            foreach (int e in new[] { Emotes.Wave, Emotes.Salute, Emotes.Laugh, Emotes.ComeOn, Emotes.Swag, Emotes.Wave })
            {
                Assert.That(c.Answer(0.5), Is.True);
                List<(double at, int act, double goes)> acts = Made(c, rng, 0.2);
                Assert.That(acts, Has.Count.EqualTo(1));
                Assert.That(acts[0].act, Is.EqualTo(100 + e));
                Assert.That(acts[0].at, Is.LessThanOrEqualTo(C.ANSWER_AFTER + Dt), "at once");
                Assert.That(c.Answer(0.5), Is.False, "the answer itself is not cut short");
                Made(c, rng, Emotes.Seconds(e));
            }
            Assert.That(c.Make(Emotes.RainDance), Is.True);
            Assert.That(c.TakeEmote(), Is.EqualTo(Emotes.RainDance));
            Assert.That(c.Answer(-0.5), Is.True, "a dance of his own gives way to the thumb");
            Assert.That(c.TakeEmoteEnd(), Is.True, "at once");
            c.ProcessLobby(0.11, rng, false);
            Assert.That(c.TakeEmote(), Is.EqualTo(Emotes.Salute));
            // the player picks one from the wheel over it (the same one, too: they are told apart by their count, EmoteMark): that one is
            // not ended with his
            c.Busy = true;
            for (int i = 0; i < 300; i++)
                c.ProcessLobby(Dt, rng, false);
            Assert.That(c.Acting || c.TakeEmoteEnd(), Is.False);
        }

        [Test]
        public void HisActEndsAtOnceWhenAPageOpensAndHisHeadAloneFollowsAFriend()
        {
            C c = Easy(2UL, out Pcg32 rng);
            c.Make(Emotes.Dhol);
            c.TakeEmote();
            c.CutAct();
            Assert.That(c.Acting, Is.False);
            Assert.That(c.TakeEmoteEnd(), Is.True);
            c.CutAct();
            Assert.That(c.TakeEmoteEnd(), Is.False, "nothing to end");
            c.LookTo(0.6, 1.2);
            double held = 0.0;
            for (int i = 0; i < 180; i++)
            {
                c.ProcessLobby(Dt, rng, false);
                Assert.That(c.Acting, Is.False, "nothing else of him moves");
                if (c.Look > 0.55)
                    held += Dt;
            }
            Assert.That(held, Is.InRange(1.2, 1.5));
            Assert.That(c.Look, Is.LessThan(0.1));
        }

        [Test]
        public void WhileThePlayersOwnEmoteGoesOnHeBeginsNoneOfHis()
        {
            C c = Easy(4UL, out Pcg32 rng);
            c.Busy = true;
            Assert.That(Made(c, rng, 40.0), Is.Empty);
            Assert.That(c.Make(Emotes.Wave), Is.False);
            c.Busy = false;
            List<(double at, int act, double goes)> acts = Made(c, rng, 20.0);
            Assert.That(acts, Is.Not.Empty);
            Assert.That(acts[0].at, Is.GreaterThan(2.9), "not on its heels");
        }

        [Test]
        public void FourMenInARowNeverMoveAtOnce()
        {
            var turns = new ActTurns();
            var men = new C[4];
            var rngs = new Pcg32[4];
            for (int i = 0; i < 4; i++)
                men[i] = Easy((ulong)(i + 1), out rngs[i], i == 0, turns);
            double last = -10.0;
            int begun = 0;
            var was = new bool[4];
            for (double t = 0.0; t < 300.0; t += Dt)
            {
                turns.Step(Dt);
                for (int i = 0; i < 4; i++)
                {
                    men[i].ProcessLobby(Dt, rngs[i], false);
                    men[i].Process(Dt);
                    if (men[i].Acting && !was[i])
                    {
                        Assert.That(t - last, Is.GreaterThan(ActTurns.GAP - 0.02));
                        last = t;
                        begun++;
                    }
                    was[i] = men[i].Acting;
                }
            }
            Assert.That(begun, Is.GreaterThan(60), "and each of them does something");
        }
    }
}
