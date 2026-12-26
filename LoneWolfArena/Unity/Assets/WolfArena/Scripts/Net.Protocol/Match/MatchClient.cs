// unet lane: Assets/WolfArena/Scripts/Net.Protocol/Match/MatchClient.cs, assembly WolfArena.Net.Protocol (engine-free).
// One online match on the phone, frame by frame: the socket (MatchSocket), the clock (MatchClock), the INPUTs
// (MatchInputPacker), the match as the phone knows it (MatchView, with the others drawn in the past: MatchOthers) and the
// phone's own fighter (MatchOwnFighter), put together in the order design/MATCH_SERVER.txt (lane/matchsrv at 82a7b5c;
// Tools/ported_from/unet.txt) and the tests' phones (MatchRoomSim's SimPhone, MatchSocketLoopbackTests' Phone) run them.
// The engine's side (Scripts/Game/Online/MatchSession.cs, a MonoBehaviour) calls Frame once a frame with the phone's
// clock and draws what this holds; everything here is plain C# that dotnet tests against the loopback room.
//
// HOW IT IS USED (MatchSession, each frame):
//   Begin(url, ticket, now)   the match: the url and the ticket wa-api gave (TICKETS); everything of a match before is
//                             forgotten. The ticket goes into HELLO's bytes (MatchSocket) and nowhere else here.
//   Input = ...               the player's input now: the stick, the look, the held buttons, hand and stance
//   Press(buttons)            a press (JUMP, RELOAD, HEAL, THROW, WALL) or a FIRE tap, when the UI has one
//   Ready(true)               the player is in (the scene is up): READY goes in the LOBBY phase
//   Frame(now)                the frame (below)
//   View, Own, Others         what to draw; TakeRoundReset when the room moved the fighter (a new round's reset)
//   Leave() / Close()         leaving for good / closing here
//
// THE FRAME (in this order; the clock's and the packer's heads say why each part is where it is):
//   1. the socket's news (MatchSocket.Poll): it opens (HELLO goes at once: the design's "within 5 s of opening"),
//      closes, or is cut;
//   2. every room message waiting, oldest first (the room's PING is answered by the socket at once): WELCOME to the
//      clock, the view and the own fighter (a new socket: its first YOUR STATE is a cut); PONG to the clock; SNAPSHOT
//      to the clock (ack_seq, byte 9's queue), then the view (YOUR STATE, the others, the events), then the own fighter
//      when its YOUR STATE is the newest, the frame's last one alone (SNAPSHOTS IN A BUNCH); ROSTER, ROUND, KICK, ERROR
//      and RESULT to the view;
//   3. a socket that ended: the clock hears it once (no tick due, no PING, until the next WELCOME);
//   4. while the room may be sent to (open, HELLO sent, no KICK read): READY when it is owed (below), and the clock's
//      PING (4 in a socket's first second, then every 2 s);
//   5. the view's frame: the others drawn now (interp_ticks behind the newest snapshot) and the events their drawing
//      passed;
//   6. the input ticks the clock gives (0 on most frames above 60 FPS, 2 at 30 FPS), each the player's input now,
//      seeing the others at the render time just drawn (MatchInputSample.ViewTick: LAG COMPENSATION), with the presses
//      waiting; an INPUT goes on the socket as its input_batch-th tick is added. The clock and the packer run every
//      frame, also with no socket or before the WELCOME (the clock learns the phone's frames from its calls; with no
//      input clock running the packer drops the presses, which no tick can carry), but never between a KICK read and
//      its close (the clock still runs there, and no tick may go);
//   7. the own fighter at this frame's time.
//
// READY (ROOM LIFECYCLE 2: "players connect (HELLO), get WELCOME, ROSTER, ROUND and a snapshot, and send READY").
// The player's wish (Ready) goes to the room while the view's phase is LOBBY, once this socket's WELCOME and a ROUND came:
// READY 1 when the player is in, READY 0 only to take back a READY 1 this socket sent. Once a socket: a reconnect in the
// lobby says it again (the room keeps the slot's ready, so it changes nothing there). Never outside the LOBBY phase (the
// room answers ERROR NOT_NOW).
//
// MOVED BY THE ROOM (YOUR STATE +71 bit 0, a new round's spawn): "turn your look to your side's spawn yaw (the map's
// spawn_a_yaw for teams 0, 2, ..; spawn_b_yaw for 1, 3, ..; as arena.gd) with pitch 0". A new round resets more than
// the look, in the Godot game (fighter.gd reset_for_round at the pin 19eeff1, with player.gd's: ads, sprinting and
// firing off, the revive stopped, set_stance(STAND), set_loadout: the round's gun in hand) and in the room (rules.js
// _place: C.resetForRound, then wantHand = current and wantStance = STAND), and the room reads the held buttons as
// levels and acts when hand or stance CHANGE: a phone that went on holding ADS or SPRINT, or wanting a crouch or the
// sidearm, would take them back into the new round on its next tick. So the wanted input is reset with the look
// (ResetForRound: the look, pitch 0, nothing held, standing, the gun; the stick stays, the player's thumb): the input
// of the ticks still to come at once, and the player's own input (the engine's side owns the aim and the controls)
// through TakeRoundReset. (The design's +71 names only the look: a gap reported to the matchsrv lane.) The yaws are
// the map's that WELCOME names (Core.Rules.Map.Maps; CARGO CAGE's: map_builder.gd at the pin 19eeff1).
// The first YOUR STATE of every socket has the bit as well, whatever the fighter did meanwhile (room.js _admitted: draw it
// there at once). On a way back (RECONNECT) it is a new round's place only when a round began since the YOUR STATE before
// it: ROUND has another number, or the same round is in an earlier phase, or in the same one begun again (a restarted room
// plays its round from the start). Else the fight goes on where it was: the look, what is held, the stance and the hand
// stay the player's.
//
// HAND AND STANCE WHILE THE ROOM TAKES NONE. The room acts on an input's hand or stance when it is another one than it
// wants already (rules.js _input: wantHand, wantStance). It takes neither while the fighter is out, held still (the
// lobby, the BREAK, the END) or knocked, and draws nothing but the fists while the pick is awaited. What ends each of
// these is a change of its own, which it wants from then on: a round's start stands the fighter up with the gun in hand,
// the pick puts the gun in its hand, a revive stands it up. The inputs on their way are from before that: one that still
// said the fists, a crouch or the knocked fighter's prone would be a change again and take it back (no gun in hand all
// round after the pick; lying down again after a revive; up and down for a whole round, the wish after YOUR STATE and the
// room after the wish, a round trip apart). So while YOUR STATE says that the room takes none, the ticks carry what its
// own change will leave: standing, the gun. Input itself stays the player's.
//
// THE OWN FIGHTER is MatchOwnFighter's (its head): with a prediction (MatchPrediction, given to the constructor: the
// game's MatchSession gives one on the match's map), the room's YOUR STATE stepped through the input ticks sent after
// its ack_seq with the room's own step (each SNAPSHOT), and on through each input tick added (step 6); without, YOUR
// STATE as it is; a correction smoothed over 100 ms either way.
//
// SNAPSHOTS IN A BUNCH. A line that stood still (one packet lost: TCP holds back all that came after it) gives all it
// kept at once, 30 snapshots for each second, and each of them alone would send the prediction through every tick in
// flight again: 1000 ticks and more in one frame, a frame of a tenth of a second and more on a weak phone just as the
// fight goes on. The screen shows the last one's fighter: so the own fighter takes the last one the frame reads, and before
// it only one that moved the fighter (a round's place: a cut, and what is replayed after it starts there).
//
// THE OWN SHOTS (design PREDICTION: the phone "may show its own guess at once"; MatchOwnShots). The room's SHOT of a shot of the
// player's own comes a round trip, the queue and the snapshot's turn after the finger: 115 to 200 ms. The prediction fires it on
// the very tick that takes the trigger to the room, so the shot is told there (ShotPredicted, inside step 6, once a shot) for the
// flash, the sound, the kick and the tracer; the room's SHOT of it (View.Shot, Mine) then finds it shown (TakeShown) and adds only
// what the room alone knows, what the shot met. One the room never made is told too (ShotRefused), its kept kick to be taken back.
// The magazine, the hits and the damage are YOUR STATE's and the HITs' as ever.
//   - The share of the kick the player's aim keeps (RECOIL_KEEP) goes into Input's pitch by the handler: the next tick has it, as
//     the room counts it ("in its aim from its next input on": combat.js applyRecoil), also the second one due in the same frame.
//   - The bolt action's scope comes down with the shot on the screen; the ticks hold ADS until the room told the shot
//     (MatchOwnShots.HoldsScope).
//
// Zero allocations per frame and per message: every part allocates nothing once made (their heads), and nothing here
// does either.
using System;
using WolfArena.Core;
using WolfArena.Core.Rules.Map;

