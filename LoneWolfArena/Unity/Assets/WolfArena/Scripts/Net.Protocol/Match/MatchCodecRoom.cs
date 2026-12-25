// unet lane: Assets/WolfArena/Scripts/Net.Protocol/Match/MatchCodecRoom.cs, assembly WolfArena.Net.Protocol
// (engine-free). MatchCodec part 2, the room's messages of protocol v1 (ROOM -> CLIENT: WELCOME, SNAPSHOT with YOUR
// STATE, the others, the frags in the air and the EVENTS, ROSTER, PING, PONG, ROUND, KICK, ERROR, RESULT), as the
// room's codec.js reads and writes them (decodeServer / encodeServer, its SERVER, ME, OTHER, FRAG_POS and
// EVENT_LAYOUTS) on the Godot branch lane/matchsrv at c59ec9c; the contract design/MATCH_SERVER.txt
// (Tools/ported_from/unet.txt). The phone reads them (DecodeRoom); the tests' rooms write them (EncodeRoom). Part 1,
// the phone's messages, is MatchCodec.cs. The proof: every vector of Goldens/Match/protocol_v1.json, each cut at every
// length, and a fuzz of changed and random bytes (MatchCodecRoomTests).
//
// A received message is never an exception: DecodeRoom answers with a MatchDecodeError, in codec.js's order (empty,
// then the type, then WELCOME's version byte, then the layout). A message that is not exactly its layout is
// MALFORMED: short or long, a count that is not the items that follow, an event kind v1 does not have, a name or an
// outfit of more than 24 bytes or that is not UTF-8 (MatchUtf8: TextDecoder's fatal rules). Every loop is bounded
// by a one-byte count, so no input can make it hang.
//
// Zero allocations per message: DecodeRoom fills one MatchRoomMessage made once, whose lists have room for the most
// a count byte can say. The one exception is a ROSTER's text: a name or an outfit that is not the string already in
// its place is made (a ROSTER sent again with the same names allocates nothing).
//
// Writing refuses (an ArgumentException, before a byte is written) what codec.js's encodeServer refuses: a type that
// is not the room's, a list count outside 0 .. 255, an event kind v1 does not have, a YOUR STATE f32 that is not
// finite (Number.isFinite), a name or an outfit over 24 bytes of UTF-8 (TextEncoder's: a lone surrogate is U+FFFD),
// and a buffer too small. A null text is refused too (codec.js would send String(null), "null"). Every other field
// is its wire kind's own C# type, so no value can be out of its range.
using System;
using System.Globalization;

namespace WolfArena.Net.Protocol.Match
{
    public static partial class MatchCodec
    {
        // ------------------------------------------------------------------------------------- the phone reads

        /// Reads one message of the room's into `into`, as the room's codec.js decodeServer does: an empty message is
        /// MALFORMED, a byte 0 that is no type of the room's UNKNOWN_TYPE, a WELCOME whose byte 1 is another protocol
        /// BAD_VERSION (told apart from a broken one: the version byte comes first in every version), then the
        /// layout, exactly (anything else is MALFORMED). None: `into` holds the message (Type and its part). Anything
        /// else: `into` is cleared (Type 0). No input throws, none allocates but a ROSTER's new text.
        public static MatchDecodeError DecodeRoom(ReadOnlySpan<byte> bytes, MatchRoomMessage into)
        {
            if (into == null) throw new ArgumentNullException(nameof(into));
            into.Clear();
            MatchDecodeError error = ReadRoom(bytes, into);
            if (error != MatchDecodeError.None) into.Clear();
            return error;
        }

