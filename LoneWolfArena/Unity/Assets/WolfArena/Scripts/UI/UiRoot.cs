using System;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;

namespace WolfArena.UI
{
    /// <summary>
    /// The UI root (PLAN 2.4): every scene's UI is ONE UIDocument, made in code by the scene's entry
    /// (UiRoot.Create), in the app's one panel (Settings, a PanelSettings made at run time). The panel is Godot's
    /// canvas: project.godot sets the canvas to 1280 x 720 (window/size/viewport_width, viewport_height) with
    /// stretch mode canvas_items and aspect expand, so the canvas keeps 720 px of height on a wide phone and
    /// grows sideways (2400 x 1080: 1600 x 720 at 1.5 screen pixels per canvas pixel), and keeps 1280 px of
    /// width on a tall screen. Unity's ScaleWithScreenSize with the screen match mode Expand does the same, so
    /// sizes and positions in canvas pixels (all of ui.gd's) are the panel's pixels. (Godot rounds the grown
    /// side down to whole pixels and stretches by the rest, 2408 x 1080: 1605 x 720 at 1.50031 x 1.5, where
    /// Unity keeps 1605.33 x 720 at 1.5: a third of a pixel.) On a device the panel draws into a texture of the
    /// screen's size and UiCompositor lays it over the camera (the UI mixed in sRGB numbers, as Godot's 2D).
    /// </summary>
    public static class UiRoot
    {
        /// <summary>project.godot display/window/size/viewport_width: the canvas's reference width.</summary>
        public const int VIEWPORT_WIDTH = 1280;

        /// <summary>project.godot display/window/size/viewport_height: the canvas's reference height.</summary>
        public const int VIEWPORT_HEIGHT = 720;

        static PanelSettings settings;

        /// <summary>The app's panel: made on first use, kept for the app's life, shared by the scenes' UIs.</summary>
        public static PanelSettings Settings
        {
            get
            {
                if (settings == null) settings = MakePanelSettings();
                return settings;
            }
        }

        /// <summary>A panel with Godot's canvas (canvas_items, expand from 1280 x 720) and the code theme.</summary>
        public static PanelSettings MakePanelSettings()
        {
            var ps = NewPanelSettings();
            ps.name = "WolfArena UI";
            ps.hideFlags = HideFlags.DontUnloadUnusedAsset;
            ps.themeStyleSheet = UiTheme.StyleSheet;
            ps.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            ps.referenceResolution = new Vector2Int(VIEWPORT_WIDTH, VIEWPORT_HEIGHT);
            ps.screenMatchMode = PanelScreenMatchMode.Expand;
            ps.scale = 1f;
            ps.clearColor = false;   // the UI is drawn over the scene's camera
            return ps;
        }

        static PanelSettings NewPanelSettings()
        {
#if UNITY_EDITOR
            // Inside the Editor (tests, Editor runs) a new PanelSettings asks the Editor for a theme
            // (PanelSettings.Reset calls its internal GetOrCreateDefaultTheme hook), and the Editor answers by
            // writing Unity's default runtime theme into the project (Assets/UI Toolkit/UnityThemes): an
            // Editor-made asset, which this project never has (PLAN 2.3). The hook is off while the panel is
            // made; the panel gets UiTheme's style sheet. (A player has no such hook.)
            var hook = typeof(PanelSettings).GetField("GetOrCreateDefaultTheme",
                System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
            object saved = hook?.GetValue(null);
            hook?.SetValue(null, null);
            try
            {
                return ScriptableObject.CreateInstance<PanelSettings>();
            }
            finally
            {
                hook?.SetValue(null, saved);
            }
#else
            return ScriptableObject.CreateInstance<PanelSettings>();
#endif
        }

        /// <summary>
        /// The scene's UI: a "UI" child of the entry with a UIDocument in the app's panel; its root (the whole
        /// canvas) has UiTheme's defaults, and the panel keeps Godot's focus on a press (UiFocus). The entry builds
        /// its screen into doc.rootVisualElement. `fonts`: the registered IUiFonts when not given.
        /// </summary>
        public static UIDocument Create(Component entry, IUiFonts fonts = null, string name = "UI")
        {
            if (entry == null) throw new ArgumentNullException(nameof(entry));
            fonts ??= Services.Get<IUiFonts>();
            FrameMarks.Set(FrameMarks.Page);
            var go = new GameObject(name);
            go.SetActive(false);
            go.transform.SetParent(entry.transform, false);
            var doc = go.AddComponent<UIDocument>();
            doc.panelSettings = Settings;
            doc.position = Position.Absolute;
            go.SetActive(true);
            UiCompositor.Ensure(Settings);   // drawn into a texture with sRGB numbers, as Godot blends (on a device)
            UiTheme.ApplyRoot(doc.rootVisualElement, fonts);
            UiFocus.Watch(doc.rootVisualElement);   // a press keeps Godot's focus (a field keeps typing)
            return doc;
        }

        /// <summary>Screen pixels per canvas pixel for a screen of `screen` pixels (Godot's stretch scale; the
        /// inverse of the scale Unity's PanelSettings resolves).</summary>
        public static float Scale(Vector2 screen)
        {
            return Mathf.Min(screen.x / VIEWPORT_WIDTH, screen.y / VIEWPORT_HEIGHT);
        }

        /// <summary>The canvas (the panel, in canvas pixels) of a screen of `screen` pixels; zero for no screen.</summary>
        public static Vector2 CanvasSize(Vector2 screen)
        {
            float k = Scale(screen);
            return k > 0f ? screen / k : Vector2.zero;
        }
    }
}
