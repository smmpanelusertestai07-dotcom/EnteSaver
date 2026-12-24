// Social lane: Assets/WolfArena/Scripts/Net.Protocol/Rooms/NetRooms.cs, assembly WolfArena.Net.Protocol (engine-free).
// Ported from the Godot game at the pin 19eeff1: scripts/net_rooms.gd (Tools/ported_from/social.txt), function by
// function under the mirror names (PLAN 2.9): the card texts and JSON, the card check, the live list with its queue,
// its time window and clock rule, QUICK JOIN, the rules' few words for a row (summary), and the parts of this phone's
// own card (my_fields, stop, away, again, cleared, process: main 25416e0's, with Cloud.Rooms.cs), and hub (STEP 2d:
// DELETE MY DATA resets it).
// RoomRules (room_rules.gd: clean_name, default_name, parse, sanitize, summary, NAME_MAX) is the foundation lane's
// Core.Rules RoomRules, and Cloud.MAX_MESSAGE the relay lane's Cloud.cs: NetRooms calls them as Godot does. What
// else net_rooms.gd reads of the rest of the game through Godot's globals (Game.is_friend, is_blocked, clean_name,
// clean_text, Game.cloud.peers, Cloud.is_room_code and verify_signed) still goes through NetRooms.Link (ILink); each
// member names its Godot function and its lane (CATCH-UP data / relay: GameState and Cloud have them now; each
// member goes when NetRooms meets the game's GameState and Cloud, with Cloud.Rooms.cs in STEP 3).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.CompilerServices;
using WolfArena.Core;
using WolfArena.Core.Crypto;
using WolfArena.Core.Rules;

[assembly: InternalsVisibleTo("WolfArena.Net.Protocol.Tests")]

namespace WolfArena.Net.Protocol
{
    // net_rooms.gd's header, as the Godot game has it:
    // PUBLIC custom rooms: the LIVE room list of CUSTOM ROOM (LobbyFriends, the "rooms" page) and the
    // count on SELECT MODE's CUSTOM ROOM button.
    // A new room is PUBLIC unless its host switches that off on the create page (Cloud.room_public).
    // A public room's host publishes a signed ROOM CARD every CARD_EVERY_S (and at once when its players
    // change) as a retained message on its own topic Cloud.ROOT + "/rm/<host id>"
    // (Cloud.publish_room_card). When the room closes, its match starts, the lobby is left or the app
    // goes to the background it says so with a signed CLOSING card and then clears the relay's kept copy
    // (an empty retained message). Every phone with the CUSTOM ROOM pages or SELECT MODE open listens to
    // "/rm/+" (Cloud.start_rooms) and keeps the cards here; the list is emptied whenever that listening
    // starts again (`reset`: a room closed while nobody listened here would otherwise stay as a ghost row).
    // The card: {"t": "room", "v": 1, "sv": SIGNS, "id": host id, "pk": host's public key (PEM), "host":
    // host name, "name": room name, "size": 1 | 2 | 4 (SOLO / DUO / SQUAD), "filled", "total" (2 x size),
    // "rules": a short summary, "pw": a password is needed, "code": the 6-digit room ID, "ts": unix
    // time, "sig": the host's RSA signature over card_text}. "sv" (not signed, 1.10.x has none) says the
    // host signs its answers and its room's messages (Cloud: the join is tied to this card's key).
    // Checked like a player card: every field's type and length, the id is the key's hash and the
    // topic's, the signature, never a blocked host's and never this phone's own.
    // The closing card: {"t": "rgone", "id", "pk", "code", "ts", "sig" over gone_text}: only the host
    // can take its room off the list at once.
    // THE CARD'S EXTENSION (this version's hosts; a reader before it ignores these fields, its "sig"
    // over the same pinned card_text stays): "rr" the room's full rules (RoomRules.text: the list's
    // RULES SHEET), "pl": 1 while the room's match runs (its host is away in it or on its results:
    // the row reads PLAYING, nobody joins it, QUICK JOIN skips it; its signed "filled" is then its
    // "total", FULL to an older reader, and "pf" the players it has: my_fields), and "xs", the host's
    // signature over ext_text (the card's text and these fields). A reader of this version checks "xs" alone
    // when it is there (it covers the whole card); a card whose "xs" fails is read as an older one
    // (its "sig" checked, the extension dropped), so a copy with fields added on the way changes
    // nothing.
    // WHAT ANYONE ON THE RELAY CAN SEND, AND WHAT IT COSTS HERE (the game's relay lets only a topic's
    // own account publish on "/rm/<id>", mayPublish: what follows also holds against a relay that
    // does not, or a player who makes accounts for it):
    //  - a flood of cards: a message is only put in a queue (`offer`: one waiting card per host, the
    //    newest); `pump` (every frame, Cloud) checks at most CHECKS_PER_FRAME cards (a signature each;
    //    one more for a card whose extension's own fails) and one per host in HOST_GAP_MS. A card that
    //    is not newer than the one held, or the very same one again, costs no signature check.
    //  - an empty message on someone's topic (no proof at all): the room stays listed and goes DOUBT_MS
    //    later unless its host says its card again; a host of this version hears its topic cleared and
    //    does so at once (`cleared`, the same bytes: no new check anywhere). A 1.10.x host's closed room
    //    (it sends only the empty message) so goes after DOUBT_MS.
    //  - an old signed card sent again: believed only inside the time window below, never when it is
    //    not newer than the host's last card or closing card.
    //  - made-up rooms (keys of their own): one card per host; MAX_CARDS kept, a full list takes no
    //    host this phone does not know (friends and players seen in the lobby push such a one out);
    //    friends' rooms are listed first, then those of players in the lobby, then the rest; QUICK
    //    JOIN picks among the first of those groups that has a room.
    // LIVE: a card the relay KEPT (handed over when the listening starts) is listed when its time is
    // within MAX_AGE_S of this phone's clock (older: its host stopped refreshing it, the room is dead);
    // a card its host sends while this phone listens is listed when it is newer than that host's last
    // one and within LIVE_AGE_S of this phone's clock. A room leaves the list MAX_AGE_S after its last
    // card was heard (a host gone without clearing its card).
    // A KEPT card outside that window is a DEAD ROOM's (its host's app died, lost the network, or left
    // the card on another relay): it is dropped as it comes, unchecked and uncounted. It says nothing
    // about any clock: a relay hands such cards over at every listening, and after a relay's outage
    // all of them carry nearly the same old time.
    // A WRONG CLOCK: only a signed card its host sends NOW (not a kept one: a dead room sends none, an
    // open one says its card again within CARD_EVERY_S) can be evidence. Outside the window it is
    // remembered (`_off`, OFF_MAX of them, one per host). When no listed room agrees with this phone's
    // clock and two or more hosts' cards are off alike (SKEW_SPREAD_S), this phone's clock is the wrong
    // one: `skew` (network time minus this clock) is learned and the window is measured against it.
    // It holds for this listening only (`reset` forgets it: each listening proves it again from live
    // cards), and a card that agrees with this phone's own clock ends it and takes the rooms listed by
    // it off the list. It is used for READING the list only: this phone's own card keeps this phone's
    // own time (were it corrected from what others say, two made-up cards could move a host's card out
    // of everybody's window), so a host with a wrong clock is told on its room's page that other
    // players may not see the room. A card off on its own stays hidden; while no listed room agrees
    // with this phone's clock the page says so (`hidden_for_time`).
    // What it shows anyone online: the room's name, its host's name and its code (the Privacy Policy
    // says so); the password never leaves the host's phone (only whether there is one).

