// unet lane, tests only: Assets/WolfArena/Tests/Net.Protocol/Match/MatchInputPackerTests.cs. STEP 1e, the phone's input
// ticks into INPUTs (design/MATCH_SERVER.txt CLIENT -> ROOM, TIMING and LIMITS at c59ec9c; room.js _clean at 6991dec for
// the room's reading). Against the vectors: the INPUT of protocol_v1.json whose values an honest phone sends comes out
// byte for byte from the samples it means, and the other's impossible values come out as the room clamps them; every
// look and stick conversion of its "quant" goes through the tick. The look wraps as the design says. Nothing sent is
// impossible by the room's own check (ported, and swept: every stick byte pair, the pitch's slack; a fuzz of samples).
// Each press goes on exactly one tick at any frame rate, a FIRE tap on one tick, the held buttons on every tick. 2 or 4
// ticks an INPUT as WELCOME says, its seq and view its first tick's, the clock told of each INPUT; the clock's new runs:
// what waits goes first or is dropped and its presses go again; a new socket drops what waited. Nothing allocated per
// tick. MatchInputSimTests plays whole matches against the simulated room.
using System;
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using WolfArena.Net.Protocol.Match;
using static WolfArena.Net.Protocol.Tests.Match.MatchVectors;

namespace WolfArena.Net.Protocol.Tests.Match
{
    /// Every INPUT a packer sent: its bytes and what they decode to.
    sealed class InputCapture : IMatchInputSink
    {
        public readonly List<byte[]> Bytes = new List<byte[]>();
        public readonly List<uint> Seq = new List<uint>();
        public readonly List<MatchInputTick[]> Ticks = new List<MatchInputTick[]>();
        public readonly List<double> View = new List<double>();
        readonly MatchClientMessage m = new MatchClientMessage();

        public void SendInput(ReadOnlySpan<byte> input)
        {
            byte[] b = input.ToArray();
            Assert.That(MatchCodec.DecodeClient(b, m), Is.EqualTo(MatchDecodeError.None), "every INPUT decodes");
            Assert.That(m.Type, Is.EqualTo(ClientMsg.Input));
            Assert.That(b.Length, Is.AtMost(MatchProtocol.MaxClientBytes), "no INPUT is TOO_BIG");
            Bytes.Add(b);
            Seq.Add(m.Seq);
            var t = new MatchInputTick[m.Count];
            Array.Copy(m.Ticks, t, m.Count);
            Ticks.Add(t);
            View.Add(m.ViewTick + m.ViewFrac / 256.0);
        }

        public int Count => Bytes.Count;

        /// Every tick sent, by seq; a seq sent twice fails (each tick goes once).
        public Dictionary<uint, MatchInputTick> BySeq()
        {
            var d = new Dictionary<uint, MatchInputTick>();
            for (int i = 0; i < Count; i++)
                for (int k = 0; k < Ticks[i].Length; k++)
                {
                    uint s = Seq[i] + (uint)k;
                    Assert.That(d.ContainsKey(s), Is.False, "seq " + s.ToString(CultureInfo.InvariantCulture) + " sent twice");
                    d[s] = Ticks[i][k];
                }
            return d;
        }

        /// The ticks sent that carry a button.
        public int With(ushort button)
        {
            int n = 0;
            foreach (MatchInputTick[] ticks in Ticks)
                foreach (MatchInputTick t in ticks)
                    if ((t.Buttons & button) != 0) n++;
            return n;
        }

        public int TicksSent
        {
            get
            {
                int n = 0;
                foreach (MatchInputTick[] t in Ticks) n += t.Length;
                return n;
            }
        }
    }

    [Category("Golden")]
    public class MatchInputPackerTests
    {
        const double YawStep = 2 * Math.PI / 65536;
        const double PitchStep = Math.PI / 2 / 32767;

        static string S(long v) => v.ToString(CultureInfo.InvariantCulture);

        static string F(double v) => v.ToString("R", CultureInfo.InvariantCulture);

        static MatchWelcome Welcome(uint tick, uint nextSeq, byte batch) => new MatchWelcome {
            Proto = MatchProtocol.Proto, Numbers = MatchProtocol.Numbers, Mode = (byte)MatchMode.Solo,
            Map = MatchProtocol.MapCargoCage, TickHz = MatchProtocol.TickHz, SnapEvery = 2, InputBatch = batch,
            MaxPlayers = 2, Tick = tick, NextSeq = nextSeq, Rounds = 5, Hp = 200, Speed = 100, Jump = 100,
            Gun = MatchProtocol.None,
        };

        /// A clock welcomed at 1000 ms (WELCOME tick 99, next_seq 0: D = 100) whose first PING's PONG comes back at
        /// 1080 with the room at tick 104: its input clock runs from 1080.
        static MatchClock Running(byte batch = 2)
        {
            var c = new MatchClock();
            Assert.That(c.OnWelcome(Welcome(99, 0, batch), 1000), Is.True);
            Assert.That(c.TryPing(1000, out uint t), Is.True);
            Assert.That(c.OnPong(t, 104, 1080), Is.True);
            Assert.That(c.Running, Is.True);
            return c;
        }

        /// A clock that knows input_batch (a WELCOME) but does not run: the test gives the ticks itself (Due).
        static MatchClock Welcomed(byte batch)
        {
            var c = new MatchClock();
            Assert.That(c.OnWelcome(Welcome(99, 0, batch), 1000), Is.True);
            return c;
        }

        static MatchInputSample Sample(double yaw = 0.25, double pitch = 0, ushort held = 0, double mx = 0, double my = 1,
            byte hand = 0, byte stance = 0, double view = 5000) => new MatchInputSample {
                MoveX = mx, MoveY = my, Yaw = yaw, Pitch = pitch, Held = held, Hand = hand, Stance = stance, ViewTick = view,
            };

        /// `frames` frames every frameMs after `from`: before(frame, time) first (the UI's events), then Begin and a
        /// sample for each tick due. The time of the last frame.
        static double Frames(MatchInputPacker p, double from, int frames, double frameMs, Func<uint, MatchInputSample> make,
            Action<int, double> before = null, List<int> dueEachFrame = null)
        {
            double t = from;
            for (int f = 0; f < frames; f++)
            {
                t += frameMs;
                before?.Invoke(f, t);
                int n = p.Begin(t);
                dueEachFrame?.Add(n);
                for (int i = 0; i < n; i++) p.Add(make(p.NextSeq));
            }
            return t;
        }

        // --- the vectors ---------------------------------------------------------------------------------------

        /// The sample a vector's tick means: its stick and look as the room reads them back, its held buttons (and
        /// ASSIST) in the sample, its presses through Press before the tick (Pack).
        static MatchInputSample SampleOf(in MatchInputTick t, double view) => new MatchInputSample {
            MoveX = MatchQuant.StickOf8(t.MoveX), MoveY = MatchQuant.StickOf8(t.MoveY),
            Yaw = MatchQuant.YawOf16(t.Yaw), Pitch = MatchQuant.PitchOf16(t.Pitch),
            Held = (ushort)(t.Buttons & MatchInputPacker.SampleButtons), Hand = t.Hand, Stance = t.Stance, ViewTick = view,
        };

