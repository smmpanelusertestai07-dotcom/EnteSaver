// unet lane: Assets/WolfArena/Scripts/Net.Protocol/Match/MatchView.cs, assembly WolfArena.Net.Protocol (engine-free).
// The match as a phone knows it, for the hud, world and arena lanes to read: the room's messages (design/MATCH_SERVER.txt
// ROOM -> CLIENT, EVENTS, INTEREST and ROOM LIFECYCLE on lane/matchsrv at 5678864, whose layouts are c59ec9c's;
// Tools/ported_from/unet.txt) taken in, kept as state in the game's units, and every event told once as its typed C#
// event (MatchTold.cs), at the moment it belongs to on the phone's screen.
//
// WHAT IT KEEPS (the room's numbers only: the phone decides nothing): who you are and the room's rules (WELCOME), who is in
// the room (ROSTER), the round, the scores, the pick and the zone's numbers (ROUND), YOUR STATE (Me, MatchSelf), the
// others and the frags in the air drawn a little in the past (Others, MatchOthers: STEP 2b), the shield walls standing
// (from WALL, WALL_HP, WALL_GONE), the kills and deaths the DOWN events told and the damage your HITs told, the RESULT,
// the KICK. The zone's circle and the top clock come from ROUND's numbers as the room steps them (rules.js _zoneStep;
// the design: "the phone draws it from these"), worked out by the port's own round_rules.gd (Core.Rules.RoundRules:
// StageAt, StageLeft, ZoneT, ZoneRadiusAt, STAGE1_S, ZONE_FINAL_R), fed with ROUND's stage2_s and zone_start_r; the
// centre is lerped in double as rules.js does it (RoundRules.ZoneCenterAt's float32 is the Godot phones').
//
// TWO TIMES (a reading of ours: the design says when to draw the others, not when to tell an event). The others are
// drawn interp_ticks behind the newest snapshot (STEP 2b); your own fighter is drawn now (the prediction, STEP 2a). An
// event belongs to the one it shows:
// - AS IT ARRIVES (told inside OnMessage, in the room's order): what is about you or what your own movement needs now:
//   HIT and HURT (always yours), your own SHOT, a DOWN or a REVIVED that you are in, and WALL, WALL_HP, WALL_GONE (a
//   shield wall blocks your movement and your shots from the moment the room has it, so the table changes at once).
//   The room's WELCOME, ROSTER, ROUND, RESULT, KICK and ERROR are told as they arrive too.
// - WITH THE DRAWING (told inside Advance, on the frame whose drawing passes the snapshot that carried it, as the
//   others' "fired" flash is: MatchOthers): everything about the others: their SHOTs (the tracer leaves the shooter
//   drawn where it fired, on the frame of its muzzle flash), their DOWNs and REVIVEDs (the kill feed line comes as the
//   fighter is drawn falling), every FRAG and BOOM (in step with the frags drawn in the air), and NOISE (a hidden
//   enemy's sound keeps its place among the visible ones' shots). Never earlier than the drawing, and never lost: a
//   room that restarted (a new timeline) or a drawing that starts again tells what waited at once.
//
// THE WALLS. WALL puts one up (by its id), WALL_HP sets its HP, WALL_GONE takes it down. Two things the room does not
// say, which the view does itself: a ROUND that begins a round (its PREP: rules.js _nextRound takes every wall down
// without a word), or that says a round began while the phone was away (another round number), empties the table; and a
// wall whose 45 s (SHIELD.LIFETIME) and a margin of 2 s passed without its WALL_GONE leaves it (a phone that was away
// missed it). Each leaves with a WallGone that says why. A phone that joins or comes back is told of every wall that stands
// (an ordinary WALL with the HP it has left, also of those it was told of before) and of those that went, in its first
// snapshot (the design's RECONNECT): how long one still stands the room cannot say there, only when it goes.
//
// THE COUNTS. Kills and deaths by slot are counted from the DOWN events told (rules.js _out: a death for every fighter
// out, a kill for whoever the credit is when it is an enemy), and MyDamage sums your HITs on fighters: what this phone
// was told, so a phone that was away has missed some; RESULT's are the room's own. A phone that comes back is told the
// round's DOWNs from a little before its line went on, in the first snapshot after the WELCOME (the design's RECONNECT):
// one it had already is not told again.
//
// A NUMBER THAT IS NONE. YOUR STATE's place and speed are the wire's only floating-point numbers. The room writes none that
// is not finite (codec.js), and no fighter of its is further out than the others' places can say (512 m). A snapshot with
// such a number is not taken at all: the aim and the view are worked out from it, and there it would stay.
//
// HOW IT IS USED (the session, STEP 3b), with the phone time MatchOthers is given (the time a message arrived, else the
// frame's):
//   OnMessage(msg, now)        every room message as it is decoded (PING and PONG are the clock's: false)
//   Advance(now)               each frame, after the messages: the others drawn now and the events their drawing passed
//   the events (Shot, Hit, ...) a handler subscribes to; the state below for whatever a frame draws
//   Others.RenderTick          MatchInputSample.ViewTick
// Zero allocations per snapshot and per frame: every table is made once (the queue of events waiting for the drawing
// starts with room for 1024 and grows, by doubling, only in a burst no line makes).
using System;
using WolfArena.Core;
using WolfArena.Core.Rules;

