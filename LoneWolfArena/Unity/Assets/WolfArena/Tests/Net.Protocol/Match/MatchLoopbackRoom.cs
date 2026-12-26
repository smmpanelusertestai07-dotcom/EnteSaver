// unet lane, tests only: Assets/WolfArena/Tests/Net.Protocol/Match/MatchLoopbackRoom.cs. A match room on the loopback
// (MatchLoopback.cs): what the referee's room.js does with one phone's sockets (lane/matchsrv at 5678864: open, _message,
// _hello and _admitted, _kick, _timeouts, _inputs and _snapshots, as far as a socket and a session meet them), for the
// match socket's tests (MatchSocketLoopbackTests) and the session's (STEP 3b). Every message is real bytes through
// MatchCodec both ways. Time is the tests' (Pump(now)): the room's clock starts at the first Pump.
//
// What it does, as room.js:
// - a socket's frames, oldest first: a message over 96 bytes (1030 for the HELLO) is KICK TOO_BIG; one that finds no token
//   in the socket's bucket (80 a second, 400 deep) is dropped and counted, and 160 dropped within 10 s is KICK FLOOD; one
//   that does not decode is KICK BAD_MESSAGE (BAD_VERSION for a HELLO of another protocol); anything but a HELLO first, or
//   a second HELLO, is KICK BAD_MESSAGE; a HELLO of other numbers is KICK BAD_NUMBERS;
// - the HELLO's ticket: Ticket is let in (Refuse makes it a KICK of that reason instead); a socket for a room that is over
//   gets KICK ROOM_CLOSED; the slot's socket before is KICK REPLACED; then WELCOME (next_seq 0 on the first join, where it
//   got to on a reconnect: D stays the same), ROSTER, ROUND and a fresh SNAPSHOT;
// - every tick after the join steps the player's seq next_seq (late or missing, it goes on), a SNAPSHOT every snap_every
//   ticks (ack_seq, byte 9's queue and its late and early bits), a PING every second, PONG at once to the phone's PING;
// - an input tick seen before (room.js's ring of 64 seqs) is a duplicate, one 12 or more past next_seq (or with 12
//   queued) is early and dropped (_inputs); more than 240 early or duplicate ticks within 10 s is KICK IMPOSSIBLE
//   (_badTick: a ban, ANTI-CHEAT b);
// - no HELLO 5 s after the open is KICK NO_HELLO; nothing from the socket for 10 s is KICK IDLE;
// - LEAVE: KICK LEFT; KICK is the message then the close with 4000 + reason, at once (_kick);
// - a socket the phone closes (its close frame, or a cut's FIN on a line that works) is gone after what it sent before
//   (closed): the player away (_away), its queued seqs, never stepped, free for its next socket.
// The windows (FLOOD's drops, the bad ticks) are an exact 10 s: room.js's one-second buckets never count more. Not here:
// _clean's impossible values (BAD_VALUES), HOLD_MS, the lobby and the match itself.
// FreshMoves: the first SNAPSHOT of every socket says "moved by the room", as room.js _admitted's does (off: only a round's
// start says so).
// The tests drive the rest: Kick(reason), Restart() (the host's 1012), RestartFromSave(back) (and the room goes on from its
// save, the round from its start), End() (RESULT, then the close with 1000 10 s later),
// Silent (nothing more from the room reaches the phone, its close neither: the line down dead), Hold (the phone's frames,
// and its close, wait on the line: a freeze, then all at once), and a link's Dead (that line dead both ways).
// For the session's tests (STEP 3b: MatchClientLoopbackTests, and MatchSessionTests in the engine's loop), a stand-in of
// the match itself, none of it the referee's rules: StartOnReady (the phone's READY 1 in the LOBBY starts round 1: ROUND
// PREP with the fighter put at its spawn, "moved by the room" on the next snapshot, then ROUND FIGHT PrepTicks later),
// YOUR STATE moved on each tick by the input stepped (on time, or the last one again when it is missing: TIMING) at RUN
// 4.6 m/s along the stick turned by the yaw, as fighter.gd's wish (no acceleration, no map: not FighterMotion), one other
// fighter, an enemy in slot 1 walking a known path (OtherAt), in every snapshot while OtherShown (INTEREST: a hidden enemy
// is not sent), and a frag in the air on a known path (FragId, FragAt) while FragShown; both fighters in the stances
// MeStance and OtherStance say (standing unless told).
// OwnHands: hand and stance as the referee keeps them (rules.js) instead of the tests' word: an input's hand or stance
// does something only when it is another one than the room wants already (_input: wantHand, wantStance), and nothing while
// the fighter is out, held still (the lobby, the BREAK, the END) or knocked; and what the room does to them by itself:
// a round's start (StartRound: standing, the gun, or the fists until a pick), the pick (GiveGun), a knock (Knock: prone)
// and a revive (Revive: standing).
// For the own shots' tests (MatchOwnShotTests): Stepping hears each input tick as the room steps it, Dressing has each SNAPSHOT
// before it goes; a referee of the test's own plays the fighter with its gun between the two and tells it in YOUR STATE.
using System;
using System.Collections.Generic;
using WolfArena.Net.Protocol.Match;

