// pmatch lane, tests only: Assets/WolfArena/Tests/Game.Online/OnlineCurtainTests.cs (PlayMode, WolfArena.Game.Online.Tests).
// OnlineCurtain, the cover over an online match until there is something to see, on an OnlineMatch seated in the loopback room
// (Tests/Net.Protocol/Match: LoopbackRoom), every part of the match's frame stepped by hand in its order (the session, the
// match, the fighters, the cover), with the fighters' fake models (OnlineFightersTests.FakeModel):
// - up from the seat on, until the room's WELCOME, ROSTER, ROUND and first YOUR STATE are read, the player's own body has been
//   drawn in his outfit in two frames, and the others and the guns are made; the frame it goes shows all of that; never up again
//   (a new round, a line lost later);
// - on a slow phone the others and the guns are waited for REST_S at the most, the player's own body DRESS_S, a room that says
//   nothing LIMIT_S; in a fight (on already as the app is opened again in the middle of a round, or begun meanwhile) only his own
//   body is;
// - a line lost before the WELCOME: gone at once (the HUD says it); left while it is up: it stays until the scene goes, for
//   LIMIT_S at the most; Drop (Back) takes it away for good;
// - nothing allocated by a frame of it.
// And the gun page of a PREP under the cover: OnlineArenaViewTests.
// Nothing here leaves the machine: the loopback is in memory (no socket, no live server).
using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Net.Protocol.Match;
using WolfArena.Net.Protocol.Tests.Match;
using WolfArena.Server;

namespace WolfArena.Game.Online.Tests
{
    public class OnlineCurtainTests
    {
        const double FrameMs = 1000.0 / 60;

        double now;
        LoopbackNet net;
        LoopbackRoom room;
        GameObject go;
        MatchSession session;
        OnlineMatch match;
        OnlineFighters fighters;
        OnlineCurtain curtain;
        readonly List<OnlineCover> said = new List<OnlineCover>();
        readonly List<OnlineFightersTests.FakeModel> made = new List<OnlineFightersTests.FakeModel>();

        [SetUp]
        public void AMatchStillWithoutItsSeat()
        {
            Services.Reset();
            now = 0;
            said.Clear();
            made.Clear();
            OnlineFighters.NewModel = (parent, bundle) =>
            {
                var m = new OnlineFightersTests.FakeModel(parent, bundle);
                made.Add(m);
                return m;
            };
            OnlineFighters.Gait = null;
            OnlineFighters.Visible = null;
            net = new LoopbackNet();
            go = new GameObject("Online match (cover test)");
            session = go.AddComponent<MatchSession>();
            session.enabled = false;
            session.Clock = () => now;
            session.Predict = false;                    // (the loopback room's own run: MatchSessionTests)
            match = go.AddComponent<OnlineMatch>();
            match.enabled = false;
            var controls = go.AddComponent<MatchControls>();
            controls.enabled = false;
            controls.Session = session;
            var arena = go.AddComponent<OnlineArenaView>();
            arena.enabled = false;
            arena.Session = session;
            arena.Controls = controls;
            controls.Arena = arena;
            fighters = go.AddComponent<OnlineFighters>();
            fighters.enabled = false;
            fighters.Arena = arena;
            curtain = go.AddComponent<OnlineCurtain>();
            curtain.enabled = false;
            curtain.Match = match;
            curtain.Fighters = fighters;
            curtain.Show = said.Add;
        }

        [TearDown]
        public void NothingLeft()
        {
            OnlineFighters.ResetSeams();
            UnityEngine.Object.DestroyImmediate(go);
            Services.Reset();
        }

