// Social lane: the lobby's social screens put together (lobby_friends.gd, lobby_profile.gd, lobby_social.gd, lobby_team.gd,
// lobby_net.gd and voice_buttons.gd's lobby pill). The lobby makes one SocialLobby over its UI root (ISocialDialogs: its
// LobbyDialogs through an adapter), the game's Cloud (CloudSocialLink) and its own side (SocialEnv), calls Ready when it
// is up, Process every frame and Exit when it leaves; SocialHooks is what its buttons call (the FRIENDS button, the
// player card top left, the social arrow, the chat strip, the name plates, the mode card's TEAM box): OpenFriends,
// OpenProfile, OpenPlayer, OpenPanel, OpenChat, OpenGroupChat, OpenTeam, AskLeave, RefreshTeam, CodeRow, CodeNote,
// ChatTickerFriend. The SocialEnv hooks the lobby leaves null for this lane's own pages are filled here: OpenChat (the
// chat panel), AskFriendToGroup (the GROUP INVITE out), OpenGroupCode (the keypad), GroupInviteWaiting and
// InviteAnswered. With SocialEnv.GameCloud / CloudService it also runs lobby_friends.gd's rooms part (LobbyRooms: a
// PUBLIC room's card every frame, the live room list while a page with the meta "rooms_live" is open, both let go
// at the exit), and says WELCOME BACK once when this phone's progress came back from its restore copy
// (_say_welcome_back: the Cloud's restore, IRestoreNotice.Notice).
using System;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Save;

namespace WolfArena.UI
{
    /// <summary>The lobby's social screens: FRIENDS, PROFILE and the player card, the social panel, the notices.</summary>
    public sealed class SocialLobby
    {
        public SocialLobby(GameState game, ISocialLink link, ISocialDialogs dialogs, SocialEnv env = null)
        {
            Game = game ?? throw new ArgumentNullException(nameof(game));
            Link = link ?? throw new ArgumentNullException(nameof(link));
            Dialogs = dialogs ?? throw new ArgumentNullException(nameof(dialogs));
            Env = env ?? new SocialEnv();
            Friends = new SocialFriends(this);
            Profile = new SocialProfile(this);
            Panel = new SocialPanel(this);
            Team = new SocialTeam(this);
            Group = new SocialGroup(this);
            Chat = new SocialChat(this);
            // this lane's own pages where the lobby gives none
            Env.OpenChat ??= Chat.Open;
            Env.AskFriendToGroup ??= Team.AskFriend;
            Env.OpenGroupCode ??= Group.OpenPad;
            Env.GroupInviteWaiting ??= Group.ShowWaitingInvite;
            Env.InviteAnswered ??= Team.OnAnswered;
        }

        public GameState Game { get; }
        public ISocialLink Link { get; }
        public ISocialDialogs Dialogs { get; }
        public SocialEnv Env { get; }
        public SocialFriends Friends { get; }
        public SocialProfile Profile { get; }
        public SocialPanel Panel { get; }

        /// <summary>The group: the TEAM bar, its panel, the GROUP INVITE out, TEAMS (lobby_team.gd).</summary>
        public SocialTeam Team { get; }

        /// <summary>The GROUP INVITE in, the GROUP CODE keypad and the code's asks (lobby_friends.gd, lobby_social.gd).</summary>
        public SocialGroup Group { get; }

        /// <summary>The chat panel (lobby_net.gd).</summary>
        public SocialChat Chat { get; }

        /// <summary>The lobby's voice pill [mic | speaker] (null before Ready and after Exit).</summary>
        public VoiceButtons Voice { get; private set; }

        /// <summary>The lobby's one notice at the top (LobbyNet.toast).</summary>
        public SocialKit.ToastSlot ToastSlot { get; } = new SocialKit.ToastSlot();

        /// <summary>lobby_friends.gd's part of the rooms (NetRooms.hub().process, _follow_rooms, on_lobby_exit's room
        /// lines): run by Process and Exit when SocialEnv gives the Cloud (GameCloud or CloudService).</summary>
        public LobbyRooms Rooms { get; } = new LobbyRooms();

        /// <summary>_say_welcome_back's toast: its text and its caption.</summary>
        public const string WELCOME_BACK = "WELCOME BACK";
        public const string WELCOME_BACK_LINE = Login.BACK_LINE;

        static readonly Action NoTap = () => { };   // (_say_welcome_back's `func() -> void: pass`)

        bool ready;
        bool welcomeDue;                    // (_say_welcome_back.call_deferred(): the next Process says it)

