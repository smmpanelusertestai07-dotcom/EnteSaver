// The lan lane, STEP 3: Assets/WolfArena/Scripts/Net.Protocol/Lan/LanTab.cs, ported from scripts/lobby_lan.gd on main
// (the file's last commit a99a825; Tools/ported_from/lan.txt): PLAY WITHOUT INTERNET's tab without its controls. Each
// step of the join flow is one small method over the Lan's own (host, seek, stop, join): what HOST, JOIN, CANCEL, a
// listed host's JOIN and CONNECT do, what the Lan's signals leave in the note, the status line, the list's signature,
// and the match start (_on_session) and end (_on_ended). UI's LobbyLan draws it (build, fill) in the ONLINE window's
// "local" page (UI's LanPage); its words are LanTexts'. A new way to connect adds a step here (or a screen there) and
// leaves the protocol as it is. The 21 Dec LAN fixes, from main a685a805's lobby_lan.gd (d3a373f1): the host's ACCEPT
// (_on_ask_changed, ACCEPT and NO, line_for's waiting guest, asking host and wrong-code lock, _on_pair_failed's
// "declined" and "slow" with the host's name) and on_lobby_exit's order (the signals first). Since 22 Dec main a404eb58's
// (Tools/ported_from/gap_lan_page.txt): another version of the game, and a paid match that holds this phone.
// THE C# DIFFERENCES:
//   - Godot's tab reaches the Game autoload and the lobby: Game.lan, Game.lan_service(), Game.profile, Game.team_match,
//     Game.online, Game.room_rules and Game.session are ILanGame's (App's LanHooks gives the game's); the lobby's START
//     button, its popup and Loading.start_match are ILanLobby's (LanMatchStart, made by App's LanHooks: the lobby's own
//     match card); friends.redraw_local() is ILanWindow's (UI's LanPage, lobby_friends.gd's local page).
//   - Lan extends Cloud in Godot: the signals invite_failed, session_started and session_ended, is_host, in_session and
//     end_session are the Lan's Cloud's (Lan.Cloud); _leave_room is Lan.LeaveRoom.
//   - Godot disconnects this tab's handlers by asking the Lan's signals for their connections to it (on_lobby_exit);
//     here the tab keeps the Lan it listens to and takes its handlers off that one.
using System.Text;
using WolfArena.Core;
using WolfArena.Save;

namespace WolfArena.Net.Protocol
{
    /// <summary>The Game autoload as the PLAY WITHOUT INTERNET tab uses it.</summary>
    public interface ILanGame
    {
        /// <summary>Game.lan: the Lan once something asked for it, else null.</summary>
        Lan Lan { get; }

        /// <summary>Game.lan_service(): the Lan, made on first use.</summary>
        Lan LanService();

        /// <summary>The game's state: the profile (its name), team_match, online and room_rules.</summary>
        GameState State { get; }

        /// <summary>Game.session = lan: the next arena plays its 1 vs 1 over this Lan's session.</summary>
        void SetSession(Lan lan);

        /// <summary>Server.local_match_why(): why no match without internet may start now: a paid challenge holds this
        /// phone (LanTexts.PAID_ROOM, PAID_WAIT); "" when one may.</summary>
        string LocalMatchWhy();
    }

    /// <summary>The lobby as the tab's match start uses it (lobby_lan.gd's `lobby`).</summary>
    public interface ILanLobby
    {
        /// <summary>lobby.start_btn.disabled: a match is loading already.</summary>
        bool StartDisabled { get; }

        /// <summary>lobby.dialogs.close_modal(): the ONLINE window closes.</summary>
        void CloseModal();

        /// <summary>START greyed with LOADING and Loading.start_match(lobby): the match card, then the arena
        /// (SceneFlow.GotoArena).</summary>
        void StartMatch();
    }

    /// <summary>The window the tab is in (lobby_lan.gd's `friends`).</summary>
    public interface ILanWindow
    {
        /// <summary>friends.redraw_local(): the tab is built again while it is open.</summary>
        void RedrawLocal();
    }

