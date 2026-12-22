// The lan lane, STEP 1: Assets/WolfArena/Scripts/Net.Protocol/Lan/Lan.cs, ported from scripts/lan.gd on main b2353d6
// (the file's last commit 65f9cbc; Tools/ported_from/lan.txt): PLAY WITHOUT INTERNET's signals, constants and vars
// (in lan.gd's order), the identity (_identity), the pairing code (new_code, _new_code), getting_ready, paired_with,
// the discovery packets (beacon, read_beacon, is_seek, _number) and what the local match changes of Cloud's rules
// (grace_ms, resume_allowed, self_grace_ms, direct_allowed, link_tag). The pairing (pairing_key, pair_text, room_keys,
// pair_message, check_pair) and the frames (_frame_to): LanPairing.cs. STEP 2: HOST, JOIN and discovery (host, seek,
// stop, _open_udp, local_address, broadcast_addresses, _send_datagram, _poll_udp, _multicast_lock): Lan.Discovery.cs;
// the connection, the room's transport and the frame loop (join, _poll_server, _send_frame, _poll_tcp, _on_frame,
// _room_send, _leave_room, _process, address_towards, _dropped_out): Lan.Connection.cs; both over LanSockets.cs, and
// Cloud's match room in Cloud.MatchRoom.cs. Held to Godot's answers by LanGoldenTests (Goldens/Lan/lan.json, made by
// Goldens/Lan/make_lan.gd from the game's own lan.gd), to tests/lan_unit_check.gd by LanUnitTests and to
// tests/lan_check.gd's two phones by LanPlayTests (Tests/Net.Protocol/Lan) and LanLoopbackTests (Tests/Net/Lan).
// THE C# DIFFERENCES:
//   - In Godot Lan extends Cloud. Unity's Cloud is sealed: a Lan holds its own Cloud (Lan.Cloud, made with the Lan's
//     services; Godot's Lan.new() is a second Cloud node beside Game.cloud): the key, the player id, the room and the
//     session lan.gd reads of itself are that Cloud's (Cloud.Key, MyId, Room, InSession, ...). What lan.gd overrides of
//     Cloud is the Lan's own methods here, and the transport seam (IRoomTransport) hands _room_send and _leave_room
//     to that Cloud (its RoomTransport).
//   - Game.cloud_service() (the online Cloud whose key the Lan uses: _identity) is the function the Lan is made with
//     (App's LanHooks: NetHost.CloudService); Game.profile, Game.clean_name and Game.is_blocked are the GameState's
//     (Profile, CleanName, IsBlocked); CharacterModel.bundle_info(id).id is SaveTables.BundleInfoId. read_beacon is
//     static in Godot and reads the Game autoload: here it is given the GameState.
//   - A beacon or a seek whose "t" (or a seek's "id") is a number, a bool, an array or a dictionary: Godot's == or !=
//     with a String is a script error for those ("Invalid operands 'float' and 'String' in operator '!='"), which stops
//     the function in the game's debug builds, so the packet is not taken; here it is not taken either (a type check).
//   - The node's _ready (status "offline"; its name and process mode are the node's) is Ready(), which App calls once
//     when it makes the Lan, as NetHost calls Cloud.Ready().
using System;
using System.Collections.Generic;
using WolfArena.Core;
using WolfArena.Core.Crypto;
using WolfArena.Core.Rules;
using WolfArena.Save;