        /// The INPUT vector's ticks given to a packer of its count, at its seq: the INPUT it sent.
        static byte[] Pack(string name, out MatchInputTick[] wire, out MatchInputTick[] packed)
        {
            Dictionary<string, object> f = Message(name).Fields;
            var list = Arr(f["ticks"]);
            wire = new MatchInputTick[list.Count];
            for (int i = 0; i < wire.Length; i++) wire[i] = InputTick(Obj(list[i]), name);
            double view = L(f["viewTick"]) + L(f["viewFrac"]) / 256.0;
            var sink = new InputCapture();
            var p = new MatchInputPacker(Welcomed(checked((byte)wire.Length)), sink);
            p.Due(checked((uint)L(f["seq"])), wire.Length, true);
            packed = new MatchInputTick[wire.Length];
            for (int i = 0; i < wire.Length; i++)
            {
                p.Press((ushort)(wire[i].Buttons & MatchButtons.Presses));
                packed[i] = p.Add(SampleOf(wire[i], view + i));
            }
            Assert.That(sink.Count, Is.EqualTo(1), name + ": one INPUT, when its last tick came");
            Assert.That(p.Waiting, Is.EqualTo(0));
            return sink.Bytes[0];
        }

        [Test]
        public void TheVectorsInputAnHonestPhoneSendsComesOutByteForByte()
        {
            byte[] got = Pack("input_2_ticks", out MatchInputTick[] wire, out MatchInputTick[] packed);
            Assert.That(HexOf(got, got.Length), Is.EqualTo(HexOf(Message("input_2_ticks").Bytes, Message("input_2_ticks").Bytes.Length)));
            for (int i = 0; i < wire.Length; i++)
            {
                Assert.That(packed[i], Is.EqualTo(wire[i]), "tick " + S(i) + " as Add gave it");
                Assert.That(MatchInputLimits.Read(wire[i]).Impossible, Is.False, "the vector's tick " + S(i) + " is possible");
            }
            // its press (JUMP on tick 1) went through Press, its held FIRE and SPRINT through the sample
            Assert.That(wire[0].Buttons, Is.EqualTo(MatchButtons.Fire | MatchButtons.Sprint));
            Assert.That(wire[1].Buttons, Is.EqualTo(MatchButtons.Fire | MatchButtons.Jump));
        }

        [Test]
        public void TheVectorsOtherInputComesOutWithItsImpossibleValuesAsTheRoomClampsThem()
        {
            // input_4_ticks is a codec vector of extremes: tick 0 a stick of (1, -1), 1.41 long, and the pitch 90
            // degrees; tick 1 the pitch -90. The room counts both ticks as impossible; the phone never sends them.
            byte[] want = (byte[])Message("input_4_ticks").Bytes.Clone();
            byte[] got = Pack("input_4_ticks", out MatchInputTick[] wire, out MatchInputTick[] packed);
            Assert.That(MatchInputLimits.Read(wire[0]).Impossible, Is.True, "a stick of 1.41 and a pitch of 90 degrees");
            Assert.That(MatchInputLimits.Read(wire[1]).Impossible, Is.True, "a pitch of -90 degrees");
            Assert.That(MatchInputLimits.Read(wire[2]).Impossible, Is.False);
            Assert.That(MatchInputLimits.Read(wire[3]).Impossible, Is.False);

            // what the phone sends instead: the stick cut to length 1 along its own direction, the pitch at its limits
            Assert.That(packed[0].MoveX, Is.EqualTo((sbyte)90));
            Assert.That(packed[0].MoveY, Is.EqualTo((sbyte)-90));
            Assert.That(packed[0].Pitch, Is.EqualTo((short)22573), "62 degrees");
            Assert.That(packed[1].Pitch, Is.EqualTo((short)-25485), "-70 degrees");
            Assert.That(packed[0].Pitch, Is.EqualTo(MatchQuant.Pitch16(MatchProtocol.PitchMax)));
            Assert.That(packed[1].Pitch, Is.EqualTo(MatchQuant.Pitch16(MatchProtocol.PitchMin)));
            int at = MatchProtocol.InputHeadBytes;
            want[at] = 90;
            want[at + 1] = unchecked((byte)-90);
            MatchWire.PutI16(want, at + 4, 22573);
            MatchWire.PutI16(want, at + MatchProtocol.TickBytes + 4, -25485);
            Assert.That(HexOf(got, got.Length), Is.EqualTo(HexOf(want, want.Length)), "the rest byte for byte: the yaws 0, 65535, 16384 and 32768, the buttons, hands and stances");
            for (int i = 0; i < packed.Length; i++)
            {
                MatchStepInput r = MatchInputLimits.Read(packed[i]);
                Assert.That(r.Impossible, Is.False, "packed tick " + S(i));
                Assert.That(packed[i].Buttons, Is.EqualTo(wire[i].Buttons), "tick " + S(i) + ": held, presses and ASSIST");
            }
        }

        [Test]
        public void EveryLookAndStickConversionOfTheVectorsGoesThroughTheTick()
        {
            var q = Quant;
            int n = 0;
            foreach (object pair in Arr(q["yaw16"]))
            {
                var a = Arr(pair);
                MatchInputLimits.ToTick(Sample(yaw: D(a[0])), 0, out MatchInputTick t);
                Assert.That(t.Yaw, Is.EqualTo(checked((ushort)L(a[1]))), "yaw16(" + F(D(a[0])) + ")");
                n++;
            }
            foreach (object pair in Arr(q["pitch16"]))
            {
                var a = Arr(pair);
                double rad = D(a[0]);
                MatchInputLimits.ToTick(Sample(pitch: rad), 0, out MatchInputTick t);
                // inside PITCH_MIN .. PITCH_MAX the vector's own number; past them the limit's (the phone keeps the
                // pitch there: the vector's +-32767 for +-90 degrees would be impossible)
                short want = rad > MatchProtocol.PitchMax ? MatchQuant.Pitch16(MatchProtocol.PitchMax)
                    : rad < MatchProtocol.PitchMin ? MatchQuant.Pitch16(MatchProtocol.PitchMin) : checked((short)L(a[1]));
                Assert.That(t.Pitch, Is.EqualTo(want), "pitch16(" + F(rad) + ")");
                if (rad >= MatchProtocol.PitchMin && rad <= MatchProtocol.PitchMax) Assert.That(t.Pitch, Is.EqualTo(L(a[1])));
                n++;
            }
            foreach (object pair in Arr(q["stick8"]))
            {
                var a = Arr(pair);
                double x = D(a[0]);
                MatchInputLimits.ToTick(Sample(mx: x, my: 0), 0, out MatchInputTick t);
                Assert.That(t.MoveX, Is.EqualTo(checked((sbyte)L(a[1]))), "stick8(" + F(x) + ") right");
                MatchInputLimits.ToTick(Sample(mx: 0, my: x), 0, out t);
                Assert.That(t.MoveY, Is.EqualTo(checked((sbyte)L(a[1]))), "stick8(" + F(x) + ") forward");
                n++;
            }
            Assert.That(n, Is.EqualTo(Arr(q["yaw16"]).Count + Arr(q["pitch16"]).Count + Arr(q["stick8"]).Count));
            Assert.That(n, Is.EqualTo(15), "6 yaws, 5 pitches, 4 sticks");
        }

