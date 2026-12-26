// netarena lane: Assets/WolfArena/Scripts/UI/Screens/Results/RematchLobby.cs, assembly WolfArena.UI. A rematch's match on the
// match server, made from the results. The Godot results stay on the screen while the rematch is agreed (results_screen.gd
// _agree, _challenge_now): the fresh challenge goes out or is taken there, its room handshake makes the new session and its
// session_started loads the match. Here an accepted challenge's match is made on the match server by the lobby's search side
// (LobbyOnline: ChallengeTaken's room ticket, its code to the other phone, CodeHeard's ticket there, both seats), which serves
// whatever lobby it is attached to: from the challenge on that is this stand-in on the results, until the match loads
// (LoadMatch: ResultsScreen.LoadRematch), the challenge or its room ends (ResultsScreen.RematchFailed) or the results go. With
// nothing attached the challenge the other phone accepts would be refused (no lobby here).
// What the search side says in the lobby's popups is said in the results' own line instead, in results_screen.gd's words:
//   OPPONENT LEFT, or DUEL CANCELLED as nobody came       COULD NOT REACH <NAME>          (_on_failed)
//   DUEL CANCELLED else, ANOTHER VERSION, UPDATE NEEDED,  COULD NOT START THE REMATCH    (_on_session's)
//   a ban (its notice comes over the results as well), or anything else that left no challenge and no room under way
// Nothing else of a lobby goes on here: no paid invite (Bare), no line of the group's (a popup counts as open: Modal; the next
// lobby says it), no START.
using System;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Game.Online;
using WolfArena.Net.Protocol;
using WolfArena.Server;

namespace WolfArena.UI
{
    /// <summary>The results' stand-in lobby for the search side (see the file's head).</summary>
    public sealed class RematchLobby : ISearchLobby, IPopupFrame
    {
        const string CHALLENGE = "challenge";
        // RoomTickets.NOT_REACHED after its name
        static readonly string NobodyCame = RoomTickets.NOT_REACHED.Substring(2);

        readonly ResultsScreen results;
        readonly Func<LobbyOnline> search;
        readonly Action<string, string> onEnded;
        LobbyOnline side;                // the search side this lobby is attached to (null: not open)
        VisualElement root;
        bool nobodyCame;

        public RematchLobby(ResultsScreen results, Func<LobbyOnline> search)
        {
            this.results = results;
            this.search = search;
            onEnded = OnEnded;
        }

        /// <summary>The search side serves these results now.</summary>
        public bool IsOpen => side != null;

        /// <summary>The challenge goes out or is taken: its match is made for these results from here on.</summary>
        public void Open()
        {
            if (side != null && ReferenceEquals(side.CurrentLobby, this)) return;
            Close();
            LobbyOnline s = search?.Invoke();
            if (s == null) return;
            side = s;
            root = new VisualElement { name = "RematchLobby", pickingMode = PickingMode.Ignore };
            UiKit.FullRect(root);
            results.Add(root);
            root.SendToBack();
            RoomTickets.Ended += onEnded;
            side.Attach(this);
        }

        /// <summary>The rematch was given up, or the results go: a room ticket still running stops (its {leave: true}), and the other phone
        /// hears it (LobbyOnline.ProcessCodes).</summary>
        public void Close()
        {
            LobbyOnline s = side;
            if (s == null) return;
            side = null;
            nobodyCame = false;
            RoomTickets.Ended -= onEnded;
            if (ReferenceEquals(s.CurrentLobby, this)) s.LobbyGone();
            root.RemoveFromHierarchy();
        }

        /// <summary>Every frame of the results: an end that no popup told (a ban's room ticket, one that gave way to a group's match): with
        /// no challenge and no room of this phone's under way any more the rematch did not start.</summary>
        public void Process()
        {
            if (side == null || results.Loading || side.RoomBusy()) return;
            Cloud c = Services.TryGet(out Cloud cloud) ? cloud : null;
            if (c == null || (c.WaitingForId().Length == 0 && c.ChallengeRoomName().Length == 0)) Failed(nobodyCame);
        }

        void OnEnded(string kind, string why)
        {
            if (string.Equals(kind, CHALLENGE, StringComparison.Ordinal))
                nobodyCame = why != null && why.EndsWith(NobodyCame, StringComparison.Ordinal);
        }

        void Failed(bool gone)
        {
            Close();
            results.RematchFailed(gone);
        }

        // ------------------------------------------------------------------------------------- the search side's lobby

        public VisualElement Root => root;

        public IPopupFrame Dialogs => this;

        public bool StartDisabled => results.Loading;

        public bool Bare => false;
        public bool Uncovered => false;
        public bool Leaving => false;

        public void LoadMatch(bool online)
        {
            if (online) results.LoadRematch();
        }

        public void UpdateStartGate()
        {
        }

        public void OpenFriends(string kind)
        {
        }

        public void JoinInvite(GDict card)
        {
        }

        public void Toast(string text, string caption)
        {
        }

        // ------------------------------------------------------------------------------------- its popups

        public VisualElement Modal => root;

        public Action OnBack { get; set; }

        public event Action ModalClosed
        {
            add { }
            remove { }
        }

        /// <summary>A notice of the search side's: the rematch's end in the results' words; what it puts in the popup is not shown.</summary>
        public UiBox OpenModal(string title, float width = 980f, bool top = false)
        {
            if (side != null)
            {
                if (string.Equals(title, OnlineEnd.OPPONENT_LEFT, StringComparison.Ordinal)) Failed(true);
                else if (string.Equals(title, RoomTickets.DUEL_CANCELLED, StringComparison.Ordinal)) Failed(nobodyCame);
                else if (string.Equals(title, LobbyOnline.ANOTHER_VERSION, StringComparison.Ordinal)
                         || string.Equals(title, ServerApi.UPDATE_TITLE, StringComparison.Ordinal)) Failed(false);
            }
            return new UiBox(true);
        }

        public UiBox OpenPage(string title, bool sideTabs = true) => new UiBox(true);

        public void CloseModal()
        {
        }

        public void Back()
        {
        }
    }
}
