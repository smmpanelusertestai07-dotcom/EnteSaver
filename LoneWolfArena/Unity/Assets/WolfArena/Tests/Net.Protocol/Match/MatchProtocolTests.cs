// unet lane, tests only: Assets/WolfArena/Tests/Net.Protocol/Match/MatchProtocolTests.cs. MatchProtocol and
// MatchQuant against every vector of Goldens/Match/protocol_v1.json, which the room's own codec made
// (server/match/test/vectors.mjs on lane/matchsrv at c59ec9c): the codes by name, the weapon index, the exact
// size of every message both ways from its counts and strings, the reason each refused message is refused, and
// the room's integer for every wire conversion. Also codec.test.mjs's checks of the sizes and conversions
// ("sizes are the design file's", "the wire conversions keep their meaning"), the rates, the limits and the close
// codes of design/MATCH_SERVER.txt. The codec itself (MatchCodec: the bytes field by field) has its own tests.
// [Category("Golden")] (Tools/AGENTS.txt GOLDEN SUITES): plain .NET against the room's own files, so the goldens APK
// runs the whole class under IL2CPP; the other suites of this folder too, but for their counts of allocations, which
// stay with the editor and dotnet ([Category("NotOnThePhone")]: GoldenRunner/GoldenRun.cs).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using NUnit.Framework;
using WolfArena.Core.Rules;
using WolfArena.Core.Rules.Combat;
using WolfArena.Net.Protocol.Match;
using static WolfArena.Net.Protocol.Tests.Match.MatchVectors;

namespace WolfArena.Net.Protocol.Tests.Match
{
    [Category("Golden")]
    public class MatchProtocolTests
    {
        static string S(long v) => v.ToString(CultureInfo.InvariantCulture);

        // --- the reader ----------------------------------------------------------------------------------------

        [Test]
        public void TheReaderReadsNumbersExactly()
        {
            // The doubles a correct reader gives (Python's float(), round to nearest, ties to even).
            var cases = new (string digits, int exp10, bool negative, ulong bits)[] {
                ("6", -1, false, 0x3fe3333333333333UL),                         // 0.6
                ("19995", -2, false, 0x4068fe6666666666UL),                     // 199.95: x 10 is 1999.5 exactly
                ("3141592653589793", -15, false, 0x400921fb54442d18UL),         // Math.PI
                ("6283184307179586", -15, false, 0x401921fb11284e95UL),         // 2 pi - 1e-6
                ("8270000107586384", -19, false, 0x3f4b196100000000UL),         // an f32 written as a double
                ("7071068", -7, true, 0xbfe6a09e7098ef50UL),
                ("51199", -2, false, 0x407fffd70a3d70a4UL),
                ("1", -7, false, 0x3e7ad7f29abcaf48UL),
                ("123456789012345678901234567890", 0, false, 0x45f8ee90ff6c373eUL),
                ("1", -1, false, 0x3fb999999999999aUL),
                ("1", 308, false, 0x7fe1ccf385ebc8a0UL),
                ("22250738585072014", -324, false, 0x0010000000000000UL),       // the smallest normal double
                ("9007199254740993", 0, false, 0x4340000000000000UL),           // 2^53 + 1: a tie, to the even one
                ("30000000000000004", -17, false, 0x3fd3333333333334UL),
            };
            foreach (var c in cases)
            {
                double x = MatchJson.ExactDouble(c.negative, c.digits, c.exp10);
                Assert.That(unchecked((ulong)BitConverter.DoubleToInt64Bits(x)).ToString("x16", CultureInfo.InvariantCulture),
                    Is.EqualTo(c.bits.ToString("x16", CultureInfo.InvariantCulture)), c.digits + "e" + S(c.exp10));
            }
            var list = (List<object>)MatchJson.Parse("[0.6, -0.7071068, 2.5e+3, 1E-7, 0, -0, 4000000000, 9007199254740993, \"\\u00c6S\"]");
            Assert.That(list[0], Is.EqualTo(0.6));
            Assert.That(list[1], Is.EqualTo(-0.7071068));
            Assert.That(list[2], Is.EqualTo(2500.0));
            Assert.That(list[3], Is.EqualTo(1e-7));
            Assert.That(list[4], Is.TypeOf<long>());
            Assert.That(list[6], Is.EqualTo(4000000000L));
            Assert.That(list[7], Is.EqualTo(9007199254740993L));       // an integer literal stays exact
            Assert.That(list[8], Is.EqualTo("\u00c6S"));
            foreach (string bad in new[] { "01", "1.", ".5", "+1", "[1,]", "{\"a\": 1, \"a\": 2}", "nul", "\"a", "[1] 2" })
                Assert.Throws<FormatException>(() => MatchJson.Parse(bad), bad);
            // The file's own pi and -pi / 2 are C#'s to the bit.
            var yaw = Arr(Quant["yaw16"]);
            Assert.That(D(Arr(yaw[2])[0]), Is.EqualTo(Math.PI));
            Assert.That(D(Arr(yaw[3])[0]), Is.EqualTo(-Math.PI / 2));
        }

        // --- the file and its codes ----------------------------------------------------------------------------

        [Test]
        public void TheVectorsAreProtocolOneAndNumbersTwo()
        {
            Assert.That(L(Root["proto"]), Is.EqualTo(MatchProtocol.Proto));
            Assert.That(L(Constants["numbers"]), Is.EqualTo(MatchProtocol.Numbers));
            Assert.That(MatchProtocol.Numbers, Is.EqualTo(Weapons.NUMBERS_V), "weapons.gd NUMBERS_V");
            Assert.That(Messages.Count, Is.GreaterThanOrEqualTo(18));
            // codec.test.mjs: each message one byte short and one byte long, and at least ten more.
            Assert.That(Bad.Count, Is.GreaterThanOrEqualTo(2 * Messages.Count + 10));
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (MatchVector v in Messages) Assert.That(names.Add(v.Name), Is.True, "two message vectors named " + v.Name);
            foreach (MatchVector v in Bad) Assert.That(names.Add(v.Name), Is.True, "two vectors named " + v.Name);
            foreach (MatchVector v in Messages) Assert.That(v.Dir == "c2s" || v.Dir == "s2c", Is.True, v.Name);
            foreach (MatchVector v in Bad) Assert.That(v.Dir == "c2s" || v.Dir == "s2c", Is.True, v.Name);
        }