        // --- the look wraps ----------------------------------------------------------------------------------------

        [Test]
        public void TheLookWrapsAsTheDesignSays()
        {
            ushort YawOf(double yaw)
            {
                Assert.That(MatchInputLimits.ToTick(Sample(yaw: yaw), 0, out MatchInputTick t), Is.EqualTo(0), "a yaw is never cleaned: " + F(yaw));
                return t.Yaw;
            }

            // any number of turns either way: the same yaw16 (player.gd's aim_yaw is never wrapped)
            var r = new SimRandom(11);
            for (int i = 0; i < 2000; i++)
            {
                double yaw = (r.Next() * 65536 - 0.5) * YawStep;
                double off = (yaw / YawStep) % 1;
                if (Math.Abs(Math.Abs(off) - 0.5) < 0.01) continue;        // (a half step: the last bit decides)
                ushort want = YawOf(yaw);
                for (int k = -1000; k <= 1000; k += 37) Assert.That(YawOf(yaw + 2 * Math.PI * k), Is.EqualTo(want), F(yaw) + " + " + S(k) + " turns");
            }
            // 2 pi is 0, and so is a yaw that rounds up to it from either side (the design's 0 .. 2 pi)
            Assert.That(YawOf(2 * Math.PI), Is.EqualTo(0));
            Assert.That(YawOf(2 * Math.PI - 0.4 * YawStep), Is.EqualTo(0));
            Assert.That(YawOf(2 * Math.PI - 0.6 * YawStep), Is.EqualTo(65535));
            Assert.That(YawOf(-0.4 * YawStep), Is.EqualTo(0));
            Assert.That(YawOf(-0.6 * YawStep), Is.EqualTo(65535));
            Assert.That(YawOf(-Math.PI / 2), Is.EqualTo(49152));
            Assert.That(YawOf(-2 * Math.PI), Is.EqualTo(0));
            Assert.That(YawOf(-7 * Math.PI), Is.EqualTo(32768));

            // a look turning through 0 either way: one step a tick, the wire wrapping 65535 <-> 0, never a jump; and
            // what the room reads back is the sample's direction within half a step
            foreach (double speed in new[] { 3.7, -3.7, 200.3, -200.3 })
            {
                ushort last = YawOf(-40 * speed * YawStep);
                for (int i = -39; i <= 40; i++)
                {
                    double yaw = i * speed * YawStep;
                    ushort y = YawOf(yaw);
                    int d = (y - last + 65536 + 32768) % 65536 - 32768;     // the turn, the short way
                    Assert.That(Math.Abs(d - speed), Is.LessThanOrEqualTo(1), "a turn of " + F(speed) + " steps a tick at " + F(yaw));
                    MatchInputLimits.ToTick(Sample(yaw: yaw), 0, out MatchInputTick t);
                    MatchStepInput read = MatchInputLimits.Read(t);
                    Assert.That(read.Yaw, Is.GreaterThanOrEqualTo(0).And.LessThan(2 * Math.PI));
                    double off = Math.IEEERemainder(read.Yaw - yaw, 2 * Math.PI);
                    Assert.That(Math.Abs(off), Is.LessThanOrEqualTo(YawStep / 2 + 1e-12), "the room's yaw is the sample's");
                    last = y;
                }
            }

            // no number: 0, counted
            foreach (double bad in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity })
            {
                Assert.That(MatchInputLimits.ToTick(Sample(yaw: bad), 0, out MatchInputTick t), Is.EqualTo(MatchInputLimits.NotANumber));
                Assert.That(t.Yaw, Is.EqualTo(0));
            }
            // the pitch does not wrap: it stays at its limits
            Assert.That(MatchInputLimits.ToTick(Sample(pitch: 2 * Math.PI + 0.1), 0, out MatchInputTick up), Is.EqualTo(MatchInputLimits.PitchKept));
            Assert.That(up.Pitch, Is.EqualTo(MatchQuant.Pitch16(MatchProtocol.PitchMax)));
        }

        // --- nothing impossible ------------------------------------------------------------------------------------

        [Test]
        public void TheRoomsCheckOfTheStickIsItsIntegerRuleForEveryBytePair()
        {
            // room.js: x = mx / 127, y = my / 127; -128 or hypot(x, y) > 1.01 is impossible. In integers that is
            // mx^2 + my^2 > (1.01 x 127)^2 = 16453.19: no pair lies within a rounding of the edge, so the room's
            // Math.hypot and the port's square root give the same answer for every pair.
            int possible = 0;
            for (int mx = -128; mx <= 127; mx++)
                for (int my = -128; my <= 127; my++)
                {
                    var t = new MatchInputTick { MoveX = (sbyte)mx, MoveY = (sbyte)my };
                    bool want = mx == -128 || my == -128 || mx * mx + my * my >= 16454;
                    Assert.That(MatchInputLimits.Read(t).Impossible, Is.EqualTo(want), "stick " + S(mx) + ", " + S(my));
                    if (!want) possible++;
                    double h = Math.Sqrt(mx * mx + my * my) / 127;
                    Assert.That(Math.Abs(h - MatchProtocol.StickMax), Is.GreaterThan(1e-6), "no pair at the edge");
                }
            Assert.That(possible, Is.GreaterThan(50000));
            Assert.That(MatchInputLimits.Read(new MatchInputTick { MoveX = 127, MoveY = 18 }).Impossible, Is.False, "16453");
            Assert.That(MatchInputLimits.Read(new MatchInputTick { MoveX = 127, MoveY = 19 }).Impossible, Is.True, "16490");
        }

        [Test]
        public void TheRoomsReadingClampsAndCountsWhatIsPastItsMargins()
        {
            MatchStepInput Read(MatchInputTick t) => MatchInputLimits.Read(t);

            // the pitch: PITCH_MIN .. PITCH_MAX, 0.5 degree of slack each way before it counts
            short Over(double rad) => MatchQuant.Pitch16(rad);
            double slack = MatchProtocol.PitchSlack;
            foreach (double inside in new[] { MatchProtocol.PitchMax + slack - 2 * PitchStep, MatchProtocol.PitchMin - slack + 2 * PitchStep })
            {
                MatchStepInput r = Read(new MatchInputTick { Pitch = Over(inside) });
                Assert.That(r.Impossible, Is.False, "inside the slack: clamped, not counted");
                Assert.That(r.Pitch, Is.EqualTo(inside > 0 ? MatchProtocol.PitchMax : MatchProtocol.PitchMin));
            }
            foreach (double past in new[] { MatchProtocol.PitchMax + slack + 2 * PitchStep, MatchProtocol.PitchMin - slack - 2 * PitchStep })
                Assert.That(Read(new MatchInputTick { Pitch = Over(past) }).Impossible, Is.True, "past the slack");
            Assert.That(Read(new MatchInputTick { Pitch = 32767 }).Impossible, Is.True, "90 degrees");
            Assert.That(Read(new MatchInputTick { Pitch = 7301 }).Pitch16, Is.EqualTo(7301), "a pitch inside its limits is read as sent");

            // hand, stance and the buttons
            MatchStepInput h = Read(new MatchInputTick { Hand = 3 });
            Assert.That(h.Impossible && h.Hand == 2, Is.True, "a hand of 3: impossible, clamped to 2");
            MatchStepInput s = Read(new MatchInputTick { Stance = 255 });
            Assert.That(s.Impossible && s.Stance == 2, Is.True, "a stance of 255: impossible, clamped to 2");
            MatchStepInput b = Read(new MatchInputTick { Buttons = 0x0401 });
            Assert.That(b.Impossible && b.Buttons == MatchButtons.Fire, Is.True, "bit 10: impossible, cleared");
            Assert.That(Read(new MatchInputTick { Buttons = MatchButtons.Known, Hand = 2, Stance = 2 }).Impossible, Is.False);
            MatchStepInput m = Read(new MatchInputTick { MoveX = -128 });
            Assert.That(m.Impossible, Is.True, "-128 is not on the stick's scale");
            Assert.That(m.MoveX, Is.EqualTo(-128 / 127.0), "read as the room reads it (byte / 127)");
        }

