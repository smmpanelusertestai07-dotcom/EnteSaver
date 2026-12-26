// unet lane, tests only: Assets/WolfArena/Tests/Net.Protocol/Match/MatchClientLoopbackTests.cs. MatchClient, the session's
// engine-free half (STEP 3b), in whole sessions against MatchLoopbackRoom (room.js's socket rules at lane/matchsrv 5678864,
// and its stand-in match: its head) over the loopback, frame by frame at 60 FPS: the join (HELLO, then WELCOME, ROSTER,
// ROUND and a snapshot) and READY as the player wishes, in the LOBBY only; a new round's spawn (moved by the room: a cut,
// and the wanted input reset for the round as fighter.gd reset_for_round and rules.js _place reset it: the look turned
// to the side's spawn yaw with pitch 0, nothing held, standing, the gun in hand, the stick kept; for the next input
// ticks at once and for the player's own input once); the
// stick's INPUTs moving the fighter on the room and its drawing following YOUR STATE smoothly (never further behind than
// 100 ms of a run, settled on it 100 ms after the last correction); the other fighter drawn between two snapshots where
// the room had it, at the render time each INPUT carries as its view, and an enemy the room stops sending never drawn
// past its last snapshot (never guessed); a KICK ending the socket, the input clock and every send; a new match on a new
// socket keeping nothing of the one before; the gun of a pick in hand, the fighter of a new round or a revive standing,
// though inputs from before are still on their way (rules.js's own hand and stance: LoopbackRoom.OwnHands); a new socket
// in the same round keeping the player's look and what is held, one in a later round resetting them; nothing allocated
// per frame.
using System;
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Core.Rules.Map;
using WolfArena.Net.Protocol.Match;

namespace WolfArena.Net.Protocol.Tests.Match
{
    [Category("Golden")]
    public class MatchClientLoopbackTests
    {
        const double FrameMs = 1000.0 / 60;

        static object sink;

        static string F(double v) => v.ToString("0.0000", CultureInfo.InvariantCulture);

        static MatchClient Joining(out LoopbackNet net, out LoopbackRoom room, bool startOnReady = false)
        {
            net = new LoopbackNet();
            room = new LoopbackRoom(net) { StartOnReady = startOnReady };
            var c = new MatchClient(net) { AllowLocalWs = true };
            Assert.That(c.Begin(LoopbackRoom.Url, LoopbackRoom.Ticket, 0), Is.EqualTo(MatchConnect.Ok));
            return c;
        }

        /// Frames at 60 FPS from `from` to `until`: the room's loop first, then the client's frame, then `each`.
        static double Run(LoopbackRoom room, MatchClient c, double from, double until, Action<double> each = null)
        {
            double now = from;
            for (; now < until; now += FrameMs)
            {
                room.Pump(now);
                c.Frame(now);
                each?.Invoke(now);
            }
            return now;
        }

        /// What an honest session never does on the room, and what the phone never refuses.
        static void Honest(LoopbackRoom room, MatchClient c)
        {
            Assert.That(room.Kicks, Is.Empty, "never kicked");
            Assert.That(room.Early + room.Duplicates, Is.EqualTo(0), "never an early or a duplicate tick");
            Assert.That(room.Dropped, Is.EqualTo(0), "never short of a token in the room's bucket");
            Assert.That(c.Socket.RefusedMessages + c.Socket.SendsRefused + c.Socket.SendsFailed + c.Socket.InputsRefused, Is.EqualTo(0));
            Assert.That(c.WelcomesRefused, Is.EqualTo(0));
            Assert.That(c.Packer.ForeignButtons + c.Packer.TicksCleaned, Is.EqualTo(0));
        }

        [Test]
        public void AJoinIsWelcomeRosterRoundAndASnapshotThenReadyGoesInTheLobbyAsThePlayerWishes()
        {
            MatchClient c = Joining(out LoopbackNet net, out LoopbackRoom room);
            c.Ready(true);                          // (the scene is up before the socket opens: READY waits for the room)
            double now = Run(room, c, 0, 2000);
            LoopbackLink link = net.Last;
            Assert.That(room.Hellos, Is.EqualTo(1));
            Assert.That(link.Sent[0][0], Is.EqualTo(ClientMsg.Hello), "HELLO first");
            Assert.That(c.View.HasWelcome && c.View.HasRound && c.View.HasMe, Is.True, "WELCOME, ROUND and YOUR STATE taken");
            Assert.That(c.View.RosterCount, Is.EqualTo(2));
            Assert.That(c.View.Slot, Is.EqualTo(0));
            Assert.That(c.View.Phase, Is.EqualTo(MatchPhase.Lobby));
            Assert.That(c.Clock.Running, Is.True, "the input clock runs");
            Assert.That(room.Inputs, Is.GreaterThan(30), "INPUTs go in the lobby too");
            Assert.That(room.Readies, Is.EqualTo(1), "READY 1, once");
            Assert.That(room.PhoneReady, Is.True);
            Assert.That(c.ReadiesSent, Is.EqualTo(1));
            Assert.That(c.ReadySentOnSocket && c.ReadyValueSent, Is.True);
            Assert.That(link.Sent.FindIndex(b => b[0] == ClientMsg.Ready), Is.GreaterThan(0));
            Assert.That(link.Sent.FindAll(b => b[0] == ClientMsg.Ready).Count, Is.EqualTo(1));
            // taken back, and only once; asked again
            c.Ready(false);
            now = Run(room, c, now, now + 500);
            Assert.That(room.Readies, Is.EqualTo(2));
            Assert.That(room.PhoneReady, Is.False, "READY 0 takes it back");
            c.Ready(false);
            now = Run(room, c, now, now + 500);
            Assert.That(room.Readies, Is.EqualTo(2), "nothing owed");
            c.Ready(true);
            Run(room, c, now, now + 500);
            Assert.That(room.Readies, Is.EqualTo(3));
            Assert.That(room.PhoneReady, Is.True);
            Assert.That(c.ReadiesSent, Is.EqualTo(3));
            Honest(room, c);
        }

