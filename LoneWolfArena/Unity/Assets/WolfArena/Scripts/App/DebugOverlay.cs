using System;
using System.Collections;
using System.Globalization;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using WolfArena.Core;
using WolfArena.Core.Rules.Combat;
using WolfArena.Game.Online;
using WolfArena.Net;
using WolfArena.Net.Protocol.Match;
using WolfArena.Save;
using WolfArena.Server;
using WolfArena.UI;

namespace WolfArena.App
{
    /// <summary>
    /// The port's debug overlay (PLAN 2.3; the Godot game has none: its HUD's own "show FPS" setting is the hud
    /// lane's): the frame rate and the mean frame time ("60 FPS  16.7 ms"), how long a frame keeps the processor and the
    /// graphics chip with the graphics level ("CPU 11  GPU 24  MEDIUM": PartsText) and the live server's status
    /// (StatusProbe's GET /v1/status, kept short: "server OK 85 ms", "server not reachable", "server error:
    /// HTTP 503"; after it "writes off" in a build that sends the live server nothing else, WritesOff) on one low
    /// line at the bottom right of the safe area, above every scene. Bootstrap makes
    /// it once (Ensure), before the first scene of the game: it lives as long as the app (DontDestroyOnLoad)
    /// and draws above every canvas and UI Toolkit overlay panel (Unity sorts the two kinds together by sorting
    /// order, and this one has the highest a canvas can have). It never takes a touch (its canvas has no
    /// raycaster). The log (logcat) gets the FPS line every 5 s, of every frame in them and with the slowest (Measure),
    /// each server answer in full and what the game asks of the frame rate and the screen answers (FrameRateLog).
    /// THE PLATE'S PLACE is the one strip no screen of the game uses: the lowest 10 units (of the canvas's 720) right of
    /// the middle, under START and every page's last line (left of it the chat and the login's links go lower;
    /// Tests/Tour/TestPlateTests.cs walks over the screens); where its texts are too long for it, the last one goes (Fit: the
    /// server's answer, which the log has in full). A launch with the boolean extra wa_overlay false (LaunchExtra)
    /// does not draw it, for side-by-side screenshots against the Godot game; the log goes on.
    /// THE SERVER CALL is this test tool's own, not the Godot game's cadence (server_api.gd asks GET /v1/status
    /// only while the lobby shows): once at start, then StatusRefreshS after an answer (StatusRetryS after
    /// none), counted only while the app has the focus and no match scene is on (server_api.gd sends nothing in
    /// the background, and in a match only the paid challenge's calls). Once the server lane's ServerApi asks
    /// itself (fetch_config), the overlay should show that answer instead of asking a second time. It asks the
    /// server ServerApi talks to (StatusProbe.Url): the live one in a player build; in the Editor LW_SERVER_URL's,
    /// and without one a port of this machine where nothing listens ("server not reachable").
    /// AN ONLINE MATCH'S NETWORK NUMBERS (NetNumbers: the test-world build, for a test with two phones): while a match on
    /// the match server is on, the plate has them (MatchNetMeter: the ping, the server's tick, snapshots a second, lost and
    /// late ones) in the place of the server's answer, and the log gets one line with the whole match's when it is over.
    /// THE WATCH OVER LONG PICTURES (SlowFrames: the log's SLOWFRAME lines) and THE SPEED TEST (SpeedTest: the row on
    /// SETTINGS > DISPLAY, the launch extra wa_speedtest) are in the same builds: this object carries them.
    /// OFF in a release build (BuildInfo.ReleasePackage): there Ensure makes nothing.
    /// </summary>
    public sealed class DebugOverlay : MonoBehaviour
    {
        /// <summary>Tests turn the live server call off before Bootstrap makes the overlay.</summary>
        public static bool CheckServer = true;

        /// <summary>
        /// The GET /v1/status the overlay runs (StatusProbe.Run). Tests only may put a stand-in here, to watch
        /// when the overlay asks without a live server call.
        /// </summary>
        public static Func<Action<StatusResult>, IEnumerator> Probe = StatusProbe.Run;