namespace WolfArena.Net.Protocol.Match
{
    /// One online match on the phone, frame by frame (see the file's head).
    public sealed class MatchClient
    {
        /// map_builder.gd at the pin 19eeff1: spawn_a_yaw -PI x 0.5 (facing +X, into the hall), spawn_b_yaw PI x 0.5.
        public const double CargoSpawnAYaw = -Math.PI * 0.5;
        public const double CargoSpawnBYaw = Math.PI * 0.5;

        /// The player's input now: every input tick due in the next Frame takes it (the stick, the look, the held
        /// buttons, hand and stance; its ViewTick is the frame's render time, set by Frame). Presses go through Press.
        public MatchInputSample Input;

        /// The room's map's spawn yaws (Godot radians; WELCOME's map, the first arena's until it came), for the look a move by
        /// the room turns to (the file's head).
        public double SpawnAYaw = CargoSpawnAYaw;
        public double SpawnBYaw = CargoSpawnBYaw;

        bool wantReady;
        int readySocket = -1;       // the socket (MatchSocket.Connects) the last READY went on
        bool readySent;             // the value it sent
        int closedTold = -1;        // the socket (MatchSocket.Connects) whose end the clock heard
        int movedSeen;
        bool ownWaits;              // a YOUR STATE read in this frame that the own fighter has not taken (SNAPSHOTS IN A
        uint ownAck;                // BUNCH), its ack_seq and its phase
        MatchPhase ownPhase;
        bool freshSocket;           // a WELCOME came, and no YOUR STATE since
        bool placed;                // a YOUR STATE of this room's was taken; the round it was in:
        int placedRound;
        MatchPhase placedPhase;
        uint placedPhaseStart;
        bool roundReset;
        double roundResetYaw;

