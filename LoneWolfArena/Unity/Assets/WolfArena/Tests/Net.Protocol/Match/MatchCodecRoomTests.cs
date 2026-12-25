// unet lane, tests only: Assets/WolfArena/Tests/Net.Protocol/Match/MatchCodecRoomTests.cs. MatchCodec's part 2, the
// room's messages (design/MATCH_SERVER.txt ROOM -> CLIENT and EVENTS: WELCOME, SNAPSHOT with YOUR STATE, the others,
// the frags and the events, ROSTER, PING, PONG, ROUND, KICK, ERROR, RESULT), against Goldens/Match/protocol_v1.json,
// which the room's own codec made (server/match/test/vectors.mjs on lane/matchsrv at c59ec9c): each of the room's
// messages decodes into one reused MatchRoomMessage to exactly its fields and encodes from them to the room's exact
// bytes; each refused one is refused for the reason the file names. Also codec.test.mjs's checks of the room's side
// (every message round trips; one byte short or one long; unknown types, other versions, an unknown event kind, bad
// strings; what the encoder refuses), every field at the offset the design's own tables give it, every list at its
// longest (255), the str8 text exactly as the room's TextDecoder and TextEncoder treat it, random messages of every
// type both ways, a fuzz (every cut, random and changed bytes: a refusal or the message, never an exception or a
// hang), and zero allocations per snapshot.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Threading;
using NUnit.Framework;
using WolfArena.Net.Protocol.Match;
using static WolfArena.Net.Protocol.Tests.Match.MatchVectors;

namespace WolfArena.Net.Protocol.Tests.Match
{
    [Category("Golden")]
    public class MatchCodecRoomTests
    {
        static string S(long v) => v.ToString(CultureInfo.InvariantCulture);

        static string Hex(byte[] b) => HexOf(b, b.Length);

        static IEnumerable<MatchVector> RoomMessages()
        {
            foreach (MatchVector v in Messages)
                if (v.FromRoom) yield return v;
        }

        static IEnumerable<MatchVector> RoomRefusals()
        {
            foreach (MatchVector v in Bad)
                if (v.FromRoom) yield return v;
        }

        static MatchDecodeError Decode(byte[] bytes, MatchRoomMessage into = null) =>
            MatchCodec.DecodeRoom(bytes, into ?? new MatchRoomMessage());

        static readonly byte[] RoomTypes = {
            RoomMsg.Welcome, RoomMsg.Snapshot, RoomMsg.Roster, RoomMsg.Ping, RoomMsg.Pong, RoomMsg.Round, RoomMsg.Kick, RoomMsg.Error, RoomMsg.Result,
            RoomMsg.Bay, RoomMsg.Things, RoomMsg.Shop };

        // --- the vectors' fields <-> MatchRoomMessage ----------------------------------------------------------

        /// The fields codec.js's layouts give each of the room's messages and their parts.
        static readonly Dictionary<byte, string[]> FieldNames = new Dictionary<byte, string[]> {
            [RoomMsg.Welcome] = new[] { "type", "proto", "numbers", "you", "team", "mode", "map", "tickHz", "snapEvery", "inputBatch", "maxPlayers",
                "tick", "nextSeq", "rounds", "ruleFlags", "hp", "speed", "jump", "gunMode", "gun" },
            [RoomMsg.Snapshot] = new[] { "type", "tick", "ackSeq", "queue", "phase", "me", "others", "frags", "events" },
            [RoomMsg.Roster] = new[] { "type", "players" },
            [RoomMsg.Ping] = new[] { "type", "time" },
            [RoomMsg.Pong] = new[] { "type", "time", "tick" },
            [RoomMsg.Round] = new[] { "type", "phase", "round", "phaseStart", "phaseEnd", "scores", "lastWinner", "flags", "gun", "picker", "pickMask",
                "zoneFromX", "zoneFromZ", "zoneToX", "zoneToZ", "zoneStartR", "stage2", "fightStart" },
            [RoomMsg.Kick] = new[] { "type", "reason" },
            [RoomMsg.Error] = new[] { "type", "code", "about" },
            [RoomMsg.Result] = new[] { "type", "winner", "reason", "tick", "players" },
            [RoomMsg.Bay] = new[] { "type", "alive", "place", "kills", "side", "vest", "helmet", "order", "places" },
            [RoomMsg.Things] = new[] { "type", "gone", "here" },
            [RoomMsg.Shop] = new[] { "type", "flags", "gotRound", "gotKills", "men" },
        };

        static readonly string[] MeNames = { "x", "y", "z", "vx", "vy", "vz", "fnx", "fny", "fnz", "stance", "flags", "stanceLock", "sinceShot", "hp",
            "knockHp", "hand", "gun", "gunMag", "gunReserve", "sideMag", "sideReserve", "cooldown", "reload", "bloom", "burst", "medkits", "walls", "frags",
            "heal", "throw", "revive", "recoilPitch", "recoilYaw", "zoneOut", "partner", "extra", "eye" };

        static readonly string[] OtherNames = { "slot", "x", "y", "z", "yaw", "pitch", "flags", "weapon", "hp" };
        static readonly string[] FragNames = { "id", "x", "y", "z" };
        static readonly string[] GoneNames = { "id" };
        static readonly string[] ThingNames = { "id", "kind", "gun", "count", "x", "y", "z" };
        static readonly string[] RosterNames = { "slot", "team", "flags", "name", "outfit" };
        static readonly string[] ShopNames = { "slot", "points", "gun", "gunOld", "gunPaid", "vest", "vestPaid", "flags" };
        static readonly string[] ResultNames = { "slot", "team", "kills", "deaths", "damage", "headshots", "flags" };

        static readonly Dictionary<byte, string[]> EventNames = new Dictionary<byte, string[]> {
            [1] = new[] { "kind", "shooter", "weapon", "x", "y", "z", "what" },
            [2] = new[] { "kind", "victim", "zone", "damage", "flags" },
            [3] = new[] { "kind", "cause", "dir", "damage", "zone", "from" },
            [4] = new[] { "kind", "victim", "by", "weapon", "flags" },
            [5] = new[] { "kind", "slot", "by" },
            [6] = new[] { "kind", "id", "thrower", "x", "y", "z", "vx", "vy", "vz" },
            [7] = new[] { "kind", "id", "x", "y", "z" },
            [8] = new[] { "kind", "id", "team", "x", "y", "z", "yaw", "hp" },
            [9] = new[] { "kind", "id", "hp" },
            [10] = new[] { "kind", "id" },
            [11] = new[] { "kind", "what", "x", "y", "z" },
        };

        static Dictionary<string, object> NewFields() => new Dictionary<string, object>(StringComparer.Ordinal);

        static byte U8(Dictionary<string, object> f, string name) => checked((byte)L(f[name]));
        static sbyte I8(Dictionary<string, object> f, string name) => checked((sbyte)L(f[name]));
        static ushort U16(Dictionary<string, object> f, string name) => checked((ushort)L(f[name]));
        static short I16(Dictionary<string, object> f, string name) => checked((short)L(f[name]));
        static uint U32(Dictionary<string, object> f, string name) => checked((uint)L(f[name]));

        /// An f32 field: the file holds it as the double of an exact single (codec.js: it went through Math.fround).
        static float F32(Dictionary<string, object> f, string name)
        {
            double d = D(f[name]);
            float v = (float)d;
            Assert.That((double)v, Is.EqualTo(d), name + ": an exact single");
            return v;
        }

        static MatchMe MeOf(Dictionary<string, object> f)
        {
            SameNames(f, MeNames, "me");
            return new MatchMe {
                X = F32(f, "x"), Y = F32(f, "y"), Z = F32(f, "z"), Vx = F32(f, "vx"), Vy = F32(f, "vy"), Vz = F32(f, "vz"),
                Fnx = I16(f, "fnx"), Fny = I16(f, "fny"), Fnz = I16(f, "fnz"), Stance = U8(f, "stance"), Flags = U8(f, "flags"),
                StanceLock = U16(f, "stanceLock"), SinceShot = U16(f, "sinceShot"), Hp = U16(f, "hp"), KnockHp = U16(f, "knockHp"),
                Hand = U8(f, "hand"), Gun = U8(f, "gun"), GunMag = U8(f, "gunMag"), GunReserve = U16(f, "gunReserve"), SideMag = U8(f, "sideMag"),
                SideReserve = U16(f, "sideReserve"), Cooldown = U16(f, "cooldown"), Reload = U16(f, "reload"), Bloom = U16(f, "bloom"),
                Burst = U8(f, "burst"), Medkits = U8(f, "medkits"), Walls = U8(f, "walls"), Frags = U8(f, "frags"), Heal = U16(f, "heal"),
                Throw = U16(f, "throw"), Revive = U16(f, "revive"), RecoilPitch = I16(f, "recoilPitch"), RecoilYaw = I16(f, "recoilYaw"),
                ZoneOut = U16(f, "zoneOut"), Partner = U8(f, "partner"), Extra = U8(f, "extra"), Eye = U16(f, "eye"),
            };
        }

        static Dictionary<string, object> MeFields(in MatchMe me) => new Dictionary<string, object>(StringComparer.Ordinal) {
            ["x"] = (double)me.X, ["y"] = (double)me.Y, ["z"] = (double)me.Z, ["vx"] = (double)me.Vx, ["vy"] = (double)me.Vy, ["vz"] = (double)me.Vz,
            ["fnx"] = (long)me.Fnx, ["fny"] = (long)me.Fny, ["fnz"] = (long)me.Fnz, ["stance"] = (long)me.Stance, ["flags"] = (long)me.Flags,
            ["stanceLock"] = (long)me.StanceLock, ["sinceShot"] = (long)me.SinceShot, ["hp"] = (long)me.Hp, ["knockHp"] = (long)me.KnockHp,
            ["hand"] = (long)me.Hand, ["gun"] = (long)me.Gun, ["gunMag"] = (long)me.GunMag, ["gunReserve"] = (long)me.GunReserve,
            ["sideMag"] = (long)me.SideMag, ["sideReserve"] = (long)me.SideReserve, ["cooldown"] = (long)me.Cooldown, ["reload"] = (long)me.Reload,
            ["bloom"] = (long)me.Bloom, ["burst"] = (long)me.Burst, ["medkits"] = (long)me.Medkits, ["walls"] = (long)me.Walls, ["frags"] = (long)me.Frags,
            ["heal"] = (long)me.Heal, ["throw"] = (long)me.Throw, ["revive"] = (long)me.Revive, ["recoilPitch"] = (long)me.RecoilPitch,
            ["recoilYaw"] = (long)me.RecoilYaw, ["zoneOut"] = (long)me.ZoneOut, ["partner"] = (long)me.Partner, ["extra"] = (long)me.Extra,
            ["eye"] = (long)me.Eye,
        };

        static MatchEvent EventOf(Dictionary<string, object> f, string what)
        {
            byte kind = U8(f, "kind");
            Assert.That(EventNames.ContainsKey(kind), Is.True, what + ": no event kind " + S(kind) + " in protocol v1");
            SameNames(f, EventNames[kind], what);
            var e = new MatchEvent { Kind = kind };
            foreach (string name in EventNames[kind])
            {
                switch (name)
                {
                    case "kind": break;
                    case "shooter": e.Shooter = U8(f, name); break;
                    case "weapon": e.Weapon = U8(f, name); break;
                    case "x": e.X = I16(f, name); break;
                    case "y": e.Y = I16(f, name); break;
                    case "z": e.Z = I16(f, name); break;
                    case "what": e.What = U8(f, name); break;
                    case "victim": e.Victim = U8(f, name); break;
                    case "zone": e.Zone = U8(f, name); break;
                    case "damage": e.Damage = U16(f, name); break;
                    case "flags": e.Flags = U8(f, name); break;
                    case "cause": e.Cause = U8(f, name); break;
                    case "dir": e.Dir = U8(f, name); break;
                    case "from": e.From = U8(f, name); break;
                    case "by": e.By = U8(f, name); break;
                    case "slot": e.Slot = U8(f, name); break;
                    case "id": e.Id = U8(f, name); break;
                    case "thrower": e.Thrower = U8(f, name); break;
                    case "vx": e.Vx = I16(f, name); break;
                    case "vy": e.Vy = I16(f, name); break;
                    case "vz": e.Vz = I16(f, name); break;
                    case "team": e.Team = U8(f, name); break;
                    case "yaw": e.Yaw = U16(f, name); break;
                    case "hp": e.Hp = U16(f, name); break;
                    default: Assert.Fail(what + ": no event field " + name); break;
                }
            }
            return e;
        }

        /// An event in the file's shape: the fields of its kind only (codec.js's object for it).
        static Dictionary<string, object> EventFields(in MatchEvent e)
        {
            var f = NewFields();
            f["kind"] = (long)e.Kind;
            if (!EventNames.TryGetValue(e.Kind, out string[] names)) return f;
            foreach (string name in names)
            {
                switch (name)
                {
                    case "shooter": f[name] = (long)e.Shooter; break;
                    case "weapon": f[name] = (long)e.Weapon; break;
                    case "x": f[name] = (long)e.X; break;
                    case "y": f[name] = (long)e.Y; break;
                    case "z": f[name] = (long)e.Z; break;
                    case "what": f[name] = (long)e.What; break;
                    case "victim": f[name] = (long)e.Victim; break;
                    case "zone": f[name] = (long)e.Zone; break;
                    case "damage": f[name] = (long)e.Damage; break;
                    case "flags": f[name] = (long)e.Flags; break;
                    case "cause": f[name] = (long)e.Cause; break;
                    case "dir": f[name] = (long)e.Dir; break;
                    case "from": f[name] = (long)e.From; break;
                    case "by": f[name] = (long)e.By; break;
                    case "slot": f[name] = (long)e.Slot; break;
                    case "id": f[name] = (long)e.Id; break;
                    case "thrower": f[name] = (long)e.Thrower; break;
                    case "vx": f[name] = (long)e.Vx; break;
                    case "vy": f[name] = (long)e.Vy; break;
                    case "vz": f[name] = (long)e.Vz; break;
                    case "team": f[name] = (long)e.Team; break;
                    case "yaw": f[name] = (long)e.Yaw; break;
                    case "hp": f[name] = (long)e.Hp; break;
                }
            }
            return f;
        }

