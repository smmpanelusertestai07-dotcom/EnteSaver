// Hud lane: how Unity imports the HUD icons the hud lane copies from the Godot game (PLAN 2.3, 2.8; lanes/hud.txt
// STEP 1e): assets/ui/icons/<name>.png at the pin, copied with the same name into Resources/Art/Hud and loaded by
// name (HudDraw.Tex: Resources.Load<Texture2D>("Art/Hud/<name>")). Every icon's Godot <file>.import says the same:
// compress/mode=0 (lossless), mipmaps/generate=true, process/fix_alpha_border=true, premult_alpha=false,
// size_limit=0; and the HUD draws them with TEXTURE_FILTER_LINEAR_WITH_MIPMAPS (hud.gd, hud_minimap.gd and
// hud_panels.gd set it on their canvas items), with Godot's canvas default of no repeat. The rule runs on every
// import, so an icon's settings are right on its FIRST import too (uwrun copies back only new .meta files and
// never overwrites one). A change to the rule: bump GetVersion (Unity then imports the icons again) and change
// the test with it (WolfArena.UI.Tests.HudDrawTests.TheIconsAreGodotsFilesImportedAsGodotImportsThem).
using System;
using UnityEditor;
using UnityEngine;

namespace WolfArena.EditorTools
{
    public sealed class HudImport : AssetPostprocessor
    {
        /// The HUD icons, loaded by name: Resources.Load<Texture2D>("Art/Hud/<name>").
        public const string IconsFolder = "Assets/WolfArena/Resources/Art/Hud/";

        public override uint GetVersion() => 1;

        void OnPreprocessTexture()
        {
            if (assetPath.StartsWith(IconsFolder, StringComparison.Ordinal) && assetImporter is TextureImporter ti)
                ApplyIcon(ti);
        }

        /// A copied icon's import settings, from its Godot .import and the HUD's texture filter.
        public static void ApplyIcon(TextureImporter ti)
        {
            ti.textureShape = TextureImporterShape.Texture2D;
            ti.textureType = TextureImporterType.Default;
            // white glyphs tinted on draw (HudDraw.icon's modulate): colour, sRGB as Godot's 2D textures
            ti.sRGBTexture = true;
            // compress/mode=0: lossless, so not VRAM-compressed: the GPU gets the PNG's own RGBA8 texels
            ti.textureCompression = TextureImporterCompression.Uncompressed;
            // mipmaps/generate=true, sampled between mipmaps (TEXTURE_FILTER_LINEAR_WITH_MIPMAPS): a 192 px glyph is
            // drawn at 30 to 60 px
            ti.mipmapEnabled = true;
            ti.mipmapFilter = TextureImporterMipFilter.BoxFilter;
            ti.streamingMipmaps = false;
            // Godot never drops a 2D texture's top mipmaps: the LOW quality level's texture limit leaves them whole
            ti.ignoreMipmapLimit = true;
            ti.filterMode = FilterMode.Trilinear;
            ti.anisoLevel = 1;
            // a canvas item does not repeat its textures (texture_repeat disabled)
            ti.wrapMode = TextureWrapMode.Clamp;
            ti.alphaSource = TextureImporterAlphaSource.FromInput;
            // process/fix_alpha_border=true: the colour of visible texels bleeds into the transparent ones;
            // premult_alpha=false: Unity keeps straight alpha too
            ti.alphaIsTransparency = true;
            // size_limit=0: every icon keeps its size (192 to 384 px)
            ti.npotScale = TextureImporterNPOTScale.None;
            ti.maxTextureSize = 2048;
            ti.isReadable = false;
        }
    }
}
