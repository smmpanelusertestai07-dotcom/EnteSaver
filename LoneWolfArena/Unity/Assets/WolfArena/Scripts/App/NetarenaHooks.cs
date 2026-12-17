// netarena lane: Assets/WolfArena/Scripts/App/NetarenaHooks.cs, assembly WolfArena.App.
// What the online match (Game/Online) gets from the app: the player's controls (MatchControls, the HUD's IPlayerControls
// at player.gd's input rules), the match's view for the HUD and the effects (OnlineArenaView), the match's HUD bound to
// both when there is one (NewHud, else the arena's ArenaEntry.NewHud: the HUD lane's HUD, as team_arena_net.gd keeps
// arena.gd's HUD.new()), and the screens over the match (OnlineScreens: flow's PauseMenu, as arena.gd's pause_layer holds
// it online, hiding the match's HUD while it is open: pause_menu.gd _hide_match_hud). TeamArenaNetEntry calls Attach
// once, in its Start, after its own OnlineControls (one line, append-only).
// QUIT MATCH (PauseMenu: the record first, arena.gd record_left, then out) leaves the room (OnlineMatch.Quit, also while
// the line is lost) and the scene at once, as pause_menu.gd _quit_now does (Game.goto_lobby): game.gd's team_match
// cleared, then the lobby when its scene is in the build, else the 1 vs 1 arena (TeamArenaNetEntry's own way back).
// THE END (OnlineEnd: the way back of a lost line, the end's words, records and results; it holds OnlineMatch's Done, so
// the scene stays for them): its way back to the lobby is the same way out; the results (OnlineScreens.ShowResults:
// flow's ResultsScreen with the match view's rows) go to the lobby the same way (LOBBY), or PLAY AGAIN on a new ticket
// (OnlineRematch: the old room left, then game.gd's team_match kept and the scene flow's goto_arena: the TeamArenaNet
// scene again, a new search). The HUD's RECONNECTING... is OnlineMatch.Rejoining (OnlineNetView.Rejoin).
// The match's session for the HUD (OnlineNetView, Game.session's IHudNetLink: the ping, the friends' requests, the talk)
// is one for the app: registered where the HUD looks it up the first time a match is attached, then pointed at each match
// attached (with the match's scene gone it is no session). The match's talk (OnlineTalk: the relay match room keyed by
// the seat's server room, the Cloud's side TODO(lan)) goes on the match too: the session's talk, the ids it hears on the
// seats as the match's PlayerIdOf; the way out leaves it first (arena.gd leave_session). The fighters' bodies
// (OnlineFighters: the chars lane's CharacterModel for every fighter, the player's own too, in the ROSTER's outfits; the
// victory pose; MatchSession's capsules only without the character's GLB) go on the match too.
// Android back (Escape) on the match's scene is Back (TeamArenaNetEntry.Update calls it): arena.gd _notification's
// NOTIFICATION_WM_GO_BACK_REQUEST, the pause menu in the match (OnlineArenaView.GoBack; an open one takes it itself, and
// its QUIT MATCH asks first: PauseMenu), also while the line is lost and the way back is open; out before the match (the
// search, the socket under way); nothing once it is over for good, where the results take it (OnlineScreens:
// results_screen.gd's back, page 2 to page 1, then the lobby) and the scene goes back on its own.
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Game;
using WolfArena.Game.Online;
using WolfArena.Save;
using WolfArena.Server;
using WolfArena.UI;

namespace WolfArena.App
{
    /// The netarena lane's hooks into the app (see the file's head).
    public static class NetarenaHooks
    {
        /// The online match's HUD under the scene's entry (null: none, the stand-in controls stay on). Unset (the game),
        /// the arena's (ArenaEntry.NewHud: the HUD lane's HUD, the one Godot's team_arena_net.gd keeps from arena.gd);
        /// tests set their own.
        public static Func<Transform, IHud> NewHud { get; set; }

        /// The online match's session for the HUD (made on the first Attach; see the file's head).
        public static OnlineNetView Net { get; private set; }

        /// The controls, the match's view, its HUD and the pause menu on the online match `match` that `entry` plays on
        /// `map`, seen through `view`. `stand` is the stand-in controls (OnlineControls): the switch of MatchControls, and
        /// muted once a HUD drives the player. Returns the match's view (null without a match).
        /// What Android back does on the match's scene (BackOf).
        public enum BackWay : byte
        {
            Nothing = 0,
            Pause = 1,          // the pause menu (OnlineArenaView.GoBack)
            Leave = 2,          // out of the match (OnlineMatch.Quit)
        }

