using System.Globalization;
using UnityEngine;
using UnityEngine.UI;
using WolfArena.Core;
using WolfArena.Net;
using WolfArena.UI;

namespace WolfArena.App
{
    /// <summary>
    /// The Unity port's first scene (STEP 1): it proves the project, the build and the phone, and is
    /// replaced by the real boot (scripts/loading.gd) later. A dark screen in the game's colours with
    /// WOLF ARENA in the game's title font, the version, an FPS counter with the frame time, and ONE
    /// read-only call to the live server's GET /v1/status: "server OK &lt;latency&gt; ms" or the error.
    /// Nothing else. The UI is built here in code on a 1280 x 720 canvas that grows like the Godot
    /// game's (project.godot: stretch canvas_items, aspect expand).
    /// </summary>
    public sealed class Bootstrap : MonoBehaviour
    {
        /// <summary>Tests turn the live call off before the scene loads.</summary>
        public static bool CheckServer = true;

        /// <summary>The frame rate the game asks for (autoload/game.gd DEFAULT_SETTINGS.fps).</summary>
        public const int TargetFps = 60;

        const float RefWidth = 1280f;    // project.godot window/size/viewport_width
        const float RefHeight = 720f;    // project.godot window/size/viewport_height
        const float LogEveryS = 5f;      // the FPS line also goes to the log (logcat) this often

        [SerializeField] Font titleFont;   // assets/fonts/title.ttf (Bebas Neue)
        [SerializeField] Font textFont;    // assets/fonts/ui_semibold.ttf (Rajdhani SemiBold)
        [SerializeField] Font numberFont;  // assets/fonts/number.ttf (Teko SemiBold)

        readonly FrameMeter meter = new FrameMeter(0.5);
        Text fpsLabel;
        Text serverLabel;
        bool firstFrameLogged;
        float logTimer;

        /// <summary>The title, the version, the FPS and the server lines (tests read them).</summary>
        public Text Title { get; private set; }
        public Text VersionLabel { get; private set; }
        public Text FpsLabel => fpsLabel;
        public Text ServerLabel => serverLabel;

        void Awake()
        {
            // The app's services first, in Godot's autoload order (each lane's Register step), before any
            // other code of the game runs; it also puts the whole app in the invariant culture.
            AppRoot.Start();
            Application.targetFrameRate = TargetFps;
            BuildUi();
        }

        void Start()
        {
            if (CheckServer)
            {
                serverLabel.text = "server ...";
                StartCoroutine(StatusProbe.Run(OnStatus));
            }
            else
            {
                serverLabel.text = "";
            }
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
            if (meter.Add(Time.unscaledDeltaTime))
                fpsLabel.text = FpsText(meter.Fps, meter.FrameMs);
            logTimer += Time.unscaledDeltaTime;
            if (logTimer >= LogEveryS && meter.Fps > 0)
            {
                logTimer = 0f;
                Debug.Log("WolfArena: " + FpsText(meter.Fps, meter.FrameMs) + " (worst "
                    + meter.WorstMs.ToString("0.0", CultureInfo.InvariantCulture) + " ms)");
            }
        }

        /// <summary>"60 FPS  16.7 ms": frames per second and the mean frame time.</summary>
        public static string FpsText(double fps, double frameMs)
        {
            return fps.ToString("0", CultureInfo.InvariantCulture) + " FPS  "
                + frameMs.ToString("0.0", CultureInfo.InvariantCulture) + " ms";
        }

        void OnStatus(StatusResult result)
        {
            serverLabel.text = result.Line;
            serverLabel.color = result.Ok ? Palette.Text : Palette.Bad;
            Debug.Log("WolfArena: " + result.Line);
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
            serverLabel = AddText(root, "Server", "", textFont, 30, Palette.TextDim, new Vector2(0.5f, 0.5f), new Vector2(0f, -108f));
            fpsLabel = AddText(root, "Fps", "-- FPS", numberFont, 34, Palette.TextDim, new Vector2(0f, 1f), new Vector2(28f, -18f));
            fpsLabel.alignment = TextAnchor.UpperLeft;
            var fpsRect = fpsLabel.rectTransform;
            fpsRect.pivot = new Vector2(0f, 1f);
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
