// unet lane: Assets/WolfArena/Scripts/Net.Protocol/Match/MatchProtocol.cs, assembly WolfArena.Net.Protocol
// (engine-free). The match server's protocol v1 as its contract gives it: design/MATCH_SERVER.txt and the
// referee's own codec, server/match/src/core/codec.js (with the codes of rules.js and combat.js), on the Godot
// branch lane/matchsrv at c59ec9c (Tools/ported_from/unet.txt). Here: every message type both ways and its exact
// size, the INPUT buttons, the KICK reasons and their close codes, the ERROR codes, the phases, modes and events,
// the bits of every flag byte, the codes of the small fields, the rates and the limits. The proof is
// Goldens/Match/protocol_v1.json, made by the room's own codec (MatchProtocolTests reads every vector of it).
//
// Nothing here decides anything about a match: the room does (the design's WHY AND WHAT). The phone sends its
// inputs and draws what the room says; these are the numbers both sides read the bytes with.
using System;
using System.Collections.ObjectModel;
using WolfArena.Core.Rules.Combat;

namespace WolfArena.Net.Protocol.Match
{
    /// The phone's messages (CLIENT -> ROOM): byte 0 of the frame.
    public static class ClientMsg
    {
        public const byte Hello = 0x01;     // 6 + n: proto, numbers, the ticket; the first message, within 5 s
        public const byte Input = 0x02;     // 11 + 10 x count: 1 .. 8 consecutive ticks of stick, look, buttons
        public const byte Ping = 0x03;      // 5: the phone's own clock; the room answers PONG 0x85 at once
        public const byte Pong = 0x04;      // 5: the answer to the room's PING 0x84 (its server_time), at once
        public const byte Pick = 0x05;      // 2: the weapon index picked, in the PREP
        public const byte Ready = 0x06;     // 2: 0 / 1, in the LOBBY phase
        public const byte Leave = 0x07;     // 1: leaving for good (no reconnect; in a match it counts as a quit)
        public const byte Take = 0x08;      // 3: the thing on the ground asked for, by its number (THINGS 0x8b)
        public const byte Drop = 0x09;      // 2: what to put down (MatchDrop)
    }

    /// The room's messages (ROOM -> CLIENT): byte 0 of the frame.
    public static class RoomMsg
    {
        public const byte Welcome = 0x81;   // 28: who you are, the room's rates, D (TIMING) and its rules
        public const byte Snapshot = 0x82;  // every snap_every ticks: YOUR STATE, the others, frags, events
        public const byte Roster = 0x83;    // who is in the room; on join and on every change
        public const byte Ping = 0x84;      // 5: every second; answer with PONG 0x04 at once
        public const byte Pong = 0x85;      // 9: your PING's phone_time and the room's tick when it answered
        public const byte Round = 0x86;     // 34 + teams: the match's state; on join and on every change
        public const byte Kick = 0x87;      // 2: the reason; the room then closes with code 4000 + reason
        public const byte Error = 0x88;     // 3: not fatal (NOT_NOW, BAD_PICK) and the type it is about
        public const byte Result = 0x89;    // 8 + 8 x count: the end of the match; the socket closes 10 s later
        public const byte Bay = 0x8a;       // 6 + order + places: the big map's match alone: who is left, the water as told
        public const byte Things = 0x8b;    // 3 + 2 x gone + 11 x here: ... and what lies round your fighter, on every change
        public const byte Shop = 0x8c;      // 7 + 11 x men: a room with a counter alone (GUN COUNTER): your own team's
    }

    /// DROP 0x09's what.
    public enum MatchDrop : byte { Gun = 0, Medkit = 1, Wall = 2, Grenade = 3 }

    /// What a thing on the ground of the big map is (THINGS 0x8b).
    public enum MatchThingKind : byte { Gun = 0, Rounds = 1, Medkit = 2, Wall = 3, Grenade = 4, Vest = 5, Helmet = 6 }

