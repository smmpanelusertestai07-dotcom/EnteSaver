// Tests only: Assets/WolfArena/Tests/Net.Protocol/Match/MatchOwnShotTests.cs. The player's own shots, shown ahead of the room's
// word (MatchClient's THE OWN SHOTS, MatchOwnShots in MatchPrediction.cs). The phone's own client on a line with a way each side
// plays against the loopback room, whose fighter and gun a referee of the test's own plays by the room's rules (the prediction's,
// which are the room's: MatchPredictionGoldenTests), stepped with the ticks the room steps, late or missing ones as the room has
// them, and told as the room tells them: in YOUR STATE, and each shot in a SHOT. Held here:
// - a shot is told (ShotPredicted) in the frame its trigger leaves in, on that input tick, a round trip and more before the
//   room's SHOT; the SHOT finds it shown (TakeShown) with its own tick, and it is never told again;
// - every shot of a held trigger once, for each kind of gun, on a line that is quick, slow or swings, also after a reload whose last
//   moment the wire gives as 0 (the magazine still empty: no reload begins over again);
// - a trigger that reaches the room late is the same shot later, not another one;
// - one the room never made is told as refused, once; after two in a row the next wait for the room's word, until it tells one;
// - what the aim keeps of the kick is in the very next input tick, also in the second one of a frame at 30 FPS;
// - the bolt action's scope stays up in the ticks until the room told the shot, so a late one still has it; no other gun's does;
// - a new round and a new socket forget the ones that wait; without a prediction nothing is told ahead;
// - nothing allocated.
using System;
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Core.Rules.Combat;
using WolfArena.Core.Rules.Motion;
using WolfArena.Net.Protocol.Match;

namespace WolfArena.Net.Protocol.Tests.Match
{
    [Category("Golden")]
    public class MatchOwnShotTests
    {
        static object sink;

        static byte Gun(string id) => (byte)MatchProtocol.WeaponIds.IndexOf(id);

        static string F(double v) => v.ToString("0.0", CultureInfo.InvariantCulture);

        // a floor 120 m square, its top at y = 0 (the world's layer)
        internal static MotionWorld Floor()
        {
            var w = new MotionWorld();
            w.AddBox(new GVec3(0f, -0.5f, 0f), new GVec3(60f, 0.5f, 60f), 0f);
            return w;
        }

        internal static MatchWelcome Welcome() => new MatchWelcome {
            Proto = 1, Map = MatchProtocol.MapCargoCage, TickHz = 60, SnapEvery = 2, InputBatch = 2, Hp = 200, Speed = 100, Jump = 100,
        };

        // The way between the phone and the room: Way ms each side and up to Swing more, in order.
        sealed class Line : INetFactory
        {
            readonly LoopbackNet net;
            readonly Random random = new Random(7);
            Peer last;
            public double Now, Way, Swing;

            public Line(LoopbackNet net) => this.net = net;
            public IWebSocketPeer NewWebSocket() => last = new Peer(this, net.NewWebSocket());
            public IUdpPeer NewUdp() => null;
            public double At() => Now + Way + Swing * random.NextDouble();
            public void Deliver() => last?.Deliver();
        }

        sealed class Peer : IWebSocketPeer
        {
            readonly Line line;
            readonly IWebSocketPeer end;
            readonly Queue<KeyValuePair<double, byte[]>> up = new Queue<KeyValuePair<double, byte[]>>(), down = new Queue<KeyValuePair<double, byte[]>>();
            double upLast, downLast;

            public Peer(Line line, IWebSocketPeer end)
            {
                this.line = line;
                this.end = end;
            }

            public string[] SupportedProtocols { get => end.SupportedProtocols; set => end.SupportedProtocols = value; }
            // (these two are in the interface from the next batch on, for the relay's sign-in: a match's line has none)
            public string[] HandshakeHeaders { get; set; }
            public int GetHandshakeStatus() => 0;
            public double HeartbeatInterval { get => end.HeartbeatInterval; set => end.HeartbeatInterval = value; }
            public int InboundBufferSize { get => end.InboundBufferSize; set => end.InboundBufferSize = value; }
            public int OutboundBufferSize { get => end.OutboundBufferSize; set => end.OutboundBufferSize = value; }
            public int MaxQueuedPackets { get => end.MaxQueuedPackets; set => end.MaxQueuedPackets = value; }
            public int ConnectToUrl(string url) => end.ConnectToUrl(url);

