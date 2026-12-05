// Social lane: Assets/WolfArena/Scripts/Net.Protocol/Rooms/NetRooms.cs, assembly WolfArena.Net.Protocol (engine-free).
// Ported from the Godot game at the pin 19eeff1: scripts/net_rooms.gd (Tools/ported_from/social.txt).
// Ported so far: the constants and the time and number rules (fresh, _in_window, _whole) and gone_text. The rest
// of net_rooms.gd (the card texts and JSON, check, the list, QUICK JOIN, this phone's own card) needs code other
// lanes have not filled yet: WolfArena.Core's GDict / GV / GodotJson / GStr and Core.Rules' RoomRules
// (foundation), Cloud's fields, is_room_code, verify_signed and Core.Crypto (relay), GameState's friends,
// blocks and name cleaning (data). It comes in the next commits of the social lane.
using System.Globalization;
using System.Runtime.CompilerServices;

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
    // What it shows anyone online: the room's name, its host's name and its code (the Privacy Notice
    // says so); the password never leaves the host's phone (only whether there is one).

    /// scripts/net_rooms.gd (class_name NetRooms): the public custom rooms' live list and this phone's own
    /// room card. GDScript ints are long here and its floats double (PLAN 2.9), so the constants compare and
    /// add with unix times and tick clocks without a cast.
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
        public const long SIGNS = 2;                   // "sv": this version's host signs its room answers and messages
        public const long CHECKS_PER_FRAME = 4;        // signature checks a frame (pump)
        public const long HOST_GAP_MS = 400;           // ... and one per host in this time (its newest card waits meanwhile)
        public const long DOUBT_MS = 2500;             // an empty message: the room goes this much later unless its host says it again
        public const long RESEND_MS = 1000;            // this phone's card cleared by someone else: said again, at most this often
        public const long OFF_MAX = 8;                 // signed cards outside the time window that are remembered (the clock)
        public const long SKEW_SPREAD_S = 150;         // ... their clocks agree when they are this close

        /// net_rooms.gd gone_text: the signed text of a closing card. (GDScript's "%d" of an int is its plain
        /// decimal digits, a "-" before a negative one: the invariant culture's, whatever the phone's language.)
        public static string GoneText(string id, string code, long ts) =>
            "rgone|" + id + "|" + code + "|" + ts.ToString(CultureInfo.InvariantCulture);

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
            return f == System.Math.Floor(f) && f >= lo && f <= hi;
        }

        /// net_rooms.gd fresh: whether a card's time is one this phone's clock takes for current: at most
        /// MAX_AGE_S old, at most FUTURE_S ahead. (Godot's ints wrap at 64 bits, as C#'s unchecked longs do.)
        public static bool Fresh(long ts, long now) => ts <= unchecked(now + FUTURE_S) && unchecked(now - ts) <= MAX_AGE_S;

        /// net_rooms.gd _in_window: the time window of `take`: a kept card MAX_AGE_S, one sent just now
        /// LIVE_AGE_S behind `now` at most.
        internal static bool InWindow(long ts, long now, bool kept) =>
            ts <= unchecked(now + FUTURE_S) && unchecked(now - ts) <= (kept ? MAX_AGE_S : LIVE_AGE_S);
    }
}