namespace WolfArena.Net.Protocol.Tests.Match
{
    public sealed class LoopbackRoom
    {
        /// The ticket the room lets in. TEST KEY ONLY: no ticket of wa-api's, no MATCH_TICKET_KEY.
        public const string Ticket = "TEST-TICKET-ONLY.eyJyIjoibG9vcCJ9.c2ln";
        public const string RoomId = "q-loopback";
        public const string Url = "ws://127.0.0.1:47861/v1/match/" + RoomId;

        const double TickMs = 1000.0 / 60;
        // room.js LIMITS (lane/matchsrv 5678864): FLOOD, BAD_TICKS, WINDOW_S; its RING of seqs remembered
        const int FloodDrops = 160, BadTicks = 240, WindowMs = 10000, Ring = 64;

        sealed class Conn
        {
            public LoopbackLink Link;
            public double OpenedAt, LastRx, PingAt, TokenAt;
            public double Tokens = MatchProtocol.BucketDepth;
            public bool Hello, Player, Closed;
            public readonly Queue<double> Drops = new Queue<double>();
        }

        readonly LoopbackNet net;
        readonly List<Conn> conns = new List<Conn>();
        readonly MatchRoomMessage rm = new MatchRoomMessage();
        readonly MatchClientMessage cm = new MatchClientMessage();
        readonly HashSet<long> queue = new HashSet<long>();
        readonly long[] recv = new long[Ring];
        readonly Queue<double> bad = new Queue<double>();
        Conn player;
        double t0 = -1, endAt = -1;
        byte qflags;

        public readonly int MaxPlayers;
        public readonly byte SnapEvery, InputBatch;
        public long Tick;
        public bool Joined;
        public long NextSeq;
        public MatchPhase Phase = MatchPhase.Lobby;
        public bool Over;

        // the session's stand-in match (the file's head)
        public const double RunSpeed = 4.6;         // fighter.gd RUN (CATCH-UP guns), m/s
        public bool StartOnReady;
        public int PrepTicks = 60;
        public double SpawnX = -23, SpawnZ = 0;     // round 1's spawn: map_builder.gd's spawn_a, (-HX - 2, 0, 0) with HX 21
        public bool OtherShown = true;
        public bool FragShown;
        /// The stances the snapshots give the phone's fighter (YOUR STATE +30) and the other (its flags' bits 0-1).
        public MatchStance MeStance, OtherStance;
        /// What YOUR STATE says is in the phone's fighter's hand.
        public MatchKit MeHand;
        /// The med kit's time left that YOUR STATE says, in ms (0: none goes on).
        public ushort MeHealMs;
        /// What the next SNAPSHOT tells besides (its EVENTS, once).
        public readonly List<MatchEvent> Events = new List<MatchEvent>();
        /// Hand and stance are the room's own to keep (the file's head); StartOnReady's round 1 has a pick with PickFirst.
        public bool OwnHands, PickFirst;
        /// The fighter's state for them (OwnHands): eliminated, knocked, waiting for the pick with the fists.
        public bool Out, Knocked, Picking;
        /// Times an input changed the fighter's hand or stance (OwnHands).
        public int HandsTaken, StancesTaken;
        MatchKit wantHand;
        MatchStance wantStance;
        int round;                                  // the rounds begun
        public const byte FragId = 7;
        public double MeX, MeY, MeZ;                // YOUR STATE's feet
        public long RoundsSent, MovedSent;
        /// The view (view_tick + view_frac / 256) of the newest INPUT taken, and of each on-time tick by its seq (LAG
        /// COMPENSATION: tick i of an INPUT adds i).
        public double LastView = double.NaN;
        public readonly Dictionary<long, double> ViewOf = new Dictionary<long, double>();
        /// The input the room stepped last (on time, or the last one again with no press: TIMING).
        public MatchInputTick Stepped => last;
        readonly MatchInputTick[] took = new MatchInputTick[Ring];
        readonly long[] tookSeq = new long[Ring];
        MatchInputTick last;
        long prepAt = -1, phaseAt;      // round 1's PREP began, the phase now began (ROUND's phase_start)
        bool movedNext;

