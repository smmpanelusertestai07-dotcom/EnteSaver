// Social lane: the seams of the lobby's social screens. ISocialLink is the online service as the FRIENDS window,
// PROFILE's player cards and the social panel use it (the game's Cloud through CloudSocialLink; tests a fake);
// SocialEnv is the lobby's side (its clock, clipboard, name editor, chat panel, group, rooms and update panel);
// ISocialDialogs is the lobby's popup layer (lobby_dialogs.gd open_modal / open_page / confirm / notice), which the
// lobby lane's LobbyDialogs gives through a thin adapter (SocialDialogs is the stand-alone one). The screens
// themselves (SocialFriends, SocialProfile, SocialPanel) are put together by SocialLobby.
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Net.Protocol;

namespace WolfArena.UI
{
    /// <summary>The online service (scripts/cloud.gd) as the social screens use it.</summary>
    public interface ISocialLink
    {
        /// <summary>Cloud.my_id: this phone's player id ("" until its key exists).</summary>
        string MyId { get; }

        /// <summary>Cloud.status: "preparing", "connecting", "online" or "offline".</summary>
        string Status { get; }

        /// <summary>Cloud.relay_refused: why the relay said no ("" none).</summary>
        string RelayRefused { get; }

        /// <summary>Cloud.peers: players online now, id -> {"name", "bundle", "pk", "seen", "im"}.</summary>
        GDict Peers { get; }

        /// <summary>Cloud.directory: player cards, id -> {"name", "bundle", "avatar", "banner", "level", "signature",
        /// "career", "ts", "v"}.</summary>
        GDict Directory { get; }

        /// <summary>Cloud.friend_requests: the profile's friend_in, id -> {"name", "t"}.</summary>
        GDict FriendRequests { get; }

        /// <summary>Cloud.opponent: the player a challenge waits for or the match is against ({"id", "name", ...}).</summary>
        GDict Opponent { get; }

        string OfflineLine();
        void StartLobby();
        void StartDirectory(string by);
        void StopDirectory(string by);

        /// <summary>[Unity only] Cloud.AskCard and CardAsked: one player's card asked for by the whole ID ("" nobody any more), and
        /// what came of it: "asking", "here" (in Directory), "none" (nobody has this ID), "" not the one asked for.</summary>
        void AskCard(string id);
        string CardAsked(string id);

        /// <summary>[Unity only] Cloud.RefuseChallengeCode: a no after ACCEPT, while the duel is still on its way: its room is left
        /// and the challenger told.</summary>
        void CallOffAccepted();

        bool PeerInMatch(string id);
        bool FriendAsked(string id);
        bool RequestFriend(string id);
        void AnswerFriend(string id, bool accept);

        /// <summary>Cloud.requests_allowed: the FRIEND REQUESTS switch (SETTINGS, ONLINE).</summary>
        bool RequestsAllowed();

        /// <summary>Cloud.friend_changes_kept: false while the profile is read-only (its changes would be lost).</summary>
        bool FriendChangesKept();

        string WaitingFor();
        /// <summary>That player has accepted: his match with this phone is being made (Cloud.ChallengeAccepted).</summary>
        bool ChallengeAccepted();
        bool Invite(string id);
        void CancelInvite();
        bool HasInvite();
        GDict InviteFrom();
        void Answer(bool accept);
        void DropPlayer(string id);
        bool InRoom();
        bool InGroup();
        bool IsGroupLeader();

        /// <summary>LobbyTeam.members()'s ids (the group's players; empty out of a group).</summary>
        List<string> GroupMemberIds();

        /// <summary>LobbyTeam.group_max(): Cloud.GROUP_MAX.</summary>
        int GroupMax { get; }

        /// <summary>NetChat.unread(id), unread_total(), unread_key(): what the CHAT buttons and the badge count.</summary>
        long Unread(string id);
        long UnreadTotal();
        string UnreadKey();

        /// <summary>NetChat.messages(id): [ts, mine, text] per message, oldest first.</summary>
        List<object> Messages(string id);