    /// scripts/net_rooms.gd (class_name NetRooms): the public custom rooms' live list and this phone's own
    /// room card. GDScript ints are long here and its floats double (PLAN 2.9), so the constants compare and
    /// add with unix times and tick clocks without a cast. A card and a listed room are GDicts with Godot's
    /// keys and kinds (an int a long), so the pages read them as Godot's do.
    public sealed class NetRooms
    {
        public const long MAX_CARDS = 200;
        public const long MAX_AGE_S = 75;              // no card heard for this long: the room is gone (1.10.0 sends one every 30 s)
        public const double CARD_EVERY_S = 20.0;
        public const long LIVE_AGE_S = 120;            // a card sent just now may be this far behind this phone's clock (a slow clock)
        public const long FUTURE_S = 60;               // ... and any card this far ahead of it
        public const long KEPT_WINDOW_MS = 2500;       // what comes this soon after the listening started is the relay's kept copy
        public const long FIELD_MAX = 48;              // host name, rules summary (the room name: RoomRules.NAME_MAX)
        public const long PK_MAX = 1024;
        public const long LIST_MAX = 60;               // rows the page draws (the rest: "+ n MORE", the filters narrow it)
        public const long SIGNS = 3;                   // "sv": this version's host signs its room answers and messages, with its gun numbers (2: 1.11-1.13)
        public const long CHECKS_PER_FRAME = 4;        // signature checks a frame (pump)
        public const long HOST_GAP_MS = 400;           // ... and one per host in this time (its newest card waits meanwhile)
        public const long DOUBT_MS = 2500;             // an empty message: the room goes this much later unless its host says it again
        public const long RESEND_MS = 1000;            // this phone's card cleared by someone else: said again, at most this often
        public const long OFF_MAX = 8;                 // signed cards outside the time window that are remembered (the clock)
        public const long SKEW_SPREAD_S = 150;         // ... their clocks agree when they are this close

        // --- what net_rooms.gd reads of the rest of the game -----------------------------------------------------

        /// What net_rooms.gd reads of the rest of the game through Godot's globals: the Game autoload (game.gd and
        /// Game.cloud) and the statics of Cloud. The App gives NetRooms one that calls them (NetRooms.Link), the
        /// tests their own. CATCH-UP data / relay: GameState (friends, blocks, name cleaning) and Cloud (peers,
        /// is_room_code, verify_signed) have them now; each member leaves this interface when NetRooms is handed the
        /// game's GameState and Cloud (Cloud.Rooms.cs, STEP 3). RoomRules (foundation) left it in round 4: NetRooms
        /// calls Core.Rules' RoomRules.
        public interface ILink
        {
            /// Game.is_friend(id) (game.gd; data: GameState.IsFriend).
            bool IsFriend(string id);
            /// Game.is_blocked(id) (data: GameState.IsBlocked).
            bool IsBlocked(string id);
            /// `Game.cloud != null and Game.cloud.peers.has(id)`: a player seen in the lobby now (relay: Cloud's peers).
            bool IsPeer(string id);
            /// Game.clean_name(t) (data: GameState.CleanName).
            string CleanName(string t);
            /// Game.clean_text(t, max_len) (data: GameState.CleanText).
            string CleanText(string t, int maxLen);
            /// Cloud.is_room_code(code) (relay: Cloud.Mqtt.cs).
            bool IsRoomCode(string code);
            /// Cloud.verify_signed(pk, text, sig) (relay: Cloud.Identity.cs).
            bool VerifySigned(string pk, string text, string sig);
        }

        /// The ILink every NetRooms reads (Godot's globals are one for the whole app, as this is). Set by the App
        /// once GameState and Cloud exist, by each test for its own run; null: a call that needs it throws.
        public static ILink Link { get; set; }

        /// The app's frame count (Godot's Engine.get_process_frames()): Process runs once a frame of it, whoever calls
        /// (the lobby's call, and Cloud's while the host is away in its room's match, read the clock at different
        /// moments of one frame). SocialLinks.Install sets it (the app's: Unity's Time.frameCount); null: once a tick time.
        public static Func<long> Frames { get; set; }

        static ILink L => Link ?? throw new InvalidOperationException("NetRooms.Link is not set: the App sets it once GameState and Cloud exist");

        /// net_rooms.gd hub(): the one list every page reads, kept for the whole app (Godot: on the Game autoload,
        /// its meta "net_rooms"). [C#: in Services, the app's registry, made on first use: Services.Reset() (the
        /// tests) starts it again.]
        public static NetRooms Hub()
        {
            if (!Services.TryGet(out NetRooms hub))
            {
                hub = new NetRooms();
                Services.Register(hub);
            }
            return hub;
        }

        // --- the list's state ------------------------------------------------------------------------------------

        /// id -> {"id", "host", "name", "size", "filled", "total", "rules", "pw", "code", "ts", "pk", "sig",
        /// "sv", "seen" (this phone's tick clock when the card was heard, ms), "first" (the order rooms came
        /// in: the list's), "rank" (0 a friend's, 1 a player's seen in the lobby, 2 anyone's: when it came)}
        /// (and "playing", "full_rules", "net": `check` and `take` add them).
        public GDict Cards { get; } = new GDict();
        /// The room this phone publishes (its code), "" when none.
        public string Hosting = "";
        /// Network time minus this phone's clock (s), learned in this listening from the cards other hosts
        /// send now; 0: the clock is right (or nothing says otherwise yet).
        public long Skew;
        /// The tick clock (ms) when the order of the listed rooms last changed (a tap right after is not trusted).
        public long MovedMs = -100000;
        internal double Every;
        internal string SentSig = "";
        readonly Dictionary<string, long> Gone = new Dictionary<string, long>(StringComparer.Ordinal);    // id -> ts: the card its host took back (the same one again is no new room)
        readonly Dictionary<string, long> Doubt = new Dictionary<string, long>(StringComparer.Ordinal);   // id -> the tick time its card goes (an empty message was heard)
        long Order;
        internal readonly List<string> Queue = new List<string>();     // hosts whose newest message waits for its check, in the order they came
        readonly Dictionary<string, Wait> Waiting = new Dictionary<string, Wait>(StringComparer.Ordinal);   // id -> its payload, "kept", "doubt" (an empty message came after it: ticks)
        internal readonly Dictionary<string, long> Checked = new Dictionary<string, long>(StringComparer.Ordinal);   // id -> the tick time of its last check
        internal GDict Off = new GDict();      // id -> OffCard (its time minus this clock, payload, seen): signed, sent just now, outside the window (Godot's order: `_note_off` takes them again in it)
        internal long ResendAt;                // the tick time this phone's own card is said again (0: not asked for)
        internal long ResentMs = -100000;
        bool Took;                             // the last `take` accepted a signed card or closing card (pump: the host's turn)