namespace WolfArena.Net.Protocol.Match
{
    /// The match as the phone knows it (see the file's head).
    public sealed class MatchView
    {
        // ------------------------------------------------------------------------------------- numbers

        /// SHIELD.LIFETIME (the room's gen/weapons.js): a wall stands at most this long; the view drops one whose
        /// WALL_GONE did not come this much (and WallMarginS) after the snapshot that put it up.
        public const double WallLifeS = 45;
        public const double WallMarginS = 2;
        /// Room for events waiting for the drawing, at first.
        public const int FirstQueue = 1024;

        const int Ids = 256;                    // a slot, a team, a wall id: one byte

        struct Queued
        {
            public MatchEvent E;
            public uint Tick;
        }

        // ------------------------------------------------------------------------------------- state

        bool hasWelcome;
        MatchWelcome welcome;
        bool meFresh;                           // take the next YOUR STATE whatever its tick (a restarted room's)

        readonly MatchRosterPlayer[] roster = new MatchRosterPlayer[MatchProtocol.MaxItems];
        readonly short[] rosterIndex = new short[Ids];
        int rosterCount;

        bool hasRound;
        MatchRoundInfo round;
        readonly byte[] scores = new byte[MatchProtocol.MaxItems];
        double zoneEnd;                         // the tick the zone stood still at (+inf: it runs; -inf: the start circle)

        bool hasMe;
        MatchSelf me;

        readonly MatchWall[] walls = new MatchWall[Ids];
        readonly short[] wallIndex = new short[Ids];
        int wallCount;

        readonly int[] kills = new int[Ids];
        readonly int[] deaths = new int[Ids];
        // how each slot is down this round, told or waiting (0 up, 1 knocked, 2 out), and whether the next snapshot is the
        // first after a WELCOME (THE COUNTS)
        readonly byte[] down = new byte[Ids];
        bool back;

        bool hasEnded;
        MatchEnded end;
        readonly MatchResultPlayer[] result = new MatchResultPlayer[MatchProtocol.MaxItems];
        MatchKick kick;

        Queued[] drawn = new Queued[FirstQueue];
        int drawnHead, drawnCount;
        int forced;                             // the first `forced` waiting are told at the next Advance, drawn or not

        public MatchView()
        {
            for (int i = 0; i < Ids; i++) rosterIndex[i] = wallIndex[i] = -1;
            Reset();
        }

        // ------------------------------------------------------------------------------------- the events

        /// SNAPSHOT events (MatchTold.cs). As they arrive: Hit, Hurt, WallUp, WallHp, WallGone, and Shot, Down, Revived
        /// that are yours (Mine). With the drawing: the others' Shot, Down, Revived, every FragThrown, Boom and Noise.
        public event MatchHandler<MatchShot> Shot;
        public event MatchHandler<MatchHit> Hit;
        public event MatchHandler<MatchHurt> Hurt;
        public event MatchHandler<MatchDown> Down;
        public event MatchHandler<MatchRevived> Revived;
        public event MatchHandler<MatchFragThrown> FragThrown;
        public event MatchHandler<MatchBoom> Boom;
        public event MatchHandler<MatchWall> WallUp;
        public event MatchHandler<MatchWallHp> WallHp;
        public event MatchHandler<MatchWallGone> WallGone;
        public event MatchHandler<MatchNoise> Noise;

        /// The room's other messages, as they arrive (the view's state already holds them).
        public event MatchHandler<MatchWelcomed> Welcomed;
        public event Action RosterChanged;
        public event MatchHandler<MatchRoundInfo> RoundChanged;
        public event MatchHandler<MatchEnded> Ended;
        public event MatchHandler<MatchKicked> Kicked;
        public event MatchHandler<MatchRefused> Refused;
        /// The counter of this phone's team changed (GUN COUNTER: Shop).
        public event Action ShopTold;