        /// The message a vector's fields describe (the wire's integers under codec.js's names; a value outside its C#
        /// field's range throws instead of being cut).
        static MatchRoomMessage FromFields(Dictionary<string, object> f, string what)
        {
            var m = new MatchRoomMessage { Type = U8(f, "type") };
            Assert.That(FieldNames.ContainsKey(m.Type), Is.True, what + ": no room message of type " + S(m.Type));
            SameNames(f, FieldNames[m.Type], what);
            switch (m.Type)
            {
                case RoomMsg.Welcome:
                    m.Welcome = new MatchWelcome {
                        Proto = U8(f, "proto"), Numbers = U16(f, "numbers"), You = U8(f, "you"), Team = U8(f, "team"), Mode = U8(f, "mode"),
                        Map = U8(f, "map"), TickHz = U8(f, "tickHz"), SnapEvery = U8(f, "snapEvery"), InputBatch = U8(f, "inputBatch"),
                        MaxPlayers = U8(f, "maxPlayers"), Tick = U32(f, "tick"), NextSeq = U32(f, "nextSeq"), Rounds = U8(f, "rounds"),
                        RuleFlags = U8(f, "ruleFlags"), Hp = U16(f, "hp"), Speed = U8(f, "speed"), Jump = U8(f, "jump"), GunMode = U8(f, "gunMode"),
                        Gun = U8(f, "gun"),
                    };
                    break;
                case RoomMsg.Snapshot:
                {
                    MatchSnapshot s = m.Snapshot;
                    s.Tick = U32(f, "tick");
                    s.AckSeq = U32(f, "ackSeq");
                    s.Queue = U8(f, "queue");
                    s.Phase = U8(f, "phase");
                    s.Me = MeOf(Obj(f["me"]));
                    var others = Arr(f["others"]);
                    s.OtherCount = others.Count;
                    for (int i = 0; i < others.Count; i++)
                    {
                        var o = Obj(others[i]);
                        SameNames(o, OtherNames, what + " other " + S(i));
                        s.Others[i] = new MatchOther {
                            Slot = U8(o, "slot"), X = I16(o, "x"), Y = I16(o, "y"), Z = I16(o, "z"), Yaw = U16(o, "yaw"), Pitch = I8(o, "pitch"),
                            Flags = U16(o, "flags"), Weapon = U8(o, "weapon"), Hp = U8(o, "hp"),
                        };
                    }
                    var frags = Arr(f["frags"]);
                    s.FragCount = frags.Count;
                    for (int i = 0; i < frags.Count; i++)
                    {
                        var g = Obj(frags[i]);
                        SameNames(g, FragNames, what + " frag " + S(i));
                        s.Frags[i] = new MatchFrag { Id = U8(g, "id"), X = I16(g, "x"), Y = I16(g, "y"), Z = I16(g, "z") };
                    }
                    var events = Arr(f["events"]);
                    s.EventCount = events.Count;
                    for (int i = 0; i < events.Count; i++) s.Events[i] = EventOf(Obj(events[i]), what + " event " + S(i));
                    break;
                }
                case RoomMsg.Roster:
                {
                    var players = Arr(f["players"]);
                    m.Roster.Count = players.Count;
                    for (int i = 0; i < players.Count; i++)
                    {
                        var p = Obj(players[i]);
                        SameNames(p, RosterNames, what + " player " + S(i));
                        m.Roster.Players[i] = new MatchRosterPlayer {
                            Slot = U8(p, "slot"), Team = U8(p, "team"), Flags = U8(p, "flags"), Name = (string)p["name"], Outfit = (string)p["outfit"],
                        };
                    }
                    break;
                }
                case RoomMsg.Ping:
                    m.Time = U32(f, "time");
                    break;
                case RoomMsg.Pong:
                    m.Time = U32(f, "time");
                    m.Tick = U32(f, "tick");
                    break;
                case RoomMsg.Round:
                {
                    MatchRound r = m.Round;
                    r.Phase = U8(f, "phase");
                    r.Round = U8(f, "round");
                    r.PhaseStart = U32(f, "phaseStart");
                    r.PhaseEnd = U32(f, "phaseEnd");
                    var scores = Arr(f["scores"]);
                    r.Teams = scores.Count;
                    for (int i = 0; i < scores.Count; i++) r.Scores[i] = checked((byte)L(scores[i]));
                    r.LastWinner = U8(f, "lastWinner");
                    r.Flags = U8(f, "flags");
                    r.Gun = U8(f, "gun");
                    r.Picker = U8(f, "picker");
                    r.PickMask = U16(f, "pickMask");
                    r.ZoneFromX = I16(f, "zoneFromX");
                    r.ZoneFromZ = I16(f, "zoneFromZ");
                    r.ZoneToX = I16(f, "zoneToX");
                    r.ZoneToZ = I16(f, "zoneToZ");
                    r.ZoneStartR = U16(f, "zoneStartR");
                    r.Stage2 = U16(f, "stage2");
                    r.FightStart = U32(f, "fightStart");
                    break;
                }
                case RoomMsg.Bay:
                {
                    MatchBay b = m.Bay;
                    b.Alive = U8(f, "alive");
                    b.Place = U8(f, "place");
                    b.Kills = U8(f, "kills");
                    b.Side = U8(f, "side");
                    b.Vest = U8(f, "vest");
                    b.Helmet = U8(f, "helmet");
                    var order = Arr(f["order"]);
                    b.OrderCount = order.Count;
                    for (int i = 0; i < order.Count; i++) b.Order[i] = checked((byte)L(order[i]));
                    var places = Arr(f["places"]);
                    b.PlaceCount = places.Count;
                    for (int i = 0; i < places.Count; i++) b.Places[i] = checked((byte)L(places[i]));
                    break;
                }
                case RoomMsg.Things:
                {
                    var gone = Arr(f["gone"]);
                    m.Things.GoneCount = gone.Count;
                    for (int i = 0; i < gone.Count; i++)
                    {
                        SameNames(Obj(gone[i]), GoneNames, what + " gone " + S(i));
                        m.Things.Gone[i] = U16(Obj(gone[i]), "id");
                    }
                    var here = Arr(f["here"]);
                    m.Things.HereCount = here.Count;
                    for (int i = 0; i < here.Count; i++)
                    {
                        var t = Obj(here[i]);
                        SameNames(t, ThingNames, what + " here " + S(i));
                        m.Things.Here[i] = new MatchThing {
                            Id = U16(t, "id"), Kind = U8(t, "kind"), Gun = U8(t, "gun"), Count = U8(t, "count"), X = I16(t, "x"), Y = I16(t, "y"), Z = I16(t, "z"),
                        };
                    }
                    break;
                }
                case RoomMsg.Kick:
                    m.Reason = U8(f, "reason");
                    break;
                case RoomMsg.Error:
                    m.Code = U8(f, "code");
                    m.About = U8(f, "about");
                    break;
                case RoomMsg.Shop:
                {
                    MatchShop d = m.Shop;
                    d.Flags = U8(f, "flags");
                    d.GotRound = U16(f, "gotRound");
                    d.GotKills = U16(f, "gotKills");
                    var men = Arr(f["men"]);
                    d.Count = men.Count;
                    for (int i = 0; i < men.Count; i++)
                    {
                        var p = Obj(men[i]);
                        SameNames(p, ShopNames, what + " man " + S(i));
                        d.Men[i] = new MatchShopMan {
                            Slot = U8(p, "slot"), Points = U16(p, "points"), Gun = U8(p, "gun"), GunOld = U8(p, "gunOld"), GunPaid = U16(p, "gunPaid"),
                            Vest = U8(p, "vest"), VestPaid = U16(p, "vestPaid"), Flags = U8(p, "flags"),
                        };
                    }
                    break;
                }
                case RoomMsg.Result:
                {
                    MatchResult r = m.Result;
                    r.Winner = U8(f, "winner");
                    r.Reason = U8(f, "reason");
                    r.Tick = U32(f, "tick");
                    var players = Arr(f["players"]);
                    r.Count = players.Count;
                    for (int i = 0; i < players.Count; i++)
                    {
                        var p = Obj(players[i]);
                        SameNames(p, ResultNames, what + " player " + S(i));
                        r.Players[i] = new MatchResultPlayer {
                            Slot = U8(p, "slot"), Team = U8(p, "team"), Kills = U8(p, "kills"), Deaths = U8(p, "deaths"), Damage = U16(p, "damage"),
                            Headshots = U8(p, "headshots"), Flags = U8(p, "flags"),
                        };
                    }
                    break;
                }
            }
            return m;
        }

        /// A decoded message in the file's shape (codec.js decodeServer's object).
        static Dictionary<string, object> FieldsOf(MatchRoomMessage m)
        {
            var f = NewFields();
            f["type"] = (long)m.Type;
            switch (m.Type)
            {
                case RoomMsg.Welcome:
                {
                    MatchWelcome w = m.Welcome;
                    f["proto"] = (long)w.Proto;
                    f["numbers"] = (long)w.Numbers;
                    f["you"] = (long)w.You;
                    f["team"] = (long)w.Team;
                    f["mode"] = (long)w.Mode;
                    f["map"] = (long)w.Map;
                    f["tickHz"] = (long)w.TickHz;
                    f["snapEvery"] = (long)w.SnapEvery;
                    f["inputBatch"] = (long)w.InputBatch;
                    f["maxPlayers"] = (long)w.MaxPlayers;
                    f["tick"] = (long)w.Tick;
                    f["nextSeq"] = (long)w.NextSeq;
                    f["rounds"] = (long)w.Rounds;
                    f["ruleFlags"] = (long)w.RuleFlags;
                    f["hp"] = (long)w.Hp;
                    f["speed"] = (long)w.Speed;
                    f["jump"] = (long)w.Jump;
                    f["gunMode"] = (long)w.GunMode;
                    f["gun"] = (long)w.Gun;
                    break;
                }
                case RoomMsg.Snapshot:
                {
                    MatchSnapshot s = m.Snapshot;
                    f["tick"] = (long)s.Tick;
                    f["ackSeq"] = (long)s.AckSeq;
                    f["queue"] = (long)s.Queue;
                    f["phase"] = (long)s.Phase;
                    f["me"] = MeFields(s.Me);
                    var others = new List<object>();
                    for (int i = 0; i < s.OtherCount; i++)
                    {
                        MatchOther o = s.Others[i];
                        var of = NewFields();
                        of["slot"] = (long)o.Slot;
                        of["x"] = (long)o.X;
                        of["y"] = (long)o.Y;
                        of["z"] = (long)o.Z;
                        of["yaw"] = (long)o.Yaw;
                        of["pitch"] = (long)o.Pitch;
                        of["flags"] = (long)o.Flags;
                        of["weapon"] = (long)o.Weapon;
                        of["hp"] = (long)o.Hp;
                        others.Add(of);
                    }
                    f["others"] = others;
                    var frags = new List<object>();
                    for (int i = 0; i < s.FragCount; i++)
                    {
                        MatchFrag g = s.Frags[i];
                        var gf = NewFields();
                        gf["id"] = (long)g.Id;
                        gf["x"] = (long)g.X;
                        gf["y"] = (long)g.Y;
                        gf["z"] = (long)g.Z;
                        frags.Add(gf);
                    }
                    f["frags"] = frags;
                    var events = new List<object>();
                    for (int i = 0; i < s.EventCount; i++) events.Add(EventFields(s.Events[i]));
                    f["events"] = events;
                    break;
                }
                case RoomMsg.Roster:
                {
                    var players = new List<object>();
                    for (int i = 0; i < m.Roster.Count; i++)
                    {
                        MatchRosterPlayer p = m.Roster.Players[i];
                        var pf = NewFields();
                        pf["slot"] = (long)p.Slot;
                        pf["team"] = (long)p.Team;
                        pf["flags"] = (long)p.Flags;
                        pf["name"] = p.Name;
                        pf["outfit"] = p.Outfit;
                        players.Add(pf);
                    }
                    f["players"] = players;
                    break;
                }
                case RoomMsg.Ping:
                    f["time"] = (long)m.Time;
                    break;
                case RoomMsg.Pong:
                    f["time"] = (long)m.Time;
                    f["tick"] = (long)m.Tick;
                    break;
                case RoomMsg.Round:
                {
                    MatchRound r = m.Round;
                    f["phase"] = (long)r.Phase;
                    f["round"] = (long)r.Round;
                    f["phaseStart"] = (long)r.PhaseStart;
                    f["phaseEnd"] = (long)r.PhaseEnd;
                    var scores = new List<object>();
                    for (int i = 0; i < r.Teams; i++) scores.Add((long)r.Scores[i]);
                    f["scores"] = scores;
                    f["lastWinner"] = (long)r.LastWinner;
                    f["flags"] = (long)r.Flags;
                    f["gun"] = (long)r.Gun;
                    f["picker"] = (long)r.Picker;
                    f["pickMask"] = (long)r.PickMask;
                    f["zoneFromX"] = (long)r.ZoneFromX;
                    f["zoneFromZ"] = (long)r.ZoneFromZ;
                    f["zoneToX"] = (long)r.ZoneToX;
                    f["zoneToZ"] = (long)r.ZoneToZ;
                    f["zoneStartR"] = (long)r.ZoneStartR;
                    f["stage2"] = (long)r.Stage2;
                    f["fightStart"] = (long)r.FightStart;
                    break;
                }
                case RoomMsg.Bay:
                {
                    MatchBay b = m.Bay;
                    f["alive"] = (long)b.Alive;
                    f["place"] = (long)b.Place;
                    f["kills"] = (long)b.Kills;
                    f["side"] = (long)b.Side;
                    f["vest"] = (long)b.Vest;
                    f["helmet"] = (long)b.Helmet;
                    var order = new List<object>();
                    for (int i = 0; i < b.OrderCount; i++) order.Add((long)b.Order[i]);
                    f["order"] = order;
                    var places = new List<object>();
                    for (int i = 0; i < b.PlaceCount; i++) places.Add((long)b.Places[i]);
                    f["places"] = places;
                    break;
                }
                case RoomMsg.Things:
                {
                    var gone = new List<object>();
                    for (int i = 0; i < m.Things.GoneCount; i++)
                    {
                        var gf = NewFields();
                        gf["id"] = (long)m.Things.Gone[i];
                        gone.Add(gf);
                    }
                    f["gone"] = gone;
                    var here = new List<object>();
                    for (int i = 0; i < m.Things.HereCount; i++)
                    {
                        MatchThing t = m.Things.Here[i];
                        var tf = NewFields();
                        tf["id"] = (long)t.Id;
                        tf["kind"] = (long)t.Kind;
                        tf["gun"] = (long)t.Gun;
                        tf["count"] = (long)t.Count;
                        tf["x"] = (long)t.X;
                        tf["y"] = (long)t.Y;
                        tf["z"] = (long)t.Z;
                        here.Add(tf);
                    }
                    f["here"] = here;
                    break;
                }
                case RoomMsg.Kick:
                    f["reason"] = (long)m.Reason;
                    break;
                case RoomMsg.Error:
                    f["code"] = (long)m.Code;
                    f["about"] = (long)m.About;
                    break;
                case RoomMsg.Shop:
                {
                    MatchShop d = m.Shop;
                    f["flags"] = (long)d.Flags;
                    f["gotRound"] = (long)d.GotRound;
                    f["gotKills"] = (long)d.GotKills;
                    var men = new List<object>();
                    for (int i = 0; i < d.Count; i++)
                    {
                        MatchShopMan p = d.Men[i];
                        var pf = NewFields();
                        pf["slot"] = (long)p.Slot;
                        pf["points"] = (long)p.Points;
                        pf["gun"] = (long)p.Gun;
                        pf["gunOld"] = (long)p.GunOld;
                        pf["gunPaid"] = (long)p.GunPaid;
                        pf["vest"] = (long)p.Vest;
                        pf["vestPaid"] = (long)p.VestPaid;
                        pf["flags"] = (long)p.Flags;
                        men.Add(pf);
                    }
                    f["men"] = men;
                    break;
                }
                case RoomMsg.Result:
                {
                    MatchResult r = m.Result;
                    f["winner"] = (long)r.Winner;
                    f["reason"] = (long)r.Reason;
                    f["tick"] = (long)r.Tick;
                    var players = new List<object>();
                    for (int i = 0; i < r.Count; i++)
                    {
                        MatchResultPlayer p = r.Players[i];
                        var pf = NewFields();
                        pf["slot"] = (long)p.Slot;
                        pf["team"] = (long)p.Team;
                        pf["kills"] = (long)p.Kills;
                        pf["deaths"] = (long)p.Deaths;
                        pf["damage"] = (long)p.Damage;
                        pf["headshots"] = (long)p.Headshots;
                        pf["flags"] = (long)p.Flags;
                        players.Add(pf);
                    }
                    f["players"] = players;
                    break;
                }
            }
            return f;
        }

