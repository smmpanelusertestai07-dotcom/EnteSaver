// Relay lane, STEP 2c: Assets/WolfArena/Scripts/Net.Protocol/Cloud/Cloud.Connection.cs, ported from scripts/cloud.gd
// at the Godot pin 19eeff1 (Tools/ported_from/relay.txt): the node's start (_ready, configured, relay_url: cloud.gd
// 521-538) and the section "connection" (540-1158) without the identity's functions, which are Cloud.Identity.cs's:
// start_lobby, stop_lobby, friend_code, _connect, login_ready, retry_delay, _link_failed, _link_reset, _on_refused,
// closed_as_refused, refusal, offline_line, _reconnect, _check_away, grace_ms, self_grace_ms, _note_absent,
// rejoining, _present, rejoined, left_members, peer_is_away, _set_away, match_seed, _reset_away, load_stall,
// _tick_invites, _notification, _process and _tick_room. Their fields and consts (RETRY_*, STABLE_MS,
// CONNACK_WAIT_S, REFUSED_RETRY_S, HEARTBEAT_S, ECHO_WAIT_MS, PROBE_MS / STALL_MS, ...) are Cloud.cs's; the login
// (relay_text, relay_password, the CONNECT with the time on the server's clock) and echo_overdue sit in cloud.gd's
// MQTT section, so in Cloud.Mqtt.cs. Held to Godot's answers (Goldens/Relay/relay_login.txt, make_relay_login.gd)
// and to relay_unit.gd's cases by CloudConnectionTests, frame by frame on a FakeWebSocketPeer (Tests/Net.Protocol/
// Relay); THE NODE CHECK (Goldens/Relay/check_relay_login.mjs) verifies the login with the relay's own code.
// The C# differences:
//   _notification -> PauseChanged(paused): App calls it from Unity's OnApplicationPause (APPLICATION_PAUSED and
//     _RESUMED); _ready -> Ready(): RegisterNet calls it once (its NetVoice.hub(): relay's voice step, STEP 3d).
//   _process -> Process(delta): App's Pump, every frame; it first runs the calls deferred since the last one
//     (call_deferred: Cloud.cs's RunDeferred; Godot runs them at the end of the frame they were deferred in).
//   Time.get_ticks_msec / get_unix_time_from_system -> the IClock; WebSocketPeer.new() -> INetFactory; the Server
//     autoload -> IServerLink; Game.profile -> GameState.Profile; randf() -> the port's randf (Cloud.cs).
//   A default argument that is a call (_link_failed's and _tick_room's `now := Time.get_ticks_msec()`) -> an
//     overload without it.
//   relay_url's LW_MQTT_URL and _ready's LW_AWAY_GRACE_MS are read where Godot reads them (not a "template", an
//     exported build): the Unity Editor and dotnet, never a player build.
//   The calls into what the OWNER CHANGE of 5 Dec 22:40 takes off the phones (online matches go to the match
//     server: the direct paths _tick_direct / _tick_pairs, the all-human match _check_members / _mk_tick /
//     _multi_start / _multi_abort, gseek's _tick_mm, the match resume _save_resume, the match room's own traffic
//     _room_send: "join", "ka", "pi") are left out where they stand, each with a line saying so; the two
//     NetRooms.hub() calls wait for the social lane's NetRooms hub (CATCH-UP social), RoomRules.TEXT_V for the
//     foundation lane's RoomRules (CATCH-UP foundation: its value, 1, is written here).
//   The calls into functions a later step ports (relay STEP 2d / 3b / 3d, the social lane's sections) go to the
//     stubs at the end of Cloud.cs, each named with that step.
//   cloud.gd prints nothing in this section (no "[LoneWolf] ..." line: the relay's three warnings are _subscribe's
//     and _publish's, STEP 2d).
// PER FRAME (AGENTS.txt: nothing allocated): Process allocates nothing a frame but where Godot's Dictionary does
//   what GDict cannot do without: the peers' time-out loop takes one GDict enumerator a frame while the ONLINE
//   list has players (GDict's GetEnumerator is an iterator: CATCH-UP foundation, a struct enumerator makes this
//   foreach free), and a custom-room join boxes its two numbers a frame (_join.ask_t, and _join.t while seated:
//   GDict keeps objects) for as long as it is under way. The lists of the rare paths (the players gone, a
//   publish) are made only when used.
using System;
using System.Collections.Generic;
using WolfArena.Core;
using WolfArena.Core.Crypto;