        /// A shot of the player's own, on the input tick the prediction fires it, ahead of the room's SHOT (THE OWN SHOTS): once a
        /// shot, inside Frame. A handler may move Input's pitch (the kick kept in the aim): the next tick due takes it.
        public event MatchHandler<MatchOwnShot> ShotPredicted;
        /// One told by ShotPredicted that the room did not make.
        public event MatchHandler<MatchOwnShot> ShotRefused;

        /// A match client whose sockets come from `net` (the game's INetFactory; the tests' LoopbackNet), its own
        /// fighter predicted by `prediction` (null: YOUR STATE as it is: THE OWN FIGHTER).
        public MatchClient(INetFactory net, MatchPrediction prediction = null)
        {
            Socket = new MatchSocket(net);
            Packer = new MatchInputPacker(Clock, Socket);
            Own = new MatchOwnFighter(prediction);
            OwnShots = new MatchOwnShots(prediction);
            if (prediction == null) return;
            // (the shield walls the fighter runs against: told as their snapshot is read, before its YOUR STATE is taken)
            View.WallUp += (in MatchWall w) => prediction.WallUp(w.Id, w.X, w.Y, w.Z, w.Yaw);
            View.WallGone += (in MatchWallGone w) => prediction.WallGone(w.Id);
        }

        // ------------------------------------------------------------------------------------- the parts