        static List<string> DiffsOf(Dictionary<string, object> want, MatchRoomMessage m)
        {
            var diffs = new List<string>();
            Differences(want, FieldsOf(m), "", diffs);
            return diffs;
        }

        /// Nothing of a message is left to read: no type, every list empty.
        static bool Cleared(MatchRoomMessage m) =>
            m.Type == 0 && m.Snapshot.OtherCount == 0 && m.Snapshot.FragCount == 0 && m.Snapshot.EventCount == 0 && m.Roster.Count == 0
            && m.Round.Teams == 0 && m.Result.Count == 0 && m.Shop.Count == 0;

        // --- the vectors ---------------------------------------------------------------------------------------

        [Test]
        public void EveryRoomMessageDecodesToExactlyItsFields()
        {
            var m = new MatchRoomMessage();   // one object for every decode, as the session keeps it
            int n = 0;
            var types = new HashSet<byte>();
            var kinds = new HashSet<byte>();
            foreach (MatchVector v in RoomMessages())
            {
                Assert.That(MatchCodec.DecodeRoom(v.Bytes, m), Is.EqualTo(MatchDecodeError.None), v.Name);
                Assert.That(DiffsOf(v.Fields, m), Is.Empty, v.Name);
                // A message inside a larger buffer (a slice of a socket's frame buffer) decodes the same.
                var framed = new byte[v.Bytes.Length + 9];
                for (int i = 0; i < framed.Length; i++) framed[i] = 0xEE;
                Array.Copy(v.Bytes, 0, framed, 4, v.Bytes.Length);
                Assert.That(MatchCodec.DecodeRoom(new ReadOnlySpan<byte>(framed, 4, v.Bytes.Length), m), Is.EqualTo(MatchDecodeError.None), v.Name + " in a slice");
                Assert.That(DiffsOf(v.Fields, m), Is.Empty, v.Name + " in a slice");
                // codec.test.mjs "every message type both ways round trips through its bytes".
                Assert.That(Hex(MatchCodec.EncodeRoom(m)), Is.EqualTo(Hex(v.Bytes)), v.Name + " encoded again");
                types.Add(m.Type);
                if (m.Type == RoomMsg.Snapshot)
                    for (int i = 0; i < m.Snapshot.EventCount; i++) kinds.Add(m.Snapshot.Events[i].Kind);
                n++;
            }
            // The file's fourteen messages of the room's (two SNAPSHOTs, two BAYs), every type the room sends, every event kind.
            Assert.That(n, Is.EqualTo(14));
            foreach (byte t in RoomTypes) Assert.That(types.Contains(t), Is.True, "no vector of type " + S(t));
            for (byte k = 1; k <= 11; k++) Assert.That(kinds.Contains(k), Is.True, "no vector of event kind " + S(k));
            Assert.Catch<ArgumentNullException>(() => MatchCodec.DecodeRoom(Message("kick").Bytes, null));
        }

        [Test]
        public void EveryRoomMessageEncodesToTheRoomsBytes()
        {
            int n = 0;
            foreach (MatchVector v in RoomMessages())
            {
                MatchRoomMessage m = FromFields(v.Fields, v.Name);
                byte[] bytes = MatchCodec.EncodeRoom(m);
                Assert.That(Hex(bytes), Is.EqualTo(Hex(v.Bytes)), v.Name);
                Assert.That(MatchCodec.RoomBytes(m), Is.EqualTo(v.Bytes.Length), v.Name);
                // Into a larger buffer: exactly its bytes, nothing after them touched.
                var big = new byte[v.Bytes.Length + 16];
                for (int i = 0; i < big.Length; i++) big[i] = 0xA5;
                int written = MatchCodec.EncodeRoom(m, big);
                Assert.That(written, Is.EqualTo(v.Bytes.Length), v.Name);
                Assert.That(HexOf(big, written), Is.EqualTo(Hex(v.Bytes)), v.Name);
                for (int i = written; i < big.Length; i++) Assert.That(big[i], Is.EqualTo(0xA5), v.Name + ": byte " + S(i) + " past the message");
                // A buffer one byte short is refused before anything is written.
                var small = new byte[v.Bytes.Length - 1];
                for (int i = 0; i < small.Length; i++) small[i] = 0xA5;
                Assert.Catch<ArgumentException>(() => MatchCodec.EncodeRoom(m, small), v.Name);
                foreach (byte b in small) Assert.That(b, Is.EqualTo(0xA5), v.Name + ": nothing written into a buffer too small");
                n++;
            }
            Assert.That(n, Is.EqualTo(14));
        }

        [Test]
        public void EveryRefusedRoomMessageIsRefusedForItsReason()
        {
            var m = new MatchRoomMessage();
            var wrong = new List<string>();
            var reasons = new HashSet<MatchDecodeError>();
            int n = 0;
            foreach (MatchVector v in RoomRefusals())
            {
                MatchDecodeError want = Refusal(v.Error);
                reasons.Add(want);
                // A good message first (the fullest snapshot): a refusal leaves nothing of it, nor of itself.
                Assert.That(MatchCodec.DecodeRoom(Message("snapshot").Bytes, m), Is.EqualTo(MatchDecodeError.None));
                MatchDecodeError got = MatchCodec.DecodeRoom(v.Bytes, m);
                if (got != want) wrong.Add(v + ": the room says " + v.Error + ", MatchCodec " + got.ToString());
                Assert.That(Cleared(m), Is.True, v.Name + ": cleared");
                n++;
            }
            Assert.That(wrong, Is.Empty);
            // The file's 33: each of the 14 one byte short and one long, and 5 more; every reason at least once.
            Assert.That(n, Is.EqualTo(33));
            Assert.That(reasons.Count, Is.EqualTo(3));
        }

        [Test]
        public void EveryVectorCutAtEveryLengthOrWithAnyExtraByteIsMalformed()
        {
            // codec.test.mjs "a message one byte short or one byte long is malformed", at every length.
            var m = new MatchRoomMessage();
            foreach (MatchVector v in RoomMessages())
            {
                byte[] b = v.Bytes;
                // The whole message decodes: each refusal below is its cut's or its extra bytes'.
                Assert.That(MatchCodec.DecodeRoom(b, m), Is.EqualTo(MatchDecodeError.None), v.Name);
                for (int len = 0; len < b.Length; len++)
                {
                    Assert.That(MatchCodec.DecodeRoom(new ReadOnlySpan<byte>(b, 0, len), m), Is.EqualTo(MatchDecodeError.Malformed), v.Name + " cut to " + S(len));
                    Assert.That(Cleared(m), Is.True, v.Name + " cut to " + S(len));
                }
                foreach (int extra in new[] { 1, 2, 7, 72, 300 })
                {
                    foreach (byte fill in new byte[] { 0x00, 0x01, 0x41, 0x7f, 0x80, 0x82, 0xff })
                    {
                        var longer = new byte[b.Length + extra];
                        Array.Copy(b, longer, b.Length);
                        for (int i = b.Length; i < longer.Length; i++) longer[i] = fill;
                        Assert.That(MatchCodec.DecodeRoom(longer, m), Is.EqualTo(MatchDecodeError.Malformed), v.Name + " + " + S(extra) + " x " + S(fill));
                    }
                }
            }
        }

        [Test]
        public void UnknownTypesOtherVersionsUnknownEventsAndBadStringsAreRefused()
        {
            // codec.test.mjs "unknown types, other versions, bad counts and bad strings are refused", the room's side.
            Assert.That(Decode(new byte[0]), Is.EqualTo(MatchDecodeError.Malformed));
            Assert.That(Decode(new byte[] { ClientMsg.Input }), Is.EqualTo(MatchDecodeError.UnknownType));
            Assert.That(Decode(new byte[] { 0x9f, 0 }), Is.EqualTo(MatchDecodeError.UnknownType));
            // Every byte that is no type of the room's, alone or before a KICK's or a PING's tail.
            for (int t = 0; t < 256; t++)
            {
                if (MatchProtocol.IsRoomType((byte)t)) continue;
                Assert.That(Decode(new[] { (byte)t }), Is.EqualTo(MatchDecodeError.UnknownType), "type " + S(t));
                Assert.That(Decode(new[] { (byte)t, (byte)11 }), Is.EqualTo(MatchDecodeError.UnknownType), "type " + S(t));
                Assert.That(Decode(new[] { (byte)t, (byte)1, (byte)2, (byte)3, (byte)4 }), Is.EqualTo(MatchDecodeError.UnknownType), "type " + S(t));
            }
            // Another version of WELCOME is told apart from a broken one, whatever follows (codec.js: byte 1 of a
            // WELCOME is the version in every version); one with no version byte at all is malformed.
            byte[] welcome = Message("welcome").Bytes;
            foreach (byte version in new byte[] { 0, 2, 255 })
            {
                var other = (byte[])welcome.Clone();
                other[1] = version;
                Assert.That(Decode(other), Is.EqualTo(MatchDecodeError.BadVersion), "proto " + S(version));
                Assert.That(Decode(new byte[] { RoomMsg.Welcome, version }), Is.EqualTo(MatchDecodeError.BadVersion), "proto " + S(version) + " alone");
                var longer = new byte[welcome.Length + 5];
                Array.Copy(other, longer, other.Length);
                Assert.That(Decode(longer), Is.EqualTo(MatchDecodeError.BadVersion), "proto " + S(version) + " and too long");
            }
            Assert.That(Decode(new byte[] { RoomMsg.Welcome }), Is.EqualTo(MatchDecodeError.Malformed));
            Assert.That(Decode(new byte[] { RoomMsg.Welcome, MatchProtocol.Proto }), Is.EqualTo(MatchDecodeError.Malformed));
            // Only WELCOME carries the version: another message's byte 1 is its own field.
            var m = new MatchRoomMessage();
            Assert.That(MatchCodec.DecodeRoom(new byte[] { RoomMsg.Kick, 2 }, m), Is.EqualTo(MatchDecodeError.None));
            Assert.That(m.Reason, Is.EqualTo(2));
            // The numbers are the session's to judge, not the codec's.
            var numbers = (byte[])welcome.Clone();
            numbers[2] = 9;
            Assert.That(MatchCodec.DecodeRoom(numbers, m), Is.EqualTo(MatchDecodeError.None));
            Assert.That(m.Welcome.Numbers, Is.EqualTo(9));
            // An event kind v1 does not have is malformed (codec.js: "event kind 99"), whatever follows it.
            var snap = new List<byte> { RoomMsg.Snapshot };
            snap.AddRange(new byte[10 + 72]);
            snap.AddRange(new byte[] { 0, 0, 1, 99 });
            Assert.That(Decode(snap.ToArray()), Is.EqualTo(MatchDecodeError.Malformed), "event 99");
            for (int k = 0; k < 256; k++)
            {
                byte[] e = Message("snapshot_empty").Bytes.Clone() as byte[];
                var withEvent = new byte[e.Length + 1 + 14];
                Array.Copy(e, withEvent, e.Length);
                withEvent[e.Length - 1] = 1;                // one event
                withEvent[e.Length] = (byte)k;              // its kind, then 14 bytes (FRAG's, the longest)
                int size = MatchProtocol.EventBytes((byte)k);
                MatchDecodeError want = size < 0 ? MatchDecodeError.Malformed : MatchDecodeError.None;
                Assert.That(Decode(new ReadOnlySpan<byte>(withEvent, 0, e.Length + 1 + Math.Max(size, 0)).ToArray()), Is.EqualTo(want), "event kind " + S(k));
                if (size >= 0 && size < 14)
                    Assert.That(Decode(withEvent), Is.EqualTo(MatchDecodeError.Malformed), "event kind " + S(k) + " with bytes left over");
            }
            // ROSTER: a name or an outfit over 24 bytes is malformed even when the bytes are there; one that is not
            // UTF-8 is malformed (codec.js: TextDecoder with fatal).
            Assert.That(Decode(new byte[] { RoomMsg.Roster, 1, 0, 0, 0, 1, 0x41, 0 }), Is.EqualTo(MatchDecodeError.None));
            Assert.That(Decode(new byte[] { RoomMsg.Roster, 1, 0, 0, 0, 1, 0xff, 0 }), Is.EqualTo(MatchDecodeError.Malformed));
            Assert.That(Decode(new byte[] { RoomMsg.Roster, 1, 0, 0, 0, 0, 1, 0xc3 }), Is.EqualTo(MatchDecodeError.Malformed), "an outfit cut in a character");
            foreach (int length in new[] { 24, 25, 255 })
            {
                foreach (bool outfit in new[] { false, true })
                {
                    var b = new List<byte> { RoomMsg.Roster, 1, 3, 1, 1 };
                    if (outfit) b.Add(0);
                    b.Add((byte)length);
                    for (int i = 0; i < length; i++) b.Add(0x41);
                    if (!outfit) b.Add(0);
                    Assert.That(Decode(b.ToArray()), Is.EqualTo(length <= MatchProtocol.MaxName ? MatchDecodeError.None : MatchDecodeError.Malformed),
                        (outfit ? "an outfit" : "a name") + " of " + S(length) + " bytes");
                }
            }
            // A count larger than what follows: malformed, for every list.
            Assert.That(Decode(new byte[] { RoomMsg.Roster, 2, 0, 0, 0, 0, 0 }), Is.EqualTo(MatchDecodeError.Malformed));
            Assert.That(Decode(new byte[] { RoomMsg.Result, 1, 0, 0, 0, 0, 0, 1 }), Is.EqualTo(MatchDecodeError.Malformed));
            byte[] round = Message("round").Bytes;
            var moreTeams = (byte[])round.Clone();
            moreTeams[11] = 3;
            Assert.That(Decode(moreTeams), Is.EqualTo(MatchDecodeError.Malformed));
            moreTeams[11] = 1;
            Assert.That(Decode(moreTeams), Is.EqualTo(MatchDecodeError.Malformed), "fewer teams than the bytes");
        }

