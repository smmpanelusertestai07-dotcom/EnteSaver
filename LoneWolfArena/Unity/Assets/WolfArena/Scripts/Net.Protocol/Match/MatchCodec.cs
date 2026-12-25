// unet lane: Assets/WolfArena/Scripts/Net.Protocol/Match/MatchCodec.cs, assembly WolfArena.Net.Protocol
// (engine-free). Protocol v1's messages as bytes, as the room's own codec makes and reads them: codec.js
// (encodeClient / decodeClient, its Writer and Reader, its layouts) on the Godot branch lane/matchsrv at c59ec9c,
// the contract design/MATCH_SERVER.txt (Tools/ported_from/unet.txt). This file is part 1, the phone's messages
// (CLIENT -> ROOM: HELLO, INPUT, PING, PONG, PICK, READY, LEAVE): the phone writes them byte for byte as the room
// expects them, and reads them back as the room does (for tests, and the loopback room of the session's tests).
// Part 2, the room's messages, decoded into one reused MatchRoomMessage, is MatchCodecRoom.cs. The proof: every
// vector of Goldens/Match/protocol_v1.json (MatchCodecClientTests).
//
// Fields are the wire's integers (MatchQuant turns game values into them and back). Every layout is exact: a
// message whose length is not exactly what its layout and its counts give is malformed, nothing missing and
// nothing trailing. A received message is never an exception: DecodeClient answers with a MatchDecodeError, in
// codec.js's order (empty, then the type, then HELLO's version byte, then the layout). Writing refuses (an
// ArgumentException, before a byte is written) what codec.js's encoder refuses: a ticket that is not 1 .. 1024
// printable ASCII characters, an INPUT of no ticks or more than 8, a type the phone does not send, and a buffer
// too small. Like codec.js, the codec carries any wire integer: that the phone sends no value the room counts as
// impossible (a stick of -128, a hand or a stance over 2, a reserved button bit, a pitch past the limits) is the
// input packing's to keep (STEP 1e).
//
// Zero allocations per tick: INPUT, PING and PONG are written into the caller's buffer and read into one reused
// MatchClientMessage. (HELLO's ticket is a string; it comes once per socket.)
//
// THE TICKET IS A SECRET (wa-api's, for 120 s): nothing here logs it, puts it in an exception's message or keeps
// it past the next decode (a decode clears what the message before it left).
using System;
using System.Globalization;
using System.Text;

namespace WolfArena.Net.Protocol.Match
{
    /// One tick of INPUT (its 10 bytes, codec.js TICK), as wire integers.
    public struct MatchInputTick : IEquatable<MatchInputTick>
    {
        public sbyte MoveX;         // +0 stick8 move_x: the move stick, right (codec.js mx)
        public sbyte MoveY;         // +1 stick8 move_y: forward (my)
        public ushort Yaw;          // +2 yaw16: the aim's yaw
        public short Pitch;         // +4 pitch16: the aim's pitch (with the recoil the phone kept, RECOIL)
        public ushort Buttons;      // +6 MatchButtons: the held ones and this tick's presses
        public byte Hand;           // +8 the kit index wanted in hand (MatchKit)
        public byte Stance;         // +9 the stance wanted (MatchStance)

        public bool Equals(MatchInputTick o) =>
            MoveX == o.MoveX && MoveY == o.MoveY && Yaw == o.Yaw && Pitch == o.Pitch && Buttons == o.Buttons && Hand == o.Hand && Stance == o.Stance;

        public override bool Equals(object obj) => obj is MatchInputTick o && Equals(o);

        public override int GetHashCode()
        {
            unchecked
            {
                int h = (byte)MoveX | (byte)MoveY << 8 | Yaw << 16;
                return h * 31 ^ ((ushort)Pitch | Buttons << 16) ^ (Hand | Stance << 8) * 131;
            }
        }

        public static bool operator ==(MatchInputTick a, MatchInputTick b) => a.Equals(b);

        public static bool operator !=(MatchInputTick a, MatchInputTick b) => !a.Equals(b);

