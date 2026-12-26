// Core lane: how Unity imports the boot splash, Resources/Boot/boot_splash.png (the drawing of the Godot game's
// assets/ui/boot_splash.png, project.godot application/boot_splash/image, on our own ground). Godot draws its boot
// splash from that PNG unchanged (its .import: compress/mode=0, lossless, mipmaps/generate=false), filtered
// linearly (boot_splash/use_filter, true by default), at its own size: here it is imported the same way,
// uncompressed, without mipmaps, clamped. The rule runs on every import, so the file's FIRST import has it
// (uwrun copies back only new .meta files and never overwrites one). A change to the rule: bump GetVersion
// (Unity imports the file again) and change BootstrapSceneTests with it.
using System;
using UnityEditor;
using UnityEngine;

namespace WolfArena.EditorTools
{
    public sealed class BootSplashImport : AssetPostprocessor
    {
        /// <summary>The boot splash's folder (Bootstrap loads Resources "Boot/boot_splash").</summary>
        public const string Folder = "Assets/WolfArena/Resources/Boot/";

        public override uint GetVersion() => 1;

        void OnPreprocessTexture()
        {
            if (assetPath.StartsWith(Folder, StringComparison.Ordinal) && assetImporter is TextureImporter ti)
                Apply(ti);
        }

        /// <summary>The boot splash's import settings: the PNG's own pixels, as Godot draws them.</summary>
        public static void Apply(TextureImporter ti)
        {
            ti.textureShape = TextureImporterShape.Texture2D;
            ti.textureType = TextureImporterType.Default;
            ti.sRGBTexture = true;
            ti.mipmapEnabled = false;
            ti.textureCompression = TextureImporterCompression.Uncompressed;
            ti.alphaSource = TextureImporterAlphaSource.FromInput;
            ti.npotScale = TextureImporterNPOTScale.None;
            ti.maxTextureSize = 2048;
            ti.isReadable = false;
            ti.streamingMipmaps = false;
            ti.wrapMode = TextureWrapMode.Clamp;
            ti.filterMode = FilterMode.Bilinear;
            ti.anisoLevel = 1;
        }
    }
}
