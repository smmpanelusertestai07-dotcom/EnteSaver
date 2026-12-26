// Social lane, for the integration pass (it needs main's Lobby, UI/Screens/Lobby): the lobby's social screens on main's
// Lobby, as lobby.gd builds and runs them (friends.on_lobby_ready, process, on_lobby_exit; team.build, social.build and
// VoiceButtons.lobby_pill into the lobby's root). SocialOnLobby.Build makes a SocialLobby over the Lobby through
// LobbySocialDialogs (an ISocialDialogs over its LobbyDialogs whose Root is the Lobby: the social arrow, the TEAM bar,
// the voice pill and the notices sit over the lobby's controls and under its popups, and the search tab is brought
// back on top, as lobby.gd's SearchLayer is), fills the lobby's side of SocialEnv (LobbyEnv: START's lock while a match
// loads, UPDATE NEEDED, the name editor, the TEAM box, the player card, the lobby's controls hidden under PROFILE, the
// clipboard, the pages other lanes build), then Ready and SocialHooks.Attach; Leave is on_lobby_exit's part.
// LobbyHooks.OpenFriends / OpenProfile point at OpenFriends / OpenProfile (the stand-in page while no social screens
// are up). App/SocialIntegration.cs runs it for the game; SocialOnLobbyTests hold it to that.
using System;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Save;
using WolfArena.Server;

namespace WolfArena.UI
{
    /// <summary>The lobby's popup layer (lobby_dialogs.gd: main's LobbyDialogs) as the social screens use it.</summary>
    public sealed class LobbySocialDialogs : ISocialDialogs
    {
        readonly Lobby lobby;

        public LobbySocialDialogs(Lobby lobby) => this.lobby = lobby ?? throw new ArgumentNullException(nameof(lobby));

        LobbyDialogs D => lobby.Dialogs;

        /// <summary>The Lobby itself (its popups go in it too: LobbyDialogs adds each to it).</summary>
        public VisualElement Root => lobby;

        public VisualElement Modal => D.Modal;

        public Action OnBack
        {
            get => D.OnBack;
            set => D.OnBack = value;
        }

        public event Action ModalClosed
        {
            add => D.ModalClosed += value;
            remove => D.ModalClosed -= value;
        }

        public UiBox OpenModal(string title, float width = 980f, bool top = false) => D.OpenModal(title, width, top);

        public VisualElement Host(VisualElement page, Action back = null, bool covers = false) => D.Host(page, back, covers);

        public SocialPage OpenPage(string title, bool sideTabs = true)
        {
            LobbyDialogs.Page p = D.OpenPage(title, sideTabs);
            return new SocialPage { tabs = p.tabs, foot = p.foot, body = p.body, title = p.title };
        }

        public void CloseModal() => D.CloseModal();

        public void Back() => D.Back();

        public void Confirm(string title, string text, string okText, Action onOk, Action onCancel = null, bool danger = false) =>
            D.Confirm(title, text, okText, onOk, onCancel, danger);

        public void Notice(string title, string text) => D.Notice(title, text);
    }

    /// <summary>The lobby's social screens on main's Lobby: Build when the lobby is up, Leave when it goes.</summary>
    public static class SocialOnLobby
    {
        /// <summary>
        /// friends.on_lobby_ready with the lobby's controls built (Lobby.Ready done): a SocialLobby over `lobby`, the
        /// game's `link` and `env` (its hooks the lobby has are filled: LobbyEnv), Ready, the search tab back on top
        /// and SocialHooks.Attach (FRIENDS, PROFILE, the TEAM box's code row read it from then on).
        /// </summary>
        public static SocialLobby Build(Lobby lobby, GameState game, ISocialLink link, SocialEnv env = null)
        {
            if (lobby == null)
                throw new ArgumentNullException(nameof(lobby));
            var social = new SocialLobby(game, link, new LobbySocialDialogs(lobby), LobbyEnv(lobby, env));
            social.Ready();
            lobby.EmoteMade += social.TellEmote;
            lobby.SearchLayer?.BringToFront();      // (lobby.gd: the search tab hangs over everything the lobby opens)
            SocialHooks.Attach(social);
            return social;
        }

        /// <summary>on_lobby_exit's social part (SocialLobby.Exit: the links, the pages, the voice pill, the room card and
        /// the live room list) and SocialHooks.Detach.</summary>
        public static void Leave(SocialLobby social)
        {
            if (social == null)
                return;
            SocialHooks.Detach(social);
            social.Exit();
        }