        /// <summary>on_lobby_ready's social part: listen to the online service, the arrow at the right edge, and go
        /// online (friends and other players see this phone online as soon as the game is open); progress that came
        /// back from this phone's restore copy is said once, after this frame's work (_say_welcome_back.call_deferred():
        /// the next Process).</summary>
        public void Ready()
        {
            if (ready)
                return;
            ready = true;
            Friends.Connect();
            Group.Connect();
            Panel.Build(Dialogs.Root);
            Team.Build(Dialogs.Root);
            Voice = VoiceButtons.LobbyPill(this, Dialogs.Root);
            Under(Panel.Edge);
            Under(Team.Bar);
            Under(Voice);
            Link.GroupChanged += Team.OnGroupChanged;
            Link.GroupChanged += Chat.WatchGroup;
            Link.GroupEmoteFrom += OnGroupEmote;
            Link.BellRung += Team.OnBell;
            Link.StartLobby();
            Team.OnGroupChanged();          // (a group from before this lobby: back from a match)
            Chat.WatchGroup();
            if (Restore()?.Notice == true)
                welcomeDue = true;
        }

        void OnGroupEmote(int emote, string id) => Env.ShowEmote?.Invoke(id, emote);

        /// <summary>The own man makes emote `emote` in the lobby: the friends of the group see it on his figure there.</summary>
        public void TellEmote(int emote)
        {
            if (ready)
                Link.SendGroupEmote(emote);
        }

        /// <summary>A control of the lobby itself goes under the window that is open already: back from a custom room's match the
        /// room's page opens in the same frame, before these are built (Godot opens it a frame later: call_deferred).</summary>
        void Under(VisualElement control)
        {
            VisualElement window = Dialogs.Modal;
            if (window != null && window.parent == control.parent)
                control.PlaceBehind(window);
        }

        /// <summary>Game.cloud_service().restore: the game's DeviceRestore (Cloud.Restore, its notice: Core's
        /// IRestoreNotice) through SocialEnv.CloudService; null without one (no Cloud, none given to it yet, or a restore
        /// with no notice).</summary>
        IRestoreNotice Restore() => Env.CloudService?.Invoke()?.Restore as IRestoreNotice;

        /// <summary>lobby_friends.gd _say_welcome_back: "WELCOME BACK, once and quietly (a toast): this phone's progress
        /// came back from its restore copy after the login was gone (DeviceRestore; the login says it itself when it was
        /// still open)." Only while the notice still waits and this lobby is up (`lobby.is_inside_tree()`: Ready ran and
        /// Exit did not; the integration runs Process only while its lobby is on its panel); a tap only closes it.</summary>
        public void SayWelcomeBack()
        {
            IRestoreNotice back = Restore();
            if (back == null || !back.Notice || !ready)
                return;
            back.Notice = false;
            GameMarks.Mark("welcome back");
            Toast(WELCOME_BACK, WELCOME_BACK_LINE, NoTap);
        }

        /// <summary>process: every frame (nothing is allocated unless something changed or a timer is due).</summary>
        public void Process(double delta)
        {
            if (welcomeDue)
            {
                welcomeDue = false;
                SayWelcomeBack();
            }
            Friends.Process(delta);
            Profile.Process(delta);
            Panel.Process(delta);
            Team.Process(delta);
            Group.Process(delta);
            Chat.Process(delta);
            Voice?.Process(delta);
            ToastSlot.Step(delta);
            if (Env.GameCloud != null || Env.CloudService != null)
                Rooms.Process(delta, Env.GameCloud?.Invoke(), RoomsLive(), Env.CloudService);
        }

        /// <summary>_follow_rooms' want: the open popup or page shows the live room list (its meta "rooms_live").</summary>
        public bool RoomsLive()
        {
            VisualElement m = Dialogs.Modal;
            return m != null && UiLayout.HasMeta(m, "rooms_live");
        }

        /// <summary>on_lobby_exit's social part: the service outlives the lobby: its links here go, the player cards are
        /// not wanted any more and a challenge waiting is called off (presence stays on through a match).</summary>
        public void Exit()
        {
            if (!ready)
                return;
            ready = false;
            welcomeDue = false;             // (is_instance_valid(lobby): the lobby that went says nothing)
            Friends.Disconnect();
            Group.Disconnect();
            Link.GroupChanged -= Team.OnGroupChanged;
            Link.GroupChanged -= Chat.WatchGroup;
            Link.GroupEmoteFrom -= OnGroupEmote;
            Link.BellRung -= Team.OnBell;
            Profile.OnLobbyExit();
            Panel.Unbuild();
            Team.Unbuild();
            Chat.Drop();
            Voice?.Drop();                  // (TALK let go: no talking on behind the lobby)
            Voice = null;
            ToastSlot.Drop();
            Rooms.Exit(Env.GameCloud?.Invoke());   // (a public room's card and the live list go with the lobby)
        }

        /// <summary>LobbyNet.toast: a notice at the top of the lobby (a newer one takes its place). Its tap never takes a coins page
        /// away (an order may be on it): what it would open waits.</summary>
        public UiButton Toast(string text, string caption, Action onTap, string iconName = "v_player", float top = SocialKit.TOAST_TOP) =>
            SocialKit.Toast(ToastSlot, Dialogs.Root, text, caption, () =>
            {
                if (!PopupFrames.IsCoins(Dialogs.Modal))
                    onTap?.Invoke();
            }, iconName, top);

        /// <summary>Audio.play(name, db, pitch).</summary>
        public void Play(string sound, double db, double pitch = 1.0)
        {
            if (Services.TryGet<IAudio>(out var audio))
                audio.Play(sound, db, pitch);
        }