        /// Every code of the file's "constants" is the C# constant of the same name (HELLO is Hello, WALL_HP
        /// WallHp), and the file has no code the C# side lacks.
        static void SameCodes(string section, params (string name, long value)[] ours)
        {
            var theirs = Obj(Constants[section]);
            var problems = new List<string>();
            var named = new HashSet<string>(StringComparer.Ordinal);
            foreach (var (name, value) in ours)
            {
                named.Add(name);
                if (!theirs.TryGetValue(name, out object v)) problems.Add(name + " is not in the vectors");
                else if (L(v) != value) problems.Add(name + ": the room " + S(L(v)) + ", MatchProtocol " + S(value));
            }
            foreach (var kv in theirs)
                if (!named.Contains(kv.Key)) problems.Add(kv.Key + " = " + S(L(kv.Value)) + " has no C# constant");
            Assert.That(problems, Is.Empty, "constants." + section);
        }

        [Test]
        public void EveryCodeIsTheRooms()
        {
            SameCodes("client_types", ("HELLO", ClientMsg.Hello), ("INPUT", ClientMsg.Input), ("PING", ClientMsg.Ping),
                ("PONG", ClientMsg.Pong), ("PICK", ClientMsg.Pick), ("READY", ClientMsg.Ready), ("LEAVE", ClientMsg.Leave),
                ("TAKE", ClientMsg.Take), ("DROP", ClientMsg.Drop));
            SameCodes("server_types", ("WELCOME", RoomMsg.Welcome), ("SNAPSHOT", RoomMsg.Snapshot), ("ROSTER", RoomMsg.Roster),
                ("PING", RoomMsg.Ping), ("PONG", RoomMsg.Pong), ("ROUND", RoomMsg.Round), ("KICK", RoomMsg.Kick),
                ("ERROR", RoomMsg.Error), ("RESULT", RoomMsg.Result), ("BAY", RoomMsg.Bay), ("THINGS", RoomMsg.Things),
                ("SHOP", RoomMsg.Shop));
            SameCodes("buttons", ("FIRE", MatchButtons.Fire), ("ADS", MatchButtons.Ads), ("JUMP", MatchButtons.Jump),
                ("SPRINT", MatchButtons.Sprint), ("RELOAD", MatchButtons.Reload), ("HEAL", MatchButtons.Heal),
                ("THROW", MatchButtons.Throw), ("WALL", MatchButtons.Wall), ("REVIVE", MatchButtons.Revive),
                ("ASSIST", MatchButtons.Assist));
            SameCodes("kick", ("BAD_VERSION", (long)MatchKick.BadVersion), ("BAD_NUMBERS", (long)MatchKick.BadNumbers),
                ("BAD_TICKET", (long)MatchKick.BadTicket), ("TICKET_EXPIRED", (long)MatchKick.TicketExpired),
                ("TICKET_USED", (long)MatchKick.TicketUsed), ("ROOM_FULL", (long)MatchKick.RoomFull),
                ("ROOM_CLOSED", (long)MatchKick.RoomClosed), ("NO_HELLO", (long)MatchKick.NoHello),
                ("BAD_MESSAGE", (long)MatchKick.BadMessage), ("TOO_BIG", (long)MatchKick.TooBig), ("FLOOD", (long)MatchKick.Flood),
                ("REPLACED", (long)MatchKick.Replaced), ("IDLE", (long)MatchKick.Idle), ("RESTARTED", (long)MatchKick.Restarted),
                ("LEFT", (long)MatchKick.Left), ("IMPOSSIBLE", (long)MatchKick.Impossible), ("SLOW_LINE", (long)MatchKick.SlowLine));
            SameCodes("error", ("MALFORMED", (long)MatchErrorCode.Malformed), ("UNKNOWN_TYPE", (long)MatchErrorCode.UnknownType),
                ("NOT_NOW", (long)MatchErrorCode.NotNow), ("BAD_PICK", (long)MatchErrorCode.BadPick));
            SameCodes("phase", ("LOBBY", (long)MatchPhase.Lobby), ("PREP", (long)MatchPhase.Prep), ("FIGHT", (long)MatchPhase.Fight),
                ("BREAK", (long)MatchPhase.Break), ("END", (long)MatchPhase.End), ("VOID", (long)MatchPhase.Void));
            SameCodes("mode", ("SOLO", (long)MatchMode.Solo), ("DUO", (long)MatchMode.Duo), ("SQUAD", (long)MatchMode.Squad),
                ("BR", (long)MatchMode.Br));
            SameCodes("events", ("SHOT", (long)MatchEventKind.Shot), ("HIT", (long)MatchEventKind.Hit), ("HURT", (long)MatchEventKind.Hurt),
                ("DOWN", (long)MatchEventKind.Down), ("REVIVED", (long)MatchEventKind.Revived), ("FRAG", (long)MatchEventKind.Frag),
                ("BOOM", (long)MatchEventKind.Boom), ("WALL", (long)MatchEventKind.Wall), ("WALL_HP", (long)MatchEventKind.WallHp),
                ("WALL_GONE", (long)MatchEventKind.WallGone), ("NOISE", (long)MatchEventKind.Noise));
            SameCodes("kit", ("gun", (long)MatchKit.Gun), ("fists", (long)MatchKit.Fists), ("side", (long)MatchKit.Side));

            // No C# member beyond the room's (and MatchKick's None, which is not a reason).
            Assert.That(Enum.GetValues(typeof(MatchKick)).Length, Is.EqualTo(17 + 1));
            Assert.That(Enum.GetValues(typeof(MatchErrorCode)).Length, Is.EqualTo(4));
            Assert.That(Enum.GetValues(typeof(MatchPhase)).Length, Is.EqualTo(6));
            Assert.That(Enum.GetValues(typeof(MatchMode)).Length, Is.EqualTo(4));
            Assert.That(Enum.GetValues(typeof(MatchEventKind)).Length, Is.EqualTo(11));
            Assert.That(Enum.GetValues(typeof(MatchKit)).Length, Is.EqualTo(3));

            // codec.js BTN_KNOWN is every button; BTN_PRESSES the design's "pressed" ones; the rest are held,
            // but for ASSIST, which belongs to its own tick only.
            int known = 0;
            foreach (var kv in Obj(Constants["buttons"])) known |= (int)L(kv.Value);
            Assert.That(MatchButtons.Known, Is.EqualTo(known));
            Assert.That(MatchButtons.Known, Is.EqualTo(0x3ff));
            Assert.That(MatchButtons.Presses, Is.EqualTo(MatchButtons.Jump | MatchButtons.Reload | MatchButtons.Heal | MatchButtons.Throw | MatchButtons.Wall));
            Assert.That(MatchButtons.Held, Is.EqualTo(MatchButtons.Fire | MatchButtons.Ads | MatchButtons.Sprint | MatchButtons.Revive));
            Assert.That(MatchButtons.Presses & MatchButtons.Held, Is.EqualTo(0));
            Assert.That(MatchButtons.Presses | MatchButtons.Held | MatchButtons.Assist, Is.EqualTo(MatchButtons.Known));
        }

