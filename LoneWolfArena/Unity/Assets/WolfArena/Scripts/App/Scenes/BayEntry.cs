// The big map in the Arena scene: ArenaEntry makes it in its own place when the mode page asked for MONSOON BAY (BayStart). The match is
// made part after part under the loading page of every match (MatchCover), a few milliseconds of each picture, so that the page goes on
// moving; the page goes when the first pictures of the match come one after the other without a stop.
using System.Collections.Generic;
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

        const double FILES_SHARE = 0.15;

        /// <summary>Whether the match is made in parts under the loading page, or all at once. Not set: in parts in the app, at once in the
        /// Editor, whose tests and pictures look at the match and not at the way in.</summary>
        public static bool? InParts;

        /// <summary>The loading page (null once the match can be played, or where none was).</summary>
        public MatchCover Cover => cover != null && cover.Page != null ? cover : null;
        /// <summary>The match can be played and nothing lies over it any more.</summary>
        public bool Ready => Match != null && Match.Made >= 1f && Cover == null;
        /// <summary>From the scene's first picture until then (s), and the slowest picture of the first ten seconds after it (ms).</summary>
        public float WayIn { get; private set; }
        public float Slowest { get; private set; }
        MatchCover cover;
        IEnumerator<double> way;
        float began, look = -1f;                                // (what is left of those ten seconds; below 0: they have not begun)
        bool given, stopped;

        void Start()
        {
            began = Time.realtimeSinceStartup;
            way = Way(MatchCover.On && (InParts ?? !Application.isEditor));
            cover = MatchCover.Over(this, true, () => way.MoveNext() ? way.Current : 1.0, () => hud, () => menu != null);
        }

        // the bay, made part after part: after each how much is done (0..1)
        IEnumerator<double> Way(bool inParts)
        {
            var camera = Camera.main;
            if (camera == null)
                camera = new GameObject("Main Camera", typeof(Camera)) { tag = "MainCamera" }.GetComponent<Camera>();
            camera.clearFlags = CameraClearFlags.Skybox;
            if (inParts)
            {
                var files = new ResourceRequest[BayWorld.FILES.Length];
                for (int i = 0; i < files.Length; i++)
                    files[i] = Resources.LoadAsync(BayWorld.FILES[i]);
                for (int i = 0; i < files.Length; i++)
                    while (!files[i].isDone)
                        yield return FILES_SHARE * i / files.Length;
            }
            Match = BayMatch.Begin(transform, camera, () => ArenaEntry.NewHud?.Invoke(transform), BayStart.TakeSeed(), BayTown.MEN - 1,
                Services.TryGet(out GameState game) ? LobbyRules.Difficulty(game) : -1);     // (as BOT LEVEL shows it: a new player's EASY too)
            while (!Match.Make(inParts ? MatchCover.PART_MS : double.MaxValue))
                yield return FILES_SHARE + (1.0 - FILES_SHARE) * Match.Made;
            hud = Match.Hud as HUD;
            Match.PauseAsked += Pause;
            if (hud != null)
                Match.Choose();                                 // (its page comes with the HUD's canvas; without one the seconds run out)
            Show();
            if (Services.TryGet(out phone))
                phone.CallChanged += InCall;
            Debug.Log("WolfArena: the match on " + Match.MapName + ", " + Match.World.Pieces + " pieces, " + Match.World.Triangles + " triangles, made in "
                + Match.PartsMade + " parts, the longest " + (int)Match.LongestPart + " ms");
            if (inParts)
                Match.DrawOnce(camera);                         // (its shaders are made under the page)
        }

        // BACK while the match is still made: no more of it, and the page stays until the lobby is there
        void StopTheWayIn()
        {
            if (stopped)
                return;
            stopped = true;
            cover?.Stay();
            if (Match != null)
                Destroy(Match.gameObject);
            Match = null;
            hud = null;
            BayMatch.Hold(false);
            if (Services.TryGet<ISceneFlow>(out var flow))
                flow.GotoLobby();
        }

        void Update()
        {
            if (Map == null && hud != null)
                Show();                                         // (its small map comes with its canvas)
            if (Input.GetKeyDown(KeyCode.Escape))
                Back();
            menu?.Process(Time.unscaledDeltaTime);
            Look(Time.unscaledDeltaTime);
        }

        // how long the way in took and how even the first ten seconds were, for the log
        void Look(float delta)
        {
            if (given || !Ready)
                return;
            if (look < 0f)
            {
                look = 10f;
                WayIn = Time.realtimeSinceStartup - began;
                return;
            }
            Slowest = Mathf.Max(Slowest, delta * 1000f);
            look -= delta;
            if (look > 0f)
                return;
            given = true;
            Debug.Log("WolfArena: MONSOON BAY stood after " + (int)(WayIn * 1000f) + " ms, the slowest picture of its first ten seconds took " + (int)Slowest + " ms");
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
            if (Match == null || Match.Made < 1f)
                StopTheWayIn();
            else if (menu != null)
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
