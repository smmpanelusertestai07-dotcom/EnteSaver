using System;
using System.Collections;
using System.Globalization;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using WolfArena.Core;

namespace WolfArena.App
{
    /// <summary>
    /// The Unity app's first scene (the build's scene 0): what the engine's start is to the Godot game before
    /// its main scene (project.godot run/main_scene: scenes/loading.tscn). In Awake, before any other code of
    /// the game: what Godot applies from project.godot before its autoloads (ApplyEngineDefaults: the screen
    /// stays on, the frame rate's default), then AppRoot.Start() (the services in Godot's autoload order, the
    /// invariant culture; a saved setting that a register step applies, as game.gd _ready does at autoload
    /// time, wins over those defaults), then the DebugOverlay (FPS, frame time and server status above every
    /// scene; none in a release build). Its own screen is the Godot game's BOOT SPLASH (project.godot
    /// application/boot_splash): assets/ui/boot_splash.png at its own pixel size (stretch_mode 0, Disabled),
    /// centred, on the pages' own ground (the scene camera's clear colour, Palette.BootBackground), with no
    /// text (the version goes to the log). After its first frames it HANDS OVER (PLAN 2.3): to the Loading scene
    /// (scripts/loading.gd, the Godot game's main scene, which goes on to the login or the lobby through
    /// ISceneFlow), as the ui lane's scene flow is registered (App's RegisterUi); straight to the Arena (the arena
    /// lane's ArenaEntry) only without a scene flow or the Loading scene's entry (NextScene). The boot splash stays up
    /// while the next scene loads.
    /// </summary>
    public sealed class Bootstrap : MonoBehaviour
    {
        /// <summary>
        /// Tests turn the hand-off off, before the scene loads, to look at the bootstrap screen itself (each
        /// bootstrap reads it once, in Start: a test's teardown that turns it back on never moves that one on).
        /// </summary>
        public static bool HandOff = true;

        /// <summary>
        /// The app's start as Awake runs it, after ApplyEngineDefaults: AppRoot.Start. Tests only may wrap it, to
        /// stand in for a lane's register step that applies a saved setting (game.gd _ready -> apply_settings).
        /// </summary>
        public static Action StartApp = AppRoot.Start;

        /// <summary>The frame rate the game asks for until a saved setting says otherwise (autoload/game.gd DEFAULT_SETTINGS.fps).</summary>
        public const int TargetFps = 60;

        /// <summary>
        /// The screen never dims or locks while the game runs: Godot's display/window/energy_saving/keep_screen_on,
        /// true by default in Godot 4.7.2; project.godot does not set it and no script turns it off, so the Godot
        /// game keeps the screen on for its whole run (its Android export reads the setting). Unity's default
        /// follows the phone's screen timeout (SleepTimeout.SystemSetting): the loading screen, matchmaking,
        /// spectating after a death and the results would go dark and lock.
        /// </summary>
        public const int ScreenSleepTimeout = SleepTimeout.NeverSleep;

        /// <summary>
        /// The bootstrap screen is drawn this many frames before the next scene starts loading: the first
        /// frame is on the screen (and its time in the log) before any of the next scene's work begins.
        /// </summary>
        public const int HandOffFrames = 2;

        /// <summary>
        /// The boot splash, loaded by name: Resources/Boot/boot_splash.png, the drawing of assets/ui/boot_splash.png (512 x 512)
        /// on the pages' own ground, imported as Godot draws it (Editor/BootSplashImport.cs).
        /// </summary>
        public const string SplashPath = "Boot/boot_splash";

        bool firstFrameLogged;

        /// <summary>The boot splash on the screen (tests read it); null only when its image is missing (logged).</summary>
        public RawImage Splash { get; private set; }

        /// <summary>
        /// The scene the bootstrap hands over to: Loading (loading.gd, which goes on as the Godot game's boot
        /// does) when a scene flow (ISceneFlow) is registered and the Loading scene has its entry; the Arena
        /// otherwise (no scene flow registered; or a scene flow whose Loading screen is not in, which would
        /// leave the player on an empty scene).
        /// </summary>
        public static string NextScene(bool sceneFlowRegistered, bool loadingHasEntry)
        {
            return sceneFlowRegistered && loadingHasEntry ? SceneNames.Loading : SceneNames.Arena;
        }

