// unet lane: Assets/WolfArena/Scripts/Net.Protocol/Match/MatchTold.cs, assembly WolfArena.Net.Protocol
// (engine-free). What the room tells a phone, as typed values in the game's units: every EVENTS kind of a SNAPSHOT
// (design/MATCH_SERVER.txt EVENTS and INTEREST on lane/matchsrv at 5678864, whose layouts are c59ec9c's;
// Tools/ported_from/unet.txt), and the room's WELCOME, ROSTER, ROUND, RESULT, KICK and ERROR as the match view tells
// them. MatchView raises each through its C# event of the same name.
//
// The room's numbers only: every field is a wire field turned into metres, radians, seconds or HP by MatchQuant, or a
// code of MatchProtocol. Nothing here is the phone's own reckoning of a hit, a damage, a death or a winner (the
// design's WHY AND WHAT: the room decides; a phone draws what it says). Tick is the SNAPSHOT that carried an event:
// it happened on a tick in (Tick - snap_every, Tick] (the room routes each tick's events and sends them with the next
// snapshot of its cadence: room.js _route, _snapHead).
using System;

namespace WolfArena.Net.Protocol.Match
{
    /// A handler of one kind of thing the match view tells (MatchView's events). The value is the view's: copy what
    /// you keep. A handler must not feed the view (OnMessage, Advance, Reset) from inside the call.
    public delegate void MatchHandler<T>(in T told) where T : struct;

    /// SHOT 1: a shot the room made, where its bullet stopped (a shotgun's first pellet) and what it met. To the shooter
    /// and to every phone that sees the shooter; when the fighter it met is one this phone is not sent (an enemy hidden
    /// from it), the room gives where the shot's line ends without that fighter (INTEREST): the tracer tells nothing of
    /// it. The others hear a NOISE instead.
    public struct MatchShot
    {
        public uint Tick;
        public byte Shooter;            // the slot
        public byte Weapon;             // weapon index (MatchProtocol.WeaponIds)
        public double X, Y, Z;          // the end point, metres (pos16)
        public ShotWhat What;           // what it met there
        /// Your own shot: its true end (the room's spread); your phone drew its own guess of it already (MatchOwnShot).
        public bool Mine;
    }

    /// The phone's own word, not the room's: a shot of the player's own as the prediction fires it on the input tick it goes out
    /// on (MatchClient.ShotPredicted), a round trip before the room's SHOT of it. It is a picture's cause only (the flash, the
    /// sound, the kick, the tracer): that it hit anything, or went at all, the room alone says.
    public struct MatchOwnShot
    {
        public uint Seq;                // the input tick
        public byte Weapon;             // weapon index (MatchProtocol.WeaponIds)
        public int Id;                  // 1, 2, .. in the order they were shown
        public MatchShotLine Line;      // what it was aimed with
    }

    /// HIT 2 (to the shooter: yours): your shot or frag took HP from a fighter, or a bullet of yours met a shield wall.
    /// The hit marker: only the room says a shot hit. A shot's damage to one fighter comes as its head part and its body
    /// part (two HITs, the outcome with the last), as fighter.gd's hit_landed does.
    public struct MatchHit
    {
        public uint Tick;
        public byte Victim;             // the fighter's slot, or the wall's id (Wall)
        public HitZone Zone;            // head, body (arms too) or limb; a wall's is body
        public double Damage;           // HP (hp10 / 10)
        public byte Flags;              // HitFlags

        /// The fighter went out (a wall: it broke).
        public bool Killed => (Flags & HitFlags.Killed) != 0;
        /// A standing fighter went down knocked (team modes).
        public bool Knocked => (Flags & HitFlags.Knocked) != 0;
        /// A knocked fighter was finished.
        public bool Finished => (Flags & HitFlags.Finished) != 0;
        public bool Wall => (Flags & HitFlags.Wall) != 0;
        public bool Headshot => !Wall && Zone == HitZone.Head;
    }

    /// HURT 3 (to the victim: yours): HP you lost and where it came from. The zone's damage comes once a second, summed
    /// (rules.js ZONE_TELL_S).
    public struct MatchHurt
    {
        public uint Tick;
        public HurtCause Cause;
        /// Radians, 0 .. 2 pi: the yaw that faces the source (the attacker; a frag's: where it went off), as a look's yaw
        /// (0 faces -Z). Only with HasSource: the zone, a fall and bleeding have none (0).
        public double Dir;
        public double Damage;           // HP
        public HitZone Zone;            // head, body, limb; Storm for the zone, Fall for a fall
        /// The source's slot; MatchProtocol.None when you cannot see it (and for the zone, a fall, bleeding).
        public byte From;

