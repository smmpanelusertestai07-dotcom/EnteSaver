// CONTRACT: Assets/WolfArena/Scripts/Net.Protocol/Cloud/Cloud.cs
// Owner: the relay lane (Cloud.cs); the social lane adds its own partial files. Assembly WolfArena.Net.Protocol
// (engine-free; references Core, Core.Crypto, Core.Rules, Save; NEVER Server: DeviceRestore is IRestoreLink).
// scripts/cloud.gd one to one as ONE partial class split by cloud.gd's own section headers ("# ----- <name>").
// Line numbers are those of cloud.gd at the Godot pin 19eeff1 (PLAN 0.1); when the pin moves, the SECTION
// HEADERS decide, not the numbers.
//   relay lane:  Cloud.cs = EVERY const, var, static var and signal of the WHOLE of cloud.gd, declared HERE
//                ONLY (lines 1-540 plus the 43 declared later: PK_LEN, PK_PATTERN, _pk_rx, key_texts_strict,
//                CAREER_KEYS, GVK_*, GROUP_JOIN_S, CODE_* and the code_* / _code_* vars, MM_* and _mm, MK_*,
//                BYE_WAIT_MS, HOLD_KINDS, HOLD_MAX);
//                Cloud.Identity.cs = these functions BY NAME wherever they sit: prepare_identity and the key file
//                (540-660), _sign, sign_text, public_key_pem, has_identity, key_text_ok, verify_signed
//                (2900-2960), unix_ms, in_match_now (1726-1733), progress_back;
//                Cloud.Connection.cs (540-1158 without the identity), Cloud.Mqtt.cs (1158-1623),
//                Cloud.SessionFile.cs (2546-2801), Cloud.RoomCrypto.cs (4072-4420), Cloud.Direct.cs (4420-5193),
//                Cloud.GroupVoice.cs (5193-5399)
//   social lane: Cloud.Lobby.cs (1623-2019 without unix_ms and in_match_now), Cloud.Teams.cs (2019-2151),
//                Cloud.QuickMatch.cs (2151-2546), Cloud.Friends.cs (2801-2880), Cloud.Cards.cs (2880-3217
//                without the identity block 2900-2960), Cloud.Chat.cs (3217-3314), Cloud.Rooms.cs (3314-4072),
//                Cloud.Groups.cs (5399-5684), Cloud.GroupCode.cs (5684-6052), Cloud.Seek.cs (6052-6934),
//                Cloud.Multi.cs (6934-7479). Social declares NO field: it asks relay (through the integrator).
// Same naming rule as ServerApi.
//
// THIS FILE (relay STEP 2a, ported from cloud.gd at the pin 19eeff1): every signal, const, var and static var of
// cloud.gd in cloud.gd's order (the 43 declared after line 540 each under a line that names its section and the
// partial file with that section's functions; a section's own essay goes with its functions). What Godot gives
// for each is Goldens/Relay/cloud_fields.txt (make_cloud_fields.gd), and CloudFieldsTests holds this file to it:
// every name, type, access and first value, and nothing cloud.gd does not declare. A partial file never declares
// one (CS0102 at the merge): a new one comes here, from the relay lane, with a note to the social lane.
// THE NAMES (PLAN 2.9): const NAME -> the same NAME (a C# const; a const Array or Dictionary a static readonly
// IReadOnlyList / IReadOnlyDictionary: Godot's are read-only too); signal x_y(args) -> public event Action<...>
// XY; var x_y -> public XY (a field: other scripts set some, as in Godot); var _x_y -> internal XY (the tests'
// through InternalsVisibleTo; the Godot name in the comment); static var -> static. Types: int -> long, float ->
// double, String -> string, bool, Dictionary -> GDict, Array -> List<object>, Array[PackedByteArray] ->
// List<byte[]>, PackedByteArray -> byte[], PackedFloat32Array -> float[], Vector3 -> GVec3, WebSocketPeer ->
// IWebSocketPeer, CryptoKey, RegEx -> Regex. Where the rule does not fit (each one also in CloudFieldsTests):
//   _code_topic -> codeTopic, _pairs -> pairs    the rule's name is a function's: code_topic(), pairs()
//   in_session -> the field InSession            ICloudLink.InSession() returns it (an explicit implementation)
//   my_id, room_tid, join_state, session_multi, group -> ICloudLink's properties, with public setters (other
//                                                scripts and the tests set them, as in Godot)
//   restore -> Restore                           the IRestoreLink App gives (RegisterNet; null until then)
//   friend_requests -> FriendRequests            a getter over the profile (Game.profile.friend_in), as in Godot
//   _crypto (Crypto.new()) -> none               GCrypto's functions are static
//   _keygen -> Keygen (Task), _keygen_out -> KeygenOut (ConcurrentQueue<CryptoKey>): the key is made on a worker
//                                                thread and taken on the main thread (Cloud.Identity's TickIdentity)
//   _rx -> Rx (List<byte>)                       a PackedByteArray that grows as frames come
//   _peer_pings -> PeerPings (Dictionary<long, long>)   int keys: a GDict's keys are strings
//   direct (NetDirect) -> Direct (object)        not ported (OWNER CHANGE 5 Dec 22:40); always null
//   GROUP_MAX = 4                                NetGroup.MAX (the social lane's NetGroup): the golden holds it
// Two names are one function's twice: open_room() and _open_room() both mirror to OpenRoom (the social lane's
// Cloud.Rooms.cs names one of them otherwise).
// THE PORT'S OWN FIELDS (no cloud.gd var; CloudFieldsTests lists each with its reason): KeyUnreadable (the
// carry-over rules of the key file, Cloud.Identity), deferred (call_deferred's queue: CallDeferred, RunDeferred),
// randf (Godot's global randf(): the connection's jitter, Cloud.Connection) and publishTap (what _on_publish is
// handed, for the tests: Cloud.Mqtt).
// THE CALLS BELOW THE FIELDS: CallDeferred / RunDeferred (Godot's call_deferred: Process runs the queue at the
// start of the next frame), then THE CALLS NOT PORTED YET: what the ported functions call before the step that
// ports it, each a stub that does nothing (or gives the empty value) under the name of that step, whose commit
// deletes its line (the social lane's sections, with the C# signatures of its FIELDLIST, PART 3; what the group
// voice reads of the groups keeps Godot's own one-line bodies there, and social's _bucket throws until ulane/social
// is merged), the contract's JoiningCode and RoomStartedCode, which throw until the social lane's Cloud.Rooms.cs
// ports joining_code / room_started_code, and NetGroup.roster_from (the social lane's NetGroup, for the session file's
// multi_from_file), which throws until that is merged here. The identity's calls (PrepareIdentity, HasIdentity, PublicKeyPem,
// SignText, InMatchNow, ProgressBack): relay STEP 2b, Cloud.Identity.cs; Process, StartLobby, StopLobby and the
// rest of the connection: relay STEP 2c, Cloud.Connection.cs; Flush, Parse, Subscribe, Publish and the rest of the
// MQTT layer: relay STEP 2d, Cloud.Mqtt.cs.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using WolfArena.Core;
using WolfArena.Core.Crypto;
using WolfArena.Save;

[assembly: InternalsVisibleTo("WolfArena.Net.Protocol.Tests")]
[assembly: InternalsVisibleTo("WolfArena.Net.Tests")]          // (relay STEP 2e: NetHostTests, RelayEndToEndTests)

