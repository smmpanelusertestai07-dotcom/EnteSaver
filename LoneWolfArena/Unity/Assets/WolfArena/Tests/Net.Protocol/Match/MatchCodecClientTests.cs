// unet lane, tests only: Assets/WolfArena/Tests/Net.Protocol/Match/MatchCodecClientTests.cs. MatchCodec's part 1,
// the phone's messages (design/MATCH_SERVER.txt CLIENT -> ROOM: HELLO, INPUT, PING, PONG, PICK, READY, LEAVE),
// against Goldens/Match/protocol_v1.json, which the room's own codec made (server/match/test/vectors.mjs on
// lane/matchsrv at c59ec9c): each of the phone's messages encodes to the room's exact bytes from its fields
// (through the generic encoder and through the phone's own writers) and decodes back to exactly its fields; each
// refused one is refused for the reason the file names. Also codec.test.mjs's checks of the phone's side (every
// message round trips; one byte short or long; unknown types, other versions, bad counts, bad tickets; what the
// encoder refuses), every cut and every extra byte, the ticket's bytes, 1 .. 8 ticks, the byte order, two's
// complement and IEEE singles (MatchWire, MatchReader), arbitrary bytes, and zero allocations for a tick's
// messages.
using System;
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using WolfArena.Net.Protocol.Match;
using static WolfArena.Net.Protocol.Tests.Match.MatchVectors;

namespace WolfArena.Net.Protocol.Tests.Match
{
    public class MatchCodecClientTests
    {
        static string S(long v) => v.ToString(CultureInfo.InvariantCulture);

        static string Hex(byte[] b) => HexOf(b, b.Length);

        static string Hex(ReadOnlySpan<byte> b) => HexOf(b.ToArray(), b.Length);

        static IEnumerable<MatchVector> PhoneMessages()
        {
            foreach (MatchVector v in Messages)
                if (!v.FromRoom) yield return v;
        }

        static IEnumerable<MatchVector> PhoneRefusals()
        {
            foreach (MatchVector v in Bad)
                if (!v.FromRoom) yield return v;
        }

        static MatchDecodeError Decode(byte[] bytes, MatchClientMessage into = null) =>
            MatchCodec.DecodeClient(bytes, into ?? new MatchClientMessage());

        // --- the vectors' fields <-> MatchClientMessage ----------------------------------------------------------

        /// The fields codec.js's layout gives each of the phone's messages, and an INPUT tick's (its TICK layout).
        static readonly Dictionary<byte, string[]> FieldNames = new Dictionary<byte, string[]> {
            [ClientMsg.Hello] = new[] { "type", "proto", "numbers", "ticket" },
            [ClientMsg.Input] = new[] { "type", "count", "seq", "viewTick", "viewFrac", "ticks" },
            [ClientMsg.Ping] = new[] { "type", "time" },
            [ClientMsg.Pong] = new[] { "type", "time" },
            [ClientMsg.Pick] = new[] { "type", "gun" },
            [ClientMsg.Ready] = new[] { "type", "ready" },
            [ClientMsg.Leave] = new[] { "type" },
        };

        static readonly string[] TickNames = { "mx", "my", "yaw", "pitch", "buttons", "hand", "stance" };

        /// The file has exactly the fields the codec knows: a field the contract adds is not silently dropped here.
        static void SameNames(Dictionary<string, object> fields, string[] names, string what)
        {
            var want = new HashSet<string>(names, StringComparer.Ordinal);
            var have = new HashSet<string>(fields.Keys, StringComparer.Ordinal);
            Assert.That(have.SetEquals(want), Is.True, what + ": the fields " + string.Join(", ", fields.Keys) + ", MatchCodec knows " + string.Join(", ", names));
        }

        static MatchInputTick TickOf(Dictionary<string, object> t, string what)
        {
            SameNames(t, TickNames, what);
            return new MatchInputTick {
                MoveX = checked((sbyte)L(t["mx"])),
                MoveY = checked((sbyte)L(t["my"])),
                Yaw = checked((ushort)L(t["yaw"])),
                Pitch = checked((short)L(t["pitch"])),
                Buttons = checked((ushort)L(t["buttons"])),
                Hand = checked((byte)L(t["hand"])),
                Stance = checked((byte)L(t["stance"])),
            };
        }

        /// The message a vector's fields describe (the wire's integers under codec.js's names; a value outside its
        /// C# field's range throws instead of being cut).
        static MatchClientMessage FromFields(Dictionary<string, object> f, string what)
        {
            var m = new MatchClientMessage { Type = checked((byte)L(f["type"])) };
            Assert.That(FieldNames.ContainsKey(m.Type), Is.True, what + ": no phone message of type " + S(m.Type));
            SameNames(f, FieldNames[m.Type], what);
            switch (m.Type)
            {
                case ClientMsg.Hello:
                    m.Proto = checked((byte)L(f["proto"]));
                    m.Numbers = checked((ushort)L(f["numbers"]));
                    m.Ticket = (string)f["ticket"];
                    break;
                case ClientMsg.Input:
                {
                    m.Count = checked((int)L(f["count"]));
                    m.Seq = checked((uint)L(f["seq"]));
                    m.ViewTick = checked((uint)L(f["viewTick"]));
                    m.ViewFrac = checked((byte)L(f["viewFrac"]));
                    var ticks = Arr(f["ticks"]);
                    Assert.That(ticks.Count, Is.EqualTo(m.Count), what + ": as many ticks as count");
                    for (int i = 0; i < ticks.Count; i++) m.Ticks[i] = TickOf(Obj(ticks[i]), what + " tick " + S(i));
                    break;
                }
                case ClientMsg.Ping:
                case ClientMsg.Pong:
                    m.Time = checked((uint)L(f["time"]));
                    break;
                case ClientMsg.Pick:
                    m.Gun = checked((byte)L(f["gun"]));
                    break;
                case ClientMsg.Ready:
                    m.Ready = checked((byte)L(f["ready"]));
                    break;
            }
            return m;
        }