        static MatchDecodeError ReadRoom(ReadOnlySpan<byte> bytes, MatchRoomMessage m)
        {
            if (bytes.Length < 1) return MatchDecodeError.Malformed;
            byte type = bytes[0];
            if (!MatchProtocol.IsRoomType(type)) return MatchDecodeError.UnknownType;
            if (type == RoomMsg.Welcome && bytes.Length >= 2 && bytes[1] != MatchProtocol.Proto) return MatchDecodeError.BadVersion;
            var r = new MatchReader(bytes, 1);
            bool read = true;
            switch (type)
            {
                case RoomMsg.Welcome:
                    ReadWelcome(ref r, ref m.Welcome);
                    break;
                case RoomMsg.Snapshot:
                    read = ReadSnapshot(ref r, m.Snapshot);
                    break;
                case RoomMsg.Roster:
                    read = ReadRoster(ref r, m.Roster);
                    break;
                case RoomMsg.Ping:
                    m.Time = r.U32();
                    break;
                case RoomMsg.Pong:
                    m.Time = r.U32();
                    m.Tick = r.U32();
                    break;
                case RoomMsg.Round:
                    ReadRound(ref r, m.Round);
                    break;
                case RoomMsg.Kick:
                    m.Reason = r.U8();
                    break;
                case RoomMsg.Error:
                    m.Code = r.U8();
                    m.About = r.U8();
                    break;
                case RoomMsg.Shop:
                    ReadShop(ref r, m.Shop);
                    break;
                case RoomMsg.Result:
                    ReadResult(ref r, m.Result);
                    break;
                case RoomMsg.Bay:
                    read = ReadBay(ref r, m.Bay);
                    break;
                default:
                    ReadThings(ref r, m.Things);
                    break;
            }
            // Past the end anywhere (every read gave 0 from there on), or bytes left over: not this layout.
            if (!read || !r.Exact) return MatchDecodeError.Malformed;
            m.Type = type;
            return MatchDecodeError.None;
        }

        static void ReadWelcome(ref MatchReader r, ref MatchWelcome w)
        {
            w.Proto = r.U8();
            w.Numbers = r.U16();
            w.You = r.U8();
            w.Team = r.U8();
            w.Mode = r.U8();
            w.Map = r.U8();
            w.TickHz = r.U8();
            w.SnapEvery = r.U8();
            w.InputBatch = r.U8();
            w.MaxPlayers = r.U8();
            w.Tick = r.U32();
            w.NextSeq = r.U32();
            w.Rounds = r.U8();
            w.RuleFlags = r.U8();
            w.Hp = r.U16();
            w.Speed = r.U8();
            w.Jump = r.U8();
            w.GunMode = r.U8();
            w.Gun = r.U8();
        }

        /// False on an event kind v1 does not have (codec.js: "event kind ..."); a short or long snapshot is the
        /// reader's to tell.
        static bool ReadSnapshot(ref MatchReader r, MatchSnapshot s)
        {
            s.Tick = r.U32();
            s.AckSeq = r.U32();
            s.Queue = r.U8();
            s.Phase = r.U8();
            ReadMe(ref r, ref s.Me);
            int others = r.U8();
            for (int i = 0; i < others; i++)
            {
                ref MatchOther o = ref s.Others[i];
                o.Slot = r.U8();
                o.X = r.I16();
                o.Y = r.I16();
                o.Z = r.I16();
                o.Yaw = r.U16();
                o.Pitch = r.I8();
                o.Flags = r.U16();
                o.Weapon = r.U8();
                o.Hp = r.U8();
            }
            s.OtherCount = others;
            int frags = r.U8();
            for (int i = 0; i < frags; i++)
            {
                ref MatchFrag f = ref s.Frags[i];
                f.Id = r.U8();
                f.X = r.I16();
                f.Y = r.I16();
                f.Z = r.I16();
            }
            s.FragCount = frags;
            int events = r.U8();
            for (int i = 0; i < events; i++)
                if (!ReadEvent(ref r, ref s.Events[i])) return false;     // (past the end a kind reads 0: no kind)
            s.EventCount = events;
            return true;
        }