    /// INPUT's buttons: one tick's u16. Bits 10-15 are 0 (a phone that sets one sends an impossible value).
    public static class MatchButtons
    {
        public const ushort Fire = 1 << 0;      // held: fire whenever the weapon in hand can (a tap is FIRE on one tick)
        public const ushort Ads = 1 << 1;       // held: the sight / scope is up
        public const ushort Jump = 1 << 2;      // pressed on this tick (do_jump; from a crouch or prone it stands up)
        public const ushort Sprint = 1 << 3;    // held (set_sprint, asked every tick like the HUD does)
        public const ushort Reload = 1 << 4;    // pressed
        public const ushort Heal = 1 << 5;      // pressed (use_medkit: starts a med kit, or stops the one going on)
        public const ushort Throw = 1 << 6;     // pressed: the frag leaves along the aim (the arc and the hold are UI)
        public const ushort Wall = 1 << 7;      // pressed: a shield wall goes up ahead now (quick_wall / wall_distance)
        public const ushort Revive = 1 << 8;    // held (team modes: revive the knocked teammate in reach)
        public const ushort Assist = 1 << 9;    // this tick's shot is the phone's drag headshot (AIM ASSIST)

        /// The presses: on one tick per press. The room keeps them from a tick that comes late (TIMING).
        public const ushort Presses = Jump | Reload | Heal | Throw | Wall;
        /// What the room repeats, with the stick, the look, hand and stance, for a tick that never came (TIMING).
        public const ushort Held = Fire | Ads | Sprint | Revive;
        /// Every bit v1 gives a meaning (codec.js BTN_KNOWN).
        public const ushort Known = 0x3ff;
    }

    /// KICK 0x87's reason. The room then closes the socket with the close code 4000 + reason
    /// (MatchProtocol.CloseCode). BAD_MESSAGE, TOO_BIG, FLOOD and IMPOSSIBLE after a valid HELLO also ban the
    /// account (ANTI-CHEAT b); no other reason ever does.
    public enum MatchKick : byte
    {
        None = 0,               // not a kick: a close code that is not 4000 + a reason
        BadVersion = 1,         // HELLO's proto is not the room's
        BadNumbers = 2,         // HELLO's numbers is not the room's
        BadTicket = 3,
        TicketExpired = 4,
        TicketUsed = 5,
        RoomFull = 6,
        RoomClosed = 7,         // over, void, or not made
        NoHello = 8,            // no HELLO within 5 s of opening the socket
        BadMessage = 9,         // a second HELLO, a text frame, a message that does not decode, a type a phone never sends
        TooBig = 10,            // a message over the limit (96 bytes; HELLO 1030)
        Flood = 11,             // 160 messages dropped by the socket's bucket within 10 s
        Replaced = 12,          // the same player joined on another socket
        Idle = 13,              // nothing for 10 s
        Restarted = 14,         // the room restarted and could not resume
        Left = 15,              // your LEAVE, done
        Impossible = 16,        // inputs no honest phone sends (ANTI-CHEAT b)
        SlowLine = 17,          // the way to the room takes too long for a paid match right now (no ban: another try is fine)
    }

    /// ERROR 0x88's code. Not fatal. MALFORMED and UNKNOWN_TYPE are not sent in v1: such a message closes the
    /// socket instead (KICK BAD_MESSAGE).
    public enum MatchErrorCode : byte
    {
        Malformed = 1,
        UnknownType = 2,
        NotNow = 3,             // wrong phase, or not yours
        BadPick = 4,            // not offered, or on cooldown
    }

    /// Why bytes are not a message of v1 (codec.js ProtoError's code): the receiver refuses them.
    public enum MatchDecodeError : byte
    {
        None = 0,
        Malformed = 1,          // a length, count or string that is not the layout's (nothing missing, nothing trailing)
        UnknownType = 2,        // byte 0 is no message of that direction
        BadVersion = 3,         // a HELLO or WELCOME of another protocol (byte 1 is the version in every version)
    }

    /// ROUND's phase (and SNAPSHOT byte 10).
    public enum MatchPhase : byte
    {
        Lobby = 0,
        Prep = 1,
        Fight = 2,
        Break = 3,
        End = 4,
        Void = 5,
    }

    /// WELCOME's mode.
    public enum MatchMode : byte
    {
        Solo = 1,               // 1 v 1 LONE WOLF
        Duo = 2,                // 2 v 2
        Squad = 3,              // 4 v 4
        Br = 4,                 // up to 100 (after the load test)
    }