namespace WolfArena.Net.Protocol
{
    public sealed partial class Cloud
    {
        // ---------------------------------------------------------------- the node (cloud.gd 521-538)

        /// (_ready) The node enters the tree. [C#: RegisterNet calls it once, after it made Cloud; Godot's name and
        /// process mode have no counterpart (Pump runs Process every frame, paused or not). NetVoice.hub() (it
        /// plays the players' voice_from and sends the microphone's): relay's voice step, STEP 3d.]
        public void Ready()
        {
#if UNITY_EDITOR || !UNITY_5_3_OR_NEWER
            string grace = Environment.GetEnvironmentVariable("LW_AWAY_GRACE_MS") ?? "";
            if (GStr.IsValidInt(grace))
                GraceOverride = Math.Max(GStr.ToInt(grace), AWAY_AFTER_MS + 2000);    // tests only
#endif
        }

        public bool Configured() => true;

        /// The relay this build talks to: RELAY_URL; outside a release build LW_MQTT_URL when it is set (the
        /// checks' local relay, or a closed port that keeps a check offline: never the live relay).
        /// [C#: "outside a release build" is Godot's not OS.has_feature("template"): the Unity Editor and dotnet.]
        public static string RelayUrl()
        {
#if UNITY_EDITOR || !UNITY_5_3_OR_NEWER
            string env = Environment.GetEnvironmentVariable("LW_MQTT_URL") ?? "";
#else
            string env = "";
#endif
            return env != "" ? env : RELAY_URL;
        }

        // ---------------------------------------------------------------- connection (cloud.gd 540-1158)

        public void StartLobby()
        {
            WantLobby = true;
            if (Key == null)
            {
                if (BeginIdentity())
                    Connect();
            }
            else
            {
                Connect();
                if (Connected)
                {
                    Subscribe(ROOT + "/lobby");
                    AnnounceSoon(0.0);
                }
            }
        }

        /// Leaves the lobby: a signed "bye" takes this phone off the others' lists at once; the link closes
        /// when nothing else of this phone's needs it.
        public void StopLobby()
        {
            if (Connected && WantLobby)
                SayBye();
            WantLobby = false;
            Peers.Clear();
            HiKnown.Clear();
            HiNew.Clear();
            if (Connected)
                Unsubscribe(ROOT + "/lobby");
            if (!InSession && Outgoing.IsEmpty() && Room == "" && Grp.IsEmpty() && Ws != null)
            {
                SendPacket(new byte[] { 0xE0, 0x00 });
                Flush(true);
                Ws.Close();
                Ws = null;
                Connected = false;
                LinkReset();
            }
        }

        /// The short code a player is known by (the start of the id).
        public static string FriendCode(string id) => GStr.ToUpper(GStr.Left(id, 8));

        /// (_connect) Opens the link to the relay, when none is open and this phone may log in now (login_ready:
        /// the game's server made its account first); otherwise the next try waits (_retry_t, in _process).
        internal void Connect()
        {
            if (Ws != null || Key == null)
                return;
            long now = clock.TicksMs;
            if (server.Full || server.Closed)
            {
                RelayRefused = Refusal(server.Full, true, true, server.AccountBlocked);     // (the relay takes none: offline_line says why)
                Status = "offline";
                RetryT = REFUSED_RETRY_S;
                return;
            }
            if (WantMs < 0)
                WantMs = now;
            if (!LoginReady(server.HelloOk, now - WantMs, RelayUrl() != RELAY_URL))
            {
                Status = "connecting";
                RetryT = 0.25;                  // (asked again soon: the hello's answer opens the way)
                return;
            }
            Ws = net.NewWebSocket();
            Ws.SupportedProtocols = new[] { "mqtt" };
            Ws.InboundBufferSize = 1 << 20;      // (the relay hands over every kept card at once when the ONLINE list opens)
            Ws.OutboundBufferSize = 1 << 18;
            Ws.HeartbeatInterval = HEARTBEAT_S;
            Rx.Clear();
            RxSkip = 0;
            Connected = false;
            SentConnect = false;
            ConnectT = 0.0;
            LastRxMs = now;
            LinkReset();
            RelayRtt = -1;
            if (Ws.ConnectToUrl(RelayUrl()) != 0)     // (not Godot's OK)
            {
                Ws = null;
                LinkFailed();
                return;
            }
            Status = "connecting";
        }