        static Dictionary<string, object> TickFields(in MatchInputTick t) => new Dictionary<string, object>(StringComparer.Ordinal) {
            ["mx"] = (long)t.MoveX,
            ["my"] = (long)t.MoveY,
            ["yaw"] = (long)t.Yaw,
            ["pitch"] = (long)t.Pitch,
            ["buttons"] = (long)t.Buttons,
            ["hand"] = (long)t.Hand,
            ["stance"] = (long)t.Stance,
        };

        /// A decoded message in the file's shape (codec.js decodeClient's object).
        static Dictionary<string, object> FieldsOf(MatchClientMessage m)
        {
            var f = new Dictionary<string, object>(StringComparer.Ordinal) { ["type"] = (long)m.Type };
            switch (m.Type)
            {
                case ClientMsg.Hello:
                    f["proto"] = (long)m.Proto;
                    f["numbers"] = (long)m.Numbers;
                    f["ticket"] = m.Ticket;
                    break;
                case ClientMsg.Input:
                {
                    f["count"] = (long)m.Count;
                    f["seq"] = (long)m.Seq;
                    f["viewTick"] = (long)m.ViewTick;
                    f["viewFrac"] = (long)m.ViewFrac;
                    var ticks = new List<object>();
                    for (int i = 0; i < m.Count; i++) ticks.Add(TickFields(m.Ticks[i]));
                    f["ticks"] = ticks;
                    break;
                }
                case ClientMsg.Ping:
                case ClientMsg.Pong:
                    f["time"] = (long)m.Time;
                    break;
                case ClientMsg.Pick:
                    f["gun"] = (long)m.Gun;
                    break;
                case ClientMsg.Ready:
                    f["ready"] = (long)m.Ready;
                    break;
            }
            return f;
        }

        /// Where two values of the file's shape (objects, arrays, integers, strings) part, one line each.
        static void Differences(object want, object got, string path, List<string> diffs)
        {
            if (want is Dictionary<string, object> wd && got is Dictionary<string, object> gd)
            {
                foreach (var kv in wd)
                {
                    if (!gd.TryGetValue(kv.Key, out object g)) diffs.Add(path + kv.Key + ": missing");
                    else Differences(kv.Value, g, path + kv.Key + ".", diffs);
                }
                foreach (string key in gd.Keys)
                    if (!wd.ContainsKey(key)) diffs.Add(path + key + ": not in the file");
                return;
            }
            if (want is List<object> wl && got is List<object> gl)
            {
                if (wl.Count != gl.Count) diffs.Add(path + " " + S(wl.Count) + " items, decoded " + S(gl.Count));
                for (int i = 0; i < Math.Min(wl.Count, gl.Count); i++) Differences(wl[i], gl[i], path + "[" + S(i) + "].", diffs);
                return;
            }
            if (!Equals(want, got)) diffs.Add(path.TrimEnd('.') + ": the room " + Show(want) + ", decoded " + Show(got));
        }

        static string Show(object v) => v is long l ? S(l) : v is string s ? "\"" + s + "\"" : v == null ? "null" : v.GetType().Name;

        // --- the vectors ---------------------------------------------------------------------------------------

        [Test]
        public void EveryPhoneMessageEncodesToTheRoomsBytes()
        {
            int n = 0;
            var types = new HashSet<byte>();
            foreach (MatchVector v in PhoneMessages())
            {
                MatchClientMessage m = FromFields(v.Fields, v.Name);
                byte[] bytes = MatchCodec.EncodeClient(m);
                Assert.That(Hex(bytes), Is.EqualTo(Hex(v.Bytes)), v.Name);
                Assert.That(MatchCodec.ClientBytes(m), Is.EqualTo(v.Bytes.Length), v.Name);
                // Into a larger buffer: exactly its bytes, nothing after them touched.
                var big = new byte[v.Bytes.Length + 16];
                for (int i = 0; i < big.Length; i++) big[i] = 0xA5;
                int written = MatchCodec.EncodeClient(m, big);
                Assert.That(written, Is.EqualTo(v.Bytes.Length), v.Name);
                Assert.That(HexOf(big, written), Is.EqualTo(Hex(v.Bytes)), v.Name);
                for (int i = written; i < big.Length; i++) Assert.That(big[i], Is.EqualTo(0xA5), v.Name + ": byte " + S(i) + " past the message");
                // A buffer one byte short is refused before anything is written.
                var small = new byte[v.Bytes.Length - 1];
                for (int i = 0; i < small.Length; i++) small[i] = 0xA5;
                Assert.Catch<ArgumentException>(() => MatchCodec.EncodeClient(m, small), v.Name);
                foreach (byte b in small) Assert.That(b, Is.EqualTo(0xA5), v.Name + ": nothing written into a buffer too small");
                types.Add(m.Type);
                n++;
            }
            // The file's eight messages of the phone's (two INPUTs), every type the phone sends.
            Assert.That(n, Is.EqualTo(8));
            for (byte t = ClientMsg.Hello; t <= ClientMsg.Leave; t++) Assert.That(types.Contains(t), Is.True, "no vector of type " + S(t));
        }

