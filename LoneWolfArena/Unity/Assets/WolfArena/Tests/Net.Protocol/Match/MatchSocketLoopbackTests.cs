// unet lane, tests only: Assets/WolfArena/Tests/Net.Protocol/Match/MatchSocketLoopbackTests.cs. MatchSocket in whole
// sessions against a room on the loopback (MatchLoopbackRoom.cs: room.js's socket rules at lane/matchsrv 5678864), with
// the phone's real clock (MatchClock: its PINGs) and packer (MatchInputPacker: its INPUTs, through the socket as its
// IMatchInputSink): the join (HELLO, then WELCOME, ROSTER, ROUND and a snapshot; the room's PINGs answered); an honest
// session never short of a token in the room's bucket and never early, even when a frozen line hands the room 5 s of it
// at once; a session that floods by a bug held back by the phone's own pace, never kicked FLOOD (a ban), even when a line
// frozen 9.9 s (the longest before IDLE) hands the room all of it at once; every refusal and ending
// the room gives reaching the session as its reason (the ticket's refusals, NO_HELLO, IDLE, REPLACED, LEFT, ROOM_CLOSED,
// IMPOSSIBLE and its ban, the end's close 1000, the host's restart 1012 and the reconnect with the same ticket, its D
// the same); a room fallen silent, or a line dead both ways, found by the phone and come back from.
using System;
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using WolfArena.Net.Protocol.Match;

namespace WolfArena.Net.Protocol.Tests.Match
{
    [Category("Golden")]
    public class MatchSocketLoopbackTests
    {
        const double FrameMs = 1000.0 / 60;

        static string I(long v) => v.ToString(CultureInfo.InvariantCulture);

        /// The session's side as far as the socket meets it (STEP 3b makes the real one): each frame Poll, every message
        /// read to the clock, the clock's PING, the packer's input ticks; FloodPerFrame extra PINGs a frame (a bug).
        sealed class Phone
        {
            public readonly MatchSocket Socket;
            public readonly MatchClock Clock = new MatchClock();
            public readonly MatchInputPacker Packer;
            public readonly List<byte> Read = new List<byte>();
            public readonly List<MatchKick> KicksRead = new List<MatchKick>();
            public readonly List<double> SentAt = new List<double>();
            public int FloodPerFrame;
            /// The packer's input ticks (off: only the pace is looked at, with nothing the clock decides).
            public bool Inputs = true;
            bool closedTold;

            public Phone(LoopbackNet net)
            {
                Socket = new MatchSocket(net) { AllowLocalWs = true };
                Packer = new MatchInputPacker(Clock, Socket);
            }

            public MatchConnect Connect(double now)
            {
                closedTold = false;
                return Socket.Connect(LoopbackRoom.Url, LoopbackRoom.Ticket, now);
            }

            public void Frame(double now)
            {
                long sent = Socket.Sent;
                Socket.Poll(now);
                while (Socket.Read())
                {
                    MatchRoomMessage m = Socket.Message;
                    Read.Add(m.Type);
                    switch (m.Type)
                    {
                        case RoomMsg.Welcome: Clock.OnWelcome(m.Welcome, now); break;
                        case RoomMsg.Pong: Clock.OnPong(m.Time, m.Tick, now); break;
                        case RoomMsg.Snapshot: Clock.OnSnapshot(m.Snapshot, now); break;
                        case RoomMsg.Kick: KicksRead.Add((MatchKick)m.Reason); break;
                    }
                }
                if (Socket.End != MatchSocketEnd.None && !closedTold)
                {
                    closedTold = true;
                    Clock.OnClosed(now);
                }
                if (Socket.IsOpen)
                {
                    if (Clock.TryPing(now, out uint t)) Socket.SendPing(t);
                    for (int i = 0; i < FloodPerFrame; i++) Socket.SendPing(MatchClock.PhoneTime(now));
                    int due = Inputs ? Packer.Begin(now) : 0;
                    for (int i = 0; i < due; i++)
                        Packer.Add(new MatchInputSample { MoveY = 1, Yaw = now * 0.001, Held = MatchButtons.Sprint });
                }
                for (long i = sent; i < Socket.Sent; i++) SentAt.Add(now);
            }