        /// Whether to log in to the relay now: it takes only accounts the game's server made (at their first
        /// hello), so once that hello answered (hello_ok); before it did, only after HELLO_WAIT_MS of waiting
        /// (waited_ms: the server may be down while an account from an earlier run exists), and at once with
        /// a test relay (checks: no server of their own; tests/mqtt_mock.gd checks the login's form).
        public static bool LoginReady(bool helloOk, long waitedMs, bool testRelay) =>
            helloOk || testRelay || waitedMs >= HELLO_WAIT_MS;

        /// The wait (s) before the n-th try in a row (n >= 1) to connect: RETRY_MIN_S, twice that each further
        /// time up to RETRY_MAX_S (RETRY_MATCH_S in a match), and +-RETRY_JITTER of it at random (r: 0..1).
        /// [C#: Godot's minf / clampi / clampf: a NaN r stays NaN, as in Godot.]
        public static double RetryDelay(long n, bool inMatch, double r)
        {
            long doublings = n - 1 < 0 ? 0 : (n - 1 > 16 ? 16 : n - 1);
            double grown = RETRY_MIN_S * Math.Pow(2.0, doublings);
            double cap = inMatch ? RETRY_MATCH_S : RETRY_MAX_S;
            double wait = grown < cap ? grown : cap;
            double chance = r < 0.0 ? 0.0 : (r > 1.0 ? 1.0 : r);
            return wait * (1.0 + RETRY_JITTER * (2.0 * chance - 1.0));
        }

        /// (_link_failed) A link that could not be opened, was closed, never answered or went dead: the next try
        /// after retry_delay. One that broke within STABLE_MS of the relay taking it counts as a failure too, so
        /// a link the relay keeps cutting is never tried again in a tight loop.
        internal void LinkFailed() => LinkFailed(clock.TicksMs);

        internal void LinkFailed(long now)
        {
            if (UpMs >= 0 && now - UpMs >= STABLE_MS)
                FailN = 1;                      // (a good link broke: the first, short wait)
            else
                FailN += 1;
            UpMs = -1;
            RetryT = RetryDelay(FailN, InSession, randf());
            Status = "offline";
        }

        /// (_link_reset) What a link holds on the relay's side and on its way there, forgotten with it.
        internal void LinkReset()
        {
            Subs.Clear();
            OutQ.Clear();
            OutTokens = SEND_BURST;
            OutMs = clock.TicksMs;
            ByeAfterFlush = false;
            EchoTs = 0;
            PingreqMs = 0;
            WireN = 0;
            ProbeN = 0;
            HeardN = 0;
            ProbeMs = -100000;
        }

        /// (_on_refused) The relay said no (CONNACK 5; it closes the link). Why, from what the game's server said
        /// (relay_refused), and when to ask again: no account yet ("hello": the server's hello first, then
        /// the relay at once, _process; a server that does not answer: after a growing wait); SERVER IS FULL
        /// or a closed account ("full", "closed"): not this run (the lobby says why: offline_line); an
        /// account the server knows ("refused": a clock more than 12 h off before the server's clock was
        /// known, a passing fault): REFUSED_RETRY_S later at the soonest.
        internal void OnRefused()
        {
            RelayRefused = Refusal(server.Full, server.Closed, server.HelloOk, server.AccountBlocked);
            RefusedMs = clock.TicksMs;
            FailN += 1;
            UpMs = -1;
            switch (RelayRefused)
            {
                case "hello":
                    double wait = RetryDelay(FailN, false, randf());
                    RetryT = wait > 30.0 ? wait : 30.0;
                    server.Hello();
                    break;
                case "refused":
                    RetryT = REFUSED_RETRY_S * (1.0 + RETRY_JITTER * randf());
                    break;
                default:
                    RetryT = REFUSED_RETRY_S;
                    break;
            }
            Connected = false;
            Status = "offline";
            if (Ws != null)
                Ws.Close();
            Ws = null;
            LinkReset();
        }