        [Test]
        public void ThePhonesOwnWritersGiveTheRoomsBytes()
        {
            var buf = new byte[MatchProtocol.MaxHelloBytes];
            void Same(string name, int written)
            {
                Assert.That(HexOf(buf, written), Is.EqualTo(Hex(Message(name).Bytes)), name);
                Array.Clear(buf, 0, buf.Length);
            }
            var hello = Message("hello").Fields;
            // The room's sample is this phone's own protocol and numbers.
            Assert.That(L(hello["proto"]), Is.EqualTo(MatchProtocol.Proto));
            Assert.That(L(hello["numbers"]), Is.EqualTo(MatchProtocol.Numbers));
            Same("hello", MatchCodec.WriteHello(buf, (string)hello["ticket"]));
            Same("hello", MatchCodec.WriteHello(buf, MatchProtocol.Proto, MatchProtocol.Numbers, (string)hello["ticket"]));
            foreach (string name in new[] { "input_2_ticks", "input_4_ticks" })
            {
                var f = Message(name).Fields;
                var list = Arr(f["ticks"]);
                var ticks = new MatchInputTick[list.Count];
                for (int i = 0; i < ticks.Length; i++) ticks[i] = TickOf(Obj(list[i]), name);
                Same(name, MatchCodec.WriteInput(buf, checked((uint)L(f["seq"])), checked((uint)L(f["viewTick"])), checked((byte)L(f["viewFrac"])), ticks));
            }
            Same("ping", MatchCodec.WritePing(buf, checked((uint)L(Message("ping").Fields["time"]))));
            Same("pong", MatchCodec.WritePong(buf, checked((uint)L(Message("pong").Fields["time"]))));
            Same("pick", MatchCodec.WritePick(buf, checked((byte)L(Message("pick").Fields["gun"]))));
            Assert.That(L(Message("ready").Fields["ready"]), Is.EqualTo(1));
            Same("ready", MatchCodec.WriteReady(buf, true));
            Same("leave", MatchCodec.WriteLeave(buf));
            // READY 0: not ready.
            Assert.That(MatchCodec.WriteReady(buf, false), Is.EqualTo(MatchProtocol.ReadyBytes));
            Assert.That(HexOf(buf, 2), Is.EqualTo("0600"));
        }

        [Test]
        public void EveryPhoneMessageDecodesToExactlyItsFields()
        {
            var m = new MatchClientMessage();   // one object for every decode, as the room's loop would keep it
            int n = 0;
            foreach (MatchVector v in PhoneMessages())
            {
                Assert.That(MatchCodec.DecodeClient(v.Bytes, m), Is.EqualTo(MatchDecodeError.None), v.Name);
                var diffs = new List<string>();
                Differences(v.Fields, FieldsOf(m), "", diffs);
                Assert.That(diffs, Is.Empty, v.Name);
                // codec.test.mjs "every message type both ways round trips through its bytes".
                Assert.That(Hex(MatchCodec.EncodeClient(m)), Is.EqualTo(Hex(v.Bytes)), v.Name + " encoded again");
                // A message inside a larger buffer (a slice) decodes the same.
                var framed = new byte[v.Bytes.Length + 7];
                Array.Copy(v.Bytes, 0, framed, 3, v.Bytes.Length);
                Assert.That(MatchCodec.DecodeClient(new ReadOnlySpan<byte>(framed, 3, v.Bytes.Length), m), Is.EqualTo(MatchDecodeError.None), v.Name + " in a slice");
                diffs.Clear();
                Differences(v.Fields, FieldsOf(m), "", diffs);
                Assert.That(diffs, Is.Empty, v.Name + " in a slice");
                n++;
            }
            Assert.That(n, Is.EqualTo(8));
            // A decode keeps nothing of the message before it: the ticket (a secret) is gone after the next one.
            Assert.That(MatchCodec.DecodeClient(Message("hello").Bytes, m), Is.EqualTo(MatchDecodeError.None));
            Assert.That(m.Ticket, Is.Not.Null);
            Assert.That(MatchCodec.DecodeClient(Message("ping").Bytes, m), Is.EqualTo(MatchDecodeError.None));
            Assert.That(m.Ticket, Is.Null);
            Assert.That(m.Proto, Is.EqualTo(0));
            Assert.That(m.Numbers, Is.EqualTo(0));
            Assert.That(MatchCodec.DecodeClient(Message("input_4_ticks").Bytes, m), Is.EqualTo(MatchDecodeError.None));
            Assert.That(MatchCodec.DecodeClient(Message("pick").Bytes, m), Is.EqualTo(MatchDecodeError.None));
            Assert.That(m.Count, Is.EqualTo(0));
            Assert.That(m.Ticks, Is.All.EqualTo(default(MatchInputTick)), "the ticks of the INPUT before");
            Assert.That(m.Time, Is.EqualTo(0));
            Assert.That(m.Gun, Is.EqualTo(5));
            Assert.Catch<ArgumentNullException>(() => MatchCodec.DecodeClient(Message("ping").Bytes, null));
        }

        [Test]
        public void EveryRefusedPhoneMessageIsRefusedForItsReason()
        {
            var m = new MatchClientMessage();
            var wrong = new List<string>();
            var reasons = new HashSet<MatchDecodeError>();
            int n = 0;
            foreach (MatchVector v in PhoneRefusals())
            {
                MatchDecodeError want = Refusal(v.Error);
                reasons.Add(want);
                // A good message first: a refusal leaves nothing of it (nor of itself) behind.
                Assert.That(MatchCodec.DecodeClient(Message("hello").Bytes, m), Is.EqualTo(MatchDecodeError.None));
                MatchDecodeError got = MatchCodec.DecodeClient(v.Bytes, m);
                if (got != want) wrong.Add(v + ": the room says " + v.Error + ", MatchCodec " + got.ToString());
                Assert.That(m.Type, Is.EqualTo(0), v.Name);
                Assert.That(m.Ticket, Is.Null, v.Name);
                Assert.That(m.Count, Is.EqualTo(0), v.Name);
                n++;
            }
            Assert.That(wrong, Is.Empty);
            // The file's 26: each of the 8 one byte short and one long, and 10 more; every reason at least once.
            Assert.That(n, Is.EqualTo(26));
            Assert.That(reasons.Count, Is.EqualTo(3));
        }