    /// An event's kind byte inside a SNAPSHOT (EVENTS); MatchProtocol.EventBytes gives each one's size.
    public enum MatchEventKind : byte
    {
        Shot = 1,
        Hit = 2,
        Hurt = 3,
        Down = 4,
        Revived = 5,
        Frag = 6,
        Boom = 7,
        Wall = 8,
        WallHp = 9,
        WallGone = 10,
        Noise = 11,
    }

    /// YOUR STATE's flags (SNAPSHOT, YOUR STATE +31).
    public static class MeFlags
    {
        public const byte OnFloor = 1 << 0;
        public const byte Sprinting = 1 << 1;
        public const byte Ads = 1 << 2;
        public const byte Alive = 1 << 3;
        public const byte Knocked = 1 << 4;
        public const byte Frozen = 1 << 5;          // may not move
        public const byte HoldFire = 1 << 6;        // may move, not shoot or use items: the prep
        public const byte AwaitingPick = 1 << 7;
        /// YOUR STATE +71, bit 0: moved by the room (a new round's spawn): do not smooth, and turn the look to your
        /// side's spawn yaw with pitch 0. Bit 1 (the design at 5678864, AIM ASSIST): your flick is spent. Bits 2-7 are 0.
        public const byte ExtraMovedByRoom = 1 << 0;
        public const byte ExtraFlickSpent = 1 << 1;
    }

    /// The flags of another fighter in a SNAPSHOT (its +10, u16). Bits 14-15 are 0.
    public static class OtherFlags
    {
        public const ushort StanceMask = 0x3;       // bits 0-1: the stance (MatchStance)
        public const ushort Sprinting = 1 << 2;
        public const ushort Ads = 1 << 3;
        public const ushort OnFloor = 1 << 4;
        public const ushort Reloading = 1 << 5;
        public const ushort Healing = 1 << 6;
        public const ushort Throwing = 1 << 7;
        public const ushort Knocked = 1 << 8;
        public const ushort Reviving = 1 << 9;
        public const ushort Dead = 1 << 10;
        public const ushort Fired = 1 << 11;        // fired since the last snapshot
        public const ushort Seen = 1 << 12;         // 0: a teammate behind cover
        public const ushort MovedByRoom = 1 << 13;  // do not smooth
        public const ushort RoundsLeft = 1 << 14;   // with Reloading: in the magazine he changes (the short reload)
    }

    /// SNAPSHOT byte 9: the room's queue of your input ticks (TIMING).
    public static class QueueFlags
    {
        public const byte CountMask = 0x1f;         // bits 0-4: your input ticks waiting at the room (keep it near 2)
        public const byte Late = 1 << 5;            // some of your ticks came late since the last snapshot
        public const byte Early = 1 << 6;           // some came early
    }

    /// WELCOME byte 21: the room's rules (rules.js RULE_FLAG).
    public static class RuleFlags
    {
        public const byte Ammo = 1 << 0;            // endless reserve
        public const byte Walls = 1 << 1;           // endless
        public const byte Frags = 1 << 2;           // endless
        public const byte Throw = 1 << 3;           // walls and frags at all
        public const byte Zone = 1 << 4;            // it closes
        public const byte Aim = 1 << 5;             // assist allowed
    }

    /// ROUND's flags (rules.js ROUND_FLAG).
    public static class RoundFlags
    {
        public const byte Barriers = 1 << 0;        // the spawn barriers are up
        public const byte Zone = 1 << 1;            // the zone closes this round
    }

    /// A ROSTER player's flags.
    public static class RosterFlags
    {
        public const byte Connected = 1 << 0;
        public const byte Ready = 1 << 1;
        public const byte Left = 1 << 2;            // left for good
    }

    /// HIT's flags (combat.js HIT_FLAG).
    public static class HitFlags
    {
        public const byte Killed = 1 << 0;
        public const byte Knocked = 1 << 1;
        public const byte Finished = 1 << 2;
        public const byte Wall = 1 << 3;            // it was a wall (the victim byte is then its id)
    }

    /// DOWN's flags (rules.js DOWN_FLAG).
    public static class DownFlags
    {
        public const byte Headshot = 1 << 0;
        public const byte Knocked = 1 << 1;
        public const byte Out = 1 << 2;
    }

    /// A RESULT player's flags.
    public static class ResultFlags
    {
        public const byte Left = 1 << 0;            // left before the end
    }