        [Test]
        public void TheRoundPutsTheFighterAtItsSpawnAndResetsTheInputWithTheLookToItsSidesSpawnYaw()
        {
            MatchClient c = Joining(out _, out LoopbackRoom room, startOnReady: true);
            c.Input = new MatchInputSample {
                Yaw = 1.0, Pitch = 0.3, Held = MatchButtons.Held, Hand = (byte)MatchKit.Side, Stance = (byte)MatchStance.Crouch,
            };
            double now = Run(room, c, 0, 1000);
            Assert.That(room.Phase, Is.EqualTo(MatchPhase.Lobby), "nobody ready yet");
            Assert.That(c.Own.Has, Is.True, "the join's YOUR STATE");
            Assert.That(c.Own.Cuts, Is.EqualTo(1), "the first: a cut");
            Assert.That(c.RoundResetPending, Is.False);
            Assert.That(room.Stepped.Yaw, Is.EqualTo(MatchQuant.Yaw16(1.0)), "the player's look goes to the room");
            Assert.That(room.Stepped.Pitch, Is.EqualTo(MatchQuant.Pitch16(0.3)));
            Assert.That(room.Stepped.Buttons, Is.EqualTo(MatchButtons.Held), "FIRE, ADS, SPRINT and REVIVE held");
            Assert.That(room.Stepped.Hand, Is.EqualTo((byte)MatchKit.Side));
            Assert.That(room.Stepped.Stance, Is.EqualTo((byte)MatchStance.Crouch));
            c.Ready(true);
            now = Run(room, c, now, now + 500);
            Assert.That(room.Phase, Is.EqualTo(MatchPhase.Prep), "round 1's PREP");
            Assert.That(c.View.Phase, Is.EqualTo(MatchPhase.Prep));
            Assert.That(room.MovedSent, Is.EqualTo(1));
            Assert.That(c.Own.MovedByRoom, Is.EqualTo(1));
            Assert.That(c.Own.Cuts, Is.EqualTo(2), "moved by the room: a cut");
            Assert.That(c.Own.X, Is.EqualTo(-23.0), "at map_builder.gd's spawn_a at once");
            Assert.That(c.Own.Y, Is.EqualTo(0.0));
            Assert.That(c.Own.Z, Is.EqualTo(0.0));
            Assert.That(c.Own.OffsetNow, Is.EqualTo(0.0));
            Assert.That(c.RoundResets, Is.EqualTo(1));
            Assert.That(c.Input.Yaw, Is.EqualTo(MatchClient.CargoSpawnAYaw), "the next input ticks look into the hall (team 0: spawn_a_yaw)");
            Assert.That(c.Input.Pitch, Is.EqualTo(0.0), "with pitch 0");
            Assert.That(c.Input.Held, Is.EqualTo((ushort)0), "reset_for_round: ads, sprinting and firing off, the revive stopped");
            Assert.That(c.Input.Stance, Is.EqualTo((byte)MatchStance.Stand), "set_stance(STAND)");
            Assert.That(c.Input.Hand, Is.EqualTo((byte)MatchKit.Gun), "set_loadout: the round's gun (the room's wantHand = current)");
            Assert.That(room.Stepped.Yaw, Is.EqualTo(MatchQuant.Yaw16(-Math.PI * 0.5)), "the room steps that look");
            Assert.That(room.Stepped.Pitch, Is.EqualTo((short)0));
            Assert.That(room.Stepped.Buttons, Is.EqualTo((ushort)0), "and nothing held: no ADS, SPRINT or FIRE taken back into the round");
            Assert.That(room.Stepped.Hand, Is.EqualTo((byte)MatchKit.Gun), "no switch to the sidearm the room's _place did not want");
            Assert.That(room.Stepped.Stance, Is.EqualTo((byte)MatchStance.Stand), "no crouch again after the room stood the fighter up");
            Assert.That(c.RoundResetPending, Is.True);
            Assert.That(c.TakeRoundReset(out double yaw), Is.True, "for the player's own input");
            Assert.That(yaw, Is.EqualTo(-Math.PI * 0.5));
            Assert.That(c.TakeRoundReset(out _), Is.False, "once");
            // the wish changes outside the lobby: nothing goes (the room would answer ERROR NOT_NOW)
            c.Ready(false);
            Run(room, c, now, now + 1500);
            Assert.That(room.Readies, Is.EqualTo(1));
            Assert.That(room.Phase, Is.EqualTo(MatchPhase.Fight), "PREP ended");
            Assert.That(c.View.Phase, Is.EqualTo(MatchPhase.Fight));
            Assert.That(c.Own.X, Is.EqualTo(-23.0), "no stick: it stood");
            Assert.That(c.Own.Cuts, Is.EqualTo(2));
            Assert.That(c.RoundResets, Is.EqualTo(1));
            Honest(room, c);
        }