        // --- codec.test.mjs's checks of the phone's side, and further ------------------------------------------

        [Test]
        public void EveryCutAndEveryExtraByteIsMalformed()
        {
            // codec.test.mjs "a message one byte short or one byte long is malformed", at every length.
            var m = new MatchClientMessage();
            foreach (MatchVector v in PhoneMessages())
            {
                byte[] b = v.Bytes;
                for (int len = 0; len < b.Length; len++)
                    Assert.That(MatchCodec.DecodeClient(new ReadOnlySpan<byte>(b, 0, len), m), Is.EqualTo(MatchDecodeError.Malformed), v.Name + " cut to " + S(len));
                foreach (int extra in new[] { 1, 2, 9, 96 })
                {
                    foreach (byte fill in new byte[] { 0x00, 0x01, 0x41, 0x7f, 0x80, 0xff })
                    {
                        var longer = new byte[b.Length + extra];
                        Array.Copy(b, longer, b.Length);
                        for (int i = b.Length; i < longer.Length; i++) longer[i] = fill;
                        Assert.That(MatchCodec.DecodeClient(longer, m), Is.EqualTo(MatchDecodeError.Malformed), v.Name + " + " + S(extra) + " x " + S(fill));
                    }
                }
            }
        }

        [Test]
        public void UnknownTypesOtherVersionsBadCountsAndBadTicketsAreRefused()
        {
            // codec.test.mjs "unknown types, other versions, bad counts and bad strings are refused", the phone's side.
            Assert.That(Decode(new byte[0]), Is.EqualTo(MatchDecodeError.Malformed));
            Assert.That(Decode(new byte[] { 0x7f }), Is.EqualTo(MatchDecodeError.UnknownType));
            Assert.That(Decode(new byte[] { RoomMsg.Snapshot }), Is.EqualTo(MatchDecodeError.UnknownType));
            // Every byte that is no type of the phone's, alone or before a HELLO's or a PING's tail.
            for (int t = 0; t < 256; t++)
            {
                if (MatchProtocol.IsClientType((byte)t)) continue;
                Assert.That(Decode(new[] { (byte)t }), Is.EqualTo(MatchDecodeError.UnknownType), "type " + S(t));
                Assert.That(Decode(new[] { (byte)t, (byte)1, (byte)2, (byte)0, (byte)1, (byte)0, (byte)0x41 }), Is.EqualTo(MatchDecodeError.UnknownType), "type " + S(t));
                Assert.That(Decode(new[] { (byte)t, (byte)1, (byte)2, (byte)3, (byte)4 }), Is.EqualTo(MatchDecodeError.UnknownType), "type " + S(t));
            }
            // Another version of HELLO is told apart from a broken one, whatever follows.
            var buf = new byte[64];
            byte[] hello = new ReadOnlySpan<byte>(buf, 0, MatchCodec.WriteHello(buf, "abc")).ToArray();
            Assert.That(Decode(hello), Is.EqualTo(MatchDecodeError.None));
            foreach (byte version in new byte[] { 0, 2, 255 })
            {
                var other = (byte[])hello.Clone();
                other[1] = version;
                Assert.That(Decode(other), Is.EqualTo(MatchDecodeError.BadVersion), "proto " + S(version));
                Assert.That(Decode(new byte[] { ClientMsg.Hello, version }), Is.EqualTo(MatchDecodeError.BadVersion), "proto " + S(version) + " alone");
                // The writer puts another version on the wire when asked (a test's room must refuse it).
                int size = MatchCodec.WriteHello(buf, version, MatchProtocol.Numbers, "abc");
                Assert.That(MatchCodec.DecodeClient(new ReadOnlySpan<byte>(buf, 0, size), new MatchClientMessage()), Is.EqualTo(MatchDecodeError.BadVersion));
            }
            Assert.That(Decode(new byte[] { ClientMsg.Hello }), Is.EqualTo(MatchDecodeError.Malformed));     // no version byte at all
            // The numbers are the room's to judge (KICK BAD_NUMBERS), not the codec's.
            int otherNumbers = MatchCodec.WriteHello(buf, MatchProtocol.Proto, 7, "abc");
            var m = new MatchClientMessage();
            Assert.That(MatchCodec.DecodeClient(new ReadOnlySpan<byte>(buf, 0, otherNumbers), m), Is.EqualTo(MatchDecodeError.None));
            Assert.That(m.Numbers, Is.EqualTo(7));
            // INPUT's count is 1 .. 8 and is the ticks that follow.
            byte[] input = Message("input_2_ticks").Bytes;
            foreach (byte count in new byte[] { 0, 1, 3, 9, 255 })
            {
                var b = (byte[])input.Clone();
                b[1] = count;
                Assert.That(Decode(b), Is.EqualTo(MatchDecodeError.Malformed), "count " + S(count));
            }
            for (int count = 0; count <= 9; count++)
            {
                for (int ticks = 0; ticks <= 9; ticks++)
                {
                    var b = new byte[MatchProtocol.InputBytes(ticks)];
                    b[0] = ClientMsg.Input;
                    b[1] = (byte)count;
                    bool good = count == ticks && count >= 1 && count <= MatchProtocol.MaxInputTicks;
                    Assert.That(Decode(b), Is.EqualTo(good ? MatchDecodeError.None : MatchDecodeError.Malformed), "count " + S(count) + ", " + S(ticks) + " ticks");
                }
            }
            // HELLO without a ticket, with a control character in it.
            Assert.That(Decode(new byte[] { ClientMsg.Hello, 1, 2, 0, 0, 0 }), Is.EqualTo(MatchDecodeError.Malformed));
            Assert.That(Decode(new byte[] { ClientMsg.Hello, 1, 2, 0, 1, 0, 0x0a }), Is.EqualTo(MatchDecodeError.Malformed));
            // The encoder refuses what codec.js's does (a ticket of 1025, none, a control character, not ASCII; 0 or
            // 9 ticks; a count that is not the ticks) and a type the phone does not send; nothing half-written.
            foreach (string bad in new[] { new string('x', MatchProtocol.MaxTicket + 1), "", null, "ab\ncd", "café", "ÿ", "a\u007f", "😀" })
            {
                Assert.That(MatchCodec.IsTicket(bad), Is.False, bad ?? "null");
                Assert.Catch<ArgumentException>(() => MatchCodec.WriteHello(new byte[MatchProtocol.MaxHelloBytes + 8], bad), bad ?? "null");
            }
            Assert.Catch<ArgumentException>(() => MatchCodec.WriteInput(new byte[128], 0, 0, 0, ReadOnlySpan<MatchInputTick>.Empty));
            Assert.Catch<ArgumentException>(() => MatchCodec.WriteInput(new byte[128], 0, 0, 0, new MatchInputTick[MatchProtocol.MaxInputTicks + 1]));
            foreach (int count in new[] { 0, -1, MatchProtocol.MaxInputTicks + 1 })
                Assert.Catch<ArgumentException>(() => MatchCodec.EncodeClient(new MatchClientMessage { Type = ClientMsg.Input, Count = count }), "count " + S(count));
            Assert.Catch<ArgumentException>(() => MatchCodec.EncodeClient(new MatchClientMessage { Type = ClientMsg.Hello, Proto = 1, Numbers = 2, Ticket = null }));
            foreach (byte type in new byte[] { 0, 8, RoomMsg.Welcome, RoomMsg.Snapshot, 0xff })
                Assert.Catch<ArgumentException>(() => MatchCodec.EncodeClient(new MatchClientMessage { Type = type }), "type " + S(type));
            Assert.Catch<ArgumentNullException>(() => MatchCodec.EncodeClient(null));
        }