        static void ReadMe(ref MatchReader r, ref MatchMe me)
        {
            me.X = r.F32();
            me.Y = r.F32();
            me.Z = r.F32();
            me.Vx = r.F32();
            me.Vy = r.F32();
            me.Vz = r.F32();
            me.Fnx = r.I16();
            me.Fny = r.I16();
            me.Fnz = r.I16();
            me.Stance = r.U8();
            me.Flags = r.U8();
            me.StanceLock = r.U16();
            me.SinceShot = r.U16();
            me.Hp = r.U16();
            me.KnockHp = r.U16();
            me.Hand = r.U8();
            me.Gun = r.U8();
            me.GunMag = r.U8();
            me.GunReserve = r.U16();
            me.SideMag = r.U8();
            me.SideReserve = r.U16();
            me.Cooldown = r.U16();
            me.Reload = r.U16();
            me.Bloom = r.U16();
            me.Burst = r.U8();
            me.Medkits = r.U8();
            me.Walls = r.U8();
            me.Frags = r.U8();
            me.Heal = r.U16();
            me.Throw = r.U16();
            me.Revive = r.U16();
            me.RecoilPitch = r.I16();
            me.RecoilYaw = r.I16();
            me.ZoneOut = r.U16();
            me.Partner = r.U8();
            me.Extra = r.U8();
            me.Eye = r.U16();
        }

        /// One event: its kind byte, then its kind's fields (every other field 0). False on a kind v1 does not have.
        static bool ReadEvent(ref MatchReader r, ref MatchEvent e)
        {
            byte kind = r.U8();
            e = default;
            e.Kind = kind;
            switch ((MatchEventKind)kind)
            {
                case MatchEventKind.Shot:
                    e.Shooter = r.U8();
                    e.Weapon = r.U8();
                    e.X = r.I16();
                    e.Y = r.I16();
                    e.Z = r.I16();
                    e.What = r.U8();
                    return true;
                case MatchEventKind.Hit:
                    e.Victim = r.U8();
                    e.Zone = r.U8();
                    e.Damage = r.U16();
                    e.Flags = r.U8();
                    return true;
                case MatchEventKind.Hurt:
                    e.Cause = r.U8();
                    e.Dir = r.U8();
                    e.Damage = r.U16();
                    e.Zone = r.U8();
                    e.From = r.U8();
                    return true;
                case MatchEventKind.Down:
                    e.Victim = r.U8();
                    e.By = r.U8();
                    e.Weapon = r.U8();
                    e.Flags = r.U8();
                    return true;
                case MatchEventKind.Revived:
                    e.Slot = r.U8();
                    e.By = r.U8();
                    return true;
                case MatchEventKind.Frag:
                    e.Id = r.U8();
                    e.Thrower = r.U8();
                    e.X = r.I16();
                    e.Y = r.I16();
                    e.Z = r.I16();
                    e.Vx = r.I16();
                    e.Vy = r.I16();
                    e.Vz = r.I16();
                    return true;
                case MatchEventKind.Boom:
                    e.Id = r.U8();
                    e.X = r.I16();
                    e.Y = r.I16();
                    e.Z = r.I16();
                    return true;
                case MatchEventKind.Wall:
                    e.Id = r.U8();
                    e.Team = r.U8();
                    e.X = r.I16();
                    e.Y = r.I16();
                    e.Z = r.I16();
                    e.Yaw = r.U16();
                    e.Hp = r.U16();
                    return true;
                case MatchEventKind.WallHp:
                    e.Id = r.U8();
                    e.Hp = r.U16();
                    return true;
                case MatchEventKind.WallGone:
                    e.Id = r.U8();
                    return true;
                case MatchEventKind.Noise:
                    e.What = r.U8();
                    e.X = r.I16();
                    e.Y = r.I16();
                    e.Z = r.I16();
                    return true;
            }
            return false;
        }