        /// Whether a link that closed was the relay refusing the login: closed cleanly (a close frame with
        /// 1000) after this phone's CONNECT and before any CONNACK came through. The relay (and the checks'
        /// test relay) sends CONNACK 5 and closes at once; both arrive together, and the WebSocket keeps
        /// nothing of what came with a close (STATE_CLOSED, no packet to read), so the close is all this
        /// phone sees of a refusal. Any other close is a link that failed: no close frame (-1: the network
        /// went away), the relay's host going away (1001, 1006, 1011), or one after the CONNACK.
        public static bool ClosedAsRefused(bool connected, bool sentConnect, long closeCode) =>
            !connected && sentConnect && closeCode == 1000;

        /// Why the relay refused this phone, from the game's server: "full", "closed", "blocked" (closed by
        /// the admin panel's BLOCK: ServerApi asks again now and then), "hello" (no answer to its hello yet:
        /// the account may not exist) or "refused".
        public static string Refusal(bool full, bool closed, bool helloOk, bool blocked = false)
        {
            if (full)
                return "full";
            if (closed)
                return blocked ? "blocked" : "closed";
            return helloOk ? "refused" : "hello";
        }

        /// The ONLINE window's line while this phone is not online: what it waits for, in the player's words.
        public string OfflineLine()
        {
            if (Status == "preparing")
                return "GETTING READY...";
            if (Status == "connecting")
                return "CONNECTING...";
            switch (RelayRefused)
            {
                case "full":
                    return "SERVER IS FULL: ONLINE PLAY NEEDS A SPOT. PLAY WITHOUT INTERNET STILL WORKS";
                case "closed":
                    return "THIS ACCOUNT MOVED TO ANOTHER PHONE: NO ONLINE PLAY HERE. PLAY WITHOUT INTERNET STILL WORKS";
                case "blocked":
                    return "THIS ACCOUNT IS BLOCKED: NO ONLINE PLAY. PLAY WITHOUT INTERNET STILL WORKS";
                case "hello":
                case "refused":
                    return "THE GAME'S SERVER HAS NOT LET THIS PHONE IN YET: RETRYING...";
            }
            return "NO INTERNET: RETRYING... OR TAP PLAY WITHOUT INTERNET";
        }

        /// (_reconnect) Drops a link that went dead without closing and connects again (_link_failed); a match
        /// going on goes on (its room is subscribed again on the CONNACK, keys and counters kept): this phone is
        /// away from it meanwhile (_note_absent).
        internal void Reconnect()
        {
            if (InSession)
                NoteAbsent(LastRxMs);
            if (Ws != null)
                Ws.Close();
            Ws = null;
            Connected = false;
            Rx.Clear();
            RxSkip = 0;
            LinkFailed();
            LinkReset();
        }

        /// (_check_away) Once a frame (now: the tick clock): how long this phone was gone since the last frame,
        /// the gap on the tick clock or an app pause measured on the wall clock (the tick clock stops while the
        /// phone sleeps). Away a while in a match, this phone was absent (_note_absent): it asks for the
        /// match's state when back. Absent about as long as the other phone waits (self_grace_ms), it is
        /// this phone that dropped out of the match (the other may have ended it by now): whatever waits in
        /// its buffer (old states, the other's "bye") must not say otherwise. Away longer than
        /// AWAY_RECONNECT_MS, its link is made new (a phone network may have dropped it meanwhile).
        internal void CheckAway(long now)
        {
            long away = FrameMs >= 0 ? now - FrameMs : 0;
            if (LoadStall(FrameMs >= 0 ? FrameMs : now))
                away = 0;                 // the gap began while the match loaded: the load, not this phone away
            FrameMs = now;
            away = Math.Max(away, AwayWallMs);
            AwayWallMs = 0;
            if (InSession && away > AWAY_AFTER_MS / 2)
                NoteAbsent(now - away);
            if (InSession && Absent && now - AbsentMs > SelfGraceMs())
                EndSession("connection lost");
            if (away > AWAY_RECONNECT_MS && Ws != null)
                Reconnect();
        }

        /// How long the other phone waits for a silent one in a match (Lan: SILENCE_MS, its socket closes),
        /// and how long this phone may be away from one before it has dropped out.
        /// Checks can shorten that grace (LW_AWAY_GRACE_MS, read only outside a release build) so that an
        /// absence past it takes seconds; this phone's own grace stays 1.5 s shorter than the other's.
        public long GraceMs() => GraceOverride > 0 ? GraceOverride : AWAY_GRACE_MS;

