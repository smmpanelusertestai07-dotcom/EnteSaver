using System;
using System.Collections.Generic;
using WolfArena.Core;
using WolfArena.Server;

namespace WolfArena.UI
{
    /// <summary>
    /// What the CUSTOM ROOM screens (RoomsScreen) need of the relay side, as Godot's Game.cloud_service() and
    /// NetRooms.hub() give it (scripts/cloud.gd's custom rooms, scripts/net_rooms.gd). A narrow interface so the
    /// screens run under test with a fake and the online lane's Cloud fills it in later (RoomsHooks.Link): Cloud's room
    /// section (cloud.gd 3314-4072: open_room, join_room, room_start ...) is the social / online lanes' to port, and
    /// room_start is THE ONE HOOK the online lane's ticket client starts a match from (RoomStart): this lane builds no
    /// second ticket client.
    /// </summary>
    public interface IRoomsLink
    {
        /// <summary>cloud.status == "online".</summary>
        bool Online { get; }
        /// <summary>cloud.offline_line(): what the phone waits for while it is not online (CONNECTING..., no internet, a full
        /// server, ...).</summary>
        string OfflineLine { get; }
        /// <summary>cloud.waiting_for(): the player whose answer this phone's challenge or team invite waits for ("": none).</summary>
        string WaitingFor();
        /// <summary>That player has accepted: the match is being made (Cloud.ChallengeAccepted).</summary>
        bool ChallengeAccepted();
        string MyId { get; }

        /// <summary>The ticks (ms) the live room list started listening (Cloud._rooms_sub_ms): an empty list says LOOKING FOR ROOMS for LOOK_MS after it.</summary>
        long RoomsListenMs { get; }
        /// <summary>Cloud.start_lobby: the relay's lobby (the live list of rooms) is wanted while the page is open.</summary>
        void StartLobby();
        /// <summary>Cloud.refresh_rooms: the live list again (REFRESH).</summary>
        void RefreshRooms();

        // ---- NetRooms.hub()
        /// <summary>hub.list(ticks, size, open_only): the listed rooms (cards), sorted as the page shows them.</summary>
        List<GDict> Rooms(long ticks, long size, bool openOnly);
        /// <summary>hub.hidden_for_time(ticks): the rooms hidden because this phone's clock is wrong.</summary>
        long HiddenForTime(long ticks);
        /// <summary>hub.card_of(host id): the host's newest card, empty when none.</summary>
        GDict CardOf(string hostId);
        /// <summary>hub.by_code(code).</summary>
        GDict ByCode(string code);
        /// <summary>hub.with_code(code): how many listed cards carry the ID.</summary>
        long WithCode(string code);
        /// <summary>hub.moved_ms (get and set): when the rows last changed places.</summary>
        long MovedMs { get; set; }
        /// <summary>hub.quick_pick(ticks, size): a room with a free place and no password, or empty.</summary>
        GDict QuickPick(long ticks, long size);
        /// <summary>hub.skew != 0: other rooms' cards say this phone's clock is off.</summary>
        bool ClockSkewed { get; }

        // ---- this phone's own room and join
        /// <summary>Cloud.room_code: the room this phone hosts ("" none).</summary>
        string RoomCode { get; }
        string RoomPin { get; }
        bool RoomPublic { get; }
        /// <summary>Cloud.room_tid: the host's paid challenge (set after the server made it).</summary>
        string RoomTid { get; set; }
        /// <summary>Cloud.room_rules (the hosted room) and Cloud.joined_rules (the joined room's, its host's roster).</summary>
        GDict RoomRules { get; }
        GDict JoinedRules { get; }
        /// <summary>Cloud.join_state: "", "asking", "in", "wrong", "full", "none", "closed", "version".</summary>
        string JoinState { get; }
        /// <summary>Cloud.joining_code(): the ID of the room being joined.</summary>
        string JoiningCode();
        /// <summary>Cloud.join_card(): the card the join was made at.</summary>
        GDict JoinCard();
        bool RoomWaitingHost();
        bool RoomHeld();
        /// <summary>The room this phone came back to after its paid match is free now, and the player was not told yet (Cloud.RoomWasPaid;
        /// not in Godot); RoomWasPaidSaid: he was.</summary>
        bool RoomWasPaid();
        void RoomWasPaidSaid();
        /// <summary>The join has heard nothing for a while: its host may be in another app (Cloud.JoinQuiet; not in Godot).</summary>
        bool JoinQuiet();
        /// <summary>Cloud.room_notice (set to "" once said): why this phone is out of a room (KICK, closed, its host gone).</summary>
        string RoomNotice { get; set; }
        /// <summary>The host closed the room for the match its START began, and this phone's own seat is still to come
        /// (Cloud.HeldRoomNotice): nothing is said yet, and the room's page stays as it was.</summary>
        bool ClosedForMatch();