namespace WolfArena.Net.Protocol
{
    /// PLAY WITHOUT INTERNET: LONE WOLF 1 vs 1 between two phones on the same Wi-Fi, or on one phone's hotspot that the
    /// other joins (with its mobile data off: LanTexts.GUIDE). Nothing of who plays leaves the local network as far as
    /// this phone's addresses tell (the HOST's beacon goes to its private networks' broadcasts; BroadcastAddresses says
    /// where that guess fails) and there is no server: the HOST phone listens, the JOIN phone connects to it. Lives under
    /// Game (Game.lan_service()), so the session outlives the scene change into the arena.
    ///
    /// It is a Cloud whose room runs over the local network instead of the relay: the arena reaches it as Game.session,
    /// and everything a match does (state 20 a second, events, the room ping, chat, voice, the limits on what the other
    /// phone may send, the keep-alive while a match loads, silence = "left", away = "connection lost") is Cloud's own
    /// code. Only finding the other phone, pairing and the transport are here.
    ///
    /// Finding: HOST opens a TCP port and says so on UDP port DISCOVERY_PORT once a second (broadcast on its private
    /// networks' /24, else the limited broadcast: {lw, t "host", id, name, outfit, public key, port, nonce}); JOIN
    /// listens there, asks too ("seek" with a random number for each JOIN, never the player id, which a host answers
    /// straight back) and lists the hosts it hears (read_beacon checks each). What comes from the network is read
    /// quietly (ReadJson).
    /// Pairing: the host shows a PAIRING CODE (CODE_DIGITS digits). The guest picks the host, types the code and
    /// connects: its "pair" message carries a fresh 32-byte secret encrypted with the host's public key (RSA), its own
    /// public key and a signature with it (its id is the hash of that key, as online), and an HMAC tag with a key
    /// stretched from the code (pairing_key). The host checks one try a second (WRONG_GAP_MS) and refuses a wrong code
    /// (after MAX_TRIES wrong ones it shows a new code and checks no try for LOCK_MS), a bad signature, key or id, an old
    /// nonce and a blocked player. A pairing that checks out is not let in yet: it takes the host's one asking slot, the
    /// guest is told to wait ("wait") and the host's player sees who asks, with ACCEPT and NO (AnswerGuest; NO by itself
    /// after ACCEPT_WAIT_MS), so nobody plays without the host's OK. On ACCEPT ("ok") both use the room's AES-256 and HMAC
    /// keys made from the secret and the code (room_keys): from then on every message is a Cloud room message (AES-256-CBC
    /// + HMAC-SHA256, a counter against replays), one frame on the TCP connection (2-byte length, then the bytes; TCP keeps
    /// them in order, as the relay does). Frames go out without ever holding the game (a queue sent with put_partial_data;
    /// more than MAX_QUEUE waiting: the other phone stopped taking them, connection lost). Others on the same Wi-Fi see the
    /// hosts' names and outfits, never a match.
    /// A phone whose Wi-Fi address went away in a match ends it as "connection lost" (it is the one that dropped out);
    /// a closed connection is the other phone leaving.
    public sealed partial class Lan
    {
        // ---------------------------------------------------------------- the signals (lan.gd 30-32)

        public event Action HostsChanged;   // hosts_changed: the JOIN list changed
        public event Action<string> PairFailed;   // pair_failed(why: String): this phone's JOIN was refused: "code" (wrong), "busy", "declined" (the host said NO), "slow" (it did not answer in time), "locked" (too many wrong codes: no try for LOCK_MS), "gone"; or "port": a HOST or JOIN that waited for the key could not open (the last two Unity only: unity_only.txt)
        public event Action CodeChanged;   // code_changed: the host shows a new pairing code
        public event Action AskChanged;   // ask_changed: HOST: a guest asks to play (Asking) or that ask is over (LastAsk)

        // ---------------------------------------------------------------- the consts and vars (lan.gd 34-70, in its order)