        /// False on a name or an outfit that is no str8 of v1's (more than 24 bytes, cut off, or not UTF-8).
        static bool ReadRoster(ref MatchReader r, MatchRoster roster)
        {
            int count = r.U8();
            for (int i = 0; i < count; i++)
            {
                ref MatchRosterPlayer p = ref roster.Players[i];
                p.Slot = r.U8();
                p.Team = r.U8();
                p.Flags = r.U8();
                // The string already in this place is kept when the text is the same (no allocation).
                if (!ReadStr8(ref r, p.Name, out string name)) return false;
                p.Name = name;
                if (!ReadStr8(ref r, p.Outfit, out string outfit)) return false;
                p.Outfit = outfit;
            }
            roster.Count = count;
            return true;
        }

        /// str8: a u8 length of at most MaxName (codec.js: "too long", before it looks for the bytes), that many
        /// bytes, UTF-8 as TextDecoder('utf-8', { fatal: true }) reads it. `same` comes back when the text is it.
        static bool ReadStr8(ref MatchReader r, string same, out string text)
        {
            text = null;
            int n = r.U8();
            if (n > MatchProtocol.MaxName) return false;
            ReadOnlySpan<byte> utf8 = r.Bytes(n);
            return !r.Past && MatchUtf8.TryDecode(utf8, same, out text);
        }

        static void ReadRound(ref MatchReader r, MatchRound d)
        {
            d.Phase = r.U8();
            d.Round = r.U8();
            d.PhaseStart = r.U32();
            d.PhaseEnd = r.U32();
            int teams = r.U8();
            for (int i = 0; i < teams; i++) d.Scores[i] = r.U8();
            d.Teams = teams;
            d.LastWinner = r.U8();
            d.Flags = r.U8();
            d.Gun = r.U8();
            d.Picker = r.U8();
            d.PickMask = r.U16();
            d.ZoneFromX = r.I16();
            d.ZoneFromZ = r.I16();
            d.ZoneToX = r.I16();
            d.ZoneToZ = r.I16();
            d.ZoneStartR = r.U16();
            d.Stage2 = r.U16();
            d.FightStart = r.U32();
        }

        static void ReadResult(ref MatchReader r, MatchResult d)
        {
            d.Winner = r.U8();
            d.Reason = r.U8();
            d.Tick = r.U32();
            int count = r.U8();
            for (int i = 0; i < count; i++)
            {
                ref MatchResultPlayer p = ref d.Players[i];
                p.Slot = r.U8();
                p.Team = r.U8();
                p.Kills = r.U8();
                p.Deaths = r.U8();
                p.Damage = r.U16();
                p.Headshots = r.U8();
                p.Flags = r.U8();
            }
            d.Count = count;
        }

        /// More places in the order than the water can take: not this layout.
        static bool ReadBay(ref MatchReader r, MatchBay d)
        {
            d.Alive = r.U8();
            d.Place = r.U8();
            d.Kills = r.U8();
            d.Side = r.U8();
            d.Vest = r.U8();
            d.Helmet = r.U8();
            int order = r.U8();
            if (order > MatchProtocol.BayFields) return false;
            for (int i = 0; i < order; i++) d.Order[i] = r.U8();
            d.OrderCount = order;
            int places = r.U8();
            for (int i = 0; i < places; i++) d.Places[i] = r.U8();
            d.PlaceCount = places;
            return true;
        }

        static void ReadThings(ref MatchReader r, MatchThings d)
        {
            int gone = r.U8();
            for (int i = 0; i < gone; i++) d.Gone[i] = r.U16();
            d.GoneCount = gone;
            int here = r.U8();
            for (int i = 0; i < here; i++)
            {
                ref MatchThing t = ref d.Here[i];
                t.Id = r.U16();
                t.Kind = r.U8();
                t.Gun = r.U8();
                t.Count = r.U8();
                t.X = r.I16();
                t.Y = r.I16();
                t.Z = r.I16();
            }
            d.HereCount = here;
        }