            /// The most messages sent within any 10 s.
            public int MostIn10s()
            {
                int most = 0, from = 0;
                for (int i = 0; i < SentAt.Count; i++)
                {
                    while (SentAt[i] - SentAt[from] >= 10000) from++;
                    most = Math.Max(most, i - from + 1);
                }
                return most;
            }
        }

        /// Frames at 60 FPS from `from` to `until`: the room's loop first, then each phone's frame.
        static double Run(LoopbackRoom room, double from, double until, params Phone[] phones)
        {
            double now = from;
            for (; now < until; now += FrameMs)
            {
                room.Pump(now);
                foreach (Phone p in phones) p.Frame(now);
            }
            return now;
        }

        [Test]
        public void AJoinIsHelloThenWelcomeRosterRoundAndASnapshotAndTheRoomsPingsAreAnswered()
        {
            var net = new LoopbackNet();
            var room = new LoopbackRoom(net);
            var phone = new Phone(net);
            Assert.That(phone.Connect(0), Is.EqualTo(MatchConnect.Ok));
            Run(room, 0, 5000, phone);
            Assert.That(room.Hellos, Is.EqualTo(1));
            Assert.That(room.Welcomes, Is.EqualTo(1));
            Assert.That(phone.Read.Count, Is.GreaterThan(4));
            Assert.That(phone.Read.GetRange(0, 4), Is.EqualTo(new List<byte> { RoomMsg.Welcome, RoomMsg.Roster, RoomMsg.Round, RoomMsg.Snapshot }));
            Assert.That(room.RoomPings, Is.GreaterThanOrEqualTo(4));
            Assert.That(phone.Socket.PingsAnswered, Is.EqualTo(room.RoomPings), "every PING of the room's answered in the frame it came");
            // (the last frame's PONG and PING are still on the line when the run stops: the room takes them at its next wake)
            Assert.That(room.PhonePongs, Is.InRange(room.RoomPings - 1, room.RoomPings));
            Assert.That(room.PhonePings, Is.InRange(phone.Clock.PingsSent - 1, phone.Clock.PingsSent));
            Assert.That(phone.Clock.Pongs, Is.GreaterThan(0), "the clock's PINGs answered");
            Assert.That(room.Inputs, Is.GreaterThan(100), "the packer's INPUTs went through the socket");
            Assert.That(room.InputTicks, Is.InRange(room.Inputs, 2 * room.Inputs), "up to 2 ticks an INPUT up to 8 players");
            Assert.That(room.Kicks, Is.Empty);
            Assert.That(room.Dropped, Is.EqualTo(0));
            Assert.That(phone.Socket.IsOpen, Is.True);
            Assert.That(phone.Socket.RefusedMessages + phone.Socket.SendsRefused + phone.Socket.SendsFailed + phone.Socket.InputsRefused, Is.EqualTo(0));
        }

        [Test]
        public void AnHonestSessionNeverFindsTheRoomsBucketEmptyEvenWhenAFrozenLineHandsItOverAtOnce()
        {
            // (5 s: an uplink frozen about 9.5 s sends MatchClock into runs of early ticks, which the room's IMPOSSIBLE
            // counts toward a ban: a STEP 1d finding in this step's report. The pace's own bound under 9.9 s is the next test's.)
            var net = new LoopbackNet();
            var room = new LoopbackRoom(net);
            var phone = new Phone(net);
            phone.Connect(0);
            double now = Run(room, 0, 20000, phone);
            room.Hold = true;                               // the phone's frames wait on the line ...
            now = Run(room, now, now + 5000, phone);
            room.Hold = false;                              // ... and come all at once
            now = Run(room, now, now + 20000, phone);
            TestContext.WriteLine("sent " + I(phone.Socket.Sent) + " in " + I((long)(now / 1000)) + " s, at most " + I(phone.MostIn10s())
                + " within 10 s; the room's most dropped within 10 s " + I(room.MostDroppedIn10s));
            Assert.That(room.Dropped, Is.EqualTo(0), "no message of an honest phone finds the bucket empty");
            Assert.That(room.Kicks, Is.Empty);
            Assert.That(room.Early + room.Duplicates, Is.EqualTo(0), "no early or duplicate tick");
            Assert.That(room.Late, Is.GreaterThan(0), "the frozen ticks came late");
            Assert.That(phone.Socket.SendsRefused, Is.EqualTo(0), "an honest session is never held back by its own pace");
            Assert.That(phone.MostIn10s(), Is.LessThan(MatchProtocol.BucketDepth));
            Assert.That(phone.Socket.IsOpen, Is.True);
        }

