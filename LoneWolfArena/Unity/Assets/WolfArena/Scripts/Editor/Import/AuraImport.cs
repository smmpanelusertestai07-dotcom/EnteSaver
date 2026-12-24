// Wardrobe lane (STEP 2): how Unity imports NIGHT ALPHA's aura art (lobby_aura.gd), the three files of the Godot
// game's assets/textures copied into Resources/Art/Aura as they are (LobbyAura loads them by name), by the [params] of
// their Godot .import on main: compress/mode=0 (lossless) -> uncompressed, the PNG's own bytes; mipmaps/generate=true
// -> mipmaps (a box filter, as Godot's), read between levels (the shader's filter_linear_mipmap); the shader reads
// them with no source_color hint, so their bytes are data, not colours: linear (sRGB off). aura_wolf.png is a grey
// picture, which Godot keeps as one byte a pixel (L8): here one channel too (R8; the shader reads its red only).
// art (the flames, the wolf) is read with repeat_disable (clamped), the noise with repeat_enable (repeated); no
// anisotropy (filter_linear_mipmap). Godot's LOW stills the fire and keeps its art whole, so the LOW quality level's
// half-size textures (ProjectSetup's globalTextureMipmapLimit) leave these alone.
// look_sheet.png is this game's own (LookFx.cs, no Godot source): small soft pictures with an alpha, compressed.
// The rule runs on every import, so the files' settings are right on their FIRST import too: uwrun copies back only
// new .meta files and never overwrites one. A change to the rule: bump GetVersion (Unity imports the files again) and
// change the aura's EditMode test (Tests/Game/World/LobbyAuraTests.cs) with it.
using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace WolfArena.EditorTools
{
    public sealed class AuraImport : AssetPostprocessor
    {
        /// The aura's art (Resources.Load name "Art/Aura/<name>").
        public const string Folder = "Assets/WolfArena/Resources/Art/Aura/";

        /// The scrolling noise (lobby_aura.gd NOISE): repeated; the art is clamped.
        public const string Noise = "aura_noise";

        /// The grey picture (one channel).
        public const string Grey = "aura_wolf";

        /// The sheet of the small pictures round our own outfits (LookFx.cs; Tools/art/look_sheet.py).
        public const string Sheet = "look_sheet";

        public override uint GetVersion() => 2;

        void OnPreprocessTexture()
        {
            if (assetPath.StartsWith(Folder, StringComparison.Ordinal) && assetImporter is TextureImporter ti)
                Apply(ti, Path.GetFileNameWithoutExtension(assetPath));
        }

        /// An aura file's import settings (`name`: the file's without .png).
        public static void Apply(TextureImporter ti, string name)
        {
            bool grey = string.Equals(name, Grey, StringComparison.Ordinal);
            ti.textureShape = TextureImporterShape.Texture2D;
            ti.textureType = grey ? TextureImporterType.SingleChannel : TextureImporterType.Default;
            if (grey)
            {
                var settings = new TextureImporterSettings();
                ti.ReadTextureSettings(settings);
                settings.singleChannelComponent = TextureImporterSingleChannelComponent.Red;
                ti.SetTextureSettings(settings);
            }
            ti.sRGBTexture = false;
            ti.alphaSource = TextureImporterAlphaSource.None;
            ti.alphaIsTransparency = false;
            ti.mipmapEnabled = true;
            ti.mipmapFilter = TextureImporterMipFilter.BoxFilter;
            ti.ignoreMipmapLimit = true;
            ti.textureCompression = TextureImporterCompression.Uncompressed;
            var android = ti.GetPlatformTextureSettings("Android");
            if (android.overridden)
            {
                android.overridden = false;
                ti.SetPlatformTextureSettings(android);
            }
            ti.npotScale = TextureImporterNPOTScale.None;
            ti.maxTextureSize = 2048;
            ti.isReadable = false;
            ti.streamingMipmaps = false;
            ti.wrapMode = string.Equals(name, Noise, StringComparison.Ordinal) ? TextureWrapMode.Repeat
                : TextureWrapMode.Clamp;
            ti.filterMode = FilterMode.Trilinear;
            ti.anisoLevel = 1;
            if (string.Equals(name, Sheet, StringComparison.Ordinal))
                ApplySheet(ti);
        }

        // sixteen soft pictures with an alpha, 512 x 512: compressed (0.34 MB on a phone in place of 1.33)
        static void ApplySheet(TextureImporter ti)
        {
            ti.alphaSource = TextureImporterAlphaSource.FromInput;
            ti.textureCompression = TextureImporterCompression.CompressedHQ;
            ti.maxTextureSize = 512;
            TextureImporterPlatformSettings android = ti.GetPlatformTextureSettings("Android");
            android.overridden = true;
            android.maxTextureSize = 512;
            android.format = TextureImporterFormat.ASTC_4x4;
            ti.SetPlatformTextureSettings(android);
        }
    }
}