        // ------------------------------------------------------------------------------------- a room writes

        /// The bytes m takes on the wire (its type's layout with its lists and texts), after checking m as codec.js's
        /// encodeServer does (the refusals above: an ArgumentException).
        public static int RoomBytes(MatchRoomMessage m)
        {
            if (m == null) throw new ArgumentNullException(nameof(m));
            switch (m.Type)
            {
                case RoomMsg.Snapshot:
                {
                    MatchSnapshot s = m.Snapshot;
                    CheckCount(s.OtherCount, "SNAPSHOT: others");
                    CheckCount(s.FragCount, "SNAPSHOT: frags");
                    CheckCount(s.EventCount, "SNAPSHOT: events");
                    ref readonly MatchMe me = ref s.Me;
                    if (!Finite(me.X) || !Finite(me.Y) || !Finite(me.Z) || !Finite(me.Vx) || !Finite(me.Vy) || !Finite(me.Vz))
                        throw Refused("SNAPSHOT: YOUR STATE's position and velocity are f32s that must be finite");
                    int eventBytes = 0;
                    for (int i = 0; i < s.EventCount; i++)
                    {
                        int size = MatchProtocol.EventBytes(s.Events[i].Kind);
                        if (size < 0) throw Refused("SNAPSHOT: event " + Num(i) + " is of kind " + Num(s.Events[i].Kind) + ", not one of v1's");
                        eventBytes += 1 + size;
                    }
                    return MatchProtocol.SnapshotBytes(s.OtherCount, s.FragCount, eventBytes);
                }
                case RoomMsg.Roster:
                {
                    MatchRoster roster = m.Roster;
                    CheckCount(roster.Count, "ROSTER: players");
                    int texts = 0;
                    for (int i = 0; i < roster.Count; i++)
                        texts += TextBytes(roster.Players[i].Name, i, "name") + TextBytes(roster.Players[i].Outfit, i, "outfit");
                    return MatchProtocol.RosterBytes(roster.Count, texts);
                }
                case RoomMsg.Round:
                    CheckCount(m.Round.Teams, "ROUND: teams");
                    return MatchProtocol.RoundBytes(m.Round.Teams);
                case RoomMsg.Result:
                    CheckCount(m.Result.Count, "RESULT: players");
                    return MatchProtocol.ResultBytes(m.Result.Count);
                case RoomMsg.Bay:
                    if (m.Bay.OrderCount < 0 || m.Bay.OrderCount > MatchProtocol.BayFields) throw Refused("BAY: order: " + Num(m.Bay.OrderCount) + ", not 0 .. 9");
                    CheckCount(m.Bay.PlaceCount, "BAY: places");
                    return MatchProtocol.BayBytes(m.Bay.OrderCount, m.Bay.PlaceCount);
                case RoomMsg.Things:
                    CheckCount(m.Things.GoneCount, "THINGS: gone");
                    CheckCount(m.Things.HereCount, "THINGS: here");
                    return MatchProtocol.ThingsBytes(m.Things.GoneCount, m.Things.HereCount);
                case RoomMsg.Shop:
                    CheckCount(m.Shop.Count, "SHOP: men");
                    return MatchShop.Bytes(m.Shop.Count);
                case RoomMsg.Welcome:
                case RoomMsg.Ping:
                case RoomMsg.Pong:
                case RoomMsg.Kick:
                case RoomMsg.Error:
                    return MatchProtocol.FixedBytes(m.Type);
            }
            throw Refused("not a message of the room's: type 0x" + m.Type.ToString("x2", CultureInfo.InvariantCulture));
        }