        [Test]
        public void TheWeaponIndexIsPickableThenTheSidearmThenTheFists()
        {
            var theirs = Arr(Constants["weapons"]);
            Assert.That(theirs.Count, Is.EqualTo(MatchProtocol.WeaponIds.Count));
            for (int i = 0; i < theirs.Count; i++) Assert.That(MatchProtocol.WeaponIds[i], Is.EqualTo((string)theirs[i]), "weapon " + S(i));
            // The port's weapons.gd PICKABLE (Core.Rules SaveTables, at the pin): the room's order, so a weapon
            // byte names the same gun on both sides. A gun added there is a new NUMBERS: this fails until both move.
            Assert.That(MatchProtocol.PickableCount, Is.EqualTo(SaveTables.PICKABLE.Count));
            for (int i = 0; i < SaveTables.PICKABLE.Count; i++) Assert.That(MatchProtocol.WeaponIds[i], Is.EqualTo(SaveTables.PICKABLE[i]), "PICKABLE " + S(i));
            Assert.That(MatchProtocol.WeaponIds[MatchProtocol.WeaponSidearm], Is.EqualTo("sidearm"));
            Assert.That(MatchProtocol.WeaponIds[MatchProtocol.WeaponFists], Is.EqualTo("fists"));
            Assert.That(MatchProtocol.WeaponIds.Count, Is.EqualTo(MatchProtocol.PickableCount + 2));
            // and the guns' own table (the combat lane's Weapons): its PICKABLE, its sidearm, the fists
            var guns = new List<string>(Weapons.PICKABLE) { Weapons.SIDEARM, "fists" };
            Assert.That(MatchProtocol.WeaponIds, Is.EqualTo(guns));
            Assert.That(MatchProtocol.None, Is.EqualTo(255));
            // ROUND's pick mask has a bit per pickable gun: they fit its u16.
            Assert.That(MatchProtocol.PickableCount, Is.LessThanOrEqualTo(16));
        }

        // --- sizes -----------------------------------------------------------------------------------------------

        static int U16(byte[] b, int at) => b[at] | b[at + 1] << 8;

        static bool Utf8(byte[] b, int at, int n)
        {
            try
            {
                new UTF8Encoding(false, true).GetString(b, at, n);
                return true;
            }
            catch (DecoderFallbackException)
            {
                return false;
            }
        }