        [Test]
        public void NothingThePhoneSendsIsImpossible()
        {
            // a fuzz of samples, sane and not: sticks to 10 long, looks of a million radians, pitches of 10, held
            // buttons of every bit, hands and stances of every byte, no-numbers
            var r = new SimRandom(1234);
            double Any(double scale)
            {
                double u = r.Next();
                if (u < 0.01) return double.NaN;
                if (u < 0.015) return double.PositiveInfinity;
                if (u < 0.02) return double.NegativeInfinity;
                if (u < 0.3) return (r.Next() * 2 - 1);            // the usual range
                return (r.Next() * 2 - 1) * scale;
            }
            int cut = 0, kept = 0;
            for (int i = 0; i < 200000; i++)
            {
                var s = new MatchInputSample {
                    MoveX = Any(10), MoveY = Any(10), Yaw = Any(1e6), Pitch = Any(10),
                    Held = (ushort)r.NextU64(), Hand = (byte)(r.Next() < 0.8 ? r.Next() * 3 : r.Next() * 256),
                    Stance = (byte)(r.Next() < 0.8 ? r.Next() * 3 : r.Next() * 256), ViewTick = Any(1e9),
                };
                ushort buttons = (ushort)r.NextU64();
                int changed = MatchInputLimits.ToTick(s, buttons, out MatchInputTick t);
                MatchStepInput read = MatchInputLimits.Read(t);
                Assert.That(read.Impossible, Is.False, "sample " + S(i) + " " + t);
                Assert.That(t.MoveX, Is.Not.EqualTo((sbyte)-128));
                Assert.That(t.MoveY, Is.Not.EqualTo((sbyte)-128));
                double len = Math.Sqrt(read.MoveX * read.MoveX + read.MoveY * read.MoveY);
                Assert.That(len, Is.LessThanOrEqualTo(1.006), "the quantising adds at most 0.006 to a stick of 1");
                Assert.That(read.Pitch16, Is.EqualTo(t.Pitch), "the room steps the pitch the phone sent");
                Assert.That(t.Buttons, Is.EqualTo(buttons & MatchButtons.Known));
                if ((changed & MatchInputLimits.StickCut) != 0) cut++;
                if ((changed & MatchInputLimits.PitchKept) != 0) kept++;
                // a sane sample is what the room reads, within the wire's steps
                bool sane = double.IsFinite(s.MoveX) && double.IsFinite(s.MoveY) && double.IsFinite(s.Yaw) && double.IsFinite(s.Pitch)
                    && s.MoveX * s.MoveX + s.MoveY * s.MoveY <= 1 && s.Pitch >= MatchProtocol.PitchMin && s.Pitch <= MatchProtocol.PitchMax;
                if (sane)
                {
                    Assert.That(changed & ~(MatchInputLimits.HandKept | MatchInputLimits.StanceKept | MatchInputLimits.ButtonsKept), Is.EqualTo(0));
                    Assert.That(Math.Abs(read.MoveX - s.MoveX), Is.LessThanOrEqualTo(0.5 / 127 + 1e-12));
                    Assert.That(Math.Abs(read.MoveY - s.MoveY), Is.LessThanOrEqualTo(0.5 / 127 + 1e-12));
                    Assert.That(Math.Abs(read.Pitch - s.Pitch), Is.LessThanOrEqualTo(PitchStep / 2 + 1e-12));
                    Assert.That(Math.Abs(Math.IEEERemainder(read.Yaw - s.Yaw, 2 * Math.PI)), Is.LessThanOrEqualTo(YawStep / 2 + 1e-9));
                }
                else if (double.IsFinite(s.MoveX) && double.IsFinite(s.MoveY) && s.MoveX * s.MoveX + s.MoveY * s.MoveY > 1.0000001)
                {
                    // a stick past 1 keeps its direction (fighter.gd limit_length)
                    double l = Math.Sqrt(s.MoveX * s.MoveX + s.MoveY * s.MoveY);
                    Assert.That(Math.Abs(read.MoveX - s.MoveX / l), Is.LessThanOrEqualTo(0.5 / 127 + 1e-9));
                    Assert.That(Math.Abs(read.MoveY - s.MoveY / l), Is.LessThanOrEqualTo(0.5 / 127 + 1e-9));
                }
            }
            Assert.That(cut, Is.GreaterThan(10000), "the fuzz cut sticks");
            Assert.That(kept, Is.GreaterThan(10000), "and kept pitches");
            // every direction of a stick at its full length is possible, and never longer than the design's 0.006
            double most = 0;
            for (int i = 0; i < 100000; i++)
            {
                double a = i * 2 * Math.PI / 100000;
                MatchInputLimits.ToTick(Sample(mx: Math.Cos(a), my: Math.Sin(a)), 0, out MatchInputTick t);
                MatchStepInput read = MatchInputLimits.Read(t);
                Assert.That(read.Impossible, Is.False);
                most = Math.Max(most, Math.Sqrt(read.MoveX * read.MoveX + read.MoveY * read.MoveY));
            }
            TestContext.WriteLine("the longest stick sent at full length: " + most.ToString("0.000000", CultureInfo.InvariantCulture));
            Assert.That(most - 1, Is.LessThanOrEqualTo(0.006));
        }

        // --- presses -----------------------------------------------------------------------------------------------

