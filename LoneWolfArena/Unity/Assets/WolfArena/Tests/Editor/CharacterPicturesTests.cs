// Looks lane, EditMode: the pictures of character.glb are files of their own (CharacterPictures): the GLB in the project has
// none inside, every picture that Godot's manifest names is there in its size and compressed for the phone, and each
// belongs to one of the GLB's materials.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Profiling;
using WolfArena.Core;
using WolfArena.Game;

namespace WolfArena.EditorTools.Tests
{
    public class CharacterPicturesTests
    {
        const string Folder = "Assets/WolfArena/Resources/Art/character/";

        static GDict Json(byte[] glb) => (GDict)GodotJson.ParseString(Encoding.UTF8.GetString(glb, 20, BitConverter.ToInt32(glb, 12)));

        static List<object> L(object o) => (List<object>)o;

        /// The bytes of a GLB's buffer view.
        static byte[] View(byte[] glb, GDict json, int i)
        {
            var v = (GDict)L(json["bufferViews"])[i];
            var bytes = new byte[(int)GV.Int(v["byteLength"])];
            Array.Copy(glb, 20 + BitConverter.ToInt32(glb, 12) + 8 + (int)GV.Int(v.Get("byteOffset", 0.0)), bytes, 0, bytes.Length);
            return bytes;
        }

        /// The manifest's pictures (Godot's own list): the name in the GLB -> width, height, the file's kind.
        static List<(string name, int width, int height, string file)> Pictures()
        {
            var man = (GDict)GodotJson.ParseString(File.ReadAllText(Folder + "manifest.json"));
            var list = new List<(string, int, int, string)>();
            foreach (GDict t in L(man["textures"]).Cast<GDict>())
                list.Add((GV.Str(t["name"]), (int)GV.Int(L(t["size"])[0]), (int)GV.Int(L(t["size"])[1]),
                    Folder + "character_" + GV.Str(t["name"]) + (GV.Str(t["mime"]) == "image/png" ? ".png" : ".jpg")));
            return list;
        }

        /// ... and the one of our own: the first shirt's folds (tools/character/cloth_pictures.py), which the GLB gives a colour alone.
        static List<(string name, int width, int height, string file)> AllPictures()
        {
            List<(string, int, int, string)> all = Pictures();
            all.Add((CharacterModel.TEE_PICTURE, 512, 512, Folder + "character_" + CharacterModel.TEE_PICTURE + ".jpg"));
            return all;
        }

        [Test]
        public void TheCharactersGlbHasNoPictureInside()
        {
            byte[] glb = File.ReadAllBytes(CharacterPictures.GLB);
            Assert.That(CharacterPictures.Without(glb), Is.SameAs(glb),
                "a new character.glb: run the menu Wolf Arena/Take the pictures out of the character's GLB");
            foreach (UnityEngine.Object o in AssetDatabase.LoadAllAssetsAtPath(CharacterPictures.GLB))
                Assert.That(o, Is.Not.InstanceOf<Texture>(), "a picture inside the GLB is imported uncompressed");
        }

        [Test]
        public void EveryPictureIsAFileOfOneMaterial()
        {
            Assert.That(Pictures(), Has.Count.EqualTo(21));
            List<(string name, int width, int height, string file)> pictures = AllPictures();
            string[] materials = L(Json(File.ReadAllBytes(CharacterPictures.GLB))["materials"]).Cast<GDict>().Select(m => GV.Str(m["name"])).ToArray();
            foreach ((string name, int width, int height, string file) in pictures)
            {
                Assert.That(File.Exists(file), Is.True, file);
                Assert.That(materials.Count(m => string.Equals(m, "M_" + name, StringComparison.OrdinalIgnoreCase)), Is.EqualTo(1), name + ": one material shows it");
                var t = AssetDatabase.LoadAssetAtPath<Texture2D>(file);
                Assert.That((t.width, t.height), Is.EqualTo((width, height)), file);
            }
            string[] files = Directory.GetFiles(Folder, "character_*").Where(f => f.EndsWith(".jpg", StringComparison.Ordinal) || f.EndsWith(".png", StringComparison.Ordinal))
                .Select(f => f.Replace('\\', '/')).ToArray();
            Assert.That(files, Is.EquivalentTo(pictures.Select(p => p.file)), "Godot's 21 files, the first shirt's and no other");
        }

