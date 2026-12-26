// unet lane: Assets/WolfArena/Scripts/Net.Protocol/Match/MatchRoomMessage.cs, assembly WolfArena.Net.Protocol
// (engine-free). The room's messages of protocol v1 as the phone holds them once decoded (design/MATCH_SERVER.txt
// ROOM -> CLIENT and EVENTS; the room's codec.js SERVER, ME, OTHER, FRAG_POS and EVENT_LAYOUTS on lane/matchsrv at
// c59ec9c, Tools/ported_from/unet.txt). One MatchRoomMessage takes every decode in turn (MatchCodec.DecodeRoom): its
// parts and their lists are made once, each list with room for the most its one-byte count can give
// (MatchProtocol.MaxItems), so the 20 to 30 snapshots a second allocate nothing.
//
// Fields are the wire's integers under codec.js's names (MatchQuant turns them into metres, radians, seconds and
// HP; the flag bytes are MatchProtocol's MeFlags, OtherFlags, QueueFlags and the rest). A list holds the message's
// items in [0, its count); what lies past the count is left over from an earlier message and means nothing. Filled
// by hand, a MatchRoomMessage is also a message for MatchCodec.EncodeRoom (the rooms of the tests).
//
// These are the room's bytes, nothing more: the clock (STEP 1d), the prediction (STEP 2a), the others' buffer
// (STEP 2b) and the match view (STEP 2c) read them, and copy out what they keep before the next decode.
namespace WolfArena.Net.Protocol.Match
{
    /// WELCOME 0x81 (28 bytes): who you are in the room, its rates, the two halves of D (TIMING) and its rules.
    public struct MatchWelcome
    {
        public byte Proto;          // 1 (a WELCOME of another protocol is refused: BAD_VERSION)
        public ushort Numbers;      // the NUMBERS the room was made for
        public byte You;            // your slot
        public byte Team;           // your team
        public byte Mode;           // MatchMode
        public byte Map;            // Core.Rules.Map.Maps' number (1 CARGO CAGE: MatchProtocol.MapCargoCage)
        public byte TickHz;         // 60
        public byte SnapEvery;      // ticks between snapshots: 2 (30 a second) up to 8 players, 3 (20) above
        public byte InputBatch;     // ticks per INPUT the room wants: 2 or 4
        public byte MaxPlayers;
        public uint Tick;           // the room's tick now (the last it stepped)
        public uint NextSeq;        // the seq the room expects next from you (0 on a first join, more on a reconnect)
        public byte Rounds;         // rounds to win, 1 .. 7
        public byte RuleFlags;      // RuleFlags
        public ushort Hp;           // every fighter's health: 200, 150, 100 or 50
        public byte Speed;          // the speed rule, %
        public byte Jump;           // the jump rule, %
        public byte GunMode;        // GunMode
        public byte Gun;            // the fixed gun (weapon index)
    }

    /// YOUR STATE (SNAPSHOT bytes 11 .. 82, codec.js ME): your fighter at the end of the snapshot's tick, in full
    /// precision, for the prediction to start again from.
    public struct MatchMe
    {
        public float X, Y, Z;       // +0  f32: the feet (the capsule's bottom), metres
        public float Vx, Vy, Vz;    // +12 f32: the velocity, m/s
        public short Fnx, Fny, Fnz; // +24 n16: the floor's normal (0, 0, 0 off the floor)
        public byte Stance;         // +30 MatchStance
        public byte Flags;          // +31 MeFlags
        public ushort StanceLock;   // +32 ms16: no firing until the stance change ends
        public ushort SinceShot;    // +34 ms16: since your last shot (65535: long ago)
        public ushort Hp;           // +36 hp10
        public ushort KnockHp;      // +38 hp10: team modes, while knocked
        public byte Hand;           // +40 the kit index in hand (MatchKit)
        public byte Gun;            // +41 the kit's gun (weapon index; 255 none yet)
        public byte GunMag;         // +42 the gun's magazine
        public ushort GunReserve;   // +43 the gun's reserve (65535: endless)
        public byte SideMag;        // +45 the sidearm's magazine
        public ushort SideReserve;  // +46 the sidearm's reserve
        public ushort Cooldown;     // +48 ms16: of the weapon in hand, until it may fire
        public ushort Reload;       // +50 ms16: reload left (0: not reloading)
        public ushort Bloom;        // +52 of the weapon in hand, 1/1000 degree
        public byte Burst;          // +54 shots in the current burst (the recoil's ramp)
        public byte Medkits;        // +55
        public byte Walls;          // +56
        public byte Frags;          // +57
        public ushort Heal;         // +58 ms16: the med kit's wind-up and heal left (0: none)
        public ushort Throw;        // +60 ms16: until the frag leaves the hand (0: none)
        public ushort Revive;       // +62 ms16: until the revive is done (0: not reviving)
        public short RecoilPitch;   // +64 1/100 degree: the kick the room adds to your aim now (RECOIL)
        public short RecoilYaw;     // +66 1/100 degree
        public ushort ZoneOut;      // +68 ms16: the time outside the zone (its damage grows with it)
        public byte Partner;        // +70 the revive partner's slot: the one you revive, or who revives you (255 none)
        public byte Extra;          // +71 bit 0 (MeFlags.ExtraMovedByRoom): moved by the room, do not smooth
        public ushort Eye;          // +72 mm: how high you look and shoot from (FighterMotion.EaseEye)
    }