        public const long DISCOVERY_PORT = 47790;
        public const long GAME_PORT = 47791;
        /// The wire contract's number ("lw" in every discovery and pairing message): phones of two numbers never pair.
        /// 100: the Unity game's own, a deliberate difference from lan.gd (the 21 Dec LAN fixes). The Godot game keeps
        /// its numbers below 100 (lan.gd's PROTOCOL note: 2 up to 1.13.0, 3 the gun numbers of Weapons.NUMBERS_V 2,
        /// 4 from 1.14.1; "the Unity game's start at 100, so the two engines never pair"): a Godot phone and a Unity
        /// phone never pair, and neither reads the other as an older version of its own game. The goldens' datagrams
        /// carry Godot's numbers (LanGoldenTests reads them with Proto, ReadBeacon's `mine`).
        public const long PROTOCOL = 100;
        public const long CODE_DIGITS = 4;
        public const long MAX_TRIES = 5;   // wrong codes before the host shows a new one (and locks the tries)
        public const long HOST_TIMEOUT_MS = 4500;   // a host not heard this long leaves the JOIN list
        public const long PAIR_WAIT_MS = 5000;   // a connection that has not paired by then is closed
        // The 21 Dec LAN fixes, as main's lan.gd (its PROTOCOL 4): the host's ACCEPT, the wrong-code gap and lock, the
        // send queue.
        public const long ACCEPT_WAIT_MS = 20000;   // the host's ACCEPT prompt says NO by itself after this
        public const long WRONG_GAP_MS = 1000;   // the host checks one pairing try a second
        public const long LOCK_MS = 30000;   // after MAX_TRIES wrong codes no try is checked this long
        public const long MAX_QUEUE = 256 * 1024;   // bytes waiting for the other phone to take them: more = connection lost
        public const long MAX_DATAGRAM = 1400;
        public const long MAX_HOSTS = 16;
        public const long MAX_PENDING = 4;
        public const long STRETCH = 2000;   // HMAC rounds from the code to the pairing key

        public long Proto = PROTOCOL;   // (proto) the protocol this phone speaks: PROTOCOL (a golden test's: Godot's)
        public string Role = "";   // "", "host" (HOST: shows the code) or "join" (JOIN: lists the hosts)
        public string Code = "";   // the pairing code this phone shows as the host
        public GDict Hosts = new GDict();   // JOIN: id -> {"name", "bundle", "pk", "ip", "port", "nonce", "seen"}
        /// HOST: the guest whose pairing checked out and that waits for this player's ACCEPT (null: none).
        public LanAsking Asking = null;   // (asking)
        public GDict LastAsk = new GDict();   // HOST: how the last ask ended: {"name", "why": "ok", "declined", "slow", "busy", "gone"}
        public bool WaitingAccept = false;   // JOIN: the host asks its player first (it said "wait")
        public string RefusedBy = "";   // JOIN: the name of the host that said no last
        public long LockUntil = 0;   // HOST: after MAX_TRIES wrong codes no try is checked before this (ticks ms)
        /// Ports hellos go to and the one this phone listens on (tests run two copies on one machine).
        public List<long> DestPorts = new List<long> { DISCOVERY_PORT };   // dest_ports (Array[int])
        public long ListenPort = DISCOVERY_PORT;
        public long GamePort = GAME_PORT;
        internal IUdpPeer Udp = null;   // (_udp)
        internal ITcpServer Server = null;   // (_server)
        internal long ServerPort = 0;   // (_server_port)
        internal ITcpPeer Tcp = null;   // (_tcp) the connection to the other phone (pairing, then the match)
        internal byte[] Rxb = Array.Empty<byte>();   // (_rxb)
        internal List<byte[]> OutQ = new List<byte[]>();   // (_outq) frames waiting to go out (the connection not open yet, or full for now)
        internal int OutQOff = 0;   // (_outq_off) bytes of OutQ's first frame already sent
        internal long OutQBytes = 0;   // (_outq_bytes) bytes waiting in OutQ
        internal List<LanPending> Pending = new List<LanPending>();   // (_pending) HOST: connections that have not paired yet
        internal string Nonce = "";   // (_nonce)
        internal long Tries = 0;   // (_tries)
        internal long NextCheckMs = 0;   // (_next_check_ms) HOST: the next pairing try is checked from then on (WRONG_GAP_MS)
        internal string SeekN = "";   // (_seek_n) JOIN: this search's random number (its seeks carry it, never the player id)
        internal double BeaconT = 0.0;   // (_beacon_t)
        internal IMulticastLock Mlock = null;   // (_mlock)
        internal string MyIp = "";   // (_my_ip) this phone's local address in the match
        internal string PeerIp = "";   // (_peer_ip) the other phone's
        internal double IpT = 0.0;   // (_ip_t)
        internal string Want = "";   // (_want) HOST or JOIN tapped before this phone's key was ready
        internal bool Ok = false;   // (_ok) the host took this phone's pairing (it says "ok")