            public void Deliver()
            {
                while (up.Count > 0 && up.Peek().Key <= line.Now) end.Send(up.Dequeue().Value);
            }

            public void Poll()
            {
                end.Poll();
                while (end.GetAvailablePacketCount() > 0)
                    down.Enqueue(new KeyValuePair<double, byte[]>(downLast = Math.Max(downLast, line.At()), end.GetPacket()));
            }

            public WsState GetReadyState() => end.GetReadyState();

            public int GetAvailablePacketCount()
            {
                int n = 0;
                foreach (KeyValuePair<double, byte[]> p in down)
                {
                    if (p.Key > line.Now) break;
                    n++;
                }
                return n;
            }

            public byte[] GetPacket() => down.Dequeue().Value;

            public int Send(byte[] data)
            {
                up.Enqueue(new KeyValuePair<double, byte[]>(upLast = Math.Max(upLast, line.At()), (byte[])data.Clone()));
                return 0;
            }

            public int GetCurrentOutboundBufferedAmount() => 0;
            public void Close(int code = 1000, string reason = "") => end.Close(code, reason);
            public int GetCloseCode() => end.GetCloseCode();
            public string GetCloseReason() => end.GetCloseReason();
            public string GetSelectedProtocol() => end.GetSelectedProtocol();
        }

        // What the game's view hears of the player's own shots, and when.
        struct Heard
        {
            public MatchOwnShot Shot;
            public double At;
            public bool Before;         // (a SHOT of the room's: it was shown already)
            public uint Seq;
        }

        sealed class Fight
        {
            public readonly LoopbackRoom Room;
            public readonly MatchReferee Referee;
            public readonly Line Line;
            public readonly MatchClient Client;
            public double Now, FrameMs;
            public MatchInputSample Wish;
            /// What the aim keeps of each kick (radians), as MatchControls.OwnShot puts it in; and the scope down after it.
            public double Kick;
            public bool DropsScope;
            public readonly List<Heard> Shown = new List<Heard>(), Told = new List<Heard>(), Refused = new List<Heard>();

            public Fight(string gun, double way, double swing = 0, double fps = 60, bool predict = true)
            {
                var net = new LoopbackNet();
                Room = new LoopbackRoom(net) { StartOnReady = true, OtherShown = false };
                Referee = new MatchReferee(Room, Gun(gun));
                Line = new Line(net) { Way = way, Swing = swing };
                Client = new MatchClient(Line, predict ? new MatchPrediction(Floor()) : null) { AllowLocalWs = true };
                FrameMs = 1000 / fps;
                Client.ShotPredicted += (in MatchOwnShot s) => {
                    Assert.That(s.Seq, Is.EqualTo(Client.Packer.LastSeq), "told on the tick that leaves now");
                    Shown.Add(new Heard { Shot = s, At = Now, Seq = s.Seq });
                    Wish.Pitch += Kick;
                    Client.Input.Pitch += Kick;
                    if (DropsScope) Wish.Held = (ushort)(Wish.Held & ~MatchButtons.Ads);
                };
                Client.ShotRefused += (in MatchOwnShot s) => Refused.Add(new Heard { Shot = s, At = Now, Seq = s.Seq });
                Client.View.Shot += (in MatchShot e) => {
                    if (!e.Mine) return;
                    bool before = Client.TakeShown(in e, out uint seq, out MatchOwnShot shown);
                    Told.Add(new Heard { Shot = shown, At = Now, Before = before, Seq = seq });
                };
                Assert.That(Client.Begin(LoopbackRoom.Url, LoopbackRoom.Ticket, 0), Is.EqualTo(MatchConnect.Ok));
                Client.Ready(true);
                Frames(6000 / FrameMs);
                Assert.That(Client.View.Phase, Is.EqualTo(MatchPhase.Fight));
                Assert.That(Client.Own.Predicted, Is.EqualTo(predict));
            }