        [Test]
        public void ATicketIsOneTo1024PrintableAsciiBytes()
        {
            var m = new MatchClientMessage();
            var buf = new byte[MatchProtocol.MaxHelloBytes];
            // Every byte as a one-byte ticket: printable ASCII (0x20 .. 0x7e) decodes, nothing else does.
            for (int c = 0; c < 256; c++)
            {
                bool printable = c >= 0x20 && c <= 0x7e;
                Assert.That(Decode(new byte[] { ClientMsg.Hello, 1, 2, 0, 1, 0, (byte)c }, m), Is.EqualTo(printable ? MatchDecodeError.None : MatchDecodeError.Malformed), "byte " + S(c));
                if (printable) Assert.That(m.Ticket, Is.EqualTo(((char)c).ToString()), "byte " + S(c));
            }
            // Every character as a one-character ticket: the same ones are written, as themselves.
            for (int c = 0; c < 0x400; c++)
            {
                string t = ((char)c).ToString();
                bool printable = c >= 0x20 && c <= 0x7e;
                Assert.That(MatchCodec.IsTicket(t), Is.EqualTo(printable), "char " + S(c));
                if (!printable)
                {
                    Assert.Catch<ArgumentException>(() => MatchCodec.WriteHello(new byte[16], t), "char " + S(c));
                    continue;
                }
                Assert.That(MatchCodec.WriteHello(buf, t), Is.EqualTo(MatchProtocol.HelloBytes(1)));
                Assert.That(buf[6], Is.EqualTo(c));
            }
            // A real ticket's alphabet (base64url and the dot), at the longest length: both ways, exactly.
            const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-_.";
            var sb = new System.Text.StringBuilder();
            while (sb.Length < MatchProtocol.MaxTicket) sb.Append(alphabet[sb.Length * 7 % alphabet.Length]);
            string longest = sb.ToString();
            int size = MatchCodec.WriteHello(buf, longest);
            Assert.That(size, Is.EqualTo(MatchProtocol.MaxHelloBytes));
            Assert.That(MatchCodec.DecodeClient(new ReadOnlySpan<byte>(buf, 0, size), m), Is.EqualTo(MatchDecodeError.None));
            Assert.That(m.Ticket, Is.EqualTo(longest));
            Assert.That(m.Proto, Is.EqualTo(MatchProtocol.Proto));
            Assert.That(m.Numbers, Is.EqualTo(MatchProtocol.Numbers));
            Assert.That(MatchCodec.IsTicket(longest), Is.True);
            Assert.That(MatchCodec.IsTicket(longest + "A"), Is.False);
            Assert.That(MatchCodec.IsTicket("A"), Is.True);
            // A length field of 0 or of 1025, even with the bytes there: refused.
            foreach (int n in new[] { 0, MatchProtocol.MaxTicket + 1 })
            {
                var b = new byte[MatchProtocol.HelloBytes(n)];
                b[0] = ClientMsg.Hello;
                b[1] = MatchProtocol.Proto;
                b[4] = (byte)n;
                b[5] = (byte)(n >> 8);
                for (int i = 6; i < b.Length; i++) b[i] = 0x41;
                Assert.That(Decode(b), Is.EqualTo(MatchDecodeError.Malformed), "a ticket of " + S(n));
            }
        }