        // ---------------------------------------------------------------- the Cloud it is, and its services

        /// The Cloud this Lan is (Godot: Lan extends Cloud): its key, player id, room, session and match traffic.
        public Cloud Cloud { get; }

        // What lan.gd reaches as Godot's own: the sockets and the phone (net), the Game autoload's profile, names and
        // blocks (game), Game.cloud_service() (online).
        internal readonly ILanNet net;
        internal readonly GameState game;
        readonly Func<Cloud> online;
        readonly IClock clock;   // (Time.get_ticks_msec(): the Lan's and its Cloud's)

        /// Lan.new(): every var at its first value; nothing is opened until HOST or JOIN. `net` makes the sockets,
        /// `online` gives Game.cloud_service() (the online Cloud, whose key this phone uses here too; null: none, as in
        /// tests that give the Lan its key themselves). The other services make the Lan's own Cloud, whose match room
        /// goes over this Lan (its RoomTransport: lan.gd's _room_send and _leave_room) and whose waits are lan.gd's
        /// (grace_ms SILENCE_MS, self_grace_ms AWAY_MS: its GraceOverride, below).
        public Lan(ILanNet net, IClock clock, IFileStore files, GameState game, IServerLink server, ILog log, Func<Cloud> online)
        {
            this.net = net;
            this.game = game ?? throw new ArgumentNullException(nameof(game));
            this.online = online;
            this.clock = clock ?? throw new ArgumentNullException(nameof(clock));
            Cloud = new Cloud(null, clock, files, game, server, log);
            Cloud.RoomTransport = this;
            // Cloud's grace_ms() is GraceOverride when set, and its self_grace_ms() 1.5 s less: SILENCE_MS makes them
            // lan.gd's grace_ms() (SILENCE_MS) and self_grace_ms() (AWAY_MS = SILENCE_MS - 1500), which Cloud's own
            // _check_away (CheckAway) and process read. (The Lan's Cloud never runs Cloud.Ready(), which sets it from
            // LW_AWAY_GRACE_MS for the online Cloud's checks.)
            Cloud.GraceOverride = Cloud.SILENCE_MS;
        }

        /// `session is Lan` (game.gd local_match): the Lan a session Cloud is (its match room runs over the local
        /// network), else null (the online Cloud, or none).
        public static Lan Of(Cloud session) => session?.RoomTransport as Lan;

        /// (_ready) The node enters the tree (Game.lan_service()): offline until a pairing connects.
        public void Ready() => Cloud.Status = "offline";

        /// (_identity) The player id and key are the ones the online mode uses (made once, kept on the phone).
        internal bool Identity()
        {
            if (Cloud.Key == null)
            {
                Cloud cloud = online?.Invoke();
                if (cloud != null)
                {
                    cloud.PrepareIdentity();
                    if (cloud.Key != null)
                        Cloud.UseKey(cloud.Key);
                }
            }
            return Cloud.Key != null;
        }

        // ---------------------------------------------------------------- HOST / JOIN (lan.gd 89-162, 416-423)

        /// (_new_code) The host shows a new pairing code: a new nonce with it (a pairing message made for the old one is
        /// refused), the wrong tries counted again.
        internal void ShowNewCode()
        {
            Code = NewCode();
            Nonce = GStr.HexEncode(GCrypto.GenerateRandomBytes(16));
            Tries = 0;
            CodeChanged?.Invoke();
        }