        public override string ToString()
        {
            CultureInfo inv = CultureInfo.InvariantCulture;
            return "mx " + MoveX.ToString(inv) + " my " + MoveY.ToString(inv) + " yaw " + Yaw.ToString(inv) + " pitch " + Pitch.ToString(inv)
                + " buttons 0x" + Buttons.ToString("x4", inv) + " hand " + Hand.ToString(inv) + " stance " + Stance.ToString(inv);
        }
    }

    /// A message of the phone's (CLIENT -> ROOM), decoded: Type says which fields hold it (codec.js decodeClient's
    /// object, by its names). One object takes every decode in turn: a decode first clears what the last one left,
    /// and a refused message leaves it cleared (Type 0). Filled by hand, it is a message for EncodeClient.
    public sealed class MatchClientMessage
    {
        /// ClientMsg; 0 when nothing was decoded.
        public byte Type;

        // HELLO 0x01
        public byte Proto;
        public ushort Numbers;
        /// The ticket exactly as wa-api gave it: a secret, never logged.
        public string Ticket;

        // INPUT 0x02: Count ticks from Seq on (Seq, Seq + 1, ...), oldest first, in Ticks[0 .. Count).
        public int Count;
        public uint Seq;
        public uint ViewTick;       // the server tick (and ViewFrac, in 1/256 tick) the phone showed the others at
        public byte ViewFrac;       // when it read the first tick here (LAG COMPENSATION)
        public readonly MatchInputTick[] Ticks = new MatchInputTick[MatchProtocol.MaxInputTicks];

        // PING 0x03 (the phone's own clock) and PONG 0x04 (the room's PING's server_time, sent back)
        public uint Time;

        // PICK 0x05: the weapon index picked
        public byte Gun;

        // READY 0x06: 0 / 1
        public byte Ready;

        // TAKE 0x08: the thing's number; DROP 0x09: MatchDrop
        public ushort Thing;
        public byte What;

        /// Back to nothing decoded (no ticket held, no tick of an INPUT before).
        public void Reset()
        {
            Type = 0;
            Proto = 0;
            Numbers = 0;
            Ticket = null;
            Count = 0;
            Array.Clear(Ticks, 0, Ticks.Length);
            Seq = 0;
            ViewTick = 0;
            ViewFrac = 0;
            Time = 0;
            Gun = 0;
            Thing = 0;
            What = 0;
            Ready = 0;
        }
    }

    public static partial class MatchCodec
    {
        // ------------------------------------------------------------------------------------- the phone writes

        /// A ticket HELLO can carry: 1 .. 1024 characters, every one printable ASCII (0x20 .. 0x7e), as wa-api gives
        /// it (codec.js str16). Check a ticket here before WriteHello throws on it.
        public static bool IsTicket(string ticket)
        {
            if (ticket == null || ticket.Length < MatchProtocol.MinTicket || ticket.Length > MatchProtocol.MaxTicket) return false;
            foreach (char c in ticket)
                if (c < 0x20 || c > 0x7e) return false;
            return true;
        }

        /// HELLO 0x01 (6 + n bytes), this phone's: protocol v1, the NUMBERS it was built with, and the ticket exactly as
        /// wa-api gave it. The first message on a socket, within 5 s of opening it. Gives the bytes written.
        public static int WriteHello(Span<byte> dst, string ticket) => WriteHello(dst, MatchProtocol.Proto, MatchProtocol.Numbers, ticket);

        /// HELLO with any protocol and numbers byte (a test's room refuses another: BAD_VERSION, BAD_NUMBERS).
        public static int WriteHello(Span<byte> dst, byte proto, ushort numbers, string ticket)
        {
            if (!IsTicket(ticket)) throw new ArgumentException("HELLO: a ticket is 1 .. 1024 printable ASCII characters", nameof(ticket));
            int size = MatchProtocol.HelloBytes(ticket.Length);
            Fits(dst, size, "HELLO");
            dst[0] = ClientMsg.Hello;
            dst[1] = proto;
            MatchWire.PutU16(dst, 2, numbers);
            MatchWire.PutU16(dst, 4, (ushort)ticket.Length);
            for (int i = 0; i < ticket.Length; i++) dst[MatchProtocol.HelloHeadBytes + i] = (byte)ticket[i];
            return size;
        }