        public long SelfGraceMs() => GraceMs() - (AWAY_GRACE_MS - SELF_GRACE_MS);

        /// (_note_absent) This phone is away from its match since `since` (tick clock): paused, or its link
        /// dropped. Back, it rejoins: the arena asks for the match's state ("back") and holds its states until it
        /// came.
        internal void NoteAbsent(long since)
        {
            if (!InSession)
                return;
            AbsentMs = Absent ? Math.Min(AbsentMs, since) : since;     // (away at least that long)
            Absent = true;
            Rejoin = true;
        }

        /// Whether this phone is back from an absence and waits for the other phone's word ("sync").
        public bool Rejoining() =>
            InSession && Rejoin && (Absent || ResumeWait || clock.TicksMs - BackMs < REJOIN_WAIT_MS);

        /// (_present) This phone hears its match again (the other phone, or an all-human match's host).
        internal void Present(long now)
        {
            if (Absent)
            {
                Absent = false;
                BackMs = now;
            }
        }

        public void Rejoined()
        {
            Rejoin = false;
            ResumeWait = false;
        }

        /// All-human: the members who left this match (LEFT for the rest of it; after a restart, from the
        /// session file).
        public List<object> LeftMembers()
        {
            if (!SessionMulti)
                return new List<object>();
            var left = (GDict)Multi.Get("left", new GDict());
            return new List<object>(left.Keys());
        }

        /// Whether that match player is AWAY now (peer_away_changed).
        public bool PeerIsAway(string id) => AwayIds.Has(id);

        /// (_set_away) A player of this match was heard (away false) or has been silent AWAY_AFTER_MS (true). Only
        /// a phone that is there itself takes another for away (an absent one hears nobody).
        internal void SetAway(string id, bool away)
        {
            if (id == "" || away == AwayIds.Has(id) || (away && (Absent || !ArenaListens())))
                return;
            if (away)
                AwayIds[id] = true;
            else
                AwayIds.Erase(id);
            PeerAwayChanged?.Invoke(id, away);
        }

        /// A number both phones of this match get, and nobody else (an HMAC of `what` with the room's key):
        /// the seed of what must come out the same on both (the safe zone's centre each round).
        public long MatchSeed(string what)
        {
            byte[] d = GCrypto.HmacDigest(HashType.Sha256, Mac.Length > 0 ? Mac : new byte[] { 0 }, GStr.Utf8(Room + "/" + what));
            if (d.Length < 8)
                return 0;
            long seed = 0;
            for (int i = 7; i >= 0; i--)
                seed = (seed << 8) | d[i];        // (decode_s64(0): little-endian)
            return seed;
        }

        /// (_reset_away) The session (re)starts: nobody away.
        internal void ResetAway()
        {
            Absent = false;
            Rejoin = false;
            AwayIds.Clear();
        }

        /// Whether a frame gap that began at `since` (the tick clock) is a match loading (LOAD_STALL_MS):
        /// in a session whose arena did not listen yet, or began listening at most LOAD_STALL_MS before.
        public bool LoadStall(long since)
        {
            if (!InSession)
            {
                ListenMs = -1;
                return false;
            }
            if (!ArenaListens())
            {
                ListenMs = -1;
                return true;
            }
            if (ListenMs < 0)
                ListenMs = since;           // (it began listening during the frame the gap began after)
            return since - ListenMs <= LOAD_STALL_MS;
        }