        [Test]
        public void AnInputCarriesOneToEightTicksOldestFirst()
        {
            var ticks = new MatchInputTick[MatchProtocol.MaxInputTicks];
            for (int i = 0; i < ticks.Length; i++)
            {
                ticks[i] = new MatchInputTick {
                    MoveX = (sbyte)(i * 15 - 60),
                    MoveY = (sbyte)(127 - i),
                    Yaw = (ushort)(i * 8191 + 7),
                    Pitch = (short)(i * 4000 - 16000),
                    Buttons = (ushort)(1 << i | MatchButtons.Fire),
                    Hand = (byte)(i % 3),
                    Stance = (byte)((i + 1) % 3),
                };
            }
            var buf = new byte[MatchProtocol.InputBytes(MatchProtocol.MaxInputTicks)];
            var m = new MatchClientMessage();
            for (int count = 1; count <= MatchProtocol.MaxInputTicks; count++)
            {
                uint seq = 0xFEDCBA98u + (uint)count;
                int size = MatchCodec.WriteInput(buf, seq, 77777u, (byte)(count * 31), new ReadOnlySpan<MatchInputTick>(ticks, 0, count));
                Assert.That(size, Is.EqualTo(11 + 10 * count).And.EqualTo(MatchProtocol.InputBytes(count)));
                Assert.That(buf[0], Is.EqualTo(ClientMsg.Input));
                Assert.That(buf[1], Is.EqualTo(count));
                Assert.That(MatchWire.U32(buf, 2), Is.EqualTo(seq));
                Assert.That(MatchWire.U32(buf, 6), Is.EqualTo(77777u));
                Assert.That(buf[10], Is.EqualTo((byte)(count * 31)));
                for (int i = 0; i < count; i++)
                {
                    int at = MatchProtocol.InputHeadBytes + MatchProtocol.TickBytes * i;    // oldest first
                    Assert.That(MatchWire.I8(buf, at), Is.EqualTo(ticks[i].MoveX));
                    Assert.That(MatchWire.I8(buf, at + 1), Is.EqualTo(ticks[i].MoveY));
                    Assert.That(MatchWire.U16(buf, at + 2), Is.EqualTo(ticks[i].Yaw));
                    Assert.That(MatchWire.I16(buf, at + 4), Is.EqualTo(ticks[i].Pitch));
                    Assert.That(MatchWire.U16(buf, at + 6), Is.EqualTo(ticks[i].Buttons));
                    Assert.That(buf[at + 8], Is.EqualTo(ticks[i].Hand));
                    Assert.That(buf[at + 9], Is.EqualTo(ticks[i].Stance));
                }
                Assert.That(MatchCodec.DecodeClient(new ReadOnlySpan<byte>(buf, 0, size), m), Is.EqualTo(MatchDecodeError.None));
                Assert.That(m.Type, Is.EqualTo(ClientMsg.Input));
                Assert.That(m.Count, Is.EqualTo(count));
                Assert.That(m.Seq, Is.EqualTo(seq));
                Assert.That(m.ViewTick, Is.EqualTo(77777u));
                Assert.That(m.ViewFrac, Is.EqualTo((byte)(count * 31)));
                for (int i = 0; i < count; i++) Assert.That(m.Ticks[i], Is.EqualTo(ticks[i]), "count " + S(count) + ", tick " + S(i));
                Assert.That(size, Is.LessThanOrEqualTo(MatchProtocol.MaxClientBytes), "under the room's 96-byte cap");
            }
            // Every field's extremes go through as they are: the codec carries any wire integer. (What the room counts
            // as an impossible value, a stick of -128, a hand or stance over 2, a reserved button bit, a pitch past
            // the limits, the input packing never makes: STEP 1e.)
            var extremes = new[] {
                new MatchInputTick { MoveX = -128, MoveY = 127, Yaw = 65535, Pitch = -32768, Buttons = 0xffff, Hand = 255, Stance = 255 },
                new MatchInputTick { MoveX = 127, MoveY = -128, Yaw = 0, Pitch = 32767, Buttons = 0, Hand = 0, Stance = 0 },
            };
            int n2 = MatchCodec.WriteInput(buf, uint.MaxValue, uint.MaxValue, 255, extremes);
            Assert.That(Hex(new ReadOnlySpan<byte>(buf, 0, n2)), Is.EqualTo("0202ffffffffffffffffff807fffff0080ffffffff7f800000ff7f00000000"));
            Assert.That(MatchCodec.DecodeClient(new ReadOnlySpan<byte>(buf, 0, n2), m), Is.EqualTo(MatchDecodeError.None));
            Assert.That(m.Seq, Is.EqualTo(uint.MaxValue));
            Assert.That(m.ViewTick, Is.EqualTo(uint.MaxValue));
            Assert.That(m.ViewFrac, Is.EqualTo(255));
            Assert.That(m.Ticks[0], Is.EqualTo(extremes[0]));
            Assert.That(m.Ticks[1], Is.EqualTo(extremes[1]));
            // A tick's equality is all seven fields.
            var a = extremes[0];
            var b = a;
            Assert.That(a == b && a.Equals(b) && a.Equals((object)b) && a.GetHashCode() == b.GetHashCode(), Is.True);
            b.Stance = 254;
            Assert.That(a != b && !a.Equals(b), Is.True);
            Assert.That(a.ToString(), Is.EqualTo("mx -128 my 127 yaw 65535 pitch -32768 buttons 0xffff hand 255 stance 255"));
        }