        public bool HasSource => Cause == HurtCause.Gun || Cause == HurtCause.Fists || Cause == HurtCause.Frag;
    }

    /// DOWN 4 (to everyone): a fighter knocked (team modes: its team still has someone up) or out. The kill feed.
    public struct MatchDown
    {
        public uint Tick;
        public byte Victim;
        /// Who did it (the kill's credit: a knocked fighter finished by nobody is its knocker's); MatchProtocol.None for
        /// nobody (the zone, a fall, bleeding out with no knocker, its own frag).
        public byte By;
        /// The weapon index; MatchProtocol.DownByFrag, DownByZone, DownByFall or DownByBleeding when no gun did it.
        public byte Weapon;
        public byte Flags;              // DownFlags
        /// You are the victim or the one who did it.
        public bool Mine;

        public bool Headshot => (Flags & DownFlags.Headshot) != 0;
        public bool Knocked => (Flags & DownFlags.Knocked) != 0;
        public bool Out => (Flags & DownFlags.Out) != 0;
        public bool ByNobody => By == MatchProtocol.None;
    }

    /// REVIVED 5 (to everyone): a knocked fighter stood up again.
    public struct MatchRevived
    {
        public uint Tick;
        public byte Slot;               // the one revived
        public byte By;                 // the teammate who did it
        /// You are the one revived or the one who revived.
        public bool Mine;
    }

    /// FRAG 6 (to everyone): a frag left a hand, from here at this speed; it is in the snapshots' frags from now on (by
    /// its id) until its BOOM.
    public struct MatchFragThrown
    {
        public uint Tick;
        public byte Id;
        /// The thrower's slot; MatchProtocol.None when you cannot see the thrower.
        public byte Thrower;
        public double X, Y, Z;          // metres (pos16)
        public double Vx, Vy, Vz;       // m/s (vel16)
    }

    /// BOOM 7 (to everyone): frag Id went off here. Its damage to you comes as a HURT, to others as your HITs.
    public struct MatchBoom
    {
        public uint Tick;
        public byte Id;
        public double X, Y, Z;
    }

    /// A shield wall standing: WALL 8 (MatchView.WallUp) and the view's table of them. It blocks bullets, sight and
    /// movement (your own too), so the view keeps it from the moment the room's word arrives.
    public struct MatchWall
    {
        public uint Tick;               // the snapshot that said it went up
        public byte Id;
        public byte Team;
        public double X, Y, Z;          // its foot, centre, metres
        public double Yaw;              // radians (yaw16)
        public int Hp;                  // whole HP (SHIELD MAX_HP 600 when it goes up)
    }

    /// WALL_HP 9 (to everyone): wall Id has this much HP left.
    public struct MatchWallHp
    {
        public uint Tick;
        public byte Id;
        public int Hp;
    }

    /// Why a wall left the view's table.
    public enum MatchWallGoneWhy : byte
    {
        /// The room's WALL_GONE: its HP ran out, or its 45 s did.
        Room = 0,
        /// A round began: the room takes every wall down then and says nothing (rules.js _nextRound).
        NewRound = 1,
        /// Its 45 s and a margin passed and no WALL_GONE came (a phone that was away missed it).
        Expired = 2,
    }

    /// WALL_GONE 10 (to everyone), or the view's own clearing of the table (Why).
    public struct MatchWallGone
    {
        public uint Tick;               // the snapshot that said it (a new round's or an expiry's: the newest snapshot then)
        public byte Id;
        public MatchWallGoneWhy Why;
    }

    /// NOISE 11 (to a phone that cannot see the one who made it, within hearing: 80 m for a shot, 10 m for running
    /// feet): only where, rounded to 2 m.
    public struct MatchNoise
    {
        public uint Tick;
        public NoiseWhat What;
        public double X, Y, Z;
    }

