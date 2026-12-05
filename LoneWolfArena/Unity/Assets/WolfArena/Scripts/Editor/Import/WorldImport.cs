// World lane: how Unity imports the art the world lane copies from the Godot game (PLAN 2.3, 2.8; lanes/world.txt
// STEP 1b, and STEP 1c for the GLB models). Each copied file is imported as the Godot game imports it, by the
// settings of its Godot <file>.import at the pin (Goldens/World/shared_art.json records them; the EditMode test
// WolfArena.Game.Tests.World.SharedArtTests checks the result). The rules run on every import, so a file's settings
// are right on its FIRST import too: uwrun copies back only new .meta files and never overwrites one, so a .meta
// made before a rule existed would keep Unity's defaults. A change to a rule: bump GetVersion (Unity then imports
// the files again) and change the test with it.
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

        /// Godot samples the map's textures with 4x anisotropic filtering: map_kit.gd _std() sets
        /// TEXTURE_FILTER_LINEAR_WITH_MIPMAPS_ANISOTROPIC (its container shader: filter_linear_mipmap_anisotropic), and
        /// project.godot keeps rendering/textures/default_filters/anisotropic_filtering_level at its default 2 (4x).
        public const int GodotAnisotropy = 4;

        public override uint GetVersion() => 1;

        void OnPreprocessTexture()
        {
            if (assetPath.StartsWith(TexturesFolder, StringComparison.Ordinal) && assetImporter is TextureImporter ti)
                ApplyTexture(ti, Path.GetFileNameWithoutExtension(assetPath));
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