        /// Where the enemy in slot 1 is at tick n: walking up and down along X, 2 m either side of (8, 0, -4).
        public static void OtherAt(long n, out double x, out double y, out double z)
        {
            x = 8 + 2 * Math.Sin(n / 60.0);
            y = 0;
            z = -4;
        }

        /// Where frag FragId is at tick n: in the air over the hall, 1 to 2 m up, going to and fro along Z.
        public static void FragAt(long n, out double x, out double y, out double z)
        {
            x = -6;
            y = 1.5 + 0.5 * Math.Sin(n / 15.0);
            z = 3 * Math.Cos(n / 40.0);
        }

        // the tests' controls
        public MatchKick Refuse;            // the ticket check says this KICK (None: let in)
        public byte Map = MatchProtocol.MapCargoCage;   // WELCOME's map
        public bool FreshMoves;             // the first SNAPSHOT of every socket has the moved bit (the file's head)
        public bool Silent;                 // the room sends nothing more (its loop goes on)
        public bool Hold;                   // the phone's frames wait on the line (taken all at once when it ends)
        public Action<long, MatchInputTick> Stepping;   // the input of this seq (its own, or the last one again) is stepped
        public Action<MatchSnapshot> Dressing;          // a SNAPSHOT about to go

        // what happened
        public int Opens, Hellos, Welcomes, Inputs, InputTicks, Late, Early, PhonePings, PhonePongs, Readies, Picks, Leaves;
        public int Dropped, MostDroppedIn10s, Snapshots, RoomPings, Duplicates, MostBadIn10s, PhoneGone;
        public bool PhoneReady;
        public readonly List<MatchKick> Kicks = new List<MatchKick>();
        public long NewestSeq = -1;

        public LoopbackRoom(LoopbackNet net, int maxPlayers = 2)
        {
            this.net = net;
            for (int i = 0; i < Ring; i++) recv[i] = tookSeq[i] = -1;
            MaxPlayers = maxPlayers;
            SnapEvery = (byte)MatchProtocol.SnapEvery(maxPlayers);
            InputBatch = (byte)MatchProtocol.InputBatch(maxPlayers);
            net.Connected += link =>
            {
                Opens++;
                link.Accept();
                conns.Add(new Conn { Link = link, OpenedAt = Now, LastRx = Now, TokenAt = Now });
                if (Over) KickConn(conns[conns.Count - 1], MatchKick.RoomClosed);   // (room.js open: a finished room)
            };
        }

        /// The room's time: the tests' last Pump.
        public double Now { get; private set; }

        public LoopbackLink PlayerLink => player?.Link;

        /// The room's tick loop and its sockets, up to nowMs.
        public void Pump(double nowMs)
        {
            Now = nowMs;
            if (t0 < 0) t0 = nowMs;
            if (!Hold)
                foreach (Conn c in conns.ToArray()) Take(c);
            long due = (long)Math.Floor((nowMs - t0) / TickMs + 1e-6);
            while (Tick < due) Step(Tick + 1);
            foreach (Conn c in conns.ToArray())
            {
                if (c.Closed) continue;
                if (!c.Hello && nowMs - c.OpenedAt >= MatchProtocol.HelloWithinMs) KickConn(c, MatchKick.NoHello);
                else if (nowMs - c.LastRx >= MatchProtocol.IdleMs) KickConn(c, MatchKick.Idle);
                else if (c.Player && nowMs - c.PingAt >= 1000)
                {
                    c.PingAt = nowMs;
                    rm.Clear();
                    rm.Type = RoomMsg.Ping;
                    rm.Time = (uint)Math.Floor(nowMs);
                    Down(c, rm);
                    RoomPings++;
                }
            }
            if (endAt >= 0 && nowMs >= endAt)
            {
                endAt = -1;
                foreach (Conn c in conns.ToArray()) CloseConn(c, 1000);
            }
            conns.RemoveAll(c => c.Closed);
        }

