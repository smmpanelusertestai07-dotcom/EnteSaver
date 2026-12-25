// Assembly WolfArena.Server (engine-free). The CUSTOM ROOM screens' words, numbers and decisions, ported from the Godot
// game's scripts/room_list.gd, room_create.gd, room_details.gd, room_page.gd and the room parts of lobby_friends.gd
// (join_public, join_paid, room_tapped, join_by_id, create_room, _create_paid): everything a test can hold without
// an engine, so the UI lane's pages (UI/Screens/Rooms) only draw it. Money texts are Godot's, letter for letter.
// Rooms here are the Godot game's dictionaries (GDict): a NetRooms card ({code, name, host, id, size, filled, total,
// rules, pw, sv, playing, ...}) or a PAID CUSTOM card (ServerApi.CleanCard: {tid, code, name, host, host_name, size,
// fee, paid, total, pw, rules, created}).
using System;
using System.Collections.Generic;
using System.Globalization;
using WolfArena.Core;
using WolfArena.Core.Rules;

namespace WolfArena.Server
{
    /// <summary>What a tap on a room (or a typed ID, or JOIN) comes to: said as a note, or a password asked, or the join.</summary>
    public enum RoomTapKind
    {
        /// <summary>A note says why nothing is joined (RoomTap.Note).</summary>
        Note,
        /// <summary>The room's password is asked first.</summary>
        AskPin,
        /// <summary>The room is joined now (no password).</summary>
        Join,
        /// <summary>A paid room's NOT ENOUGH COINS (RoomTap.Need coins).</summary>
        NotEnough,
        /// <summary>Paid rooms are closed (NOT AVAILABLE RIGHT NOW and why).</summary>
        Closed,
        /// <summary>A paid room's host has no room card on the list: it is looked for a moment longer (RoomsFlow.HOST_WAIT_MS), then
        /// waited for (HOST_BACK_MS), then RoomTap.Note says what to do. Nothing is joined or paid before it is there.</summary>
        NoHost,
    }

    /// <summary>One decision of RoomTexts.Tap / JoinById / JoinPaid.</summary>
    public readonly struct RoomTap
    {
        public readonly RoomTapKind Kind;
        public readonly string Note;
        public readonly long Need;
        /// <summary>JoinPaid: its host has no room card on the list (JOIN goes with what was typed, or with nothing).</summary>
        public readonly bool Maybe;

        public RoomTap(RoomTapKind kind, string note = "", long need = 0, bool maybe = false)
        {
            Kind = kind;
            Note = note;
            Need = need;
            Maybe = maybe;
        }
    }

    /// <summary>The room's place on the room page: what the page's status line says (RoomPage.status).</summary>
    public readonly struct RoomStatus
    {
        public readonly bool Ok;
        public readonly string Text;

        public RoomStatus(bool ok, string text)
        {
            Ok = ok;
            Text = text;
        }
    }

    /// <summary>What RoomTexts.Status reads of the room this phone is in (the UI lane fills it from Cloud's group).</summary>
    public sealed class RoomFacts
    {
        public bool InRoom;
        public bool Host;
        public long Size = 1;
        public long Members;
        /// <summary>Members on side 0 and side 1 (a member's "team", clamped to 0 .. 1).</summary>
        public long Blue, Orange;
        /// <summary>A match is starting (a session, a multi session, an outgoing ask, the group "in_match").</summary>
        public bool Starting;
        public bool Online = true;
        /// <summary>SOLO: the player who joined with the password (Cloud.room_guest) is there.</summary>
        public bool GuestThere;
        /// <summary>NetGroup.plan(members, size) for a DUO / SQUAD room ("match", "search", or the words it says).</summary>
        public string Plan = "match";
        /// <summary>Not in the Godot game (Tools/ported_from/gap_away.txt): the host is in another app now, as he said himself, or he
        /// may be (nothing is heard of him since this phone has a line again).</summary>
        public bool HostAway, HostMayBeAway;
        /// <summary>.. and the other players who are, or may be, by name.</summary>
        public List<string> Away = new List<string>();
        /// <summary>A paid room before its START (gap_away.txt): START puts every player's fee into the match, so it waits for the players
        /// who are away.</summary>
        public bool FeesWait;
    }

    public static class RoomTexts
    {
        /// <summary>NetRooms.SIGNS: a host of an older version (sv below it) cannot be joined from here (the UI tests hold the two alike).</summary>
        public const long SIGNS = 3;

        public const string MAP_NAME = "CARGO CAGE";
        public const string MODE_NAME = "LONE WOLF";
        public const long LIST_MAX = 60;                 // NetRooms.LIST_MAX
        public const string RULES_ELLIPSIS = "…";
        public const long RULES_LINE_MAX = 96;           // a card's typed rules on its RULES line (room_list.gd RULES_LINE_MAX)
        public const long RULES_TEXT_MAX = 300;          // room_details.gd RULES_TEXT_MAX
        public const long TAP_GUARD_MS = 350;            // lobby_friends.gd TAP_GUARD_MS
        public const long LOOK_MS = 2000;                // room_list.gd LOOK_MS
        public const long REFRESH_S = 10;                // room_list.gd REFRESH_S
        public const long PAID_POLL_MS = 20000;          // room_list.gd PAID_POLL_MS
        public const long POLL_S = 8;                    // room_details.gd POLL_S

        /// <summary>room_list.gd SIZE_TABS: the team-size filter.</summary>
        public static readonly IReadOnlyList<KeyValuePair<long, string>> SIZE_TABS = new[]
        {
            new KeyValuePair<long, string>(0, "ALL TEAM SIZES"), new KeyValuePair<long, string>(1, "SOLO"),
            new KeyValuePair<long, string>(2, "DUO"), new KeyValuePair<long, string>(4, "SQUAD"),
        };

        /// <summary>room_list.gd SIZE_WORD.get(size, "") .</summary>
        public static string SizeWord(long size) => size == 1 ? "SOLO" : size == 2 ? "DUO" : size == 4 ? "SQUAD" : "";

        // ---------------------------------------------------------------- the list page

        /// <summary>lobby_friends.gd PAGE_HELP["rooms"].</summary>
        public const string FREE_HELP = FREE_HELP_ROOMS + " Rooms with an entry fee are on the PAID CUSTOM tab.";

        /// <summary>FREE_HELP up to its last sentence: the free list's guide while the paid rooms are hidden (PaidShown false: the
        /// PAID CUSTOM tab that sentence names is not there).</summary>
        public const string FREE_HELP_ROOMS = "The free rooms open right now, live: a new room shows at once, a closed one goes. Tap one to join it (a password is asked only when it has a padlock), type a room ID, or tap ANY OPEN ROOM for one with a free place and no password. The tabs on the left show one team size.";

        /// <summary>The free list's guide: FREE_HELP, without its PAID CUSTOM sentence while the paid rooms are hidden.</summary>
        public static string FreeHelp(bool paidShown) => paidShown ? FREE_HELP : FREE_HELP_ROOMS;

        /// <summary>The paid rooms' create call (ServerApi.CreateChallenge): the call PaidCallsOn asks ServerConfig.MaySend about.</summary>
        public const string PAID_PATH = "/v1/t/create";