        /// Back's rule (the file's head): in the match (Playing; Over while the line is lost and the way back is open)
        /// the pause menu, or out when there is none to open; before it (the search, the socket under way) out; nothing
        /// before it began or once it is over for good.
        public static BackWay BackOf(OnlineMatchState state, bool overForGood, bool hasPause)
        {
            switch (state)
            {
                case OnlineMatchState.Searching:
                case OnlineMatchState.Joining:
                    return BackWay.Leave;
                case OnlineMatchState.Playing:
                    return hasPause ? BackWay.Pause : BackWay.Leave;
                case OnlineMatchState.Over:
                    return overForGood ? BackWay.Nothing : hasPause ? BackWay.Pause : BackWay.Leave;
                default:
                    return BackWay.Nothing;
            }
        }

        /// Android back (Escape) on the scene of `match`, whose view (Attach's) is `arena`: BackOf's way.
        public static void Back(OnlineMatch match, OnlineArenaView arena)
        {
            if (match == null)
                return;
            switch (BackOf(match.State, match.OverForGood, arena != null && arena.Screens != null))
            {
                case BackWay.Pause:
                    arena.GoBack();
                    break;
                case BackWay.Leave:
                    match.Quit();
                    break;
            }
        }

        public static OnlineArenaView Attach(Component entry, OnlineMatch match, OnlineControls stand, Camera view, IMapBuilder map)
        {
            if (entry == null || match == null)
                return null;
            GameObject go = match.gameObject;
            var controls = go.AddComponent<MatchControls>();
            controls.Switch = stand;
            controls.ViewCamera = view;
            controls.Session = match.Session;
            var arena = go.AddComponent<OnlineArenaView>();
            arena.Session = match.Session;
            arena.Controls = controls;
            arena.Map = map;
            if (Services.TryGet(out GameState game))
                arena.ModeId = GV.Str(game.TeamMatch.Get("mode_id", ""));
            controls.Arena = arena;
            var end = go.AddComponent<OnlineEnd>();
            end.Match = match;
            end.Arena = arena;
            end.Back = () => Out(end, false);
            match.HoldEnd();                     // (OnlineEnd tells the end: the scene stays for the results)
            var rematch = new OnlineRematch(match);
            var screens = go.AddComponent<OnlineScreens>();
            screens.Entry = entry;
            screens.State = () => new PauseMenu.QuitState(arena.Mode, arena.Online, arena.Practice, arena.Counted);
            screens.RecordLeft = arena.RecordLeft;
            screens.Leave = () => Out(end, false);
            screens.Scoreboard = arena.ScoreboardRows;
            screens.Rematch = rematch;
            screens.PlayAgain = () => Out(end, true);
            screens.GoLobby = () => Out(end, false);
            screens.Hud = () => arena.Hud;
            arena.Screens = screens;
            Net ??= new OnlineNetView();
            Net.Arena = arena;
            Net.Rejoin = () => match != null && match.Rejoining;
            if (!Services.TryGet(out IHudNetLink link) || !ReferenceEquals(link, Net))
                Services.Register<IHudNetLink>(Net);
            var talk = go.AddComponent<OnlineTalk>();
            talk.Arena = arena;
            talk.Net = Net;
            talk.ServerRoom = () => SeatRoom(match);
            arena.PlayerIdOf = talk.IdOf;
            Net.Talk = talk;
            go.AddComponent<OnlineFighters>().Arena = arena;
            IHud hud = (NewHud ?? ArenaEntry.NewHud)?.Invoke(entry.transform);
            if (hud != null)
            {
                arena.BindHud(hud);
                if (stand != null)
                    stand.Session = null;        // (the HUD's touch controls drive the player now; the switch stays on)
            }
            arena.Bind();
            return arena;
        }

        // the way out of the match's scene (QUIT MATCH, a match called off, the results' LOBBY; `again`: PLAY AGAIN): the
        // room left, then game.gd goto_lobby (team_match cleared as a lobby opens) or, again, goto_arena with team_match
        // kept (the next match of the same kind, a new ticket)
        static void Out(OnlineEnd end, bool again)
        {
            OnlineMatch match = end != null ? end.Match : null;
            if (end != null)
                end.Leaving = true;
            OnlineTalk talk = match != null ? match.GetComponent<OnlineTalk>() : null;
            if (talk != null)
                talk.Leave();                    // (arena.gd leave_session: out of the talk room for good)
            if (match != null)
                match.Quit();
            if (!Services.TryGet(out ISceneFlow flow))
                return;
            if (again)
            {
                flow.GotoArena();
                return;
            }
            if (Services.TryGet(out GameState game))
                game.TeamMatch = new GDict();
            if (SceneEntry.EntryFor(SceneNames.Lobby) != null)
                flow.GotoLobby();
            else
                flow.GotoArena();
        }

        // the server match's room id, the seat's ("" no seat yet): the talk room's key (OnlineTalk)
        static string SeatRoom(OnlineMatch match)
        {
            MatchSeat seat = match != null && match.Search != null ? match.Search.Seat : null;
            return seat != null ? seat.Room ?? "" : "";
        }
    }