        /// KICK the player's socket now (the message, then the close with 4000 + reason).
        public void Kick(MatchKick reason)
        {
            if (player != null) KickConn(player, reason);
        }

        /// The room's host restarts (a deploy, the Node host's SIGTERM): every socket closed with 1012.
        public void Restart()
        {
            foreach (Conn c in conns.ToArray()) CloseConn(c, 1012);
        }

        /// The host restarts and the room goes on from its save of `back` ticks ago (room.js _resume): the tick and next_seq as
        /// they were then (D the same), nothing in the queue, the round that was going again from its start.
        public void RestartFromSave(long back)
        {
            Restart();
            back = Math.Min(back, NextSeq);
            Tick -= back;
            NextSeq -= back;
            t0 = Now - Tick * TickMs;
            for (int i = 0; i < Ring; i++) recv[i] = tookSeq[i] = -1;
            if (round == 0) return;
            round--;
            StartRound();
        }

        /// The match ends: RESULT now, the sockets closed with 1000 10 s later (room.js END_S); later sockets get KICK
        /// ROOM_CLOSED.
        public void End(byte winner = 0)
        {
            Over = true;
            Phase = MatchPhase.End;
            rm.Clear();
            rm.Type = RoomMsg.Result;
            rm.Result.Winner = winner;
            rm.Result.Reason = 0;
            rm.Result.Tick = (uint)Tick;
            rm.Result.Count = 1;
            rm.Result.Players[0].Slot = 0;
            rm.Result.Players[0].Team = 0;
            foreach (Conn c in conns) Down(c, rm);
            endAt = Now + MatchProtocol.ResultCloseMs;
        }

        // ------------------------------------------------------------------------------------- the phone's frames

        void Take(Conn c)
        {
            while (!c.Closed && c.Link.Take(out byte[] bytes))
            {
                c.LastRx = Now;
                if (bytes.Length > (c.Hello ? MatchProtocol.MaxClientBytes : MatchProtocol.MaxHelloBytes))
                {
                    KickConn(c, MatchKick.TooBig);
                    return;
                }
                c.Tokens = Math.Min(MatchProtocol.BucketDepth, c.Tokens + (Now - c.TokenAt) * MatchProtocol.BucketPerSecond / 1000);
                c.TokenAt = Now;
                if (c.Tokens < 1)
                {
                    Dropped++;
                    c.Drops.Enqueue(Now);
                    while (c.Drops.Count > 0 && c.Drops.Peek() <= Now - WindowMs) c.Drops.Dequeue();
                    MostDroppedIn10s = Math.Max(MostDroppedIn10s, c.Drops.Count);
                    if (c.Drops.Count >= FloodDrops) KickConn(c, MatchKick.Flood);
                    continue;
                }
                c.Tokens -= 1;
                MatchDecodeError e = MatchCodec.DecodeClient(bytes, cm);
                if (e != MatchDecodeError.None)
                {
                    KickConn(c, e == MatchDecodeError.BadVersion && !c.Hello ? MatchKick.BadVersion : MatchKick.BadMessage);
                    return;
                }
                if (!c.Hello)
                {
                    if (cm.Type != ClientMsg.Hello)
                    {
                        KickConn(c, MatchKick.BadMessage);
                        return;
                    }
                    c.Hello = true;
                    Hellos++;
                    Admit(c);
                    continue;
                }
                if (cm.Type == ClientMsg.Hello)
                {
                    KickConn(c, MatchKick.BadMessage);
                    return;
                }
                if (!c.Player) continue;
                switch (cm.Type)
                {
                    case ClientMsg.Input:
                        Inputs++;
                        TakeInput();
                        break;
                    case ClientMsg.Ping:
                        PhonePings++;
                        rm.Clear();
                        rm.Type = RoomMsg.Pong;
                        rm.Time = cm.Time;
                        rm.Tick = (uint)Tick;
                        Down(c, rm);
                        break;
                    case ClientMsg.Pong:
                        PhonePongs++;
                        break;
                    case ClientMsg.Ready:
                        Readies++;
                        PhoneReady = cm.Ready != 0;
                        if (PhoneReady && StartOnReady && Phase == MatchPhase.Lobby) StartRound(PickFirst);
                        break;
                    case ClientMsg.Pick:
                        Picks++;
                        break;
                    case ClientMsg.Leave:
                        Leaves++;
                        KickConn(c, MatchKick.Left);
                        return;
                }
            }
            if (!c.Closed && c.Link.CloseHeard)
            {
                PhoneGone++;                                // (room.js closed: no KICK, nothing sent)
                c.Closed = true;
                if (player == c) Away();
            }
        }