        /// <summary>
        /// Whether this build may make the paid rooms' calls to the server at `baseUrl` (ServerConfig.MaySend for PAID_PATH): to a
        /// test server always (the mock, the Editor's and dotnet's DeadUrl), to the live server only once LiveWrites is on. A
        /// player build talks to the live server (ServerApi.BaseUrl), so its paid rooms stay hidden while LiveWrites is off.
        /// </summary>
        public static bool PaidCallsOn(string baseUrl) => ServerConfig.MaySend("POST", PAID_PATH, baseUrl);

        /// <summary>
        /// Not as Godot (the owner's rule W03, Unity only: a money part that is switched off is HIDDEN, not greyed; Godot shows the
        /// PAID CUSTOM tab always and greys CREATE PAID). The paid rooms (the PAID CUSTOM tab, CREATE PAID, a paid room's ENTRY FEE
        /// and NOT ENOUGH COINS, its chip on the room page, the paid invites, COINS' PAID CUSTOM shortcut) show only while the
        /// server's paid switch is on (ServerApi.Feature("paid"): `featureOn`) and this build may make the paid calls
        /// (PaidCallsOn: `callsOn`). A maintenance does not hide them: the PAID list says why, only CREATE PAID goes.
        /// </summary>
        public static bool PaidShown(bool featureOn, bool callsOn) => featureOn && callsOn;

        /// <summary>room_list.gd PAID_HELP.</summary>
        public const string PAID_HELP = "PAID CUSTOM rooms ask an ENTRY FEE in coins from every player, the host too: the winners share the PRIZE POOL as diamonds, which can be withdrawn. Every fee comes back if the match does not start or has no winner. VIEW DETAILS shows everything about a room before you join. Free rooms are on the CUSTOM ROOM tab.";

        /// <summary>lobby_friends.gd PAGE_HELP["room"]: the create page's guide.</summary>
        public const string CREATE_HELP = "A new room is PUBLIC: listed for every player online, with a padlock when it has a password. Pick the ROOM TYPE PRIVATE for a room that is not listed, joined with its ID and password only. The host picks SOLO, DUO or SQUAD; players take the places they tap. Only the host starts, empty places stay empty.";

        static string N(long n) => n.ToString(CultureInfo.InvariantCulture);

        /// <summary>A side tab's caption: "DUO  3" with the number of rooms it would list, the word alone for none.</summary>
        public static string TabText(string word, long n) => n > 0 ? word + "  " + N(n) : word;

        /// <summary>net_rooms.gd is_full for a card.</summary>
        public static bool IsFull(GDict e) => GV.Int(e.Get("filled", 0L)) >= GV.Int(e.Get("total", 2L));

        static bool Playing(GDict e) => GV.Truthy(e.Get("playing", false));

        /// <summary>net_rooms.gd joinable.</summary>
        public static bool Joinable(GDict e) => !IsFull(e) && !Playing(e) && GV.Int(e.Get("sv", 1L)) >= SIGNS;

        /// <summary>RoomList.count_text: "3 OPEN  ·  1 FULL  ·  1 PLAYING" ("" when the list is empty).</summary>
        public static string CountText(IList<GDict> all)
        {
            if (all == null || all.Count == 0)
                return "";
            long open = 0, full = 0, play = 0;
            foreach (GDict e in all)
            {
                if (Joinable(e)) open++;
                if (IsFull(e)) full++;
                if (Playing(e) && !IsFull(e)) play++;
            }
            var parts = new List<string> { N(open) + " OPEN" };
            if (full > 0)
                parts.Add(N(full) + " FULL");
            if (play > 0)
                parts.Add(N(play) + " PLAYING");
            return string.Join("  ·  ", parts);
        }

        /// <summary>RoomList.fill_paid's head count: "%d OPEN" of the open challenges with a free place ("" for none).</summary>
        public static string PaidCountText(IList<object> all)
        {
            if (all == null || all.Count == 0)
                return "";
            return N(PaidOpen(all)) + " OPEN";
        }

        /// <summary>The challenges of `list` with a free place.</summary>
        public static long PaidOpen(IList<object> list)
        {
            long n = 0;
            foreach (object o in list)
                if (o is GDict c && !PaidFull(c))
                    n++;
            return n;
        }

        /// <summary>A paid card with every place paid for.</summary>
        public static bool PaidFull(GDict c) => GV.Int(c.Get("paid", 0L)) >= GV.Int(c.Get("total", 2L));

        /// <summary>RoomList.empty: the free list's empty state. `sub` is the line under it ("" for none: CONNECTING, LOOKING).
        /// Not as Godot, whose list says CONNECTING... for as long as the phone is offline: here it says `offline`, what the phone
        /// waits for (Cloud.OfflineLine: CONNECTING... while it really connects, then why it cannot).</summary>
        public static string EmptyText(bool online, bool look, bool filtered, long size, bool openOnly, out string sub, string offline = "CONNECTING...")
        {
            string word = size == 0 ? "ROOMS" : SizeWord(size) + " ROOMS";
            string text = !online ? offline : "NO " + (openOnly || !filtered ? "OPEN " : "") + word + " RIGHT NOW";
            if (online && look)
                text = "LOOKING FOR ROOMS...";
            sub = "";
            if (!online || look)
                return text;
            sub = filtered ? "SEE ALL ROOMS, OR CREATE YOURS" : "CREATE ONE: IT IS LISTED HERE FOR EVERY PLAYER ONLINE";
            return text;
        }

        /// <summary>The PAID list on a phone the server makes no account for on this network today (ServerApi.CROWDED_TEXT, under it).</summary>
        public const string PAID_NO_ACCOUNT = "NO PAID ROOMS ON THIS PHONE YET";

        /// <summary>RoomList.paid_empty: SERVER NOT REACHABLE, or none; `sub` the line under it. serverFull: the server made no
        /// account for this phone, and serverFullText says why (ServerApi.NoAccount, NoAccountText).</summary>
        public static string PaidEmptyText(bool reach, bool listNotEmpty, bool serverFull, string serverFullText, bool filtered, out string sub, out bool canCreate)
        {
            string text = reach || listNotEmpty ? "NO PAID ROOMS RIGHT NOW" : ServerApi.NO_ANSWER;
            if (serverFull)
                text = serverFullText == ServerApi.CROWDED_TEXT ? PAID_NO_ACCOUNT : ServerApi.ErrText("server_full");
            if (serverFull)
                sub = serverFullText;
            else if (text == ServerApi.NO_ANSWER)
                sub = "PAID CUSTOM NEEDS THE GAME'S SERVER: FREE ROOMS STILL WORK ON THE CUSTOM ROOM TAB";
            else
                sub = filtered ? "SEE ALL TEAM SIZES, OR CREATE YOURS" : "CREATE ONE: EVERY PLAYER ONLINE SEES IT HERE";
            canCreate = text != ServerApi.NO_ANSWER && !serverFull;
            return text;
        }

        /// <summary>RoomList.paid_closed's line under the closed strip.</summary>
        public static string PaidClosedSub(string why) =>
            (GStr.ToUpper(why ?? "").Contains("FREE ROOMS") ? "" : "FREE ROOMS STILL WORK ON THE CUSTOM ROOM TAB. ") + "YOUR COINS AND DIAMONDS ARE SAFE.";