        public MatchSocket Socket { get; }
        public MatchClock Clock { get; } = new MatchClock();
        public MatchInputPacker Packer { get; }
        public MatchView View { get; } = new MatchView();
        public MatchOwnFighter Own { get; }
        /// The player's own shots shown ahead of the room's word (THE OWN SHOTS).
        public MatchOwnShots OwnShots { get; }
        /// The others and the frags in the air, drawn a little in the past (View.Others).
        public MatchOthers Others => View.Others;

        /// ws:// to 127.0.0.1 allowed (the tests' rooms, STEP 4's local referee). Never set in the game.
        public bool AllowLocalWs
        {
            get => Socket.AllowLocalWs;
            set => Socket.AllowLocalWs = value;
        }

        // ------------------------------------------------------------------------------------- what it says

        /// The player's wish to be ready (Ready).
        public bool WantReady => wantReady;
        /// READY went on this socket, and its value.
        public bool ReadySentOnSocket => readySocket == Socket.Connects && readySocket > 0;
        public bool ReadyValueSent => readySent;
        /// A new round's reset (the room moved the fighter), not yet taken by the player's input (TakeRoundReset).
        public bool RoundResetPending => roundReset;

        /// Frames run, READYs sent, room messages read, WELCOMEs the clock could not run (a broken room: the socket is
        /// closed), the room's moves of the fighter that reset the input (ResetForRound).
        public long Frames { get; private set; }
        public int ReadiesSent { get; private set; }
        public long MessagesRead { get; private set; }
        public int WelcomesRefused { get; private set; }
        public int RoundResets { get; private set; }

        // ------------------------------------------------------------------------------------- a match

        /// A new match on a new socket to `url` with `ticket` (TICKETS): every part forgotten and made afresh, then the
        /// socket's Connect (its answer: Ok, or why nothing was made).
        public MatchConnect Begin(string url, string ticket, double nowMs)
        {
            Socket.Close();                             // (the match before's socket, if one is left: nothing without one)
            Clock.Reset();
            Packer.Reset();
            View.Reset();
            Own.Reset();
            OwnShots.Forget();
            Input = default;
            wantReady = false;
            readySocket = -1;
            readySent = false;
            closedTold = -1;
            movedSeen = 0;
            ownWaits = false;
            freshSocket = false;
            placed = false;
            roundReset = false;
            roundResetYaw = 0;
            Frames = 0;
            ReadiesSent = 0;
            MessagesRead = 0;
            WelcomesRefused = 0;
            RoundResets = 0;
            return Socket.Connect(url, ticket, nowMs);
        }

        /// The player's wish: in (true) or not (false) for the start of the match. READY goes in the LOBBY phase (the
        /// file's head).
        public void Ready(bool on) => wantReady = on;

        /// The player pressed these (JUMP, RELOAD, HEAL, THROW, WALL, or a FIRE tap): each goes on the next input tick.
        public void Press(ushort buttons) => Packer.Press(buttons);

        /// A new round's reset, once: true when the room moved the fighter since the last take, with the look it turned
        /// to (Godot radians, pitch 0), for the player's own input: ResetForRound(ref it, yaw) (the file's head).
        public bool TakeRoundReset(out double yaw)
        {
            yaw = roundResetYaw;
            if (!roundReset) return false;
            roundReset = false;
            return true;
        }

        /// A new round's reset of the player's input (the file's head: fighter.gd reset_for_round, rules.js _place): the
        /// look to `yaw` with pitch 0; nothing held (FIRE, ADS, SPRINT, REVIVE, ASSIST: ads, sprinting and firing off, the
        /// revive stopped, until the player presses again); standing (set_stance(STAND)); the gun in hand (set_loadout:
        /// the round's first weapon, the room's current). The stick stays: it is the player's thumb now.
        public static void ResetForRound(ref MatchInputSample input, double yaw)
        {
            input.Yaw = yaw;
            input.Pitch = 0;
            input.Held = 0;
            input.Stance = (byte)MatchStance.Stand;
            input.Hand = (byte)MatchKit.Gun;
        }