        /// Writes m (codec.js encodeServer: the fields as they are, in its layout's order) into dst; gives the bytes
        /// written. Nothing is written when m is refused or dst is too small.
        public static int EncodeRoom(MatchRoomMessage m, Span<byte> dst)
        {
            int size = RoomBytes(m);        // checks m before anything is written
            Fits(dst, size, "a message");
            var w = new MatchWriter(dst);
            w.U8(m.Type);
            switch (m.Type)
            {
                case RoomMsg.Welcome:
                    WriteWelcome(ref w, in m.Welcome);
                    break;
                case RoomMsg.Snapshot:
                    WriteSnapshot(ref w, m.Snapshot);
                    break;
                case RoomMsg.Roster:
                    WriteRoster(ref w, m.Roster);
                    break;
                case RoomMsg.Ping:
                    w.U32(m.Time);
                    break;
                case RoomMsg.Pong:
                    w.U32(m.Time);
                    w.U32(m.Tick);
                    break;
                case RoomMsg.Round:
                    WriteRound(ref w, m.Round);
                    break;
                case RoomMsg.Kick:
                    w.U8(m.Reason);
                    break;
                case RoomMsg.Error:
                    w.U8(m.Code);
                    w.U8(m.About);
                    break;
                case RoomMsg.Shop:
                    WriteShop(ref w, m.Shop);
                    break;
                case RoomMsg.Result:
                    WriteResult(ref w, m.Result);
                    break;
                case RoomMsg.Bay:
                    WriteBay(ref w, m.Bay);
                    break;
                default:
                    WriteThings(ref w, m.Things);
                    break;
            }
            return w.At;
        }

        /// m's bytes in an array of exactly their length (a new one each time: for tests; a test's room that sends
        /// every tick writes into a kept buffer).
        public static byte[] EncodeRoom(MatchRoomMessage m)
        {
            var bytes = new byte[RoomBytes(m)];
            EncodeRoom(m, bytes);
            return bytes;
        }

        static void WriteWelcome(ref MatchWriter w, in MatchWelcome v)
        {
            w.U8(v.Proto);
            w.U16(v.Numbers);
            w.U8(v.You);
            w.U8(v.Team);
            w.U8(v.Mode);
            w.U8(v.Map);
            w.U8(v.TickHz);
            w.U8(v.SnapEvery);
            w.U8(v.InputBatch);
            w.U8(v.MaxPlayers);
            w.U32(v.Tick);
            w.U32(v.NextSeq);
            w.U8(v.Rounds);
            w.U8(v.RuleFlags);
            w.U16(v.Hp);
            w.U8(v.Speed);
            w.U8(v.Jump);
            w.U8(v.GunMode);
            w.U8(v.Gun);
        }

        static void WriteSnapshot(ref MatchWriter w, MatchSnapshot s)
        {
            w.U32(s.Tick);
            w.U32(s.AckSeq);
            w.U8(s.Queue);
            w.U8(s.Phase);
            WriteMe(ref w, in s.Me);
            w.U8((byte)s.OtherCount);
            for (int i = 0; i < s.OtherCount; i++)
            {
                ref readonly MatchOther o = ref s.Others[i];
                w.U8(o.Slot);
                w.I16(o.X);
                w.I16(o.Y);
                w.I16(o.Z);
                w.U16(o.Yaw);
                w.I8(o.Pitch);
                w.U16(o.Flags);
                w.U8(o.Weapon);
                w.U8(o.Hp);
            }
            w.U8((byte)s.FragCount);
            for (int i = 0; i < s.FragCount; i++)
            {
                ref readonly MatchFrag f = ref s.Frags[i];
                w.U8(f.Id);
                w.I16(f.X);
                w.I16(f.Y);
                w.I16(f.Z);
            }
            w.U8((byte)s.EventCount);
            for (int i = 0; i < s.EventCount; i++) WriteEvent(ref w, in s.Events[i]);
        }

