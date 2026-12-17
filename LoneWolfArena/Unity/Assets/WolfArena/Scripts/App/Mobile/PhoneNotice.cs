// The mobile lane (sp-mobile): Assets/WolfArena/Scripts/App/Mobile/PhoneNotice.cs. The line the player sees when the
// phone did something the game answers by itself (PhoneHost: the internet went or came back, a Wi-Fi that needs a
// sign-in, the graphics lowered because the phone is hot) where the lobby's own notices are not there to take it: in
// the login, and in a lobby whose notices are not up (PhoneHost sends it to the lobby's notices when they are, and
// keeps it from a match: Core's PhoneLines). It looks and moves as the lobby's notice (lobby_net.gd toast: a dark plate
// with the accent's edge, 660 x 64 at the top centre, it slides in over 0.22 s, stays TOAST_S seconds and fades over
// 0.3 s; a newer line takes its place), but it is the app's, above every scene and every canvas but the debug
// overlay, inside the safe area (the camera hole), and it never takes a touch (no raycaster: the screen under it works
// as before). It goes with its scene (Hide). Hidden, its canvas is off and it costs nothing a frame.
using System;
using UnityEngine;
using UnityEngine.UI;
using WolfArena.UI;

namespace WolfArena.App
{
    public sealed class PhoneNotice : MonoBehaviour
    {
        /// <summary>lobby_net.gd TOAST_S, TOAST_W, TOAST_H, TOAST_TOP: how long it stays, its size, where it stops.</summary>
        public const float SHOW_S = 4f;
        public const float WIDTH = 660f;
        public const float HEIGHT = 64f;
        public const float TOP = 10f;

        /// <summary>toast(): the slide in (offset_top over 0.22 s, cubic ease out) and the fade (modulate:a over 0.3 s).</summary>
        public const float SLIDE_S = 0.22f;
        public const float FADE_S = 0.3f;

        /// <summary>toast(): UI.label(text, 20, UI.TEXT, "semi"); a long line wraps, then shrinks to fit.</summary>
        public const int TEXT_SIZE = 20;
        public const int TEXT_MIN_SIZE = 14;

        /// <summary>Above every canvas a lane draws; under the debug overlay (DebugOverlay.SortingOrder).</summary>
        public const int SortingOrder = short.MaxValue - 1;

        const string ObjectName = "WolfArena.PhoneNotice";
        const float RefWidth = 1280f;     // project.godot window/size/viewport_width
        const float RefHeight = 720f;     // project.godot window/size/viewport_height
        const float EDGE = 2f;            // UI.chamfer(..., 12, 2, ...): the edge's width
        static readonly Color PlateColor = new Color(0.05f, 0.05f, 0.045f, 0.94f);   // toast(): UI.chamfer's colour
        static readonly Color EdgeColor = new Color(Palette.Accent.r, Palette.Accent.g, Palette.Accent.b, 0.9f);

        static PhoneNotice instance;

        Canvas canvas;
        CanvasGroup group;
        RectTransform safeArea;
        RectTransform plate;
        Text label;
        Rect appliedSafeArea;
        int appliedWidth, appliedHeight;
        float shownFor = -1f;             // seconds since the line came; < 0: hidden

        /// <summary>The line on the screen now, or null.</summary>
        public static string Shown => instance != null && instance.shownFor >= 0f ? instance.label.text : null;

        /// <summary>The plate's top edge below the safe area's top now (tests: the slide in).</summary>
        public static float PlateTop => instance != null ? -instance.plate.anchoredPosition.y : float.NaN;

        /// <summary>Its opacity now (tests: the fade).</summary>
        public static float Alpha => instance != null ? instance.group.alpha : 0f;

        /// <summary>Shows `text` (a newer line takes the place of the one on the screen, as a newer toast).</summary>
        public static void Show(string text)
        {
            if (string.IsNullOrEmpty(text))
                return;
            if (instance == null)
            {
                var go = new GameObject(ObjectName);
                if (Application.isPlaying)
                    DontDestroyOnLoad(go);
                instance = go.AddComponent<PhoneNotice>();
                instance.Build();
            }
            instance.label.text = text;
            instance.shownFor = 0f;
            instance.canvas.enabled = true;
            instance.Place();
        }