    /// <summary>
    /// arena.gd's pause_layer over an online match (IMatchScreens): flow's PauseMenu in a UI document of the scene's entry
    /// (made on first use), run each frame on unscaled time, with the match's own QUIT MATCH question, record and way out.
    /// Nothing stands still while it is open (the online rule: the tree is never paused). The results over the match:
    /// flow's ResultsScreen set up with the match's result and no Arena behind it (ResultsScreen.Setup(result, null,
    /// canvas)), the match view's rows (Scoreboard), PLAY AGAIN on a new ticket (Rematch: ResultsScreen.TakeServerRematch),
    /// the lobby (GoLobby); Android back reaches it (Back).
    /// </summary>
    public sealed class OnlineScreens : MonoBehaviour, IMatchScreens
    {
        /// The scene's entry the UI document goes under.
        public Component Entry;
        /// The pause menu's question about the match (mode, online, practice, counted).
        public Func<PauseMenu.QuitState> State;
        /// QUIT MATCH's record (OnlineArenaView.RecordLeft).
        public Action RecordLeft;
        /// QUIT MATCH's way out, after the record.
        public Action Leave;
        /// The results' tables (OnlineArenaView.ScoreboardRows).
        public Func<IReadOnlyList<GDict>> Scoreboard;
        /// The results' PLAY AGAIN (OnlineRematch), its group's caption (PLAY AGAIN TOGETHER: OnlineRematch.Together) and its
        /// way (the next match's search); none: the results' own.
        public IMatchRematch Rematch;
        public Action PlayAgain;
        /// The results' LOBBY (and Android back on their first page); none: the results' own (the scene flow's lobby).
        public Action GoLobby;
        /// The match's HUD (OnlineArenaView.Hud), which the pause menu hides while it is open (pause_menu.gd
        /// _hide_match_hud: PauseMenu.MatchHud); none: nothing to hide.
        public Func<IHud> Hud;

        UIDocument document;
        PauseMenu menu;
        Action menuClosed;
        ResultsScreen results;

        /// The pause menu (null when none is open).
        public PauseMenu Menu => menu;

        /// The results over the match (null before they open).
        public ResultsScreen ResultsView => results;

        public bool PauseOpen => menu != null && !menu.IsClosing;

        VisualElement Root()
        {
            if (document == null)
                document = UiRoot.Create(Entry != null ? Entry : this, null, "MatchScreens");
            return document.rootVisualElement;
        }

        static Vector2 Canvas() => UiRoot.CanvasSize(new Vector2(Screen.width, Screen.height));

        /// open_pause's menu (the arena is the online one's: `arena` is not used).
        public void OpenPause(Arena arena, Action closed)
        {
            if (PauseOpen)
                return;
            menuClosed = closed;
            var m = new PauseMenu();
            m.Closed += () =>
            {
                if (menu == m)
                    menu = null;
                Action c = menuClosed;
                menuClosed = null;
                c?.Invoke();
            };
            menu = m;
            Root().Add(m);
            Func<PauseMenu.QuitState> state = State ?? (() => new PauseMenu.QuitState("", true, false, false));
            m.MatchHud = Hud?.Invoke();            // (_hide_match_hud as the menu opens, _restore_match_hud as it goes)
            m.Ready(Canvas(), state, RecordLeft, Leave);
        }

        public void ClosePause() => menu?.Close();

        /// The app goes to the background: the match's settings save at once (settings_panel.gd).
        public void AppPaused() => menu?.Settings?.AppPaused();

        public void Back()
        {
            if (results != null)
                results.GoBack();
            else
                menu?.GoBack();
        }

        /// _show_results' screen: flow's ResultsScreen over the match (see the class's head; `arena` is null for a match on
        /// the match server), once.
        public void ShowResults(GDict result, Arena arena)
        {
            if (results != null)
                return;
            ClosePause();
            var screen = new ResultsScreen();
            if (Scoreboard != null)
                screen.Scoreboard = Scoreboard;
            if (GoLobby != null)
                screen.GoLobby = GoLobby;
            results = screen;
            Root().Add(screen);
            screen.Setup(result, arena, Canvas());
            if (Rematch != null && PlayAgain != null)
                screen.TakeServerRematch(Rematch, Rematch is OnlineRematch r && r.Together, PlayAgain);
        }

        /// Each frame, the menu's and the results' timers (unscaled time, as flow's MatchScreens).
        public void Process(double delta)
        {
            menu?.Process(delta);
            results?.Process(delta);
        }

        void Update()
        {
            // results_screen.gd's back (NOTIFICATION_WM_GO_BACK_REQUEST) while the results are open: the scene's entry's
            // Escape (NetarenaHooks.Back) does nothing once the match is over for good
            if (results != null && Input.GetKeyDown(KeyCode.Escape))
                results.GoBack();
            Process(Time.unscaledDeltaTime);
        }
    }
}
