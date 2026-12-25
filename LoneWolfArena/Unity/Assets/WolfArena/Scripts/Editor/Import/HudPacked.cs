// lane growth: Assets/WolfArena/Scripts/Editor/Import/HudPacked.cs, assembly WolfArena.Editor: how the phone gets the guns' pictures of
// the HUD (Resources/Art/Hud/weapon_*.png: the gun's slot, the kill feed, the gun pick), packed, a byte a pixel. Godot keeps their four
// bytes (6 MB for thirteen, now 1.5); they are white shapes with a soft edge, and the eye sees no difference (UiArtTests measures it).
// The badge of an elimination, twice as big a picture as the other icons, goes the same way (0.75 MB, now 0.19).
// It runs after HudImport and changes nothing else of what that one says.
using System;
using UnityEditor;
using UnityEngine;

namespace WolfArena.EditorTools
{
    public sealed class HudPacked : AssetPostprocessor
    {
        const string GUNS = HudImport.IconsFolder + "weapon_", BADGE = HudImport.IconsFolder + "badge_elim.png";

        public override int GetPostprocessOrder() => 1;
        public override uint GetVersion() => 2;

        /// True for a picture of the HUD that the phone gets packed (its path under Assets).
        public static bool Is(string path) => path.StartsWith(GUNS, StringComparison.Ordinal) || path == BADGE;

        void OnPreprocessTexture()
        {
            if (!Is(assetPath) || !(assetImporter is TextureImporter ti))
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
            if (Is(assetPath) && context.selectedBuildTarget == BuildTarget.Android && picture.mipmapCount > 1)
                EditorUtility.CompressTexture(picture, TextureFormat.ASTC_4x4, TextureCompressionQuality.Normal);
        }
    }
}