        // ---- the room's group
        bool InGroup();
        bool InRoom();
        bool IsGroupLeader();
        /// <summary>group.size: 1 SOLO, 2 DUO, 4 SQUAD.</summary>
        long GroupSize();
        /// <summary>group.leader, group.room.</summary>
        string GroupLeader();
        string GroupRoom();
        /// <summary>Cloud.group_members(): entries {id, name, team, slot, host, me, ...}.</summary>
        List<GDict> Members();
        /// <summary>Cloud.group_members().size(), with no list made (the lobby's room tab follows it every frame).</summary>
        long MemberCount();
        /// <summary>A match is starting (a session, a multi session, an outgoing ask, the group "in_match").</summary>
        bool Starting();
        /// <summary>Cloud.room_guest is not empty: the SOLO player who joined with the password is there.</summary>
        bool GuestThere();
        /// <summary>NetGroup.plan(members, size): "match", "search", or what it says.</summary>
        string Plan();
        /// <summary>Cloud.room_listed(): 1 public, 0 private, -1 not known.</summary>
        long RoomListed();
        /// <summary>Cloud.room_locked(): the room has a password.</summary>
        bool RoomLocked();

        // ---- actions
        /// <summary>Cloud.reserve_room_code: the ID of a paid room, drawn before its challenge is made.</summary>
        string ReserveRoomCode();
        /// <summary>Cloud.open_room(pin, rules, code, size, public).</summary>
        void OpenRoom(string pin, GDict rules, string code, long size, bool isPublic);
        /// <summary>Cloud.join_room(code, pin, card).</summary>
        void JoinRoom(string code, string pin, GDict card);
        /// <summary>Cloud.leave_join: ends a join (and leaves the room).</summary>
        void LeaveJoin();
        /// <summary>Cloud.close_room.</summary>
        void CloseRoom();
        /// <summary>Cloud.room_take(team, slot): false when the place is taken.</summary>
        bool RoomTake(long team, long slot);
        /// <summary>Cloud.kick_from_group(id): also one who is not in the room (never let in while it is open).</summary>
        void KickFromGroup(string id);
        /// <summary>
        /// Cloud.room_start: the host's START. "" when the match starts, else why it cannot (CANNOT START). THE HOOK:
        /// the online lane's ticket client begins an online room match from here (a paid room's t-&lt;tid&gt; ticket); this
        /// lane calls it and shows the answer, nothing else.
        /// </summary>
        string RoomStart();
        /// <summary>
        /// What RoomStart refuses now before anything is done (not the host, a match already starting, offline, a player
        /// missing, a member of the other app): RoomsFlow.Start asks it before a PAID room's fees move. "" when START may
        /// go on.
        /// </summary>
        string RoomStartWhy();

        /// <summary>Cloud's room_changed and rooms_changed signals (a player came, a card came or went).</summary>
        event Action RoomChanged;
        event Action RoomsChanged;
    }