        /// CODE_DIGITS random digits (from the cryptographic generator).
        public static string NewCode()
        {
            byte[] b = GCrypto.GenerateRandomBytes(4);
            long n = ((long)b[0] << 24 | (long)b[1] << 16 | (long)b[2] << 8 | b[3]) % CodeRange;
            return GStr.PadZeros(GV.Str(n), (int)CODE_DIGITS);
        }

        /// int(pow(10, CODE_DIGITS))
        static readonly long CodeRange = (long)Math.Pow(10, CODE_DIGITS);

        /// HOST or JOIN waits for this phone's key (made once, a few seconds on a first run).
        public bool GettingReady() => Want != "";

        /// Who this phone is pairing with or plays ("" when nobody).
        public string PairedWith() => Cloud.Room != "" ? GV.Str(Cloud.Opponent.Get("name", "")) : "";

        // ---------------------------------------------------------------- the host's ACCEPT and its waits (main's lan.gd)

        /// (my_tag) This phone's #TAG (the start of its player id, as the JOIN list shows a host): the guest shows it while
        /// it waits for ACCEPT, and the host's prompt shows the guest's, so each player can check the other screen.
        public string MyTag() => Cloud.MyId != "" ? Cloud.FriendCode(Cloud.MyId) : "";

        /// (ask_left_s) HOST: the seconds before the ACCEPT prompt says NO by itself (0: no prompt).
        public long AskLeftS() => AskLeftS(clock.TicksMs);

        public long AskLeftS(long now) => Asking == null ? 0 : Math.Max(0L, CeilS(Asking.T + ACCEPT_WAIT_MS - now));

        /// (lock_left_s) HOST: the seconds before pairing tries are checked again after MAX_TRIES wrong codes (0: none).
        public long LockLeftS() => LockLeftS(clock.TicksMs);

        public long LockLeftS(long now) => Math.Max(0L, CeilS(LockUntil - now));

        /// ceili(float(ms) / 1000.0)
        static long CeilS(long ms) => (long)Math.Ceiling(ms / 1000.0);

        // ---------------------------------------------------------------- discovery packets (lan.gd 207-248)

        /// The host's beacon (broadcast once a second, and the answer to a seek).
        public GDict Beacon() => new GDict
        {
            ["lw"] = Proto, ["t"] = "host", ["id"] = Cloud.MyId, ["name"] = GV.Str(game.Profile["name"]),
            ["bundle"] = GV.Str(game.Profile["bundle"]), ["pk"] = Cloud.PkPem, ["port"] = ServerPort, ["nonce"] = Nonce,
        };

        /// A host's beacon from the network, checked: {} unless every field is right (the id is the hash of the key it
        /// carries, a key of the one form this game writes (Cloud.KeyTextOk: one key, one id), the name is cleaned, the
        /// outfit known, the port a real one), of this phone's protocol (`mine`: the Lan's Proto). Read quietly (ReadJson:
        /// the 21 Dec LAN fixes, main's read_json). A beacon of another protocol is {} too: main lists it as UPDATE
        /// NEEDED, not here yet.
        /// [C#: static in Godot, reading the Game autoload: here `game` cleans the name.]
        public static GDict ReadBeacon(byte[] pkt, GameState game, long mine = PROTOCOL)
        {
            if (pkt == null || pkt.Length > MAX_DATAGRAM || pkt.Length == 0 || pkt[0] != 0x7B)
                return new GDict();
            GDict d = ReadJson(pkt);
            if (ProtocolOf(d) != mine || Kind(d) != "host")
                return new GDict();
            foreach (string k in BeaconTexts)
            {
                if (!(d.Get(k) is string))
                    return new GDict();
            }
            string pk = (string)d["pk"];
            if (!Cloud.KeyTextOk(pk) || (string)d["id"] != GStr.Left(GStr.Sha256Text(pk), 32) || GStr.Length((string)d["nonce"]) != 32
                || !Whole(d.Get("port"), 1024.0, 65535.0))
                return new GDict();
            string who = game.CleanName(GStr.Left((string)d["name"], 64));
            return new GDict
            {
                ["id"] = (string)d["id"], ["name"] = who != "" ? who : "PLAYER", ["pk"] = pk, ["port"] = GV.Int(d["port"]),
                ["nonce"] = (string)d["nonce"], ["bundle"] = SaveTables.BundleInfoId(GStr.Left((string)d["bundle"], 32)),
            };
        }