    /// Another fighter in a SNAPSHOT (14 bytes, codec.js OTHER): every teammate, and every enemy you may see.
    public struct MatchOther
    {
        public byte Slot;           // +0
        public short X, Y, Z;       // +1 pos16: the feet
        public ushort Yaw;          // +7 yaw16
        public sbyte Pitch;         // +9 pitch8
        public ushort Flags;        // +10 OtherFlags (bits 0-1 the stance)
        public byte Weapon;         // +12 the weapon in hand (weapon index)
        public byte Hp;             // +13 whole points, at most 255 (the knock hp while knocked)
    }

    /// A frag in the air (7 bytes, codec.js FRAG_POS): every one, seen or not.
    public struct MatchFrag
    {
        public byte Id;             // +0
        public short X, Y, Z;       // +1 pos16
    }

    /// One event of a SNAPSHOT (EVENTS, codec.js EVENT_LAYOUTS): Kind says which fields it has, in this order on
    /// the wire after its kind byte; every other field is 0.
    ///   SHOT 1      Shooter, Weapon, X Y Z (pos16: where the bullet stopped), What (ShotWhat)
    ///   HIT 2       Victim (the slot, or a wall's id), Zone (HitZone), Damage (hp10), Flags (HitFlags)
    ///   HURT 3      Cause (HurtCause), Dir (the direction to the source: yaw x 256 / 2 pi), Damage (hp10), Zone,
    ///               From (the source's slot; 255 when you cannot see it)
    ///   DOWN 4      Victim, By (255 nobody), Weapon (weapon index, or MatchProtocol.DownBy*), Flags (DownFlags)
    ///   REVIVED 5   Slot, By
    ///   FRAG 6      Id, Thrower (255 when you cannot see it), X Y Z (pos16), Vx Vy Vz (vel16)
    ///   BOOM 7      Id (the frag's), X Y Z (pos16)
    ///   WALL 8      Id, Team, X Y Z (pos16: the wall's foot, centre), Yaw (yaw16), Hp (u16)
    ///   WALL_HP 9   Id, Hp (u16)
    ///   WALL_GONE 10 Id
    ///   NOISE 11    What (NoiseWhat), X Y Z (pos16, rounded to 2 m)
    public struct MatchEvent
    {
        public byte Kind;           // MatchEventKind
        public byte Shooter;
        public byte Weapon;
        public short X, Y, Z;
        public byte What;
        public byte Victim;
        public byte Zone;
        public ushort Damage;
        public byte Flags;
        public byte Cause;
        public byte Dir;
        public byte From;
        public byte By;
        public byte Slot;
        public byte Id;
        public byte Thrower;
        public short Vx, Vy, Vz;
        public byte Team;
        public ushort Yaw;
        public ushort Hp;
    }

    /// SNAPSHOT 0x82 (11 + 74 + 1 + 14 x others + 1 + 7 x frags + 1 + events): every snap_every ticks.
    public sealed class MatchSnapshot
    {
        public uint Tick;           // the state below is the end of this tick
        public uint AckSeq;         // the last of your input seqs the room has stepped (MatchProtocol.NoSeq: none yet)
        public byte Queue;          // QueueFlags: your ticks waiting at the room (keep it near 2), late, early
        public byte Phase;          // MatchPhase
        public MatchMe Me;          // YOUR STATE