        /// Their settings are the bodies' maps' (CharacterLookTests) but ASTC on the phone: the head's picture is 453 wide, which
        /// the project's default there (ETC2: multiples of four) would leave uncompressed. What counts is what the import made of
        /// them: with its settings alone Unity leaves a picture with mipmaps as it is when a side is no power of two (the head's was
        /// 2.4 MB of an outfit's 4.5). And they are small in memory: the size of what an outfit shows, with its mipmaps.
        [Test]
        public void ThePicturesAreCompressedForThePhone()
        {
            double all = 0.0, before = 0.0;
            var size = new Dictionary<string, double>();
            foreach ((string name, int width, int height, string file) in AllPictures())
            {
                var ti = (TextureImporter)AssetImporter.GetAtPath(file);
                Assert.That(ti.textureType, Is.EqualTo(TextureImporterType.Default), file);
                Assert.That(ti.sRGBTexture, Is.True, file);
                Assert.That(ti.mipmapEnabled, Is.True, file);
                Assert.That(ti.textureCompression, Is.EqualTo(TextureImporterCompression.Compressed), file);
                TextureImporterPlatformSettings android = ti.GetPlatformTextureSettings("Android");
                Assert.That((android.overridden, android.format), Is.EqualTo((true, TextureImporterFormat.ASTC_6x6)), file);
                Assert.That(ti.npotScale, Is.EqualTo(TextureImporterNPOTScale.None), file + ": its own size");
                Assert.That(ti.wrapMode, Is.EqualTo(TextureWrapMode.Repeat), file);
                Assert.That(ti.filterMode, Is.EqualTo(FilterMode.Trilinear), file);
                Assert.That(ti.isReadable, Is.False, file);
                Assert.That(ti.alphaIsTransparency, Is.True, file + ": Godot's process/fix_alpha_border");
                double bytes = 0.0;
                for (int w = width, h = height; ; w = Math.Max(1, w / 2), h = Math.Max(1, h / 2))
                {
                    bytes += (w + 5) / 6 * ((h + 5) / 6) * 16.0;
                    before += w * h * 4.0;
                    if (w == 1 && h == 1)
                        break;
                }
                if (EditorUserBuildSettings.activeBuildTarget == BuildTarget.Android)       // (uwrun's: the files as the app gets them)
                {
                    var t = AssetDatabase.LoadAssetAtPath<Texture2D>(file);
                    Assert.That(t.format, Is.EqualTo(TextureFormat.ASTC_6x6), file + ": compressed");
                    Assert.That(t.mipmapCount, Is.EqualTo(1 + (int)Math.Log(Math.Max(width, height), 2.0)), file + ": every mipmap");
                    Assert.That(Profiler.GetRuntimeMemorySizeLong(t), Is.EqualTo(bytes).Within(4096.0), file + ": its size by Unity's own count");
                }
                size[CharacterModel.PicturePrefix + name] = bytes;
                all += bytes;
            }
            TestContext.WriteLine("inside the GLB " + (before / 1048576.0).ToString("F1") + " MB, all as files " + (all / 1048576.0).ToString("F2") + " MB");
            Assert.That(before / 1048576.0, Is.GreaterThan(55.0));
            Assert.That(all / 1048576.0, Is.LessThan(6.7));
            foreach (string bundle in new[] { "default", "desert", "neon", "shadow", "royal" })
            {
                double worn = CharacterModel.WornFiles(bundle, 1).Sum(f => size[f]) / 1048576.0;
                TestContext.WriteLine(bundle + " " + worn.ToString("F2") + " MB");
                Assert.That(worn, Is.LessThan(3.2), bundle);
            }
        }