        // ------------------------------------------------------------------------------------- readouts

        /// The others and the frags in the air, drawn a little in the past (STEP 2b); its RenderTick is the INPUT's view.
        public MatchOthers Others { get; } = new MatchOthers();

        /// A match on the big map: what the room told of it (Told is false in every other match).
        public readonly MatchBayTold Bay = new MatchBayTold();

        /// WELCOME: the newest (a reconnect's gives the same slot, team and rules).
        public bool HasWelcome => hasWelcome;
        public ref readonly MatchWelcome Welcome => ref welcome;
        /// Your slot and team; -1 before a WELCOME.
        public int Slot => hasWelcome ? welcome.You : -1;
        public int Team => hasWelcome ? welcome.Team : -1;
        public MatchMode Mode => (MatchMode)welcome.Mode;
        /// DUO, SQUAD and BR: knocks, revives and teammates.
        public bool TeamMode => hasWelcome && welcome.Mode != (byte)MatchMode.Solo;
        /// Every fighter's health at the start of a round (WELCOME's hp).
        public int MaxHp => welcome.Hp;
        /// A rule flag of WELCOME's (RuleFlags).
        public bool Rule(byte flag) => (welcome.RuleFlags & flag) != 0;

        /// ROSTER: the players in the room's order.
        public int RosterCount => rosterCount;
        public ref readonly MatchRosterPlayer Player(int i)
        {
            if ((uint)i >= (uint)rosterCount) throw new ArgumentOutOfRangeException(nameof(i));
            return ref roster[i];
        }

        public bool TryGetPlayer(int slot, out MatchRosterPlayer p)
        {
            int i = (uint)slot < Ids ? rosterIndex[slot] : -1;
            p = i >= 0 ? roster[i] : default;
            return i >= 0;
        }

        /// The name ROSTER gives a slot ("" when it gives none).
        public string NameOf(int slot) => TryGetPlayer(slot, out MatchRosterPlayer p) ? p.Name ?? "" : "";

        /// A slot's team: yours from WELCOME, the others' from ROSTER; -1 when not known.
        public int TeamOf(int slot)
        {
            if (hasWelcome && slot == welcome.You) return welcome.Team;
            return TryGetPlayer(slot, out MatchRosterPlayer p) ? p.Team : -1;
        }

        /// Another slot of your team.
        public bool IsMate(int slot) => slot != Slot && Team >= 0 && TeamOf(slot) == Team;

        /// ROUND: the newest, in the game's units; the scores by team.
        public bool HasRound => hasRound;

        /// The last SHOP: the counter of this phone's team as the room has it (Count 0: a room without one).
        public MatchShop Shop { get; } = new MatchShop();
        public ref readonly MatchRoundInfo Round => ref round;
        public MatchPhase Phase => round.Phase;
        public int Score(int team) => (uint)team < (uint)round.Teams ? scores[team] : 0;

        /// YOUR STATE: the newest snapshot's (the room's word on your fighter).
        public bool HasMe => hasMe;
        public ref readonly MatchSelf Me => ref me;

        /// The shield walls standing, in the order they went up.
        public int WallCount => wallCount;
        public ref readonly MatchWall Wall(int i)
        {
            if ((uint)i >= (uint)wallCount) throw new ArgumentOutOfRangeException(nameof(i));
            return ref walls[i];
        }

        public bool TryGetWall(int id, out MatchWall w)
        {
            int i = (uint)id < Ids ? wallIndex[id] : -1;
            w = i >= 0 ? walls[i] : default;
            return i >= 0;
        }

        /// The DOWN events told: a slot's kills (enemies it put out) and deaths (times it went out).
        public int Kills(int slot) => (uint)slot < Ids ? kills[slot] : 0;
        public int Deaths(int slot) => (uint)slot < Ids ? deaths[slot] : 0;
        /// The HP your HITs on fighters took (the HITs told).
        public double MyDamage { get; private set; }

        /// RESULT: the match is over (the socket closes 10 s later); its rows.
        public bool HasEnded => hasEnded;
        public ref readonly MatchEnded End => ref end;
        public ref readonly MatchResultPlayer ResultPlayer(int i)
        {
            if ((uint)i >= (uint)end.Count) throw new ArgumentOutOfRangeException(nameof(i));
            return ref result[i];
        }

        /// The KICK's reason; None until one came.
        public MatchKick Kick => kick;

        /// Events waiting for the drawing to pass their snapshot.
        public int Waiting => drawnCount;