    /// The kit index (the weapon in hand): INPUT's hand, YOUR STATE's hand (Weapons.GUN, FISTS, SIDE).
    public enum MatchKit : byte
    {
        Gun = 0,                // the round's gun
        Fists = 1,
        Side = 2,               // the sidearm
    }

    /// A stance: INPUT's, YOUR STATE's, others' flags bits 0-1.
    public enum MatchStance : byte
    {
        Stand = 0,
        Crouch = 1,
        Prone = 2,
    }

    /// HIT's and HURT's zone (combat.js ZONE). The design names 0 .. 2 for HIT; HURT also carries the safe
    /// zone's damage (3) and a fall's (4), as combat.js takeDamage tells them.
    public enum HitZone : byte
    {
        Head = 0,
        Body = 1,               // arms too
        Limb = 2,               // legs and feet
        Storm = 3,              // the safe zone's damage (HURT only)
        Fall = 4,               // a fall (HURT only)
    }

    /// HURT's cause (combat.js CAUSE).
    public enum HurtCause : byte
    {
        Gun = 0,
        Fists = 1,
        Frag = 2,
        Zone = 3,
        Fall = 4,
        Bleeding = 5,
    }

    /// SHOT's "what it met" (combat.js WHAT).
    public enum ShotWhat : byte
    {
        Nothing = 0,            // nothing in range
        Map = 1,
        Wall = 2,               // a shield wall
        Fighter = 3,
    }

    /// NOISE's "what".
    public enum NoiseWhat : byte
    {
        Gunshot = 0,
        Footsteps = 1,
    }

    /// RESULT's reason (rules.js RESULT_REASON).
    public enum ResultReason : byte
    {
        RoundsWon = 0,
        OtherSideLeft = 1,
        Void = 2,               // restart, nobody came
    }

    /// WELCOME's gun mode (rules.js GUN_MODE).
    public enum GunMode : byte
    {
        Pick = 0,
        Fixed = 1,
        Random = 2,
        Counter = 3,            // guns and armour are bought before every round (GUN COUNTER: SHOP 0x8c)
    }

    /// Protocol v1's numbers: versions, sizes, rates, limits and the close codes.
    public static class MatchProtocol
    {
        // ------------------------------------------------------------------------------------- versions

        /// PROTO: this protocol. HELLO and WELCOME carry it at byte 1; a layout never changes inside a version.
        public const byte Proto = 1;

        /// NUMBERS: weapons.gd's NUMBERS_V (the numbers that decide a hit) the phone is built with (the combat
        /// lane's Weapons.NUMBERS_V); HELLO carries it and the room refuses another (KICK BAD_NUMBERS). The room's
        /// generated table says 2 (server/match/src/core/gen/weapons.js); a new gun is a new NUMBERS.
        public const ushort Numbers = Weapons.NUMBERS_V;

        /// WELCOME's map: 1 CARGO CAGE (map_builder.gd); every map's number: Core.Rules.Map.Maps.
        public const byte MapCargoCage = 1;

        // ------------------------------------------------------------------------------------- the weapon byte

        /// The weapon index (one byte wherever a weapon is named): weapons.gd's PICKABLE in its order, then the
        /// sidearm, then the fists (the room's WEAPON_IDS for NUMBERS 2). 255 is none.
        public static readonly ReadOnlyCollection<string> WeaponIds = Array.AsReadOnly(new[] {
            "ar", "smg", "lever", "sg", "pistol", "sniper", "ak", "groza", "bizon", "m1917", "sks", "kar98k",
            "sidearm", "fists" });
        public const int PickableCount = 12;            // ROUND's pick mask has one bit per pickable gun
        public const byte WeaponSidearm = 12;
        public const byte WeaponFists = 13;

        /// 255 wherever a byte names a slot, a team, a weapon or a partner: none.
        public const byte None = 255;
        /// ROUND's last winner when the round was a draw; RESULT's winner is None for a draw or a void.
        public const byte Draw = 254;
        /// DOWN's weapon byte when no gun did it (rules.js DOWN_BY).
        public const byte DownByFrag = 254;
        public const byte DownByZone = 253;
        public const byte DownByFall = 252;
        public const byte DownByBleeding = 251;
        /// SNAPSHOT's ack_seq before the room stepped any of your inputs.
        public const uint NoSeq = 0xFFFFFFFF;
        /// An ms16's cap: YOUR STATE's "since your last shot" when it was long ago.
        public const ushort Ms16Max = 65535;
        /// YOUR STATE's gun or sidearm reserve when it is endless (the ammo rule).
        public const ushort EndlessReserve = 65535;