    /// <summary>The game's server as the room screens use it (Godot's autoload "Server": ServerApi; ServerApiRooms is the real one).</summary>
    public interface IRoomsServer
    {
        List<object> Fees();
        List<object> CreateFees(bool paidTab);
        long PickFee(long fee);
        /// <summary>The team sizes a paid room may be made for now (ServerApi.PaidSizes), and the draft's kept while it is one of
        /// them, else the smallest (PickSize).</summary>
        List<object> PaidSizes();
        long PickSize(long size);
        string ClosedWhy(string what);
        /// <summary>W03: the paid rooms show (RoomsHooks.PaidShown: the server's paid switch on and this build may make the paid
        /// calls); false: the PAID CUSTOM tab, CREATE PAID, the ENTRY FEE and a room's paid chip are hidden, not greyed.</summary>
        bool PaidShown();
        /// <summary>The player has to say first that he is 18 or older (ServerApi.AsksAdult; not in Godot).</summary>
        bool AsksAdult();
        bool UpdateNeeded();
        bool Reachable();
        /// <summary>The server made no account for this phone (ServerApi.NoAccount), and why (FullText: ServerApi.NoAccountText).</summary>
        bool Full { get; }
        string FullText();
        List<object> OpenList { get; }
        long OpenMs { get; }
        long ServerOffset { get; }
        void FetchOpen(bool force);
        void FetchCode(string code, Action<bool, List<object>> done);
        void FetchChallenge(string tid, Action<bool, GDict> done);
        /// <summary>Server.card_for(code, host id): the PAID CUSTOM card of that room, empty when it has none.</summary>
        GDict CardFor(string code, string hostId);
        void CreateChallenge(GDict info, Action<ServerReply> done);
        void JoinChallenge(GDict card, Action<ServerReply> done);
        void StartChallenge(List<object> roster, Action<ServerReply> done);
        void InviteAll(Action<ServerReply> done);
        /// <summary>The host's KICK in its paid room on the game's server (ServerApi.KickPaid), and who paid for that room but its
        /// host, [{id, name}] (FetchRoll: done(false, null) with no answer).</summary>
        void KickPaid(string id);
        void FetchRoll(Action<bool, List<GDict>> done);
        /// <summary>This phone's account is out of its paid room without having left it: the room's ID, why (ServerApi.PutOut).</summary>
        event Action<string, string> PutOut;
        /// <summary>Server.paid: the paid challenge this phone is in ({} none).</summary>
        GDict Paid { get; }
        /// <summary>Server.room_paid(cloud): the challenge of the room this phone sits in ({} for a free room).</summary>
        GDict RoomPaid();
        /// <summary>Server.room_paid_again(cloud): the paid challenge this room's START went for while its match did not begin
        /// (empty: none), which START sends again.</summary>
        GDict RoomPaidAgain();
        /// <summary>The START of the paid challenge this phone is in came (ServerApi.StartKnown): its fee is in the match.</summary>
        bool PaidStartKnown();
        /// <summary>Server.coins (-1: not known) and its total (coins plus diamonds).</summary>
        long Coins { get; }
        long TotalCoins();
        long DepositCoins { get; }
        string DepositText();
        string WinText();
        string RefusedWhy(string err, string what);
        string ErrWhy(string err, string what, GDict data);
        /// <summary>Server.config_changed, open_changed and coins_changed.</summary>
        event Action ConfigChanged;
        event Action OpenChanged;
        event Action CoinsChanged;
    }