        /// _waiting's entry: {"p": payload, "kept", "doubt"}.
        sealed class Wait
        {
            public readonly byte[] P;
            public readonly bool Kept;
            public long? Doubt;

            public Wait(byte[] p, bool kept)
            {
                P = p;
                Kept = kept;
            }
        }

        /// _off's entry: {"off": its time minus this clock, "p", "seen"}.
        internal sealed class OffCard
        {
            public readonly long Off;
            public readonly byte[] P;
            public readonly long Seen;

            public OffCard(long off, byte[] p, long seen)
            {
                Off = off;
                P = p;
                Seen = seen;
            }
        }

        static readonly string[] CARD_STRINGS = { "id", "pk", "host", "name", "rules", "code", "sig" };
        static readonly string[] GONE_STRINGS = { "id", "pk", "code", "sig" };

        // --- the card texts and JSON -----------------------------------------------------------------------------

        /// net_rooms.gd card_text: the signed text of a card.
        public static string CardText(GDict d) =>
            "room|" + GV.Str(d["id"]) + "|" + GV.Str(d["name"]) + "|" + GV.Str(d["host"]) + "|" + D(GV.Int(d["size"])) + "|"
            + D(GV.Int(d["filled"])) + "|" + D(GV.Int(d["total"])) + "|" + GV.Str(d["rules"]) + "|"
            + (d["pw"] is bool pw && pw ? "1" : "0") + "|" + GV.Str(d["code"]) + "|" + D(GV.Int(d["ts"]));

        /// net_rooms.gd ext_text: the signed text of a card with its extension: card_text, the playing flag, the
        /// players in a playing room ("pf", 0 when none) and the full rules (last: the only free text).
        public static string ExtText(GDict d) =>
            CardText(d) + "|x|" + (d.Has("pl") ? "1" : "0") + "|" + D(GV.Int(d.Get("pf", 0L))) + "|" + GV.Str(d.Get("rr", ""));

        /// net_rooms.gd gone_text: the signed text of a closing card. (GDScript's "%d" of an int is its plain
        /// decimal digits, a "-" before a negative one: the invariant culture's, whatever the phone's language.)
        public static string GoneText(string id, string code, long ts) =>
            "rgone|" + id + "|" + code + "|" + ts.ToString(CultureInfo.InvariantCulture);

        /// net_rooms.gd card_json: a card as published: `fields` (host, name, size, filled, total, rules, pw, code,
        /// and rr, pl, pf for the extension) signed with `key` (the private key of `pk`; tests make cards with
        /// their own keys). Godot's JSON.stringify: keys sorted, the numbers ints.
        public static string CardJson(GDict fields, string id, string pk, long ts, CryptoKey key)
        {
            var d = new GDict
            {
                { "t", "room" }, { "v", 1L }, { "sv", SIGNS }, { "id", id }, { "pk", pk }, { "host", GV.Str(fields.Get("host", "")) },
                { "name", GV.Str(fields.Get("name", "")) }, { "size", GV.Int(fields.Get("size", 1L)) },
                { "filled", GV.Int(fields.Get("filled", 0L)) }, { "total", GV.Int(fields.Get("total", 2L)) },
                { "rules", GV.Str(fields.Get("rules", "")) }, { "pw", fields.Get("pw", false) }, { "code", GV.Str(fields.Get("code", "")) },
                { "ts", ts },
            };
            d["sig"] = Sign(CardText(d), key);
            if (GV.Str(fields.Get("rr", "")) != "" || ToBool(fields.Get("pl", false)))
            {
                if (GV.Str(fields.Get("rr", "")) != "")
                    d["rr"] = GV.Str(fields["rr"]);
                if (ToBool(fields.Get("pl", false)))
                {
                    d["pl"] = 1L;
                    if (fields.Has("pf"))
                        d["pf"] = GV.Int(fields["pf"]);
                }
                d["xs"] = Sign(ExtText(d), key);
            }
            return GodotJson.Stringify(d);
        }

        /// net_rooms.gd gone_json: a closing card as published (only its host can make one: the list drops the
        /// room at once).
        public static string GoneJson(string id, string pk, string code, long ts, CryptoKey key) =>
            GodotJson.Stringify(new GDict
            {
                { "t", "rgone" }, { "id", id }, { "pk", pk }, { "code", code }, { "ts", ts }, { "sig", Sign(GoneText(id, code, ts), key) },
            });

        // Marshalls.raw_to_base64(Crypto.new().sign(HashingContext.HASH_SHA256, text.sha256_buffer(), key)).
        static string Sign(string text, CryptoKey key) => GStr.Base64(GCrypto.Sign(HashType.Sha256, GStr.Sha256Buffer(text), key));

        // --- the number and time rules ----------------------------------------------------------------------------

        /// net_rooms.gd _whole: `v` is a number (an int or a float, never a bool or a text) with a whole value
        /// from lo to hi. JSON gives every number as a float, so a card's 2.0 counts as 2; 2.5, INF and NaN never.
        internal static bool Whole(object v, long lo, long hi)
        {
            double f;
            if (v is long l)
                f = l;                 // (GDScript's float(v): the nearest double, as Godot converts)
            else if (v is double d)
                f = d;
            else
                return false;
            return f == Math.Floor(f) && f >= lo && f <= hi;
        }

        /// net_rooms.gd fresh: whether a card's time is one this phone's clock takes for current: at most
        /// MAX_AGE_S old, at most FUTURE_S ahead. (Godot's ints wrap at 64 bits, as C#'s unchecked longs do.)
        public static bool Fresh(long ts, long now) => ts <= unchecked(now + FUTURE_S) && unchecked(now - ts) <= MAX_AGE_S;

        /// net_rooms.gd _in_window: the time window of `take`: a kept card MAX_AGE_S, one sent just now
        /// LIVE_AGE_S behind `now` at most.
        internal static bool InWindow(long ts, long now, bool kept) =>
            ts <= unchecked(now + FUTURE_S) && unchecked(now - ts) <= (kept ? MAX_AGE_S : LIVE_AGE_S);

        /// net_rooms.gd rank_of: how well this phone knows a host: 0 a friend, 1 a player seen in the lobby now,
        /// 2 anyone else.
        public static long RankOf(string id)
        {
            if (L.IsFriend(id))
                return 0;
            return L.IsPeer(id) ? 1 : 2;
        }

        // --- a card off the relay --------------------------------------------------------------------------------