            public void Frames(double n)
            {
                for (; n > 0; n--)
                {
                    Now += FrameMs;
                    Line.Now = Now;
                    Line.Deliver();
                    Room.Pump(Now);
                    if (Client.TakeRoundReset(out double yaw)) MatchClient.ResetForRound(ref Wish, yaw);
                    Client.Input = Wish;
                    Client.Frame(Now);
                }
            }

            public void Trigger(bool on) =>
                Wish.Held = (ushort)(on ? Wish.Held | MatchButtons.Fire : Wish.Held & ~MatchButtons.Fire);

            /// A tap, and the frames until a tick took it (at most three at any rate of frames).
            public void Tap()
            {
                Client.Press(MatchButtons.Fire);
                for (int i = 0; i < 3 && Client.Packer.TapWaiting; i++) Frames(1);
                Assert.That(Client.Packer.TapWaiting, Is.False);
            }

            /// Every shot of the room's was shown before it was told, once, and none was shown that it did not make.
            public void OneForOne()
            {
                TestContext.WriteLine(Referee.Shots.Count + " shots in the room; " + Shown.Count + " shown, "
                    + Client.OwnShots.Moved + " of them moved, " + Refused.Count + " refused; the first shown " + Early(0) + " ms ahead of the SHOT, the last "
                    + Early(Math.Min(Told.Count, Shown.Count) - 1));
                Assert.That(Told.Count, Is.EqualTo(Referee.Shots.Count), "every SHOT came");
                Assert.That(Shown.Count, Is.EqualTo(Referee.Shots.Count), "each shot shown once");
                Assert.That(Refused, Is.Empty);
                Assert.That(Client.OwnShots.Count, Is.EqualTo(0), "none waits");
                for (int i = 0; i < Told.Count; i++)
                {
                    Assert.That(Told[i].Before, Is.True, "SHOT " + i + ": shown before");
                    Assert.That(Told[i].Seq, Is.EqualTo((uint)Referee.Shots[i]), "SHOT " + i + ": on its own input tick");
                    Assert.That(Told[i].Shot.Id, Is.EqualTo(Shown[i].Shot.Id), "SHOT " + i + ": the one shown");
                    Assert.That(Told[i].At, Is.GreaterThan(Shown[i].At));
                }
            }

            string Early(int i) => i >= 0 ? F(Told[i].At - Shown[i].At) : "-";
        }

        [TestCase(15.0)]
        [TestCase(45.0)]
        [TestCase(90.0)]
        public void AShotIsToldInTheFrameItsTriggerLeavesInAndOnce(double way)
        {
            var f = new Fight("ar", way);
            double pressed = f.Now;
            f.Tap();
            Assert.That(f.Shown.Count, Is.EqualTo(1), "shown as the trigger leaves");
            Assert.That(f.Shown[0].At, Is.LessThanOrEqualTo(pressed + 2 * f.FrameMs + 0.001));
            Assert.That(f.Shown[0].Shot.Weapon, Is.EqualTo(Gun("ar")));
            Assert.That(f.Shown[0].Shot.Line.At.x, Is.EqualTo((float)f.Room.SpawnX).Within(0.01f), "with the line it was aimed along");
            Assert.That(f.Client.OwnShots.Count, Is.EqualTo(1));
            f.Frames(90);
            f.OneForOne();
            Assert.That(f.Told[0].At - f.Shown[0].At, Is.GreaterThan(2 * way), "the room's word: a round trip later, and the queue");
            Assert.That(f.Client.OwnShots.ToldNew, Is.EqualTo(0));
            Assert.That(f.Client.OwnShots.Moved, Is.EqualTo(0));
        }

        [TestCase("ar", 40.0, 0.0, 60.0)]
        [TestCase("smg", 25.0, 0.0, 30.0)]
        [TestCase("lever", 40.0, 0.0, 60.0)]
        [TestCase("sg", 60.0, 0.0, 90.0)]
        [TestCase("sniper", 40.0, 0.0, 60.0)]
        [TestCase("ar", 40.0, 25.0, 60.0)]
        [TestCase("smg", 60.0, 40.0, 45.0)]
        [TestCase("pistol", 20.0, 60.0, 60.0)]
        public void EveryShotOfAHeldTriggerIsShownOnceAheadOfTheRoomsWord(string gun, double way, double swing, double fps)
        {
            var f = new Fight(gun, way, swing, fps);
            f.Trigger(true);
            f.Frames(5 * fps);                      // (an empty magazine and its reload among them)
            f.Trigger(false);
            f.Frames(fps);
            Assert.That(f.Referee.Shots.Count, Is.GreaterThan(1));
            f.OneForOne();
        }