        /// <summary>
        /// Whether an online match's network numbers are shown and logged: in the test-world build alone
        /// (ServerConfig.TestWorld). Tests turn it on.
        /// </summary>
        public static bool NetNumbers = ServerConfig.TestWorld;

        /// <summary>
        /// The launch intent's boolean extra that hides the plate when false, e.g.
        /// am start -S -a android.intent.action.MAIN -c android.intent.category.LAUNCHER --ez wa_overlay false
        /// com.lonewolf.arena.unity
        /// </summary>
        public const string LaunchExtra = "wa_overlay";

        /// <summary>The highest sorting order a canvas can have: nothing a lane draws (canvas or panel) covers it.</summary>
        public const int SortingOrder = short.MaxValue;

        /// <summary>The next GET /v1/status this long after an OK answer (server_api.gd's CFG_REFRESH_S).</summary>
        public const float StatusRefreshS = 300f;

        /// <summary>... and this long after a call that did not get one (server_api.gd's CFG_RETRY_S).</summary>
        public const float StatusRetryS = 60f;

        /// <summary>The log (logcat) gets an FPS line this often, of every frame since the last one.</summary>
        public const float LogEveryS = 5f;

        const string ObjectName = "WolfArena.DebugOverlay";
        const float RefWidth = 1280f;      // project.godot window/size/viewport_width
        const float RefHeight = 720f;      // project.godot window/size/viewport_height
        const int FpsSize = 13;            // text sizes in that 1280 x 720 space
        const int ServerSize = 12;
        const float FpsLine = 14.5f;       // the FPS line's height: with its font's own its text would stand higher than the server's
        const float Right = 64f;           // from the right edge of the safe area: clear of a screen's round corner
        const float Spacing = 10f;         // between two of its texts
        const int Side = 6;                // left and right of them
        static readonly Color PlateColor = new Color(Palette.Panel.r, Palette.Panel.g, Palette.Panel.b, 0.6f);

        readonly FrameMeter meter = new FrameMeter(0.5);            // the plate's: half a second
        readonly FrameMeter logMeter = new FrameMeter(LogEveryS);   // the log line's
        readonly FrameRateLog rate = new FrameRateLog();
        readonly MatchNetMeter net = new MatchNetMeter();
        double cpuSum, gpuSum;             // the frames' parts told in the plate's half second (FrameTimes), and how many
        int cpuN, gpuN;
        RectTransform safeArea;
        Rect appliedSafeArea;
        int appliedWidth;
        int appliedHeight;
        float nextProbeIn;
        bool probing;
        bool focused = true;   // as server_api.gd's _focused: the app starts with the focus
        bool inMatch;          // a match scene is the active scene (followed through SceneManager.activeSceneChanged)

        /// <summary>The overlay of this app, or null (not made yet, or a release build).</summary>
        public static DebugOverlay Instance { get; private set; }

        /// <summary>The overlay's canvas, the FPS line, the frame's parts with the level, the server line and an online match's
        /// lines (tests read them).</summary>
        public Canvas Canvas { get; private set; }
        public Text FpsLabel { get; private set; }
        public Text PartsLabel { get; private set; }
        public Text ServerLabel { get; private set; }
        public Text NetLabel { get; private set; }

        /// <summary>Seconds until the next GET /v1/status (it counts down only while CountsDown says so).</summary>
        public float NextProbeIn => nextProbeIn;

        /// <summary>
        /// Whether the plate is drawn: true unless the launch said wa_overlay false (LaunchExtra). Off, the overlay
        /// still measures, logs and asks the server; only its canvas is not drawn.
        /// </summary>
        public bool PlateShown
        {
            get => Canvas.enabled;
            set => Canvas.enabled = value;
        }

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

        /// <summary>
        /// "CPU 11  GPU 24  MEDIUM": the ms of work of a frame (the longer of the processor's two threads, the graphics chip;
        /// "-": the phone does not tell) and the graphics level; "" while neither a part nor a level is known.
        /// </summary>
        public static string PartsText(double cpuMs, double gpuMs, string level)
        {
            bool parts = cpuMs > 0.0 || gpuMs > 0.0;
            if (!parts && string.IsNullOrEmpty(level))
                return "";
            return "CPU " + PartMs(cpuMs) + "  GPU " + PartMs(gpuMs) + (string.IsNullOrEmpty(level) ? "" : "  " + level);
        }

