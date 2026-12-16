using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using static WolfArena.UI.Tests.Golden;

namespace WolfArena.UI.Tests
{
    /// <summary>
    /// STEP 1d: the images of the Godot game's assets/ui that the kit and LOADING draw (and since STEP 2's login, the
    /// profile step's pictures, name cards and outfit portraits; since the settings' first part, DISPLAY's pictures, and
    /// since its second part, the preview pages' and the HUD page's)
    /// are copied into Resources/Art/UI under the same names, byte for byte the pin's files, and
    /// Scripts/Editor/Import/UiImport.cs
    /// imports each one as Godot imports it: Goldens/UI/ui_art.json holds every assets/ui file at the pin with the
    /// [params] of its .import file, its size and its SHA-256.
    /// </summary>
    public sealed class UiArtTests
    {
        const string FOLDER = "Assets/WolfArena/Resources/Art/UI/";
        const string GODOT_FOLDER = "assets/ui/";

        static Dictionary<string, object> Files() => Obj(Load("ui_art.json")["files"]);

        /// <summary>Every file of the folder (its path under it, '/'-separated), but the .meta files and the
        /// README.txt core put there; ordinal order.</summary>
        static List<string> Copies()
        {
            var list = new List<string>();
            foreach (var file in Directory.GetFiles(FOLDER, "*", SearchOption.AllDirectories))
            {
                string rel = file.Replace('\\', '/').Substring(FOLDER.Length);
                if (rel.EndsWith(".meta", StringComparison.Ordinal) || rel == "README.txt") continue;
                list.Add(rel);
            }
            list.Sort(StringComparer.Ordinal);
            return list;
        }

        static string Sha256(string path)
        {
            using (var sha = SHA256.Create())
            {
                var hash = sha.ComputeHash(File.ReadAllBytes(path));
                var b = new StringBuilder(hash.Length * 2);
                foreach (var x in hash) b.Append(x.ToString("x2", CultureInfo.InvariantCulture));
                return b.ToString();
            }
        }

        [Test]
        public void TheImagesTheScreensDrawAreCopied()
        {
            var files = Files();
            var copies = new HashSet<string>(Copies(), StringComparer.Ordinal);
            // loading.gd: the key art behind everything, the logo over it; intro_sting.gd: the studio mark's emblem
            Assert.That(copies, Does.Contain("keyart_clean.jpg"));
            Assert.That(copies, Does.Contain("logo.png"));
            Assert.That(copies, Does.Contain("emblem.png"));
            // ui.gd icon() and glyph_button(): any icon by name
            int icons = 0;
            foreach (var path in files.Keys)
            {
                if (!path.StartsWith(GODOT_FOLDER + "icons/", StringComparison.Ordinal)) continue;
                icons++;
                Assert.That(copies, Does.Contain(path.Substring(GODOT_FOLDER.Length)), "the icon " + path);
            }
            Assert.That(icons, Is.EqualTo(54), "assets/ui/icons at the pin");
            // login.gd avatar_texture and banner_texture: every drawn profile picture, every name card and the
            // outfits' portraits (bundle_<id>.png, cropped)
            int art = 0;
            foreach (var path in files.Keys)
            {
                string rel = path.Substring(GODOT_FOLDER.Length);
                bool picture = rel.StartsWith("avatars/", StringComparison.Ordinal) || rel.StartsWith("banners/", StringComparison.Ordinal)
                    || (rel.StartsWith("bundle_", StringComparison.Ordinal) && rel.IndexOf('/') < 0);
                if (!picture) continue;
                art++;
                Assert.That(copies, Does.Contain(rel), "the profile step's " + path);
            }
            // (the nine outfits' portraits are main's of 63d87e2, WARDROBE's: the wardrobe lane's entries in ui_art.json)
            Assert.That(art, Is.EqualTo(8 + 12 + 9), "assets/ui/avatars, banners and the bundles' portraits at the pin");
            // settings_panel.gd DISPLAY: the arena at each graphics level (gfx_<level>.png), the two minimaps; the preview
            // pages' pictures (our HUD, with the free look eye, and INFO_PIC's gunshot marks and, 1.14's for Damage numbers
            // by the owner's decision of 4 Dec, its hit) and the arena behind the HUD page's tile
            var pics = new[] { "gfx_0.png", "gfx_1.png", "gfx_2.png", "gfx_3.png", "map_turn.png", "map_north.png", "hud.png", "hud_eye.png",
                "info_gunshot.png", "info_hit.png", "arena.png" };
            foreach (var pic in pics)
                Assert.That(copies, Does.Contain("settings/" + pic), "the settings picture " + pic);
            // lobby.gd: MODE_ART's LONE WOLF picture (the mode card, SELECT MODE) and the stage's SKYLINE card
            var lobby = new[] { "mode_lonewolf.jpg", "lobby_skyline.png" };
            foreach (var pic in lobby)
                Assert.That(copies, Does.Contain(pic), "the lobby's picture " + pic);
            Assert.That(copies.Count, Is.EqualTo(3 + 54 + 29 + pics.Length + lobby.Length),
                "only what the kit, LOADING, the studio mark, the login, the settings and the lobby draw (the other lanes copy theirs)");
        }