        /// (_tick_invites) Invites that waited too long: a group invite and a challenge here INVITE_TIMEOUT_MS, a
        /// challenge sent as long, or QUICK_TIMEOUT_MS when it is a QUICK MATCH one that got no "acc" yet
        /// (the other phone answers those by itself; once it did, the room handshake has the long wait: a
        /// slow connection is not a silent seeker); invite_unanswered tells a timeout from a decline.
        internal void TickInvites(long now)
        {
            if (!Ginv.IsEmpty() && now - GV.Int(Ginv["t"]) > INVITE_TIMEOUT_MS)
            {
                Ginv = new GDict();
                GroupChanged?.Invoke();
            }
            // (bool(get(k, false)): Get's default null is false as Godot's false is, and boxes nothing each frame)
            bool quick = GV.Truthy(Outgoing.Get("quick")) && !GV.Truthy(Outgoing.Get("took"));
            if (!Outgoing.IsEmpty() && !InSession && now - GV.Int(Outgoing["t"]) > (quick ? QUICK_TIMEOUT_MS : INVITE_TIMEOUT_MS))
            {
                string who = GV.Str(Outgoing["name"]);
                CancelInvite();
                InviteUnanswered = true;
                InviteAnswered?.Invoke(false, who);
            }
            if (!Incoming.IsEmpty() && now - GV.Int(Incoming["t"]) > INVITE_TIMEOUT_MS)
            {
                Incoming = new GDict();
                InviteCancelled?.Invoke();
            }
        }

        /// (_notification) The app goes to the background (paused) or comes back. [C#: App calls it from Unity's
        /// OnApplicationPause: true for NOTIFICATION_APPLICATION_PAUSED, false for _RESUMED.]
        public void PauseChanged(bool paused)
        {
            if (paused)
            {
                PausedUnix = clock.UnixTime;
                // NetRooms.hub().away(self): a PUBLIC room hosted here leaves the list while the app sleeps (CATCH-UP
                // social: the social lane's NetRooms hub)
                if (Connected && WantLobby)
                    SayBye();                   // (the others take this phone off their lists while it sleeps)
                if (Ws != null)
                    Flush(true);                // (now: the next frame comes only when the app is back)
            }
            else if (PausedUnix > 0.0)
            {
                AwayWallMs = Math.Max(GV.Int((clock.UnixTime - PausedUnix) * 1000.0), 0);
                PausedUnix = 0.0;
                if (WantLobby)
                    AnnounceSoon(0.0);          // back: listed again by the others at once
                if (Ws == null && RelayRefused == "")
                    RetryT = Math.Min(RetryT, 0.5);     // (offline: the network may be back with the app)
            }
        }