        static string PartMs(double ms) => ms > 0.0 ? ms.ToString("0", CultureInfo.InvariantCulture) : "-";

        /// <summary>The graphics level the game draws with now ("MEDIUM"); "" before the app has its settings.</summary>
        static string LevelName()
        {
            if (!Services.TryGet(out GameState game))
                return "";
            long level = GV.Int(game.Settings.Get("graphics", 1L));
            return level >= 0 && level < GameState.GRAPHICS_NAMES.Count ? GameState.GRAPHICS_NAMES[(int)level] : "";
        }

        /// <summary>A frame's parts, told some frames later (FrameTimes), for the plate's half second.</summary>
        public void TakeParts(in FrameTimes.Parts p)
        {
            if (p.Cpu > 0.0)
            {
                cpuSum += p.Cpu;
                cpuN++;
            }
            if (p.Gpu > 0.0)
            {
                gpuSum += p.Gpu;
                gpuN++;
            }
        }

        void ShowParts()
        {
            PartsLabel.text = PartsText(cpuN > 0 ? cpuSum / cpuN : 0.0, gpuN > 0 ? gpuSum / gpuN : 0.0, LevelName());
            cpuSum = gpuSum = 0.0;
            cpuN = gpuN = 0;
            Fit();
        }

        /// <summary>The room the plate has on a canvas (its safe area) `width` units wide: from the banner of a marked test
        /// build in the bottom middle (LiveTestBanner) to its own right end.</summary>
        public static float Room(float width) => Mathf.Max(width, RefWidth) / 2f - LiveTestBanner.WIDTH / 2f - Right;

        void Fit() => Fit(Room(safeArea.rect.width));

        /// <summary>Which of the texts are shown: all that fit in `room`. The server's answer is the first to go; an online
        /// match's lines stand in its place and stay, there the frame's parts go.</summary>
        public void Fit(float room)
        {
            bool match = NetLabel.text.Length > 0;
            float last = match ? NetLabel.preferredWidth : ServerLabel.preferredWidth;
            bool all = 2 * Side + FpsLabel.preferredWidth + PartsLabel.preferredWidth + last + 2 * Spacing < room;
            SetShown(PartsLabel, PartsLabel.text.Length > 0 && (all || !match));
            SetShown(NetLabel, match);
            SetShown(ServerLabel, !match && (all || PartsLabel.text.Length == 0));
        }

        static void SetShown(Text label, bool on)
        {
            if (label.gameObject.activeSelf != on)
                label.gameObject.SetActive(on);
        }

        /// <summary>
        /// One frame of `delta` s: the plate's numbers once half a second is full; returns the log's line once
        /// LogEveryS are ("WolfArena: 60 FPS  16.7 ms (worst 18.2 ms)": every frame of them counts, the worst is the
        /// slowest), else null.
        /// </summary>
        public string Measure(double delta)
        {
            if (meter.Add(delta))
            {
                FpsLabel.text = FpsText(meter.Fps, meter.FrameMs);
                ShowParts();
            }
            if (!logMeter.Add(delta))
                return null;
            return "WolfArena: " + FpsText(logMeter.Fps, logMeter.FrameMs) + " (worst "
                + logMeter.WorstMs.ToString("0.0", CultureInfo.InvariantCulture) + " ms)";
        }

        /// <summary>
        /// One frame of an online match's network numbers (NetNumbers), at the phone's `nowMs`: the plate's lines when they
        /// are new (in the server line's place while the match is on). Returns the log's line of a match that is over, once,
        /// else null.
        /// </summary>
        public string MeasureNet(in MatchNetReading match, double nowMs)
        {
            if (net.Step(in match, nowMs))
            {
                NetLabel.text = net.Text;
                Fit();
            }
            return net.TakeSummary();
        }

        /// <summary>The numbers of the online match on this phone now (none: no match on the match server).</summary>
        static MatchNetReading MatchNow()
        {
            OnlineArenaView arena = NetarenaHooks.Net != null ? NetarenaHooks.Net.Arena : null;
            return MatchNetReading.Of(arena != null && arena.Session != null ? arena.Session.Client : null);
        }