        static readonly string[] BeaconTexts = { "id", "name", "bundle", "pk", "nonce" };

        /// (seek_msg) JOIN's question "who hosts here?": this search's random number, never the player id (a host
        /// answers with its beacon). The 21 Dec LAN fixes, as main's lan.gd; main's seek also says the game's version
        /// ("v"), which this one does not yet.
        public GDict SeekMsg() => new GDict { ["lw"] = Proto, ["t"] = "seek", ["n"] = SeekN };

        /// (is_seek) A JOIN's question "who hosts here?" of this phone's protocol and not this phone's own (the random
        /// number of its last JOIN): answered with the beacon, straight to the asker. The 21 Dec LAN fixes: main's
        /// lan.gd, so a seek that names a player (the old shape: an id, no number) is not one.
        public bool IsSeek(byte[] pkt)
        {
            if (pkt == null || pkt.Length > 256 || pkt.Length == 0 || pkt[0] != 0x7B)
                return false;
            GDict d = ReadJson(pkt);
            return ProtocolOf(d) == Proto && Kind(d) == "seek" && d.Get("n") is string n && HexOk(n, 16) && n != SeekN;
        }

        // ---------------------------------------------------------------- reading the network quietly (main's lan.gd)

        /// (read_json) A JSON object from the network, read without a sound: {} for anything else. Every message of this
        /// game is plain ASCII (names are cleaned to A-Z, digits and a few signs; keys, ids, codes and versions are
        /// ASCII), so bytes that are not (or a NUL) are dropped unread; what the parse would log about (NumbersTame: a
        /// number too big to read, the escape \u0000) is dropped before it, and the parse itself logs nothing (a JSON
        /// instance's parse: GodotJson.TryParse). A stranger's junk on the Wi-Fi so fills no log: a datagram of \u0000
        /// escapes logged a line for each (229 for 1400 bytes) and stalled HOST and JOIN. The 21 Dec LAN fixes: main's
        /// lan.gd (its read_json and _numbers_tame), for the beacon, the seek and both ends' pairing frames.
        public static GDict ReadJson(byte[] b)
        {
            if (b == null)
                return new GDict();
            foreach (byte c in b)
            {
                if (c == 0 || c > 0x7F)
                    return new GDict();          // (get_string_from_ascii's length or its UTF-8 size is not the bytes')
            }
            if (!NumbersTame(b))
                return new GDict();
            var text = new char[b.Length];
            for (int i = 0; i < b.Length; i++)
                text[i] = (char)b[i];
            return GodotJson.TryParse(new string(text), out object data, out int _, out string _) && data is GDict d ? d : new GDict();
        }