        /// <summary>"+ n MORE ROOMS: ..." under a list cut at LIST_MAX.</summary>
        public static string MoreText(long more) =>
            "+ " + N(more) + " MORE ROOM" + (more == 1 ? "" : "S") + ": PICK A TEAM SIZE OR OPEN ONLY TO NARROW THE LIST";

        /// <summary>The line under the rows when rooms are hidden because this phone's clock is wrong (RoomsClock).</summary>
        public static string ClockText(long hidden) =>
            N(hidden) + " ROOM" + (hidden == 1 ? "" : "S") + " NOT SHOWN: " + (hidden == 1 ? "ITS" : "THEIR")
            + " TIME AND THIS PHONE'S DO NOT AGREE. CHECK THAT THIS PHONE'S DATE AND TIME ARE SET TO AUTOMATIC";

        /// <summary>RoomList.digits: only the digits of a text (a pasted "ROOM 123 456" is 123456).</summary>
        public static string Digits(string t)
        {
            var sb = new System.Text.StringBuilder();
            foreach (char ch in t ?? "")
                if (ch >= '0' && ch <= '9')
                    sb.Append(ch);
            return sb.ToString();
        }

        public const string NOTHING_TO_PASTE = "NOTHING TO PASTE: COPY A 6-DIGIT ROOM ID FIRST";
        public const string ENTER_ID = "ENTER THE 6-DIGIT ROOM ID";
        public const string NO_QUICK_ROOM = "NO OPEN ROOM WITHOUT A PASSWORD RIGHT NOW: CREATE ONE";

        /// <summary>RoomList.rules_line: a paid card's rules in one line: the create page's settings read back
        /// (RoomRules.summary, here Lines), else the text as it came (cut at a word, "…" past RULES_LINE_MAX), "" for none.</summary>
        public static string RulesLine(GDict card)
        {
            GDict r = ServerApi.CardRules(card);
            if (!r.IsEmpty())
                return string.Join("  ·  ", RoomRules.Lines(r, GV.Int(card.Get("size", 1L)) > 1));
            return GStr.ToUpper(ServerApi.CutWords(ServerApi.CleanText(card.Get("rules", ""), RULES_LINE_MAX * 2), RULES_LINE_MAX));
        }

        // ---------------------------------------------------------------- tapping a room (lobby_friends.gd)

        /// <summary>lobby_friends.gd room_tapped: what a tap on a listed room comes to. `live`: the newest card of the
        /// row's host (null / empty: gone); `withCode`: how many listed cards carry the ID (typed IDs); `movedAgoMs`: how
        /// long ago the rows moved; `typed`: the ID was typed; `sheet`: JOIN of the room's VIEW DETAILS.</summary>
        public static RoomTap Tap(string code, GDict live, bool typed, long withCode, long movedAgoMs, bool sheet)
        {
            if (live == null || live.IsEmpty() || GV.Str(live.Get("code", "")) != code)
                return new RoomTap(RoomTapKind.Note, "ROOM " + code + " JUST CLOSED");
            if (typed && withCode > 1)
                return new RoomTap(RoomTapKind.Note, "MORE THAN ONE ROOM SAYS ID " + code + ": TAP THE ONE YOU MEAN IN THE LIST");
            if (!typed && !sheet && movedAgoMs < TAP_GUARD_MS)
                return new RoomTap(RoomTapKind.Note, "THE LIST JUST MOVED: TAP THE ROOM AGAIN");
            if (IsFull(live))
                return new RoomTap(RoomTapKind.Note, "ROOM " + code + " IS FULL");
            if (Playing(live))
                return new RoomTap(RoomTapKind.Note, "ROOM " + code + " IS PLAYING A MATCH: JOIN IT WHEN THE MATCH ENDS");
            if (GV.Int(live.Get("sv", 1L)) < SIGNS)
                return new RoomTap(RoomTapKind.Note, OldHost(code));
            if (GV.Truthy(live.Get("pw", false)))
                return new RoomTap(RoomTapKind.AskPin);
            return new RoomTap(RoomTapKind.Join);
        }

        /// <summary>lobby_friends.gd join_by_id: a code that is not 6 characters says so; a listed room (`listed`, the hub's
        /// card of the ID, empty when none) is tapped as typed (room_tapped(e, true): full, playing, old version and
        /// password are checked). Not as Godot, which asks for a password then (Tools/ported_from/gap_away.txt): an ID that is not
        /// listed is joined as it is. A room is off the list too while its host is in another app, and only the room itself knows
        /// whether it has a password (HasPassword).</summary>
        public static RoomTap JoinById(string code, GDict listed, long withCode = 1)
        {
            if ((code ?? "").Length != 6)
                return new RoomTap(RoomTapKind.Note, ENTER_ID);
            if (listed != null && !listed.IsEmpty())
                return Tap(code, listed, true, withCode, 0, false);
            return new RoomTap(RoomTapKind.Join);
        }

        /// <summary>The host's app signs no answers (a card below SIGNS): it has to update before anybody joins it from here.</summary>
        public static string OldHost(string code) => "ROOM " + code + ": ITS HOST MUST UPDATE THE GAME FIRST (AN OLDER VERSION)";

        /// <summary>Not in Godot: a paid room whose host is not there to let a player in (no room card of it on the list): he sends its ID in
        /// another app, most of the time. The popup that waits for him over the page, and what the page says once it waited in vain.</summary>
        public const string NO_HOST = "THE HOST MAY BE IN ANOTHER APP: ASK THEM TO OPEN THE GAME, THEN TAP JOIN AGAIN.";
        public const string HOST_WAIT_TITLE = "WAITING FOR THE HOST TO COME BACK";
        public const string HOST_WAIT_TEXT = "The host may be in another app. Ask them to open the game: you go on by yourself when they are back. No coins are taken before that.";

        /// <summary>lobby_friends.gd join_paid: JOIN on a PAID CUSTOM card. closedWhy: ServerApi.ClosedWhy("paid");
        /// short: LobbyCoins.short_of(fee) (the coins and diamonds known not to cover it); alreadyPaid: this phone's
        /// paid challenge is this card's; hostCard: the host's listed room card (null when this phone has none).
        /// Not as Godot (which pays the fee, asks for 15 s in vain and has it back later: Tools/ported_from/gap_money.txt): a
        /// paid room is always PUBLIC, so a host who can let a player in has a card, and without one nothing is paid (NoHost),
        /// said before the coins (nobody buys coins for a room nobody is in). A fee paid already is not asked for again: the
        /// room is joined as it is.</summary>
        public static RoomTap JoinPaid(GDict pc, string closedWhy, bool short_, bool alreadyPaid, GDict hostCard)
        {
            string code = GV.Str(pc.Get("code", ""));
            if (!string.IsNullOrEmpty(closedWhy))
                return new RoomTap(RoomTapKind.Closed);
            if (PaidFull(pc))
                return new RoomTap(RoomTapKind.Note, "ROOM " + code + " IS FULL");
            GDict card = hostCard != null && GV.Str(hostCard.Get("code", "")) == code ? hostCard : null;
            if (card == null && !alreadyPaid)
                return new RoomTap(RoomTapKind.NoHost, NO_HOST);
            if (short_ && !alreadyPaid)
                return new RoomTap(RoomTapKind.NotEnough, "", GV.Int(pc.Get("fee", 0L)));
            if (card != null && GV.Int(card.Get("sv", 1L)) < SIGNS)
                return new RoomTap(RoomTapKind.Note, OldHost(code));
            if (GV.Truthy(pc.Get("pw", false)) || (card != null && GV.Truthy(card.Get("pw", false))))
                return new RoomTap(RoomTapKind.AskPin, "", 0, card == null);
            return new RoomTap(RoomTapKind.Join);
        }

