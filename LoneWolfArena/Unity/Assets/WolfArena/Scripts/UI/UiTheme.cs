using UnityEngine;
using UnityEngine.UIElements;

namespace WolfArena.UI
{
    /// <summary>
    /// The theme, in code (PLAN 2.4: no Editor-made theme asset). The Godot game has no theme of its own
    /// (project.godot sets none and no script makes one): ui.gd styles every control it builds, over Godot's
    /// default theme. So the panel's theme style sheet is EMPTY (Unity's default runtime theme is an
    /// Editor-made asset, and it would put its own paddings, borders and colours on every Label and Button),
    /// and the root of each scene's UI gets the defaults of Godot's theme that text inherits: the bold font
    /// (ui.gd font()'s default kind; Godot's own fallback font does not ship), 16 px (default_font_size),
    /// white (Label font_color), left / top aligned and not wrapped (a Label's defaults).
    /// </summary>
    public static class UiTheme
    {
        /// <summary>Godot's default theme: default_font_size.</summary>
        public const int DEFAULT_FONT_SIZE = 16;

        /// <summary>Godot's default theme: Label font_color.</summary>
        public static readonly Color DEFAULT_FONT_COLOR = new Color(1f, 1f, 1f, 1f);

        /// <summary>ui.gd font()'s default kind.</summary>
        public const string DEFAULT_FONT_KIND = "bold";

        static ThemeStyleSheet styleSheet;

        /// <summary>The panel's theme: an empty style sheet made here, kept for the app's life.</summary>
        public static ThemeStyleSheet StyleSheet
        {
            get
            {
                if (styleSheet == null)
                {
                    styleSheet = ScriptableObject.CreateInstance<ThemeStyleSheet>();
                    styleSheet.name = "WolfArena theme (code)";
                    styleSheet.hideFlags = HideFlags.DontUnloadUnusedAsset;
                }
                return styleSheet;
            }
        }

        /// <summary>A scene's UI root: the whole canvas (a full-rect Control in Godot), with the inherited text
        /// defaults above.</summary>
        public static void ApplyRoot(VisualElement root, IUiFonts fonts)
        {
            var s = root.style;
            s.position = Position.Absolute;
            s.left = 0f;
            s.top = 0f;
            s.right = 0f;
            s.bottom = 0f;
            s.unityFontDefinition = FontDefinition.FromSDFFont(fonts.FontAsset(DEFAULT_FONT_KIND));
            s.unityFontStyleAndWeight = fonts.Style(DEFAULT_FONT_KIND);
            s.fontSize = DEFAULT_FONT_SIZE;
            s.color = DEFAULT_FONT_COLOR;
            s.unityTextAlign = TextAnchor.UpperLeft;
            s.whiteSpace = WhiteSpace.NoWrap;
        }
    }
}