        /// The size protocol v1's layout gives a message of type b[0] with the counts and the string lengths these
        /// bytes hold, read with MatchProtocol's numbers alone; -1 when a count, a length, a string or an event
        /// kind is outside v1, or the bytes end before one.
        static int LayoutSize(byte[] b)
        {
            byte type = b[0];
            int fixedBytes = MatchProtocol.FixedBytes(type);
            if (fixedBytes > 0) return fixedBytes;
            switch (type)
            {
                case ClientMsg.Hello:
                {
                    if (b.Length < MatchProtocol.HelloHeadBytes) return -1;
                    int n = U16(b, 4);
                    if (n < MatchProtocol.MinTicket || n > MatchProtocol.MaxTicket || b.Length < MatchProtocol.HelloBytes(n)) return -1;
                    for (int i = 0; i < n; i++)
                        if (!MatchProtocol.IsTicketByte(b[MatchProtocol.HelloHeadBytes + i])) return -1;
                    return MatchProtocol.HelloBytes(n);
                }
                case ClientMsg.Input:
                {
                    if (b.Length < 2) return -1;
                    int count = b[1];
                    if (count < 1 || count > MatchProtocol.MaxInputTicks) return -1;
                    return MatchProtocol.InputBytes(count);
                }
                case RoomMsg.Snapshot:
                {
                    int at = MatchProtocol.SnapshotOthersAt;
                    if (b.Length <= at) return -1;
                    int others = b[at];
                    at += 1 + MatchProtocol.OtherBytes * others;
                    if (b.Length <= at) return -1;
                    int frags = b[at];
                    at += 1 + MatchProtocol.FragBytes * frags;
                    if (b.Length <= at) return -1;
                    int events = b[at];
                    at += 1;
                    int eventBytes = 0;
                    for (int i = 0; i < events; i++)
                    {
                        if (b.Length <= at) return -1;
                        int size = MatchProtocol.EventBytes(b[at]);
                        if (size < 0) return -1;
                        at += 1 + size;
                        eventBytes += 1 + size;
                    }
                    return MatchProtocol.SnapshotBytes(others, frags, eventBytes);
                }
                case RoomMsg.Roster:
                {
                    if (b.Length < 2) return -1;
                    int count = b[1], at = 2, strings = 0;
                    for (int i = 0; i < count; i++)
                    {
                        at += 3;                            // slot, team, flags
                        for (int s = 0; s < 2; s++)         // the name (UTF-8), the outfit id
                        {
                            if (b.Length <= at) return -1;
                            int n = b[at++];
                            if (n > MatchProtocol.MaxName || b.Length < at + n || !Utf8(b, at, n)) return -1;
                            at += n;
                            strings += n;
                        }
                    }
                    return MatchProtocol.RosterBytes(count, strings);
                }
                case RoomMsg.Round:
                    return b.Length > 11 ? MatchProtocol.RoundBytes(b[11]) : -1;
                case RoomMsg.Result:
                    return b.Length > 7 ? MatchProtocol.ResultBytes(b[7]) : -1;
                case RoomMsg.Bay:
                {
                    if (b.Length < 8 || b[7] > MatchProtocol.BayFields || b.Length <= 8 + b[7]) return -1;
                    return MatchProtocol.BayBytes(b[7], b[8 + b[7]]);
                }
                case RoomMsg.Things:
                {
                    if (b.Length < 2 || b.Length <= 2 + MatchProtocol.ThingGoneBytes * b[1]) return -1;
                    return MatchProtocol.ThingsBytes(b[1], b[2 + MatchProtocol.ThingGoneBytes * b[1]]);
                }
                case RoomMsg.Shop:
                    return b.Length > 6 ? MatchShop.Bytes(b[6]) : -1;
            }
            throw new InvalidOperationException("type 0x" + type.ToString("x2", CultureInfo.InvariantCulture) + " has no size rule");
        }

        /// What protocol v1 makes of these bytes, in codec.js decodeClient / decodeServer's order: empty, then a
        /// type of that direction, then HELLO's or WELCOME's version byte, then the layout's exact size. None: a
        /// message.
        static MatchDecodeError Refusal(byte[] b, bool fromRoom)
        {
            if (b.Length == 0) return MatchDecodeError.Malformed;
            byte type = b[0];
            if (fromRoom ? !MatchProtocol.IsRoomType(type) : !MatchProtocol.IsClientType(type)) return MatchDecodeError.UnknownType;
            if (type == (fromRoom ? RoomMsg.Welcome : ClientMsg.Hello) && b.Length >= 2 && b[1] != MatchProtocol.Proto) return MatchDecodeError.BadVersion;
            return LayoutSize(b) == b.Length ? MatchDecodeError.None : MatchDecodeError.Malformed;
        }

        [Test]
        public void EveryMessageIsItsLayoutsExactSize()
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var kinds = new HashSet<int>();
            foreach (MatchVector v in Messages)
            {
                byte[] b = v.Bytes;
                Assert.That(b.Length, Is.GreaterThan(0), v.Name);
                Assert.That(L(v.Fields["type"]), Is.EqualTo(b[0]), v.Name + ": fields.type is byte 0");
                Assert.That(v.FromRoom ? MatchProtocol.IsRoomType(b[0]) : MatchProtocol.IsClientType(b[0]), Is.True, v.Name + ": a type of its direction");
                Assert.That(Refusal(b, v.FromRoom), Is.EqualTo(MatchDecodeError.None), v.Name);
                Assert.That(LayoutSize(b), Is.EqualTo(b.Length), v.Name);
                seen.Add(v.Dir + ":" + S(b[0]));
                // The counts and strings in the fields are the ones the bytes hold.
                var f = v.Fields;
                switch (b[0])
                {
                    case ClientMsg.Hello when !v.FromRoom:
                    {
                        string ticket = (string)f["ticket"];
                        Assert.That(U16(b, 4), Is.EqualTo(ticket.Length), v.Name);
                        Assert.That(Encoding.ASCII.GetString(b, MatchProtocol.HelloHeadBytes, ticket.Length), Is.EqualTo(ticket), v.Name);
                        Assert.That(b[1], Is.EqualTo(MatchProtocol.Proto), v.Name);
                        Assert.That(U16(b, 2), Is.EqualTo(MatchProtocol.Numbers), v.Name);
                        break;
                    }
                    case ClientMsg.Input when !v.FromRoom:
                        Assert.That(L(f["count"]), Is.EqualTo(b[1]), v.Name);
                        Assert.That(Arr(f["ticks"]).Count, Is.EqualTo(b[1]), v.Name);
                        break;
                    case RoomMsg.Snapshot:
                    {
                        int others = b[MatchProtocol.SnapshotOthersAt];
                        int fragsAt = MatchProtocol.SnapshotOthersAt + 1 + MatchProtocol.OtherBytes * others;
                        int frags = b[fragsAt];
                        int at = fragsAt + 1 + MatchProtocol.FragBytes * frags;
                        Assert.That(Arr(f["others"]).Count, Is.EqualTo(others), v.Name);
                        Assert.That(Arr(f["frags"]).Count, Is.EqualTo(frags), v.Name);
                        var events = Arr(f["events"]);
                        Assert.That(events.Count, Is.EqualTo(b[at]), v.Name);
                        at++;
                        foreach (object e in events)
                        {
                            Assert.That(L(Obj(e)["kind"]), Is.EqualTo(b[at]), v.Name + ": the events in order");
                            kinds.Add(b[at]);
                            at += 1 + MatchProtocol.EventBytes(b[at]);
                        }
                        Assert.That(at, Is.EqualTo(b.Length), v.Name);
                        break;
                    }
                    case RoomMsg.Roster:
                    {
                        var players = Arr(f["players"]);
                        Assert.That(players.Count, Is.EqualTo(b[1]), v.Name);
                        int at = 2;
                        foreach (object p in players)
                        {
                            at += 3;
                            foreach (string key in new[] { "name", "outfit" })
                            {
                                byte[] text = Encoding.UTF8.GetBytes((string)Obj(p)[key]);
                                Assert.That(b[at], Is.EqualTo(text.Length), v.Name + " " + key);
                                Assert.That(text.Length, Is.LessThanOrEqualTo(MatchProtocol.MaxName), v.Name + " " + key);
                                for (int i = 0; i < text.Length; i++) Assert.That(b[at + 1 + i], Is.EqualTo(text[i]), v.Name + " " + key);
                                at += 1 + text.Length;
                            }
                        }
                        break;
                    }
                    case RoomMsg.Round:
                        Assert.That(Arr(f["scores"]).Count, Is.EqualTo(b[11]), v.Name);
                        break;
                    case RoomMsg.Result:
                        Assert.That(Arr(f["players"]).Count, Is.EqualTo(b[7]), v.Name);
                        break;
                    case RoomMsg.Welcome:
                        Assert.That(b[1], Is.EqualTo(MatchProtocol.Proto), v.Name);
                        break;
                }
            }
            // codec.test.mjs: every type both ways has a sample; and every event kind is in one.
            for (byte t = ClientMsg.Hello; t <= ClientMsg.Leave; t++) Assert.That(seen.Contains("c2s:" + S(t)), Is.True, "no vector of client type " + S(t));
            for (byte t = RoomMsg.Welcome; t <= RoomMsg.Result; t++) Assert.That(seen.Contains("s2c:" + S(t)), Is.True, "no vector of room type " + S(t));
            for (int k = 1; k <= 11; k++) Assert.That(kinds.Contains(k), Is.True, "no vector of event kind " + S(k));
        }