        /// (_process) Every frame (App's Pump, paused or not). [C#: the calls deferred since the last frame run
        /// first (call_deferred).]
        public void Process(double delta)
        {
            RunDeferred();
            CheckAway(clock.TicksMs);       // before anything in the buffer is read
            if (InSession && !Absent && SeqKept > 0)
            {
                InMatchUnix = clock.UnixTime;
                // (_save_resume() when the file is RESUME_SAVE_MS old: the match resume is not ported, OWNER CHANGE)
            }
            // (_tick_direct(delta) while direct is not null, _tick_pairs(delta) while _pairs is not empty: the direct
            // paths are not ported, OWNER CHANGE)
            TickIdentity(delta);
            if (Ws == null)
            {
                if ((WantLobby || InSession) && Key != null)
                {
                    if ((RelayRefused == "hello" && (server.HelloOk || server.Full || server.Closed))
                        || (RelayRefused == "blocked" && server.HelloOk && !server.Closed))
                    {
                        RelayRefused = "";
                        // (the server answered: the account exists now, the relay again; or there is none,
                        // and _connect says so without asking the relay: SERVER IS FULL, a closed account)
                        RetryT = Math.Min(RetryT, randf() * (1.0 - 0.2) + 0.2);     // randf_range(0.2, 1.0)
                    }
                    RetryT -= delta;
                    if (RetryT <= 0.0)
                        Connect();
                }
                return;
            }
            InboxBudget = Math.Min(InboxBudget + delta * INBOX_RATE, 8.0);
            Ws.Poll();
            WsState st = Ws.GetReadyState();
            if (st == WsState.Closed)
            {
                bool refused = ClosedAsRefused(Connected, SentConnect, Ws.GetCloseCode());
                Ws = null;
                Connected = false;
                if (InSession)
                    NoteAbsent(LastRxMs);        // (the match goes on: this phone connects again, AWAY meanwhile)
                if (refused)
                {
                    OnRefused();                 // (its CONNACK 5 came with the close: closed_as_refused)
                    return;
                }
                LinkFailed();
                LinkReset();
                return;
            }
            if (st == WsState.Open)
            {
                if (!SentConnect)
                    SendConnect();
                int n = 0;
                while (Ws.GetAvailablePacketCount() > 0 && n < 200)
                {
                    n += 1;
                    Rx.AddRange(Ws.GetPacket());
                }
                Parse();
                if (Ws == null)
                    return;                       // (the relay said no: _on_refused)
                if (OutQ.Count > 0)
                    Flush();                      // (what the pace held back last frame)
            }
            ConnectT += delta;
            if (!Connected && ConnectT > CONNACK_WAIT_S && !ByeAfterFlush)
            {
                Ws.Close();          // no answer from the relay: a new try after a wait
                Ws = null;
                LinkFailed();
                LinkReset();
                return;
            }
            if (!Connected)
                return;
            long now0 = clock.TicksMs;
            // A link dead without closing (the network went away, a phone moved from Wi-Fi to mobile data,
            // the relay stalls): in a match nothing at all heard for AWAY_MS (its room is never that quiet:
            // the pings), anywhere an own message (the lobby announce, a PINGREQ) not back in ECHO_WAIT_MS.
            // In a match that is this phone away (it connects again), not the other one leaving. (An idle
            // link that dies says so through the WebSocket's own pings: HEARTBEAT_S.)
            if ((InSession && now0 - LastRxMs > AWAY_MS) || EchoOverdue(now0, EchoTs, EchoMs, PingreqMs))
            {
                Reconnect();
                return;
            }
            if (PingreqMs == 0 && now0 - RttWantMs < 2000 && now0 - RttMs > RTT_FRESH_MS)
                SendPing(now0);                 // (the lobby's ping chip is on screen: its number kept fresh)
            PongBudget = Math.Min(PongBudget + delta, 3.0);
            TickRoom(delta);
            if (!Grp.IsEmpty())
                TickGroup(delta, clock.TicksMs);
            SyncGroupVoice();
            TickCode(delta, clock.TicksMs);
            // (_tick_mm(delta, now) while _mm is not empty: gseek matchmaking is not ported, OWNER CHANGE)
            CardT -= delta;
            if (CardKey(MyCard()) != CardSig)
                CardT = Math.Min(CardT, CARD_CHANGE_S);
            if (CardT <= 0.0)
                PublishCard();
            int checkedN = 0;
            while (DirQueue.Count > 0 && checkedN < CARDS_PER_FRAME)
            {
                checkedN += 1;
                object payload = DirQueue[0];
                DirQueue.RemoveAt(0);
                CheckCard((byte[])payload);
            }
            TickHellos();
            if (WantLobby)
                TickPresence(delta, clock.TicksMs);
            long now = clock.TicksMs;
            List<string> gone = null;
            if (!Peers.IsEmpty())
            {
                foreach (KeyValuePair<string, object> p in Peers)
                {
                    if (now - GV.Int(((GDict)p.Value)["seen"]) > PEER_TIMEOUT_MS)
                        (gone ??= new List<string>()).Add(p.Key);
                }
            }
            if (gone != null)
            {
                foreach (string id in gone)
                    Peers.Erase(id);
                PeersChanged?.Invoke();
            }
            // (the other phone said it was loading LOAD_STALL_MS + SILENCE_MS ago at most: its arena's
            // first frames may stall a while longer)
            long waitMs = GraceMs() + (now - PeerKaMs < SILENCE_MS + LOAD_STALL_MS ? LOAD_STALL_MS : 0);
            if (InSession && SessionMulti)
            {
                // (_check_members(now): the all-human match is not ported, OWNER CHANGE)
            }
            else if (InSession)
            {
                // (an AWAY phone stays so while it only says it is loading: LOAD_KINDS)
                string opp = GV.Str(Opponent.Get("id", ""));
                SetAway(opp, now - (AwayIds.Has(opp) ? LastLive : LastHeard) > AWAY_AFTER_MS);
            }
            if (InSession && now - LastHeard > waitMs)
                EndSession("left");
            TickInvites(now);
        }

        /// (_tick_room) Every frame while connected (now: the tick clock): the room handshake (and how long a
        /// challenge accepted here may take), the keep-alive while the match loads, the custom-room join.
        internal void TickRoom(double delta) => TickRoom(delta, clock.TicksMs);