        /// net_rooms.gd check: a card off the relay (any player can publish one) from topic owner `topicId`: the
        /// cleaned entry, or {} when anything is wrong (see the header). `me`: this phone's id (its own card is not
        /// listed). anyAge: the card's time is not held against this phone's clock here (`take` has done it).
        public static GDict Check(byte[] payload, string topicId, long now, string me = "", bool anyAge = false)
        {
            if (payload == null || payload.Length == 0 || payload.Length > Cloud.MAX_MESSAGE)
                return new GDict();
            return GodotJson.ParseString(GStr.FromUtf8(payload)) is GDict d ? Entry(d, topicId, now, me, anyAge) : new GDict();
        }

        /// net_rooms.gd _entry: `check` of a parsed card.
        static GDict Entry(GDict d, string topicId, long now, string me, bool anyAge)
        {
            if (GV.Str(d.Get("t", "")) != "room" || !Whole(d.Get("v"), 1, 1))
                return new GDict();
            foreach (string k in CARD_STRINGS)
            {
                if (!(d.Get(k) is string s))
                    return new GDict();
                if (k != "pk" && k != "sig" && s.IndexOf('|') >= 0)
                    return new GDict();                 // (a "|" would blur where the signed fields part)
            }
            if (!(d.Get("pw") is bool) || !Whole(d.Get("ts"), 0, 4102444800))
                return new GDict();
            if (!Whole(d.Get("size"), 1, 4) || !IsTeamSize(GV.Int(d["size"])) || !Whole(d.Get("total"), 2, 8)
                    || GV.Int(d["total"]) != 2 * GV.Int(d["size"]) || !Whole(d.Get("filled"), 1, GV.Int(d["total"])))
                return new GDict();
            string code = (string)d["code"];
            string pk = (string)d["pk"];
            if (!L.IsRoomCode(code) || GStr.Length(pk) > PK_MAX || GStr.Length((string)d["host"]) > FIELD_MAX
                    || GStr.Length((string)d["rules"]) > FIELD_MAX || GStr.Length((string)d["name"]) > RoomRules.NAME_MAX
                    || GStr.Length((string)d["sig"]) > 700)
                return new GDict();
            string id = (string)d["id"];
            long ts = GV.Int(d["ts"]);
            if (id != topicId || id == me || id != GStr.Left(GStr.Sha256Text(pk), 32) || (!anyAge && !Fresh(ts, now)))
                return new GDict();
            if (L.IsBlocked(id))
                return new GDict();
            // the extension: believed with its own signature over the whole card (one check), else dropped
            bool ext = d.Get("xs") is string xs && GStr.Length(xs) <= 700
                && (!d.Has("pl") || Whole(d.Get("pl"), 1, 1)) && (!d.Has("pf") || Whole(d.Get("pf"), 1, GV.Int(d["total"])))
                && (!d.Has("rr") || d.Get("rr") is string)
                && GStr.Length(GV.Str(d.Get("rr", ""))) <= 400 && L.VerifySigned(pk, ExtText(d), xs);
            if (!ext && !L.VerifySigned(pk, CardText(d), (string)d["sig"]))
                return new GDict();
            string who = L.CleanName((string)d["host"]);
            if (who == "")
                who = "PLAYER";
            string room = RoomRules.CleanName((string)d["name"]);
            // a playing room's signed "filled" is its "total" (FULL to a reader before the extension: never
            // joined); the players it has are "pf"
            long filled = ext && d.Has("pl") && d.Has("pf") ? GV.Int(d["pf"]) : GV.Int(d["filled"]);
            return new GDict
            {
                { "id", id }, { "host", who }, { "name", room != "" ? room : RoomRules.DefaultName(who) },
                { "size", GV.Int(d["size"]) }, { "filled", filled }, { "total", GV.Int(d["total"]) },
                { "rules", L.CleanText((string)d["rules"], (int)FIELD_MAX) },
                { "pw", (bool)d["pw"] }, { "code", code }, { "ts", ts }, { "pk", pk }, { "sig", (string)d["sig"] },
                { "sv", Whole(d.Get("sv"), 1, 99) ? GV.Int(d["sv"]) : 1L },
                { "playing", ext && d.Has("pl") }, { "full_rules", ext ? RoomRules.Parse(d.Get("rr")) : new GDict() },
            };
        }

        // `int(d.size) in [1, 2, 4]`: SOLO, DUO, SQUAD.
        static bool IsTeamSize(long size) => size == 1 || size == 2 || size == 4;

        /// net_rooms.gd shown: what a row shows of a card (its time aside): two cards alike here are the same row.
        public static string Shown(GDict e) =>
            GV.Str(e.Get("code", "")) + "|" + GV.Str(e.Get("name", "")) + "|" + GV.Str(e.Get("host", "")) + "|" + D(GV.Int(e.Get("size", 1L)))
            + "|" + D(GV.Int(e.Get("filled", 0L))) + "|" + D(GV.Int(e.Get("total", 2L))) + "|" + GV.Str(e.Get("rules", "")) + "|"
            + (ToBool(e.Get("pw", false)) ? "true" : "false") + "|" + D(GV.Int(e.Get("sv", 1L))) + "|"
            + (ToBool(e.Get("playing", false)) ? "P" : "");

        // --- the live list ---------------------------------------------------------------------------------------

        /// net_rooms.gd offer: a message on "/rm/<topicId>" as it comes off the relay (Cloud): nothing is checked
        /// here. An empty one starts the doubt about that host's card; anything else waits for `pump`, the newest
        /// of a host only. kept: the relay's stored copy (see `take`).
        public void Offer(string topicId, byte[] payload, bool kept) => Offer(topicId, payload, kept, Ticks());

        public void Offer(string topicId, byte[] payload, bool kept, long ticks)
        {
            if (payload == null || payload.Length == 0)
            {
                if (Waiting.TryGetValue(topicId, out Wait w))
                    w.Doubt = ticks;      // (its card still waits for its check: the doubt starts with it)
                else if (Cards.Has(topicId) && !Doubt.ContainsKey(topicId))
                    Doubt[topicId] = ticks + DOUBT_MS;
                return;
            }
            if (payload.Length > Cloud.MAX_MESSAGE)
                return;
            if (Waiting.ContainsKey(topicId))
            {
                Waiting[topicId] = new Wait(payload, kept);
                return;
            }
            if (Queue.Count >= MAX_CARDS && !Cards.Has(topicId) && RankOf(topicId) == 2)
                return;                       // (a flood: a host this phone does not know waits for its next card)
            Waiting[topicId] = new Wait(payload, kept);
            Queue.Add(topicId);
        }

        /// net_rooms.gd pump: every frame while the list is listened to (Cloud): the waiting messages' checks,
        /// CHECKS_PER_FRAME of them and one per host in HOST_GAP_MS; the rooms whose time is up. True when the
        /// list changed.
        public bool Pump(long now, string me = "") => Pump(now, me, Ticks());