        [Test]
        public void TheEncoderRefusesWhatTheRoomsEncoderRefuses()
        {
            // codec.js encodeServer throws a TypeError for an unknown type, a list longer than 255, an unknown event
            // kind, a text over its bytes and an f32 that is not finite (Number.isFinite); a C# field cannot hold an
            // integer out of its kind's range (codec.js's `encodeServer({ type: S.KICK, reason: -1 })`). Nothing is
            // written when a message is refused.
            Assert.Catch<ArgumentNullException>(() => MatchCodec.EncodeRoom(null));
            Assert.Catch<ArgumentNullException>(() => MatchCodec.RoomBytes(null));
            foreach (byte type in new byte[] { 0, ClientMsg.Hello, ClientMsg.Input, 0x80, 0x8d, 0xff })
                Assert.Catch<ArgumentException>(() => MatchCodec.EncodeRoom(new MatchRoomMessage { Type = type }), "type " + S(type));
            var tooMany = new MatchRoomMessage { Type = RoomMsg.Bay };
            tooMany.Bay.OrderCount = MatchProtocol.BayFields + 1;           // (the water can take nine places)
            Assert.Catch<ArgumentException>(() => MatchCodec.EncodeRoom(tooMany), "BAY: ten places in the order");
            MatchRoomMessage Good(string name)
            {
                var g = new MatchRoomMessage();
                Assert.That(MatchCodec.DecodeRoom(Message(name).Bytes, g), Is.EqualTo(MatchDecodeError.None));
                return g;
            }
            void Refused(MatchRoomMessage bad, string what)
            {
                Assert.Catch<ArgumentException>(() => MatchCodec.RoomBytes(bad), what);
                var dst = new byte[16384];
                for (int i = 0; i < dst.Length; i++) dst[i] = 0x5A;
                Assert.Catch<ArgumentException>(() => MatchCodec.EncodeRoom(bad, dst), what);
                int written = Array.FindIndex(dst, b => b != 0x5A);
                Assert.That(written, Is.EqualTo(-1), what + ": nothing written (the first byte changed)");
            }
            foreach (int count in new[] { -1, MatchProtocol.MaxItems + 1 })
            {
                var s = Good("snapshot");
                s.Snapshot.OtherCount = count;
                Refused(s, "others " + S(count));
                s = Good("snapshot");
                s.Snapshot.FragCount = count;
                Refused(s, "frags " + S(count));
                s = Good("snapshot");
                s.Snapshot.EventCount = count;
                Refused(s, "events " + S(count));
                var r = Good("roster");
                r.Roster.Count = count;
                Refused(r, "players " + S(count));
                var round = Good("round");
                round.Round.Teams = count;
                Refused(round, "teams " + S(count));
                var result = Good("result");
                result.Result.Count = count;
                Refused(result, "result players " + S(count));
            }
            foreach (byte kind in new byte[] { 0, 12, 99, 255 })
            {
                var s = Good("snapshot");
                s.Snapshot.Events[3].Kind = kind;
                Refused(s, "event kind " + S(kind));
            }
            var notFinite = new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity, BitConverter.Int32BitsToSingle(0x7f800001) };
            for (int field = 0; field < 6; field++)
            {
                foreach (float x in notFinite)
                {
                    var s = Good("snapshot_empty");
                    switch (field)
                    {
                        case 0: s.Snapshot.Me.X = x; break;
                        case 1: s.Snapshot.Me.Y = x; break;
                        case 2: s.Snapshot.Me.Z = x; break;
                        case 3: s.Snapshot.Me.Vx = x; break;
                        case 4: s.Snapshot.Me.Vy = x; break;
                        default: s.Snapshot.Me.Vz = x; break;
                    }
                    Refused(s, "f32 field " + S(field));
                }
            }
            // The edges that are finite go through: the largest single, the smallest, and -0 as itself.
            var edges = Good("snapshot_empty");
            edges.Snapshot.Me.X = float.MaxValue;
            edges.Snapshot.Me.Y = -float.MaxValue;
            edges.Snapshot.Me.Z = float.Epsilon;
            edges.Snapshot.Me.Vx = -0f;
            byte[] eb = MatchCodec.EncodeRoom(edges);
            var back = new MatchRoomMessage();
            Assert.That(MatchCodec.DecodeRoom(eb, back), Is.EqualTo(MatchDecodeError.None));
            Assert.That(BitConverter.SingleToInt32Bits(back.Snapshot.Me.X), Is.EqualTo(BitConverter.SingleToInt32Bits(float.MaxValue)));
            Assert.That(BitConverter.SingleToInt32Bits(back.Snapshot.Me.Y), Is.EqualTo(BitConverter.SingleToInt32Bits(-float.MaxValue)));
            Assert.That(BitConverter.SingleToInt32Bits(back.Snapshot.Me.Z), Is.EqualTo(1));
            Assert.That(BitConverter.SingleToInt32Bits(back.Snapshot.Me.Vx), Is.EqualTo(unchecked((int)0x80000000)));
            // A text: null, or more than 24 bytes of UTF-8 (TextEncoder's: a lone surrogate counts as U+FFFD's 3).
            foreach (string text in new[] { null, new string('A', 25), new string('€', 9), "ABCDEFGHIJKLMNOPQRSTUVWé", "ABCDEFGHIJKLMNOPQRSTUV" + new string('\ud800', 1) })
            {
                foreach (bool outfit in new[] { false, true })
                {
                    var r = Good("roster");
                    if (outfit) r.Roster.Players[1].Outfit = text;
                    else r.Roster.Players[1].Name = text;
                    Refused(r, (outfit ? "outfit " : "name ") + (text == null ? "null" : S(text.Length) + " characters"));
                }
            }
            // 24 bytes exactly: 24 ASCII, 8 x 3 bytes, 6 x 4 bytes (a surrogate pair each), 12 x 2.
            foreach (string text in new[] { new string('A', 24), new string('€', 8), string.Concat(new[] { "😀", "😀", "😀", "😀", "😀", "😀" }), new string('é', 12), "" })
            {
                var r = Good("roster");
                r.Roster.Players[0].Name = text;
                r.Roster.Players[1].Outfit = text;
                byte[] bytes = MatchCodec.EncodeRoom(r);
                Assert.That(MatchCodec.DecodeRoom(bytes, back), Is.EqualTo(MatchDecodeError.None), S(text.Length) + " characters");
                Assert.That(back.Roster.Players[0].Name, Is.EqualTo(text));
                Assert.That(back.Roster.Players[1].Outfit, Is.EqualTo(text));
            }
        }

        // --- the design's tables -------------------------------------------------------------------------------

        /// The design's byte tables (design/MATCH_SERVER.txt ROOM -> CLIENT and EVENTS), written out here from its text
        /// and not from the codec: each field's name (codec.js's), its kind and its offset.
        static readonly (string name, string kind, int at)[] WelcomeLayout = {
            ("proto", "u8", 1), ("numbers", "u16", 2), ("you", "u8", 4), ("team", "u8", 5), ("mode", "u8", 6), ("map", "u8", 7),
            ("tickHz", "u8", 8), ("snapEvery", "u8", 9), ("inputBatch", "u8", 10), ("maxPlayers", "u8", 11), ("tick", "u32", 12),
            ("nextSeq", "u32", 16), ("rounds", "u8", 20), ("ruleFlags", "u8", 21), ("hp", "u16", 22), ("speed", "u8", 24),
            ("jump", "u8", 25), ("gunMode", "u8", 26), ("gun", "u8", 27) };

        static readonly (string name, string kind, int at)[] SnapshotLayout = {
            ("tick", "u32", 1), ("ackSeq", "u32", 5), ("queue", "u8", 9), ("phase", "u8", 10) };

        /// YOUR STATE, from its byte 0 (the snapshot's byte 11).
        static readonly (string name, string kind, int at)[] MeLayout = {
            ("x", "f32", 0), ("y", "f32", 4), ("z", "f32", 8), ("vx", "f32", 12), ("vy", "f32", 16), ("vz", "f32", 20),
            ("fnx", "i16", 24), ("fny", "i16", 26), ("fnz", "i16", 28), ("stance", "u8", 30), ("flags", "u8", 31),
            ("stanceLock", "u16", 32), ("sinceShot", "u16", 34), ("hp", "u16", 36), ("knockHp", "u16", 38), ("hand", "u8", 40),
            ("gun", "u8", 41), ("gunMag", "u8", 42), ("gunReserve", "u16", 43), ("sideMag", "u8", 45), ("sideReserve", "u16", 46),
            ("cooldown", "u16", 48), ("reload", "u16", 50), ("bloom", "u16", 52), ("burst", "u8", 54), ("medkits", "u8", 55),
            ("walls", "u8", 56), ("frags", "u8", 57), ("heal", "u16", 58), ("throw", "u16", 60), ("revive", "u16", 62),
            ("recoilPitch", "i16", 64), ("recoilYaw", "i16", 66), ("zoneOut", "u16", 68), ("partner", "u8", 70), ("extra", "u8", 71), ("eye", "u16", 72) };

        static readonly (string name, string kind, int at)[] OtherLayout = {
            ("slot", "u8", 0), ("x", "i16", 1), ("y", "i16", 3), ("z", "i16", 5), ("yaw", "u16", 7), ("pitch", "i8", 9), ("flags", "u16", 10),
            ("weapon", "u8", 12), ("hp", "u8", 13) };

        static readonly (string name, string kind, int at)[] FragLayout = { ("id", "u8", 0), ("x", "i16", 1), ("y", "i16", 3), ("z", "i16", 5) };

        /// Each event's fields, from the byte after its kind.
        static readonly Dictionary<byte, (string name, string kind, int at)[]> EventLayout = new Dictionary<byte, (string name, string kind, int at)[]> {
            [1] = new[] { ("shooter", "u8", 0), ("weapon", "u8", 1), ("x", "i16", 2), ("y", "i16", 4), ("z", "i16", 6), ("what", "u8", 8) },
            [2] = new[] { ("victim", "u8", 0), ("zone", "u8", 1), ("damage", "u16", 2), ("flags", "u8", 4) },
            [3] = new[] { ("cause", "u8", 0), ("dir", "u8", 1), ("damage", "u16", 2), ("zone", "u8", 4), ("from", "u8", 5) },
            [4] = new[] { ("victim", "u8", 0), ("by", "u8", 1), ("weapon", "u8", 2), ("flags", "u8", 3) },
            [5] = new[] { ("slot", "u8", 0), ("by", "u8", 1) },
            [6] = new[] { ("id", "u8", 0), ("thrower", "u8", 1), ("x", "i16", 2), ("y", "i16", 4), ("z", "i16", 6), ("vx", "i16", 8), ("vy", "i16", 10), ("vz", "i16", 12) },
            [7] = new[] { ("id", "u8", 0), ("x", "i16", 1), ("y", "i16", 3), ("z", "i16", 5) },
            [8] = new[] { ("id", "u8", 0), ("team", "u8", 1), ("x", "i16", 2), ("y", "i16", 4), ("z", "i16", 6), ("yaw", "u16", 8), ("hp", "u16", 10) },
            [9] = new[] { ("id", "u8", 0), ("hp", "u16", 1) },
            [10] = new[] { ("id", "u8", 0) },
            [11] = new[] { ("what", "u8", 0), ("x", "i16", 1), ("y", "i16", 3), ("z", "i16", 5) },
        };

        /// ROUND up to its scores' count (byte 11), then from the byte after the scores.
        static readonly (string name, string kind, int at)[] RoundHeadLayout = {
            ("phase", "u8", 1), ("round", "u8", 2), ("phaseStart", "u32", 3), ("phaseEnd", "u32", 7) };