        /// <summary>Input.vibrate_handheld(ms) (the callers check SETTINGS' VIBRATION themselves, as Godot's).</summary>
        public void Vibrate(int ms)
        {
            if (Services.TryGet<IPlatform>(out var platform))
                platform.Vibrate(ms);
        }

        /// <summary>Game.vibrate(ms, kind): a buzz when that kind of buzz is on and the phone can (a mobile build).</summary>
        public void VibrateKind(int ms, string kind)
        {
            if (Game.VibrationOn(kind) && Services.TryGet<IPlatform>(out var platform) && platform.HasFeature("mobile"))
                platform.Vibrate(ms);
        }

        /// <summary>LobbyNet.alert: an invite or a challenge (ui_invite and a short buzz) or a message (ui_msg).</summary>
        public void Alert(bool invite)
        {
            Play(invite ? "ui_invite" : "ui_msg", -4.0);
            if (invite)
                VibrateKind(120, "lobby");
        }
    }

    /// <summary>What the lobby's buttons call (the lobby lane's LobbyHooks.OpenFriends / OpenProfile point here): the
    /// lobby's SocialLobby while it is up (Attach / Detach).</summary>
    public static class SocialHooks
    {
        /// <summary>The lobby's social screens (null: no lobby).</summary>
        public static SocialLobby Current { get; private set; }

        public static void Attach(SocialLobby lobby) => Current = lobby;

        public static void Detach(SocialLobby lobby)
        {
            if (Current == lobby)
                Current = null;
        }

        /// <summary>lobby.friends.open(kind, back): FRIENDS on "friends", "requests" or "online" ("rooms", "room", "local":
        /// SocialEnv.OpenOther); `back` keeps the list where it was (back from a chat). The lobby lane's kind "social"
        /// (lobby.gd invite_for_duel / ADD's "invite": social.open("friends")) is the social panel's FRIENDS tab. False
        /// without a lobby.</summary>
        public static bool OpenFriends(string kind = "online", bool back = false)
        {
            if (Current == null)
                return false;
            if (kind == "social")
                Current.Panel.Open("friends");
            else
                Current.Friends.Open(kind, back);
            return true;
        }

        /// <summary>lobby.profile_ui.open(tab): PROFILE on "career", "history", "namecard" or "blocked".</summary>
        public static bool OpenProfile(string tab = "career")
        {
            if (Current == null)
                return false;
            Current.Profile.Open(tab);
            return true;
        }

        /// <summary>lobby.profile_ui.open_player(id, back): another player's card.</summary>
        public static bool OpenPlayer(string id, string back = "")
        {
            if (Current == null)
                return false;
            Current.Profile.OpenPlayer(id, back);
            return true;
        }

        /// <summary>lobby.social.open(tab): the social panel ("friends", "recent"; "" the last one).</summary>
        public static bool OpenPanel(string tab = "")
        {
            if (Current == null)
                return false;
            Current.Panel.Open(tab);
            return true;
        }

        /// <summary>LobbyNet.open(lobby, id, who, back): a friend's chat (the chat strip, a notice). False without a lobby.</summary>
        public static bool OpenChat(string id, string who, string back = "")
        {
            if (Current == null)
                return false;
            Current.Chat.Open(id, who, back);
            return true;
        }

        /// <summary>LobbyNet.open_group(lobby): the TEAM / ROOM chat (in a group or room). False without a lobby.</summary>
        public static bool OpenGroupChat(string back = "")
        {
            if (Current == null)
                return false;
            Current.Chat.OpenGroup(back);
            return true;
        }

        /// <summary>Lobby.chat_ticker_friend(): whose chat the chat strip opens ("" none).</summary>
        public static string ChatTickerFriend() => Current != null ? SocialChat.TickerFriend(Current.Game, Current.Link) : "";

        /// <summary>lobby.team.open_panel(): the TEAM panel (a name plate's tap in the group's line-up).</summary>
        public static bool OpenTeam()
        {
            if (Current == null)
                return false;
            Current.Team.OpenPanel();
            return true;
        }

        /// <summary>lobby.team.ask_leave(): EXIT GROUP / DISBAND GROUP asked first (the name plate's leave glyph).</summary>
        public static bool AskLeave()
        {
            if (Current == null)
                return false;
            Current.Team.AskLeave();
            return true;
        }

        /// <summary>lobby.team.refresh(): the TEAM bar follows SELECT MODE.</summary>
        public static bool RefreshTeam()
        {
            if (Current == null)
                return false;
            Current.Team.Refresh();
            return true;
        }

        /// <summary>lobby.team.code_row(code, leader): the GROUP CODE with COPY for the mode card's TEAM box (null without a
        /// lobby).</summary>
        public static VisualElement CodeRow(string code, bool leader) => Current?.Team.CodeRow(code, leader);

        /// <summary>lobby.team.code_note(): a member's line while the leader's JOIN BY CODE is off.</summary>
        public static VisualElement CodeNote() => SocialTeam.CodeNote();
    }
}