        public int OtherCount;
        public readonly MatchOther[] Others = new MatchOther[MatchProtocol.MaxItems];
        public int FragCount;
        public readonly MatchFrag[] Frags = new MatchFrag[MatchProtocol.MaxItems];
        public int EventCount;
        public readonly MatchEvent[] Events = new MatchEvent[MatchProtocol.MaxItems];

        /// Back to nothing decoded: every field 0, every list empty (its items stay where they are, unread).
        public void Clear()
        {
            Tick = 0;
            AckSeq = 0;
            Queue = 0;
            Phase = 0;
            Me = default;
            OtherCount = 0;
            FragCount = 0;
            EventCount = 0;
        }
    }

    /// One player of a ROSTER.
    public struct MatchRosterPlayer
    {
        public byte Slot;
        public byte Team;
        public byte Flags;          // RosterFlags
        public string Name;         // UTF-8 on the wire, at most 24 bytes
        public string Outfit;       // the outfit id, at most 24 bytes (UTF-8, as the room's codec reads it)
    }

    /// ROSTER 0x83: who is in the room; sent on join and on every change.
    public sealed class MatchRoster
    {
        public int Count;
        public readonly MatchRosterPlayer[] Players = new MatchRosterPlayer[MatchProtocol.MaxItems];

        /// Back to no player. The names past the count stay (unread): a ROSTER sent again with the same names takes
        /// the same strings and allocates nothing.
        public void Clear() => Count = 0;
    }

    /// ROUND 0x86 (34 + teams bytes): the match's state; sent on join and on every change.
    public sealed class MatchRound
    {
        public byte Phase;          // MatchPhase
        public byte Round;          // 1 ..; 0 in the lobby
        public uint PhaseStart;     // the tick the phase started
        public uint PhaseEnd;       // the tick it ends (0: no set end)
        public int Teams;           // how many Scores
        public readonly byte[] Scores = new byte[MatchProtocol.MaxItems];   // rounds won, by team
        public byte LastWinner;     // the last round's winner: a team, MatchProtocol.Draw, or 255 none yet
        public byte Flags;          // RoundFlags
        public byte Gun;            // the round's gun (weapon index; 255 not picked yet)
        public byte Picker;         // the slot that picks this round (255: nobody, the gun is fixed or drawn)
        public ushort PickMask;     // bit i: PICKABLE[i] may be picked now
        public short ZoneFromX, ZoneFromZ;  // pos16: the zone's centre at the start of stage 2
        public short ZoneToX, ZoneToZ;      // pos16: and at its end
        public ushort ZoneStartR;   // 1/16 m
        public ushort Stage2;       // stage 2's seconds (90 or 120)
        public uint FightStart;     // the zone's clock: elapsed = (tick - FightStart) / 60

        /// Back to nothing decoded: every field 0, no team.
        public void Clear()
        {
            Phase = 0;
            Round = 0;
            PhaseStart = 0;
            PhaseEnd = 0;
            Teams = 0;
            LastWinner = 0;
            Flags = 0;
            Gun = 0;
            Picker = 0;
            PickMask = 0;
            ZoneFromX = 0;
            ZoneFromZ = 0;
            ZoneToX = 0;
            ZoneToZ = 0;
            ZoneStartR = 0;
            Stage2 = 0;
            FightStart = 0;
        }
    }

    /// One player of a RESULT.
    public struct MatchResultPlayer
    {
        public byte Slot;
        public byte Team;
        public byte Kills;
        public byte Deaths;
        public ushort Damage;       // whole points dealt
        public byte Headshots;
        public byte Flags;          // ResultFlags
    }

    /// RESULT 0x89 (8 + 8 x players): the end of the match; the room closes the socket 10 s later.
    public sealed class MatchResult
    {
        public byte Winner;         // the winning team (255: a draw or void)
        public byte Reason;         // ResultReason
        public uint Tick;           // the end tick
        public int Count;
        public readonly MatchResultPlayer[] Players = new MatchResultPlayer[MatchProtocol.MaxItems];