        /// <summary>JOIN on an invitation in a friend's chat: the lobby's CUSTOM ROOM list, then that room as its ID typed there goes,
        /// with the password of the invitation (RoomsFlow asks what it asks there: LEAVE YOUR GROUP?, a paid room's fee). A player
        /// who is in a room already gets his room's page, as with CUSTOM ROOM.</summary>
        public static void JoinRoom(Lobby lobby, string code, string pin)
        {
            LobbyHooks.OpenRooms?.Invoke(lobby, "rooms");
            RoomsScreen rooms = RoomsHost.Screen;
            if (rooms == null || !ReferenceEquals(RoomsHost.Owner, lobby) || rooms.Page != "rooms")
                return;
            if (pin.Length == 0)
                rooms.Flow.JoinById(code);
            else
                rooms.Flow.JoinPublic(code, pin, RoomsHooks.Link.ByCode(code), null);
        }

        /// <summary>The lobby's side of SocialEnv: each hook `env` leaves null that the lobby has.</summary>
        public static SocialEnv LobbyEnv(Lobby lobby, SocialEnv env = null)
        {
            env ??= new SocialEnv();
            env.MatchLoading ??= () => lobby.StartButton != null && lobby.StartButton.Disabled;     // (lobby.start_btn.disabled)
            env.UpdateNeeded ??= () => Services.TryGet(out ServerApi api) && api.UpdateNeeded();
            env.ShowUpdatePanel ??= () => LobbyWallets.UpdatePanel(lobby);
            env.EditName ??= () => lobby.Dialogs.EditName();
            env.RefreshSizeBox ??= () => lobby.Dialogs.RefreshSizeBox();
            env.JoinRoom ??= (code, pin) => JoinRoom(lobby, code, pin);
            env.PlayerCardChanged ??= () => lobby.RefreshPlayerCard();
            env.ViewportWidth ??= () => lobby.Viewport.x;
            env.ShowLobby ??= on =>                                                                 // (lobby._main_ui.visible)
            {
                if (lobby.MainUi != null)
                    UiLayout.SetVisible(lobby.MainUi, on);
            };
            env.OpenOther ??= kind => OpenOther(lobby, kind);
            env.ShowEmote ??= lobby.ShowEmote;
            env.PillPlace ??= lobby.PillPlace;                                                      // [sp-lineup] lobby.pill_place()
            env.PillWaits ??= lobby.PillWaits;
            env.WardrobeOpen ??= () => Wardrobe.IsOpenOn(lobby);                                    // [sp-lineup] lobby.wardrobe != null
            if (Services.TryGet(out IPlatform platform))
            {
                env.ClipboardSet ??= text => platform.ClipboardSet(text);
                env.ClipboardGet ??= () => platform.ClipboardGet();
            }
            return env;
        }

        /// <summary>LobbyHooks.OpenFriends: FRIENDS (lobby_friends.gd open(kind)) while the social screens are up, else
        /// the stand-in page.</summary>
        public static void OpenFriends(Lobby lobby, string kind)
        {
            if (!SocialHooks.OpenFriends(kind))
                LobbyHooks.StubPage(lobby, Lobby.FriendsTitle(kind));
        }

        /// <summary>LobbyHooks.OpenProfile: PROFILE (lobby_profile.gd open) while the social screens are up, else the
        /// stand-in page.</summary>
        public static void OpenProfile(Lobby lobby)
        {
            if (!SocialHooks.OpenProfile())
                LobbyHooks.StubPage(lobby, "PROFILE");
        }

        /// <summary>LobbyHooks.ProfileOpen: lobby.gd's `profile_ui.layer`, PROFILE open over `lobby` (the social screens'
        /// page, SocialProfile.Layer, inside that lobby).</summary>
        public static bool ProfileOpen(Lobby lobby)
        {
            VisualElement layer = SocialHooks.Current?.Profile.Layer;
            return layer != null && lobby != null && lobby.Contains(layer);
        }

        /// <summary>LobbyHooks.CloseProfile: `profile_ui.close()` for Android back (lobby.gd _notification): PROFILE
        /// closes and the lobby's own controls come back.</summary>
        public static void CloseProfile(Lobby lobby)
        {
            if (ProfileOpen(lobby))
                SocialHooks.Current.Profile.Close();
        }

        /// <summary>lobby_friends.gd open(kind) for the kinds other lanes build: the CUSTOM ROOM pages ("rooms", "room":
        /// LobbyHooks.OpenRooms when set) and PLAY WITHOUT INTERNET ("local": LobbyHooks.OpenLocal when set, the lan
        /// lane's page); a stand-in page until they are in. Not as Godot (OWNER CHANGE 15 Dec): "local" opens nothing
        /// while LobbyRules.LAN_SHOWN is off, as Lobby.OpenFriends("local"), even when the lan lane's hook is in.</summary>
        public static void OpenOther(Lobby lobby, string kind)
        {
            if (kind == "local" && !LobbyRules.LAN_SHOWN)
                return;
            if ((kind == "rooms" || kind == "room") && LobbyHooks.OpenRooms != null)
                LobbyHooks.OpenRooms(lobby, kind);
            else if (kind == "local" && LobbyHooks.OpenLocal != null)
                LobbyHooks.OpenLocal(lobby);
            else
                LobbyHooks.StubPage(lobby, Lobby.FriendsTitle(kind));
        }
    }
}