        [Test]
        public void ARoundsLookIsTheSpawnYawOfTheRoomsOwnMap()
        {
            var yard = new MapData(250, "YARD", 30f, 12f, new GVec3(-23f, 0f, 0f), 0.5, new GVec3(23f, 0f, 0f), 0.5 - Math.PI,
                new GVec3(0f, 0f, 0f), 40f, new GRect2(-30f, -15f, 60f, 30f), new MapBox[0]);
            using (Maps.WithForTests(yard))
            {
                MatchClient c = Joining(out _, out LoopbackRoom room, startOnReady: true);
                room.Map = 250;
                c.Ready(true);
                Run(room, c, 0, 1500);
                Assert.That(c.RoundResets, Is.EqualTo(1), "round 1's place");
                Assert.That(c.TakeRoundReset(out double yaw), Is.True);
                Assert.That(yaw, Is.EqualTo(0.5));
                Assert.That(new[] { c.SpawnAYaw, c.SpawnBYaw }, Is.EqualTo(new[] { 0.5, 0.5 - Math.PI }));
                Honest(room, c);
            }
        }

        [Test]
        public void ARoundsResetOfTheInputKeepsTheStickAndTheView()
        {
            var s = new MatchInputSample {
                MoveX = 0.25, MoveY = -0.5, Yaw = 7.5, Pitch = -0.9, Held = (ushort)(MatchButtons.Held | MatchButtons.Assist),
                Hand = (byte)MatchKit.Fists, Stance = (byte)MatchStance.Prone, ViewTick = 1234.5,
            };
            MatchClient.ResetForRound(ref s, MatchClient.CargoSpawnBYaw);
            Assert.That(s.Yaw, Is.EqualTo(Math.PI * 0.5));
            Assert.That(s.Pitch, Is.EqualTo(0.0));
            Assert.That(s.Held, Is.EqualTo((ushort)0), "ASSIST too: no shot of the round before");
            Assert.That(s.Hand, Is.EqualTo((byte)MatchKit.Gun));
            Assert.That(s.Stance, Is.EqualTo((byte)MatchStance.Stand));
            Assert.That(s.MoveX, Is.EqualTo(0.25), "the stick is the player's thumb now");
            Assert.That(s.MoveY, Is.EqualTo(-0.5));
            Assert.That(s.ViewTick, Is.EqualTo(1234.5), "the frame's render time, the client's");
        }

        /// Frames as Run's, the wish kept as the game's controls keep it while the player asks for nothing (MatchControls'
        /// FollowAsks, before the client's frame): the hand and the stance of the YOUR STATE of the frame before.
        static double Follow(LoopbackRoom room, MatchClient c, double from, double until)
        {
            double now = from;
            for (; now < until; now += FrameMs)
            {
                room.Pump(now);
                if (c.View.HasMe && c.View.Me.Alive)
                {
                    c.Input.Hand = (byte)c.View.Me.Hand;
                    c.Input.Stance = (byte)c.View.Me.Stance;
                }
                c.Frame(now);
            }
            return now;
        }

        [Test]
        public void HandAndStanceTheRoomChangesItselfAreNotTakenBackByInputsFromBefore()
        {
            MatchClient c = Joining(out _, out LoopbackRoom room, startOnReady: true);
            room.OwnHands = room.PickFirst = true;
            c.Ready(true);
            double now = Follow(room, c, 0, 700);
            Assert.That(c.View.Me.AwaitingPick, Is.True, "round 1's PREP: the pick");
            Assert.That(c.Input.Hand, Is.EqualTo((byte)MatchKit.Fists), "the fists in hand till then, and the wish says so");
            // the pick: the inputs on their way are from before it
            room.GiveGun();
            now = Follow(room, c, now, now + 1000);
            Assert.That(room.MeHand, Is.EqualTo(MatchKit.Gun), "the picked gun is in hand");
            Assert.That(room.HandsTaken + room.StancesTaken, Is.EqualTo(0), "no input took it away again");
            Assert.That(room.Phase, Is.EqualTo(MatchPhase.Fight));
            // the player crouches and takes the sidearm; the round ends so, and the next one begins
            Crouched(MatchKit.Side);
            room.EndRound();
            now = Follow(room, c, now, now + 2000);
            Assert.That(c.View.Me.Frozen, Is.True, "the BREAK");
            Assert.That(room.MeStance, Is.EqualTo(MatchStance.Crouch));
            Standing(() => room.StartRound(), "a new round");
            // out while crouched, the round over, the next one
            Crouched(MatchKit.Fists);
            room.Out = true;
            now = Follow(room, c, now, now + 1000);
            Standing(() => room.StartRound(), "a new round after the fighter's end");
            // out, and the next round has a pick
            Crouched(MatchKit.Side);
            room.EndRound();
            now = Follow(room, c, now, now + 500);
            room.StartRound(pick: true);
            now = Follow(room, c, now, now + 500);
            Assert.That(room.MeHand, Is.EqualTo(MatchKit.Fists));
            Standing(room.GiveGun, "a round's pick");
            // knocked, and revived (its hand stays)
            Crouched(MatchKit.Side);
            room.Knock();
            now = Follow(room, c, now, now + 1000);
            Assert.That(c.View.Me.Knocked, Is.True);
            Assert.That(room.MeStance, Is.EqualTo(MatchStance.Prone));
            Standing(room.Revive, "a revive", MatchKit.Side);
            Honest(room, c);

            // the player asks for a crouch and another hand, till the room has them
            void Crouched(MatchKit hand)
            {
                c.Input.Stance = (byte)MatchStance.Crouch;
                c.Input.Hand = (byte)hand;
                now = Run(room, c, now, now + 500);
                Assert.That(room.MeStance, Is.EqualTo(MatchStance.Crouch), "the player's own ask is taken");
                Assert.That(room.MeHand, Is.EqualTo(hand));
                room.HandsTaken = room.StancesTaken = 0;
            }

            // the room's own change, then 2 s in which the player asks for nothing
            void Standing(Action change, string why, MatchKit hand = MatchKit.Gun)
            {
                change();
                now = Follow(room, c, now, now + 2000);
                TestContext.WriteLine(why + ": " + room.MeStance + " with " + room.MeHand + " in hand; inputs changed the stance "
                    + room.StancesTaken + " times, the hand " + room.HandsTaken);
                Assert.That(room.StancesTaken + room.HandsTaken, Is.EqualTo(0), why + ": no input takes the room's change back");
                Assert.That(room.MeStance, Is.EqualTo(MatchStance.Stand), why);
                Assert.That(room.MeHand, Is.EqualTo(hand), why);
            }
        }

