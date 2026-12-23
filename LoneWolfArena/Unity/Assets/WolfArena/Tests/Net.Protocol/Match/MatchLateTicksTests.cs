// Tests only: Assets/WolfArena/Tests/Net.Protocol/Match/MatchLateTicksTests.cs. A LINE THAT TURNED SLOWER: the room steps
// the newest tick it has, so many ticks late (design/MATCH_SERVER.txt LATE TICKS). MatchClock.LateLine says from a PONG when
// what left the phone is there, and that the ticks are in time again; by it MatchPrediction's fighter walks as the room's:
// the same to the bit as one whose ticks are the ones the room steps: those with a press or with FIRE going down one a step
// in their order, then the newest, and what is held repeated.
using System;
using System.Collections.Generic;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Core.Rules.Combat;
using WolfArena.Core.Rules.Motion;
using WolfArena.Net.Protocol.Match;

namespace WolfArena.Net.Protocol.Tests.Match
{
    public class MatchLateTicksTests
    {
        const double FrameMs = 1000.0 / 60;

        // a floor 120 m square, its top at y = 0 (the world's layer)
        static MotionWorld Floor()
        {
            var w = new MotionWorld();
            w.AddBox(new GVec3(0f, -0.5f, 0f), new GVec3(60f, 0.5f, 60f), 0f);
            return w;
        }

        static MatchWelcome Welcome(uint tick = 0, uint nextSeq = 0) => new MatchWelcome {
            Proto = 1, Map = MatchProtocol.MapCargoCage, Tick = tick, NextSeq = nextSeq, TickHz = 60, SnapEvery = 2, InputBatch = 2,
            Hp = 200, Speed = 100, Jump = 100,
        };

        // YOUR STATE: standing still on the floor's middle, the ar in hand
        static MatchSelf Me() => new MatchSelf {
            FloorNy = 1, Stance = MatchStance.Stand, Flags = MeFlags.Alive | MeFlags.OnFloor, SinceShotS = double.NaN, Hp = 200,
            Hand = MatchKit.Gun, GunMag = 30, GunReserve = -1, SideMag = 12, SideReserve = -1, Medkits = 2, Partner = MatchProtocol.None,
        };

        // what the player does: at rest, a run that turns, a jump, a sight, fire held and let go
        static MatchInputTick Played(long seq)
        {
            var t = new MatchInputTick { Hand = (byte)MatchKit.Gun };
            if (seq < 12) return t;
            t.MoveX = (sbyte)(seq < 40 ? 0 : 90);
            t.MoveY = (sbyte)(seq < 60 ? 127 : -127);
            t.Yaw = MatchQuant.Yaw16(seq * 0.02);
            if (seq == 30 || seq == 54) t.Buttons |= MatchButtons.Jump;                 // (the first of its INPUT)
            if (seq == 32 || seq == 33) t.Buttons |= MatchButtons.Heal;                 // (two in one INPUT: begun, stopped)
            if (seq >= 44 && seq < 52) t.Buttons |= MatchButtons.Ads;
            if (seq >= 62 && seq < 70) t.Buttons |= MatchButtons.Fire;
            return t;
        }

        static MatchPrediction OnFloor(Func<long, MatchInputTick> ticks)
        {
            var p = new MatchPrediction(Floor());
            p.OnWelcome(Welcome());
            for (uint seq = 0; seq < 6; seq++) p.Sent(seq, ticks(seq));
            Assert.That(p.OnSnapshot(Me(), 5, MatchPhase.Fight), Is.True);
            return p;
        }

