// The lan lane, STEP 3: Assets/WolfArena/Scripts/Net.Protocol/Lan/LanTexts.cs, ported from scripts/lobby_lan.gd on main
// (the file's last commit a99a825; Tools/ported_from/lan.txt): every word the ONLINE window's PLAY WITHOUT INTERNET tab
// shows, in one place: the guide behind its "?", the buttons, the status line and the notes (what went wrong last). The
// tab's steps are LanTab.cs, its controls UI's LobbyLan (Screens/Lan): a new way to connect changes the words here
// without touching the steps, and new steps without touching the protocol (Lan). The 21 Dec LAN fixes: the words of the
// host's ACCEPT, its waits and its answers (main a685a805's lobby_lan.gd, its last commit d3a373f1), word for word.
using WolfArena.Core;

namespace WolfArena.Net.Protocol
{
    /// <summary>The texts of PLAY WITHOUT INTERNET (lobby_lan.gd's strings, with its own formats).</summary>
    public static class LanTexts
    {
        /// <summary>GUIDE: the tab's help (the "?" beside its section title): the phone settings that most often stop a
        /// hotspot match (the 21 Dec LAN fixes). A joining phone with mobile data on sends its connection over the
        /// network with internet, and so does a VPN; the mic is best allowed before a match (SETTINGS > SOUND >
        /// VOICE CHAT > Mic test). Word for word lobby_lan.gd's.</summary>
        public const string GUIDE = "One phone: turn on hotspot. Other phone: join it and TURN MOBILE DATA OFF. VPN off on both. "
            + "Keep the phone's microphone access on and allow the mic in SETTINGS > SOUND > VOICE CHAT > Mic test "
            + "before a match. (The same Wi-Fi works too.)";

        /// <summary>RETRY_HINT: what the note of a JOIN that did not get through to the host adds (COULD_NOT_CONNECT,
        /// WENT_AWAY, InviteFailed; the 21 Dec LAN fixes): the settings GUIDE names, which most often stop one.</summary>
        public const string RETRY_HINT = " - MOBILE DATA OFF, VPN OFF, THEN TRY AGAIN";

        /// <summary>The page's title and section (lobby_friends.gd OWN_PAGES and PAGE_HEADS "local"), and the status
        /// line while this phone neither hosts nor looks.</summary>
        public const string TITLE = "PLAY WITHOUT INTERNET";

        /// <summary>build: this phone has no local address (and is not an automated run).</summary>
        public const string NOT_ON_WIFI = "NOT ON WI-FI: turn on this phone's hotspot, or join the other phone's hotspot or the same Wi-Fi.";

        /// <summary>[Unity only: gap_lan_page.txt; lobby_lan.gd has GUIDE's words behind the "?" alone] build: a VPN carries
        /// this app's connections (LanAddresses.HINT_VPN), so what it sends to the other phone goes into the VPN's tunnel.</summary>
        public const string VPN_ON = "A VPN IS ON: turn it off on this phone, or the two phones may not find each other.";

        /// <summary>[Unity only: gap_lan_page.txt] build: this phone is on a Wi-Fi, but Android sends the app's connections over
        /// mobile data (LanAddresses.HINT_MOBILE: a hotspot or Wi-Fi without internet).</summary>
        public const string MOBILE_IN_USE = "MOBILE DATA IS IN USE: turn it off on this phone, or it may not find the other one on this Wi-Fi.";

        /// <summary>build: the hint for LanAddresses' `hint` ("": none).</summary>
        public static string NetHint(string hint) =>
            hint == LanAddresses.HINT_VPN ? VPN_ON : hint == LanAddresses.HINT_MOBILE ? MOBILE_IN_USE : "";

        public const string HOST = "HOST";
        public const string JOIN = "JOIN";
        public const string CANCEL = "CANCEL";
        public const string CONNECT = "CONNECT";

        /// <summary>build: the host's answers to a guest asking (the ask row: LanAccept, LanDecline).</summary>
        public const string ACCEPT = "ACCEPT";
        public const string NO = "NO";

        /// <summary>fill: the host whose code is being typed.</summary>
        public const string PICKED = "PICKED";

        /// <summary>fill: a listed host of another version of the game (it cannot be picked).</summary>
        public const string UPDATE_NEEDED = "UPDATE NEEDED";

        /// <summary>build: JOIN's head.</summary>
        public const string GAMES_HERE = "GAMES ON THIS NETWORK";

        /// <summary>build: HOST's code before it is made.</summary>
        public const string NO_CODE = "----";

        // ---------------------------------------------------------------- the notes (what went wrong last)

