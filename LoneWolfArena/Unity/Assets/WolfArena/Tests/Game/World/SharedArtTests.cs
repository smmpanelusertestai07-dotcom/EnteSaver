// World lane: the shared art copied from the Godot game (PLAN 2.8: shared art has one copier; lanes/world.txt
// STEP 1b) against Goldens/World/shared_art.json, made by Goldens/World/make_shared_art.gd with Godot 4.7.2 at the
// pin. Every texture of assets/textures that the game uses is in Resources/Art/Textures byte for byte, loads by name
// at Godot's size and is imported as its Godot <file>.import says (Scripts/Editor/Import/WorldImport.cs); every
// assets/props/*_colliders.json sits beside the GLBs in Resources/Art/props. When a test here fails after the pin
// moved: make shared_art.json again, copy each changed file over its copy (keep the .meta: its GUID is the asset's
// identity), and follow a changed import setting in WorldImport.cs.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace WolfArena.Game.Tests.World
{
    // shared_art.json as JsonUtility reads it (the golden's own snake_case names; make_shared_art.gd explains each).
    [Serializable]
    public sealed class SharedArtGolden
    {
        public SharedArtMeta meta;
        public SharedArtTexture[] textures;
        public SharedArtDataFile[] data_files;
    }

    [Serializable]
    public sealed class SharedArtMeta
    {
        public string pin;
        public string godot;
    }

    [Serializable]
    public sealed class SharedArtTexture
    {
        public string file, sha256, source_format, alpha, imported_format;
        public int bytes, width, height, compress_mode, normal_map, channel_pack, mipmaps_limit, roughness_mode,
            size_limit, detect_3d_compress_to;
        public bool high_quality, mipmaps, fix_alpha_border, premult_alpha, normal_map_invert_y, hdr_as_srgb,
            channels_identity, imported_mipmaps, imported_compressed;
        public string[] used_by;
    }

    [Serializable]
    public sealed class SharedArtDataFile
    {
        public string file, sha256;
        public int bytes;
        public string[] used_by;
    }

    public class SharedArtTests
    {
        const string TexturesFolder = "Assets/WolfArena/Resources/Art/Textures/";
        const string PropsFolder = "Assets/WolfArena/Resources/Art/props/";
        const string Regenerate = " (after a pin move: make Goldens/World/shared_art.json again with make_shared_art.gd)";

        /// Copied after the hero merge (PLAN 0.2: the hero lane rewrites the aura textures; lanes/world.txt STEP 2a).
        static readonly string[] Deferred = { "aura_flames.png", "aura_noise.png", "aura_wolf.png" };

        /// Not copied: no file of the game at the pin names it (its used_by is empty), and everything under Resources
        /// ships in the APK. hex_pattern.png was the old shield wall's; shield_wall.gd now builds its look in code.
        static readonly string[] NotUsed = { "hex_pattern.png" };

        /// Godot samples the map's textures with 4x anisotropic filtering: map_kit.gd _std() sets
        /// TEXTURE_FILTER_LINEAR_WITH_MIPMAPS_ANISOTROPIC (its container shader: filter_linear_mipmap_anisotropic), and
        /// project.godot keeps rendering/textures/default_filters/anisotropic_filtering_level at its default 2 (4x).
        const int GodotAnisotropy = 4;

        static SharedArtGolden golden;
        static string goldenText;

        static SharedArtGolden G
        {
            get
            {
                if (golden == null)
                {
                    goldenText = File.ReadAllText(Path.Combine(GoldensFolder(), "World", "shared_art.json"), Encoding.UTF8);
                    golden = JsonUtility.FromJson<SharedArtGolden>(goldenText);
                }
                return golden;
            }
        }

        /// LoneWolfArena/Unity/Goldens: the first folder up from the working folder (the project folder) that has it.
        static string GoldensFolder()
        {
            for (DirectoryInfo d = new DirectoryInfo(Directory.GetCurrentDirectory()); d != null; d = d.Parent)
            {
                string goldens = Path.Combine(d.FullName, "Goldens");
                if (Directory.Exists(goldens))
                    return goldens;
            }
            throw new DirectoryNotFoundException("no Goldens folder above the working folder");
        }

        /// A path under the project folder ("Assets/...") on disk.
        static string Full(string assetPath) =>
            Path.Combine(Directory.GetParent(Application.dataPath).FullName, assetPath);

        static string Sha256(string path)
        {
            using SHA256 sha = SHA256.Create();
            byte[] hash = sha.ComputeHash(File.ReadAllBytes(path));
            StringBuilder sb = new StringBuilder(64);
            foreach (byte b in hash)
                sb.Append(b.ToString("x2", CultureInfo.InvariantCulture));
            return sb.ToString();
        }

        static SharedArtTexture Find(string file)
        {
            foreach (SharedArtTexture t in G.textures)
                if (string.Equals(t.file, file, StringComparison.Ordinal))
                    return t;
            return null;
        }

        /// The textures the world lane copies: the golden's, but for the deferred and the unused ones.
        static List<SharedArtTexture> Copied()
        {
            List<SharedArtTexture> list = new List<SharedArtTexture>();
            foreach (SharedArtTexture t in G.textures)
                if (Array.IndexOf(Deferred, t.file) < 0 && Array.IndexOf(NotUsed, t.file) < 0)
                    list.Add(t);
            return list;
        }

        static string Stem(string file) => Path.GetFileNameWithoutExtension(file);

        /// Godot's compress/mode as Unity's compression: VRAM compressed stays a compressed GPU format, the rest are
        /// plain RGBA in GPU memory (0 lossless, 1 lossy, 3 VRAM uncompressed).
        static TextureImporterCompression Compression(SharedArtTexture t)
        {
            switch (t.compress_mode)
            {
                case 2: return t.high_quality ? TextureImporterCompression.CompressedHQ : TextureImporterCompression.Compressed;
                case 4: return TextureImporterCompression.Compressed;     // Basis Universal
                default: return TextureImporterCompression.Uncompressed;
            }
        }

        [Test]
        public void TheGoldenIsGodotsAndEveryTextureInItIsDecidedOn()
        {
            Assert.That(G.meta.pin, Is.Not.Null.And.Not.Empty, "meta.pin");
            Assert.That(G.meta.godot, Does.StartWith("4.7.2"), "made by Godot 4.7.2");
            // JsonUtility leaves a field it does not find at its default: every field must be in the file
            foreach (FieldInfo f in typeof(SharedArtTexture).GetFields())
                Assert.That(goldenText, Does.Contain("\"" + f.Name + "\":"), "the golden's textures have " + f.Name);
            foreach (FieldInfo f in typeof(SharedArtDataFile).GetFields())
                Assert.That(goldenText, Does.Contain("\"" + f.Name + "\":"), "the golden's data files have " + f.Name);
            Assert.That(G.textures, Is.Not.Empty, "textures");
            Assert.That(G.data_files, Is.Not.Empty, "data_files");
            foreach (SharedArtTexture t in G.textures)
            {
                Assert.That(t.file, Does.EndWith(".png"), t.file);
                Assert.That(t.sha256, Does.Match("^[0-9a-f]{64}$"), t.file + ": sha256");
                Assert.That(t.width > 0 && t.height > 0 && t.bytes > 0, t.file + ": size");
            }
            foreach (string f in Deferred)
                Assert.That(Find(f), Is.Not.Null, f + " is no longer in assets/textures: take it off Deferred");
            foreach (string f in NotUsed)
            {
                SharedArtTexture t = Find(f);
                Assert.That(t, Is.Not.Null, f + " is no longer in assets/textures: take it off NotUsed");
                Assert.That(t.used_by, Is.Empty, f + ": the game names it now: copy it and take it off NotUsed");
            }
            foreach (SharedArtTexture t in Copied())
                Assert.That(t.used_by, Is.Not.Empty, t.file + ": no game file names it: copy it anyway, or put it on NotUsed");
        }

        [Test]
        public void EveryTextureTheGameUsesIsCopiedByteForByte()
        {
            List<string> problems = new List<string>();
            foreach (SharedArtTexture t in Copied())
            {
                string path = Full(TexturesFolder + t.file);
                if (!File.Exists(path))
                    problems.Add(t.file + ": missing (copy LoneWolfArena/assets/textures/" + t.file + " into " + TexturesFolder + ")");
                else if (new FileInfo(path).Length != t.bytes || !string.Equals(Sha256(path), t.sha256, StringComparison.Ordinal))
                    problems.Add(t.file + ": not the pin's file (copy LoneWolfArena/assets/textures/" + t.file + " over it, keep its .meta)");
            }
            Assert.That(problems, Is.Empty, Regenerate);
        }

        [Test]
        public void TheTexturesFolderHoldsTheCopiesAndNothingElse()
        {
            // everything under Resources ships in the APK; the deferred textures come with the hero merge
            SortedSet<string> expected = new SortedSet<string>(StringComparer.Ordinal);
            foreach (SharedArtTexture t in Copied())
                expected.Add(t.file);
            SortedSet<string> found = new SortedSet<string>(StringComparer.Ordinal);
            foreach (string path in Directory.GetFiles(Full(TexturesFolder)))
                if (!path.EndsWith(".meta", StringComparison.Ordinal))
                    found.Add(Path.GetFileName(path));
            Assert.That(found, Is.EqualTo(expected), TexturesFolder);
        }

        [Test]
        public void EachTextureLoadsByNameAtGodotsSize()
        {
            foreach (SharedArtTexture t in Copied())
            {
                string at = "Art/Textures/" + Stem(t.file);
                Texture2D tex = Resources.Load<Texture2D>(at);
                Assert.That(tex, Is.Not.Null, at + " loads (Resources.Load<Texture2D>)");
                Assert.That(new[] { tex.width, tex.height }, Is.EqualTo(new[] { t.width, t.height }), at + ": Godot's size");
                Assert.That(tex.mipmapCount > 1, Is.EqualTo(t.mipmaps), at + ": mipmaps");
                // colour textures are sRGB (Godot samples them as source_color), normal maps are linear data
                Assert.That(tex.isDataSRGB, Is.EqualTo(t.normal_map != 1), at + ": sRGB");
                Assert.That(tex.wrapMode, Is.EqualTo(TextureWrapMode.Repeat), at + ": repeat");
            }
        }

        [Test]
        public void EachTextureIsImportedAsItsGodotImportFileSays()
        {
            foreach (SharedArtTexture t in Copied())
            {
                string at = TexturesFolder + t.file + ": ";
                TextureImporter ti = AssetImporter.GetAtPath(TexturesFolder + t.file) as TextureImporter;
                Assert.That(ti, Is.Not.Null, at + "imported as a texture");
                // the Godot settings WorldImport does not follow must still be Godot's defaults (else follow the new one)
                Assert.That(t.channels_identity, at + "Godot remaps its channels" + Regenerate);
                Assert.That(t.premult_alpha || t.normal_map_invert_y || t.hdr_as_srgb, Is.False, at + "a Godot process/ setting is on");
                Assert.That(new[] { t.channel_pack, t.roughness_mode, t.size_limit, t.mipmaps_limit }, Is.EqualTo(new[] { 0, 0, 0, -1 }),
                    at + "compress/channel_pack, roughness/mode, process/size_limit, mipmaps/limit");

                Assert.That(ti.textureShape, Is.EqualTo(TextureImporterShape.Texture2D), at + "a 2D texture");
                Assert.That(ti.textureType, Is.EqualTo(t.normal_map == 1 ? TextureImporterType.NormalMap : TextureImporterType.Default),
                    at + "compress/normal_map=" + t.normal_map.ToString(CultureInfo.InvariantCulture));
                Assert.That(ti.convertToNormalmap, Is.False, at + "used as it is, not made from a height map");
                Assert.That(ti.flipGreenChannel, Is.EqualTo(t.normal_map_invert_y), at + "green up in normal maps, as Godot's (OpenGL)");
                Assert.That(ti.sRGBTexture, Is.EqualTo(t.normal_map != 1), at + "sRGB colour, linear normal maps");
                Assert.That(ti.mipmapEnabled, Is.EqualTo(t.mipmaps), at + "mipmaps/generate");
                Assert.That(ti.textureCompression, Is.EqualTo(Compression(t)),
                    at + "compress/mode=" + t.compress_mode.ToString(CultureInfo.InvariantCulture) + ", high_quality=" + (t.high_quality ? "true" : "false"));
                Assert.That(ti.alphaSource, Is.EqualTo(TextureImporterAlphaSource.FromInput), at + "alpha from the PNG");
                Assert.That(ti.DoesSourceTextureHaveAlpha(), Is.EqualTo(t.source_format == "RGBA8" || t.source_format == "LA8"),
                    at + "the PNG's alpha channel (Godot: " + t.source_format + ")");
                Assert.That(ti.alphaIsTransparency, Is.EqualTo(t.fix_alpha_border), at + "process/fix_alpha_border");
                Assert.That(ti.npotScale, Is.EqualTo(TextureImporterNPOTScale.None), at + "kept at its size, as Godot keeps it");
                Assert.That(ti.maxTextureSize, Is.GreaterThanOrEqualTo(Math.Max(t.width, t.height)), at + "not made smaller (process/size_limit=0)");
                Assert.That(ti.isReadable, Is.False, at + "no CPU copy");
                Assert.That(ti.wrapMode, Is.EqualTo(TextureWrapMode.Repeat), at + "repeat, as Godot's materials sample it");
                Assert.That(ti.filterMode, Is.EqualTo(t.mipmaps ? FilterMode.Trilinear : FilterMode.Bilinear), at + "linear filter, between mipmaps too");
                if (t.mipmaps)
                    Assert.That(ti.anisoLevel, Is.EqualTo(GodotAnisotropy), at + "4x anisotropic filtering");
                else
                    Assert.That(ti.anisoLevel, Is.LessThanOrEqualTo(1), at + "no anisotropic filtering without mipmaps");
            }
        }

        [Test]
        public void ThePropColliderFilesAreBesideTheGlbsByteForByte()
        {
            foreach (SharedArtDataFile d in G.data_files)
            {
                string asset = PropsFolder + d.file;
                Assert.That(d.used_by, Is.Not.Empty, d.file + ": no game file names it");
                Assert.That(File.Exists(Full(asset)), asset + ": missing (copy LoneWolfArena/assets/props/" + d.file + ")");
                byte[] bytes = File.ReadAllBytes(Full(asset));
                Assert.That(bytes.Length, Is.EqualTo(d.bytes), asset + ": the pin's size" + Regenerate);
                Assert.That(Sha256(Full(asset)), Is.EqualTo(d.sha256), asset + ": the pin's file" + Regenerate);
                TextAsset text = Resources.Load<TextAsset>("Art/props/" + Stem(d.file));
                Assert.That(text, Is.Not.Null, "Art/props/" + Stem(d.file) + " loads (Resources.Load<TextAsset>)");
                Assert.That(text.bytes, Is.EqualTo(bytes), "Art/props/" + Stem(d.file) + ": its bytes");
            }
        }
    }
}