        [Test]
        public void EveryCopyIsThePinsFileAndLoadsUnderItsGodotName()
        {
            var files = Files();
            var copies = Copies();
            Assert.That(copies, Is.Not.Empty);
            foreach (var rel in copies)
            {
                string godot = GODOT_FOLDER + rel;
                Assert.That(files.ContainsKey(godot), Is.True, rel + " is a file of the game's assets/ui at the pin");
                var g = Obj(files[godot]);
                Assert.That(Sha256(FOLDER + rel), Is.EqualTo((string)g["sha256"]), rel + ": the pin's bytes");
                Assert.That((string)g["importer"], Is.EqualTo("texture"), rel);
                Assert.That((string)g["type"], Is.EqualTo("CompressedTexture2D"), rel);
                var size = List(g["size"]);
                var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(FOLDER + rel);
                Assert.That(tex, Is.Not.Null, rel + " is imported as a texture");
                Assert.That(tex.width, Is.EqualTo(I(size[0])), rel + ": width");
                Assert.That(tex.height, Is.EqualTo(I(size[1])), rel + ": height");
                // UiKit.Texture's name for it ("icons/v_star.png" -> "Art/UI/icons/v_star") finds this file
                var loaded = Resources.Load<Texture2D>(UiKit.ResourcePathOf(rel));
                Assert.That(loaded, Is.Not.Null, rel + ": Resources.Load(" + UiKit.ResourcePathOf(rel) + ")");
                Assert.That(AssetDatabase.GetAssetPath(loaded), Is.EqualTo(FOLDER + rel), rel + ": the same file");
            }
        }

        [Test]
        public void EveryCopyIsImportedAsGodotImportsIt()
        {
            var files = Files();
            foreach (var rel in Copies())
            {
                var g = Obj(files[GODOT_FOLDER + rel]);
                var import = Obj(g["import"]);
                var size = List(g["size"]);
                bool mips = (bool)import["mipmaps/generate"];
                bool lossy = I(import["compress/mode"]) == 1;
                Assert.That(I(import["compress/mode"]), Is.EqualTo(0).Or.EqualTo(1), rel + ": lossless or lossy, the two modes the rule knows");
                Assert.That((bool)import["process/fix_alpha_border"], Is.True, rel + ": Godot bleeds colour into the clear texels");
                Assert.That(I(import["process/size_limit"]), Is.EqualTo(0), rel + ": Godot keeps its size");
                Assert.That((bool)import["process/premult_alpha"], Is.False, rel);

                var ti = AssetImporter.GetAtPath(FOLDER + rel) as TextureImporter;
                Assert.That(ti, Is.Not.Null, rel + " has a texture importer");
                Assert.That(ti.textureType, Is.EqualTo(TextureImporterType.Default), rel);
                Assert.That(ti.textureShape, Is.EqualTo(TextureImporterShape.Texture2D), rel);
                Assert.That(ti.sRGBTexture, Is.True, rel + ": sRGB colour");
                Assert.That(ti.alphaIsTransparency, Is.True, rel + ": fix_alpha_border");
                Assert.That(ti.mipmapEnabled, Is.EqualTo(mips), rel + ": mipmaps/generate");
                Assert.That(ti.ignoreMipmapLimit, Is.True, rel + ": the LOW level's half-size textures leave the UI alone");
                Assert.That(ti.textureCompression, Is.EqualTo(lossy ? TextureImporterCompression.CompressedHQ : TextureImporterCompression.Uncompressed),
                    rel + ": compress/mode");
                Assert.That(ti.npotScale, Is.EqualTo(TextureImporterNPOTScale.None), rel + ": its own size");
                Assert.That(ti.maxTextureSize, Is.GreaterThanOrEqualTo(Math.Max(I(size[0]), I(size[1]))), rel + ": never made smaller");
                Assert.That(ti.isReadable, Is.False, rel + ": no CPU copy");
                Assert.That(ti.wrapMode, Is.EqualTo(TextureWrapMode.Clamp), rel + ": a Control never repeats it");
                Assert.That(ti.filterMode, Is.EqualTo(mips ? FilterMode.Trilinear : FilterMode.Bilinear), rel + ": filtered (between mip levels too)");
                Assert.That(ti.anisoLevel, Is.LessThanOrEqualTo(1), rel + ": no anisotropy");
                // on the phone: a lossy image ASTC 4x4 whatever the project's default (ETC2 there), a lossless one its pixels
                var android = ti.GetPlatformTextureSettings("Android");
                Assert.That(android.overridden, Is.EqualTo(lossy), rel + ": Android's own setting for a lossy image only");
                var phone = android.overridden ? android.format : ti.GetAutomaticFormat("Android");
                if (lossy)
                {
                    Assert.That(phone, Is.EqualTo(TextureImporterFormat.ASTC_4x4), rel + ": lossy -> the phone's high-quality compression");
                    Assert.That(android.maxTextureSize, Is.GreaterThanOrEqualTo(Math.Max(I(size[0]), I(size[1]))), rel + ": never made smaller on the phone");
                }
                else
                {
                    Assert.That(phone, Is.EqualTo(TextureImporterFormat.RGBA32).Or.EqualTo(TextureImporterFormat.RGB24), rel + ": lossless -> its own pixels");
                }

                var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(FOLDER + rel);
                Assert.That(tex.mipmapCount > 1, Is.EqualTo(mips), rel + ": " + tex.mipmapCount.ToString(CultureInfo.InvariantCulture) + " mip levels");
                Assert.That(tex.wrapModeU, Is.EqualTo(TextureWrapMode.Clamp), rel);
                Assert.That(tex.wrapModeV, Is.EqualTo(TextureWrapMode.Clamp), rel);
                Assert.That(tex.filterMode, Is.EqualTo(mips ? FilterMode.Trilinear : FilterMode.Bilinear), rel);
                Assert.That(tex.isReadable, Is.False, rel);
            }
        }
    }
}