        [TestCase(8)]
        [TestCase(11)]
        [TestCase(16)]
        public void ATriggerThatReachesTheRoomLateIsTheSameShotLater(int held)
        {
            var f = new Fight("bizon", 40);         // (ten shots a second: more of them are on the way when the first is told)
            f.Room.Hold = true;                     // the line holds what the phone sends (one packet lost)
            f.Frames(2);
            f.Trigger(true);
            f.Frames(held - 2);
            f.Room.Hold = false;
            f.Frames(40);
            f.Trigger(false);
            f.Frames(90);
            Assert.That(f.Room.Late, Is.GreaterThan(0), "(ticks came late)");
            Assert.That(f.Client.OwnShots.Moved, Is.GreaterThan(0));
            Assert.That(f.Referee.Shots[0], Is.GreaterThan(f.Shown[0].Seq), "the room fired later than it was pressed");
            f.OneForOne();
        }

        [Test]
        public void AShotTheRoomNeverMadeIsToldAsRefusedOnce()
        {
            var f = new Fight("ar", 45);
            bool deaf = true;
            f.Referee.Deaf = seq => deaf;
            f.Tap();
            Assert.That(f.Shown.Count, Is.EqualTo(1));
            f.Frames(20);
            Assert.That(f.Refused, Is.Empty, "it may still come late");
            f.Frames(60);
            Assert.That(f.Told, Is.Empty);
            Assert.That(f.Refused.Count, Is.EqualTo(1));
            Assert.That(f.Refused[0].Shot.Id, Is.EqualTo(f.Shown[0].Shot.Id), "the one shown");
            Assert.That(f.Client.OwnShots.Count, Is.EqualTo(0));

            deaf = false;
            f.Tap();
            f.Frames(60);
            Assert.That(f.Shown.Count, Is.EqualTo(2), "the next is shown ahead again");
            Assert.That(f.Told.Count, Is.EqualTo(1));
            Assert.That(f.Told[0].Before, Is.True);
            Assert.That(f.Told[0].Shot.Id, Is.EqualTo(f.Shown[1].Shot.Id));
            Assert.That(f.Refused.Count, Is.EqualTo(1));
        }

        [Test]
        public void AfterTwoRefusedInARowTheNextWaitForTheRoomsWordUntilItTellsOne()
        {
            var f = new Fight("ar", 45);
            bool deaf = true;
            f.Referee.Deaf = seq => deaf;
            for (int i = 0; i < 4; i++)
            {
                f.Tap();
                f.Frames(60);
            }
            Assert.That(f.Shown.Count, Is.EqualTo(MatchOwnShots.MostRefused), "the first two only");
            Assert.That(f.Refused.Count, Is.EqualTo(2));
            deaf = false;
            f.Tap();
            f.Frames(60);
            Assert.That(f.Told.Count, Is.EqualTo(1));
            Assert.That(f.Told[0].Before, Is.False, "shown with the room's word, as it is told");
            Assert.That(f.Shown.Count, Is.EqualTo(2));
            f.Tap();
            Assert.That(f.Shown.Count, Is.EqualTo(3), "and from then on ahead of it again");
            f.Frames(60);
            Assert.That(f.Told[1].Before, Is.True);
            Assert.That(f.Refused.Count, Is.EqualTo(2));
        }