        [Test]
        public void APressGoesOnTheNextTickAndThatOneOnly()
        {
            var sink = new InputCapture();
            var p = new MatchInputPacker(Running(), sink);
            double t = Frames(p, 1080, 60, 1000.0 / 60, s => Sample());
            p.Press(MatchButtons.Jump);
            Assert.That(p.PressesWaiting(MatchButtons.Jump), Is.EqualTo(1));
            t += 1000.0 / 60;
            int n = p.Begin(t);
            Assert.That(n, Is.EqualTo(1));
            uint seq = p.NextSeq;
            Assert.That(p.Add(Sample()).Buttons, Is.EqualTo(MatchButtons.Jump), "the next tick");
            Assert.That(p.PressesWaiting(MatchButtons.Jump), Is.EqualTo(0));
            Frames(p, t, 60, 1000.0 / 60, s => Sample());
            Dictionary<uint, MatchInputTick> sent = sink.BySeq();
            Assert.That(sent[seq].Buttons, Is.EqualTo(MatchButtons.Jump));
            Assert.That(sink.With(MatchButtons.Jump), Is.EqualTo(1), "that one only");
            Assert.That(p.PressesMade, Is.EqualTo(1));
            Assert.That(p.PressesSent, Is.EqualTo(1));

            // every press, each on one tick, together on the same tick when pressed together
            p.Press(MatchButtons.Presses);
            Assert.That(p.PressesMade, Is.EqualTo(6));
            Frames(p, t + 1000, 30, 1000.0 / 60, s => Sample());
            foreach (ushort b in new[] { MatchButtons.Jump, MatchButtons.Reload, MatchButtons.Heal, MatchButtons.Throw, MatchButtons.Wall })
                Assert.That(sink.With(b), Is.EqualTo(b == MatchButtons.Jump ? 2 : 1), "button " + S(b));
            Assert.That(p.PressesSent, Is.EqualTo(6));
        }

        [Test]
        public void AtAnyFrameRateEachPressIsOnExactlyOneTick()
        {
            foreach (double fps in new[] { 144.0, 120, 90, 60, 45, 30, 20, 12 })
            {
                var sink = new InputCapture();
                var p = new MatchInputPacker(Running(), sink);
                var r = new SimRandom((ulong)fps);
                var pressedAt = new List<int>();
                var due = new List<int>();
                ushort[] kinds = { MatchButtons.Jump, MatchButtons.Reload, MatchButtons.Heal, MatchButtons.Throw, MatchButtons.Wall };
                int made = 0;
                Frames(p, 1080, (int)(fps * 20), 1000 / fps, s => Sample(), (f, now) =>
                {
                    // a press every 0.1 to 0.5 s, of a button that has none waiting (its next tick takes it)
                    if (f > 2 && r.Next() < 1 / (0.3 * fps))
                    {
                        p.Press(kinds[made % kinds.Length]);
                        made++;
                    }
                }, due);
                Assert.That(p.PressesMade, Is.EqualTo(made));
                Assert.That(p.PressesSent + p.PressesOnWaitingTicks + WaitingPresses(p), Is.EqualTo(made), F(fps) + " FPS: none lost, none twice");
                // frames without presses until no press waits, on its own or on a tick waiting for its INPUT
                for (int i = 0; i < 100 && (WaitingPresses(p) > 0 || p.PressesOnWaitingTicks > 0); i++)
                    Frames(p, 1080 + 20000 + i * 1000 / fps, 1, 1000 / fps, s => Sample());
                foreach (ushort b in kinds)
                {
                    int want = made / kinds.Length + (Array.IndexOf(kinds, b) < made % kinds.Length ? 1 : 0);
                    Assert.That(sink.With(b), Is.EqualTo(want), F(fps) + " FPS: button " + S(b) + " on one tick each");
                }
                Assert.That(p.PressesSent, Is.EqualTo(made));
                Assert.That(p.PressesDropped + p.PressesOverflow + p.TapsMerged, Is.EqualTo(0));
                Assert.That(made, Is.GreaterThan(30));
                int most = 0;
                foreach (int n in due) most = Math.Max(most, n);
                TestContext.WriteLine(F(fps) + " FPS: " + S(made) + " presses, " + S(sink.TicksSent) + " ticks sent, at most " + S(most) + " ticks a frame");
                Assert.That(sink.BySeq().Count, Is.EqualTo(sink.TicksSent), "each tick once");
            }
        }

        static int WaitingPresses(MatchInputPacker p)
        {
            int n = p.TapWaiting ? 1 : 0;
            foreach (ushort b in new[] { MatchButtons.Jump, MatchButtons.Reload, MatchButtons.Heal, MatchButtons.Throw, MatchButtons.Wall })
                n += p.PressesWaiting(b);
            return n;
        }

        [Test]
        public void TwoPressesBeforeATickGoOnTwoTicksAndAtMostFourWait()
        {
            var sink = new InputCapture();
            var p = new MatchInputPacker(Running(), sink);
            double t = Frames(p, 1080, 10, 1000.0 / 60, s => Sample());
            // a double tap of HEAL within one frame: start the med kit, stop it (Godot calls use_medkit twice)
            p.Press(MatchButtons.Heal);
            p.Press(MatchButtons.Heal);
            Assert.That(p.PressesWaiting(MatchButtons.Heal), Is.EqualTo(2));
            var seqs = new List<uint>();
            t = Frames(p, t, 10, 1000.0 / 60, s => Sample());
            Dictionary<uint, MatchInputTick> sent = sink.BySeq();
            foreach (KeyValuePair<uint, MatchInputTick> kv in sent)
                if ((kv.Value.Buttons & MatchButtons.Heal) != 0) seqs.Add(kv.Key);
            seqs.Sort();
            Assert.That(seqs.Count, Is.EqualTo(2));
            Assert.That(seqs[1], Is.EqualTo(seqs[0] + 1), "two ticks in a row");

            // six presses of one button before a tick: four wait, two are too many
            for (int i = 0; i < 6; i++) p.Press(MatchButtons.Wall);
            Assert.That(p.PressesWaiting(MatchButtons.Wall), Is.EqualTo(MatchInputPacker.MostWaiting));
            Assert.That(p.PressesOverflow, Is.EqualTo(2));
            Frames(p, t, 20, 1000.0 / 60, s => Sample());
            Assert.That(sink.With(MatchButtons.Wall), Is.EqualTo(4));
        }

        [Test]
        public void AFireTapIsFireOnOneTick()
        {
            var sink = new InputCapture();
            var p = new MatchInputPacker(Running(), sink);
            double t = Frames(p, 1080, 10, 1000.0 / 60, s => Sample());
            // the finger down and up again between two ticks: the held FIRE is off at every sample, the tap is FIRE once
            p.Press(MatchButtons.Fire);
            Assert.That(p.TapWaiting, Is.True);
            t = Frames(p, t, 10, 1000.0 / 60, s => Sample(held: 0));
            Assert.That(sink.With(MatchButtons.Fire), Is.EqualTo(1));
            Assert.That(p.TapWaiting, Is.False);

            // a press held over 5 ticks (Press at the touch, FIRE held while it lasts): FIRE on those 5 only, nothing
            // after the release
            int held = 0;
            p.Press(MatchButtons.Fire);
            t = Frames(p, t, 12, 1000.0 / 60, s => Sample(held: held++ < 5 ? MatchButtons.Fire : (ushort)0));
            Assert.That(sink.With(MatchButtons.Fire), Is.EqualTo(1 + 5));

            // two taps before one tick: one FIRE
            p.Press(MatchButtons.Fire);
            p.Press(MatchButtons.Fire);
            Assert.That(p.TapsMerged, Is.EqualTo(1));
            Frames(p, t, 10, 1000.0 / 60, s => Sample());
            Assert.That(sink.With(MatchButtons.Fire), Is.EqualTo(1 + 5 + 1));
            Assert.That(p.PressesMade, Is.EqualTo(4));
            Assert.That(p.PressesSent + p.TapsMerged, Is.EqualTo(4));
        }