        // Counts, for the tests and the report.
        public int Welcomes { get; private set; }
        public int Snapshots { get; private set; }
        /// Messages refused: a SNAPSHOT before any WELCOME, a WELCOME no drawing can run on.
        public int RefusedMessages { get; private set; }
        /// Events told: in all, as they arrived, with the drawing, and at once because the drawing started again.
        public long Told { get; private set; }
        public long ToldAsArrived { get; private set; }
        public long ToldWithDrawing { get; private set; }
        public long ToldAtRestart { get; private set; }
        /// WALL_HP and WALL_GONE for a wall the view does not have (it missed its WALL: away, or the wall's round ended).
        public int UnknownWalls { get; private set; }
        /// Walls the view dropped: a round began, or their life passed without a WALL_GONE.
        public int WallsCleared { get; private set; }
        public int WallsExpired { get; private set; }
        /// DOWNs left out: a comeback's first snapshot told them again.
        public int DownsAgain { get; private set; }
        /// Times the queue of events waiting for the drawing grew past its room.
        public int QueueGrown { get; private set; }

        // ------------------------------------------------------------------------------------- a match

        /// A new match: nothing kept, nothing waiting, every count 0. (The handlers stay.)
        public void Reset()
        {
            Others.Reset();
            hasWelcome = false;
            welcome = default;
            meFresh = false;
            for (int i = 0; i < rosterCount; i++) rosterIndex[roster[i].Slot] = -1;
            rosterCount = 0;
            hasRound = false;
            round = default;
            Array.Clear(scores, 0, scores.Length);
            zoneEnd = double.NegativeInfinity;
            hasMe = false;
            me = default;
            for (int i = 0; i < wallCount; i++) wallIndex[walls[i].Id] = -1;
            wallCount = 0;
            Array.Clear(kills, 0, Ids);
            Array.Clear(deaths, 0, Ids);
            Array.Clear(down, 0, Ids);
            back = false;
            DownsAgain = 0;
            MyDamage = 0;
            Bay.Clear();
            hasEnded = false;
            end = default;
            kick = MatchKick.None;
            drawnHead = drawnCount = forced = 0;
            Welcomes = Snapshots = RefusedMessages = 0;
            Told = ToldAsArrived = ToldWithDrawing = ToldAtRestart = 0;
            UnknownWalls = WallsCleared = WallsExpired = QueueGrown = 0;
        }

        /// A message of the room's, as it arrived at nowMs. False for one the view does not take: a SNAPSHOT before any
        /// WELCOME or with a number that is none, a WELCOME no drawing can run on, and PING and PONG (the clock's).
        public bool OnMessage(MatchRoomMessage m, double nowMs)
        {
            if (m == null) throw new ArgumentNullException(nameof(m));
            switch (m.Type)
            {
                case RoomMsg.Welcome: return OnWelcome(in m.Welcome, nowMs);
                case RoomMsg.Snapshot: return OnSnapshot(m.Snapshot, nowMs);
                case RoomMsg.Roster:
                    OnRoster(m.Roster);
                    return true;
                case RoomMsg.Round:
                    OnRound(m.Round);
                    return true;
                case RoomMsg.Kick:
                    kick = (MatchKick)m.Reason;
                    Kicked?.Invoke(new MatchKicked { Reason = kick });
                    return true;
                case RoomMsg.Error:
                    Refused?.Invoke(new MatchRefused { Code = (MatchErrorCode)m.Code, About = m.About });
                    return true;
                case RoomMsg.Result:
                    OnResult(m.Result);
                    return true;
                case RoomMsg.Shop:
                    Shop.CopyFrom(m.Shop);
                    ShopTold?.Invoke();
                    return true;
                case RoomMsg.Bay:
                    Bay.OnBay(m.Bay);
                    return true;
                case RoomMsg.Things:
                    Bay.OnThings(m.Things);
                    return true;
                default:
                    return false;
            }
        }

        /// Every WELCOME (the first, and a reconnect's). A WELCOME whose tick is behind the newest snapshot comes from a
        /// room that restarted from its save (PERSISTENCE): the drawing starts again (MatchOthers), what waited for it is
        /// told at the next Advance, the walls go (the room plays its round again from its start), and the next YOUR
        /// STATE is taken whatever its tick.
        public bool OnWelcome(in MatchWelcome w, double nowMs)
        {
            int restarts = Others.Restarts;
            bool had = Others.KeptCount > 0;
            if (!Others.OnWelcome(in w, nowMs))
            {
                RefusedMessages++;
                return false;
            }
            bool restarted = Others.Restarts != restarts;
            bool again = hasWelcome;
            hasWelcome = true;
            welcome = w;
            Bay.Clear();                        // (the big map's room tells a phone that comes back everything again)
            Welcomes++;
            // the drawing starts again (a new timeline): it will not pass what waited for it where it was
            if (had && Others.KeptCount == 0) forced = drawnCount;
            back = true;
            if (restarted)
            {
                meFresh = true;
                Array.Clear(down, 0, Ids);
                ClearWalls(MatchWallGoneWhy.NewRound, hasMe ? me.Tick : 0);
            }
            Welcomed?.Invoke(new MatchWelcomed { Welcome = w, Again = again, Restarted = restarted });
            return true;
        }

