// netarena lane: Assets/WolfArena/Scripts/App/NetarenaHooks.cs, assembly WolfArena.App.
// What the online match (Game/Online) gets from the app: the player's controls (MatchControls, the HUD's IPlayerControls
// at player.gd's input rules), the match's view for the HUD and the effects (OnlineArenaView), the match's HUD bound to
// both when there is one (NewHud; TODO(hud2): ArenaEntry.NewHud until the HUD lane sets its own), and the screens over
// the match (OnlineScreens: flow's PauseMenu, as arena.gd's pause_layer holds it online). TeamArenaNetEntry calls Attach
// once, in its Start, after its own OnlineControls (one line, append-only).
// QUIT MATCH (PauseMenu: the record first, arena.gd record_left, then out) leaves the room (OnlineMatch.Leave) and the
// scene at once, as pause_menu.gd _quit_now does (Game.goto_lobby): game.gd's team_match cleared, then the lobby when its
// scene is in the build, else the 1 vs 1 arena (TeamArenaNetEntry's own way back).
// The match's session for the HUD (OnlineNetView, Game.session's IHudNetLink: the ping, the friends' requests; talk is
// STEP 4) is one for the app: registered where the HUD looks it up the first time a match is attached, then pointed at
// each match attached (with the match's scene gone it is no session). The other fighters' bodies (OnlineFighters: the
// character puppets, TODO(chars) until CharacterModel is in: MatchSession's capsules stay) go on the match too.
// Not here: Android back (Escape) still leaves the match from TeamArenaNetEntry.Update (the online lane's line), where
// arena.gd _notification opens the pause menu: OnlineArenaView.GoBack is the one to call (the integrator's change).
using System;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Game;
using WolfArena.Game.Online;
using WolfArena.Save;
using WolfArena.UI;

namespace WolfArena.App
{
    /// The netarena lane's hooks into the app (see the file's head).
    public static class NetarenaHooks
    {
        /// The online match's HUD under the scene's entry (null: none, the stand-in controls stay on). Unset, the 1 vs 1
        /// arena's (ArenaEntry.NewHud). TODO(hud2): the HUD lane sets it.
        public static Func<Transform, IHud> NewHud { get; set; }

        /// The online match's session for the HUD (made on the first Attach; see the file's head).
        public static OnlineNetView Net { get; private set; }

        /// The controls, the match's view, its HUD and the pause menu on the online match `match` that `entry` plays on
        /// `map`, seen through `view`. `stand` is the stand-in controls (OnlineControls): the switch of MatchControls, and
        /// muted once a HUD drives the player. Returns the match's view (null without a match).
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
            var screens = go.AddComponent<OnlineScreens>();
            screens.Entry = entry;
            screens.State = () => new PauseMenu.QuitState(arena.Mode, arena.Online, arena.Practice, arena.Counted);
            screens.RecordLeft = arena.RecordLeft;
            screens.Leave = () => LeaveMatch(match);
            arena.Screens = screens;
            Net ??= new OnlineNetView();
            Net.Arena = arena;
            if (!Services.TryGet(out IHudNetLink link) || !ReferenceEquals(link, Net))
                Services.Register<IHudNetLink>(Net);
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

        // QUIT MATCH's way out: the room left, then the scene (game.gd goto_lobby; team_match cleared as a lobby opens)
        static void LeaveMatch(OnlineMatch match)
        {
            if (match != null)
                match.Leave();
            if (!Services.TryGet(out ISceneFlow flow))
                return;
            if (Services.TryGet(out GameState game))
                game.TeamMatch = new GDict();
            if (SceneEntry.EntryFor(SceneNames.Lobby) != null)
                flow.GotoLobby();
            else
                flow.GotoArena();
        }
    }

    /// <summary>
    /// arena.gd's pause_layer over an online match (IMatchScreens): flow's PauseMenu in a UI document of the scene's entry
    /// (made on first use), run each frame on unscaled time, with the match's own QUIT MATCH question, record and way out.
    /// Nothing stands still while it is open (the online rule: the tree is never paused). The results over the match are
    /// STEP 3's (ResultsScreen.Setup with the room's RESULT).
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

        UIDocument document;
        PauseMenu menu;
        Action menuClosed;

        /// The pause menu (null when none is open).
        public PauseMenu Menu => menu;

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
            m.Ready(Canvas(), state, RecordLeft, Leave);
        }

        public void ClosePause() => menu?.Close();

        /// The app goes to the background: the match's settings save at once (settings_panel.gd).
        public void AppPaused() => menu?.Settings?.AppPaused();

        public void Back() => menu?.GoBack();

        /// The results over the match: STEP 3's (the room's RESULT through ResultsScreen.Setup).
        public void ShowResults(GDict result, Arena arena) { }

        /// Each frame, the menu's timers (unscaled time, as flow's MatchScreens).
        public void Process(double delta) => menu?.Process(delta);

        void Update() => Process(Time.unscaledDeltaTime);
    }
}
