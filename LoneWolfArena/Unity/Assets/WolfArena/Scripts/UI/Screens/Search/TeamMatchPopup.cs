// matchmake lane: Assets/WolfArena/Scripts/UI/Screens/Search/TeamMatchPopup.cs, assembly WolfArena.UI.
// scripts/net_team_match.gd's popup (class_name TeamMatch): QUICK MATCH for DUO / SQUAD over the match server's search
// (Game/Online's BotFill): "The popup (node "Modal": "TeamStatus", "TeamTimer", "TeamFill" BOTS IN 0:nn, "TeamNote",
// "TeamCancel") is like QUICK MATCH's; CANCEL, X and back stop the search." Nobody within fill_s(): "the match is
// played against bots on this phone (TeamArena.offline_match, counted as DUO / SQUAD), said plainly on its loading card
// ("NO PLAYER FOUND: YOUR TEAM VS BOTS")". A seat in time loads the online match (LobbyOnline). The Godot game's main
// no longer opens it from START (lobby.gd start_group: real players only); LobbyOnline.OpenTeamMatch keeps it.
using System;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Game.Online;
using WolfArena.Net.Protocol;
using WolfArena.Save;
using WolfArena.Server;

namespace WolfArena.UI
{
    /// net_team_match.gd: the DUO / SQUAD popup and its bot fill.
    public sealed class TeamMatchPopup
    {
        public const float WIDTH = 640f;
        public const string SEARCHING = "SEARCHING...";
        public const string NO_PLAYER = "NO PLAYER FOUND";
        public const string NO_MATCH = "NO MATCH";
        /// _build's note: the word (DUO / SQUAD) and the teammates (a bot / n bots).
        public const string NOTE = "A random player who pressed START in LONE WOLF %s too: each of you leads %s. Nobody found in time: your team plays against bots.";

        readonly Action onModalClosed;
        ISearchLobby lobby;
        IPopupFrame hooked;              // the frame whose modal_closed this popup hears
        GameState game;
        VisualElement modal;
        Label status, timer, fill, note;
        UiButton cancel;
        long timerS = -1, fillS = -1;    // the whole seconds the timer and BOTS IN show

        public TeamMatchPopup(MatchSearch search)
        {
            Bots = new BotFill(search);
            Bots.Found += _ => Found?.Invoke(this);
            Bots.Fill += _ => FillWithBots();
            Bots.Failed += _ => OnFailed();
            onModalClosed = OnModalClosed;
        }

        /// The search and its bot fill.
        public BotFill Bots { get; }

        /// size: the team size searched (2 DUO, 4 SQUAD).
        public int Size => Bots.Size;

        public bool Searching => Bots.Searching;

        /// The popup (node "Modal"; null before the first Open).
        public VisualElement Modal => modal;

        /// A seat in time: the lobby loads the online match (LobbyOnline).
        public event Action<TeamMatchPopup> Found;

        /// _build's TeamNote.
        public static string NoteText(int size) =>
            GStr.Format(NOTE, BotFill.Word(size), size == 2 ? "a bot" : GStr.Format("%d bots", size - 1));

        /// open(lobby, size) and start: the popup (or the one open brought back), then the search (a search of another
        /// size stops first); DUEL CHALLENGES FROM NOBODY ends it at once with why.
        public void Open(ISearchLobby owner, GameState gameState, int size)
        {
            lobby = owner;
            game = gameState;
            if (Bots.Searching && Bots.Size != size)
                Bots.Stop();
            Build(size);
            string why = Bots.Start(game, size);
            if (why.Length != 0)
                End(why);
        }

        /// cancel: CANCEL, X, back: the search stops and the popup closes.
        public void Cancel()
        {
            Bots.Stop();
            if (lobby?.Dialogs != null && modal != null && lobby.Dialogs.Modal == modal)
                lobby.Dialogs.CloseModal();
        }

        /// _exit_tree: the lobby went, a search still running stops.
        public void ExitTree() => Bots.ExitTree();

        /// _process: the search, then the time searched, BOTS IN and the line (redrawn only when they change).
        public void Process(double delta)
        {
            if (!Bots.Searching)
                return;
            Bots.Process(delta);
            if (Bots.Searching)
                ShowTexts();
        }