        [Test]
        public void TheSticksInputsMoveTheFighterAndItsDrawingFollowsYourStateSmoothly()
        {
            MatchClient c = Joining(out _, out LoopbackRoom room, startOnReady: true);
            c.Ready(true);
            double now = Run(room, c, 0, 1500);
            Assert.That(c.TakeRoundReset(out _), Is.True);
            Assert.That(c.Own.X, Is.EqualTo(-23.0));
            double from = room.MeX;
            // forward, looking where the spawn looks (+X): 2 s at RUN
            c.Input.MoveY = 1;
            double most = 0, bound = LoopbackRoom.RunSpeed * MatchOwnFighter.SmoothMs / 1000;
            int frames = 0, behind = 0;
            now = Run(room, c, now, now + 2000, t =>
            {
                frames++;
                most = Math.Max(most, c.Own.OffsetNow);
                if (c.Own.X < c.Own.TruthX) behind++;
                Assert.That(c.Own.OffsetNow, Is.LessThanOrEqualTo(bound + 1e-3), "never further behind than 100 ms of a run");
            });
            c.Input.MoveY = 0;
            now = Run(room, c, now, now + 600);
            TestContext.WriteLine("run 2 s: the room moved the fighter " + F(room.MeX - from) + " m; the drawing at most "
                + F(most) + " m behind YOUR STATE (100 ms of RUN: " + F(bound) + " m), behind it on " + behind + " of " + frames + " frames");
            Assert.That(room.MeX - from, Is.EqualTo(120 * LoopbackRoom.RunSpeed / 60).Within(4 * LoopbackRoom.RunSpeed / 60),
                "the room stepped the 120 ticks of stick (give or take the edges' missing ticks and the clock's 2 %)");
            Assert.That(room.MeZ, Is.EqualTo(0.0).Within(1e-9), "straight along +X: the spawn's look");
            Assert.That(most, Is.GreaterThan(0.3), "the drawing smooths each snapshot's step");
            Assert.That(c.Own.Corrections, Is.GreaterThan(50));
            Assert.That(c.Own.Cuts, Is.EqualTo(2), "no cut while running");
            // stopped: settled exactly on the room's YOUR STATE
            Assert.That(c.Own.OffsetNow, Is.EqualTo(0.0));
            Assert.That(c.Own.TruthX, Is.EqualTo((double)(float)room.MeX), "the room's number, as YOUR STATE's f32 carries it");
            Assert.That(c.Own.X, Is.EqualTo(c.Own.TruthX));
            // (z: the room's look is a 16-bit yaw, -PI/2 as 3PI/2, whose cosine is -1.8e-16 and not 0)
            Assert.That(c.Own.TruthZ, Is.EqualTo((double)(float)room.MeZ));
            Assert.That(c.Own.Z, Is.EqualTo(c.Own.TruthZ));
            Honest(room, c);
        }