    /// <summary>The page's surroundings: what the lobby does for it (the lobby lane's side).</summary>
    public sealed class RoomsEnv
    {
        /// <summary>Time.get_ticks_msec.</summary>
        public Func<long> Ticks = () => UiTime.TicksMs;
        /// <summary>Cloud.unix_ms().</summary>
        public Func<long> UnixMs = () => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        /// <summary>Game.profile.name.</summary>
        public Func<string> PlayerName = () => "PLAYER";
        /// <summary>The social screens of the lobby in view (SocialHooks: friends, player cards, chats, over the same online
        /// service): what the room's page does with them (PROFILE and ADD FRIEND on a seat, INVITE, the chat box). Null: no
        /// lobby, and the page shows none of it.</summary>
        public Func<SocialLobby> Social = () => SocialHooks.Current;
        /// <summary>The page's X: back to the lobby.</summary>
        public Action Close = () => { };
        /// <summary>The X and Android back of a page opened from another one (RoomsHost: SELECT MODE): that page again. Null: Close.</summary>
        public Action GoBack;
        /// <summary>lobby_friends.gd _page_id is this page's: the page is the lobby's page now (not closed with X or back, not
        /// replaced by a popup of the lobby such as the ENTRY FEE question). A screen with no lobby: always.</summary>
        public Func<bool> Shown = () => true;
        /// <summary>lobby_friends.gd open(kind) for a page that is not the lobby's page now (Shown false): the page shown as the
        /// lobby's page again (RoomsHost.Open).</summary>
        public Action<string> Reopen = _ => { };
        /// <summary>lobby_friends.gd's is_instance_valid(lobby) and lobby.is_inside_tree(): the lobby the page belongs to is still up,
        /// so a server's answer that comes after it left does nothing (_pay_entry, _create_paid: a fee paid comes back by itself,
        /// ServerApi.follow_paid). A screen with no lobby: always.</summary>
        public Func<bool> Alive = () => true;
        /// <summary>LobbyCoins.confirm_fee(lobby, pc, ok, back): the paid card's ENTRY FEE question in the lobby's own frame, in
        /// the page's place: the coins lane's one copy, which follows the wallets (CoinsPopups.ConfirmFee). JOIN FOR n: ok, once
        /// it closed; CANCEL, X and back: cancel.</summary>
        public Action<GDict, Action, Action> ConfirmFee = (pc, ok, cancel) => { };
        /// <summary>LobbyCoins.not_enough(lobby, need, back): NOT ENOUGH COINS in the lobby's frame (CoinsPopups.NotEnough: its
        /// ADD COINS opens COINS; `need` 0: no fee named). CANCEL, X and back: back.</summary>
        public Action<long, Action> NotEnough = (need, back) => { };
        /// <summary>LobbyCoins.closed_notice(lobby, "paid", back): NOT AVAILABLE RIGHT NOW and why in the lobby's frame
        /// (CoinsPage.ClosedNotice). OK, X and back: back.</summary>
        public Action<Action> ClosedNotice = back => { };
        /// <summary>ARE YOU 18 OR OLDER? in the lobby's frame, in the page's place (the coins lane's CoinsAdult.Ask; not in Godot): YES,
        /// once the server has it: yes; NO, X and back: no.</summary>
        public Action<Action, Action> AskAdult = (yes, no) => { };
        /// <summary>lobby.dialogs.notice: a notice with one OK over the lobby, for a page that is not the lobby's page now
        /// (lobby_friends.gd _paid_error: the page that asked is not open).</summary>
        public Action<string, string> Notice = (title, text) => { };
        /// <summary>LobbyCoins.update_panel: UPDATE NEEDED over the online parts.</summary>
        public Action ShowUpdateNeeded = () => { };
        /// <summary>A secure random number (the made-up password of a PRIVATE room).</summary>
        public Func<long> Random = () => (long)(uint)System.Security.Cryptography.RandomNumberGenerator.GetInt32(int.MaxValue);
        /// <summary>The clipboard (DisplayServer.clipboard_get / _set).</summary>
        public Func<string> ClipboardGet = () => "";
        public Action<string> ClipboardSet = _ => { };
        /// <summary>The phone's share sheet (IShareSheet.ShareText with RoomTexts.SHARE_TITLE: false when it did not open);
        /// null where there is none (the Editor, tests), and then the room page has no SHARE. Not in the Godot game. Every
        /// RoomsEnv starts with the phone's (PhoneShare), so the host that makes one (the lobby's room screens) shows SHARE
        /// on a phone without wiring of its own.</summary>
        public Func<string, bool> ShareText = PhoneShare();
        /// <summary>The game's download page for an invite (ServerApi.UpdateUrl: the server's cfg update_url, which
        /// ServerApi.CleanUrl keeps on the game's own download site; "" for none): the registered ServerApi's.</summary>
        public Func<string> DownloadLink = ServerDownloadLink;

        /// <summary>Whether the game runs on a phone (Android: the only home of a share sheet); tests set their own.</summary>
        public static Func<bool> OnPhone = () => UnityEngine.Application.platform == UnityEngine.RuntimePlatform.Android;

        static readonly Func<string> ServerDownloadLink = () => Services.TryGet(out ServerApi api) ? api.UpdateUrl() ?? "" : "";

        /// <summary>The share sheet a new RoomsEnv starts with: on a phone, the registered IPlatform's when it has one
        /// (IShareSheet: App's Platform), under RoomTexts.SHARE_TITLE; null in the Editor, in tests and on a platform with
        /// none.</summary>
        public static Func<string, bool> PhoneShare()
        {
            if (OnPhone == null || !OnPhone() || !Services.TryGet(out IPlatform platform) || !(platform is IShareSheet sheet))
                return null;
            return text => sheet.ShareText(text, RoomTexts.SHARE_TITLE);
        }
    }
}