    /// <summary>
    /// The ONLINE window's tab PLAY WITHOUT INTERNET (Tab_local, lan.gd): two phones on the same Wi-Fi, or one phone's
    /// hotspot that the other joins. HOST shows a pairing code and waits; JOIN lists the hosts it finds, a tap on one asks
    /// for its code (CONNECT). The match is LONE WOLF, the same flow and results as online, marked LOCAL. The Lan's
    /// signals are listened to from the first time the tab opens (Service) until the lobby leaves (OnLobbyExit).
    /// </summary>
    public sealed class LanTab
    {
        /// <summary>[Unity only: the 21 Dec LAN fixes] JOIN with no game listed this long: the status line says what to
        /// check (LanTexts.NOTHING_FOUND) in place of LOOKING FOR GAMES...</summary>
        public const long NOTHING_FOUND_MS = 10000;

        readonly ILanGame game;
        readonly ILanLobby lobby;
        Lan heard;   // the Lan whose signals this tab listens to (_connected)

        /// <summary>The window it is drawn in (`friends`); null once the lobby left.</summary>
        public ILanWindow Window;

        /// <summary>note: what went wrong last (a wrong code, the host left).</summary>
        public string Note = "";

        /// <summary>_picked: JOIN: the host whose code is being typed ("" none).</summary>
        public string Picked = "";

        /// <summary>_code_draft: what was typed in the picked host's code field.</summary>
        public string CodeDraft = "";

        // [Unity only: the 21 Dec LAN fixes] JOIN was the last of HOST and JOIN tapped: a tap that waited for the key and
        // then could not open ("port") gets the note that tap gets at once (COULD_NOT_SEEK, else COULD_NOT_HOST).
        bool joinTapped;

        public LanTab(ILanWindow window, ILanLobby lobby, ILanGame game)
        {
            Window = window;
            this.lobby = lobby;
            this.game = game;
        }

        /// <summary>The game it plays for (Game).</summary>
        public ILanGame Game => game;

        /// <summary>_connected: the tab listens to the Lan's signals.</summary>
        public bool Connected => heard != null;

        /// <summary>service(): the Lan, its signals heard from now on.</summary>
        public Lan Service()
        {
            Lan lan = game.LanService();
            if (heard == null)
            {
                heard = lan;
                lan.HostsChanged += Redraw;
                lan.CodeChanged += Redraw;
                lan.AskChanged += OnAskChanged;
                lan.PairFailed += OnPairFailed;
                lan.Cloud.InviteFailed += OnInviteFailed;
                lan.Cloud.SessionStarted += OnSession;
                lan.Cloud.SessionEnded += OnEnded;
            }
            return lan;
        }

        /// <summary>on_lobby_exit: the lobby is leaving: the signals are no longer heard, then discovery stops (a match
        /// that starts keeps its connection; a guest still asking is told, nothing is drawn again here: main's order,
        /// the 21 Dec LAN fixes).</summary>
        public void OnLobbyExit()
        {
            Lan lan = game.Lan;
            if (lan == null)
            {
                Window = null;
                return;
            }
            if (heard != null)
            {
                heard.HostsChanged -= Redraw;
                heard.CodeChanged -= Redraw;
                heard.AskChanged -= OnAskChanged;
                heard.PairFailed -= OnPairFailed;
                heard.Cloud.InviteFailed -= OnInviteFailed;
                heard.Cloud.SessionStarted -= OnSession;
                heard.Cloud.SessionEnded -= OnEnded;
                heard = null;
            }
            if (!lan.Cloud.InSession)
                lan.LeaveRoom();
            lan.Stop();
            Window = null;                  // (the window holds this one: no reference cycle left behind)
        }

        /// <summary>on_tab_closed: another tab or the window closed: HOST / JOIN stop.</summary>
        public void OnTabClosed()
        {
            Lan lan = game.Lan;
            if (lan != null && !lan.Cloud.InSession)
            {
                lan.LeaveRoom();
                lan.Stop();
            }
            Picked = "";
        }

        // ---------------------------------------------------------------- the head's buttons (build)

        /// <summary>HOST: a pairing code shown, the game open here (not while a paid challenge holds this phone: G1).</summary>
        public void PressHost()
        {
            joinTapped = false;
            Note = PaidFirst() || Service().Host() ? "" : LanTexts.COULD_NOT_HOST;
            Redraw();
        }

        /// <summary>JOIN: the games on this network listed (G1 too).</summary>
        public void PressJoin()
        {
            joinTapped = true;
            Note = PaidFirst() || Service().Seek() ? "" : LanTexts.COULD_NOT_SEEK;
            Picked = "";
            Redraw();
        }