        /// Back to nothing decoded.
        public void Clear()
        {
            Winner = 0;
            Reason = 0;
            Tick = 0;
            Count = 0;
        }
    }

    /// BAY 0x8a (6 + order + places): the state of a match on the big map, on join and on every change.
    public sealed class MatchBay
    {
        public byte Alive;          // how many are still in
        public byte Place;          // your own place, counted from the end; 0 while you are still in
        public byte Kills;          // how many you put out
        public byte Side = MatchProtocol.None;     // the gun in your second hand (None: none; its rounds: YOUR STATE)
        public byte Vest, Helmet;   // what you wear: 0 none, level 1 or 2
        public int OrderCount;      // the places under water or told to go, in their order; the later ones are nobody's to know
        public readonly byte[] Order = new byte[MatchProtocol.BayFields];
        public int PlaceCount;      // once the match is over: every slot's place (0: no such slot); before, none
        public readonly byte[] Places = new byte[MatchProtocol.MaxItems];

        /// Back to nothing decoded.
        public void Clear()
        {
            Alive = 0;
            Place = 0;
            Kills = 0;
            Side = MatchProtocol.None;
            Vest = Helmet = 0;
            OrderCount = 0;
            PlaceCount = 0;
        }
    }

    /// One thing on the ground, as a THINGS gives it.
    public struct MatchThing
    {
        public ushort Id;           // its number in this match, for TAKE 0x08
        public byte Kind;           // MatchThingKind
        public byte Gun;            // which gun (MatchProtocol.WeaponIds); 255 when it is none
        public byte Count;          // a gun's rounds in the magazine; how many of the others lie there together
        public short X, Y, Z;       // pos16, on the ground
    }

    /// THINGS 0x8b (3 + 2 x gone + 11 x here): what came into reach of your eyes or changed, and what is there no more.
    public sealed class MatchThings
    {
        public int GoneCount;
        public readonly ushort[] Gone = new ushort[MatchProtocol.MaxItems];
        public int HereCount;
        public readonly MatchThing[] Here = new MatchThing[MatchProtocol.MaxItems];

        /// Back to nothing decoded.
        public void Clear()
        {
            GoneCount = 0;
            HereCount = 0;
        }
    }

    /// A message of the room's (ROOM -> CLIENT), decoded: Type says which part holds it (codec.js decodeServer's
    /// object, by its names). A decode first clears every part, so only Type's part holds anything; a refused
    /// message leaves it all cleared (Type 0).
    public sealed class MatchRoomMessage
    {
        /// RoomMsg; 0 when nothing was decoded.
        public byte Type;

        /// WELCOME 0x81.
        public MatchWelcome Welcome;

        /// SNAPSHOT 0x82.
        public readonly MatchSnapshot Snapshot = new MatchSnapshot();

        /// ROSTER 0x83.
        public readonly MatchRoster Roster = new MatchRoster();

        /// PING 0x84: the room's server_time (ms), to send back in a PONG 0x04 at once. PONG 0x85: your PING's
        /// phone_time.
        public uint Time;

        /// PONG 0x85: the room's tick when it answered.
        public uint Tick;

        /// ROUND 0x86.
        public readonly MatchRound Round = new MatchRound();

        /// KICK 0x87: the reason (MatchKick); the room then closes the socket with 4000 + it.
        public byte Reason;

        /// ERROR 0x88: the code (MatchErrorCode) and the type of the message it is about. Not fatal.
        public byte Code;
        public byte About;

        /// RESULT 0x89.
        public readonly MatchResult Result = new MatchResult();

        /// BAY 0x8a and THINGS 0x8b: the big map's match alone.
        public readonly MatchBay Bay = new MatchBay();
        public readonly MatchThings Things = new MatchThings();
        /// SHOP 0x8c.
        public readonly MatchShop Shop = new MatchShop();

        /// Back to nothing decoded.
        public void Clear()
        {
            Type = 0;
            Welcome = default;
            Snapshot.Clear();
            Roster.Clear();
            Time = 0;
            Tick = 0;
            Round.Clear();
            Reason = 0;
            Code = 0;
            About = 0;
            Result.Clear();
            Bay.Clear();
            Things.Clear();
            Shop.Clear();
        }
    }
}