        void Admit(Conn c)
        {
            if (cm.Numbers != MatchProtocol.Numbers)
            {
                KickConn(c, MatchKick.BadNumbers);
                return;
            }
            if (Over)
            {
                KickConn(c, MatchKick.RoomClosed);
                return;
            }
            if (Refuse != MatchKick.None || cm.Ticket != Ticket)
            {
                KickConn(c, Refuse != MatchKick.None ? Refuse : MatchKick.BadTicket);
                return;
            }
            if (player != null && player != c && !player.Closed) KickConn(player, MatchKick.Replaced);
            player = c;
            c.Player = true;
            c.PingAt = Now - 1000;                          // (a PING with the first wake)
            if (!Joined)
            {
                Joined = true;
                NextSeq = 0;
            }
            Welcomes++;
            rm.Clear();
            rm.Type = RoomMsg.Welcome;
            ref MatchWelcome w = ref rm.Welcome;
            w.Proto = MatchProtocol.Proto;
            w.Numbers = MatchProtocol.Numbers;
            w.You = 0;
            w.Team = 0;
            w.Mode = (byte)MatchMode.Solo;
            w.Map = Map;
            w.TickHz = MatchProtocol.TickHz;
            w.SnapEvery = SnapEvery;
            w.InputBatch = InputBatch;
            w.MaxPlayers = (byte)MaxPlayers;
            w.Tick = (uint)Tick;
            w.NextSeq = (uint)NextSeq;
            w.Rounds = 2;
            w.Hp = 200;
            w.Speed = 100;
            w.Jump = 100;
            Down(c, rm);
            rm.Clear();
            rm.Type = RoomMsg.Roster;
            rm.Roster.Count = 2;
            rm.Roster.Players[0] = new MatchRosterPlayer { Slot = 0, Team = 0, Flags = 1, Name = "Wolf", Outfit = "default" };
            rm.Roster.Players[1] = new MatchRosterPlayer { Slot = 1, Team = 1, Flags = 1, Name = "Other", Outfit = "default" };
            Down(c, rm);
            SendRound(c);
            if (FreshMoves) movedNext = true;
            Snapshot(c);
        }

        void SendRound(Conn c)
        {
            rm.Clear();
            rm.Type = RoomMsg.Round;
            rm.Round.Phase = (byte)Phase;
            rm.Round.Round = (byte)(Phase == MatchPhase.Lobby ? 0 : Math.Max(round, 1));
            rm.Round.PhaseStart = (uint)phaseAt;
            rm.Round.Teams = 2;
            rm.Round.LastWinner = MatchProtocol.None;
            rm.Round.Gun = MatchProtocol.None;
            rm.Round.Picker = MatchProtocol.None;
            RoundsSent++;
            Down(c, rm);
        }

        /// The next round begins (round 1: StartOnReady): PREP, the fighter at its spawn, moved by the room; with OwnHands
        /// as rules.js _place puts it there (standing, the gun in hand), with `pick` as its awaitPick then does (the fists).
        public void StartRound(bool pick = false)
        {
            round++;
            Phase = MatchPhase.Prep;
            prepAt = phaseAt = Tick;
            MeX = SpawnX;
            MeY = 0;
            MeZ = SpawnZ;
            movedNext = true;
            if (OwnHands)
            {
                Out = Knocked = false;
                MeStance = wantStance = MatchStance.Stand;
                MeHand = wantHand = MatchKit.Gun;
                Picking = pick;
                if (pick) MeHand = MatchKit.Fists;
            }
            if (player != null && !player.Closed) SendRound(player);
        }

        /// The round is decided (rules.js _freezeAll, BREAK): the fighter held still until StartRound.
        public void EndRound()
        {
            Phase = MatchPhase.Break;
            phaseAt = Tick;
            if (player != null && !player.Closed) SendRound(player);
        }