        /// <summary>The room password question's JOIN: a password of 4 or more digits goes, or an empty one when `maybe`.</summary>
        public static bool PinOk(string pin, bool maybe) => (pin ?? "").Length >= 4 || (maybe && (pin ?? "") == "");

        /// <summary>The room's answer to a join that brought no password (not in Godot, which calls it a wrong one), and the button that
        /// asks for it; after one that was wrong: TRY_PASSWORD.</summary>
        public static string HasPassword(string code) => "ROOM " + code + " HAS A PASSWORD: ASK ITS HOST";

        public const string TYPE_PASSWORD = "TYPE THE PASSWORD";
        public const string TRY_PASSWORD = "TRY ANOTHER PASSWORD";

        /// <summary>The password popup's first line.</summary>
        public static string PinHead(string roomName, string code) => roomName != "" ? roomName + "  ·  ID " + code : "ROOM ID " + code;

        public const string PIN_MAYBE = "This room is not on the list: a private room needs its password.";

        public static string LookingAt(string code) => "LOOKING AT ROOM " + code + "...";

        public const string PAYING = "PAYING THE ENTRY FEE...";
        public const string CREATING_PAID = "CREATING THE PAID ROOM...";

        // ---------------------------------------------------------------- the join's page (lobby_friends._build_room_tab)

        /// <summary>The join page's line for Cloud.join_state ("asking", "in", "wrong", "full", "none", "closed", "version");
        /// waitingHost: Cloud.room_waiting_host; held: Cloud.room_held.</summary>
        public static string JoinStateText(string joinState, string code, bool waitingHost, bool held)
        {
            string fmt;
            switch (joinState)
            {
                case "asking":
                case "in":
                    fmt = "JOINING ROOM %s...";
                    if (waitingHost)
                        fmt = "BACK TO ROOM %s: WAITING FOR ITS HOST...";
                    if (held)
                        fmt = waitingHost ? "BACK TO ROOM %s: ITS HOST IS FINISHING THE MATCH..." : "ROOM %s IS PLAYING A MATCH: WAITING FOR IT TO END...";
                    break;
                case "wrong": fmt = "WRONG PASSWORD FOR ROOM %s"; break;
                case "full": fmt = "ROOM %s IS FULL"; break;
                case "none": fmt = "NO ROOM %s FOUND (OR ITS HOST LEFT)"; break;
                case "closed": fmt = "ROOM %s WAS CLOSED BY ITS HOST"; break;
                case "version": fmt = "ROOM %s: ITS HOST PLAYS ANOTHER VERSION"; break;
                default: fmt = "%s"; break;
            }
            return GStr.Format(fmt, code);
        }

        // ---------------------------------------------------------------- somebody is in another app
        // (not in the Godot game: Tools/ported_from/gap_away.txt)

        /// <summary>The page of a join that has heard nothing for a while (Cloud.JoinQuiet): who typed the ID may have typed another one
        /// than he was given; who picked the room from the list (`listed`) did not.</summary>
        public static string JoinQuietText(bool listed) => listed ? JOIN_QUIET_LISTED : JOIN_QUIET;

        public const string JOIN_QUIET = "NO ANSWER YET. CHECK THE ID, OR ASK THE HOST TO OPEN THE GAME.";
        public const string JOIN_QUIET_LISTED = "NO ANSWER YET. THE HOST MAY BE IN ANOTHER APP: ASK THEM TO OPEN THE GAME.";
        /// <summary>The same for a team joined by its GROUP CODE (Cloud.CodeQuiet), and the line under it.</summary>
        public const string CODE_QUIET = "NO ANSWER YET. THE LEADER MAY BE IN ANOTHER APP: ASK THEM TO OPEN THE GAME.";
        public const string JOIN_QUIET_CODE = "OR IS THE CODE WRONG?";
        public const string CHANGE_CODE = "CHANGE CODE";

        /// <summary>The mark on the place of a player who is in another app.</summary>
        public const string AWAY = "AWAY";
        public const string HOST_AWAY = "THE HOST IS IN ANOTHER APP";
        public const string HOST_MAY_BE_AWAY = "THE HOST MAY BE IN ANOTHER APP";

        /// <summary>The players of `away` in a sentence of capitals: the one's name, or how many they are.</summary>
        static string WhoIsAway(List<string> away) => away.Count == 1 ? away[0] : GStr.Format("%d PLAYERS", away.Count);

        /// <summary>The host's status line while players of his are away.</summary>
        public static string AwayLine(List<string> away) =>
            WhoIsAway(away) + (away.Count == 1 ? " IS AWAY" : " ARE AWAY") + ": WAIT, OR START WITHOUT THEM";

        /// <summary>.. in a paid room before its START: it would take the fee of a player who may miss the match, so it waits for them;
        /// a KICK gives the fee back.</summary>
        public static string AwayFeeLine(List<string> away) =>
            WhoIsAway(away) + (away.Count == 1 ? " IS AWAY" : " ARE AWAY") + ": WAIT, OR KICK THEM";

        /// <summary>START while players are away asks first.</summary>
        public static string StartAwayTitle(List<string> away) => GStr.Format("START WITHOUT %s?", WhoIsAway(away));

        public static string StartAwayText(List<string> away) => away.Count == 1
            ? GStr.Format("%s is away and may miss the match. Wait until the AWAY mark goes, or tap their seat to KICK them.", away[0])
            : GStr.Format("%d players are away and may miss the match. Wait until their AWAY marks go, or tap a seat to KICK its player.", away.Count);

        public const string START_ANYWAY = "START ANYWAY";

        // ---------------------------------------------------------------- the create page (room_create.gd)

        public const string PUBLIC_LINE = "LISTED FOR EVERY PLAYER ONLINE: THEY SEE THE ROOM'S NAME AND YOUR NAME";
        public const string PRIVATE_LINE = "NOT LISTED: ONLY PLAYERS WHO HAVE ITS ID AND PASSWORD JOIN";
        public const string FREE_LINE = "FREE ROOM: NO COINS";
        /// <summary>When the host's own fee is taken (the server takes it at START, not at CREATE).</summary>
        public const string HOST_FEE_LINE = "Entry fee is taken from you only when the match starts. Cancel any time before that for free.";
        public const string PAID_ALWAYS_PUBLIC = "A PAID ROOM IS ALWAYS PUBLIC: FREE ROOMS ARE ON THE CUSTOM ROOM TAB";
        public const string PIN_NEEDS = "THE PASSWORD NEEDS 4 TO 6 DIGITS";
        public const string PIN_NEEDS_OR_NONE = "THE PASSWORD NEEDS 4 TO 6 DIGITS (OR NONE)";