        public bool Pump(long now, string me, long ticks)
        {
            bool changed = Expire(ticks);
            int done = 0;
            int i = 0;
            while (i < Queue.Count && done < CHECKS_PER_FRAME)
            {
                string id = Queue[i];
                if (ticks - (Checked.TryGetValue(id, out long at) ? at : -HOST_GAP_MS) < HOST_GAP_MS)
                {
                    i += 1;
                    continue;
                }
                Queue.RemoveAt(i);
                Waiting.TryGetValue(id, out Wait q);
                Waiting.Remove(id);
                if (q == null)
                    continue;
                if (Checked.Count > 4 * MAX_CARDS)
                    Checked.Clear();
                done += 1;
                Took = false;
                if (Take(id, q.P, now, me, q.Kept, ticks))
                    changed = true;
                if (Took)
                    Checked[id] = ticks;      // (only a card that passed uses up its host's turn: junk on a host's topic
                                              //  does not hold its real card back; CHECKS_PER_FRAME still bounds the work)
                if (q.Doubt.HasValue && Cards.Has(id) && !Doubt.ContainsKey(id))
                    Doubt[id] = q.Doubt.Value + DOUBT_MS;
            }
            return changed;
        }

        /// net_rooms.gd take: a message on "/rm/<topicId>", checked now (`pump` calls it; tests too): a good card
        /// replaces an older one of the same host, a closing card takes the room away, an empty message starts
        /// the doubt about it. True when the list changed (a refreshed card that shows the same is no change).
        /// now: this phone's clock (unix s); kept: the relay's stored copy, handed over when the listening started
        /// (false: its host sent it just now); ticks: this phone's tick clock (ms).
        public bool Take(string topicId, byte[] payload, long now, string me = "", bool kept = true) => Take(topicId, payload, now, me, kept, Ticks());

        public bool Take(string topicId, byte[] payload, long now, string me, bool kept, long ticks)
        {
            if (payload == null || payload.Length == 0)
            {
                if (Cards.Has(topicId) && !Doubt.ContainsKey(topicId))
                    Doubt[topicId] = ticks + DOUBT_MS;
                return false;
            }
            if (payload.Length > Cloud.MAX_MESSAGE)
                return false;
            object parsed = GodotJson.ParseString(GStr.FromUtf8(payload));
            if (!(parsed is GDict d) || !Whole(d.Get("ts"), 0, 4102444800))
                return false;
            GDict held = Cards.Get(topicId) as GDict ?? new GDict();
            long ts = GV.Int(d["ts"]);
            if (GV.Str(d.Get("t", "")) == "rgone")
                return TakeGone(topicId, d, held, ts, me);
            if (!held.IsEmpty() && ts == GV.Int(held["ts"]) && d.Get("sig") is string sig && sig == GV.Str(held.Get("sig", "")))
            {
                Doubt.Remove(topicId);        // the very card held, said again (its host heard its topic cleared): still open
                return false;
            }
            long known = Math.Max(GV.Int(held.Get("ts", -1L)), Gone.TryGetValue(topicId, out long gone) ? gone : -1);
            if (ts < known || (ts == known && (held.IsEmpty() || kept)))
                return false;                 // (not newer than what is known of this host: no signature check spent on it)
            bool rawOk = InWindow(ts, now, kept);
            bool netOk = Skew != 0 && InWindow(ts, unchecked(now + Skew), kept);
            if (!rawOk && !netOk && (kept || (!Off.Has(topicId) && Off.Count >= OFF_MAX)))
            {
                // The relay's kept card of a dead room: gone here, unchecked, and no word about this phone's
                // clock. Or one more card off the clock than are remembered (old cards sent again, a clock far off).
                return false;
            }
            GDict e = Entry(d, topicId, now, me, true);
            if (e.IsEmpty())
                return false;
            Took = true;
            if (ts == known && Shown(held) == Shown(e))
                return false;                 // (the same second and the same row: the same card again)
            if (!rawOk && !netOk)
                return NoteOff(topicId, unchecked(ts - now), payload, now, me, ticks);
            Off.Erase(topicId);
            bool unlisted = false;
            if (rawOk && !netOk && Skew != 0)
            {
                // A host's clock agrees with this phone's own: the correction was wrong (old cards sent again
                // can teach one while nothing is listed), and so are the rooms that were listed by it.
                Skew = 0;
                foreach (string k in Cards.Keys())
                {
                    if (ToBool(((GDict)Cards[k]).Get("net", false)))
                    {
                        Cards.Erase(k);
                        Doubt.Remove(k);
                        unlisted = true;
                    }
                }
                if (ToBool(held.Get("net", false)))
                    held = new GDict();
            }
            bool sameRoom = !held.IsEmpty() && GV.Str(held["code"]) == GV.Str(e["code"]);
            e["rank"] = sameRoom ? GV.Int(held.Get("rank", 2L)) : RankOf(topicId);
            if (held.IsEmpty() && Cards.Count >= MAX_CARDS && !MakePlace(GV.Int(e["rank"])))
                return unlisted;              // the list is full of rooms this phone knows as well
            e["net"] = !rawOk;
            e["seen"] = ticks - (kept ? GMath.Clampi(now + (rawOk ? 0 : Skew) - ts, 0, MAX_AGE_S) * 1000 : 0);
            if (sameRoom)
            {
                e["first"] = GV.Int(held.Get("first", 0L));
            }
            else
            {
                Order += 1;
                e["first"] = Order;
            }
            bool changed = unlisted || held.IsEmpty() || Shown(held) != Shown(e);
            Cards[topicId] = e;
            Doubt.Remove(topicId);
            return changed;
        }

        /// net_rooms.gd _make_place: a full list and a new room of rank `rank`: a room of a host this phone knows
        /// less well goes (the one that came last). False when there is none: the new room is not taken.
        internal bool MakePlace(long rank)
        {
            string drop = "";
            foreach (KeyValuePair<string, object> kv in Cards)
            {
                var e = (GDict)kv.Value;
                long r = GV.Int(e.Get("rank", 2L));
                if (r > rank && (drop == "" || r > RankAt(drop)
                        || (r == RankAt(drop) && GV.Int(e.Get("first", 0L)) > GV.Int(((GDict)Cards[drop]).Get("first", 0L)))))
                    drop = kv.Key;
            }
            if (drop == "")
                return false;
            Cards.Erase(drop);
            Doubt.Remove(drop);
            return true;
        }

        long RankAt(string id) => GV.Int(((GDict)Cards[id]).Get("rank", 2L));

        /// net_rooms.gd _take_gone: a closing card: its host's signature, and not older than the card held.
        bool TakeGone(string topicId, GDict d, GDict held, long ts, string me)
        {
            if (ts < GV.Int(held.Get("ts", -1L)) || ts <= (Gone.TryGetValue(topicId, out long gone) ? gone : -1) || topicId == me)
                return false;
            foreach (string k in GONE_STRINGS)
            {
                if (!(d.Get(k) is string s) || GStr.Length(s) > PK_MAX || (k == "code" && s.IndexOf('|') >= 0))
                    return false;
            }
            string pk = (string)d["pk"];
            if ((string)d["id"] != topicId || topicId != GStr.Left(GStr.Sha256Text(pk), 32)
                    || !L.VerifySigned(pk, GoneText(topicId, (string)d["code"], ts), (string)d["sig"]))
                return false;
            Took = true;
            Gone[topicId] = ts;
            if (Gone.Count > 2 * MAX_CARDS)
                Gone.Clear();
            Doubt.Remove(topicId);
            Off.Erase(topicId);
            return Cards.Erase(topicId);
        }