        [Test]
        public void ASessionThatFloodsByABugIsHeldBackByThePhoneAndNeverKickedForFlood()
        {
            var net = new LoopbackNet();
            var room = new LoopbackRoom(net);
            var phone = new Phone(net);
            phone.Connect(0);
            double now = Run(room, 0, 2000, phone);
            phone.Inputs = false;                           // (the pace alone: no input seq the clock decides)
            phone.FloodPerFrame = 5;                        // 300 PINGs a second on top of the session's own
            now = Run(room, now, now + 20000, phone);
            TestContext.WriteLine("held back " + I(phone.Socket.SendsRefused) + "; the room dropped " + I(room.Dropped));
            Assert.That(phone.Socket.SendsRefused, Is.GreaterThan(5000));
            Assert.That(room.Dropped, Is.EqualTo(0), "the room's bucket never empty: no FLOOD, no ban");
            Assert.That(room.Kicks, Is.Empty);
            Assert.That(phone.MostIn10s(), Is.LessThanOrEqualTo(MatchSocket.SendBurst + 10 * MatchSocket.SendRate));
            Assert.That(phone.Socket.IsOpen, Is.True);
            // a line frozen 9.9 s on top (the longest before IDLE): all of it at once, still inside the room's 400
            room.Hold = true;
            now = Run(room, now, now + 9900, phone);
            room.Hold = false;
            Run(room, now, now + 2000, phone);
            Assert.That(room.Dropped, Is.EqualTo(0));
            Assert.That(room.Kicks, Is.Empty);
            Assert.That(phone.Socket.IsOpen, Is.True);
        }

        /// The kick reaches the session as its reason: End Kicked, Kick the reason, and one KICK message read (the room's
        /// own, or the one its close code says).
        static void KickedFor(Phone phone, MatchKick reason, string what)
        {
            Assert.That(phone.Socket.End, Is.EqualTo(MatchSocketEnd.Kicked), what);
            Assert.That(phone.Socket.Kick, Is.EqualTo(reason), what);
            Assert.That(phone.KicksRead, Is.EqualTo(new List<MatchKick> { reason }), what + ": one KICK read");
        }

        [Test]
        public void EveryRefusalOfTheTicketReachesTheSession()
        {
            foreach (MatchKick reason in new[] { MatchKick.BadTicket, MatchKick.TicketExpired, MatchKick.TicketUsed, MatchKick.RoomFull, MatchKick.Restarted, MatchKick.Left })
            {
                var net = new LoopbackNet();
                var room = new LoopbackRoom(net) { Refuse = reason };
                var phone = new Phone(net);
                phone.Connect(0);
                Run(room, 0, 1000, phone);
                KickedFor(phone, reason, reason.ToString());
                Assert.That(phone.Socket.Welcomed, Is.False);
                Assert.That(MatchProtocol.IsBanReason(reason), Is.False, "a refusal never bans (ANTI-CHEAT b)");
            }
        }

        [Test]
        public void AHelloTheRoomNeverGetsIsNoHelloAndASilentPhoneIsIdle()
        {
            var net = new LoopbackNet();
            var room = new LoopbackRoom(net) { Hold = true };
            var phone = new Phone(net);
            phone.Connect(0);
            Run(room, 0, MatchProtocol.HelloWithinMs + 500, phone);
            KickedFor(phone, MatchKick.NoHello, "NO_HELLO");
            Assert.That(phone.Socket.HelloSent, Is.True, "sent; the line kept it");

            net = new LoopbackNet();
            room = new LoopbackRoom(net);
            phone = new Phone(net);
            phone.Connect(0);
            double now = Run(room, 0, 3000, phone);
            room.Hold = true;
            Run(room, now, now + MatchProtocol.IdleMs + 500, phone);
            KickedFor(phone, MatchKick.Idle, "IDLE");
            Assert.That(phone.Socket.Welcomed, Is.True);
        }

