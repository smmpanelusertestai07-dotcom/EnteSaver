// sp-release: Assets/WolfArena/Scripts/App/LiveTestBanner.cs (WolfArena.App). THE LIVE-TEST BUILD's banner (plan S28):
// "TEST BUILD - NOT FOR PLAYERS" (WolfArena.Server.LiveTestBuild.Banner) on every screen of that build, from its start
// (LiveTestStart) to its end, and on a second line the plain words for a phone whose account is not one of the build's
// test accounts (LiveTestBuild.BannerText, asked again every REFRESH_S seconds: the account comes once the relay identity
// is ready). It is the app's, above every scene and the UI: the debug overlay's order, one above the UI's compositor and
// the phone's notice; at the bottom centre of the safe area (the camera hole), a red plate with white text, and it never
// takes a touch (no raycaster: the screen under it works as before). The test-world build (WolfArena.Server.TestWorldBuild)
// shows its own words so (ShowWords: TestWorldStart), alone on a small plate at the very edge: whole matches are played in
// it, and nothing a player reads or taps is that low (the login's Terms and Privacy line and a match's HP line are the
// lowest). No other build makes it.
// Not in Godot (Tools/ported_from/unity_only.txt). Tests: Tests/App/LiveTestBannerTests.cs.
using System;
using UnityEngine;
using UnityEngine.UI;
using WolfArena.Server;
using WolfArena.UI;

namespace WolfArena.App
{
    /// <summary>The live-test build's banner: see the file's head.</summary>
    public sealed class LiveTestBanner : MonoBehaviour
    {
        /// <summary>
        /// Over every canvas and panel a lane draws, the UI's compositor and the phone's notice (short.MaxValue - 1)
        /// included: the debug overlay's own order (it sits at the bottom right, the banner at the bottom centre).
        /// </summary>
        public const int SortingOrder = DebugOverlay.SortingOrder;

        /// <summary>The plate with the banner alone (one line), and with the account's plain words under it.</summary>
        public const float WIDTH = 440f;
        public const float HEIGHT = 30f;
        public const float WIDE_WIDTH = 1000f;
        public const float WIDE_HEIGHT = 76f;

        /// <summary>The plate's distance from the safe area's bottom edge.</summary>
        public const float BOTTOM = 4f;

        /// <summary>The small plate, for ShowWords' words when they are one line: its size, its distance from the edge and
        /// its text's size.</summary>
        public const float SMALL_WIDTH = 200f;
        public const float SMALL_HEIGHT = 18f;
        public const float SMALL_BOTTOM = 1f;
        public const int SMALL_TEXT_SIZE = 13;

        /// <summary>Its text: the game's text font, white; a long account line wraps, then shrinks to fit.</summary>
        public const int TEXT_SIZE = 18;
        public const int TEXT_MIN_SIZE = 10;

        /// <summary>How often it asks the phone's account again (seconds).</summary>
        public const float REFRESH_S = 1f;

        const string ObjectName = "WolfArena.LiveTestBanner";
        const float RefWidth = 1280f;     // project.godot window/size/viewport_width
        const float RefHeight = 720f;     // project.godot window/size/viewport_height
        static readonly Color PlateColor = new Color(Palette.DangerFill.r, Palette.DangerFill.g, Palette.DangerFill.b, 0.9f);

        static LiveTestBanner instance;

        Canvas canvas;
        RectTransform safeArea;
        RectTransform plate;
        Text label;
        Func<string> account;
        string words;                 // (ShowWords: these instead of the live-test build's)
        string loggedAccount = "";
        float sinceRefresh;
        Rect appliedSafeArea;
        int appliedWidth, appliedHeight;

        /// <summary>The banner's text now, or null when there is none (every build but the live-test build).</summary>
        public static string Shown => instance != null && instance.canvas.enabled ? instance.label.text : null;

        /// <summary>The banner's canvas, or null (tests: its order, that it takes no touch).</summary>
        public static Canvas BannerCanvas => instance != null ? instance.canvas : null;

        /// <summary>The plate's size now (tests).</summary>
        public static Vector2 PlateSize => instance != null ? instance.plate.sizeDelta : Vector2.zero;

        /// <summary>How far the plate's top is from the safe area's bottom edge now (tests).</summary>
        public static float PlateTop => instance != null ? instance.plate.anchoredPosition.y + instance.plate.sizeDelta.y : 0f;

        /// <summary>
        /// Puts the banner up (once: it stays for the app's life). `accountId` gives the phone's account id ("" none yet);
        /// it is asked now and every REFRESH_S seconds after. Only LiveTestStart calls it, in the live-test build.
        /// </summary>
        public static void Show(Func<string> accountId) => PutUp(accountId, null);

        /// <summary>
        /// Puts the banner up with `text` for the app's life, whatever the phone's account is: the test-world build's words
        /// (TestWorldBuild.BannerText), on one line (the small plate), or on two when it says why nothing is sent (the wide
        /// one). Only TestWorldStart calls it, in that build (and the Editor's shot of a screen that is asked to show it).
        /// </summary>
        public static void ShowWords(string text) => PutUp(null, text ?? "");