        /// net_rooms.gd _note_off: a signed card its host sent just now, outside the time window: remembered for
        /// the clock check (the header; never the relay's kept copy of a card, `take` drops that). True when this
        /// phone's clock turned out to be the wrong one and the rooms heard so far are listed after all.
        bool NoteOff(string topicId, long off, byte[] payload, long now, string me, long ticks)
        {
            Off[topicId] = new OffCard(off, payload, ticks);
            if (Off.Count < 2)
                return false;                 // (one host's word against this phone's clock: it may be that host's clock)
            foreach (KeyValuePair<string, object> kv in Cards)
            {
                if (!ToBool(((GDict)kv.Value).Get("net", false)))
                    return false;             // a listed room agrees with this phone's clock: those cards are the odd ones
            }
            long lo = off;
            long hi = off;
            foreach (KeyValuePair<string, object> kv in Off)
            {
                long o = ((OffCard)kv.Value).Off;
                lo = Math.Min(lo, o);
                hi = Math.Max(hi, o);
            }
            if (hi - lo > SKEW_SPREAD_S || hi == Skew)
                return false;
            Skew = hi;                        // (the newest card's)
            GDict late = Off;
            Off = new GDict();
            bool changed = false;
            foreach (KeyValuePair<string, object> kv in late)
            {
                if (Take(kv.Key, ((OffCard)kv.Value).P, now, me, false, ticks))
                    changed = true;
            }
            return changed;
        }

        /// net_rooms.gd hidden_for_time: rooms a signed card of which, sent by its host just now, is hidden because
        /// its time and this phone's clock disagree, while no listed room agrees with this phone's clock (with one
        /// that does, the hidden room's host is the one whose clock is off: nothing to say here). A dead room's
        /// kept card is never one of them.
        public long HiddenForTime() => HiddenForTime(Ticks());

        public long HiddenForTime(long ticks)
        {
            foreach (KeyValuePair<string, object> kv in Cards)
            {
                if (!ToBool(((GDict)kv.Value).Get("net", false)))
                    return 0;
            }
            long n = 0;
            foreach (KeyValuePair<string, object> kv in Off)
            {
                if (ticks - ((OffCard)kv.Value).Seen <= MAX_AGE_S * 1000 && !Cards.Has(kv.Key))
                    n += 1;
            }
            return n;
        }

        /// net_rooms.gd reset: the listening starts again (the page opened, the relay is back, REFRESH): nothing
        /// heard before counts, the relay hands over what is open now. What was learned of this phone's clock goes
        /// too: the cards the hosts send in this listening prove it again (a correction kept from before would
        /// list the dead rooms' kept cards that fit it, at every opening).
        public void Reset()
        {
            Skew = 0;
            Cards.Clear();
            Gone.Clear();
            Doubt.Clear();
            Queue.Clear();
            Waiting.Clear();
            Checked.Clear();
            Off.Clear();
        }

        /// net_rooms.gd _expire: the rooms whose time is up: no card for MAX_AGE_S, or an empty message DOUBT_MS
        /// ago that the host did not answer. True when one went.
        bool Expire(long ticks)
        {
            bool changed = false;
            foreach (string k in Cards.Keys())
            {
                var e = (GDict)Cards[k];
                if (ticks - GV.Int(e.Get("seen", ticks)) > MAX_AGE_S * 1000 || (Doubt.TryGetValue(k, out long at) && ticks >= at))
                {
                    Gone[k] = Math.Max(Gone.TryGetValue(k, out long gone) ? gone : -1, GV.Int(e["ts"]));   // (only a newer card lists this host's room again)
                    if (Gone.Count > 2 * MAX_CARDS)
                        Gone.Clear();
                    Cards.Erase(k);
                    Doubt.Remove(k);
                    changed = true;
                }
            }
            foreach (string k in Off.Keys())
            {
                if (ticks - ((OffCard)Off[k]).Seen > MAX_AGE_S * 1000)
                    Off.Erase(k);
            }
            return changed;
        }

        /// net_rooms.gd list: the rooms to show: heard within MAX_AGE_S, no blocked host. Rooms with a free place
        /// first, full ones last; among those a friend's room first, then a room of a player seen in the lobby,
        /// then the others, each in the order they came (a new room goes under the ones listed: no row moves while
        /// rooms open or cards are refreshed). size: only that team size (1, 2, 4; 0 = all); openOnly: only rooms
        /// with a free place.
        public List<GDict> List() => List(Ticks());

        public List<GDict> List(long ticks, long size = 0, bool openOnly = false)
        {
            Expire(ticks);
            var rows = new List<GDict>();
            foreach (KeyValuePair<string, object> kv in Cards)
            {
                var e = (GDict)kv.Value;
                if (!L.IsBlocked(kv.Key) && (size == 0 || GV.Int(e["size"]) == size) && !(openOnly && !Joinable(e)))
                    rows.Add(e);
            }
            rows.Sort(ListOrder);
            return rows;
        }

        // list's sort_custom as a Comparison (Godot's sort is not stable either; this order leaves no two rooms
        // alike: each room's "first" is its own).
        static readonly Comparison<GDict> ListOrder = (a, b) => ListLess(a, b) ? -1 : ListLess(b, a) ? 1 : 0;

        static bool ListLess(GDict a, GDict b)
        {
            bool aOut = IsFull(a) || ToBool(a.Get("playing", false));
            bool bOut = IsFull(b) || ToBool(b.Get("playing", false));
            if (aOut != bOut)
                return bOut;
            if (GV.Int(a.Get("rank", 2L)) != GV.Int(b.Get("rank", 2L)))
                return GV.Int(a.Get("rank", 2L)) < GV.Int(b.Get("rank", 2L));
            if (GV.Int(a.Get("first", 0L)) != GV.Int(b.Get("first", 0L)))
                return GV.Int(a.Get("first", 0L)) < GV.Int(b.Get("first", 0L));
            return CodePointLess(GV.Str(a.Get("code", "")), GV.Str(b.Get("code", "")));
        }

        /// net_rooms.gd is_full.
        public static bool IsFull(GDict e) => GV.Int(e.Get("filled", 0L)) >= GV.Int(e.Get("total", 2L));

        /// net_rooms.gd joinable: whether a listed room can be joined from here now: a free place, its match not
        /// running, its host of a version that proves its answers (SIGNS). The OPEN counts and OPEN ONLY are these.
        public static bool Joinable(GDict e) => !IsFull(e) && !ToBool(e.Get("playing", false)) && GV.Int(e.Get("sv", 1L)) >= SIGNS;

