// smallui lane: how Unity imports the launcher icons of Assets/WolfArena/Icons (ProjectSetupIcons), as Godot imports
// assets/icon/*.png (their .import: compress/mode=0, lossless; mipmaps/generate=false; process/fix_alpha_border=true;
// process/size_limit=0, their own size): uncompressed, without mipmaps, alpha as transparency, never scaled to a power
// of two (432 px would become 512), clamped. Unity scales them to the icon slots from these pixels. The rule runs on
// every import, so the files' FIRST import has it (uwrun copies back only new .meta files and never overwrites one). A
// change to the rule: bump GetVersion (Unity imports the files again) and change ProjectSetupIconsTests with it.
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace WolfArena.EditorTools
{
    public sealed class IconsImport : AssetPostprocessor
    {
        /// <summary>The icons' folder.</summary>
        public const string Folder = ProjectSetupIcons.Dir + "/";
        public const int MaxSize = 2048;

        public override uint GetVersion() => 1;

        void OnPreprocessTexture()
        {
            if (assetPath.StartsWith(Folder, StringComparison.Ordinal) && assetImporter is TextureImporter ti)
                Apply(ti);
        }

        /// <summary>The icons' import settings: the PNG's own pixels, as Godot's export reads them.</summary>
        public static void Apply(TextureImporter ti)
        {
            ti.textureShape = TextureImporterShape.Texture2D;
            ti.textureType = TextureImporterType.Default;
            ti.sRGBTexture = true;
            ti.mipmapEnabled = false;
            ti.textureCompression = TextureImporterCompression.Uncompressed;
            ti.alphaSource = TextureImporterAlphaSource.FromInput;
            ti.alphaIsTransparency = true;
            ti.npotScale = TextureImporterNPOTScale.None;
            ti.maxTextureSize = MaxSize;
            ti.isReadable = false;
            ti.streamingMipmaps = false;
            ti.wrapMode = TextureWrapMode.Clamp;
            ti.filterMode = FilterMode.Bilinear;
            ti.anisoLevel = 1;
        }

        /// <summary>How `ti` differs from Apply's settings (null: it does not).</summary>
        public static string Problem(TextureImporter ti)
        {
            var wrong = new List<string>();
            void Want(bool ok, string what)
            {
                if (!ok)
                    wrong.Add(what);
            }
            Want(ti.textureShape == TextureImporterShape.Texture2D, "a 2D texture");
            Want(ti.textureType == TextureImporterType.Default, "a plain texture");
            Want(ti.sRGBTexture, "colour (sRGB)");
            Want(!ti.mipmapEnabled, "no mipmaps");
            Want(ti.textureCompression == TextureImporterCompression.Uncompressed, "uncompressed");
            Want(ti.alphaSource == TextureImporterAlphaSource.FromInput, "the PNG's alpha");
            Want(ti.alphaIsTransparency, "alpha is transparency");
            Want(ti.npotScale == TextureImporterNPOTScale.None, "its own size (no power-of-two scaling)");
            Want(ti.maxTextureSize == MaxSize, "at most " + MaxSize + " px");
            Want(!ti.isReadable, "not readable");
            Want(ti.wrapMode == TextureWrapMode.Clamp, "clamped");
            Want(ti.filterMode == FilterMode.Bilinear, "filtered linearly");
            Want(!ti.GetPlatformTextureSettings("Android").overridden, "no Android override");
            return wrong.Count == 0 ? null : "not imported as IconsImport says (" + string.Join(", ", wrong) + ")";
        }
    }
}