        // ---- the group (Cloud's group API, GROUPS.txt 3) as the TEAM bar, its panel, the invites and the keypad use it

        /// <summary>Cloud.group: {} | {"gid", "leader", "members", "status", "mode", "size"} (+ "room" in a room).</summary>
        GDict Group { get; }
        /// <summary>The rules of the custom room this phone is in, its host's (Cloud.RoomRulesNow; {} without one).</summary>
        GDict RoomRulesNow { get; }

        /// <summary>Cloud.group_members(): [{"id", "name", "bundle", "leader", "me", "team", "slot"}], leader first.</summary>
        List<object> GroupMembers();

        /// <summary>Cloud.search_found and search_needed: the search's progress (needed 0: not searching).</summary>
        long SearchFound { get; }
        long SearchNeeded { get; }

        /// <summary>Cloud.group_code(): the group's (or a solo's own) GROUP CODE digits.</summary>
        string GroupCode();

        /// <summary>Cloud.code_open(): the leader's JOIN BY CODE is on.</summary>
        bool CodeOpen();

        /// <summary>Cloud.set_code_join(on): the leader's (or a solo's) JOIN BY CODE.</summary>
        void SetCodeJoin(bool on);

        /// <summary>Cloud.code_state: this phone's own JOIN BY CODE ("", "asking", "waiting", "in", "full", "none",
        /// "said_no", "no_answer", "blocked", "failed").</summary>
        string CodeState { get; }

        /// <summary>Cloud.join_group_code(code): "" when the join went out, else why not (a notice).</summary>
        string JoinGroupCode(string code);

        /// <summary>Not in Godot (Tools/ported_from/gap_away.txt): the join by code has heard nothing for a while: the leader may be in
        /// another app (Cloud.CodeQuiet), and it ends at this player's word (Cloud.CancelGroupCode).</summary>
        bool CodeQuiet();
        void CancelGroupCode();

        /// <summary>Cloud.answer_code_ask(id, yes): the answer sent ({"t": "gin" ...} let in; {} the ask ran out).</summary>
        GDict AnswerCodeAsk(string id, bool accept);

        void KickFromGroup(string id);
        void LeaveGroup();

        /// <summary>Cloud.group_invite(id): false when it cannot go out.</summary>
        bool GroupInvite(string id);

        /// <summary>Cloud.group_invite_from(): the GROUP INVITE waiting here ({"id", "name", ...}; {} none).</summary>
        GDict GroupInviteFrom();
        void AnswerGroupInvite(bool accept);

        /// <summary>Cloud.set_group_team(id, team, slot): the leader moves a member (TEAMS).</summary>
        bool SetGroupTeam(string id, long team, long slot);

        /// <summary>Cloud.friend_key(id): the friend's public key ("" until their player card came).</summary>
        string FriendKey(string id);

        /// <summary>Cloud.send_friend_chat(id, text) / send_group_chat(text): "" sent, else the reason (NetChat).</summary>
        string SendFriendChat(string id, string text);
        string SendGroupChat(string text);

        /// <summary>The player's emote in the lobby to his group (not in Godot; Cloud.SendGroupEmote): "" sent, else the reason.</summary>
        string SendGroupEmote(long emote) => "NO GROUP";

        /// <summary>Who of the team is ready, and the bell (not in Godot; Cloud.Ready.cs; who is not has "ready" false in
        /// GroupMembers): this player's own word, a page of the lobby that pauses it, seconds until he can ring again, his ring for
        /// these members ("" it went, else why not), and one for him: whose.</summary>
        bool ReadyWord() => true;
        void SetReady(bool on) { }
        void PauseReady(bool on) { }
        double BellIn() => 0.0;
        string RingBell(IReadOnlyList<string> ids) => "NO GROUP";
        event Action<string> BellRung { add { } remove { } }

        /// <summary>A friend of the group makes one in his lobby: which, his id.</summary>
        event Action<int, string> GroupEmoteFrom { add { } remove { } }