namespace WolfArena.Net.Protocol
{
    /// Internet play through the game's own relay (RELAY_URL: MQTT 3.1.1 over a TLS WebSocket, run on
    /// Cloudflare next to the game's server). The relay only passes messages on (and keeps the few
    /// retained ones named below), and everything in a match is end-to-end encrypted on the phones, so
    /// it sees scrambled bytes. It is the game's only transport: LONE WOLF (online 1 vs 1) plays through
    /// it, the arena reaches it as Game.session. How a phone logs in, keeps its link and stays cheap to
    /// run: "THE RELAY" below.
    ///
    /// Lobby (topic ROOT/lobby): from the first time the game's lobby opens (presence then stays on,
    /// through matches too) every phone announces {id, name, outfit, RSA-2048 public key} when it comes
    /// online, when what it says changes, soon after it first hears a player new to it or one that says
    /// it lists nobody ("nw": back after its app was killed) (so a phone that just came online sees the
    /// others within a second or so) and every PRESENCE_S while anyone else is in the lobby to hear it;
    /// its signed "bye" (stop_lobby, the app going to the background, QUIT) takes it off the others'
    /// lists at once, and a phone gone without one leaves them PEER_TIMEOUT_MS after its
    /// last word. Each phone lists the others; the id is a hash of the key, so nobody can
    /// announce someone else's id with their own key. DUEL 1 VS 1 sends that phone (topic ROOT/u/<id>)
    /// a fresh room name, AES-256 key and HMAC key encrypted with its public key, signed with the
    /// sender's key (invite_text); the answers carry an HMAC only the holders of those keys can make. In the room (ROOT/r/<room>) every message is
    /// AES-256-CBC with a random IV plus an HMAC-SHA256 over it, and carries the sender's id and a
    /// counter (replays are dropped). The inviter hosts. State goes out 20 times a second (a state
    /// that did not change only twice, then every STATE_IDLE_MS) with the sender's clock, so the other
    /// phone can draw the fighter a little in the past, smoothly (RemoteFighter); a "bye" ends the
    /// match ("left"). A bad network or a backgrounded app does not: an opponent silent AWAY_AFTER_MS is
    /// AWAY (peer_away_changed: its fighter stands frozen on the other phones, which decide its HP) and
    /// only silent past AWAY_GRACE_MS has it LEFT; a dropped or dead relay link reconnects and
    /// subscribes the room again with the session, its keys and its counters kept, and this phone away
    /// (background, screen off, no link) a little less than that grace ends its match as "connection
    /// lost" (it is the one that dropped out). Back in time, it waits for the other phone's word on its
    /// fighter (rejoining: the arena's "back" / "sync") before it sends its own states again.
    /// While a phone loads the match it sends a keep-alive, so a slow load is not taken for leaving.
    /// The state can take a faster way: with DIRECT CONNECTION on for both players, the two phones open
    /// a direct UDP path (NetDirect: candidates swapped in the room, hole punching, packets sealed with
    /// keys derived from the room's) and the state goes over it while it works both ways (direct_up),
    /// through the relay again after NetDirect.TIMEOUT_MS of silence; everything else stays here. An
    /// all-human DUO / SQUAD does the same with one path per other player (_pairs: hello and candidates
    /// addressed to that one player in the match room), so with DIRECT CONNECTION on this phone's
    /// addresses go, end-to-end encrypted inside the match room, to each other player of that match
    /// who has it on too. Voice frames take the direct paths too when every phone they are for has one up.
    /// Every player on the relay can publish on the shared topics, so invites are rate limited and the
    /// list is capped. The lobby shows names, outfits and public keys only; what the relay keeps for a
    /// while is the retained messages below (cards, waiting friend requests and answers, a friend's last
    /// chat lines, public room cards); the rest of a match stays on the phones (a live 1 vs 1's sealed
    /// session file, so a closed app can rejoin it: see "the session file" below).
    /// Each player decides who reaches them (the ONLINE settings): DUEL CHALLENGES FROM everyone,
    /// friends only or nobody (challenge_allowed: the others are declined at once, unseen) and FRIEND
    /// REQUESTS on or off (requests_allowed: off, they are ignored).
    ///
    /// Player cards (topic ROOT/p/<id>, kept by the relay as a RETAINED message): every phone that
    /// has gone online leaves {id, name, outfit, public key, last-seen time} signed with its own key
    /// (once a run when it first connects, again when it changes and every CARD_REFRESH_S online),
    /// so the ONLINE tab can list every player who ever played, online or not, and a friend request
    /// can reach a player who is offline: it waits as a retained, signed message on ROOT/fr/<to>/<from>
    /// (the answer on ROOT/fa/<to>/<from>) until that phone comes online, which then clears it.
    /// Card v2 ("v": 2) adds what another player's card popup shows (LobbyProfile.open_player): the
    /// profile picture, the name card's banner, the level and the signature line, all signed together
    /// with the name, outfit and time (card2_text, "sig2"); its "sig" still signs the v1 text, so
    /// builds from before v2 keep listing the player. Cards from those builds (no "v") are still
    /// accepted, with the v2 fields at their defaults. Card v3 ("v": 3) adds the career summary
    /// (career_summary: matches, wins, kills, K/D and headshot rate as whole numbers) while the setting
    /// SHOW MY CAREER is on, {} while it is off, and "sig3" over every field including it (card3_text);
    /// its sig2 and sig still sign the v2 and v1 texts, so older builds keep listing the player. Nothing
    /// else of the profile is published: my_card() is the whole list (the card's JSON adds only the id,
    /// the public key, the time and the signatures). A change to any of it publishes the card again
    /// (CARD_CHANGE_S later, so a run of taps in NAME CARD makes one card).
    public sealed partial class Cloud : ICloudLink
    {
        // ---------------------------------------------------------------- the signals (cloud.gd 68-104)

        // CS0067 (an event never raised) until the partial file of each signal's section raises it.
#pragma warning disable CS0067
        public event Action PeersChanged;   // peers_changed
        public event Action<string> Invited;   // invited(peer_name: String)
        public event Action InviteCancelled;   // invite_cancelled
        public event Action<string> InviteFailed;   // invite_failed(peer_name: String): a challenge this phone accepted never got going
        public event Action<bool, string> InviteAnswered;   // invite_answered(accepted: bool, peer_name: String)
        public event Action<bool> SessionStarted;   // session_started(host: bool)
        public event Action<string> SessionEnded;   // session_ended(reason: String)
        public event Action<string, List<object>> EventReceived;   // event_received(kind: String, data: Array)
        public event Action<float[]> StateReceived;   // state_received(state: PackedFloat32Array)
        public event Action FriendsChanged;   // friends_changed: a friend request came in or was answered
        public event Action RoomChanged;   // room_changed: the hosted custom room got a player / a join attempt ended
        public event Action RoomsChanged;   // rooms_changed: the LIVE list of public rooms changed (a card came, changed or went: NetRooms)
        public event Action DirectoryChanged;   // directory_changed: a player card came in (the ALL PLAYERS list)
        public event Action<string> ChatReceived;   // chat_received(text: String): the opponent's chat line in a match (cleaned, NetChat.MATCH_MAX)
        /// Any match chat line with its sender: team_only for a TEAM line ("tc", sealed under the sender's
        /// GROUP key: only its teammates read it), else ALL ("chat"). chat_received still comes for both.
        public event Action<string, string, bool> ChatFrom;   // chat_from(text: String, from_id: String, team_only: bool)
        /// The match's quick-chat bubble (HudNet): a sticker ("stk", NetChat.STICKERS id) and a teammate's map
        /// marker ("tm", sealed for the own team like "tc"; markers holds it MARKER_MS).
        public event Action<long, string> StickerFrom;   // sticker_from(id: int, from_id: String)
        public event Action<string, GVec3> MarkerFrom;   // marker_from(from_id: String, pos: Vector3)
        public event Action<byte[]> VoiceReceived;   // voice_received(frame: PackedByteArray): the opponent's audio (a NetVoice frame; 1 vs 1 only, as before)
        /// Any player's voice frame (NetVoice plays it): the sender and whether it is a teammate (voice_mate).
        public event Action<byte[], string, bool> VoiceFrom;   // voice_from(frame: PackedByteArray, from_id: String, mate: bool)
        public event Action<string> FriendChatChanged;   // friend_chat_changed(id: String): a friend's chat message came in (NetChat)
        public event Action GroupChatChanged;   // group_chat_changed: a TEAM / ROOM chat message came in or went out (NetChat.group_*)
        public event Action<string, List<object>> SeekerSeen;   // seeker_seen(id: String, saw: Array): QUICK MATCH: another searching player's "seek" (NetMatch)
        /// GROUPS and all-human team matches (design/GROUPS.txt section 3; the lobby uses only these):
        public event Action GroupChanged;   // group_changed: members, leader, sides, status or search progress changed
        public event Action<string> GroupInvited;   // group_invited(from_name: String): a group invite waits: group_invite_from()
        /// GROUP CODE with JOIN BY CODE off: a player asks the leader to let them in (code_asks; the leader's
        /// answer_code_ask ACCEPT runs the normal join, DECLINE or CODE_ASK_WAIT_MS of silence says no).
        public event Action<string, string> CodeAsked;   // code_asked(from_id: String, from_name: String)
        public event Action<string> MemberLeft;   // member_left(id: String): an all-human match: that member left (its slot is LEFT)
        public event Action<string, List<object>, string> EventFrom;   // event_from(kind: String, data: Array, from_id: String): an all-human match's event, with its sender
        public event Action<float[], string> StateFrom;   // state_from(state: PackedFloat32Array, from_id: String): an all-human match's state, with its sender
        public event Action<string, bool> PeerAwayChanged;   // peer_away_changed(id: String, away: bool): a match player fell silent (AWAY_AFTER_MS) / was heard again
#pragma warning restore CS0067

        // ---------------------------------------------------------------- the consts and vars (cloud.gd 106-540, in its order)