        [Test]
        public void TheNumbersAreLittleEndianTwosComplementAndIeeeSingles()
        {
            var buf = new byte[32];
            string Written(int n) => HexOf(buf, n);
            Assert.That(Written(MatchCodec.WritePing(buf, 0x04030201u)), Is.EqualTo("0301020304"));
            Assert.That(Written(MatchCodec.WritePing(buf, uint.MaxValue)), Is.EqualTo("03ffffffff"));
            Assert.That(Written(MatchCodec.WritePong(buf, 4000000000u)), Is.EqualTo("0400286bee"));
            Assert.That(Written(MatchCodec.WritePick(buf, 255)), Is.EqualTo("05ff"));
            Assert.That(Written(MatchCodec.WriteLeave(buf)), Is.EqualTo("07"));
            Assert.That(Written(MatchCodec.WriteHello(buf, 1, 0x1234, "A~ ")), Is.EqualTo("010134120300417e20"));
            var tick = new[] { new MatchInputTick { MoveX = -1, MoveY = -128, Yaw = 0xabcd, Pitch = -2, Buttons = 0x0201, Hand = 2, Stance = 1 } };
            Assert.That(Written(MatchCodec.WriteInput(buf, 0x0a0b0c0du, 0x01020304u, 0x80, tick)), Is.EqualTo("02010d0c0b0a0403020180ff80cdabfeff01020201"));

            // MatchWire: every value of the 8- and 16-bit kinds both ways; u32 and f32 at their edges.
            for (int v = -128; v <= 127; v++)
            {
                MatchWire.PutI8(buf, 1, (sbyte)v);
                Assert.That(buf[1], Is.EqualTo(v & 0xff));
                Assert.That(MatchWire.I8(buf, 1), Is.EqualTo(v));
                MatchWire.PutU8(buf, 1, (byte)(v + 128));
                Assert.That(MatchWire.U8(buf, 1), Is.EqualTo(v + 128));
            }
            for (int v = -32768; v <= 32767; v++)
            {
                MatchWire.PutI16(buf, 3, (short)v);
                Assert.That(buf[3] | buf[4] << 8, Is.EqualTo(v & 0xffff));
                Assert.That(MatchWire.I16(buf, 3), Is.EqualTo(v));
                MatchWire.PutU16(buf, 3, (ushort)(v + 32768));
                Assert.That(buf[3], Is.EqualTo((v + 32768) & 0xff));
                Assert.That(MatchWire.U16(buf, 3), Is.EqualTo(v + 32768));
            }
            foreach (uint v in new[] { 0u, 1u, 0x7fffffffu, 0x80000000u, 0xdeadbeefu, uint.MaxValue })
            {
                MatchWire.PutU32(buf, 5, v);
                Assert.That((long)buf[5] | (long)buf[6] << 8 | (long)buf[7] << 16 | (long)buf[8] << 24, Is.EqualTo((long)v));
                Assert.That(MatchWire.U32(buf, 5), Is.EqualTo(v));
            }
            // f32: the room's own floats (its snapshot sample: x -23.25, y fround(0.000827), z 1.5, vx fround(4.6)) and
            // the edges, bit for bit.
            var singles = new (float v, string hex)[] {
                (1.5f, "0000c03f"), (-23.25f, "0000bac1"), (0.000827f, "08cb583a"), (4.6f, "33339340"), (0f, "00000000"),
                (-0f, "00000080"), (float.Epsilon, "01000000"), (float.MaxValue, "ffff7f7f"), (float.PositiveInfinity, "0000807f"),
                (BitConverter.Int32BitsToSingle(0x7fc00001), "0100c07f"),     // a NaN keeps its payload
            };
            foreach (var (v, hex) in singles)
            {
                MatchWire.PutF32(buf, 9, v);
                Assert.That(HexOf(new ReadOnlySpan<byte>(buf, 9, 4).ToArray(), 4), Is.EqualTo(hex), hex);
                Assert.That(BitConverter.SingleToInt32Bits(MatchWire.F32(buf, 9)), Is.EqualTo(BitConverter.SingleToInt32Bits(v)), hex);
            }
            byte[] snapshot = Message("snapshot").Bytes;
            Assert.That(MatchWire.F32(snapshot, MatchProtocol.SnapshotMeAt), Is.EqualTo(-23.25f));
            Assert.That(MatchWire.F32(snapshot, MatchProtocol.SnapshotMeAt + 4), Is.EqualTo(0.000827f));
            Assert.That((double)MatchWire.F32(snapshot, MatchProtocol.SnapshotMeAt + 4), Is.EqualTo(0.0008270000107586384));
        }

        [Test]
        public void TheReaderNeverReadsPastTheEnd()
        {
            byte[] b = { 0x01, 0x02, 0x03, 0x04, 0x05 };
            var r = new MatchReader(b, 0);
            Assert.That(r.U8(), Is.EqualTo(1));
            Assert.That(r.U16(), Is.EqualTo(0x0302));
            Assert.That(r.Past, Is.False);
            Assert.That(r.Exact, Is.False);
            Assert.That(r.U32(), Is.EqualTo(0u));       // three bytes wanted four: nothing read, and Past
            Assert.That(r.Past, Is.True);
            Assert.That(r.At, Is.EqualTo(3));
            Assert.That(r.U8(), Is.EqualTo(0));         // and so is every read after it
            Assert.That(r.I8(), Is.EqualTo(0));
            Assert.That(r.I16(), Is.EqualTo(0));
            Assert.That(r.F32(), Is.EqualTo(0f));
            Assert.That(r.Bytes(0).Length, Is.EqualTo(0));
            Assert.That(r.Take(0), Is.EqualTo(-1));
            Assert.That(r.Exact, Is.False);
            r = new MatchReader(b, 1);
            Assert.That(r.Bytes(4).Length, Is.EqualTo(4));
            Assert.That(r.Exact, Is.True);
            Assert.That(r.Bytes(1).Length, Is.EqualTo(0));
            Assert.That(r.Exact, Is.False);
            r = new MatchReader(b, 0);
            Assert.That(r.Take(-1), Is.EqualTo(-1));
            Assert.That(r.Past, Is.True);
            r = new MatchReader(b, 6);
            Assert.That(r.Past, Is.True);
            Assert.That(r.U8(), Is.EqualTo(0));
            r = new MatchReader(ReadOnlySpan<byte>.Empty, 0);
            Assert.That(r.Exact, Is.True);
            Assert.That(r.U8(), Is.EqualTo(0));
            Assert.That(r.Exact, Is.False);
        }