    /// WELCOME 0x81 as the view took it (MatchView.Welcomed).
    public struct MatchWelcomed
    {
        public MatchWelcome Welcome;
        /// Not the match's first WELCOME: a new socket took the slot back (RECONNECT).
        public bool Again;
        /// Its tick is behind the newest snapshot: the room restarted from its save (PERSISTENCE). The drawing starts
        /// again; whatever waited for it was told at once.
        public bool Restarted;
    }

    /// ROUND 0x86 in the game's units: the match's state (MatchView.Round and its RoundChanged event). The scores are the
    /// view's (MatchView.Score).
    public struct MatchRoundInfo
    {
        public MatchPhase Phase;
        public int Round;               // 1 ..; 0 in the lobby
        public uint PhaseStart;         // the tick the phase began
        public uint PhaseEnd;           // the tick it ends; 0: no set end
        public int Teams;               // how many scores
        public byte LastWinner;         // a team, MatchProtocol.Draw, or MatchProtocol.None (none yet)
        public byte Flags;              // RoundFlags
        public byte Gun;                // the round's gun (weapon index; MatchProtocol.None: not picked yet)
        public byte Picker;             // the slot that picks this round (MatchProtocol.None: nobody)
        public ushort PickMask;         // bit i: PICKABLE[i] may be picked now
        public double ZoneFromX, ZoneFromZ;     // metres: the zone's centre as stage 2 starts ...
        public double ZoneToX, ZoneToZ;         // ... and as it ends
        public double ZoneStartR;       // metres
        public double Stage2S;          // stage 2's seconds (90, or 120 in a squad)
        public uint FightStart;         // the zone's clock: elapsed = (tick - FightStart) / 60
        /// A round began since the ROUND before (this one is its PREP, or another round's: the phone was away for its
        /// PREP): the room took every shield wall down then.
        public bool NewRound;

        public bool Barriers => (Flags & RoundFlags.Barriers) != 0;
        public bool ZoneCloses => (Flags & RoundFlags.Zone) != 0;
        public bool MayPick(int weapon) => (uint)weapon < MatchProtocol.PickableCount && (PickMask & (1 << weapon)) != 0;
    }

    /// RESULT 0x89 as the view took it (MatchView.Ended): the room closes the socket 10 s later. The players' rows are
    /// the view's (MatchView.ResultPlayer).
    public struct MatchEnded
    {
        public byte Winner;             // a team; MatchProtocol.None for a draw or a void
        public ResultReason Reason;
        public uint Tick;
        public int Count;
        /// Your team won.
        public bool Won;

        public bool Void => Reason == ResultReason.Void;
        public bool Draw => Winner == MatchProtocol.None && Reason != ResultReason.Void;
    }

    /// KICK 0x87 (MatchView.Kicked): the room closes the socket with 4000 + Reason next.
    public struct MatchKicked
    {
        public MatchKick Reason;

        /// The reasons that also ban the account (after a valid HELLO): an honest phone never gets one.
        public bool Bans => MatchProtocol.IsBanReason(Reason);
    }

    /// ERROR 0x88 (MatchView.Refused): not fatal.
    public struct MatchRefused
    {
        public MatchErrorCode Code;
        public byte About;              // the type of the phone's message it is about (ClientMsg)
    }

    /// YOUR STATE in the game's units (MatchView.Me): the room's word on your fighter at the end of Tick. The prediction
    /// (STEP 2a) starts again from it; everything that is not movement (HP, ammo, items, timers) is shown from it.
    public struct MatchSelf
    {
        public uint Tick;
        public double X, Y, Z;          // the feet, metres
        public double Vx, Vy, Vz;       // m/s
        public double FloorNx, FloorNy, FloorNz;    // the floor's normal (0, 0, 0 off the floor)
        public MatchStance Stance;
        public byte Flags;              // MeFlags
        public double StanceLockS;      // no firing until the stance change ends
        /// Since your last shot, seconds; NaN: long ago (65535 ms on the wire).
        public double SinceShotS;
        public double Hp;
        public double KnockHp;          // team modes, while knocked
        public MatchKit Hand;
        public byte Gun;                // the kit's gun (weapon index; MatchProtocol.None: none yet)
        public int GunMag;
        /// The gun's reserve; -1: endless (the ammo rule).
        public int GunReserve;
        public int SideMag;
        public int SideReserve;         // -1: endless
        public double CooldownS;        // the weapon in hand, until it may fire
        public double ReloadS;          // reload left; 0: not reloading
        public double BloomDeg;
        public int Burst;               // shots in the current burst (the recoil's ramp)
        public int Medkits, Walls, Frags;
        public double HealS;            // the med kit's wind-up and heal left; 0: none
        public double ThrowS;           // until the frag leaves the hand; 0: none
        public double ReviveS;          // until the revive is done; 0: not reviving
        public double RecoilPitchDeg, RecoilYawDeg;     // the kick the room adds to your aim now (RECOIL)
        public double ZoneOutS;         // time outside the zone (its damage grows with it)
        /// The one you revive or who revives you; MatchProtocol.None.
        public byte Partner;
        public byte Extra;              // MeFlags.ExtraMovedByRoom, ExtraFlickSpent
        public double EyeM;             // how high you look and shoot from (FighterMotion.EaseEye)
        /// EyeM, or its stance's own height where the state does not say it (0).
        public double EyeUp => EyeM > 0 ? EyeM : Core.Rules.Motion.FighterMotion.EyeHeight((Core.Rules.Motion.Stance)(int)Stance);