        // the seat of a 1 vs 1 in the loopback room, as the lobby's search hands it to the scene
        void Seat(bool withARoom = true)
        {
            if (withARoom)
                room = new LoopbackRoom(net) { StartOnReady = true };
            var data = new GDict
            {
                { "ok", true }, { "room", "q-0123456789abcdef01234567" }, { "slot", 0.0 }, { "team", 0.0 }, { "mode", (double)MatchMode.Solo },
                { "url", LoopbackRoom.Url }, { "ticket", LoopbackRoom.Ticket },
            };
            var search = new MatchSearch((body, done) => done(new ServerReply { Ok = true, Data = data, Err = "", Code = 200 }));
            search.Quick((int)MatchMode.Solo, MatchProtocol.Proto, MatchProtocol.Numbers);
            Assert.That(match.BeginSeated(search, net, true), Is.True);
            Assert.That(match.State, Is.EqualTo(OnlineMatchState.Joining), "seated: the socket is being made");
        }

        // one frame of `ms`: the room, then the match's parts in their order
        void Frame(double ms = FrameMs, bool bodies = true)
        {
            now += ms;
            room?.Pump(now);
            session.Step(now);
            match.Step(ms / 1000.0);
            if (bodies)
                fighters.Step((float)(ms / 1000.0));
            curtain.Step(ms / 1000.0);
        }

        bool WordsRead()
        {
            MatchClient c = session.Client;
            return c != null && c.View.HasWelcome && c.View.HasRound && c.Own.Has && c.View.TryGetPlayer(c.View.Slot, out _);
        }

        [Test]
        public void TheJoinIsCoveredUntilThePlayerStandsThereInHisClothes()
        {
            curtain.Step(0);
            Assert.That(curtain.Now, Is.EqualTo(OnlineCover.None), "no match yet");
            Seat();
            curtain.Step(0);
            Assert.That(curtain.Now, Is.EqualTo(OnlineCover.Loading), "up with the seat, before the scene's first picture");
            Assert.That(said, Is.EqualTo(new[] { OnlineCover.Loading }));

            Assert.That(curtain.Reached, Is.EqualTo(0));
            int frames = 0, ready = 0, reached = 0;
            while (curtain.Now != OnlineCover.None && frames < 120)
            {
                bool read = WordsRead(), dressed = fighters.OwnReady, all = fighters.AllMade;
                Assert.That(read && dressed && all, Is.False, "nothing left to wait for, and still up: frame " + frames);
                Frame();
                frames++;
                Assert.That(curtain.Reached, Is.GreaterThanOrEqualTo(reached), "the join goes on, never back");
                reached = curtain.Reached;
                Assert.That(reached, Is.EqualTo(!WordsRead() ? session.Client.View.HasWelcome ? 1 : 0 : fighters.OwnReady ? 3 : 2), "what has come: frame " + frames);
                if (made.Count > 0 && made[0].Calls.Contains("UpdateLocomotion"))
                    ready++;
            }
            Assert.That(curtain.Now, Is.EqualTo(OnlineCover.None), "gone by itself");
            Assert.That(reached, Is.EqualTo(3));
            Assert.That(WordsRead(), Is.True, "WELCOME, ROSTER, ROUND and YOUR STATE read");
            Assert.That(ready, Is.GreaterThanOrEqualTo(2), "the player's own body driven in more than one frame");
            Assert.That(made[0].Made, Is.EqualTo("default"), "in the ROSTER's outfit");
            Assert.That(made.Count, Is.EqualTo(2), "the other one made too");
            Assert.That(fighters.AllMade, Is.True, "and the guns read");
            Assert.That(frames, Is.LessThan(60), "a quick phone waits less than a second");
            Assert.That(said, Is.EqualTo(new[] { OnlineCover.Loading, OnlineCover.None }));

            // the match goes on without it: a new round, a line lost later
            room.EndRound();
            for (int i = 0; i < 10; i++)
                Frame();
            room.StartRound();
            for (int i = 0; i < 10; i++)
                Frame();
            net.Last.Close(1006);
            for (int i = 0; i < 10; i++)
                Frame();
            Assert.That(said.Count, Is.EqualTo(2), "never up again in this match");
            Assert.That(curtain.Gone, Is.True);
        }