        [Test]
        public void TheOtherIsDrawnWhereTheRoomHadItAtTheViewEachInputCarriesAndAHiddenEnemyIsNeverGuessed()
        {
            MatchClient c = Joining(out _, out LoopbackRoom room);
            double now = Run(room, c, 0, 1000);
            var renders = new List<double>();
            int drawn = 0, interpolated = 0, views = 0;
            double worst = 0, newestView = double.NaN;
            Action<double> check = t =>
            {
                double r = c.Others.RenderTick;
                // the INPUTs the room took this frame were sent on the frames before: the view of each one's first
                // tick is the render time of the frame that tick was sampled on, to the nearest 1/256 tick
                if (!double.IsNaN(room.LastView) && !room.LastView.Equals(newestView) && renders.Count >= 3)
                {
                    newestView = room.LastView;
                    bool found = false;
                    for (int k = Math.Max(0, renders.Count - 3); k < renders.Count; k++)
                        if (Math.Abs(renders[k] - newestView) <= 1.0 / 512 + 1e-9) found = true;
                    Assert.That(found, Is.True, "the view " + F(newestView) + " is a render time the phone drew at");
                    views++;
                }
                renders.Add(r);
                if (c.Others.Count == 0) return;
                drawn++;
                MatchShownFighter f = c.Others[0];
                Assert.That(f.Slot, Is.EqualTo(1));
                LoopbackRoom.OtherAt((long)Math.Floor(r), out double x0, out _, out double z0);
                LoopbackRoom.OtherAt((long)Math.Floor(r) + 1, out double x1, out _, out _);
                double x = x0 + (x1 - x0) * (r - Math.Floor(r));
                worst = Math.Max(worst, Math.Abs(f.X - x));
                Assert.That(f.X, Is.EqualTo(x).Within(1.0 / 64), "where the room had it at the render time (pos16 steps)");
                Assert.That(f.Z, Is.EqualTo(z0).Within(1.0 / 128));
                Assert.That(f.Yaw, Is.EqualTo(Math.PI * 0.5).Within(Math.PI / 32768));
                if (f.How == MatchShownHow.Interpolated) interpolated++;
            };
            now = Run(room, c, now, now + 3000, check);
            TestContext.WriteLine("the other drawn on " + drawn + " frames, " + interpolated + " of them between two snapshots; at most "
                + F(worst) + " m from where the room had it; " + views + " INPUTs' views checked");
            Assert.That(drawn, Is.GreaterThan(170));
            Assert.That(interpolated, Is.GreaterThan(drawn * 9 / 10));
            Assert.That(views, Is.GreaterThan(80));
            // hidden from now on (INTEREST): drawn only up to its last snapshot, then gone, and never guessed after
            room.OtherShown = false;
            uint last = (uint)room.Tick;
            last -= (uint)(last % room.SnapEvery);
            double gone = double.NaN;
            now = Run(room, c, now, now + 1500, t =>
            {
                double r = c.Others.RenderTick;
                if (c.Others.Count > 0)
                {
                    Assert.That(double.IsNaN(gone), Is.True, "never drawn again");
                    Assert.That(r, Is.LessThan(last + room.SnapEvery), "never past the snapshot that left it out");
                }
                else if (double.IsNaN(gone)) gone = t;
            });
            Assert.That(gone, Is.Not.NaN, "gone");
            Assert.That(c.Others.Count, Is.EqualTo(0));
            room.OtherShown = true;
            Run(room, c, now, now + 500);
            Assert.That(c.Others.Count, Is.EqualTo(1), "drawn again once the room sends it again");
            Honest(room, c);
        }

        [Test]
        public void AKickEndsTheSocketTheInputClockAndEverySend()
        {
            MatchClient c = Joining(out LoopbackNet net, out LoopbackRoom room);
            c.Ready(true);
            double now = Run(room, c, 0, 1500);
            Assert.That(c.Clock.Running, Is.True);
            room.Kick(MatchKick.Replaced);
            now = Run(room, c, now, now + 100);
            Assert.That(c.Socket.End, Is.EqualTo(MatchSocketEnd.Kicked));
            Assert.That(c.Socket.Kick, Is.EqualTo(MatchKick.Replaced));
            Assert.That(c.View.Kick, Is.EqualTo(MatchKick.Replaced), "the view is told (the close code is the KICK)");
            Assert.That(c.Clock.Running, Is.False, "no input tick is due any more");
            int sent = net.Last.Sent.Count;
            c.Press(MatchButtons.Jump);
            c.Ready(false);
            Run(room, c, now, now + 2000);
            Assert.That(net.Last.Sent.Count, Is.EqualTo(sent), "nothing more is sent");
            Assert.That(c.Packer.PressesWaiting(MatchButtons.Jump), Is.EqualTo(0), "a press no input clock can carry is dropped");
            Assert.That(c.Packer.PressesDropped, Is.GreaterThanOrEqualTo(1));
            Assert.That(c.Socket.SendsRefused + c.Socket.InputsRefused, Is.EqualTo(0), "nor tried");
            Assert.That(net.Links.Count, Is.EqualTo(1), "no new socket of its own (reconnects are the session's: STEP 3c)");
        }

        [Test]
        public void ANewMatchOnANewSocketKeepsNothingOfTheOneBefore()
        {
            MatchClient c = Joining(out LoopbackNet net, out LoopbackRoom room, startOnReady: true);
            c.Ready(true);
            double now = Run(room, c, 0, 2000);
            Assert.That(c.Own.MovedByRoom, Is.EqualTo(1));
            Assert.That(c.Clock.Running, Is.True);
            c.Press(MatchButtons.Reload);                   // (waiting for the next tick when the match is left)
            Assert.That(c.Packer.PressesWaiting(MatchButtons.Reload), Is.EqualTo(1));
            LoopbackLink first = net.Last;
            // the same client plays the next match (its sockets come from the factory it was made with: the loopback here,
            // whose room takes the new socket as its slot's); the room before hears the phone leave its socket
            Assert.That(c.Begin(LoopbackRoom.Url, LoopbackRoom.Ticket, now), Is.EqualTo(MatchConnect.Ok));
            Assert.That(first.PhoneClosed, Is.True, "the socket before closed with a close frame the room hears");
            Assert.That(net.Links.Count, Is.EqualTo(2), "a new socket");
            Assert.That(c.View.HasWelcome || c.View.HasRound || c.View.HasMe || c.Own.Has, Is.False, "nothing of the match before");
            Assert.That(c.WantReady, Is.False, "the wish too");
            Assert.That(c.Frames + c.ReadiesSent + c.MessagesRead + c.RoundResets, Is.EqualTo(0));
            Assert.That(c.Clock.Welcomed, Is.False);
            Assert.That(c.Packer.PressesWaiting(MatchButtons.Reload), Is.EqualTo(0));
            Assert.That(c.TakeRoundReset(out _), Is.False);
            Assert.That(c.Input.Yaw, Is.EqualTo(0.0));
            Run(room, c, now, now + 1500);
            Assert.That(c.View.HasWelcome && c.View.HasMe, Is.True, "the new socket's WELCOME and YOUR STATE");
            Assert.That(c.Own.Cuts, Is.EqualTo(1));
            Assert.That(room.Welcomes, Is.EqualTo(2), "the room let the new socket in");
            Assert.That(room.Kicks, Is.Empty, "the socket before was gone first: no REPLACED");
            Assert.That(c.Socket.Connects, Is.EqualTo(2));
            Assert.That(c.Socket.IsOpen, Is.True);
        }