        /// net_rooms.gd count: how many rooms are listed and how many of them can be joined now (joinable):
        /// {"rooms", "open"}.
        public GDict Count() => Count(Ticks());

        public GDict Count(long ticks)
        {
            List<GDict> all = List(ticks);
            long open = 0;
            foreach (GDict e in all)
            {
                if (Joinable(e))
                    open += 1;
            }
            return new GDict { { "rooms", (long)all.Count }, { "open", open } };
        }

        /// net_rooms.gd quick_pick: QUICK JOIN's room: one with a free place and no password ({} when none), a
        /// friend's before a room of a player seen in the lobby before anyone's; among those of the first such
        /// group one by chance (`pick`, randi(): a made-up room cannot make itself the one everybody lands in).
        /// size: only that team size (0 = any).
        public GDict QuickPick() => QuickPick(Ticks());

        public GDict QuickPick(long ticks, long size = 0) => QuickPick(ticks, size, Pcg32.Global.Randi());

        public GDict QuickPick(long ticks, long size, long pick)
        {
            var fit = new List<GDict>();
            foreach (GDict e in List(ticks, size, true))
            {
                if (ToBool(e["pw"]) || GV.Int(e.Get("sv", 1L)) < SIGNS)
                    continue;
                if (fit.Count != 0 && GV.Int(e.Get("rank", 2L)) != GV.Int(fit[0].Get("rank", 2L)))
                    break;
                fit.Add(e);
            }
            if (fit.Count == 0)
                return new GDict();
            // fit[absi(pick) % fit.size()]: absi of INT64_MIN stays negative (64-bit wrap), and Godot reads a
            // negative index from the end.
            long i = unchecked(pick < 0 ? -pick : pick) % fit.Count;
            return fit[(int)(i < 0 ? i + fit.Count : i)];
        }

        /// net_rooms.gd by_code: the listed card of a room ID ({} when none): for a TYPED ID only (with_code says
        /// whether two cards carry it). A row and QUICK JOIN name their room by its host (card_of): anyone can
        /// publish a card with the ID of a listed room.
        public GDict ByCode(string code) => ByCode(code, Ticks());

        public GDict ByCode(string code, long ticks)
        {
            foreach (GDict e in List(ticks))
            {
                if (GV.Str(e["code"]) == code)
                    return e;
            }
            return new GDict();
        }

        /// net_rooms.gd with_code: how many listed cards carry the room ID `code`.
        public long WithCode(string code) => WithCode(code, Ticks());

        public long WithCode(string code, long ticks)
        {
            long n = 0;
            foreach (GDict e in List(ticks))
            {
                if (GV.Str(e["code"]) == code)
                    n += 1;
            }
            return n;
        }

        /// net_rooms.gd card_of: the listed card of the host `id` (a row's room; {} when it is gone or its host
        /// is blocked).
        public GDict CardOf(string id) => CardOf(id, Ticks());

        public GDict CardOf(string id, long ticks)
        {
            Expire(ticks);
            return id != "" && !L.IsBlocked(id) ? Cards.Get(id) as GDict ?? new GDict() : new GDict();
        }

        // --- this phone's own card -------------------------------------------------------------------------------

        /// net_rooms.gd summary: the rules in a few words for a list row (the first two of RoomRules.summary): the
        /// "rules" of this phone's card (my_fields), FIELD_MAX characters at most, as `check` takes them.
        public static string Summary(GDict rules, bool team)
        {
            List<string> parts = RoomRules.Summary(RoomRules.Sanitize(rules), team);
            return GStr.Left(string.Join(" - ", parts.GetRange(0, Math.Min(2, parts.Count))), (int)FIELD_MAX);    // (what Game.clean_text keeps)
        }

        /// net_rooms.gd my_fields: what this phone's public room card says now ({} when it hosts no public room).
        /// While the room's match runs (its host away in it or on its results: Cloud.RoomAgain) the card stays,
        /// PLAYING ("pl"), until the room opens again after it (or will not: Cloud.RoomAwayEnd clears it). Its signed
        /// "filled" is then its "total": a 1.10.x / 1.11.0 phone reads none of the extension, and a room with a free
        /// place would be open to it (listed, QUICK JOIN) while the host answers its ask with "rwait" (unknown to
        /// 1.11.0) or not at all (1.10.x: no "an"): 15 s of JOINING, then NO ROOM FOUND. FULL is never joined there.
        /// The players the room has are "pf" (under "xs"). [C#: the host's name is GameState.ProfileToShare()'s
        /// (Cloud.ShareName: the card goes to other phones, the data lane's rule 1).]
        public static GDict MyFields(Cloud cloud)
        {
            if (cloud == null)
                return new GDict();
            GDict wasRoom = cloud.RoomAgain;
            if (cloud.RoomCode == "" && GV.Truthy(wasRoom.Get("host")) && GV.Truthy(wasRoom.Get("public")))
            {
                long aSize = GV.Int(wasRoom.Get("size", 1L));
                GDict aRules = RoomRules.Sanitize(wasRoom.Get("rules", new GDict()));
                return new GDict
                {
                    { "host", cloud.ShareName() }, { "name", GV.Str(aRules.Get("name", "")) }, { "size", aSize }, { "filled", 2 * aSize },
                    { "pf", GMath.Clampi(GV.Int(wasRoom.Get("filled", 1L)), 1, 2 * aSize) }, { "total", 2 * aSize },
                    { "rules", Summary(aRules, aSize > 1) }, { "pw", GV.Str(wasRoom.Get("pin", "")) != "" }, { "code", GV.Str(wasRoom.Get("code", "")) },
                    { "rr", RoomRules.Text(aRules) }, { "pl", true },
                };
            }
            if (cloud.RoomCode == "" || !cloud.RoomPublic || !cloud.InRoom() || GV.Str(cloud.Group.Get("leader", "")) != cloud.MyId || cloud.InMatchNow())
                return new GDict();
            long size = GV.Int(cloud.Group.Get("size", 1L));
            GDict rules = RoomRules.Sanitize(cloud.RoomRules);
            long members = cloud.Group.Get("members") is List<object> m ? m.Count : 0;
            return new GDict
            {
                { "host", cloud.ShareName() }, { "name", GV.Str(rules.Get("name", "")) }, { "size", size },
                { "filled", GMath.Clampi(members, 1, 2 * size) }, { "total", 2 * size }, { "rules", Summary(rules, size > 1) },
                { "pw", cloud.RoomPin != "" }, { "code", cloud.RoomCode }, { "rr", RoomRules.Text(rules) },
            };
        }

        /// net_rooms.gd stop: stops publishing and takes the card off the relay (the room closed, the lobby is left).
        public void Stop(Cloud cloud)
        {
            if (Hosting == "" || (cloud != null && GV.Truthy(MyFields(cloud).Get("pl"))))
                return;                      // (the room's match: its card stays, PLAYING, Cloud keeps it said)
            Hosting = "";
            SentSig = "";
            ResendAt = 0;
            cloud?.PublishRoomCard(new GDict());
        }