        [Test]
        public void EveryRefusedMessageBreaksTheRuleItNames()
        {
            var wrong = new List<string>();
            var named = new HashSet<MatchDecodeError>();
            foreach (MatchVector v in Bad)
            {
                MatchDecodeError expected = MatchVectors.Refusal(v.Error);      // (a name protocol v1 has not throws)
                named.Add(expected);
                MatchDecodeError got = Refusal(v.Bytes, v.FromRoom);
                if (got != expected) wrong.Add(v + ": the room says " + v.Error + ", MatchProtocol's numbers " + got.ToString());
            }
            Assert.That(wrong, Is.Empty);
            // The file refuses for each of the three reasons at least once.
            Assert.That(named.Count, Is.EqualTo(3));
        }

        [Test]
        public void TheSizesAreTheDesignFiles()
        {
            // codec.test.mjs "sizes are the design file's", with the C# numbers.
            Assert.That(MatchProtocol.TickBytes, Is.EqualTo(10));
            Assert.That(MatchProtocol.MeBytes, Is.EqualTo(74));
            Assert.That(MatchProtocol.OtherBytes, Is.EqualTo(14));
            Assert.That(MatchProtocol.FragBytes, Is.EqualTo(7));
            Assert.That(MatchProtocol.SnapshotMeAt + MatchProtocol.MeBytes, Is.EqualTo(MatchProtocol.SnapshotOthersAt));
            var size = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (MatchVector v in Messages) size[v.Name] = v.Bytes.Length;
            Assert.That(size["welcome"], Is.EqualTo(28).And.EqualTo(MatchProtocol.WelcomeBytes));
            Assert.That(size["input_2_ticks"], Is.EqualTo(11 + 2 * 10).And.EqualTo(MatchProtocol.InputBytes(2)));
            Assert.That(size["input_4_ticks"], Is.EqualTo(11 + 4 * 10).And.EqualTo(MatchProtocol.InputBytes(4)));
            Assert.That(size["ping"], Is.EqualTo(5).And.EqualTo(MatchProtocol.PingBytes));
            Assert.That(size["pong"], Is.EqualTo(5).And.EqualTo(MatchProtocol.FixedBytes(ClientMsg.Pong)));
            Assert.That(size["server_ping"], Is.EqualTo(5).And.EqualTo(MatchProtocol.FixedBytes(RoomMsg.Ping)));
            Assert.That(size["server_pong"], Is.EqualTo(9).And.EqualTo(MatchProtocol.RoomPongBytes));
            Assert.That(size["pick"], Is.EqualTo(2).And.EqualTo(MatchProtocol.PickBytes));
            Assert.That(size["ready"], Is.EqualTo(2).And.EqualTo(MatchProtocol.ReadyBytes));
            Assert.That(size["leave"], Is.EqualTo(1).And.EqualTo(MatchProtocol.LeaveBytes));
            Assert.That(size["kick"], Is.EqualTo(2).And.EqualTo(MatchProtocol.KickBytes));
            Assert.That(size["error"], Is.EqualTo(3).And.EqualTo(MatchProtocol.ErrorBytes));
            Assert.That(size["round"], Is.EqualTo(34 + 2).And.EqualTo(MatchProtocol.RoundBytes(2)));
            Assert.That(size["result"], Is.EqualTo(8 + 8 * 2).And.EqualTo(MatchProtocol.ResultBytes(2)));
            Assert.That(size["snapshot_empty"], Is.EqualTo(11 + 74 + 3).And.EqualTo(MatchProtocol.SnapshotBytes(0, 0, 0)));
            // the full sample: one other, one frag, events of 10+6+7+5+3+15+8+13+4+2+8 bytes
            int events = 10 + 6 + 7 + 5 + 3 + 15 + 8 + 13 + 4 + 2 + 8;
            Assert.That(size["snapshot"], Is.EqualTo(11 + 74 + 1 + 14 + 1 + 7 + 1 + events).And.EqualTo(MatchProtocol.SnapshotBytes(1, 1, events)));
            int eventSum = 0;
            for (byte k = 1; k <= 11; k++) eventSum += 1 + MatchProtocol.EventBytes(k);
            Assert.That(eventSum, Is.EqualTo(events));
            Assert.That(MatchProtocol.EventBytes(0), Is.EqualTo(-1));
            Assert.That(MatchProtocol.EventBytes(12), Is.EqualTo(-1));
            Assert.That(MatchProtocol.EventBytes(99), Is.EqualTo(-1));
            Assert.That(size["hello"], Is.EqualTo(6 + "eyJyIjoiYWJjIn0.c2ln".Length).And.EqualTo(MatchProtocol.HelloBytes(20)));
            Assert.That(size["roster"], Is.EqualTo(MatchProtocol.RosterBytes(2, Encoding.UTF8.GetByteCount("PLAYER ONEdefault\u00c6SIR \u03a9outfit_2"))));
            // FixedBytes: the messages without a count or a string, and nothing else.
            foreach (byte t in new[] { ClientMsg.Hello, ClientMsg.Input, RoomMsg.Snapshot, RoomMsg.Roster, RoomMsg.Round, RoomMsg.Result, RoomMsg.Bay, RoomMsg.Things,
                (byte)0, (byte)0x0a, (byte)0x80, (byte)0x8c, (byte)0xff })
                Assert.That(MatchProtocol.FixedBytes(t), Is.EqualTo(0), "type " + S(t));
        }

