// The big map in the Arena scene: ArenaEntry makes it in its own place when the mode page asked for MONSOON BAY (BayStart).
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Core.Rules.Bay;
using WolfArena.Game;
using WolfArena.Game.Bay;
using WolfArena.Save;
using WolfArena.UI;
using WolfArena.UI.Hud;

namespace WolfArena.App
{
    public sealed class BayEntry : MonoBehaviour
    {
        public BayMatch Match { get; private set; }
        public BayMapPage Map { get; private set; }
        public BayHud Screen { get; private set; }
        public BayEndPage EndPage { get; private set; }
        public BayLandPage Land { get; private set; }
        HUD hud;
        PauseMenu menu;
        UIDocument document;
        IPhoneLife phone;

        /// <summary>The settings lie over the match, with the way out (the hall's page).</summary>
        public PauseMenu Menu => menu;

        void Start() => MatchCover.Over(this, true, Build, () => hud, () => menu != null);

        // the bay, under the loading page where the app has one
        void Build()
        {
            var camera = Camera.main;
            if (camera == null)
                camera = new GameObject("Main Camera", typeof(Camera)) { tag = "MainCamera" }.GetComponent<Camera>();
            camera.clearFlags = CameraClearFlags.Skybox;
            IHud view = ArenaEntry.NewHud?.Invoke(transform);
            hud = view as HUD;
            Match = BayMatch.Create(transform, camera, view, BayStart.TakeSeed(), BayTown.MEN - 1,
                Services.TryGet(out GameState game) ? LobbyRules.Difficulty(game) : -1);     // (as BOT LEVEL shows it: a new player's EASY too)
            Match.PauseAsked += Pause;
            if (hud != null)
                Match.Choose();                                 // (its page comes with the HUD's canvas; without one the seconds run out)
            Show();
            if (Services.TryGet(out phone))
                phone.CallChanged += InCall;
            Debug.Log("WolfArena: the match on " + Match.MapName + ", " + Match.World.Pieces + " pieces, " + Match.World.Triangles + " triangles");
        }

        void Update()
        {
            if (Match == null)
                return;                                         // (the loading page has only just come)
            if (Map == null && hud != null)
                Show();                                         // (its small map comes with its canvas)
            if (Input.GetKeyDown(KeyCode.Escape))
                Back();
            menu?.Process(Time.unscaledDeltaTime);
        }

        void OnApplicationPause(bool paused)
        {
            if (paused)
                AppPaused();
        }

        void InCall(bool rings)
        {
            if (rings)
                AppPaused();
        }

        /// <summary>The app goes to the background or a call comes in: a running match waits with its menu open, as in the hall.</summary>
        public void AppPaused()
        {
            if (menu != null)
                menu.Settings?.AppPaused();
            else if (Match != null && Match.Ended == BayEnd.None && hud != null && hud.Minimap != null && !(EndPage != null && EndPage.Asking))
                Pause();
        }

        void OnDestroy()
        {
            if (phone != null)
                phone.CallChanged -= InCall;
            if (menu != null)
                BayMatch.Hold(false);
        }

        // the pause button: the settings as in the hall; the match waits meanwhile
        void Pause()
        {
            if (menu != null)
                return;
            if (hud == null || hud.Minimap == null)
            {
                Match.ToLobby();                                // (nothing is drawn: a run without the app's fonts)
                return;
            }
            hud.ReleaseAll();
            if (document == null)
                document = UiRoot.Create(this, null, "MatchScreens");
            var m = menu = new PauseMenu { MatchHud = hud };
            m.Closed += () =>
            {
                if (menu == m)
                    menu = null;
                BayMatch.Hold(false);
            };
            BayMatch.Hold(true);
            document.rootVisualElement.Add(m);
            m.Ready(UiRoot.CanvasSize(new Vector2(UnityEngine.Screen.width, UnityEngine.Screen.height)),
                () => new PauseMenu.QuitState("training", false, true, false), null, Leave);
        }

        // QUIT MATCH: a running match asks first (BayEndPage), a walk ends at once
        void Leave()
        {
            if (!Match.Many || EndPage == null)
            {
                Match.ToLobby();
                return;
            }
            menu?.Close();
            EndPage.Ask(true);
        }

        /// <summary>The phone's BACK: the open map closes, else the way out as the pause button has it.</summary>
        public void Back()
        {
            if (menu != null)
                menu.GoBack();
            else if (Map != null && Map.Open)
                Map.Show(false);
            else if (EndPage != null && EndPage.Asking)
                EndPage.Ask(false);
            else if (EndPage != null && EndPage.Watching)
                EndPage.Page(true);
            else
                Match.OpenPause();
        }

        void Show()
        {
            Screen = BayHud.Attach(hud, Match);
            Map = BayMapPage.Attach(hud, Match);
            EndPage = BayEndPage.Attach(hud, Match);            // (over all the others)
            Land = BayLandPage.Attach(hud, Match);
        }
    }
}