        /// net_rooms.gd away: the app goes to the background: nobody can join while it sleeps, so the card leaves the
        /// relay; `process` publishes it again when the app is back.
        public void Away(Cloud cloud)
        {
            if (Hosting == "" || SentSig == "")
                return;
            SentSig = "";
            Every = 0.0;
            ResendAt = 0;
            cloud?.PublishRoomCard(new GDict());
        }

        /// net_rooms.gd again: the relay is back (Cloud): this phone's open room says its card again at once.
        public void Again() => Every = 0.0;

        /// net_rooms.gd cleared: this phone's own room topic was cleared (an empty message) while its room is open
        /// and listed: someone else did that. The card is said again (the same bytes), RESEND_MS after the last
        /// time at the earliest.
        public void Cleared() => Cleared(Ticks());

        public void Cleared(long ticks)
        {
            if (Hosting == "" || SentSig == "" || ResendAt != 0)
                return;
            ResendAt = Math.Max(ticks, ResentMs + RESEND_MS);
        }

        /// net_rooms.gd process: every frame from the lobby (and from Cloud while the host is away in its room's
        /// match: no lobby then): this phone's PUBLIC room's card, again every CARD_EVERY_S and at once when what it
        /// says changed; cleared once the room is closed, private or gone. Once a frame, whoever calls.
        /// [C#: "once a frame" is once a frame of Frames (Godot's Engine.get_process_frames(): the app's, Unity's
        /// Time.frameCount, which SocialLinks.Install sets); without it (a test, a tool) once a tick time. PER FRAME: Godot makes my_fields, and its text, every frame; this
        /// makes them only when what my_fields reads of Cloud changed (CardStamp: the same objects, the same card), so
        /// a frame with nothing to send allocates nothing. Godot's str(f) is GodotJson's text of it: either is only
        /// compared with itself.]
        public void Process(double delta, Cloud cloud) => Process(delta, cloud, Ticks());

        public void Process(double delta, Cloud cloud, long ticks)
        {
            long frame = Frames != null ? Frames() : ticks;
            if (cloud == null || frame == frameKey)
                return;
            frameKey = frame;
            var now = new CardStamp(cloud);
            if (stampF == null || !ReferenceEquals(stampCloud, cloud) || !now.Same(stamp))
            {
                stamp = now;
                stampCloud = cloud;
                stampF = MyFields(cloud);
                stampSig = stampF.IsEmpty() ? "" : GodotJson.Stringify(stampF);
            }
            GDict f = stampF;
            if (f.IsEmpty())
            {
                Stop(cloud);
                return;
            }
            string code = GV.Str(f["code"]);
            if (Hosting != code)
            {
                Hosting = code;
                Every = 0.0;
                SentSig = "";
            }
            Every -= delta;
            if (Every > 0.0 && stampSig == SentSig)
            {
                if (ResendAt != 0 && ticks >= ResendAt)
                {
                    ResendAt = 0;
                    ResentMs = ticks;
                    cloud.PublishRoomCard(f, true);
                }
                return;
            }
            if (cloud.PublishRoomCard(f))
            {
                Every = CARD_EVERY_S;
                SentSig = stampSig;
                ResendAt = 0;
            }
            else
                Every = 2.0;                 // offline: again soon
        }

        // process's frame (_frame: the Frames count it last ran at, or its tick time) and the card it made last, with what my_fields read
        // of the Cloud then.
        long frameKey = long.MinValue;
        CardStamp stamp;
        Cloud stampCloud;
        GDict stampF;
        string stampSig = "";

        /// What my_fields reads of Cloud, as objects: the same objects (and counts and texts) make the same card.
        /// Cloud replaces room_again and room_rules whole (room_keep, _open_room; nothing writes my_fields' keys of
        /// them in place); a GDict keeps a value's boxed object until it is set again.
        readonly struct CardStamp
        {
            readonly object again, group, leader, size, members, room, rules, name;
            readonly string code, pin, me;
            readonly bool listed, grp, inMatch, verified;
            readonly int count;

            internal CardStamp(Cloud c)
            {
                again = c.RoomAgain;
                group = c.Group;
                leader = c.Group.Get("leader");
                size = c.Group.Get("size");
                members = c.Group.Get("members");
                count = members is List<object> m ? m.Count : -1;
                room = c.Group.Get("room");
                rules = c.RoomRules;
                name = c.ProfileNameStamp();
                verified = c.ProfileVerifiedStamp();   // (ShareName's other input: the share rule)
                code = c.RoomCode;
                pin = c.RoomPin;
                me = c.MyId;
                listed = c.RoomPublic;
                grp = c.Grp.IsEmpty();
                inMatch = c.InMatchNow();
            }

            internal bool Same(in CardStamp o) =>
                ReferenceEquals(again, o.again) && ReferenceEquals(group, o.group) && ReferenceEquals(leader, o.leader)
                && ReferenceEquals(size, o.size) && ReferenceEquals(members, o.members) && count == o.count
                && ReferenceEquals(room, o.room) && ReferenceEquals(rules, o.rules) && ReferenceEquals(name, o.name)
                && verified == o.verified && code == o.code && pin == o.pin && me == o.me && listed == o.listed && grp == o.grp && inMatch == o.inMatch;
        }

        // --- Godot's helpers -------------------------------------------------------------------------------------

        // Time.get_ticks_msec(): the default of net_rooms.gd's `ticks` parameters.
        static long Ticks() => Services.Get<IClock>().TicksMs;

        // "%d" of an int: its decimal digits in the invariant culture.
        static string D(long v) => v.ToString(CultureInfo.InvariantCulture);

        // GDScript's bool(v): a bool as it is, an int or a float when it is not 0 (NaN too); Godot has no bool()
        // of anything else (net_rooms.gd only gives it its own bools and numbers).
        static bool ToBool(object v)
        {
            if (v is bool b)
                return b;
            if (GV.IsNum(v))
                return GV.Truthy(v);
            throw new InvalidOperationException("Invalid call. Nonexistent 'bool' constructor.");
        }

        // Godot's String < String: code point by code point. A C# string is UTF-16, where a character past
        // U+FFFF (two surrogates, 0xD800-0xDFFF) would sort before U+E000-U+FFFF; moving the surrogates above
        // that block gives code point order (as GodotJson's key sort does).
        static bool CodePointLess(string a, string b)
        {
            int n = Math.Min(a.Length, b.Length);
            for (int i = 0; i < n; i++)
            {
                char x = a[i], y = b[i];
                if (x == y)
                    continue;
                if (x >= 0xD800 && y >= 0xD800)
                {
                    x = (char)(x >= 0xE000 ? x - 0x800 : x + 0x2000);
                    y = (char)(y >= 0xE000 ? y - 0x800 : y + 0x2000);
                }
                return x < y;
            }
            return a.Length < b.Length;
        }
    }
}