        public const string COULD_NOT_HOST = "COULD NOT OPEN THE GAME HERE: TRY AGAIN";
        public const string COULD_NOT_SEEK = "COULD NOT LOOK FOR GAMES HERE: TRY AGAIN";
        public const string GAME_GONE = "THAT GAME IS GONE: TAP JOIN AGAIN";
        public const string COULD_NOT_CONNECT = "COULD NOT CONNECT" + RETRY_HINT;
        public const string WRONG_CODE = "WRONG CODE: ASK FOR IT AGAIN";
        public const string BUSY = "THAT GAME IS BUSY";
        public const string WENT_AWAY = "THE OTHER PHONE WENT AWAY" + RETRY_HINT;
        public const string OTHER_LEFT = "THE OTHER PLAYER LEFT";
        public const string CONNECTION_LOST = "CONNECTION LOST";

        /// <summary>server_api.gd PAID_ROOM_TEXT and PAID_WAIT_TEXT (local_match_why, G1): why HOST and JOIN wait: this phone
        /// sits in a paid room before its START, or that START went and its match has not begun. Word for word.</summary>
        public const string PAID_ROOM = "YOU ARE IN A PAID ROOM: LEAVE IT FIRST.";
        public const string PAID_WAIT = "YOUR PAID MATCH HAS NOT STARTED: TAP START IN THE ROOM AGAIN, OR LEAVE THE ROOM. "
            + "IF NOBODY PLAYS IT, EVERY ENTRY FEE COMES BACK BY ITSELF.";

        // ---------------------------------------------------------------- the status line

        public const string GETTING_READY = "GETTING READY...";
        public const string WAITING = "WAITING FOR THE OTHER PHONE...";
        public const string LOOKING = "LOOKING FOR GAMES...";
        public const string TAP_A_GAME = "TAP A GAME, THEN TYPE ITS CODE";

        /// <summary>line_for: HOST: a phone with another version of the game looks for games (Lan.OtherVersionLooking).</summary>
        public const string OTHER_VERSION_LOOKING = "A PHONE WITH ANOTHER VERSION IS LOOKING: BOTH PHONES NEED THE SAME UPDATE.";

        /// <summary>line_for: JOIN: every game listed is another version's.</summary>
        public const string ALL_NEED_UPDATE = "UPDATE NEEDED: BOTH PHONES NEED THE SAME VERSION OF THE GAME";

        /// <summary>[Unity only: the 21 Dec LAN fixes; lobby_lan.gd has no such line] JOIN's status line once
        /// LanTab.NOTHING_FOUND_MS went by with no game listed: what most often keeps two phones apart (another network,
        /// the other phone not on HOST, a public Wi-Fi that keeps its phones from each other).</summary>
        public const string NOTHING_FOUND = "SAME HOTSPOT? OTHER PHONE ON HOST? PUBLIC WI-FI BLOCKS PHONES: USE A HOTSPOT";

        // ---------------------------------------------------------------- the texts with a value in them

        /// <summary>HOST's code: "CODE  1234" ("----" before it is made).</summary>
        public static string CodeLine(string code) => GStr.Format("CODE  %s", code != "" ? code : NO_CODE);

        /// <summary>build: HOST's own tag beside its code (Lan.MyTag): the other player's screen names it (HostRow,
        /// CheckTag), so each player can check that the two phones are the right ones.</summary>
        public static string YourTag(string tag) => GStr.Format("YOUR TAG  #%s", tag);

        /// <summary>What a host tells the other player (`name`: this phone's profile name, `tag`: its Lan.MyTag).</summary>
        public static string Tell(string name, string tag) =>
            GStr.Format("Tell the other player this code. They tap JOIN, pick %s #%s and type it.", name, tag);

        /// <summary>build: under the code field: the tag the picked host's own screen shows (YourTag there), before this
        /// player types a code that belongs to somebody else's game of the same name.</summary>
        public static string CheckTag(string hostName, string id) => GStr.Format("CHECK: %s'S SCREEN SHOWS #%s", hostName, Cloud.FriendCode(id));

        /// <summary>The code field's placeholder for the picked host.</summary>
        public static string CodeHint(string hostName) => GStr.Format("%s'S CODE", hostName);

        /// <summary>A host JOIN lists: its name and its friend code (Cloud.friend_code of its id).</summary>
        public static string HostRow(string name, string id) => GStr.Format("%s   #%s", name, Cloud.FriendCode(id));

        /// <summary>update_text: a host of another version (its Lan.PROTOCOL `proto`, not `mine`; its version `ver`, "" when
        /// it did not say): which phone needs the update.</summary>
        public static string UpdateText(long proto, string ver, long mine) =>
            GStr.Format(proto > mine ? "NEWER GAME%s: UPDATE THIS PHONE" : "OLDER GAME%s: UPDATE THAT PHONE",
                string.IsNullOrEmpty(ver) ? "" : GStr.Format(" (%s)", ver));