        /// INPUT 0x02 (11 + 10 x count bytes): 1 .. 8 consecutive ticks, oldest first; seq is the first one's (the
        /// next ones are seq + 1, seq + 2 ...); viewTick and viewFrac (1/256 tick) the server time the phone showed
        /// the others at when it read the first one. Gives the bytes written.
        public static int WriteInput(Span<byte> dst, uint seq, uint viewTick, byte viewFrac, ReadOnlySpan<MatchInputTick> ticks)
        {
            int count = ticks.Length;
            if (count < 1 || count > MatchProtocol.MaxInputTicks) throw new ArgumentException("INPUT: 1 .. 8 ticks", nameof(ticks));
            int size = MatchProtocol.InputBytes(count);
            Fits(dst, size, "INPUT");
            dst[0] = ClientMsg.Input;
            dst[1] = (byte)count;
            MatchWire.PutU32(dst, 2, seq);
            MatchWire.PutU32(dst, 6, viewTick);
            dst[10] = viewFrac;
            int at = MatchProtocol.InputHeadBytes;
            for (int i = 0; i < count; i++, at += MatchProtocol.TickBytes)
            {
                ref readonly MatchInputTick t = ref ticks[i];
                MatchWire.PutI8(dst, at, t.MoveX);
                MatchWire.PutI8(dst, at + 1, t.MoveY);
                MatchWire.PutU16(dst, at + 2, t.Yaw);
                MatchWire.PutI16(dst, at + 4, t.Pitch);
                MatchWire.PutU16(dst, at + 6, t.Buttons);
                dst[at + 8] = t.Hand;
                dst[at + 9] = t.Stance;
            }
            return size;
        }

        /// PING 0x03 (5 bytes): phone_time, any clock of the phone's; the room answers PONG 0x85 at once.
        public static int WritePing(Span<byte> dst, uint phoneTime) => WriteTime(dst, ClientMsg.Ping, phoneTime, "PING");

        /// PONG 0x04 (5 bytes): the answer to the room's PING 0x84, with its server_time, sent at once.
        public static int WritePong(Span<byte> dst, uint serverTime) => WriteTime(dst, ClientMsg.Pong, serverTime, "PONG");

        /// PICK 0x05 (2 bytes): the weapon index picked (MatchProtocol.WeaponIds), in the PREP.
        public static int WritePick(Span<byte> dst, byte gun) => WriteByte(dst, ClientMsg.Pick, gun, "PICK");

        /// READY 0x06 (2 bytes): ready (1) or not (0), in the LOBBY phase.
        public static int WriteReady(Span<byte> dst, bool ready) => WriteByte(dst, ClientMsg.Ready, ready ? (byte)1 : (byte)0, "READY");

        /// LEAVE 0x07 (1 byte): leaving for good (no reconnect; in a match it counts as a quit).
        public static int WriteLeave(Span<byte> dst)
        {
            Fits(dst, MatchProtocol.LeaveBytes, "LEAVE");
            dst[0] = ClientMsg.Leave;
            return MatchProtocol.LeaveBytes;
        }

        /// TAKE 0x08 (3 bytes): the thing on the ground with this number (a gun for the one in the hands); the room decides.
        public static int WriteTake(Span<byte> dst, ushort thing)
        {
            Fits(dst, MatchProtocol.TakeBytes, "TAKE");
            dst[0] = ClientMsg.Take;
            MatchWire.PutU16(dst, 1, thing);
            return MatchProtocol.TakeBytes;
        }

        /// DROP 0x09 (2 bytes): one of these is put down where the fighter stands.
        public static int WriteDrop(Span<byte> dst, MatchDrop what) => WriteByte(dst, ClientMsg.Drop, (byte)what, "DROP");

        static int WriteTime(Span<byte> dst, byte type, uint time, string what)
        {
            Fits(dst, MatchProtocol.PingBytes, what);
            dst[0] = type;
            MatchWire.PutU32(dst, 1, time);
            return MatchProtocol.PingBytes;
        }