        // ------------------------------------------------------------------------------------- sizes (bytes)

        public const int HelloHeadBytes = 6;            // + the ticket
        public const int InputHeadBytes = 11;           // + TickBytes x count
        public const int TickBytes = 10;                // one INPUT tick
        public const int PingBytes = 5;                 // PING both ways, and the phone's PONG
        public const int PickBytes = 2;
        public const int ReadyBytes = 2;
        public const int LeaveBytes = 1;
        public const int TakeBytes = 3;
        public const int DropBytes = 2;
        public const int WelcomeBytes = 28;
        public const int SnapshotHeadBytes = 11;        // type, tick, ack_seq, queue, phase
        public const int MeBytes = 74;                  // YOUR STATE, from byte 11
        public const int OtherBytes = 14;               // each other fighter
        public const int FragBytes = 7;                 // each frag in the air
        public const int RosterPlayerBytes = 5;         // slot, team, flags, the two lengths; + name + outfit
        public const int RoomPongBytes = 9;
        public const int RoundHeadBytes = 34;           // + one byte per team
        public const int KickBytes = 2;
        public const int ErrorBytes = 3;
        public const int ResultHeadBytes = 8;           // + ResultPlayerBytes x count
        public const int ResultPlayerBytes = 8;
        public const int BayHeadBytes = 9;              // + a byte for each place of the water's order told, one for each slot's place
        public const int ThingsHeadBytes = 3;           // + ThingGoneBytes x gone + ThingBytes x here
        public const int ThingGoneBytes = 2;
        public const int ThingBytes = 11;               // id u16, kind, gun, count, pos16 x3
        public const int BayFields = 9;                 // the places the water can take: the most a BAY's order holds

        /// Where SNAPSHOT's YOUR STATE starts, and its count of others (after YOUR STATE).
        public const int SnapshotMeAt = 11;
        public const int SnapshotOthersAt = 85;

        public static int HelloBytes(int ticketLength) => HelloHeadBytes + ticketLength;
        public static int InputBytes(int ticks) => InputHeadBytes + TickBytes * ticks;
        /// 11 + 74 + 1 + 14 x others + 1 + 7 x frags + 1 + the events (each its kind byte and EventBytes).
        public static int SnapshotBytes(int others, int frags, int eventBytes) =>
            SnapshotHeadBytes + MeBytes + 1 + OtherBytes * others + 1 + FragBytes * frags + 1 + eventBytes;
        /// 0x83, the count, then per player its 5 bytes, its name and its outfit (each at most MaxName bytes).
        public static int RosterBytes(int players, int nameAndOutfitBytes) => 2 + RosterPlayerBytes * players + nameAndOutfitBytes;
        public static int RoundBytes(int teams) => RoundHeadBytes + teams;
        public static int ResultBytes(int players) => ResultHeadBytes + ResultPlayerBytes * players;
        public static int BayBytes(int order, int places) => BayHeadBytes + order + places;
        public static int ThingsBytes(int gone, int here) => ThingsHeadBytes + ThingGoneBytes * gone + ThingBytes * here;

        /// The bytes after an event's kind byte; -1 for a kind v1 does not have (a SNAPSHOT with one is malformed).
        public static int EventBytes(byte kind)
        {
            switch ((MatchEventKind)kind)
            {
                case MatchEventKind.Shot: return 9;         // shooter, weapon, end point pos16 x3, what it met
                case MatchEventKind.Hit: return 5;          // victim (or wall id), zone, hp10 damage, flags
                case MatchEventKind.Hurt: return 6;         // cause, direction to the source, hp10 damage, zone, source
                case MatchEventKind.Down: return 4;         // victim, by, weapon, flags
                case MatchEventKind.Revived: return 2;      // slot, by
                case MatchEventKind.Frag: return 14;        // id, thrower, pos16 x3, vel16 x3
                case MatchEventKind.Boom: return 7;         // frag id, pos16 x3
                case MatchEventKind.Wall: return 12;        // id, team, pos16 x3 (its foot, centre), yaw16, u16 hp
                case MatchEventKind.WallHp: return 3;       // id, u16 hp
                case MatchEventKind.WallGone: return 1;     // id
                case MatchEventKind.Noise: return 7;        // what, pos16 x3 rounded to 2 m
                default: return -1;
            }
        }