        // --- the wire conversions ------------------------------------------------------------------------------

        static readonly Dictionary<string, Func<double, long>> Conversions = new Dictionary<string, Func<double, long>>(StringComparer.Ordinal) {
            ["yaw16"] = x => MatchQuant.Yaw16(x),
            ["pitch16"] = x => MatchQuant.Pitch16(x),
            ["pitch8"] = x => MatchQuant.Pitch8(x),
            ["pos16"] = x => MatchQuant.Pos16(x),
            ["vel16"] = x => MatchQuant.Vel16(x),
            ["stick8"] = x => MatchQuant.Stick8(x),
            ["n16"] = x => MatchQuant.N16(x),
            ["ms16"] = x => MatchQuant.Ms16(x),
            ["hp10"] = x => MatchQuant.Hp10(x),
            ["dir8"] = x => MatchQuant.Dir8(x),
            ["zoneR16"] = x => MatchQuant.ZoneR16(x),
        };

        [Test]
        public void EveryWireConversionGivesTheRoomsInteger()
        {
            var wrong = new List<string>();
            int pairs = 0;
            foreach (var kv in Quant)
            {
                Assert.That(Conversions.ContainsKey(kv.Key), Is.True, "the vectors' conversion " + kv.Key + " has no MatchQuant function");
                foreach (object pair in Arr(kv.Value))
                {
                    var p = Arr(pair);
                    double x = D(p[0]);
                    long expected = L(p[1]), got = Conversions[kv.Key](x);
                    pairs++;
                    if (got != expected)
                        wrong.Add(kv.Key + "(" + x.ToString("R", CultureInfo.InvariantCulture) + "): the room " + S(expected) + ", MatchQuant " + S(got));
                }
            }
            foreach (string fn in Conversions.Keys) Assert.That(Quant.ContainsKey(fn), Is.True, fn + " has no vectors");
            Assert.That(wrong, Is.Empty);
            Assert.That(pairs, Is.GreaterThanOrEqualTo(41));
        }

        [Test]
        public void TheWireConversionsKeepTheirMeaning()
        {
            // codec.test.mjs "the wire conversions keep their meaning".
            Assert.That(MatchQuant.Yaw16(0), Is.EqualTo(0));
            Assert.That(MatchQuant.Yaw16(Math.PI), Is.EqualTo(32768));
            Assert.That(MatchQuant.Yaw16(-Math.PI / 2), Is.EqualTo(49152));
            Assert.That(MatchQuant.Yaw16(2 * Math.PI), Is.EqualTo(0));
            Assert.That(Math.Abs(MatchQuant.YawOf16(MatchQuant.Yaw16(0.6)) - 0.6), Is.LessThan(Math.PI * 2 / 65536));
            Assert.That(MatchQuant.Pitch16(Math.PI / 2), Is.EqualTo(32767));
            Assert.That(MatchQuant.Pitch16(-3), Is.EqualTo(-32767));
            Assert.That(Math.Abs(MatchQuant.PitchOf16(MatchQuant.Pitch16(-0.5)) + 0.5), Is.LessThan(1e-4));
            Assert.That(MatchQuant.Pos16(1), Is.EqualTo(64));
            Assert.That(MatchQuant.Pos16(1000), Is.EqualTo(32767));
            Assert.That(MatchQuant.Stick8(1.5), Is.EqualTo(127));
            Assert.That(MatchQuant.StickOf8(-128), Is.EqualTo(-1.0));
            Assert.That(MatchQuant.Hp10(199.95), Is.EqualTo(2000));
            Assert.That(MatchQuant.Ms16(0.45), Is.EqualTo(450));
            Assert.That(MatchQuant.Ms16(100), Is.EqualTo(65535));
            // A value exactly on a half rounds as JavaScript's Math.round does (toward +infinity) in every
            // conversion: neither .NET's half to even nor away from zero. The room's vectors have no such tie.
            Assert.That(MatchQuant.Pos16(5.0 / 128), Is.EqualTo(3));        // 2.5: half to even says 2
            Assert.That(MatchQuant.Pos16(-3.0 / 128), Is.EqualTo(-1));      // -1.5: both .NET roundings say -2
            Assert.That(MatchQuant.Pos16(-5.0 / 128), Is.EqualTo(-2));      // -2.5: away from zero says -3
            Assert.That(MatchQuant.Vel16(1.0 / 128), Is.EqualTo(1));        // 0.5
            Assert.That(MatchQuant.Hp10(0.25), Is.EqualTo(3));              // 2.5
            Assert.That(MatchQuant.Ms16(0.0625), Is.EqualTo(63));           // 62.5
            Assert.That(MatchQuant.ZoneR16(5.0 / 32), Is.EqualTo(3));       // 2.5
            Assert.That(MatchQuant.N16(0.5 / 32767), Is.EqualTo(1));        // 0.5 exactly in doubles
            Assert.That(MatchQuant.Pitch16(-Math.PI / 2 * 2.5 / 32767), Is.EqualTo(-2));   // -2.5 exactly in doubles
            // And back, as the design reads them.
            Assert.That(MatchQuant.PosOf16(-1472), Is.EqualTo(-23.0));
            Assert.That(MatchQuant.VelOf16(1120), Is.EqualTo(17.5));
            Assert.That(MatchQuant.NOf16(32767), Is.EqualTo(1.0));
            Assert.That(MatchQuant.HpOf10(755), Is.EqualTo(75.5));
            Assert.That(MatchQuant.SecondsOf16(450), Is.EqualTo(0.45));
            Assert.That(MatchQuant.ZoneROf16(752), Is.EqualTo(47.0));
            Assert.That(MatchQuant.YawOf8(128), Is.EqualTo(Math.PI));
            Assert.That(MatchQuant.PitchOf8(127), Is.EqualTo(Math.PI / 2));
            Assert.That(MatchQuant.StickOf8(127), Is.EqualTo(1.0));
            // A wire integer read back and sent again is the same integer (the phone's look round trips).
            for (int v = 0; v < 65536; v += 7) Assert.That(MatchQuant.Yaw16(MatchQuant.YawOf16((ushort)v)), Is.EqualTo(v));
            for (int v = -32767; v <= 32767; v += 5) Assert.That(MatchQuant.Pitch16(MatchQuant.PitchOf16((short)v)), Is.EqualTo(v));
            for (int v = -127; v <= 127; v++) Assert.That(MatchQuant.Stick8(MatchQuant.StickOf8((sbyte)v)), Is.EqualTo(v));
        }