        /// <summary>NetChat.mark_read(id), group_messages(gid) ([ts, mine, who, text]), group_unread(gid),
        /// group_mark_read(gid).</summary>
        void MarkRead(string id);
        List<object> GroupMessages(string gid);
        long GroupUnread(string gid);
        void GroupMarkRead(string gid);

        /// <summary>Cloud.code_asked(from_id, from_name): a player typed this group's code while JOIN BY CODE is off.</summary>
        event Action<string, string> CodeAsked;

        event Action PeersChanged;
        event Action FriendsChanged;
        event Action DirectoryChanged;
        event Action GroupChanged;
        event Action InviteCancelled;
        event Action<string> Invited;
        event Action<string> InviteFailed;
        event Action<bool, string> InviteAnswered;
        event Action<string> FriendChatChanged;

        /// <summary>Cloud.group_invited(from_name): a GROUP INVITE waits (the panel's invite sound).</summary>
        event Action<string> GroupInvited;

        /// <summary>Cloud.group_chat_changed: a TEAM / ROOM chat message came in or went out (the panel's message sound).</summary>
        event Action GroupChatChanged;
    }

    /// <summary>The lobby's side of the social screens (what lobby.gd gives them). Every member may stay null: the
    /// screens then do without (no clipboard, no chat panel...).</summary>
    public sealed class SocialEnv
    {
        /// <summary>Time.get_unix_time_from_system(), whole seconds.</summary>
        public Func<long> UnixNow;

        /// <summary>The phone's time zone (seconds east of UTC) for PLAYING SINCE.</summary>
        public Func<long> TzBiasS;

        /// <summary>DisplayServer.clipboard_set.</summary>
        public Action<string> ClipboardSet;

        /// <summary>lobby.start_btn.disabled: a match loads (no popups, no notices then).</summary>
        public Func<bool> MatchLoading;

        /// <summary>Server.update_needed(): a version the server no longer takes challenges nobody.</summary>
        public Func<bool> UpdateNeeded;

        /// <summary>LobbyCoins.update_panel(lobby): UPDATE NEEDED.</summary>
        public Action ShowUpdatePanel;

        /// <summary>The lobby's name editor (the name card's EDIT).</summary>
        public Action EditName;

        /// <summary>LobbyNet.open(lobby, id, who, back): a friend's chat ("friends": back to the FRIENDS tab,
        /// "card:&lt;tab&gt;": back to their player card, "": just close). The chat panel it opens is an element named
        /// "ChatWindow" inside the open modal, with the friend's id as its meta "id" (UiLayout.SetMeta): the notices and
        /// sounds check it (a message from the friend on screen makes no notice).</summary>
        public Action<string, string, string> OpenChat;

        /// <summary>lobby_friends.gd open(kind) for the kinds this lane does not build: "rooms", "room", "local".</summary>
        public Action<string> OpenOther;

        /// <summary>lobby.team.ask_friend(id, who): the social panel's "+" (a GROUP INVITE).</summary>
        public Action<string, string> AskFriendToGroup;

        /// <summary>LobbySocial.open_pad: the social panel's GROUP CODE keypad.</summary>
        public Action OpenGroupCode;

        /// <summary>_on_modal_closed's group part: a GROUP INVITE that waited behind a popup shows now (when one waits).</summary>
        public Action GroupInviteWaiting;

        /// <summary>lobby.team.on_answered(accepted, who): a challenge this phone sent was answered.</summary>
        public Action<bool, string> InviteAnswered;

        /// <summary>The lobby's player card (picture, name, level) after a NAME CARD change.</summary>
        public Action PlayerCardChanged;

        /// <summary>The viewport's width (PROFILE's name card is 0.3 of it, 384 to 460 px).</summary>
        public Func<float> ViewportWidth;

        /// <summary>The lobby's own controls while PROFILE covers them (false: hidden).</summary>
        public Action<bool> ShowLobby;

