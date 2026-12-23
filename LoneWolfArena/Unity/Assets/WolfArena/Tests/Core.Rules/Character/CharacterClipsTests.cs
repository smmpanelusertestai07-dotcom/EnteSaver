// Chars lane, tests only: the AnimationPlayer's playback of the clips outside the tree (CharacterClips): a clip played
// with nothing playing cuts in at its first frame, a clip that plays once holds its end, a play over a playing clip
// fades the old one out over the blend time, stop() forgets it all; the lobby's idle (STAND TALL holds, the gestures
// and the looks round take turns, no cheer under an aura).
using System;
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

        [Test]
        public void StandTallHoldsWithoutGesturesAndTheHeadBackToTheFront()
        {
            C c = NewClips();
            c.PoseChoice = C.STANCE;
            var rng = new Pcg32(3UL);
            c.PlayLobby(true, rng);
            Assert.That(c.InLobby, Is.True);
            Assert.That(c.Current, Is.EqualTo(C.LobbyStance));
            for (int i = 0; i < 60 * 30; i++)
            {
                c.ProcessLobby(Dt, rng, false);
                c.Process(Dt);
                Assert.That(c.Current, Is.EqualTo(C.LobbyStance));
            }
            Assert.That(c.Look, Is.EqualTo(0.0));
        }

        [Test]
        public void TheLobbyIdleTakesTurnsLookingRoundAndGesturing()
        {
            C c = NewClips();
            var rng = new Pcg32(11UL);
            c.PlayLobby(false, rng);
            Assert.That(c.Current, Is.EqualTo(C.LobbyIdle));
            bool looked = false, gestured = false;
            double most = 0.0;
            int lastGesture = -1;
            for (int i = 0; i < 60 * 40; i++)
            {
                c.ProcessLobby(Dt, rng, false);
                c.Process(Dt);
                most = Math.Max(most, Math.Abs(c.Look));
                if (Math.Abs(c.Look) > 0.3)
                    looked = true;
                if (c.Current != C.LobbyIdle)
                {
                    gestured = true;
                    lastGesture = c.Current;
                    Assert.That(looked, Is.True, "a look round first (the gestures alternate with the looks)");
                }
                Assert.That(c.Current, Is.Not.EqualTo(C.Victory), "no cheer without play_lobby(true)");
            }
            Assert.That(looked && gestured, Is.True);
            Assert.That(Array.IndexOf(C.LobbyGestures, lastGesture), Is.GreaterThanOrEqualTo(0));
            Assert.That(most, Is.LessThanOrEqualTo(0.75), "a look round at most 0.75 rad");
            Assert.That(c.SpeedScale, Is.InRange(0.88, 1.1), "the weight shifts at a pace of its own");
            c.EndLobby();
            Assert.That(c.InLobby, Is.False);
            Assert.That(c.Look, Is.EqualTo(0.0));
            Assert.That(c.SpeedScale, Is.EqualTo(1.0));
        }

        [Test]
        public void TheCheerNeverComesUnderALobbyAura()
        {
            C c = NewClips();
            var rng = new Pcg32(5UL);
            c.PlayLobby(true, rng);
            for (int i = 0; i < 60 * 120; i++)
            {
                c.ProcessLobby(Dt, rng, true);
                c.Process(Dt);
                Assert.That(c.Current, Is.Not.EqualTo(C.Victory));
            }
        }

        [Test]
        public void TheCheerComesNowAndThenWithoutAnAura()
        {
            C c = NewClips();
            var rng = new Pcg32(5UL);
            c.PlayLobby(true, rng);
            bool cheered = false;
            for (int i = 0; i < 60 * 300 && !cheered; i++)
            {
                c.ProcessLobby(Dt, rng, false);
                c.Process(Dt);
                cheered = c.Current == C.Victory;
            }
            Assert.That(cheered, Is.True, "30% of the turns");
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