        [TestCase(60.0)]
        [TestCase(30.0)]
        [TestCase(20.0)]
        public void WhatTheAimKeepsOfTheKickIsInTheVeryNextTick(double fps)
        {
            // combat.js applyRecoil: "the part the phone keeps in its aim from its next input on"; a tick later it would count as the
            // thumb rising (flickStep) and end a drag headshot's flick by itself
            var f = new Fight("smg", 40, 0, fps) { Kick = 0.01 };
            f.Trigger(true);
            f.Frames(1.5 * fps);
            f.Trigger(false);
            f.Frames(fps);
            f.OneForOne();
            Assert.That(f.Referee.Shots.Count, Is.GreaterThan(10));
            int second = 0;
            double pitch = f.Referee.Ticks[f.Referee.Shots[0]].Pitch;
            foreach (long seq in f.Referee.Shots)
            {
                Assert.That(MatchQuant.PitchOf16(f.Referee.Ticks[seq].Pitch), Is.EqualTo(MatchQuant.PitchOf16((short)pitch)).Within(1e-4), "shot " + seq + ": its own kick is not in its tick");
                pitch = f.Referee.Ticks[seq + 1].Pitch;
                Assert.That(MatchQuant.PitchOf16((short)pitch) - MatchQuant.PitchOf16(f.Referee.Ticks[seq].Pitch), Is.EqualTo(0.01).Within(1e-4), "shot " + seq + ": in the next");
                second++;
            }
            Assert.That(second, Is.EqualTo(f.Referee.Shots.Count));
        }

        [TestCase("sniper", 0, true)]
        [TestCase("kar98k", 9, true)]
        [TestCase("ar", 0, false)]
        public void TheBoltActionsScopeStaysUpInTheTicksUntilTheRoomToldTheShot(string gun, int late, bool scoped)
        {
            // MatchControls.OwnShot lets the scope down with the shot; a trigger that comes to the room some ticks late must find it up
            Assert.That(Weapons.Def(gun).Scope == "sniper", Is.EqualTo(scoped));
            var f = new Fight(gun, 40) { DropsScope = true };
            f.Wish.Held = MatchButtons.Ads;
            f.Frames(30);
            f.Room.Hold = late > 0;
            f.Trigger(true);
            f.Frames(late);
            f.Room.Hold = false;
            uint last = 0;
            for (int i = 0; i < 60 && f.Told.Count == 0; i++)
            {
                last = f.Client.Packer.LastSeq;
                f.Frames(1);
            }
            f.Trigger(false);
            Assert.That(f.Told.Count, Is.EqualTo(1));
            Assert.That(f.Client.OwnShots.HoldsScope, Is.False, "told: it comes down");
            f.Frames(30);
            Assert.That(f.Referee.Lines[0].Ads, Is.True, "the room's shot went down the sight");
            long shot = f.Shown[0].Seq;
            int up = 0;
            for (long seq = shot + 1; seq <= last; seq++)
                if (f.Referee.Ticks.TryGetValue(seq, out MatchInputTick t) && (t.Buttons & MatchButtons.Ads) != 0) up++;
            TestContext.WriteLine(gun + ": the sight up in " + up + " of the " + (last - shot) + " ticks between the shot and the room's word of it");
            if (scoped) Assert.That(up, Is.EqualTo(last - shot), "up in every tick until then");
            else Assert.That(up, Is.LessThan(3), "no other gun's: down with the player's own");
            Assert.That(f.Referee.Ticks[last + 4].Buttons & MatchButtons.Ads, Is.EqualTo(0), "then down");
        }

        [Test]
        public void ANewRoundAndANewSocketForgetTheShotsThatWait()
        {
            var f = new Fight("ar", 60);
            f.Tap();
            Assert.That(f.Client.OwnShots.Count, Is.EqualTo(1));
            f.Room.StartRound();
            f.Frames(12);
            Assert.That(f.Client.RoundResets, Is.EqualTo(2), "moved to the next round's place");
            Assert.That(f.Client.OwnShots.Count, Is.EqualTo(0));
            f.Frames(120);
            Assert.That(f.Refused, Is.Empty, "the last round's: nothing is taken back in this one");
            Assert.That(f.Client.View.Phase, Is.EqualTo(MatchPhase.Fight));
            int shown = f.Shown.Count, told = f.Told.Count;
            f.Tap();
            f.Frames(60);
            Assert.That(f.Shown.Count, Is.EqualTo(shown + 1));
            Assert.That(f.Told.Count, Is.EqualTo(told + 1));
            Assert.That(f.Told[told].Before, Is.True);

            f.Tap();
            Assert.That(f.Client.OwnShots.Count, Is.EqualTo(1));
            f.Client.Socket.Close();
            Assert.That(f.Client.Socket.Connect(LoopbackRoom.Url, LoopbackRoom.Ticket, f.Now), Is.EqualTo(MatchConnect.Ok), "the way back");
            f.Frames(60);
            Assert.That(f.Room.Welcomes, Is.EqualTo(2));
            Assert.That(f.Client.OwnShots.Count, Is.EqualTo(0));
            Assert.That(f.Refused, Is.Empty);
            shown = f.Shown.Count;
            told = f.Told.Count;
            f.Tap();
            f.Frames(60);
            Assert.That(f.Shown.Count, Is.EqualTo(shown + 1), "shown ahead on the new socket's ticks");
            Assert.That(f.Told[told].Before, Is.True);
        }

