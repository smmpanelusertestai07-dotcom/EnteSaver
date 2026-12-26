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
//     _RESUMED); _ready -> Ready(): NetHost.CloudService calls it once, then makes the NetVoice hub (its
//     NetVoice.hub(): NetHost.VoiceService, STEP 3d).
//   _process -> Process(delta): App's Pump, every frame; it first runs the calls deferred since the last one
//     (call_deferred: Cloud.cs's RunDeferred; Godot runs them at the end of the frame they were deferred in, so they
//     run one frame later here: Cloud.Mqtt.cs's header, CATCH-UP foundation).
//   Time.get_ticks_msec / get_unix_time_from_system -> the IClock; WebSocketPeer.new() -> INetFactory; the Server
//     autoload -> IServerLink; Game.profile -> GameState.Profile; randf() -> the port's randf (Cloud.cs).
//   A default argument that is a call (_link_failed's and _tick_room's `now := Time.get_ticks_msec()`) -> an
//     overload without it.
//   relay_url's LW_MQTT_URL and _ready's LW_AWAY_GRACE_MS are read where Godot reads them (not a "template", an
//     exported build): the Unity Editor and dotnet, never a player build. Without LW_MQTT_URL the Editor and dotnet
//     talk to RelayConfig.DeadUrl, a port of this machine where nothing listens, never to the live relay by accident
//     (the port's own, the owner's rule: local tests never touch the live servers): RelayConfig, at the end of this
//     file, says which relay a run talks to.
//   THE LIVE RELAY GATE (the port's own, PLAN 2.6: dev and test builds never log in to the live relay; cloud.gd logs in
//     wherever it runs): LiveRelayGate, at the end of this file, is the INetFactory App gives Cloud (RegisterNet,
//     relay STEP 2e) with ServerConfig.LiveWrites; while that is off only a test relay (its IsTestRelay) is opened, and
//     connect_to_url refuses RELAY_URL before anything leaves the phone, which _connect takes as a link that could
//     not open (Godot's own path: _link_failed). Cloud's one change for it: offline_line says that such a build has no
//     online play (LiveRelayGate.TEST_BUILD_LINE), where NO INTERNET would send its tester looking for a network.
//   THE SIGN-IN IN THE REQUEST (the port's own: Tools/ported_from/gap_relay_door.txt; cloud.gd's request brings nothing
//     and signs in with its CONNECT alone): the request that opens the link brings the CONNECT's sign-in in its headers
//     (Cloud.Mqtt.cs SignInHeaders), made in _connect for each try and kept for the CONNECT (linkPass), so that the
//     relay knows who asks before there is a link. A request refused with 401 or 403 is waited out as a CONNACK 5
//     (RequestRefused, _on_refused); any other answer, a 503 too, is a link that failed (_link_failed). Only _connect
//     sets those headers, for relay_url()'s relay, and only the gate's MayOpen lets them leave. So a try costs a
//     signature also when it opens no link (cloud.gd signs only once a link is open): while this phone waits for a try
//     a worker makes its sign-in (SignInAhead, at the end of this file), so that a match goes on without a stutter
//     while the relay cannot be reached.
//   The calls into what the OWNER CHANGE of 5 Dec 22:40 takes off the phones (online matches go to the match
//     server: the direct paths _tick_direct / _tick_pairs, the all-human match _check_members / _mk_tick /
//     _multi_start / _multi_abort, gseek's _tick_mm, the match resume _save_resume, the match room's own traffic
//     _room_send: "join", "ka", "pi") are left out where they stand, each with a line saying so. The custom
//     room's ask is main's (the social lane's rooms protocol): Weapons.NUMBERS_V is Cloud.Rooms.cs's NumbersV().
//   The calls into functions a later step ports (relay STEP 3d, the social lane's GROUP CODE join) go to the stubs
//     at the end of Cloud.cs, each named with that step; end_session is Cloud.RoomCrypto.cs's (STEP 3b).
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
using System.Threading.Tasks;
using WolfArena.Core;
using WolfArena.Core.Crypto;

namespace WolfArena.Net.Protocol
{
    public sealed partial class Cloud
    {
        /// The sign-in of the link that is open or being opened (relay_password's text; the port's own, THE SIGN-IN IN THE
        /// REQUEST): what its request brought, and its CONNECT's password.
        string linkPass = "";

