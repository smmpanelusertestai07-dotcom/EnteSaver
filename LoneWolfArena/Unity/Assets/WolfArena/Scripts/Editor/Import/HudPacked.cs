// lane growth: Assets/WolfArena/Scripts/Editor/Import/HudPacked.cs, assembly WolfArena.Editor: how the phone gets the guns' pictures of
// the HUD (Resources/Art/Hud/weapon_*.png: the gun's slot, the kill feed, the gun pick), packed, a byte a pixel. Godot keeps their four
// bytes (6 MB for thirteen, now 1.5); they are white shapes with a soft edge, and the eye sees no difference (UiArtTests measures it).
// It runs after HudImport and changes nothing else of what that one says.
using System;
using UnityEditor;
using UnityEngine;

namespace WolfArena.EditorTools
{
    public sealed class HudPacked : AssetPostprocessor
    {
        const string GUNS = HudImport.IconsFolder + "weapon_";

        public override int GetPostprocessOrder() => 1;
        public override uint GetVersion() => 1;

        void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith(GUNS, StringComparison.Ordinal) || !(assetImporter is TextureImporter ti))
                return;
            TextureImporterPlatformSettings android = ti.GetPlatformTextureSettings("Android");
            android.overridden = true;
            android.format = TextureImporterFormat.ASTC_4x4;
            android.textureCompression = TextureImporterCompression.CompressedHQ;
            android.maxTextureSize = 2048;
            ti.SetPlatformTextureSettings(android);
        }

        // (a picture with mipmaps whose sides are no powers of two is left plain by Unity's own import, without a word: see UiImport)
        void OnPostprocessTexture(Texture2D picture)
        {
            if (assetPath.StartsWith(GUNS, StringComparison.Ordinal) && context.selectedBuildTarget == BuildTarget.Android && picture.mipmapCount > 1)
                EditorUtility.CompressTexture(picture, TextureFormat.ASTC_4x4, TextureCompressionQuality.Normal);
        }
    }
}