        /// <summary>G1: a paid challenge comes first: HOST and JOIN open nothing. The status line says which (StatusText's last
        /// line: this phone neither hosts nor looks) and stops with it; Godot's keeps it as the note, which stays after the
        /// paid room is left.</summary>
        bool PaidFirst() => game.LocalMatchWhy() != "";

        /// <summary>CANCEL: back to HOST / JOIN.</summary>
        public void PressCancel()
        {
            OnTabClosed();
            Note = "";
            Redraw();
        }

        /// <summary>ACCEPT (the ask row): the guest asking is let in (answer_guest(true)).</summary>
        public void PressAccept() => Service().AnswerGuest(true);

        /// <summary>NO (the ask row): the guest asking is told "declined" (answer_guest(false)).</summary>
        public void PressDecline() => Service().AnswerGuest(false);

        /// <summary>A listed host's JOIN (fill): its code is typed next.</summary>
        public void Pick(string id)
        {
            Picked = id;
            CodeDraft = "";
            Note = "";
            Redraw();
        }

        /// <summary>The code field's text_changed.</summary>
        public void TypeCode(string text) => CodeDraft = text;

        /// <summary>_connect_to(text): CONNECT (or the field's ENTER) with the code typed.</summary>
        public void ConnectTo(string text)
        {
            Lan lan = Service();
            if (GStr.Length(GStr.StripEdges(text ?? "")) != Lan.CODE_DIGITS)
                Note = LanTexts.CodeDigits();
            else if (!lan.Join(Picked, text))
                Note = !lan.Hosts.Has(Picked) ? LanTexts.GAME_GONE : LanTexts.COULD_NOT_CONNECT;
            else
                Note = "";
            Redraw();
        }

        // ---------------------------------------------------------------- what the head and the list show

        /// <summary>build: NOT ON WI-FI shows (no local address, and not an automated run: Game.autotest).</summary>
        public static bool NotOnWifi(Lan lan) => lan.LocalAddress() == "" && lan.Autotest == "";

        /// <summary>build: HOST and JOIN show (this phone neither hosts nor looks, nor is getting ready to).</summary>
        public static bool Choosing(Lan lan) => lan.Role == "" && !lan.GettingReady();

        /// <summary>build: the picked host's code field and CONNECT show (never a host of another version).</summary>
        public bool CodeFieldShown(Lan lan) =>
            lan.Role == "join" && Picked != "" && lan.Hosts.Has(Picked) && !Lan.NeedsUpdate(lan.Hosts[Picked] as GDict);

        /// <summary>A listed host's name.</summary>
        public static string HostName(Lan lan, string id) => lan.Hosts.Get(id) is GDict h ? GV.Str(h.Get("name", "")) : "";

        /// <summary>Game.profile.name: the name a host tells the other player to pick.</summary>
        public string PlayerName => GV.Str(game.State.Profile.Get("name", ""));

        /// <summary>status_text(): the status line under the tabs.</summary>
        public string StatusText()
        {
            Lan lan = game.Lan;
            if (lan == null)
                return Note;
            string paired = lan.PairedWith();
            if (paired != "")
            {
                if (lan.Cloud.IsHost)
                    return LanTexts.Joining(paired);
                return lan.WaitingAccept ? LanTexts.WaitingAccept(paired, lan.MyTag()) : LanTexts.Connecting(paired);
            }
            // (the host's ACCEPT and its wrong-code lock come before the note: the 21 Dec LAN fixes, main's line_for)
            if (lan.Role == "host" && lan.Asking != null)
                return LanTexts.AcceptOrNo(lan.AskLeftS());
            if (lan.Role == "host" && lan.LockLeftS() > 0)
                return LanTexts.Locked(lan.LockLeftS());
            if (Note != "")
                return Note;
            if (lan.GettingReady())
                return LanTexts.GETTING_READY;
            if (lan.Role == "host")
                return lan.OtherVersionLooking() ? LanTexts.OTHER_VERSION_LOOKING : LanTexts.WAITING;
            if (lan.Role == "join")
                return lan.Hosts.IsEmpty() ? (lan.NothingFoundMs() >= NOTHING_FOUND_MS ? LanTexts.NOTHING_FOUND : LanTexts.LOOKING)
                    : lan.OnlyOtherVersions() ? LanTexts.ALL_NEED_UPDATE : LanTexts.TAP_A_GAME;
            string why = game.LocalMatchWhy();       // (G1: in a paid room, or its START went: HOST / JOIN wait)
            return why != "" ? why : LanTexts.TITLE;
        }