        static int WriteByte(Span<byte> dst, byte type, byte value, string what)
        {
            Fits(dst, 2, what);
            dst[0] = type;
            dst[1] = value;
            return 2;
        }

        static void Fits(Span<byte> dst, int size, string what)
        {
            if (dst.Length < size)
                throw new ArgumentException(what + ": " + size.ToString(CultureInfo.InvariantCulture) + " bytes do not fit in "
                    + dst.Length.ToString(CultureInfo.InvariantCulture), nameof(dst));
        }

        // ------------------------------------------------------------------------------------- a whole message

        /// The bytes m takes on the wire (its type's layout with its ticket or its ticks).
        public static int ClientBytes(MatchClientMessage m)
        {
            if (m == null) throw new ArgumentNullException(nameof(m));
            switch (m.Type)
            {
                case ClientMsg.Hello:
                    if (!IsTicket(m.Ticket)) throw new ArgumentException("HELLO: a ticket is 1 .. 1024 printable ASCII characters", nameof(m));
                    return MatchProtocol.HelloBytes(m.Ticket.Length);
                case ClientMsg.Input:
                    if (m.Count < 1 || m.Count > MatchProtocol.MaxInputTicks) throw new ArgumentException("INPUT: 1 .. 8 ticks", nameof(m));
                    return MatchProtocol.InputBytes(m.Count);
                case ClientMsg.Ping:
                case ClientMsg.Pong:
                case ClientMsg.Pick:
                case ClientMsg.Ready:
                case ClientMsg.Leave:
                case ClientMsg.Take:
                case ClientMsg.Drop:
                    return MatchProtocol.FixedBytes(m.Type);
            }
            throw new ArgumentException("not a message of the phone's: type 0x" + m.Type.ToString("x2", CultureInfo.InvariantCulture), nameof(m));
        }

        /// Writes m (codec.js encodeClient: the fields as they are) into dst; gives the bytes written.
        public static int EncodeClient(MatchClientMessage m, Span<byte> dst)
        {
            int size = ClientBytes(m);      // checks m before anything is written
            Fits(dst, size, "a message");
            switch (m.Type)
            {
                case ClientMsg.Hello: return WriteHello(dst, m.Proto, m.Numbers, m.Ticket);
                case ClientMsg.Input: return WriteInput(dst, m.Seq, m.ViewTick, m.ViewFrac, new ReadOnlySpan<MatchInputTick>(m.Ticks, 0, m.Count));
                case ClientMsg.Ping: return WritePing(dst, m.Time);
                case ClientMsg.Pong: return WritePong(dst, m.Time);
                case ClientMsg.Pick: return WritePick(dst, m.Gun);
                case ClientMsg.Ready: return WriteByte(dst, ClientMsg.Ready, m.Ready, "READY");     // the byte as it is
                case ClientMsg.Take: return WriteTake(dst, m.Thing);
                case ClientMsg.Drop: return WriteByte(dst, ClientMsg.Drop, m.What, "DROP");         // the byte as it is
                default: return WriteLeave(dst);
            }
        }

        /// m's bytes in an array of exactly their length (a new one each time: for what is sent once, HELLO, PICK,
        /// READY, LEAVE, and for tests; a tick's messages go through the Write* functions into a kept buffer).
        public static byte[] EncodeClient(MatchClientMessage m)
        {
            var bytes = new byte[ClientBytes(m)];
            EncodeClient(m, bytes);
            return bytes;
        }

        // ------------------------------------------------------------------------------------- the room reads

        /// Reads one message of the phone's into `into`, as the room's codec.js decodeClient does: an empty message is
        /// MALFORMED, a byte 0 that is no type of the phone's UNKNOWN_TYPE, a HELLO whose byte 1 is another protocol
        /// BAD_VERSION (told apart from a broken one: the version byte comes first in every version), then the
        /// layout, exactly: a short or long message, an INPUT count outside 1 .. 8 or not its ticks, a ticket of
        /// 0 or more than 1024 bytes or with a byte outside printable ASCII, are MALFORMED. None: `into` holds the
        /// message. Anything else: `into` is cleared (Type 0). No input throws; allocates only HELLO's ticket.
        public static MatchDecodeError DecodeClient(ReadOnlySpan<byte> bytes, MatchClientMessage into)
        {
            if (into == null) throw new ArgumentNullException(nameof(into));
            into.Reset();
            MatchDecodeError error = ReadClient(bytes, into);
            if (error != MatchDecodeError.None) into.Reset();
            return error;
        }