        /// (_numbers_tame) Whether a JSON text (its ASCII bytes) holds nothing the parse logs about as it reads it: every
        /// number outside the strings is at most 24 characters with an exponent of at most two digits (GodotNumbers warns
        /// "Exponent too high" for 1e999 or a 600-digit number), and no string holds the escape \u0000 (GodotJson logs
        /// "Unexpected NUL character" for each one). One pass from left to right, so a stranger's packet costs no more
        /// than its length: a string runs to its closing quote (a backslash takes the next character with it, so an
        /// escaped backslash before u0000 is plain text; one never closed runs to the end, and the parse refuses it); a
        /// run of 0-9 + - . e E outside the strings is a number, and its exponent is what follows its first e, less the
        /// signs right after that e.
        public static bool NumbersTame(byte[] text)
        {
            bool inString = false, escaped = false;
            int zeros = -1;                          // after a \u in a string: the 0s right after it (-1: not after one)
            int run = 0;                             // the number being read: its characters so far
            int exponent = -1;                       // its exponent's (-1: no e yet)
            foreach (byte c in text)
            {
                if (inString)
                {
                    if (zeros >= 0)
                    {
                        zeros = c == 0x30 ? zeros + 1 : -1;      // 0
                        if (zeros == 4)
                            return false;                        // \u0000
                    }
                    if (escaped)
                    {
                        escaped = false;
                        if (c == 0x75)                           // u
                            zeros = 0;
                    }
                    else if (c == 0x5C)                          // \
                        escaped = true;
                    else if (c == 0x22)                          // "
                        inString = false;
                }
                else if ((c >= 0x30 && c <= 0x39) || c == 0x2B || c == 0x2D || c == 0x2E || c == 0x45 || c == 0x65)   // 0-9 + - . E e
                {
                    run += 1;
                    if (exponent < 0)
                    {
                        if (c == 0x45 || c == 0x65)
                            exponent = 0;
                    }
                    else if (exponent > 0 || (c != 0x2B && c != 0x2D))
                        exponent += 1;
                    if (run > 24 || exponent > 2)
                        return false;
                }
                else
                {
                    run = 0;
                    exponent = -1;
                    inString = c == 0x22;
                }
            }
            return true;
        }

        /// (_kind) A message's kind, its "t" ("" when it has none or it is not text).
        internal static string Kind(GDict d) => d.Get("t") is string t ? t : "";

        /// (_protocol_of) The protocol a message says ("lw": a whole number from 1 up), -1 when it says none.
        internal static long ProtocolOf(GDict d) => Whole(d.Get("lw"), 1.0, 9999.0) ? GV.Int(d["lw"]) : -1;

        /// (_whole) A whole number from `lo` to `hi` (JSON numbers come as floats: one without a fraction counts).
        internal static bool Whole(object v, double lo, double hi)
        {
            if (!Number(v))
                return false;
            double f = GV.Float(v);
            return f == Math.Floor(f) && f >= lo && f <= hi;
        }

        /// (_hex_ok) Exactly `n` lower-case hex digits.
        internal static bool HexOk(string s, int n)
        {
            if (GStr.Length(s) != n)
                return false;
            foreach (char ch in s)
            {
                if (!((ch >= '0' && ch <= '9') || (ch >= 'a' && ch <= 'f')))
                    return false;
            }
            return true;
        }

        /// (_number) An int or a float, finite (what JSON gives a number as).
        internal static bool Number(object v)
        {
            if (!GV.IsNum(v))
                return false;
            double f = GV.Float(v);
            return !double.IsNaN(f) && !double.IsInfinity(f);
        }

        // ---------------------------------------------------------------- what the local match changes of Cloud (lan.gd 607-666)

        /// The local match keeps the old waits: a silent other phone has left after SILENCE_MS (its socket goes too;
        /// LOAD_STALL_MS more right after it said it was loading: Process), and this phone away AWAY_MS has dropped out
        /// (Cloud's relay grace is for the relay).
        public long GraceMs() => Cloud.SILENCE_MS;

        /// PLAY WITHOUT INTERNET keeps no session file: a closed app cannot come back to its match. [C#: its Cloud's
        /// ResumeAllowed() asks this one (IRoomTransport), so load_resume and try_resume leave the file alone there too.]
        public bool ResumeAllowed() => false;

        public long SelfGraceMs() => Cloud.AWAY_MS;

        /// A local-network session already runs straight between the two phones: it never asks a STUN server or sends an
        /// address (NetDirect stays off).
        public bool DirectAllowed() => false;

        /// The match HUD's tag under the ping: the match goes over the local network.
        public string LinkTag() => "LOCAL";
    }
}