        [Test]
        public void JsRoundIsJavaScriptsMathRound()
        {
            // Math.round: the nearest integer, a half toward +infinity (never .NET's half to even).
            var cases = new (double v, double rounded)[] {
                (2.5, 3), (-2.5, -2), (1.5, 2), (-1.5, -1), (0.5, 1), (-0.5, 0), (3.4999, 3), (-3.5001, -4),
                (0.49999999999999994, 0), (-0.49999999999999994, 0), (-0.5000000000000001, -1), (1999.5, 2000),
                (4503599627370495.5, 4503599627370496), (-4503599627370495.5, -4503599627370495), (9007199254740993.0, 9007199254740992),
                (1e300, 1e300), (-1e-300, 0), (0, 0),
            };
            foreach (var c in cases) Assert.That(MatchQuant.JsRound(c.v), Is.EqualTo(c.rounded), c.v.ToString("R", CultureInfo.InvariantCulture));
            Assert.That(double.IsNaN(MatchQuant.JsRound(double.NaN)), Is.True);
            Assert.That(MatchQuant.JsRound(double.PositiveInfinity), Is.EqualTo(double.PositiveInfinity));
            Assert.That(MatchQuant.JsRound(double.NegativeInfinity), Is.EqualTo(double.NegativeInfinity));
        }

        [Test]
        public void NaNAndInfinityNeverBreakAConversion()
        {
            // JavaScript's encoder throws on a NaN; the phone sends 0 instead (and the infinities clamp).
            double nan = double.NaN, inf = double.PositiveInfinity;
            Assert.That(MatchQuant.Yaw16(nan), Is.EqualTo(0));
            Assert.That(MatchQuant.Yaw16(inf), Is.EqualTo(0));          // JavaScript: Infinity % 2 pi is NaN, & 0xffff 0
            Assert.That(MatchQuant.Dir8(-inf), Is.EqualTo(0));
            Assert.That(MatchQuant.Pitch16(nan), Is.EqualTo(0));
            Assert.That(MatchQuant.Pitch16(inf), Is.EqualTo(32767));
            Assert.That(MatchQuant.Pitch16(-inf), Is.EqualTo(-32767));
            Assert.That(MatchQuant.Pitch8(nan), Is.EqualTo(0));
            Assert.That(MatchQuant.Pos16(nan), Is.EqualTo(0));
            Assert.That(MatchQuant.Pos16(-inf), Is.EqualTo(-32768));
            Assert.That(MatchQuant.Vel16(inf), Is.EqualTo(32767));
            Assert.That(MatchQuant.Stick8(nan), Is.EqualTo(0));
            Assert.That(MatchQuant.Stick8(-inf), Is.EqualTo(-127));    // never -128, the invalid one
            Assert.That(MatchQuant.N16(nan), Is.EqualTo(0));
            Assert.That(MatchQuant.Ms16(nan), Is.EqualTo(0));
            Assert.That(MatchQuant.Ms16(-1), Is.EqualTo(0));
            Assert.That(MatchQuant.Hp10(inf), Is.EqualTo(65535));
            Assert.That(MatchQuant.ZoneR16(nan), Is.EqualTo(0));
        }

        // --- rates, limits, close codes ------------------------------------------------------------------------