        static void WriteMe(ref MatchWriter w, in MatchMe me)
        {
            w.F32(me.X);
            w.F32(me.Y);
            w.F32(me.Z);
            w.F32(me.Vx);
            w.F32(me.Vy);
            w.F32(me.Vz);
            w.I16(me.Fnx);
            w.I16(me.Fny);
            w.I16(me.Fnz);
            w.U8(me.Stance);
            w.U8(me.Flags);
            w.U16(me.StanceLock);
            w.U16(me.SinceShot);
            w.U16(me.Hp);
            w.U16(me.KnockHp);
            w.U8(me.Hand);
            w.U8(me.Gun);
            w.U8(me.GunMag);
            w.U16(me.GunReserve);
            w.U8(me.SideMag);
            w.U16(me.SideReserve);
            w.U16(me.Cooldown);
            w.U16(me.Reload);
            w.U16(me.Bloom);
            w.U8(me.Burst);
            w.U8(me.Medkits);
            w.U8(me.Walls);
            w.U8(me.Frags);
            w.U16(me.Heal);
            w.U16(me.Throw);
            w.U16(me.Revive);
            w.I16(me.RecoilPitch);
            w.I16(me.RecoilYaw);
            w.U16(me.ZoneOut);
            w.U8(me.Partner);
            w.U8(me.Extra);
            w.U16(me.Eye);
        }

        /// The kind byte, then the kind's fields (RoomBytes has refused a kind v1 does not have).
        static void WriteEvent(ref MatchWriter w, in MatchEvent e)
        {
            w.U8(e.Kind);
            switch ((MatchEventKind)e.Kind)
            {
                case MatchEventKind.Shot:
                    w.U8(e.Shooter);
                    w.U8(e.Weapon);
                    w.I16(e.X);
                    w.I16(e.Y);
                    w.I16(e.Z);
                    w.U8(e.What);
                    break;
                case MatchEventKind.Hit:
                    w.U8(e.Victim);
                    w.U8(e.Zone);
                    w.U16(e.Damage);
                    w.U8(e.Flags);
                    break;
                case MatchEventKind.Hurt:
                    w.U8(e.Cause);
                    w.U8(e.Dir);
                    w.U16(e.Damage);
                    w.U8(e.Zone);
                    w.U8(e.From);
                    break;
                case MatchEventKind.Down:
                    w.U8(e.Victim);
                    w.U8(e.By);
                    w.U8(e.Weapon);
                    w.U8(e.Flags);
                    break;
                case MatchEventKind.Revived:
                    w.U8(e.Slot);
                    w.U8(e.By);
                    break;
                case MatchEventKind.Frag:
                    w.U8(e.Id);
                    w.U8(e.Thrower);
                    w.I16(e.X);
                    w.I16(e.Y);
                    w.I16(e.Z);
                    w.I16(e.Vx);
                    w.I16(e.Vy);
                    w.I16(e.Vz);
                    break;
                case MatchEventKind.Boom:
                    w.U8(e.Id);
                    w.I16(e.X);
                    w.I16(e.Y);
                    w.I16(e.Z);
                    break;
                case MatchEventKind.Wall:
                    w.U8(e.Id);
                    w.U8(e.Team);
                    w.I16(e.X);
                    w.I16(e.Y);
                    w.I16(e.Z);
                    w.U16(e.Yaw);
                    w.U16(e.Hp);
                    break;
                case MatchEventKind.WallHp:
                    w.U8(e.Id);
                    w.U16(e.Hp);
                    break;
                case MatchEventKind.WallGone:
                    w.U8(e.Id);
                    break;
                default:    // NOISE, the last kind
                    w.U8(e.What);
                    w.I16(e.X);
                    w.I16(e.Y);
                    w.I16(e.Z);
                    break;
            }
        }

        static void WriteRoster(ref MatchWriter w, MatchRoster roster)
        {
            w.U8((byte)roster.Count);
            for (int i = 0; i < roster.Count; i++)
            {
                ref readonly MatchRosterPlayer p = ref roster.Players[i];
                w.U8(p.Slot);
                w.U8(p.Team);
                w.U8(p.Flags);
                w.Str8(p.Name);
                w.Str8(p.Outfit);
            }
        }