        /// The room has each INPUT `late` ticks after its turn (batch: the ticks an INPUT holds, sent with its last).
        [TestCase(3, 1)]
        [TestCase(18, 1)]
        [TestCase(18, 2)]
        [TestCase(25, 4)]
        [TestCase(33, 2)]
        public void TheFighterWalksAsTheRoomsWhoseTicksComeThatMuchLater(int late, int batch)
        {
            MatchPrediction phone = OnFloor(Played);
            // the reference: the ticks as the room steps them (room.js _stand, _take), each on its own seq
            var steps = new MatchInputTick[90];
            var asks = new Queue<MatchInputTick>();
            MatchInputTick last = Played(0);
            for (int seq = 0; seq < steps.Length; seq++)
            {
                long sent = seq - late;
                bool came = sent >= 0 && sent % batch == batch - 1;                 // the INPUT whose newest tick that is
                for (long s = sent - batch + 1; came && s <= sent; s++)
                {
                    MatchInputTick t = Played(s);
                    if (seq - s > 30) t.Buttons &= unchecked((ushort)~MatchButtons.Presses);
                    bool own = (t.Buttons & MatchButtons.Presses) != 0 || (t.Buttons & ~last.Buttons & MatchButtons.Fire) != 0;
                    if (own) asks.Enqueue(t);
                    last = t;
                }
                last.Buttons &= MatchButtons.Held;
                steps[seq] = asks.Count > 0 ? asks.Dequeue() : last;
            }
            MatchInputTick Stepped(long seq) => steps[seq];
            MatchPrediction room = OnFloor(Stepped);
            for (uint seq = 6; seq < 90; seq++)
            {
                double now = seq * FrameMs;
                phone.Late(late + 0.5, now);
                phone.Sent(seq, Played(seq));
                if (seq % batch == batch - 1) phone.Left(seq);
                room.Sent(seq, Stepped(seq));
                Assert.That(phone.Predicting && room.Predicting, Is.True);
                Assert.That((phone.State.Position.x, phone.State.Position.y, phone.State.Position.z),
                    Is.EqualTo((room.State.Position.x, room.State.Position.y, room.State.Position.z)), "seq " + seq);
                // and again from YOUR STATE, as each snapshot does
                if (seq % 7 != 0) continue;
                phone.OnSnapshot(Me(), 5, MatchPhase.Fight);
                Assert.That((phone.State.Position.x, phone.State.Position.y, phone.State.Position.z),
                    Is.EqualTo((room.State.Position.x, room.State.Position.y, room.State.Position.z)), "replayed at seq " + seq);
            }
            Assert.That(Math.Abs(room.State.Position.x) + Math.Abs(room.State.Position.z), Is.GreaterThan(1), "it walked");
        }

        [Test]
        public void InTimeEachTickIsSteppedOnItsOwnSeq()
        {
            MatchPrediction phone = OnFloor(Played), plain = OnFloor(Played);
            for (uint seq = 6; seq < 90; seq++)
            {
                phone.Late(seq % 3 == 0 ? double.NaN : -2.5, seq * FrameMs);        // (there two ticks before its turn)
                phone.Sent(seq, Played(seq));
                phone.Left(seq);
                plain.Sent(seq, Played(seq));
                Assert.That((phone.State.Position.x, phone.State.Position.y, phone.State.Position.z),
                    Is.EqualTo((plain.State.Position.x, plain.State.Position.y, plain.State.Position.z)), "seq " + seq);
            }
        }

        [Test]
        public void APongSaysByHowMuchTheTicksAreLateAndThatTheyAreInTimeAgain()
        {
            var c = new MatchClock();
            Assert.That(c.OnWelcome(Welcome(99), 1000), Is.True);                   // D = 100
            Assert.That(c.TryPing(1000, out uint t), Is.True);
            Assert.That(c.OnPong(t, 104, 1080), Is.True);
            Assert.That(c.LateLine, Is.NaN);
            double at = 1080, left = 0;

            void Frame()                                                            // the ticks due go at once, as MatchClient's
            {
                at += 16;
                if (c.Advance(at) == 0) return;
                c.NoteSent((uint)(c.NextSeq - 1));
                left = at;
            }
            double Ping()                                                           // frames until a PING goes: when
            {
                while (!c.TryPing(at + 16, out t)) Frame();
                return at + 16;
            }
            void Until(double ms)
            {
                while (at + 16 < ms) Frame();
            }

            double sent = Ping();
            long newest = c.NewestSent;
            Assert.That(newest, Is.GreaterThan(0));
            Until(sent + 80);
            Assert.That(c.OnPong(t, (uint)(newest + 100 - 3), sent + 80), Is.True);
            Assert.That(c.LateLine, Is.NaN, "the room steps the newest tick before the PING in 3 ticks: in time");

            sent = Ping();
            newest = c.NewestSent;
            double leftAt = left;
            Until(sent + 380);
            Assert.That(c.OnPong(t, (uint)(newest + 100 + 17), sent + 380), Is.True);
            Assert.That(c.LateLine, Is.Not.NaN, "it had stepped 17 ticks past it: late");
            Assert.That(Math.Floor(c.LateLine + sent * 0.06), Is.EqualTo(newest + 18), "what left with the PING was there for the next step");
            Assert.That(Math.Floor(c.LateLine + leftAt * 0.06), Is.InRange(newest + 16, newest + 18), "and the INPUT before it as much sooner");

            Until(sent + 400);
            c.OnSnapshot((uint)(newest + 118), (uint)(newest + 18), QueueFlags.Late, sent + 400);
            Assert.That(c.LateLine, Is.Not.NaN, "still late");
            Until(sent + 433);
            c.OnSnapshot((uint)(newest + 120), (uint)(newest + 20), 2, sent + 433);
            Assert.That(c.LateLine, Is.NaN, "ticks wait in the room's queue and none was late: in time again");
        }
    }
}