        static MatchDecodeError ReadClient(ReadOnlySpan<byte> bytes, MatchClientMessage m)
        {
            if (bytes.Length < 1) return MatchDecodeError.Malformed;
            byte type = bytes[0];
            if (!MatchProtocol.IsClientType(type)) return MatchDecodeError.UnknownType;
            if (type == ClientMsg.Hello && bytes.Length >= 2 && bytes[1] != MatchProtocol.Proto) return MatchDecodeError.BadVersion;
            var r = new MatchReader(bytes, 1);
            switch (type)
            {
                case ClientMsg.Hello:
                {
                    byte proto = r.U8();
                    ushort numbers = r.U16();
                    int n = r.U16();                    // str16: the length, then that many printable ASCII bytes
                    if (r.Past || n < MatchProtocol.MinTicket || n > MatchProtocol.MaxTicket) return MatchDecodeError.Malformed;
                    ReadOnlySpan<byte> text = r.Bytes(n);
                    if (!r.Exact) return MatchDecodeError.Malformed;
                    for (int i = 0; i < text.Length; i++)
                        if (!MatchProtocol.IsTicketByte(text[i])) return MatchDecodeError.Malformed;
                    m.Proto = proto;
                    m.Numbers = numbers;
                    m.Ticket = Encoding.ASCII.GetString(text);     // printable ASCII: exactly these characters
                    break;
                }
                case ClientMsg.Input:
                {
                    int count = r.U8();
                    uint seq = r.U32();
                    uint viewTick = r.U32();
                    byte viewFrac = r.U8();
                    if (count < 1 || count > MatchProtocol.MaxInputTicks) return MatchDecodeError.Malformed;
                    // The exact size before the ticks are read: a count that is not the ticks that follow is malformed.
                    if (r.Past || bytes.Length - r.At != MatchProtocol.TickBytes * count) return MatchDecodeError.Malformed;
                    for (int i = 0; i < count; i++)
                    {
                        ref MatchInputTick t = ref m.Ticks[i];
                        t.MoveX = r.I8();
                        t.MoveY = r.I8();
                        t.Yaw = r.U16();
                        t.Pitch = r.I16();
                        t.Buttons = r.U16();
                        t.Hand = r.U8();
                        t.Stance = r.U8();
                    }
                    if (!r.Exact) return MatchDecodeError.Malformed;
                    m.Count = count;
                    m.Seq = seq;
                    m.ViewTick = viewTick;
                    m.ViewFrac = viewFrac;
                    break;
                }
                case ClientMsg.Ping:
                case ClientMsg.Pong:
                {
                    uint time = r.U32();
                    if (!r.Exact) return MatchDecodeError.Malformed;
                    m.Time = time;
                    break;
                }
                case ClientMsg.Pick:
                {
                    byte gun = r.U8();
                    if (!r.Exact) return MatchDecodeError.Malformed;
                    m.Gun = gun;
                    break;
                }
                case ClientMsg.Ready:
                {
                    byte ready = r.U8();
                    if (!r.Exact) return MatchDecodeError.Malformed;
                    m.Ready = ready;
                    break;
                }
                case ClientMsg.Take:
                {
                    ushort thing = r.U16();
                    if (!r.Exact) return MatchDecodeError.Malformed;
                    m.Thing = thing;
                    break;
                }
                case ClientMsg.Drop:
                {
                    byte what = r.U8();
                    if (!r.Exact) return MatchDecodeError.Malformed;
                    m.What = what;
                    break;
                }
                case ClientMsg.Leave:
                    if (!r.Exact) return MatchDecodeError.Malformed;
                    break;
            }
            m.Type = type;
            return MatchDecodeError.None;
        }
    }
}