        /// <summary>room_create.gd YES_NO: key, label, help.</summary>
        public static readonly IReadOnlyList<string[]> YES_NO = new[]
        {
            new[] { "ammo", "UNLIMITED AMMO", "Reserve ammo never runs out." },
            new[] { "throw", "WALLS AND FRAGS", "NO: nobody has shield walls or frags in this room." },
            new[] { "walls", "UNLIMITED WALLS", "Shield walls come back as they are used (up to 30 a round)." },
            new[] { "frags", "UNLIMITED FRAGS", "Frags come back as they are thrown (up to 30 a round)." },
            new[] { "zone", "FLOOD", "NO: the flood never comes; a round that runs out of time goes to the higher health." },
            new[] { "aim", "AIM ASSIST", "NO: manual aim for everyone, whatever their own setting says." },
        };

        public const string HELP_PUBLIC = "PUBLIC: every player online sees the room's name, your name and its ID in CUSTOM ROOM while it is open (a password stays yours; with one, they need it to join). PRIVATE: it is not listed; only players you give the ID and password join.";
        public const string HELP_FEE = "Coins every player pays to play, you too: the winners share the pool as diamonds, which can be withdrawn; every fee comes back if the match does not start or has no winner. Add coins on the COINS page.";
        public const string HELP_MODE = "Custom rooms play LONE WOLF in the hall you pick: rounds of one life each, the gun picked as the room's rules say.";
        public const string HELP_GUN = "PICK: the pick panel as in every match (each side picks for two rounds). ONE GUN: everyone holds the chosen gun all match. RANDOM: a gun drawn for every two rounds, the same for everyone. COUNTER (4 VS 4): before every round guns and armour are bought with points.";

        /// <summary>RoomCreate.create_caption.</summary>
        public static string CreateCaption(long fee) => fee <= 0 ? "CREATE ROOM" : "CREATE PAID ROOM";

        /// <summary>RoomCreate.fee_line: FREE_LINE, or the fee everybody pays, the pool of a full room and when the host's
        /// own fee is taken.</summary>
        public static string FeeLine(long fee, long size)
        {
            if (fee <= 0)
                return FREE_LINE;
            return GStr.Format("EVERY PLAYER PAYS %d COINS: THE WINNERS SHARE UP TO %d DIAMONDS. ALWAYS PUBLIC. %s",
                fee, ServerApi.Pool(fee, size), GStr.ToUpper(HOST_FEE_LINE));
        }

        /// <summary>The preset line under CLASSIC / CUSTOM.</summary>
        public static string PresetLine(bool classic) =>
            classic ? "Today's rules: the gun pick, 200 HP, the flood." : "Your own rules: every player in the room plays by them.";

        /// <summary>room_create.gd's four stepped rules: key, label, format ("FIRST TO %d", "%d", "%d%%").</summary>
        public static string StepText(string key, long value)
        {
            switch (key)
            {
                case "rounds": return "FIRST TO " + N(value);
                case "speed":
                case "jump": return N(value) + "%";
                default: return N(value);
            }
        }

        /// <summary>A stepped rule's name beside its choice: ROUNDS also says when the match may end before the goal (RoomRules.MostRounds).</summary>
        public static string StepName(string key, long value)
        {
            long most = key == "rounds" ? RoomRules.MostRounds(value) : 0;
            return RoomDraft.StepLabel(key) + (most > 0 ? GStr.Format(" (AT MOST %d)", most) : "");
        }

        /// <summary>A rule's value in a room's rule table (room_page.gd rule_grid): ROUNDS TO WIN too says how many rounds there are at most.
        /// </summary>
        public static string RuleValue(RoomRules.TableRow row)
        {
            long most = row.Key == "rounds" ? RoomRules.MostRounds(GStr.ToInt(row.Value)) : 0;
            return row.Value + (most > 0 ? GStr.Format(" (MAX %d ROUNDS)", most) : "");
        }

        /// <summary>The page heading of the create form (lobby_friends.open): CREATE ROOM / CREATE PAID ROOM.</summary>
        public static string CreateTitle(bool paid) => paid ? "CREATE PAID ROOM" : "CREATE ROOM";

        /// <summary>The create form's section title: ROOM SETTINGS / GAME SETTINGS.</summary>
        public static string CreateHead(string page) => page == "game" ? "GAME SETTINGS" : "ROOM SETTINGS";

        // ---------------------------------------------------------------- the room details sheet (room_details.gd)

        public static readonly IReadOnlyDictionary<string, string> STATE_WORDS = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["full"] = "ROOM FULL", ["started"] = "MATCH STARTED", ["playing"] = "PLAYING A MATCH", ["closed"] = "ROOM CLOSED",
            ["update"] = "HOST MUST UPDATE", ["mine"] = "YOUR ROOM", ["shut"] = "NOT AVAILABLE RIGHT NOW",
        };