        public const string ROOT = "lonewolfarena/v1";
        public const string TOPIC_HEAD = ROOT + "/";   // every topic and filter starts so (ok_topic)
        /// The relay's longest topic or filter (server/relay/src/mqtt.js TOPIC_MAX).
        public const long TOPIC_MAX = 200;
        /// QUICK MATCH (NetMatch): searching players say so here every SEEK_S, never retained.
        public const string SEEK_TOPIC = ROOT + "/mm/seek";
        /// THE RELAY: the game's own (server/relay), on port 443 like any web page, so a network that lets
        /// only the web out still plays. A build that is not a release takes LW_MQTT_URL instead (checks).
        public const string RELAY_URL = "wss://wa-relay.wolfarena.workers.dev/mqtt";
        public const string RELAY_PATH = "/mqtt";   // what the login's signature names (relay_text)
        public const long CONNECT_FLAGS = 0xC2;   // CONNECT: a user name, a password, a clean session
        /// The server's hello makes the account the relay checks: the first login of a run waits this long
        /// at most for that hello's answer (the server may be slow or down: an older account gets in anyway).
        public const long HELLO_WAIT_MS = 6000;
        /// The wait before connecting again after a failed or dropped link (retry_delay): RETRY_MIN_S at
        /// first, twice as long each further failure up to RETRY_MAX_S (RETRY_MATCH_S in a match: its other
        /// phones wait for this one), each with +-RETRY_JITTER of chance, so phones dropped together (the
        /// relay restarting) do not all come back in the same second. A link that lasted STABLE_MS starts
        /// the count over; one that broke sooner keeps it growing (no tight loop of short links).
        public const double RETRY_MIN_S = 1.0;
        public const double RETRY_MAX_S = 30.0;
        public const double RETRY_MATCH_S = 4.0;
        public const double RETRY_JITTER = 0.3;
        public const long STABLE_MS = 30000;
        public const double CONNACK_WAIT_S = 10.0;   // a connection the relay has not answered by then is closed and tried again
        /// The relay said no (CONNACK 5) to an account the server knows: asked again this long later at the
        /// soonest (a closed account: the server's next answer says so, Server.closed, and the asking stops).
        public const double REFUSED_RETRY_S = 300.0;
        /// The WebSocket's own pings (not MQTT packets): the relay's host answers them without waking the
        /// relay and does not bill them. They keep the link open through phone networks and find a dead
        /// one: no answer by the next ping and the WebSocket closes (then a new connection).
        public const double HEARTBEAT_S = 20.0;
        /// A message of this phone's that the relay sends back to it (its lobby announce) or a PINGREQ not
        /// answered this long: the link is dead (the network changed, the relay is gone): a new connection.
        public const long ECHO_WAIT_MS = 10000;
        /// While the lobby's ping chip is on screen (want_rtt) the relay's round trip is measured again this
        /// often (a PINGREQ when nothing else measured it).
        public const long RTT_FRESH_MS = 60000;
        /// Outgoing packets, paced under the relay's RATE_PER_S (120 a calendar second, or it cuts the link):
        /// SEND_RATE a second with a burst of SEND_BURST; what is over waits (in order) for the next frames.
        /// A frame's packets go out as one WebSocket message (the relay's host bills messages, not packets).
        public const double SEND_RATE = 80.0;
        public const double SEND_BURST = 30.0;
        public const long SEND_QUEUE_MAX = 2000;   // packets waiting at most (DELETE MY DATA's are the most)
        public const long FLUSH_MAX = 65536;   // bytes in one WebSocket message at most
        /// A link that holds what this phone sends for a while and then hands it all over at once (a phone
        /// network that stalls) would put more than RATE_PER_S packets in one of the relay's seconds and be
        /// cut just as it recovers: the pace counts packets when they leave, the relay when they arrive (and
        /// the WebSocket's outbound buffer does not show the stall: the system's send buffer takes them). So
        /// a PINGREQ rides with what goes out, at most every PROBE_MS while none waits for its answer; one
        /// not answered in STALL_MS (the relay answers at once) is a stalled link (relay_stalled). Until the
        /// answer comes, states, the host's bots ("tk") and voice frames for the relay are dropped (the next
        /// state replaces them; a frame that late is no use), and the answer counts what the relay has just
        /// got at once against the pace (_on_pingresp): the backlog and what follows it stay under
        /// SEND_BURST + SEND_RATE in the relay's second.
        public const long PROBE_MS = 250;
        public const long STALL_MS = 1000;
        /// The relay's own limits (server/relay/src; the checks' relay, tests/mqtt_mock.gd, holds the game to
        /// them): subscriptions at once, a message's payload (no message of the game comes near it: a card
        /// is at most MAX_MESSAGE, the largest message about 2.2 KB).
        public const long MAX_SUBS = 40;
        public const long MAX_PAYLOAD = 16 * 1024;
        /// The lobby: this phone's announce goes out again every PRESENCE_S while anyone else is in the lobby
        /// (a player new to this phone gets one within ANNOUNCE_REPLY_S: _take_hello, and so does a listed
        /// one whose announce says it lists nobody, "nw": back after the app was killed, at most once every
        /// NW_REPLY_S each), and a player whose last word is PEER_TIMEOUT_MS old has left it (two announces
        /// lost, and some). The replies share one budget (REPLY_RATE a second, REPLY_BURST at once); one it
        /// cannot pay now goes as soon as it can (_reply_owed), never left to the next PRESENCE_S.
        public const double PRESENCE_S = 60.0;
        public const double ANNOUNCE_REPLY_S = 0.6;
        public const long PEER_TIMEOUT_MS = 150000;
        public const double NW_REPLY_S = 60.0;
        public const double REPLY_RATE = 0.5;
        public const double REPLY_BURST = 2.0;
        public const long INVITE_TIMEOUT_MS = 25000;
        public const long SILENCE_MS = 8000;
        /// A phone that was away, or heard nothing at all from the relay, this long in a match has dropped
        /// out of it: it says so to itself a little before the other phone's SILENCE_MS runs out, so the
        /// two never both take the other for the one who left.
        public const long AWAY_MS = SILENCE_MS - 1500;
        /// In a match over the relay: a player silent AWAY_AFTER_MS is AWAY (its fighter frozen, the host
        /// deciding its HP) and has LEFT only after AWAY_GRACE_MS; this phone away (paused, no link) for
        /// SELF_GRACE_MS has dropped out, a little before the other phone's grace runs out.
        public const long AWAY_AFTER_MS = 3000;
        public const long AWAY_GRACE_MS = 90000;
        public const long SELF_GRACE_MS = AWAY_GRACE_MS - 1500;
        /// What a phone says while its match loads (keep-alive, the direct link's offer): heard from an
        /// AWAY phone, these do not bring its fighter back (its arena is not up to report it yet).
        public static readonly IReadOnlyList<string> LOAD_KINDS = new[] { "ka", "dh", "dc" };
        public const long AWAY_RECONNECT_MS = 60000;   // the app away (paused, a frozen frame) this long: its link is made new
        public const long LOAD_KEEP_MS = 30000;   // a new session's keep-alives while its arena loads stop after this
        /// A match loading (the scene change, the loading overlay) and the first seconds after its arena
        /// listens freeze the game while shaders compile (8 s on a phone's first load): a frame gap then is
        /// the load, not this phone away (only an app pause still counts), and the other phone, whose
        /// keep-alives said it was loading, is waited for this much longer than SILENCE_MS.
        public const long LOAD_STALL_MS = 6000;
        public const double PEER_PING_S = 2.0;   // encrypted room ping in a match: the round trip to the other phone (peer_rtt)
        public const long VOICE_HOLD_MS = 60;   // a voice frame for the relay waits at most this long for this phone's next state (_hold_voice)
        public const long STATE_IDLE_MS = 250;   // a state that did not change goes out this often (it is sent twice, then skipped)
        public const long MAX_MESSAGE = 4096;
        /// An MQTT packet longer than this (no message of the game comes near: MAX_MESSAGE and a topic) is
        /// dropped as its bytes come, never kept whole: any player can publish on the shared topics, and a
        /// packet's length field can say up to 256 MB.
        public const long MAX_PACKET_IN = 16384;
        /// Players in the lobby list at once who are nobody to this phone yet. Friends, the group's members,
        /// players asked to be friends and recent opponents come on top of it (their own lists bound them):
        /// no crowd of strangers, real or made up, pushes them out (_peer_room).
        public const long MAX_PEERS = 40;
        /// A lobby announce is SIGNED by the key its id is the hash of (hello_text) and carries its time
        /// ("ts", unix ms). One whose time is further than this from this phone's clock is not taken (a
        /// recorded announce cannot be played again later than that), and for a listed player only a newer
        /// one than the last. Signatures are checked HELLO_PER_FRAME a frame, listed players and friends
        /// first, out of two short queues (HELLO_QUEUE_MAX each): a flood of made-up announces costs a
        /// bounded time and no memory, and lists nobody.
        public const long HELLO_WINDOW_MS = 600000;
        public const long HELLO_PER_FRAME = 3;
        public const long HELLO_QUEUE_MAX = 48;
        public const double INBOX_RATE = 4.0;   // inbox messages handled per second (each invite costs an RSA decrypt)
        /// The inbox's budgets per class and per known player (_inbox_take): the kinds with a class budget
        /// of their own (the bucket's key), and the rates (a second) and bursts. Friend requests have the
        /// larger burst: the relay hands every one waiting for this phone over at once on connecting (one
        /// left over waits there for the next connection).
        public static readonly IReadOnlyDictionary<string, string> INBOX_CLASS = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["inv"] = "in-ci", ["tinv"] = "in-ci", ["ginv"] = "in-ci", ["frq"] = "in-cf", ["fra"] = "in-cf",
        };
        public const double INBOX_CLASS_RATE = 2.0;
        public static readonly IReadOnlyDictionary<string, double> INBOX_CLASS_BURST = new Dictionary<string, double>(StringComparer.Ordinal)
        {
            ["in-ci"] = 6.0, ["in-cf"] = 12.0,
        };
        public const double INBOX_OWN_RATE = 2.0;
        public const double INBOX_OWN_BURST = 6.0;
        public const long JOIN_TIMEOUT_MS = 15000;   // a custom-room join attempt gives up after this
        public const long ANSWER_WAIT_MS = 1200;   // a room answer without a signature waits this long for a signed one (join_room)
        public static readonly IReadOnlyList<string> ROOM_SIGNED = new[] { "groster", "gkick", "gend", "gstart" };   // what only a room's host may say: it signs them (_group_send)
        public const long REJOIN_TIMEOUT_MS = 60000;   // back from a room's match: its host is waited for this long (room_resume)
        public const long HELD_GAP_MS = 20000;   // a join its host holds ("rwait": the room's match or results) gives up this long after its last one
        public const long AWAY_ASKERS = 16;   // the players a host away in its room's match tells when the room will not open again (rend)
        public const long AWAY_NEW = 4;   // ... of them not in the room at its START (the first ones whose key loads): the rest are not answered
        public const long MAX_QUEUED = 32;   // room events kept for the arena while it loads (queue)
        public static readonly IReadOnlyDictionary<string, object> ROOM_RULES = new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["rounds"] = 5L, ["ammo"] = false, ["walls"] = false, ["frags"] = false,
        };
        /// This phone's card is published again (its "last seen") this often while online, and at the first
        /// connection of a run; not at every connection (each one a write the relay stores).
        public const double CARD_REFRESH_S = 7200.0;
        public const long CARD_MAX_AGE_S = 60 * 86400;   // cards not refreshed for 60 days are not listed
        public const long REQUEST_MAX_AGE_S = 30 * 86400;   // waiting friend requests and answers older than this are dropped
        /// The relay's own retention, as the Privacy Notice gives it (Login.privacy_sections): its hourly
        /// alarm deletes every kept message (a card, a room card, a friend request, an answer, a chat line)
        /// once it is this many days old, a chat line sooner (the server's chat_keep_h, at most a week), and
        /// everything of an account the server closed (server/relay: KEEP_MAX, CHAT_KEEP_MAX; the login
        /// check reads KEEP_MAX from the relay's source and fails when it is not this). The ages above are
        /// the games' own limits, for whatever a relay keeps longer.
        public const long RELAY_KEEP_DAYS = 7;
        public const long MAX_DIRECTORY = 400;
        public const long CARDS_PER_FRAME = 6;   // signature checks per frame
        public const long CARD_LEVEL_MAX = 999;   // a card's level is shown as 1..999
        public const long CARD_FIELD_MAX = 64;   // longest avatar, banner or signature text a card may carry
        public const double CARD_CHANGE_S = 1.5;   // a changed card goes out this long after the change
        public double StateInterval = 0.05;   // seconds between state packets (20 a second)
        public long RelayRtt = -1;   // ms, round trip to the relay (an own announce's echo, a PINGREQ), -1 until measured on this connection
        public long PeerRtt = -1;   // ms, round trip to the other phone in a match (room ping), -1 until it answered
        public long LastStateSentMs = -1;   // the sender's clock on the state just received (-1: an older build sent none)
        public string MyId { get; set; } = "";   // hash of this phone's public key (set once the key exists) [C#: ICloudLink's]
        public GDict Peers = new GDict();   // id -> {"name", "bundle", "pk", "seen"}
        public bool InSession = false;   // [C#: ICloudLink.InSession() returns it]
        public bool IsHost = false;
        public GDict Opponent = new GDict();   // {"id", "name", "bundle"}
        public List<object> Queue = new List<object>();
        public string Status = "";   // "preparing", "connecting", "online", "offline"
        /// Why the relay said no to this phone (CONNACK 5), "" when it did not: "hello" (no account yet: the
        /// server's hello comes first), "full" (SERVER IS FULL), "closed" (the account is closed), "refused".
        public string RelayRefused = "";
        public GDict SessionRules = new GDict();   // the custom room's rules for this session ({} = a plain duel)
        /// Friend requests to answer and the ones this phone sent live in the (signed) profile, so they
        /// survive a restart: id -> {"name", "t"}.
        public GDict FriendRequests => (GDict)game.Profile["friend_in"];   // (friend_requests) Game.profile.friend_in
        /// id -> {"name", "bundle", "pk", "ts", "v", "avatar", "banner", "level", "signature"}: every player
        /// with a card (ALL PLAYERS); a v1 card has v 1, the emblem, the default banner, level 0 (unknown)
        /// and no signature.
        public GDict Directory = new GDict();
        public string RoomCode = "";   // custom room this phone hosts: 6 digits ("" = none)
        public string RoomPin = "";   // its password (digits)
        public bool RoomPublic = false;   // it is listed for every player online (its card: scripts/net_rooms.gd)
        /// The PAID CUSTOM challenge of the room this phone hosts: its id on the game's server ("" = a free
        /// room; ServerApi.create_challenge). Set by the lobby once the room is open, cleared with the room
        /// (close_room): a paid room that closes before its START is called off on the server (ServerApi.follow_paid).
        public string RoomTid { get; set; } = "";   // [C#: ICloudLink's]
        internal string ReservedCode = "";   // (_reserved_code) a room ID drawn ahead (reserve_room_code): open_room takes it in any build
        internal GDict RoomsWants = new GDict();   // (_rooms_wants) who wants the public room cards (the CUSTOM ROOM pages, SELECT MODE): start_rooms
        internal long RoomsSubMs = -100000;   // (_rooms_sub_ms) when the room cards were last asked for (what comes right after is the relay's kept copy)
        internal long RoomCardTs = 0;   // (_room_card_ts) this phone's last room card's time: each new card is at least a second later
        internal string RoomCardCode = "";   // (_room_card_code) the room ID of the card this phone has on the relay ("" = none): its closing card names it
        internal byte[] RoomCardBody = Array.Empty<byte>();   // (_room_card_body) ... and that card as it went out (said again when someone else clears it)
        internal GDict AnsSig = new GDict();   // (_ans_sig) joiner id -> [the answer's signed text, its signature]: the same answer is signed once
        public GDict RoomAgain = new GDict();   // the room this phone played a match from, to come back to: room_keep / room_resume
        internal bool HostReopens = false;   // (_host_reopens) the joined room's host opens it again after its match (its roster's "ra")
        internal GDict LeftRoom = new GDict();   // (_left_room) the room this phone was just put out of: {"j": its join, "ok", "ms"} (room_keep)
        public GDict RoomRules = new GDict();
        internal long GchatMs = 0;   // (_gchat_ms) when this phone last sent a TEAM / ROOM chat line
        public GDict JoinedRules = new GDict();   // the rules of the room this phone joined (its host's roster: RoomRules.text)
        public long JoinedPublic = -1;   // whether the room this phone joined is listed (its host's roster "pb": 1 / 0; -1 unknown)
        public GDict RoomGuest = new GDict();   // {"id", "name"}: who joined it with the right password
        public string JoinState { get; set; } = "";   // custom room this phone joins: "", "asking", "in", "wrong", "full", "none" [C#: ICloudLink's]
        public string RoomNotice = "";   // why this phone is out of the room it joined (KICK, closed, host gone): the lobby says it once
        internal GDict RoomKicked = new GDict();   // (_room_kicked) ids this host KICKed from its room: never let in again while it is open
        internal long FailN = 0;   // (_fail_n) failed or short links in a row (retry_delay)
        internal long UpMs = -1;   // (_up_ms) when the relay last took this phone (CONNACK 0; -1: not on this link)
        internal long WantMs = -1;   // (_want_ms) when this phone first wanted the relay while its server's hello had not answered
        internal long RefusedMs = 0;   // (_refused_ms) when the relay last said no (relay_refused)
        internal IWebSocketPeer Ws;   // (_ws)
        internal List<byte[]> OutQ = new List<byte[]>();   // (_out_q) packets waiting for the wire (_flush)
        internal double OutTokens = SEND_BURST;   // (_out_tokens)
        internal long OutMs = 0;   // (_out_ms) when the tokens were last counted
        internal bool FlushDue = false;   // (_flush_due) a _flush is called for (deferred: once a frame)
        internal bool ByeAfterFlush = false;   // (_bye_after_flush) the link closes once the queue is out (DELETE MY DATA)
        internal long WireN = 0;   // (_wire_n) packets put on the wire on this link
        internal long ProbeN = 0;   // (_probe_n) ... up to the PINGREQ waiting for its answer
        internal long HeardN = 0;   // (_heard_n) ... known to have reached the relay (up to the last PINGREQ answered)
        internal long ProbeMs = -100000;   // (_probe_ms) when the last PINGREQ rode with what went out (_flush)
        public long RelayStallDrops = 0;   // states, bots and voice frames dropped while the link stalled (tests)
        /// The subscriptions the relay holds for this link (filter -> true): MAX_SUBS at most.
        internal GDict Subs = new GDict();   // (_subs)
        internal long EchoTs = 0;   // (_echo_ts) the time ("ts") of this phone's own announce on its way back (0: none)
        internal long EchoMs = 0;   // (_echo_ms) ... when it went out: its echo times relay_rtt
        internal long RttMs = -100000;   // (_rtt_ms) when relay_rtt was last measured
        internal long RttWantMs = -100000;   // (_rtt_want_ms) when the ping chip last asked for it (want_rtt)
        internal long LobbyHeardMs = -1000000;   // (_lobby_heard_ms) when another phone's announce last came (presence then goes on)
        internal bool AnnounceDue = false;   // (_announce_due) an announce goes out when _announce_t runs out, whoever is there
        internal bool ReplyOwed = false;   // (_reply_owed) a player new here (or back with an empty list) waits for this phone's announce
        internal string AnnouncedWho = "";   // (_announced_who) the name and outfit the last announce said
        internal bool Connected = false;   // (_connected) CONNACK received
        internal bool SentConnect = false;   // (_sent_connect)
        internal List<byte> Rx = new List<byte>();   // (_rx) [C#: a PackedByteArray that grows as frames come]
        internal long RxSkip = 0;   // (_rx_skip) bytes of an oversized packet (MAX_PACKET_IN) still to drop as they come
        internal long Pid = 0;   // (_pid)
        internal double AnnounceT = 0.0;   // (_announce_t)
        internal double RetryT = 0.0;   // (_retry_t)
        internal double ConnectT = 0.0;   // (_connect_t)
        internal bool WantLobby = false;   // (_want_lobby)
        internal CryptoKey Key;   // (_key) this phone's RSA key (made once per run, off the main thread)
        internal string PkPem = "";   // (_pk_pem)
        internal Task Keygen;   // (_keygen) [C#: the worker's Task, null while none runs (Godot: its WorkerThreadPool task id, -1 none)]
        internal ConcurrentQueue<CryptoKey> KeygenOut = new ConcurrentQueue<CryptoKey>();   // (_keygen_out) [C#: the worker thread appends the key]
        internal CryptoKey Made;   // (_made) a first run's new key, used once the restore look-up is over (_settle_identity)
        /// This phone's copy of its progress on the game's server, for a reinstall (scripts/device_restore.gd).
        public IRestoreLink Restore { get; set; }   // [C#: Godot: DeviceRestore.new(); here the IRestoreLink App gives (RegisterNet): null until then]
        internal string Room = "";   // (_room)
        internal byte[] Aes = Array.Empty<byte>();   // (_aes)
        internal byte[] Mac = Array.Empty<byte>();   // (_mac)
        internal long Seq = 0;   // (_seq)
        internal long TheirSeq = -1;   // (_their_seq)
        internal double JoinT = 0.0;   // (_join_t)
        internal bool AnnouncedIm = false;   // (_announced_im) the "im" (in a match) flag of this phone's last lobby announce
        internal GDict Outgoing = new GDict();   // (_outgoing) {"id", "name", "bundle", "room", "aes", "mac", "t", "quick", "took": its "acc" came}
        internal GDict Incoming = new GDict();   // (_incoming) {"id", "name", "bundle", "room", "aes", "mac", "t"}
        internal long LastHeard = 0;   // (_last_heard)
        internal long LastLive = 0;   // (_last_live) the last message from the other phone that its arena is up (LOAD_KINDS aside)
        internal double InboxBudget = 8.0;   // (_inbox_budget)
        // (_crypto := Crypto.new(): no field; GCrypto's functions are static)
        internal GDict DirWants = new GDict();   // (_dir_wants) who wants the player cards (the ONLINE window, PROFILE): listened to while any does
        internal List<object> DirQueue = new List<object>();   // (_dir_queue) cards waiting for their signature check
        internal List<object> HiKnown = new List<object>();   // (_hi_known) lobby announces waiting for theirs: of listed players, friends, the group's members
        internal List<object> HiNew = new List<object>();   // (_hi_new) ... and of players new to this phone
        internal GDict HelloSigners = new GDict();   // (_hello_signers) friends whose announce came signed while this phone ran (id -> true)
        internal long HelloTs = 0;   // (_hello_ts) the time of this phone's last announce: each one is later (unix ms)
        internal double CardT = 0.0;   // (_card_t) seconds until this phone's card is published again
        internal string CardSig = "";   // (_card_sig) what the card last published shows (card_key)
        internal long CardTs = 0;   // (_card_ts) its time: each new card is at least a second later (others keep the newest)
        internal GDict Join = new GDict();   // (_join) {"code", "key", "t", "ask_t"}: the custom-room join in progress
        public string LastEndReason = "";   // why the last session ended: "left" or "connection lost"
        internal long LastRxMs = 0;   // (_last_rx_ms) when the relay last sent this phone anything (its own echoes too)
        internal long FrameMs = -1;   // (_frame_ms) when _process last ran (the tick clock; -1 before the first frame)
        internal double PausedUnix = 0.0;   // (_paused_unix) wall-clock time the app was paused (the tick clock stops in sleep)
        internal long AwayWallMs = 0;   // (_away_wall_ms) how long the last pause lasted by the wall clock, once resumed
        internal bool Absent = false;   // (_absent) in a match: this phone is away from it (paused, no link) since _absent_ms
        internal long AbsentMs = 0;   // (_absent_ms) (tick clock; it may be below 0 for an absence that began before the app did)
        internal bool Rejoin = false;   // (_rejoin) back from an absence: the arena waits for the other phone's "sync"
        internal GDict AwayIds = new GDict();   // (_away_ids) match players taken for AWAY now (id -> true)
        internal long BackMs = 0;   // (_back_ms) when this phone, absent, heard the match again (the "sync" is waited for a while)
        public const long REJOIN_WAIT_MS = 6000;   // back in a match, states wait this long at most for the other phone's "sync"
        internal long GraceOverride = 0;   // (_grace_override) LW_AWAY_GRACE_MS (checks only, never in a release build): grace_ms()
        /// Rejoining after the app was closed (see "the session file" below). A file of another version
        /// is deleted unread: version 1 (game 1.6.2) kept the file on the results screen, so it could hold
        /// a match that was already decided and recorded.
        public const long RESUME_V = 2;
        public const long SEQ_RESERVE = 2000;   // the counter the file keeps runs this far ahead of the one in use
        public const long RESUME_SAVE_MS = 3000;   // the file's "last in the match" time is this fresh at worst
        public bool Resumed = false;   // this session was entered again from the file after a restart
        public GDict ResumeNote = new GDict();   // the arena's note on the match: {"counted", "mine", "theirs", "mode"} (note_match)
        internal long SeqKept = 0;   // (_seq_kept) the counter the file holds: this phone's counter stays below it
        internal long ResumeSaveMs = -100000;   // (_resume_save_ms) when the file was last written (the tick clock)
        internal double InMatchUnix = 0.0;   // (_in_match_unix) the wall-clock time this phone was last in its match (present)
        internal bool ResumeEmit = false;   // (_resume_emit) a session entered from the file: session_started once the relay is up
        internal bool ResumeWait = false;   // (_resume_wait) ... and its arena waits for the other phone's "sync" however long it takes (the grace ends it)
        /// A session entered from the file that ended before its arena was up: what the lobby (or the
        /// arena that found it gone) says about it, [title, text], or [] (LEAVE MATCH: nothing to say).
        public List<object> RejoinNotice = new List<object>();
        internal bool ResumeOff = false;   // (_resume_off) this session's result is in the profile: no file for it any more (match_recorded)
        internal long AcceptMs = 0;   // (_accept_ms) when this phone accepted a challenge whose room handshake is pending
        internal long SessionMs = 0;   // (_session_ms) when the session started
        internal long ListenMs = -1;   // (_listen_ms) when this session's arena began listening (-1: loading, or none)
        internal long PeerKaMs = -100000;   // (_peer_ka_ms) when the other phone's last loading keep-alive came
        internal double KeepT = 0.0;   // (_keep_t) s until the next keep-alive while the arena loads
        internal long PingreqMs = 0;   // (_pingreq_ms) when the PINGREQ waiting for its PINGRESP went out (0: none)
        internal double PeerPingT = 0.0;   // (_peer_ping_t) s until the next room ping
        internal Dictionary<long, long> PeerPings = new Dictionary<long, long>();   // (_peer_pings) room ping number -> when it went out (the last few) [C#: int keys: a GDict's keys are strings]
        internal long PingN = 0;   // (_ping_n)
        internal double PongBudget = 3.0;   // (_pong_budget) room pings answered (a flood of them is not answered in kind)
        internal List<object> LastState = new List<object>();   // (_last_state) the state last sent, and how often in a row (send_state skips repeats)
        internal long SameN = 0;   // (_same_n)
        internal long StateMs = 0;   // (_state_ms)
        internal List<object> ChatIn = new List<object> { 2.0, 0L };   // (_chat_in) the opponent's chat lines: [tokens, ms] (NetChat.RATE_S)
        internal long ChatOutMs = 0;   // (_chat_out_ms) when this phone last sent one
        internal List<object> VoiceIn = new List<object> { 10.0, 0L };   // (_voice_in) the opponent's voice frames: [tokens, ms]
        internal string GvTopic = "";   // (_gv_topic) the group's voice topic listened to now ("" none: _sync_group_voice)
        /// GROUP voice (`_vk_*`): each phone seals its GROUP frames under a key of its own, which it gives
        /// only to its teammates (RSA, to each one's public key), so the other team, which holds the
        /// match's or the room's keys too, cannot hear them. A new key when a teammate stops being one.
        internal GDict Vk = new GDict();   // (_vk) this phone's: {"aes", "mac", "raw", "ch", "mates": {id}, "given": {id}}
        internal GDict Vkeys = new GDict();   // (_vkeys) sender id -> {"aes", "mac", "ch"}: the GROUP keys teammates gave this phone
        internal GDict Vpks = new GDict();   // (_vpks) id -> public key (PEM) announced in the voice channel ("vp")
        internal long FchatMs = 0;   // (_fchat_ms) when this phone last sent a friend a chat message
        /// The match's direct UDP path (NetDirect, DIRECT CONNECTION): null while off or outside a match.
        /// The state goes over it while it works both ways; everything else stays on the relay.
        public object Direct;   // [C#: NetDirect: the direct path is not ported (OWNER CHANGE 5 Dec 22:40: online matches go to the match server); always null]
        internal bool DirectPeer = false;   // (_direct_peer) the other phone can go direct too (its "dh" or "dc" came)
        internal bool DirectSent = false;   // (_direct_sent) this phone's candidates went out (for the current gathering)
        internal long DirectHelloN = 0;   // (_direct_hello_n)
        internal double DirectHelloT = 0.0;   // (_direct_hello_t)
        internal bool DirectVoice = false;   // (_direct_voice) the other phone takes voice over the direct path ("v": 2 in its "dh" / "dc"; not 1.9.1)
        internal long StateInT = -1;   // (_state_in_t) sender's clock on the newest state taken (either path): older ones are dropped
        public long RelayStatesOut = 0;   // states sent through the relay this session (tests)
        public long RelayStatesIn = 0;   // states taken from the relay this session (tests)
        /// An all-human match's direct paths (DIRECT CONNECTION): one NetDirect per other member (a pair),
        /// member id -> NetDirect, at most PAIRS_MAX; _pair_meta: id -> {"peer", "sent", "hn", "ht"} (that
        /// member said hello or sent candidates; ours went out; hellos sent; s to the next).
        public const long PAIRS_MAX = 7;
        internal GDict pairs = new GDict();   // (_pairs) [C#: Pairs is the func pairs()]
        internal GDict PairMeta = new GDict();   // (_pair_meta)
        public long PairStatesIn = 0;   // states taken from the pairs this session (tests)
        public GDict StateCounts = new GDict();   // member id -> [states taken from the relay, from its pair] this session (tests)
        public long RelayVoiceOut = 0;   // voice frames sent through the relay this session (tests)
        internal GDict VoiceHeld = new GDict();   // (_voice_held) a voice frame for the relay that waits for this phone's next state (_hold_voice), {} if none
        internal long VoiceHeldMs = 0;   // (_voice_held_ms)
        /// Map markers (HudNet's MARKER button): id (this phone: my_id) -> {"p": Vector3, "t": ms}, one live
        /// marker per player for MARKER_MS; this phone places at most one per MARKER_EVERY_MS.
        public const long MARKER_MS = 15000;
        public const long MARKER_EVERY_MS = 2000;
        public const double MARKER_MAX_M = 80.0;
        public GDict Markers = new GDict();
        internal long MarkerOutMs = -100000;   // (_marker_out_ms)
        public bool Seeking = false;   // QUICK MATCH searching: listening to SEEK_TOPIC (NetMatch)
        public GDict QuickSeen = new GDict();   // id -> ms: seekers this search saw (only their quick challenge is taken)
        /// DUO / SQUAD over this 1 vs 1 session: the team of the session a team invite ("tinv") started, on
        /// both phones ({"size": 2 | 4, "coop": bool}: coop = both players on one team against bots, else
        /// each with bot teammates against the other), {} for a 1 vs 1. Set when the invite goes out or is
        /// accepted, cleared when it is called off and by end_session. seek_team: the size the team search
        /// runs for (0: none, or the 1 vs 1 QUICK MATCH search).
        public GDict SessionTeam = new GDict();
        public long SeekTeam = 0;
        /// PLAY AGAIN TOGETHER / a team REMATCH asked for on the results (ResultsScreen): {"id", "size",
        /// "coop"} while this player wants another team match with exactly that player, {} otherwise. The
        /// results screen sets it on its tap and clears it when it gives up or closes. While it is set, that
        /// player's fresh (not quick) team invite with that size and coop is shown to the results screen
        /// (which takes it at once), friend or not (play_again_wanted, _on_team_invite).
        public GDict PlayAgain = new GDict();
        public const long QUICK_SEEN_MAX = 64;   // seekers remembered by a search (a flood of made-up ids cannot grow it)
        /// A QUICK MATCH challenge is answered by the other phone itself (it is searching too): one not
        /// answered this long has failed (a friend's challenge waits INVITE_TIMEOUT_MS for a person).
        public const long QUICK_TIMEOUT_MS = 5000;
        /// The signed search messages' kinds ("t"). Builds up to 1.11.0 say "seek" / "gseek" unsigned and
        /// would take this build's ones for their own kind (count their players as found, challenge them,
        /// and never get a match with them): under another name they do not hear them at all, as this
        /// build does not hear theirs. The two kinds search side by side.
        public const string SEEK_KIND = "seek2";
        public const string GSEEK_KIND = "gseek2";
        public bool InviteUnanswered = false;   // the last challenge that failed got no answer at all (false: it was declined)
        internal string SeekC = "";   // (_seek_c) this search's word (as "gseek"'s "c": MM_NONCE_S), the one before, when it changed
        internal string SeekC0 = "";   // (_seek_c0)
        internal long SeekCMs = 0;   // (_seek_c_ms)
        internal long SeekTs = 0;   // (_seek_ts) the time of this phone's last "seek" (unix ms, each one later)
        internal GDict SeekHeard = new GDict();   // (_seek_heard) id -> {"ts": its last "seek"'s time, "c": its word, "pk": its key, "ms0": when first heard}
        public const long SEEK_UNLISTED_MS = 8000;   // a seeker heard this long and not listed is challenged with its "seek"'s key (_challenge_target)
        /// GROUPS (design/GROUPS.txt): up to GROUP_MAX players in the lobby, one of them the LEADER, in the
        /// group's own end-to-end encrypted room ROOT/g/<gid> (the match room's packets with the group's
        /// keys, a counter per sender). `group` is {} or {"gid", "leader", "members": [{"id", "name",
        /// "bundle", "team", "slot"}] (leader first, join order; NetGroup's slots), "status" ("joining",
        /// "idle", "searching", "starting", "in_match"), "mode", "size"}; only the leader's "groster" is
        /// the truth for the others. search_found / search_needed: the humans gathered for the match the
        /// leader's START searches for (0 needed: no search). An all-human match (session_multi) is a
        /// session in which every member sends: session_roster [{"slot", "id", "name", "bundle", "team"}]
        /// in slot order, session_host_id the phone that referees (the leader that started it).
        public const long GROUP_MAX = 4;   // [C#: NetGroup.MAX (net_group.gd; the social lane's NetGroup): the golden holds the two equal]
        public const double GROUP_BEAT_S = 3.0;   // the leader's roster and each member's beat
        public const long GROUP_TIMEOUT_MS = 12000;   // a member (or the leader) silent this long has left the group
        /// Between phones of this version (each group message of theirs says "bt"): the beat every
        /// GROUP_SLOW_BEAT_S, and silent GROUP_SLOW_TIMEOUT_MS has left (a phone leaving says so at once:
        /// "gleave", "gend"; one gone without a word is noticed that much later). A phone watched by an
        /// older one (the leader by any older member, a member by an older leader) beats GROUP_BEAT_S.
        public const double GROUP_SLOW_BEAT_S = 10.0;
        public const long GROUP_SLOW_TIMEOUT_MS = 35000;
        public const double GROUP_RATE = 6.0;   // group room messages taken per second and sender (burst 12)
        public const double MULTI_RATE = 120.0;   // match room messages taken per second and member (states, events)
        public GDict Group { get; set; } = new GDict();   // [C#: ICloudLink's]
        public long SearchFound = 0;
        public long SearchNeeded = 0;
        public bool SessionMulti { get; set; }   // [C#: ICloudLink's]
        public List<object> SessionRoster = new List<object>();
        public string SessionHostId = "";
        internal GDict Grp = new GDict();   // (_grp) the group's keys and bookkeeping: gid, aes, mac, seq, their, seen, invited, ...
        internal GDict Ginv = new GDict();   // (_ginv) the group invite waiting here: {"id", "name", "bundle", "gid", "room", "aes", "mac", "size", "t"}
        internal GDict Multi = new GDict();   // (_multi) the all-human match: ids (id -> slot), seq, heard, ka, joined, left, state_t, t0
        internal GDict Buckets = new GDict();   // (_buckets) token buckets per sender (group and match rooms): key -> [tokens, ms]
        public const long BUCKETS_MAX = 512;

        // ---------------------------------------------------------------- declared later in cloud.gd:
        // the identity block (cloud.gd 2926; its functions: Cloud.Identity.cs, relay)
        // A public key's text exactly as this game writes its own: RSA-2048 with the exponent 65537 in the
        // one spelling the engine gives it (the fixed start of the key's 294 bytes, 256 bytes of an odd
        // modulus with the top bit set, the fixed end, base64 in lines of 64). The engine's loader takes the same
        // key in many spellings (text around it, other line lengths, CRLF...), and a player id is the
        // hash of the TEXT: one key had as many ids as its owner liked. Now one key has one id.
        public const long PK_LEN = 451;
        public const string PK_PATTERN = @"^-----BEGIN PUBLIC KEY-----\nMIIBIjANBgkqhkiG9w0BAQEFAAOCAQ8AMIIBCgKCAQEA[g-z0-9+/][A-Za-z0-9+/]{19}\n"
            + @"(?:[A-Za-z0-9+/]{64}\n){5}[A-Za-z0-9+/][Qw]IDAQAB\n-----END PUBLIC KEY-----\n\z";
        internal static Regex PkRx;   // (_pk_rx)
        /// False only on a phone whose own key text is not of that form (no build makes such a key; the
        /// engine would have to write keys another way): it then takes key texts as builds up to 1.11.0 did.
        public static bool KeyTextsStrict = true;

        // ---------------------------------------------------------------- declared later in cloud.gd:
        // player cards (cloud.gd 2986; its functions: Cloud.Cards.cs, social)
        public static readonly IReadOnlyList<string> CAREER_KEYS = new[] { "matches", "wins", "kills", "kd", "hs" };

        // ---------------------------------------------------------------- declared later in cloud.gd:
        // group voice (cloud.gd 5204; its functions: Cloud.GroupVoice.cs, relay)
        public const long GVK_EVERY_MS = 3000;   // this phone's "gvk" again this often for GVK_FOR_MS after a change
        public const long GVK_FOR_MS = 30000;

        // ---------------------------------------------------------------- declared later in cloud.gd:
        // GROUPS (cloud.gd 5413; its functions: Cloud.Groups.cs, social)
        public const double GROUP_JOIN_S = 1.0;

        // ---------------------------------------------------------------- declared later in cloud.gd:
        // GROUP CODE (cloud.gd 5707; its functions: Cloud.GroupCode.cs, social)
        public const double CODE_ASK_S = 1.5;
        public const long CODE_WAIT_MS = 8000;
        public const long CODE_TRIES_MAX = 5;
        public const double CODE_RATE = 4.0;
        public const long CODE_LEN = 10;   // 2 bucket digits + 8 secret digits
        public const long CODE_STRETCH = 10000;   // HMAC rounds that make a code's key
        public string MyCode = "";   // this phone's group code (CODE_LEN digits), made once per run
        public bool CodeJoin = false;   // the leader's switch JOIN BY CODE (off until turned on, every run)
        public string CodeState = "";   // this phone's own JOIN BY CODE: "", "asking", "waiting", "in", "full", "none", "said_no", "no_answer", "blocked", "failed"
        internal GDict Cjoin = new GDict();   // (_cjoin) {"code", "key", "t", "ask_t"}: the join by code under way
        internal string codeTopic = "";   // (_code_topic) the bucket this phone listens on for asks with its code [C#: CodeTopic is the static func code_topic()]
        internal GDict CodeKeys = new GDict();   // (_code_keys) code -> its stretched key (the own one, the one being joined)
        internal List<object> CodeTries = new List<object>();   // (_code_tries) when the last join attempts began (ms)
        internal GDict CodeKicked = new GDict();   // (_code_kicked) ids this leader REMOVEd this run: their code asks are never answered
        /// Asks to join while JOIN BY CODE is off: id -> {"name", "t", "d"} (at most one per joiner, at most
        /// CODE_ASKS_MIN a minute shown, each for CODE_ASK_WAIT_MS), and when the last ones came (ms).
        public const long CODE_ASK_WAIT_MS = 20000;
        public const long CODE_ASKS_MIN = 3;
        public GDict CodeAsks = new GDict();
        internal List<object> CodeAskTimes = new List<object>();   // (_code_ask_times)

        // ---------------------------------------------------------------- declared later in cloud.gd:
        // matchmaking (gseek / gmatch) (cloud.gd 6073; its functions: Cloud.Seek.cs, social)
        public const double MM_SEEK_S = 2.0;
        public const double MM_ALONE_S = 6.0;   // ... no other unit heard: this often (a unit new to it is answered at once)
        public const long MM_SEEN_MS = 6000;   // a searching unit not heard this long is left out
        public const long MM_ACCEPT_MS = 15000;   // the host waits this long for every unit's "gacc"
        public const long MM_SNUB_MS = 20000;   // a unit that did not take the host's "gmatch" is skipped this long (doubled each further time)
        public const long MM_SNUB_MAX_MS = 320000;
        public const long MM_DECIDE_MS = 6000;   // a lower unit that could make the match and stays silent this long is skipped
        public const double MM_NONCE_S = 10.0;   // this search's word ("c") changes this often; the one before still counts
        public const long MM_UNITS_MAX = 24;
        /// {"size", "seek_t", "units": id -> {"m", "pk", "saw": id -> the word it heard, "c": its word, "ms"},
        /// "snub": id -> ms it ends, "strikes": id -> times skipped, "pending": id -> bool, "pend_ms", "room",
        /// "aes", "mac", "roster", "c", "c0", "c_t", "ts", "last": id -> its last "ts", "wait_id", "wait_ms"}
        internal GDict Mm = new GDict();   // (_mm)

        // ---------------------------------------------------------------- declared later in cloud.gd:
        // the all-human match (cloud.gd 7058; its functions: Cloud.Multi.cs, social)
        public const long MK_EVERY_MS = 2000;   // this phone's "mk" again this often in the first MK_FOR_MS
        public const long MK_FOR_MS = 30000;
        public const long MK_TAG = 8;   // bytes of a member's tag
        public const long MK_MAX_W = 8;   // wraps in one "mk" (a SQUAD match's other members: 7)
        /// A "bye" under a member's id without its tag waits this long for the member's own "mk" (S-07):
        /// another member speaking in its name before its keys came is then shown up (_bye_unproven).
        public const long BYE_WAIT_MS = 3000;
        /// The same window for the rest of what a member says in another's name (S-07): its events and chat
        /// lines, held from a member known to sign until its pair key for this phone came (_multi_hold).
        public static readonly IReadOnlyList<string> HOLD_KINDS = new[] { "ev", "chat", "tc", "qc", "tq", "stk", "tm" };
        public const long HOLD_MAX = 24;   // packets held for one member at most (more are dropped)

        // ---------------------------------------------------------------- the port's own (no cloud.gd var: CloudFieldsTests' PortFields)

        /// Why this run's key file does not load ("" when it loaded, or there is none): THE CARRY-OVER RULES (PLAN
        /// 2.5b) in place of _begin_identity's new key over it. Set when the file is quarantined, once a run; while it
        /// is set the identity stays absent (Cloud.Identity).
        internal string KeyUnreadable = "";
        /// call_deferred: the calls Process runs at the start of the next frame, in order (Godot runs its queue at
        /// the end of the frame, so these run one frame later than Godot's: Cloud.Mqtt.cs's header; ServerApi does
        /// the same).
        readonly List<Action> deferred = new List<Action>();
        /// randf(): Godot's global random number generator (0..1), randomized at start, for the connection's jitter
        /// (retry_delay's r, _on_refused, randf_range in _process). The system's until the foundation lane's
        /// Pcg32.Global is on this branch (CATCH-UP foundation: then Pcg32.Global.Randf); the tests set their own.
        internal Func<double> randf = new Random().NextDouble;
        /// What _on_publish is handed (topic, payload, kept), as it comes, before any section takes it: tests only
        /// (Godot's tests replace the section's function; a C# class is sealed), null in the game (Cloud.Mqtt).
        internal Action<string, byte[], bool> publishTap;

        // ---------------------------------------------------------------- the services (Godot's autoloads and engine)

        // What cloud.gd reaches as Godot's own: WebSocketPeer.new() and PacketPeerUDP.new() (net), Time (clock),
        // FileAccess on user:// (files), the Game autoload's settings and profile (game), the Server autoload
        // (server: hello_ok, closed, account_blocked, full, the server's clock offset) and print / push_warning (log).
        readonly INetFactory net;
        readonly IClock clock;
        readonly IFileStore files;
        readonly GameState game;
        readonly IServerLink server;
        readonly ILog log;

        /// The node's _init: every var at its first value (above); nothing goes online and no file is read until
        /// the game asks (prepare_identity, start_lobby). App makes it once (RegisterNet, as Game.cloud_service()).
        public Cloud(INetFactory net, IClock clock, IFileStore files, GameState game, IServerLink server, ILog log)
        {
            this.net = net;
            this.clock = clock;
            this.files = files;
            this.game = game;
            this.server = server;
            this.log = log;
        }

        // ---------------------------------------------------------------- the contract's calls

        bool ICloudLink.InSession() => InSession;

        /// (call_deferred) A call run at the start of the next Process, after the calls deferred before it.
        internal void CallDeferred(Action call) => deferred.Add(call);

        /// The calls deferred so far, in order, and those they defer meanwhile (Godot's message queue). One that
        /// fails is logged and the others still run, as a script error in a deferred call is in Godot.
        internal void RunDeferred()
        {
            while (deferred.Count > 0)
            {
                Action call = deferred[0];
                deferred.RemoveAt(0);
                try
                {
                    call();
                }
                catch (Exception e)
                {
                    log?.Error("Cloud: a deferred call failed: " + e);
                }
            }
        }

        // ---------------------------------------------------------------- the calls not ported yet

        // What the ported functions call (the connection, Cloud.Connection.cs: STEP 2c; the MQTT layer,
        // Cloud.Mqtt.cs: STEP 2d) before the step that ports it: each does nothing, or gives the empty value, until
        // then, and that step's commit deletes its line here. While they stand, the lobby is idle (no announce, no
        // card, no presence) and what the relay hands over reaches no section (_on_publish: nothing takes it).
        // social STEP 2a, Cloud.Lobby.cs:
        internal void TickPresence(double delta, long now) { }                   // _tick_presence
        internal void AnnounceSoon(double after) { }                             // _announce_soon
        internal void SayBye() { }                                               // _say_bye
        internal void TickHellos() { }                                           // _tick_hellos
        internal void OnLobby(GDict d) { }                                       // _on_lobby
        internal void OnInbox(GDict d) { }                                       // _on_inbox
        // (the group voice calls social's _bucket, Cloud.Lobby.cs of ulane/social b5e72a6, and declares no copy (the
        // answer P3): it throws here until that is merged; the integrator deletes this line then, CS0111 otherwise)
        internal bool Bucket(string key, double rate, double burst) => throw new NotImplementedException();   // _bucket
        // social STEP 2b, Cloud.Friends.cs, Cloud.Chat.cs:
        internal void SendWithdrawals() { }                                      // _send_withdrawals
        internal void OnFriendChat(string from, GDict d) { }                     // _on_friend_chat
        // social STEP 2c, Cloud.Cards.cs:
        public GDict MyCard() => new GDict();                                    // my_card
        public static string CardKey(GDict c) => "";                             // card_key
        internal void PublishCard() { }                                          // _publish_card
        internal void CheckCard(byte[] payload) { }                              // _check_card
        internal void OnCard(string topic, byte[] payload) { }                   // _on_card
        internal void OnWaiting(bool is_request, string from, GDict d, bool charged = false) { }   // _on_waiting
        // social STEP 2d, Cloud.QuickMatch.cs:
        public void CancelInvite(bool tell = true) { }                           // cancel_invite
        internal void LeaveRoom() { }                                            // _leave_room
        // social STEP 3, Cloud.Rooms.cs, Cloud.GroupCode.cs, Cloud.Seek.cs:
        internal void PumpRooms(long ticks) { }                                  // _pump_rooms
        // (what the group voice reads of the groups: Godot's own bodies until social STEP 3 ports them and deletes these
        // lines; ulane/social's stubs of InGroup and GroupHas (Cloud.Lobby.cs, `=> false`) and of GroupSend
        // (Cloud.Chat.cs) give way to these when the integrator merges both, CS0111 otherwise)
        public bool InRoom() => !Grp.IsEmpty() && GV.Str(Group.Get("room", "")) != "";   // in_room
        public bool InGroup() => !Group.IsEmpty() && Group.Get("members") is List<object> m && m.Count > 1;   // in_group
        internal bool GroupHas(string id)                                        // _group_has
        {
            if (Group.IsEmpty() || !(Group.Get("members") is List<object> members))
                return false;
            foreach (object m in members)
            {
                if (m is GDict d && d.Has("id") && GV.Str(d["id"]) == id)
                    return true;
            }
            return false;
        }
        internal string MemberKey(string f)                                      // _member_key
        {
            string known = GV.Str((Grp.Get("msk", new GDict()) as GDict)?.Get(f, "") ?? "");
            if (known != "")
                return known;
            if (Peers.Get(f, new GDict()) is GDict p && IsIntable(p.Get("ts", 0L)) && GV.Int(p.Get("ts", 0L)) > 0
                && p.Get("pk") is string pk && GStr.Left(GStr.Sha256Text(pk), 32) == f)
                return pk;
            return "";
        }
        internal void GroupSend(GDict d) { }                                     // _group_send (its _group_packet: social STEP 3)
        public bool RoomWaitingHost() => false;                                  // room_waiting_host
        public bool RoomHeld() => false;                                         // room_held
        public string AwayCode() => "";                                          // away_code
        internal void RoomAnswerLate(long now) { }                               // _room_answer_late
        internal string RoomTag(byte[] key, string what, string sender) => "";   // _room_tag
        internal void TickCode(double delta, long now) { }                       // _tick_code
        internal void TickGroup(double delta, long now) { }                      // _tick_group
        internal void ListenRooms() { }                                          // _listen_rooms
        internal void OnRoomCard(string id, byte[] payload, bool kept) { }       // _on_room_card
        internal void RoomCardBack() { }                                         // _room_card_back
        internal void OnRoomAskAway(GDict d) { }                                 // _on_room_ask_away
        internal void OnRoomAsk(GDict d) { }                                     // _on_room_ask
        internal GDict OnCodeAsk(GDict d, bool accepted = false) => new GDict(); // _on_code_ask
        internal void OnGroup(byte[] payload) { }                                // _on_group
        // the contract's (ICloudLink), throwing until the social lane's Cloud.Rooms.cs ports them:
        public string JoiningCode() => throw new NotImplementedException();          // social: Cloud.Rooms.cs deletes this stub when it ports joining_code
        public string RoomStartedCode() => throw new NotImplementedException();      // social: Cloud.Rooms.cs deletes this stub when it ports room_started_code
        // the social lane's NetGroup (net_group.gd, social STEP 1c), not on this branch yet: throwing until it is merged
        // here; relay's catch-up then points Cloud.SessionFile's MultiFromFile at NetGroup.RosterFrom and deletes this line
        // (CATCH-UP social):
        static List<object> NetGroupRosterFrom(object v, long size) => throw new NotImplementedException();   // NetGroup.roster_from
    }
}
