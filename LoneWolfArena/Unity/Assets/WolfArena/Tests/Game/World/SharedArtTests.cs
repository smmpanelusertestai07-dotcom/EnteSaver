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
using UnityEngine.Experimental.Rendering;
using UnityEngine.Profiling;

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

        /// The pictures that are the game's own (made by Tools/art/make_pictures.py; Tools/ported_from/own_look.txt says why),
        /// with their sizes and whether they have a see-through part. Imported by the same rules as the copies. Four of them
        /// stand under the name of one of the Godot game's: they are not its copy.
        static readonly (string file, int width, int height, bool alpha)[] Own =
        {
            ("window_view.png", 1024, 128, false), ("roof_sky.png", 1024, 512, false), ("sandbags.png", 512, 512, false), ("hazard_stripes.png", 1024, 256, false), ("signs.png", 1024, 512, true),
            ("floor_hatch.png", 1024, 512, true), ("floor_way.png", 512, 256, true), (BigSprite, 256, 256, true),
        };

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

        /// The textures the world lane copies: the golden's, but for the deferred and the unused ones and those the game has its
        /// own picture for.
        static List<SharedArtTexture> Copied()
        {
            List<SharedArtTexture> list = new List<SharedArtTexture>();
            foreach (SharedArtTexture t in G.textures)
                if (Array.IndexOf(Deferred, t.file) < 0 && Array.IndexOf(NotUsed, t.file) < 0 && Array.FindIndex(Own, o => o.file == t.file) < 0)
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
        public void TheTexturesFolderHoldsTheCopiesAndOurOwnAndNothingElse()
        {
            // everything under Resources ships in the APK; the deferred textures come with the hero merge
            SortedSet<string> expected = new SortedSet<string>(StringComparer.Ordinal);
            foreach (SharedArtTexture t in Copied())
                expected.Add(t.file);
            foreach ((string file, _, _, _) in Own)
                expected.Add(file);
            SortedSet<string> found = new SortedSet<string>(StringComparer.Ordinal);
            foreach (string path in Directory.GetFiles(Full(TexturesFolder)))
                if (!path.EndsWith(".meta", StringComparison.Ordinal))
                    found.Add(Path.GetFileName(path));
            Assert.That(found, Is.EqualTo(expected), TexturesFolder);
        }

        /// Our own pictures: at their sizes, colour, repeated, with mipmaps and 4x anisotropic filtering, packed on the phone (half
        /// a byte a pixel, a byte with a see-through part), no copy for the CPU: as the copies.
        [Test]
        public void OurOwnPicturesAreImportedAsTheCopiesAre()
        {
            bool phone = EditorUserBuildSettings.activeBuildTarget == BuildTarget.Android;      // (uwrun's: the files as the app gets them)
            foreach ((string file, int width, int height, bool alpha) in Own)
            {
                Texture2D tex = Resources.Load<Texture2D>("Art/Textures/" + Stem(file));
                Assert.That(tex, Is.Not.Null, file + " loads");
                Assert.That((tex.width, tex.height), Is.EqualTo((width, height)), file + ": its size");
                bool sprite = file == BigSprite;         // (an effect's, as Godot's: four pictures in one, so no mipmaps, which would mix them)
                Assert.That(tex.mipmapCount > 1 != sprite && tex.isDataSRGB && !tex.isReadable, Is.True, file + ": mipmaps, sRGB, no CPU copy");
                Assert.That((tex.wrapMode, tex.filterMode), Is.EqualTo((TextureWrapMode.Repeat, sprite ? FilterMode.Bilinear : FilterMode.Trilinear)), file);
                Assert.That(tex.anisoLevel, sprite ? Is.LessThanOrEqualTo(1) : Is.EqualTo(GodotAnisotropy), file);
                TextureImporter ti = AssetImporter.GetAtPath(TexturesFolder + file) as TextureImporter;
                Assert.That(ti.DoesSourceTextureHaveAlpha(), Is.EqualTo(alpha), file + ": a see-through part");
                Assert.That(sprite || ti.textureCompression == TextureImporterCompression.Compressed, Is.True, file + ": packed");
                if (sprite)
                {
                    TextureImporterPlatformSettings android = ti.GetPlatformTextureSettings("Android");
                    Assert.That((android.overridden, android.format), Is.EqualTo((true, TextureImporterFormat.ASTC_4x4)), file + ": packed on the phone");
                }
                if (!phone)
                    continue;
                double bytes = Profiler.GetRuntimeMemorySizeLong(tex), most = width * height * (alpha ? 1.0 : 0.5) * 4.0 / 3.0 * 1.02 + 4096.0;
                TestContext.WriteLine(file + ": " + (bytes / 1048576.0).ToString("F2", CultureInfo.InvariantCulture) + " MB on the phone (" + tex.format + ")");
                Assert.That(bytes, Is.LessThan(most), file + ": " + tex.format);
            }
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
                // on the phone the project's own format (ETC2)
                Assert.That(ti.GetPlatformTextureSettings("Android").overridden, Is.False, at + "Android's own setting");
            }
        }

        /// A sprite that is packed on the phone (Tools/ported_from/gap_small_looks.txt), and the game's own (Own).
        const string BigSprite = "muzzle_flash.png";
        /// The one picture that lies on the phone as it is: 256 x 256, a soft round light, which would get steps.
        const string SmallSprite = "glow.png";

        /// Every texture is packed on the phone, by what the import made of it: with its settings alone Unity leaves a picture
        /// with mipmaps as it is, and says nothing, when a side is no power of two (wall_grime, 512 x 768: 1.5 MB; WorldImport packs
        /// it itself).
        [Test]
        public void EveryTextureIsPackedOnThePhone()
        {
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
                Assert.Pass("(uwrun's is Android: the files as the app gets them)");
            double all = 0.0;
            foreach (SharedArtTexture t in Copied())
            {
                Texture2D tex = AssetDatabase.LoadAssetAtPath<Texture2D>(TexturesFolder + t.file);
                double pixels = 0.0;
                for (int i = 0, w = tex.width, h = tex.height; i < tex.mipmapCount; i++, w = Math.Max(1, w / 2), h = Math.Max(1, h / 2))
                    pixels += w * h;
                double bytes = Profiler.GetRuntimeMemorySizeLong(tex);
                all += bytes;
                if (t.file == SmallSprite)
                {
                    Assert.That((tex.format, tex.width, tex.height), Is.EqualTo((TextureFormat.RGBA32, 256, 256)), t.file + ": its own pixels");
                    continue;
                }
                Assert.That(GraphicsFormatUtility.IsCompressedFormat(tex.graphicsFormat), Is.True, t.file + ": " + tex.format);
                Assert.That(bytes, Is.LessThan(pixels * 1.02 + 4096.0), t.file + ": a byte a pixel at most (" + tex.format + ")");
            }
            Texture2D grime = AssetDatabase.LoadAssetAtPath<Texture2D>(TexturesFolder + "wall_grime.png");
            Assert.That((grime.format, grime.mipmapCount), Is.EqualTo((TextureFormat.ASTC_6x6, 10)), "wall_grime, with every mipmap");
            Assert.That(AssetDatabase.LoadAssetAtPath<Texture2D>(TexturesFolder + BigSprite).format, Is.EqualTo(TextureFormat.ASTC_4x4), BigSprite);
            TestContext.WriteLine("the map's and the effects' textures on the phone: " + (all / 1048576.0).ToString("F2", CultureInfo.InvariantCulture) + " MB");
        }

        /// And those two look the same as their files, 44 dB or more (38 is what an eye may begin to see; ETC2's are at 34 to 45).
        [Test]
        public void ThePackedOnesLookTheSame()
        {
            foreach ((string file, TextureFormat format) in new[] { ("wall_grime.png", TextureFormat.ASTC_6x6), (BigSprite, TextureFormat.ASTC_4x4) })
            {
                double db = PackedDb(Full(TexturesFolder + file), format);
                TestContext.WriteLine(file + ": " + db.ToString("F1", CultureInfo.InvariantCulture) + " dB");
                Assert.That(db, Is.GreaterThan(44.0), file);
            }
        }

        /// How close a picture stays to its file, packed as the import packs it: the signal to noise ratio (dB) of what is seen of
        /// it over black or over white, the worse of the two.
        static double PackedDb(string path, TextureFormat format)
        {
            Texture2D file = new Texture2D(2, 2, TextureFormat.RGBA32, false), packed = null;
            try
            {
                Assert.That(ImageConversion.LoadImage(file, File.ReadAllBytes(path)), Is.True, path);
                Color32[] want = file.GetPixels32();
                packed = new Texture2D(file.width, file.height, TextureFormat.RGBA32, true);
                packed.SetPixels32(want);
                packed.Apply(true);
                EditorUtility.CompressTexture(packed, format, TextureCompressionQuality.Normal);
                Assert.That(packed.format, Is.EqualTo(format), path);
                Color32[] has = packed.GetPixels32();
                double black = 0.0, white = 0.0;
                for (int i = 0; i < want.Length; i++)
                    for (int c = 0; c < 3; c++)
                    {
                        double a = Seen(want[i], c, 0.0) - Seen(has[i], c, 0.0), b = Seen(want[i], c, 255.0) - Seen(has[i], c, 255.0);
                        black += a * a;
                        white += b * b;
                    }
                return 10.0 * Math.Log10(255.0 * 255.0 * 3.0 * want.Length / Math.Max(black, white));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(file);
                if (packed != null)
                    UnityEngine.Object.DestroyImmediate(packed);
            }
        }

        static double Seen(Color32 p, int channel, double behind) =>
            ((channel == 0 ? p.r : channel == 1 ? p.g : p.b) * p.a + behind * (255 - p.a)) / 255.0;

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
