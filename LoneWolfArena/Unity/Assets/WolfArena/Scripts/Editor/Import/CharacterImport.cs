// Chars lane: how Unity imports the maps of the bundle bodies (Resources/Art/character/meshy, copied unchanged from the
// Godot game's assets/character/meshy), as the Godot game imports them (their .import files): VRAM-compressed with
// mipmaps at their own size (compress/mode=2, mipmaps/generate=true, process/size_limit=0), the normal map as a normal map
// (compress/normal_map=1). Godot's materials sample a map's texels as they are and convert the albedo and the emission
// to linear themselves (Character.shader does it the same way from an sRGB texture), while the normal and the ORM map
// (roughness in G, metallic in B) are data: those two are imported linear. Godot's GLB import filters them linearly
// between mipmaps and repeats them. The rule runs on every import, so a map's settings are right on its first import
// too (uwrun copies back only new .meta files: a .meta made before the rule would keep Unity's defaults); a change to
// it bumps GetVersion. The GLBs themselves have no rule (WorldImport.cs says why: glTFast's defaults are Godot's).
using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace WolfArena.EditorTools
{
    public sealed class CharacterImport : AssetPostprocessor
    {
        /// The bodies, their maps and their manifest (CharacterModel.BodyDir).
        public const string BodiesFolder = "Assets/WolfArena/Resources/Art/character/meshy/";

        public override uint GetVersion() => 1;

        void OnPreprocessTexture()
        {
            if (assetPath.StartsWith(BodiesFolder, StringComparison.Ordinal) && assetImporter is TextureImporter ti)
                ApplyTexture(ti, Path.GetFileNameWithoutExtension(assetPath));
        }

        /// A body map's import settings (the name is the file's without its extension: hero_75_normal ...).
        public static void ApplyTexture(TextureImporter ti, string name)
        {
            bool normal = name.EndsWith("_normal", StringComparison.Ordinal);
            bool data = normal || name.EndsWith("_orm", StringComparison.Ordinal);
            ti.textureShape = TextureImporterShape.Texture2D;
            ti.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            ti.convertToNormalmap = false;
            ti.flipGreenChannel = false;                    // process/normal_map_invert_y=false
            ti.sRGBTexture = !data;
            ti.mipmapEnabled = true;
            ti.mipmapFilter = TextureImporterMipFilter.BoxFilter;
            ti.textureCompression = TextureImporterCompression.Compressed;
            ti.alphaSource = TextureImporterAlphaSource.FromInput;
            ti.alphaIsTransparency = false;
            ti.npotScale = TextureImporterNPOTScale.None;
            ti.maxTextureSize = 2048;                       // (the albedo maps are 2048, the others 1024)
            ti.isReadable = false;
            ti.streamingMipmaps = false;
            ti.wrapMode = TextureWrapMode.Repeat;
            ti.filterMode = FilterMode.Trilinear;
            ti.anisoLevel = 1;
        }
    }
}