        static void PutUp(Func<string> accountId, string text)
        {
            if (instance == null)
            {
                var go = new GameObject(ObjectName);
                if (Application.isPlaying)
                    DontDestroyOnLoad(go);
                instance = go.AddComponent<LiveTestBanner>();
                instance.Build();
            }
            instance.account = accountId;
            instance.words = text;
            instance.canvas.enabled = true;
            Refresh();
        }

        /// <summary>
        /// Asks the phone's account now: the text (LiveTestBuild.BannerText) and the plate's size follow it, and once the
        /// account is known, one line to the log says whether it is one of the build's test accounts. Returns the text.
        /// </summary>
        public static string Refresh()
        {
            if (instance == null)
                return null;
            string id = instance.account != null ? instance.account() ?? "" : "";
            string text = instance.words ?? LiveTestBuild.BannerText(id);
            if (!string.Equals(text, instance.label.text, StringComparison.Ordinal))
            {
                instance.label.text = text;
                instance.FitPlate(text.IndexOf('\n') >= 0);       // (the banner alone, or with plain words under it)
            }
            if (id.Length != 0 && !string.Equals(id, instance.loggedAccount, StringComparison.Ordinal))
            {
                instance.loggedAccount = id;
                string problem = LiveTestBuild.AccountProblem(id);
                Debug.LogWarning("WolfArena: " + LiveTestBuild.Banner + ": "
                    + (problem.Length == 0 ? "this phone's account " + id + " is one of the build's test accounts" : problem));
            }
            instance.FitSafeArea();
            return text;
        }

        /// <summary>Tests only: the banner goes at once.</summary>
        public static void ResetForTests()
        {
            if (instance != null)
                DestroyImmediate(instance.gameObject);
            instance = null;
        }

        void Update()
        {
            sinceRefresh += Time.unscaledDeltaTime;
            if (sinceRefresh < REFRESH_S)
                return;
            sinceRefresh = 0f;
            Refresh();
        }

        void OnDestroy()
        {
            if (instance == this)
                instance = null;
        }

        void FitPlate(bool wide)
        {
            bool small = words != null && !wide;
            plate.sizeDelta = wide ? new Vector2(WIDE_WIDTH, WIDE_HEIGHT)
                : small ? new Vector2(SMALL_WIDTH, SMALL_HEIGHT) : new Vector2(WIDTH, HEIGHT);
            plate.anchoredPosition = new Vector2(0f, small ? SMALL_BOTTOM : BOTTOM);
            int size = small ? SMALL_TEXT_SIZE : TEXT_SIZE;
            label.fontSize = size;
            label.resizeTextMaxSize = size;
            var room = label.rectTransform;
            room.offsetMin = small ? new Vector2(6f, 0f) : new Vector2(10f, 2f);
            room.offsetMax = small ? new Vector2(-6f, 0f) : new Vector2(-10f, -2f);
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
            DebugOverlay.SafeAnchors(safe, width, height, out var min, out var max);
            safeArea.anchorMin = min;
            safeArea.anchorMax = max;
        }

        void Build()
        {
            canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = SortingOrder;
            canvas.enabled = false;
            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(RefWidth, RefHeight);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            var group = gameObject.AddComponent<CanvasGroup>();
            group.interactable = false;
            group.blocksRaycasts = false;

            var area = new GameObject("SafeArea", typeof(RectTransform));
            area.transform.SetParent(transform, false);
            safeArea = (RectTransform)area.transform;
            safeArea.anchorMin = Vector2.zero;
            safeArea.anchorMax = Vector2.one;
            safeArea.offsetMin = Vector2.zero;
            safeArea.offsetMax = Vector2.zero;

            var back = new GameObject("Banner", typeof(RectTransform), typeof(Image));
            back.transform.SetParent(safeArea, false);
            plate = (RectTransform)back.transform;
            plate.anchorMin = plate.anchorMax = new Vector2(0.5f, 0f);
            plate.pivot = new Vector2(0.5f, 0f);
            var image = back.GetComponent<Image>();
            image.color = PlateColor;
            image.raycastTarget = false;

            var text = new GameObject("BannerText", typeof(RectTransform), typeof(Text));
            text.transform.SetParent(plate, false);
            var textRect = (RectTransform)text.transform;
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            label = text.GetComponent<Text>();
            var font = Resources.Load<Font>("Fonts/ui_semibold");   // the Godot game's TTF under Resources
            label.font = font != null ? font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            label.resizeTextForBestFit = true;
            label.resizeTextMinSize = TEXT_MIN_SIZE;
            label.color = Color.white;
            label.alignment = TextAnchor.MiddleCenter;
            label.horizontalOverflow = HorizontalWrapMode.Wrap;
            label.verticalOverflow = VerticalWrapMode.Truncate;
            label.raycastTarget = false;
            label.text = "";
            FitPlate(false);
        }
    }
}