        /// A SNAPSHOT 0x82: its others and frags to the drawing (MatchOthers), YOUR STATE kept when it is the newest,
        /// walls past their life dropped, and its events told now or queued for the drawing, in the room's order. False
        /// before any WELCOME, and for one with a number that is none (the file's head).
        public bool OnSnapshot(MatchSnapshot s, double nowMs)
        {
            if (s == null) throw new ArgumentNullException(nameof(s));
            if (!IsPlace(in s.Me))
            {
                RefusedMessages++;
                return false;
            }
            Others.OnSnapshot(s, nowMs);
            if (!hasWelcome)
            {
                RefusedMessages++;
                return false;
            }
            Snapshots++;
            if (!hasMe || meFresh || s.Tick >= me.Tick)
            {
                me = MatchSelf.Of(in s.Me, s.Tick);
                hasMe = true;
                meFresh = false;
            }
            ExpireWalls(s.Tick);
            int n = Math.Min(s.EventCount, MatchProtocol.MaxItems);
            for (int i = 0; i < n; i++)
            {
                ref readonly MatchEvent e = ref s.Events[i];
                if (Had(in e)) DownsAgain++;
                else if (AsArrives(in e))
                {
                    ToldAsArrived++;
                    Tell(in e, s.Tick);
                }
                else Wait(in e, s.Tick);
            }
            back = false;
            return true;
        }

        // Whether e is a DOWN of a comeback's first snapshot that this phone had before its line went: its victim is down so
        // (or out) already.
        bool Had(in MatchEvent e)
        {
            if (e.Kind == (byte)MatchEventKind.Revived) down[e.Slot] = 0;
            if (e.Kind != (byte)MatchEventKind.Down) return false;
            byte to = (byte)((e.Flags & DownFlags.Out) != 0 ? 2 : 1);
            if (back && down[e.Victim] >= to) return true;
            down[e.Victim] = to;
            return false;
        }

        static bool IsPlace(in MatchMe m) => Near(m.X) && Near(m.Y) && Near(m.Z) && Near(m.Vx) && Near(m.Vy) && Near(m.Vz);

        static bool Near(float v) => Math.Abs(v) <= 512f;       // (false for a NaN)

        // An event about you, or one your own movement needs now: told as it arrives (the file's head).
        bool AsArrives(in MatchEvent e)
        {
            int you = welcome.You;
            switch ((MatchEventKind)e.Kind)
            {
                case MatchEventKind.Hit:
                case MatchEventKind.Hurt:
                case MatchEventKind.Wall:
                case MatchEventKind.WallHp:
                case MatchEventKind.WallGone:
                    return true;
                case MatchEventKind.Shot: return e.Shooter == you;
                case MatchEventKind.Down: return e.Victim == you || e.By == you;
                case MatchEventKind.Revived: return e.Slot == you || e.By == you;
                default: return false;
            }
        }

        void Wait(in MatchEvent e, uint tick)
        {
            if (drawnCount == drawn.Length)
            {
                // a burst no line makes (the room keeps at most 2048 events for a phone): room for twice as many
                var more = new Queued[drawn.Length * 2];
                for (int i = 0; i < drawnCount; i++) more[i] = drawn[(drawnHead + i) % drawn.Length];
                drawn = more;
                drawnHead = 0;
                QueueGrown++;
            }
            ref Queued w = ref drawn[(drawnHead + drawnCount) % drawn.Length];
            w.E = e;
            w.Tick = tick;
            drawnCount++;
        }

        // ------------------------------------------------------------------------------------- a frame

        /// The frame at nowMs: the others drawn now (MatchOthers.Advance), then every waiting event whose snapshot the
        /// drawing passed (and, after a restart, every one that waited), in the order they came.
        public void Advance(double nowMs)
        {
            Others.Advance(nowMs);
            double r = Others.RenderTick;
            while (drawnCount > 0)
            {
                Queued w = drawn[drawnHead];
                bool atRestart = forced > 0;
                if (!atRestart && !(r >= w.Tick)) break;
                drawnHead = (drawnHead + 1) % drawn.Length;
                drawnCount--;
                if (atRestart)
                {
                    forced--;
                    ToldAtRestart++;
                }
                else ToldWithDrawing++;
                Tell(in w.E, w.Tick);
            }
        }