        /// SHADOW OPS wears dark cloth, not a hole in the picture: where his clothes show their pictures (each triangle of the model's
        /// piece as much as it is large), the cloth is a dark grey-green with its folds, seams and pocket; and the hair is brown. The
        /// Godot game's were near black (middles of 7 to 23 of 255).
        [Test]
        public void TheDarkClothesShowTheirFolds()
        {
            GameObject model = Resources.Load<GameObject>(CharacterModel.GlbPath);
            foreach ((string mesh, string picture, float from, float to) in new[]
            {
                ("Outfit_shadow_Top", "shadow_Top", 58f, 68f), ("Outfit_shadow_Pants", "shadow_Pants", 50f, 64f), ("Outfit_shadow_Helmet", "shadow_Helmet", 60f, 74f),
                ("Outfit_shadow_Gloves", "shadow_Gloves", 43f, 55f), ("Hair_Default", "hair", 30f, 42f),
            })
            {
                Mesh shape = Array.Find(model.GetComponentsInChildren<SkinnedMeshRenderer>(true), r => r.name == mesh).sharedMesh;
                var t = new Texture2D(2, 2);
                try
                {
                    Assert.That(ImageConversion.LoadImage(t, File.ReadAllBytes(Folder + "character_" + picture + ".jpg")), Is.True);
                    var seen = new List<(float light, float size)>();
                    Vector3[] v = shape.vertices;
                    Vector2[] uv = shape.uv;
                    int[] of = shape.triangles;
                    for (int i = 0; i < of.Length; i += 3)
                    {
                        int a = of[i], b = of[i + 1], c = of[i + 2];
                        float size = Vector3.Cross(v[b] - v[a], v[c] - v[a]).magnitude;
                        foreach (Vector3 w in new[] { new Vector3(4f, 1f, 1f) / 6f, new Vector3(1f, 4f, 1f) / 6f, new Vector3(1f, 1f, 4f) / 6f })
                        {
                            Vector2 at = uv[a] * w.x + uv[b] * w.y + uv[c] * w.z;
                            Color p = t.GetPixelBilinear(at.x, at.y);
                            seen.Add((255f * (0.299f * p.r + 0.587f * p.g + 0.114f * p.b), size));
                        }
                    }
                    seen.Sort((x, y) => x.light.CompareTo(y.light));
                    float all = seen.Sum(s => s.size);
                    float At(float share)
                    {
                        float left = all * share;
                        foreach ((float light, float size) in seen)
                            if ((left -= size) <= 0f)
                                return light;
                        return seen[seen.Count - 1].light;
                    }
                    string what = FormattableString.Invariant($"{picture}: darkest twentieth {At(0.05f):F0}, middle {At(0.5f):F0}, lightest twentieth {At(0.95f):F0}");
                    TestContext.WriteLine(what);
                    Assert.That(At(0.5f), Is.InRange(from, to), what);
                    Assert.That(At(0.05f), Is.GreaterThan(24f), what);
                    Assert.That(At(0.95f) - At(0.05f), Is.InRange(12f, 55f), what + " (folds, not a flat patch)");
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(t);
                }
            }
        }