        static readonly (string name, string kind, int at)[] RoundTailLayout = {
            ("lastWinner", "u8", 0), ("flags", "u8", 1), ("gun", "u8", 2), ("picker", "u8", 3), ("pickMask", "u16", 4), ("zoneFromX", "i16", 6),
            ("zoneFromZ", "i16", 8), ("zoneToX", "i16", 10), ("zoneToZ", "i16", 12), ("zoneStartR", "u16", 14), ("stage2", "u16", 16),
            ("fightStart", "u32", 18) };

        static readonly (string name, string kind, int at)[] ResultLayout = { ("winner", "u8", 1), ("reason", "u8", 2), ("tick", "u32", 3) };

        static readonly (string name, string kind, int at)[] ResultPlayerLayout = {
            ("slot", "u8", 0), ("team", "u8", 1), ("kills", "u8", 2), ("deaths", "u8", 3), ("damage", "u16", 4), ("headshots", "u8", 6), ("flags", "u8", 7) };

        /// A field's value read from the bytes by the design's kind, here by hand (not MatchWire): little-endian, two's
        /// complement; an f32 as its bits.
        static long ReadKind(byte[] b, int at, string kind)
        {
            switch (kind)
            {
                case "u8": return b[at];
                case "i8": return unchecked((sbyte)b[at]);
                case "u16": return b[at] | b[at + 1] << 8;
                case "i16": return unchecked((short)(b[at] | b[at + 1] << 8));
                case "u32":
                case "f32": return (long)b[at] | (long)b[at + 1] << 8 | (long)b[at + 2] << 16 | (long)b[at + 3] << 24;
            }
            throw new ArgumentException(kind);
        }

        static void SameAsTheBytes(Dictionary<string, object> fields, byte[] b, int at, (string name, string kind, int at)[] layout, string what)
        {
            foreach (var (name, kind, offset) in layout)
            {
                Assert.That(fields.ContainsKey(name), Is.True, what + ": " + name + " decoded");
                long raw = ReadKind(b, at + offset, kind);
                if (kind == "f32")
                {
                    float want = BitConverter.Int32BitsToSingle(unchecked((int)raw));
                    Assert.That(float.IsNaN(want) || float.IsInfinity(want), Is.False, what + ": the pattern keeps " + name + " finite");
                    Assert.That(BitConverter.SingleToInt32Bits((float)D(fields[name])), Is.EqualTo(unchecked((int)raw)), what + ": " + name + " at +" + S(offset));
                }
                else
                {
                    Assert.That(L(fields[name]), Is.EqualTo(raw), what + ": " + name + " at +" + S(offset) + " (" + kind + ")");
                }
            }
        }

        /// Bytes that differ at every position (7 is odd, so i x 7 + 0x93 takes every byte value once in 256 bytes),
        /// with the high bit set in half of them: two fields swapped, a field moved, signed read as unsigned all show.
        static void Pattern(byte[] b, int from, int to)
        {
            for (int i = from; i < to; i++) b[i] = unchecked((byte)(i * 7 + 0x93));
        }

        [Test]
        public void EveryFieldIsWhereTheDesignPutsIt()
        {
            var m = new MatchRoomMessage();

            // WELCOME: 28 bytes, byte 1 the version.
            var welcome = new byte[MatchProtocol.WelcomeBytes];
            Pattern(welcome, 0, welcome.Length);
            welcome[0] = RoomMsg.Welcome;
            welcome[1] = MatchProtocol.Proto;
            Assert.That(MatchCodec.DecodeRoom(welcome, m), Is.EqualTo(MatchDecodeError.None));
            var fw = FieldsOf(m);
            SameAsTheBytes(fw, welcome, 0, WelcomeLayout, "WELCOME");

            // SNAPSHOT: two others, two frags and every event kind (twice, in two orders).
            var kinds = new List<byte>();
            for (byte k = 1; k <= 11; k++) kinds.Add(k);
            for (byte k = 11; k >= 1; k--) kinds.Add(k);
            int eventBytes = 0;
            foreach (byte k in kinds) eventBytes += 1 + MatchProtocol.EventBytes(k);
            var snap = new byte[MatchProtocol.SnapshotBytes(2, 2, eventBytes)];
            Pattern(snap, 0, snap.Length);
            snap[0] = RoomMsg.Snapshot;
            int at = MatchProtocol.SnapshotOthersAt;
            snap[at] = 2;
            int othersAt = at + 1;
            at = othersAt + 2 * MatchProtocol.OtherBytes;
            snap[at] = 2;
            int fragsAt = at + 1;
            at = fragsAt + 2 * MatchProtocol.FragBytes;
            snap[at] = (byte)kinds.Count;
            int eventsAt = at + 1;
            at = eventsAt;
            foreach (byte k in kinds)
            {
                snap[at] = k;
                at += 1 + MatchProtocol.EventBytes(k);
            }
            Assert.That(at, Is.EqualTo(snap.Length));
            Assert.That(MatchCodec.DecodeRoom(snap, m), Is.EqualTo(MatchDecodeError.None));
            var fs = FieldsOf(m);
            SameAsTheBytes(fs, snap, 0, SnapshotLayout, "SNAPSHOT");
            SameAsTheBytes(Obj(fs["me"]), snap, MatchProtocol.SnapshotMeAt, MeLayout, "YOUR STATE");
            for (int i = 0; i < 2; i++)
                SameAsTheBytes(Obj(Arr(fs["others"])[i]), snap, othersAt + i * MatchProtocol.OtherBytes, OtherLayout, "other " + S(i));
            for (int i = 0; i < 2; i++)
                SameAsTheBytes(Obj(Arr(fs["frags"])[i]), snap, fragsAt + i * MatchProtocol.FragBytes, FragLayout, "frag " + S(i));
            var events = Arr(fs["events"]);
            Assert.That(events.Count, Is.EqualTo(kinds.Count));
            at = eventsAt;
            for (int i = 0; i < kinds.Count; i++)
            {
                var e = Obj(events[i]);
                Assert.That(L(e["kind"]), Is.EqualTo(kinds[i]));
                Assert.That(e.Count, Is.EqualTo(1 + EventLayout[kinds[i]].Length), "event " + S(kinds[i]) + ": its fields and no other");
                SameAsTheBytes(e, snap, at + 1, EventLayout[kinds[i]], "event " + S(kinds[i]));
                // The design's sizes: the last field ends where the next event starts.
                int end = 0;
                foreach (var (_, kind, offset) in EventLayout[kinds[i]]) end = Math.Max(end, offset + (kind == "u8" || kind == "i8" ? 1 : kind == "u32" ? 4 : 2));
                Assert.That(end, Is.EqualTo(MatchProtocol.EventBytes(kinds[i])), "event " + S(kinds[i]) + "'s size");
                at += 1 + MatchProtocol.EventBytes(kinds[i]);
            }
            // The design's YOUR STATE and others end where the next part starts.
            Assert.That(MeLayout[MeLayout.Length - 1].at + 2, Is.EqualTo(MatchProtocol.MeBytes));
            Assert.That(OtherLayout[OtherLayout.Length - 1].at + 1, Is.EqualTo(MatchProtocol.OtherBytes));
            Assert.That(FragLayout[FragLayout.Length - 1].at + 2, Is.EqualTo(MatchProtocol.FragBytes));

            // ROUND with three teams.
            var round = new byte[MatchProtocol.RoundBytes(3)];
            Pattern(round, 0, round.Length);
            round[0] = RoomMsg.Round;
            round[11] = 3;
            Assert.That(MatchCodec.DecodeRoom(round, m), Is.EqualTo(MatchDecodeError.None));
            var fr = FieldsOf(m);
            SameAsTheBytes(fr, round, 0, RoundHeadLayout, "ROUND");
            SameAsTheBytes(fr, round, 12 + 3, RoundTailLayout, "ROUND after the scores");
            var scores = Arr(fr["scores"]);
            Assert.That(scores.Count, Is.EqualTo(3));
            for (int i = 0; i < 3; i++) Assert.That(L(scores[i]), Is.EqualTo(round[12 + i]));
            Assert.That(RoundTailLayout[RoundTailLayout.Length - 1].at + 4 + 12, Is.EqualTo(MatchProtocol.RoundHeadBytes));

            // RESULT with two players.
            var result = new byte[MatchProtocol.ResultBytes(2)];
            Pattern(result, 0, result.Length);
            result[0] = RoomMsg.Result;
            result[7] = 2;
            Assert.That(MatchCodec.DecodeRoom(result, m), Is.EqualTo(MatchDecodeError.None));
            var fres = FieldsOf(m);
            SameAsTheBytes(fres, result, 0, ResultLayout, "RESULT");
            for (int i = 0; i < 2; i++)
                SameAsTheBytes(Obj(Arr(fres["players"])[i]), result, 8 + i * MatchProtocol.ResultPlayerBytes, ResultPlayerLayout, "RESULT player " + S(i));

            // PING, PONG, KICK, ERROR.
            var small = new byte[16];
            Pattern(small, 0, small.Length);
            small[0] = RoomMsg.Ping;
            Assert.That(MatchCodec.DecodeRoom(new ReadOnlySpan<byte>(small, 0, 5), m), Is.EqualTo(MatchDecodeError.None));
            SameAsTheBytes(FieldsOf(m), small, 0, new[] { ("time", "u32", 1) }, "PING");
            small[0] = RoomMsg.Pong;
            Assert.That(MatchCodec.DecodeRoom(new ReadOnlySpan<byte>(small, 0, 9), m), Is.EqualTo(MatchDecodeError.None));
            SameAsTheBytes(FieldsOf(m), small, 0, new[] { ("time", "u32", 1), ("tick", "u32", 5) }, "PONG");
            small[0] = RoomMsg.Kick;
            Assert.That(MatchCodec.DecodeRoom(new ReadOnlySpan<byte>(small, 0, 2), m), Is.EqualTo(MatchDecodeError.None));
            SameAsTheBytes(FieldsOf(m), small, 0, new[] { ("reason", "u8", 1) }, "KICK");
            small[0] = RoomMsg.Error;
            Assert.That(MatchCodec.DecodeRoom(new ReadOnlySpan<byte>(small, 0, 3), m), Is.EqualTo(MatchDecodeError.None));
            SameAsTheBytes(FieldsOf(m), small, 0, new[] { ("code", "u8", 1), ("about", "u8", 2) }, "ERROR");

            // ROSTER: slot, team, flags, then the name's length and bytes, then the outfit's.
            var roster = new List<byte> { RoomMsg.Roster, 2 };
            roster.AddRange(new byte[] { 0x87, 0xa1, 0xfe, 3, 0x41, 0x42, 0x43, 0 });
            roster.AddRange(new byte[] { 0x05, 0xff, 0x80, 2, 0xc3, 0xa9, 5, 0x6f, 0x75, 0x74, 0x5f, 0x39 });
            Assert.That(MatchCodec.DecodeRoom(roster.ToArray(), m), Is.EqualTo(MatchDecodeError.None));
            Assert.That(m.Roster.Count, Is.EqualTo(2));
            Assert.That((m.Roster.Players[0].Slot, m.Roster.Players[0].Team, m.Roster.Players[0].Flags), Is.EqualTo(((byte)0x87, (byte)0xa1, (byte)0xfe)));
            Assert.That(m.Roster.Players[0].Name, Is.EqualTo("ABC"));
            Assert.That(m.Roster.Players[0].Outfit, Is.EqualTo(""));
            Assert.That((m.Roster.Players[1].Slot, m.Roster.Players[1].Team, m.Roster.Players[1].Flags), Is.EqualTo(((byte)0x05, (byte)0xff, (byte)0x80)));
            Assert.That(m.Roster.Players[1].Name, Is.EqualTo("é"));
            Assert.That(m.Roster.Players[1].Outfit, Is.EqualTo("out_9"));
        }