        /// For a SHOT of the player's own as it is told (View.Shot, Mine), once: `seq` is the input tick it went on, and true says
        /// it was shown then already (`shown`: ShotPredicted's), so only the room's part of it is left to show.
        public bool TakeShown(in MatchShot told, out uint seq, out MatchOwnShot shown)
        {
            // (the SHOT says only its snapshot's tick; that one's YOUR STATE says how long ago the last shot was)
            long tick = told.Tick;
            if (View.HasMe && View.Me.Tick == told.Tick && !double.IsNaN(View.Me.SinceShotS))
            {
                double since = MatchQuant.JsRound(View.Me.SinceShotS * MatchProtocol.TickHz);
                if (since < View.Welcome.SnapEvery) tick -= (long)since;
            }
            long s = tick - Clock.D;
            seq = unchecked((uint)s);
            return OwnShots.Told(s, told.Weapon, out shown);
        }

        /// Leaving for good: LEAVE, then the socket closes (MatchSocket.Leave).
        public void Leave() => Socket.Leave();

        /// Closing the socket here (MatchSocket.Close).
        public void Close() => Socket.Close();

        // ------------------------------------------------------------------------------------- the frame

        /// The frame at the phone's nowMs (MatchClock's ms): see the file's head.
        public void Frame(double nowMs)
        {
            Frames++;
            // (by the YOUR STATE that Input was made from: the messages below may bring the room's own change)
            bool still = View.HasMe && (!View.Me.Alive || View.Me.Frozen);
            bool stands = still || (View.HasMe && View.Me.Knocked);
            bool armed = still || (View.HasMe && View.Me.AwaitingPick);
            Socket.Poll(nowMs);
            while (Socket.Read()) Take(Socket.Message, nowMs);
            if (ownWaits) TakeOwn(nowMs);
            if (Socket.End != MatchSocketEnd.None && closedTold != Socket.Connects)
            {
                closedTold = Socket.Connects;
                Clock.OnClosed(nowMs);
            }
            if (Socket.CanSend)
            {
                SendReadyIfOwed();
                if (Clock.TryPing(nowMs, out uint phoneTime)) Socket.SendPing(phoneTime);
            }
            View.Advance(nowMs);
            if (Socket.CanSend || !Clock.Running)
            {
                // (every frame but between a KICK read and its close, when no tick may go: see the file's head)
                int due = Packer.Begin(nowMs);
                Own.Prediction?.Late(Clock.LateLine, nowMs);
                if (due > 0)
                {
                    MatchInputSample s = Input;
                    s.ViewTick = View.Others.RenderTick;
                    if (stands) s.Stance = (byte)MatchStance.Stand;     // (HAND AND STANCE WHILE THE ROOM TAKES NONE)
                    if (armed) s.Hand = (byte)MatchKit.Gun;
                    if (s.Hand == (byte)MatchKit.Gun && OwnShots.HoldsScope) s.Held |= MatchButtons.Ads;    // (THE OWN SHOTS)
                    for (int i = 0; i < due; i++)
                    {
                        s.Pitch = Input.Pitch;                          // (a shot told just now may have moved it)
                        MatchInputTick t = Packer.Add(in s);
                        Own.Sent(Packer.LastSeq, in t, nowMs);
                        if (OwnShots.Sent(Packer.LastSeq, out MatchOwnShot shot)) ShotPredicted?.Invoke(in shot);
                    }
                }
                Own.Prediction?.Left(Clock.NewestSent);
            }
            Own.Advance(nowMs);
        }

