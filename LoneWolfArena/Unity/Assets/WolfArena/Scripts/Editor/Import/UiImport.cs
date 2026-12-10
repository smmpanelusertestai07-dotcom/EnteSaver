// ui lane: how Unity imports the images the ui lane copies from the Godot game's assets/ui into
// Resources/Art/UI (PLAN 2.3, 2.8; lanes/ui.txt STEP 1d), the same files under the same names (UiKit.Texture
// and UiKit.IconTexture load them by name). Each one is imported as the Godot game imports it, by the [params] of
// its Godot <file>.import at the pin (Goldens/UI/ui_art.json records them; the EditMode test
// WolfArena.UI.Tests.UiArtTests checks every copied file and its settings against them):
//   compress/mode=0 (lossless: the icons, the logo, the HUD and settings pictures) -> uncompressed, the PNG's own
//     pixels; compress/mode=1 (lossy WebP: the photos and portraits, the key art; Godot keeps every pixel in GPU
//     memory, the WebP is only how the file is stored) -> Unity's high-quality GPU compression, on Android ASTC 4x4
//     (8 bits a pixel) whatever the project's default there (ETC2's 4 bits a pixel band the key art's soft
//     vignette): a third of the memory of the pixels and as sharp to the eye;
//   mipmaps/generate -> mipmaps (the icons and the logo are drawn smaller than their pixels: Godot draws them
//     TEXTURE_FILTER_LINEAR_WITH_MIPMAPS, ui.gd icon() and loading.gd make_logo), filtered between mip levels;
//     none for what is drawn at about its size (the key art, the settings pictures);
//   process/fix_alpha_border=true (every UI image) -> alpha is transparency (visible colour bleeds into the clear
//     texels, so edges stay clean when filtered).
// Always: clamped (a Control never repeats its texture), sRGB colour, the file's own size (process/size_limit=0),
// no anisotropy, not readable, and never made smaller by the LOW graphics level's half-size textures
// (ProjectSetup's globalTextureMipmapLimit: Godot's LOW does not touch the UI).
// The rule runs on every import, so a file's settings are right on its FIRST import too: uwrun copies back only new
// .meta files and never overwrites one. A change to a rule: bump GetVersion (Unity imports the files again) and
// change UiArtTests with it.
using System;
using UnityEditor;
using UnityEngine;

namespace WolfArena.EditorTools
{
    public sealed class UiImport : AssetPostprocessor
    {
        /// The ui lane's copies of assets/ui (Resources.Load name "Art/UI/<path without extension>").
        public const string Folder = "Assets/WolfArena/Resources/Art/UI/";

        /// Godot's compress/mode=1 (lossy) at the pin: these files, and every file in these folders.
        static readonly string[] Lossy = { "keyart.jpg", "keyart_clean.jpg", "mode_lonewolf.jpg", "avatars/", "banners/" };

        /// Godot's mipmaps/generate=false at the pin: these files, and every file in these folders.
        static readonly string[] NoMipmaps = { "boot_splash.png", "keyart.jpg", "keyart_clean.jpg", "settings/" };

        public override uint GetVersion() => 1;

        void OnPreprocessTexture()
        {
            if (assetPath.StartsWith(Folder, StringComparison.Ordinal) && assetImporter is TextureImporter ti)
                Apply(ti, assetPath.Substring(Folder.Length));
        }

        /// True when Godot imports the file (its path under assets/ui, "icons/v_tick.png") lossy.
        public static bool IsLossy(string path) => Listed(Lossy, path);

        /// True when Godot makes mipmaps for the file (its path under assets/ui).
        public static bool HasMipmaps(string path) => !Listed(NoMipmaps, path);

        static bool Listed(string[] list, string path)
        {
            foreach (var e in list)
            {
                if (e.EndsWith("/", StringComparison.Ordinal) ? path.StartsWith(e, StringComparison.Ordinal) : path == e)
                    return true;
            }
            return false;
        }

        /// A copied image's import settings (`path`: under Art/UI, as under the Godot game's assets/ui).
        public static void Apply(TextureImporter ti, string path)
        {
            bool mips = HasMipmaps(path);
            ti.textureShape = TextureImporterShape.Texture2D;
            ti.textureType = TextureImporterType.Default;
            ti.sRGBTexture = true;
            ti.alphaSource = TextureImporterAlphaSource.FromInput;
            ti.alphaIsTransparency = true;
            ti.mipmapEnabled = mips;
            ti.mipmapFilter = TextureImporterMipFilter.BoxFilter;
            ti.ignoreMipmapLimit = true;
            bool lossy = IsLossy(path);
            ti.textureCompression = lossy ? TextureImporterCompression.CompressedHQ : TextureImporterCompression.Uncompressed;
            var android = ti.GetPlatformTextureSettings("Android");
            if (lossy || android.overridden)
            {
                android.overridden = lossy;
                android.format = lossy ? TextureImporterFormat.ASTC_4x4 : TextureImporterFormat.Automatic;
                android.textureCompression = ti.textureCompression;
                android.maxTextureSize = 2048;
                ti.SetPlatformTextureSettings(android);
            }
            ti.npotScale = TextureImporterNPOTScale.None;
            ti.maxTextureSize = 2048;
            ti.isReadable = false;
            ti.streamingMipmaps = false;
            ti.wrapMode = TextureWrapMode.Clamp;
            ti.filterMode = mips ? FilterMode.Trilinear : FilterMode.Bilinear;
            ti.anisoLevel = 1;
        }
    }
}