        /// <summary>The log line of the hand-off (logcat shows where a phone build went, and why).</summary>
        public static string HandOffLine(bool sceneFlowRegistered, bool loadingHasEntry)
        {
            string next = NextScene(sceneFlowRegistered, loadingHasEntry);
            if (!sceneFlowRegistered)
                return "WolfArena: bootstrap hands over to " + next + " (no scene flow registered yet)";
            if (!loadingHasEntry)
                return "WolfArena: bootstrap hands over to " + next + " (a scene flow is registered, but the "
                    + SceneNames.Loading + " scene has no entry)";
            return "WolfArena: bootstrap hands over to " + next + " (the scene flow goes on from there)";
        }

        /// <summary>
        /// What Godot applies from project.godot before its first autoload: the screen stays on
        /// (ScreenSleepTimeout) and the frame rate's default (TargetFps). Awake runs it BEFORE AppRoot.Start(),
        /// so a saved FPS that a register step applies there (game.gd _ready -> apply_settings sets
        /// Engine.max_fps to settings.fps: 30, 60, 90 or 120) is the one that stays.
        /// </summary>
        public static void ApplyEngineDefaults()
        {
            Screen.sleepTimeout = ScreenSleepTimeout;
            Application.targetFrameRate = TargetFps;
        }

        void Awake()
        {
            ApplyEngineDefaults();
            // The app's services, in Godot's autoload order (each lane's Register step), before any other code
            // of the game runs; it also puts the whole app in the invariant culture.
            StartApp();
            DebugOverlay.Ensure();
            BuildUi();
        }

        IEnumerator Start()
        {
            bool handOff = HandOff;
            for (int i = 0; i < HandOffFrames; i++)
                yield return null;
            if (handOff)
                GoOn();
        }

        void Update()
        {
            if (!firstFrameLogged)
            {
                firstFrameLogged = true;
                Debug.Log("WolfArena: first frame " + Time.realtimeSinceStartup.ToString("0.00", CultureInfo.InvariantCulture)
                    + " s after the player started, " + Screen.width + "x" + Screen.height + ", "
                    + SystemInfo.graphicsDeviceType + ", v" + Application.version);
            }
        }

        void GoOn()
        {
            bool sceneFlow = Services.TryGet<ISceneFlow>(out _);
            bool loadingEntry = SceneEntry.EntryFor(SceneNames.Loading) != null;
            string next = NextScene(sceneFlow, loadingEntry);
            if (!Application.CanStreamedLevelBeLoaded(next))
            {
                Debug.LogError("WolfArena: the scene " + next + " is not in the build (`uwrun setup` puts every scene of "
                    + "SceneNames.All there): the bootstrap stays");
                return;
            }
            Debug.Log(HandOffLine(sceneFlow, loadingEntry));
            SceneManager.LoadSceneAsync(next, LoadSceneMode.Single);
        }

        /// <summary>
        /// Godot's boot splash: the image at its own size in screen pixels (a canvas of its own whose unit is one
        /// pixel, snapped to whole pixels: Godot floors the centred position), centred; the colour around it is
        /// the scene camera's clear colour.
        /// </summary>
        void BuildUi()
        {
            var canvasObject = new GameObject("Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            canvasObject.transform.SetParent(transform, false);
            var canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.pixelPerfect = true;
            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
            scaler.scaleFactor = 1f;

            var texture = Resources.Load<Texture2D>(SplashPath);
            if (texture == null)
            {
                Debug.LogError("WolfArena: no boot splash at Resources/" + SplashPath + ".png");
                return;
            }
            var image = new GameObject("BootSplash", typeof(RectTransform), typeof(RawImage));
            image.transform.SetParent(canvasObject.transform, false);
            var rect = (RectTransform)image.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = new Vector2(texture.width, texture.height);
            Splash = image.GetComponent<RawImage>();
            Splash.texture = texture;
            Splash.raycastTarget = false;
        }
    }
}
