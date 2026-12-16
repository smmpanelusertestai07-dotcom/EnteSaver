// The lan lane, STEP 3: Assets/WolfArena/Scripts/Net.Protocol/Lan/LanTexts.cs, ported from scripts/lobby_lan.gd on main
// (the file's last commit a99a825; Tools/ported_from/lan.txt): every word the ONLINE window's PLAY WITHOUT INTERNET tab
// shows, in one place: the guide behind its "?", the buttons, the status line and the notes (what went wrong last). The
// tab's steps are LanTab.cs, its controls UI's LobbyLan (Screens/Lan): a new way to connect changes the words here
// without touching the steps, and new steps without touching the protocol (Lan).
using WolfArena.Core;

namespace WolfArena.Net.Protocol
{
    /// <summary>The texts of PLAY WITHOUT INTERNET (lobby_lan.gd's strings, with its own formats).</summary>
    public static class LanTexts
    {
        /// <summary>GUIDE: the tab's help (the "?" beside its section title).</summary>
        public const string GUIDE = "One phone: turn on hotspot. Other phone: join it. Mobile data can stay off. (Both on the same Wi-Fi works too.)";

        /// <summary>The page's title and section (lobby_friends.gd OWN_PAGES and PAGE_HEADS "local"), and the status
        /// line while this phone neither hosts nor looks.</summary>
        public const string TITLE = "PLAY WITHOUT INTERNET";

        /// <summary>build: this phone has no local address (and is not an automated run).</summary>
        public const string NOT_ON_WIFI = "NOT ON WI-FI: turn on this phone's hotspot, or join the other phone's hotspot or the same Wi-Fi.";

        public const string HOST = "HOST";
        public const string JOIN = "JOIN";
        public const string CANCEL = "CANCEL";
        public const string CONNECT = "CONNECT";

        /// <summary>fill: the host whose code is being typed.</summary>
        public const string PICKED = "PICKED";

        /// <summary>build: JOIN's head.</summary>
        public const string GAMES_HERE = "GAMES ON THIS NETWORK";

        /// <summary>build: HOST's code before it is made.</summary>
        public const string NO_CODE = "----";

        // ---------------------------------------------------------------- the notes (what went wrong last)

        public const string COULD_NOT_HOST = "COULD NOT OPEN THE GAME HERE: TRY AGAIN";
        public const string COULD_NOT_SEEK = "COULD NOT LOOK FOR GAMES HERE: TRY AGAIN";
        public const string GAME_GONE = "THAT GAME IS GONE: TAP JOIN AGAIN";
        public const string COULD_NOT_CONNECT = "COULD NOT CONNECT: TRY AGAIN";
        public const string WRONG_CODE = "WRONG CODE: ASK FOR IT AGAIN";
        public const string BUSY = "THAT GAME IS BUSY";
        public const string WENT_AWAY = "THE OTHER PHONE WENT AWAY";
        public const string OTHER_LEFT = "THE OTHER PLAYER LEFT";
        public const string CONNECTION_LOST = "CONNECTION LOST";

        // ---------------------------------------------------------------- the status line

        public const string GETTING_READY = "GETTING READY...";
        public const string WAITING = "WAITING FOR THE OTHER PHONE...";
        public const string LOOKING = "LOOKING FOR GAMES...";
        public const string TAP_A_GAME = "TAP A GAME, THEN TYPE ITS CODE";

        // ---------------------------------------------------------------- the texts with a value in them

        /// <summary>HOST's code: "CODE  1234" ("----" before it is made).</summary>
        public static string CodeLine(string code) => GStr.Format("CODE  %s", code != "" ? code : NO_CODE);

        /// <summary>What a host tells the other player (`name`: this phone's profile name).</summary>
        public static string Tell(string name) => GStr.Format("Tell the other player this code. They tap JOIN, pick %s and type it.", name);

        /// <summary>The code field's placeholder for the picked host.</summary>
        public static string CodeHint(string hostName) => GStr.Format("%s'S CODE", hostName);

        /// <summary>A host JOIN lists: its name and its friend code (Cloud.friend_code of its id).</summary>
        public static string HostRow(string name, string id) => GStr.Format("%s   #%s", name, Cloud.FriendCode(id));

        /// <summary>A code of the wrong length.</summary>
        public static string CodeDigits() => GStr.Format("THE CODE HAS %d DIGITS", Lan.CODE_DIGITS);

        /// <summary>_on_pair_failed: the host refused this phone's JOIN ("code" wrong, "busy"; anything else: gone).</summary>
        public static string PairFailed(string why) => why == "code" ? WRONG_CODE : why == "busy" ? BUSY : WENT_AWAY;

        /// <summary>_on_invite_failed: the session never got going with `who`.</summary>
        public static string InviteFailed(string who) => GStr.Format("%s COULD NOT BE REACHED", who);

        /// <summary>_on_ended: the session with the other phone ended ("left", or anything else: lost).</summary>
        public static string Ended(string reason) => reason == "left" ? OTHER_LEFT : CONNECTION_LOST;

        /// <summary>The guest paired with `who` (the host), the match not started yet.</summary>
        public static string Connecting(string who) => GStr.Format("CONNECTING TO %s...", who);

        /// <summary>The host paired with `who` (the guest), the match not started yet.</summary>
        public static string Joining(string who) => GStr.Format("%s IS JOINING...", who);
    }
}