        /// The next try's sign-in, made while this phone waits for that try (the port's own: SignInAhead, at the end of this
        /// file).
        internal readonly SignInAhead NextSignIn = new SignInAhead();

        // ---------------------------------------------------------------- the node (cloud.gd 521-538)

        /// (_ready) The node enters the tree. [C#: NetHost.CloudService calls it once, after it made Cloud; Godot's
        /// name and process mode have no counterpart (Pump runs Process every frame, paused or not). NetVoice.hub() (it
        /// plays the players' voice_from and sends the microphone's) is NetHost.VoiceService's, which CloudService
        /// calls right after: the engine-free Cloud cannot make Unity's microphone and players.]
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
        /// [C#: "outside a release build" is Godot's not OS.has_feature("template"): the Unity Editor and dotnet.
        /// There, without LW_MQTT_URL, the relay is RelayConfig.DeadUrl, never the live one by accident: RelayConfig.]
        public static string RelayUrl()
        {
#if UNITY_EDITOR || !UNITY_5_3_OR_NEWER
            string env = Environment.GetEnvironmentVariable("LW_MQTT_URL") ?? "";
#else
            string env = "";
#endif
            return RelayConfig.RelayUrlFrom(env, RelayConfig.PlayerBuild);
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
            // (a test world's relay takes only accounts its server made, as the live one: RelayConfig.TestWorld)
            if (!LoginReady(server.HelloOk, now - WantMs, RelayUrl() != RELAY_URL && !RelayConfig.TestWorld))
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
            long ts = UnixMs() + server.ServerOffset;
            linkPass = NextSignIn.Take(MyId, ts) ?? RelayPassword(ts, Key);
            Ws.HandshakeHeaders = SignInHeaders(MyId, linkPass);     // (the port's own: THE SIGN-IN IN THE REQUEST)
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

        /// (_on_refused) The relay said no (CONNACK 5; it closes the link. Or, the port's own, 401 or 403 to the request
        /// for one: RequestRefused). Why, from what the game's server said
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

        /// Whether the relay refused the request that was to open the link (the port's own: THE SIGN-IN IN THE REQUEST), by
        /// the HTTP status it answered with: 401 or 403, a sign-in it does not take. Any other (503: it can not say now;
        /// 0: no answer) is a link that failed.
        public static bool RequestRefused(int status) => status == 401 || status == 403;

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

        /// The ONLINE window's line while this phone is not online: what it waits for, in the player's words. Not as
        /// Godot (OWNER CHANGE 15 Dec): PLAY WITHOUT INTERNET is hidden (UI's LobbyRules.LAN_SHOWN), so these lines say
        /// TRAINING, the lobby's own word, where Godot's say PLAY WITHOUT INTERNET. And a test build says that it never
        /// goes online, whatever it is doing (GateShut: never a release build's line). And a phone whose account was refused for
        /// another reason than SERVER IS FULL says that one (INoAccountWhy; gap_doors.txt NO ACCOUNT FOR THIS PHONE). And a phone
        /// whose account moved to another one leads to COINS, which says what to do (Godot's: NO ONLINE PLAY HERE). And NO INTERNET
        /// is said only by a phone without a network: with one it is SERVER NOT REACHABLE (NoAnswer).
        public string OfflineLine()
        {
            if (GateShut())
                return LiveRelayGate.TEST_BUILD_LINE;
            if (Status == "preparing")
                return "GETTING READY...";
            if (Status == "connecting")
                return "CONNECTING...";
            switch (RelayRefused)
            {
                case "full":
                    string why = (server as INoAccountWhy)?.NoAccountLine() ?? "";
                    return why != "" ? why : "SERVER IS FULL: ONLINE PLAY NEEDS A SPOT. TRAINING STILL WORKS";
                case "closed":
                    return "THIS ACCOUNT MOVED TO ANOTHER PHONE. NOT YOU? OPEN COINS. TRAINING STILL WORKS";
                case "blocked":
                    return "THIS ACCOUNT IS BLOCKED: NO ONLINE PLAY. TRAINING STILL WORKS";
                case "hello":
                case "refused":
                    return "THE GAME'S SERVER HAS NOT LET THIS PHONE IN YET: RETRYING...";
            }
            return NoAnswer.Line("NO INTERNET: RETRYING... TRAINING STILL WORKS");
        }

        /// Whether THE LIVE RELAY GATE keeps this build off the relay it would log in to: a test build's (ServerConfig.
        /// LiveWrites false) and the live relay. Never a release build's: its gate opens every relay.
        bool GateShut() => net is LiveRelayGate gate && !gate.MayOpen(RelayUrl());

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
            if (!InSession || InMatchTalk())
                return;                      // [sp-talk] (a match's talk room: the match server's match goes on regardless)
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
            // (unity/sp-start: an accepted challenge held for the lobby's room ticket waits for the ticket's end instead:
            // Cloud.MatchCodes.cs HoldChallenge)
            if (!Outgoing.IsEmpty() && !InSession && !GV.Truthy(Outgoing.Get("held"))
                && now - GV.Int(Outgoing["t"]) > (quick ? QUICK_TIMEOUT_MS : INVITE_TIMEOUT_MS))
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
                NetRooms.Hub().Away(this);      // (a PUBLIC room hosted here leaves the list while the app sleeps)
                SayAway();                      // [C#] (this phone's room or team hears it: Rooms/GroupAway.cs)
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
                GrpBeatT = 0.0;                 // [C#] (and in its room or team)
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
                        || (RelayRefused == "blocked" && server.HelloOk && !server.Closed)
                        || (RelayRefused == "full" && server.HelloOk && !server.Full))
                    {
                        RelayRefused = "";
                        // (the server answered: the account exists now, the relay again; or there is none,
                        // and _connect says so without asking the relay: SERVER IS FULL, a closed account. Not in Godot,
                        // where a full server is asked at the next start only: one that made the account at last)
                        RetryT = Math.Min(RetryT, randf() * (1.0 - 0.2) + 0.2);     // randf_range(0.2, 1.0)
                    }
                    RetryT -= delta;
                    if (RetryT <= 0.0)
                        Connect();
                    else if (RetryT <= SignInAhead.LEAD_S)
                        NextSignIn.Begin(MyId, Key, UnixMs() + server.ServerOffset);     // (the port's own)
                }
                return;
            }
            InboxBudget = Math.Min(InboxBudget + delta * INBOX_RATE, 8.0);
            Ws.Poll();
            WsState st = Ws.GetReadyState();
            if (st == WsState.Closed)
            {
                bool refused = ClosedAsRefused(Connected, SentConnect, Ws.GetCloseCode()) || RequestRefused(Ws.GetHandshakeStatus());
                Ws = null;
                Connected = false;
                if (InSession)
                    NoteAbsent(LastRxMs);        // (the match goes on: this phone connects again, AWAY meanwhile)
                if (refused)
                {
                    OnRefused();                 // (its CONNACK 5 came with the close: closed_as_refused; or its 403)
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
            if ((InSession && !InMatchTalk() && now0 - LastRxMs > AWAY_MS) || EchoOverdue(now0, EchoTs, EchoMs, PingreqMs))   // [sp-talk] (a talk room may be quiet)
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
            TickAsk(clock.TicksMs);         // [Unity only] the one player's card asked for (Cloud.Cards.cs)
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
                CheckMembers(now);           // [sp-talk] a match's talk room's part (Cloud.MatchTalk.cs)
            }
            else if (InSession)
            {
                // (an AWAY phone stays so while it only says it is loading: LOAD_KINDS)
                string opp = GV.Str(Opponent.Get("id", ""));
                SetAway(opp, now - (AwayIds.Has(opp) ? LastLive : LastHeard) > AWAY_AFTER_MS);
            }
            if (InSession && !InMatchTalk() && now - LastHeard > waitMs)   // [sp-talk] (who left: the match server's ROSTER)
                EndSession("left");
            TickInvites(now);
        }

        /// (_tick_room) Every frame while connected (now: the tick clock): the room handshake (and how long a
        /// challenge accepted here may take), the keep-alive while the match loads, the custom-room join.
        internal void TickRoom(double delta)
        {
            long now = clock.TicksMs;
            if (away.WasAway(now, Ws, out long gap, out bool missed))
                CameBack(now, gap, missed);     // [C#: the app was in the background, or the line was gone: Rooms/GroupAway.cs]
            TickRoom(delta, now);
        }

        /// How long this phone's join of a room goes on after its host's last word (or from its start: none yet).
        long JoinPatience()
        {
            if (RoomHeld())
                return HELD_GAP_MS;             // (a join its host holds while the room's match runs, "rwait": for as long as the host says so)
            if (RoomWaitingHost())
                return REJOIN_TIMEOUT_MS;
            // [C#] (who has the ID from a friend: he may be in the app he sent it with, Rooms/GroupAway.cs)
            return JoinWaits() ? GroupAway.WAIT_MS : JOIN_TIMEOUT_MS;
        }

        internal void TickRoom(double delta, long now)
        {
            TickHeldVoice(now);     // (the match voice's hold: the lan lane's Cloud.MatchRoom.Talk.cs)
            // (_mk_tick(now) in an all-human match with a room: the all-human match is not ported, OWNER CHANGE)
            TickMatchTalk(now);     // [sp-talk] a match's talk room: its seat claim and _mk_tick (Cloud.MatchTalk.cs)
            if (Room != "" && !InSession)
            {
                JoinT -= delta;
                if (JoinT <= 0.0)
                {
                    JoinT = 1.0;
                    if (!(SessionMulti && IsHost))
                        RoomSend(new GDict { ["k"] = "join", ["wv"] = NumbersV() });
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
            else if (InSession && !ArenaListens() && now - SessionMs < LOAD_KEEP_MS && !InMatchTalk())   // [sp-talk] (no "ka")
            {
                // The match is loading here (the arena listens once it is up): a keep-alive every second,
                // so the other phone does not take a slow load for leaving.
                KeepT -= delta;
                if (KeepT <= 0.0)
                {
                    KeepT = 1.0;
                    RoomSend(new GDict { ["k"] = "ka" });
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
                    RoomSend(new GDict { ["k"] = "pi", ["i"] = PingN });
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
                    Join["ask_t"] = JoinState == "asking" ? GroupAway.AskS(now - GV.Int(Join["t"])) : 5.0;
                    // (the ask goes to the room's host, another phone: the data lane's rule 1, Tools/ported_from/
                    // data.txt, takes its name and bundle from GameState.ProfileToShare(), never Profile: a profile
                    // that did not verify then sends Godot's, its name and the "default" bundle. No GameState (a
                    // check's Cloud): no name, no outfit)
                    GDict shared = game != null ? game.ProfileToShare() : new GDict();
                    PublishJson(ROOT + "/c/" + GV.Str(Join.Get("code", "")), new GDict
                    {
                        { "t", "ask" }, { "from", MyId }, { "name", GV.Str(shared.Get("name", "")) },
                        { "bundle", GV.Str(shared.Get("bundle", "")) }, { "pk", PkPem },
                        { "mac", RoomTag(Join.Get("key") as byte[], "ask", MyId) }, { "rv", Core.Rules.RoomRules.TEXT_V },
                        { "an", GV.Str(Join.Get("an", "")) }, { "hv", 1L }, { "wv", NumbersV() },
                    });
                }
                if (now - GV.Int(Join["t"]) > JoinPatience() && (JoinState == "asking" || JoinState == "in"))
                {
                    JoinState = "none";
                    RoomChanged?.Invoke();
                }
                RoomAnswerLate(now);
            }
            PumpRooms(now);
            if (AwayCode() != "")
                NetRooms.Hub().Process(delta, this, now);     // (the room's match: its card says PLAYING, no lobby here to say it)
        }
    }

    /// THE LIVE RELAY GATE (PLAN 2.6, the live account budget; the port's own: cloud.gd logs in wherever it runs). A dev
    /// or test build never logs in to the live relay: its only live call is GET /v1/status. Net.Protocol does not see
    /// ServerConfig.LiveWrites (the Server assembly's switch that keeps ServerApi and DeviceRestore off the live
    /// server; false in every dev and test build), so App gives Cloud its INetFactory through this gate with that
    /// switch (RegisterNet, relay STEP 2e: new Cloud(new LiveRelayGate(factory, ServerConfig.LiveWrites, log), ...)).
    /// While it is off, a WebSocket's connect_to_url goes through only to a test relay (IsTestRelay: LW_MQTT_URL's,
    /// read outside a release build); to RELAY_URL, or anywhere else, it answers ERR_UNAUTHORIZED before the socket
    /// under it is asked to connect, which _connect takes as a link that could not open (_link_failed: offline, the
    /// next try after retry_delay), as ServerApi answers a call it may not send "net"; the lobby then says TEST_BUILD_LINE.
    /// The first refusal says so in the log, once. UDP sockets (the direct path and LAN: never the relay) pass as they
    /// are.
    public sealed class LiveRelayGate : INetFactory
    {
        /// Godot's ERR_UNAUTHORIZED: what connect_to_url answers for a relay this build may not log in to.
        public const int ERR_UNAUTHORIZED = 4;

        /// What a build says that this gate keeps offline (Cloud.OfflineLine; the port's own words).
        public const string TEST_BUILD_LINE = "ONLINE IS OFF IN THIS TEST BUILD: TRAINING STILL WORKS.";

        readonly INetFactory inner;
        readonly bool liveWrites;
        readonly ILog log;
        bool said;

        /// inner: the sockets (NetFactory in the game); liveWrites: ServerConfig.LiveWrites; log: the refusal's line.
        public LiveRelayGate(INetFactory inner, bool liveWrites, ILog log)
        {
            this.inner = inner;
            this.liveWrites = liveWrites;
            this.log = log;
        }

        /// Whether this build may open a WebSocket to `url`: any while live writes are on, else a test relay only. A
        /// test-world build (RelayConfig.TestWorld): its world's relay and no other, whatever live writes are.
        public bool MayOpen(string url)
        {
            bool world = RelayConfig.TestWorld;   // (a variable: the code is there in every build)
            return world ? TestWorldUrl.Has && string.Equals(url, TestWorldUrl.RelayUrl, StringComparison.Ordinal)
                : liveWrites || IsTestRelay(url);
        }

        /// Whether a relay URL is a test relay's: ws:// or wss:// on this machine (localhost, 127.0.0.1, [::1], with any
        /// port) or at a name that is never on the internet (RFC 6761: *.test, *.localhost, *.invalid), the host
        /// written exactly so (lower-case letters, digits, "." and "-" only: no user name, no "\" or "%" that a
        /// WebSocket stack could read as another host), the port digits. RELAY_URL and every other host are not. [The
        /// server lane's ServerConfig.IsTestServer for the relay's two schemes: Net.Protocol does not see the Server
        /// assembly.]
        public static bool IsTestRelay(string url)
        {
            string rest = url ?? "";
            if (rest.StartsWith("ws://", StringComparison.Ordinal))
                rest = rest.Substring(5);
            else if (rest.StartsWith("wss://", StringComparison.Ordinal))
                rest = rest.Substring(6);
            else
                return false;
            int end = 0;
            while (end < rest.Length && rest[end] != '/' && rest[end] != '?' && rest[end] != '#')
                end++;
            string host = rest.Substring(0, end);
            string port = "";
            if (host.StartsWith("[::1]", StringComparison.Ordinal))
            {
                port = host.Substring(5);
                host = "[::1]";
            }
            else
            {
                int colon = host.IndexOf(':');
                if (colon >= 0)
                {
                    port = host.Substring(colon);
                    host = host.Substring(0, colon);
                }
                if (!IsHostName(host))
                    return false;
            }
            if (port.Length > 0 && !IsPort(port))
                return false;
            return host == "localhost" || host == "127.0.0.1" || host == "[::1]"
                || (host.Length > 5 && host.EndsWith(".test", StringComparison.Ordinal))
                || (host.Length > 10 && host.EndsWith(".localhost", StringComparison.Ordinal))
                || (host.Length > 8 && host.EndsWith(".invalid", StringComparison.Ordinal));
        }

        /// A host name of lower-case letters, digits, "." and "-" only.
        static bool IsHostName(string s)
        {
            if (s.Length == 0)
                return false;
            foreach (char c in s)
            {
                if (!((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '.' || c == '-'))
                    return false;
            }
            return true;
        }

        /// ":" and 1 to 5 digits.
        static bool IsPort(string s)
        {
            if (s.Length < 2 || s.Length > 6 || s[0] != ':')
                return false;
            for (int i = 1; i < s.Length; i++)
            {
                if (s[i] < '0' || s[i] > '9')
                    return false;
            }
            return true;
        }

        public IWebSocketPeer NewWebSocket() => new GatedWebSocket(this, inner.NewWebSocket());

        public IUdpPeer NewUdp() => inner.NewUdp();

        /// Whether connect_to_url(url) is refused here (and the log told, the first time).
        bool Refuses(string url)
        {
            if (MayOpen(url))
                return false;
            if (!said)
            {
                said = true;
                bool world = RelayConfig.TestWorld;
                log?.Print(world ? "[LoneWolf] relay: " + BuildInfo.TestWorldBanner + ": only this build's own test world is opened, so online play stays off"
                    : "[LoneWolf] relay: live writes off in this build: no login to the live relay (" + Cloud.RELAY_URL
                      + "), so online play stays off; only a test relay is opened (LW_MQTT_URL, which an APK never reads)");
            }
            return true;
        }

        /// The socket under the gate, as it is, but connect_to_url: never called for a URL the gate refuses (the
        /// socket then stays as Godot's is before any connect_to_url: closed, nothing sent or read).
        sealed class GatedWebSocket : IWebSocketPeer
        {
            readonly LiveRelayGate gate;
            readonly IWebSocketPeer ws;

            internal GatedWebSocket(LiveRelayGate gate, IWebSocketPeer ws)
            {
                this.gate = gate;
                this.ws = ws;
            }

            public string[] SupportedProtocols { get => ws.SupportedProtocols; set => ws.SupportedProtocols = value; }
            public string[] HandshakeHeaders { get => ws.HandshakeHeaders; set => ws.HandshakeHeaders = value; }
            public double HeartbeatInterval { get => ws.HeartbeatInterval; set => ws.HeartbeatInterval = value; }
            public int InboundBufferSize { get => ws.InboundBufferSize; set => ws.InboundBufferSize = value; }
            public int OutboundBufferSize { get => ws.OutboundBufferSize; set => ws.OutboundBufferSize = value; }
            public int MaxQueuedPackets { get => ws.MaxQueuedPackets; set => ws.MaxQueuedPackets = value; }
            public int ConnectToUrl(string url) => gate.Refuses(url) ? ERR_UNAUTHORIZED : ws.ConnectToUrl(url);
            public void Poll() => ws.Poll();
            public WsState GetReadyState() => ws.GetReadyState();
            public int GetAvailablePacketCount() => ws.GetAvailablePacketCount();
            public byte[] GetPacket() => ws.GetPacket();
            public int Send(byte[] data) => ws.Send(data);
            public int GetCurrentOutboundBufferedAmount() => ws.GetCurrentOutboundBufferedAmount();
            public void Close(int code = 1000, string reason = "") => ws.Close(code, reason);
            public int GetCloseCode() => ws.GetCloseCode();
            public string GetCloseReason() => ws.GetCloseReason();
            public string GetSelectedProtocol() => ws.GetSelectedProtocol();
            public int GetHandshakeStatus() => ws.GetHandshakeStatus();
        }
    }

    /// [C#: the port's own (the owner's rule: local tests never touch the live servers).] Which relay a run talks to
    /// (Cloud.RelayUrl, cloud.gd relay_url): a player build (an APK: Godot's "template" feature, an exported game)
    /// talks to Cloud.RELAY_URL and never reads LW_MQTT_URL; any other run (the Unity Editor, its tests and uwrun's
    /// shots; dotnet) talks to LW_MQTT_URL's relay, and without one to DeadUrl, never to the live relay by accident.
    /// Beside Cloud, which declares cloud.gd's names only (CloudFieldsTests), as the Server assembly's ServerConfig
    /// (DeadUrl, PlayerBuild, BaseUrlFrom) is beside ServerApi.
    public static class RelayConfig
    {
        /// The relay of a run that is not a player build when LW_MQTT_URL names none: the discard port of this machine,
        /// where nothing listens, so the link cannot open (offline, as with no internet) and nothing leaves the machine
        /// by accident; tools/qa/run_checks.sh gives the Godot checks the same address.
        public const string DeadUrl = "ws://127.0.0.1:9";

        /// THE TEST-WORLD BUILD (the Server assembly's TestWorldBuild says what it is): its relay is the private test
        /// world's that its build names (WolfArena.Core.TestWorldUrl) and no other. The same switch as
        /// ServerConfig.TestWorld, which this assembly does not see: both true ONLY under BuildInfo.TestWorldDefine
        /// (WA_TEST_WORLD), which the release mode sets for the one build Tools/build_apk.sh --test-world asks for;
        /// Tools/check_project.py refuses the define anywhere else.
#if WA_TEST_WORLD
        public const bool TestWorld = true;
#else
        public const bool TestWorld = false;
#endif

        /// Whether this run is a player build. The defines say which, as Cloud.RelayUrl reads the environment
        /// (UNITY_EDITOR; dotnet has no UNITY_5_3_OR_NEWER): this assembly is engine-free, so not UnityEngine's
        /// Application.isEditor, which agrees with them in every Unity run.
        public static bool PlayerBuild
        {
            get
            {
#if UNITY_EDITOR || !UNITY_5_3_OR_NEWER
                return false;
#else
                return true;
#endif
            }
        }

        /// relay_url() for the environment's value `env` ("" none) in a player build or not: a player build talks to
        /// Cloud.RELAY_URL whatever `env` is (it never reads the environment); any other run to `env`, and without one
        /// to DeadUrl. Cloud.RelayUrl() passes LW_MQTT_URL and PlayerBuild. A test-world build (TestWorld): its world's
        /// relay whatever both say, and without a world DeadUrl.
        public static string RelayUrlFrom(string env, bool playerBuild)
        {
            bool world = TestWorld;
            if (world)
                return TestWorldUrl.Has ? TestWorldUrl.RelayUrl : DeadUrl;
            if (playerBuild)
                return Cloud.RELAY_URL;
            return string.IsNullOrEmpty(env) ? DeadUrl : env;
        }
    }

    /// THE SIGN-IN MADE AHEAD (the port's own: Tools/ported_from/gap_relay_door.txt). Every try to open the relay's link
    /// brings a sign-in (relay_password's text), and a signature is the slowest thing a link asks of a phone: it takes longer
    /// than a frame. So a worker makes it in the last LEAD_S of the wait before the try (Begin: _process), and a match goes on
    /// without a stutter while the relay cannot be reached; the try takes it (Take: _connect). A try that had no wait, or finds
    /// none here, signs itself in its frame, as cloud.gd's phone does once a link is open. Beside Cloud, which declares
    /// cloud.gd's names only (CloudFieldsTests). Main thread only; the worker is handed the key and the time, and gives a text.
    internal sealed class SignInAhead
    {
        /// How long before a try its sign-in is begun (s). (A shorter wait: at once.)
        public const double LEAD_S = 1.0;
        /// How much older than its try one may be (ms): past it (the app slept meanwhile) the try signs anew.
        public const long FRESH_MS = 5000;

        Task<string> made;              // the worker's; null: none is being made
        string account = "";            // whose it is (my_id)
        long at;                        // its time (ms, on the server's clock)

        /// Whether the next try's is there (the tests wait for it).
        public bool Ready => made != null && made.IsCompleted;

        /// Whether the one being made is for a try of `id` at `ts`: this account's, and of the last seconds. (Both times on the
        /// wall clock with the server's offset, as the relay reads them: the tick clock stands still while a phone sleeps.)
        bool IsFor(string id, long ts) => made != null && account == id && ts >= at && ts - at <= FRESH_MS;

        /// Every frame of a wait's last LEAD_S (nothing more to do once a worker is at it): account `id`'s sign-in for `ts` (now,
        /// on the server's clock) is begun.
        public void Begin(string id, CryptoKey key, long ts)
        {
            if (IsFor(id, ts))
                return;
            account = id;
            at = ts;
            made = OnAWorker(ts, key);
        }

        static Task<string> OnAWorker(long ts, CryptoKey key) => Task.Run(() => Cloud.RelayPassword(ts, key));

        /// The sign-in for the try of `id` that begins now (ts, on the server's clock), given once. null: the try signs itself
        /// (none was begun, the worker is still at it, it is another account's or an old one, or it came out empty: a key store
        /// that did not sign there).
        public string Take(string id, long ts)
        {
            string text = IsFor(id, ts) && made.Status == TaskStatus.RanToCompletion ? made.Result : "";
            made = null;
            return text != "" && !text.EndsWith(".", StringComparison.Ordinal) ? text : null;
        }
    }
}
