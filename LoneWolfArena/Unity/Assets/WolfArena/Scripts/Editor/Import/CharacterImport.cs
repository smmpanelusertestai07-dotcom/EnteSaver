// Chars lane: how Unity imports the maps of the bundle bodies (Resources/Art/character/meshy, copied unchanged from the
// Godot game's assets/character/meshy) and the pictures of character.glb (character_*.jpg and .png beside it, copied
// unchanged from assets/character), as the Godot game imports them (their .import files): VRAM-compressed with
// mipmaps at their own size (compress/mode=2, mipmaps/generate=true, process/size_limit=0), the normal map as a normal map
// (compress/normal_map=1). Godot's materials sample a map's texels as they are and convert the albedo and the emission
// to linear themselves (Character.shader does it the same way from an sRGB texture), while the normal and the ORM map
// (roughness in G, metallic in B) are data: those two are imported linear. Godot's GLB import filters them linearly
// between mipmaps and repeats them. The rule runs on every import, so a map's settings are right on its first import
// too (uwrun copies back only new .meta files: a .meta made before the rule would keep Unity's defaults); a change to
// it bumps GetVersion. One thing is not Godot's: it keeps the pictures of character.glb uncompressed (compress/mode=0),
// 58 MB for all 21; here they are ASTC 6x6 on the phone, 6.5 MB, and look the same (38 to 63 dB: for all but the
// eyelashes closer to the original than ETC2, which could not hold the head's picture at all: it is 453 wide, no multiple
// of four). That one is compressed here, once its mipmaps are made: Unity's import compresses a picture with mipmaps only
// when both its sides are powers of two, and leaves another one as it is without a word, whatever its settings ask for (a
// phone shows it all the same). The GLBs themselves have no rule (WorldImport.cs says why: glTFast's defaults are Godot's).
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
        /// The pictures of character.glb's materials (CharacterModel.PicturePrefix).
        public const string Pictures = "Assets/WolfArena/Resources/Art/character/character_";

        public override uint GetVersion() => 2;

        void OnPreprocessTexture()
        {
            if (!(assetImporter is TextureImporter ti))
                return;
            if (assetPath.StartsWith(BodiesFolder, StringComparison.Ordinal) || assetPath.StartsWith(Pictures, StringComparison.Ordinal))
                ApplyTexture(ti, Path.GetFileNameWithoutExtension(assetPath));
        }

        /// The head's picture on the phone (the class's summary); for the others the import does it itself.
        void OnPostprocessTexture(Texture2D picture)
        {
            if (assetPath.StartsWith(Pictures, StringComparison.Ordinal) && context.selectedBuildTarget == BuildTarget.Android
                && !(Mathf.IsPowerOfTwo(picture.width) && Mathf.IsPowerOfTwo(picture.height)))
                EditorUtility.CompressTexture(picture, TextureFormat.ASTC_6x6, TextureCompressionQuality.Normal);
        }

        /// A body map's or a picture's import settings (the name is the file's without its extension: hero_75_normal ...).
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
            // process/fix_alpha_border=true: the brows' and lashes' colour goes on under what is cut away
            bool picture = name.StartsWith("character_", StringComparison.Ordinal);
            ti.alphaIsTransparency = picture;
            if (picture)
            {
                TextureImporterPlatformSettings android = ti.GetPlatformTextureSettings("Android");
                android.overridden = true;
                android.format = TextureImporterFormat.ASTC_6x6;
                android.textureCompression = TextureImporterCompression.Compressed;
                android.maxTextureSize = 2048;
                ti.SetPlatformTextureSettings(android);
            }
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