        public bool OnFloor => (Flags & MeFlags.OnFloor) != 0;
        public bool Sprinting => (Flags & MeFlags.Sprinting) != 0;
        public bool Ads => (Flags & MeFlags.Ads) != 0;
        public bool Alive => (Flags & MeFlags.Alive) != 0;
        public bool Knocked => (Flags & MeFlags.Knocked) != 0;
        public bool Frozen => (Flags & MeFlags.Frozen) != 0;
        public bool HoldFire => (Flags & MeFlags.HoldFire) != 0;
        public bool AwaitingPick => (Flags & MeFlags.AwaitingPick) != 0;
        public bool Reloading => ReloadS > 0;
        public bool Healing => HealS > 0;
        /// A new round's spawn: do not smooth; the look turns to your side's spawn yaw with pitch 0.
        public bool MovedByRoom => (Extra & MeFlags.ExtraMovedByRoom) != 0;
        /// AIM ASSIST: your flick is spent (ASSIST is an ordinary shot until your look pauses and rises again).
        public bool FlickSpent => (Extra & MeFlags.ExtraFlickSpent) != 0;

        /// YOUR STATE's wire fields in these units.
        public static MatchSelf Of(in MatchMe m, uint tick) => new MatchSelf {
            Tick = tick,
            X = m.X, Y = m.Y, Z = m.Z,
            Vx = m.Vx, Vy = m.Vy, Vz = m.Vz,
            FloorNx = MatchQuant.NOf16(m.Fnx), FloorNy = MatchQuant.NOf16(m.Fny), FloorNz = MatchQuant.NOf16(m.Fnz),
            Stance = (MatchStance)m.Stance,
            Flags = m.Flags,
            StanceLockS = MatchQuant.SecondsOf16(m.StanceLock),
            SinceShotS = m.SinceShot == MatchProtocol.Ms16Max ? double.NaN : MatchQuant.SecondsOf16(m.SinceShot),
            Hp = MatchQuant.HpOf10(m.Hp),
            KnockHp = MatchQuant.HpOf10(m.KnockHp),
            Hand = (MatchKit)m.Hand,
            Gun = m.Gun,
            GunMag = m.GunMag,
            GunReserve = m.GunReserve == MatchProtocol.EndlessReserve ? -1 : m.GunReserve,
            SideMag = m.SideMag,
            SideReserve = m.SideReserve == MatchProtocol.EndlessReserve ? -1 : m.SideReserve,
            CooldownS = MatchQuant.SecondsOf16(m.Cooldown),
            ReloadS = MatchQuant.SecondsOf16(m.Reload),
            BloomDeg = m.Bloom / 1000.0,
            Burst = m.Burst,
            Medkits = m.Medkits,
            Walls = m.Walls,
            Frags = m.Frags,
            HealS = MatchQuant.SecondsOf16(m.Heal),
            ThrowS = MatchQuant.SecondsOf16(m.Throw),
            ReviveS = MatchQuant.SecondsOf16(m.Revive),
            RecoilPitchDeg = m.RecoilPitch / 100.0,
            RecoilYawDeg = m.RecoilYaw / 100.0,
            ZoneOutS = MatchQuant.SecondsOf16(m.ZoneOut),
            Partner = m.Partner,
            Extra = m.Extra,
            EyeM = m.Eye / 1000.0,
        };
    }
}