        [Test]
        public void WithoutAPredictionTheRoomsWordAloneTellsThem()
        {
            var f = new Fight("ar", 40, predict: false);
            f.Trigger(true);
            f.Frames(60);
            f.Trigger(false);
            f.Frames(60);
            Assert.That(f.Referee.Shots.Count, Is.GreaterThan(5));
            Assert.That(f.Told.Count, Is.EqualTo(f.Referee.Shots.Count));
            foreach (Heard h in f.Told) Assert.That(h.Before, Is.False);
            Assert.That(f.Shown, Is.Empty);
            Assert.That(f.Refused, Is.Empty);
            Assert.That(f.Client.OwnShots.HoldsScope, Is.False);
        }

        static long Allocated(Action body, int times)
        {
            body();
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < times; i++) body();
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }

        [Test, Category("NotOnThePhone")]   // (IL2CPP counts no thread's allocations)
        public void NothingIsAllocated()
        {
            // the client's part of a frame: a tick with the trigger held or not, a snapshot every other one that acks 8 ticks behind and
            // tells a shot, now and then one that never came
            var p = new MatchPrediction(Floor());
            p.OnWelcome(Welcome());
            var shots = new MatchOwnShots(p);
            MatchSelf me = MatchSelf.Of(new MatchMe {
                Fny = MatchQuant.N16(1), Flags = MeFlags.Alive | MeFlags.OnFloor, Hp = 2000, SinceShot = MatchProtocol.Ms16Max,
                Hand = (byte)MatchKit.Gun, Gun = Gun("smg"), GunMag = 20, GunReserve = MatchProtocol.EndlessReserve, Partner = MatchProtocol.None,
            }, 0);
            uint seq = 0;
            int shown = 0, told = 0, refused = 0;
            Action one = () =>
            {
                var t = new MatchInputTick { Hand = (byte)MatchKit.Gun, Buttons = seq % 100 < 40 ? MatchButtons.Fire : (ushort)0 };
                p.Sent(seq, in t);
                if (shots.Sent(seq, out MatchOwnShot shot)) shown++;
                if (seq % 2 == 0 && seq > 10)
                {
                    uint ack = seq - 8;
                    for (uint s = ack - 1; s <= ack; s++)
                        if (seq % 700 < 600 && p.ShotAt(s, out MatchShotLine line) && shots.Told(s, line.Weapon, out shot)) told++;
                    p.OnSnapshot(in me, ack, MatchPhase.Fight);
                    shots.Taken(ack);
                    while (shots.Refused(out shot)) refused++;
                }
                seq++;
            };
            long probe = Allocated(() => sink = new byte[1024], 4);
            if (probe >= 4 * 1024) Assert.That(Allocated(one, 4000), Is.EqualTo(0), "bytes allocated by 4000 frames");
            else
            {
#if UNITY_5_3_OR_NEWER
                // Unity's Mono counts no thread's bytes: the Test Framework's GC.Alloc recorder does (MatchOthersTests).
                one();
                Assert.That(() => { for (int i = 0; i < 4000; i++) one(); },
                    UnityEngine.TestTools.Constraints.ConstraintExtensions.AllocatingGCMemory(Is.Not), "4000 frames");
#else
                Assert.Fail("GC.GetAllocatedBytesForCurrentThread counted " + probe.ToString(CultureInfo.InvariantCulture)
                    + " of 4096 bytes on this runtime");
#endif
            }
            TestContext.WriteLine(shown + " shown, " + told + " told, " + refused + " refused");
            Assert.That(shown, Is.GreaterThan(50));
            Assert.That(told, Is.GreaterThan(50));
            Assert.That(refused, Is.GreaterThan(5));
        }
    }

    /// The phone's fighter with its gun as the room has them, on a flat floor (the loopback room has neither): MatchOwnShotTests'
    /// referee (its file's head), and the game's own-shot tests' (Tests/Game.Online).
    public sealed class MatchReferee
    {
        readonly LoopbackRoom room;
        readonly MatchPrediction fighter = new MatchPrediction(MatchOwnShotTests.Floor());
        readonly byte gun;
        long shotTick = -1;
        /// The ticks whose trigger never came to anything in the room.
        public Func<long, bool> Deaf;
        /// Every tick stepped, by its seq, and the ones it fired on.
        public readonly Dictionary<long, MatchInputTick> Ticks = new Dictionary<long, MatchInputTick>();
        public readonly List<long> Shots = new List<long>();
        public readonly List<MatchShotLine> Lines = new List<MatchShotLine>();

        public MatchReferee(LoopbackRoom room, byte gun)
        {
            this.room = room;
            this.gun = gun;
            fighter.OnWelcome(MatchOwnShotTests.Welcome());
            room.Stepping = Step;
            room.Dressing = Dress;
        }

        void Step(long seq, MatchInputTick t)
        {
            Ticks[seq] = t;
            if (Deaf != null && Deaf(seq)) t.Buttons = (ushort)(t.Buttons & ~MatchButtons.Fire);
            fighter.Sent((uint)seq, in t);
            if (!fighter.ShotAt((uint)seq, out MatchShotLine line)) return;
            Shots.Add(seq);
            Lines.Add(line);
            shotTick = room.Tick;
            room.Events.Add(new MatchEvent { Kind = (byte)MatchEventKind.Shot, Shooter = 0, Weapon = gun, What = (byte)ShotWhat.Map });
        }

        void Dress(MatchSnapshot s)
        {
            ref MatchMe me = ref s.Me;
            me.Fny = MatchQuant.N16(1);
            me.Hand = (byte)MatchKit.Gun;
            me.Gun = gun;
            me.GunMag = (byte)Weapons.Def(MatchProtocol.WeaponIds[gun]).Mag;
            me.GunReserve = me.SideReserve = MatchProtocol.EndlessReserve;
            me.SideMag = 17;
            me.SinceShot = MatchProtocol.Ms16Max;
            me.Partner = MatchProtocol.None;
            if (fighter.Predicting && (me.Extra & MeFlags.ExtraMovedByRoom) == 0)
            {
                ref readonly FighterMotionState f = ref fighter.State;
                me.X = f.Position.x;
                me.Y = f.Position.y;
                me.Z = f.Position.z;
                me.Vx = f.Velocity.x;
                me.Vy = f.Velocity.y;
                me.Vz = f.Velocity.z;
                me.Flags = (byte)(MeFlags.Alive | (f.OnFloor ? MeFlags.OnFloor : 0) | (f.Ads ? MeFlags.Ads : 0));
                me.StanceLock = MatchQuant.Ms16(f.StanceLock);
                me.Eye = (ushort)Math.Round(f.Eye * 1000);
                if (shotTick >= 0) me.SinceShot = MatchQuant.Ms16((room.Tick - shotTick) / 60.0);
                me.GunMag = (byte)fighter.Mag;
                me.Cooldown = MatchQuant.Ms16(fighter.Cooldown);
                if (fighter.Reloading) me.Reload = MatchQuant.Ms16(fighter.ReloadLeft);
                me.Burst = (byte)fighter.Burst;
                me.RecoilPitch = (short)Math.Round(fighter.RecoilPitchDeg * 100);
            }
            else shotTick = -1;
            if (s.Phase != (byte)MatchPhase.Fight) me.Flags |= MeFlags.HoldFire;
            MatchSelf self = MatchSelf.Of(in me, s.Tick);
            fighter.OnSnapshot(in self, s.AckSeq, (MatchPhase)s.Phase);
        }
    }
}