        /// <summary>A friend of the group makes an emote (his id, which): on his figure in the line-up (Lobby.ShowEmote).</summary>
        public Action<string, int> ShowEmote;

        /// <summary>lobby.wardrobe != null: the WARDROBE is open (the social arrow hides).</summary>
        public Func<bool> WardrobeOpen;

        /// <summary>DisplayServer.clipboard_get (the GROUP CODE keypad's PASTE).</summary>
        public Func<string> ClipboardGet;

        /// <summary>lobby.dialogs.refresh_size_box(): the mode card's TEAM box follows the group.</summary>
        public Action RefreshSizeBox;

        /// <summary>JOIN on an invitation in a friend's chat (SocialChat.Ticket.cs; not in Godot): the room's ID and the password
        /// that came with it ("" none).</summary>
        public Action<string, string> JoinRoom;

        /// <summary>The voice pill's place under the hero (voice_buttons.gd _process): the camera's unproject_position of
        /// the hero's feet + LIFT in panel points, null when there is no camera or hero or the point is behind the camera.</summary>
        public Func<Vector2?> HeroScreenPoint;

        /// <summary>lobby.pill_place(): where the lobby puts the voice pill (the group's line-up beside the name plate, the
        /// solo view's spot over the chat strip), its top-left in panel points; null (Vector2.INF): under the hero.</summary>
        public Func<Vector2?> PillPlace;

        /// <summary>The lobby has a place for the voice pill and does not know it yet: its elements get their places with the
        /// first layout, after the first frame (Godot's have them at once). The pill is not drawn until then.</summary>
        public Func<bool> PillWaits;

        /// <summary>Game.cloud: the game's online service once something asked for it (null before): the rooms' part of
        /// lobby_friends.gd process and on_lobby_exit (SocialLobby.Rooms). Null with CloudService: no rooms' part.</summary>
        public Func<Cloud> GameCloud;

        /// <summary>Game.cloud_service(): the online service, made on first use (the live room list needs one).</summary>
        public Func<Cloud> CloudService;

        public long Now() => UnixNow != null ? UnixNow() : DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        public long Bias() => TzBiasS != null ? TzBiasS() : SocialTexts.LocalBiasS();
        public bool Loading() => MatchLoading != null && MatchLoading();
        public bool NeedsUpdate() => UpdateNeeded != null && UpdateNeeded();
    }

    /// <summary>open_page's parts: the side tabs, the foot strip under them, the content column and the title.</summary>
    public sealed class SocialPage
    {
        public UiBox tabs, foot, body;
        public Label title;
    }

    /// <summary>The lobby's popup layer (lobby_dialogs.gd) as the social screens use it: one popup or page at a time.</summary>
    public interface ISocialDialogs
    {
        /// <summary>The element the layers and notices go in (the lobby's UI root).</summary>
        VisualElement Root { get; }

        /// <summary>The open popup or page; null when none is open.</summary>
        VisualElement Modal { get; }

        /// <summary>The open popup's own way back (meta "on_back"): its X and Android back call it instead of closing.</summary>
        Action OnBack { get; set; }

        /// <summary>modal_closed: a popup closed (also when another one replaces it).</summary>
        event Action ModalClosed;

        UiBox OpenModal(string title, float width = 980f, bool top = false);

        /// <summary>LobbyDialogs.Host: a layer the caller builds whole (the social panel), shown as the open popup (one
        /// at a time, touches stop there); `back` is its own way back (null: it closes). `covers`: it fills the whole screen
        /// (LobbyDialogs.COVERS); the friends' side panel, the chat and the TEAM panel leave most of the yard in sight, so false
        /// is what it is when nothing is said. Returns the modal.</summary>
        VisualElement Host(VisualElement page, Action back = null, bool covers = false);
        SocialPage OpenPage(string title, bool sideTabs = true);
        void CloseModal();
        void Back();
        void Confirm(string title, string text, string okText, Action onOk, Action onCancel = null, bool danger = false);
        void Notice(string title, string text);
    }
}