        [Test]
        public void AWayBackIntoTheSameRoundKeepsThePlayersInputAndOneIntoALaterRoundResetsIt()
        {
            MatchClient c = Joining(out LoopbackNet net, out LoopbackRoom room, startOnReady: true);
            room.FreshMoves = true;
            double now = Run(room, c, 0, 500);
            Assert.That(c.RoundResets, Is.EqualTo(1), "the first socket's first YOUR STATE: where the match puts the fighter");
            Assert.That(c.TakeRoundReset(out _), Is.True);
            // the lobby: a line lost and back keeps the look too
            c.Input.Yaw = 0.7;
            Back(100);
            Kept(1, "in the lobby");
            c.Ready(true);
            now = Run(room, c, now, now + 1500);
            Assert.That(room.Phase, Is.EqualTo(MatchPhase.Fight));
            Assert.That(c.RoundResets, Is.EqualTo(2), "round 1's place");
            Assert.That(c.TakeRoundReset(out _), Is.True);

            // in the fight: the player looks at someone, crouched, the sidearm in hand, FIRE and ADS held
            Playing();
            now = Run(room, c, now, now + 300);
            Back(100);
            Kept(2, "in the fight");
            Assert.That(room.Stepped.Yaw, Is.EqualTo(MatchQuant.Yaw16(2.0)), "the room steps the player's look on");
            Assert.That(room.Stepped.Buttons, Is.EqualTo((ushort)(MatchButtons.Fire | MatchButtons.Ads)), "FIRE and ADS still held");
            Assert.That(room.Stepped.Hand, Is.EqualTo((byte)MatchKit.Side));
            Assert.That(room.Stepped.Stance, Is.EqualTo((byte)MatchStance.Crouch));

            // away while the round ends, and back in its break: nothing moved
            Back(1000, room.EndRound);
            Kept(2, "the break of the same round");
            // away while the next round begins: its place
            Back(1000, () => room.StartRound());
            Assert.That(c.View.Round.Round, Is.EqualTo(2));
            Assert.That(c.RoundResets, Is.EqualTo(3), "a round began meanwhile: the fighter is at its spawn");
            Assert.That(c.TakeRoundReset(out double yaw), Is.True);
            Assert.That(yaw, Is.EqualTo(MatchClient.CargoSpawnAYaw));
            Assert.That(c.Input.Yaw, Is.EqualTo(MatchClient.CargoSpawnAYaw));
            Assert.That(c.Input.Held, Is.EqualTo((ushort)0));
            Assert.That(c.Input.Stance, Is.EqualTo((byte)MatchStance.Stand));
            Assert.That(c.Input.Hand, Is.EqualTo((byte)MatchKit.Gun));
            // and a round of the socket's own after it, as ever
            now = Run(room, c, now, now + 1500);
            Playing();
            room.EndRound();
            now = Run(room, c, now, now + 500);
            room.StartRound();
            now = Run(room, c, now, now + 500);
            Assert.That(c.RoundResets, Is.EqualTo(4), "round 3, told on the socket");
            Assert.That(c.Input.Yaw, Is.EqualTo(MatchClient.CargoSpawnAYaw));
            // the room's host restarts in its fight: the round begins again
            now = Run(room, c, now, now + 1500);
            Assert.That(c.View.Phase, Is.EqualTo(MatchPhase.Fight));
            Playing();
            now = Run(room, c, now, now + 300);
            room.RestartFromSave(200);
            now = Run(room, c, now, now + 200);
            Assert.That(c.Socket.End, Is.EqualTo(MatchSocketEnd.Restart));
            Assert.That(c.Socket.Connect(LoopbackRoom.Url, LoopbackRoom.Ticket, now), Is.EqualTo(MatchConnect.Ok));
            now = Run(room, c, now, now + 500);
            Assert.That(c.View.Round.Round, Is.EqualTo(3), "the same round");
            Assert.That(c.View.Phase, Is.EqualTo(MatchPhase.Prep), "from its start");
            Assert.That(c.RoundResets, Is.EqualTo(5), "so the fighter is at its spawn");
            Assert.That(c.Input.Yaw, Is.EqualTo(MatchClient.CargoSpawnAYaw));
            Assert.That(c.Input.Held, Is.EqualTo((ushort)0));
            Assert.That(room.Kicks, Is.All.EqualTo(MatchKick.Replaced), "the cut sockets' only: the phone never read one");

            void Playing()
            {
                c.Input = new MatchInputSample {
                    Yaw = 2.0, Pitch = -0.2, Held = (ushort)(MatchButtons.Fire | MatchButtons.Ads),
                    Hand = (byte)MatchKit.Side, Stance = (byte)MatchStance.Crouch,
                };
            }

            // the line is cut, the phone away for `ms` (`meanwhile` in its middle), then the same client on a new socket
            void Back(double ms, Action meanwhile = null)
            {
                int welcomes = room.Welcomes;
                net.Last.Cut();
                now = Run(room, c, now, now + ms * 0.5);
                Assert.That(c.Socket.End, Is.EqualTo(MatchSocketEnd.Dropped));
                meanwhile?.Invoke();
                now = Run(room, c, now, now + ms * 0.5);
                Assert.That(c.Socket.Connect(LoopbackRoom.Url, LoopbackRoom.Ticket, now), Is.EqualTo(MatchConnect.Ok));
                now = Run(room, c, now, now + 500);
                Assert.That(room.Welcomes, Is.EqualTo(welcomes + 1), "the slot taken back");
                Assert.That(c.Clock.Running, Is.True);
            }

            void Kept(int resets, string when)
            {
                double yaw = when == "in the lobby" ? 0.7 : 2.0;
                Assert.That(c.RoundResets, Is.EqualTo(resets), when + ": no new round, so nothing of the player's input is reset");
                Assert.That(c.RoundResetPending, Is.False, when);
                Assert.That(c.Input.Yaw, Is.EqualTo(yaw), when + ": the look stays where the player looks");
                if (when == "in the lobby") return;
                Assert.That(c.Input.Pitch, Is.EqualTo(-0.2), when);
                Assert.That(c.Input.Held, Is.EqualTo((ushort)(MatchButtons.Fire | MatchButtons.Ads)), when);
                Assert.That(c.Input.Stance, Is.EqualTo((byte)MatchStance.Crouch), when);
                Assert.That(c.Input.Hand, Is.EqualTo((byte)MatchKit.Side), when);
            }
        }