        // ------------------------------------------------------------------------------------- telling

        void Tell(in MatchEvent e, uint tick)
        {
            Told++;
            int you = welcome.You;
            switch ((MatchEventKind)e.Kind)
            {
                case MatchEventKind.Shot:
                    Shot?.Invoke(new MatchShot {
                        Tick = tick, Shooter = e.Shooter, Weapon = e.Weapon,
                        X = MatchQuant.PosOf16(e.X), Y = MatchQuant.PosOf16(e.Y), Z = MatchQuant.PosOf16(e.Z),
                        What = (ShotWhat)e.What, Mine = e.Shooter == you,
                    });
                    break;
                case MatchEventKind.Hit:
                {
                    var h = new MatchHit {
                        Tick = tick, Victim = e.Victim, Zone = (HitZone)e.Zone, Damage = MatchQuant.HpOf10(e.Damage), Flags = e.Flags,
                    };
                    if (!h.Wall) MyDamage += h.Damage;
                    Hit?.Invoke(in h);
                    break;
                }
                case MatchEventKind.Hurt:
                    Hurt?.Invoke(new MatchHurt {
                        Tick = tick, Cause = (HurtCause)e.Cause, Dir = MatchQuant.YawOf8(e.Dir), Damage = MatchQuant.HpOf10(e.Damage),
                        Zone = (HitZone)e.Zone, From = e.From,
                    });
                    break;
                case MatchEventKind.Down:
                {
                    var d = new MatchDown {
                        Tick = tick, Victim = e.Victim, By = e.By, Weapon = e.Weapon, Flags = e.Flags,
                        Mine = e.Victim == you || e.By == you,
                    };
                    if (d.Out)
                    {
                        // rules.js _out: a death for the one out; a kill for the credit when it is an enemy
                        deaths[d.Victim]++;
                        int tb = d.ByNobody ? -1 : TeamOf(d.By), tv = TeamOf(d.Victim);
                        if (tb >= 0 && tv >= 0 && tb != tv) kills[d.By]++;
                    }
                    Down?.Invoke(in d);
                    break;
                }
                case MatchEventKind.Revived:
                    Revived?.Invoke(new MatchRevived { Tick = tick, Slot = e.Slot, By = e.By, Mine = e.Slot == you || e.By == you });
                    break;
                case MatchEventKind.Frag:
                    FragThrown?.Invoke(new MatchFragThrown {
                        Tick = tick, Id = e.Id, Thrower = e.Thrower,
                        X = MatchQuant.PosOf16(e.X), Y = MatchQuant.PosOf16(e.Y), Z = MatchQuant.PosOf16(e.Z),
                        Vx = MatchQuant.VelOf16(e.Vx), Vy = MatchQuant.VelOf16(e.Vy), Vz = MatchQuant.VelOf16(e.Vz),
                    });
                    break;
                case MatchEventKind.Boom:
                    Boom?.Invoke(new MatchBoom {
                        Tick = tick, Id = e.Id, X = MatchQuant.PosOf16(e.X), Y = MatchQuant.PosOf16(e.Y), Z = MatchQuant.PosOf16(e.Z),
                    });
                    break;
                case MatchEventKind.Wall:
                {
                    var w = new MatchWall {
                        Tick = tick, Id = e.Id, Team = e.Team,
                        X = MatchQuant.PosOf16(e.X), Y = MatchQuant.PosOf16(e.Y), Z = MatchQuant.PosOf16(e.Z),
                        Yaw = MatchQuant.YawOf16(e.Yaw), Hp = e.Hp,
                    };
                    int i = wallIndex[w.Id];
                    if (i < 0)
                    {
                        i = wallCount++;
                        wallIndex[w.Id] = (short)i;
                    }
                    walls[i] = w;
                    WallUp?.Invoke(in w);
                    break;
                }
                case MatchEventKind.WallHp:
                {
                    int i = wallIndex[e.Id];
                    if (i >= 0) walls[i].Hp = e.Hp;
                    else UnknownWalls++;
                    WallHp?.Invoke(new MatchWallHp { Tick = tick, Id = e.Id, Hp = e.Hp });
                    break;
                }
                case MatchEventKind.WallGone:
                    if (!RemoveWall(e.Id)) UnknownWalls++;
                    WallGone?.Invoke(new MatchWallGone { Tick = tick, Id = e.Id, Why = MatchWallGoneWhy.Room });
                    break;
                case MatchEventKind.Noise:
                    Noise?.Invoke(new MatchNoise {
                        Tick = tick, What = (NoiseWhat)e.What, X = MatchQuant.PosOf16(e.X), Y = MatchQuant.PosOf16(e.Y), Z = MatchQuant.PosOf16(e.Z),
                    });
                    break;
            }
        }