        [Test]
        public void ASlowPhoneWaitsForTheOthersAndTheGunsOnlyALittle()
        {
            Seat();
            room.PrepTicks = 600;                       // (a team round's PREP, 10 s: the fight is far)
            room.Dressing = s => s.OtherCount = 0;      // (the other one out of sight: his gun's files are read too, one a frame)
            double read = -1, left = -1;
            for (int i = 0; i < 60 && left < 0; i++)
            {
                Frame(250);
                if (read < 0 && WordsRead())
                    read = now;
                if (read >= 0 && curtain.Now == OnlineCover.None)
                    left = now;
            }
            Assert.That(read, Is.GreaterThan(0), "the room's words read");
            Assert.That(left, Is.EqualTo(read + OnlineCurtain.REST_S * 1000).Within(1), "the others and the guns: this long at the most");
            Assert.That(fighters.OwnReady, Is.True, "the player's own body is there");
            Assert.That(fighters.AllMade, Is.False, "(some of the guns' files are still to come)");
        }

        [Test]
        public void AFightThatIsOnAlreadyWaitsForThePlayersOwnBodyOnly()
        {
            room = new LoopbackRoom(net) { PrepTicks = 1 };
            room.Pump(now);
            room.StartRound();
            now += 1000;
            room.Pump(now);
            Assert.That(room.Phase, Is.EqualTo(MatchPhase.Fight), "(the round's fight is on before this phone is there)");
            Seat(false);
            room.Dressing = s => s.OtherCount = 0;      // (as on the slow phone above: the guns' files are read too, one a frame)
            double read = -1, ready = -1, left = -1;
            for (int i = 0; i < 60 && left < 0; i++)
            {
                Frame(250);
                if (read < 0 && WordsRead())
                    read = now;
                if (ready < 0 && fighters.OwnReady)
                    ready = now;
                if (read >= 0 && curtain.Now == OnlineCover.None)
                    left = now;
            }
            Assert.That(read, Is.GreaterThan(0), "the room's words read");
            Assert.That(session.Client.View.Phase, Is.EqualTo(MatchPhase.Fight), "its ROUND says so");
            Assert.That(ready, Is.GreaterThanOrEqualTo(read), "his own body is there");
            Assert.That(left, Is.EqualTo(ready), "seen in that very frame: he can move and shoot");
            Assert.That(fighters.AllMade, Is.False, "(the guns' files still to come)");
            Assert.That(left, Is.LessThan(read + OnlineCurtain.REST_S * 1000));
        }

        [Test]
        public void AFightThatBeginsUnderTheCoverTakesItAway()
        {
            Seat();                                     // (this room's PREP is over after a second)
            room.Dressing = s => s.OtherCount = 0;
            double read = -1, fight = -1, left = -1;
            for (int i = 0; i < 60 && left < 0; i++)
            {
                Frame(250);
                if (read < 0 && WordsRead())
                    read = now;
                if (fight < 0 && read >= 0 && session.Client.View.Phase == MatchPhase.Fight)
                    fight = now;
                if (read >= 0 && curtain.Now == OnlineCover.None)
                    left = now;
            }
            Assert.That(read, Is.GreaterThan(0), "the room's words read");
            Assert.That(fight, Is.GreaterThan(read), "the PREP seen");
            Assert.That(left, Is.EqualTo(fight), "seen with the fight's first frame");
            Assert.That(fighters.OwnReady, Is.True, "the player's own body is there");
            Assert.That(fighters.AllMade, Is.False, "(the guns' files still to come)");
        }

        [Test]
        public void ABodyThatNeverComesIsNotWaitedForLong()
        {
            Seat();
            double read = -1, left = -1;
            for (int i = 0; i < 400 && left < 0; i++)
            {
                Frame(FrameMs, false);                  // (no frame of the fighters: no body at all)
                if (read < 0 && WordsRead())
                    read = now;
                if (curtain.Now == OnlineCover.None)
                    left = now;
            }
            Assert.That(read, Is.GreaterThan(0));
            Assert.That(fighters.OwnReady, Is.False);
            Assert.That(left, Is.EqualTo(read + OnlineCurtain.DRESS_S * 1000).Within(2 * FrameMs));
        }