        /// <summary>
        /// Whether this build sends the live server nothing but the overlay's own GET /v1/status
        /// (ServerConfig.LiveWrites off): every test build but the marked live-test one, which may make the calls on
        /// its list (LiveTestBuild), and the test-world one, whose server is its own private world (TestWorldBuild).
        /// Its other calls are answered "net" before they leave, so the coins page says
        /// SERVER NOT REACHABLE beside a plate that says "server OK": the plate then adds "writes off".
        /// </summary>
        public const bool WritesOff = !ServerConfig.LiveWrites && !ServerConfig.LiveTest && !ServerConfig.TestWorld;

        /// <summary>
        /// The plate's server text: the answer (AnswerLine) and, with writes off, "writes off" after it (the plate is
        /// one line high).
        /// </summary>
        public static string PlateLine(StatusResult result, bool writesOff)
        {
            return AnswerLine(result) + (writesOff ? "  writes off" : "");
        }

        /// <summary>
        /// The server's answer, kept short: "server OK 85 ms", "server not reachable" (nothing answered),
        /// "server error: HTTP 503" (an answer that is not OK). The log gets StatusResult.Line, with the reason.
        /// </summary>
        static string AnswerLine(StatusResult result)
        {
            if (result.Ok)
                return "server OK " + result.LatencyMs.ToString(CultureInfo.InvariantCulture) + " ms";
            if (result.Code == 0)
                return "server not reachable";
            return "server error: HTTP " + result.Code.ToString(CultureInfo.InvariantCulture);
        }

        /// <summary>When the next GET /v1/status goes out after an answer: server_api.gd's waits for its settings.</summary>
        public static float SecondsToNextProbe(bool ok)
        {
            return ok ? StatusRefreshS : StatusRetryS;
        }

        /// <summary>The scenes of a match (Arena, TeamArena, TeamArenaNet): no GET /v1/status while one is on.</summary>
        public static bool IsMatchScene(string sceneName)
        {
            return sceneName == SceneNames.Arena || sceneName == SceneNames.TeamArena
                || sceneName == SceneNames.TeamArenaNet;
        }

        /// <summary>Whether the wait for the next GET /v1/status runs: the app has the focus and no match is on.</summary>
        public static bool CountsDown(bool focused, bool inMatch)
        {
            return focused && !inMatch;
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

        /// <summary>Shows one GET /v1/status answer (the probe's callback) and plans the next call.</summary>
        public void ShowStatus(StatusResult result)
        {
            probing = false;
            nextProbeIn = SecondsToNextProbe(result.Ok);
            ServerLabel.text = PlateLine(result, WritesOff);
            ServerLabel.color = result.Ok ? Palette.TextDim : Palette.Bad;
            Fit();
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
            gameObject.AddComponent<SlowFrames>();
            SettingsPanel.SpeedTest = SpeedTest.Begin;       // (its row on SETTINGS > DISPLAY)
            ServerLabel.text = CheckServer ? "server ..." : "";
            PlateShown = LaunchSays(LaunchExtra, true);
            if (!PlateShown)
                Debug.Log("WolfArena: debug overlay not drawn (launch extra " + LaunchExtra + " false); its lines go on in the log");
            if (Application.isPlaying)
            {
                if (LaunchSays(SpeedTest.LaunchExtra, false))
                    gameObject.AddComponent<SpeedTestAtLaunch>();
                if (LaunchSays(Feel.LaunchExtra, false))
                    Feel.All(true);                          // (this test build plays the old feel until it is stopped)
                inMatch = IsMatchScene(SceneManager.GetActiveScene().name);
                SceneManager.activeSceneChanged += OnActiveSceneChanged;
            }
        }

        void OnDestroy()
        {
            SceneManager.activeSceneChanged -= OnActiveSceneChanged;
            if (Instance != this)
                return;
            Instance = null;
            SettingsPanel.SpeedTest = null;
        }

        void OnActiveSceneChanged(Scene from, Scene to)
        {
            inMatch = IsMatchScene(to.name);
        }

        // server_api.gd _notification: the focus goes with FOCUS_OUT or PAUSED, comes back with FOCUS_IN or RESUMED.
        void OnApplicationFocus(bool hasFocus)
        {
            focused = hasFocus;
        }

        void OnApplicationPause(bool paused)
        {
            focused = !paused;
        }

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            rate.Tick(dt);
            FrameTimes.Read();
            for (int i = 0; i < FrameTimes.Count; i++)
                TakeParts(in FrameTimes.At(i));
            string line = Measure(dt);
            if (line != null)
            {
                FrameMarks.Set(FrameMarks.Log);
                Debug.LogFormat(LogType.Log, LogOption.NoStacktrace, null, "{0}", line);    // (a stack trace costs more than the line)
            }
            if (NetNumbers)
            {
                string over = MeasureNet(MatchNow(), Time.realtimeSinceStartupAsDouble * 1000.0);
                if (over != null)
                    Debug.Log(over);
            }
            if (CheckServer && !probing && CountsDown(focused, inMatch))
            {
                nextProbeIn -= dt;
                if (nextProbeIn <= 0f)
                {
                    FrameMarks.Set(FrameMarks.Server);
                    probing = true;
                    StartCoroutine(Probe(ShowStatus));
                }
            }
            FitSafeArea();
        }

