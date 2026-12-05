using System.Collections;
using System.Globalization;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using WolfArena.Core;
using WolfArena.UI;

namespace WolfArena.App
{
    /// <summary>
    /// The Unity app's first scene (the build's scene 0): what the engine's start is to the Godot game before
    /// its main scene (project.godot run/main_scene: scenes/loading.tscn). In Awake, before any other code of
    /// the game: AppRoot.Start() (the services in Godot's autoload order, the invariant culture), then the
    /// DebugOverlay (FPS, frame time and server status above every scene; none in a release build). Its own
    /// screen: the game's colours with WOLF ARENA in the game's title font and the version, built here in code
    /// on a 1280 x 720 canvas that grows like the Godot game's (project.godot: stretch canvas_items, aspect
    /// expand). After its first frames it HANDS OVER (PLAN 2.3): to the Loading scene (scripts/loading.gd, the
    /// Godot game's main scene, which goes on to the login or the lobby through ISceneFlow) once the ui lane's
    /// scene flow is registered; until then straight to the Arena (today's build: the arena lane's ArenaEntry).
    /// The bootstrap screen stays up while the next scene loads.
    /// </summary>
    public sealed class Bootstrap : MonoBehaviour
    {
        /// <summary>
        /// Tests turn the hand-off off, before the scene loads, to look at the bootstrap screen itself (each
        /// bootstrap reads it once, in Start: a test's teardown that turns it back on never moves that one on).
        /// </summary>
        public static bool HandOff = true;

        /// <summary>The frame rate the game asks for (autoload/game.gd DEFAULT_SETTINGS.fps).</summary>
        public const int TargetFps = 60;

        /// <summary>
        /// The bootstrap screen is drawn this many frames before the next scene starts loading: the first
        /// frame is on the screen (and its time in the log) before any of the next scene's work begins.
        /// </summary>
        public const int HandOffFrames = 2;

        const float RefWidth = 1280f;    // project.godot window/size/viewport_width
        const float RefHeight = 720f;    // project.godot window/size/viewport_height

        [SerializeField] Font titleFont;   // assets/fonts/title.ttf (Bebas Neue)
        [SerializeField] Font textFont;    // assets/fonts/ui_semibold.ttf (Rajdhani SemiBold)

        bool firstFrameLogged;

        /// <summary>The title and the version line (tests read them).</summary>
        public Text Title { get; private set; }
        public Text VersionLabel { get; private set; }

        /// <summary>
        /// The scene the bootstrap hands over to: Loading (loading.gd, which goes on as the Godot game's boot
        /// does) when a scene flow (ISceneFlow) is registered and the Loading scene has its entry; the Arena
        /// otherwise (no scene flow yet: today's build; or a scene flow whose Loading screen is not in yet,
        /// which would leave the player on an empty scene).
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

        void Awake()
        {
            // The app's services first, in Godot's autoload order (each lane's Register step), before any
            // other code of the game runs; it also puts the whole app in the invariant culture.
            AppRoot.Start();
            DebugOverlay.Ensure();
            Application.targetFrameRate = TargetFps;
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

        void BuildUi()
        {
            var canvasObject = new GameObject("Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            canvasObject.transform.SetParent(transform, false);
            var canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(RefWidth, RefHeight);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            var root = canvasObject.transform;

            Title = AddText(root, "Title", "WOLF ARENA", titleFont, 132, Palette.Text, new Vector2(0.5f, 0.5f), new Vector2(0f, 52f));
            var rule = new GameObject("Rule", typeof(RectTransform), typeof(Image));
            rule.transform.SetParent(root, false);
            var ruleRect = (RectTransform)rule.transform;
            ruleRect.anchorMin = ruleRect.anchorMax = new Vector2(0.5f, 0.5f);
            ruleRect.sizeDelta = new Vector2(260f, 5f);
            ruleRect.anchoredPosition = new Vector2(0f, -22f);
            var ruleImage = rule.GetComponent<Image>();
            ruleImage.color = Palette.Accent;
            ruleImage.raycastTarget = false;
            VersionLabel = AddText(root, "Version", "v" + Application.version, textFont, 30, Palette.TextDim, new Vector2(0.5f, 0.5f), new Vector2(0f, -62f));
        }

        static Text AddText(Transform parent, string name, string text, Font font, int size, Color color, Vector2 anchor, Vector2 position)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            var rect = (RectTransform)go.transform;
            rect.anchorMin = rect.anchorMax = anchor;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = new Vector2(1200f, size * 1.4f);
            var label = go.GetComponent<Text>();
            label.font = font != null ? font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            label.fontSize = size;
            label.color = color;
            label.alignment = TextAnchor.MiddleCenter;
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            label.verticalOverflow = VerticalWrapMode.Overflow;
            label.raycastTarget = false;
            label.text = text;
            return label;
        }
    }
}
