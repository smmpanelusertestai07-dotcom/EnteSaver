// unity/sp-start: Assets/WolfArena/Scripts/UI/Screens/Search/LobbyOnline.Lobby.cs, assembly WolfArena.UI.
// The search side as the lobby's online lane (LobbyHooks.Online: App/MatchmakeHooks.cs sets it to the app's LobbyOnline):
// lobby.gd _start's online routes and the TEAM box's code row, with the lobby (Lobby) handed over as the search side's
// ISearchLobby (SearchLobby), and the lobby this side serves from when it shows (lobby_friends.gd on_lobby_ready's
// _connect_net: Serve). So LONE WOLF SOLO's QUICK MATCH, the group's DUEL and DUO / SQUAD search the match server
// (MatchSearch: POST /v1/match/ticket) with the search tab, and a seat loads the online match over the lobby
// (LobbyFriends._on_net_session: Lobby.LoadMatch(true); the TeamArenaNet scene plays it, its results go back to the lobby)
// as the Godot game's lobby did, where the lobby said NOT AVAILABLE RIGHT NOW before.
using System;
using UnityEngine.UIElements;
using WolfArena.Core;

namespace WolfArena.UI
{
    public sealed partial class LobbyOnline : ILobbyOnline
    {
        /// lobby.gd _start's online routes (ILobbyOnline.Start): Start with the lobby as this side's ISearchLobby.
        string ILobbyOnline.Start(Lobby l, string route, int size) => Start(SearchSide(l), route, size);

        /// LobbyTeam.code_row / code_note (ILobbyOnline.CodeRow): CodeRow with the lobby as this side's ISearchLobby.
        VisualElement ILobbyOnline.CodeRow(Lobby l, bool member) => CodeRow(SearchSide(l), member);

        /// lobby_friends.gd on_lobby_ready (_connect_net): the lobby shown is the one this side serves from now on
        /// (Attach), before any START of its own: a member's phone follows its leader's search on it (FollowLeader), a
        /// seat or a room's match loads on it. The same lobby again keeps what it had (its DUEL waiting, its match
        /// loading); null serves nothing.
        public void Serve(Lobby l)
        {
            if (l != null)
                Attach(SearchSide(l));
        }

        /// The lobby this side serves (null: none, or one that is not a Lobby: the tests' fake lobbies).
        public Lobby ServedLobby => lobby is SearchLobby s ? s.Lobby : null;

        // the lobby as this side's ISearchLobby: the one it holds for that lobby already, else a new one (Attach tells a
        // new lobby from the same one by its Root)
        ISearchLobby SearchSide(Lobby l)
        {
            if (l == null)
                return null;
            return lobby is SearchLobby s && ReferenceEquals(s.Lobby, l) ? lobby : new SearchLobby(l);
        }
    }

    /// The lobby (lobby.gd) as the search side asks for it (ISearchLobby): its popups (lobby.dialogs), START's grey
    /// (start_btn.disabled), load_match (an online one as LobbyFriends._on_net_session loads it: Lobby.LoadMatch(true)),
    /// update_start_gate and _open_friends. The paid invites over a bare lobby (PaidInvitePopup, the one that asks for
    /// Bare, JoinInvite and Toast) show only while the paid rooms do ([sp-coins] W03: CoinsPopups.PaidInvitesNow).
    public sealed class SearchLobby : ISearchLobby
    {
        /// [sp-coins] LobbyFriends.join_invite(card) for an invite's JOIN: the PAID list, then that room's JOIN, its ENTRY
        /// FEE asked first (App/RoomsIntegration.cs: RoomsHost.JoinInvite; null: nothing).
        public static Action<Lobby, GDict> JoinPaid;

        /// The lobby asked.
        public Lobby Lobby { get; }

        public SearchLobby(Lobby lobby)
        {
            Lobby = lobby ?? throw new ArgumentNullException(nameof(lobby));
        }

        /// The lobby's element (its leaving the panel ends a search still running: NetMatch's _exit_tree).
        public VisualElement Root => Lobby;

        /// lobby.dialogs.
        public IPopupFrame Dialogs => Lobby.Dialogs;

        /// start_btn.disabled (false before the lobby's controls are built).
        public bool StartDisabled => Lobby.StartButton != null && Lobby.StartButton.Disabled;

        /// load_match, or _on_net_session's for an online match (Lobby.LoadMatch(online)). A match card already over the lobby
        /// goes when the new one is up (a seat that came under a warm-up's card).
        public void LoadMatch(bool online)
        {
            Loading was = Lobby.Match;
            Lobby.LoadMatch(online);
            if (was != null && Lobby.Match != was)
                was.RemoveFromHierarchy();
        }

        /// update_start_gate (nothing before the lobby's controls are built).
        public void UpdateStartGate()
        {
            if (Lobby.StartButton != null)
                Lobby.UpdateStartGate();
        }

        /// _open_friends(kind) / social.open("friends").
        public void OpenFriends(string kind) => Lobby.OpenFriends(kind);

        /// lobby_bare, as the paid invites ask it ([sp-coins] not as Godot, W03: never while the paid rooms are hidden,
        /// CoinsPopups.PaidInvitesNow). Allocates nothing (every frame while an invite waits).
        public bool Bare => Lobby.Bare() && CoinsPopups.PaidInvitesNow();

        /// lobby_bare. Allocates nothing (every frame while a QUICK MATCH searches).
        public bool Uncovered => Lobby.Bare();

        /// The match card over the lobby has asked for its scene (Loading.Leaving).
        public bool Leaving => Lobby.Match != null && Lobby.Match.Leaving;

        /// LobbyFriends.join_invite(card): JoinPaid's ([sp-coins] RoomsFlow.JoinInvite opens the free list instead when
        /// the paid rooms went hidden since the invite showed).
        public void JoinInvite(GDict card) => JoinPaid?.Invoke(Lobby, card);

        /// LobbyNet.toast(lobby, text, caption, noop): the social screens' toast over this lobby (PillFx.Toast: App's
        /// SocialIntegration), none without them.
        public void Toast(string text, string caption) =>
            PillFx.Toast?.Invoke(Lobby, text, caption, null, "v_player", SocialKit.TOAST_TOP);
    }
}
