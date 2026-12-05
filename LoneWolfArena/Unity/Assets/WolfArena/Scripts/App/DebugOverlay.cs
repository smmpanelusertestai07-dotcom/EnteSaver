using System.Globalization;
using UnityEngine;
using UnityEngine.UI;
using WolfArena.Core;
using WolfArena.Net;
using WolfArena.UI;

namespace WolfArena.App
{
    /// <summary>
    /// The port's debug overlay (PLAN 2.3; the Godot game has none: its HUD's own "show FPS" setting is the hud
    /// lane's): the frame rate and the mean frame time ("60 FPS  16.7 ms") and the live server's status
    /// (StatusProbe's GET /v1/status: "server OK 85 ms" or what went wrong) in a small plate in the top-right
    /// corner, above every scene. Bootstrap makes it once (Ensure), before the first scene of the game: it lives
    /// as long as the app (DontDestroyOnLoad) and draws above every canvas and UI Toolkit overlay panel (Unity
    /// sorts the two kinds together by sorting order, and this one has the highest a canvas can have). It never
    /// takes a touch (its canvas has no raycaster). The FPS line also goes to the log every 5 s, so a phone run
    /// can be read from logcat. OFF in a release build (BuildInfo.ReleasePackage): there Ensure makes nothing.
    /// </summary>
    public sealed class DebugOverlay : MonoBehaviour
    {
        /// <summary>Tests turn the live server call off before Bootstrap makes the overlay.</summary>
        public static bool CheckServer = true;

        /// <summary>The highest sorting order a canvas can have: nothing a lane draws (canvas or panel) covers it.</summary>
        public const int SortingOrder = short.MaxValue;

        /// <summary>The next GET /v1/status this long after an OK answer (server_api.gd CFG_REFRESH_S: the game's own cadence).</summary>
        public const float StatusRefreshS = 300f;

        /// <summary>... and this long after a call that did not get one (server_api.gd CFG_RETRY_S).</summary>
        public const float StatusRetryS = 60f;

        /// <summary>The FPS line also goes to the log (logcat) this often.</summary>
        public const float LogEveryS = 5f;

        const string ObjectName = "WolfArena.DebugOverlay";
        const float RefWidth = 1280f;      // project.godot window/size/viewport_width (as Bootstrap)
        const float RefHeight = 720f;      // project.godot window/size/viewport_height
        const int FpsSize = 24;            // text sizes in that 1280 x 720 space
        const int ServerSize = 18;
        const float Inset = 12f;           // from the top and right edges of the safe area
        static readonly Color PlateColor = new Color(Palette.Panel.r, Palette.Panel.g, Palette.Panel.b, 0.6f);

        readonly FrameMeter meter = new FrameMeter(0.5);
        RectTransform safeArea;
        Rect appliedSafeArea;
        int appliedWidth;
        int appliedHeight;
        float logTimer;
        float nextProbeIn;
        bool probing;

        /// <summary>The overlay of this app, or null (not made yet, or a release build).</summary>
        public static DebugOverlay Instance { get; private set; }

        /// <summary>The overlay's canvas, the FPS line and the server line (tests read them).</summary>
        public Canvas Canvas { get; private set; }
        public Text FpsLabel { get; private set; }
        public Text ServerLabel { get; private set; }

        /// <summary>Seconds until the next GET /v1/status (it counts down only while no call is out).</summary>
        public float NextProbeIn => nextProbeIn;

        /// <summary>Whether an app with this Android package shows the overlay: every build but a release build.</summary>
        public static bool ShownIn(string packageId)
        {
            return !BuildInfo.IsReleasePackage(packageId);
        }

        /// <summary>Makes the overlay once (Bootstrap calls it); the same one after that; null in a release build.</summary>
        public static DebugOverlay Ensure()
        {
            return Ensure(Application.identifier);
        }

        /// <summary>Ensure() for an app whose Android package is packageId (tests give the release package).</summary>
        public static DebugOverlay Ensure(string packageId)
        {
            if (Instance != null)
                return Instance;
            if (!ShownIn(packageId))
                return null;
            var go = new GameObject(ObjectName);
            if (Application.isPlaying)
                DontDestroyOnLoad(go);   // EditMode tests: a plain object
            var overlay = go.AddComponent<DebugOverlay>();
            overlay.Build();   // playing, Awake (inside AddComponent) has built it already; in EditMode Awake never runs
            return overlay;
        }

        /// <summary>
        /// Tests only: removes the overlay at once (a Destroy would leave it findable until the frame ends, and
        /// synchronous tests run within one frame), so the next Ensure makes a new one.
        /// </summary>
        public static void ResetForTests()
        {
            if (Instance != null)
                DestroyImmediate(Instance.gameObject);
            Instance = null;
        }

        /// <summary>"60 FPS  16.7 ms": frames per second and the mean frame time (invariant digits).</summary>
        public static string FpsText(double fps, double frameMs)
        {
            return fps.ToString("0", CultureInfo.InvariantCulture) + " FPS  "
                + frameMs.ToString("0.0", CultureInfo.InvariantCulture) + " ms";
        }