        void Take(MatchRoomMessage m, double nowMs)
        {
            MessagesRead++;
            switch (m.Type)
            {
                case RoomMsg.Welcome:
                    // (the socket's HELLO went as it opened: their round trip is the line's before the first PONG)
                    if (!Clock.OnWelcome(in m.Welcome, nowMs, Socket.OpenedAt))
                    {
                        // tick_hz, snap_every or input_batch 0, or more than 8 ticks an INPUT: no clock runs on it
                        WelcomesRefused++;
                        Socket.Close();
                        return;
                    }
                    int restarts = Others.Restarts;
                    View.OnMessage(m, nowMs);
                    Own.OnWelcome(in m.Welcome);
                    MapData map = Maps.OrFirst(m.Welcome.Map);
                    SpawnAYaw = map.SpawnAYaw;
                    SpawnBYaw = map.SpawnBYaw;
                    OwnShots.Forget();
                    ownWaits = false;
                    freshSocket = true;
                    if (Others.Restarts != restarts) placed = false;    // (the room started again from its save)
                    break;
                case RoomMsg.Pong:
                    Clock.OnPong(m.Time, m.Tick, nowMs);
                    break;
                case RoomMsg.Ping:
                    break;                              // answered by the socket as it was read
                case RoomMsg.Snapshot:
                    Clock.OnSnapshot(m.Snapshot, nowMs);
                    if (View.OnMessage(m, nowMs) && View.HasMe && View.Me.Tick == m.Snapshot.Tick)
                    {
                        // (whom the own fighter meets: the others where this one has them, before its YOUR STATE is stepped on)
                        Own.Prediction?.See(m.Snapshot.Others, m.Snapshot.OtherCount);
                        ownWaits = true;
                        ownAck = m.Snapshot.AckSeq;
                        ownPhase = View.Phase;
                        if (View.Me.MovedByRoom) TakeOwn(nowMs);
                        bool again = freshSocket && placed && !RoundBeganSince();
                        freshSocket = false;
                        placed = true;
                        placedRound = View.Round.Round;
                        placedPhase = View.Round.Phase;
                        placedPhaseStart = View.Round.PhaseStart;
                        if (Own.MovedByRoom != movedSeen)
                        {
                            movedSeen = Own.MovedByRoom;
                            if (!again) NewRound();             // (MOVED BY THE ROOM: a way back into the same round is none)
                        }
                    }
                    break;
                default:
                    View.OnMessage(m, nowMs);           // ROSTER, ROUND, KICK, ERROR, RESULT, BAY, THINGS
                    Own.Prediction?.Bay?.Take(View);    // (the big map: when the fight begins, what the water takes, the second gun)
                    break;
            }
        }

        // the newest YOUR STATE read is the own fighter's (SNAPSHOTS IN A BUNCH)
        void TakeOwn(double nowMs)
        {
            ownWaits = false;
            Own.OnSnapshot(in View.Me, ownAck, ownPhase, nowMs);
            OwnShots.Taken(ownAck);
            while (OwnShots.Refused(out MatchOwnShot shot)) ShotRefused?.Invoke(in shot);
        }

        void SendReadyIfOwed()
        {
            // (this socket's own WELCOME read: a reconnect's READY goes once the room took the slot back)
            if (!Socket.Welcomed || !View.HasRound || View.Phase != MatchPhase.Lobby) return;
            bool onThisSocket = readySocket == Socket.Connects;
            bool owed = onThisSocket ? readySent != wantReady : wantReady;
            if (!owed) return;
            if (!Socket.SendReady(wantReady)) return;
            readySocket = Socket.Connects;
            readySent = wantReady;
            ReadiesSent++;
        }

        // A round began (its place for the fighter) since the last YOUR STATE taken: MOVED BY THE ROOM.
        bool RoundBeganSince()
        {
            ref readonly MatchRoundInfo r = ref View.Round;
            return r.Round != placedRound || r.Phase < placedPhase || (r.Phase == placedPhase && r.PhaseStart != placedPhaseStart);
        }

        // the room moved the fighter (a new round's spawn): the input resets for the round, its look to the side's
        // spawn yaw with pitch 0 (the file's head)
        void NewRound()
        {
            int team = View.Team;
            MatchPrediction p = Own.Prediction;
            roundResetYaw = p?.Bay != null && p.OnTheMap ? p.Bay.LookFrom(View.Me.X, View.Me.Z)     // (each from his own landing)
                : team >= 0 && team % 2 == 1 ? SpawnBYaw : SpawnAYaw;
            roundReset = true;
            RoundResets++;
            OwnShots.Forget();                                      // (the last round's: over)
            ResetForRound(ref Input, roundResetYaw);
        }
    }
}