        // ------------------------------------------------------------------------------------- walls

        bool RemoveWall(byte id)
        {
            int i = wallIndex[id];
            if (i < 0) return false;
            wallIndex[id] = -1;
            wallCount--;
            for (int k = i; k < wallCount; k++)
            {
                walls[k] = walls[k + 1];
                wallIndex[walls[k].Id] = (short)k;
            }
            return true;
        }

        // Every wall leaves (a round began: the room took them down), each with its WallGone.
        void ClearWalls(MatchWallGoneWhy why, uint tick)
        {
            while (wallCount > 0)
            {
                byte id = walls[0].Id;
                RemoveWall(id);
                WallsCleared++;
                WallGone?.Invoke(new MatchWallGone { Tick = tick, Id = id, Why = why });
            }
        }

        // The walls whose life and margin passed by the snapshot of tick `tick` with no WALL_GONE.
        void ExpireWalls(uint tick)
        {
            double life = (WallLifeS + WallMarginS) * welcome.TickHz;
            for (int i = 0; i < wallCount;)
            {
                if ((double)tick - walls[i].Tick > life)
                {
                    byte id = walls[i].Id;
                    RemoveWall(id);
                    WallsExpired++;
                    WallGone?.Invoke(new MatchWallGone { Tick = tick, Id = id, Why = MatchWallGoneWhy.Expired });
                }
                else i++;
            }
        }

        // ------------------------------------------------------------------------------------- the other messages

        void OnRoster(MatchRoster r)
        {
            for (int i = 0; i < rosterCount; i++) rosterIndex[roster[i].Slot] = -1;
            rosterCount = 0;
            int n = Math.Min(r.Count, MatchProtocol.MaxItems);
            for (int i = 0; i < n; i++)
            {
                ref readonly MatchRosterPlayer p = ref r.Players[i];
                if (rosterIndex[p.Slot] >= 0) continue;         // (the room lists each slot once)
                rosterIndex[p.Slot] = (short)rosterCount;
                roster[rosterCount++] = p;
            }
            RosterChanged?.Invoke();
        }

        void OnRound(MatchRound r)
        {
            var phase = (MatchPhase)r.Phase;
            // a round begins with its PREP (rules.js _nextRound: the walls go, the zone is the start circle again): this
            // ROUND's, or one the phone was away for (its round is not the last ROUND's)
            bool newRound = hasRound
                ? r.Round != round.Round || (phase == MatchPhase.Prep && round.Phase != MatchPhase.Prep)
                : phase == MatchPhase.Prep;
            // where the zone stands still: it runs in the FIGHT; the BREAK began at the round's decision; an END or a
            // VOID right after the fight stops it there; a PREP or the lobby has the start circle
            switch (phase)
            {
                case MatchPhase.Fight: zoneEnd = double.PositiveInfinity; break;
                case MatchPhase.Break: zoneEnd = r.PhaseStart; break;
                case MatchPhase.End:
                case MatchPhase.Void:
                    if (hasRound && round.Phase == MatchPhase.Fight && round.Round == r.Round) zoneEnd = r.PhaseStart;
                    else if (!(hasRound && round.Round == r.Round && (round.Phase == MatchPhase.Break || round.Phase == MatchPhase.End || round.Phase == MatchPhase.Void)))
                        zoneEnd = double.NegativeInfinity;
                    break;
                default: zoneEnd = double.NegativeInfinity; break;
            }
            int teams = Math.Min(r.Teams, MatchProtocol.MaxItems);
            for (int t = 0; t < teams; t++) scores[t] = r.Scores[t];
            round = new MatchRoundInfo {
                Phase = phase, Round = r.Round, PhaseStart = r.PhaseStart, PhaseEnd = r.PhaseEnd, Teams = teams,
                LastWinner = r.LastWinner, Flags = r.Flags, Gun = r.Gun, Picker = r.Picker, PickMask = r.PickMask,
                ZoneFromX = MatchQuant.PosOf16(r.ZoneFromX), ZoneFromZ = MatchQuant.PosOf16(r.ZoneFromZ),
                ZoneToX = MatchQuant.PosOf16(r.ZoneToX), ZoneToZ = MatchQuant.PosOf16(r.ZoneToZ),
                ZoneStartR = MatchQuant.ZoneROf16(r.ZoneStartR), Stage2S = r.Stage2, FightStart = r.FightStart,
                NewRound = newRound,
            };
            hasRound = true;
            if (newRound)
            {
                ClearWalls(MatchWallGoneWhy.NewRound, hasMe ? me.Tick : 0);
                Array.Clear(down, 0, Ids);
            }
            RoundChanged?.Invoke(in round);
        }