        /// The round's gun is picked (rules.js _applyRoundGun): in the fighter's hand, and the hand the room wants.
        public void GiveGun()
        {
            Picking = false;
            MeHand = wantHand = MatchKit.Gun;
        }

        /// Knocked (rules.js down): lying where it is.
        public void Knock()
        {
            Knocked = true;
            MeStance = wantStance = MatchStance.Prone;
        }

        /// Revived (rules.js _revives): up again, standing.
        public void Revive()
        {
            Knocked = false;
            MeStance = wantStance = MatchStance.Stand;
        }

        /// Held still (rules.js: the lobby, the BREAK and the END), with OwnHands.
        bool Frozen => OwnHands && Phase != MatchPhase.Prep && Phase != MatchPhase.Fight;

        // rules.js _input's hand and stance: acted on when the wanted one changes
        void Want(in MatchInputTick t)
        {
            if (Out || Knocked || Frozen) return;
            if ((MatchKit)t.Hand != wantHand)
            {
                wantHand = (MatchKit)t.Hand;
                if (wantHand != MeHand && (!Picking || wantHand == MatchKit.Fists))
                {
                    MeHand = wantHand;
                    HandsTaken++;
                }
            }
            if ((MatchStance)t.Stance != wantStance)
            {
                wantStance = (MatchStance)t.Stance;
                if (wantStance != MeStance)
                {
                    MeStance = wantStance;
                    StancesTaken++;
                }
            }
        }

        void TakeInput()
        {
            LastView = cm.ViewTick + cm.ViewFrac / 256.0;
            for (int i = 0; i < cm.Count; i++)
            {
                if (player == null) return;                 // (kicked on the way)
                long s = (long)cm.Seq + i;
                int k = (int)(s % Ring);
                InputTicks++;
                NewestSeq = Math.Max(NewestSeq, s);
                if (recv[k] == s)
                {
                    Duplicates++;
                    BadTick();
                }
                else if (s < NextSeq)
                {
                    recv[k] = s;
                    Late++;
                    qflags |= QueueFlags.Late;
                }
                else if (s - NextSeq >= MatchProtocol.EarlyTicks || queue.Count >= MatchProtocol.EarlyTicks)
                {
                    Early++;
                    qflags |= QueueFlags.Early;
                    BadTick();
                }
                else
                {
                    recv[k] = s;
                    queue.Add(s);
                    took[k] = cm.Ticks[i];
                    tookSeq[k] = s;
                    ViewOf[s] = LastView + i;
                }
            }
        }

        /// An early or duplicate tick: more than 240 within 10 s is no honest phone (room.js _badTick).
        void BadTick()
        {
            bad.Enqueue(Now);
            while (bad.Peek() <= Now - WindowMs) bad.Dequeue();
            MostBadIn10s = Math.Max(MostBadIn10s, bad.Count);
            if (bad.Count > BadTicks && player != null) KickConn(player, MatchKick.Impossible);
        }

        // ------------------------------------------------------------------------------------- the room's side

        void Step(long n)
        {
            Tick = n;
            if (Joined)
            {
                int k = (int)(NextSeq % Ring);
                bool onTime = queue.Remove(NextSeq) && tookSeq[k] == NextSeq;
                if (onTime) last = took[k];
                else last.Buttons &= MatchButtons.Held;     // missing: the held values again, no press (TIMING)
                if (OwnHands) Want(in last);
                if (player != null && Phase != MatchPhase.Lobby && !Out && !Frozen) Move(in last);
                Stepping?.Invoke(NextSeq, last);
                NextSeq++;
            }
            if (Phase == MatchPhase.Prep && Tick - prepAt >= PrepTicks)
            {
                if (Picking) GiveGun();                     // (nobody picked: _startFight gives the default's)
                Phase = MatchPhase.Fight;
                phaseAt = Tick;
                if (player != null && !player.Closed) SendRound(player);
            }
            if (n % SnapEvery == 0 && player != null && !player.Closed) Snapshot(player);
        }

