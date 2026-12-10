// HudFonts (hud lane): the faces HudDraw draws text in, scripts/hud_draw.gd face(kind) (pin 19eeff1): ui.gd's UI.font
// kinds (the ui lane's IUiFonts, which this wraps) plus "light", the number face's light cut (LIGHT_FONT,
// assets/fonts/number_light.ttf, copied by core into Resources/Fonts) for the HUD's read-outs (the rounds in the
// weapon panel and its slots, the clock, the score), as the reference sets its numbers in a light condensed face.
// Canvas2D measures and draws its text with these, so every canvas draws HudDraw's faces. The light face is made
// once and kept for the app's life, as hud_draw.gd keeps it (static var _light) and as UiFonts keeps its fonts.
using System;
using UnityEngine;
using UnityEngine.TextCore.Text;
using TFontAsset = UnityEngine.TextCore.Text.FontAsset;

namespace WolfArena.UI
{
    public sealed class HudFonts : IUiFonts
    {
        /// hud_draw.gd face()'s own kind.
        public const string LIGHT = "light";
        /// LIGHT_FONT's file under Resources/Fonts (UiFonts.FONT_DIR).
        public const string LIGHT_FILE = "number_light";

        static Font lightFont;
        static TFontAsset lightAsset;
        static bool lightLoaded;

        /// The fonts of ui.gd's kinds.
        public IUiFonts Inner { get; }

        public HudFonts(IUiFonts inner)
        {
            Inner = inner ?? throw new ArgumentNullException(nameof(inner));
        }

        /// `fonts` with HudDraw's faces: itself when it has them already, null for no fonts.
        public static IUiFonts Of(IUiFonts fonts) => fonts == null || fonts is HudFonts ? fonts : new HudFonts(fonts);

        public static bool IsLight(string kind) => string.Equals(kind, LIGHT, StringComparison.Ordinal);

        /// The kind's font file: "light" is number_light.ttf; every other kind is UI.font(kind)'s.
        public Font Font(string kind = "bold") => IsLight(kind) && LoadLight() ? lightFont : Inner.Font(IsLight(kind) ? "number" : kind);

        public TFontAsset FontAsset(string kind = "bold") => IsLight(kind) && LoadLight() ? lightAsset : Inner.FontAsset(IsLight(kind) ? "number" : kind);

        /// "light" is a font file of its own, drawn as it is.
        public FontStyle Style(string kind = "bold") => IsLight(kind) ? FontStyle.Normal : Inner.Style(kind);

        /// hud_draw.gd face("light"): the light file, made into a dynamic SDF font asset as UiFonts makes its files'.
        /// Without the file Godot draws the number face thinner (a FontVariation of embolden LIGHT_EMBOLDEN, -0.6),
        /// which TextCore cannot: the number face stands in as it is (logged once).
        static bool LoadLight()
        {
            if (lightLoaded)
                return lightAsset != null;
            lightLoaded = true;
            var font = Resources.Load<Font>(UiFonts.FONT_DIR + LIGHT_FILE);
            if (font != null)
            {
                var asset = TFontAsset.CreateFontAsset(font, UiFonts.SAMPLING_POINT_SIZE, UiFonts.ATLAS_PADDING, UiFonts.RENDER_MODE,
                    UiFonts.ATLAS_SIZE, UiFonts.ATLAS_SIZE, AtlasPopulationMode.Dynamic, true);
                if (asset != null)
                {
                    asset.name = LIGHT_FILE;
                    // made at run time and kept for the app's life (a scene change unloads unused assets)
                    asset.hideFlags = HideFlags.DontUnloadUnusedAsset;
                    if (asset.material != null)
                        asset.material.hideFlags = HideFlags.DontUnloadUnusedAsset;
                    var atlases = asset.atlasTextures;
                    if (atlases != null)
                        foreach (var t in atlases)
                            if (t != null)
                                t.hideFlags = HideFlags.DontUnloadUnusedAsset;
                    lightFont = font;
                    lightAsset = asset;
                    return true;
                }
            }
            Debug.LogWarning("[LoneWolf] font file " + UiFonts.FONT_DIR + LIGHT_FILE + " did not load: the number font stands in for \"light\"");
            return false;
        }
    }
}