        /// <summary>signature(): what the list shows (it is built again when this changes).</summary>
        public string Signature()
        {
            Lan lan = game.Lan;
            if (lan == null)
                return "none";
            var s = new StringBuilder(GStr.Format("%s|%s|%s|%s|%s", lan.Role, lan.Code, Picked, lan.PairedWith(), lan.GettingReady()));
            foreach (string id in lan.Hosts.Keys())
                s.Append(GStr.Format("|%s:%s:%s", id, HostName(lan, id), Lan.NeedsUpdate(lan.Hosts[id] as GDict)));
            return s.ToString();
        }

        // ---------------------------------------------------------------- the Lan's signals

        void Redraw() => Window?.RedrawLocal();

        /// <summary>_on_pair_failed(why): the host refused this phone's JOIN (its name when it said NO or did not answer in
        /// time: Lan.RefusedBy, else THE HOST), or a HOST or JOIN that waited for the key could not open ("port"). A host of
        /// another version ("version") that told its version: which phone needs the update.</summary>
        public void OnPairFailed(string why)
        {
            Lan lan = game.Lan;
            Note = why == "port" && joinTapped ? LanTexts.COULD_NOT_SEEK
                : why == "version" && lan != null && lan.RefusedProto > 0 && lan.RefusedProto != lan.Proto
                    ? LanTexts.UpdateText(lan.RefusedProto, lan.RefusedVersion, lan.Proto)
                : LanTexts.PairFailed(why, lan != null && lan.RefusedBy != "" ? lan.RefusedBy : LanTexts.THE_HOST);
            CodeDraft = "";
            Redraw();
        }

        /// <summary>_on_ask_changed: HOST: a guest asks to play (the ACCEPT prompt is drawn) or that ask is over: why, when
        /// it was not this player's tap ("slow", "gone"; the other endings keep the note).</summary>
        public void OnAskChanged()
        {
            Lan lan = game.Lan;
            if (lan != null && lan.Asking == null)
            {
                string who = GV.Str(lan.LastAsk.Get("name", "PLAYER"));
                string why = GV.Str(lan.LastAsk.Get("why", ""));
                if (why == "slow")
                    Note = LanTexts.NoAnswerInTime(who);
                else if (why == "gone")
                    Note = LanTexts.StoppedAsking(who);
            }
            else
                Note = "";
            Redraw();
        }

        /// <summary>_on_invite_failed(who): the pairing never got going.</summary>
        public void OnInviteFailed(string who)
        {
            Note = LanTexts.InviteFailed(who);
            Redraw();
        }

        /// <summary>
        /// _on_session: both phones are paired: the match loads as an online one does (LobbyFriends._on_net_session):
        /// the 1 vs 1 (no team match over the LAN), discovery closed, online with the Lan as the session and no room
        /// rules, the window closed and the match started. A match that is loading already (against the bot) keeps the
        /// lobby: the other phone is told this one left. So does a paid challenge that holds this phone (G1), and the note
        /// says so.
        /// </summary>
        public void OnSession(bool host)
        {
            Lan lan = game.Lan;
            if (lobby.StartDisabled)
            {
                lan.Cloud.EndSession("left");
                return;
            }
            string why = game.LocalMatchWhy();
            if (why != "")
            {
                lan.Cloud.EndSession("left");
                Note = why;                  // (after OnEnded's)
                Redraw();
                return;
            }
            GameState state = game.State;
            state.TeamMatch = new GDict();   // PLAY WITHOUT INTERNET is the 1 vs 1 (no team matches over LAN yet)
            lan.Stop();
            state.Online = true;
            game.SetSession(lan);
            state.RoomRules = new GDict();
            lobby.CloseModal();
            lobby.StartMatch();
        }

        /// <summary>_on_ended(reason): the session with the other phone ended; offline again unless its match is the one
        /// loading.</summary>
        public void OnEnded(string reason)
        {
            Note = LanTexts.Ended(reason);
            GameState state = game.State;
            if (!(state.Online && lobby.StartDisabled))
                state.Online = false;
            Redraw();
        }
    }
}