        [Test]
        public void AnyBytesGiveAResultAndWhatDecodesEncodesBackTheSame()
        {
            // Random bytes and the vectors with bytes changed: DecodeClient answers, never throws, and whatever it
            // accepts is a message that encodes back to the very same bytes (nothing dropped, nothing normalised).
            var m = new MatchClientMessage();
            var samples = new List<byte[]>();
            foreach (MatchVector v in PhoneMessages()) samples.Add(v.Bytes);
            uint state = 0x2545f491;
            uint Next()
            {
                state ^= state << 13;
                state ^= state >> 17;
                state ^= state << 5;
                return state;
            }
            int accepted = 0, refused = 0;
            for (int round = 0; round < 20000; round++)
            {
                byte[] bytes;
                if ((round & 1) == 0)
                {
                    byte[] sample = samples[(int)(Next() % (uint)samples.Count)];
                    bytes = (byte[])sample.Clone();
                    int changes = 1 + (int)(Next() % 3);
                    for (int i = 0; i < changes && bytes.Length > 0; i++) bytes[Next() % (uint)bytes.Length] = (byte)Next();
                }
                else
                {
                    bytes = new byte[Next() % 100];
                    for (int i = 0; i < bytes.Length; i++) bytes[i] = (byte)Next();
                    if (bytes.Length > 0) bytes[0] = (byte)(Next() % 10);
                }
                MatchDecodeError e;
                try
                {
                    e = MatchCodec.DecodeClient(bytes, m);
                }
                catch (Exception ex)
                {
                    Assert.Fail("round " + S(round) + ", " + Hex(bytes) + ": " + ex.GetType().Name);
                    return;
                }
                if (e != MatchDecodeError.None)
                {
                    Assert.That(m.Type, Is.EqualTo(0));
                    refused++;
                    continue;
                }
                accepted++;
                Assert.That(Hex(MatchCodec.EncodeClient(m)), Is.EqualTo(Hex(bytes)), "round " + S(round));
            }
            Assert.That(accepted, Is.GreaterThan(1000));
            Assert.That(refused, Is.GreaterThan(1000));
        }

        // --- zero allocations per tick -------------------------------------------------------------------------

        static object sink;

        /// The bytes this thread allocates running body `times` times, after one run to warm it up (the JIT, the
        /// statics).
        static long Allocated(Action body, int times)
        {
            body();
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < times; i++) body();
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }

        [Test]
        public void ATicksMessagesAllocateNothing()
        {
            // What the phone sends every tick or two (INPUT; PING, PONG) is written into the caller's buffer, and
            // what the room's side reads of them into one reused message: no garbage at 60 Hz.
            var ticks = new MatchInputTick[MatchProtocol.MaxInputTicks];
            var frame = new byte[MatchProtocol.InputBytes(MatchProtocol.MaxInputTicks)];
            var m = new MatchClientMessage();
            byte[] input2 = Message("input_2_ticks").Bytes, input4 = Message("input_4_ticks").Bytes;
            byte[] ping = Message("ping").Bytes, pong = Message("pong").Bytes, bad = Message("input_2_ticks").Bytes.Clone() as byte[];
            bad[1] = 3;
            uint seq = 0;
            int failures = 0;
            Action tick = () =>
            {
                seq += 2;
                ticks[0].Yaw = (ushort)seq;
                ticks[1].Buttons = (ushort)(seq & MatchButtons.Known);
                if (MatchCodec.WriteInput(frame, seq, seq + 900, (byte)seq, new ReadOnlySpan<MatchInputTick>(ticks, 0, 2)) != 31) failures++;
                if (MatchCodec.WriteInput(frame, seq, seq + 900, (byte)seq, new ReadOnlySpan<MatchInputTick>(ticks, 0, 4)) != 51) failures++;
                if (MatchCodec.WritePing(frame, seq) != 5) failures++;
                if (MatchCodec.WritePong(frame, ~seq) != 5) failures++;
                if (MatchCodec.DecodeClient(input2, m) != MatchDecodeError.None) failures++;
                if (MatchCodec.DecodeClient(input4, m) != MatchDecodeError.None) failures++;
                if (MatchCodec.DecodeClient(ping, m) != MatchDecodeError.None) failures++;
                if (MatchCodec.DecodeClient(pong, m) != MatchDecodeError.None) failures++;
                if (MatchCodec.DecodeClient(bad, m) != MatchDecodeError.Malformed) failures++;
            };
            // The counter counts on this runtime (else a 0 below would prove nothing).
            long probe = Allocated(() => sink = new byte[1024], 4);
            if (probe >= 4 * 1024)
            {
                Assert.That(Allocated(tick, 1000), Is.EqualTo(0), "bytes allocated by 1000 ticks' messages");
            }
            else
            {
#if UNITY_5_3_OR_NEWER
                // Unity's Mono (its Boehm collector) counts no thread's bytes: the Test Framework's GC.Alloc recorder
                // does, if the profiler records here at all (it must see the 1 KB array first, else its "nothing" below
                // would prove nothing). (Unity's Is and its extension method are named in full: a `using` of their
                // namespace would make every Is in this file ambiguous.)
                TestContext.WriteLine("GC.GetAllocatedBytesForCurrentThread counted " + S(probe) + " of 4096 bytes: Unity's GC.Alloc recorder measures instead");
                Assert.That(() => { sink = new byte[1024]; }, UnityEngine.TestTools.Constraints.Is.AllocatingGCMemory(), "Unity's GC.Alloc recorder, given a 1 KB array");
                tick();
                Assert.That(() => { for (int i = 0; i < 1000; i++) tick(); }, UnityEngine.TestTools.Constraints.ConstraintExtensions.AllocatingGCMemory(Is.Not), "1000 ticks' messages");
#else
                Assert.Fail("GC.GetAllocatedBytesForCurrentThread counted " + S(probe) + " of 4096 bytes on this runtime");
#endif
            }
            Assert.That(failures, Is.EqualTo(0));
        }
    }
}