        [Test]
        public void EveryListHoldsItsLongest()
        {
            // A one-byte count can say 255: the reused lists hold that many of each, and none.
            var m = new MatchRoomMessage();
            var src = new MatchRoomMessage { Type = RoomMsg.Snapshot };
            MatchSnapshot s = src.Snapshot;
            s.Tick = 0xfffffffe;
            s.AckSeq = MatchProtocol.NoSeq;
            s.Me.Y = 1.75f;
            s.OtherCount = s.FragCount = s.EventCount = MatchProtocol.MaxItems;
            for (int i = 0; i < MatchProtocol.MaxItems; i++)
            {
                s.Others[i] = new MatchOther { Slot = (byte)i, X = (short)(i * 129 - 16000), Yaw = (ushort)(i * 257), Pitch = (sbyte)(i - 128), Flags = (ushort)(i * 31), Hp = (byte)(255 - i) };
                s.Frags[i] = new MatchFrag { Id = (byte)i, X = (short)-i, Y = (short)(i * 100), Z = (short)(i ^ 0x5555) };
                s.Events[i] = new MatchEvent { Kind = (byte)(1 + i % 11) };
                ref MatchEvent e = ref s.Events[i];
                // every field the kind has, a value of its own
                foreach (string name in EventNames[e.Kind])
                {
                    switch (name)
                    {
                        case "x": e.X = (short)(i * 3); break;
                        case "y": e.Y = (short)(-i); break;
                        case "z": e.Z = (short)(i * 7); break;
                        case "id": e.Id = (byte)i; break;
                        case "hp": e.Hp = (ushort)(i * 200); break;
                        case "damage": e.Damage = (ushort)(i * 250); break;
                        case "vx": e.Vx = (short)(i * 11); break;
                        case "by": e.By = (byte)(i + 1); break;
                    }
                }
            }
            byte[] bytes = MatchCodec.EncodeRoom(src);
            int eventBytes = 0;
            for (int i = 0; i < MatchProtocol.MaxItems; i++) eventBytes += 1 + MatchProtocol.EventBytes(s.Events[i].Kind);
            Assert.That(bytes.Length, Is.EqualTo(MatchProtocol.SnapshotBytes(255, 255, eventBytes)));
            Assert.That(MatchCodec.DecodeRoom(bytes, m), Is.EqualTo(MatchDecodeError.None));
            Assert.That(DiffsOf(FieldsOf(src), m), Is.Empty);
            Assert.That(m.Snapshot.OtherCount, Is.EqualTo(255));
            Assert.That(m.Snapshot.Others[254].Slot, Is.EqualTo(254));
            Assert.That(m.Snapshot.Frags[254].Z, Is.EqualTo((short)(254 ^ 0x5555)));
            Assert.That(m.Snapshot.Events[254].Kind, Is.EqualTo((byte)(1 + 254 % 11)));
            Assert.That(Hex(MatchCodec.EncodeRoom(m)), Is.EqualTo(Hex(bytes)));

            // ROSTER of 255 players, every name and outfit 24 bytes (ASCII, 2-, 3- and 4-byte characters).
            var roster = new MatchRoomMessage { Type = RoomMsg.Roster };
            roster.Roster.Count = MatchProtocol.MaxItems;
            string[] names = { new string('W', 24), new string('é', 12), new string('क', 8), string.Concat(new[] { "🐺", "🐺", "🐺", "🐺", "🐺", "🐺" }) };
            for (int i = 0; i < MatchProtocol.MaxItems; i++)
                roster.Roster.Players[i] = new MatchRosterPlayer { Slot = (byte)i, Team = (byte)(i % 4), Flags = (byte)(i & 7), Name = names[i % 4], Outfit = names[(i + 1) % 4] };
            bytes = MatchCodec.EncodeRoom(roster);
            Assert.That(bytes.Length, Is.EqualTo(MatchProtocol.RosterBytes(255, 255 * 48)));
            Assert.That(MatchCodec.DecodeRoom(bytes, m), Is.EqualTo(MatchDecodeError.None));
            Assert.That(DiffsOf(FieldsOf(roster), m), Is.Empty);

            // ROUND of 255 teams, RESULT of 255 players.
            var round = new MatchRoomMessage { Type = RoomMsg.Round };
            round.Round.Teams = MatchProtocol.MaxItems;
            for (int i = 0; i < MatchProtocol.MaxItems; i++) round.Round.Scores[i] = (byte)(i * 3);
            round.Round.FightStart = 123456;
            bytes = MatchCodec.EncodeRoom(round);
            Assert.That(bytes.Length, Is.EqualTo(MatchProtocol.RoundBytes(255)));
            Assert.That(MatchCodec.DecodeRoom(bytes, m), Is.EqualTo(MatchDecodeError.None));
            Assert.That(DiffsOf(FieldsOf(round), m), Is.Empty);
            var result = new MatchRoomMessage { Type = RoomMsg.Result };
            result.Result.Count = MatchProtocol.MaxItems;
            for (int i = 0; i < MatchProtocol.MaxItems; i++) result.Result.Players[i] = new MatchResultPlayer { Slot = (byte)i, Damage = (ushort)(i * 257), Flags = 1 };
            bytes = MatchCodec.EncodeRoom(result);
            Assert.That(bytes.Length, Is.EqualTo(MatchProtocol.ResultBytes(255)));
            Assert.That(MatchCodec.DecodeRoom(bytes, m), Is.EqualTo(MatchDecodeError.None));
            Assert.That(DiffsOf(FieldsOf(result), m), Is.Empty);

            // And none of each.
            foreach (byte[] empty in new[] {
                new byte[] { RoomMsg.Roster, 0 }, new byte[] { RoomMsg.Result, 255, 2, 0, 0, 0, 0, 0 },
                new byte[] { RoomMsg.Round, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 255, 0, 255, 255, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 } })
            {
                Assert.That(MatchCodec.DecodeRoom(empty, m), Is.EqualTo(MatchDecodeError.None), Hex(empty));
                Assert.That(Hex(MatchCodec.EncodeRoom(m)), Is.EqualTo(Hex(empty)));
            }
            Assert.That(m.Round.Teams, Is.EqualTo(0));
            Assert.That(m.Round.LastWinner, Is.EqualTo(255));
        }

        [Test]
        public void ADecodeKeepsNothingOfTheMessageBefore()
        {
            var m = new MatchRoomMessage();
            Assert.That(MatchCodec.DecodeRoom(Message("welcome").Bytes, m), Is.EqualTo(MatchDecodeError.None));
            Assert.That(m.Welcome.TickHz, Is.EqualTo(60));
            Assert.That(MatchCodec.DecodeRoom(Message("snapshot").Bytes, m), Is.EqualTo(MatchDecodeError.None));
            Assert.That(m.Welcome, Is.EqualTo(default(MatchWelcome)), "the WELCOME before");
            Assert.That(m.Snapshot.Events[0].Kind, Is.EqualTo((byte)MatchEventKind.Shot));
            Assert.That(m.Snapshot.Events[0].X, Is.Not.EqualTo(0));
            // A snapshot whose first event is a HIT: nothing of the SHOT that sat in that place before.
            var hit = new MatchRoomMessage { Type = RoomMsg.Snapshot };
            hit.Snapshot.EventCount = 1;
            hit.Snapshot.Events[0] = new MatchEvent { Kind = (byte)MatchEventKind.Hit, Victim = 3, Damage = 450 };
            Assert.That(MatchCodec.DecodeRoom(MatchCodec.EncodeRoom(hit), m), Is.EqualTo(MatchDecodeError.None));
            Assert.That(m.Snapshot.Events[0], Is.EqualTo(new MatchEvent { Kind = (byte)MatchEventKind.Hit, Victim = 3, Damage = 450 }));
            Assert.That(m.Snapshot.OtherCount, Is.EqualTo(0));
            Assert.That(MatchCodec.DecodeRoom(Message("server_ping").Bytes, m), Is.EqualTo(MatchDecodeError.None));
            Assert.That(m.Type, Is.EqualTo(RoomMsg.Ping));
            Assert.That(m.Time, Is.EqualTo(987654));
            Assert.That(m.Snapshot.EventCount, Is.EqualTo(0));
            Assert.That(m.Snapshot.Tick, Is.EqualTo(0));
            Assert.That(m.Snapshot.Me, Is.EqualTo(default(MatchMe)));
            Assert.That(MatchCodec.DecodeRoom(Message("server_pong").Bytes, m), Is.EqualTo(MatchDecodeError.None));
            Assert.That((m.Time, m.Tick), Is.EqualTo((123456789u, 7200u)));
            Assert.That(MatchCodec.DecodeRoom(Message("roster").Bytes, m), Is.EqualTo(MatchDecodeError.None));
            Assert.That(m.Time, Is.EqualTo(0));
            Assert.That(m.Tick, Is.EqualTo(0));
            Assert.That(m.Roster.Count, Is.EqualTo(2));
            Assert.That(MatchCodec.DecodeRoom(Message("kick").Bytes, m), Is.EqualTo(MatchDecodeError.None));
            Assert.That(m.Roster.Count, Is.EqualTo(0));
            Assert.That((MatchKick)m.Reason, Is.EqualTo(MatchKick.Flood));
            Assert.That(MatchCodec.DecodeRoom(Message("error").Bytes, m), Is.EqualTo(MatchDecodeError.None));
            Assert.That(m.Reason, Is.EqualTo(0));
            Assert.That(((MatchErrorCode)m.Code, m.About), Is.EqualTo((MatchErrorCode.BadPick, ClientMsg.Pick)));
            Assert.That(MatchCodec.DecodeRoom(Message("round").Bytes, m), Is.EqualTo(MatchDecodeError.None));
            Assert.That((m.Code, m.About), Is.EqualTo(((byte)0, (byte)0)));
            Assert.That(MatchCodec.DecodeRoom(Message("result").Bytes, m), Is.EqualTo(MatchDecodeError.None));
            Assert.That(m.Round.Teams, Is.EqualTo(0));
            Assert.That(m.Round.FightStart, Is.EqualTo(0));
            Assert.That(m.Result.Count, Is.EqualTo(2));
            // A refusal leaves it all cleared.
            Assert.That(MatchCodec.DecodeRoom(new byte[] { RoomMsg.Result, 1 }, m), Is.EqualTo(MatchDecodeError.Malformed));
            Assert.That(Cleared(m), Is.True);
            Assert.That(m.Result.Winner, Is.EqualTo(0));
            // A YOUR STATE whose floats are not finite (no room sends one) is still the room's bytes, bit for bit: the
            // codec carries it (the prediction is what must not take it).
            byte[] odd = (byte[])Message("snapshot_empty").Bytes.Clone();
            foreach (var (at, bits) in new[] { (11, 0x7fc00001), (15, unchecked((int)0xff800000)), (19, 0x7f800000) })
            {
                odd[at] = (byte)bits;
                odd[at + 1] = (byte)(bits >> 8);
                odd[at + 2] = (byte)(bits >> 16);
                odd[at + 3] = (byte)(bits >> 24);
            }
            Assert.That(MatchCodec.DecodeRoom(odd, m), Is.EqualTo(MatchDecodeError.None));
            Assert.That(BitConverter.SingleToInt32Bits(m.Snapshot.Me.X), Is.EqualTo(0x7fc00001));
            Assert.That(float.IsNegativeInfinity(m.Snapshot.Me.Y), Is.True);
            Assert.That(float.IsPositiveInfinity(m.Snapshot.Me.Z), Is.True);
            Assert.Catch<ArgumentException>(() => MatchCodec.EncodeRoom(m), "codec.js's encoder refuses them");
        }

        // --- the text (str8) -------------------------------------------------------------------------------

        /// Well-formed UTF-8 by its definition, as differently from MatchUtf8 as can be: the lead byte's bit pattern
        /// gives the sequence's length, then its scalar value must be the shortest form, not a surrogate and at most
        /// U+10FFFF (TextDecoder's fatal rules); one U+FEFF at the start is dropped (TextDecoder's BOM).
        static bool ReferenceUtf8(byte[] b, int length, out string text)
        {
            text = null;
            var sb = new StringBuilder();
            for (int i = 0; i < length;)
            {
                int b0 = b[i], n, cp;
                if ((b0 & 0x80) == 0) { n = 0; cp = b0; }
                else if ((b0 & 0xe0) == 0xc0) { n = 1; cp = b0 & 0x1f; }
                else if ((b0 & 0xf0) == 0xe0) { n = 2; cp = b0 & 0x0f; }
                else if ((b0 & 0xf8) == 0xf0) { n = 3; cp = b0 & 0x07; }
                else return false;
                if (i + n >= length) return false;      // its last byte is not there
                for (int k = 1; k <= n; k++)
                {
                    if ((b[i + k] & 0xc0) != 0x80) return false;
                    cp = cp << 6 | (b[i + k] & 0x3f);
                }
                int shortest = n == 0 ? 0 : n == 1 ? 0x80 : n == 2 ? 0x800 : 0x10000;
                if (cp < shortest || cp > 0x10ffff || (cp >= 0xd800 && cp <= 0xdfff)) return false;
                sb.Append(char.ConvertFromUtf32(cp));
                i += 1 + n;
            }
            string s = sb.ToString();
            text = s.Length > 0 && s[0] == '\uFEFF' ? s.Substring(1) : s;
            return true;
        }