        [Test]
        public void HeldButtonsGoOnEveryTickAndNothingGoesWhereItDoesNotBelong()
        {
            var sink = new InputCapture();
            var p = new MatchInputPacker(Running(), sink);
            ushort held = MatchButtons.Fire | MatchButtons.Ads | MatchButtons.Sprint | MatchButtons.Revive;
            int k = 0;
            double t = Frames(p, 1080, 30, 1000.0 / 60, s => Sample(held: (ushort)(held | (k++ % 7 == 3 ? MatchButtons.Assist : 0))));
            int ticks = sink.TicksSent;
            Assert.That(ticks, Is.GreaterThan(20));
            Assert.That(sink.With(MatchButtons.Fire), Is.EqualTo(ticks));
            Assert.That(sink.With(MatchButtons.Ads), Is.EqualTo(ticks));
            Assert.That(sink.With(MatchButtons.Sprint), Is.EqualTo(ticks));
            Assert.That(sink.With(MatchButtons.Revive), Is.EqualTo(ticks));
            int assists = 0;
            for (int i = 0; i < ticks; i++)
                if (i % 7 == 3) assists++;
            Assert.That(sink.With(MatchButtons.Assist), Is.EqualTo(assists), "ASSIST on the ticks that ask for it only");
            Assert.That(p.ForeignButtons, Is.EqualTo(0));

            // a press in a sample's Held, a reserved bit there, a held button through Press: not sent, counted
            p.Press(MatchButtons.Ads);
            Assert.That(p.ForeignButtons, Is.EqualTo(1));
            Assert.That(p.PressesMade, Is.EqualTo(0));
            long packed = p.TicksPacked;
            Frames(p, t, 20, 1000.0 / 60, s => Sample(held: MatchButtons.Jump | 0x0400));
            Assert.That(sink.With(MatchButtons.Jump), Is.EqualTo(0), "JUMP is a press: never from a sample");
            Assert.That(p.TicksPacked - packed, Is.GreaterThan(10));
            Assert.That(p.ForeignButtons, Is.EqualTo(1 + (p.TicksPacked - packed)), "each such sample counted");
            for (int i = 0; i < sink.Count; i++)
                foreach (MatchInputTick tick in sink.Ticks[i])
                    Assert.That(tick.Buttons & ~MatchButtons.Known, Is.EqualTo(0));
        }

        [Test]
        public void WithNoInputClockRunningAPressIsDropped()
        {
            var sink = new InputCapture();
            var c = new MatchClock();
            var p = new MatchInputPacker(c, sink);
            // before any WELCOME, and between a WELCOME and its socket's first PONG: no tick to put a press on
            p.Press(MatchButtons.Jump);
            Assert.That(p.Begin(500), Is.EqualTo(0));
            Assert.That(p.PressesDropped, Is.EqualTo(1));
            Assert.That(c.OnWelcome(Welcome(99, 0, 2), 1000), Is.True);
            Assert.That(c.TryPing(1000, out uint pt), Is.True);
            p.Press(MatchButtons.Reload);
            Assert.That(p.Begin(1016), Is.EqualTo(0));
            Assert.That(p.PressesDropped, Is.EqualTo(2));
            Assert.That(c.OnPong(pt, 104, 1080), Is.True);
            p.Press(MatchButtons.Heal);
            double t = Frames(p, 1080, 30, 1000.0 / 60, s => Sample());
            Assert.That(sink.With(MatchButtons.Heal), Is.EqualTo(1), "once the clock runs, the press goes");
            Assert.That(sink.With(MatchButtons.Jump) + sink.With(MatchButtons.Reload), Is.EqualTo(0));
            // the socket goes: a press then waits for nothing
            c.OnClosed(t);
            p.Press(MatchButtons.Throw);
            Assert.That(p.Begin(t + 16), Is.EqualTo(0));
            Assert.That(p.PressesDropped, Is.EqualTo(3));
            Assert.That(p.PressesWaiting(MatchButtons.Throw), Is.EqualTo(0));
        }

        // --- INPUTs and the clock ------------------------------------------------------------------------------------

        [Test]
        public void TwoOrFourTicksAnInputAsTheWelcomeSaysItsSeqAndViewTheFirstTicks()
        {
            foreach (byte batch in new byte[] { 2, 4, 8 })
            {
                var sink = new InputCapture();
                MatchClock c = Running(batch);
                var p = new MatchInputPacker(c, sink);
                var added = new Dictionary<uint, MatchInputTick>();
                var viewOf = new Dictionary<uint, double>();
                double now = 1080;
                for (int f = 0; f < 300; f++)
                {
                    now += 1000.0 / 60;
                    int n = p.Begin(now);
                    for (int i = 0; i < n; i++)
                    {
                        uint seq = p.NextSeq;
                        double view = c.TickNow(now) - 4 + i * 0.001;
                        viewOf[seq] = view;
                        added[seq] = p.Add(Sample(yaw: seq * 0.01, view: view));
                        Assert.That(p.LastSeq, Is.EqualTo(seq));
                    }
                    if (sink.Count > 0)
                        Assert.That(c.NewestSent, Is.EqualTo(sink.Seq[sink.Count - 1] + (uint)sink.Ticks[sink.Count - 1].Length - 1), "the clock hears of each INPUT");
                }
                Assert.That(p.InputBatch, Is.EqualTo(batch));
                Assert.That(sink.Count, Is.GreaterThan(20));
                for (int i = 0; i < sink.Count; i++)
                {
                    Assert.That(sink.Ticks[i].Length, Is.EqualTo(batch), "batch " + S(batch) + ": INPUT " + S(i));
                    Assert.That(sink.Bytes[i].Length, Is.EqualTo(MatchProtocol.InputBytes(batch)));
                    if (i > 0) Assert.That(sink.Seq[i], Is.EqualTo(sink.Seq[i - 1] + batch), "consecutive");
                    double want = viewOf[sink.Seq[i]];
                    Assert.That(Math.Abs(sink.View[i] - want), Is.LessThanOrEqualTo(1 / 512.0 + 1e-9), "the first tick's view, to the nearest 1/256");
                    for (int k = 0; k < batch; k++)
                        Assert.That(sink.Ticks[i][k], Is.EqualTo(added[sink.Seq[i] + (uint)k]), "the tick Add gave, at its seq");
                }
                Assert.That(sink.BySeq().Count, Is.EqualTo(sink.TicksSent));
                Assert.That(p.TicksSent + p.Waiting, Is.EqualTo(p.TicksPacked));
                Assert.That(p.ShortInputs, Is.EqualTo(0));
                Assert.That(p.ViewsUnknown, Is.EqualTo(0));
                Assert.That(sink.Seq[0], Is.EqualTo((uint)c.RunStart), "the run's first seq first");
            }
        }