        [Test]
        public void ARoomThatFallsSilentIsADeadLinkTheSessionComesBackFrom()
        {
            var net = new LoopbackNet();
            var room = new LoopbackRoom(net);
            var phone = new Phone(net);
            phone.Connect(0);
            double now = Run(room, 0, 3000, phone);
            room.Silent = true;                             // (the line down to the phone dead; the phone's frames still reach the room)
            now = Run(room, now, now + MatchSocket.SilentMs + 500, phone);
            Assert.That(phone.Socket.End, Is.EqualTo(MatchSocketEnd.Dropped));
            Assert.That(phone.Socket.TimedOut, Is.True);
            Assert.That(room.Kicks, Is.Empty, "found by the phone, long before the room's IDLE");
            Assert.That(room.PhoneGone, Is.EqualTo(1), "the phone's cut reached the room up the line that works");
            room.Silent = false;
            Assert.That(phone.Connect(now), Is.EqualTo(MatchConnect.Ok));
            now = Run(room, now, now + 2000, phone);
            Assert.That(phone.Socket.IsOpen && phone.Socket.Welcomed, Is.True);
            Assert.That(room.Kicks, Is.Empty);

            // the line dead both ways (a phone gone from Wi-Fi to mobile data): the room hears nothing of the old socket,
            // and the new one's HELLO takes the slot back (REPLACED, down the dead line)
            room.PlayerLink.Dead = true;
            now = Run(room, now, now + MatchSocket.SilentMs + 500, phone);
            Assert.That(phone.Socket.End, Is.EqualTo(MatchSocketEnd.Dropped));
            Assert.That(phone.Socket.TimedOut, Is.True);
            Assert.That(room.PhoneGone, Is.EqualTo(1));
            Assert.That(phone.Connect(now), Is.EqualTo(MatchConnect.Ok));
            Run(room, now, now + 2000, phone);
            Assert.That(phone.Socket.IsOpen && phone.Socket.Welcomed, Is.True);
            Assert.That(room.Kicks, Is.EqualTo(new List<MatchKick> { MatchKick.Replaced }));
            Assert.That(phone.KicksRead, Is.Empty);
            Assert.That(room.Welcomes, Is.EqualTo(3));
            Assert.That(room.Early + room.Duplicates, Is.EqualTo(0), "each socket's seqs went on from its WELCOME's next_seq");
            Assert.That(phone.Clock.DMismatches, Is.EqualTo(0));
        }

        [Test]
        public void TicksTheRoomCannotTakeAreImpossibleAndTheSessionIsToldItsBan()
        {
            // (no packer sends these: the room's rule that the session's tests lean on, and its ban through the socket)
            foreach (bool early in new[] { true, false })
            {
                var net = new LoopbackNet();
                var room = new LoopbackRoom(net);
                var phone = new Phone(net) { Inputs = false };
                phone.Connect(0);
                double now = Run(room, 0, 1000, phone);
                var ticks = new MatchInputTick[MatchProtocol.MaxInputTicks];
                var frame = new byte[MatchProtocol.InputBytes(MatchProtocol.MaxInputTicks)];
                long seq = room.NextSeq + 1;
                for (int i = 0; now < 4000 && phone.Socket.End == MatchSocketEnd.None; now += FrameMs, i++)
                {
                    room.Pump(now);
                    // early: 100 past next_seq, 8 more each time; else the same 8 seqs again and again (duplicates)
                    long s = early ? room.NextSeq + 100 + 8 * i : seq;
                    int n = MatchCodec.WriteInput(frame, (uint)s, (uint)room.Tick, 0, ticks);
                    phone.Socket.TrySendInput(new ReadOnlySpan<byte>(frame, 0, n));
                    phone.Frame(now);
                }
                string what = early ? "early" : "duplicate";
                KickedFor(phone, MatchKick.Impossible, what);
                Assert.That(MatchProtocol.IsBanReason(phone.Socket.Kick), Is.True, "a ban (ANTI-CHEAT b)");
                Assert.That(room.Kicks, Is.EqualTo(new List<MatchKick> { MatchKick.Impossible }), what);
                Assert.That(early ? room.Early : room.Duplicates, Is.EqualTo(241), what + ": the one past 240 in 10 s");
                Assert.That(room.MostBadIn10s, Is.EqualTo(241), what);
                Assert.That(room.Dropped, Is.EqualTo(0), what);
            }
        }