        public static readonly IReadOnlyDictionary<string, string> STATE_NOTES = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["full"] = "Every place is taken. If one frees up, JOIN opens again.",
            ["started"] = "Its match has started: it cannot be joined any more.",
            ["playing"] = "Its match is being played. Join when it is over.",
            ["closed"] = "This room has closed.",
            ["update"] = "Its host plays an older version of the game: it cannot be joined from here.",
            ["mine"] = "This is your own room.",
        };

        /// <summary>RoomDetails.paid_state: a paid room's state: "shut", "mine", "started", "closed", "full" or "open".</summary>
        public static string PaidState(GDict c, GDict pg, bool listed, long nowMs, string shut, string me)
        {
            if (!string.IsNullOrEmpty(shut))
                return "shut";
            if (!string.IsNullOrEmpty(me) && GV.Str(c.Get("host", "")) == me)
                return "mine";
            string st = GV.Str(pg.Get("state", ""));
            if (st == "started")
                return "started";
            if (st == "done" || st == "refunded" || st == "gone" || (!listed && st != "open") || LeftMs(c, pg, nowMs) == 0)
                return "closed";
            if (PaidFull(c))
                return "full";
            return "open";
        }

        /// <summary>RoomDetails.free_state: a free room's state from its live card (null / empty: its card left the list).</summary>
        public static string FreeState(GDict live)
        {
            if (live == null || live.IsEmpty())
                return "closed";
            if (Playing(live))
                return "playing";
            if (IsFull(live))
                return "full";
            if (GV.Int(live.Get("sv", 1L)) < SIGNS)
                return "update";
            return "open";
        }

        /// <summary>RoomDetails.left_ms: a paid room's time left before it closes (ms; -1 not known).</summary>
        public static long LeftMs(GDict c, GDict pg, long nowMs)
        {
            long dl = GV.Int(pg.Get("deadline", 0L));
            if (dl > 0)
                return Math.Max(dl - nowMs, 0L);
            return ServerApi.TimeLeft(c, nowMs);
        }

        /// <summary>RoomDetails.share_text: how the winners share a paid room's prize pool.</summary>
        public static string ShareText(long fee, long perTeam)
        {
            if (perTeam <= 1)
                return GStr.Format("The winner gets all %d diamonds.", ServerApi.Pool(fee, 1));
            return GStr.Format("The winning team shares it: %d diamonds each when every place is taken.", fee * 2);
        }

        /// <summary>RoomDetails.pool_words: [head, diamonds, how they are shared]. pot: the server's pot once fixed (> 0),
        /// else -1.</summary>
        public static string[] PoolWords(long fee, long perTeam, long pot)
        {
            if (pot <= 0)
                return new[] { "PRIZE POOL UP TO", GStr.Format("%d DIAMONDS", ServerApi.Pool(fee, perTeam)), ShareText(fee, perTeam) };
            return new[]
            {
                "PRIZE POOL", GStr.Format("%d DIAMONDS", pot),
                GStr.Format(perTeam <= 1 ? "The winner gets all %d diamonds." : "The winning team shares all %d diamonds.", pot),
            };
        }

        /// <summary>One place of a room's sheet.</summary>
        public readonly struct Place
        {
            public readonly string Name;      // "" an open place
            public readonly bool Host;

            public Place(string name, bool host)
            {
                Name = name;
                Host = host;
            }
        }

        /// <summary>RoomDetails.places: the places of a room as the sheet lists them.</summary>
        public static List<Place> Places(long total, long takenN, string host, IList<object> names, bool hostIn)
        {
            var output = new List<Place>();
            long n = Math.Max(0, Math.Min(takenN, total));
            names = names ?? new List<object>();
            for (long i = 0; i < total; i++)
            {
                if (i < Math.Min(names.Count, n))
                    output.Add(new Place(GV.Str(names[(int)i]), hostIn && i == 0));
                else if (i < n)
                {
                    bool first = i == 0 && names.Count == 0;
                    output.Add(new Place(first && host != "" ? host : "PLAYER", first));
                }
                else
                    output.Add(new Place("", false));
            }
            return output;
        }

        /// <summary>RoomDetails.room_title.</summary>
        public static string RoomTitle(GDict r, bool paid)
        {
            string t = GStr.ToUpper(GStr.StripEdges(GV.Str(r.Get("name", ""))));
            return t != "" ? t : (paid ? "PAID ROOM" : "CUSTOM ROOM");
        }

        /// <summary>RoomDetails.host_of.</summary>
        public static string HostOf(GDict r, bool paid)
        {
            string who = GStr.StripEdges(GV.Str(r.Get(paid ? "host_name" : "host", "")));
            return who != "" ? who : "PLAYER";
        }

        /// <summary>RoomDetails.rules_of: a room's rule table's settings ({} when it has none).</summary>
        public static GDict RulesOf(GDict r, bool paid)
        {
            if (paid)
                return ServerApi.CardRules(r);
            return r.Get("full_rules", null) is GDict g ? g : new GDict();
        }

        /// <summary>RoomDetails.rules_text: the rules as text when there is no table.</summary>
        public static string RulesText(GDict r)
        {
            var sb = new System.Text.StringBuilder();
            foreach (char ch in GStr.StripEdges(GV.Str(r.Get("rules", ""))))
                sb.Append(ch < 32 || ch == 127 ? ' ' : ch);
            string o = GStr.Left(GStr.StripEdges(sb.ToString()), (int)RULES_TEXT_MAX);
            return o != "" ? o : "CLASSIC RULES";
        }

        /// <summary>The sheet's rules hint (right of RULES).</summary>
        public static string RulesHint(bool hasTable, bool classic) =>
            !hasTable ? "AS THE ROOM LISTS THEM" : (classic ? "CLASSIC RULES" : "YELLOW: CHANGED FROM CLASSIC");

        /// <summary>The sheet's team size row: "DUO  ·  2 VS 2".</summary>
        public static string SizeLine(long per)
        {
            string w = SizeWord(per);
            return (w != "" ? w : "SOLO") + "  ·  " + N(per) + " VS " + N(per);
        }

        public const string FREE_NOTE = "No entry fee and no prize: just the match.";
        public const string REFUND_NOTE = "No start, or no winner: every fee comes back.";
        public const string PW_ASKED = "The host's password is asked when you join.";

        /// <summary>The note at the foot of the sheet (room_details._show): `state` is PaidState / FreeState.</summary>
        public static string SheetNote(string state, bool paid, string shutWhy, long fee, bool paidIn, bool short_, long haveTotal, string split, bool pw)
        {
            string note = "";
            if (state == "shut")
                return shutWhy;
            if (state != "open")
                return STATE_NOTES.TryGetValue(state, out string s) ? s : "";
            if (paid)
            {
                if (paidIn)
                    note = "Your fee for this room is paid: JOIN takes you in.";
                else if (short_)
                    note = GStr.Format("You need %d more coins to join: add coins on the COINS page.", fee - haveTotal);
                else
                {
                    note = split;
                    if (note == "")
                        note = "The fee is taken from your coins first, then your diamonds.";
                }
                if (pw)
                    note += " " + PW_ASKED;
            }
            else if (pw)
                note = PW_ASKED;
            return note;
        }

        // ---------------------------------------------------------------- the entry fee's words (lobby_coins.gd; its popups, the ENTRY
        // FEE question and NOT ENOUGH COINS, are the coins lane's one copy: CoinsPopups, with CoinsTexts' words)

        /// <summary>LobbyCoins.FEE_RULES.</summary>
        public const string FEE_RULES = CoinsTexts.FEE_RULES;

        /// <summary>LobbyCoins.fee_text: a paid room's fee and what happens to it (the room page's PAID chip).</summary>
        public static string FeeText(long fee) => GStr.Format("ENTRY FEE %d COINS. %s", fee, FEE_RULES);

        /// <summary>LobbyCoins.fee_split_text: what the diamonds pay of a fee the coins do not cover ("" when the coins cover it,
        /// or the wallets are not known: coins below 0).</summary>
        public static string FeeSplitText(long fee, long coinsKnown, long deposit)
        {
            if (coinsKnown < 0 || fee <= 0 || deposit >= fee)
                return "";
            if (deposit == 0)
                return "You have no coins: the fee comes from your diamonds.";
            return GStr.Format("The fee takes your %d coins and %d diamonds.", deposit, fee - deposit);
        }

        /// <summary>LobbyCoins.short_of: this player is known to have fewer coins than `fee` (both wallets).</summary>
        public static bool ShortOf(long fee, long coinsKnown, long total) => coinsKnown >= 0 && total < fee;

        // ---------------------------------------------------------------- the room page (room_page.gd)

        public const string LEAVE_HOST_TITLE = "CLOSE THIS ROOM?";
        public const string LEAVE_PLAYER_TITLE = "LEAVE THIS ROOM?";
        public const string LEAVE_HOST_TEXT = "The room closes for everyone in it: they go back to the lobby.";
        public const string LEAVE_PLAYER_TEXT = "You leave the room. You can join it again while it is open.";

        /// <summary>Not in Godot: what every way out of a paid room says before its START: the leave question, the notice of a room that
        /// closed and a join that failed. A host's own fee is not taken before START, so his question names the players' (PAID_OFF_TEXT).</summary>
        public const string FEE_BACK = "YOUR ENTRY FEE COMES BACK BY ITSELF.";

        /// <summary>RoomPage.ask_leave's text; `fees`: a paid room before its START.</summary>
        public static string LeaveText(bool host, bool fees) =>
            (host ? LEAVE_HOST_TEXT : LEAVE_PLAYER_TEXT) + (!fees ? "" : "\n" + (host ? PAID_OFF_TEXT : FEE_BACK));

        /// <summary>Not in Godot: the room BACK TO ROOM opens after its paid match: it is the same room, but nobody pays or wins in it.</summary>
        public const string PAID_OVER_TITLE = "CUSTOM ROOM";
        public const string PAID_OVER_TEXT = "THE PAID MATCH IS OVER. THIS ROOM IS FREE NOW: NO COINS, NO PRIZE. FOR COINS THE HOST CREATES A NEW PAID ROOM.";
        public const string LEAVE_GROUP_TITLE = "LEAVE YOUR TEAM?";

        /// <summary>_ask_leave_group's text.</summary>
        public static string LeaveGroupText(bool leads) =>
            "A custom room has its own players. " + (leads
                ? "Your team closes when you go in: its players are back in their own lobbies."
                : "You leave your team when you go in.");

        public static readonly string[] TEAM_NAMES = { "BLUE", "ORANGE" };

        /// <summary>RoomPage.title: the room's name, or CUSTOM ROOM.</summary>
        public static string PageTitle(GDict rules)
        {
            string n = GV.Str(rules.Get("name", ""));
            return n != "" ? n : "CUSTOM ROOM";
        }

        /// <summary>RoomPage.mode_line.</summary>
        public static string ModeLine(GDict rules, long size) =>
            "LONE WOLF  ·  " + (SizeWord(size) != "" ? SizeWord(size) : "SOLO") + "  ·  " + (RoomRules.IsClassic(rules, size > 1) ? "CLASSIC" : "CUSTOM");

        /// <summary>RoomPage.status: whether the room can START now and the one line its players panel says about it. Not in Godot
        /// (gap_away.txt): a player reads that the host is in another app, the host which players are. Everybody reads that the sides are
        /// uneven, not the host alone.</summary>
        public static RoomStatus Status(RoomFacts f)
        {
            if (!f.InRoom)
                return new RoomStatus(false, "OPENING THE ROOM...");
            if (f.Starting)
                return new RoomStatus(false, "STARTING...");
            if (!f.Online)
                return new RoomStatus(false, "OFFLINE: RECONNECTING...");
            if (!f.Host && (f.HostAway || f.HostMayBeAway))
                return new RoomStatus(false, f.HostAway ? HOST_AWAY : HOST_MAY_BE_AWAY);
            string why = "";
            if (f.Size <= 1 && f.Host)
            {
                if (!f.GuestThere)
                    why = f.Members < 2 ? GStr.Format("NOT ENOUGH PLAYERS (%d/2)", f.Members) : "A PLAYER IS JOINING...";
            }
            else if (f.Members < 2)
                why = GStr.Format("NOT ENOUGH PLAYERS (%d/2)", f.Members);
            else if (f.Size > 1)
            {
                if (f.Plan != "match")
                    why = f.Plan == "search" ? "EACH SIDE NEEDS A PLAYER" : f.Plan;
            }
            if (why != "")
                return new RoomStatus(false, why);
            if (f.Host && f.FeesWait && f.Away.Count > 0)
                return new RoomStatus(false, AwayFeeLine(f.Away));
            if (f.Size > 1 && f.Blue != f.Orange)
                return new RoomStatus(f.Host, GStr.Format(f.Host ? "THE SIDES ARE UNEVEN (%d VS %d): START WHEN READY"
                    : "THE SIDES ARE UNEVEN (%d VS %d): THE HOST CAN START", f.Blue, f.Orange));
            if (!f.Host)
                return new RoomStatus(false, "WAITING FOR THE HOST TO START");
            if (f.Away.Count > 0)
                return new RoomStatus(true, AwayLine(f.Away));
            return new RoomStatus(true, "READY: TAP START");
        }

        /// <summary>The room's idle line (lobby_friends._refresh_friends, "room"): a hosted room waiting for players.</summary>
        public static string HostedLine(bool roomPublic) =>
            roomPublic ? "LISTED IN CUSTOM ROOM: WAITING FOR PLAYERS" : "PRIVATE ROOM: SEND ITS ID AND PASSWORD TO YOUR FRIENDS";

        public const string CLOCK_WRONG = "THIS PHONE'S DATE AND TIME LOOK WRONG: OTHER PLAYERS MAY NOT SEE THIS ROOM. SET THEM TO AUTOMATIC";

        /// <summary>RoomPage's class line: PUBLIC / PRIVATE, with the host's password.</summary>
        public static string ClassLine(long listed, bool host, string pin)
        {
            string cls = listed == 1 ? "PUBLIC" : (listed == 0 ? "PRIVATE" : "");
            if (host && pin != "")
                cls += "  ·  PASSWORD " + pin;
            return cls;
        }

        const string SHARE_ID = "ROOM ID", SHARE_PIN = "PASSWORD", SHARE_TEAM = "TEAM CODE", SHARE_TEAM_BEFORE = "GROUP CODE";

        /// <summary>lobby_friends.room_share_text: what COPY and INVITE give of the room.</summary>
        public static string ShareRoom(string code, bool host, string pin)
        {
            string t = "JOIN MY CUSTOM ROOM! " + SHARE_ID + ": " + code;
            if (host && pin != "")
                t += " " + SHARE_PIN + ": " + pin;
            return t;
        }

        /// <summary>Not in Godot (Tools/ported_from/pages.txt): the one reader of ShareRoom's words, for a copied invitation and for a
        /// friend's chat: the last one in `text`, whatever stands before it (a name, a time) or behind it (InviteText's page), its
        /// room's ID and the password right behind the ID ("" none came with it).</summary>
        public static bool ReadShare(string text, out string code, out string pin)
        {
            code = pin = "";
            int at = Behind(text, (text ?? "").LastIndexOf(SHARE_ID, StringComparison.OrdinalIgnoreCase), SHARE_ID);
            string id = Number(text, at);
            if (id.Length != ID_LEN)
                return false;
            code = id;
            int word = at + ID_LEN;
            while (word < text.Length && !char.IsLetterOrDigit(text[word]))
                word++;
            if (string.Compare(text, word, SHARE_PIN, 0, SHARE_PIN.Length, StringComparison.OrdinalIgnoreCase) != 0)
                return true;
            string p = Number(text, Behind(text, word, SHARE_PIN));
            if (p.Length <= ID_LEN && PinOk(p, false))
                pin = p;
            return true;
        }

        /// <summary>The room a copied text is about: an invitation (ReadShare), or a room's ID and nothing else ("482913", "482 913"). A
        /// longer number is somebody's phone.</summary>
        public static bool ReadPasted(string text, out string code, out string pin)
        {
            if (ReadShare(text, out code, out pin))
                return true;
            foreach (char c in text ?? "")
            {
                if ((c < '0' || c > '9') && c != '-' && !char.IsWhiteSpace(c))
                    return false;
            }
            string d = Digits(text);
            if (d.Length != ID_LEN)
                return false;
            code = d;
            return true;
        }

        /// <summary>A room's ID has this many digits, its password at most as many.</summary>
        public const int ID_LEN = 6;

        /// <summary>Where what is named by `word`, found at `at` (-1: nowhere), begins.</summary>
        static int Behind(string text, int at, string word)
        {
            if (at < 0)
                return -1;
            at += word.Length;
            while (at < text.Length && (text[at] == ':' || char.IsWhiteSpace(text[at])))
                at++;
            return at;
        }

        /// <summary>The digits that stand together from `at` on.</summary>
        static string Number(string text, int at)
        {
            int end = at;
            while (at >= 0 && end < text.Length && text[end] >= '0' && text[end] <= '9')
                end++;
            return at < 0 ? "" : text.Substring(at, end - at);
        }

        // ---------------------------------------------------------------- the share sheet (not at the pin: NOTES 11.05)

        /// <summary>The room page's SHARE (a phone's share sheet: WhatsApp and every other app that takes a text).</summary>
        public const string SHARE = "SHARE";
        /// <summary>The share sheet's title.</summary>
        public const string SHARE_TITLE = "INVITE YOUR FRIENDS";

        /// <summary>What SHARE sends: ShareRoom's text, then where to get the game when the server named its download page
        /// (cfg update_url, which ServerApi.CleanUrl keeps on the game's own download site; "" adds nothing). Never a word
        /// about coins or prizes: an invite is not an advert.</summary>
        public static string InviteText(string code, bool host, string pin, string downloadLink) =>
            ShareRoom(code, host, pin) + GetTheGame(downloadLink);

        static string GetTheGame(string downloadLink) => string.IsNullOrEmpty(downloadLink) ? "" : " GET THE GAME: " + downloadLink;

        /// <summary>What SHARE beside the team's GROUP CODE sends (not in Godot): the code as the game shows it (`shown`:
        /// Cloud.CodeDisplay), where it goes, and where to get the game.</summary>
        public static string ShareTeam(string shown, string downloadLink) =>
            "JOIN MY TEAM! " + SHARE_TEAM + ": " + shown + ". IN THE LOBBY TAP THE ARROW ON THE RIGHT, THEN " + SHARE_TEAM + ", THEN PASTE."
            + GetTheGame(downloadLink);

        /// <summary>The digits of the group code in a copied text: ShareTeam's (not the ones of the page behind it), else all there
        /// are.</summary>
        public static string TeamCodeIn(string text)
        {
            text = (text ?? "").Replace(SHARE_TEAM_BEFORE, SHARE_TEAM, StringComparison.OrdinalIgnoreCase);    // an older app's text
            int word = text.IndexOf(SHARE_TEAM, StringComparison.OrdinalIgnoreCase);
            if (word < 0)
                return Digits(text);
            string code = "";
            for (; word >= 0; word = text.IndexOf(SHARE_TEAM, word + 1, StringComparison.OrdinalIgnoreCase))
            {
                int at = Behind(text, word, SHARE_TEAM), end = at;
                while (end < text.Length && ((text[end] >= '0' && text[end] <= '9') || char.IsWhiteSpace(text[end])))
                    end++;
                string d = Digits(text.Substring(at, end - at));
                if (d.Length != 0)
                    code = d;                      // (the last one said: the newest, as with a room's invitation)
            }
            return code;
        }

        /// <summary>The keypad's answer to a room's invitation.</summary>
        public const string ROOM_NOT_TEAM = "THAT IS AN INVITATION TO A CUSTOM ROOM: PASTE IT ON THE CUSTOM ROOM PAGE";

        /// <summary>RoomPage.start_coins_text: what START says when the host no longer has its own fee (402 "coins").</summary>
        public static string StartCoinsText(long fee) =>
            GStr.Format("YOU NEED %d COINS TO START THIS MATCH: ADD COINS ON THE COINS PAGE, THEN START. THE ROOM STAYS OPEN.", fee);

        /// <summary>RoomPage's "unpaid" START answer: who must pay or leave.</summary>
        public static string UnpaidText(string why, string names) =>
            why + ": " + names + ". THEY PAY THE ENTRY FEE (THE ENTRY CHIP AT THE TOP OF THEIR ROOM) OR LEAVE THE ROOM.";

        /// <summary>The ENTRY chip's two lines: "PRIZE UP TO n" and "ENTRY n".</summary>
        public static string ChipPrize(long fee, long size) => GStr.Format("PRIZE UP TO %d", ServerApi.Pool(fee, size));

        public static string ChipEntry(long fee) => GStr.Format("ENTRY %d", fee);

        /// <summary>CHANGE PLACE?'s question.</summary>
        public static string PlaceText(long team, long slot, long perTeam) =>
            GStr.Format("Move to place %d (%s)?", team * perTeam + slot + 1, TEAM_NAMES[Math.Max(0, Math.Min(team, 1))]);

        public const string PLACE_TAKEN = "THAT PLACE IS TAKEN";

        // ---- KICK in a paid room (not in Godot: Tools/ported_from/gap_money.txt KICK IN A PAID ROOM)
        /// <summary>The host's page: who paid for its room and is not in it, and the title of their list.</summary>
        public const string ABSENT_TITLE = "PAID, NOT IN THE ROOM YET";
        public static string AbsentText(string names) => ABSENT_TITLE + ": " + names;
        /// <summary>One who just paid is on the way into the room: named only once it was not in it for so long.</summary>
        public const long ABSENT_AFTER_MS = 5000;
        /// <summary>KICK PLAYER? asked for a paid room's player: the fee goes back.</summary>
        public static string KickText(string who, bool paid) =>
            GStr.Format("Put %s out of the room? They cannot come back into it.", who) + (paid ? " Their entry fee goes back to them." : "");
        public const string COPIED = "COPIED: SEND IT TO YOUR FRIENDS";

        // ---- a paid match that ended without its results (not in Godot: Tools/ported_from/gap_money.txt A PAID MATCH WITHOUT RESULTS)
        /// <summary>The lobby's notice of such a match also says what becomes of its entry fee: `line`, the server's outcome line as
        /// it comes. One the match server called off (`calledOff`) gives every fee back by itself: said until the server says it.
        /// </summary>
        public static string PaidEndText(bool calledOff, string line) =>
            ServerApi.PAID_MATCH_TITLE + ": " + (calledOff && (line == ServerApi.WAITING_LINE || line == ServerApi.LATER_LINE) ? PAID_OFF_TEXT : line);
        public const string PAID_OFF_TEXT = "EVERY ENTRY FEE COMES BACK BY ITSELF.";

        /// <summary>The notice of a started paid match this phone got no seat in (not in Godot: Tools/ported_from/gap_money.txt THE SEAT OF A
        /// STARTED PAID MATCH): `why`, and what becomes of the entry fees; `without`: the START took other players, and this one's fee
        /// is back since then.</summary>
        public static string NoSeatText(string why, bool without) => without ? PAID_WITHOUT_YOU : why + "\n" + PAID_UNPLAYED;
        public const string PAID_WITHOUT_YOU = "THIS PAID MATCH STARTED WITHOUT YOU: YOUR ENTRY FEE IS BACK.";
        public const string PAID_UNPLAYED = "IF NOBODY PLAYED IT, EVERY ENTRY FEE COMES BACK BY ITSELF.";       // (server_api.gd PAID_AGAIN_TEXT's)
    }
}