        [Test]
        public void TheViewIsTheFirstTicksToTheNearest256thAndTheRoomsTickWhenNobodyIsShown()
        {
            void View(double ticks, uint tick, byte frac)
            {
                MatchInputLimits.View(ticks, out uint t, out byte f);
                Assert.That(t, Is.EqualTo(tick), F(ticks));
                Assert.That(f, Is.EqualTo(frac), F(ticks));
            }

            View(5321.5, 5321, 128);                           // input_2_ticks's
            View(0, 0, 0);
            View(1 / 512.0, 0, 1);                             // a half up
            View(1 / 512.0 - 1e-9, 0, 0);
            View(99.999, 100, 0);                              // 255.74 / 256: up to the next tick
            View(99.997, 99, 255);
            View(-3.2, 0, 0);                                  // before the room's first tick
            View(double.NaN, 0, 0);
            View(double.NegativeInfinity, 0, 0);
            View(4294967295.5, uint.MaxValue, 128);
            View(1e12, uint.MaxValue, 255);
            View(double.PositiveInfinity, uint.MaxValue, 255);

            // nobody shown yet (NaN): the room's tick now, as the clock has it when the INPUT's first tick is read
            var sink = new InputCapture();
            MatchClock c = Running();
            var p = new MatchInputPacker(c, sink);
            double now = 1080, want = double.NaN;
            while (sink.Count == 0)
            {
                now += 1000.0 / 60;
                int n = p.Begin(now);
                for (int i = 0; i < n; i++)
                {
                    if (p.Waiting == 0) want = c.TickNow(now);
                    p.Add(Sample(view: double.NaN));
                }
            }
            Assert.That(p.ViewsUnknown, Is.EqualTo(1));
            Assert.That(want, Is.GreaterThan(104), "the room's tick now, not 0");
            Assert.That(Math.Abs(sink.View[0] - want), Is.LessThanOrEqualTo(1 / 512.0 + 1e-9));
        }

        [Test]
        public void ANewRunPastTheWaitingTicksSendsThemFirstInAShorterInput()
        {
            var sink = new InputCapture();
            var p = new MatchInputPacker(Welcomed(4), sink);
            p.Due(1000, 3, true);
            p.Add(Sample());
            p.Press(MatchButtons.Jump);
            p.Add(Sample());
            Assert.That(sink.Count, Is.EqualTo(0));
            Assert.That(p.Waiting, Is.EqualTo(2));
            Assert.That(p.TicksDue, Is.EqualTo(1));
            // a stall: the clock goes on far past them (the third tick given was never added: counted)
            p.Due(1200, 4, true);
            Assert.That(p.TicksMissed, Is.EqualTo(1));
            Assert.That(sink.Count, Is.EqualTo(1), "what waited goes at once");
            Assert.That(sink.Seq[0], Is.EqualTo(1000u));
            Assert.That(sink.Ticks[0].Length, Is.EqualTo(2), "a shorter INPUT");
            Assert.That(sink.Ticks[0][1].Buttons, Is.EqualTo(MatchButtons.Jump), "with its press (the room keeps it from a late tick)");
            Assert.That(p.ShortInputs, Is.EqualTo(1));
            Assert.That(p.NextSeq, Is.EqualTo(1200u));
            for (int i = 0; i < 4; i++) p.Add(Sample());
            Assert.That(sink.Count, Is.EqualTo(2));
            Assert.That(sink.Seq[1], Is.EqualTo(1200u));
            Assert.That(sink.Ticks[1].Length, Is.EqualTo(4));
            Assert.That(p.TicksDropped, Is.EqualTo(0));
            Assert.That(p.PressesSent, Is.EqualTo(1));
        }

        [Test]
        public void ANewRunAtOrBeforeTheWaitingTicksDropsThemAndTheirPressesGoOnce()
        {
            // the early rebase: the room dropped ticks as early and holds the ones up to ack_seq + queue; the clock goes
            // on from the next, so seqs this phone packed come again
            var sink = new InputCapture();
            var p = new MatchInputPacker(Welcomed(4), sink);
            p.Due(2000, 3, true);
            p.Add(Sample(yaw: 1));
            p.Press(MatchButtons.Heal);
            p.Add(Sample(yaw: 2));
            p.Press(MatchButtons.Fire);
            p.Press(MatchButtons.Throw);
            p.Add(Sample(yaw: 3));
            Assert.That(p.Waiting, Is.EqualTo(3));
            p.Due(2001, 4, true);
            Assert.That(sink.Count, Is.EqualTo(1), "the tick before the new run goes on its own");
            Assert.That(sink.Seq[0], Is.EqualTo(2000u));
            Assert.That(sink.Ticks[0].Length, Is.EqualTo(1));
            Assert.That(p.TicksDropped, Is.EqualTo(2), "2001 and 2002 come again");
            Assert.That(p.PressesWaiting(MatchButtons.Heal), Is.EqualTo(1), "the dropped ticks' presses wait again");
            Assert.That(p.PressesWaiting(MatchButtons.Throw), Is.EqualTo(1));
            Assert.That(p.TapWaiting, Is.True);
            Assert.That(p.PressesCarried, Is.EqualTo(3));
            Assert.That(p.NextSeq, Is.EqualTo(2001u));
            for (int i = 0; i < 4; i++) p.Add(Sample(yaw: 10 + i));
            Assert.That(sink.Count, Is.EqualTo(2));
            Assert.That(sink.Seq[1], Is.EqualTo(2001u));
            Dictionary<uint, MatchInputTick> sent = sink.BySeq();
            Assert.That(sent.Count, Is.EqualTo(5), "2000 .. 2004, each once");
            Assert.That(sink.With(MatchButtons.Heal), Is.EqualTo(1), "every press once in all");
            Assert.That(sink.With(MatchButtons.Throw), Is.EqualTo(1));
            Assert.That(sink.With(MatchButtons.Fire), Is.EqualTo(1));
            Assert.That(sent[2001].Buttons, Is.EqualTo(MatchButtons.Heal | MatchButtons.Throw | MatchButtons.Fire), "on the next tick");
            Assert.That(sent[2001].Yaw, Is.EqualTo(MatchQuant.Yaw16(10)), "the seq sampled again");
            Assert.That(p.PressesMade, Is.EqualTo(3));
            Assert.That(p.PressesSent, Is.EqualTo(3));

            // a run back before every waiting tick: all of them dropped, nothing sent of them
            p.Due(2005, 2, false);
            p.Press(MatchButtons.Wall);
            p.Add(Sample());
            p.Add(Sample());
            Assert.That(p.Waiting, Is.EqualTo(2));
            p.Due(2003, 4, true);
            Assert.That(sink.Count, Is.EqualTo(2), "nothing before the run waited");
            Assert.That(p.TicksDropped, Is.EqualTo(4));
            Assert.That(p.PressesWaiting(MatchButtons.Wall), Is.EqualTo(1));
        }