        /// <summary>One frame, `dt` seconds after the last (PhoneHost.Step): the slide, the stay and the fade.</summary>
        public static void Step(double dt)
        {
            if (instance == null || instance.shownFor < 0f)
                return;
            if (dt > 0.0)
                instance.shownFor += (float)Math.Min(dt, 3600.0);
            if (instance.shownFor >= SLIDE_S + SHOW_S + FADE_S)
            {
                instance.shownFor = -1f;
                instance.canvas.enabled = false;
                return;
            }
            instance.Place();
        }

        /// <summary>The line goes at once (its scene went: PhoneHost.EnterScene).</summary>
        public static void Hide()
        {
            if (instance == null || instance.shownFor < 0f)
                return;
            instance.shownFor = -1f;
            instance.canvas.enabled = false;
        }

        /// <summary>Tests only: the notice goes at once.</summary>
        public static void ResetForTests()
        {
            if (instance != null)
                DestroyImmediate(instance.gameObject);
            instance = null;
        }

        void OnDestroy()
        {
            if (instance == this)
                instance = null;
        }

        /// <summary>Where the plate is and how clear, `shownFor` seconds after the line came.</summary>
        void Place()
        {
            FitSafeArea();
            float t = shownFor;
            float from = -HEIGHT - 8f;    // toast(): offset_top starts at -TOAST_H - 8, above the screen
            float top = TOP;
            if (t < SLIDE_S)
            {
                float k = 1f - t / SLIDE_S;
                top = from + (TOP - from) * (1f - k * k * k);   // TRANS_CUBIC, EASE_OUT
            }
            plate.anchoredPosition = new Vector2(0f, -top);
            float fade = t - SLIDE_S - SHOW_S;
            group.alpha = fade <= 0f ? 1f : Mathf.Clamp01(1f - fade / FADE_S);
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
            group = gameObject.AddComponent<CanvasGroup>();
            group.interactable = false;
            group.blocksRaycasts = false;

            var area = new GameObject("SafeArea", typeof(RectTransform));
            area.transform.SetParent(transform, false);
            safeArea = (RectTransform)area.transform;
            safeArea.anchorMin = Vector2.zero;
            safeArea.anchorMax = Vector2.one;
            safeArea.offsetMin = Vector2.zero;
            safeArea.offsetMax = Vector2.zero;

            // The edge: the accent plate, and the dark plate EDGE px inside it.
            var edge = new GameObject("Notice", typeof(RectTransform), typeof(Image));
            edge.transform.SetParent(safeArea, false);
            plate = (RectTransform)edge.transform;
            plate.anchorMin = plate.anchorMax = new Vector2(0.5f, 1f);
            plate.pivot = new Vector2(0.5f, 1f);
            plate.sizeDelta = new Vector2(WIDTH, HEIGHT);
            var edgeImage = edge.GetComponent<Image>();
            edgeImage.color = EdgeColor;
            edgeImage.raycastTarget = false;

            var inner = new GameObject("Plate", typeof(RectTransform), typeof(Image));
            inner.transform.SetParent(plate, false);
            var innerRect = (RectTransform)inner.transform;
            innerRect.anchorMin = Vector2.zero;
            innerRect.anchorMax = Vector2.one;
            innerRect.offsetMin = new Vector2(EDGE, EDGE);
            innerRect.offsetMax = new Vector2(-EDGE, -EDGE);
            var innerImage = inner.GetComponent<Image>();
            innerImage.color = PlateColor;
            innerImage.raycastTarget = false;

            var text = new GameObject("NoticeText", typeof(RectTransform), typeof(Text));
            text.transform.SetParent(plate, false);
            var textRect = (RectTransform)text.transform;
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = new Vector2(20f, 4f);     // toast(): the row's offset_left 20, offset_right -18
            textRect.offsetMax = new Vector2(-18f, -4f);
            label = text.GetComponent<Text>();
            var font = Resources.Load<Font>("Fonts/ui_semibold");   // the Godot game's TTF under Resources
            label.font = font != null ? font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            label.fontSize = TEXT_SIZE;
            label.resizeTextForBestFit = true;
            label.resizeTextMinSize = TEXT_MIN_SIZE;
            label.resizeTextMaxSize = TEXT_SIZE;
            label.color = Palette.Text;
            label.alignment = TextAnchor.MiddleCenter;
            label.horizontalOverflow = HorizontalWrapMode.Wrap;
            label.verticalOverflow = VerticalWrapMode.Truncate;
            label.raycastTarget = false;
        }
    }
}