        /// <summary>update_text of a listed host (Lan.Hosts).</summary>
        public static string UpdateText(GDict host, long mine) =>
            UpdateText(GV.Int(host.Get("proto", 0L)), GV.Str(host.Get("v", "")), mine);

        /// <summary>A code of the wrong length.</summary>
        public static string CodeDigits() => GStr.Format("THE CODE HAS %d DIGITS", Lan.CODE_DIGITS);

        /// <summary>_on_pair_failed's name for a host that said no before this phone knew its name.</summary>
        public const string THE_HOST = "THE HOST";

        /// <summary>_on_pair_failed: the host refused this phone's JOIN ("code" wrong, "busy", "declined": its player said
        /// NO, "slow": it did not answer in time, "locked": LockedOut; anything else: gone), or "port": a HOST that waited
        /// for the key could not open here (COULD_NOT_HOST; LanTab says COULD_NOT_SEEK for a JOIN), or "version": the host
        /// is another version of the game (Unity only: gap_lan_page.txt; LanTab says which phone needs the update when the
        /// host told its version). `hostName`: the host that said no (Lan.RefusedBy, else THE_HOST).</summary>
        public static string PairFailed(string why, string hostName = THE_HOST) =>
            why == "code" ? WRONG_CODE
            : why == "busy" ? BUSY
            : why == "declined" ? GStr.Format("%s SAID NO", hostName)
            : why == "slow" ? GStr.Format("%s DID NOT ACCEPT IN TIME: TRY AGAIN", hostName)
            : why == "locked" ? LockedOut()
            : why == "port" ? COULD_NOT_HOST
            : why == "version" ? ALL_NEED_UPDATE
            : WENT_AWAY;

        /// <summary>[Unity only: the 21 Dec LAN fixes; lobby_lan.gd says THAT GAME IS BUSY there] The host checks no try
        /// for Lan.LOCK_MS after Lan.MAX_TRIES wrong codes (and shows a new code): it answers "locked", and the guest
        /// waits, then asks for the new code.</summary>
        public static string LockedOut() => GStr.Format("TOO MANY WRONG CODES: WAIT %d S, ASK FOR THE NEW CODE", Lan.LOCK_MS / 1000);

        // ---------------------------------------------------------------- the host's ACCEPT (main's lobby_lan.gd)

        /// <summary>build: the guest asking to play (the ask row's LanAsk): its name and tag (Cloud.friend_code of its id,
        /// the tag its own screen shows).</summary>
        public static string Asks(string name, string id) => GStr.Format("%s  #%s WANTS TO PLAY", name, Cloud.FriendCode(id));

        /// <summary>The guest paired with `who` (the host) waits for its player's ACCEPT, showing this phone's tag.</summary>
        public static string WaitingAccept(string who, string tag) => GStr.Format("WAITING FOR %s TO ACCEPT...  YOUR TAG #%s", who, tag);

        /// <summary>HOST: a guest asks; NO by itself in `seconds` (Lan.AskLeftS).</summary>
        public static string AcceptOrNo(long seconds) => GStr.Format("ACCEPT OR NO? NO BY ITSELF IN %d S", seconds);

        /// <summary>HOST: MAX_TRIES wrong codes made a new code; no try is checked for `seconds` more (Lan.LockLeftS).</summary>
        public static string Locked(long seconds) => GStr.Format("SOMEONE TYPED A WRONG CODE %d TIMES. NEW CODE BELOW; NEW TRIES IN %d S. "
            + "IF IT KEEPS HAPPENING, USE A PHONE'S HOTSPOT", Lan.MAX_TRIES, seconds);

        /// <summary>_on_ask_changed: HOST: the guest asking was not answered in time.</summary>
        public static string NoAnswerInTime(string who) => GStr.Format("NO ANSWER IN TIME: %s CAN ASK AGAIN", who);

        /// <summary>_on_ask_changed: HOST: the guest asking gave up.</summary>
        public static string StoppedAsking(string who) => GStr.Format("%s STOPPED ASKING", who);

        /// <summary>_on_invite_failed: the session never got going with `who`.</summary>
        public static string InviteFailed(string who) => GStr.Format("%s COULD NOT BE REACHED", who) + RETRY_HINT;

        /// <summary>_on_ended: the session with the other phone ended ("left", or anything else: lost).</summary>
        public static string Ended(string reason) => reason == "left" ? OTHER_LEFT : CONNECTION_LOST;

        /// <summary>The guest paired with `who` (the host), the match not started yet.</summary>
        public static string Connecting(string who) => GStr.Format("CONNECTING TO %s...", who);

        /// <summary>The host paired with `who` (the guest), the match not started yet.</summary>
        public static string Joining(string who) => GStr.Format("%s IS JOINING...", who);
    }
}