        [Test]
        public void ANewSocketDropsWhatWaitedForTheOldOne()
        {
            var sink = new InputCapture();
            MatchClock c = Running(4);
            var p = new MatchInputPacker(c, sink);
            double t = 1080;
            // frames until a frame ends with two ticks waiting for their INPUT, the second with a press
            bool pressed = false;
            for (int f = 0; f < 100 && !(pressed && p.Waiting == 2); f++)
            {
                t += 1000.0 / 60;
                int n = p.Begin(t);
                for (int i = 0; i < n; i++)
                {
                    if (!pressed && sink.Count > 0 && p.Waiting == 1)
                    {
                        p.Press(MatchButtons.Reload);
                        pressed = true;
                    }
                    p.Add(Sample());
                }
            }
            Assert.That(pressed && p.Waiting == 2, Is.True, "two ticks waiting, the second with RELOAD");
            int sentBefore = sink.Count;
            Assert.That(p.PressesOnWaitingTicks, Is.EqualTo(1));
            // the line drops; a reconnect's WELCOME on a new socket, its first PONG
            c.OnClosed(t + 5);
            Assert.That(p.Begin(t + 10), Is.EqualTo(0));
            Assert.That(c.OnWelcome(Welcome(400, 280, 4), t + 900), Is.True);
            Assert.That(c.TryPing(t + 900, out uint pt), Is.True);
            Assert.That(c.OnPong(pt, 402, t + 980), Is.True);
            Frames(p, t + 980, 60, 1000.0 / 60, s => Sample());
            Assert.That(p.TicksDropped, Is.EqualTo(2));
            Assert.That(p.PressesDropped, Is.EqualTo(1), "the reconnect took longer than a press should wait");
            Assert.That(sink.With(MatchButtons.Reload), Is.EqualTo(0));
            Assert.That(sink.Count, Is.GreaterThan(sentBefore));
            Assert.That(sink.Seq[sentBefore], Is.GreaterThanOrEqualTo(280u), "the new socket starts at its next_seq or past it");
            Assert.That(p.ShortInputs, Is.EqualTo(0), "nothing of the old socket's went on the new one");
        }

        [Test]
        public void AnAddWithNoTickDueThrowsAndTheResetForgetsTheMatch()
        {
            var sink = new InputCapture();
            var p = new MatchInputPacker(Welcomed(2), sink);
            Assert.Throws<InvalidOperationException>(() => p.Add(Sample()));
            p.Due(10, 1, true);
            p.Add(Sample());
            Assert.Throws<InvalidOperationException>(() => p.Add(Sample()), "one Add for each tick given");
            p.Press(MatchButtons.Jump);
            p.Reset();
            Assert.That(p.Waiting + p.TicksDue + p.PressesWaiting(MatchButtons.Jump), Is.EqualTo(0));
            Assert.That(p.TicksPacked + p.PressesMade + p.Runs, Is.EqualTo(0));
            Assert.Throws<ArgumentNullException>(() => new MatchInputPacker(null, sink));
            Assert.Throws<ArgumentNullException>(() => new MatchInputPacker(new MatchClock(), null));
            Assert.Throws<InvalidOperationException>(() => new MatchInputPacker(new MatchClock(), sink).Due(0, 2, true), "no WELCOME, no input_batch");
        }

        // --- allocations -------------------------------------------------------------------------------------------

        sealed class QuietSink : IMatchInputSink
        {
            readonly byte[] last = new byte[MatchProtocol.MaxClientBytes];
            readonly MatchClientMessage m = new MatchClientMessage();
            public int Inputs, Bad;

            public void SendInput(ReadOnlySpan<byte> input)
            {
                input.CopyTo(last);
                if (MatchCodec.DecodeClient(new ReadOnlySpan<byte>(last, 0, input.Length), m) != MatchDecodeError.None) Bad++;
                Inputs++;
            }
        }

        static byte[] garbage;

        /// The bytes this thread allocated while `body` ran `times` times (after one run to warm it).
        static long Allocated(Action body, int times)
        {
            body();
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < times; i++) body();
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }

        [Test, Category("NotOnThePhone")]   // (IL2CPP counts no thread's allocations)
        public void NothingIsAllocatedPerTick()
        {
            // The thread's own count where the runtime keeps one (.NET); Unity's Mono (its Boehm collector) counts no
            // thread's bytes, so there the Test Framework's GC.Alloc recorder measures, once it has seen a 1 KB array
            // (else its "nothing" below would prove nothing). MatchClockTests measures the same way.
            long probe = Allocated(() => garbage = new byte[1024], 4);
            bool counted = probe >= 4 * 1024;
            if (!counted)
            {
#if UNITY_5_3_OR_NEWER
                TestContext.WriteLine("GC.GetAllocatedBytesForCurrentThread counted " + S(probe) + " of 4096 bytes: Unity's GC.Alloc recorder measures instead");
                Assert.That(() => { garbage = new byte[1024]; }, UnityEngine.TestTools.Constraints.Is.AllocatingGCMemory(), "Unity's GC.Alloc recorder, given a 1 KB array");
#else
                Assert.Fail("GC.GetAllocatedBytesForCurrentThread counted " + S(probe) + " of 4096 bytes on this runtime");
#endif
            }
            foreach (byte batch in new byte[] { 2, 4 })
            {
                var sink = new QuietSink();
                MatchClock c = Running(batch);
                var p = new MatchInputPacker(c, sink);
                var s = Sample(view: double.NaN);
                double now = 1080;
                void Run(int frames)
                {
                    for (int f = 0; f < frames; f++)
                    {
                        now += 1000.0 / 60;
                        if (f % 13 == 0) p.Press(MatchButtons.Jump | MatchButtons.Fire);
                        if (f % 17 == 0) p.Press(MatchButtons.Heal);
                        int n = p.Begin(now);
                        for (int i = 0; i < n; i++)
                        {
                            s.Yaw += 0.013;
                            s.Held = (ushort)((f & 1) != 0 ? MatchButtons.Fire : 0);
                            p.Add(in s);
                        }
                        if (f == 500) p.Due(p.NextSeq + 30, 1, true);       // a new run in the middle
                        if (p.TicksDue > 0) p.Add(in s);
                    }
                }
                Run(200);                                                   // warm
                string bytes = "none";
                if (counted)
                {
                    long before = GC.GetAllocatedBytesForCurrentThread();
                    Run(1000);
                    long n = GC.GetAllocatedBytesForCurrentThread() - before;
                    Assert.That(n, Is.EqualTo(0), "batch " + S(batch) + ": bytes allocated by 1000 frames");
                    bytes = S(n) + " bytes";
                }
                else
                {
#if UNITY_5_3_OR_NEWER
                    // (Unity's Is and its extension method are named in full: a `using` of their namespace would make
                    // every Is in this file ambiguous.)
                    Assert.That(() => Run(1000), UnityEngine.TestTools.Constraints.ConstraintExtensions.AllocatingGCMemory(Is.Not), "batch " + S(batch) + ": 1000 frames");
                    bytes = "no GC.Alloc";
#endif
                }
                Assert.That(sink.Inputs, Is.GreaterThan(1000 / batch - 10));
                Assert.That(sink.Bad, Is.EqualTo(0));
                Assert.That(p.TicksSent, Is.GreaterThan(1150), "the frames packed what a session's do");
                TestContext.WriteLine("batch " + S(batch) + ": " + S(sink.Inputs) + " INPUTs, " + S(p.TicksSent) + " ticks, " + bytes + " allocated");
            }
        }
    }
}