        [Test]
        public void TakingThePicturesOutLeavesTheRestAsItWas()
        {
            // two buffers of numbers with a picture between them and one after, as an exporter writes them
            byte[] a = Enumerable.Range(1, 24).Select(i => (byte)i).ToArray(), b = Enumerable.Range(100, 6).Select(i => (byte)i).ToArray();
            string json = "{\"asset\":{\"version\":\"2.0\"},\"accessors\":[{\"bufferView\":0,\"componentType\":5126,\"count\":2,\"max\":[0.1,-0.30000001192092896,2],"
                + "\"min\":[-0.016211576759815216,-0.0007452888530679047,-8.940696716308594e-08],"
                + "\"type\":\"VEC3\"},{\"bufferView\":2,\"componentType\":5123,\"count\":3,\"type\":\"SCALAR\"}],"
                + "\"materials\":[{\"doubleSided\":true,\"name\":\"M_\\u00e9 \\\"x\\\"\",\"pbrMetallicRoughness\":{\"baseColorTexture\":{\"index\":0},\"metallicFactor\":0,"
                + "\"roughnessFactor\":0.550000011920929},\"normalTexture\":{\"index\":1}}],"
                + "\"textures\":[{\"sampler\":0,\"source\":0},{\"sampler\":0,\"source\":1}],\"images\":[{\"bufferView\":1,\"mimeType\":\"image/png\"},"
                + "{\"bufferView\":3,\"mimeType\":\"image/png\"}],\"samplers\":[{\"magFilter\":9729}],"
                + "\"bufferViews\":[{\"buffer\":0,\"byteLength\":24,\"byteOffset\":0},{\"buffer\":0,\"byteLength\":5,\"byteOffset\":24},"
                + "{\"buffer\":0,\"byteLength\":6,\"byteOffset\":32,\"target\":34963},{\"buffer\":0,\"byteLength\":3,\"byteOffset\":40}],\"buffers\":[{\"byteLength\":43}]}";
            byte[] data = a.Concat(new byte[] { 9, 9, 9, 9, 9, 0, 0, 0 }).Concat(b).Concat(new byte[] { 0, 0, 7, 7, 7, 0 }).ToArray();
            byte[] glb = Glb(json, data);
            byte[] without = CharacterPictures.Without(glb);

            GDict j = Json(without);
            Assert.That(j.Has("images") || j.Has("textures") || j.Has("samplers"), Is.False);
            Assert.That(BitConverter.ToInt32(without, 8), Is.EqualTo(without.Length), "the length in the header");
            Assert.That(L(j["bufferViews"]), Has.Count.EqualTo(2));
            Assert.That(View(without, j, (int)GV.Int(((GDict)L(j["accessors"])[0])["bufferView"])), Is.EqualTo(a));
            Assert.That(View(without, j, (int)GV.Int(((GDict)L(j["accessors"])[1])["bufferView"])), Is.EqualTo(b));
            Assert.That(GV.Int(((GDict)L(j["buffers"])[0])["byteLength"]), Is.EqualTo(32), "24 + 6, on a multiple of four");
            string text = Encoding.UTF8.GetString(without, 20, BitConverter.ToInt32(without, 12));
            Assert.That(text, Does.Contain("\"max\":[0.1,-0.30000001192092896,2]"), "numbers as they were");
            Assert.That(text, Does.Contain("\"min\":[-0.016211576759815216,-0.0007452888530679047,-8.940696716308594e-08]"), "to their last digit");
            Assert.That(text, Does.Contain("{\"doubleSided\":true,\"name\":\"M_\\u00e9 \\\"x\\\"\",\"pbrMetallicRoughness\":{\"metallicFactor\":0,\"roughnessFactor\":0.550000011920929}}"));
            Assert.That(CharacterPictures.Without(without), Is.SameAs(without), "nothing more to take out");
        }

        static byte[] Glb(string json, byte[] data)
        {
            byte[] j = Encoding.UTF8.GetBytes(json);
            Array.Resize(ref j, (j.Length + 3) / 4 * 4);
            for (int i = j.Length - 1; j[i] == 0; i--)
                j[i] = 0x20;
            var s = new MemoryStream();
            using (var w = new BinaryWriter(s))
            {
                w.Write(Encoding.ASCII.GetBytes("glTF"));
                w.Write(2);
                w.Write(12 + 8 + j.Length + 8 + data.Length);
                w.Write(j.Length);
                w.Write(Encoding.ASCII.GetBytes("JSON"));
                w.Write(j);
                w.Write(data.Length);
                w.Write(Encoding.ASCII.GetBytes("BIN\0"));
                w.Write(data);
            }
            return s.ToArray();
        }
    }
}