        void OnResult(MatchResult r)
        {
            int n = Math.Min(r.Count, MatchProtocol.MaxItems);
            for (int i = 0; i < n; i++) result[i] = r.Players[i];
            end = new MatchEnded {
                Winner = r.Winner, Reason = (ResultReason)r.Reason, Tick = r.Tick, Count = n,
                Won = hasWelcome && r.Winner != MatchProtocol.None && r.Winner == welcome.Team,
            };
            hasEnded = true;
            Ended?.Invoke(in end);
        }

        // ------------------------------------------------------------------------------------- the round's clocks

        /// Seconds left of the phase at the room's tick (with its fraction); 0 when it has no set end, or before a ROUND.
        public double PhaseLeftS(double tick)
        {
            if (!hasRound || round.PhaseEnd == 0) return 0;
            double left = (round.PhaseEnd - tick) / TickHz;
            return left > 0 ? left : 0;
        }

        /// Seconds since the phase began at the room's tick (the BREAK's one timer, round_rules.gd: from the round's
        /// decision); 0 before a ROUND.
        public double PhaseElapsedS(double tick)
        {
            if (!hasRound) return 0;
            double e = (tick - round.PhaseStart) / TickHz;
            return e > 0 ? e : 0;
        }

        /// Seconds into this round's fight at the tick: running in the FIGHT, standing still from the round's decision;
        /// NaN when this round has not fought (the lobby, a PREP).
        public double FightElapsedS(double tick)
        {
            if (!hasRound || double.IsNegativeInfinity(zoneEnd)) return double.NaN;
            double t = tick < zoneEnd ? tick : zoneEnd;
            return (t - round.FightStart) / TickHz;
        }

        /// round_rules.gd stage_at (RoundRules.StageAt): 1 or 2 (1 before the fight).
        public int Stage(double tick)
        {
            double e = FightElapsedS(tick);
            return double.IsNaN(e) ? 1 : (int)RoundRules.StageAt(e);
        }

        /// round_rules.gd stage_left (RoundRules.StageLeft, and zone_next): what the top clock shows, the seconds left of
        /// the current stage with ROUND's stage2_s; 0 before the fight.
        public double StageLeftS(double tick)
        {
            double e = FightElapsedS(tick);
            return double.IsNaN(e) ? 0 : RoundRules.StageLeft(e, round.Stage2S);
        }

        /// The zone's circle at the room's tick: its centre (x, z) and radius, metres, as the room steps it (rules.js
        /// _zoneStep; round_rules.gd zone_t and zone_radius_at, RoundRules.ZoneT and ZoneRadiusAt with ROUND's stage2_s
        /// and zone_start_r: the start through stage 1, then evenly to ZONE_FINAL_R and from "from" to "to" over stage
        /// 2, the centre lerped in double as rules.js does; the start circle when the zone does not close this round,
        /// before the fight and in the lobby). False before any ROUND.
        public bool ZoneAt(double tick, out double x, out double z, out double r)
        {
            if (!hasRound)
            {
                x = z = r = 0;
                return false;
            }
            double e = FightElapsedS(tick);
            if (!round.ZoneCloses || double.IsNaN(e))
            {
                x = round.ZoneFromX;
                z = round.ZoneFromZ;
                r = round.ZoneStartR;
                return true;
            }
            double k = RoundRules.ZoneT(e, round.Stage2S);
            x = GMath.Lerp(round.ZoneFromX, round.ZoneToX, k);
            z = GMath.Lerp(round.ZoneFromZ, round.ZoneToZ, k);
            r = RoundRules.ZoneRadiusAt(e, round.ZoneStartR, round.Stage2S);
            return true;
        }

        /// A point (x, z) inside the zone at the tick (on its edge counts inside, as the room's test); true before any
        /// ROUND.
        public bool InZone(double px, double pz, double tick)
        {
            if (!ZoneAt(tick, out double x, out double z, out double r)) return true;
            double dx = px - x, dz = pz - z;
            return Math.Sqrt(dx * dx + dz * dz) <= r;
        }

        double TickHz => welcome.TickHz > 0 ? welcome.TickHz : MatchProtocol.TickHz;
    }
}
