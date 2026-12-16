class_name Cloud
extends Node
## Internet play through the game's own relay (RELAY_URL: MQTT 3.1.1 over a TLS WebSocket, run on
## Cloudflare next to the game's server). The relay only passes messages on (and keeps the few
## retained ones named below), and everything in a match is end-to-end encrypted on the phones, so
## it sees scrambled bytes. It is the game's only transport: LONE WOLF (online 1 vs 1) plays through
## it, the arena reaches it as Game.session. How a phone logs in, keeps its link and stays cheap to
## run: "THE RELAY" below.
##
## Lobby (topic ROOT/lobby): from the first time the game's lobby opens (presence then stays on,
## through matches too) every phone announces {id, name, outfit, RSA-2048 public key} when it comes
## online, when what it says changes, soon after it first hears a player new to it or one that says
## it lists nobody ("nw": back after its app was killed) (so a phone that just came online sees the
## others within a second or so) and every PRESENCE_S while anyone else is in the lobby to hear it;
## its signed "bye" (stop_lobby, the app going to the background, QUIT) takes it off the others'
## lists at once, and a phone gone without one leaves them PEER_TIMEOUT_MS after its
## last word. Each phone lists the others; the id is a hash of the key, so nobody can
## announce someone else's id with their own key. DUEL 1 VS 1 sends that phone (topic ROOT/u/<id>)
## a fresh room name, AES-256 key and HMAC key encrypted with its public key, signed with the
## sender's key (invite_text); the answers carry an HMAC only the holders of those keys can make. In the room (ROOT/r/<room>) every message is
## AES-256-CBC with a random IV plus an HMAC-SHA256 over it, and carries the sender's id and a
## counter (replays are dropped). The inviter hosts. State goes out 20 times a second (a state
## that did not change only twice, then every STATE_IDLE_MS) with the sender's clock, so the other
## phone can draw the fighter a little in the past, smoothly (RemoteFighter); a "bye" ends the
## match ("left"). A bad network or a backgrounded app does not: an opponent silent AWAY_AFTER_MS is
## AWAY (peer_away_changed: its fighter stands frozen on the other phones, which decide its HP) and
## only silent past AWAY_GRACE_MS has it LEFT; a dropped or dead relay link reconnects and
## subscribes the room again with the session, its keys and its counters kept, and this phone away
## (background, screen off, no link) a little less than that grace ends its match as "connection
## lost" (it is the one that dropped out). Back in time, it waits for the other phone's word on its
## fighter (rejoining: the arena's "back" / "sync") before it sends its own states again.
## While a phone loads the match it sends a keep-alive, so a slow load is not taken for leaving.
## The state can take a faster way: with DIRECT CONNECTION on for both players, the two phones open
## a direct UDP path (NetDirect: candidates swapped in the room, hole punching, packets sealed with
## keys derived from the room's) and the state goes over it while it works both ways (direct_up),
## through the relay again after NetDirect.TIMEOUT_MS of silence; everything else stays here. An
## all-human DUO / SQUAD does the same with one path per other player (_pairs: hello and candidates
## addressed to that one player in the match room), so with DIRECT CONNECTION on this phone's
## addresses go, end-to-end encrypted inside the match room, to each other player of that match
## who has it on too. Voice frames take the direct paths too when every phone they are for has one up.
## Every player on the relay can publish on the shared topics, so invites are rate limited and the
## list is capped. The lobby shows names, outfits and public keys only; what the relay keeps for a
## while is the retained messages below (cards, waiting friend requests and answers, a friend's last
## chat lines, public room cards); the rest of a match stays on the phones (a live 1 vs 1's sealed
## session file, so a closed app can rejoin it: see "the session file" below).
## Each player decides who reaches them (the ONLINE settings): DUEL CHALLENGES FROM everyone,
## friends only or nobody (challenge_allowed: the others are declined at once, unseen) and FRIEND
## REQUESTS on or off (requests_allowed: off, they are ignored).
##
## Player cards (topic ROOT/p/<id>, kept by the relay as a RETAINED message): every phone that
## has gone online leaves {id, name, outfit, public key, last-seen time} signed with its own key
## (once a run when it first connects, again when it changes and every CARD_REFRESH_S online),
## so the ONLINE tab can list every player who ever played, online or not, and a friend request
## can reach a player who is offline: it waits as a retained, signed message on ROOT/fr/<to>/<from>
## (the answer on ROOT/fa/<to>/<from>) until that phone comes online, which then clears it.
## Card v2 ("v": 2) adds what another player's card popup shows (LobbyProfile.open_player): the
## profile picture, the name card's banner, the level and the signature line, all signed together
## with the name, outfit and time (card2_text, "sig2"); its "sig" still signs the v1 text, so
## builds from before v2 keep listing the player. Cards from those builds (no "v") are still
## accepted, with the v2 fields at their defaults. Card v3 ("v": 3) adds the career summary
## (career_summary: matches, wins, kills, K/D and headshot rate as whole numbers) while the setting
## SHOW MY CAREER is on, {} while it is off, and "sig3" over every field including it (card3_text);
## its sig2 and sig still sign the v2 and v1 texts, so older builds keep listing the player. Nothing
## else of the profile is published: my_card() is the whole list (the card's JSON adds only the id,
## the public key, the time and the signatures). A change to any of it publishes the card again
## (CARD_CHANGE_S later, so a run of taps in NAME CARD makes one card).

signal peers_changed
signal invited(peer_name: String)
signal invite_cancelled
signal invite_failed(peer_name: String)    # a challenge this phone accepted never got going
signal invite_answered(accepted: bool, peer_name: String)
signal session_started(host: bool)
signal session_ended(reason: String)
signal event_received(kind: String, data: Array)
signal state_received(state: PackedFloat32Array)
signal friends_changed                 # a friend request came in or was answered
signal room_changed                    # the hosted custom room got a player / a join attempt ended
signal rooms_changed                   # the LIVE list of public rooms changed (a card came, changed or went: NetRooms)
signal directory_changed               # a player card came in (the ALL PLAYERS list)
signal chat_received(text: String)     # the opponent's chat line in a match (cleaned, NetChat.MATCH_MAX)
## Any match chat line with its sender: team_only for a TEAM line ("tc", sealed under the sender's
## GROUP key: only its teammates read it), else ALL ("chat"). chat_received still comes for both.
signal chat_from(text: String, from_id: String, team_only: bool)
## The match's quick-chat bubble (HudNet): a sticker ("stk", NetChat.STICKERS id) and a teammate's map
## marker ("tm", sealed for the own team like "tc"; markers holds it MARKER_MS).
signal sticker_from(id: int, from_id: String)
signal marker_from(from_id: String, pos: Vector3)
signal voice_received(frame: PackedByteArray)    # the opponent's audio (a NetVoice frame; 1 vs 1 only, as before)
## Any player's voice frame (NetVoice plays it): the sender and whether it is a teammate (voice_mate).
signal voice_from(frame: PackedByteArray, from_id: String, mate: bool)
signal friend_chat_changed(id: String) # a friend's chat message came in (NetChat)
signal group_chat_changed               # a TEAM / ROOM chat message came in or went out (NetChat.group_*)
signal seeker_seen(id: String, saw: Array)    # QUICK MATCH: another searching player's "seek" (NetMatch)
## GROUPS and all-human team matches (design/GROUPS.txt section 3; the lobby uses only these):
signal group_changed                   # members, leader, sides, status or search progress changed
signal group_invited(from_name: String) # a group invite waits: group_invite_from()
## GROUP CODE with JOIN BY CODE off: a player asks the leader to let them in (code_asks; the leader's
## answer_code_ask ACCEPT runs the normal join, DECLINE or CODE_ASK_WAIT_MS of silence says no).
signal code_asked(from_id: String, from_name: String)
signal member_left(id: String)         # an all-human match: that member left (its slot is LEFT)
signal event_from(kind: String, data: Array, from_id: String)      # an all-human match's event, with its sender
signal state_from(state: PackedFloat32Array, from_id: String)      # an all-human match's state, with its sender
signal peer_away_changed(id: String, away: bool)   # a match player fell silent (AWAY_AFTER_MS) / was heard again

const ROOT := "lonewolfarena/v1"
const TOPIC_HEAD := ROOT + "/"            # every topic and filter starts so (ok_topic)
## The relay's longest topic or filter (server/relay/src/mqtt.js TOPIC_MAX).
const TOPIC_MAX := 200
## QUICK MATCH (NetMatch): searching players say so here every SEEK_S, never retained.
const SEEK_TOPIC := ROOT + "/mm/seek"
## THE RELAY: the game's own (server/relay), on port 443 like any web page, so a network that lets
## only the web out still plays. An exported build talks to it, and only to it (relay_url_for).
const RELAY_URL := "wss://wa-relay.wolfarena.workers.dev/mqtt"
## The relay of any other run (the editor, a check, a screenshot tour) whose LW_MQTT_URL names none: a
## closed local port (nothing listens on port 9), so the link fails at once and the lobby plays
## offline. Local runs never contact the live relay by accident (they would join its real topics).
const DEAD_RELAY_URL := "ws://127.0.0.1:9"
const RELAY_PATH := "/mqtt"               # what the login's signature names (relay_text)
const CONNECT_FLAGS := 0xC2               # CONNECT: a user name, a password, a clean session
## The server's hello makes the account the relay checks: the first login of a run waits this long
## at most for that hello's answer (the server may be slow or down: an older account gets in anyway).
const HELLO_WAIT_MS := 6000
## The wait before connecting again after a failed or dropped link (retry_delay): RETRY_MIN_S at
## first, twice as long each further failure up to RETRY_MAX_S (RETRY_MATCH_S in a match: its other
## phones wait for this one), each with +-RETRY_JITTER of chance, so phones dropped together (the
## relay restarting) do not all come back in the same second. A link that lasted STABLE_MS starts
## the count over; one that broke sooner keeps it growing (no tight loop of short links).
const RETRY_MIN_S := 1.0
const RETRY_MAX_S := 30.0
const RETRY_MATCH_S := 4.0
const RETRY_JITTER := 0.3
const STABLE_MS := 30000
const CONNACK_WAIT_S := 10.0              # a connection the relay has not answered by then is closed and tried again
## The relay said no (CONNACK 5) to an account the server knows: asked again this long later at the
## soonest (a closed account: the server's next answer says so, Server.closed, and the asking stops).
const REFUSED_RETRY_S := 300.0
## The WebSocket's own pings (not MQTT packets): the relay's host answers them without waking the
## relay and does not bill them. They keep the link open through phone networks and find a dead
## one: no answer by the next ping and the WebSocket closes (then a new connection).
const HEARTBEAT_S := 20.0
## A message of this phone's that the relay sends back to it (its lobby announce) or a PINGREQ not
## answered this long: the link is dead (the network changed, the relay is gone): a new connection.
const ECHO_WAIT_MS := 10000
## While the lobby's ping chip is on screen (want_rtt) the relay's round trip is measured again this
## often (a PINGREQ when nothing else measured it).
const RTT_FRESH_MS := 60000
## Outgoing packets, paced under the relay's RATE_PER_S (120 a calendar second, or it cuts the link):
## SEND_RATE a second with a burst of SEND_BURST; what is over waits (in order) for the next frames.
## A frame's packets go out as one WebSocket message (the relay's host bills messages, not packets).
const SEND_RATE := 80.0
const SEND_BURST := 30.0
const SEND_QUEUE_MAX := 2000              # packets waiting at most (DELETE MY DATA's are the most)
const FLUSH_MAX := 65536                  # bytes in one WebSocket message at most
## A link that holds what this phone sends for a while and then hands it all over at once (a phone
## network that stalls) would put more than RATE_PER_S packets in one of the relay's seconds and be
## cut just as it recovers: the pace counts packets when they leave, the relay when they arrive (and
## the WebSocket's outbound buffer does not show the stall: the system's send buffer takes them). So
## a PINGREQ rides with what goes out, at most every PROBE_MS while none waits for its answer; one
## not answered in STALL_MS (the relay answers at once) is a stalled link (relay_stalled). Until the
## answer comes, states, the host's bots ("tk") and voice frames for the relay are dropped (the next
## state replaces them; a frame that late is no use), and the answer counts what the relay has just
## got at once against the pace (_on_pingresp): the backlog and what follows it stay under
## SEND_BURST + SEND_RATE in the relay's second.
const PROBE_MS := 250
const STALL_MS := 1000
## The relay's own limits (server/relay/src; the checks' relay, tests/mqtt_mock.gd, holds the game to
## them): subscriptions at once, a message's payload (no message of the game comes near it: a card
## is at most MAX_MESSAGE, the largest message about 2.2 KB).
const MAX_SUBS := 40
const MAX_PAYLOAD := 16 * 1024
## The lobby: this phone's announce goes out again every PRESENCE_S while anyone else is in the lobby
## (a player new to this phone gets one within ANNOUNCE_REPLY_S: _take_hello, and so does a listed
## one whose announce says it lists nobody, "nw": back after the app was killed, at most once every
## NW_REPLY_S each), and a player whose last word is PEER_TIMEOUT_MS old has left it (two announces
## lost, and some). The replies share one budget (REPLY_RATE a second, REPLY_BURST at once); one it
## cannot pay now goes as soon as it can (_reply_owed), never left to the next PRESENCE_S.
const PRESENCE_S := 60.0
const ANNOUNCE_REPLY_S := 0.6
const PEER_TIMEOUT_MS := 150000
const NW_REPLY_S := 60.0
const REPLY_RATE := 0.5
const REPLY_BURST := 2.0
const INVITE_TIMEOUT_MS := 25000
const SILENCE_MS := 8000
## A phone that was away, or heard nothing at all from the relay, this long in a match has dropped
## out of it: it says so to itself a little before the other phone's SILENCE_MS runs out, so the
## two never both take the other for the one who left.
const AWAY_MS := SILENCE_MS - 1500
## In a match over the relay: a player silent AWAY_AFTER_MS is AWAY (its fighter frozen, the host
## deciding its HP) and has LEFT only after AWAY_GRACE_MS; this phone away (paused, no link) for
## SELF_GRACE_MS has dropped out, a little before the other phone's grace runs out.
const AWAY_AFTER_MS := 3000
const AWAY_GRACE_MS := 90000
const SELF_GRACE_MS := AWAY_GRACE_MS - 1500
## What a phone says while its match loads (keep-alive, the direct link's offer): heard from an
## AWAY phone, these do not bring its fighter back (its arena is not up to report it yet).
const LOAD_KINDS := ["ka", "dh", "dc"]
const AWAY_RECONNECT_MS := 60000   # the app away (paused, a frozen frame) this long: its link is made new
const LOAD_KEEP_MS := 30000    # a new session's keep-alives while its arena loads stop after this
## A match loading (the scene change, the loading overlay) and the first seconds after its arena
## listens freeze the game while shaders compile (8 s on a phone's first load): a frame gap then is
## the load, not this phone away (only an app pause still counts), and the other phone, whose
## keep-alives said it was loading, is waited for this much longer than SILENCE_MS.
const LOAD_STALL_MS := 6000
const PEER_PING_S := 2.0      # encrypted room ping in a match: the round trip to the other phone (peer_rtt)
const VOICE_HOLD_MS := 60     # a voice frame for the relay waits at most this long for this phone's next state (_hold_voice)
const STATE_IDLE_MS := 250     # a state that did not change goes out this often (it is sent twice, then skipped)
const MAX_MESSAGE := 4096
## An MQTT packet longer than this (no message of the game comes near: MAX_MESSAGE and a topic) is
## dropped as its bytes come, never kept whole: any player can publish on the shared topics, and a
## packet's length field can say up to 256 MB.
const MAX_PACKET_IN := 16384
## Players in the lobby list at once who are nobody to this phone yet. Friends, the group's members,
## players asked to be friends and recent opponents come on top of it (their own lists bound them):
## no crowd of strangers, real or made up, pushes them out (_peer_room).
const MAX_PEERS := 40
## A lobby announce is SIGNED by the key its id is the hash of (hello_text) and carries its time
## ("ts", unix ms). One whose time is further than this from this phone's clock is not taken (a
## recorded announce cannot be played again later than that), and for a listed player only a newer
## one than the last. Signatures are checked HELLO_PER_FRAME a frame, listed players and friends
## first, out of two short queues (HELLO_QUEUE_MAX each): a flood of made-up announces costs a
## bounded time and no memory, and lists nobody.
const HELLO_WINDOW_MS := 600000
const HELLO_PER_FRAME := 3
const HELLO_QUEUE_MAX := 48
const INBOX_RATE := 4.0        # inbox messages handled per second (each invite costs an RSA decrypt)
## The inbox's budgets per class and per known player (_inbox_take): the kinds with a class budget
## of their own (the bucket's key), and the rates (a second) and bursts. Friend requests have the
## larger burst: the relay hands every one waiting for this phone over at once on connecting (one
## left over waits there for the next connection).
const INBOX_CLASS := {"inv": "in-ci", "tinv": "in-ci", "ginv": "in-ci", "frq": "in-cf", "fra": "in-cf"}
const INBOX_CLASS_RATE := 2.0
const INBOX_CLASS_BURST := {"in-ci": 6.0, "in-cf": 12.0}
const INBOX_OWN_RATE := 2.0
const INBOX_OWN_BURST := 6.0
const JOIN_TIMEOUT_MS := 15000 # a custom-room join attempt gives up after this
const ANSWER_WAIT_MS := 1200   # a room answer without a signature waits this long for a signed one (join_room)
const ROOM_SIGNED := ["groster", "gkick", "gend", "gstart"]   # what only a room's host may say: it signs them (_group_send)
const REJOIN_TIMEOUT_MS := 60000   # back from a room's match: its host is waited for this long (room_resume)
const HELD_GAP_MS := 20000     # a join its host holds ("rwait": the room's match or results) gives up this long after its last one
const AWAY_ASKERS := 16        # the players a host away in its room's match tells when the room will not open again (rend)
const AWAY_NEW := 4            # ... of them not in the room at its START (the first ones whose key loads): the rest are not answered
const MAX_QUEUED := 32         # room events kept for the arena while it loads (queue)
const ROOM_RULES := {"rounds": 5, "ammo": false, "walls": false, "frags": false}
## This phone's card is published again (its "last seen") this often while online, and at the first
## connection of a run; not at every connection (each one a write the relay stores).
const CARD_REFRESH_S := 7200.0
const CARD_MAX_AGE_S := 60 * 86400         # cards not refreshed for 60 days are not listed
const REQUEST_MAX_AGE_S := 30 * 86400      # waiting friend requests and answers older than this are dropped
## The relay's own retention, as the Privacy Notice gives it (Login.privacy_sections): its hourly
## alarm deletes every kept message (a card, a room card, a friend request, an answer, a chat line)
## once it is this many days old, a chat line sooner (the server's chat_keep_h, at most a week), and
## everything of an account the server closed (server/relay: KEEP_MAX, CHAT_KEEP_MAX; the login
## check reads KEEP_MAX from the relay's source and fails when it is not this). The ages above are
## the games' own limits, for whatever a relay keeps longer.
const RELAY_KEEP_DAYS := 7
const MAX_DIRECTORY := 400
const CARDS_PER_FRAME := 6                 # signature checks per frame
const CARD_LEVEL_MAX := 999                # a card's level is shown as 1..999
const CARD_FIELD_MAX := 64                 # longest avatar, banner or signature text a card may carry
const CARD_CHANGE_S := 1.5                 # a changed card goes out this long after the change

var state_interval := 0.05     # seconds between state packets (20 a second)
var relay_rtt := -1            # ms, round trip to the relay (an own announce's echo, a PINGREQ), -1 until measured on this connection
var peer_rtt := -1             # ms, round trip to the other phone in a match (room ping), -1 until it answered
var last_state_sent_ms := -1   # the sender's clock on the state just received (-1: an older build sent none)
var my_id := ""                # hash of this phone's public key (set once the key exists)
var peers := {}                # id -> {"name", "bundle", "pk", "seen"}
var in_session := false
var is_host := false
var opponent := {}             # {"id", "name", "bundle"}
var queue: Array = []
var status := ""               # "preparing", "connecting", "online", "offline"
## Why the relay said no to this phone (CONNACK 5), "" when it did not: "hello" (no account yet: the
## server's hello comes first), "full" (SERVER IS FULL), "closed" (the account is closed), "refused".
var relay_refused := ""
var session_rules := {}        # the custom room's rules for this session ({} = a plain duel)
## Friend requests to answer and the ones this phone sent live in the (signed) profile, so they
## survive a restart: id -> {"name", "t"}.
var friend_requests: Dictionary:
	get:
		return Game.profile.friend_in
## id -> {"name", "bundle", "pk", "ts", "v", "avatar", "banner", "level", "signature"}: every player
## with a card (ALL PLAYERS); a v1 card has v 1, the emblem, the default banner, level 0 (unknown)
## and no signature.
var directory := {}
var room_code := ""            # custom room this phone hosts: 6 digits ("" = none)
var room_pin := ""             # its password (digits)
var room_public := false       # it is listed for every player online (its card: scripts/net_rooms.gd)
## The PAID CUSTOM challenge of the room this phone hosts: its id on the game's server ("" = a free
## room; ServerApi.create_challenge). Set by the lobby once the room is open, cleared with the room
## (close_room): a paid room that closes before its START is called off on the server (ServerApi.follow_paid).
var room_tid := ""
var _reserved_code := ""       # a room ID drawn ahead (reserve_room_code): open_room takes it in any build
var _rooms_wants := {}         # who wants the public room cards (the CUSTOM ROOM pages, SELECT MODE): start_rooms
var _rooms_sub_ms := -100000   # when the room cards were last asked for (what comes right after is the relay's kept copy)
var _room_card_ts := 0         # this phone's last room card's time: each new card is at least a second later
var _room_card_code := ""      # the room ID of the card this phone has on the relay ("" = none): its closing card names it
var _room_card_body := PackedByteArray()   # ... and that card as it went out (said again when someone else clears it)
var _ans_sig := {}             # joiner id -> [the answer's signed text, its signature]: the same answer is signed once
var room_again := {}           # the room this phone played a match from, to come back to: room_keep / room_resume
var _host_reopens := false     # the joined room's host opens it again after its match (its roster's "ra")
var _left_room := {}           # the room this phone was just put out of: {"j": its join, "ok", "ms"} (room_keep)
var room_rules := {}
var _gchat_ms := 0             # when this phone last sent a TEAM / ROOM chat line
var joined_rules := {}         # the rules of the room this phone joined (its host's roster: RoomRules.text)
var joined_public := -1        # whether the room this phone joined is listed (its host's roster "pb": 1 / 0; -1 unknown)
var room_guest := {}           # {"id", "name"}: who joined it with the right password
var join_state := ""           # custom room this phone joins: "", "asking", "in", "wrong", "full", "none"
var room_notice := ""          # why this phone is out of the room it joined (KICK, closed, host gone): the lobby says it once
var _room_kicked := {}         # ids this host KICKed from its room: never let in again while it is open
var _fail_n := 0               # failed or short links in a row (retry_delay)
var _up_ms := -1               # when the relay last took this phone (CONNACK 0; -1: not on this link)
var _want_ms := -1             # when this phone first wanted the relay while its server's hello had not answered
var _refused_ms := 0           # when the relay last said no (relay_refused)
var _ws: WebSocketPeer
var _out_q: Array[PackedByteArray] = []   # packets waiting for the wire (_flush)
var _out_tokens := SEND_BURST
var _out_ms := 0               # when the tokens were last counted
var _flush_due := false        # a _flush is called for (deferred: once a frame)
var _bye_after_flush := false  # the link closes once the queue is out (DELETE MY DATA)
var _wire_n := 0               # packets put on the wire on this link
var _probe_n := 0              # ... up to the PINGREQ waiting for its answer
var _heard_n := 0              # ... known to have reached the relay (up to the last PINGREQ answered)
var _probe_ms := -100000       # when the last PINGREQ rode with what went out (_flush)
var relay_stall_drops := 0     # states, bots and voice frames dropped while the link stalled (tests)
## The subscriptions the relay holds for this link (filter -> true): MAX_SUBS at most.
var _subs := {}
var _echo_ts := 0              # the time ("ts") of this phone's own announce on its way back (0: none)
var _echo_ms := 0              # ... when it went out: its echo times relay_rtt
var _rtt_ms := -100000         # when relay_rtt was last measured
var _rtt_want_ms := -100000    # when the ping chip last asked for it (want_rtt)
var _lobby_heard_ms := -1000000   # when another phone's announce last came (presence then goes on)
var _announce_due := false     # an announce goes out when _announce_t runs out, whoever is there
var _reply_owed := false       # a player new here (or back with an empty list) waits for this phone's announce
var _announced_who := ""       # the name and outfit the last announce said
var _connected := false        # CONNACK received
var _sent_connect := false
var _rx := PackedByteArray()
var _rx_skip := 0              # bytes of an oversized packet (MAX_PACKET_IN) still to drop as they come
var _pid := 0
var _announce_t := 0.0
var _retry_t := 0.0
var _connect_t := 0.0
var _want_lobby := false
var _key: CryptoKey            # this phone's RSA key (made once per run, off the main thread)
var _pk_pem := ""
var _keygen := -1
var _keygen_out: Array = []
var _made: CryptoKey = null    # a first run's new key, used once the restore look-up is over (_settle_identity)
## This phone's copy of its progress on the game's server, for a reinstall (scripts/device_restore.gd).
var restore := DeviceRestore.new()
var _room := ""
var _aes := PackedByteArray()
var _mac := PackedByteArray()
var _seq := 0
var _their_seq := -1
var _join_t := 0.0
var _announced_im := false     # the "im" (in a match) flag of this phone's last lobby announce
var _outgoing := {}            # {"id", "name", "bundle", "room", "aes", "mac", "t", "quick", "took": its "acc" came}
var _incoming := {}            # {"id", "name", "bundle", "room", "aes", "mac", "t"}
var _last_heard := 0
var _last_live := 0             # the last message from the other phone that its arena is up (LOAD_KINDS aside)
var _inbox_budget := 8.0
var _crypto := Crypto.new()
var _dir_wants := {}           # who wants the player cards (the ONLINE window, PROFILE): listened to while any does
var _dir_queue: Array = []     # cards waiting for their signature check
var _hi_known: Array = []      # lobby announces waiting for theirs: of listed players, friends, the group's members
var _hi_new: Array = []        # ... and of players new to this phone
var _hello_signers := {}       # friends whose announce came signed while this phone ran (id -> true)
var _hello_ts := 0             # the time of this phone's last announce: each one is later (unix ms)
var _card_t := 0.0             # seconds until this phone's card is published again
var _card_sig := ""            # what the card last published shows (card_key)
var _card_ts := 0              # its time: each new card is at least a second later (others keep the newest)
var _join := {}                # {"code", "key", "t", "ask_t"}: the custom-room join in progress
var last_end_reason := ""      # why the last session ended: "left" or "connection lost"
var _last_rx_ms := 0           # when the relay last sent this phone anything (its own echoes too)
var _frame_ms := -1            # when _process last ran (the tick clock; -1 before the first frame)
var _paused_unix := 0.0        # wall-clock time the app was paused (the tick clock stops in sleep)
var _away_wall_ms := 0         # how long the last pause lasted by the wall clock, once resumed
var _absent := false           # in a match: this phone is away from it (paused, no link) since _absent_ms
var _absent_ms := 0            # (tick clock; it may be below 0 for an absence that began before the app did)
var _rejoin := false           # back from an absence: the arena waits for the other phone's "sync"
var _away_ids := {}            # match players taken for AWAY now (id -> true)
var _back_ms := 0              # when this phone, absent, heard the match again (the "sync" is waited for a while)
const REJOIN_WAIT_MS := 6000   # back in a match, states wait this long at most for the other phone's "sync"
var _grace_override := 0       # LW_AWAY_GRACE_MS (checks only, never in a release build): grace_ms()
## Rejoining after the app was closed (see "the session file" below). A file of another version
## is deleted unread: version 1 (game 1.6.2) kept the file on the results screen, so it could hold
## a match that was already decided and recorded.
const RESUME_V := 2
const SEQ_RESERVE := 2000      # the counter the file keeps runs this far ahead of the one in use
const RESUME_SAVE_MS := 3000   # the file's "last in the match" time is this fresh at worst
var resumed := false           # this session was entered again from the file after a restart
var session_paid := false      # ... and the file says it is a PAID CUSTOM room's match (paid_match)
var session_strangers := true  # ... and whether the server let its direct path go to non-friends then (direct_peer_ok)
var resume_note := {}          # the arena's note on the match: {"counted", "mine", "theirs", "mode"} (note_match)
var _seq_kept := 0             # the counter the file holds: this phone's counter stays below it
var _resume_save_ms := -100000 # when the file was last written (the tick clock)
var _in_match_unix := 0.0      # the wall-clock time this phone was last in its match (present)
var _resume_emit := false      # a session entered from the file: session_started once the relay is up
var _resume_wait := false      # ... and its arena waits for the other phone's "sync" however long it takes (the grace ends it)
## A session entered from the file that ended before its arena was up: what the lobby (or the
## arena that found it gone) says about it, [title, text], or [] (LEAVE MATCH: nothing to say).
var rejoin_notice: Array = []
var _resume_off := false       # this session's result is in the profile: no file for it any more (match_recorded)
var _accept_ms := 0            # when this phone accepted a challenge whose room handshake is pending
var _session_ms := 0           # when the session started
var _listen_ms := -1           # when this session's arena began listening (-1: loading, or none)
var _peer_ka_ms := -100000     # when the other phone's last loading keep-alive came
var _keep_t := 0.0             # s until the next keep-alive while the arena loads
var _pingreq_ms := 0           # when the PINGREQ waiting for its PINGRESP went out (0: none)
var _peer_ping_t := 0.0        # s until the next room ping
var _peer_pings := {}          # room ping number -> when it went out (the last few)
var _ping_n := 0
var _pong_budget := 3.0        # room pings answered (a flood of them is not answered in kind)
var _last_state: Array = []    # the state last sent, and how often in a row (send_state skips repeats)
var _same_n := 0
var _state_ms := 0
var _chat_in := [2.0, 0]       # the opponent's chat lines: [tokens, ms] (NetChat.RATE_S)
var _chat_out_ms := 0          # when this phone last sent one
var _voice_in := [10.0, 0]     # the opponent's voice frames: [tokens, ms]
var _gv_topic := ""            # the group's voice topic listened to now ("" none: _sync_group_voice)
## GROUP voice (`_vk_*`): each phone seals its GROUP frames under a key of its own, which it gives
## only to its teammates (RSA, to each one's public key), so the other team, which holds the
## match's or the room's keys too, cannot hear them. A new key when a teammate stops being one.
var _vk := {}                  # this phone's: {"aes", "mac", "raw", "ch", "mates": {id}, "given": {id}}
var _vkeys := {}               # sender id -> {"aes", "mac", "ch"}: the GROUP keys teammates gave this phone
var _vpks := {}                # id -> public key (PEM) announced in the voice channel ("vp")
var _fchat_ms := 0             # when this phone last sent a friend a chat message
## The match's direct UDP path (NetDirect, DIRECT CONNECTION): null while off or outside a match.
## The state goes over it while it works both ways; everything else stays on the relay.
var direct: NetDirect = null
var _direct_peer := false      # the other phone can go direct too (its "dh" or "dc" came)
var _direct_sent := false      # this phone's candidates went out (for the current gathering)
var _direct_hello_n := 0
var _direct_hello_t := 0.0
var _direct_voice := false     # the other phone takes voice over the direct path ("v": 2 in its "dh" / "dc"; not 1.9.1)
var _state_in_t := -1          # sender's clock on the newest state taken (either path): older ones are dropped
var relay_states_out := 0      # states sent through the relay this session (tests)
var relay_states_in := 0       # states taken from the relay this session (tests)
## An all-human match's direct paths (DIRECT CONNECTION): one NetDirect per other member (a pair),
## member id -> NetDirect, at most PAIRS_MAX; _pair_meta: id -> {"peer", "sent", "hn", "ht"} (that
## member said hello or sent candidates; ours went out; hellos sent; s to the next).
const PAIRS_MAX := 7
var _pairs := {}
var _pair_meta := {}
var pair_states_in := 0        # states taken from the pairs this session (tests)
var state_counts := {}         # member id -> [states taken from the relay, from its pair] this session (tests)
var relay_voice_out := 0       # voice frames sent through the relay this session (tests)
var _voice_held := {}          # a voice frame for the relay that waits for this phone's next state (_hold_voice), {} if none
var _voice_held_ms := 0
## Map markers (HudNet's MARKER button): id (this phone: my_id) -> {"p": Vector3, "t": ms}, one live
## marker per player for MARKER_MS; this phone places at most one per MARKER_EVERY_MS.
const MARKER_MS := 15000
const MARKER_EVERY_MS := 2000
const MARKER_MAX_M := 80.0
var markers := {}
var _marker_out_ms := -100000
var seeking := false           # QUICK MATCH searching: listening to SEEK_TOPIC (NetMatch)
var quick_seen := {}           # id -> ms: seekers this search saw (only their quick challenge is taken)
## DUO / SQUAD over this 1 vs 1 session: the team of the session a team invite ("tinv") started, on
## both phones ({"size": 2 | 4, "coop": bool}: coop = both players on one team against bots, else
## each with bot teammates against the other), {} for a 1 vs 1. Set when the invite goes out or is
## accepted, cleared when it is called off and by end_session. seek_team: the size the team search
## runs for (0: none, or the 1 vs 1 QUICK MATCH search).
var session_team := {}
var seek_team := 0
## PLAY AGAIN TOGETHER / a team REMATCH asked for on the results (ResultsScreen): {"id", "size",
## "coop"} while this player wants another team match with exactly that player, {} otherwise. The
## results screen sets it on its tap and clears it when it gives up or closes. While it is set, that
## player's fresh (not quick) team invite with that size and coop is shown to the results screen
## (which takes it at once), friend or not (play_again_wanted, _on_team_invite).
var play_again := {}
const QUICK_SEEN_MAX := 64     # seekers remembered by a search (a flood of made-up ids cannot grow it)
## A QUICK MATCH challenge is answered by the other phone itself (it is searching too): one not
## answered this long has failed (a friend's challenge waits INVITE_TIMEOUT_MS for a person).
const QUICK_TIMEOUT_MS := 5000
## The signed search messages' kinds ("t"). Builds up to 1.11.0 say "seek" / "gseek" unsigned and
## would take this build's ones for their own kind (count their players as found, challenge them,
## and never get a match with them): under another name they do not hear them at all, as this
## build does not hear theirs. The two kinds search side by side. The 3 is the gun numbers'
## (Weapons.NUMBERS_V 2): builds up to 1.13.0 search as "seek2" / "gseek2" with the numbers before,
## and as a hit is worked out on the shooter's phone and its armour on the target's, a match
## between the two would play neither's numbers: they never find each other.
const SEEK_KIND := "seek3"
const GSEEK_KIND := "gseek3"
var invite_unanswered := false # the last challenge that failed got no answer at all (false: it was declined)
var numbers_clash := ""        # who has a build with other gun numbers (same_numbers): no match; the lobby says it once
var _seek_c := ""              # this search's word (as "gseek"'s "c": MM_NONCE_S), the one before, when it changed
var _seek_c0 := ""
var _seek_c_ms := 0
var _seek_ts := 0              # the time of this phone's last "seek" (unix ms, each one later)
var _seek_heard := {}          # id -> {"ts": its last "seek"'s time, "c": its word, "pk": its key, "ms0": when first heard}
const SEEK_UNLISTED_MS := 8000 # a seeker heard this long and not listed is challenged with its "seek"'s key (_challenge_target)

## GROUPS (design/GROUPS.txt): up to GROUP_MAX players in the lobby, one of them the LEADER, in the
## group's own end-to-end encrypted room ROOT/g/<gid> (the match room's packets with the group's
## keys, a counter per sender). `group` is {} or {"gid", "leader", "members": [{"id", "name",
## "bundle", "team", "slot"}] (leader first, join order; NetGroup's slots), "status" ("joining",
## "idle", "searching", "starting", "in_match"), "mode", "size"}; only the leader's "groster" is
## the truth for the others. search_found / search_needed: the humans gathered for the match the
## leader's START searches for (0 needed: no search). An all-human match (session_multi) is a
## session in which every member sends: session_roster [{"slot", "id", "name", "bundle", "team"}]
## in slot order, session_host_id the phone that referees (the leader that started it).
const GROUP_MAX := NetGroup.MAX
const GROUP_BEAT_S := 3.0             # the leader's roster and each member's beat
const GROUP_TIMEOUT_MS := 12000       # a member (or the leader) silent this long has left the group
## Between phones of this version (each group message of theirs says "bt"): the beat every
## GROUP_SLOW_BEAT_S, and silent GROUP_SLOW_TIMEOUT_MS has left (a phone leaving says so at once:
## "gleave", "gend"; one gone without a word is noticed that much later). A phone watched by an
## older one (the leader by any older member, a member by an older leader) beats GROUP_BEAT_S.
const GROUP_SLOW_BEAT_S := 10.0
const GROUP_SLOW_TIMEOUT_MS := 35000
const GROUP_RATE := 6.0               # group room messages taken per second and sender (burst 12)
const MULTI_RATE := 120.0             # match room messages taken per second and member (states, events)
var group := {}
var search_found := 0
var search_needed := 0
var session_multi := false
var session_roster: Array = []
var session_host_id := ""
var _grp := {}                 # the group's keys and bookkeeping: gid, aes, mac, seq, their, seen, invited, ...
var _ginv := {}                # the group invite waiting here: {"id", "name", "bundle", "gid", "room", "aes", "mac", "size", "t"}
var _multi := {}               # the all-human match: ids (id -> slot), seq, heard, ka, joined, left, state_t, t0
var _buckets := {}             # token buckets per sender (group and match rooms): key -> [tokens, ms]
const BUCKETS_MAX := 512


func _ready() -> void:
	name = "Cloud"
	process_mode = Node.PROCESS_MODE_ALWAYS
	NetVoice.hub()                   # (it plays the players' voice_from and sends the microphone's)
	if not OS.has_feature("template") and OS.get_environment("LW_AWAY_GRACE_MS").is_valid_int():
		_grace_override = maxi(int(OS.get_environment("LW_AWAY_GRACE_MS")), AWAY_AFTER_MS + 2000)    # tests only


func configured() -> bool:
	return true


## The relay this run talks to (relay_url_for; an exported build does not even read LW_MQTT_URL).
static func relay_url() -> String:
	var exported := OS.has_feature("template")
	return relay_url_for(exported, "" if exported else OS.get_environment("LW_MQTT_URL"))


## The relay for a run: an exported build (every APK: the OS feature "template") RELAY_URL, whatever
## `env` says; any other run `env` (LW_MQTT_URL: the checks' local relay, or a closed port that keeps a
## check offline) or, when that names none, DEAD_RELAY_URL. So a local run never contacts the live
## relay by accident: one meant for it sets LW_MQTT_URL to it on purpose.
static func relay_url_for(exported: bool, env: String) -> String:
	return RELAY_URL if exported else (env if env != "" else DEAD_RELAY_URL)


# ---------------------------------------------------------------- connection

func start_lobby() -> void:
	_want_lobby = true
	if _key == null:
		if _begin_identity():
			_connect()
	else:
		_connect()
		if _connected:
			_subscribe(ROOT + "/lobby")
			_announce_soon(0.0)


## Leaves the lobby: a signed "bye" takes this phone off the others' lists at once; the link closes
## when nothing else of this phone's needs it.
func stop_lobby() -> void:
	if _connected and _want_lobby:
		_say_bye()
	_want_lobby = false
	peers.clear()
	_hi_known.clear()
	_hi_new.clear()
	if _connected:
		_unsubscribe(ROOT + "/lobby")
	if not in_session and _outgoing.is_empty() and _room == "" and _grp.is_empty() and _ws != null:
		_send_packet(PackedByteArray([0xE0, 0x00]))
		_flush(true)
		_ws.close()
		_ws = null
		_connected = false
		_link_reset()


func _make_key() -> void:
	_keygen_out.append(Crypto.new().generate_rsa(2048))     # appended once; read on the main thread


## Loads this phone's key, or starts making it (the first profile setup shows the player ID): my_id
## is set once the key exists; start_lobby() later reuses it. Nothing goes online but, on a first
## run, the restore look-up (_begin_identity).
func prepare_identity() -> void:
	if _key == null:
		_begin_identity()


## Loads this phone's key (true: it is there now), or starts making a new one on a worker thread. A new
## key means a first run (an install, or after DELETE MY DATA): meanwhile the game's server is asked for
## this phone's restore copy (DeviceRestore), and the key is used once that look-up is over
## (_settle_identity, in _process).
func _begin_identity() -> bool:
	if _key != null:
		return true
	if _keygen != -1 or _made != null or restore.busy():
		return false
	var saved := CryptoKey.new()
	if FileAccess.file_exists(_key_path()) and saved.load(_key_path()) == OK:
		_use_key(saved)
		return true
	status = "preparing"
	_keygen = WorkerThreadPool.add_task(_make_key)
	restore.begin_lookup(self)
	return false


## The first run's key is settled once the restore look-up is over: saved and used as before, and a
## copy the look-up opened gives the profile its progress (DeviceRestore.apply: the name and the look
## too while the login has not made the profile yet; the copy never holds a key). Then online.
func _settle_identity() -> void:
	var back := restore.take_copy()
	_use_key(_made)
	_made = null
	_key.save(_key_path())
	if not back.is_empty():
		DeviceRestore.apply(back, Game.profile, not bool(Game.profile.get("guest_ok", false)))
		Game.save_profile()
	restore.settled(my_id, back)
	if not back.is_empty():
		progress_back()
	if _want_lobby:
		_connect()


## Each frame: a key made on the worker thread, the restore look-up and saves (DeviceRestore.tick),
## and the first run's key settled once both are over.
func _tick_identity(delta: float) -> void:
	if _keygen != -1 and not _keygen_out.is_empty():
		WorkerThreadPool.wait_for_task_completion(_keygen)
		_keygen = -1
		if _key == null:
			_made = _keygen_out[0]       # (used once the restore look-up is over: _settle_identity)
		_keygen_out.clear()
	restore.tick(delta, self)
	if _key == null and _made != null and not restore.busy():
		_settle_identity()


## Progress came back from this phone's restore copy (DeviceRestore): a lobby on screen opens again
## with it (its level; WELCOME BACK once).
func progress_back() -> void:
	if is_inside_tree() and get_tree().current_scene is Lobby:
		Game.goto_lobby.call_deferred()


## The phone keeps its key, so its id (and the friend code friends know it by) stays the same.
## Local test runs share one data folder: each role (LW_NET_ROLE) keeps its own.
static func _key_path() -> String:
	var role := OS.get_environment("LW_NET_ROLE") if not OS.has_feature("template") else ""
	return "user://net_identity%s.key" % ("_" + role if role != "" else "")


func _use_key(k: CryptoKey) -> void:
	_key = k
	_pk_pem = _key.save_to_string(true)
	my_id = _pk_pem.sha256_text().left(32)
	if not key_text_ok(_pk_pem):
		key_texts_strict = false     # (see key_text_ok: never stricter than this phone's own key)


## The short code a player is known by (the start of the id).
static func friend_code(id: String) -> String:
	return id.left(8).to_upper()


## Opens the link to the relay, when none is open and this phone may log in now (login_ready: the
## game's server made its account first); otherwise the next try waits (_retry_t, in _process).
func _connect() -> void:
	if _ws != null or _key == null:
		return
	var now := Time.get_ticks_msec()
	if Server.full or Server.closed:
		relay_refused = refusal(Server.full, true, true, Server.account_blocked)     # (the relay takes none: offline_line says why)
		status = "offline"
		_retry_t = REFUSED_RETRY_S
		return
	if _want_ms < 0:
		_want_ms = now
	if not login_ready(Server.hello_ok, now - _want_ms, relay_url() != RELAY_URL):
		status = "connecting"
		_retry_t = 0.25                  # (asked again soon: the hello's answer opens the way)
		return
	_ws = WebSocketPeer.new()
	_ws.supported_protocols = PackedStringArray(["mqtt"])
	_ws.inbound_buffer_size = 1 << 20      # (the relay hands over every kept card at once when the ONLINE list opens)
	_ws.outbound_buffer_size = 1 << 18
	_ws.heartbeat_interval = HEARTBEAT_S
	_rx.clear()
	_rx_skip = 0
	_connected = false
	_sent_connect = false
	_connect_t = 0.0
	_last_rx_ms = now
	_link_reset()
	relay_rtt = -1
	if _ws.connect_to_url(relay_url()) != OK:
		_ws = null
		_link_failed()
		return
	status = "connecting"


## Whether to log in to the relay now: it takes only accounts the game's server made (at their first
## hello), so once that hello answered (hello_ok); before it did, only after HELLO_WAIT_MS of waiting
## (waited_ms: the server may be down while an account from an earlier run exists), and at once with
## a test relay (checks: no server of their own; tests/mqtt_mock.gd checks the login's form).
static func login_ready(hello_ok: bool, waited_ms: int, test_relay: bool) -> bool:
	return hello_ok or test_relay or waited_ms >= HELLO_WAIT_MS


## The wait (s) before the n-th try in a row (n >= 1) to connect: RETRY_MIN_S, twice that each further
## time up to RETRY_MAX_S (RETRY_MATCH_S in a match), and +-RETRY_JITTER of it at random (r: 0..1).
static func retry_delay(n: int, in_match: bool, r: float) -> float:
	var wait := minf(RETRY_MIN_S * pow(2.0, clampi(n - 1, 0, 16)), RETRY_MATCH_S if in_match else RETRY_MAX_S)
	return wait * (1.0 + RETRY_JITTER * (2.0 * clampf(r, 0.0, 1.0) - 1.0))


## A link that could not be opened, was closed, never answered or went dead: the next try after
## retry_delay. One that broke within STABLE_MS of the relay taking it counts as a failure too, so
## a link the relay keeps cutting is never tried again in a tight loop.
func _link_failed(now := Time.get_ticks_msec()) -> void:
	if _up_ms >= 0 and now - _up_ms >= STABLE_MS:
		_fail_n = 1                      # (a good link broke: the first, short wait)
	else:
		_fail_n += 1
	_up_ms = -1
	_retry_t = retry_delay(_fail_n, in_session, randf())
	status = "offline"


## What a link holds on the relay's side and on its way there, forgotten with it.
func _link_reset() -> void:
	_subs.clear()
	_out_q.clear()
	_out_tokens = SEND_BURST
	_out_ms = Time.get_ticks_msec()
	_bye_after_flush = false
	_echo_ts = 0
	_pingreq_ms = 0
	_wire_n = 0
	_probe_n = 0
	_heard_n = 0
	_probe_ms = -100000


## The relay said no (CONNACK 5; it closes the link). Why, from what the game's server said
## (relay_refused), and when to ask again: no account yet ("hello": the server's hello first, then
## the relay at once, _process; a server that does not answer: after a growing wait); SERVER IS FULL
## or a closed account ("full", "closed"): not this run (the lobby says why: offline_line); an
## account the server knows ("refused": a clock more than 12 h off before the server's clock was
## known, a passing fault): REFUSED_RETRY_S later at the soonest.
func _on_refused() -> void:
	relay_refused = refusal(Server.full, Server.closed, Server.hello_ok, Server.account_blocked)
	_refused_ms = Time.get_ticks_msec()
	_fail_n += 1
	_up_ms = -1
	match relay_refused:
		"hello":
			_retry_t = maxf(retry_delay(_fail_n, false, randf()), 30.0)
			Server.hello()
		"refused":
			_retry_t = REFUSED_RETRY_S * (1.0 + RETRY_JITTER * randf())
		_:
			_retry_t = REFUSED_RETRY_S
	_connected = false
	status = "offline"
	if _ws != null:
		_ws.close()
	_ws = null
	_link_reset()


## Whether a link that closed was the relay refusing the login: closed cleanly (a close frame with
## 1000) after this phone's CONNECT and before any CONNACK came through. The relay (and the checks'
## test relay) sends CONNACK 5 and closes at once; both arrive together, and the WebSocket keeps
## nothing of what came with a close (STATE_CLOSED, no packet to read), so the close is all this
## phone sees of a refusal. Any other close is a link that failed: no close frame (-1: the network
## went away), the relay's host going away (1001, 1006, 1011), or one after the CONNACK.
static func closed_as_refused(connected: bool, sent_connect: bool, close_code: int) -> bool:
	return not connected and sent_connect and close_code == 1000


## Why the relay refused this phone, from the game's server: "full", "closed", "blocked" (closed by
## the admin panel's BLOCK: ServerApi asks again now and then), "hello" (no answer to its hello yet:
## the account may not exist) or "refused".
static func refusal(full: bool, closed: bool, hello_ok: bool, blocked := false) -> String:
	if full:
		return "full"
	if closed:
		return "blocked" if blocked else "closed"
	return "refused" if hello_ok else "hello"


## The ONLINE window's line while this phone is not online: what it waits for, in the player's words.
func offline_line() -> String:
	if status == "preparing":
		return "GETTING READY..."
	if status == "connecting":
		return "CONNECTING..."
	match relay_refused:
		"full":
			return "SERVER IS FULL: ONLINE PLAY NEEDS A SPOT. PLAY WITHOUT INTERNET STILL WORKS"
		"closed":
			return "THIS ACCOUNT MOVED TO ANOTHER PHONE: NO ONLINE PLAY HERE. PLAY WITHOUT INTERNET STILL WORKS"
		"blocked":
			return "THIS ACCOUNT IS BLOCKED: NO ONLINE PLAY. PLAY WITHOUT INTERNET STILL WORKS"
		"hello", "refused":
			return "THE GAME'S SERVER HAS NOT LET THIS PHONE IN YET: RETRYING..."
	return "NO INTERNET: RETRYING... OR TAP PLAY WITHOUT INTERNET"


## Drops a link that went dead without closing and connects again (_link_failed); a match going on
## goes on (its room is subscribed again on the CONNACK, keys and counters kept): this phone is away
## from it meanwhile (_note_absent).
func _reconnect() -> void:
	if in_session:
		_note_absent(_last_rx_ms)
	if _ws != null:
		_ws.close()
	_ws = null
	_connected = false
	_rx.clear()
	_rx_skip = 0
	_link_failed()
	_link_reset()


## Once a frame (now: the tick clock): how long this phone was gone since the last frame, the gap
## on the tick clock or an app pause measured on the wall clock (the tick clock stops while the
## phone sleeps). Away a while in a match, this phone was absent (_note_absent): it asks for the
## match's state when back. Absent about as long as the other phone waits (self_grace_ms), it is
## this phone that dropped out of the match (the other may have ended it by now): whatever waits in
## its buffer (old states, the other's "bye") must not say otherwise. Away longer than
## AWAY_RECONNECT_MS, its link is made new (a phone network may have dropped it meanwhile).
func _check_away(now: int) -> void:
	var away := now - _frame_ms if _frame_ms >= 0 else 0
	if load_stall(_frame_ms if _frame_ms >= 0 else now):
		away = 0                 # the gap began while the match loaded: the load, not this phone away
	_frame_ms = now
	away = maxi(away, _away_wall_ms)
	_away_wall_ms = 0
	if in_session and away > AWAY_AFTER_MS / 2:
		_note_absent(now - away)
	if in_session and _absent and now - _absent_ms > self_grace_ms():
		end_session("connection lost")
	if away > AWAY_RECONNECT_MS and _ws != null:
		_reconnect()


## How long the other phone waits for a silent one in a match (Lan: SILENCE_MS, its socket closes),
## and how long this phone may be away from one before it has dropped out.
## Checks can shorten that grace (LW_AWAY_GRACE_MS, read only outside a release build) so that an
## absence past it takes seconds; this phone's own grace stays 1.5 s shorter than the other's.
func grace_ms() -> int:
	return _grace_override if _grace_override > 0 else AWAY_GRACE_MS


func self_grace_ms() -> int:
	return grace_ms() - (AWAY_GRACE_MS - SELF_GRACE_MS)


## This phone is away from its match since `since` (tick clock): paused, or its link dropped. Back,
## it rejoins: the arena asks for the match's state ("back") and holds its states until it came.
func _note_absent(since: int) -> void:
	if not in_session:
		return
	_absent_ms = mini(_absent_ms, since) if _absent else since     # (away at least that long)
	_absent = true
	_rejoin = true


## Whether this phone is back from an absence and waits for the other phone's word ("sync").
func rejoining() -> bool:
	return in_session and _rejoin and (_absent or _resume_wait or Time.get_ticks_msec() - _back_ms < REJOIN_WAIT_MS)


## This phone hears its match again (the other phone, or an all-human match's host).
func _present(now: int) -> void:
	if _absent:
		_absent = false
		_back_ms = now


func rejoined() -> void:
	_rejoin = false
	_resume_wait = false


## All-human: the members who left this match (LEFT for the rest of it; after a restart, from the
## session file).
func left_members() -> Array:
	return (_multi.get("left", {}) as Dictionary).keys() if session_multi else []


## Whether that match player is AWAY now (peer_away_changed).
func peer_is_away(id: String) -> bool:
	return _away_ids.has(id)


## A player of this match was heard (away false) or has been silent AWAY_AFTER_MS (true). Only a
## phone that is there itself takes another for away (an absent one hears nobody).
func _set_away(id: String, away: bool) -> void:
	if id == "" or away == _away_ids.has(id) or (away and (_absent or not _arena_listens())):
		return
	if away:
		_away_ids[id] = true
	else:
		_away_ids.erase(id)
	peer_away_changed.emit(id, away)


## A number both phones of this match get, and nobody else (an HMAC of `what` with the room's key):
## the seed of what must come out the same on both (the safe zone's centre each round).
func match_seed(what: String) -> int:
	var d := _crypto.hmac_digest(HashingContext.HASH_SHA256, _mac if not _mac.is_empty() else PackedByteArray([0]),
		(_room + "/" + what).to_utf8_buffer())
	return d.decode_s64(0) if d.size() >= 8 else 0


## The session (re)starts: nobody away.
func _reset_away() -> void:
	_absent = false
	_rejoin = false
	_away_ids.clear()


## Whether a frame gap that began at `since` (the tick clock) is a match loading (LOAD_STALL_MS):
## in a session whose arena did not listen yet, or began listening at most LOAD_STALL_MS before.
func load_stall(since: int) -> bool:
	if not in_session:
		_listen_ms = -1
		return false
	if not _arena_listens():
		_listen_ms = -1
		return true
	if _listen_ms < 0:
		_listen_ms = since           # (it began listening during the frame the gap began after)
	return since - _listen_ms <= LOAD_STALL_MS


## Invites that waited too long: a group invite and a challenge here INVITE_TIMEOUT_MS, a
## challenge sent as long, or QUICK_TIMEOUT_MS when it is a QUICK MATCH one that got no "acc" yet
## (the other phone answers those by itself; once it did, the room handshake has the long wait: a
## slow connection is not a silent seeker); invite_unanswered tells a timeout from a decline.
func _tick_invites(now: int) -> void:
	if not _ginv.is_empty() and now - int(_ginv.t) > INVITE_TIMEOUT_MS:
		_ginv = {}
		group_changed.emit()
	var short := bool(_outgoing.get("quick", false)) and not bool(_outgoing.get("took", false))
	if not _outgoing.is_empty() and not in_session and now - int(_outgoing.t) > (QUICK_TIMEOUT_MS if short else INVITE_TIMEOUT_MS):
		var who := String(_outgoing.name)
		cancel_invite()
		invite_unanswered = true
		invite_answered.emit(false, who)
	if not _incoming.is_empty() and now - int(_incoming.t) > INVITE_TIMEOUT_MS:
		_incoming = {}
		invite_cancelled.emit()


func _notification(what: int) -> void:
	if what == NOTIFICATION_APPLICATION_PAUSED:
		_paused_unix = Time.get_unix_time_from_system()
		NetRooms.hub().away(self)        # (a PUBLIC room hosted here leaves the list while the app sleeps)
		if _connected and _want_lobby:
			_say_bye()                   # (the others take this phone off their lists while it sleeps)
		if _ws != null:
			_flush(true)                 # (now: the next frame comes only when the app is back)
	elif what == NOTIFICATION_APPLICATION_RESUMED and _paused_unix > 0.0:
		_away_wall_ms = maxi(int((Time.get_unix_time_from_system() - _paused_unix) * 1000.0), 0)
		_paused_unix = 0.0
		if _want_lobby:
			_announce_soon(0.0)          # back: listed again by the others at once
		if _ws == null and relay_refused == "":
			_retry_t = minf(_retry_t, 0.5)     # (offline: the network may be back with the app)
	elif what == NOTIFICATION_PREDELETE:
		# Going while a first run's key is still being made (QUIT on the name prompt, the game closed
		# in its first seconds): the job ends first, as it writes into this node. One left running
		# wrote into freed memory, and the app crashed as it closed. The restore's key derivation,
		# a job of the same first run, ends first too (DeviceRestore.end_jobs).
		if _keygen != -1:
			WorkerThreadPool.wait_for_task_completion(_keygen)
			_keygen = -1
		if restore != null:
			restore.end_jobs()


func _process(delta: float) -> void:
	_check_away(Time.get_ticks_msec())       # before anything in the buffer is read
	if in_session and not _absent and _seq_kept > 0:
		_in_match_unix = Time.get_unix_time_from_system()
		if Time.get_ticks_msec() - _resume_save_ms > RESUME_SAVE_MS:
			_save_resume()
	if direct != null:
		_tick_direct(delta)
	if not _pairs.is_empty():
		_tick_pairs(delta)
	_tick_identity(delta)
	if _ws == null:
		if (_want_lobby or in_session) and _key != null:
			if (relay_refused == "hello" and (Server.hello_ok or Server.full or Server.closed)) \
					or (relay_refused == "blocked" and Server.hello_ok and not Server.closed):
				relay_refused = ""
				# (the server answered: the account exists now, the relay again; or there is none,
				# and _connect says so without asking the relay: SERVER IS FULL, a closed account)
				_retry_t = minf(_retry_t, randf_range(0.2, 1.0))
			_retry_t -= delta
			if _retry_t <= 0.0:
				_connect()
		return
	_inbox_budget = minf(_inbox_budget + delta * INBOX_RATE, 8.0)
	_ws.poll()
	var st := _ws.get_ready_state()
	if st == WebSocketPeer.STATE_CLOSED:
		var refused := closed_as_refused(_connected, _sent_connect, _ws.get_close_code())
		_ws = null
		_connected = false
		if in_session:
			_note_absent(_last_rx_ms)        # (the match goes on: this phone connects again, AWAY meanwhile)
		if refused:
			_on_refused()                    # (its CONNACK 5 came with the close: closed_as_refused)
			return
		_link_failed()
		_link_reset()
		return
	if st == WebSocketPeer.STATE_OPEN:
		if not _sent_connect:
			_send_connect()
		var n := 0
		while _ws.get_available_packet_count() > 0 and n < 200:
			n += 1
			_rx.append_array(_ws.get_packet())
		_parse()
		if _ws == null:
			return                       # (the relay said no: _on_refused)
		if not _out_q.is_empty():
			_flush()                     # (what the pace held back last frame)
	_connect_t += delta
	if not _connected and _connect_t > CONNACK_WAIT_S and not _bye_after_flush:
		_ws.close()          # no answer from the relay: a new try after a wait
		_ws = null
		_link_failed()
		_link_reset()
		return
	if not _connected:
		return
	var now0 := Time.get_ticks_msec()
	# A link dead without closing (the network went away, a phone moved from Wi-Fi to mobile data,
	# the relay stalls): in a match nothing at all heard for AWAY_MS (its room is never that quiet:
	# the pings), anywhere an own message (the lobby announce, a PINGREQ) not back in ECHO_WAIT_MS.
	# In a match that is this phone away (it connects again), not the other one leaving. (An idle
	# link that dies says so through the WebSocket's own pings: HEARTBEAT_S.)
	if (in_session and now0 - _last_rx_ms > AWAY_MS) or echo_overdue(now0, _echo_ts, _echo_ms, _pingreq_ms):
		_reconnect()
		return
	if _pingreq_ms == 0 and now0 - _rtt_want_ms < 2000 and now0 - _rtt_ms > RTT_FRESH_MS:
		_send_ping(now0)                 # (the lobby's ping chip is on screen: its number kept fresh)
	_pong_budget = minf(_pong_budget + delta, 3.0)
	_tick_room(delta)
	if not _grp.is_empty():
		_tick_group(delta, Time.get_ticks_msec())
	_sync_group_voice()
	_tick_code(delta, Time.get_ticks_msec())
	if not _mm.is_empty():
		_tick_mm(delta, Time.get_ticks_msec())
	_card_t -= delta
	if card_key(my_card()) != _card_sig:
		_card_t = minf(_card_t, CARD_CHANGE_S)
	if _card_t <= 0.0:
		_publish_card()
	var checked := 0
	while not _dir_queue.is_empty() and checked < CARDS_PER_FRAME:
		checked += 1
		_check_card(_dir_queue.pop_front())
	_tick_hellos()
	if _want_lobby:
		_tick_presence(delta, Time.get_ticks_msec())
	var now := Time.get_ticks_msec()
	var gone := []
	for id in peers:
		if now - int(peers[id].seen) > PEER_TIMEOUT_MS:
			gone.append(id)
	for id in gone:
		peers.erase(id)
	if not gone.is_empty():
		peers_changed.emit()
	# (the other phone said it was loading LOAD_STALL_MS + SILENCE_MS ago at most: its arena's
	# first frames may stall a while longer)
	var wait_ms := grace_ms() + (LOAD_STALL_MS if now - _peer_ka_ms < SILENCE_MS + LOAD_STALL_MS else 0)
	if in_session and session_multi:
		_check_members(now)
	elif in_session:
		# (an AWAY phone stays so while it only says it is loading: LOAD_KINDS)
		var opp := String(opponent.get("id", ""))
		_set_away(opp, now - (_last_live if _away_ids.has(opp) else _last_heard) > AWAY_AFTER_MS)
	if in_session and now - _last_heard > wait_ms:
		end_session("left")
	_tick_invites(now)


## Every frame while connected (now: the tick clock): the room handshake (and how long a challenge
## accepted here may take), the keep-alive while the match loads, the custom-room join.
func _tick_room(delta: float, now := Time.get_ticks_msec()) -> void:
	_tick_held_voice(now)
	if session_multi and _room != "":
		_mk_tick(now)                    # (who sent what in an all-human match: the pair keys)
	if _room != "" and not in_session:
		_join_t -= delta
		if _join_t <= 0.0:
			_join_t = 1.0
			if not (session_multi and is_host):
				_room_send({"k": "join", "wv": Weapons.NUMBERS_V})
		# An all-human match whose members do not all say "join" in time: the host starts with those
		# that did (the others are LEFT at once), a member gives up on a host that never answers.
		if session_multi:
			if now - int(_multi.t0) > JOIN_TIMEOUT_MS:
				if is_host and not (_multi.joined as Dictionary).is_empty():
					_multi_start()
				else:
					_multi_abort()
		# A challenge accepted here whose room handshake never completes (the challenger went
		# away right after): give up, so the popup does not wait for ever.
		elif _accept_ms > 0 and now - _accept_ms > JOIN_TIMEOUT_MS:
			var who := String(opponent.get("name", "PLAYER"))
			_leave_room()
			invite_failed.emit(who)
	elif in_session and not _arena_listens() and now - _session_ms < LOAD_KEEP_MS:
		# The match is loading here (the arena listens once it is up): a keep-alive every second,
		# so the other phone does not take a slow load for leaving.
		_keep_t -= delta
		if _keep_t <= 0.0:
			_keep_t = 1.0
			_room_send({"k": "ka"})
	if in_session and _arena_listens():
		# The round trip to the other phone: a numbered ping it answers at once (NetPing). Only
		# once the arena is up on both: a phone that never gets its match loaded must still fall
		# silent after LOAD_KEEP_MS, so the other one stops waiting for it. In an all-human match
		# the members ping the host and the host pings the members (the first answer counts:
		# builds before 1.9 do not answer the host, which then shows the relay's round trip).
		_peer_ping_t -= delta
		if _peer_ping_t <= 0.0:
			_peer_ping_t = PEER_PING_S
			_ping_n += 1
			_peer_pings[_ping_n] = now
			_peer_pings.erase(_ping_n - 4)
			_room_send({"k": "pi", "i": _ping_n})
	if not _join.is_empty() and not in_session:
		# Asking to join, then (let in) asking again now and then: the host answers while its room
		# is open, so a room that closed or a host that left is noticed (join_state "none"). Seated
		# in the room's group, its own beats tell that (GROUP_TIMEOUT_MS: _room_gone): no asks then.
		var seated := join_state == "in" and in_room() and not bool(_grp.get("joining", false))
		if seated:
			_join.t = now
		_join.ask_t = float(_join.ask_t) - delta
		if _join.ask_t <= 0.0 and join_state in ["asking", "in"] and not seated:
			_join.ask_t = 2.0 if join_state == "asking" else 5.0
			_publish_json(ROOT + "/c/" + String(_join.code), {"t": "ask", "from": my_id, "name": String(Game.profile.name),
				"bundle": String(Game.profile.bundle), "pk": _pk_pem, "mac": _room_tag(_join.key, "ask", my_id), "rv": RoomRules.TEXT_V,
				"an": String(_join.get("an", "")), "hv": 1, "wv": Weapons.NUMBERS_V})
		# (a join its host holds while the room's match runs, "rwait": for as long as the host says so)
		var patience := HELD_GAP_MS if room_held() else (REJOIN_TIMEOUT_MS if room_waiting_host() else JOIN_TIMEOUT_MS)
		if now - int(_join.t) > patience and join_state in ["asking", "in"]:
			join_state = "none"
			room_changed.emit()
		_room_answer_late(now)
	_pump_rooms(now)
	if away_code() != "":
		NetRooms.hub().process(delta, self, now)     # (the room's match: its card says PLAYING, no lobby here to say it)


# ---------------------------------------------------------------- MQTT 3.1.1 (QoS 0)

static func _str(s: String) -> PackedByteArray:
	var b := s.to_utf8_buffer()
	var out := PackedByteArray([(b.size() >> 8) & 0xFF, b.size() & 0xFF])
	out.append_array(b)
	return out


static func _packet(header: int, body: PackedByteArray) -> PackedByteArray:
	var out := PackedByteArray([header])
	var n := body.size()
	while true:
		var byte := n % 128
		n = n / 128
		if n > 0:
			byte |= 0x80
		out.append(byte)
		if n == 0:
			break
	out.append_array(body)
	return out


## A packet for the relay: it waits for the end of the frame (_flush, called once, deferred), where
## everything the frame made goes out as one WebSocket message at the pace the relay allows. A state
## or a hit so still leaves in the frame it was made in.
func _send_packet(p: PackedByteArray) -> void:
	if not _wire_open() or _out_q.size() >= SEND_QUEUE_MAX:
		return
	_out_q.append(p)
	if not _flush_due:
		_flush_due = true
		_flush.call_deferred()


## Puts waiting packets on the wire, as many as the pace allows (SEND_RATE a second, SEND_BURST at
## once: under the relay's RATE_PER_S), in ONE WebSocket message (FLUSH_MAX bytes at most: the rest
## in the next; a SUBSCRIBE ends its message, ends_message). force: all of them now (the app going
## to sleep, the link closing). A message ends with a PINGREQ when one is due (PROBE_MS: relay_stalled).
## at: the time (ms) to count with (tests; default now).
func _flush(force := false, at := -1) -> void:
	_flush_due = false
	if not _wire_open():
		_out_q.clear()
		return
	var now := at if at >= 0 else Time.get_ticks_msec()
	_out_tokens = pace_refill(_out_tokens, now - _out_ms)
	_out_ms = now
	while not _out_q.is_empty() and (force or _out_tokens >= 1.0):
		var msg := PackedByteArray()
		var sub := false
		while not _out_q.is_empty() and (force or _out_tokens >= 1.0) and msg.size() < FLUSH_MAX:
			var p: PackedByteArray = _out_q.pop_front()
			msg.append_array(p)
			_out_tokens -= 1.0
			_wire_n += 1
			if is_pingreq(p):
				_probe_n = _wire_n           # (_send_ping's: its answer says all before it is there)
			if ends_message(p):
				sub = true
				break
		if not sub and _connected and not _bye_after_flush and _pingreq_ms == 0 and now - _probe_ms >= PROBE_MS:
			msg.append_array(PackedByteArray([0xC0, 0x00]))
			_out_tokens -= 1.0
			_wire_n += 1
			_probe_n = _wire_n
			_pingreq_ms = now
			_probe_ms = now
		_wire(msg)
	if _out_q.is_empty() and _bye_after_flush:
		_bye_after_flush = false
		_ws.close()                      # (DELETE MY DATA: everything said, the DISCONNECT last)


## Whether a packet is the last of the WebSocket message it goes out in: a SUBSCRIBE. The relay
## answers it and then sends the filter's retained messages, and a fault there would end its
## handling of the whole message: whatever came after the SUBSCRIBE in it would be lost. (The relay's
## first version looked retained messages up with a LIKE pattern, which SQLite there takes up to 50
## bytes: once it kept any message it faulted on every filter longer than 49 bytes before its first
## wildcard, an inbox u/, the waiting fr / fa / fm, a match room r/, a group g/, this phone's own
## rm/<id>, and the waiting messages never came. The version with the topic rules, maySubscribe,
## reads them by key.)
static func ends_message(p: PackedByteArray) -> bool:
	return not p.is_empty() and p[0] == 0x82


static func is_pingreq(p: PackedByteArray) -> bool:
	return p.size() == 2 and p[0] == 0xC0 and p[1] == 0


## Whether the WebSocket is open (tests: a spy says so without one).
func _wire_open() -> bool:
	return _ws != null and _ws.get_ready_state() == WebSocketPeer.STATE_OPEN


## One WebSocket message onto the wire now (tests: a spy keeps it).
func _wire(msg: PackedByteArray) -> void:
	_ws.send(msg)
	_ws.poll()


## Whether the link holds what this phone sends: its PINGREQ unanswered STALL_MS (_flush, PROBE_MS).
func relay_stalled(now: int) -> bool:
	return _pingreq_ms > 0 and now - _pingreq_ms >= STALL_MS


## The relay's PINGRESP: its round trip, and all this phone sent up to the PINGREQ is there. One that
## came STALL_MS or more after it ends a stall: the relay has just got at once everything sent since
## the last answer, which the pace counts as sent now (_out_tokens may go below 0: what waits goes
## later), so that second of the relay's stays under SEND_BURST + SEND_RATE.
func _on_pingresp(now: int) -> void:
	if _pingreq_ms <= 0:
		return
	var waited := now - _pingreq_ms
	_rtt_sample(waited)
	_pingreq_ms = 0
	if waited >= STALL_MS:
		_out_tokens = minf(_out_tokens, SEND_BURST - float(_wire_n - _heard_n))
	_heard_n = _probe_n


## The pace's packets in hand after `elapsed_ms`: SEND_RATE more a second, SEND_BURST at most.
static func pace_refill(tokens: float, elapsed_ms: int) -> float:
	return minf(tokens + float(maxi(elapsed_ms, 0)) * SEND_RATE / 1000.0, SEND_BURST)


## The CONNECT: MQTT 3.1.1, a clean session, no keep-alive of MQTT's own (0: the WebSocket's pings
## keep the link, HEARTBEAT_S), the login (relay_password) with the time on the server's clock.
func _send_connect() -> void:
	# A client id of its own for every connection (MQTT allows 23 characters): an id anyone could work
	# out would let anyone who logs in throw this player off where a relay keeps one link per id.
	_send_packet(connect_packet("lw" + _crypto.generate_random_bytes(10).hex_encode(), my_id,
		relay_password(unix_ms() + Server.server_offset, _key)))
	_sent_connect = true


static func connect_packet(client_id: String, user: String, password: String) -> PackedByteArray:
	var body := _str("MQTT")
	body.append_array(PackedByteArray([4, CONNECT_FLAGS, 0, 0]))     # level 4, the flags, keep-alive 0
	body.append_array(_str(client_id))
	body.append_array(_str(user))
	body.append_array(_str(password))
	return _packet(0x10, body)


## What the relay's login signs (server/relay/src/index.js relayText): the text every call to the
## game's server signs (ServerApi.signed_text) for "RELAY /mqtt" with an empty body.
static func relay_text(ts: int) -> String:
	return "WA1\nRELAY\n%s\n%d\n%s" % [RELAY_PATH, ts, "".sha256_text()]


## The CONNECT's password: "<ts>.<signature>", the base64 RSA signature (as every message this phone
## signs) of relay_text(ts) with `key`; ts in unix ms, on the server's clock.
static func relay_password(ts: int, key: CryptoKey) -> String:
	return "%d.%s" % [ts, _sign_with(key, relay_text(ts))]


## Whether a message of this phone's is overdue (the link is dead): its own announce on its way back
## since echo_ms (echo_ts not 0), or a PINGREQ since pingreq_ms (not 0), ECHO_WAIT_MS ago or more.
static func echo_overdue(now: int, echo_ts: int, echo_ms: int, pingreq_ms: int) -> bool:
	return (echo_ts != 0 and now - echo_ms >= ECHO_WAIT_MS) or (pingreq_ms != 0 and now - pingreq_ms >= ECHO_WAIT_MS)


## An MQTT PINGREQ: its PINGRESP times the relay's round trip.
func _send_ping(now: int) -> void:
	_pingreq_ms = now
	_send_packet(PackedByteArray([0xC0, 0x00]))


## A new sample of the relay's round trip (ms).
func _rtt_sample(ms: int) -> void:
	relay_rtt = NetPing.smooth(relay_rtt, ms)
	_rtt_ms = Time.get_ticks_msec()


## The lobby's ping chip is on screen (it asks every half second): its number is kept fresh
## (RTT_FRESH_MS). now: a tap on it: measured again unless that was just done.
func want_rtt(now := false) -> void:
	var t := Time.get_ticks_msec()
	_rtt_want_ms = t
	if now and _connected and _pingreq_ms == 0 and t - _rtt_ms > 5000:
		_send_ping(t)


func _next_pid() -> PackedByteArray:
	_pid = _pid % 65535 + 1
	return PackedByteArray([_pid >> 8, _pid & 0xFF])


## The relay's topic rule (server/relay/src/mqtt.js okTopic): a topic or filter under ROOT, at most
## TOPIC_MAX characters, no NUL; a topic has no wildcard; in a filter "+" is a whole level and "#"
## the whole last level. The relay closes the link on anything else, so _publish, _subscribe and
## _unsubscribe never send it: a topic made from another phone's text ("#", "+", a sign in an id)
## stays here. Reads the text in place (no allocation: it runs for every packet of a match).
static func ok_topic(t: String, filter := false) -> bool:
	var n := t.length()
	if n > TOPIC_MAX or not t.begins_with(TOPIC_HEAD):
		return false
	var level := 0                           # where the level being read starts
	for i in n:
		var c := t.unicode_at(i)
		if c == 47:                          # "/": the next level
			level = i + 1
		elif c == 0:
			return false
		elif c == 43 or c == 35:             # "+" or "#": only a whole level of a filter
			var last := i == n - 1
			if not filter or i != level or not (last or t.unicode_at(i + 1) == 47):
				return false
			if c == 35 and not last:         # ("#" only as the last level)
				return false
	return true


## A player id as cloud.gd makes it (my_id: sha256_text's first 32 characters): exactly 32 of
## 0-9 a-f. Ids out of other phones' messages go into topics (u/<id>, fr/<to>/<from>...): this is
## the check (Game.is_player_id); String.is_valid_hex_number takes a sign and capitals.
static func is_id_text(s: String) -> bool:
	if s.length() != 32:
		return false
	for i in 32:
		var c := s.unicode_at(i)
		if not ((c >= 48 and c <= 57) or (c >= 97 and c <= 102)):
			return false
	return true


## A room code (CUSTOM ROOM, a public room's card): exactly 6 of 0-9 (String.is_valid_int takes
## "+12345" and "-12345", whose topic ROOT/c/+12345 the relay answers by closing the link).
static func is_room_code(code: String) -> bool:
	if code.length() != 6:
		return false
	for i in 6:
		var c := code.unicode_at(i)
		if c < 48 or c > 57:
			return false
	return true


## SUBSCRIBE (QoS 0). The relay keeps a link's subscriptions until UNSUBSCRIBE (MAX_SUBS at most: one
## more cuts the link), so every listening here ends with _unsubscribe; _subs counts them.
func _subscribe(topic: String) -> void:
	if not ok_topic(topic, true):
		push_warning("Cloud: not a topic the relay takes: %s" % topic.left(80).c_escape())
		return
	if not _subs.has(topic) and _subs.size() >= MAX_SUBS:
		push_warning("Cloud: no more than %d subscriptions on the relay: %s is not listened to" % [MAX_SUBS, topic])
		return
	if _ws != null and _ws.get_ready_state() == WebSocketPeer.STATE_OPEN:
		_subs[topic] = true
	var body := _next_pid()
	body.append_array(_str(topic))
	body.append(0)
	_send_packet(_packet(0x82, body))


func _unsubscribe(topic: String) -> void:
	_subs.erase(topic)
	if not ok_topic(topic, true):
		return
	var body := _next_pid()
	body.append_array(_str(topic))
	_send_packet(_packet(0xA2, body))


## retain: the relay keeps the message for whoever subscribes later (an empty retained message
## deletes the kept one).
func _publish(topic: String, payload: PackedByteArray, retain := false) -> void:
	if not _connected:
		return
	if not ok_topic(topic):
		push_warning("Cloud: not a topic the relay takes: %s" % topic.left(80).c_escape())
		return
	var body := _str(topic)
	body.append_array(payload)
	_send_packet(_packet(0x31 if retain else 0x30, body))


func _publish_json(topic: String, d: Dictionary) -> void:
	_publish(topic, JSON.stringify(d).to_utf8_buffer())


func _parse() -> void:
	if _rx_skip > 0 and not _rx_drop():
		return
	while _rx.size() >= 2:
		var mult := 1
		var length := 0
		var i := 1
		var complete := false
		while i < _rx.size() and i <= 4:
			var b := _rx[i]
			length += (b & 0x7F) * mult
			mult *= 128
			i += 1
			if b & 0x80 == 0:
				complete = true
				break
		if not complete:
			if i > 4:
				_rx.clear()            # malformed
			return
		if length > MAX_PACKET_IN:
			_last_rx_ms = Time.get_ticks_msec()
			_rx_skip = i + length
			if not _rx_drop():
				return
			continue
		if _rx.size() < i + length:
			return
		var header := _rx[0]
		var body := _rx.slice(i, i + length)
		_rx = _rx.slice(i + length)
		_last_rx_ms = Time.get_ticks_msec()      # any packet: the link is alive
		match header & 0xF0:
			0x20:                    # CONNACK
				if body.size() >= 2 and body[1] == 0:
					_on_connack()
				else:
					_on_refused()        # (the relay closes the link: nothing more comes on it)
					return
			0x30:                    # PUBLISH
				if body.size() < 2:
					continue
				var tl := (body[0] << 8) | body[1]
				if body.size() < 2 + tl:
					continue
				var topic := body.slice(2, 2 + tl).get_string_from_utf8()
				var start := 2 + tl + (2 if (header & 0x06) != 0 else 0)
				var payload := body.slice(start)
				if payload.size() <= MAX_MESSAGE:
					_on_publish(topic, payload, (header & 0x01) != 0)
			0xD0:                    # PINGRESP: the relay's round trip, the link moves
				_on_pingresp(Time.get_ticks_msec())


## The relay took this phone (CONNACK 0). It holds nothing of an earlier link, so everything this
## phone listens to is asked for again here (a few WebSocket messages: _flush), and what it has to say
## on a new link goes out: the round trip at once (a PINGREQ), the lobby announce, its card when it
## changed or was never published this run (not at every connection: CARD_REFRESH_S).
func _on_connack() -> void:
	_connected = true
	_up_ms = Time.get_ticks_msec()
	_want_ms = -1
	relay_refused = ""
	status = "online"
	_subs.clear()
	_send_ping(_up_ms)                                 # the round trip shows at once
	_subscribe(ROOT + "/u/" + my_id)
	_gv_topic = ""                                     # (the group's voice topic is listened to again)
	for f: String in waiting_filters(my_id):
		_subscribe(f)                                  # friend requests, their answers, friends' chat (fr / fa / fm)
	if not (Game.profile.withdrawn as Array).is_empty():
		_send_withdrawals()                            # requests taken back while offline
		Game.save_profile()
	if not _dir_wants.is_empty():
		_subscribe(ROOT + "/p/+")
	if not _rooms_wants.is_empty():
		_listen_rooms()                                # public room cards, from nothing (scripts/net_rooms.gd)
		rooms_changed.emit()                           # (the open list follows at once: no row of before the break stays)
	if _card_ts == 0 or card_key(my_card()) != _card_sig:
		_card_t = 0.0                                  # this phone's card: never published this run, or changed
	_room_card_back()                                  # a room card left by a killed app goes (NetRooms)
	if _want_lobby:
		_subscribe(ROOT + "/lobby")
		_announce_soon(0.0)
	if seeking:
		_subscribe(_seek_topic())
	if _room != "":
		_subscribe(ROOT + "/r/" + _room)
	if _resume_emit:
		_resume_emit = false
		session_started.emit.call_deferred(is_host)     # (the lobby loads the arena)
	if not _grp.is_empty():
		_subscribe(ROOT + "/g/" + String(_grp.gid))
		if _grp.has("beat_t"):
			_grp.beat_t = 0.0                          # (the group hears this phone again at once)
	if not _mm.is_empty():
		_subscribe(_mm_topic())
	if room_code != "":
		_subscribe(ROOT + "/c/" + room_code)
	elif away_code() != "":
		_subscribe(ROOT + "/c/" + away_code())


## The filters that bring this phone what waits for it as retained messages: friend requests
## (fr/<id>/<from>), the answers to its own (fa/<id>/<from>) and friends' chat lines (fm/<id>/<from>).
## One per class: the relay takes a filter of one class at a time, and of these private classes only
## the phone's own (server/relay mqtt.js maySubscribe: any other filter gets SUBACK 0x80 and brings
## nothing).
static func waiting_filters(id: String) -> Array[String]:
	return [ROOT + "/fr/" + id + "/+", ROOT + "/fa/" + id + "/+", ROOT + "/fm/" + id + "/+"]


## Drops what has come of an oversized packet (_rx_skip bytes still to go); true once it is gone.
func _rx_drop() -> bool:
	var k := mini(_rx_skip, _rx.size())
	_rx = _rx.slice(k)
	_rx_skip -= k
	return _rx_skip == 0


## kept: the relay's stored copy of a retained message, handed over for a new SUBSCRIBE (false:
## its sender published it just now).
func _on_publish(topic: String, payload: PackedByteArray, kept := false) -> void:
	if topic.begins_with(ROOT + "/p/"):
		_on_card(topic, payload)
		return
	if topic.begins_with(ROOT + "/rm/"):        # a public room's card (scripts/net_rooms.gd)
		_on_room_card(topic.trim_prefix(ROOT + "/rm/"), payload, kept)
		return
	if topic.begins_with(ROOT + "/mm/g"):
		if not _mm.is_empty() and topic == _mm_topic():
			_on_gseek(payload)
		return
	if topic.begins_with(ROOT + "/gc/"):
		if _code_topic != "" and topic == _code_topic:
			var ca: Variant = JSON.parse_string(payload.get_string_from_utf8())
			if ca is Dictionary:
				_on_code_ask(ca)
		return
	if topic == SEEK_TOPIC or topic.begins_with(ROOT + "/mm/t"):
		if topic == _seek_topic():          # only the search running here (1 vs 1, or that team size)
			_on_seek(payload)
		return
	if topic.begins_with(ROOT + "/fm/" + my_id + "/"):
		if not payload.is_empty():
			var m: Variant = JSON.parse_string(payload.get_string_from_utf8())
			if m is Dictionary:
				_on_friend_chat(topic.get_slice("/", 4), m)
		return
	if topic.begins_with(ROOT + "/fr/" + my_id + "/") or topic.begins_with(ROOT + "/fa/" + my_id + "/"):
		if not payload.is_empty():
			var w: Variant = JSON.parse_string(payload.get_string_from_utf8())
			if w is Dictionary:
				_on_waiting(topic.get_slice("/", 2) == "fr", topic.get_slice("/", 4), w)
		return
	if topic == ROOT + "/lobby" or topic == ROOT + "/u/" + my_id:
		# Any player can publish there: a lobby announcement needs its "id", an inbox message its "from".
		var json := JSON.new()
		if json.parse(payload.get_string_from_utf8()) != OK or not json.data is Dictionary:
			return
		var d: Dictionary = json.data
		if topic == ROOT + "/lobby":
			if typeof(d.get("id")) == TYPE_STRING:
				_on_lobby(d)
		elif typeof(d.get("from")) == TYPE_STRING:
			_on_inbox(d)
	elif _room != "" and topic == ROOT + "/r/" + _room:
		_on_room(payload)
	elif not _grp.is_empty() and topic == ROOT + "/g/" + String(_grp.gid):
		_on_group(payload)
	elif _gv_topic != "" and topic == _gv_topic:
		_on_group_voice(payload)
	elif room_code != "" and topic == ROOT + "/c/" + room_code:
		var a: Variant = JSON.parse_string(payload.get_string_from_utf8())
		if a is Dictionary:
			_on_room_ask(a)
	elif room_code == "" and away_code() != "" and topic == ROOT + "/c/" + away_code():
		var w: Variant = JSON.parse_string(payload.get_string_from_utf8())
		if w is Dictionary:
			_on_room_ask_away(w)


# ---------------------------------------------------------------- lobby and invites

## The lobby announce ("hi"): the id, name, outfit and public key, and "im": true while this phone
## plays a match (in_match_now: the FRIENDS / ONLINE rows read IN A MATCH there). Only that flag:
## never the session's room or code. Without "im" a player reads as in the lobby. "nw": true while
## this phone lists nobody (just started, or back after its app was killed): a phone that still
## lists it answers too (_take_hello), not only one it is new to. It is SIGNED ("sig" over
## hello_text, with its time "ts" in unix ms, each one later than the last; "nw" is not signed: it
## asks for an answer and says nothing else): nobody announces under an id whose key they do not
## hold, and a recorded announce is of no use after HELLO_WINDOW_MS. Builds up to 1.11.0 read the
## fields they know and ignore the new ones.
func hello_msg() -> Dictionary:
	var d := {"t": "hi", "id": my_id, "name": String(Game.profile.name), "bundle": String(Game.profile.bundle), "pk": _pk_pem}
	if in_match_now():
		d["im"] = true
	if peers.is_empty():
		d["nw"] = true
	if _key != null:
		_hello_ts = maxi(unix_ms(), _hello_ts + 1)
		d["ts"] = _hello_ts
		d["sig"] = _sign(hello_text(my_id, String(d.name), String(d.bundle), d.has("im"), _hello_ts))
	return d


## The lobby announce's clock (see the top): one that is due (this phone came online or back, what it
## says changed, a player new to it just announced) goes out whoever is there; else one every
## PRESENCE_S while anyone else is in the lobby to hear it (presence_needed). now: the tick clock.
func _tick_presence(delta: float, now: int) -> void:
	if _reply_owed:
		if _announce_due and _announce_t <= ANNOUNCE_REPLY_S:
			_reply_owed = false                  # (one on its way answers it)
		elif _bucket("hi-reply", REPLY_RATE, REPLY_BURST):
			_reply_owed = false
			_announce_soon(ANNOUNCE_REPLY_S * randf_range(0.5, 1.0))     # so it sees this phone soon too
	if in_match_now() != _announced_im:
		_announce_soon(0.0)                  # (a match began or ended: friends see it at once)
	elif _who_key() != _announced_who and not _announce_due:
		_announce_soon(CARD_CHANGE_S)        # (a new name or outfit: a run of taps makes one announce)
	_announce_t -= delta
	if _announce_t > 0.0:
		return
	_announce_t = PRESENCE_S
	if _announce_due or presence_needed(peers.size(), now - _lobby_heard_ms):
		_announce_due = false
		_send_hello(now)


## An announce goes out `after` seconds from now at the latest, whoever is in the lobby.
func _announce_soon(after: float) -> void:
	_announce_due = true
	_announce_t = minf(_announce_t, after)


## Whether the regular announce is needed: anyone else listed here (listed) or heard in the lobby
## within PEER_TIMEOUT_MS (heard_ago_ms: a player this phone does not list may still list it).
static func presence_needed(listed: int, heard_ago_ms: int) -> bool:
	return listed > 0 or heard_ago_ms < PEER_TIMEOUT_MS


func _send_hello(now: int) -> void:
	var d := hello_msg()
	_announced_im = d.has("im")
	_announced_who = _who_key()
	if _echo_ts == 0 and d.has("ts"):
		_echo_ts = int(d.ts)                 # (its echo times the relay's round trip: _on_lobby)
		_echo_ms = now
	_publish_json(ROOT + "/lobby", d)


## What the announce says of this phone's look (a change is announced).
func _who_key() -> String:
	return String(Game.profile.name) + "|" + String(Game.profile.bundle)


## The app quits (the lobby's QUIT, LobbyDialogs.quit_steps): the signed "bye" goes on the wire now,
## so the others take this phone off their lists at once, not PEER_TIMEOUT_MS later.
func say_goodbye() -> void:
	if _connected and _want_lobby:
		_say_bye()
	if _ws != null:
		_flush(true)


## This phone leaves the lobby (stop_lobby, the app to the background, QUIT, DELETE MY DATA): a SIGNED
## "bye" {"t": "bye", "id", "ts", "sig" over bye_text} takes it off the others' lists at once (they
## check it with the key its announce carried: nobody can say it for another player).
func _say_bye() -> void:
	if _key == null or my_id == "":
		return
	_hello_ts = maxi(unix_ms(), _hello_ts + 1)
	_publish_json(ROOT + "/lobby", {"t": "bye", "id": my_id, "ts": _hello_ts, "sig": _sign(bye_text(my_id, _hello_ts))})


static func bye_text(id: String, ts: int) -> String:
	return "bye|%s|%d" % [id, ts]


## What a lobby announce signs: who, the name and outfit as sent, the IN A MATCH flag and the time.
static func hello_text(id: String, who: String, bundle: String, im: bool, ts: int) -> String:
	return "hi|%s|%s|%s|%d|%d" % [id, who, bundle, 1 if im else 0, ts]


## The wall clock in milliseconds (what the signed lobby and search messages carry as "ts").
static func unix_ms() -> int:
	return int(Time.get_unix_time_from_system() * 1000.0)


## Whether this phone is in a match now (a session running, or an all-human one starting).
func in_match_now() -> bool:
	return in_session or session_multi


## Whether the player `id` in the lobby said it is in a match (its last "hi": "im").
func peer_in_match(id: String) -> bool:
	return peers.has(id) and bool((peers[id] as Dictionary).get("im", false))


## A lobby announce off the relay (any player can publish one): the cheap tests here (the fields, the
## time window, the id is the key's hash, newer than the last one of a listed player), then it
## waits for its signature check (_tick_hellos). An announce without a signature (a build up to
## 1.11.0, or a made-up one) is not listed.
func _on_lobby(d: Dictionary) -> void:
	var kind := String(d.get("t", ""))
	if kind == "bye":
		_on_bye(d)
		return
	if kind != "hi" or typeof(d.get("id")) != TYPE_STRING:
		return
	var id := String(d.id)
	var ts: Variant = d.get("ts")
	if id == my_id:
		if _echo_ts != 0 and (ts is float or ts is int) and int(ts) == _echo_ts:
			_rtt_sample(Time.get_ticks_msec() - _echo_ms)     # (this phone's own announce, back from the relay)
			_echo_ts = 0
		return
	if Game.is_player_id(id):
		_lobby_heard_ms = Time.get_ticks_msec()     # (someone else is in the lobby: presence_needed)
	if ts == null and d.get("sig") == null:
		_old_friend_hello(d, id)        # (a build up to 1.11.0 signs no announce)
		return
	if not (ts is float or ts is int):
		return
	for k in ["pk", "sig", "name", "bundle"]:
		if typeof(d.get(k)) != TYPE_STRING:
			return
	var pk := String(d.pk)
	if pk.length() > 1200 or String(d.sig).length() > 700 or String(d.name).length() > 64 or String(d.bundle).length() > 64 \
			or "|" in String(d.name) or "|" in String(d.bundle):
		return
	if not absf(float(ts) - float(unix_ms())) <= HELLO_WINDOW_MS:
		return                       # recorded long ago (or a clock more than ten minutes off)
	if not Game.is_player_id(id) or not key_text_ok(pk) or id != pk.sha256_text().left(32):
		return
	var listed := peers.has(id)
	if listed and int(ts) <= int((peers[id] as Dictionary).get("ts", 0)):
		return                       # played again, or out of order
	var q := _hi_known if listed or _peer_rank(id) >= 2 else _hi_new
	if q.size() < HELLO_QUEUE_MAX:
		q.append(d)


## An announce without a signature: a build up to 1.11.0's. Listed only for a FRIEND whose own key
## it carries (its id is the hash of that very key text, in the engine's one spelling) and whose
## announces never came signed while this phone ran: a friend who has not updated yet still shows
## in the lobby and can be challenged and invited (what it is sent is sealed to its real key). The
## name shown is the one saved with the friend, never the announced one; a stranger's unsigned
## announce lists nobody. (Anyone can still make such a friend look online, or in a match, by
## sending one: no more than that, and not once the friend's announces come signed.)
func _old_friend_hello(d: Dictionary, id: String) -> void:
	if not Game.is_friend(id) or _hello_signers.has(id) or typeof(d.get("pk")) != TYPE_STRING or typeof(d.get("bundle")) != TYPE_STRING:
		return
	var pk := String(d.pk)
	if pk.length() > 1200 or String(d.bundle).length() > 64 or not Game.is_player_id(id) or not key_text_ok(pk) \
			or id != pk.sha256_text().left(32) or not _bucket("hi-old" + id, 1.0, 3.0):
		return
	var im := typeof(d.get("im")) == TYPE_BOOL and bool(d.im)
	var who := Game.clean_name(String((Game.profile.friends[id] as Dictionary).get("name", "")))
	var b := String(CharacterModel.bundle_info(String(d.bundle)).id)
	var known := peers.has(id) and String(peers[id].name) == who and bool((peers[id] as Dictionary).get("im", false)) == im
	peers[id] = {"name": who if who != "" else "PLAYER", "bundle": b, "pk": pk, "seen": Time.get_ticks_msec(), "im": im, "ts": 0}
	if not known:
		peers_changed.emit()


## Another phone's "bye" (_say_bye): only for a listed player, newer than its last word and inside
## HELLO_WINDOW_MS; it waits for its signature check with the announces (_take_hello).
func _on_bye(d: Dictionary) -> void:
	var id := String(d.get("id", "")) if typeof(d.get("id")) == TYPE_STRING else ""
	var ts: Variant = d.get("ts")
	if not peers.has(id) or not (ts is float or ts is int) or typeof(d.get("sig")) != TYPE_STRING or String(d.sig).length() > 700:
		return
	if int(ts) <= int((peers[id] as Dictionary).get("ts", 0)) or not absf(float(ts) - float(unix_ms())) <= HELLO_WINDOW_MS:
		return
	if _hi_known.size() < HELLO_QUEUE_MAX:
		_hi_known.append(d)


## The signature checks of waiting announces: HELLO_PER_FRAME a frame, one of them always for a
## player new to this phone (a flood under listed players' ids cannot keep newcomers out, nor
## the other way round).
func _tick_hellos() -> void:
	var left := HELLO_PER_FRAME
	if not _hi_new.is_empty():
		left -= 1
		_take_hello(_hi_new.pop_front())
	while left > 0 and not (_hi_known.is_empty() and _hi_new.is_empty()):
		left -= 1
		_take_hello(_hi_known.pop_front() if not _hi_known.is_empty() else _hi_new.pop_front())


## An announce whose cheap tests passed: listed when its signature is its id's. A "bye": the player
## leaves the list when it is signed with the key its announce carried.
func _take_hello(d: Dictionary) -> void:
	var id := String(d.id)
	if String(d.get("t", "")) == "bye":
		if peers.has(id) and int(d.ts) > int((peers[id] as Dictionary).get("ts", 0)) \
				and verify_signed(String(peers[id].pk), bye_text(id, int(d.ts)), String(d.sig)):
			peers.erase(id)
			peers_changed.emit()
		return
	var ts := int(d.ts)
	var im := typeof(d.get("im")) == TYPE_BOOL and bool(d.im)
	var new_here := not peers.has(id)
	if not new_here and ts <= int((peers[id] as Dictionary).get("ts", 0)):
		return                       # (a later one was checked meanwhile)
	if not verify_signed(String(d.pk), hello_text(id, String(d.name), String(d.bundle), im, ts), String(d.sig)):
		return
	if Game.is_friend(id):
		_hello_signers[id] = true        # (from now on an unsigned announce of this friend is not its own: _old_friend_hello)
	if new_here and not _peer_room(id):
		return
	var who := Game.clean_name(String(d.name))
	var b := String(CharacterModel.bundle_info(String(d.bundle)).id)
	var known := not new_here and String(peers[id].name) == who and bool((peers[id] as Dictionary).get("im", false)) == im
	peers[id] = {"name": who if who != "" else "PLAYER", "bundle": b, "pk": String(d.pk), "seen": Time.get_ticks_msec(), "im": im, "ts": ts}
	# A player new here, or a listed one whose announce says it lists nobody (back after its app was
	# killed: this phone's announce comes only PRESENCE_S later otherwise), is answered (_tick_presence).
	if _want_lobby and (new_here or (typeof(d.get("nw")) == TYPE_BOOL and bool(d.nw) and _bucket("nw" + id, 1.0 / NW_REPLY_S, 1.0))):
		_reply_owed = true
	if not known:
		peers_changed.emit()


## How much the player `id` is to this phone: 2 a friend, a member of its group, a player it asked
## to be friends or a recent opponent; 1 one it holds a signed card of, or heard searching for the
## same QUICK MATCH; 0 nobody yet.
func _peer_rank(id: String) -> int:
	if Game.is_friend(id) or _group_has(id) or (Game.profile.friend_out as Dictionary).has(id):
		return 2
	for r: Variant in Game.profile.get("recent", []):
		if r is Dictionary and String((r as Dictionary).get("id", "")) == id:
			return 2
	return 1 if directory.has(id) or quick_seen.has(id) else 0


## Whether the lobby list has room for the player `id`, new to it. Rank 2 (_peer_rank) always.
## The rest share MAX_PEERS places: when those are taken, a player this phone knows (rank 1) takes
## the place of the unknown one heard longest ago, and an unknown one is not listed.
func _peer_room(id: String) -> bool:
	var rank := _peer_rank(id)
	if rank >= 2:
		return true
	var n := 0
	var out := ""
	for p: String in peers:
		var r := _peer_rank(p)
		if r >= 2:
			continue
		n += 1
		if r < rank and (out == "" or int(peers[p].seen) < int(peers[out].seen)):
			out = p
	if n < MAX_PEERS:
		return true
	if out == "":
		return false
	peers.erase(out)
	return true


func _on_inbox(d: Dictionary) -> void:
	# (a sender that is not an id is nobody: its answer would go to a topic made of its text, "u/#")
	var from := String(d.get("from", "")) if typeof(d.get("from")) == TYPE_STRING else ""
	if not is_id_text(from) or from == my_id:
		return
	# Anyone can write to this inbox under any id: a flood of strangers' messages must not be what
	# loses the answer this phone waits for, a friend's message, or a message of another class.
	if not _inbox_take(String(d.get("t", "")), from):
		return
	match String(d.get("t", "")):
		"inv":
			if typeof(d.get("sec")) != TYPE_STRING or Game.is_blocked(from):
				return                   # a blocked player's challenge is ignored (no answer)
			if not invite_proven(d, from):
				_dec_blind(from)         # (declined at once, never opened: no RSA decrypt before the sender is proven, S-19)
				return
			var sec := _crypto.decrypt(_key, Marshalls.base64_to_raw(String(d.sec)))
			if sec.size() != 80:
				_dec_blind(from)
				return
			var inv := {"id": from, "room": sec.slice(0, 16).hex_encode(), "aes": sec.slice(16, 48), "mac": sec.slice(48, 80)}
			if busy_for_challenge():
				_publish_json(ROOT + "/u/" + from, {"t": "dec", "from": my_id, "mac": _tag(inv, "dec", my_id)})
				return
			var who := Game.clean_name(String(d.get("name", ""))) if typeof(d.get("name")) == TYPE_STRING else ""
			inv.name = who if who != "" else "PLAYER"
			inv.bundle = String(CharacterModel.bundle_info(String(d.get("bundle", "default")) if typeof(d.get("bundle")) == TYPE_STRING else "default").id)
			inv.t = Time.get_ticks_msec()
			_incoming = inv
			if typeof(d.get("quick")) == TYPE_BOOL and bool(d.quick):
				# QUICK MATCH: taken at once from a seeker this search saw (and may play), never
				# shown; any other quick challenge is declined at once, and so is every one while a
				# GROUP INVITE waits for this player's answer (a friend's duel challenge waiting
				# already declines it above).
				inv.quick = true
				answer(seeking and seek_team == 0 and quick_seen.has(from) and _room == "" and _ginv.is_empty()
					and challenge_allowed(from, d) and invite_proven(d, from))
				return
			# The host of the custom room this phone asked to join starts the match: it knows the
			# room's password, so it is accepted at once with the room's rules.
			if join_state == "in" and typeof(d.get("rc")) == TYPE_STRING and _crypto.constant_time_compare(
					_room_tag(_join.key, "inv", from).to_utf8_buffer(), String(d.rc).to_utf8_buffer()) and _room_host_says(from, d):
				# This build's host adds the whole rules as text, tagged with the password's key
				# (RoomRules.text); an older host sends only its four rules.
				var got := rules_from(d.get("rules"))
				if typeof(d.get("rr")) == TYPE_STRING:
					if typeof(d.get("rrt")) != TYPE_STRING or not _crypto.constant_time_compare(
							_room_tag(_join.key, "rules" + String(d.rr), from).to_utf8_buffer(), String(d.rrt).to_utf8_buffer()):
						return
					got = RoomRules.parse(d.rr)
					if got.is_empty():
						return
				_join.started = true         # (the room's START: room_keep knows its close from a plain CLOSE ROOM)
				answer(true, got)
				return
			# The leader of this phone's group of two starts a DUEL (group_duel): taken at once from
			# the leader, and only with the group's own tag over it.
			if typeof(d.get("gd")) == TYPE_STRING and in_group() and not in_room() and from == String(group.leader) \
					and _crypto.constant_time_compare(group_duel_tag(from).to_utf8_buffer(), String(d.gd).to_utf8_buffer()) \
					and invite_proven(d, from):
				answer(true)
				return
			if invited.get_connections().is_empty() or not challenge_allowed(from, d):
				# In a match (no lobby listening), or DUEL CHALLENGES FROM leaves this player out:
				# a polite no at once (not after 25 s), never shown here.
				answer(false)
				return
			invited.emit(String(_incoming.name))
		"tinv":
			_on_team_invite(from, d)
		"ginv":
			_on_group_invite(from, d)
		"gmatch":
			if not Game.is_blocked(from):
				_on_gmatch(from, d)
		"gacc":
			_on_gmatch_answer(from, d, true)
		"gin", "gno", "gwait":
			_on_code_answer(from, d)
		"can":
			if String(_incoming.get("id", "")) == from and _tagged(d, _incoming, "can", from):
				_incoming = {}
				invite_cancelled.emit()
			elif _accept_ms > 0 and String(opponent.get("id", "")) == from and _tagged(d, {"mac": _mac, "room": _room}, "can", from):
				var who := String(opponent.get("name", "PLAYER"))       # called off just as it was accepted
				_leave_room()
				invite_failed.emit(who)
		"dec":
			if String(_outgoing.get("id", "")) == from and _tagged(d, _outgoing, "dec", from):
				var who_out := String(_outgoing.name)
				cancel_invite(false)
				invite_unanswered = false
				invite_answered.emit(false, who_out)
			elif not _grp.is_empty() and (_grp.invited as Dictionary).has(from) \
					and _tagged(d, {"mac": _grp.mac, "room": _grp.gid}, "dec", from):
				(_grp.invited as Dictionary).erase(from)      # a group invite declined (or busy there)
				group_changed.emit()
			else:
				_on_gmatch_answer(from, d, false)             # a unit did not take the host's match
		"acc":
			if String(_outgoing.get("id", "")) == from and not Game.is_blocked(from) and _tagged(d, _outgoing, "acc", from):
				_last_heard = Time.get_ticks_msec()     # the room handshake follows
				_outgoing["took"] = true                # (it answered: the short wait of a quick challenge is over)
		"frq", "fra":
			# A friend request or its answer, straight: the same signed message that waits on the
			# relay (waiting_msg), checked the same way. An unsigned one (builds up to 1.11.0 send
			# one beside the signed copy on the relay, which this phone takes) is nobody's: anyone
			# could have turned a request into a friendship, or filled the list under any name.
			_on_waiting(String(d.t) == "frq", from, d, true)
		"rin", "rno", "rwait", "rend":
			# The custom room's host: the password was right (wait for START) or wrong; a "rin"
			# while in the room says it is still open. "rwait" / "rend" (kinds builds before 1.12
			# ignore): the room's match is on, wait for it / the room will not open again.
			if join_state in ["asking", "in"] and String(d.get("code", "")) == String(_join.get("code", "")):
				_on_room_answer(from, d)


# ---------------------------------------------------------------- DUO / SQUAD

## A team invite ("tinv", a kind builds before 1.4.0 ignore, so they never take it for a duel): a
## friend into this player's team against bots (coop), or a team QUICK MATCH challenge (quick: each
## player with bot teammates against the other). Like invite(): the other phone's public key wraps
## a fresh room name and the room's keys, and one more byte with the team (team_byte), so the relay
## sees only that one player sent another a team invite; the whole is signed (team_invite_text).
## The session it starts is a 1 vs 1 session (this phone hosts) whose session_team says the team.
## False when it did not go out.
func team_invite(peer_id: String, size: int, coop: bool, quick := false) -> bool:
	var info := _challenge_target(peer_id, quick)
	if team_byte(size, coop, quick) < 0 or in_session or session_multi or not _outgoing.is_empty() or info.is_empty() or not _connected:
		return false
	var pub := CryptoKey.new()
	if pub.load_from_string(String(info.pk), true) != OK:
		return false
	var sec := _crypto.generate_random_bytes(80)
	sec.append(team_byte(size, coop, quick))
	var wrapped := _crypto.encrypt(pub, sec)
	if wrapped.is_empty():
		return false
	_outgoing = {"id": peer_id, "name": info.name, "bundle": info.bundle, "room": sec.slice(0, 16).hex_encode(),
		"aes": sec.slice(16, 48), "mac": sec.slice(48, 80), "t": Time.get_ticks_msec(), "quick": quick}
	is_host = true
	session_rules = {}
	session_team = {"size": size, "coop": coop}
	_enter_room(_outgoing)
	var sec_text := Marshalls.raw_to_base64(wrapped)
	_publish_json(ROOT + "/u/" + peer_id, {"t": "tinv", "from": my_id, "name": String(Game.profile.name),
		"bundle": String(Game.profile.bundle), "sec": sec_text, "pk": _pk_pem, "sig": _sign(team_invite_text(my_id, peer_id, sec_text))})
	return true


## The byte after a team invite's 80 key bytes: the size (2 or 4) | coop << 3 | quick << 4; -1 for a
## team that cannot be (another size, or a quick challenge into one's own team).
static func team_byte(size: int, coop: bool, quick: bool) -> int:
	if size not in [2, 4] or (coop and quick):
		return -1
	return size | (8 if coop else 0) | (16 if quick else 0)


## The team a team invite's last byte names ({"size", "coop", "quick"}), {} when it names none.
static func team_from_byte(b: int) -> Dictionary:
	var t := {"size": b & 7, "coop": (b & 8) != 0, "quick": (b & 16) != 0}
	return t if b >= 0 and b < 32 and team_byte(int(t.size), bool(t.coop), bool(t.quick)) == b else {}


## What a team invite signs: who sends it, to whom, and the wrapped room keys with the team.
static func team_invite_text(from: String, to: String, sec: String) -> String:
	return "tinv|%s|%s|%s" % [from, to, sec]


## A team invite signed by its sender's key, whose hash is the id it claims (always required).
func team_invite_proven(d: Dictionary, from: String) -> bool:
	for k in ["pk", "sig", "sec"]:
		if typeof(d.get(k)) != TYPE_STRING:
			return false
	return String(d.pk).length() <= 1200 and from == String(d.pk).sha256_text().left(32) \
		and verify_signed(String(d.pk), team_invite_text(from, my_id, String(d.sec)), String(d.sig))


## A "tinv" in this phone's inbox. Unsigned, from a blocked player or naming no team: ignored. Busy
## (busy_for_challenge: in a match, a challenge going out or waiting here, a room handshake under
## way): declined at once, as a duel. A quick one is
## taken at once, never shown, only while this phone searches that size (seek_team) and heard that
## seeker, as NetMatch.allowed lets it; any other quick one is declined. Any other one is shown
## (invited, invite_from().team) only when it comes from a friend, or is the play-again this phone's
## results asked for (play_again_wanted: that player, size and coop), from a player this phone
## takes challenges from (NetMatch.allowed), and only while someone listens (the lobby, or the
## results asking for it; in a match nobody does); otherwise declined at once.
func _on_team_invite(from: String, d: Dictionary) -> void:
	if typeof(d.get("sec")) != TYPE_STRING or Game.is_blocked(from) or not team_invite_proven(d, from):
		return
	var sec := _crypto.decrypt(_key, Marshalls.base64_to_raw(String(d.sec)))
	var team := team_from_byte(sec[80]) if sec.size() == 81 else {}
	if team.is_empty():
		_dec_blind(from)
		return
	var inv := {"id": from, "room": sec.slice(0, 16).hex_encode(), "aes": sec.slice(16, 48), "mac": sec.slice(48, 80),
		"team": {"size": int(team.size), "coop": bool(team.coop)}}
	if busy_for_challenge():
		_publish_json(ROOT + "/u/" + from, {"t": "dec", "from": my_id, "mac": _tag(inv, "dec", my_id)})
		return
	var who := Game.clean_name(String(d.get("name", ""))) if typeof(d.get("name")) == TYPE_STRING else ""
	inv.name = who if who != "" else "PLAYER"
	inv.bundle = String(CharacterModel.bundle_info(String(d.get("bundle", "default")) if typeof(d.get("bundle")) == TYPE_STRING else "default").id)
	inv.t = Time.get_ticks_msec()
	_incoming = inv
	if bool(team.quick):
		answer(seeking and seek_team == int(team.size) and quick_seen.has(from) and _room == "" and NetMatch.allowed(from, my_id))
		return
	if not (Game.is_friend(from) or play_again_wanted(from, team)) or not NetMatch.allowed(from, my_id) \
			or invited.get_connections().is_empty():
		answer(false)
		return
	invited.emit(String(_incoming.name))


## Whether a team invite from `from` naming `team` ({"size", "coop", "quick"}) is the play-again
## this phone's results asked for: not quick, from exactly the player in play_again, with its size
## and coop.
func play_again_wanted(from: String, team: Dictionary) -> bool:
	return not play_again.is_empty() and from != "" and String(play_again.get("id", "")) == from \
		and int(play_again.get("size", 0)) == int(team.get("size", -1)) and bool(play_again.get("coop", false)) == bool(team.get("coop", false)) \
		and not bool(team.get("quick", false))


## The team search (TeamMatch): like seek_start(), on the size's own topic ROOT/mm/t<size>, which
## builds before 1.4.0 never listen to (send_seek then publishes there). team_seek_stop() ends it.
func team_seek_start(size: int) -> void:
	if size not in [2, 4]:
		return
	if seeking and _connected:
		_unsubscribe(_seek_topic())
	seek_team = size
	seeking = true
	quick_seen.clear()
	_seek_heard.clear()
	_seek_c = ""
	if _connected:
		_subscribe(_seek_topic())


func team_seek_stop() -> void:
	seek_stop()


## The topic the running search uses: the 1 vs 1 seekers', or the team size's.
func _seek_topic() -> String:
	return SEEK_TOPIC if seek_team == 0 else ROOT + "/mm/t%d" % seek_team


# ---------------------------------------------------------------- QUICK MATCH (NetMatch)

## Starts listening to the other searching players (SEEK_TOPIC); seek_stop() ends it.
func seek_start() -> void:
	if seek_team != 0:
		team_seek_stop()               # (a team search running: its topic is left first)
	seeking = true
	quick_seen.clear()
	_seek_heard.clear()
	_seek_c = ""
	if _connected:
		_subscribe(SEEK_TOPIC)


func seek_stop() -> void:
	if seeking and _connected:
		_unsubscribe(_seek_topic())
	seeking = false
	seek_team = 0
	quick_seen.clear()
	_seek_heard.clear()


## One short-lived "seek" (not retained): this phone's id and key, the seekers it saw lately
## (`saw`: each id followed by the word that seeker said) and its own word "c", SIGNED ("sig" over
## seek_text, "ts" its time in unix ms, each one later), so two seekers know they see each other
## NOW: nobody searches under an id whose key they do not hold, and a recorded "seek" names this
## phone with an old word. False while offline.
func send_seek(saw: Array) -> bool:
	if not _connected or my_id == "" or _key == null:
		return false
	var now := Time.get_ticks_msec()
	if _seek_c == "" or now - _seek_c_ms > int(MM_NONCE_S * 1000.0):
		_seek_c0 = _seek_c
		_seek_c = _crypto.generate_random_bytes(4).hex_encode()
		_seek_c_ms = now
	var named := []
	for id: Variant in saw.slice(0, 8):
		named.append(String(id) + String((_seek_heard.get(String(id), {}) as Dictionary).get("c", "")))
	_seek_ts = maxi(unix_ms(), _seek_ts + 1)
	_publish_json(_seek_topic(), {"t": SEEK_KIND, "id": my_id, "pk": _pk_pem, "saw": named, "c": _seek_c, "ts": _seek_ts,
		"sig": _sign(seek_text(my_id, seek_team, named, _seek_c, _seek_ts))})
	return true


## What a "seek" signs: who searches what (0 the 1 vs 1, else the team size), who it saw (with
## their words), its own word and its time.
static func seek_text(id: String, team: int, saw: Variant, c: String, ts: int) -> String:
	return "seek|%s|%d|%s|%s|%d" % [id, team, JSON.stringify(saw), c, ts]


## A searching player's "seek" off the relay (any player can publish one): the cheap tests first, then
## its signature (one check a second for a seeker already heard, a shared budget for new ones).
## seeker_seen's `saw` names this phone only when the seek carries this search's fresh word.
func _on_seek(payload: PackedByteArray) -> void:
	if not seeking or payload.size() > 2048:
		return
	var d: Variant = JSON.parse_string(payload.get_string_from_utf8())
	if not d is Dictionary or String((d as Dictionary).get("t", "")) != SEEK_KIND:
		return
	for k in ["id", "pk", "sig", "c"]:
		if typeof(d.get(k)) != TYPE_STRING:
			return                       # (a build up to 1.11.0 signs none: not matched with this one)
	if not (d.get("ts") is float or d.get("ts") is int) or not d.get("saw") is Array:
		return
	var id := String(d.id)
	var pk := String(d.pk)
	var ts := int(d.ts)
	if id == my_id or not Game.is_player_id(id) or Game.is_blocked(id) or pk.length() > 1200 or String(d.sig).length() > 700 \
			or String(d.c).length() > 16 or (d.saw as Array).size() > 16 or id != pk.sha256_text().left(32) \
			or ts <= int((_seek_heard.get(id, {}) as Dictionary).get("ts", 0)):
		return                       # never this phone itself, never a blocked player, never a seek played again
	if not (_bucket("sk" + id, 1.0, 3.0) if quick_seen.has(id) else _bucket("seek", 10.0, 12.0)):
		return
	if not verify_signed(pk, seek_text(id, seek_team, d.saw, String(d.c), ts), String(d.sig)):
		return
	var saw: Array = []
	for s: Variant in d.saw:
		if typeof(s) == TYPE_STRING:
			var named := String(s).left(32)
			var word := String(s).substr(32, 16)
			if named != my_id or (word != "" and (word == _seek_c or word == _seek_c0)):
				saw.append(named)
	if not quick_seen.has(id) and quick_seen.size() >= QUICK_SEEN_MAX:
		var oldest := ""
		for k: String in quick_seen:
			if oldest == "" or int(quick_seen[k]) < int(quick_seen[oldest]):
				oldest = k
		quick_seen.erase(oldest)       # (the one heard longest ago makes room)
		_seek_heard.erase(oldest)
	quick_seen[id] = Time.get_ticks_msec()
	_seek_heard[id] = {"ts": ts, "c": String(d.c), "pk": pk,
		"ms0": int((_seek_heard.get(id, {}) as Dictionary).get("ms0", Time.get_ticks_msec()))}
	seeker_seen.emit(id, saw)


## Proof that the sender holds an invite's keys: an HMAC over what it says, the room and its id.
## The answer to a proven invite whose keys do not open here (S-19): the same "dec" a busy phone
## sends, its tag under keys nobody has. A wrong ciphertext and a right one are answered alike, so
## the answers tell the sender nothing about this phone's key.
func _dec_blind(to: String) -> void:
	var junk := {"room": _crypto.generate_random_bytes(16).hex_encode(), "mac": _crypto.generate_random_bytes(32)}
	_publish_json(ROOT + "/u/" + to, {"t": "dec", "from": my_id, "mac": _tag(junk, "dec", my_id)})


func _tag(inv: Dictionary, what: String, sender: String) -> String:
	return _crypto.hmac_digest(HashingContext.HASH_SHA256, inv.mac, (what + String(inv.room) + sender).to_utf8_buffer()).hex_encode()


func _tagged(d: Dictionary, inv: Dictionary, what: String, sender: String) -> bool:
	return typeof(d.get("mac")) == TYPE_STRING and _crypto.constant_time_compare(
		_tag(inv, what, sender).to_utf8_buffer(), String(d.mac).to_utf8_buffer())


## Who a challenge to `peer_id` goes to: {"name", "bundle", "pk"}, {} when it cannot go out. A
## listed player; for a QUICK MATCH challenge also a seeker this search has heard for
## SEEK_UNLISTED_MS while its lobby announce was not taken (the places for strangers are full, or
## one of the two clocks is further off than the announce allows): its signed "seek" proves its
## key, so the search does not hang on the list. Such an opponent reads PLAYER here.
func _challenge_target(peer_id: String, quick: bool) -> Dictionary:
	if peers.has(peer_id):
		return peers[peer_id]
	var heard: Dictionary = _seek_heard.get(peer_id, {})
	if quick and seeking and not heard.is_empty() and Time.get_ticks_msec() - int(heard.get("ms0", 0)) > SEEK_UNLISTED_MS:
		return {"name": "PLAYER", "bundle": "default", "pk": String(heard.get("pk", ""))}
	return {}


## Challenges a listed player: its public key wraps a fresh room name and the room's keys. A
## QUICK MATCH challenge (extra "quick") never goes out while a challenge or a group invite waits
## for this player's answer (answer_waiting): the popup's ACCEPT would enter the friend's room over
## it and leave the stranger waiting alone.
func invite(peer_id: String, extra := {}) -> bool:
	var info := _challenge_target(peer_id, bool(extra.get("quick", false)))
	if in_session or session_multi or not _outgoing.is_empty() or info.is_empty() or not _connected:
		return false
	if bool(extra.get("quick", false)) and answer_waiting():
		return false
	var pub := CryptoKey.new()
	if pub.load_from_string(String(info.pk), true) != OK:
		return false
	var sec := _crypto.generate_random_bytes(80)
	var wrapped := _crypto.encrypt(pub, sec)
	if wrapped.is_empty():
		return false
	_outgoing = {"id": peer_id, "name": info.name, "bundle": info.bundle, "room": sec.slice(0, 16).hex_encode(),
		"aes": sec.slice(16, 48), "mac": sec.slice(48, 80), "t": Time.get_ticks_msec(), "quick": bool(extra.get("quick", false))}
	is_host = true
	session_rules = {}
	session_team = {}
	_enter_room(_outgoing)
	var sec_text := Marshalls.raw_to_base64(wrapped)
	var msg := {"t": "inv", "from": my_id, "name": String(Game.profile.name), "bundle": String(Game.profile.bundle),
		"sec": sec_text, "pk": _pk_pem, "sig": _sign(invite_text(my_id, peer_id, sec_text))}
	msg.merge(extra)
	_publish_json(ROOT + "/u/" + peer_id, msg)
	return true


func cancel_invite(tell := true) -> void:
	if _outgoing.is_empty():
		return
	if tell:
		_publish_json(ROOT + "/u/" + String(_outgoing.id), {"t": "can", "from": my_id, "mac": _tag(_outgoing, "can", my_id)})
	_outgoing = {}
	if not in_session:
		session_team = {}
		_leave_room()


## DUEL CHALLENGES FROM (setting challenges_from): may this challenge (`d`, from `from`) be shown?
## Everyone, friends only or nobody; the rest are declined at once (the challenger reads
## DECLINED), so a player who wants quiet is never interrupted. Every challenge must prove its
## sender (invite_proven: every build signs its challenges), so nobody challenges under another
## player's id or name, a friend's or anyone's, and BLOCK holds. A challenge from the custom room this phone asked to join is not one of these: it
## starts the match it asked for.
func challenge_allowed(from: String, d: Dictionary) -> bool:
	if not invite_proven(d, from):
		return false        # whoever may challenge: only a challenge that proves its sender
	var who_may := int(Game.settings.get("challenges_from", Game.CHALLENGES_EVERYONE))
	if who_may == Game.CHALLENGES_EVERYONE:
		return true
	return who_may == Game.CHALLENGES_FRIENDS and Game.is_friend(from)


## What a challenge signs: who sends it, to whom, and the wrapped room keys.
static func invite_text(from: String, to: String, sec: String) -> String:
	return "inv|%s|%s|%s" % [from, to, sec]


## A challenge signed by its sender's key, whose hash is the id it claims (builds before this one
## sign none: they reach a player whose challenges are open to everyone).
func invite_proven(d: Dictionary, from: String) -> bool:
	for k in ["pk", "sig", "sec"]:
		if typeof(d.get(k)) != TYPE_STRING:
			return false
	return String(d.pk).length() <= 1200 and from == String(d.pk).sha256_text().left(32) \
		and verify_signed(String(d.pk), invite_text(from, my_id, String(d.sec)), String(d.sig))


## FRIEND REQUESTS (setting friend_requests): off, a request (straight or waiting on the relay) is
## ignored: not listed, not answered, its waiting copy deleted. A friend's own request still gets
## its yes again; the requests already listed stay to be answered.
static func requests_allowed() -> bool:
	return bool(Game.settings.get("friend_requests", true))


func has_invite() -> bool:
	return not _incoming.is_empty()


## True while a duel challenge, a TEAM INVITE or a GROUP INVITE waits for this player's answer (a
## popup is up): QUICK MATCH neither challenges nor takes a quick challenge meanwhile (NetMatch).
func answer_waiting() -> bool:
	return not _incoming.is_empty() or not _ginv.is_empty()


## Who the challenge waiting for an answer here comes from: {"id", "name", "team"} ({} when none);
## "team" is {} for a duel, {"size", "coop"} for a TEAM INVITE.
func invite_from() -> Dictionary:
	return {} if _incoming.is_empty() else {"id": String(_incoming.id), "name": String(_incoming.name),
		"team": (_incoming.get("team", {}) as Dictionary).duplicate()}


func waiting_for() -> String:
	return String(_outgoing.get("name", ""))


## The id of the player this phone's challenge or team invite waits for ("" when none).
func waiting_for_id() -> String:
	return String(_outgoing.get("id", ""))


## Blocking a player (LobbyProfile, before Game.block) ends what is going on with them here: the
## challenge this phone sent them (they could still accept it and start the match) is called
## off, theirs waiting for an answer is dropped unanswered (like any challenge from a blocked
## player), they lose their seat in the custom room this phone hosts, and the friend request it
## sent them is taken back (withdraw_request; no friends_changed: the caller redraws its list).
## From then on their challenges, answers, requests and room messages are ignored
## (Game.is_blocked).
func drop_player(id: String) -> void:
	if String(_outgoing.get("id", "")) == id and not in_session:
		cancel_invite()
	if String(_incoming.get("id", "")) == id:
		_incoming = {}
		invite_cancelled.emit()
	if String(room_guest.get("id", "")) == id:
		room_guest = {}
		room_changed.emit()
	if friend_asked(id):
		withdraw_request(id, false)
	if String(_ginv.get("id", "")) == id:
		_ginv = {}
		group_changed.emit()
	if not group.is_empty() and _group_has(id):
		if String(group.leader) == id:
			leave_group()              # (the group's leader blocked: this phone leaves it)
		elif is_group_leader():
			kick_from_group(id)


## DELETE MY DATA (SettingsAccount): asks the relay to delete what this phone's id left there or
## has waiting there (an empty retained message deletes a kept one): its player card, the friend
## requests and answers it sent and the ones waiting for it, and the last chat message to and from
## each friend; then it leaves the relay (DISCONNECT after them on the same link, which this node
## keeps polling until the relay closes it) and forgets the key and the id here, ending whatever
## was going on (a challenge either way, a custom room, a session). The caller deletes the key file
## with the other saves; the next guest profile makes a new key. Returns whether the relay was
## told: offline, other phones stop listing the card CARD_MAX_AGE_S after it was last refreshed.
func forget_me() -> bool:
	if _keygen != -1:
		WorkerThreadPool.wait_for_task_completion(_keygen)     # a key still being made is never saved
		_keygen = -1
		_keygen_out.clear()
	_made = null
	restore.reset()
	if in_session:
		end_session("left")
	cancel_invite()
	answer(false)
	answer_group_invite(false)
	leave_group()
	if _room != "":
		_leave_room()
	close_room()
	leave_join()
	var told := _connected and my_id != ""
	if told:
		if _want_lobby:
			_say_bye()                   # (off the others' lobby lists at once)
		var p: Dictionary = Game.profile
		var gone := {ROOT + "/p/" + my_id: true, ROOT + "/rm/" + my_id: true}     # (the room card: NetRooms)
		for id: Variant in (p.friend_out as Dictionary).keys() + (p.withdrawn as Array):
			gone[ROOT + "/fr/" + String(id) + "/" + my_id] = true
			gone[ROOT + "/fa/" + my_id + "/" + String(id)] = true
		for id: Variant in (p.friend_in as Dictionary):
			gone[ROOT + "/fr/" + my_id + "/" + String(id)] = true
		for id: Variant in (p.friends as Dictionary):
			gone[ROOT + "/fa/" + String(id) + "/" + my_id] = true
			gone[ROOT + "/fm/" + String(id) + "/" + my_id] = true
			gone[ROOT + "/fm/" + my_id + "/" + String(id)] = true
		for topic: String in gone:
			_publish(topic, PackedByteArray(), true)
		_send_packet(PackedByteArray([0xE0, 0x00]))
		_bye_after_flush = true      # (the link closes once all of it is out, at the relay's pace: _flush)
		_connect_t = 0.0
	elif _ws != null:
		_ws.close()
		_ws = null
	_connected = false
	_want_lobby = false
	peers.clear()
	_hi_known.clear()
	_hi_new.clear()
	directory.clear()
	_dir_wants.clear()
	_rooms_wants.clear()
	NetRooms.hub().reset()
	room_again = {}                  # (no room to come back to: room_resume)
	_left_room = {}
	_dir_queue.clear()
	_key = null
	_pk_pem = ""
	my_id = ""
	_card_sig = ""
	_card_ts = 0
	relay_rtt = -1
	status = "offline"
	return told


## Whether a duel challenge or team invite coming in now is declined at once: in a match, a
## challenge going out or waiting here, or a room handshake under way (a challenge accepted here,
## a QUICK MATCH one included, before the first "join" starts the session).
func busy_for_challenge() -> bool:
	return in_session or session_multi or _room != "" or _accept_ms != 0 or not _outgoing.is_empty() or not _incoming.is_empty()


## A session starts: a challenge and a group invite still waiting here are declined now, so their
## senders hear it at once instead of after INVITE_TIMEOUT_MS (the popup closes: invite_cancelled,
## group_changed).
func _decline_waiting() -> void:
	if not _incoming.is_empty():
		var inv := _incoming
		_incoming = {}
		_publish_json(ROOT + "/u/" + String(inv.id), {"t": "dec", "from": my_id, "mac": _tag(inv, "dec", my_id)})
		invite_cancelled.emit()
	if not _ginv.is_empty():
		var g := _ginv
		_ginv = {}
		_publish_json(ROOT + "/u/" + String(g.id), {"t": "dec", "from": my_id, "mac": _tag(g, "dec", my_id)})
		group_changed.emit()


func answer(accept: bool, rules := {}) -> void:
	if _incoming.is_empty():
		return
	var inv := _incoming
	_incoming = {}
	if not accept:
		_publish_json(ROOT + "/u/" + String(inv.id), {"t": "dec", "from": my_id, "mac": _tag(inv, "dec", my_id)})
		return
	if seeking and seek_team == 0 and not bool(inv.get("quick", false)):
		seek_stop()                      # a friend's challenge taken ends the QUICK MATCH search (NetMatch sees it)
	is_host = false
	session_rules = rules
	session_team = (inv.get("team", {}) as Dictionary).duplicate()
	_enter_room(inv)
	_accept_ms = Time.get_ticks_msec()
	_publish_json(ROOT + "/u/" + String(inv.id), {"t": "acc", "from": my_id, "mac": _tag(inv, "acc", my_id)})


func _enter_room(info: Dictionary) -> void:
	opponent = {"id": info.id, "name": info.name, "bundle": info.bundle}
	numbers_clash = ""                   # (a new room: only its own handshake can say other numbers)
	_room = String(info.room)
	_aes = info.aes
	_mac = info.mac
	_seq = 0
	_their_seq = -1
	_join_t = 0.0
	_last_heard = Time.get_ticks_msec()
	_subscribe(ROOT + "/r/" + _room)


func _leave_room() -> void:
	if _room != "":
		_unsubscribe(ROOT + "/r/" + _room)
	_room = ""
	_voice_held = {}
	_accept_ms = 0
	_aes = PackedByteArray()
	_mac = PackedByteArray()
	opponent = {}


# ---------------------------------------------------------------- the session file (rejoining)
# A 1 vs 1 over the relay survives the app being closed (swiped away, killed by the system): its
# session lives in one file (resume_path) from its start to its end, whatever ends it. It holds
# what entering the room again needs: the relay, the room and its two keys, the opponent, who
# hosts, the custom room's rules, this phone's counter (SEQ_RESERVE ahead of the one in use, so a
# restart never repeats one without a write per message), the other's counter (replays stay
# dropped), the arena's note (counted, score, mode: note_match) and the wall-clock time this phone
# was last in the match (written every RESUME_SAVE_MS). At rest it is sealed as the room packets
# are (AES-256-CBC + HMAC-SHA256) with keys derived from this install's private identity key and
# this player's id; a file that fails its check, or holds another id, is deleted and ignored.
# Opened again (try_resume, from the lobby) less than self_grace_ms after that time, the session is
# entered as it was, this phone away from it: the lobby shows REJOINING MATCH... and loads the
# arena once the relay is up (session_started), the arena asks for the match ("back") and enters it
# where the other phone's "sync" says it stands. Too late, the match counts as LEFT (once: it was
# counted when its first fight began). An all-human match (session_multi: a group's, matchmaking's,
# a custom room's DUO / SQUAD) keeps one too: "multi" adds its roster (slots, ids, names, outfits,
# teams), who hosts, the size and every member's counter; entered again, it is in session at once
# (no "join": the others never stopped) and TeamArenaNet enters the match from the host's "sync"
# (or, this phone the host, from its stand-in's "sync" and every member's "rep"). A DUO / SQUAD
# between two phones (a TEAM INVITE: session_team without session_multi) and PLAY WITHOUT INTERNET
# (resume_allowed) keep no file. "paid" says the match is a PAID CUSTOM room's (paid_match): entered
# again, it never opens the direct path, before the server has said anything this run too; and
# "strangers" whether the server let the direct path go to players who are not friends
# (direct_peer_ok): false keeps it to friends after a restart as well.

## The file (each test role keeps its own, as with the identity key).
static func resume_path() -> String:
	var role := OS.get_environment("LW_NET_ROLE") if not OS.has_feature("template") else ""
	return "user://match_resume%s.bin" % ("_" + role if role != "" else "")


## Whether the app is in the background now (paused, not yet resumed). Android closes a paused app
## by tearing its scene down: the match's arena then leaves the tree with the app, and must not end
## the session (no "bye", the file kept), so that it can be rejoined.
func app_paused() -> bool:
	return _paused_unix > 0.0


## Whether this service's sessions can be entered again after a restart (Lan: no).
func resume_allowed() -> bool:
	return true


## The file's two keys [aes, mac]: HMAC-SHA256 of this install's private key with a label and the id.
func _resume_keys() -> Array:
	var base := _key.save_to_string(false).to_utf8_buffer()
	return [_crypto.hmac_digest(HashingContext.HASH_SHA256, base, ("match-file-aes/" + my_id).to_utf8_buffer()),
		_crypto.hmac_digest(HashingContext.HASH_SHA256, base, ("match-file-mac/" + my_id).to_utf8_buffer())]


## Writes the live session to the file (a 1 vs 1 or an all-human match over the relay), atomically.
func _save_resume() -> void:
	if _resume_off or not in_session or (not session_team.is_empty() and not session_multi) or not resume_allowed() or _key == null \
			or _room == "":
		return
	_resume_save_ms = Time.get_ticks_msec()
	_seq_kept = _seq + SEQ_RESERVE
	var d := {"v": RESUME_V, "me": my_id, "relay": relay_url(), "room": _room,
		"aes": Marshalls.raw_to_base64(_aes), "mac": Marshalls.raw_to_base64(_mac), "opp": opponent.duplicate(),
		"host": is_host, "rules": session_rules.duplicate(), "seq": _seq_kept, "their": _their_seq,
		"t": _in_match_unix, "note": resume_note.duplicate(), "wv": Weapons.NUMBERS_V, "paid": paid_match(),
		"strangers": session_strangers and Server.direct_strangers()}
	if session_multi:
		d.opp = {"id": session_host_id}
		d.multi = {"roster": NetGroup.pack_roster(session_roster), "host": session_host_id, "size": int(session_team.get("size", 2)),
			"seqs": (_multi.get("seq", {}) as Dictionary).duplicate(), "left": (_multi.get("left", {}) as Dictionary).keys()}
	var k := _resume_keys()
	var tmp := resume_path() + ".tmp"
	var f := FileAccess.open(tmp, FileAccess.WRITE)
	if f == null:
		return
	f.store_buffer(_seal(d, my_id, 0, k[0], k[1]))
	f.close()
	DirAccess.rename_absolute(tmp, resume_path())


## The session is over (or never to be entered again): the file goes.
func clear_resume() -> void:
	_seq_kept = 0
	if FileAccess.file_exists(resume_path()):
		DirAccess.remove_absolute(resume_path())


## The match's result is in the profile (its results, or QUIT MATCH's LEFT): the file goes and is
## not written again for this session, so closing the app on the results screen records nothing
## more later (no LEFT on top of the result), and opening it again never rejoins a match that is over.
func match_recorded() -> void:
	_resume_off = true
	clear_resume()


## The arena's note on its match, kept in the file: whether it was counted, the score (this
## phone's rounds, the other's) and the mode's name (a LEFT recorded without the arena needs them),
## the round to play on (0: unknown) and the picks (RoundRules.picks_text): both apps closed, the
## resumed host's note is all that is left of the match.
func note_match(counted: bool, mine: int, theirs: int, mode: String, round_on := 0, picks := "", mode_id := "lonewolf") -> void:
	resume_note = {"counted": counted, "mine": mine, "theirs": theirs, "mode": mode, "round": round_on, "picks": picks, "mode_id": mode_id}
	_save_resume()


## The file, opened and checked: what it holds, or {} (none; one that fails its check is deleted).
func load_resume() -> Dictionary:
	if _key == null or not resume_allowed() or not FileAccess.file_exists(resume_path()):
		return {}
	var k := _resume_keys()
	var d := _unseal(FileAccess.get_file_as_bytes(resume_path()), k[0], k[1])
	var ok := not d.is_empty() and String(d.get("f", "")) == my_id and String(d.get("me", "")) == my_id \
		and int(d.get("v", 0)) == RESUME_V and typeof(d.get("room")) == TYPE_STRING and is_id_text(String(d.room)) \
		and typeof(d.get("aes")) == TYPE_STRING and typeof(d.get("mac")) == TYPE_STRING \
		and typeof(d.get("relay")) == TYPE_STRING and d.get("opp") is Dictionary and typeof((d.opp as Dictionary).get("id")) == TYPE_STRING \
		and (d.get("seq") is float or d.get("seq") is int) and (d.get("their") is float or d.get("their") is int) \
		and (d.get("t") is float or d.get("t") is int) and d.get("host") is bool and d.get("note") is Dictionary
	if ok:
		ok = Marshalls.base64_to_raw(String(d.aes)).size() == 32 and Marshalls.base64_to_raw(String(d.mac)).size() == 32
	if ok and d.has("multi"):
		ok = not multi_from_file(d.get("multi"), my_id).is_empty()
	if not ok:
		clear_resume()
		return {}
	return d


## A file's "multi" part checked: {"roster", "host", "size", "seqs", "left"} with a roster that holds
## this phone and the host (NetGroup.roster_from), whole counters for its members only and the ids
## of members who already left the match (never this phone or the host; none in an older file); {}
## otherwise.
static func multi_from_file(v: Variant, me: String) -> Dictionary:
	if not v is Dictionary:
		return {}
	var m := v as Dictionary
	var size: Variant = m.get("size")
	if not (size is float or size is int) or typeof(m.get("host")) != TYPE_STRING or not m.get("seqs") is Dictionary:
		return {}
	var roster := NetGroup.roster_from(m.get("roster"), int(size))
	var ids := {}
	for e: Dictionary in roster:
		ids[String(e.id)] = true
	if roster.is_empty() or not ids.has(me) or not ids.has(String(m.host)):
		return {}
	var seqs := {}
	for id: Variant in m.seqs:
		var n: Variant = (m.seqs as Dictionary)[id]
		if typeof(id) != TYPE_STRING or not ids.has(String(id)) or not (n is float or n is int):
			return {}
		seqs[String(id)] = int(n)
	var left: Array = []
	var lv: Variant = m.get("left", [])
	if not lv is Array:
		return {}
	for id: Variant in lv:
		if typeof(id) != TYPE_STRING or not ids.has(String(id)) or String(id) == me or String(id) == String(m.host) or left.has(String(id)):
			return {}
		left.append(String(id))
	return {"roster": roster, "host": String(m.host), "size": int(size), "seqs": seqs, "left": left}


## How long this phone may still take to come back to the match the file holds (ms; <= 0: too late).
func resume_left_ms(d: Dictionary) -> int:
	return self_grace_ms() - int((Time.get_unix_time_from_system() - float(d.get("t", 0.0))) * 1000.0)


## At start, once the game can go online (the lobby): a session in the file is entered again
## (true: the lobby shows REJOINING MATCH... and session_started follows once the relay is up). Too
## late for it, the match counts as LEFT if it was counted, and the file goes. So does a match a
## build with other gun numbers played (the file's "wv" is not this build's: no "wv" up to 1.13.0,
## an update installed during the match): its match goes on with the old numbers, never this build's.
func try_resume() -> bool:
	if in_session or _room != "":
		return false
	var d := load_resume()
	if d.is_empty():
		return false
	resume_note = (d.note as Dictionary).duplicate()
	_resume_off = false
	rejoin_notice = []
	opponent = d.opp
	var left := resume_left_ms(d)
	if left <= 0 or not same_numbers(d):
		_record_resume_left()
		opponent = {}
		resume_note = {}
		clear_resume()
		return false
	var now := Time.get_ticks_msec()
	var o: Dictionary = d.opp
	opponent = {"id": String(o.id), "name": String(o.get("name", "PLAYER")), "bundle": String(o.get("bundle", "default"))}
	var multi := multi_from_file(d.get("multi"), my_id) if d.has("multi") else {}
	if not multi.is_empty():
		# An all-human match: its roster and host again, every member heard now (AWAY until it speaks)
		# but those who had left it (LEFT still: left_members, which the arena takes when it listens).
		opponent = {}
		session_multi = true
		session_roster = (multi.roster as Array).duplicate(true)
		session_host_id = String(multi.host)
		var ids := {}
		var heard := {}
		var gone := {}
		for id: String in multi.left:
			gone[id] = true
		for e: Dictionary in session_roster:
			ids[String(e.id)] = int(e.slot)
			if String(e.id) != my_id and not gone.has(String(e.id)):
				heard[String(e.id)] = now
		_multi = {"ids": ids, "seq": (multi.seqs as Dictionary).duplicate(), "heard": heard, "live": heard.duplicate(), "ka": {},
			"joined": {}, "left": gone, "state_t": {}, "t0": now}
	_room = String(d.room)
	_aes = Marshalls.base64_to_raw(String(d.aes))
	_mac = Marshalls.base64_to_raw(String(d.mac))
	_seq = int(d.seq)
	_seq_kept = _seq
	_their_seq = int(d.their)
	is_host = bool(d.host)
	var rr: Variant = d.get("rules")
	session_rules = rules_from(rr) if rr is Dictionary and not (rr as Dictionary).is_empty() else {}
	session_team = {} if multi.is_empty() else {"size": int(multi.size), "coop": false}
	_outgoing = {}
	in_session = true
	resumed = true
	_reset_away()
	_absent = true                   # away from the match since the file's time, back once heard
	_absent_ms = now - (self_grace_ms() - left)
	_rejoin = true
	_resume_wait = true
	_in_match_unix = float(d.t)
	_accept_ms = 0
	_session_ms = now
	_keep_t = 0.0
	peer_rtt = -1
	_peer_ping_t = 0.0
	_peer_pings.clear()
	_last_state = []
	_chat_in = [2.0, now]
	_chat_out_ms = 0
	_last_heard = now
	queue.clear()
	session_paid = d.get("paid") == true         # (the server's word on it is not there yet this run)
	session_strangers = d.get("strangers") != false
	if multi.is_empty():
		_direct_begin()
	else:
		_pairs_begin()
	if _connected:
		_subscribe(ROOT + "/r/" + _room)
		session_started.emit.call_deferred(is_host)
	else:
		_resume_emit = true
	return true


## A match entered from the file that ends before its arena is up (too late, LEAVE MATCH, lost
## again): counted when its first fight began, it goes into the profile as QUIT MATCH puts it;
## `ended`: an all-human match its host left meanwhile, as ENDED (no win, no loss).
func _record_resume_left(ended := false) -> void:
	if not bool(resume_note.get("counted", false)):
		return
	resume_note.counted = false
	Game.record_match({"won": false, "draw": false, "left": not ended, "ended": ended, "invalid": false, "kills": 0, "damage": 0, "headshots": 0,
		"accuracy": 0.0, "time": 0.0, "xp": 0, "enemy": String(opponent.get("name", "PLAYER")), "mode": String(resume_note.get("mode", "")),
		"mode_id": String(resume_note.get("mode_id", "lonewolf")), "map": "", "weapon": "", "score_player": int(resume_note.get("mine", 0)),
		"score_bot": int(resume_note.get("theirs", 0)), "hp_left": 0, "difficulty": "ONLINE", "taken": 0, "shots": 0, "hits": 0,
		"deaths": 0, "enemy_id": String(opponent.get("id", "")), "local": false, "opponent_left": false})


# ---------------------------------------------------------------- friends

## Asks a player to be friends, online or not: the signed request waits for them as a retained
## message (and goes straight to a phone that is online right now, older versions included).
func request_friend(peer_id: String) -> bool:
	if not _connected or peer_id == my_id or not Game.is_player_id(peer_id) or Game.is_friend(peer_id):
		return false
	if not peers.has(peer_id) and not directory.has(peer_id):
		return false
	var out: Dictionary = Game.profile.friend_out
	if not out.has(peer_id) and out.size() >= Game.MAX_REQUESTS:
		return false
	var who := String(peers[peer_id].name) if peers.has(peer_id) else String(directory[peer_id].name)
	out[peer_id] = {"name": who, "t": int(Time.get_unix_time_from_system())}
	(Game.profile.withdrawn as Array).erase(peer_id)     # a new request: no older one to delete any more
	Game.save_profile()
	_publish_waiting("frq", peer_id)
	friends_changed.emit()
	return true


func friend_asked(peer_id: String) -> bool:
	return (Game.profile.friend_out as Dictionary).has(peer_id)


## Takes back a friend request this phone sent (blocking that player, drop_player): no longer
## waiting for an answer here, and its retained copy on the relay is deleted, so it does not
## reach them later (a phone that is offline gets it when it comes back). Offline the delete waits
## in the profile ("withdrawn", kept over a restart) and goes out as soon as the relay answers
## again (CONNACK). notify: emits friends_changed (a caller that redraws its own list passes
## false: the signal would also pop up a friend request that is still waiting to be seen).
func withdraw_request(to: String, notify := true) -> void:
	if not Game.is_player_id(to):
		return
	(Game.profile.friend_out as Dictionary).erase(to)
	var owed: Array = Game.profile.withdrawn
	if not owed.has(to):
		owed.append(to)
	while owed.size() > Game.MAX_REQUESTS:
		owed.pop_front()
	_send_withdrawals()
	Game.save_profile()
	if notify:
		friends_changed.emit()


## Deletes the retained copies of the friend requests taken back (profile "withdrawn") once
## connected; the list is then empty (the caller saves the profile).
func _send_withdrawals() -> void:
	var owed: Array = Game.profile.withdrawn
	if not _connected or my_id == "" or owed.is_empty():
		return
	for to: String in owed:
		_publish(ROOT + "/fr/" + to + "/" + my_id, PackedByteArray(), true)
	owed.clear()


## ACCEPT / DECLINE of a friend request: online only (the FRIENDS tab greys them out otherwise),
## as the answer deletes the waiting request on the relay; offline that delete would be lost and
## a declined request would come back with the next connection.
func answer_friend(peer_id: String, accept: bool) -> void:
	if not friend_requests.has(peer_id) or not _connected:
		return
	var req: Dictionary = friend_requests[peer_id]
	friend_requests.erase(peer_id)
	Game.save_profile()
	_publish(ROOT + "/fr/" + my_id + "/" + peer_id, PackedByteArray(), true)     # the waiting request is answered
	if accept:
		Game.add_friend(peer_id, String(req.name))
		_publish_waiting("fra", peer_id)
	friends_changed.emit()


func _became_friends(id: String, friend_name: String) -> void:
	(Game.profile.friend_out as Dictionary).erase(id)
	Game.add_friend(id, friend_name if friend_name != "" else "PLAYER")      # (saves the profile)
	friends_changed.emit()


# ---------------------------------------------------------------- player cards (ALL PLAYERS)

## Someone wants every player card the relay keeps: `by` names who (the ONLINE window "window",
## PROFILE's BLOCKED and the cards it opens "profile"); the cards are listened to while anyone
## does, so one closing does not cut off the other.
func start_directory(by := "window") -> void:
	var first := _dir_wants.is_empty()
	_dir_wants[by] = true
	if first and _connected:
		_subscribe(ROOT + "/p/+")


func stop_directory(by := "window") -> void:
	if not _dir_wants.erase(by) or not _dir_wants.is_empty():
		return
	_dir_queue.clear()
	if _connected:
		_unsubscribe(ROOT + "/p/+")


func _sign(text: String) -> String:
	return Marshalls.raw_to_base64(_crypto.sign(HashingContext.HASH_SHA256, text.sha256_buffer(), _key))


## This phone's signature over `text` (base64 of RSASSA-PKCS1-v1_5 / SHA-256 with its key, as every
## message it signs), "" while the key does not exist yet: the game's server checks its requests
## with it (ServerApi).
func sign_text(text: String) -> String:
	return _sign(text) if _key != null else ""


## This phone's public key as it shares it (PEM text: its id is the hash of exactly this text).
func public_key_pem() -> String:
	return _pk_pem


## Whether this phone's key exists (prepare_identity is done): the id and signatures can be used.
func has_identity() -> bool:
	return _key != null and my_id != ""


# A public key's text exactly as this game writes its own: RSA-2048 with the exponent 65537 in the
# one spelling the engine gives it (the fixed start of the key's 294 bytes, 256 bytes of an odd
# modulus with the top bit set, the fixed end, base64 in lines of 64). The engine's loader takes the same
# key in many spellings (text around it, other line lengths, CRLF...), and a player id is the
# hash of the TEXT: one key had as many ids as its owner liked. Now one key has one id.
const PK_LEN := 451
const PK_PATTERN := "^-----BEGIN PUBLIC KEY-----\\nMIIBIjANBgkqhkiG9w0BAQEFAAOCAQ8AMIIBCgKCAQEA[g-z0-9+/][A-Za-z0-9+/]{19}\\n" \
	+ "(?:[A-Za-z0-9+/]{64}\\n){5}[A-Za-z0-9+/][Qw]IDAQAB\\n-----END PUBLIC KEY-----\\n\\z"
static var _pk_rx: RegEx = null
## False only on a phone whose own key text is not of that form (no build makes such a key; the
## engine would have to write keys another way): it then takes key texts as builds up to 1.11.0 did.
static var key_texts_strict := true


## True for a public key text this phone takes as somebody's identity (cheap: no key is loaded).
static func key_text_ok(pk: String) -> bool:
	if not key_texts_strict:
		return pk.length() <= 1200
	if pk.length() != PK_LEN:
		return false
	if _pk_rx == null:
		_pk_rx = RegEx.create_from_string(PK_PATTERN)
	return _pk_rx.search(pk) != null


## Checks a signature made with the private key that belongs to `pk` (a PEM public key).
static func verify_signed(pk: String, text: String, sig: String) -> bool:
	if sig.length() > 700 or not key_text_ok(pk):
		return false
	var pub := CryptoKey.new()
	if pub.load_from_string(pk, true) != OK:
		return false
	var raw := Marshalls.base64_to_raw(sig)
	if raw.size() != 256:
		return false
	return Crypto.new().verify(HashingContext.HASH_SHA256, text.sha256_buffer(), raw, pub)


## What a v1 card signs (builds from before card v2 check only this; v2 cards sign it as "sig" too).
static func card_text(id: String, who: String, bundle: String, ts: int) -> String:
	return "card|%s|%s|%s|%d" % [id, who, bundle, ts]


## What a v2 card signs ("sig2"): every field it shows, so changing any of them breaks it.
static func card2_text(id: String, who: String, bundle: String, avatar: String, banner: String, level: int,
		signature: String, ts: int) -> String:
	return "card2|%s|%s|%s|%s|%s|%d|%s|%d" % [id, who, bundle, avatar, banner, level, signature, ts]


## What a v3 card signs ("sig3"): every v2 field and the career summary (career_text).
static func card3_text(id: String, who: String, bundle: String, avatar: String, banner: String, level: int,
		signature: String, career: String, ts: int) -> String:
	return "card3|%s|%s|%s|%s|%s|%d|%s|%s|%d" % [id, who, bundle, avatar, banner, level, signature, career, ts]


## Everything this phone's card shows besides its id, public key and time: the whole public part
## of the profile (name, outfit, profile picture, name card banner, level, signature line and,
## with SHOW MY CAREER on, the career summary; {} with it off).
static func my_card() -> Dictionary:
	var p: Dictionary = Game.profile
	return {"name": String(p.name), "bundle": String(p.bundle), "avatar": String(p.avatar), "banner": String(p.banner),
		"level": clampi(Game.level(), 1, CARD_LEVEL_MAX), "signature": String(p.signature),
		"career": career_summary(p) if bool(Game.settings.get("show_career", true)) else {}}


const CAREER_KEYS := ["matches", "wins", "kills", "kd", "hs"]

## The career summary a v3 card carries (the CAREER tab's lifetime numbers): matches, wins, kills,
## kd = 100 x kills per death (the kills themselves before the first death, -1 with neither) and
## hs = headshots per hit in % (-1 without a hit), all whole numbers.
static func career_summary(p: Dictionary) -> Dictionary:
	var n := {}
	for k: String in ["matches", "wins", "kills", "deaths", "headshots", "hits"]:
		var v: Variant = p.get(k, 0)
		n[k] = clampi(int(v), 0, Game.COUNTER_MAX) if (v is int or v is float) else 0
	return {"matches": n.matches, "wins": mini(n.wins, n.matches), "kills": n.kills,
		"kd": -1 if n.kills == 0 and n.deaths == 0 else roundi(100.0 * n.kills / maxi(n.deaths, 1)),
		"hs": -1 if n.hits == 0 else clampi(roundi(100.0 * n.headshots / n.hits), 0, 100)}


## A career summary in the signed text: "-" when hidden ({}), else its five numbers.
static func career_text(c: Dictionary) -> String:
	if c.is_empty():
		return "-"
	return "%d,%d,%d,%d,%d" % [int(c.matches), int(c.wins), int(c.kills), int(c.kd), int(c.hs)]


## A card's career summary from untrusted data: {} (hidden) or the five whole numbers in range;
## null when it is anything else (the card is rejected).
static func career_from(v: Variant) -> Variant:
	if not v is Dictionary:
		return null
	var d := v as Dictionary
	if d.is_empty():
		return {}
	if d.size() != CAREER_KEYS.size():
		return null
	var out := {}
	for k: String in CAREER_KEYS:
		var x: Variant = d.get(k)
		if not (x is int or x is float) or float(x) != floorf(float(x)):
			return null
		var lo := -1.0 if k in ["kd", "hs"] else 0.0
		var hi := 100.0 if k == "hs" else float(Game.COUNTER_MAX) * 100.0
		if float(x) < lo or float(x) > hi:
			return null
		out[k] = int(x)
	if int(out.wins) > int(out.matches):
		return null
	return out


## A card's content in one string: a change of any field publishes the card again.
static func card_key(c: Dictionary) -> String:
	return "%s|%s|%s|%s|%d|%s|%s" % [c.name, c.bundle, c.avatar, c.banner, int(c.level), c.signature,
		career_text(c.get("career", {}))]


static func waiting_text(kind: String, from: String, to: String, ts: int) -> String:
	return "%s|%s|%s|%d" % [kind, from, to, ts]


func _publish_card() -> void:
	_card_t = CARD_REFRESH_S
	if not _connected or _key == null or my_id == "":
		return
	var c := my_card()
	_card_sig = card_key(c)
	_card_ts = maxi(int(Time.get_unix_time_from_system()), _card_ts + 1)
	_publish(ROOT + "/p/" + my_id, card_json(c, my_id, _pk_pem, _card_ts, _key).to_utf8_buffer(), true)


## A signed card as published (`key` is the private key of `pk`; tests make cards with it too): v3
## when `c` has a "career" (my_card always has), else v2.
static func card_json(c: Dictionary, id: String, pk: String, ts: int, key: CryptoKey) -> String:
	var who := String(c.name)
	var b := String(c.bundle)
	var level := int(c.level)
	var d := {"t": "card", "v": 2, "id": id, "name": who, "bundle": b, "avatar": String(c.avatar),
		"banner": String(c.banner), "level": level, "signature": String(c.signature), "pk": pk, "ts": ts,
		"sig": _sign_with(key, card_text(id, who, b, ts)),
		"sig2": _sign_with(key, card2_text(id, who, b, String(c.avatar), String(c.banner), level, String(c.signature), ts))}
	if c.get("career") is Dictionary:
		d.v = 3
		d.career = (c.career as Dictionary).duplicate()
		d.sig3 = _sign_with(key, card3_text(id, who, b, String(c.avatar), String(c.banner), level, String(c.signature),
			career_text(c.career), ts))
	return JSON.stringify(d)


static func _sign_with(key: CryptoKey, text: String) -> String:
	return Marshalls.raw_to_base64(Crypto.new().sign(HashingContext.HASH_SHA256, text.sha256_buffer(), key))


## A friend request ("frq") or its acceptance ("fra") for `to`, signed (waiting_text): it waits
## for them as a retained message, which a phone that is online takes at once (every phone listens
## to its own requests and answers), and goes to their inbox as well, the same signed message.
func _publish_waiting(kind: String, to: String) -> void:
	if not _connected or _key == null:
		return
	var msg := waiting_msg(kind, to)
	_publish(ROOT + ("/fr/" if kind == "frq" else "/fa/") + to + "/" + my_id, JSON.stringify(msg).to_utf8_buffer(), true)
	if peers.has(to):
		_publish_json(ROOT + "/u/" + to, msg)


## The signed friend request or answer of this phone for `to`.
func waiting_msg(kind: String, to: String) -> Dictionary:
	var ts := int(Time.get_unix_time_from_system())
	return {"t": kind, "from": my_id, "to": to, "name": String(Game.profile.name), "pk": _pk_pem,
		"ts": ts, "sig": _sign(waiting_text(kind, my_id, to, ts))}


func _on_card(topic: String, payload: PackedByteArray) -> void:
	if payload.is_empty():
		var gone := topic.get_slice("/", 3)
		if directory.erase(gone):
			directory_changed.emit()
		return
	if not _dir_wants.is_empty() and _dir_queue.size() < MAX_DIRECTORY * 2:
		_dir_queue.append(payload)


## A card off the relay (any player can publish one): checked field by field, its signature verified
## (v2: "sig2" over every field; a card without "v" is v1: "sig" over the name, outfit and time),
## then listed with every shown value cleaned. A card over MAX_MESSAGE bytes, wrong types, an
## over-long field, a "|" inside a v2 field (it would blur where the signed fields part) or a level
## that is not a whole number from 0 up reject the whole card; an avatar or banner this build does
## not have shows as the default one (a newer build may have more), the level is kept to
## 1..CARD_LEVEL_MAX and the signature goes through Game.clean_text (SIGNATURE_MAX).
func _check_card(payload: PackedByteArray) -> void:
	if payload.size() > MAX_MESSAGE:
		return
	var d: Variant = JSON.parse_string(payload.get_string_from_utf8())
	if not (d is Dictionary) or String((d as Dictionary).get("t", "")) != "card":
		return
	for k in ["id", "name", "bundle", "pk", "sig"]:
		if typeof(d.get(k)) != TYPE_STRING:
			return
	if not (d.get("ts") is float or d.get("ts") is int):
		return
	var ver: Variant = d.get("v", 1)
	if not (ver is float or ver is int) or ((d as Dictionary).has("v") and float(ver) < 2.0):
		return
	var v2 := float(ver) >= 2.0
	var v3 := float(ver) >= 3.0
	var level := 0
	var career: Variant = {}
	if v3:
		career = career_from(d.get("career"))
		if career == null or typeof(d.get("sig3")) != TYPE_STRING:
			return
	if v2:
		for k in ["avatar", "banner", "signature", "sig2"]:
			if typeof(d.get(k)) != TYPE_STRING:
				return
		for k in ["name", "bundle", "avatar", "banner", "signature"]:
			if "|" in String(d[k]) or (k != "name" and k != "bundle" and String(d[k]).length() > CARD_FIELD_MAX):
				return
		var lv: Variant = d.get("level")
		if not (lv is float or lv is int) or float(lv) != floorf(float(lv)) or float(lv) < 0.0 or float(lv) > 1.0e9:
			return
		level = int(lv)
	var id := String(d.id)
	var ts := int(d.ts)
	var now := int(Time.get_unix_time_from_system())
	if id == my_id or id != String(d.pk).sha256_text().left(32) or ts > now + 600 or now - ts > CARD_MAX_AGE_S:
		return
	if directory.has(id) and int(directory[id].ts) >= ts:
		return
	if v3:
		if not verify_signed(String(d.pk), card3_text(id, String(d.name), String(d.bundle), String(d.avatar), String(d.banner),
				level, String(d.signature), career_text(career), ts), String(d.sig3)):
			return
	elif v2:
		if not verify_signed(String(d.pk), card2_text(id, String(d.name), String(d.bundle), String(d.avatar), String(d.banner),
				level, String(d.signature), ts), String(d.sig2)):
			return
	elif not verify_signed(String(d.pk), card_text(id, String(d.name), String(d.bundle), ts), String(d.sig)):
		return
	var who := Game.clean_name(String(d.name))
	var avatar := String(d.avatar) if v2 else ""
	var banner := String(d.banner) if v2 else ""
	directory[id] = {"name": who if who != "" else "PLAYER", "bundle": String(CharacterModel.bundle_info(String(d.bundle)).id),
		"pk": String(d.pk), "ts": ts, "v": 3 if v3 else (2 if v2 else 1), "career": career,
		"avatar": avatar if avatar in Game.avatar_ids() else String(Game.DEFAULT_PROFILE.avatar),
		"banner": banner if banner in Game.BANNERS else String(Game.DEFAULT_PROFILE.banner),
		"level": clampi(level, 1, CARD_LEVEL_MAX) if v2 else 0,
		"signature": Game.clean_text(String(d.signature), Game.SIGNATURE_MAX) if v2 else ""}
	if directory.size() > MAX_DIRECTORY:
		var oldest := ""
		for k: String in directory:
			if oldest == "" or int(directory[k].ts) < int(directory[oldest].ts):
				oldest = k
		directory.erase(oldest)
	if Game.is_friend(id) and who != "" and String(Game.profile.friends[id].name) != who:
		Game.add_friend(id, who)          # a friend's new name
	directory_changed.emit()


## A signed friend request or answer that waited for this phone (retained): checked, used once,
## then deleted from the relay. `charged`: it came through the inbox, whose budget it has passed.
func _on_waiting(is_request: bool, from: String, d: Dictionary, charged := false) -> void:
	var kind := "frq" if is_request else "fra"
	var topic := ROOT + ("/fr/" if is_request else "/fa/") + my_id + "/" + from
	for k in ["from", "to", "name", "pk", "sig"]:
		if typeof(d.get(k)) != TYPE_STRING:
			return
	if not (d.get("ts") is float or d.get("ts") is int) or String(d.get("t", "")) != kind:
		return
	var ts := int(d.ts)
	var now := int(Time.get_unix_time_from_system())
	if String(d.from) != from or String(d.to) != my_id or from == my_id or from != String(d.pk).sha256_text().left(32) \
			or ts > now + 600 or now - ts > REQUEST_MAX_AGE_S:
		return
	if not charged and not _inbox_take(kind, from):
		return                           # (one waiting on the relay stays there: read at the next connection)
	if not verify_signed(String(d.pk), waiting_text(kind, from, my_id, ts), String(d.sig)):
		return
	var who := Game.clean_name(String(d.name))
	if is_request:
		if Game.is_friend(from):
			_publish(topic, PackedByteArray(), true)
			_publish_waiting("fra", from)            # already friends: answer yes again
		elif Game.is_blocked(from) or not requests_allowed():
			_publish(topic, PackedByteArray(), true)     # ignored: deleted unanswered, never shown
		elif not friend_requests.has(from) and friend_requests.size() < Game.MAX_REQUESTS:
			friend_requests[from] = {"name": who if who != "" else "PLAYER", "t": ts}
			Game.save_profile()
			friends_changed.emit()
	else:
		_publish(topic, PackedByteArray(), true)
		if (Game.profile.friend_out as Dictionary).has(from):
			_became_friends(from, who)


# ---------------------------------------------------------------- friends chat (NetChat)

## A chat message to a friend (NetChat): encrypted to their public key, signed, left on the relay
## for them (retained: the last unread one waits while they are offline). "" when it went out,
## else why not: "OFFLINE", "OFF" (FRIENDS CHAT is off), "NOT A FRIEND", "EMPTY", "WAIT" (one a
## second), "NO KEY" (their key is not known yet: it comes with their player card).
func send_friend_chat(id: String, text: String) -> String:
	if not bool(Game.settings.get("friend_chat", true)):
		return "OFF"
	if not Game.is_friend(id) or Game.is_blocked(id):
		return "NOT A FRIEND"
	if not _connected or _key == null:
		return "OFFLINE"
	var line := NetChat.clean(text, NetChat.FRIEND_MAX)
	if line == "":
		return "EMPTY"
	var now := Time.get_ticks_msec()
	if _fchat_ms > 0 and now - _fchat_ms < NetChat.FRIEND_RATE_MS:
		return "WAIT"
	var ts := maxi(int(Time.get_unix_time_from_system()), NetChat.last_sent(id) + 1)
	var d := NetChat.seal(line, my_id, id, ts, friend_key(id), _key, _pk_pem)
	if d.is_empty():
		return "NO KEY"
	_fchat_ms = now
	_publish(ROOT + "/fm/" + id + "/" + my_id, JSON.stringify(d).to_utf8_buffer(), true)
	NetChat.add(id, ts, true, line)
	return ""


## TEAM / ROOM chat: a line to every member of this phone's group (a custom room is one too) over
## the group room's own end-to-end encryption ("gchat" {x: text, ts}); "" when it went, else why not
## ("NO GROUP", "OFFLINE", "EMPTY", "WAIT": one a second). Builds before this one ignore "gchat".
func send_group_chat(text: String) -> String:
	if _grp.is_empty() or bool(_grp.get("joining", false)):
		return "NO GROUP"
	if not _connected:
		return "OFFLINE"
	var line := NetChat.clean(text, NetChat.FRIEND_MAX)
	if line == "":
		return "EMPTY"
	var now := Time.get_ticks_msec()
	if _gchat_ms > 0 and now - _gchat_ms < NetChat.FRIEND_RATE_MS:
		return "WAIT"
	_gchat_ms = now
	var ts := int(Time.get_unix_time_from_system())
	_group_send({"k": "gchat", "x": line, "ts": ts})
	NetChat.group_add(String(_grp.gid), ts, true, String(Game.profile.name), line, my_id)
	group_chat_changed.emit()
	return ""


## A member's "gchat": cleaned again, at most one a second from each member (the rest dropped).
func _on_gchat(f: String, d: Dictionary) -> void:
	if typeof(d.get("x")) != TYPE_STRING or String(d.x).length() > NetChat.FRIEND_MAX * 4:
		return
	var line := NetChat.clean(String(d.x), NetChat.FRIEND_MAX)
	if line == "" or not _bucket("gc" + f, 1.0, 3.0):
		return
	var who := "PLAYER"
	for m: Dictionary in group.members:
		if String(m.id) == f:
			who = String(m.get("name", "PLAYER"))
	NetChat.group_add(String(_grp.gid), int(Time.get_unix_time_from_system()), false, who, line, f)
	group_chat_changed.emit()


## A friend's public key: from the lobby, their player card or their last message.
func friend_key(id: String) -> String:
	if peers.has(id):
		return String(peers[id].pk)
	if directory.has(id):
		return String(directory[id].pk)
	return NetChat.cached_key(id)


## A friend's message that waited for this phone (or came now): checked (NetChat.open_message),
## kept, and deleted from the relay. From anyone who is not a friend, a blocked player, or with
## FRIENDS CHAT off, it is deleted unread.
func _on_friend_chat(from: String, d: Dictionary) -> void:
	if not Game.is_player_id(from) or from == my_id:
		return
	var topic := ROOT + "/fm/" + my_id + "/" + from
	if not Game.is_friend(from) or Game.is_blocked(from) or not bool(Game.settings.get("friend_chat", true)):
		_publish(topic, PackedByteArray(), true)
		return
	if _inbox_budget < 1.0:
		return                       # (it stays on the relay: read at the next connection)
	_inbox_budget -= 1.0
	var line := NetChat.open_message(d, from, my_id, _key, int(Time.get_unix_time_from_system()), NetChat.last_received(from))
	_publish(topic, PackedByteArray(), true)
	if line == "":
		return
	NetChat.cache_key(from, String(d.pk))
	NetChat.add(from, int(d.ts), false, line)
	friend_chat_changed.emit(from)


# ---------------------------------------------------------------- custom rooms

## Someone wants the LIVE list of public rooms (`by`: the CUSTOM ROOM pages and SELECT MODE "lobby",
## a check "check"): the room cards are listened to while anyone does. The list starts from nothing
## each time the listening starts (NetRooms.reset): the relay hands over the cards of the rooms open
## now, and a room that closed meanwhile cannot linger.
func start_rooms(by := "lobby") -> void:
	var first := _rooms_wants.is_empty()
	_rooms_wants[by] = true
	if first:
		NetRooms.hub().reset()
		if _connected:
			_listen_rooms()


func stop_rooms(by := "lobby") -> void:
	if not _rooms_wants.erase(by) or not _rooms_wants.is_empty():
		return
	NetRooms.hub().reset()
	if _connected:
		_unsubscribe(ROOT + "/rm/+")


## REFRESH on the room list: the list from nothing, the relay's kept cards again.
func refresh_rooms() -> void:
	if _rooms_wants.is_empty() or not _connected:
		return
	_unsubscribe(ROOT + "/rm/+")
	_listen_rooms()
	rooms_changed.emit()


func _listen_rooms() -> void:
	NetRooms.hub().reset()
	_rooms_sub_ms = Time.get_ticks_msec()
	_subscribe(ROOT + "/rm/+")


## A message on a room card topic "/rm/<id>". Another host's: into NetRooms' queue (nothing is
## checked here: `_pump_rooms` does a few a frame). This phone's own: anything but the card it sent
## (an empty message, other bytes, an older card of its own sent again) clears or covers its card
## (on the relay only this account may publish there, mayPublish: an earlier run of the app whose
## link is still open): NetRooms says the card again, so the relay keeps the real one.
func _on_room_card(id: String, payload: PackedByteArray, kept: bool) -> void:
	var ticks := Time.get_ticks_msec()
	if id == my_id:
		if payload != _room_card_body:
			NetRooms.hub().cleared(ticks)
		return
	if not _rooms_wants.is_empty():
		NetRooms.hub().offer(id, payload, kept or ticks - _rooms_sub_ms < NetRooms.KEPT_WINDOW_MS, ticks)


## Every frame while connected: the room cards that wait for their check (NetRooms.pump) and the
## rooms whose time is up; rooms_changed when the list changed.
func _pump_rooms(ticks: int) -> void:
	if not _rooms_wants.is_empty() and NetRooms.hub().pump(int(Time.get_unix_time_from_system()), my_id, ticks):
		rooms_changed.emit()


## The relay is up (again): a room card a killed app left there goes; the card of a room open now,
## or of the room whose match this host plays (PLAYING, away_code), is said again at once (and its
## topic listened to again): clearing that one left the room off the list until its next card.
func _room_card_back() -> void:
	_room_card_code = ""
	if room_code == "" and away_code() == "":
		_publish(ROOT + "/rm/" + my_id, PackedByteArray(), true)
	else:
		NetRooms.hub().again()


## A PUBLIC room's card (scripts/net_rooms.gd: NetRooms.card_json, signed with this phone's key) as
## a retained message on this phone's own room topic; {} clears it. False when offline. Each card's
## time is at least a second after the last one's (two changes in one second are two cards, and the
## other phones keep the newer).
## Taking it back ({}): first a signed CLOSING card (NetRooms.gone_json: only this phone can make
## it, the other phones drop the room at once), then the empty retained message that clears the
## relay's copy (all a 1.10.x phone knows). again: the last card once more as it was (someone else
## cleared it). While a card is out this phone listens to its own topic for that. The times are
## this phone's own clock (never corrected from what other phones say: NetRooms, A WRONG CLOCK).
func publish_room_card(fields: Dictionary, again := false) -> bool:
	if not _connected or _key == null or my_id == "":
		return false
	var topic := ROOT + "/rm/" + my_id
	var now := int(Time.get_unix_time_from_system())
	if fields.is_empty():
		if _room_card_code != "":
			_room_card_ts = maxi(now, _room_card_ts + 1)
			_publish(topic, NetRooms.gone_json(my_id, _pk_pem, _room_card_code, _room_card_ts, _key).to_utf8_buffer())
			_unsubscribe(topic)
		_room_card_code = ""
		_room_card_body = PackedByteArray()
		_publish(topic, PackedByteArray(), true)
		return true
	if again and not _room_card_body.is_empty() and _room_card_code == String(fields.get("code", "")):
		_publish(topic, _room_card_body, true)
		return true
	if _room_card_code == "":
		_subscribe(topic)
	_room_card_code = String(fields.get("code", ""))
	_room_card_ts = maxi(now, _room_card_ts + 1)
	_room_card_body = NetRooms.card_json(fields, my_id, _pk_pem, _room_card_ts, _key).to_utf8_buffer()
	_publish(topic, _room_card_body, true)
	return true


## Opens a custom room: a random 6-digit number plus the host's numeric password. A player who
## sends both is listed in the room; the host starts the match with the room's rules.
## CUSTOM ROOM WITH SLOTS: the room is a GROUP (its own group room and keys, this phone its leader:
## the HOST) whose players joined by the code and password instead of an invite. size: the mode the
## host picked, SOLO 1 (2 places: 1 VS 1), DUO 2 (4: 2 VS 2), SQUAD 4 (8: 4 VS 4), the places in
## BLUE / ORANGE (NetGroup.places with room). A player with the right password ("ask", tagged with
## the password's key) gets the group's keys RSA-wrapped for their own key in "rin" (tagged too, so
## only a phone that knows the password could send it), then says "gjoin" in the group room and
## takes the first free place (the team with fewer players). Only the host's roster ("groster")
## counts; a player asks for an empty place with "gslot" (room_take); the host's KICK is the
## group's "gkick" (that id is never let in again while the room is open). START (room_start, the
## host's only): SOLO is the 1 vs 1 with the room's rules, DUO / SQUAD the all-human match of the
## players in their places (uneven teams allowed, empty places stay empty: never a bot).
## public: the room is listed for every player online (NetRooms: its card while the lobby is up).
func open_room(pin: String, rules: Dictionary, code := "", size := 1, public := false) -> String:
	var drawn := code != "" and code == _reserved_code     # (an ID reserve_room_code drew: any build)
	_reserved_code = ""
	return _open_room(pin, rules, code if drawn or not OS.has_feature("template") else "", size, public)     # (a chosen ID: checks only)


## A new room's ID drawn before the room opens (new_room_code), for a PAID CUSTOM room: the game's
## server is told the ID first (ServerApi.create_challenge), then open_room opens the room with it.
func reserve_room_code() -> String:
	_reserved_code = new_room_code()
	return _reserved_code


func _open_room(pin: String, rules: Dictionary, code: String, size: int, public: bool) -> String:
	close_room()
	room_public = public
	room_code = code if is_room_code(code) else new_room_code()
	room_pin = pin
	room_rules = rules_from(rules if not rules.is_empty() or size <= 1 else RoomRules.classic(size))   # ({}: today's)
	room_guest = {}
	_room_kicked = {}
	if my_id != "" and not in_session and not session_multi:
		if not group.is_empty():
			_group_close(true)            # (a room is its own group: a group this phone was in is left)
		_group_create(size if size in [1, 2, 4] else 1)
		group.room = room_code
		_grp.manual = true
		NetGroup.arrange(group.members, int(group.size), true, true)
	if _connected:
		_subscribe(ROOT + "/c/" + room_code)
	room_changed.emit()
	group_changed.emit()
	return room_code


## A new room's ID: six random digits that no room on the list says now (NetRooms: two rooms with
## one ID make a typed ID ambiguous, RoomList asks to tap the one meant), at most 8 draws. draws: the
## IDs to try first (unit checks).
func new_room_code(draws := []) -> String:
	var code := ""
	for i in 8:
		code = String(draws[i]) if i < draws.size() else "%06d" % (_crypto.generate_random_bytes(4).decode_u32(0) % 1000000)
		if NetRooms.hub().with_code(code) == 0:
			break
	return code


func close_room() -> void:
	if room_code != "" and _connected and room_code != away_code():
		_unsubscribe(ROOT + "/c/" + room_code)    # (the room of the match starting here: still heard, _on_room_ask_away)
	var was_room := in_room() and String(group.leader) == my_id
	room_code = ""
	room_public = false
	room_guest = {}
	room_tid = ""                     # (a paid room's challenge is called off by ServerApi.follow_paid)
	if was_room:
		_group_close(true)                # "gend": every player in the room hears it is closed
		group_changed.emit()


## In a CUSTOM ROOM's group: hosting it, or joined to it by its code.
func in_room() -> bool:
	return not _grp.is_empty() and String(group.get("room", "")) != ""


## The room host's START (only the host's works). SOLO: the 1 vs 1 with the room's rules
## (start_room_match). DUO / SQUAD: the all-human match of the players in their places
## (_group_launch: "gstart" to every player), uneven teams allowed, empty places staying empty.
## "" when it goes, else the notice to show.
func room_start() -> String:
	if not in_room() or String(group.leader) != my_id:
		return "ONLY THE HOST CAN START"
	if in_session or session_multi or not _outgoing.is_empty():
		return "A MATCH IS ALREADY STARTING"
	if not _connected:
		return "OFFLINE: THE MATCH NEEDS THE INTERNET"
	var size := int(group.size)
	if size == 1:
		return "" if start_room_match() else "WAITING FOR A PLAYER"
	if NetGroup.plan(group.members, size) != "match":
		return "BOTH TEAMS NEED A PLAYER"
	_group_launch(size)
	return ""


## A tap on an empty place of the room (team 0 BLUE / 1 ORANGE, place 0..): the host takes it at
## once; a player asks the host ("gslot") and its roster then shows the move. False outside a room
## (or still joining it) or when the place is not a free one.
func room_take(team: int, place: int) -> bool:
	if not in_room() or bool(_grp.joining) or place < 0:
		return false
	var size := int(group.size)
	var slot := team * NetGroup.per_team(size) + place
	if String(group.leader) == my_id:
		if not NetGroup.take_empty(group.members, my_id, team, slot, size):
			return false
		_group_roster()
		group_changed.emit()
		return true
	if not NetGroup.take_empty((group.members as Array).duplicate(true), my_id, team, slot, size):
		return false
	_group_send({"k": "gslot", "t": team, "s": slot})
	return true


## Starts the hosted room's match with the player who joined it.
func start_room_match() -> bool:
	if room_guest.is_empty():
		return false
	var key := _room_key(room_code, room_pin)
	var rr := RoomRules.text(room_rules)
	var ok := invite(String(room_guest.id), {"rc": _room_tag(key, "inv", my_id), "rules": room_rules,
		"rr": rr, "rrt": _room_tag(key, "rules" + rr, my_id)})
	if ok:
		session_rules = room_rules
	return ok


## The match of the room this phone is in starts (the lobby, before it closes or leaves the room,
## which cannot be joined while its match runs): the room is remembered, so `room_resume` brings
## its players together again after the match. The host: its ID, password, rules, size and whether
## it is listed. A player: the room's ID and the password's key, only when the host's roster said
## it opens the room again ("ra": a host of an older version does not).
## The host's room, meanwhile, still answers asks to join it (_on_room_ask_away): its players who
## left the match early wait for it (room_held) instead of giving up while the match or its results
## run on here. Its KICKs stay with it.
func room_keep() -> void:
	var was := room_again
	room_again = {}
	if room_code != "" and in_room() and String(group.leader) == my_id:
		var ids := {}                     # (the room's players now: the ones its asks are answered for first, _on_room_ask_away)
		for m: Dictionary in group.get("members", []):
			if String(m.get("id", "")) != my_id:
				ids[String(m.get("id", ""))] = true
		if not room_guest.is_empty():
			ids[String(room_guest.get("id", ""))] = true
		room_again = {"host": true, "code": room_code, "pin": room_pin, "rules": room_rules.duplicate(true),
			"size": int(group.get("size", 1)), "public": room_public, "kicked": _room_kicked.duplicate(),
			"filled": (group.get("members", []) as Array).size(), "ids": ids, "team": _room_team()}
		if String(was.get("code", "")) != room_code:
			_room_away_end(was)
		return
	_room_away_end(was)                  # (another match than the room's: the room it waited for will not open again)
	var j: Dictionary = _join
	var ok := _host_reopens and join_state == "in"
	if j.is_empty() and not _left_room.is_empty() and bool(_left_room.j.get("started", false)) and Time.get_ticks_msec() - int(_left_room.ms) < 10000:
		j = _left_room.j                 # (the host's "room closed" came after the room's START, before this phone's match start)
		ok = bool(_left_room.ok)
	if ok and not j.is_empty():
		room_again = {"host": false, "code": String(j.code), "key": j.key, "hid": String(j.get("host", "")), "pk": String(j.get("pk", "")),
			"pw": bool(j.get("pw", false)), "team": _room_team()}


## This phone's team in its room now (0 BLUE, 1 ORANGE; -1 none): the results of the room's match
## name the sides as the room's page did (ResultsScreen.room_sides).
func _room_team() -> int:
	for m: Dictionary in group.get("members", []):
		if String(m.get("id", "")) == my_id:
			return clampi(int(m.get("team", -1)), -1, 1)
	return -1


## Back in the lobby after a room's match (room_keep): the host opens the same room again (same ID,
## password, rules, listed as before); a player asks to be let in again and waits for the host up
## to REJOIN_TIMEOUT_MS (room_waiting_host). False when there is no room to come back to.
func room_resume() -> bool:
	var r := room_again
	room_again = {}
	if r.is_empty() or my_id == "" or in_session or session_multi or room_code != "" or join_state != "" or not group.is_empty():
		_room_away_end(r)
		return false
	if bool(r.host):
		_open_room(String(r.pin), r.rules, String(r.code), int(r.size), bool(r.public))
		_room_kicked = (r.get("kicked", {}) as Dictionary).duplicate()     # (KICKed before the match: still not let in)
		return true
	_join = {"code": String(r.code), "key": r.key, "t": Time.get_ticks_msec(), "ask_t": 0.0, "again": true, "pw": bool(r.get("pw", false)),
		"an": _crypto.generate_random_bytes(8).hex_encode(), "host": String(r.get("hid", "")), "pk": String(r.get("pk", ""))}
	join_state = "asking"
	room_notice = ""
	room_changed.emit()
	return true


## Whether the room this phone hosts or sits in has a password (a player: it typed one to get in).
func room_locked() -> bool:
	return room_pin != "" if room_code != "" else bool(_join.get("pw", false))


## Whether the room this phone hosts or sits in is listed for every player: 1 yes, 0 no, -1 not
## known (a player in a room of a host before 1.12, joined by its ID).
func room_listed() -> int:
	return (1 if room_public else 0) if room_code != "" else joined_public


## Asking to be let back into the room this phone played a match from, while its host is not back yet.
func room_waiting_host() -> bool:
	return join_state == "asking" and bool(_join.get("again", false))


## Asking to join a room whose host said it is in the room's match or on its results ("rwait",
## signed by the host this join is tied to): the join waits for as long as the host keeps saying so
## (HELD_GAP_MS after its last word) instead of giving up.
func room_held() -> bool:
	return join_state == "asking" and _join.has("held")


## The ID of the room this phone hosts and plays the match of, or whose results it is on
## (room_again): asks to join it are still answered then (_on_room_ask_away). "" when none.
func away_code() -> String:
	return String(room_again.code) if bool(room_again.get("host", false)) else ""


## The host away in its room's match (or on its results, room_again): a player with the room's
## password who asks to join is told to wait ("rwait", signed for that ask like "rin": only a join
## tied to this host takes it, Cloud._on_room_answer). The room opens again when this phone is back
## in the lobby (room_resume) and lets them in then; a KICKed player is not answered, a wrong
## password is answered once the room is open again. An asker without a nonce (a build before 1.11
## that would not check the signature) is not answered either: it waits as before. Only the room's
## players at its START (room_again.ids) and the first AWAY_NEW others whose key loads are answered,
## the room's players with a signing budget of their own: made-up ids (anyone who knows the password
## can send asks under as many as it likes) cost this phone no signature and leave them unanswered.
func _on_room_ask_away(d: Dictionary) -> void:
	var from := String(d.get("from", "")) if typeof(d.get("from")) == TYPE_STRING else ""
	if String(d.get("t", "")) != "ask" or not is_id_text(from) or from == my_id or _inbox_budget < 1.0 or Game.is_blocked(from):
		return
	_inbox_budget -= 1.0
	if typeof(d.get("pk")) != TYPE_STRING or String(d.pk).length() > 1200 or from != String(d.pk).sha256_text().left(32):
		return
	var an := String(d.an) if typeof(d.get("an")) == TYPE_STRING and String(d.an).length() <= 32 and String(d.an).is_valid_hex_number() else ""
	if an == "" or (room_again.get("kicked", {}) as Dictionary).has(from):
		return
	var code := String(room_again.code)
	if not room_again.has("k"):
		room_again.k = _room_key(code, String(room_again.pin))    # (once: the key is slow to make on purpose)
	if typeof(d.get("mac")) != TYPE_STRING or not _crypto.constant_time_compare(
			_room_tag(room_again.k, "ask", from).to_utf8_buffer(), String(d.mac).to_utf8_buffer()):
		return
	var asked: Dictionary = room_again.get("asked", {})
	var ids: Dictionary = room_again.get("ids", {})
	if not ids.has(from) and not asked.has(from):
		var others := asked.keys().filter(func(id: String) -> bool: return not ids.has(id)).size()
		if others >= AWAY_NEW or asked.size() >= AWAY_ASKERS or CryptoKey.new().load_from_string(String(d.pk), true) != OK:
			return
	if asked.has(from) or asked.size() < AWAY_ASKERS:
		asked[from] = an
		room_again.asked = asked
	_room_answer(from, {"t": "rwait", "from": my_id, "code": code}, an, code, "rsig-k" if ids.has(from) else "rsig")


## The room this host was away from (room_again) will not open again (another match started, or
## the lobby could not open it): its asks are no longer heard and each player who asked to come back
## hears so at once ("rend", signed: its join ends, Cloud._on_room_answer).
func _room_away_end(r: Dictionary) -> void:
	if not bool(r.get("host", false)):
		return
	var code := String(r.code)
	if NetRooms.hub().hosting == code and room_code != code:
		NetRooms.hub().stop(self)        # (its PLAYING card goes: the room will not open again)
	if _connected and room_code != code:
		_unsubscribe(ROOT + "/c/" + code)
	var asked: Dictionary = r.get("asked", {})
	for id: String in asked:
		_room_answer(id, {"t": "rend", "from": my_id, "code": code}, String(asked[id]), code)


## The ID of the room this phone asks to join or is in as a player ("" when none).
func joining_code() -> String:
	return String(_join.get("code", ""))


## The ID of the room whose START reached this phone as a player while its match is on its way: the
## join that START came for, or the room its host closed for that match a moment ago (room_keep's
## window); "" otherwise. A PAID CUSTOM room's challenge stays this match's meanwhile (ServerApi).
func room_started_code() -> String:
	if bool(_join.get("started", false)):
		return String(_join.get("code", ""))
	var j: Dictionary = _left_room.get("j", {})
	if bool(j.get("started", false)) and Time.get_ticks_msec() - int(_left_room.get("ms", 0)) < 10000:
		return String(j.get("code", ""))
	return ""


## The host this join is tied to, as join_room takes it ({"id", "pk", "code", "sv"}; {} when none:
## TRY ANOTHER PASSWORD asks the same host again).
func join_card() -> Dictionary:
	if String(_join.get("host", "")) == "":
		return {}
	return {"id": String(_join.host), "pk": String(_join.get("pk", "")), "code": String(_join.get("code", "")), "sv": NetRooms.SIGNS}


## Asks to join a custom room with its number and password; join_state tells how it goes.
## host: the room's card when it was picked from the list ({"id", "pk"}: NetRooms): only that host's
## signed answers count then, so nobody else can answer in its place. Without it (a typed ID) the
## first host that proves itself with a signed answer is this join's host; an answer without a
## signature (a 1.10.x host's) counts only when no signed one came within ANSWER_WAIT_MS.
func join_room(code: String, pin: String, host := {}) -> void:
	if not is_room_code(code):
		_join = {}                   # (no room has that ID: never asked on a topic the relay refuses)
		join_state = "none"
		room_notice = ""
		room_changed.emit()
		return
	_join = {"code": code, "key": _room_key(code, pin), "t": Time.get_ticks_msec(), "ask_t": 0.0, "pw": pin != "",
		"an": _crypto.generate_random_bytes(8).hex_encode(), "host": String(host.get("id", "")), "pk": String(host.get("pk", ""))}
	joined_public = 1 if not host.is_empty() else -1     # (picked from the list: a listed room)
	join_state = "asking"
	room_notice = ""
	_host_reopens = false            # (only this room's host can say it opens the room again: its roster)
	room_changed.emit()


## Stops joining; a player in the room's group leaves it ("gleave").
func leave_join() -> void:
	_join = {}
	join_state = ""
	_host_reopens = false
	if in_room() and String(group.leader) != my_id:
		_group_close(true)
		group_changed.emit()


## A joiner: the host's "rin" carries its room group's keys, RSA-wrapped for this phone's key and
## tagged with the password's key over the wrapped part and the host's id. This phone then joins the
## group as an invitee does (answer_group_invite): "gjoin" until the host's roster has it.
## hn (the host's counter in its signed YES, room_yes; -1 none): the host's messages count from the
## next one on, so one it sent before this phone came in, sent again off the relay, counts for nothing.
func _room_enter(host: String, d: Dictionary, hn := -1) -> void:
	var sec_text := String(d.sec)
	if in_room() or in_session or session_multi or _key == null or not _room_proof(host, d):
		return
	var sec := _crypto.decrypt(_key, Marshalls.base64_to_raw(sec_text))
	if sec.size() != 81 or not int(sec[80]) in [1, 2, 4]:
		return
	if not group.is_empty():
		_group_close(true)                # (a group this phone was in is left for the room)
	var gid := sec.slice(0, 16).hex_encode()
	_grp = {"gid": gid, "aes": sec.slice(16, 48), "mac": sec.slice(48, 80), "seq": _group_seq0(), "their": {}, "seen": {}, "invited": {},
		"beat_t": GROUP_BEAT_S, "join_t": 0.0, "leader_ms": Time.get_ticks_msec(), "join_ms": Time.get_ticks_msec(), "joining": true, "manual": true}
	group = {"gid": gid, "leader": host, "members": [{"id": host, "name": "HOST", "bundle": "default", "team": 0, "slot": 0}],
		"status": "joining", "mode": "lonewolf", "size": int(sec[80]), "room": String(_join.code)}
	# (a host that proved itself: its roster, KICK, CLOSE and START count only with its signature, _on_group)
	_grp.host_pk = String(_join.get("pk", "")) if String(_join.get("host", "")) == host else ""
	if hn >= 0 and String(_grp.host_pk) != "":
		_grp.ctl_n = hn                   # (_room_ctl: the host's signed roster, KICK, CLOSE and START)
		(_grp.their as Dictionary)[host] = hn     # (its other messages: the chat)
	_subscribe(ROOT + "/g/" + gid)
	group_changed.emit()


## Whether a host's "rin" proves the room's password: its keys ("sec") tagged with the password's key
## over the keys and the host's id ("rt"; only a phone that knows the password could make it).
func _room_proof(host: String, d: Dictionary) -> bool:
	return typeof(d.get("sec")) == TYPE_STRING and typeof(d.get("rt")) == TYPE_STRING and String(d.sec).length() <= 1024 \
		and _crypto.constant_time_compare(_room_tag(_join.key, "rin" + String(d.sec), host).to_utf8_buffer(), String(d.rt).to_utf8_buffer())


## Whether a room host's answer says its game has other gun numbers than this one (same_numbers):
## a YES without this build's "wv" (hosts up to 1.13.0 say none), or a NO that names another. Such a
## host's room is never joined from here (join_state "version"): its match would not start, and a
## PAID CUSTOM room's fee comes back while the room has not started (ServerApi.follow_paid).
static func answer_other_numbers(d: Dictionary) -> bool:
	if String(d.get("t", "")) == "rin":
		return not same_numbers(d)
	return d.has("wv") and not same_numbers(d)


## A room host's answer to this phone's ask ("rin": let in, with the room group's keys; "rno": a
## wrong password, or full). SIGNED (this version's host: its key, the ask's nonce "an", what it
## says): from the host this join is tied to it counts at once, from anyone else never; a join tied
## to no host yet (a typed ID) takes for its own the host of the first signed "rin" whose keys
## open THIS room (they are tagged with the password's key): a signature proves only its signer's
## key, and anyone who hears the ask in the clear could sign a YES of its own. A signed "rin" that
## proves no password (no keys, a wrong tag) ties nothing, changes nothing and does not renew the
## join's patience. NOT signed (a 1.10.x host), or a "rno" for a join tied to no host: held
## ANSWER_WAIT_MS (_room_answer_late), so whoever answers faster than the real host cannot turn the
## join away or into another room. "rwait" / "rend" (the host plays the room's match, or is on its
## results: _on_room_ask_away) count only signed by the host this join is tied to, while asking:
## the join waits on (room_held), or ends ("closed": the room will not open again).
func _on_room_answer(from: String, d: Dictionary) -> void:
	var bound := String(_join.get("host", ""))
	var kind := String(d.t)
	var later := kind in ["rwait", "rend"]
	if typeof(d.get("sig")) == TYPE_STRING:
		if (bound != "" and from != bound) or typeof(d.get("pk")) != TYPE_STRING or typeof(d.get("an")) != TYPE_STRING \
				or String(d.an) != String(_join.get("an", "-")) or String(d.pk).length() > 1200 or from != String(d.pk).sha256_text().left(32):
			return
		var sec := String(d.sec) if typeof(d.get("sec")) == TYPE_STRING else ""
		var full := typeof(d.get("full")) == TYPE_BOOL and bool(d.full)
		var hn := answer_counter(d.get("hn"))
		var wv := answer_counter(d.get("wv"))
		if sec.length() > 1024 or (later and bound == "") or not _bucket("ra" + from, 2.0, 6.0) \
				or not verify_signed(String(d.pk), room_answer_text(kind, String(_join.code), my_id, String(d.an), full, sec, hn, wv), String(d.sig)):
			return
		if later:
			# The host this join is tied to plays the room's match (or is on its results): the join
			# waits for it, for as long as it says so (room_held), or ends at its word ("rend").
			if join_state != "asking":
				return
			if kind == "rend":
				join_state = "closed"
				_join.erase("held")
				room_changed.emit()
				return
			_join.t = Time.get_ticks_msec()
			if not _join.has("held"):
				_join.held = true
				room_changed.emit()
			return
		if bound == "" and kind == "rin":
			# (a typed ID: tied to this host only once its keys open the room, the password's proof)
			if sec == "" or join_state != "asking" or in_room():
				return
			if answer_other_numbers(d):
				# (another version's host: its YES, proven by the password's tag, ends the join; it
				# ties nothing and opens no group)
				if _room_proof(from, d):
					_join.erase("pend")
					_room_answer_apply(from, d, hn)
				return
			_join.host = from
			_join.pk = String(d.pk)
			_room_enter(from, d, hn)
			if not in_room():
				_join.host = ""
				_join.pk = ""
				return
			bound = from
		if bound != "":
			_join.erase("pend")
			_room_answer_apply(from, d, hn)
			return
	elif bound != "" or later:
		return                       # (this join's host signs: an answer without a signature is not its)
	var pend: Array = _join.get("pend", [])
	if pend.size() < 4:
		pend.append({"from": from, "d": d, "ms": Time.get_ticks_msec()})
		_join.pend = pend


## The held room answers whose wait is over (no signed YES came): a YES that gets this phone in
## counts before a NO (whoever answers first with a NO does not turn the join away), else the first NO.
func _room_answer_late(now: int) -> void:
	var pend: Array = _join.get("pend", [])
	if pend.is_empty() or now - int(pend[0].ms) < ANSWER_WAIT_MS:
		return
	_join.erase("pend")
	if not join_state in ["asking", "in"] or String(_join.get("host", "")) != "":
		return
	var was := join_state
	for p: Dictionary in pend:
		if String(p.d.t) == "rin":
			_room_answer_apply(String(p.from), p.d)
			if join_state == "in" and (was != "in" or in_room()):
				return
	if join_state == "version":
		return                       # (a YES of another version's host: that is the answer, not a NO)
	for p: Dictionary in pend:
		if String(p.d.t) != "rin":
			_room_answer_apply(String(p.from), p.d)
			return


## (hn: the host's counter its signed YES carried, -1 for none: an unsigned answer's is never taken)
## A host of another version (answer_other_numbers): "version", the join ends (no keys taken).
func _room_answer_apply(from: String, d: Dictionary, hn := -1) -> void:
	var state := "in" if String(d.t) == "rin" else ("full" if typeof(d.get("full")) == TYPE_BOOL and bool(d.full) else "wrong")
	if answer_other_numbers(d):
		state = "version"
	if state == "in" and typeof(d.get("sec")) == TYPE_STRING:
		_room_enter(from, d, hn)         # a room with slots: its group's keys
		if not in_room():
			return                       # (keys that are not this room's: the join goes on asking, its patience not renewed)
	_join.t = Time.get_ticks_msec()
	if state != join_state:
		join_state = state
		room_changed.emit()


## What a room's host signs in its answer to a join ask. hn: the host's message counter in a YES to a
## player of this version (room_yes), -1 for none (the text exactly as a 1.10.x / 1.11.0 player checks it).
## wv: the host's gun numbers (Weapons.NUMBERS_V) in its answer to a player whose ask said its own
## (1.14 on), -1 for none (the text exactly as a player up to 1.13.0 checks it).
static func room_answer_text(kind: String, code: String, to: String, an: String, full: bool, sec: String, hn := -1, wv := -1) -> String:
	var text := "ra|%s|%s|%s|%s|%s|%s" % [kind, code, to, an, "1" if full else "0", sec]
	if hn >= 0:
		text += "|hn%d" % hn
	return text if wv < 0 else text + "|wv%d" % wv


## The host's counter "hn" off the wire: a whole number >= 0 (a JSON number stays exact below 2^53),
## else -1 (none: the answer is checked as a 1.11.0 host signs it).
static func answer_counter(v: Variant) -> int:
	if not (v is float or v is int) or float(v) != floorf(float(v)) or float(v) < 0.0 or float(v) > 9.0e15:
		return -1
	return int(v)


## What a room's host signs of a message only it may send in its room (ROOM_SIGNED): the room's
## group, the message's counter (an old one sent again is refused) and the message as text.
static func room_ctl_text(gid: String, n: int, ct: String) -> String:
	return "rc|%s|%d|%s" % [gid, n, ct]


## Whether the START of a 1 vs 1 room ("inv" with the room's tag) comes from the room's host: the
## host this join is tied to (its signed challenge), else the host of the room this phone is in.
func _room_host_says(from: String, d: Dictionary) -> bool:
	var bound := String(_join.get("host", ""))
	if bound != "":
		return from == bound and invite_proven(d, from)
	return not in_room() or from == String(group.leader)


## The host's answer to a join ask, signed when the asker sent a nonce ("an": this version's does):
## nobody else can then answer in this host's place. The same answer is signed once. code: the
## room's ID (the open room's; the room of the match running here for "rwait" / "rend"). budget: the
## key of the signing budget ("rsig"; the room's own players asking a host away have "rsig-k").
func _room_answer(to: String, msg: Dictionary, an: String, code := "", budget := "rsig") -> void:
	if an != "" and _key != null:
		var text := room_answer_text(String(msg.t), code if code != "" else room_code, to, an, bool(msg.get("full", false)), String(msg.get("sec", "")),
			int(msg.get("hn", -1)), int(msg.get("wv", -1)))
		var had: Array = _ans_sig.get(to, [])
		if had.size() != 2 or String(had[0]) != text:
			had = []
			if _bucket(budget, 1.5, 6.0):    # (a flood of asks costs this phone no more signatures than that:
				if _ans_sig.size() > 64:     #  an answer over it goes out unsigned, its asker asks again)
					_ans_sig.clear()
				had = [text, _sign(text)]
				_ans_sig[to] = had
		if had.size() == 2:
			msg.an = an
			msg.pk = _pk_pem
			msg.sig = String(had[1])
	_publish_json(ROOT + "/u/" + to, msg)


## This phone is out of the room it joined (KICK, the host closed it, the host gone): the join ends
## and the lobby says why once (room_notice with room_changed). A match that started from the room
## says nothing (the room closes then).
func _room_gone(why: String) -> void:
	var code := String(group.get("room", ""))
	# (room_keep: a room its host CLOSED after the room's START came (_join.started) and a moment before this
	# phone's match start is the room of that match; a plain CLOSE ROOM, a KICK or a host that left never
	# brings a player back, whatever match starts next)
	_left_room = {"j": _join.duplicate(), "ok": _host_reopens and join_state == "in" and why.contains("CLOSED"), "ms": Time.get_ticks_msec()}
	_group_close(false)
	_join = {}
	join_state = ""
	if not in_session and not session_multi:
		room_notice = why % code
	room_changed.emit()
	group_changed.emit()


## The host lets a player with the right password into its room's group: a place waits for them
## (_grp.invited, as for a group invite, kept while they keep asking). False when the room is full.
func _room_let_in(from: String) -> bool:
	if _group_has(from):
		return true
	var inv: Dictionary = _grp.invited
	if not inv.has(from) and (group.members as Array).size() + inv.size() >= NetGroup.cap(int(group.size), true):
		return false
	inv[from] = Time.get_ticks_msec()
	return true


## The room group's id, keys and size (16 + 32 + 32 + 1 bytes) RSA-wrapped for a player's key, as
## base64 ("" when that key is no key).
func _room_sec(pk: String) -> String:
	var pub := CryptoKey.new()
	if pub.load_from_string(pk, true) != OK:
		return ""
	var sec := String(_grp.gid).hex_decode()
	sec.append_array(_grp.aes)
	sec.append_array(_grp.mac)
	sec.append(int(group.size))
	var wrapped := _crypto.encrypt(pub, sec)
	return Marshalls.raw_to_base64(wrapped) if not wrapped.is_empty() else ""


func _on_room_ask(d: Dictionary) -> void:
	var from := String(d.get("from", "")) if typeof(d.get("from")) == TYPE_STRING else ""
	if String(d.get("t", "")) != "ask" or not is_id_text(from) or from == my_id or _inbox_budget < 1.0 or Game.is_blocked(from):
		return
	_inbox_budget -= 1.0
	if typeof(d.get("pk")) != TYPE_STRING or String(d.pk).length() > 1200 or from != String(d.pk).sha256_text().left(32):
		return
	var key := _room_key(room_code, room_pin)
	var right := typeof(d.get("mac")) == TYPE_STRING and _crypto.constant_time_compare(
		_room_tag(key, "ask", from).to_utf8_buffer(), String(d.mac).to_utf8_buffer())
	var an := String(d.an) if typeof(d.get("an")) == TYPE_STRING and String(d.an).length() <= 32 and String(d.an).is_valid_hex_number() else ""
	# (an asker that said its gun numbers, "wv" (1.14 on): every answer says this host's, signed with it)
	var says_wv := d.get("wv") is float or d.get("wv") is int
	if not right:
		_room_answer(from, _answer_wv({"t": "rno", "from": my_id, "code": room_code}, says_wv), an)
		return
	if _room_kicked.has(from):
		return                       # KICKed from this room: not let in again
	var old_build := not (d.get("rv") is float or d.get("rv") is int)
	var team_room := in_room() and int(group.size) > 1
	if old_build and (not RoomRules.is_classic(room_rules, true) if team_room else RoomRules.needs_new(room_rules)):
		# An older build (no "rv") plays a DUO / SQUAD room by today's rules whatever the room's,
		# and a SOLO room by its rounds / ammo / walls / frags only: it would play this room's
		# rules differently, so it is not let in (it reads ROOM IS FULL).
		_room_answer(from, {"t": "rno", "from": my_id, "code": room_code, "full": true}, an)
		return
	if not same_numbers(d):
		# Another build's gun numbers (no "wv": every build up to 1.13.0; or another one): its match
		# with this room's players would never start (the handshake, same_numbers), so it is not let
		# in, before anyone's START and while a PAID CUSTOM room's fee still comes back (its game
		# calls the join off: ROOM IS FULL; this version's reads ANOTHER VERSION from the "wv").
		_room_answer(from, _answer_wv({"t": "rno", "from": my_id, "code": room_code, "full": true}, says_wv), an)
		return
	var slots := in_room()
	if slots and not _room_let_in(from):
		_room_answer(from, _answer_wv({"t": "rno", "from": my_id, "code": room_code, "full": true}, says_wv), an)
		return
	if slots and (d.get("hv") is float or d.get("hv") is int):
		# (this version's player: what it says in the room counts only with its "sg" under this key,
		# _on_group; an older player's, without "hv", as before)
		var signers: Dictionary = _grp.get("signers", {})
		signers[from] = String(d.pk)
		_grp.signers = signers
	if not slots and not room_guest.is_empty() and String(room_guest.id) != from:
		return                       # the room is full (1 vs 1)
	var who := Game.clean_name(String(d.get("name", ""))) if typeof(d.get("name")) == TYPE_STRING else ""
	var b := String(CharacterModel.bundle_info(String(d.get("bundle", "default")) if typeof(d.get("bundle")) == TYPE_STRING else "default").id)
	peers[from] = {"name": who if who != "" else "PLAYER", "bundle": b, "pk": String(d.pk), "seen": Time.get_ticks_msec()}
	var fresh := false
	if not slots or (int(group.size) == 1 and room_guest.is_empty()):
		fresh = room_guest.is_empty()
		room_guest = {"id": from, "name": String(peers[from].name)}      # (the 1 vs 1's other player)
	var msg := {"t": "rin", "from": my_id, "code": room_code}
	if slots and not _group_has(from):
		msg = room_yes(String(d.pk), key, d.get("hv") is float or d.get("hv") is int)
	_room_answer(from, _answer_wv(msg, true), an)
	if fresh:
		room_changed.emit()


## A host's answer with its gun numbers ("wv": Weapons.NUMBERS_V) when its asker said its own:
## signed with the answer (room_answer_text), so no copy on the way can change it.
static func _answer_wv(msg: Dictionary, says_wv: bool) -> Dictionary:
	if says_wv:
		msg.wv = Weapons.NUMBERS_V
	return msg


## The host's YES to a player it lets into its room's group: the group's keys RSA-wrapped for the
## player's key ("sec"), tagged with the password's key ("rt"); for a player of this version (its ask
## said "hv") also this host's message counter now ("hn"), signed with the answer
## (room_answer_text): a message the host sent before is then not taken from the relay again
## (_room_enter: nothing older than "hn" counts there). A 1.10.x / 1.11.0 player asks without "hv".
func room_yes(to_pk: String, key: PackedByteArray, new_reader: bool) -> Dictionary:
	var msg := {"t": "rin", "from": my_id, "code": room_code}
	var sec := _room_sec(to_pk)
	if sec != "":
		msg.sec = sec
		msg.rt = _room_tag(key, "rin" + sec, my_id)
		if new_reader:
			msg.hn = int(_grp.seq)
	return msg


## The room password's key (stretched a little: it is only a few digits).
func _room_key(code: String, pin: String) -> PackedByteArray:
	var k := ("lonewolfarena-room|%s|%s" % [code, pin]).sha256_buffer()
	for i in 2000:
		k = _crypto.hmac_digest(HashingContext.HASH_SHA256, k, code.to_utf8_buffer())
	return k


func _room_tag(key: PackedByteArray, what: String, sender: String) -> String:
	return _crypto.hmac_digest(HashingContext.HASH_SHA256, key, (what + sender).to_utf8_buffer()).hex_encode()


## A room's rules from untrusted data: known keys only, values in range.
## (RoomRules.sanitize: today's four keys as before, and this build's other rules.)
static func rules_from(v: Variant) -> Dictionary:
	return RoomRules.sanitize(v)


## The rules of the room this phone is in: its own room's, or the one it joined ({} out of a room).
func room_rules_now() -> Dictionary:
	if not in_room():
		return {}
	return room_rules if String(group.leader) == my_id else joined_rules


# ---------------------------------------------------------------- the room (end-to-end encrypted)

## Whether a room handshake ("join" / "joined") comes from a build with this one's gun numbers:
## its "wv" is Weapons.NUMBERS_V (builds up to 1.13.0 say none). A hit is worked out on the
## shooter's phone and its armour on the target's (and each bounds the other's reports by its own
## numbers), so two builds with other numbers never play each other: over the relay this check, on
## the local network Lan.PROTOCOL, in a QUICK MATCH search the kinds (SEEK_KIND).
static func same_numbers(d: Dictionary) -> bool:
	var v: Variant = d.get("wv")
	return (v is int or v is float) and int(v) == Weapons.NUMBERS_V


## A 1 vs 1's (or a two-phone DUO's) other phone has other gun numbers: no match. Before one starts,
## this phone says "bye" (an older build that took this phone's "join" already loads its match: it
## ends it, nothing counted), leaves the room and tells its player (numbers_clash): the challenger
## as a challenge that did not go through (invite_answered), the one who accepted as a duel that did
## not start (invite_failed). A match under way stays as it is (its handshake was this build's).
func _other_numbers() -> void:
	if in_session:
		return
	var who := String(opponent.get("name", "PLAYER"))
	numbers_clash = who
	_room_send({"k": "ev", "e": "bye", "d": []})
	if not _outgoing.is_empty():
		cancel_invite(true)
		invite_unanswered = false
		invite_answered.emit(false, who)
	else:
		_leave_room()
		invite_failed.emit(who)


## An all-human match's member with other gun numbers is LEFT here from the start (nothing of it
## counts here; the host starts without it); its host with other numbers: no match here at all
## (this phone gives it up as one whose host never answers).
func _numbers_member(f: String) -> void:
	for e: Dictionary in session_roster:
		if String(e.get("id", "")) == f:
			numbers_clash = String(e.get("name", "PLAYER"))
	if f != session_host_id:
		_multi_member_left(f)
	elif not in_session:
		_multi_abort()


func _room_send(d: Dictionary) -> void:
	if _room == "":
		return
	_publish(ROOT + "/r/" + _room, _room_packet(d))


## A room message as it goes out: version byte, IV, the AES-256-CBC of the JSON (with this phone's
## id and the next counter), then the HMAC-SHA256 over all of that. In an all-human match it carries
## a tag for every member this phone gave a pair key ("a", _mk_tag).
func _room_packet(d: Dictionary) -> PackedByteArray:
	_seq += 1
	if _seq_kept > 0 and _seq >= _seq_kept - 100:
		_save_resume()               # (the file's counter keeps ahead of the one in use)
	if session_multi and not _multi.is_empty():
		_mk_tag(d, _seq)
	return _seal(d, my_id, _seq, _aes, _mac)


## A sealed room packet (a match room's or a group room's, by the keys): sender `from`, counter `n`.
func _seal(d: Dictionary, from: String, n: int, aes: PackedByteArray, mac: PackedByteArray) -> PackedByteArray:
	d["f"] = from
	d["n"] = n
	var plain := JSON.stringify(d).to_utf8_buffer()
	var pad := 16 - plain.size() % 16
	for i in pad:
		plain.append(pad)
	var iv := _crypto.generate_random_bytes(16)
	var ctx := AESContext.new()
	ctx.start(AESContext.MODE_CBC_ENCRYPT, aes, iv)
	var body := PackedByteArray([1])
	body.append_array(iv)
	body.append_array(ctx.update(plain))
	ctx.finish()
	body.append_array(_crypto.hmac_digest(HashingContext.HASH_SHA256, mac, body))
	return body


## A room packet opened with these keys: what it says (with its sender "f" and counter "n"), or {}
## when it is not from a holder of the keys or is malformed. The counter is the caller's to check.
func _unseal(msg: PackedByteArray, aes: PackedByteArray, mac: PackedByteArray) -> Dictionary:
	if aes.size() != 32 or mac.size() != 32 or msg.size() < 1 + 16 + 16 + 32 or msg[0] != 1 or (msg.size() - 49) % 16 != 0:
		return {}
	var body := msg.slice(0, msg.size() - 32)
	if not _crypto.constant_time_compare(_crypto.hmac_digest(HashingContext.HASH_SHA256, mac, body), msg.slice(msg.size() - 32)):
		return {}                    # not from a phone that holds this room's keys
	var ctx := AESContext.new()
	ctx.start(AESContext.MODE_CBC_DECRYPT, aes, body.slice(1, 17))
	var plain := ctx.update(body.slice(17))
	ctx.finish()
	var pad := plain[plain.size() - 1] if plain.size() > 0 else 0
	if pad < 1 or pad > 16:
		return {}
	var d: Variant = JSON.parse_string(plain.slice(0, plain.size() - pad).get_string_from_utf8())
	if not d is Dictionary or typeof((d as Dictionary).get("f")) != TYPE_STRING:
		return {}
	var n: Variant = (d as Dictionary).get("n", 0)
	if typeof(n) != TYPE_FLOAT and typeof(n) != TYPE_INT:
		return {}
	return d as Dictionary


func _on_room(msg: PackedByteArray) -> void:
	var d := _unseal(msg, _aes, _mac)
	if d.is_empty():
		return
	if session_multi:
		_on_multi(d)
		return
	if String(d.get("f", "")) != String(opponent.get("id", "")):
		return                       # our own message coming back, or someone else's
	var n: Variant = d.get("n", 0)
	if int(n) <= _their_seq:
		return                       # replayed (the relay keeps one sender's messages in order)
	_their_seq = int(n)
	_last_heard = Time.get_ticks_msec()
	_present(_last_heard)            # (this phone is back in the match: it hears the other one)
	var kind := String((d as Dictionary).get("k", ""))
	kind = _talk_kind(d as Dictionary, kind)
	if in_session and not kind in LOAD_KINDS:
		# (a phone that comes back after a restart says "ka" while its arena loads, and offers
		# its direct link: its fighter stays frozen here, and can be hit, until the arena is up)
		_last_live = _last_heard
		_set_away(String(opponent.get("id", "")), false)
	match kind:
		"join", "joined":
			# Each side says "join" every second until the other answers (a message sent before
			# the other phone subscribed is lost); "joined" is the answer. No match starts with a
			# player blocked meanwhile (drop_player has normally left their room already), nor
			# with a build whose gun numbers are not this one's (same_numbers, _other_numbers).
			if Game.is_blocked(String(opponent.get("id", ""))):
				return
			if not same_numbers(d as Dictionary):
				_other_numbers()
				return
			if kind == "join":
				_room_send({"k": "joined", "wv": Weapons.NUMBERS_V})
			_outgoing = {}
			if not in_session:
				in_session = true
				_reset_away()
				_accept_ms = 0
				_session_ms = Time.get_ticks_msec()
				_keep_t = 0.0
				peer_rtt = -1
				_peer_ping_t = 0.0
				_peer_pings.clear()
				_last_state = []
				_chat_in = [2.0, Time.get_ticks_msec()]
				_chat_out_ms = 0
				queue.clear()
				_direct_begin()
				resumed = false
				resume_note = {}
				_resume_off = false
				_in_match_unix = Time.get_unix_time_from_system()
				_save_resume()
				_decline_waiting()
				if voice_mates() > 0:
					_vk_sync()       # (the co-op mate gets this phone's GROUP key: it learns TEAM lines go)
				session_started.emit(is_host)
		"st":
			if _on_state_msg(d as Dictionary):
				relay_states_in += 1
		"dh":
			# The other phone can go direct (DIRECT CONNECTION on there): ours go out once gathered.
			if in_session and direct != null:
				_direct_peer = true
				_direct_voice = _direct_voice or _says_direct_voice(d as Dictionary)
		"dc":
			# Its candidates (checked: real unicast addresses, ports from 1024): punching starts.
			if in_session and direct != null:
				_direct_peer = true
				_direct_voice = _direct_voice or _says_direct_voice(d as Dictionary)
				var list := NetDirect.candidates_from((d as Dictionary).get("c"), direct.local_mode)
				if not list.is_empty():
					direct.set_peer_candidates(list, Time.get_ticks_msec())
		"ka":
			_peer_ka_ms = _last_heard
		"pi":
			# The other phone measures its round trip: answered at once (not a flood of answers).
			var i: Variant = (d as Dictionary).get("i")
			if in_session and (i is float or i is int) and _pong_budget >= 1.0 and _arena_listens():
				_pong_budget -= 1.0
				_room_send({"k": "po", "i": int(i)})
		"po":
			var i: Variant = (d as Dictionary).get("i")
			if (i is float or i is int) and _peer_pings.has(int(i)):
				peer_rtt = NetPing.smooth(peer_rtt, Time.get_ticks_msec() - int(_peer_pings[int(i)]))
				_peer_pings.erase(int(i))
		"qc", "tq", "stk", "tm":
			if in_session:
				_on_talk(d as Dictionary, String(opponent.get("id", "")))
		"chat", "tc":
			# A chat line: only with CHAT on, never from a blocked player, at most one per
			# NetChat.RATE_S (a short burst of two), cleaned and cut to NetChat.MATCH_MAX. A TEAM
			# line ("tc") only from a co-op teammate, opened with its GROUP key.
			var opp_id := String(opponent.get("id", ""))
			var x: Variant = (d as Dictionary).get("x") if kind == "chat" else team_line_open((d as Dictionary).get("s"), opp_id)
			if not in_session or typeof(x) != TYPE_STRING or not bool(Game.settings.get("chat", true)) \
					or Game.is_blocked(opp_id):
				return
			var now := Time.get_ticks_msec()
			var tokens := minf(2.0, float(_chat_in[0]) + float(now - int(_chat_in[1])) / 1000.0 / NetChat.RATE_S)
			_chat_in = [tokens - 1.0 if tokens >= 1.0 else tokens, now]
			var line := NetChat.clean(String(x).left(NetChat.MATCH_MAX * 4), NetChat.MATCH_MAX)
			if tokens >= 1.0 and line != "":
				chat_received.emit(line)
				chat_from.emit(line, opp_id, kind == "tc")
		"vp", "vk":
			if in_session:
				_vk_on(d as Dictionary, String(opponent.get("id", "")))
		"vo", "vg":
			_on_voice_msg(d as Dictionary)
		"ev":
			var ev: Variant = (d as Dictionary).get("e", "")
			var data: Variant = (d as Dictionary).get("d", [])
			if not in_session or typeof(ev) != TYPE_STRING or not data is Array or (data as Array).size() > 16:
				return
			for v: Variant in data:
				if typeof(v) not in [TYPE_FLOAT, TYPE_INT, TYPE_STRING, TYPE_BOOL]:
					return
			if String(ev) == "bye":
				end_session("left", true)
			elif event_received.get_connections().is_empty():
				if queue.size() < MAX_QUEUED:          # (only "ready" comes before the arena listens)
					queue.append([String(ev), data])
			else:
				event_received.emit(String(ev), data)


## The 1 vs 1's voice frame (the room's or the direct path's). Voice (NetVoice, "vo": to everyone;
## "vg" to teammates only, under the sender's GROUP key: a co-op DUO's other phone, never a 1 vs 1's
## opponent): with the SPEAKER on here, never from a blocked player, at most NetVoice.MAX_FRAMES_S
## frames a second, each a frame NetVoice can play.
func _on_voice_msg(d: Dictionary) -> void:
	var kind := String(d.get("k", ""))
	var mate := voice_mate(String(opponent.get("id", "")))
	var a: Variant = d.get("a") if kind == "vo" else _vk_b64(d.get("s"), String(opponent.get("id", "")), mate)
	if not in_session or not kind in ["vo", "vg"] or typeof(a) != TYPE_STRING or String(a).length() > NetVoice.MAX_B64 or (kind == "vg" and not mate) \
			or NetVoice.speaker_mode() == NetVoice.OFF or Game.is_blocked(String(opponent.get("id", ""))):
		return
	var now := Time.get_ticks_msec()
	var tokens := minf(NetVoice.MAX_FRAMES_S, float(_voice_in[0]) + float(now - int(_voice_in[1])) / 1000.0 * NetVoice.MAX_FRAMES_S)
	_voice_in = [tokens - 1.0 if tokens >= 1.0 else tokens, now]
	var frame := Marshalls.base64_to_raw(String(a))
	if tokens >= 1.0 and NetVoice.frame_ok(frame):
		voice_received.emit(frame)
		voice_from.emit(frame, String(opponent.get("id", "")), mate)


## Ends the match's session: "left" (the other phone said bye, `theirs`, or went silent, or this
## one leaves the arena) or "connection lost" (this phone lost the relay or was away too long).
## A session entered from the file whose arena is not up yet: this phone's own end (LEAVE MATCH,
## lost again) puts a counted match into the profile as LEFT; the other phone's "bye" meanwhile
## (it quit, or lost its own link: a LEFT for it) never does. In an all-human match that is the
## host's (`theirs`: it quit or fell silent): the match ENDED, counted as ENDED (no win, no loss)
## when its first fight began. Whatever ends it, resumed and resume_note are cleared after
## (rejoin_notice keeps what the rejoin's end said, [] for any other end).
func end_session(reason := "left", theirs := false) -> void:
	var was := in_session
	if in_session:
		_room_send({"k": "ev", "e": "bye", "d": []})
		last_end_reason = reason
		rejoin_notice = []
		if resumed and not _arena_listens():
			# (entered from the file, ended before its arena was up)
			var counted := bool(resume_note.get("counted", false))
			if theirs and session_multi:
				var host := "THE HOST"
				for e: Dictionary in session_roster:
					if String(e.get("id", "")) == session_host_id:
						host = String(e.get("name", host))
				_record_resume_left(true)
				rejoin_notice = ["THE HOST LEFT", "%s left while you were rejoining - THE MATCH ENDED. " % host
					+ ("It counts as ENDED: no win, no loss." if counted else "Nothing was counted.")]
			elif theirs:
				rejoin_notice = ["OPPONENT LEFT", "%s left the match while you were rejoining: it does not count as a defeat."
					% String(opponent.get("name", "PLAYER"))]
			else:
				_record_resume_left()
				rejoin_notice = [] if reason == "left" else ["CONNECTION LOST", "The match could not be rejoined in time: it counts as LEFT (a defeat)."
					if counted else "The match could not be rejoined in time. Nothing was counted."]
	in_session = false
	resumed = false
	session_paid = false
	session_strangers = true
	resume_note = {}
	_resume_emit = false
	_resume_wait = false
	clear_resume()
	_reset_away()
	session_team = {}
	markers = {}
	if session_multi:
		_multi_reset()
	peer_rtt = -1
	_peer_pings.clear()
	_outgoing = {}
	_direct_end()
	_leave_room()
	if was:
		session_ended.emit(reason)


## The fighter's state (RemoteFighter.pack) in short numbers: whole values as integers, the
## position to the centimetre, angles to a thousandth of a radian, HP to a tenth; "t" is this
## phone's clock (the other phone draws the fighter from it). A state like the last one goes out
## once more (so the other phone sees it stand still) and then only every STATE_IDLE_MS. At most
## one state goes out a millisecond: a slow frame runs several physics steps back to back, and a
## second state with the same "t" would be thrown away on the other phone (it takes only a newer
## "t", _on_state_msg), so it is not sent at all. Returns whether it went out (or was dropped for a
## stalled link: _state_by_relay). at: the time (ms; tests, default now).
func send_state(s: PackedFloat32Array, at := -1) -> bool:
	if not in_session:
		return false
	var a := compact_state(s)
	var now := at if at >= 0 else Time.get_ticks_msec()
	if now <= _state_ms:
		return false
	if a == _last_state:
		_same_n += 1
		if _same_n > 1 and now - _state_ms < STATE_IDLE_MS:
			return false
	else:
		_same_n = 0
		_last_state = a
	_state_ms = now
	if session_multi:
		# Through every pair that is up, and once through the relay unless every live member's is.
		var all_up := true
		for id: String in _live_members():
			var p: NetDirect = _pairs.get(id)
			if p != null and p.can_send(now):
				p.send_state(a, now, now)
			else:
				all_up = false
		if not all_up:
			_state_by_relay(a, now)
	elif direct != null and direct.can_send(now):
		direct.send_state(a, now, now)
	else:
		_state_by_relay(a, now)
	_send_held_voice(now)                # (right after the state: the same WebSocket message)
	return true


## A state through the relay; while the link stalls (relay_stalled) it is dropped, and the next one
## goes as a new one once the link moves (not held back as a state like the last).
func _state_by_relay(a: Array, now: int) -> void:
	if relay_stalled(now):
		relay_stall_drops += 1
		_last_state = []
		return
	relay_states_out += 1
	_room_send({"k": "st", "s": a, "t": now})


## Whether this phone's states go through the relay now: the 1 vs 1's without its direct path up,
## an all-human match's while any live member's pair is down (send_state).
func states_by_relay(now: int) -> bool:
	if session_multi:
		for id: String in _live_members():
			var p: NetDirect = _pairs.get(id)
			if p == null or not p.can_send(now):
				return true
		return false
	return not (direct != null and direct.can_send(now))


## A state from the other phone (the relay's "st" or the direct path's): STATE_SIZE numbers and
## the sender's clock "t". One the other path brought already, or older than the newest taken, is
## dropped. Returns whether it was taken (the arena then applies its own limits).
func _on_state_msg(d: Dictionary) -> bool:
	var s: Variant = d.get("s", [])
	if not in_session or not s is Array or (s as Array).size() != RemoteFighter.STATE_SIZE:
		return false
	var out := PackedFloat32Array()
	for v: Variant in s:
		if typeof(v) != TYPE_FLOAT and typeof(v) != TYPE_INT:
			return false
		out.append(float(v))
	var t: Variant = d.get("t")
	var sent := int(t) if (t is float or t is int) and is_finite(float(t)) else -1
	if sent >= 0:
		if sent <= _state_in_t:
			return false
		_state_in_t = sent
	last_state_sent_ms = sent
	state_received.emit(out)
	return true


# ---------------------------------------------------------------- the direct path (NetDirect)

## The session started: with DIRECT CONNECTION on (NetDirect.mode), in a session that allows it
## (direct_allowed) and with an opponent it may go to (direct_peer_ok), the socket opens and gathering
## starts; a hello ("dh") tells the other phone. Candidates go out only once its hello (or its
## candidates) came, so a phone whose player turned it off never gets this phone's addresses.
func _direct_begin() -> void:
	_direct_end()
	_state_in_t = -1
	relay_states_out = 0
	relay_states_in = 0
	var m := NetDirect.mode()
	if m == "off" or not direct_allowed() or not direct_peer_ok(String(opponent.get("id", ""))):
		return
	direct = NetDirect.new(is_host, _mac, m == "local")
	if not direct.open(Time.get_ticks_msec()):
		direct = null
		return
	_direct_sent = false
	_direct_hello_n = 0
	_direct_hello_t = 0.0


## Whether this session's matches may try the direct path: those through the internet relay do,
## but never a PAID CUSTOM room's (paid_match): its players reach each other only through the relay,
## so no address of theirs is gathered or sent. A session whose room already runs straight between
## the phones (a local-network one) returns false, so it never asks a STUN server or sends an address.
func direct_allowed() -> bool:
	return not paid_match()


## Whether this session is a PAID CUSTOM room's match: this account is in a paid room
## (ServerApi.in_paid_room: the paid challenge made or joined here, until its match is over, or the
## one the server says it is in), or the match entered again from the session file was one
## (session_paid: after a restart the server has not said anything yet).
func paid_match() -> bool:
	return session_paid or Server.in_paid_room()


## Whether the direct path may be tried with the player `id` (the 1 vs 1's opponent, a member of an
## all-human match) in a session that allows it (direct_allowed): always with a friend
## (Game.is_friend); with anyone else while the server lets it (ServerApi.direct_strangers, the
## owner's switch: on unless switched off) and, for a session entered again from the file, while it
## did when the file was written (session_strangers). Not allowed: no path is opened for that player,
## so its hello gets nothing back and this phone's address never goes to it; its state and voice
## go through the relay.
func direct_peer_ok(id: String) -> bool:
	return Game.is_friend(id) or (session_strangers and Server.direct_strangers())


func _direct_end() -> void:
	if direct != null:
		direct.close()
	direct = null
	_direct_peer = false
	_direct_voice = false
	_pairs_end()


func _tick_direct(delta: float) -> void:
	if not in_session or _room == "":
		_direct_end()
		return
	var now := Time.get_ticks_msec()
	if not _direct_peer:
		_direct_hello_t -= delta
		if _direct_hello_t <= 0.0 and _direct_hello_n < 5:
			_direct_hello_t = 2.0
			_direct_hello_n += 1
			_room_send({"k": "dh", "v": 2})
	if direct.wants_regather(now):
		_direct_sent = false
	if _direct_peer and direct.gathered and not _direct_sent:
		_direct_sent = true
		_room_send({"k": "dc", "c": direct.candidates, "v": 2})
	for d: Dictionary in direct.poll(now, delta):
		if String(d.get("k", "")) == "st":
			_on_state_msg(d)
		else:
			_on_voice_msg(d)


# An all-human match's pairs: one direct path per other member (NetDirect with the pair's label),
# opened when the match starts (or is entered again from the session file) while DIRECT CONNECTION
# is on, never in a paid room's match (direct_allowed) and only for members it may go to
# (direct_peer_ok). Each pair says hello ("dh" {"to"}) up to 5 times, 2 s apart; its candidates
# ("dc" {"to", "c"}) go only to a member whose hello (or candidates) came, so a player with DIRECT
# CONNECTION off never sends or gets an address. A pair closes when its member LEFT or is blocked,
# and with the session. What comes over it is taken as that member's (never an id from the packet).

## The members of this all-human match still in it (not LEFT), this phone left out.
func _live_members() -> Array:
	var out := []
	if _multi.is_empty():
		return out
	for id: String in (_multi.ids as Dictionary):
		if id != my_id and not (_multi.left as Dictionary).has(id):
			out.append(id)
	return out


func _pairs_begin() -> void:
	_pairs_end()
	pair_states_in = 0
	relay_voice_out = 0
	state_counts = {}
	var m := NetDirect.mode()
	if m == "off" or not direct_allowed() or not session_multi or _mac.is_empty():
		return
	for id: String in _live_members():
		if _pairs.size() >= PAIRS_MAX or Game.is_blocked(id) or not direct_peer_ok(id):
			continue
		var p := NetDirect.new(NetDirect.dir_low_for(my_id, id), _mac, m == "local", NetDirect.pair_label_for(my_id, id))
		if p.open(Time.get_ticks_msec()):
			_pairs[id] = p
			_pair_meta[id] = {"peer": false, "sent": false, "hn": 0, "ht": 0.0}


func _pairs_end() -> void:
	for id: String in _pairs:
		(_pairs[id] as NetDirect).close()
	_pairs.clear()
	_pair_meta.clear()


func _pair_close(id: String) -> void:
	if _pairs.has(id):
		(_pairs[id] as NetDirect).close()
	_pairs.erase(id)
	_pair_meta.erase(id)


## A member's "dh" / "dc": taken only when addressed to this phone ("to") and its pair is open.
func _pair_on(d: Dictionary, f: String) -> void:
	if not in_session or not _pairs.has(f) or typeof(d.get("to")) != TYPE_STRING or String(d.to) != my_id:
		return
	var meta: Dictionary = _pair_meta[f]
	if not bool(meta.peer) or String(d.get("k", "")) == "dh":
		meta.sent = false            # (a hello again: it started over, so its candidates go out again)
	meta.peer = true
	if String(d.get("k", "")) == "dc":
		var p: NetDirect = _pairs[f]
		var list := NetDirect.candidates_from(d.get("c"), p.local_mode)
		if not list.is_empty():
			p.set_peer_candidates(list, Time.get_ticks_msec())


func _tick_pairs(delta: float) -> void:
	if not in_session or not session_multi or _room == "":
		_pairs_end()
		return
	var now := Time.get_ticks_msec()
	for id: String in _pairs.keys():
		if (_multi.left as Dictionary).has(id) or Game.is_blocked(id):
			_pair_close(id)
			continue
		var p: NetDirect = _pairs[id]
		var meta: Dictionary = _pair_meta[id]
		_pair_tags(id, p)
		if not bool(meta.peer):
			meta.ht = float(meta.ht) - delta
			if float(meta.ht) <= 0.0 and int(meta.hn) < 5:
				meta.ht = 2.0
				meta.hn = int(meta.hn) + 1
				_room_send({"k": "dh", "to": id})
		if p.wants_regather(now):
			meta.sent = false
		if bool(meta.peer) and p.gathered and not bool(meta.sent):
			meta.sent = true
			_room_send({"k": "dc", "to": id, "c": p.candidates})
		for d: Dictionary in p.poll(now, delta):
			if not _pairs.has(id) or not _bucket("m" + id, MULTI_RATE, MULTI_RATE):
				continue
			if String(d.get("k", "")) == "st":
				if in_session and _arena_listens():
					_multi.heard[id] = now        # (a state is a sign of life, as any room message)
					_multi.live[id] = now
					_set_away(id, false)
				_on_multi_state(d, id, true)
			else:
				_on_multi_voice(d, id)


## A pair's tag keys follow the match's pair keys ("mk"): this phone's key for that member on what
## goes out, and that member's key for this phone required on what comes in once it gave one (a
## member speaking in another's name over the direct path is not taken, as in the room).
func _pair_tags(id: String, p: NetDirect) -> void:
	if not _multi.has("mk"):
		return
	var mk: Dictionary = _multi.mk
	p.tag_out = (mk.kout as Dictionary).get(id, PackedByteArray())
	p.tag_in = (mk.kin as Dictionary).get(id, PackedByteArray())


## Whether that member's pair is up now (tests, the HUD tag).
func pair_up(id: String) -> bool:
	return _pairs.has(id) and (_pairs[id] as NetDirect).can_send(Time.get_ticks_msec())


## The pairs open now (tests): member id -> NetDirect.
func pairs() -> Dictionary:
	return _pairs


## A 1 vs 1 "dh" / "dc" from a build that takes voice frames over the direct path (from 1.10).
static func _says_direct_voice(d: Dictionary) -> bool:
	var v: Variant = d.get("v")
	return (v is int or v is float) and int(v) >= 2


## Whether the state goes straight to the other phone right now (the match HUD's DIRECT tag).
func direct_up() -> bool:
	return direct != null and direct.can_send(Time.get_ticks_msec())


## How the match state travels, for the tag under the match HUD's ping: "DIRECT" or "RELAY"; in an
## all-human match "DIRECT" when every live member's pair is up, "DIRECT n/m" when some are.
func link_tag() -> String:
	if session_multi:
		var live := _live_members()
		var now := Time.get_ticks_msec()
		var up := 0
		for id: String in live:
			if _pairs.has(id) and (_pairs[id] as NetDirect).can_send(now):
				up += 1
		return link_tag_for(up, live.size())
	return "DIRECT" if direct_up() else "RELAY"


## The tag for `up` pairs up out of `live` members.
static func link_tag_for(up: int, live: int) -> String:
	if up <= 0 or live <= 0:
		return "RELAY"
	return "DIRECT" if up >= live else "DIRECT %d/%d" % [up, live]


## The relay's round trip while this phone is connected to it, else -1. (An offline match shows
## no ping: HudNet.ping_shown.)
func relay_ping() -> int:
	return relay_rtt if _connected else -1


## The match HUD's ping: the round trip of the path the match state takes. A 1 vs 1: the direct
## path's while it is up, else the room ping through the relay (NetPing). An all-human match: a
## member, its pair with the host (who referees) while up, else the room ping; the host, the slowest
## path its state takes: its pairs that are up and, while any live member's is not (that member gets
## the state through the relay: send_state), the room ping too.
func match_ping() -> int:
	if direct_up() and direct.rtt >= 0:
		return direct.rtt
	var relayed := NetPing.match_ms(peer_rtt, relay_rtt, status == "online")
	if session_multi and not _pairs.is_empty():
		var now := Time.get_ticks_msec()
		var worst := -1
		var by_relay := false
		for id: String in (_live_members() if is_host else [session_host_id]):
			var p: NetDirect = _pairs.get(id)
			if p != null and p.can_send(now):
				worst = maxi(worst, p.rtt)
			else:
				by_relay = true
		if worst >= 0:
			return maxi(worst, relayed) if by_relay else worst
	return relayed


static func compact_state(s: PackedFloat32Array) -> Array:
	var a := []
	for i in s.size():
		var v := snappedf(s[i], 0.01 if i < 3 else (0.001 if i < 5 else 0.1))
		if v == floorf(v) and absf(v) < 1.0e9:
			a.append(int(v))
		else:
			a.append(v)
	return a


## A chat line in the match (CHAT on, NetChat.clean, at most one per NetChat.RATE_S): "" when it
## went out, else why not ("WAIT" too soon, "OFF", "EMPTY", "NO TEAM": team_only with no teammate).
## team_only: to the own team only ("tc", sealed under this phone's GROUP key, which only the
## teammates hold: the other team and builds before 1.10 drop it); in the two-phone co-op the
## team is the other phone.
func send_chat(text: String, team_only := false) -> String:
	if not in_session:
		return "OFF"
	if not bool(Game.settings.get("chat", true)):
		return "OFF"
	var line := NetChat.clean(text, NetChat.MATCH_MAX)
	if line == "":
		return "EMPTY"
	var now := Time.get_ticks_msec()
	if _chat_out_ms > 0 and now - _chat_out_ms < int(NetChat.RATE_S * 1000.0):
		return "WAIT"
	if team_only:
		if voice_mates() == 0:
			return "NO TEAM"
		if int(team_line_mates()[1]) == 0:
			_vk_sync()
			return "OLD TEAM"
		_chat_out_ms = now
		_vk_sync()
		_room_send({"k": "tc", "s": Marshalls.raw_to_base64(_vk_seal(line.to_utf8_buffer()))})
		return ""
	_chat_out_ms = now
	_room_send({"k": "chat", "x": line})
	return ""


## A quick phrase or sticker to everyone goes as a plain "chat" line that every build shows (its
## text in "x"), with the id beside it ("i" a NetChat.QUICK id, "stk" a sticker): builds from 1.10
## take it as "qc" / "stk" by the id (their own copy of the phrase, the sticker's icon); 1.9.1 and
## older show "x" and never see a "qc" or "stk" message, which they would drop.
static func _talk_kind(d: Dictionary, kind: String) -> String:
	if kind != "chat" or not (d.has("i") or d.has("stk")):
		return kind
	kind = "stk" if d.has("stk") else "qc"
	d["i"] = d.get("stk", d.get("i"))
	d["k"] = kind
	return kind


## The quick-chat bubble's messages from a match player: a quick phrase by id ("qc" {"i"} to all,
## "tq" sealed for the own team), a sticker ("stk" {"i"}) and a teammate's map marker ("tm", sealed:
## x, y, z). Never from a blocked player; phrases and stickers with CHAT on and the chat's rate
## (NetChat.RATE_S, a burst of two), markers at most one per MARKER_EVERY_MS. Unknown ids, other
## teams' markers and points that are not finite or far out are dropped.
func _on_talk(d: Dictionary, f: String) -> void:
	var kind := String(d.get("k", ""))
	if f == "" or f == my_id or Game.is_blocked(f):
		return
	if kind == "tm":
		var raw: Variant = team_line_open(d.get("s"), f)
		if typeof(raw) != TYPE_STRING or not _bucket("tm" + f, 1000.0 / MARKER_EVERY_MS, 2.0):
			return
		var parts := String(raw).split(",")
		if parts.size() != 3:
			return
		var v := Vector3.ZERO
		for i in 3:
			if not parts[i].is_valid_float() or not is_finite(parts[i].to_float()) or absf(parts[i].to_float()) > 10000.0:
				return
			v[i] = parts[i].to_float()
		markers[f] = {"p": v, "t": Time.get_ticks_msec()}
		marker_from.emit(f, v)
		return
	if not bool(Game.settings.get("chat", true)):
		return
	if kind == "stk":
		if NetChat.sticker_ok(d.get("i")) and _bucket("c" + f, 1.0 / NetChat.RATE_S, 2.0):
			sticker_from.emit(int(d.i), f)
		return
	var id: Variant = d.get("i")
	if kind == "tq":
		var raw: Variant = team_line_open(d.get("s"), f)
		id = null
		if typeof(raw) == TYPE_STRING and String(raw).is_valid_int():
			id = int(String(raw))
	var text := NetChat.quick_text(id)
	if text != "" and _bucket("c" + f, 1.0 / NetChat.RATE_S, 2.0):
		chat_from.emit(text, f, kind == "tq")


## A quick phrase by its id (NetChat.quick_text) to everyone, or to the own team (sealed, "tq"); the
## same rate and answers as send_chat.
func send_quick(id: int, team_only := false) -> String:
	if not in_session or not bool(Game.settings.get("chat", true)):
		return "OFF"
	if NetChat.quick_text(id) == "":
		return "EMPTY"
	var now := Time.get_ticks_msec()
	if _chat_out_ms > 0 and now - _chat_out_ms < int(NetChat.RATE_S * 1000.0):
		return "WAIT"
	if team_only:
		if voice_mates() == 0:
			return "NO TEAM"
		if int(team_line_mates()[1]) == 0:
			_vk_sync()
			return "OLD TEAM"
		_vk_sync()
		_chat_out_ms = now
		_room_send({"k": "tq", "s": Marshalls.raw_to_base64(_vk_seal(str(id).to_utf8_buffer()))})
		return ""
	_chat_out_ms = now
	_room_send({"k": "chat", "x": NetChat.quick_text(id), "i": id})     # (_talk_kind: 1.9.1 shows the text)
	return ""


## A sticker (NetChat.STICKERS id) to everyone in the match, at the chat's rate.
func send_sticker(id: int) -> String:
	if not in_session or not bool(Game.settings.get("chat", true)):
		return "OFF"
	if not NetChat.sticker_ok(id):
		return "EMPTY"
	var now := Time.get_ticks_msec()
	if _chat_out_ms > 0 and now - _chat_out_ms < int(NetChat.RATE_S * 1000.0):
		return "WAIT"
	_chat_out_ms = now
	_room_send({"k": "chat", "x": String(NetChat.STICKERS[id]), "stk": id})     # (_talk_kind: 1.9.1 shows its name)
	return ""


## This player's map marker at `pos` to the own team only (sealed like a TEAM line), at most one per
## MARKER_EVERY_MS; it replaces the last one and is kept MARKER_MS here too. "" when placed.
func send_marker(pos: Vector3) -> String:
	if not in_session:
		return "OFF"
	var now := Time.get_ticks_msec()
	if now - _marker_out_ms < MARKER_EVERY_MS:
		return "WAIT"
	if voice_mates() == 0:
		return "NO TEAM"
	_marker_out_ms = now
	markers[my_id] = {"p": pos, "t": now}
	_vk_sync()
	_room_send({"k": "tm", "s": Marshalls.raw_to_base64(_vk_seal(("%.2f,%.2f,%.2f" % [pos.x, pos.y, pos.z]).to_utf8_buffer()))})
	return ""


## The markers still live (MARKER_MS): id -> Vector3; the expired ones go.
func live_markers(now := Time.get_ticks_msec()) -> Dictionary:
	var out := {}
	for id: String in markers.keys():
		if now - int(markers[id].t) >= MARKER_MS or (id != my_id and not voice_mate(id)):
			markers.erase(id)
		else:
			out[id] = markers[id].p
	return out


## A teammate's TEAM line ("tc" "s") as text; null from anyone else, under a key it did not give
## this phone, or when it does not open.
func team_line_open(a: Variant, from: String) -> Variant:
	if not voice_mate(from) or typeof(a) != TYPE_STRING or String(a).length() > 600:
		return null
	var raw := _vk_open(a, from)
	if raw.is_empty():
		return null
	return raw.get_string_from_utf8()


## One voice frame (NetVoice, only while the player speaks) to the match: everyone ("vo", what
## every build plays), or the own team only ("vg": older builds ignore it, the other team's drop it).
## When every phone it is for has its direct path up (the 1 vs 1's, or each recipient's pair) it
## goes over those paths only, else through the relay only (with the next state: _hold_voice).
## In an all-human match the frame is "au": "a" there is the member tags every packet of the match
## room carries (_mk_tag), which took the frame's place, so a "vo" through the relay reached no one
## once the members' pair keys were given (up to 1.13: such a match's MIC ALL was heard only over
## the direct pairs).
func send_voice(frame: PackedByteArray, group_only := false, at := -1) -> void:
	if not in_session or not NetVoice.frame_ok(frame):
		return
	var d := {"k": "vo"}
	d["au" if session_multi else "a"] = Marshalls.raw_to_base64(frame)
	if group_only:
		_vk_sync()
		d = {"k": "vg", "s": Marshalls.raw_to_base64(_vk_seal(frame))}
	# Over the direct path when every phone it is for has one up (never both ways: no frame twice).
	var now := at if at >= 0 else Time.get_ticks_msec()
	if not session_multi:
		if direct != null and _direct_voice and direct.can_send(now):
			direct.send_voice(d, now)
			return
	else:
		var to := _live_members()
		if group_only:
			to = to.filter(func(id: String) -> bool: return voice_mate(id))
		var all_up := not to.is_empty()
		for id: String in to:
			if not (_pairs.has(id) and (_pairs[id] as NetDirect).can_send(now)):
				all_up = false
		if all_up:
			for id: String in to:
				(_pairs[id] as NetDirect).send_voice(d, now)
			return
	if relay_stalled(now):
		relay_stall_drops += 1           # (late by the stall: no use)
		_voice_held = {}
		return
	relay_voice_out += 1
	# (a state goes through the relay within state_interval: the player moves, the match runs; standing
	# still, states go only every STATE_IDLE_MS and the frame goes at once)
	if _same_n <= 1 and now - _state_ms <= roundi(state_interval * 1000.0) + 20 and states_by_relay(now):
		_hold_voice(d, now)
	else:
		_send_held_voice(now)
		_room_send(d)


## A voice frame for the relay waits for this phone's next state (VOICE_HOLD_MS at most) and goes
## out right after it, so both leave in one WebSocket message: the relay's host bills every message
## it gets, and a frame sent at once always took one of its own (a state goes out in the physics
## step, a voice frame later in the frame: two flushes). A moving player who talks sends 20
## messages a second instead of 30. The other phone starts playing a talker only with
## NetVoice.START_FRAMES (200 ms) in hand, so the wait is not heard.
func _hold_voice(d: Dictionary, now: int) -> void:
	_send_held_voice(now)                # (one that met no state goes first: in order)
	_voice_held = d
	_voice_held_ms = now


## The frame that waits (_hold_voice), now: right after a state, or alone (_tick_held_voice); while
## the link stalls it is dropped.
func _send_held_voice(now: int) -> void:
	if _voice_held.is_empty():
		return
	var d := _voice_held
	_voice_held = {}
	if relay_stalled(now):
		relay_stall_drops += 1
		return
	_room_send(d)


## Every frame while connected: the frame that waits goes alone once it waited VOICE_HOLD_MS (no
## state came: a slow frame, or the player just stopped).
func _tick_held_voice(now: int) -> void:
	if not _voice_held.is_empty() and now - _voice_held_ms >= VOICE_HOLD_MS:
		_send_held_voice(now)


## The voice channel the GROUP keys belong to: the match room, or the group / room.
func _vk_channel() -> String:
	if in_session:
		return "m:" + _room
	return "g:" + String(_grp.gid) if not _grp.is_empty() else ""


## A GROUP-key message ("vp", "vk") to the voice channel (the match room, or the group's voice topic).
func _vk_out(d: Dictionary) -> void:
	if in_session:
		_room_send(d)
	elif voice_group_ready():
		_grp.seq = int(_grp.seq) + 1
		_gv_tag(d, int(_grp.seq))
		_publish(ROOT + "/g/" + String(_grp.gid) + "/v", _seal(d, my_id, int(_grp.seq), _grp.aes, _grp.mac))


## The teammates (voice_mate) of the channel now.
func _vk_mate_ids() -> Array:
	var ids := []
	if in_session and not session_multi:
		ids = [String(opponent.get("id", ""))]
	elif in_session:
		for e: Dictionary in session_roster:
			ids.append(String(e.get("id", "")))
	elif not group.is_empty():
		for m: Dictionary in group.members:
			ids.append(String(m.id))
	return ids.filter(func(id: String) -> bool: return id != "" and voice_mate(id))


## This phone's GROUP key for the channel now (a new one in a new channel, or when a teammate is
## one no more), given to every teammate whose public key is known.
func _vk_sync() -> void:
	var ch := _vk_channel()
	var mates := {}
	for id: String in _vk_mate_ids():
		mates[id] = true
	var fresh := String(_vk.get("ch", "")) != ch
	for id: String in (_vk.get("mates", {}) as Dictionary):
		if not mates.has(id):
			fresh = true
	if fresh:
		var raw := _crypto.generate_random_bytes(64)
		_vk = {"aes": raw.slice(0, 32), "mac": raw.slice(32, 64), "raw": raw, "ch": ch, "mates": {}, "given": {}}
		if not String(_vpks.get("ch", "")) == ch:
			_vpks = {"ch": ch}
		_vk_out({"k": "vp", "pk": _pk_pem})         # (the teammates answer with theirs)
	_vk.mates = mates
	var now := Time.get_ticks_msec()
	for id: String in mates:
		if (_vk.given as Dictionary).has(id):
			continue
		var pem := String(_vpks.get(id, ""))
		if pem == "":
			pem = String((peers.get(id, directory.get(id, {})) as Dictionary).get("pk", ""))
		if pem == "" or pem.sha256_text().left(32) != id:
			if now - int(_vk.get("asked", -100000)) > 3000:
				_vk.asked = now                      # (a teammate who came later: it answers with its key)
				_vk_out({"k": "vp", "pk": _pk_pem})
			continue
		var pub := CryptoKey.new()
		if pub.load_from_string(pem, true) != OK:
			continue
		_vk_out({"k": "vk", "to": id, "s": Marshalls.raw_to_base64(_crypto.encrypt(pub, _vk.raw)), "v": 2})     # (v 2: takes TEAM lines)
		_vk.given[id] = true


## A voice frame sealed under this phone's GROUP key: IV, AES-256-CBC, HMAC-SHA256 (over the sender too).
func _vk_seal(frame: PackedByteArray) -> PackedByteArray:
	var plain := frame.duplicate()
	var pad := 16 - plain.size() % 16
	for i in pad:
		plain.append(pad)
	var iv := _crypto.generate_random_bytes(16)
	var ctx := AESContext.new()
	ctx.start(AESContext.MODE_CBC_ENCRYPT, _vk.aes, iv)
	var body := iv.duplicate()
	body.append_array(ctx.update(plain))
	ctx.finish()
	var signed := my_id.to_utf8_buffer()
	signed.append_array(body)
	body.append_array(_crypto.hmac_digest(HashingContext.HASH_SHA256, _vk.mac, signed))
	return body


## A teammate's GROUP frame opened with the key it gave this phone; empty when there is none or it
## does not fit.
func _vk_open(a: Variant, from: String) -> PackedByteArray:
	var key: Dictionary = _vkeys.get(from, {})
	if typeof(a) != TYPE_STRING or String(a).length() > NetVoice.MAX_B64 + 120 or key.is_empty() or String(key.ch) != _vk_channel():
		return PackedByteArray()
	var raw := Marshalls.base64_to_raw(String(a))
	if raw.size() < 16 + 16 + 32 or (raw.size() - 48) % 16 != 0:
		return PackedByteArray()
	var body := raw.slice(0, raw.size() - 32)
	var signed := from.to_utf8_buffer()
	signed.append_array(body)
	if not _crypto.constant_time_compare(_crypto.hmac_digest(HashingContext.HASH_SHA256, key.mac, signed), raw.slice(raw.size() - 32)):
		return PackedByteArray()
	var ctx := AESContext.new()
	ctx.start(AESContext.MODE_CBC_DECRYPT, key.aes, body.slice(0, 16))
	var plain := ctx.update(body.slice(16))
	ctx.finish()
	var pad := plain[plain.size() - 1] if plain.size() > 0 else 0
	if pad < 1 or pad > 16:
		return PackedByteArray()
	return plain.slice(0, plain.size() - pad)


## A teammate's GROUP frame ("vg", or a room's "gv" with "g") as the base64 of a plain frame; null
## from anyone else (only a teammate's key is held here anyway).
func _vk_b64(a: Variant, from: String, mate: bool) -> Variant:
	if not mate:
		return null
	return Marshalls.raw_to_base64(_vk_open(a, from))


## "vp" (a player's public key in the voice channel: a teammate gets this phone's GROUP key, and a
## newcomer hears this phone's own) and "vk" (a teammate's GROUP key, RSA to this phone's key).
func _vk_on(d: Dictionary, from: String) -> void:
	var ch := _vk_channel()
	if ch == "" or from == my_id:
		return
	if String(d.get("k", "")) == "vp":
		var pem: Variant = d.get("pk")
		if typeof(pem) != TYPE_STRING or String(pem).length() > 1200 or String(pem).sha256_text().left(32) != from:
			return
		if String(_vpks.get("ch", "")) != ch:
			_vpks = {"ch": ch}
		var known := _vpks.has(from)
		_vpks[from] = String(pem)
		if not known:
			_vk_out({"k": "vp", "pk": _pk_pem})
		if String(_vk.get("ch", "")) == ch:
			(_vk.given as Dictionary).erase(from)  # (it may have come back without the key)
			_vk_sync()
	elif String(d.get("k", "")) == "vk" and String(d.get("to", "")) == my_id and typeof(d.get("s")) == TYPE_STRING \
			and String(d.s).length() < 1000 and _key != null and voice_mate(from):
		var raw := _crypto.decrypt(_key, Marshalls.base64_to_raw(String(d.s)))
		if raw.size() == 64:
			var v: Variant = d.get("v")
			_vkeys[from] = {"aes": raw.slice(0, 32), "mac": raw.slice(32, 64), "ch": ch, "v2": (v is float or v is int) and float(v) >= 2.0}


## Whether that match or group player counts as GROUP for voice: the same team in a DUO / SQUAD
## match or a custom room's places, anyone in a lobby group, nobody in a 1 vs 1.
func voice_mate(id: String) -> bool:
	if id == my_id:
		return false
	if in_session:
		if not session_multi:
			# (a two-phone DUO / SQUAD over the 1 vs 1 session: in co-op the other phone is a teammate)
			return id == String(opponent.get("id", "")) and bool(session_team.get("coop", false))
		var sides := {}
		for e: Dictionary in session_roster:
			sides[String(e.get("id", ""))] = int(e.get("team", -1))
		return sides.has(id) and sides.has(my_id) and int(sides[id]) == int(sides[my_id])
	if group.is_empty() or not _group_has(id):
		return false
	if not in_room():
		return true
	var teams := {}
	for m: Dictionary in group.members:
		teams[String(m.id)] = int(m.get("team", -1))
	return int(teams.get(id, -2)) == int(teams.get(my_id, -3))


## The live teammates in the match and how many of them take TEAM lines ("tc", "tq", "tm"): builds
## from 1.10 say "v": 2 in the GROUP key they give ("vk"); 1.9.1 drops those kinds. [n, takers]
func team_line_mates() -> Array:
	var ch := _vk_channel()
	var n := 0
	var ok := 0
	for id: String in _vk_mate_ids():
		if in_session and session_multi and (_multi.get("left", {}) as Dictionary).has(id):
			continue
		n += 1
		var k: Dictionary = _vkeys.get(id, {})
		if bool(k.get("v2", false)) and String(k.get("ch", "")) == ch:
			ok += 1
	return [n, ok]


## How many players count as GROUP for voice (voice_mate) in the match, or else the group.
func voice_mates() -> int:
	var n := 0
	if in_session and not session_multi:
		n = 1 if voice_mate(String(opponent.get("id", ""))) else 0
	elif in_session:
		for e: Dictionary in session_roster:
			if voice_mate(String(e.get("id", ""))) and not (_multi.get("left", {}) as Dictionary).has(String(e.get("id", ""))):
				n += 1
	elif not group.is_empty():
		for m: Dictionary in group.members:
			if voice_mate(String(m.id)):
				n += 1
	return n


## A lobby group or custom room this phone is in, with someone else, on a live relay: voice goes there.
func voice_group_ready() -> bool:
	return _connected and in_group() and not bool(_grp.get("joining", false))


## One voice frame to the group or room (its own topic, ROOT/g/<gid>/v, inside the group's
## encryption; builds before 1.9 never subscribe to it). group_only: only the own side of a room.
## While the link stalls (relay_stalled) the frame is dropped.
func send_group_voice(frame: PackedByteArray, group_only := false) -> bool:
	if not voice_group_ready() or not NetVoice.frame_ok(frame):
		return false
	if relay_stalled(Time.get_ticks_msec()):
		relay_stall_drops += 1           # (late by the stall: no use)
		return false
	var d := {"k": "gv", "a": Marshalls.raw_to_base64(frame)}
	if group_only:
		_vk_sync()
		d = {"k": "gv", "g": true, "s": Marshalls.raw_to_base64(_vk_seal(frame))}
	_grp.seq = int(_grp.seq) + 1
	_gv_tag(d, int(_grp.seq))
	_publish(ROOT + "/g/" + String(_grp.gid) + "/v", _seal(d, my_id, int(_grp.seq), _grp.aes, _grp.mac))
	return true


## The group's voice topic is listened to while this phone is in a group with the SPEAKER on (and
## left at once when it goes OFF: the relay then sends nothing).
func _sync_group_voice() -> void:
	var want := ""
	if _connected and not _grp.is_empty() and (NetVoice.speaker_mode() != NetVoice.OFF or NetVoice.mic_mode() == NetVoice.GROUP) and not in_session:
		want = ROOT + "/g/" + String(_grp.gid) + "/v"
	if not _connected:
		_gv_topic = ""
	if want == _gv_topic:
		return
	if _gv_topic != "" and _connected:
		_unsubscribe(_gv_topic)
	_gv_topic = want
	if want != "":
		_subscribe(want)


## A group member's voice frame: a member's, not replayed, at most NetVoice.MAX_FRAMES_S a second,
## a GROUP one only from the own side.
func _on_group_voice(payload: PackedByteArray) -> void:
	if _grp.is_empty():
		return
	var d := _unseal(payload, _grp.aes, _grp.mac)
	if d.is_empty() or not String(d.get("k", "")) in ["gv", "vp", "vk"]:
		return
	var f := String(d.f)
	if f == my_id or Game.is_blocked(f) or not _group_has(f):
		return
	var seen: Dictionary = _grp.get("vtheir", {})
	if int(d.n) <= int(seen.get(f, -1)):
		return
	var vk: PackedByteArray = (_grp.get("vi", {}) as Dictionary).get(f, PackedByteArray())
	if not vk.is_empty() and not _gv_tag_ok(d, f, int(d.n), vk):
		return                       # not from f: another member speaking (or silencing f) in its name
	seen[f] = int(d.n)
	_grp.vtheir = seen
	if String(d.k) != "gv":
		if _bucket("gk" + f, 2.0, 6.0):
			_vk_on(d, f)
		return
	var a: Variant = d.get("a")
	var mate := voice_mate(f)
	if d.get("g") == true:
		a = _vk_b64(d.get("s"), f, mate)    # (the own side's key only)
	if typeof(a) != TYPE_STRING or String(a).length() > NetVoice.MAX_B64 or not _bucket("gv" + f, NetVoice.MAX_FRAMES_S, NetVoice.MAX_FRAMES_S):
		return
	var frame := Marshalls.base64_to_raw(String(a))
	if NetVoice.frame_ok(frame):
		voice_from.emit(frame, f, mate)


# ---------------------------------------------------------------- the group's voice topic: who sent it
# The group's voice topic (ROOT/g/<gid>/v) is sealed with the group's keys, which every member holds,
# and a frame names its own sender: without more, any member could speak in another's name there, or
# silence it with one frame carrying a huge counter. So each member of this build gives every other
# member whose key it knows a key of their own pair (32 random bytes, RSA-wrapped to that member's key)
# in a "gvk" {"w": {id: wrap}} in the group room, signed as everything it says there (_group_packet; a
# room's host signs its "gvk" too), and puts "gt" on whatever it sends on the voice topic: for each
# member it gave a key, the first 2 bytes of that member's id and 6 bytes of HMAC-SHA256 under that
# pair's key over gv_text. A member that holds a sender's key takes nothing under its id there without
# its tag, checked before the counter moves. A member of a build up to 1.11.0 sends no "gvk" and no
# tags: its frames count as before; it ignores both.
const GVK_EVERY_MS := 3000       # this phone's "gvk" again this often for GVK_FOR_MS after a change
const GVK_FOR_MS := 30000


## What a voice-topic tag covers: the group, the sender, the counter and the message without "gt",
## "f" and "n", as its JSON reads once parsed (`parsed`: it was; the same text on both phones).
static func gv_text(gid: String, from: String, n: int, d: Dictionary, parsed: bool) -> String:
	var body := d.duplicate()
	for k in ["gt", "f", "n"]:
		body.erase(k)
	var text := JSON.stringify(body) if parsed else JSON.stringify(JSON.parse_string(JSON.stringify(body)))
	return "gv|%s|%s|%d|%s" % [gid, from, n, text]


## A group member's public key to wrap a voice key to: any text this phone holds whose hash is the
## member's id (only that member can open the wrap); "" when none.
func _gvk_pk(id: String) -> String:
	var lead := id == String(group.get("leader", ""))
	for pem: Variant in [_member_key(id), (peers.get(id, {}) as Dictionary).get("pk", ""), (directory.get(id, {}) as Dictionary).get("pk", ""),
			_vpks.get(id, ""), _grp.get("lpk", "") if lead else "", _grp.get("host_pk", "") if lead else ""]:
		if typeof(pem) == TYPE_STRING and String(pem) != "" and String(pem).sha256_text().left(32) == id and key_text_ok(String(pem)):
			return String(pem)
	return ""


## Every frame in a group (let in): a key for each member whose key this phone knows and gave none
## yet, and this phone's "gvk" when that changed (at most two a second) and every GVK_EVERY_MS for
## GVK_FOR_MS after (a message sent before a member listened is lost).
func _gvk_tick(now: int) -> void:
	if _key == null:
		return
	if not _grp.has("vo"):
		_grp.vo = {}
		_grp.vw = {}
		_grp.vt = -100000
		_grp.v0 = -100000
		_grp.vd = false
	var vo: Dictionary = _grp.vo
	var vw: Dictionary = _grp.vw
	for m: Dictionary in group.members:
		var id := String(m.id)
		if id == my_id or vo.has(id):
			continue
		var pem := _gvk_pk(id)
		var pub := CryptoKey.new()
		if pem == "" or pub.load_from_string(pem, true) != OK:
			continue
		var k := _crypto.generate_random_bytes(32)
		vo[id] = k
		vw[id] = Marshalls.raw_to_base64(_crypto.encrypt(pub, k))
		_grp.vd = true
		_grp.v0 = now
	var due := (bool(_grp.vd) and now - int(_grp.vt) >= 500) or (now - int(_grp.v0) <= GVK_FOR_MS and now - int(_grp.vt) >= GVK_EVERY_MS)
	if vw.is_empty() or not due:
		return
	_grp.vd = false
	_grp.vt = now
	var w := {}
	for m: Dictionary in group.members:
		if vw.has(String(m.id)):
			w[String(m.id)] = vw[String(m.id)]
	if not w.is_empty():
		_group_send({"k": "gvk", "w": w})


## A member's proven "gvk": its key for its tags to this phone (decrypted once per new wrap). No wrap
## for this phone (it does not know this phone's key) means its frames count unproven, as before.
func _on_gvk(f: String, d: Dictionary) -> void:
	var w: Variant = d.get("w")
	if not w is Dictionary or (w as Dictionary).size() > MK_MAX_W:
		return
	if not _grp.has("vi"):
		_grp.vi = {}
		_grp.vwi = {}
	var mine: Variant = (w as Dictionary).get(my_id)
	if typeof(mine) != TYPE_STRING or String(mine).length() > 400:
		(_grp.vi as Dictionary).erase(f)
		(_grp.vwi as Dictionary).erase(f)
		return
	if String(mine) == String((_grp.vwi as Dictionary).get(f, "")) or not _bucket("gvk" + f, 1.0, 3.0):
		return                           # (its same key again: no decrypt)
	var k := _crypto.decrypt(_key, Marshalls.base64_to_raw(String(mine)))
	if k.size() == 32:
		_grp.vi[f] = k
		_grp.vwi[f] = String(mine)


## This phone's tags on what it sends on the group's voice topic (none while it gave no key).
func _gv_tag(d: Dictionary, n: int) -> void:
	d.erase("gt")
	var vo: Dictionary = _grp.get("vo", {})
	if vo.is_empty():
		return
	var text := gv_text(String(_grp.gid), my_id, n, d, false).to_utf8_buffer()
	var tags := PackedByteArray()
	for id: String in vo:
		tags.append_array(id.left(4).hex_decode())
		tags.append_array(_crypto.hmac_digest(HashingContext.HASH_SHA256, vo[id], text).slice(0, 6))
	d["gt"] = Marshalls.raw_to_base64(tags)


## True when `d` (from `f`, its counter `n`) carries the tag f's key for this phone makes.
func _gv_tag_ok(d: Dictionary, f: String, n: int, key: PackedByteArray) -> bool:
	var gt: Variant = d.get("gt")
	if typeof(gt) != TYPE_STRING or String(gt).length() > 160:
		return false
	var tags := Marshalls.base64_to_raw(String(gt))
	if tags.is_empty() or tags.size() % 8 != 0:
		return false
	var me := my_id.left(4).hex_decode()
	var want := _crypto.hmac_digest(HashingContext.HASH_SHA256, key, gv_text(String(_grp.gid), f, n, d, true).to_utf8_buffer()).slice(0, 6)
	for at in range(0, tags.size(), 8):
		if tags.slice(at, at + 2) == me and _crypto.constant_time_compare(want, tags.slice(at + 2, at + 8)):
			return true
	return false


## A match event to the room. The host's bots ("tk", a state of theirs: the next one replaces it)
## are dropped while the link stalls (relay_stalled). at: the time (ms; tests, default now).
func send_event(kind: String, data: Array = [], at := -1) -> void:
	if not in_session:
		return
	if kind == "tk" and relay_stalled(at if at >= 0 else Time.get_ticks_msec()):
		relay_stall_drops += 1
		return
	_room_send({"k": "ev", "e": kind, "d": data})


## The inbox's budgets (S-11): whether a message of `kind` under the id `from` is read now. Anyone
## can write to the inbox under any id, so no budget may be one that strangers' messages share with
## what matters: the answer this phone waits for (to its challenge, its join by code, its join of a
## custom room) has a wide one of its own (_inbox_waited); a friend, a member of the group, a player
## asked to be friends or a recent opponent (_peer_rank 2) one per player (spent, it shares the
## rest's); the rest share one budget per class: challenges and invites (each may cost a signature
## check and an RSA decrypt), friend requests and answers, and everything else (_inbox_budget). A
## flood of made-up messages of any kind then drops made-up messages, not a friend's challenge, a
## friend request or the word of the room's host a join waits for.
func _inbox_take(kind: String, from: String) -> bool:
	if _inbox_waited(kind, from):
		return true
	if _peer_rank(from) >= 2 and _bucket("ib" + from, INBOX_OWN_RATE, INBOX_OWN_BURST):
		return true
	var cls := String(INBOX_CLASS.get(kind, ""))
	if cls != "":
		return _bucket(cls, INBOX_CLASS_RATE, float(INBOX_CLASS_BURST[cls]))
	if _inbox_budget < 1.0:
		return false
	_inbox_budget -= 1.0
	return true


## True for an answer this phone waits for right now from that very player: to its own challenge
## ("acc" / "dec") or to its own join by code ("gin" / "gno" / "gwait"). Each carries a tag only
## the asked player can make and its handler tests that first (one HMAC, less than the reading
## of the message cost), so it is weighed outside the shared budget (within a wide one of its
## own: beyond that it shares again).
func _inbox_waited(kind: String, from: String) -> bool:
	match kind:
		"acc", "dec":
			return not _outgoing.is_empty() and String(_outgoing.get("id", "")) == from and _bucket("in-answer", 20.0, 20.0)
		"gin", "gno", "gwait":
			return code_state in ["asking", "waiting"] and not _cjoin.is_empty() and _bucket("in-code", 20.0, 20.0)
		"rin", "rno", "rwait", "rend":
			# (or to its own join of a custom room, from the host it is tied to, or any host while
			# none is, a typed ID's: a signed answer is checked within a budget per sender, an
			# unsigned one only held, _on_room_answer. Without it a flood of made-up messages lost
			# the word of the host that holds the join, "rwait", and the join gave up.)
			return join_state in ["asking", "in"] and String(_join.get("host", "")) in ["", from] and _bucket("in-room", 20.0, 20.0)
	return false


## Whether the match's arena listens (the 1 vs 1's event_received, an all-human match's event_from).
func _arena_listens() -> bool:
	return not event_received.get_connections().is_empty() or not event_from.get_connections().is_empty()


## A token bucket per sender and kind (`burst` at once, then `rate` a second): false = drop it.
## The table is bounded: at BUCKETS_MAX a new key first forgets the buckets nobody used for a
## minute (full again by then, as a new one is), and all of them if it is still full (every sender
## gets its burst once more; hundreds of senders within a minute are no table to keep).
func _bucket(key: String, rate: float, burst: float) -> bool:
	var now := Time.get_ticks_msec()
	if _buckets.size() >= BUCKETS_MAX and not _buckets.has(key):
		for k: String in _buckets.keys():
			if now - int(_buckets[k][1]) > 60000:
				_buckets.erase(k)
		if _buckets.size() >= BUCKETS_MAX:
			_buckets.clear()
	var b: Array = _buckets.get(key, [burst, now])
	var tokens := minf(burst, float(b[0]) + float(now - int(b[1])) / 1000.0 * rate)
	var ok := tokens >= 1.0
	_buckets[key] = [tokens - 1.0 if ok else tokens, now]
	return ok


# ---------------------------------------------------------------- GROUPS (design/GROUPS.txt)
# The group's room ROOT/g/<gid> carries room packets (_seal) under the group's own AES and HMAC keys,
# which only ever travel inside an invite's RSA part ("ginv") or the group room itself. Every sender
# counts its own packets from its wall clock in ms (so a member who leaves and comes back keeps
# counting up) and a receiver keeps the newest counter per sender: a replay is dropped. Only current
# members are heard, plus a "gjoin" from an id the leader invited; a blocked player never. Messages
# ("k"): "gjoin" {name, bundle} (the invitee after ACCEPT, every GROUP_JOIN_S until the roster has
# it), "groster" {members: [[id, name, bundle, team, slot]], mode, size, status} (the leader, on
# every change and every GROUP_BEAT_S: the truth for everyone), "gbeat" (each member every
# GROUP_BEAT_S), "gleave" (EXIT GROUP), "gkick" {id} (the leader's REMOVE), "gend" (DISBAND),
# "gstart" {room, aes, mac, size, roster: [[slot, id, name, bundle, team]]} (the leader's START of the
# group's own match: every member joins that match room). Silent GROUP_TIMEOUT_MS: a member is
# dropped by the leader; the leader silent that long, the group is gone (between phones of this
# version, whose messages say "bt": GROUP_SLOW_BEAT_S and GROUP_SLOW_TIMEOUT_MS, group_beat_s).
const GROUP_JOIN_S := 1.0


func in_group() -> bool:
	return not group.is_empty() and (group.members as Array).size() > 1


## True for the group's leader, and for a player in no group (a solo leads itself).
func is_group_leader() -> bool:
	return group.is_empty() or String(group.get("leader", "")) == my_id


## [{"id", "name", "bundle", "leader", "me", "team", "slot"}], the leader first, then in join order.
func group_members() -> Array:
	var out := []
	if group.is_empty():
		return out
	for m: Dictionary in group.members:
		out.append({"id": String(m.id), "name": String(m.name), "bundle": String(m.bundle), "leader": String(m.id) == String(group.leader),
			"me": String(m.id) == my_id, "team": int(m.team), "slot": int(m.slot), "lk": my_look() if String(m.id) == my_id else m.get("lk", [])})
	return out


func _group_has(id: String) -> bool:
	if group.is_empty():
		return false
	for m: Dictionary in group.members:
		if String(m.id) == id:
			return true
	return false


## What a group invite signs: who sends it, to whom, and the wrapped group keys with the size.
## `signs`: the invite of a leader that signs what it says in the group's room ("v": 2, see
## _group_send): it is part of what is signed, so nobody can take it out of an invite.
static func group_invite_text(from: String, to: String, sec: String, signs := false) -> String:
	return "%s|%s|%s|%s" % ["ginv2" if signs else "ginv", from, to, sec]


## Whether a group invite says its leader signs its messages in the group's room ("v": 2).
static func group_invite_signs(d: Dictionary) -> bool:
	var v: Variant = d.get("v")
	return (v is float or v is int) and float(v) >= 2.0


## A group invite signed by its sender's key, whose hash is the id it claims (always required).
func group_invite_proven(d: Dictionary, from: String) -> bool:
	for k in ["pk", "sig", "sec"]:
		if typeof(d.get(k)) != TYPE_STRING:
			return false
	return String(d.pk).length() <= 1200 and from == String(d.pk).sha256_text().left(32) \
		and verify_signed(String(d.pk), group_invite_text(from, my_id, String(d.sec), group_invite_signs(d)), String(d.sig))


## The leader (or a solo: the first invite makes the group, this phone its leader) invites a friend:
## their public key wraps the group's id and keys and the mode's size (16 + 32 + 32 + 1 bytes), the
## whole signed. False when it cannot go out: offline, not listed, blocked, already in, the group
## full (members and invites waiting), this phone a member but not the leader, or in a match.
func group_invite(friend_id: String) -> bool:
	if not _connected or my_id == "" or _key == null or in_session or session_multi or friend_id == my_id \
			or not peers.has(friend_id) or Game.is_blocked(friend_id) or not is_group_leader() or in_room():
		return false
	if not group.is_empty() and (_group_has(friend_id) or (group.members as Array).size() + (_grp.invited as Dictionary).size() >= GROUP_MAX):
		return false
	var pub := CryptoKey.new()
	if pub.load_from_string(String(peers[friend_id].pk), true) != OK:
		return false
	var made := group.is_empty()
	if made:
		_group_create(clampi(int(Game.team_size), 1, 4))
	var sec := String(_grp.gid).hex_decode()
	sec.append_array(_grp.aes)
	sec.append_array(_grp.mac)
	sec.append(int(group.size) if int(group.size) in [1, 2, 4] else 2)
	var wrapped := _crypto.encrypt(pub, sec)
	if wrapped.is_empty():
		if made:
			_group_close(false)
		return false
	var sec_text := Marshalls.raw_to_base64(wrapped)
	_code_kicked.erase(friend_id)
	(_grp.invited as Dictionary)[friend_id] = Time.get_ticks_msec()
	_publish_json(ROOT + "/u/" + friend_id, {"t": "ginv", "from": my_id, "name": String(Game.profile.name), "v": 2,
		"bundle": String(Game.profile.bundle), "sec": sec_text, "pk": _pk_pem, "sig": _sign(group_invite_text(my_id, friend_id, sec_text, true))})
	group_changed.emit()
	return true


func _me_entry() -> Dictionary:
	return {"id": my_id, "name": String(Game.profile.name), "bundle": String(Game.profile.bundle), "team": 0, "slot": 0}


## This phone's counter in a group room starts from the wall clock (ms): never below one it used
## before in the same group, so the others never take its packets for replays.
static func _group_seq0() -> int:
	return int(Time.get_unix_time_from_system() * 1000.0)


func _group_create(size: int) -> void:
	seek_stop()                          # (a QUICK MATCH search ends: a group never plays a random 1 vs 1)
	var gid := _crypto.generate_random_bytes(16).hex_encode()
	_grp = {"gid": gid, "aes": _crypto.generate_random_bytes(32), "mac": _crypto.generate_random_bytes(32), "seq": _group_seq0(),
		"their": {}, "seen": {}, "invited": {}, "beat_t": 0.0, "join_t": 0.0, "leader_ms": Time.get_ticks_msec(), "joining": false, "manual": false,
		"sign": true}                    # (this phone leads it: it signs what it says in the room, _group_send)
	group = {"gid": gid, "leader": my_id, "members": [_me_entry()], "status": "idle", "mode": "lonewolf", "size": size}
	NetGroup.arrange(group.members, size, false)
	_subscribe(ROOT + "/g/" + gid)


## A "ginv" in this phone's inbox. Unsigned, from a blocked player, or not the 81 bytes: ignored.
## Shown (group_invited) only from a friend this phone takes challenges from (NetMatch.allowed),
## while the lobby listens, and when not busy (in a match, in a group or joining one, another group
## invite waiting); otherwise declined at once ("dec" with the invite's tag, as a duel's).
func _on_group_invite(from: String, d: Dictionary) -> void:
	if typeof(d.get("sec")) != TYPE_STRING or Game.is_blocked(from) or not group_invite_proven(d, from):
		return
	var sec := _crypto.decrypt(_key, Marshalls.base64_to_raw(String(d.sec)))
	if sec.size() != 81 or not int(sec[80]) in [1, 2, 4]:
		_dec_blind(from)
		return
	var gid := sec.slice(0, 16).hex_encode()
	var inv := {"id": from, "gid": gid, "room": gid, "aes": sec.slice(16, 48), "mac": sec.slice(48, 80), "size": int(sec[80]),
		"lpk": String(d.pk) if group_invite_signs(d) else ""}      # (the key its leader signs with; "" a build up to 1.11.0)
	var busy := in_session or session_multi or in_group() or (not group.is_empty() and not is_group_leader()) or not _ginv.is_empty() or in_room() \
			or _room != "" or _accept_ms != 0       # (a duel's room handshake under way: no popup over it)
	if busy or not Game.is_friend(from) or not NetMatch.allowed(from, my_id) or group_invited.get_connections().is_empty():
		_publish_json(ROOT + "/u/" + from, {"t": "dec", "from": my_id, "mac": _tag(inv, "dec", my_id)})
		return
	var who := Game.clean_name(String(d.get("name", ""))) if typeof(d.get("name")) == TYPE_STRING else ""
	inv.name = who if who != "" else "PLAYER"
	inv.bundle = String(CharacterModel.bundle_info(String(d.get("bundle", "default")) if typeof(d.get("bundle")) == TYPE_STRING else "default").id)
	inv.t = Time.get_ticks_msec()
	_ginv = inv
	group_invited.emit(String(inv.name))


## Who the group invite waiting here comes from: {"id", "name", "bundle"}, {} when none.
func group_invite_from() -> Dictionary:
	return {} if _ginv.is_empty() else {"id": String(_ginv.id), "name": String(_ginv.name), "bundle": String(_ginv.bundle)}


## ACCEPT: this phone enters the group's room and says "gjoin" until the leader's roster has it (no
## match starts). DECLINE: "dec". A group of one that this phone led (its invite still out) is
## dropped for the new one.
func answer_group_invite(accept: bool) -> void:
	if _ginv.is_empty():
		return
	var inv := _ginv
	_ginv = {}
	if not accept or in_session or session_multi or in_group():
		_publish_json(ROOT + "/u/" + String(inv.id), {"t": "dec", "from": my_id, "mac": _tag(inv, "dec", my_id)})
		group_changed.emit()
		return
	seek_stop()                          # (the QUICK MATCH search ends: NetMatch sees it and stops)
	_mm_stop()
	search_needed = 0
	search_found = 0
	if not group.is_empty():
		_group_close(false)
	_grp = {"gid": inv.gid, "aes": inv.aes, "mac": inv.mac, "seq": _group_seq0(), "their": {}, "seen": {}, "invited": {},
		"beat_t": GROUP_BEAT_S, "join_t": 0.0, "leader_ms": Time.get_ticks_msec(), "join_ms": Time.get_ticks_msec(), "joining": true, "manual": false,
		"lpk": String(inv.get("lpk", ""))}
	group = {"gid": inv.gid, "leader": inv.id, "members": [{"id": inv.id, "name": inv.name, "bundle": inv.bundle, "team": 0, "slot": 0}],
		"status": "joining", "mode": "lonewolf", "size": int(inv.size)}
	_subscribe(ROOT + "/g/" + String(inv.gid))
	group_changed.emit()


## EXIT GROUP ("gleave"); the leader's is DISBAND ("gend": everyone leaves).
func leave_group() -> void:
	if group.is_empty():
		return
	_group_close(true)
	group_changed.emit()


## The leader's REMOVE: that member is told ("gkick") and leaves the roster.
func kick_from_group(id: String) -> void:
	if group.is_empty() or String(group.leader) != my_id or id == my_id or not _group_has(id):
		return
	if in_room():
		_room_kicked[id] = true          # (the room's KICK: not let in again while it is open)
	_code_kicked[id] = true              # (nor by the GROUP CODE this run: an invite still can)
	_group_send({"k": "gkick", "id": id})
	_group_drop(id)


## The leader's SELECT MODE pick, shown to the members (their SELECT MODE follows it).
func set_group_mode(mode: String, size: int, duel := false) -> void:
	if group.is_empty() or String(group.leader) != my_id or size not in [1, 2, 4] or in_room():
		return                           # (a room keeps the mode its host opened it with)
	group.mode = mode.left(16)
	group.duel = duel and mode == "lonewolf" and size == 1     # (DUEL is LONE WOLF SOLO's: the roster's "dl")
	if int(group.size) != size:
		group.size = size
		NetGroup.arrange(group.members, size, bool(_grp.manual))
	_group_roster()
	group_changed.emit()


## The leader puts a member on a side: team 0 BLUE / 1 ORANGE, slot the roster slot (-1: the first
## free one of that team; a slot someone holds swaps the two). Teams may be uneven, a slot may stay
## empty (never a bot). Echoed to everyone in "groster". False when it cannot be.
func set_group_team(member_id: String, team: int, slot := -1) -> bool:
	if group.is_empty() or String(group.leader) != my_id or not NetGroup.move(group.members, member_id, team, slot, int(group.size)):
		return false
	_grp.manual = true
	_group_roster()
	group_changed.emit()
	return true


## The leader's START (LONE WOLF online, never bots). "" when it goes: the group's own match starts
## at once when both teams have a player (the default sides: DUO with 3 or 4; or the leader's own,
## uneven allowed), else the search for the rest runs (search_found / search_needed). Otherwise the
## notice to show. A solo's 1 VS 1 is QUICK MATCH (NetMatch): "" here, nothing started.
func group_start(size: int) -> String:
	if in_room():
		return room_start()
	if not is_group_leader():
		return "ONLY THE LEADER CAN START"
	if size == 1:
		return "A GROUP CANNOT PLAY 1 VS 1: EXIT GROUP OR PICK DUO / SQUAD" if in_group() else ""
	if size not in [2, 4]:
		return "PICK DUO OR SQUAD"
	if in_session or session_multi:
		return "A MATCH IS ALREADY STARTING"
	if not in_group():
		_search_begin(size)
		return ""
	if int(group.size) != size:
		set_group_mode(String(group.mode), size)
	var plan := NetGroup.plan(group.members, size)
	if plan == "search":
		if (group.members as Array).size() > NetGroup.per_team(size):
			return "TOO MANY PLAYERS FOR ONE %s TEAM" % ("DUO" if size == 2 else "SQUAD")
		_search_begin(size)
		return ""
	if plan != "match":
		return plan
	if not _connected:
		return "OFFLINE: THE MATCH NEEDS THE INTERNET"
	_group_launch(size)
	return ""


## CANCEL of the search.
func group_search_stop() -> void:
	var was := search_needed > 0
	_mm_stop()
	search_needed = 0
	search_found = 0
	if not group.is_empty() and String(group.leader) == my_id and String(group.status) == "searching":
		group.status = "idle"
		_group_roster()
	if was:
		group_changed.emit()


## The search for the rest of the match (no bots ever): this unit (a group whole, or a solo) waits
## for other searching units (matchmaking below) until both teams are full of real players.
func _search_begin(size: int) -> void:
	search_needed = 2 * size
	search_found = maxi((group.members as Array).size(), 1) if not group.is_empty() else 1
	_mm_begin(size)
	if not group.is_empty():
		group.status = "searching"
		_group_roster()
	group_changed.emit()


# ---------------------------------------------------------------- GROUP CODE (join by code)
# Every group has a GROUP CODE of CODE_LEN digits (group_code: the leader's my_code; a solo shows its
# own, the code of the group it would lead): 2 random bucket digits, then 8 random secret digits.
# JOIN BY CODE is built on the custom room's discovery and key exchange, with the code itself the
# secret: the joiner says "gask" {from, name, bundle, pk, mac} on ROOT/gc/<bucket> (code_topic: the
# code's first 2 digits, which are separate random digits, so the topic tells nothing of the 8
# secret ones), mac = HMAC(code key, "gask" + from) with the code's stretched key (_code_key,
# CODE_STRETCH HMAC rounds). Every leader listening on that bucket checks the tag against its own code and stays
# silent when it is not theirs. The leader whose code it is answers in the joiner's inbox: "gin"
# {sec, rt} with the group's id and keys RSA-wrapped for the joiner's key (as a room's "rin") and rt
# = HMAC(code key, "gin" + sec + leader), or "gno" {full: true, rt} when the group is full. The
# joiner then says "gjoin" in the group room as an invitee does; the leader's roster is the truth.
# Rules: nobody is let in until the leader (or solo) turns JOIN BY CODE on (code_join, OFF at the
# start of every run; COPY of the code turns it on, since copying means sharing); with it off the
# leader still listens on its bucket and a valid ask becomes a question to the leader (code_asks,
# "gwait" to the joiner; ACCEPT runs the normal "gin", DECLINE or 20 s says "gno" {"no"}); an ask is answered
# only from a player DUEL CHALLENGES FROM lets in (NetMatch.allowed: never a blocked one, none with
# NOBODY, only friends with FRIENDS), never from one the leader REMOVEd this run (_code_kicked), and
# not while this phone is in QUICK MATCH (seeking); a joiner never takes a "gin" from a leader it
# blocked; a host checks at most CODE_RATE asks a second (and one a 2 s per asker), a joiner starts
# at most CODE_TRIES_MAX attempts a minute, each asks every CODE_ASK_S and gives up after
# CODE_WAIT_MS ("NO GROUP WITH THIS CODE"). A custom room has its own code and password: no group
# code in a room.
const CODE_ASK_S := 1.5
const CODE_WAIT_MS := 8000
const CODE_TRIES_MAX := 5
const CODE_RATE := 4.0
const CODE_LEN := 10           # 2 bucket digits + 8 secret digits
const CODE_STRETCH := 10000    # HMAC rounds that make a code's key
var my_code := ""              # this phone's group code (CODE_LEN digits), made once per run
var code_join := false         # the leader's switch JOIN BY CODE (off until turned on, every run)
var code_state := ""           # this phone's own JOIN BY CODE: "", "asking", "waiting", "in", "full", "none", "said_no", "no_answer", "blocked", "failed"
var _cjoin := {}               # {"code", "key", "t", "ask_t"}: the join by code under way
var _code_topic := ""          # the bucket this phone listens on for asks with its code
var _code_keys := {}           # code -> its stretched key (the own one, the one being joined)
var _code_tries: Array = []    # when the last join attempts began (ms)
var _code_kicked := {}         # ids this leader REMOVEd this run: their code asks are never answered
## Asks to join while JOIN BY CODE is off: id -> {"name", "t", "d"} (at most one per joiner, at most
## CODE_ASKS_MIN a minute shown, each for CODE_ASK_WAIT_MS), and when the last ones came (ms).
const CODE_ASK_WAIT_MS := 20000
const CODE_ASKS_MIN := 3
var code_asks := {}
var _code_ask_times: Array = []


## The GROUP CODE the GROUP bar shows: a member's is the leader's (from the roster), a leader's or
## a solo's its own; "" in a custom room.
func group_code() -> String:
	if in_room():
		return ""
	if not group.is_empty() and String(group.leader) != my_id:
		return String(group.get("code", ""))
	if my_code == "" and my_id != "":
		var r := _crypto.generate_random_bytes(8)
		my_code = "%02d%08d" % [r.decode_u32(0) % 100, r.decode_u32(4) % 100000000]
	return my_code


## The bucket topic asks for a code go to: its first 2 digits, random and apart from the 8 secret
## ones (so the topic never narrows the secret down).
static func code_topic(code: String) -> String:
	return ROOT + "/gc/" + code.left(2)


## True for a GROUP CODE as typed: CODE_LEN digits, nothing else (spaces taken out first).
static func is_group_code(code: String) -> bool:
	if code.length() != CODE_LEN:
		return false
	for ch in code:
		if not ch in "0123456789":
			return false
	return true


## How the GROUP bar shows a code: "12 3456 7890" (COPY and the joiner use the bare digits).
static func code_display(code: String) -> String:
	if code.length() != CODE_LEN:
		return code
	return "%s %s %s" % [code.left(2), code.substr(2, 4), code.right(4)]


## A code's key (stretched: CODE_STRETCH HMAC rounds, so an ask seen on the relay is slow to test
## codes against).
func _code_key(code: String) -> PackedByteArray:
	if _code_keys.has(code):
		return _code_keys[code]
	var k := ("lonewolfarena-gcode|%s" % code).sha256_buffer()
	for i in CODE_STRETCH:
		k = _crypto.hmac_digest(HashingContext.HASH_SHA256, k, code.to_utf8_buffer())
	if _code_keys.size() > 8:
		_code_keys.clear()
	_code_keys[code] = k
	return k


func _code_tag(key: PackedByteArray, what: String) -> String:
	return _crypto.hmac_digest(HashingContext.HASH_SHA256, key, what.to_utf8_buffer()).hex_encode()


## The leader's (or a solo's) switch JOIN BY CODE. A leader's roster carries it at once ("cj"), so
## a member shows the code only while it works (code_open).
func set_code_join(on: bool) -> void:
	if code_join != on:
		code_join = on
		_group_roster()
		group_changed.emit()


## Whether the GROUP CODE this phone shows lets anyone in: a leader's or a solo's own switch, a
## member's from the leader's roster ("cj"; off until a roster says on). A member shows the code and
## COPY only while it is on (its COPY cannot turn the leader's switch on).
func code_open() -> bool:
	if not group.is_empty() and String(group.leader) != my_id:
		return bool(group.get("code_join", false))
	return code_join


## JOIN BY CODE: "" when the ask went out (code_state then tells how it goes), else the notice.
func join_group_code(code: String) -> String:
	code = code.replace(" ", "").replace("-", "").strip_edges()
	if not is_group_code(code):
		return "A GROUP CODE HAS %d DIGITS" % CODE_LEN
	# The same code again while its join waits to be let in: asked afresh, the waiting join dropped
	# only once every check below lets the new ask go out (a refused one keeps it as it was).
	var again := code_state == "in" and bool(_grp.get("joining", false)) and not in_room() and code == String(group.get("code", ""))
	if code == (my_code if again else group_code()):
		return "THIS IS YOUR OWN GROUP CODE"
	if not again and (in_group() or in_room() or (not group.is_empty() and String(group.leader) != my_id)):
		return "EXIT YOUR GROUP FIRST"
	if in_session or session_multi:
		return "A MATCH IS ALREADY STARTING"
	if seeking or search_needed > 0:
		return "CANCEL THE SEARCH FIRST"
	if not _connected or _key == null:
		return "OFFLINE: JOINING A GROUP NEEDS THE INTERNET"
	if code_state in ["asking", "waiting"]:
		return "A JOIN IS ALREADY UNDER WAY"
	var now := Time.get_ticks_msec()
	_code_tries = _code_tries.filter(func(t: int) -> bool: return now - t < 60000)
	if _code_tries.size() >= CODE_TRIES_MAX:
		return "TOO MANY TRIES: WAIT A MINUTE"
	if again:
		_group_close(true)
		code_state = ""
	_code_tries.append(now)
	_cjoin = {"code": code, "key": _code_key(code), "t": now, "ask_t": 0.0}
	code_state = "asking"
	group_changed.emit()
	return ""


## The joiner's "gask" as it goes out.
func _code_ask_msg() -> Dictionary:
	return {"t": "gask", "from": my_id, "name": String(Game.profile.name), "bundle": String(Game.profile.bundle), "pk": _pk_pem,
		"mac": _code_tag(_cjoin.key, "gask" + my_id)}


## Every frame: the leader listens on its code's bucket while code joins can come in (JOIN BY CODE
## on, not in QUICK MATCH); a join by code asks every CODE_ASK_S until answered or CODE_WAIT_MS.
func _tick_code(delta: float, now: int) -> void:
	var want := ""
	if _connected and _want_lobby and my_id != "" and is_group_leader() and not in_room() and room_code == "" \
			and not in_session and not session_multi and not seeking and code_state not in ["asking", "waiting"]:
		want = code_topic(group_code())
	if want != _code_topic:
		if _code_topic != "" and _connected:
			_unsubscribe(_code_topic)
		_code_topic = want
		if want != "":
			_subscribe(want)
	for id: String in code_asks.keys():
		if now - int(code_asks[id].t) > CODE_ASK_WAIT_MS:
			answer_code_ask(id, false)    # (not answered in time: no)
	if code_state in ["asking", "waiting"] and not _cjoin.is_empty():
		_cjoin.ask_t = float(_cjoin.ask_t) - delta
		if float(_cjoin.ask_t) <= 0.0:
			_cjoin.ask_t = CODE_ASK_S
			_publish_json(code_topic(String(_cjoin.code)), _code_ask_msg())
		if now - int(_cjoin.t) > (CODE_ASK_WAIT_MS + 3000 if code_state == "waiting" else CODE_WAIT_MS):
			# (a leader that was asked and never answered is not "no group with this code")
			var asked := code_state == "waiting"
			_cjoin = {}
			code_state = "no_answer" if asked else "none"
			group_changed.emit()


## A "gask" on this phone's bucket: answered only when its tag is this phone's code's ("" else, the
## ask is another group's). Returns the answer that went out ({} for none).
func _on_code_ask(d: Dictionary, accepted := false) -> Dictionary:
	var from := String(d.get("from", "")) if typeof(d.get("from")) == TYPE_STRING else ""
	if String(d.get("t", "")) != "gask" or not is_id_text(from) or from == my_id or typeof(d.get("mac")) != TYPE_STRING:
		return {}
	if in_room() or not is_group_leader() or in_session or session_multi or seeking:
		return {}
	if not accepted and not _bucket("gc", CODE_RATE, 8.0):
		return {}
	var key := _code_key(group_code())
	if String(d.mac).length() > 64 or not _crypto.constant_time_compare(_code_tag(key, "gask" + from).to_utf8_buffer(), String(d.mac).to_utf8_buffer()):
		return {}                    # another group's code in the same bucket
	# (the sender's own budget only after the tag: an ask that does not know the code leaves nothing behind)
	if not accepted and not _bucket("gc" + from, 0.5, 3.0):
		return {}
	if not NetMatch.allowed(from, my_id) or _code_kicked.has(from) or typeof(d.get("pk")) != TYPE_STRING \
			or not key_text_ok(String(d.pk)) or from != String(d.pk).sha256_text().left(32):
		return {}                    # blocked, not let in by DUEL CHALLENGES FROM, or REMOVEd: no answer
	if not code_join and not accepted:
		return _code_pending(from, d, key)
	var taken := 0
	if not group.is_empty():
		taken = (group.members as Array).size() + (_grp.invited as Dictionary).size()
		if (_grp.invited as Dictionary).has(from):
			taken -= 1
	if not _group_has(from) and taken >= GROUP_MAX:
		var no := {"t": "gno", "from": my_id, "full": true, "rt": _code_tag(key, "gno" + my_id)}
		_publish_json(ROOT + "/u/" + from, no)
		return no
	var made := group.is_empty()
	if made:
		_group_create(clampi(int(Game.team_size), 1, 4))
	var sec := _room_sec(String(d.pk))
	if sec == "":
		if made:
			_group_close(false)
		return {}
	if not _group_has(from):
		(_grp.invited as Dictionary)[from] = Time.get_ticks_msec()
	var who := Game.clean_name(String(d.get("name", ""))) if typeof(d.get("name")) == TYPE_STRING else ""
	var b := String(CharacterModel.bundle_info(String(d.get("bundle", "default")) if typeof(d.get("bundle")) == TYPE_STRING else "default").id)
	if not peers.has(from) and peers.size() < MAX_PEERS:
		peers[from] = {"name": who if who != "" else "PLAYER", "bundle": b, "pk": String(d.pk), "seen": Time.get_ticks_msec()}
	# ("pk" and "rt2": this leader signs what it says in the group's room, see _group_send)
	var msg := {"t": "gin", "from": my_id, "name": String(Game.profile.name), "bundle": String(Game.profile.bundle), "sec": sec,
		"rt": _code_tag(key, "gin" + sec + my_id), "pk": _pk_pem, "rt2": _code_tag(key, "gin2" + sec + my_id + _pk_pem)}
	_publish_json(ROOT + "/u/" + from, msg)
	group_changed.emit()
	return msg


## A valid code ask while JOIN BY CODE is off: the leader is asked (code_asked; one waiting ask per
## joiner, at most CODE_ASKS_MIN new ones a minute, the rest dropped silently) and the joiner told
## to wait ("gwait", tagged with the code's key: only the code's holder can say it).
func _code_pending(from: String, d: Dictionary, key: PackedByteArray) -> Dictionary:
	var now := Time.get_ticks_msec()
	if not code_asks.has(from):
		_code_ask_times = _code_ask_times.filter(func(t: int) -> bool: return now - t < 60000)
		if _code_ask_times.size() >= CODE_ASKS_MIN:
			return {}
		_code_ask_times.append(now)
		var who := Game.clean_name(String(d.get("name", ""))) if typeof(d.get("name")) == TYPE_STRING else ""
		code_asks[from] = {"name": who if who != "" else "PLAYER", "t": now, "d": d.duplicate()}
		code_asked.emit(from, String(code_asks[from].name))
	var msg := {"t": "gwait", "from": my_id, "rt": _code_tag(key, "gwait" + my_id)}
	_publish_json(ROOT + "/u/" + from, msg)
	return msg


## The leader's answer to a waiting code ask: ACCEPT lets the player in as JOIN BY CODE would (the
## same checks again), DECLINE (or no answer in time) tells them no ("gno" {"no": true}).
func answer_code_ask(from: String, yes: bool) -> Dictionary:
	if not code_asks.has(from):
		return {}
	var a: Dictionary = code_asks[from]
	code_asks.erase(from)
	if yes and not Game.is_blocked(from):
		var let_in := _on_code_ask(a.d, true)
		if not let_in.is_empty():
			return let_in
		# ACCEPT cannot go through any more (this phone went into a match, a room or a search
		# meanwhile): the joiner hears "no" now instead of waiting out its time, and the caller
		# gets the "gno" back (the lobby tells the leader).
	if group_code() == "":
		return {}
	var no := {"t": "gno", "from": my_id, "no": true, "rt": _code_tag(_code_key(group_code()), "gno" + my_id)}
	_publish_json(ROOT + "/u/" + from, no)
	return no


## The joiner: the leader's "gin" (the group's keys, wrapped for this phone), "gno" (full, or "no":
## the leader said no) or "gwait" (the leader was asked: JOIN BY CODE is off there), all tagged with
## the code's key; a "gin" from a leader this phone blocked is refused.
func _on_code_answer(from: String, d: Dictionary) -> void:
	if not code_state in ["asking", "waiting"] or _cjoin.is_empty() or typeof(d.get("rt")) != TYPE_STRING:
		return
	var key: PackedByteArray = _cjoin.key
	if String(d.t) == "gwait":
		if code_state == "asking" and _crypto.constant_time_compare(_code_tag(key, "gwait" + from).to_utf8_buffer(), String(d.rt).to_utf8_buffer()):
			code_state = "waiting"
			_cjoin.t = Time.get_ticks_msec()
			group_changed.emit()
		return
	if String(d.t) == "gno":
		if _crypto.constant_time_compare(_code_tag(key, "gno" + from).to_utf8_buffer(), String(d.rt).to_utf8_buffer()):
			_cjoin = {}
			code_state = "said_no" if d.get("no") == true else "full"
			group_changed.emit()
		return
	var sec_text := String(d.get("sec", "")) if typeof(d.get("sec")) == TYPE_STRING else ""
	if sec_text == "" or sec_text.length() > 1024 \
			or not _crypto.constant_time_compare(_code_tag(key, "gin" + sec_text + from).to_utf8_buffer(), String(d.rt).to_utf8_buffer()):
		return
	if Game.is_blocked(from):
		_cjoin = {}
		code_state = "blocked"           # never into the group of a leader this player blocked
		group_changed.emit()
		return
	var sec := PackedByteArray() if _key == null else _crypto.decrypt(_key, Marshalls.base64_to_raw(sec_text))
	if in_group() or in_room() or in_session or session_multi or sec.size() != 81 or not int(sec[80]) in [1, 2, 4]:
		_cjoin = {}
		code_state = "failed"            # the leader's answer cannot be taken here: COULD NOT JOIN
		group_changed.emit()
		return
	var code := String(_cjoin.code)
	_cjoin = {}
	code_state = "in"
	seek_stop()
	_mm_stop()
	search_needed = 0
	search_found = 0
	if not group.is_empty():
		_group_close(false)              # (a group of one this phone led, an invite still out)
	var who := Game.clean_name(String(d.get("name", ""))) if typeof(d.get("name")) == TYPE_STRING else ""
	var b := String(CharacterModel.bundle_info(String(d.get("bundle", "default")) if typeof(d.get("bundle")) == TYPE_STRING else "default").id)
	var gid := sec.slice(0, 16).hex_encode()
	# The leader's key, when its answer says it signs its messages in the group's room.
	var lpk := String(d.get("pk", "")) if typeof(d.get("pk")) == TYPE_STRING and typeof(d.get("rt2")) == TYPE_STRING else ""
	if lpk != "" and (lpk.length() > 1200 or from != lpk.sha256_text().left(32) or not _crypto.constant_time_compare(
			_code_tag(key, "gin2" + sec_text + from + lpk).to_utf8_buffer(), String(d.rt2).to_utf8_buffer())):
		lpk = ""
	_grp = {"gid": gid, "aes": sec.slice(16, 48), "mac": sec.slice(48, 80), "seq": _group_seq0(), "their": {}, "seen": {}, "invited": {},
		"beat_t": GROUP_BEAT_S, "join_t": 0.0, "leader_ms": Time.get_ticks_msec(), "join_ms": Time.get_ticks_msec(), "joining": true, "manual": false,
		"lpk": lpk}
	group = {"gid": gid, "leader": from, "members": [{"id": from, "name": who if who != "" else "PLAYER", "bundle": b, "team": 0, "slot": 0}],
		"status": "joining", "mode": "lonewolf", "size": int(sec[80]), "code": code}
	_subscribe(ROOT + "/g/" + gid)
	group_changed.emit()


## The leader of a group of exactly two plays the other member 1 vs 1 (START with SOLO): a plain
## duel challenge (invite) carrying "gd", the group's tag (group_duel_tag), so the member's phone
## takes it at once from its leader and from nobody else (_on_inbox). The match and its results are
## the usual 1 vs 1's; the group stays (its room beats on meanwhile). "" when it went out, else the
## notice to show.
func group_duel() -> String:
	if not in_group() or (group.members as Array).size() != 2 or in_room():
		return "A DUEL NEEDS A GROUP OF TWO"
	if String(group.leader) != my_id:
		return "ONLY THE LEADER CAN START"
	if in_session or session_multi or not _outgoing.is_empty():
		return "A MATCH IS ALREADY STARTING"
	if not _connected:
		return "OFFLINE: THE MATCH NEEDS THE INTERNET"
	var other := {}
	for m: Dictionary in group.members:
		if String(m.id) != my_id:
			other = m
	var oid := String(other.get("id", ""))
	if Game.is_blocked(oid) or not invite(oid, {"gd": group_duel_tag(my_id)}):
		return "%s CANNOT BE REACHED RIGHT NOW" % String(other.get("name", "THE OTHER PLAYER"))
	return ""


## The group's tag over a duel from `sender` (HMAC with the group's MAC key: only members can make it).
func group_duel_tag(sender: String) -> String:
	if _grp.is_empty():
		return ""
	return _crypto.hmac_digest(HashingContext.HASH_SHA256, _grp.mac, ("gduel" + String(_grp.gid) + sender).to_utf8_buffer()).hex_encode()


# ---------------------------------------------------------------- matchmaking (gseek / gmatch)
# Every searching LEADER (a solo searcher leads a unit of one) says "gseek" on ROOT/mm/g<size>
# every MM_SEEK_S (never retained): {"t": "gseek3" (GSEEK_KIND), "id", "pk", "m": [[id, name, bundle], ...] (its
# unit, leader first), "saw": [leader ids it heard]}. Units are never split. The leader with the
# lowest id among itself and the units that see it is the MATCH HOST: once the units it hears fill
# two teams exactly (NetGroup.pick_units) it sends each other unit's leader a signed "gmatch" to the
# inbox: "sec" = RSA(that leader's key, room(16) + aes(32) + mac(32) + size byte), "roster" the
# match's slots (public lobby data: ids, names, outfits), "sig" over gmatch|from|to|sec|roster. The
# leader answers "gacc" (an HMAC with the match keys) or "dec", forwards "gstart" (with the host) in
# its group room and joins the match room; the host, once every unit took it, does the same for its
# own unit. A unit that does not answer within MM_ACCEPT_MS is skipped a while and the host seeks on.
# A "gseek" is SIGNED ("sig" over gseek_text with the key its id is the hash of, "ts" its sender's
# clock in unix ms, each one later than the last): nobody searches under an id whose key they do
# not hold. It carries a short random word "c" that its sender changes every MM_NONCE_S, and each
# "saw" entry is the leader's id followed by the word that leader said last: a unit HEARS this one
# only when its signed "saw" carries this search's word of now or the one before, so a recorded
# "gseek" (of another search, or of minutes ago) neither decides, nor is offered a match, nor is
# counted. A lower unit that hears this one and could make the match from what this one hears but
# sends no "gmatch" within MM_DECIDE_MS is skipped (longer each time: _mm_snub) and the next lowest
# decides: a silent host, real or made up, cannot hold the search. Builds up to 1.11.0 sign no
# "gseek": the two kinds search side by side and are not matched with each other.
const MM_SEEK_S := 2.0
const MM_ALONE_S := 6.0               # ... no other unit heard: this often (a unit new to it is answered at once)
const MM_SEEN_MS := 6000              # a searching unit not heard this long is left out
const MM_ACCEPT_MS := 15000           # the host waits this long for every unit's "gacc"
const MM_SNUB_MS := 20000             # a unit that did not take the host's "gmatch" is skipped this long (doubled each further time)
const MM_SNUB_MAX_MS := 320000
const MM_DECIDE_MS := 6000            # a lower unit that could make the match and stays silent this long is skipped
const MM_NONCE_S := 10.0              # this search's word ("c") changes this often; the one before still counts
const MM_UNITS_MAX := 24
## {"size", "seek_t", "units": id -> {"m", "pk", "saw": id -> the word it heard, "c": its word, "ms"},
## "snub": id -> ms it ends, "strikes": id -> times skipped, "pending": id -> bool, "pend_ms", "room",
## "aes", "mac", "roster", "c", "c0", "c_t", "ts", "last": id -> its last "ts", "wait_id", "wait_ms"}
var _mm := {}


func _mm_topic() -> String:
	return ROOT + "/mm/g%d" % int(_mm.get("size", 2))


func _mm_begin(size: int) -> void:
	_mm_stop()
	_mm = {"size": size, "seek_t": 0.0, "units": {}, "snub": {}, "strikes": {}, "pending": {}, "pend_ms": 0, "room": "",
		"aes": PackedByteArray(), "mac": PackedByteArray(), "roster": [], "c": _crypto.generate_random_bytes(4).hex_encode(), "c0": "",
		"c_t": MM_NONCE_S, "ts": 0, "last": {}, "wait_id": "", "wait_ms": 0}
	if _connected:
		_subscribe(_mm_topic())


func _mm_stop() -> void:
	if _mm.is_empty():
		return
	if _connected:
		_unsubscribe(_mm_topic())
	_mm = {}


## This phone's unit as "gseek" carries it: the group's members (leader first) or this player alone.
func _mm_unit() -> Array:
	if group.is_empty():
		var me := _me_entry()
		return [[String(me.id), String(me.name), String(me.bundle)]]
	var out := []
	for m: Dictionary in group.members:
		out.append([String(m.id), String(m.name), String(m.bundle)])
	return out


## What a "gseek" signs: who searches which size, its unit, who it heard (with their words), its
## own word and its time.
static func gseek_text(id: String, size: int, m: Variant, saw: Variant, c: String, ts: int) -> String:
	return "gseek|%s|%d|%s|%s|%s|%d" % [id, size, JSON.stringify(m), JSON.stringify(saw), c, ts]


## A searching unit's "gseek" off the relay (any player can publish one): the cheap tests first (the
## fields, the id is the key's hash, newer than its last one, a whole unit, nobody blocked), then
## its signature, one check a second for a unit already heard and a shared budget for new ones.
func _on_gseek(payload: PackedByteArray) -> void:
	if _mm.is_empty() or payload.size() > MAX_MESSAGE:
		return
	var d: Variant = JSON.parse_string(payload.get_string_from_utf8())
	if not d is Dictionary or String((d as Dictionary).get("t", "")) != GSEEK_KIND:
		return
	for k in ["id", "pk", "sig", "c"]:
		if typeof(d.get(k)) != TYPE_STRING:
			return                       # (a build up to 1.11.0 signs none: not matched with this one)
	if not (d.get("ts") is float or d.get("ts") is int) or not d.get("saw") is Array:
		return
	var id := String(d.id)
	var pk := String(d.pk)
	var c := String(d.c)
	var ts := int(d.ts)
	if id == my_id or not Game.is_player_id(id) or pk.length() > 1200 or String(d.sig).length() > 700 or c.length() > 16 \
			or id != pk.sha256_text().left(32) or ts <= int((_mm.last as Dictionary).get(id, 0)):
		return
	var unit := NetGroup.unit_from(d.get("m"), id, int(_mm.size))
	if unit.is_empty():
		return
	for m: Dictionary in unit:
		if Game.is_blocked(String(m.id)) or String(m.id) == my_id or _group_has(String(m.id)):
			return                       # never with a blocked player (nor a unit that claims one of ours)
	var units: Dictionary = _mm.units
	if not (_bucket("gs" + id, 1.0, 3.0) if units.has(id) else _bucket("gseek", 10.0, 12.0)):
		return
	if not verify_signed(pk, gseek_text(id, int(_mm.size), d.get("m"), d.saw, c, ts), String(d.sig)):
		return
	var saw := {}
	for s: Variant in (d.saw as Array).slice(0, MM_UNITS_MAX):
		if typeof(s) == TYPE_STRING:
			saw[String(s).left(32)] = String(s).substr(32, 16)
	if not units.has(id) and units.size() >= MM_UNITS_MAX:
		# Full: a unit that hears this one takes the place of one that does not (heard longest ago),
		# and a unit with a friend or a player this phone knows in it (_mm_rank) the place of one
		# with nobody it knows: made-up units that hear this one (each with a real key of its own)
		# cannot keep a friend's unit out.
		var rank := _mm_rank(unit)
		var out := ""
		for u: String in units:
			if (not _mm_hears(u) or _mm_rank(units[u].m) < rank) and (out == "" or int(units[u].ms) < int(units[out].ms)):
				out = u
		if out == "" or not _mm_word_ok(String(saw.get(my_id, ""))):
			return
		units.erase(out)
	var last: Dictionary = _mm.last
	if last.size() > MM_UNITS_MAX * 8:
		last.clear()                 # (bounded; at worst one recorded "gseek" is taken once more)
	last[id] = ts
	if not units.has(id):
		_mm.seek_t = minf(float(_mm.seek_t), 0.2)     # a unit new to this search hears it at once
	units[id] = {"m": unit, "pk": pk, "saw": saw, "c": c, "ms": Time.get_ticks_msec()}


## How much a searching unit (its members) is to this phone: the highest _peer_rank among them.
func _mm_rank(members: Array) -> int:
	var best := 0
	for m: Variant in members:
		if m is Dictionary:
			best = maxi(best, _peer_rank(String((m as Dictionary).get("id", ""))))
	return best


## Whether `word` is this search's word of now or the one before.
func _mm_word_ok(word: String) -> bool:
	return word != "" and (word == String(_mm.c) or word == String(_mm.c0))


## Whether the unit `id` hears this one NOW: its signed "saw" carries this search's fresh word.
func _mm_hears(id: String) -> bool:
	var units: Dictionary = _mm.units
	return units.has(id) and _mm_word_ok(String((units[id].saw as Dictionary).get(my_id, "")))


## Skips the unit `id` a while: MM_SNUB_MS, doubled each further time in this search (a unit that
## keeps wasting this one's time is asked ever more rarely), MM_SNUB_MAX_MS at most.
func _mm_snub(id: String, now: int) -> void:
	var strikes: Dictionary = _mm.strikes
	if strikes.size() > MM_UNITS_MAX * 8:
		strikes.clear()
	var n := int(strikes.get(id, 0))
	strikes[id] = n + 1
	_mm.snub[id] = now + mini(MM_SNUB_MS << mini(n, 8), MM_SNUB_MAX_MS)


## Every frame while this leader searches: "gseek", the units heard, the host's pick and its wait.
func _tick_mm(delta: float, now: int) -> void:
	if in_session or session_multi:
		return
	var units: Dictionary = _mm.units
	for id: String in units.keys():
		if now - int(units[id].ms) > MM_SEEN_MS:
			units.erase(id)
	var snub: Dictionary = _mm.snub
	for id: String in snub.keys():
		if now > int(snub[id]):
			snub.erase(id)
	_mm.c_t = float(_mm.c_t) - delta
	if float(_mm.c_t) <= 0.0:
		_mm.c_t = MM_NONCE_S
		_mm.c0 = _mm.c
		_mm.c = _crypto.generate_random_bytes(4).hex_encode()
	_mm.seek_t = float(_mm.seek_t) - delta
	if float(_mm.seek_t) <= 0.0:
		_mm.seek_t = MM_SEEK_S if not units.is_empty() else MM_ALONE_S
		# (the units that hear this one first: at most 12 are named)
		var heard := units.keys()
		heard.sort_custom(func(a: String, b: String) -> bool: return _mm_hears(a) and not _mm_hears(b))
		var saw := []
		for id: String in heard.slice(0, 12):
			saw.append(id + String(units[id].c))
		var unit := _mm_unit()
		_mm.ts = maxi(unix_ms(), int(_mm.ts) + 1)
		_publish_json(_mm_topic(), {"t": GSEEK_KIND, "id": my_id, "pk": _pk_pem, "m": unit, "saw": saw, "c": String(_mm.c), "ts": int(_mm.ts),
			"sig": _sign(gseek_text(my_id, int(_mm.size), unit, saw, String(_mm.c), int(_mm.ts)))})
	var mine := _mm_unit().size()
	var found := mine
	for id: String in units:
		if _mm_hears(id):
			found += (units[id].m as Array).size()
	found = mini(found, search_needed)
	if found != search_found:
		search_found = found
		_group_roster()
		group_changed.emit()
	var pending: Dictionary = _mm.pending
	if not pending.is_empty():
		var all_in := true
		for id: String in pending:
			all_in = all_in and bool(pending[id])
		if all_in:
			_mm_launch()
		elif now - int(_mm.pend_ms) > MM_ACCEPT_MS:
			for id: String in pending:
				if not bool(pending[id]):
					_mm_snub(id, now)
			_mm.pending = {}
		return
	# The host: the lowest id among this leader and the units that hear it.
	var cands := []
	var lower := ""
	for id: String in units:
		if _mm_hears(id) and not snub.has(id):
			cands.append(id)
			if id < my_id and (lower == "" or id < lower):
				lower = id
	cands.sort_custom(func(a: String, b: String) -> bool: return (units[a].m as Array).size() > (units[b].m as Array).size())
	var list := [{"n": mine}]
	for id: String in cands:
		list.append({"n": (units[id].m as Array).size()})
	var pick := NetGroup.pick_units(list, int(_mm.size))
	if pick.is_empty() or lower == "":
		_mm.wait_id = ""
	if pick.is_empty():
		return
	if lower != "":
		# A lower id decides: its "gmatch" comes here. One that could make this match and stays
		# silent is skipped, and the next lowest decides.
		if String(_mm.wait_id) != lower:
			_mm.wait_id = lower
			_mm.wait_ms = now
		elif now - int(_mm.wait_ms) > MM_DECIDE_MS:
			_mm_snub(lower, now)
			_mm.wait_id = ""
		return
	_mm_offer(pick, cands)


## The host's pick: the match roster (BLUE first, each unit in its order) and a "gmatch" to each
## other unit's leader.
func _mm_offer(pick: Array, cands: Array) -> void:
	var size := int(_mm.size)
	var per := NetGroup.per_team(size)
	var next := [0, per]
	var roster := []
	var leaders := []
	for p: Array in pick:
		var i := int(p[0])
		var t := int(p[1])
		var members: Array = []
		if i == 0:
			for e: Array in _mm_unit():
				members.append({"id": String(e[0]), "name": String(e[1]), "bundle": String(e[2])})
		else:
			members = (_mm.units[String(cands[i - 1])].m as Array)
			leaders.append(String(cands[i - 1]))
		for m: Dictionary in members:
			roster.append({"slot": int(next[t]), "id": String(m.id), "name": String(m.name), "bundle": String(m.bundle), "team": t})
			next[t] = int(next[t]) + 1
	roster.sort_custom(func(a: Dictionary, b: Dictionary) -> bool: return int(a.slot) < int(b.slot))
	var room := _crypto.generate_random_bytes(16)
	var aes := _crypto.generate_random_bytes(32)
	var mac := _crypto.generate_random_bytes(32)
	var packed := NetGroup.pack_roster(roster)
	var pending := {}
	for id: String in leaders:
		var pub := CryptoKey.new()
		if pub.load_from_string(String(_mm.units[id].pk), true) != OK:
			return
		var sec := room.duplicate()
		sec.append_array(aes)
		sec.append_array(mac)
		sec.append(size)
		var wrapped := _crypto.encrypt(pub, sec)
		if wrapped.is_empty():
			return
		var sec_text := Marshalls.raw_to_base64(wrapped)
		_publish_json(ROOT + "/u/" + id, {"t": "gmatch", "from": my_id, "sec": sec_text, "roster": packed,
			"sig": _sign(gmatch_text(my_id, id, sec_text, packed))})
		pending[id] = false
	_mm.pending = pending
	_mm.pend_ms = Time.get_ticks_msec()
	_mm.room = room.hex_encode()
	_mm.aes = aes
	_mm.mac = mac
	_mm.roster = roster


## What a "gmatch" signs.
static func gmatch_text(from: String, to: String, sec: String, roster: Array) -> String:
	return "gmatch|%s|%s|%s|%s" % [from, to, sec, JSON.stringify(roster)]


## Every unit took the host's match: the host's own unit goes in (its members by "gstart").
func _mm_launch() -> void:
	var room := String(_mm.room)
	var aes: PackedByteArray = _mm.aes
	var mac: PackedByteArray = _mm.mac
	var roster: Array = _mm.roster
	_group_launch_with(int(_mm.size), roster, room, aes, mac, my_id)


## A searching leader's inbox: the host's "gmatch". Taken only from a unit this search heard (its
## signed key), while searching that size and not deciding itself; its roster must hold this
## unit whole on one team and the host. Then "gacc", the group's "gstart", the match room.
func _on_gmatch(from: String, d: Dictionary) -> void:
	if _mm.is_empty() or not (_mm.pending as Dictionary).is_empty() or in_session or session_multi or not is_group_leader() \
			or not (_mm.units as Dictionary).has(from) or typeof(d.get("sec")) != TYPE_STRING or typeof(d.get("sig")) != TYPE_STRING:
		return
	var packed: Variant = d.get("roster")
	if not packed is Array or not verify_signed(String(_mm.units[from].pk), gmatch_text(from, my_id, String(d.sec), packed), String(d.sig)):
		return
	var sec := _crypto.decrypt(_key, Marshalls.base64_to_raw(String(d.sec)))
	var size := int(_mm.size)
	if sec.size() != 81 or int(sec[80]) != size:
		return
	var room := sec.slice(0, 16).hex_encode()
	var aes := sec.slice(16, 48)
	var mac := sec.slice(48, 80)
	var roster := NetGroup.roster_from(packed, size)
	var team := -1
	var ok := not roster.is_empty()
	var ids := {}
	for e: Dictionary in roster:
		ids[String(e.id)] = int(e.team)
	for e: Array in _mm_unit():
		var id := String(e[0])
		if not ids.has(id) or (team >= 0 and int(ids[id]) != team):
			ok = false
		elif team < 0:
			team = int(ids[id])
	ok = ok and ids.has(from)
	if not ok:
		_publish_json(ROOT + "/u/" + from, {"t": "dec", "from": my_id, "mac": _tag({"mac": mac, "room": room}, "dec", my_id)})
		return
	_publish_json(ROOT + "/u/" + from, {"t": "gacc", "from": my_id, "mac": _tag({"mac": mac, "room": room}, "gacc", my_id)})
	_group_launch_with(size, roster, room, aes, mac, from)


## The host hears a unit's answer to its "gmatch" ("gacc" or "dec", tagged with the match keys).
func _on_gmatch_answer(from: String, d: Dictionary, accepted: bool) -> bool:
	if _mm.is_empty() or not (_mm.pending as Dictionary).has(from) \
			or not _tagged(d, {"mac": _mm.mac, "room": _mm.room}, "gacc" if accepted else "dec", from):
		return false
	if accepted:
		_mm.pending[from] = true
	else:
		_mm_snub(from, Time.get_ticks_msec())
		_mm.pending = {}               # (the units that took it give up on this host after a while)
	return true


## A message into the group's room. The LEADER of a group signs every one ("sg" over
## group_msg_text: the group, this phone, the packet's counter and all it says): the room's keys
## are shared by every member and a packet names its own sender, so without it any member could
## speak as the leader (a new roster, REMOVE, DISBAND, a START into a match of its own). A custom
## room's host signs what only it may say in its own way (ROOM_SIGNED, _group_packet).
func _group_send(d: Dictionary) -> void:
	if _grp.is_empty():
		return
	_publish(ROOT + "/g/" + String(_grp.gid), _group_packet(d))


## A message to this phone's group as it goes out: this phone's next counter, sealed with the
## group's keys.
func _group_packet(d: Dictionary) -> PackedByteArray:
	_grp.seq = int(_grp.seq) + 1
	d["bt"] = 1                          # (this version's: it beats slowly with phones that say so too, group_beat_s)
	if _key != null and not in_room() and bool(_grp.get("sign", false)):
		# A group's leader (not a room's host: below) signs all it says ("sg", group_msg_text).
		d["sg"] = _sign(group_msg_text(String(_grp.gid), my_id, int(_grp.seq), d))
	elif _key != null and in_room() and String(group.leader) == my_id and String(d.get("k", "")) in ROOM_SIGNED:
		# What only a room's host may say goes out signed (the message as text "ct", its number
		# "sn", "hs" over room_ctl_text): every player in the room holds the same room keys, so
		# without it any of them could send a roster, a KICK, CLOSE or START in the host's name.
		# The same message again (the roster every GROUP_BEAT_S) keeps its number and signature:
		# one signature per change, not per beat. A 1.10.x phone reads the plain fields as before.
		var ct := JSON.stringify(d)
		if ct != String(_grp.get("ct", "")):
			_grp.ct = ct
			_grp.sn = int(_grp.seq)
			_grp.hs = _sign(room_ctl_text(String(_grp.gid), int(_grp.sn), ct))
		d.ct = ct
		d.sn = int(_grp.sn)
		d.hs = String(_grp.hs)
		d.erase("lk")      # (the seats' looks ride in the signed text only: the phones that read them read that)
	elif _key != null and (String(group.get("leader", "")) != my_id or String(d.get("k", "")) == "gvk"):
		# A member signs what it says too (with its own key, the same text): no other member can
		# say it in its name (EXIT GROUP for it, a huge counter that silences it, its chat). A room's
		# player signs this way, once, all it says (its join, beat, leave, place change, chat line):
		# its host checks it under the key it asked in with, the other players under the one they
		# know (_on_group); a 1.11.0 host reads the plain fields. A room's host signs its voice keys
		# ("gvk") this way.
		d["sg"] = _sign(group_msg_text(String(_grp.gid), my_id, int(_grp.seq), d))
	return _seal(d, my_id, int(_grp.seq), _grp.aes, _grp.mac)


## The key a member of this phone's group signs what it says with (_group_packet), as this phone
## knows it: from a signed message of its here before, or from its signed lobby announce (the
## build that signs the one signs the other). "" for a member of a build up to 1.11.0, or one this
## phone never heard announce: its messages count unproven, as before. (A friend listed from an
## unsigned announce, _old_friend_hello, has "ts" 0: a build that signs none of this.)
func _member_key(f: String) -> String:
	var known := String((_grp.get("msk", {}) as Dictionary).get(f, ""))
	if known != "":
		return known
	var p: Dictionary = peers.get(f, {})
	if int(p.get("ts", 0)) > 0 and typeof(p.get("pk")) == TYPE_STRING and String(p.pk).sha256_text().left(32) == f:
		return String(p.pk)
	return ""


## What the leader's signature over a group room message covers: the group, the sender, the
## packet's counter (a recorded one is of no use: counters only go up) and everything the message
## says, as its JSON reads once parsed (the same text on both phones).
static func group_msg_text(gid: String, from: String, n: int, d: Dictionary) -> String:
	var body := d.duplicate()
	for k in ["sg", "f", "n"]:
		body.erase(k)
	return "grp|%s|%s|%d|%s" % [gid, from, n, JSON.stringify(JSON.parse_string(JSON.stringify(body)))]


## The leader's roster: the truth for every member.
func _group_roster() -> void:
	if group.is_empty() or String(group.leader) != my_id:
		return
	_group_send(_roster_msg())


## The leader's "groster" as it goes out: the members, mode, size, status and, out of a room, the
## GROUP CODE with the switch JOIN BY CODE ("cj"), inside the group room's encryption.
func _roster_msg() -> Dictionary:
	var msg := {"k": "groster", "members": NetGroup.pack_members(group.members), "mode": String(group.mode),
		"size": int(group.size), "status": String(group.status), "found": search_found}
	if not in_room():
		msg.code = group_code()          # (inside the group room's encryption: only members read it)
		msg.cj = code_join
		msg.dl = 1 if bool(group.get("duel", false)) else 0    # the leader's DUEL (1.12; older builds read DUEL from the size)
	else:
		msg.rr = RoomRules.text(room_rules)       # the room's rules for its players (older builds ignore it)
		msg.ra = 1                                # this host opens the room again after its match (room_resume)
		msg.lk = room_looks()                     # each player's banner, picture and level (older builds ignore it)
		msg.pb = 1 if room_public else 0          # whether the room is listed (its page's PUBLIC / PRIVATE; older builds ignore it)
		msg.wv = Weapons.NUMBERS_V                # the host's gun numbers (older builds ignore it): _on_groster
	return msg


## This phone's look on a room's seat: [picture, banner, level] (Game.avatar_ids, Game.BANNERS,
## 1..CARD_LEVEL_MAX): names of the game's own pictures and banners and a number, nothing else.
static func my_look() -> Array:
	return [String(Game.profile.get("avatar", "")), String(Game.profile.get("banner", "")),
		clampi(1 + int(Game.profile.get("xp", 0)) / Game.XP_PER_LEVEL, 1, CARD_LEVEL_MAX)]


## A look off the wire (a "gjoin"'s, a roster's): [picture, banner, level] with the level in range. A
## picture or banner this game does not know (a newer game's, or anything else) becomes the default
## one and the rest of the look is kept, so only the game's own names are ever kept or passed on.
## [] when it is not such a look at all.
static func look_from(v: Variant) -> Array:
	if not v is Array or (v as Array).size() != 3:
		return []
	var a := v as Array
	if typeof(a[0]) != TYPE_STRING or typeof(a[1]) != TYPE_STRING or not (a[2] is int or a[2] is float) \
			or float(a[2]) != float(int(a[2])) or int(a[2]) < 1 or int(a[2]) > CARD_LEVEL_MAX:
		return []
	var pic := String(a[0])
	var banner := String(a[1])
	return [pic if pic in Game.avatar_ids() else String(Game.DEFAULT_PROFILE.avatar),
		banner if banner in Game.BANNERS else String(Game.DEFAULT_PROFILE.banner), int(a[2])]


## The room's looks for its roster: {id: [picture, banner, level]}, this host's own and each
## player's that said it ("gjoin"; an older player's is left out: its seat shows the defaults).
func room_looks() -> Dictionary:
	var out := {}
	for m: Dictionary in group.get("members", []):
		if String(m.id) == my_id:
			out[my_id] = my_look()
		elif not (m.get("lk", []) as Array).is_empty():
			out[String(m.id)] = m.lk
	return out


## Leaves the group here (tell: "gleave", the leader's "gend") and forgets its keys.
func _group_close(tell: bool) -> void:
	if code_state == "in" and bool(_grp.get("joining", false)):
		code_state = "failed"            # a join by code the leader never let in (it started a match, filled up...)
	if not _grp.is_empty():
		if tell:
			_group_send({"k": "gend"} if String(group.get("leader", "")) == my_id else {"k": "gleave"})
		if _connected:
			_unsubscribe(ROOT + "/g/" + String(_grp.gid))
	_mm_stop()
	_grp = {}
	group = {}
	joined_rules = {}
	_host_reopens = false
	search_found = 0
	search_needed = 0


## The leader drops a member (EXIT GROUP, REMOVE, silent too long): the others hear the new roster.
func _group_drop(id: String) -> void:
	var members: Array = group.members
	for i in members.size():
		if String(members[i].id) == id:
			members.remove_at(i)
			break
	NetGroup.arrange(members, int(group.size), bool(_grp.manual), in_room())
	if search_needed > 0:
		search_found = members.size()
	if String(room_guest.get("id", "")) == id:
		room_guest = {}
		room_changed.emit()
	_group_roster()
	group_changed.emit()


func _on_group(payload: PackedByteArray) -> void:
	var d := _unseal(payload, _grp.aes, _grp.mac)
	if d.is_empty():
		return
	var f := String(d.f)
	var k := String(d.get("k", ""))
	if f == my_id or Game.is_blocked(f):
		return
	var leader := String(group.leader)
	if not _group_has(f) and not (leader == my_id and k == "gjoin" and (_grp.invited as Dictionary).has(f)):
		return                       # only members, and a "gjoin" from an id the leader invited
	var n := int(d.n)
	var host_pk := String(_grp.get("host_pk", ""))
	var proven := false
	if host_pk != "" and f == leader and leader != my_id and k in ROOM_SIGNED:
		# The room's host proved its key when it let this phone in (_on_room_answer): its roster,
		# KICK, CLOSE and START count only with its signature and a counter of their own, so no
		# other player in the room can say them, send an old one again, or use up the host's counter.
		d = _room_ctl(d, k, host_pk)
		if d.is_empty():
			return
		proven = true
	else:
		if n <= int((_grp.their as Dictionary).get(f, -1)):
			return                       # replayed
		# A group's leader that signs (its invite or its code answer said so, with its key):
		# whatever comes under its id counts only with its signature, checked before the counter
		# moves (a made-up packet with a huge counter would otherwise silence the real leader).
		var lpk := String(_grp.get("lpk", ""))
		var pk_f := String((_grp.get("signers", {}) as Dictionary).get(f, "")) if leader == my_id and in_room() else ""
		if lpk != "" and f == leader:
			if typeof(d.get("sg")) != TYPE_STRING or not _bucket("gL", 20.0, 20.0) \
					or not verify_signed(lpk, group_msg_text(String(_grp.gid), f, n, d), String(d.sg)):
				return
			proven = true
		elif f != leader and (pk_f != "" or _member_key(f) != ""):
			# A member that signs: the same, with its own key (no member speaks as another member).
			# (At a room's host, a player of this version, _on_room_ask, says all it says with this
			# "sg" under the key it asked in with: nothing unsigned counts, and a message in its name
			# neither speaks for it nor silences it with a huge counter.)
			var mpk := pk_f if pk_f != "" else _member_key(f)
			if typeof(d.get("sg")) != TYPE_STRING or not _bucket("gM", 40.0, 40.0) \
					or not verify_signed(mpk, group_msg_text(String(_grp.gid), f, n, d), String(d.sg)):
				return
			if not _grp.has("msk"):
				_grp.msk = {}
			_grp.msk[f] = mpk
			proven = true
		elif f == leader and host_pk != "" and k == "gvk":
			# A room's host signs its voice keys as members do (its other messages as before).
			if typeof(d.get("sg")) != TYPE_STRING or not _bucket("gM", 40.0, 40.0) \
					or not verify_signed(host_pk, group_msg_text(String(_grp.gid), f, n, d), String(d.sg)):
				return
			proven = true
		if not _bucket("g" + f, GROUP_RATE, 12.0):
			return
		_grp.their[f] = n
	var now := Time.get_ticks_msec()
	_grp.seen[f] = now
	if d.has("bt"):
		if not _grp.has("slow"):
			_grp.slow = {}
		_grp.slow[f] = true              # (a phone of this version: group_beat_s, _group_timeout_ms)
	if f == leader and (proven or host_pk == ""):
		_grp.leader_ms = now
	match k:
		"gjoin":
			if leader == my_id:
				_on_gjoin(f, d)
		"groster":
			if f == leader and leader != my_id:
				_on_groster(d)
		"gleave":
			if leader == my_id:
				_group_drop(f)
		"gkick":
			if f == leader and String(d.get("id", "")) == my_id:
				if in_room():
					_room_gone("THE HOST REMOVED YOU FROM ROOM %s")
				else:
					_group_close(false)
					group_changed.emit()
		"gend":
			if f == leader:
				if in_room():
					_room_gone("THE HOST CLOSED ROOM %s")
				else:
					_group_close(false)
					group_changed.emit()
		"gstart":
			if f == leader and leader != my_id:
				_on_gstart(d)
		"gslot":
			if leader == my_id and in_room():
				_on_gslot(f, d)
		"gchat":
			_on_gchat(f, d)
		"gvk":
			if proven:
				_on_gvk(f, d)


## A signed message of this room's host (ROOM_SIGNED), opened: what its "ct" says, or {} when the
## signature is not the host's, its number "sn" is older than the last one's, or "ct" is another
## kind of message than the plain one. The last message once more (same number, same text: the
## roster's beat) counts without a second check of its signature.
func _room_ctl(d: Dictionary, k: String, host_pk: String) -> Dictionary:
	var sn: Variant = d.get("sn")
	if typeof(d.get("ct")) != TYPE_STRING or typeof(d.get("hs")) != TYPE_STRING or (typeof(sn) != TYPE_FLOAT and typeof(sn) != TYPE_INT):
		return {}
	var ct := String(d.ct)
	var last := int(_grp.get("ctl_n", -1))
	if int(sn) < last or (int(sn) == last and ct != String(_grp.get("ctl_ct", ""))):
		return {}
	if int(sn) > last and (not _bucket("gs" + String(_grp.gid), 4.0, 12.0)
			or not verify_signed(host_pk, room_ctl_text(String(_grp.gid), int(sn), ct), String(d.hs))):
		return {}
	var inner: Variant = JSON.parse_string(ct)
	if not inner is Dictionary or String((inner as Dictionary).get("k", "")) != k:
		return {}
	_grp.ctl_n = int(sn)
	_grp.ctl_ct = ct
	return inner as Dictionary


## The room's host: a player taps an empty place ("gslot" {"t": team, "s": the roster slot}); a
## place someone holds, or one that is not that team's, changes nothing.
func _on_gslot(f: String, d: Dictionary) -> void:
	var t: Variant = d.get("t")
	var s: Variant = d.get("s")
	if not NetGroup._whole(t) or not NetGroup._whole(s) or absf(float(t)) > 8.0 or absf(float(s)) > 64.0:
		return
	if NetGroup.take_empty(group.members, f, int(t), int(s), int(group.size)):
		_group_roster()
		group_changed.emit()


## The leader: an invited player joins (a new member gets its default side or the first free slot);
## a member that says it again gets the roster again.
func _on_gjoin(f: String, d: Dictionary) -> void:
	var members: Array = group.members
	var room := in_room()
	if not _group_has(f):
		if members.size() >= NetGroup.cap(int(group.size), room) or in_session or session_multi:
			return
		(_grp.invited as Dictionary).erase(f)
		var who := Game.clean_name(String(d.get("name", ""))) if typeof(d.get("name")) == TYPE_STRING else ""
		var b := String(CharacterModel.bundle_info(String(d.get("bundle", "default")) if typeof(d.get("bundle")) == TYPE_STRING else "default").id)
		members.append({"id": f, "name": who if who != "" else "PLAYER", "bundle": b, "team": NetGroup.room_side(members) if room else -1, "slot": -1})
		NetGroup.arrange(members, int(group.size), bool(_grp.manual), room)
		if search_needed > 0:
			search_found = members.size()
		group_changed.emit()
	var lk := look_from(d.get("lk"))
	if room and not lk.is_empty():
		for m: Dictionary in members:
			if String(m.id) == f and m.get("lk", []) != lk:
				m.lk = lk                    # (the player's banner, picture and level on its seat)
				group_changed.emit()
	_group_roster()


## A member: the leader's roster (checked by NetGroup.members_from) replaces what this phone had.
## Without this phone in it the leader dropped it (unless it is still joining).
func _on_groster(d: Dictionary) -> void:
	var size := int(d.get("size", 2)) if (d.get("size") is float or d.get("size") is int) else 2
	if size not in [1, 2, 4]:
		return
	if in_room() and not same_numbers(d):
		# (a second line behind the answer's "wv" that let this phone in: a room's host whose roster
		# says other gun numbers, or none, is another version's; its match would never start here)
		_room_gone("ROOM %s: ITS HOST PLAYS ANOTHER VERSION")
		return
	var list := NetGroup.members_from(d.get("members"), String(group.leader), size, in_room())
	if list.is_empty():
		return
	var mine := false
	for m: Dictionary in list:
		mine = mine or String(m.id) == my_id
	if not mine:
		if bool(_grp.joining):
			pass
		elif in_room():
			_room_gone("YOU ARE NO LONGER IN ROOM %s")
		else:
			_group_close(false)
			group_changed.emit()
		return
	var g_status := String(d.get("status", "idle")) if typeof(d.get("status")) == TYPE_STRING else "idle"
	if g_status not in ["idle", "searching", "starting", "in_match"]:
		g_status = "idle"
	var mode := String(d.get("mode", "lonewolf")).left(16) if typeof(d.get("mode")) == TYPE_STRING else "lonewolf"
	var before := JSON.stringify([group.members, group.status, group.mode, group.size, search_found, search_needed, group.get("code", ""), group.get("code_join", false), group.get("duel")])
	if bool(_grp.joining) and code_state == "in":
		code_state = ""                  # the join by code is done: in the group
	_grp.joining = false
	var gc: Variant = d.get("code")
	if typeof(gc) == TYPE_STRING and is_group_code(String(gc)):
		group.code = String(gc)
	group.code_join = typeof(d.get("cj")) == TYPE_BOOL and bool(d.cj)
	var rules_before := JSON.stringify(joined_rules)
	if in_room() and typeof(d.get("rr")) == TYPE_STRING:
		var rr := RoomRules.parse(d.rr)
		if not rr.is_empty():
			joined_rules = rr
	if JSON.stringify(joined_rules) != rules_before:
		room_changed.emit()
	_host_reopens = in_room() and (d.get("ra") is float or d.get("ra") is int)
	if in_room() and (d.get("pb") is float or d.get("pb") is int):
		joined_public = 1 if int(d.pb) == 1 else 0
	if in_room() and d.get("lk") is Dictionary:
		var looks: Dictionary = d.lk
		for m: Dictionary in list:
			var lk := look_from(looks.get(String(m.id)))
			if not lk.is_empty():
				m.lk = lk
	group.members = list
	group.status = g_status
	group.mode = mode
	group.size = size
	var dl: Variant = d.get("dl")
	if (dl is float or dl is int) and not in_room():
		group.duel = int(dl) == 1 and mode == "lonewolf" and size == 1
	else:
		group.erase("duel")              # (a leader up to 1.11.0 says nothing: its members read DUEL from the size, Lobby.member_duel)
	search_needed = 2 * size if g_status == "searching" and size in [2, 4] else 0
	var found: Variant = d.get("found")
	search_found = clampi(int(found) if (found is float or found is int) else list.size(), list.size(), search_needed) if search_needed > 0 else 0
	if JSON.stringify([group.members, group.status, group.mode, group.size, search_found, search_needed, group.get("code", ""), group.get("code_join", false), group.get("duel")]) != before:
		group_changed.emit()


## Every frame while in a group: "gjoin" until in, the beats, the silent dropped, invites expired.
## A join the leader has not let in within JOIN_TIMEOUT_MS of its start (_grp.join_ms) fails,
## however often the leader's rosters (without this phone) still arrive.
func _tick_group(delta: float, now: int) -> void:
	var leader := String(group.leader)
	if bool(_grp.joining):
		_grp.join_t = float(_grp.join_t) - delta
		if float(_grp.join_t) <= 0.0:
			_grp.join_t = GROUP_JOIN_S
			var gj := {"k": "gjoin", "name": String(Game.profile.name), "bundle": String(Game.profile.bundle)}
			if in_room():
				gj.lk = my_look()              # (the room's seats show it; builds before 1.12 ignore it)
			_group_send(gj)
		if now - int(_grp.join_ms) > JOIN_TIMEOUT_MS:
			if in_room():
				_room_gone("ROOM %s DID NOT LET YOU IN")
			else:
				_group_close(false)          # the leader never let this phone in
				group_changed.emit()
		return
	_grp.beat_t = float(_grp.beat_t) - delta
	if float(_grp.beat_t) <= 0.0:
		_grp.beat_t = group_beat_s()
		if leader == my_id:
			_group_roster()
		else:
			_group_send({"k": "gbeat"})
	_gvk_tick(now)
	if leader != my_id:
		if now - int(_grp.leader_ms) > _group_timeout_ms(leader):
			if in_room():
				_room_gone("THE HOST OF ROOM %s LEFT")
			else:
				_group_close(false)          # the leader is gone: so is the group
				group_changed.emit()
		return
	var gone := []
	for m: Dictionary in group.members:
		if String(m.id) != my_id and now - int((_grp.seen as Dictionary).get(String(m.id), now)) > _group_timeout_ms(String(m.id)):
			gone.append(String(m.id))
	for id: String in gone:
		_group_drop(id)
	var pending: Dictionary = _grp.invited
	for id: String in pending.keys():
		if now - int(pending[id]) > INVITE_TIMEOUT_MS:
			pending.erase(id)
			group_changed.emit()
	if (group.members as Array).size() <= 1 and pending.is_empty() and search_needed == 0 and not in_room():
		_group_close(false)              # nobody joined and no invite waits: no group (a room stays open)
		group_changed.emit()


## The beat this phone keeps in its group: GROUP_SLOW_BEAT_S when every phone that watches it said
## "bt" (this version's: the leader for a member, every other member for the leader), else
## GROUP_BEAT_S.
func group_beat_s() -> float:
	if _grp.is_empty() or not _grp.has("slow"):
		return GROUP_BEAT_S
	var slow: Dictionary = _grp.slow
	var leader := String(group.get("leader", ""))
	if leader != my_id:
		return GROUP_SLOW_BEAT_S if slow.has(leader) else GROUP_BEAT_S
	for m: Dictionary in group.get("members", []):
		if String(m.id) != my_id and not slow.has(String(m.id)):
			return GROUP_BEAT_S
	return GROUP_SLOW_BEAT_S


## How long the phone `id` may be silent in this group before it has left: GROUP_SLOW_TIMEOUT_MS for
## one that said "bt" (it beats slowly), else GROUP_TIMEOUT_MS.
func _group_timeout_ms(id: String) -> int:
	return GROUP_SLOW_TIMEOUT_MS if _grp.has("slow") and (_grp.slow as Dictionary).has(id) else GROUP_TIMEOUT_MS


## The leader starts the group's own match: a fresh match room and keys (inside the group room's
## encryption only) and the roster from the sides; everyone joins it, the leader hosts.
func _group_launch(size: int) -> void:
	_group_launch_with(size, NetGroup.match_roster(group.members), _crypto.generate_random_bytes(16).hex_encode(),
		_crypto.generate_random_bytes(32), _crypto.generate_random_bytes(32), my_id)


## This unit goes into a match (its own, or one matchmaking made, hosted by `host_id`): the members
## hear "gstart" in the group room, then this phone enters the match room.
func _group_launch_with(size: int, roster: Array, room: String, aes: PackedByteArray, mac: PackedByteArray, host_id: String) -> void:
	_mm_stop()
	search_needed = 0
	search_found = 0
	if not group.is_empty():
		group.status = "in_match"
		_group_send({"k": "gstart", "room": room, "aes": Marshalls.raw_to_base64(aes), "mac": Marshalls.raw_to_base64(mac), "size": size,
			"roster": NetGroup.pack_roster(roster), "host": host_id})
		_group_roster()
	_multi_enter(room, aes, mac, size, roster, host_id)
	group_changed.emit()


## A member: the leader's START. Its roster must hold this phone, the leader, and members only.
func _on_gstart(d: Dictionary) -> void:
	if in_session or session_multi or typeof(d.get("room")) != TYPE_STRING or typeof(d.get("aes")) != TYPE_STRING \
			or typeof(d.get("mac")) != TYPE_STRING or not (d.get("size") is float or d.get("size") is int):
		return
	var room := String(d.room)
	var aes := Marshalls.base64_to_raw(String(d.aes))
	var mac := Marshalls.base64_to_raw(String(d.mac))
	var size := int(d.size)
	var roster := NetGroup.roster_from(d.get("roster"), size)
	if not is_id_text(room) or aes.size() != 32 or mac.size() != 32 or roster.is_empty():      # (room: the topic r/<room>)
		return
	# Only the leader sends it (inside the group's encryption): the group's own match, or one that
	# matchmaking made, hosted by "host" (the leader, or another unit's leader); it holds the whole group.
	var host := String(d.get("host", group.leader)) if typeof(d.get("host", group.leader)) == TYPE_STRING else ""
	var ids := {}
	for e: Dictionary in roster:
		ids[String(e.id)] = true
	if not ids.has(my_id) or not ids.has(String(group.leader)) or not ids.has(host):
		return
	for m: Dictionary in group.members:
		if not ids.has(String(m.id)):
			return
	seek_stop()
	_mm_stop()
	search_needed = 0
	search_found = 0
	group.status = "in_match"
	if in_room() and not _join.is_empty():
		_join.started = true             # (the room's START: room_keep knows its close from a plain CLOSE ROOM)
	_multi_enter(room, aes, mac, size, roster, host)
	group_changed.emit()


# ---------------------------------------------------------------- the all-human match (session_multi)
# The match room ROOT/r/<room> with the 1 vs 1's packets, every member a sender with its own counter
# (replays dropped per sender), only roster members heard. Each member says "join" every second; the
# host, once it heard all of them (or JOIN_TIMEOUT_MS passed: those missing are LEFT), starts the
# session and answers "joined", which starts it on each member. Events and states come with their
# sender (event_from, state_from), at most MULTI_RATE a second from one member; "bye" from a member
# is member_left, from the host (or the host silent) the session's end ("left"). The host hears
# every member, so it ends the session when all of them left. With DIRECT CONNECTION on, the states
# (and voice) also take one direct UDP path per other member (_pairs, see "An all-human match's pairs").

func _multi_enter(room: String, aes: PackedByteArray, mac: PackedByteArray, size: int, roster: Array, host_id: String) -> void:
	if in_session:
		end_session("left")
	clear_resume()
	if seeking:
		seek_stop()
	if _room != "":
		_leave_room()
	session_multi = true
	numbers_clash = ""
	session_roster = roster.duplicate(true)
	session_host_id = host_id
	is_host = host_id == my_id
	session_rules = room_rules_now().duplicate()      # a custom room's DUO / SQUAD plays by its rules
	session_team = {"size": size, "coop": false}
	var ids := {}
	for e: Dictionary in roster:
		ids[String(e.id)] = int(e.slot)
	var now := Time.get_ticks_msec()
	_multi = {"ids": ids, "seq": {}, "heard": {}, "live": {}, "ka": {}, "joined": {}, "left": {}, "state_t": {}, "t0": now}
	opponent = {}
	_room = room
	_aes = aes
	_mac = mac
	_seq = 0
	_their_seq = -1
	_join_t = 0.0
	_last_heard = now
	_subscribe(ROOT + "/r/" + _room)


func _multi_start() -> void:
	if in_session or not session_multi:
		return
	var now := Time.get_ticks_msec()
	in_session = true
	_reset_away()
	_accept_ms = 0
	_session_ms = now
	_keep_t = 0.0
	peer_rtt = -1
	_peer_ping_t = 0.0
	_peer_pings.clear()
	_last_state = []
	_chat_in = [2.0, now]
	_chat_out_ms = 0
	queue.clear()
	_direct_end()
	_state_in_t = -1
	relay_states_out = 0
	relay_states_in = 0
	_last_heard = now
	for id: String in _multi.ids:
		if id != my_id:
			_multi.heard[id] = now
			_multi.live[id] = now
	if is_host:
		for id: String in _multi.ids:
			if id != my_id and not (_multi.joined as Dictionary).has(id):
				_multi.left[id] = true       # never came: LEFT from the start (the arena hears it)
		_room_send({"k": "joined", "wv": Weapons.NUMBERS_V})
	_resume_off = false
	resumed = false
	resume_note = {}
	_in_match_unix = Time.get_unix_time_from_system()
	_save_resume()                   # (a closed app can come back into it: the session file)
	_decline_waiting()
	_pairs_begin()
	if voice_mates() > 0:
		_vk_sync()                   # (the teammates get this phone's GROUP key now: TEAM lines open at once)
	session_started.emit(is_host)
	if is_host:
		for id: String in (_multi.left as Dictionary).keys():
			member_left.emit(id)


## The match never got going (the host never answered, or nobody joined the host). When a phone
## with other gun numbers was the reason (numbers_clash: the host's, or the only members'), the
## lobby says so as for a 1 vs 1 (invite_failed: ANOTHER VERSION).
func _multi_abort() -> void:
	_multi_reset()
	_leave_room()
	if not group.is_empty():
		group.status = "idle"
		_group_roster()
	group_changed.emit()
	if numbers_clash != "":
		invite_failed.emit(numbers_clash)


## The host's all-human match before it starts: every member that is not LEFT (other gun numbers,
## or gone) said "join", and at least one did: it starts at once, not JOIN_TIMEOUT_MS later.
func _multi_all_in() -> bool:
	var joined: Dictionary = _multi.joined
	for id: String in _multi.ids:
		if id != my_id and not joined.has(id) and not (_multi.left as Dictionary).has(id):
			return false
	return not joined.is_empty()


func _multi_reset() -> void:
	_pairs_end()
	session_multi = false
	session_roster = []
	session_host_id = ""
	_multi = {}
	if not group.is_empty() and String(group.status) in ["starting", "in_match"]:
		group.status = "idle"
		_group_roster()
		group_changed.emit()


# ---------------------------------------------------------------- an all-human match: who sent it
# Every member of an all-human match holds the same room keys and a packet names its own sender
# ("f"): without more, any member could speak in another's name (the host's "bye" that ends the
# match for all, its "joined", what only the host decides) or silence a member with one packet
# carrying a huge counter (its real packets then look replayed). So each member of this build
# gives every other member a key of their own pair (32 random bytes, RSA-wrapped to that member's
# key) in a signed "mk" (its key "pk", the wraps "w" by id, the packet's own counter "mn", "sg"
# over mk_text), and puts on every packet one MK_TAG-byte tag per member ("a": HMAC-SHA256 under
# that pair's key over the room, the sender, the counter and what the packet says; in the order
# of the sorted roster ids, zeros for a member it has no key for). A member that holds a sender's
# pair key takes nothing under its id without the right tag, checked before the counter moves,
# and the first signed "mk" puts that sender's counter back to the true one (what a made-up packet
# with a huge counter did is undone). A member that comes back with new keys (an app restart)
# sends a newer signed "mk": the others take its keys and send theirs again. A member of a build up
# to 1.11.0 sends no "mk": its packets count as before (unproven), and it ignores "mk" and "a".
# The direct UDP pairs (keys from the room's, see "An all-human match's pairs") carry a tag under
# the same pair keys ("pt", NetDirect.pair_tag; _pair_tags): no member speaks in another's name there either.
const MK_EVERY_MS := 2000        # this phone's "mk" again this often in the first MK_FOR_MS
const MK_FOR_MS := 30000
const MK_TAG := 8                # bytes of a member's tag
const MK_MAX_W := 8              # wraps in one "mk" (a SQUAD match's other members: 7)
## A "bye" under a member's id without its tag waits this long for the member's own "mk" (S-07):
## another member speaking in its name before its keys came is then shown up (_bye_unproven).
const BYE_WAIT_MS := 3000
## The same window for the rest of what a member says in another's name (S-07): its events and chat
## lines, held from a member known to sign until its pair key for this phone came (_multi_hold).
const HOLD_KINDS := ["ev", "chat", "tc", "qc", "tq", "stk", "tm"]
const HOLD_MAX := 24             # packets held for one member at most (more are dropped)


## This match's pair keys: "pk" the members' proven keys, "kin" the keys of their tags to this
## phone ("win": as they came wrapped), "kout" this phone's keys for them, "kw" those keys wrapped,
## "order" the sorted roster ids.
func _mk() -> Dictionary:
	if not _multi.has("mk"):
		var order: Array = (_multi.get("ids", {}) as Dictionary).keys()
		order.sort()
		_multi.mk = {"pk": {}, "kin": {}, "win": {}, "kout": {}, "kw": {}, "order": order, "t": -100000,
			"t0": Time.get_ticks_msec(), "dirty": true}
	return _multi.mk


## What a member's "mk" signs: the match room, the member, the packet's counter and the wraps.
static func mk_text(room: String, from: String, n: int, w: Dictionary) -> String:
	return "mk|%s|%s|%d|%s" % [room, from, n, JSON.stringify(w)]


## What a member's tags cover: the match room, the sender, the counter and the packet without "a",
## "f" and "n", as its JSON reads once parsed (`parsed`: it was; the same text on both phones).
static func mk_body(room: String, from: String, n: int, d: Dictionary, parsed: bool) -> String:
	var body := d.duplicate()
	for k in ["a", "f", "n"]:
		body.erase(k)
	var text := JSON.stringify(body) if parsed else JSON.stringify(JSON.parse_string(JSON.stringify(body)))
	return "%s|%s|%d|%s" % [room, from, n, text]


## Every frame in an all-human match: this phone's "mk" when something changed (a member's key
## learned, a member back with new keys: at most two a second) and every MK_EVERY_MS in its first
## MK_FOR_MS (a packet sent before a member listened is lost).
func _mk_tick(now: int) -> void:
	if _key == null or _multi.is_empty() or my_id == "":
		return
	var mk := _mk()
	if now - int(mk.t) < (500 if bool(mk.dirty) else MK_EVERY_MS) or (not bool(mk.dirty) and now - int(mk.t0) > MK_FOR_MS):
		return
	mk.t = now
	mk.dirty = false
	_mk_send()


## This phone's "mk": its key, and a pair key wrapped for every member whose key it knows (made once
## per member and match), signed with the counter this packet takes.
func _mk_send() -> void:
	var mk := _mk()
	for id: String in mk.order:
		if id == my_id or (mk.kw as Dictionary).has(id):
			continue
		var pem := _mk_member_pk(id)
		var pub := CryptoKey.new()
		if pem == "" or pub.load_from_string(pem, true) != OK:
			continue
		var k := _crypto.generate_random_bytes(32)
		mk.kout[id] = k
		mk.kw[id] = Marshalls.raw_to_base64(_crypto.encrypt(pub, k))
	var n := _seq + 1                    # (the counter _room_packet gives it)
	var w: Dictionary = (mk.kw as Dictionary).duplicate()
	_room_send({"k": "mk", "pk": _pk_pem, "w": w, "mn": n, "sg": _sign(mk_text(_room, my_id, n, w))})


## A member's public key as this phone knows it: from its own "mk", its voice key, the lobby or its
## card; "" when none is proven to be the member's (its id is the hash of the key's text).
func _mk_member_pk(id: String) -> String:
	for pem: Variant in [(_mk().pk as Dictionary).get(id, ""), _vpks.get(id, ""),
			(peers.get(id, {}) as Dictionary).get("pk", ""), (directory.get(id, {}) as Dictionary).get("pk", "")]:
		if typeof(pem) == TYPE_STRING and String(pem) != "" and String(pem).sha256_text().left(32) == id and key_text_ok(String(pem)):
			return String(pem)
	return ""


## A member's "mk": cheap tests, a budget of signature checks (per member and for all), then the
## signature over its counter. Its wrap for this phone (decrypted only after the signature) is the
## key its tags here are checked with from now on; no wrap for this phone (it has none: it came
## back, or did not know this phone's key) means its packets count unproven until it has.
func _mk_on(d: Dictionary, f: String, n: int) -> void:
	var w: Variant = d.get("w")
	var pk: Variant = d.get("pk")
	var mn: Variant = d.get("mn")
	if typeof(pk) != TYPE_STRING or typeof(d.get("sg")) != TYPE_STRING or not w is Dictionary or (w as Dictionary).size() > MK_MAX_W \
			or (typeof(mn) != TYPE_FLOAT and typeof(mn) != TYPE_INT) or int(mn) != n:
		return
	for v: Variant in (w as Dictionary).values():
		if typeof(v) != TYPE_STRING or String(v).length() > 400:
			return
	var mk := _mk()
	var kin: Dictionary = mk.kin
	var mine: Variant = (w as Dictionary).get(my_id)
	if kin.has(f) and (n <= int((_multi.seq as Dictionary).get(f, -1)) or (typeof(mine) == TYPE_STRING
			and String(mine) == String((mk.win as Dictionary).get(f, "")) and String(pk) == String((mk.pk as Dictionary).get(f, "")))):
		return                           # (an older "mk" of a proven member, or its same keys again: no check, no decrypt)
	if String(pk).sha256_text().left(32) != f or not key_text_ok(String(pk)) \
			or not _bucket("mk" + f, 2.0, 6.0) or not _bucket("mkA", 16.0, 32.0) \
			or not verify_signed(String(pk), mk_text(_room, f, n, w as Dictionary), String(d.sg)):
		return
	mk.pk[f] = String(pk)
	var had: PackedByteArray = kin.get(f, PackedByteArray())
	var k := _crypto.decrypt(_key, Marshalls.base64_to_raw(String(mine))) if typeof(mine) == TYPE_STRING else PackedByteArray()
	if k.size() == 32:
		kin[f] = k
		mk.win[f] = String(mine)
	else:
		kin.erase(f)
		(mk.win as Dictionary).erase(f)
	if had != PackedByteArray(kin.get(f, PackedByteArray())) or not (mk.kout as Dictionary).has(f):
		mk.dirty = true                  # (it gets this phone's key or pair key: new, or back with new ones)
	_multi.seq[f] = n                    # (the true counter, whatever a made-up packet said before)
	_multi.heard[f] = Time.get_ticks_msec()
	if kin.has(f):
		_multi_release(f)                # (what f said meanwhile: each one with f's tag counts)


## This phone's tags on a packet it sends in an all-human match (none while it gave no pair key).
func _mk_tag(d: Dictionary, n: int) -> void:
	d.erase("a")
	var mk := _mk()
	var kout: Dictionary = mk.kout
	if kout.is_empty():
		return
	var text := mk_body(_room, my_id, n, d, false).to_utf8_buffer()
	var tags := PackedByteArray()
	for id: String in mk.order:
		if kout.has(id):
			tags.append_array(_crypto.hmac_digest(HashingContext.HASH_SHA256, kout[id], text).slice(0, MK_TAG))
		else:
			tags.resize(tags.size() + MK_TAG)
	d["a"] = Marshalls.raw_to_base64(tags)


## True when a packet under `f`'s id carries the tag `f`'s pair key makes for this phone.
func _mk_tag_ok(d: Dictionary, f: String, n: int, key: PackedByteArray) -> bool:
	var order: Array = _mk().order
	var at := order.find(my_id)
	var a: Variant = d.get("a")
	if at < 0 or typeof(a) != TYPE_STRING or String(a).length() > (MK_TAG * order.size() + 2) / 3 * 4 + 4:
		return false
	var tags := Marshalls.base64_to_raw(String(a))
	if tags.size() != MK_TAG * order.size():
		return false
	var want := _crypto.hmac_digest(HashingContext.HASH_SHA256, key, mk_body(_room, f, n, d, true).to_utf8_buffer())
	return _crypto.constant_time_compare(want.slice(0, MK_TAG), tags.slice(at * MK_TAG, (at + 1) * MK_TAG))


func _on_multi(d: Dictionary) -> void:
	var f := String(d.f)
	if f == my_id or not (_multi.ids as Dictionary).has(f) or (_multi.left as Dictionary).has(f) or Game.is_blocked(f):
		return
	var n := int(d.n)
	if String(d.get("k", "")) == "mk":
		_mk_on(d, f, n)              # (before the counter: its signature sets the sender's counter)
		return
	var kin: Dictionary = _mk().kin
	if kin.has(f) and not _mk_tag_ok(d, f, n, kin[f]):
		return                       # not from f: another member of the match speaking in its name
	if not kin.has(f) and _multi_hold(d, f, n):
		return                       # (S-07: it waits for f's pair key, before the counter moves: _multi_release)
	if n <= int((_multi.seq as Dictionary).get(f, -1)):
		return                       # replayed
	if not _bucket("m" + f, MULTI_RATE, MULTI_RATE):
		return
	_multi.seq[f] = n
	_multi_take(d, f)


## What an all-human match's packet says, once it passed the tests of _on_multi (or, held, those of
## _multi_release).
func _multi_take(d: Dictionary, f: String) -> void:
	var now := Time.get_ticks_msec()
	_multi.heard[f] = now
	if is_host or f == session_host_id:
		_last_heard = now            # (a member waits on the host; the host on anyone)
		_present(now)
	var kind := _talk_kind(d, String(d.get("k", "")))
	if not kind in LOAD_KINDS:
		_multi.live[f] = now         # (an AWAY member's "ka" while its resumed arena loads keeps it AWAY)
		if in_session:
			_set_away(f, false)
	match kind:
		"join":
			if not same_numbers(d):
				_numbers_member(f)           # (another build's gun numbers: never in this match)
				return
			if is_host:
				_multi.joined[f] = true
				if in_session:
					_room_send({"k": "joined", "wv": Weapons.NUMBERS_V})
				elif _multi_all_in():
					_multi_start()
		"joined":
			if not is_host and f == session_host_id:
				if not same_numbers(d):
					_numbers_member(f)
					return
				_multi_start()
		"ka":
			_multi.ka[f] = now
			if is_host or f == session_host_id:
				_peer_ka_ms = now
		"pi":
			# (the host answers every member, a member only the host; "to" names whose ping it
			# answers, so a member does not take the host's answer to another member's ping)
			# A budget of answers per sender (one a second, two at once): one member's pings, however
			# many, never use up the answers the others wait for.
			var i: Variant = d.get("i")
			if (is_host or f == session_host_id) and in_session and (i is float or i is int) and _arena_listens() \
					and _bucket("pi" + f, 1.0, 2.0):
				_room_send({"k": "po", "i": int(i), "to": f})
		"po":
			var i: Variant = d.get("i")
			var to: Variant = d.get("to", my_id)
			if (is_host or f == session_host_id) and typeof(to) == TYPE_STRING and String(to) == my_id and (i is float or i is int) and _peer_pings.has(int(i)):
				peer_rtt = NetPing.smooth(peer_rtt, now - int(_peer_pings[int(i)]))
				_peer_pings.erase(int(i))
		"qc", "tq", "stk", "tm":
			if in_session:
				_on_talk(d, f)
		"chat", "tc":
			# ALL, or a TEAM line ("tc": only a teammate's, opened with its GROUP key).
			var x: Variant = d.get("x") if kind == "chat" else team_line_open(d.get("s"), f)
			if in_session and typeof(x) == TYPE_STRING and bool(Game.settings.get("chat", true)) and _bucket("c" + f, 1.0 / NetChat.RATE_S, 2.0):
				var line := NetChat.clean(String(x).left(NetChat.MATCH_MAX * 4), NetChat.MATCH_MAX)
				if line != "":
					chat_received.emit(line)
					chat_from.emit(line, f, kind == "tc")
		"vp", "vk":
			if in_session:
				_vk_on(d, f)
		"vo", "vg":
			_on_multi_voice(d, f)
		"st":
			_on_multi_state(d, f)
		"dh", "dc":
			# A member's direct-path hello / candidates: only those addressed to this phone count.
			_pair_on(d, f)
		"ev":
			var ev: Variant = d.get("e", "")
			var data: Variant = d.get("d", [])
			if not in_session or typeof(ev) != TYPE_STRING or not data is Array or (data as Array).size() > 16:
				return
			for v: Variant in data:
				if typeof(v) not in [TYPE_FLOAT, TYPE_INT, TYPE_STRING, TYPE_BOOL]:
					return
			if String(ev) == "bye":
				if (_mk().kin as Dictionary).has(f):
					_multi_member_left(f)            # (its tag was checked above)
				else:
					_bye_unproven(f, Time.get_ticks_msec())
			elif not _arena_listens():
				if queue.size() < MAX_QUEUED:
					queue.append([String(ev), data, f])
			else:
				event_from.emit(String(ev), data, f)


## A member's voice frame (the room's or its pair's): "vo" to everyone (its frame "au", send_voice;
## "a" from a member that tags nothing), "vg" to the sender's team only (under its GROUP key,
## _vk_open); with the SPEAKER on, never from a blocked player, at most NetVoice.MAX_FRAMES_S a
## second from one member, each a frame NetVoice can play.
func _on_multi_voice(d: Dictionary, f: String) -> void:
	var kind := String(d.get("k", ""))
	var mate := voice_mate(f)
	var a: Variant = d.get("au", d.get("a")) if kind == "vo" else _vk_b64(d.get("s"), f, mate)
	if in_session and kind in ["vo", "vg"] and typeof(a) == TYPE_STRING and String(a).length() <= NetVoice.MAX_B64 and NetVoice.speaker_mode() != NetVoice.OFF \
			and (kind == "vo" or mate) and not Game.is_blocked(f) and _bucket("v" + f, NetVoice.MAX_FRAMES_S, NetVoice.MAX_FRAMES_S):
		var frame := Marshalls.base64_to_raw(String(a))
		if NetVoice.frame_ok(frame):
			voice_from.emit(frame, f, mate)


## A member's state: STATE_SIZE numbers and its clock "t" (older than its newest: dropped, so the
## copy the other path brings too counts once). `direct`: it came over that member's pair.
func _on_multi_state(d: Dictionary, f: String, via_pair := false) -> void:
	var s: Variant = d.get("s", [])
	if not in_session or not s is Array or (s as Array).size() != RemoteFighter.STATE_SIZE:
		return
	var out := PackedFloat32Array()
	for v: Variant in s:
		if typeof(v) != TYPE_FLOAT and typeof(v) != TYPE_INT:
			return
		out.append(float(v))
	var t: Variant = d.get("t")
	var sent := int(t) if (t is float or t is int) and is_finite(float(t)) else -1
	if sent >= 0:
		if sent <= int((_multi.state_t as Dictionary).get(f, -1)):
			return
		_multi.state_t[f] = sent
	last_state_sent_ms = sent
	var c: Array = state_counts.get(f, [0, 0])
	c[1 if via_pair else 0] = int(c[1 if via_pair else 0]) + 1
	state_counts[f] = c
	if via_pair:
		pair_states_in += 1
	else:
		relay_states_in += 1
	state_from.emit(out, f)


## A member said "bye" or fell silent: LEFT (member_left); the host gone, or everyone gone for the
## host, ends the session ("left").
func _multi_member_left(f: String) -> void:
	if not session_multi or (_multi.left as Dictionary).has(f):
		return
	_multi.left[f] = true
	_away_ids.erase(f)
	if f == session_host_id:
		end_session("left", true)    # (the host's doing: rejoining, this phone is not LEFT)
		return
	_save_resume()                   # (a restart keeps it LEFT: the file's "left")
	if in_session:
		member_left.emit(f)
	if is_host and (_multi.left as Dictionary).size() >= (_multi.ids as Dictionary).size() - 1:
		var started := in_session
		end_session("left")
		if not started and numbers_clash != "":
			invite_failed.emit(numbers_clash)    # (no member with this build's numbers: the lobby says why)
	elif is_host and not in_session and _multi_all_in():
		_multi_start()               # (the others said "join" already: no wait for one that will not come)


## S-07, a match's first second: a member's events and chat lines (HOLD_KINDS; "bye" waits its own
## way, _bye_unproven) count unproven until its pair key for this phone came, so another member
## could speak in its name meanwhile: the host's referee events, a line in anyone's name. From a
## member known to sign (its signed "mk" came, or its signed lobby announce or group messages:
## _member_key, the group leader's key) such a packet is held, at most HOLD_MAX per member, before
## its counter moves, until that key comes (_multi_release: only those with the member's tag count)
## or BYE_WAIT_MS passed since the first one (_check_members: then all count, as before). A member
## not known to sign (a build up to 1.11.0) is heard at once, as before. True when held.
func _multi_hold(d: Dictionary, f: String, n: int) -> bool:
	var k := String(d.get("k", ""))
	if not in_session or not k in HOLD_KINDS or (k == "ev" and String(d.get("e", "")) == "bye") \
			or (_multi.get("hold_done", {}) as Dictionary).has(f):
		return false
	if not (_mk().pk as Dictionary).has(f) and _member_key(f) == "" \
			and not (f == String(group.get("leader", "")) and String(_grp.get("lpk", "")) != ""):
		return false
	if not _multi.has("hold"):
		_multi.hold = {}
	var hold: Dictionary = _multi.hold
	if not hold.has(f):
		hold[f] = {"ms": Time.get_ticks_msec(), "p": []}
	var held: Array = hold[f].p
	for e: Array in held:
		if int(e[1]) == n:
			return true                  # (the same packet again)
	if held.size() < HOLD_MAX:
		held.append([d, n])
	return true


## What `f` said while held (_multi_hold), in its order: with f's pair key for this phone only what
## carries f's tag, without one (it never came) all of it, as an unproven member's. f is not held again.
func _multi_release(f: String) -> void:
	var hold: Dictionary = _multi.get("hold", {})
	if not _multi.has("hold_done"):
		_multi.hold_done = {}
	_multi.hold_done[f] = true
	if not hold.has(f):
		return
	var held: Array = hold[f].p
	hold.erase(f)
	held.sort_custom(func(x: Array, y: Array) -> bool: return int(x[1]) < int(y[1]))
	for e: Array in held:
		if _multi.is_empty() or (_multi.left as Dictionary).has(f):
			return
		var kin: Dictionary = _mk().kin
		var n := int(e[1])
		if kin.has(f) and not _mk_tag_ok(e[0], f, n, kin[f]):
			continue                     # not f's: another member spoke in its name
		_multi.seq[f] = maxi(int((_multi.seq as Dictionary).get(f, -1)), n)
		_multi_take(e[0], f)


## A "bye" under `f`'s id without f's tag (S-07): from a member of a build up to 1.11.0 (no "mk",
## no tags), or from another member speaking in f's name before f's "mk" reached this phone (the
## first second of a match: it could end the match for all in the host's name, or drop any
## member). It counts only once BYE_WAIT_MS passed without f showing that it signs (a signed "mk",
## even one with no key for this phone yet): a member that signs is heard leaving by its tag, or
## by its silence. (_check_members gives the answer.)
func _bye_unproven(f: String, now: int) -> void:
	if (_mk().pk as Dictionary).has(f):
		return                           # f signs: not f's own "bye"
	if not _multi.has("bye_wait"):
		_multi.bye_wait = {}
	if not (_multi.bye_wait as Dictionary).has(f):
		_multi.bye_wait[f] = now


## Every frame in an all-human match: a member silent AWAY_AFTER_MS is AWAY, silent as long as a
## 1 vs 1 opponent may be it has left. An AWAY member stays so while it only says it is loading
## (LOAD_KINDS: its "live" time is what counts then, as the 1 vs 1's _last_live). An unproven
## "bye" (_bye_unproven) counts once its wait is over and its sender never signed.
func _check_members(now: int) -> void:
	var waits: Dictionary = _multi.get("bye_wait", {})
	for id: String in waits.keys():
		if (_mk().pk as Dictionary).has(id):
			waits.erase(id)
		elif now - int(waits[id]) >= BYE_WAIT_MS:
			waits.erase(id)
			_multi_member_left(id)
			if not session_multi:
				return                   # (the host's: the session is over)
	var hold: Dictionary = _multi.get("hold", {})
	for id: String in hold.keys():
		if now - int(hold[id].ms) >= BYE_WAIT_MS:
			_multi_release(id)           # (its key for this phone never came: it counts as before)
			if not session_multi:
				return
	for id: String in (_multi.ids as Dictionary).keys():
		if id == my_id or (_multi.left as Dictionary).has(id):
			continue
		var heard := int((_multi.heard as Dictionary).get(id, now))
		var live := int((_multi.live as Dictionary).get(id, heard))
		_set_away(id, now - (live if _away_ids.has(id) else heard) > AWAY_AFTER_MS)
		if id == session_host_id:
			continue
		var ka := int((_multi.ka as Dictionary).get(id, -100000))
		var wait_ms := grace_ms() + (LOAD_STALL_MS if now - ka < SILENCE_MS + LOAD_STALL_MS else 0)
		if now - heard > wait_ms:
			_multi_member_left(id)
			if not session_multi:
				return
