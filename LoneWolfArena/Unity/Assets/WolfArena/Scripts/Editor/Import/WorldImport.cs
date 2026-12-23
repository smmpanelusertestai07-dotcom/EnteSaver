// World lane: how Unity imports the art the world lane copies from the Godot game (PLAN 2.3, 2.8; lanes/world.txt
// STEP 1b, and STEP 1c for the GLB models). Each copied file is imported as the Godot game imports it, by the
// settings of its Godot <file>.import at the pin (Goldens/World/shared_art.json records them; the EditMode test
// WolfArena.Game.Tests.World.SharedArtTests checks the result). The rules run on every import, so a file's settings
// are right on its FIRST import too: uwrun copies back only new .meta files and never overwrites one, so a .meta
// made before a rule existed would keep Unity's defaults. A change to a rule: bump GetVersion (Unity then imports
// the files again) and change the test with it.
// GLB models (Resources/Art/props, Resources/Art/character: STEP 1c) have no rule here, on purpose. glTFast, their
// importer, has no scale or axis setting: glTF metres are Unity metres (Godot's root_scale is 1) and it always
// mirrors glTF's X, which GodotSpace.GlbTurn undoes where a model is placed; its materials are URP ones whenever a
// URP asset is set at import (ProjectSetup sets one for every quality level). The settings it has (node names,
// animations, lightmap UVs, scene object) live in each GLB's .meta, which glTFast made with its defaults, and those
// are what Godot's import does. A rule could only set them from OnPreprocessAsset, which Unity runs for every asset
// of the project and its packages: adding one would import all of them again in every uwrun slot. The EditMode test
// WolfArena.Game.Tests.World.GlbImportTests checks the settings and the imported models against Godot's import
// (Goldens/World/glb_dump.json): a GLB whose .meta came out otherwise fails it.
using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace WolfArena.EditorTools
{
    public sealed class WorldImport : AssetPostprocessor
    {
        /// The shared textures (assets/textures at the pin, but for the deferred aura textures and the unused
        /// hex_pattern.png), loaded by name: Resources.Load<Texture2D>("Art/Textures/<name>").
        public const string TexturesFolder = "Assets/WolfArena/Resources/Art/Textures/";

        /// Godot's compress/normal_map=1: normal maps (map_kit.gd _set_tex's normal textures), linear data. Their
        /// green channel points up (process/normal_map_invert_y=false) as Unity's does: no flip.
        static readonly string[] NormalMaps = { "corrugated_n", "diamond_plate_n", "floor_concrete_n" };

        /// Godot's compress/mode=0 (lossless) and mipmaps/generate=false: the effect sprites (effects.gd, lobby.gd),
        /// kept uncompressed and without mipmaps. Every other texture is Godot's VRAM-compressed import
        /// (compress/mode=2, high_quality=false) with mipmaps.
        static readonly string[] Sprites = { "glow", "muzzle_flash" };

        /// Not as Godot, which keeps its pixels: a sprite so big that it is packed on the phone, 0.25 MB for 1, and it looks the same
        /// (45 to 48 dB: Tools/ported_from/gap_small_looks.txt). The other one, a soft round light of 256 x 256, would get steps.
        const string BigSprite = "muzzle_flash";

        /// Godot samples the map's textures with 4x anisotropic filtering: map_kit.gd _std() sets
        /// TEXTURE_FILTER_LINEAR_WITH_MIPMAPS_ANISOTROPIC (its container shader: filter_linear_mipmap_anisotropic), and
        /// project.godot keeps rendering/textures/default_filters/anisotropic_filtering_level at its default 2 (4x).
        public const int GodotAnisotropy = 4;

        public override uint GetVersion() => 2;

        void OnPreprocessTexture()
        {
            if (assetPath.StartsWith(TexturesFolder, StringComparison.Ordinal) && assetImporter is TextureImporter ti)
                ApplyTexture(ti, Path.GetFileNameWithoutExtension(assetPath));
        }

        /// Unity's import packs a picture with mipmaps only when both its sides are powers of two, and leaves another one as it is
        /// without a word, whatever its settings ask for: wall_grime (512 x 768) was 1.5 MB of plain pixels on the phone. It is packed
        /// here, once its mipmaps are made (CharacterImport does the same with the head's picture), as ASTC 6x6: ETC2, the
        /// others' format there, takes no such size with mipmaps. 0.23 MB and 47 dB, closer to its file than ETC2 brings the others.
        void OnPostprocessTexture(Texture2D picture)
        {
            if (assetPath.StartsWith(TexturesFolder, StringComparison.Ordinal) && context.selectedBuildTarget == BuildTarget.Android
                && picture.mipmapCount > 1 && !(Mathf.IsPowerOfTwo(picture.width) && Mathf.IsPowerOfTwo(picture.height)))
                EditorUtility.CompressTexture(picture, TextureFormat.ASTC_6x6, TextureCompressionQuality.Normal);
        }

        /// A copied texture's import settings, from its Godot .import (the name is the file's without .png).
        public static void ApplyTexture(TextureImporter ti, string name)
        {
            bool normal = Array.IndexOf(NormalMaps, name) >= 0;
            bool sprite = Array.IndexOf(Sprites, name) >= 0;
            ti.textureShape = TextureImporterShape.Texture2D;
            ti.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            ti.convertToNormalmap = false;
            ti.flipGreenChannel = false;
            // colour textures are sRGB (Godot samples them as source_color); normal maps are linear data
            ti.sRGBTexture = !normal;
            ti.mipmapEnabled = !sprite;
            ti.mipmapFilter = TextureImporterMipFilter.BoxFilter;
            ti.textureCompression = sprite ? TextureImporterCompression.Uncompressed : TextureImporterCompression.Compressed;
            TextureImporterPlatformSettings android = ti.GetPlatformTextureSettings("Android");
            bool packed = name == BigSprite;
            if (packed || android.overridden)
            {
                android.overridden = packed;
                android.format = packed ? TextureImporterFormat.ASTC_4x4 : TextureImporterFormat.Automatic;
                android.textureCompression = packed ? TextureImporterCompression.CompressedHQ : ti.textureCompression;
                android.maxTextureSize = 2048;
                ti.SetPlatformTextureSettings(android);
            }
            ti.alphaSource = TextureImporterAlphaSource.FromInput;
            // process/fix_alpha_border=true: the colour of visible texels bleeds into the transparent ones
            ti.alphaIsTransparency = true;
            // Godot keeps every size (wall_grime 512 x 768, hazard_stripes 1024 x 256, signs 1024 x 512); nothing is
            // made smaller (process/size_limit=0; the largest is 1024)
            ti.npotScale = TextureImporterNPOTScale.None;
            ti.maxTextureSize = 2048;
            ti.isReadable = false;
            ti.streamingMipmaps = false;
            // Godot's materials repeat their textures (texture_repeat, repeat_enable) and filter them linearly,
            // between mipmaps too (TEXTURE_FILTER_LINEAR_WITH_MIPMAPS*)
            ti.wrapMode = TextureWrapMode.Repeat;
            ti.filterMode = sprite ? FilterMode.Bilinear : FilterMode.Trilinear;
            ti.anisoLevel = sprite ? 1 : GodotAnisotropy;
        }
    }
}