        [Test]
        public void TheTextIsUtf8AsTheRoomsTextDecoderAndTextEncoderHaveIt()
        {
            // Node's own answers (TextDecoder('utf-8', { fatal: true }) and TextEncoder on Node 22, the room's host).
            var node = new (byte[] bytes, string text)[] {
                (new byte[] { 0xef, 0xbb, 0xbf, 0x41 }, "A"),                               // one BOM at the start is dropped
                (new byte[] { 0xef, 0xbb, 0xbf, 0xef, 0xbb, 0xbf, 0x41 }, "\uFEFFA"),       // only one
                (new byte[] { 0x41, 0xef, 0xbb, 0xbf }, "A\uFEFF"),                         // only at the start
                (new byte[] { 0xef, 0xbb, 0xbf }, ""),
                (new byte[] { 0xc0, 0x80 }, null),                                          // overlong
                (new byte[] { 0xed, 0xa0, 0x80 }, null),                                    // a surrogate
                (new byte[] { 0xf4, 0x90, 0x80, 0x80 }, null),                              // past U+10FFFF
                (new byte[] { 0xf0, 0x9f, 0x98, 0x80 }, "😀"),
                (new byte[] { 0xe0, 0x80, 0x80 }, null),                                    // overlong
                (new byte[] { 0xe2, 0x82 }, null),                                          // cut off
                (new byte[] { 0x00 }, "\u0000"),
                (new byte[0], ""),
            };
            foreach (var (bytes, text) in node)
            {
                Assert.That(MatchUtf8.TryDecode(bytes, null, out string got), Is.EqualTo(text != null), Hex(bytes));
                Assert.That(got, Is.EqualTo(text), Hex(bytes));
                // and in a ROSTER's name and outfit
                var b = new List<byte> { RoomMsg.Roster, 1, 0, 0, 0, (byte)bytes.Length };
                b.AddRange(bytes);
                b.Add((byte)bytes.Length);
                b.AddRange(bytes);
                var m = new MatchRoomMessage();
                Assert.That(MatchCodec.DecodeRoom(b.ToArray(), m), Is.EqualTo(text != null ? MatchDecodeError.None : MatchDecodeError.Malformed), Hex(bytes));
                if (text != null)
                {
                    Assert.That(m.Roster.Players[0].Name, Is.EqualTo(text));
                    Assert.That(m.Roster.Players[0].Outfit, Is.EqualTo(text));
                    // Encoded again, it is the text's own bytes: a dropped BOM stays dropped, 3 bytes shorter, as in
                    // codec.js's own round trip (encodeServer(decodeServer(bytes))).
                    byte[] own = Encoded(text);
                    var reencoded = new List<byte> { RoomMsg.Roster, 1, 0, 0, 0, (byte)own.Length };
                    reencoded.AddRange(own);
                    reencoded.Add((byte)own.Length);
                    reencoded.AddRange(own);
                    Assert.That(Hex(MatchCodec.EncodeRoom(m)), Is.EqualTo(Hex(reencoded.ToArray())), Hex(bytes) + " encoded again");
                }
            }
            byte[] Encoded(string s)
            {
                var dst = new byte[4 * s.Length + 4];
                int n = MatchUtf8.Encode(s, dst);
                Assert.That(MatchUtf8.ByteCount(s), Is.EqualTo(n), "ByteCount of " + S(s.Length) + " characters");
                return new ReadOnlySpan<byte>(dst, 0, n).ToArray();
            }
            Assert.That(Hex(Encoded("a" + new string('\ud800', 1) + "b")), Is.EqualTo("61efbfbd62"));            // a lone surrogate: U+FFFD
            Assert.That(Hex(Encoded("😀")), Is.EqualTo("f09f9880"));
            Assert.That(Hex(Encoded(new string(new[] { '\ude00', '\ud83d' }))), Is.EqualTo("efbfbdefbfbd"));       // the pair the wrong way round
            Assert.That(Hex(Encoded(new string('\ud83d', 1))), Is.EqualTo("efbfbd"));
            Assert.That(Hex(Encoded("ÆSIR Ω")), Is.EqualTo("c38653495220cea9"));
            Assert.That(Hex(Encoded("\uFEFF")), Is.EqualTo("efbbbf"));

            // Every sequence of one and two bytes, three bytes from every lead with every second byte, four bytes from
            // every lead F0 .. F7 with every second byte: MatchUtf8 agrees with the definition, text and all.
            var buf = new byte[4];
            int checkedCount = 0, good = 0;
            var thirds = new byte[] { 0x00, 0x41, 0x7f, 0x80, 0x8f, 0x90, 0x9f, 0xa0, 0xbf, 0xc0, 0xff };
            void Same(int length)
            {
                bool want = ReferenceUtf8(buf, length, out string wantText);
                bool got = MatchUtf8.TryDecode(new ReadOnlySpan<byte>(buf, 0, length), null, out string gotText);
                if (got != want || !string.Equals(gotText, wantText, StringComparison.Ordinal))
                    Assert.Fail(HexOf(buf, length) + ": the definition says " + (want ? "\"" + wantText + "\"" : "refused") + ", MatchUtf8 " + (got ? "\"" + gotText + "\"" : "refused"));
                checkedCount++;
                if (want) good++;
            }
            for (int b0 = 0; b0 < 256; b0++)
            {
                buf[0] = (byte)b0;
                Same(1);
                for (int b1 = 0; b1 < 256; b1++)
                {
                    buf[1] = (byte)b1;
                    Same(2);
                    foreach (byte b2 in thirds)
                    {
                        buf[2] = b2;
                        Same(3);
                        if (b0 >= 0xf0 && b0 <= 0xf7)
                        {
                            foreach (byte b3 in thirds)
                            {
                                buf[3] = b3;
                                Same(4);
                            }
                        }
                    }
                }
            }
            Assert.That(checkedCount, Is.GreaterThan(800000));
            Assert.That(good, Is.GreaterThan(10000));
            // Every character of the BMP but the surrogates and U+FEFF, and planes 1 .. 16 in steps: encoded, then
            // decoded, it is itself.
            var one = new byte[4];
            int characters = 0;
            for (int cp = 0; cp <= 0x10ffff; cp += cp < 0x10000 ? 1 : 97)
            {
                if ((cp >= 0xd800 && cp <= 0xdfff) || cp == 0xfeff) continue;
                string s = char.ConvertFromUtf32(cp);
                int size = MatchUtf8.Encode(s, one);
                bool back = MatchUtf8.TryDecode(new ReadOnlySpan<byte>(one, 0, size), null, out string text);
                if (size != (cp < 0x80 ? 1 : cp < 0x800 ? 2 : cp < 0x10000 ? 3 : 4) || size != MatchUtf8.ByteCount(s) || !back || text != s)
                    Assert.Fail("U+" + cp.ToString("X4", CultureInfo.InvariantCulture) + ": " + HexOf(one, size) + (back ? " decodes to another text" : " is refused"));
                characters++;
            }
            Assert.That(characters, Is.GreaterThan(65000));
            // More than 24 bytes is never decoded (a str8 of the room's is at most 24).
            Assert.That(MatchUtf8.TryDecode(new byte[25], null, out _), Is.False);
            Assert.That(MatchUtf8.TryDecode(new byte[24], null, out string zeros), Is.True);
            Assert.That(zeros, Is.EqualTo(new string('\0', 24)));
            // The same text is given back as the same string, and nothing allocated for it.
            const string same = "ÆSIR Ω";
            byte[] sameBytes = Encoded(same);
            Assert.That(MatchUtf8.TryDecode(sameBytes, same, out string again), Is.True);
            Assert.That(ReferenceEquals(again, same), Is.True);
            Assert.That(MatchUtf8.TryDecode(sameBytes, "ÆSIR Ψ", out string other), Is.True);
            Assert.That(ReferenceEquals(other, same), Is.False);
            Assert.That(other, Is.EqualTo(same));
        }

        // --- random messages, the fuzz -----------------------------------------------------------------------

        /// A small xorshift: the same numbers on every runtime, so a failure seen once is seen again.
        sealed class Rng
        {
            uint state;

            public Rng(uint seed) => state = seed == 0 ? 1u : seed;

            public uint Next()
            {
                state ^= state << 13;
                state ^= state >> 17;
                state ^= state << 5;
                return state;
            }

            public int Below(int n) => (int)(Next() % (uint)n);

            public byte Byte() => (byte)Next();

            public short Short() => unchecked((short)Next());

            public ushort UShort() => (ushort)Next();

            /// A finite single with any bits but an exponent of all ones (-0, the subnormals and the largest included).
            public float Finite()
            {
                int bits = unchecked((int)Next());
                if ((bits & 0x7f800000) == 0x7f800000) bits &= ~0x00800000;
                return BitConverter.Int32BitsToSingle(bits);
            }

            /// Mostly a few, sometimes up to 255.
            public int Count() => Below(6) == 0 ? Below(MatchProtocol.MaxItems + 1) : Below(5);

            /// Up to 24 bytes of UTF-8 text from every range: ASCII with its controls, 2, 3 and 4 bytes (never a
            /// surrogate alone, never U+FEFF: TextDecoder would drop a first one).
            public string Text()
            {
                var sb = new StringBuilder();
                int bytes = 0, want = Below(MatchProtocol.MaxName + 1);
                while (true)
                {
                    int cp;
                    switch (Below(4))
                    {
                        case 0: cp = Below(0x80); break;
                        case 1: cp = 0x80 + Below(0x800 - 0x80); break;
                        case 2: cp = 0x800 + Below(0x10000 - 0x800); break;
                        default: cp = 0x10000 + Below(0x110000 - 0x10000); break;
                    }
                    if ((cp >= 0xd800 && cp <= 0xdfff) || cp == 0xfeff) continue;
                    int size = cp < 0x80 ? 1 : cp < 0x800 ? 2 : cp < 0x10000 ? 3 : 4;
                    if (bytes + size > want) return sb.ToString();
                    sb.Append(char.ConvertFromUtf32(cp));
                    bytes += size;
                }
            }
        }

        static MatchEvent RandomEvent(Rng r)
        {
            var e = new MatchEvent { Kind = (byte)(1 + r.Below(11)) };
            foreach (string name in EventNames[e.Kind])
            {
                switch (name)
                {
                    case "shooter": e.Shooter = r.Byte(); break;
                    case "weapon": e.Weapon = r.Byte(); break;
                    case "x": e.X = r.Short(); break;
                    case "y": e.Y = r.Short(); break;
                    case "z": e.Z = r.Short(); break;
                    case "what": e.What = r.Byte(); break;
                    case "victim": e.Victim = r.Byte(); break;
                    case "zone": e.Zone = r.Byte(); break;
                    case "damage": e.Damage = r.UShort(); break;
                    case "flags": e.Flags = r.Byte(); break;
                    case "cause": e.Cause = r.Byte(); break;
                    case "dir": e.Dir = r.Byte(); break;
                    case "from": e.From = r.Byte(); break;
                    case "by": e.By = r.Byte(); break;
                    case "slot": e.Slot = r.Byte(); break;
                    case "id": e.Id = r.Byte(); break;
                    case "thrower": e.Thrower = r.Byte(); break;
                    case "vx": e.Vx = r.Short(); break;
                    case "vy": e.Vy = r.Short(); break;
                    case "vz": e.Vz = r.Short(); break;
                    case "team": e.Team = r.Byte(); break;
                    case "yaw": e.Yaw = r.UShort(); break;
                    case "hp": e.Hp = r.UShort(); break;
                }
            }
            return e;
        }

        /// A message of the room's of any type, every field any value its kind has.
        static MatchRoomMessage RandomMessage(Rng r)
        {
            var m = new MatchRoomMessage { Type = RoomTypes[r.Below(RoomTypes.Length)] };
            switch (m.Type)
            {
                case RoomMsg.Welcome:
                    m.Welcome = new MatchWelcome {
                        Proto = MatchProtocol.Proto, Numbers = r.UShort(), You = r.Byte(), Team = r.Byte(), Mode = r.Byte(), Map = r.Byte(), TickHz = r.Byte(),
                        SnapEvery = r.Byte(), InputBatch = r.Byte(), MaxPlayers = r.Byte(), Tick = r.Next(), NextSeq = r.Next(), Rounds = r.Byte(),
                        RuleFlags = r.Byte(), Hp = r.UShort(), Speed = r.Byte(), Jump = r.Byte(), GunMode = r.Byte(), Gun = r.Byte(),
                    };
                    break;
                case RoomMsg.Snapshot:
                {
                    MatchSnapshot s = m.Snapshot;
                    s.Tick = r.Next();
                    s.AckSeq = r.Next();
                    s.Queue = r.Byte();
                    s.Phase = r.Byte();
                    s.Me = new MatchMe {
                        X = r.Finite(), Y = r.Finite(), Z = r.Finite(), Vx = r.Finite(), Vy = r.Finite(), Vz = r.Finite(), Fnx = r.Short(), Fny = r.Short(),
                        Fnz = r.Short(), Stance = r.Byte(), Flags = r.Byte(), StanceLock = r.UShort(), SinceShot = r.UShort(), Hp = r.UShort(),
                        KnockHp = r.UShort(), Hand = r.Byte(), Gun = r.Byte(), GunMag = r.Byte(), GunReserve = r.UShort(), SideMag = r.Byte(),
                        SideReserve = r.UShort(), Cooldown = r.UShort(), Reload = r.UShort(), Bloom = r.UShort(), Burst = r.Byte(), Medkits = r.Byte(),
                        Walls = r.Byte(), Frags = r.Byte(), Heal = r.UShort(), Throw = r.UShort(), Revive = r.UShort(), RecoilPitch = r.Short(),
                        RecoilYaw = r.Short(), ZoneOut = r.UShort(), Partner = r.Byte(), Extra = r.Byte(), Eye = r.UShort(),
                    };
                    s.OtherCount = r.Count();
                    for (int i = 0; i < s.OtherCount; i++)
                        s.Others[i] = new MatchOther {
                            Slot = r.Byte(), X = r.Short(), Y = r.Short(), Z = r.Short(), Yaw = r.UShort(), Pitch = unchecked((sbyte)r.Byte()), Flags = r.UShort(),
                            Weapon = r.Byte(), Hp = r.Byte(),
                        };
                    s.FragCount = r.Count();
                    for (int i = 0; i < s.FragCount; i++) s.Frags[i] = new MatchFrag { Id = r.Byte(), X = r.Short(), Y = r.Short(), Z = r.Short() };
                    s.EventCount = r.Count();
                    for (int i = 0; i < s.EventCount; i++) s.Events[i] = RandomEvent(r);
                    break;
                }
                case RoomMsg.Roster:
                    m.Roster.Count = r.Count();
                    for (int i = 0; i < m.Roster.Count; i++)
                        m.Roster.Players[i] = new MatchRosterPlayer { Slot = r.Byte(), Team = r.Byte(), Flags = r.Byte(), Name = r.Text(), Outfit = r.Text() };
                    break;
                case RoomMsg.Ping:
                    m.Time = r.Next();
                    break;
                case RoomMsg.Pong:
                    m.Time = r.Next();
                    m.Tick = r.Next();
                    break;
                case RoomMsg.Round:
                {
                    MatchRound d = m.Round;
                    d.Phase = r.Byte();
                    d.Round = r.Byte();
                    d.PhaseStart = r.Next();
                    d.PhaseEnd = r.Next();
                    d.Teams = r.Count();
                    for (int i = 0; i < d.Teams; i++) d.Scores[i] = r.Byte();
                    d.LastWinner = r.Byte();
                    d.Flags = r.Byte();
                    d.Gun = r.Byte();
                    d.Picker = r.Byte();
                    d.PickMask = r.UShort();
                    d.ZoneFromX = r.Short();
                    d.ZoneFromZ = r.Short();
                    d.ZoneToX = r.Short();
                    d.ZoneToZ = r.Short();
                    d.ZoneStartR = r.UShort();
                    d.Stage2 = r.UShort();
                    d.FightStart = r.Next();
                    break;
                }
                case RoomMsg.Bay:
                    m.Bay.Alive = r.Byte();
                    m.Bay.Place = r.Byte();
                    m.Bay.Kills = r.Byte();
                    m.Bay.Side = r.Byte();
                    m.Bay.Vest = r.Byte();
                    m.Bay.Helmet = r.Byte();
                    m.Bay.OrderCount = (int)(r.Next() % (MatchProtocol.BayFields + 1));
                    for (int i = 0; i < m.Bay.OrderCount; i++) m.Bay.Order[i] = r.Byte();
                    m.Bay.PlaceCount = r.Count();
                    for (int i = 0; i < m.Bay.PlaceCount; i++) m.Bay.Places[i] = r.Byte();
                    break;
                case RoomMsg.Things:
                    m.Things.GoneCount = r.Count();
                    for (int i = 0; i < m.Things.GoneCount; i++) m.Things.Gone[i] = r.UShort();
                    m.Things.HereCount = r.Count();
                    for (int i = 0; i < m.Things.HereCount; i++)
                        m.Things.Here[i] = new MatchThing {
                            Id = r.UShort(), Kind = r.Byte(), Gun = r.Byte(), Count = r.Byte(), X = r.Short(), Y = r.Short(), Z = r.Short(),
                        };
                    break;
                case RoomMsg.Kick:
                    m.Reason = r.Byte();
                    break;
                case RoomMsg.Error:
                    m.Code = r.Byte();
                    m.About = r.Byte();
                    break;
                default:
                {
                    MatchResult d = m.Result;
                    d.Winner = r.Byte();
                    d.Reason = r.Byte();
                    d.Tick = r.Next();
                    d.Count = r.Count();
                    for (int i = 0; i < d.Count; i++)
                        d.Players[i] = new MatchResultPlayer {
                            Slot = r.Byte(), Team = r.Byte(), Kills = r.Byte(), Deaths = r.Byte(), Damage = r.UShort(), Headshots = r.Byte(), Flags = r.Byte(),
                        };
                    break;
                }
            }
            return m;
        }