        /// The exact size of a message whose layout has no count and no string; 0 for one that has (HELLO, INPUT,
        /// SNAPSHOT, ROSTER, ROUND, RESULT, BAY, THINGS) and for a byte that is no type of v1.
        public static int FixedBytes(byte type)
        {
            switch (type)
            {
                case ClientMsg.Ping: return PingBytes;
                case ClientMsg.Pong: return PingBytes;
                case ClientMsg.Pick: return PickBytes;
                case ClientMsg.Ready: return ReadyBytes;
                case ClientMsg.Leave: return LeaveBytes;
                case ClientMsg.Take: return TakeBytes;
                case ClientMsg.Drop: return DropBytes;
                case RoomMsg.Welcome: return WelcomeBytes;
                case RoomMsg.Ping: return PingBytes;
                case RoomMsg.Pong: return RoomPongBytes;
                case RoomMsg.Kick: return KickBytes;
                case RoomMsg.Error: return ErrorBytes;
                default: return 0;
            }
        }

        /// A type the phone sends (0x01 .. 0x09); anything else from a phone is UNKNOWN_TYPE to the room.
        public static bool IsClientType(byte type) => type >= ClientMsg.Hello && type <= ClientMsg.Drop;

        /// A type the room sends (0x81 .. 0x8c); anything else from the room is UNKNOWN_TYPE to the phone.
        public static bool IsRoomType(byte type) => type >= RoomMsg.Welcome && type <= RoomMsg.Shop;

        // ------------------------------------------------------------------------------------- limits

        public const int MaxInputTicks = 8;             // INPUT's count is 1 .. 8
        public const int MinTicket = 1;                 // HELLO's ticket: 1 .. 1024 printable ASCII bytes
        public const int MaxTicket = 1024;
        /// ROSTER's name and outfit id, bytes. The design calls the outfit id ASCII; the room's codec.js reads and
        /// writes both as UTF-8 (str8), and so does MatchCodec.
        public const int MaxName = 24;
        /// The most items a list can have: its count is one byte (SNAPSHOT's others, frags and events, ROSTER's and
        /// RESULT's players, ROUND's scores). A decoded message keeps room for this many in each list.
        public const int MaxItems = 255;
        public const int MaxClientBytes = 96;           // every phone message but HELLO; bigger is KICK TOO_BIG
        public const int MaxHelloBytes = HelloHeadBytes + MaxTicket;   // 1030

        /// A byte a ticket may have: printable ASCII (0x20 .. 0x7e), as wa-api gives it.
        public static bool IsTicketByte(byte b) => b >= 0x20 && b <= 0x7e;

        public const int HelloWithinMs = 5000;          // HELLO within 5 s of opening the socket, or KICK NO_HELLO
        public const int IdleMs = 10000;                // a socket silent for 10 s: KICK IDLE
        public const int ReconnectMs = 30000;           // a dropped player's slot is held 30 s for its ticket
        public const int ResultCloseMs = 10000;         // the room closes the socket 10 s after RESULT (rules.js END_S)
        public const int TicketMaxLifeS = 120;          // a ticket's expiry is at most 120 s ahead (TICKETS)

        /// The socket's message bucket at the room (LIMITS): 80 a second, 400 deep. An honest phone sends at most
        /// about 33 a second (30 INPUTs, a PONG, a PING).
        public const int BucketPerSecond = 80;
        public const int BucketDepth = 400;

        /// TIMING at the room: a tick 12 or more seqs past next_seq (or with 12 already queued) is early and
        /// dropped; a late tick's presses are kept when it is at most 30 ticks late.
        public const int EarlyTicks = 12;
        public const int LatePressTicks = 30;