        void ShowTexts()
        {
            if (timer != null)
            {
                long s = Math.Max((long)Bots.Elapsed, 0L);
                if (s != timerS)
                {
                    timerS = s;
                    timer.text = Searches.ClockText(Bots.Elapsed);
                }
            }
            if (fill != null)
            {
                long left = (long)Math.Ceiling(Bots.Left);
                if (left != fillS)
                {
                    fillS = left;
                    fill.text = BotFill.FillText(Bots.Left);
                }
            }
            if (status != null)
            {
                string line = Bots.StatusText();
                if (!string.Equals(status.text, line, StringComparison.Ordinal))
                    status.text = line;
            }
        }

        /// _fill_with_bots: nobody found (the search stopped already): this player's team against NORMAL bots on this
        /// phone, counted as DUO / SQUAD; not while a match loads.
        void FillWithBots()
        {
            ShowTexts();
            if (lobby == null || lobby.StartDisabled)
                return;
            if (status != null)
                status.text = NO_PLAYER;
            int size = Bots.Size;
            GDict profile = game != null ? game.Profile : null;
            var tm = Searches.OfflineMatch(size, size == 2 ? "duo" : "squad", 1,
                profile != null ? GV.Str(profile.Get("name", "")) : "", profile != null ? GV.Str(profile.Get("bundle", "")) : "");
            if (game != null)
                game.TeamMatch = tm;
            lobby.Dialogs?.CloseModal();
            lobby.LoadMatch(false);
        }

        // the search ended without a seat: an old version UPDATE NEEDED, else NO MATCH with why
        void OnFailed()
        {
            string err = Bots.Search.Err;
            if (string.Equals(err, "version", StringComparison.Ordinal) && lobby?.Dialogs != null)
            {
                CoinsPage.UpdatePanel(lobby.Dialogs);
                return;
            }
            End(string.Equals(err, "banned", StringComparison.Ordinal) ? Searches.BannedText(Bots.Search.BanUntil) : Searches.FailText(err));
        }

        /// _build: SEARCHING..., the time searched, BOTS IN 0:nn, the note, CANCEL (nothing when this popup is open).
        void Build(int size)
        {
            IPopupFrame dialogs = lobby?.Dialogs;
            if (dialogs == null)
                return;
            if (modal != null && dialogs.Modal == modal)
                return;
            UiBox v = dialogs.OpenModal(GStr.Format("%s MATCH", BotFill.Word(size)), WIDTH);
            modal = dialogs.Modal;
            dialogs.OnBack = Cancel;
            timerS = -1;
            fillS = -1;
            status = v.AddChild(Centred(UiKit.Label(SEARCHING, 30, UiKit.ACCENT), "TeamStatus"));
            timer = v.AddChild(Centred(UiKit.Label("0:00", 40, UiKit.TEXT), "TeamTimer"));
            fill = v.AddChild(Centred(UiKit.Label(BotFill.FillText(NetTeamMatch.FillS()), 20, UiKit.TEXT, "heavy"), "TeamFill"));
            note = v.AddChild(Centred(UiKit.Label(NoteText(size), 17, UiKit.TEXT_DIM, "semi"), "TeamNote"));
            note.style.whiteSpace = WhiteSpace.Normal;
            UiLayout.SetCustomMinimumSize(note, new Vector2(560f, 0f));
            cancel = UiKit.Button("CANCEL", 22, "dark", new Vector2(240f, 56f));
            cancel.name = "TeamCancel";
            UiLayout.SetSizeFlagsHorizontal(cancel, UiLayout.SIZE_SHRINK_CENTER);
            cancel.Pressed += Cancel;
            v.AddChild(cancel);
            if (!ReferenceEquals(hooked, dialogs))
            {
                if (hooked != null)
                    hooked.ModalClosed -= onModalClosed;
                hooked = dialogs;
                dialogs.ModalClosed += onModalClosed;
            }
        }

        static Label Centred(Label l, string nodeName)
        {
            l.name = nodeName;
            l.style.unityTextAlign = TextAnchor.UpperCenter;      // horizontal_alignment CENTER
            return l;
        }

        /// _on_modal_closed: our popup went (the match loads, another popup took its place): the search ends with it.
        void OnModalClosed()
        {
            if (modal != null && hooked != null && hooked.Modal != modal && Bots.Searching)
                Bots.Stop();
        }

        /// _end: the search is over without a match: NO MATCH, the note says why, CANCEL becomes OK.
        void End(string why)
        {
            Bots.Stop();
            if (status != null)
                status.text = NO_MATCH;
            if (fill != null)
                fill.text = "";
            if (note != null)
                note.text = why;
            if (cancel != null)
                UiKit.SetCaption(cancel, "OK");
        }
    }
}