        [Test]
        public void RandomMessagesOfEveryTypeGoBothWaysExactly()
        {
            // 3000 messages of every type with every field random (lists up to 255, texts of every UTF-8 length):
            // encoded, each decodes to exactly itself and encodes again to the same bytes, and each cut of it is
            // malformed.
            var r = new Rng(0x9e3779b9);
            var m = new MatchRoomMessage();
            var types = new Dictionary<byte, int>();
            int longest = 0;
            for (int round = 0; round < 3000; round++)
            {
                MatchRoomMessage src = RandomMessage(r);
                byte[] bytes = MatchCodec.EncodeRoom(src);
                Assert.That(MatchCodec.RoomBytes(src), Is.EqualTo(bytes.Length));
                Assert.That(MatchCodec.DecodeRoom(bytes, m), Is.EqualTo(MatchDecodeError.None), "round " + S(round) + ": " + Hex(bytes));
                List<string> diffs = DiffsOf(FieldsOf(src), m);
                Assert.That(diffs, Is.Empty, "round " + S(round));
                Assert.That(Hex(MatchCodec.EncodeRoom(m)), Is.EqualTo(Hex(bytes)), "round " + S(round));
                int cuts = bytes.Length <= 160 ? bytes.Length : 24;
                for (int c = 0; c < cuts; c++)
                {
                    int len = bytes.Length <= 160 ? c : c == 0 ? bytes.Length - 1 : r.Below(bytes.Length);
                    Assert.That(MatchCodec.DecodeRoom(new ReadOnlySpan<byte>(bytes, 0, len), m), Is.EqualTo(MatchDecodeError.Malformed), "round " + S(round) + " cut to " + S(len));
                }
                types[src.Type] = types.TryGetValue(src.Type, out int n) ? n + 1 : 1;
                longest = Math.Max(longest, bytes.Length);
            }
            foreach (byte t in RoomTypes) Assert.That(types.ContainsKey(t), Is.True, "no random message of type " + S(t));
            Assert.That(longest, Is.GreaterThan(4000), "some lists were long");
        }

        static bool NotFinite(float f) => float.IsNaN(f) || float.IsInfinity(f);

        /// +inf, -inf, a quiet NaN, a NaN with every bit set, a signalling NaN.
        static readonly uint[] NotFiniteBits = { 0x7f800000, 0xff800000, 0x7fc00000, 0xffffffff, 0x7f800001 };

        /// An accepted ROSTER's bytes as a decode and an encode give them back: TextDecoder drops one U+FEFF at the
        /// start of a name or an outfit, so each str8 that starts with EF BB BF comes back 3 bytes shorter
        /// (codec.js's own round trip does the same). The bytes are exactly a ROSTER's layout (DecodeRoom took them);
        /// were they not, this gives "not a roster", which no encoding equals. (No Assert here: the fuzz's thread.)
        static string RosterWithoutBoms(byte[] b, int length)
        {
            var kept = new List<byte> { b[0], b[1] };
            int at = 2;
            for (int i = 0; i < b[1]; i++)
            {
                kept.Add(b[at]);
                kept.Add(b[at + 1]);
                kept.Add(b[at + 2]);
                at += 3;
                for (int text = 0; text < 2; text++)
                {
                    int n = b[at];
                    bool bom = n >= 3 && b[at + 1] == 0xef && b[at + 2] == 0xbb && b[at + 3] == 0xbf;
                    kept.Add((byte)(bom ? n - 3 : n));
                    for (int k = bom ? 3 : 0; k < n; k++) kept.Add(b[at + 1 + k]);
                    at += 1 + n;
                }
            }
            return at == length ? Hex(kept.ToArray()) : "not a roster";
        }

        [Test]
        public void TheFuzzGetsARefusalOrItsMessageNeverAnExceptionOrAHang()
        {
            // Every cut of every vector (only MALFORMED), the vectors with 1 to 3 bytes changed, and random bytes of
            // every length, many with a type of the room's in byte 0 and the length its layout wants: DecodeRoom always
            // answers, never throws; a refusal leaves the message cleared; whatever it accepts encodes back to the very
            // same bytes (nothing dropped, nothing normalised), except a YOUR STATE float that is not finite, which the
            // encoder refuses as codec.js's does, and a name's leading byte order mark, which TextDecoder drops. All on
            // a worker thread the test waits for: a decode that hangs fails the test instead of stopping the run.
            var vectors = new List<byte[]>();
            foreach (MatchVector v in RoomMessages()) vectors.Add(v.Bytes);
            var failures = new List<string>();
            int cuts = 0, accepted = 0, refused = 0, notFinite = 0;
            var refusedFor = new Dictionary<MatchDecodeError, int>();
            void Fail(string what)
            {
                if (failures.Count < 20) failures.Add(what);
            }
            void Fuzz()
            {
                var m = new MatchRoomMessage();
                var r = new Rng(0x2545f491);
                MatchDecodeError Check(byte[] bytes, int length, string what)
                {
                    var span = new ReadOnlySpan<byte>(bytes, 0, length);
                    MatchDecodeError e;
                    try
                    {
                        e = MatchCodec.DecodeRoom(span, m);
                    }
                    catch (Exception ex)
                    {
                        Fail(what + " " + HexOf(bytes, length) + ": " + ex.GetType().Name + " " + ex.Message);
                        return MatchDecodeError.None;
                    }
                    if (e != MatchDecodeError.None)
                    {
                        if (!Cleared(m)) Fail(what + " " + HexOf(bytes, length) + ": refused but not cleared");
                        refused++;
                        refusedFor[e] = refusedFor.TryGetValue(e, out int n) ? n + 1 : 1;
                        return e;
                    }
                    accepted++;
                    MatchMe me = m.Snapshot.Me;
                    if (m.Type == RoomMsg.Snapshot && (NotFinite(me.X) || NotFinite(me.Y) || NotFinite(me.Z) || NotFinite(me.Vx) || NotFinite(me.Vy) || NotFinite(me.Vz)))
                    {
                        notFinite++;
                        try
                        {
                            MatchCodec.EncodeRoom(m);
                            Fail(what + " " + HexOf(bytes, length) + ": a float that is not finite was encoded");
                        }
                        catch (ArgumentException)
                        {
                        }
                        return e;
                    }
                    byte[] again;
                    try
                    {
                        again = MatchCodec.EncodeRoom(m);
                    }
                    catch (Exception ex)
                    {
                        Fail(what + " " + HexOf(bytes, length) + ": decoded, but encoding it threw " + ex.GetType().Name + " " + ex.Message);
                        return e;
                    }
                    string want = m.Type == RoomMsg.Roster ? RosterWithoutBoms(bytes, length) : HexOf(bytes, length);
                    if (Hex(again) != want)
                        Fail(what + " " + HexOf(bytes, length) + ": decoded, but encodes to " + Hex(again));
                    return e;
                }
                // Every cut of every vector: only MALFORMED.
                foreach (byte[] v in vectors)
                {
                    for (int len = 0; len < v.Length; len++)
                    {
                        cuts++;
                        MatchDecodeError e = Check(v, len, "cut");
                        if (e != MatchDecodeError.Malformed) Fail("a vector cut to " + S(len) + " of " + S(v.Length) + " bytes: " + e.ToString() + ", not MALFORMED");
                    }
                }
                // The vectors with bytes changed (a count, a kind, a length, a field), and longer or shorter after it.
                var buf = new byte[1024];
                for (int round = 0; round < 30000; round++)
                {
                    byte[] v = vectors[r.Below(vectors.Count)];
                    int length = v.Length;
                    Array.Copy(v, buf, length);
                    int changes = 1 + r.Below(3);
                    for (int i = 0; i < changes; i++) buf[1 + r.Below(length - 1)] = r.Byte();
                    // Now and then a YOUR STATE f32 that is not finite (an infinity, a quiet or a signalling NaN).
                    if (v[0] == RoomMsg.Snapshot && r.Below(8) == 0)
                    {
                        uint bits = NotFiniteBits[r.Below(NotFiniteBits.Length)];
                        int at = MatchProtocol.SnapshotMeAt + 4 * r.Below(6);
                        for (int k = 0; k < 4; k++) buf[at + k] = (byte)(bits >> 8 * k);
                    }
                    if (r.Below(8) == 0) length = Math.Max(0, Math.Min(buf.Length, length + r.Below(33) - 16));
                    Check(buf, length, "changed");
                }
                // Random bytes: a type of the room's (or a neighbour of one) in byte 0, half the time the size its
                // layout wants when it has one.
                for (int round = 0; round < 30000; round++)
                {
                    byte type = (byte)(0x80 + r.Below(11));
                    int fixedSize = MatchProtocol.FixedBytes(type);
                    int length = fixedSize > 0 && r.Below(2) == 0 ? fixedSize : r.Below(r.Below(4) == 0 ? buf.Length : 64);
                    for (int i = 0; i < length; i++) buf[i] = r.Byte();
                    if (length > 0) buf[0] = r.Below(16) == 0 ? r.Byte() : type;
                    if (length > 1 && type == RoomMsg.Welcome && r.Below(2) == 0) buf[1] = MatchProtocol.Proto;
                    Check(buf, length, "random");
                }
            }
            // The vectors are read on this thread (the test's context), the fuzz runs on its own.
            var worker = new Thread(() =>
            {
                try
                {
                    Fuzz();
                }
                catch (Exception ex)
                {
                    Fail("the fuzz itself threw " + ex);
                }
            }) { IsBackground = true, Name = "MatchCodec fuzz" };
            worker.Start();
            bool finished = worker.Join(TimeSpan.FromSeconds(120));
            Assert.That(finished, Is.True, "the fuzz did not end within 120 s: a decode hangs");
            Assert.That(failures, Is.Empty);
            int vectorBytes = 0;
            foreach (byte[] v in vectors) vectorBytes += v.Length;
            Assert.That(cuts, Is.EqualTo(vectorBytes));
            TestContext.WriteLine("fuzz: " + S(cuts) + " cuts, " + S(accepted) + " accepted (" + S(notFinite) + " with a float that is not finite), " + S(refused) + " refused");
            Assert.That(accepted, Is.GreaterThan(5000));
            Assert.That(refused, Is.GreaterThan(5000));
            Assert.That(notFinite, Is.GreaterThan(100), "snapshots with a float that is not finite");
            foreach (MatchDecodeError e in new[] { MatchDecodeError.Malformed, MatchDecodeError.UnknownType, MatchDecodeError.BadVersion })
                Assert.That(refusedFor.ContainsKey(e), Is.True, "no " + e.ToString() + " in the fuzz");
        }

        // --- zero allocations per snapshot -------------------------------------------------------------------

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

        [Test, Category("NotOnThePhone")]   // (IL2CPP counts no thread's allocations)
        public void ASnapshotAndEveryOtherRoomMessageAllocateNothing()
        {
            // What the room sends 20 to 30 times a second (SNAPSHOT), every second (PING) and on each change (ROSTER
            // with the same names, ROUND, ...) is read into one reused MatchRoomMessage, and a test's room writes its
            // messages into a kept buffer: no garbage.
            var m = new MatchRoomMessage();
            var frames = new List<byte[]>();
            foreach (MatchVector v in RoomMessages()) frames.Add(v.Bytes);
            byte[] refused = (byte[])Message("snapshot").Bytes.Clone();
            refused[refused.Length - 8] = 99;   // the last event's kind (a NOISE: 1 + 7 bytes): a kind v1 does not have
            Assert.That(Decode(refused), Is.EqualTo(MatchDecodeError.Malformed));
            var room = new MatchRoomMessage();
            Assert.That(MatchCodec.DecodeRoom(Message("snapshot").Bytes, room), Is.EqualTo(MatchDecodeError.None));
            var roomRoster = new MatchRoomMessage();
            Assert.That(MatchCodec.DecodeRoom(Message("roster").Bytes, roomRoster), Is.EqualTo(MatchDecodeError.None));
            var out1 = new byte[512];
            int failures = 0;
            Action tick = () =>
            {
                foreach (byte[] f in frames)
                    if (MatchCodec.DecodeRoom(f, m) != MatchDecodeError.None) failures++;
                if (MatchCodec.DecodeRoom(refused, m) != MatchDecodeError.Malformed) failures++;
                room.Snapshot.Tick++;
                if (MatchCodec.EncodeRoom(room, out1) != 190) failures++;
                if (MatchCodec.EncodeRoom(roomRoster, out1) != 45) failures++;
            };
            // The counter counts on this runtime (else a 0 below would prove nothing).
            long probe = Allocated(() => sink = new byte[1024], 4);
            if (probe >= 4 * 1024)
            {
                Assert.That(Allocated(tick, 1000), Is.EqualTo(0), "bytes allocated by 1000 rounds of every room message");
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
                Assert.That(() => { for (int i = 0; i < 1000; i++) tick(); }, UnityEngine.TestTools.Constraints.ConstraintExtensions.AllocatingGCMemory(Is.Not), "1000 rounds of every room message");
#else
                Assert.Fail("GC.GetAllocatedBytesForCurrentThread counted " + S(probe) + " of 4096 bytes on this runtime");
#endif
            }
            Assert.That(failures, Is.EqualTo(0));
            // The roster's names came back as the very strings of the first decode.
            Assert.That(MatchCodec.DecodeRoom(Message("roster").Bytes, m), Is.EqualTo(MatchDecodeError.None));
            string first = m.Roster.Players[1].Name;
            Assert.That(MatchCodec.DecodeRoom(Message("roster").Bytes, m), Is.EqualTo(MatchDecodeError.None));
            Assert.That(ReferenceEquals(m.Roster.Players[1].Name, first), Is.True);
        }
    }
}