        [Test]
        public void ASecondSocketWithTheSameTicketReplacesTheFirst()
        {
            var net = new LoopbackNet();
            var room = new LoopbackRoom(net);
            var a = new Phone(net);
            var b = new Phone(net);
            a.Connect(0);
            double now = Run(room, 0, 2000, a, b);
            b.Connect(now);
            Run(room, now, now + 2000, a, b);
            KickedFor(a, MatchKick.Replaced, "REPLACED");
            Assert.That(b.Socket.IsOpen && b.Socket.Welcomed, Is.True);
            Assert.That(room.Welcomes, Is.EqualTo(2));
        }

        [Test]
        public void LeaveIsTheRoomsLeft()
        {
            var net = new LoopbackNet();
            var room = new LoopbackRoom(net);
            var phone = new Phone(net);
            phone.Connect(0);
            double now = Run(room, 0, 3000, phone);
            phone.Socket.Leave();
            Run(room, now, now + 500, phone);
            Assert.That(room.Leaves, Is.EqualTo(1));
            Assert.That(room.Kicks, Is.EqualTo(new List<MatchKick> { MatchKick.Left }), "room.js: KICK LEFT for the LEAVE");
            Assert.That(phone.Socket.LeaveSent, Is.True);
            Assert.That(phone.Socket.End, Is.EqualTo(MatchSocketEnd.Closed));
            Assert.That(room.Dropped, Is.EqualTo(0));
        }

        [Test]
        public void TheEndIsResultThenTheCloseAndALateSocketIsRoomClosed()
        {
            var net = new LoopbackNet();
            var room = new LoopbackRoom(net);
            var phone = new Phone(net);
            phone.Connect(0);
            double now = Run(room, 0, 3000, phone);
            room.End();
            now = Run(room, now, now + MatchProtocol.ResultCloseMs - 100, phone);
            Assert.That(phone.Socket.ResultRead, Is.True);
            Assert.That(phone.Socket.IsOpen, Is.True, "the room speaks on for 10 s after RESULT");
            now = Run(room, now, now + 500, phone);
            Assert.That(phone.Socket.End, Is.EqualTo(MatchSocketEnd.Over));
            Assert.That(phone.Socket.CloseCode, Is.EqualTo(1000));
            Assert.That(phone.KicksRead, Is.Empty);
            // a socket after the end: KICK ROOM_CLOSED, before its HELLO
            phone.Connect(now);
            Run(room, now, now + 500, phone);
            KickedFor(phone, MatchKick.RoomClosed, "ROOM_CLOSED");
            Assert.That(phone.Socket.HelloSent, Is.False);
        }

        [Test]
        public void TheHostsRestartIsComeBackWithTheSameTicketAndTheSameD()
        {
            var net = new LoopbackNet();
            var room = new LoopbackRoom(net);
            var phone = new Phone(net);
            phone.Connect(0);
            double now = Run(room, 0, 5000, phone);
            long d = phone.Clock.D;
            long stepped = room.NextSeq;
            room.Restart();
            now = Run(room, now, now + 100, phone);
            Assert.That(phone.Socket.End, Is.EqualTo(MatchSocketEnd.Restart));
            Assert.That(phone.Socket.CloseCode, Is.EqualTo(1012));
            now = Run(room, now, now + 800, phone);         // (the session's wait before it comes back: STEP 3c)
            Assert.That(phone.Connect(now), Is.EqualTo(MatchConnect.Ok));
            Run(room, now, now + 5000, phone);
            Assert.That(phone.Socket.IsOpen && phone.Socket.Welcomed, Is.True);
            Assert.That(room.Hellos, Is.EqualTo(2));
            Assert.That(phone.Clock.Welcomes, Is.EqualTo(2));
            Assert.That(phone.Clock.D, Is.EqualTo(d), "a reconnect's WELCOME gives the same D (RECONNECT)");
            Assert.That(phone.Clock.DMismatches, Is.EqualTo(0));
            Assert.That(room.NextSeq, Is.GreaterThan(stepped), "next_seq went on");
            Assert.That(room.Kicks, Is.Empty);
            Assert.That(room.Dropped, Is.EqualTo(0));
            Assert.That(net.Peers, Is.EqualTo(2), "a new WebSocket");
        }
    }
}
