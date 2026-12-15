// smallui lane: the launcher icons of export_presets.cfg (its Android presets' launcher_icons/*) as the Unity game's
// Player Settings icons. ProjectSetup.Apply sets them (`uwrun setup`) and ProjectSetup.Check, run before every build,
// refuses a build without them, so no APK ships Unity's default icon:
//   launcher_icons/main_192x192                 icon_192.png       the Legacy icon, and the Round one: Android 7.1
//                                                                  (API 25, MinSdk) shows only these (Godot's APK has
//                                                                  the one icon there, mipmap/icon.png)
//   launcher_icons/adaptive_background_432x432  icon_bg_432.png    the Adaptive icon's Background layer (Android 8+)
//   launcher_icons/adaptive_foreground_432x432  icon_fg_432.png    its Foreground layer
//   launcher_icons/adaptive_monochrome_432x432  icon_mono_432.png  its Monochrome layer (Android 13's themed icons):
//                                                                  Unity 6.3 has none, IconsMonochrome adds it
// The files are the Godot game's assets/icon PNGs byte for byte, in Assets/WolfArena/Icons (not in Resources: the
// build turns them into the APK's mipmap PNGs, the game never loads them), imported by IconsImport as Godot imports
// them. Unity scales each to its slots' sizes (Legacy and Round 36 to 192 px, Adaptive 81 to 432 px) as Godot's
// export scales them to each density.
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Android;
using UnityEditor.Build;
using UnityEngine;

namespace WolfArena.EditorTools
{
    public static class ProjectSetupIcons
    {
        public const string Dir = "Assets/WolfArena/Icons";
        /// <summary>launcher_icons/main_192x192.</summary>
        public const string Main = Dir + "/icon_192.png";
        /// <summary>launcher_icons/adaptive_background_432x432.</summary>
        public const string Background = Dir + "/icon_bg_432.png";
        /// <summary>launcher_icons/adaptive_foreground_432x432.</summary>
        public const string Foreground = Dir + "/icon_fg_432.png";
        /// <summary>launcher_icons/adaptive_monochrome_432x432.</summary>
        public const string Monochrome = Dir + "/icon_mono_432.png";

        /// <summary>Each icon with its size in pixels (export_presets.cfg's option names it: main_192x192, ..._432x432).</summary>
        public static readonly (string path, int size)[] Files =
        {
            (Main, 192), (Background, 432), (Foreground, 432), (Monochrome, 432),
        };

#pragma warning disable CS0618 // (Legacy and Round are deprecated in 6.3 for Adaptive, but Android 7.1 shows only them)
        static PlatformIconKind Legacy => AndroidPlatformIconKind.Legacy;
        static PlatformIconKind Round => AndroidPlatformIconKind.Round;
#pragma warning restore CS0618
        static PlatformIconKind Adaptive => AndroidPlatformIconKind.Adaptive;

        /// <summary>The Android icon kinds and each slot's layers, in Unity's order (Adaptive: Background, Foreground).</summary>
        public static IEnumerable<(PlatformIconKind kind, string[] layers)> Wanted()
        {
            yield return (Adaptive, new[] { Background, Foreground });
            yield return (Legacy, new[] { Main });
            yield return (Round, new[] { Main });
        }

        /// <summary>Every slot of every Android icon kind gets its layers (ProjectSetup.Apply).</summary>
        public static void Apply()
        {
            foreach ((PlatformIconKind kind, string[] layers) in Wanted())
            {
                Texture2D[] textures = layers.Select(l => Load(l)).ToArray();
                PlatformIcon[] icons = PlayerSettings.GetPlatformIcons(NamedBuildTarget.Android, kind);
                foreach (PlatformIcon icon in icons)
                    icon.SetTextures(textures);
                PlayerSettings.SetPlatformIcons(NamedBuildTarget.Android, kind, icons);
            }
        }

        static Texture2D Load(string path) => AssetDatabase.LoadAssetAtPath<Texture2D>(path)
            ?? throw new FileNotFoundException("WOLFARENA: no launcher icon (the Godot game's assets/icon/"
                + Path.GetFileName(path) + ")", path);

        /// <summary>What is wrong with the icons (ProjectSetup.Check): empty when all is well.</summary>
        public static List<string> Check()
        {
            var problems = new List<string>();
            foreach ((string path, int size) in Files)
            {
                if (AssetDatabase.LoadAssetAtPath<Texture2D>(path) == null
                    || !(AssetImporter.GetAtPath(path) is TextureImporter importer))
                {
                    problems.Add("no launcher icon " + path + " (the Godot game's assets/icon/" + Path.GetFileName(path) + ")");
                    continue;
                }
                importer.GetSourceTextureWidthAndHeight(out int width, out int height);
                if (width != size || height != size)
                    problems.Add(path + " is " + width + " x " + height + " px, not export_presets.cfg's " + size + " x " + size);
                string import = IconsImport.Problem(importer);
                if (import != null)
                    problems.Add(path + ": " + import);
            }
            if (problems.Count > 0)
                return problems;
            foreach ((PlatformIconKind kind, string[] layers) in Wanted())
            {
                Texture2D[] wanted = layers.Select(l => Load(l)).ToArray();
                PlatformIcon[] icons = PlayerSettings.GetPlatformIcons(NamedBuildTarget.Android, kind);
                bool ok = icons.Length > 0 && icons.All(icon => icon.GetTextures().SequenceEqual(wanted));
                if (!ok)
                    problems.Add("the Android " + kind + " icons must be " + string.Join(" + ", layers.Select(l => Path.GetFileName(l)))
                        + " in each of their slots (ProjectSetupIcons.Apply: `uwrun setup`)");
            }
            return problems;
        }
    }
}