        /// <summary>When the next GET /v1/status goes out after an answer: the game's own cadence (server_api.gd).</summary>
        public static float SecondsToNextProbe(bool ok)
        {
            return ok ? StatusRefreshS : StatusRetryS;
        }

        /// <summary>
        /// The safe area (Screen.safeArea: the screen without a display cutout) as anchors of the whole
        /// screen, so the plate never sits under the camera hole whichever way the phone is turned.
        /// </summary>
        public static void SafeAnchors(Rect safe, int width, int height, out Vector2 min, out Vector2 max)
        {
            if (width <= 0 || height <= 0 || safe.width <= 0f || safe.height <= 0f)
            {
                min = Vector2.zero;
                max = Vector2.one;
                return;
            }
            min = new Vector2(Mathf.Clamp01(safe.xMin / width), Mathf.Clamp01(safe.yMin / height));
            max = new Vector2(Mathf.Clamp01(safe.xMax / width), Mathf.Clamp01(safe.yMax / height));
        }

        /// <summary>Shows one GET /v1/status answer (StatusProbe's callback) and plans the next call.</summary>
        public void ShowStatus(StatusResult result)
        {
            probing = false;
            nextProbeIn = SecondsToNextProbe(result.Ok);
            ServerLabel.text = result.Line;
            ServerLabel.color = result.Ok ? Palette.TextDim : Palette.Bad;
            Debug.Log("WolfArena: " + result.Line);
        }

        void Awake()
        {
            Build();
        }

        void Build()
        {
            if (Canvas != null)
                return;   // built already
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);   // one overlay per app
                return;
            }
            Instance = this;
            BuildUi();
            ServerLabel.text = CheckServer ? "server ..." : "";
        }

        void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
        }

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            if (meter.Add(dt))
                FpsLabel.text = FpsText(meter.Fps, meter.FrameMs);
            logTimer += dt;
            if (logTimer >= LogEveryS && meter.Fps > 0)
            {
                logTimer = 0f;
                Debug.Log("WolfArena: " + FpsText(meter.Fps, meter.FrameMs) + " (worst "
                    + meter.WorstMs.ToString("0.0", CultureInfo.InvariantCulture) + " ms)");
            }
            if (CheckServer && !probing)
            {
                nextProbeIn -= dt;
                if (nextProbeIn <= 0f)
                {
                    probing = true;
                    StartCoroutine(StatusProbe.Run(ShowStatus));
                }
            }
            FitSafeArea();
        }

        void FitSafeArea()
        {
            Rect safe = Screen.safeArea;
            int width = Screen.width;
            int height = Screen.height;
            if (safe == appliedSafeArea && width == appliedWidth && height == appliedHeight)
                return;
            appliedSafeArea = safe;
            appliedWidth = width;
            appliedHeight = height;
            SafeAnchors(safe, width, height, out var min, out var max);
            safeArea.anchorMin = min;
            safeArea.anchorMax = max;
        }

        void BuildUi()
        {
            Canvas = gameObject.AddComponent<Canvas>();
            Canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            Canvas.sortingOrder = SortingOrder;
            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(RefWidth, RefHeight);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;

            var area = new GameObject("SafeArea", typeof(RectTransform));
            area.transform.SetParent(transform, false);
            safeArea = (RectTransform)area.transform;
            safeArea.anchorMin = Vector2.zero;
            safeArea.anchorMax = Vector2.one;
            safeArea.offsetMin = Vector2.zero;
            safeArea.offsetMax = Vector2.zero;
            FitSafeArea();

            var plate = new GameObject("Plate", typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            plate.transform.SetParent(safeArea, false);
            var plateRect = (RectTransform)plate.transform;
            plateRect.anchorMin = plateRect.anchorMax = new Vector2(1f, 1f);
            plateRect.pivot = new Vector2(1f, 1f);
            plateRect.anchoredPosition = new Vector2(-Inset, -Inset);
            var image = plate.GetComponent<Image>();
            image.color = PlateColor;
            image.raycastTarget = false;
            var column = plate.GetComponent<VerticalLayoutGroup>();
            column.padding = new RectOffset(10, 10, 4, 5);
            column.spacing = 0f;
            column.childAlignment = TextAnchor.UpperRight;
            column.childControlWidth = true;
            column.childControlHeight = true;
            column.childForceExpandWidth = false;
            column.childForceExpandHeight = false;
            var fit = plate.GetComponent<ContentSizeFitter>();
            fit.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            FpsLabel = AddLine(plateRect, "Fps", "-- FPS", "Fonts/number", FpsSize, Palette.Text);
            ServerLabel = AddLine(plateRect, "Server", "", "Fonts/ui_semibold", ServerSize, Palette.TextDim);
        }

        static Text AddLine(Transform parent, string name, string text, string fontPath, int size, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            var label = go.GetComponent<Text>();
            var font = Resources.Load<Font>(fontPath);   // the Godot game's TTF under Resources (PLAN 2.3)
            label.font = font != null ? font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            label.fontSize = size;
            label.color = color;
            label.alignment = TextAnchor.UpperRight;
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            label.verticalOverflow = VerticalWrapMode.Overflow;
            label.raycastTarget = false;
            label.text = text;
            return label;
        }
    }
}