        /// <summary>
        /// The launch intent's boolean `extra` (`missing` when it is not there or cannot be read); `missing` off Android and
        /// in the Editor.
        /// </summary>
        static bool LaunchSays(string extra, bool missing)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                var activity = UnityEngine.Android.AndroidApplication.currentActivity;   // Unity's own: not disposed here
                using (var intent = activity != null ? activity.Call<AndroidJavaObject>("getIntent") : null)
                    return intent == null ? missing : intent.Call<bool>("getBooleanExtra", extra, missing);
            }
            catch (Exception e)
            {
                Debug.LogWarning("WolfArena: the launch's " + extra + " could not be read (" + e.Message + ")");
                return missing;
            }
#else
            return missing;
#endif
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

            var plate = new GameObject("Plate", typeof(RectTransform), typeof(Image), typeof(HorizontalLayoutGroup), typeof(ContentSizeFitter));
            plate.transform.SetParent(safeArea, false);
            var plateRect = (RectTransform)plate.transform;
            plateRect.anchorMin = plateRect.anchorMax = new Vector2(1f, 0f);
            plateRect.pivot = new Vector2(1f, 0f);
            plateRect.anchoredPosition = new Vector2(-Right, 0f);
            var image = plate.GetComponent<Image>();
            image.color = PlateColor;
            image.raycastTarget = false;
            var row = plate.GetComponent<HorizontalLayoutGroup>();
            row.padding = new RectOffset(Side, Side, -3, -3);      // (without a line's own room over its capitals and under its letters)
            row.spacing = Spacing;
            row.childAlignment = TextAnchor.LowerLeft;       // (a text of two lines grows up)
            row.childControlWidth = true;
            row.childControlHeight = true;
            row.childForceExpandWidth = false;
            row.childForceExpandHeight = false;
            var fit = plate.GetComponent<ContentSizeFitter>();
            fit.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            FpsLabel = AddLine(plateRect, "Fps", "-- FPS", "Fonts/number", FpsSize, Palette.Text);
            FpsLabel.gameObject.AddComponent<LayoutElement>().preferredHeight = FpsLine;
            PartsLabel = AddLine(plateRect, "Parts", "", "Fonts/number", FpsSize, Palette.Text);
            PartsLabel.gameObject.AddComponent<LayoutElement>().preferredHeight = FpsLine;
            PartsLabel.gameObject.SetActive(false);   // (nothing measured yet)
            ServerLabel = AddLine(plateRect, "Server", "", "Fonts/ui_semibold", ServerSize, Palette.TextDim);
            NetLabel = AddLine(plateRect, "Net", "", "Fonts/ui_semibold", ServerSize, Palette.Text);
            NetLabel.gameObject.SetActive(false);   // (no online match yet)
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
            label.alignment = TextAnchor.MiddleLeft;
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            label.verticalOverflow = VerticalWrapMode.Overflow;
            label.raycastTarget = false;
            label.text = text;
            return label;
        }
    }
}