        /// The values an INPUT tick may carry (LIMITS). Past these the room clamps and counts the tick as impossible
        /// (more than 30 such ticks in a match is KICK IMPOSSIBLE, a ban); inside them it clamps without counting.
        /// The pitch the room steps is PITCH_MIN .. PITCH_MAX, player.gd's (-70 .. 62 degrees: combat.js's PITCH_MIN
        /// and PITCH_MAX, gen/weapons.js's PLAYER numbers times DEG); a pitch more than 0.5 degree outside it is
        /// impossible. A stick longer than 1.01 (or a byte of -128) is impossible: the step cuts every stick to 1, as
        /// fighter.gd's limit_length, and the official client sends none longer (its quantising adds at most 0.006).
        /// A hand or a stance over 2 is impossible, and so is a reserved button bit (MatchButtons.Known). The radians
        /// are computed as combat.js and room.js compute them (DEG = pi / 180, the slack 0.5 x pi / 180), operation
        /// for operation.
        public const double PitchMinDeg = -70.0;
        public const double PitchMaxDeg = 62.0;
        public const double Deg = Math.PI / 180;
        public const double PitchMin = PitchMinDeg * Deg;
        public const double PitchMax = PitchMaxDeg * Deg;
        public const double PitchSlack = 0.5 * Math.PI / 180;
        public const double StickMax = 1.01;
        public const byte MaxHand = 2;                  // the kit index: 0 gun, 1 fists, 2 sidearm (MatchKit)
        public const byte MaxStance = 2;                // 0 stand, 1 crouch, 2 prone (MatchStance)
        /// More ticks with impossible values than this in a match is KICK IMPOSSIBLE (room.js LIMITS.BAD_VALUES).
        public const int ImpossibleTicks = 30;

        // ------------------------------------------------------------------------------------- rates

        /// TICK_HZ: the room steps the game 60 times a second (Godot's physics rate); tick n is n / 60 s after the
        /// room's clock started.
        public const int TickHz = 60;
        /// The largest room with the fast rates.
        public const int FastRatesUpTo = 8;

        /// WELCOME's snap_every: ticks between snapshots, 2 (30 a second) up to 8 players, 3 (20) above.
        public static int SnapEvery(int maxPlayers) => maxPlayers <= FastRatesUpTo ? 2 : 3;

        /// WELCOME's input_batch: ticks per INPUT, 2 (30 messages a second) up to 8 players, 4 (15) above.
        public static int InputBatch(int maxPlayers) => maxPlayers <= FastRatesUpTo ? 2 : 4;

        /// SNAPSHOT's interp_ticks in snapshot intervals: the others are drawn this many intervals behind the newest
        /// snapshot (design/MATCH_SERVER.txt SNAPSHOT; room.js INTERP_SNAPS, which the room's rewind counts on: LAG
        /// COMPENSATION).
        public const int InterpSnaps = 3;

        /// interp_ticks: the others are drawn 3 x snap_every ticks behind the newest snapshot (6 ticks, 100 ms, up to 8
        /// players; 9 ticks, 150 ms, above).
        public static int InterpTicks(int snapEvery) => InterpSnaps * snapEvery;

        // ------------------------------------------------------------------------------------- close codes

        /// The room's close code after a KICK: 4000 + the reason.
        public const int CloseCodeBase = 4000;

        public static int CloseCode(MatchKick reason) => CloseCodeBase + (int)reason;

        /// The KICK reason a close code carries (4001 .. 4255: 4000 + a reason byte, a newer room's included);
        /// None for any other code (1000 normal, 1006 the line dropped, ...).
        public static MatchKick KickOfCloseCode(int code) =>
            code > CloseCodeBase && code <= CloseCodeBase + 255 ? (MatchKick)(code - CloseCodeBase) : MatchKick.None;

        /// A reason v1 defines (1 .. 17).
        public static bool IsKnownKick(MatchKick reason) => reason >= MatchKick.BadVersion && reason <= MatchKick.SlowLine;

        /// The reasons that ban the account when they come after a valid HELLO (ANTI-CHEAT b): no honest phone
        /// ever earns one. Every other reason is a refusal or an ending, never a ban.
        public static bool IsBanReason(MatchKick reason) =>
            reason == MatchKick.BadMessage || reason == MatchKick.TooBig || reason == MatchKick.Flood || reason == MatchKick.Impossible;
    }
}