        [Test]
        public void TheRatesFollowTheRoomsSize()
        {
            Assert.That(MatchProtocol.TickHz, Is.EqualTo(60));
            foreach (int players in new[] { 1, 2, 4, 8 })
            {
                Assert.That(MatchProtocol.SnapEvery(players), Is.EqualTo(2), "snap_every, " + S(players) + " players: 30 a second");
                Assert.That(MatchProtocol.InputBatch(players), Is.EqualTo(2), "input_batch, " + S(players) + " players: 30 INPUTs a second");
            }
            foreach (int players in new[] { 9, 50, 100 })
            {
                Assert.That(MatchProtocol.SnapEvery(players), Is.EqualTo(3), "snap_every, " + S(players) + " players: 20 a second");
                Assert.That(MatchProtocol.InputBatch(players), Is.EqualTo(4), "input_batch, " + S(players) + " players: 15 INPUTs a second");
            }
            // interp_ticks = 3 x snap_every (room.js INTERP_SNAPS, which its rewind counts on): 6 ticks (100 ms) up to 8
            // players, 9 (150 ms) above
            Assert.That(MatchProtocol.InterpSnaps, Is.EqualTo(3));
            Assert.That(MatchProtocol.InterpTicks(2), Is.EqualTo(6));
            Assert.That(MatchProtocol.InterpTicks(3), Is.EqualTo(9));
            // The room's WELCOME sample (a 1 v 1) gives those rates.
            byte[] welcome = Message("welcome").Bytes;
            Assert.That(welcome[8], Is.EqualTo(MatchProtocol.TickHz));
            Assert.That(welcome[9], Is.EqualTo(MatchProtocol.SnapEvery(welcome[11])));
            Assert.That(welcome[10], Is.EqualTo(MatchProtocol.InputBatch(welcome[11])));
        }

        [Test]
        public void TheLimitsAreTheDesigns()
        {
            Assert.That(MatchProtocol.HelloWithinMs, Is.EqualTo(5000));
            Assert.That(MatchProtocol.IdleMs, Is.EqualTo(10000));
            Assert.That(MatchProtocol.ReconnectMs, Is.EqualTo(30000));
            Assert.That(MatchProtocol.ResultCloseMs, Is.EqualTo(10000));
            Assert.That(MatchProtocol.TicketMaxLifeS, Is.EqualTo(120));
            Assert.That(MatchProtocol.MaxClientBytes, Is.EqualTo(96));
            Assert.That(MatchProtocol.MaxHelloBytes, Is.EqualTo(1030));
            Assert.That(MatchProtocol.MaxTicket, Is.EqualTo(1024));
            Assert.That(MatchProtocol.MaxName, Is.EqualTo(24));
            Assert.That(MatchProtocol.MaxInputTicks, Is.EqualTo(8));
            Assert.That(MatchProtocol.NoSeq, Is.EqualTo(0xFFFFFFFFu));
            // An honest phone never sends a message over the cap: the largest INPUT fits, and so does every
            // sample but HELLO; HELLO's own cap is its longest ticket.
            Assert.That(MatchProtocol.InputBytes(MatchProtocol.MaxInputTicks), Is.LessThanOrEqualTo(MatchProtocol.MaxClientBytes));
            foreach (MatchVector v in Messages)
                if (!v.FromRoom && v.Bytes[0] != ClientMsg.Hello) Assert.That(v.Bytes.Length, Is.LessThanOrEqualTo(MatchProtocol.MaxClientBytes), v.Name);
            foreach (MatchVector v in Bad)
                if (v.Name == "hello_ticket_1025") Assert.That(v.Bytes.Length, Is.EqualTo(MatchProtocol.MaxHelloBytes + 1));
            // The bucket holds an honest phone's 33 a second with room to spare.
            Assert.That(MatchProtocol.BucketPerSecond, Is.GreaterThan(MatchProtocol.TickHz / MatchProtocol.InputBatch(2) + 3));
            // Printable ASCII only in a ticket.
            for (int c = 0; c < 256; c++) Assert.That(MatchProtocol.IsTicketByte((byte)c), Is.EqualTo(c >= 0x20 && c <= 0x7e), "byte " + S(c));
        }

        [Test]
        public void AKickClosesWith4000PlusTheReason()
        {
            for (int r = 1; r <= 17; r++)
            {
                var reason = (MatchKick)r;
                Assert.That(MatchProtocol.IsKnownKick(reason), Is.True, reason.ToString());
                Assert.That(MatchProtocol.CloseCode(reason), Is.EqualTo(4000 + r));
                Assert.That(MatchProtocol.KickOfCloseCode(4000 + r), Is.EqualTo(reason));
            }
            Assert.That(MatchProtocol.CloseCode(MatchKick.Flood), Is.EqualTo(4011));
            Assert.That(MatchProtocol.CloseCode(MatchKick.Impossible), Is.EqualTo(4016));
            // A newer room's reason still reads as a kick; anything else is no kick.
            Assert.That(MatchProtocol.KickOfCloseCode(4018), Is.EqualTo((MatchKick)18));
            Assert.That(MatchProtocol.IsKnownKick((MatchKick)18), Is.False);
            Assert.That(MatchProtocol.KickOfCloseCode(4255), Is.EqualTo((MatchKick)255));
            foreach (int code in new[] { 1000, 1001, 1006, 1011, 3999, 4000, 4256, 4999, 0, -1 })
                Assert.That(MatchProtocol.KickOfCloseCode(code), Is.EqualTo(MatchKick.None), "close code " + S(code));
            Assert.That(MatchProtocol.IsKnownKick(MatchKick.None), Is.False);
            // ANTI-CHEAT b: only these four ban (after a valid HELLO); never a ticket refusal or anything else.
            var bans = new List<MatchKick>();
            for (int r = 0; r <= 255; r++)
                if (MatchProtocol.IsBanReason((MatchKick)r)) bans.Add((MatchKick)r);
            Assert.That(bans, Is.EqualTo(new[] { MatchKick.BadMessage, MatchKick.TooBig, MatchKick.Flood, MatchKick.Impossible }));
            // The KICK sample carries FLOOD.
            byte[] kick = Message("kick").Bytes;
            Assert.That((MatchKick)kick[1], Is.EqualTo(MatchKick.Flood));
        }
    }
}