        /// One tick of the stand-in movement: the stick (cut to 1) turned by the yaw, as fighter.gd's wish
        /// Vector3(x, 0, -y).rotated(UP, yaw), at RunSpeed.
        void Move(in MatchInputTick t)
        {
            MatchStepInput si = MatchInputLimits.Read(in t);
            double mx = si.MoveX, my = si.MoveY;
            double len = Math.Sqrt(mx * mx + my * my);
            if (len > 1)
            {
                mx /= len;
                my /= len;
            }
            double c = Math.Cos(si.Yaw), sn = Math.Sin(si.Yaw);
            MeX += (mx * c - my * sn) * RunSpeed / MatchProtocol.TickHz;
            MeZ += (-mx * sn - my * c) * RunSpeed / MatchProtocol.TickHz;
        }

        void Snapshot(Conn c)
        {
            rm.Clear();
            rm.Type = RoomMsg.Snapshot;
            rm.Snapshot.Tick = (uint)Tick;
            rm.Snapshot.AckSeq = NextSeq > 0 ? (uint)(NextSeq - 1) : MatchProtocol.NoSeq;
            rm.Snapshot.Queue = (byte)(Math.Min(queue.Count, 31) | qflags);
            rm.Snapshot.Phase = (byte)Phase;
            rm.Snapshot.Me.Flags = MeFlags.Alive | MeFlags.OnFloor;
            if (OwnHands)
                rm.Snapshot.Me.Flags = (byte)(MeFlags.OnFloor | (Out ? 0 : MeFlags.Alive) | (Knocked ? MeFlags.Knocked : 0)
                    | (Frozen ? MeFlags.Frozen : 0) | (Phase != MatchPhase.Fight ? MeFlags.HoldFire : 0) | (Picking ? MeFlags.AwaitingPick : 0));
            rm.Snapshot.Me.Hp = 2000;
            rm.Snapshot.Me.X = (float)MeX;
            rm.Snapshot.Me.Y = (float)MeY;
            rm.Snapshot.Me.Z = (float)MeZ;
            rm.Snapshot.Me.Stance = (byte)MeStance;
            rm.Snapshot.Me.Hand = (byte)MeHand;
            rm.Snapshot.Me.Heal = MeHealMs;
            if (movedNext)
            {
                rm.Snapshot.Me.Extra = MeFlags.ExtraMovedByRoom;
                movedNext = false;
                MovedSent++;
            }
            if (OtherShown)
            {
                OtherAt(Tick, out double ox, out double oy, out double oz);
                rm.Snapshot.OtherCount = 1;
                rm.Snapshot.Others[0] = new MatchOther {
                    Slot = 1, X = MatchQuant.Pos16(ox), Y = MatchQuant.Pos16(oy), Z = MatchQuant.Pos16(oz),
                    Yaw = MatchQuant.Yaw16(Math.PI * 0.5), Flags = (ushort)(OtherFlags.Seen | OtherFlags.OnFloor | (byte)OtherStance), Weapon = 0, Hp = 200,
                };
            }
            foreach (MatchEvent e in Events) rm.Snapshot.Events[rm.Snapshot.EventCount++] = e;
            Events.Clear();
            if (FragShown)
            {
                FragAt(Tick, out double fx, out double fy, out double fz);
                rm.Snapshot.FragCount = 1;
                rm.Snapshot.Frags[0] = new MatchFrag { Id = FragId, X = MatchQuant.Pos16(fx), Y = MatchQuant.Pos16(fy), Z = MatchQuant.Pos16(fz) };
            }
            qflags = 0;
            Snapshots++;
            Dressing?.Invoke(rm.Snapshot);
            Down(c, rm);
        }

        void Down(Conn c, MatchRoomMessage m)
        {
            if (Silent || c.Closed) return;
            c.Link.Send(MatchCodec.EncodeRoom(m));
        }

        void KickConn(Conn c, MatchKick reason)
        {
            if (c.Closed) return;
            Kicks.Add(reason);
            rm.Clear();
            rm.Type = RoomMsg.Kick;
            rm.Reason = (byte)reason;
            if (!Silent) c.Link.Send(MatchCodec.EncodeRoom(rm));
            CloseConn(c, MatchProtocol.CloseCode(reason));
        }

        void CloseConn(Conn c, int code)
        {
            if (c.Closed) return;
            c.Closed = true;
            if (!Silent) c.Link.Close(code);
            if (player == c) Away();
        }

        /// The player's socket is gone (room.js _away): its queue with it, those seqs free for the next socket.
        void Away()
        {
            player = null;
            foreach (long s in queue) recv[(int)(s % Ring)] = -1;
            queue.Clear();
        }
    }
}