        static void WriteRound(ref MatchWriter w, MatchRound d)
        {
            w.U8(d.Phase);
            w.U8(d.Round);
            w.U32(d.PhaseStart);
            w.U32(d.PhaseEnd);
            w.U8((byte)d.Teams);
            for (int i = 0; i < d.Teams; i++) w.U8(d.Scores[i]);
            w.U8(d.LastWinner);
            w.U8(d.Flags);
            w.U8(d.Gun);
            w.U8(d.Picker);
            w.U16(d.PickMask);
            w.I16(d.ZoneFromX);
            w.I16(d.ZoneFromZ);
            w.I16(d.ZoneToX);
            w.I16(d.ZoneToZ);
            w.U16(d.ZoneStartR);
            w.U16(d.Stage2);
            w.U32(d.FightStart);
        }

        static void WriteResult(ref MatchWriter w, MatchResult d)
        {
            w.U8(d.Winner);
            w.U8(d.Reason);
            w.U32(d.Tick);
            w.U8((byte)d.Count);
            for (int i = 0; i < d.Count; i++)
            {
                ref readonly MatchResultPlayer p = ref d.Players[i];
                w.U8(p.Slot);
                w.U8(p.Team);
                w.U8(p.Kills);
                w.U8(p.Deaths);
                w.U16(p.Damage);
                w.U8(p.Headshots);
                w.U8(p.Flags);
            }
        }

        static void WriteBay(ref MatchWriter w, MatchBay d)
        {
            w.U8(d.Alive);
            w.U8(d.Place);
            w.U8(d.Kills);
            w.U8(d.Side);
            w.U8(d.Vest);
            w.U8(d.Helmet);
            w.U8((byte)d.OrderCount);
            for (int i = 0; i < d.OrderCount; i++) w.U8(d.Order[i]);
            w.U8((byte)d.PlaceCount);
            for (int i = 0; i < d.PlaceCount; i++) w.U8(d.Places[i]);
        }

        static void WriteThings(ref MatchWriter w, MatchThings d)
        {
            w.U8((byte)d.GoneCount);
            for (int i = 0; i < d.GoneCount; i++) w.U16(d.Gone[i]);
            w.U8((byte)d.HereCount);
            for (int i = 0; i < d.HereCount; i++)
            {
                ref readonly MatchThing t = ref d.Here[i];
                w.U16(t.Id);
                w.U8(t.Kind);
                w.U8(t.Gun);
                w.U8(t.Count);
                w.I16(t.X);
                w.I16(t.Y);
                w.I16(t.Z);
            }
        }

        // ------------------------------------------------------------------------------------- the checks

        /// A list's count: one byte on the wire, so 0 .. 255 (codec.js: "not a list of <= 255").
        static void CheckCount(int count, string what)
        {
            if (count < 0 || count > MatchProtocol.MaxItems) throw Refused(what + ": " + Num(count) + ", not 0 .. 255");
        }

        /// A ROSTER str8's text bytes, its UTF-8 (TextEncoder's), at most MaxName (its length byte is one of
        /// RosterPlayerBytes). The text itself goes into no exception's message (a player's name is theirs).
        static int TextBytes(string text, int player, string what)
        {
            if (text == null) throw Refused("ROSTER: player " + Num(player) + "'s " + what + " is null");
            int n = MatchUtf8.ByteCount(text);
            if (n > MatchProtocol.MaxName) throw Refused("ROSTER: player " + Num(player) + "'s " + what + " is " + Num(n) + " bytes of UTF-8, more than 24");
            return n;
        }

        static bool Finite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);

        static string Num(int v) => v.ToString(CultureInfo.InvariantCulture);

        static ArgumentException Refused(string why) => new ArgumentException(why, "m");
    }
}