        // ------------------------------------------------------------------------------------- no allocation

        /// A peer that allocates nothing: hands over arrays put in a ring, copies what is sent into one buffer, and keeps
        /// the phone_time of the newest PING sent (for the PONG that answers it).
        sealed class QuietPeer : IWebSocketPeer
        {
            readonly byte[][] ring = new byte[16][];
            int head, count;
            public readonly byte[] Out = new byte[2048];
            public long Frames;
            public bool PingWaiting;
            public uint PingTime;

            public string[] SupportedProtocols { get; set; }
            public string[] HandshakeHeaders { get; set; }
            public double HeartbeatInterval { get; set; }
            public int InboundBufferSize { get; set; }
            public int OutboundBufferSize { get; set; }
            public int MaxQueuedPackets { get; set; }
            public int ConnectToUrl(string url) => 0;
            public void Poll() { }
            public WsState GetReadyState() => WsState.Open;
            public int GetAvailablePacketCount() => count;
            public byte[] GetPacket()
            {
                byte[] p = ring[head];
                head = (head + 1) % ring.Length;
                count--;
                return p;
            }
            public void Put(byte[] p)
            {
                ring[(head + count) % ring.Length] = p;
                count++;
            }
            public int Send(byte[] data)
            {
                Buffer.BlockCopy(data, 0, Out, 0, data.Length);
                Frames++;
                if (data[0] == ClientMsg.Ping)
                {
                    PingWaiting = true;
                    PingTime = (uint)(data[1] | data[2] << 8 | data[3] << 16 | data[4] << 24);
                }
                return 0;
            }
            public int GetCurrentOutboundBufferedAmount() => 0;
            public void Close(int code = 1000, string reason = "") { }
            public int GetCloseCode() => -1;
            public string GetCloseReason() => "";
            public string GetSelectedProtocol() => "";
            public int GetHandshakeStatus() => 0;
        }

        sealed class QuietNet : INetFactory
        {
            public readonly QuietPeer Peer = new QuietPeer();
            public IWebSocketPeer NewWebSocket() => Peer;
            public IUdpPeer NewUdp() => throw new NotSupportedException();
        }

        static void U32(byte[] b, int at, uint v)
        {
            b[at] = (byte)v;
            b[at + 1] = (byte)(v >> 8);
            b[at + 2] = (byte)(v >> 16);
            b[at + 3] = (byte)(v >> 24);
        }

        static long Allocated(Action body, int times)
        {
            body();
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < times; i++) body();
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }

        [Test, Category("NotOnThePhone")]   // (IL2CPP counts no thread's allocations)
        public void NothingIsAllocatedPerFrame()
        {
            // A 1 v 1 at 60 FPS: a SNAPSHOT every other tick (YOUR STATE moving, the other walking), the room's PING every
            // second, a PONG to each of the clock's PINGs; the client's whole frame (the socket, the clock, the view and the
            // others drawn, the INPUTs packed and sent, the own fighter smoothed).
            var net = new QuietNet();
            var c = new MatchClient(net);
            Assert.That(c.Begin("wss://match.example.test/v1/match/q-quiet", LoopbackRoom.Ticket, 0), Is.EqualTo(MatchConnect.Ok));
            const uint WelcomeTick = 100;
            var m = new MatchRoomMessage();
            m.Type = RoomMsg.Welcome;
            m.Welcome.Proto = MatchProtocol.Proto;
            m.Welcome.Numbers = MatchProtocol.Numbers;
            m.Welcome.Mode = (byte)MatchMode.Solo;
            m.Welcome.Map = MatchProtocol.MapCargoCage;
            m.Welcome.TickHz = MatchProtocol.TickHz;
            m.Welcome.SnapEvery = 2;
            m.Welcome.InputBatch = 2;
            m.Welcome.MaxPlayers = 2;
            m.Welcome.Tick = WelcomeTick;
            m.Welcome.Rounds = 2;
            m.Welcome.Hp = 200;
            m.Welcome.Speed = 100;
            m.Welcome.Jump = 100;
            byte[] welcome = MatchCodec.EncodeRoom(m);
            m.Clear();
            m.Type = RoomMsg.Snapshot;
            m.Snapshot.Tick = WelcomeTick;
            m.Snapshot.AckSeq = MatchProtocol.NoSeq;
            m.Snapshot.Queue = 2;
            m.Snapshot.Phase = (byte)MatchPhase.Fight;
            m.Snapshot.Me.Flags = MeFlags.Alive | MeFlags.OnFloor;
            m.Snapshot.Me.Hp = 2000;
            m.Snapshot.OtherCount = 1;
            m.Snapshot.Others[0] = new MatchOther { Slot = 1, Flags = (ushort)(OtherFlags.Seen | OtherFlags.OnFloor), Hp = 200 };
            byte[] snapshot = MatchCodec.EncodeRoom(m);
            const int TickAt = 1, AckAt = 5, MeXAt = 11, OtherXAt = 11 + MatchProtocol.MeBytes + 1 + 1;
            m.Clear();
            m.Type = RoomMsg.Ping;
            byte[] ping = MatchCodec.EncodeRoom(m);
            byte[] pong = new byte[MatchProtocol.RoomPongBytes];
            pong[0] = RoomMsg.Pong;
            Assert.That(snapshot[OtherXAt - 1], Is.EqualTo(1), "the other's slot byte, then its x");
            net.Peer.Put(welcome);
            uint tick = WelcomeTick;
            double now = 0;
            int frame = 0;
            Action one = () =>
            {
                frame++;
                now += FrameMs;
                tick++;
                if (tick % 2 == 0)
                {
                    U32(snapshot, TickAt, tick);
                    U32(snapshot, AckAt, tick - WelcomeTick - 1);       // (seq s is stepped on tick s + D, D = 101)
                    U32(snapshot, MeXAt, (uint)BitConverter.SingleToInt32Bits((frame % 600) * 0.05f));
                    short x = (short)((frame % 300) * 2);
                    snapshot[OtherXAt] = (byte)x;
                    snapshot[OtherXAt + 1] = (byte)(x >> 8);
                    net.Peer.Put(snapshot);
                }
                if (net.Peer.PingWaiting)
                {
                    net.Peer.PingWaiting = false;
                    U32(pong, 1, net.Peer.PingTime);
                    U32(pong, 5, tick);
                    net.Peer.Put(pong);
                }
                if (frame % 60 == 0)
                {
                    U32(ping, 1, (uint)frame);
                    net.Peer.Put(ping);
                }
                if (frame % 90 == 0) c.Press(MatchButtons.Jump);
                c.Input.MoveY = (frame / 120) % 2;
                c.Input.Yaw = frame * 0.001;
                c.Frame(now);
            };
            for (int i = 0; i < 600; i++) one();
            Assert.That(c.Clock.Running, Is.True, "the input clock runs");
            Assert.That(c.Packer.InputsSent, Is.GreaterThan(100));
            Assert.That(c.Others.Count, Is.EqualTo(1));
            long probe = Allocated(() => sink = new byte[1024], 4);
            if (probe >= 4 * 1024)
            {
                Assert.That(Allocated(one, 10000), Is.EqualTo(0), "bytes allocated by 10000 frames");
            }
            else
            {
#if UNITY_5_3_OR_NEWER
                // Unity's Mono counts no thread's bytes: the Test Framework's GC.Alloc recorder does (MatchOthersTests).
                TestContext.WriteLine("GC.GetAllocatedBytesForCurrentThread counted " + probe.ToString(CultureInfo.InvariantCulture)
                    + " of 4096 bytes: Unity's GC.Alloc recorder measures instead");
                Assert.That(() => { sink = new byte[1024]; }, UnityEngine.TestTools.Constraints.Is.AllocatingGCMemory(), "Unity's GC.Alloc recorder, given a 1 KB array");
                Assert.That(() => { for (int i = 0; i < 10000; i++) one(); }, UnityEngine.TestTools.Constraints.ConstraintExtensions.AllocatingGCMemory(Is.Not), "10000 frames");
#else
                Assert.Fail("GC.GetAllocatedBytesForCurrentThread counted " + probe.ToString(CultureInfo.InvariantCulture) + " of 4096 bytes on this runtime");
#endif
            }
            // (and the frames did what a match's do)
            Assert.That(c.Socket.IsOpen, Is.True);
            Assert.That(c.Socket.PingsAnswered, Is.GreaterThan(150));
            Assert.That(c.Clock.Pongs, Is.GreaterThan(70));
            Assert.That(c.Packer.InputsSent, Is.GreaterThan(5000));
            Assert.That(c.Packer.PressesSent, Is.GreaterThan(100));
            Assert.That(c.Own.Corrections, Is.GreaterThan(2000));
            Assert.That(c.Others.Count, Is.EqualTo(1));
            Assert.That(c.Socket.RefusedMessages + c.Socket.SendsRefused + c.Socket.SendsFailed + c.Socket.InputsRefused, Is.EqualTo(0));
        }
    }
}