        [Test]
        public void ARoomThatSaysNothingIsNotWaitedForForEver()
        {
            Seat(false);                                // (the socket never opens)
            curtain.Step(0);
            curtain.Step(30);                           // the scene's first frame, as long as its loading, or the app's return
            Assert.That(curtain.Now, Is.EqualTo(OnlineCover.Loading), "one long frame does not end the wait");
            double t = OnlineCurtain.LONGEST_FRAME_S;
            while (curtain.Now == OnlineCover.Loading && t < 60)
            {
                curtain.Step(0.25);
                t += 0.25;
            }
            Assert.That(match.State, Is.EqualTo(OnlineMatchState.Joining), "(its own end of the wait not reached here)");
            Assert.That(t, Is.EqualTo(OnlineCurtain.LIMIT_S).Within(0.001));
            curtain.Step(0.25);
            Assert.That(said, Is.EqualTo(new[] { OnlineCover.Loading, OnlineCover.None }), "and never again");
            Assert.That(OnlineCurtain.LIMIT_S * 1000, Is.GreaterThan(MatchSocket.ConnectWaitMs), "a socket is given up before that");
        }

        [Test]
        public void ALineLostBeforeTheMatchTakesItAwayAtOnce()
        {
            Seat(false);
            Frame();
            Assert.That(curtain.Now, Is.EqualTo(OnlineCover.Loading));
            net.Last.Refuse();
            Frame();
            Assert.That(match.State, Is.EqualTo(OnlineMatchState.Over));
            Assert.That(curtain.Now, Is.EqualTo(OnlineCover.None), "the HUD says RECONNECTING... or CONNECTION LOST");
            Assert.That(curtain.Gone, Is.True);
        }

        [Test]
        public void ASocketThatNeverOpensIsGivenUpUnderItAndThenSeen()
        {
            Seat(false);
            int frames = 0;
            while (curtain.Now != OnlineCover.None || frames == 0)
            {
                Frame(100);
                Assert.That(++frames, Is.LessThan(200), "still up");
            }
            Assert.That(match.State, Is.EqualTo(OnlineMatchState.Over), "no answer: a line lost");
            Assert.That(now, Is.EqualTo(MatchSocket.ConnectWaitMs).Within(500));
        }

        [Test]
        public void LeavingUnderItKeepsItUntilTheSceneGoes()
        {
            Seat(false);
            Frame();
            match.Leave();
            for (int i = 0; i < 180; i++)
                Frame();
            Assert.That(match.State, Is.EqualTo(OnlineMatchState.Over));
            Assert.That(match.Left, Is.True);
            Assert.That(curtain.Now, Is.EqualTo(OnlineCover.Loading), "3 s later: nothing to see behind it, the lobby comes");
            for (int i = 0; i < 100; i++)
                Frame(100);
            Assert.That(curtain.Now, Is.EqualTo(OnlineCover.None), "but never for ever");
        }

        [Test]
        public void BackTakesItAwayForGood()
        {
            Seat();
            Frame();
            Assert.That(curtain.Now, Is.EqualTo(OnlineCover.Loading));
            curtain.Drop();
            Assert.That(curtain.Now, Is.EqualTo(OnlineCover.None));
            for (int i = 0; i < 30; i++)
                Frame();
            Assert.That(said, Is.EqualTo(new[] { OnlineCover.Loading, OnlineCover.None }));
        }

        [Test]
        public void WithoutModelsTheCapsulesAreTheBodies()
        {
            OnlineFighters.NewModel = null;
            Seat();
            int frames = 0;
            while (curtain.Now != OnlineCover.None || frames == 0)
            {
                Frame();
                Assert.That(++frames, Is.LessThan(60), "still up");
            }
            Assert.That(WordsRead(), Is.True);
            Assert.That(made, Is.Empty);
        }

        [Test]
        public void AFrameOfItAllocatesNothing()
        {
            Seat(false);
            Frame();
            Assert.That(curtain.Now, Is.EqualTo(OnlineCover.Loading));
            QuietFrame.AllocatesNothing(() => curtain.Step(0.001), "a frame under the cover");
            Assert.That(curtain.Now, Is.EqualTo(OnlineCover.Loading));
        }
    }
}