        internal void TickRoom(double delta, long now)
        {
            TickHeldVoice(now);
            // (_mk_tick(now) in an all-human match with a room: the all-human match is not ported, OWNER CHANGE)
            if (Room != "" && !InSession)
            {
                JoinT -= delta;
                if (JoinT <= 0.0)
                {
                    JoinT = 1.0;
                    // (_room_send({"k": "join"}) unless an all-human match's host: the match room's handshake is not
                    // ported, OWNER CHANGE)
                }
                // An all-human match whose members do not all say "join" in time: the host starts with those
                // that did (the others are LEFT at once), a member gives up on a host that never answers.
                if (SessionMulti)
                {
                    // (_multi_start / _multi_abort after JOIN_TIMEOUT_MS: the all-human match is not ported, OWNER
                    // CHANGE)
                }
                // A challenge accepted here whose room handshake never completes (the challenger went
                // away right after): give up, so the popup does not wait for ever.
                else if (AcceptMs > 0 && now - AcceptMs > JOIN_TIMEOUT_MS)
                {
                    string who = GV.Str(Opponent.Get("name", "PLAYER"));
                    LeaveRoom();
                    InviteFailed?.Invoke(who);
                }
            }
            else if (InSession && !ArenaListens() && now - SessionMs < LOAD_KEEP_MS)
            {
                // The match is loading here (the arena listens once it is up): a keep-alive every second,
                // so the other phone does not take a slow load for leaving.
                KeepT -= delta;
                if (KeepT <= 0.0)
                {
                    KeepT = 1.0;
                    // (_room_send({"k": "ka"}): the match room's traffic is not ported, OWNER CHANGE)
                }
            }
            if (InSession && ArenaListens())
            {
                // The round trip to the other phone: a numbered ping it answers at once (NetPing). Only
                // once the arena is up on both: a phone that never gets its match loaded must still fall
                // silent after LOAD_KEEP_MS, so the other one stops waiting for it.
                PeerPingT -= delta;
                if (PeerPingT <= 0.0)
                {
                    PeerPingT = PEER_PING_S;
                    PingN += 1;
                    PeerPings[PingN] = now;
                    PeerPings.Remove(PingN - 4);
                    // (_room_send({"k": "pi", "i": _ping_n}): the match room's traffic is not ported, OWNER CHANGE)
                }
            }
            if (!Join.IsEmpty() && !InSession)
            {
                // Asking to join, then (let in) asking again now and then: the host answers while its room
                // is open, so a room that closed or a host that left is noticed (join_state "none"). Seated
                // in the room's group, its own beats tell that (GROUP_TIMEOUT_MS: _room_gone): no asks then.
                bool seated = JoinState == "in" && InRoom() && !GV.Truthy(Grp.Get("joining"));
                if (seated)
                    Join["t"] = now;
                Join["ask_t"] = GV.Float(Join["ask_t"]) - delta;
                if (GV.Float(Join["ask_t"]) <= 0.0 && (JoinState == "asking" || JoinState == "in") && !seated)
                {
                    Join["ask_t"] = JoinState == "asking" ? 2.0 : 5.0;
                    PublishJson(ROOT + "/c/" + GV.Str(Join["code"]), new GDict
                    {
                        { "t", "ask" }, { "from", MyId }, { "name", GV.Str(game.Profile["name"]) },
                        { "bundle", GV.Str(game.Profile["bundle"]) }, { "pk", PkPem },
                        { "mac", RoomTag((byte[])Join["key"], "ask", MyId) },
                        { "rv", 1L },                   // RoomRules.TEXT_V (CATCH-UP foundation: Core.Rules' RoomRules)
                        { "an", GV.Str(Join.Get("an", "")) }, { "hv", 1L },
                    });
                }
                // (a join its host holds while the room's match runs, "rwait": for as long as the host says so)
                long patience = RoomHeld() ? HELD_GAP_MS : (RoomWaitingHost() ? REJOIN_TIMEOUT_MS : JOIN_TIMEOUT_MS);
                if (now - GV.Int(Join["t"]) > patience && (JoinState == "asking" || JoinState == "in"))
                {
                    JoinState = "none";
                    RoomChanged?.Invoke();
                }
                RoomAnswerLate(now);
            }
            PumpRooms(now);
            // (NetRooms.hub().process(delta, self, now) while away_code() is not "": the room's match, its card says
            // PLAYING with no lobby here to say it. CATCH-UP social: the social lane's NetRooms hub)
        }
    }
}
