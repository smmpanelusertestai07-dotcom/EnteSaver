using System;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;

namespace WolfArena.UI
{
    /// <summary>
    /// scripts/ui.gd (pin 19eeff1) margins_for_test, keep_clear_of_cutout, pad_clear_of_cutout, _follow_cutout
    /// and safe_margins: keeping the menus clear of a phone's camera cutout. The game draws over the whole
    /// screen (immersive; Unity: renderOutsideSafeArea), so in landscape a punch-hole camera sits over the
    /// canvas's left or right edge.
    /// </summary>
    public static partial class UiKit
    {
        /// <summary>ui.gd margins_for_test: screenshot tours and checks set this to stand in for a phone's camera
        /// cutout (x >= 0). Never in an exported build (Godot: not OS.has_feature("template"); here: the
        /// Editor only).</summary>
        public static Vector2 MarginsForTest = new Vector2(-1f, -1f);

        /// <summary>ui.gd keep_clear_of_cutout: keeps a full-screen element's left and right edges clear of the
        /// camera cutout (SafeMargins): its offsets follow the cutout now, on a size change and every second
        /// (turning the phone over moves the cutout to the other side without one).</summary>
        public static void KeepClearOfCutout(VisualElement c)
        {
            FollowCutout(c, () =>
            {
                if (c.panel == null) return;   // Godot: is_inside_tree()
                var m = SafeMargins(c);
                c.style.left = m.x;            // offset_left = m.x
                c.style.right = m.y;           // offset_right = -m.y
            });
        }

        /// <summary>ui.gd pad_clear_of_cutout: the same for a panel whose background runs to the screen's edge:
        /// the element `m` (Godot: a MarginContainer inside the panel) pads its content by the cutout, rounded up,
        /// on the sides it touches (`left`, `right`).</summary>
        public static void PadClearOfCutout(VisualElement m, bool left = true, bool right = false)
        {
            FollowCutout(m, () =>
            {
                if (m.panel == null) return;
                var cut = SafeMargins(m);
                m.style.paddingLeft = left ? Mathf.CeilToInt(cut.x) : 0;
                m.style.paddingRight = right ? Mathf.CeilToInt(cut.y) : 0;
            });
        }

        /// <summary>ui.gd _follow_cutout: `apply` every second while the element is shown (Godot: a 1 s Timer
        /// child), when its size changes (resized), at once and once more on the next frame (call_deferred); and,
        /// as UI Toolkit builds a page before it is shown, when it is attached to the screen.</summary>
        static void FollowCutout(VisualElement c, Action apply)
        {
            c.schedule.Execute(apply).Every(1000);
            c.RegisterCallback<GeometryChangedEvent>(_ => apply());
            c.RegisterCallback<AttachToPanelEvent>(_ => apply());
            apply();                       // at once when already shown (no frame under the cutout)
            c.schedule.Execute(apply);
        }

        /// <summary>
        /// ui.gd safe_margins: the sides of the screen that a camera cutout covers, in canvas pixels (x left,
        /// y right; the display's safe area, which immersive full screen does not keep clear by itself). Zero
        /// where the whole screen is safe and off phones; at most 12 % of the width a side. `inPanel`: an element
        /// of the screen asked about (Godot passes its viewport); zero while it is not shown.
        /// </summary>
        public static Vector2 SafeMargins(VisualElement inPanel)
        {
            if (MarginsForTest.x >= 0f && Application.isEditor) return MarginsForTest;
            if (inPanel == null || inPanel.panel == null || !Application.isMobilePlatform) return Vector2.zero;
            var window = new Vector2Int(Screen.width, Screen.height);
            return SafeMargins(UiRoot.CanvasSize(window).x, SafeArea(window), Vector2Int.zero, window);
        }

        /// <summary>
        /// safe_margins' arithmetic, for a canvas `canvasWidth` canvas pixels wide shown in a window of
        /// `windowSize` screen pixels at `windowPosition` on a screen whose safe area is `safeArea` (screen
        /// pixels; DisplayServer.get_display_safe_area()). A phone's window is the whole screen at (0, 0).
        /// </summary>
        public static Vector2 SafeMargins(float canvasWidth, RectInt safeArea, Vector2Int windowPosition, Vector2Int windowSize)
        {
            if (safeArea.width <= 0 || windowSize.x <= 0) return Vector2.zero;
            double k = canvasWidth / (double)windowSize.x;
            double most = canvasWidth * 0.12;
            return new Vector2(
                (float)Clamp((safeArea.x - windowPosition.x) * k, 0.0, most),
                (float)Clamp((windowPosition.x + windowSize.x - safeArea.xMax) * k, 0.0, most));
        }

        /// <summary>The screen's safe area in screen pixels, x to the right (only x matters): the platform's
        /// display cutout insets (left, top, right, bottom) when the platform service gives them, else Unity's.</summary>
        static RectInt SafeArea(Vector2Int window)
        {
            if (Services.TryGet<IPlatform>(out var platform))
            {
                var insets = platform.SafeAreaInsets;
                if (insets != null && insets.Length >= 4)
                {
                    int l = Mathf.RoundToInt(insets[0]), t = Mathf.RoundToInt(insets[1]);
                    int r = Mathf.RoundToInt(insets[2]), b = Mathf.RoundToInt(insets[3]);
                    return new RectInt(l, t, window.x - l - r, window.y - t - b);
                }
            }
            var safe = Screen.safeArea;
            return new RectInt(Mathf.RoundToInt(safe.x), Mathf.RoundToInt(window.y - safe.yMax),
                Mathf.RoundToInt(safe.width), Mathf.RoundToInt(safe.height));
        }

        static double Clamp(double v, double lo, double hi) => v < lo ? lo : v > hi ? hi : v;
    }
}
