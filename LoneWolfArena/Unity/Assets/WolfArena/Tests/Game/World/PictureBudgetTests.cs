// What a cheap phone can draw, hold and play in time, as numbers that a change cannot pass unseen (the speed lane, 24 Dec). The
// limits stand on top, each a little above what the game needed when it was counted. A test that is red here says what grew: take
// as much away somewhere else, or raise the limit on purpose and look at a phone with 4 GB first. The lines BUDGET in the tests'
// output say what there is today. The draws and triangles of a whole picture of a SQUAD fight: FarFightersSceneTests.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using WolfArena.Core.Rules;
using WolfArena.Core.Rules.Character;
using WolfArena.Game.World;

namespace WolfArena.Game.Tests.World
{
    public class PictureBudgetTests
    {
        // ---------------------------------------------------------------- the limits (four numbers: LOW, MEDIUM, HIGH, EXTREME)

        const long MAP_TRIANGLES = 100000, MAP_DRAWS = 80, MAP_DRAWS_WITH_SHADOW = 110;
        const double MAP_PICTURES_MB = 12.0;
        const long FIGHTER_TRIANGLES = 20000, FIGHTER_DRAWS = 4;
        // the outfits of the game's first days, made of parts: they need more of both, and no new one may
        const long OLD_OUTFIT_TRIANGLES = 28000, OLD_OUTFIT_DRAWS = 12;
        const long GUN_TRIANGLES = 6000, GUN_DRAWS = 4;
        // (all pictures there are, as if the WARDROBE had shown every outfit. A body of its own has 4.6 MB of them, 1.6 MB on LOW:
        // raised from 66 and 44 for four new people, 24 Dec)
        static readonly double[] PICTURES_MB = { 52.0, 86.0, 86.0, 86.0 };
        const long SOUNDS = 120;
        const double SOUNDS_MB = 18.0;
        static readonly int[] LINES = { 540, 720, 900, 1080 }, SAMPLES = { 1, 1, 2, 2 }, LAMPS = { 1, 1, 1, 4 };
        static readonly float[] SIZES = { 0.7f, 0.85f, 1f, 1f };
        const int SHADOW_MAP = 2048, BIG_SHADOW_MAP = 4096;

        static readonly string[] Levels = { "LOW", "MEDIUM", "HIGH", "EXTREME" };

        static string N(double v) => v.ToString(v == Math.Floor(v) ? "N0" : v < 2.0 ? "N2" : "N1", CultureInfo.InvariantCulture);

        readonly List<string> tooMuch = new List<string>();

        /// One line of the budget: `what` has `today` of `unit`, and `limit` are allowed.
        void Holds(string what, double today, double limit, string unit)
        {
            TestContext.WriteLine("BUDGET " + what + ": " + N(today) + " " + unit + ", " + N(limit) + " are allowed");
            if (today > limit)
                tooMuch.Add(what + " has " + N(today) + " " + unit + ", " + N(limit) + " are allowed");
        }

        /// The end of each test: all that is over its limit, in one answer.
        void AllHolds()
        {
            if (tooMuch.Count > 0)
                Assert.Fail(string.Join("\n", tooMuch) + "\nThe limits are what a cheap phone draws, holds and plays in time: take some away, "
                    + "here or elsewhere, or raise the limit in PictureBudgetTests on purpose and measure a phone with 4 GB first");
        }

        // ---------------------------------------------------------------- meshes

        GameObject parent;

        [SetUp]
        public void SetUp()
        {
            parent = new GameObject("PictureBudgetTests");
            tooMuch.Clear();
        }

        [TearDown]
        public void TearDown() => UnityEngine.Object.DestroyImmediate(parent);

        struct Work
        {
            public long Triangles, Draws, ShadowDraws;
        }

        /// What a camera that sees all of `root` draws of it: one draw for each material of a renderer, and one more for each that
        /// throws the sun's shadow.
        static Work Of(GameObject root)
        {
            var work = new Work();
            foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true))
            {
                Mesh mesh = r is SkinnedMeshRenderer skinned ? skinned.sharedMesh : r.TryGetComponent(out MeshFilter filter) ? filter.sharedMesh : null;
                if (mesh == null || !r.enabled || !Shown(r.transform, root.transform))
                    continue;
                Material[] materials = r.sharedMaterials;
                for (int i = 0; i < Math.Min(materials.Length, mesh.subMeshCount); i++)
                {
                    if (materials[i] == null)
                        continue;
                    if (r.shadowCastingMode != ShadowCastingMode.Off)
                        work.ShadowDraws++;
                    if (r.shadowCastingMode == ShadowCastingMode.ShadowsOnly)
                        continue;
                    work.Draws++;
                    work.Triangles += mesh.GetIndexCount(i) / 3;
                }
            }
            return work;
        }

        // (a file's own objects are in no scene: active by themselves)
        static bool Shown(Transform t, Transform root)
        {
            for (; t != null; t = t.parent)
            {
                if (!t.gameObject.activeSelf)
                    return false;
                if (t == root)
                    break;
            }
            return true;
        }

        /// The hall alone, on each level: nothing of it is left out while the player looks the other way, so all of it is paid for in
        /// every picture.
        [Test]
        public void TheMap()
        {
            var map = new MapBuilder();
            try
            {
                map.Build(parent.transform);
                for (int g = 0; g < Levels.Length; g++)
                {
                    map.ApplyQuality(g);
                    Work work = Of(map.Root);
                    string on = "the map on " + Levels[g];
                    Holds(on, work.Triangles, MAP_TRIANGLES, "triangles");
                    Holds(on, work.Draws, MAP_DRAWS, "draws a picture");
                    Holds(on + ", its shadows counted once", work.Draws + (ArenaLookRules.SunShadow(g) ? work.ShadowDraws : 0),
                        MAP_DRAWS_WITH_SHADOW, "draws a picture");
                }
                var paths = new SortedSet<string>(StringComparer.Ordinal);
                foreach (Renderer r in map.Root.GetComponentsInChildren<Renderer>(true))
                    foreach (Material m in r.sharedMaterials)
                        if (m != null)
                            foreach (string property in m.GetTexturePropertyNames())
                                if (m.GetTexture(property) is Texture2D picture && AssetDatabase.Contains(picture))
                                    paths.Add(AssetDatabase.GetAssetPath(picture));
                Assert.That(paths.Count, Is.GreaterThan(5), "the map's pictures are found");
                Holds("the map's pictures", paths.Sum(p => Megabytes(p, false)), MAP_PICTURES_MB, "MB");
            }
            finally
            {
                map.Dispose();
            }
            AllHolds();
        }

        /// Every outfit as it is drawn near by, without a gun: eight of them fight in a SQUAD.
        [Test]
        public void EachFighter()
        {
            foreach (string outfit in CharacterBundles.Ids)
            {
                CharacterModel model = CharacterModel.Create(parent.transform, outfit, false);
                Assert.That(model, Is.Not.Null, outfit);
                try
                {
                    Work work = Of(model.gameObject);
                    bool ofParts = CharacterBundles.Body(outfit).Length == 0;
                    Holds("the outfit " + outfit, work.Triangles, ofParts ? OLD_OUTFIT_TRIANGLES : FIGHTER_TRIANGLES, "triangles");
                    Holds("the outfit " + outfit, work.Draws, ofParts ? OLD_OUTFIT_DRAWS : FIGHTER_DRAWS, "draws a picture");
                }
                finally
                {
                    model.ReleaseGraph();
                    UnityEngine.Object.DestroyImmediate(model.gameObject);
                }
            }
            AllHolds();
        }

        [Test]
        public void EachGun()
        {
            GameObject[] guns = Resources.LoadAll<GameObject>("Art/weapons");
            Assert.That(guns.Length, Is.GreaterThan(10));
            foreach (GameObject gun in guns.OrderBy(g => g.name, StringComparer.Ordinal))
            {
                Work work = Of(gun);
                Holds("the gun " + gun.name, work.Triangles, GUN_TRIANGLES, "triangles");
                Holds("the gun " + gun.name, work.Draws, GUN_DRAWS, "draws a picture");
            }
            AllHolds();
        }

        // ---------------------------------------------------------------- memory

        /// What the picture at `path` takes in an Android phone's memory with its smaller copies; `low`: as LOW loads it, a 3D
        /// picture without its biggest copy (QualitySettings' mipmap limit).
        static double Megabytes(string path, bool low)
        {
            double bytes = 0.0;
            foreach (Texture2D picture in AssetDatabase.LoadAllAssetsAtPath(path).OfType<Texture2D>())
            {
                int w = picture.width, h = picture.height, copies = picture.mipmapCount;
                GraphicsFormat format = picture.graphicsFormat;
                bool smaller = low && copies > 1;
                if (AssetImporter.GetAtPath(path) is TextureImporter importer)
                {
                    TextureImporterPlatformSettings android = importer.GetPlatformTextureSettings("Android");
                    TextureImporterFormat own = android.overridden && android.format != TextureImporterFormat.Automatic
                        ? android.format : importer.GetAutomaticFormat("Android");
                    format = GraphicsFormatUtility.GetGraphicsFormat((TextureFormat)(int)own, importer.sRGBTexture);
                    for (int most = android.overridden ? android.maxTextureSize : importer.maxTextureSize; Math.Max(w, h) > most;)
                        (w, h, copies) = (Math.Max(1, w / 2), Math.Max(1, h / 2), Math.Max(1, copies - 1));
                    smaller &= !importer.ignoreMipmapLimit;
                }
                for (int i = smaller ? 1 : 0; i < copies; i++)
                    bytes += GraphicsFormatUtility.ComputeMipmapSize(Math.Max(1, w >> i), Math.Max(1, h >> i), format);
            }
            return bytes / (1024.0 * 1024.0);
        }

        /// All pictures the game loads by name: the app holds the ones it has shown until the next scene.
        [Test]
        public void ThePicturesInMemory()
        {
            var paths = new SortedSet<string>(AssetDatabase.FindAssets("t:Texture2D", new[] { "Assets/WolfArena" })
                .Select(AssetDatabase.GUIDToAssetPath).Where(p => p.Contains("/Resources/")), StringComparer.Ordinal);
            Assert.That(paths.Count, Is.GreaterThan(100));
            double all = 0.0, onLow = 0.0;
            var sizes = new List<(double mb, string path)>();
            foreach (string path in paths)
            {
                double mb = Megabytes(path, false);
                all += mb;
                onLow += Megabytes(path, true);
                sizes.Add((mb, path));
            }
            foreach ((double mb, string path) in sizes.OrderByDescending(s => s.mb).Take(10))
                TestContext.WriteLine("BUDGET a big picture: " + mb.ToString("F2", CultureInfo.InvariantCulture) + " MB " + path);
            int before = QualitySettings.GetQualityLevel();
            try
            {
                for (int g = 0; g < Levels.Length; g++)
                {
                    QualitySettings.SetQualityLevel(g, false);
                    Holds("the game's " + paths.Count + " pictures on " + Levels[g], QualitySettings.globalTextureMipmapLimit > 0 ? onLow : all,
                        PICTURES_MB[g], "MB");
                }
            }
            finally
            {
                QualitySettings.SetQualityLevel(before, false);
            }
            AllHolds();
        }

        /// The sounds a match has ready before its fight, unpacked: two bytes a sample.
        [Test]
        public void TheSoundsOfAMatch()
        {
            var names = Audio.MATCH_SOUNDS.Select(s => s.Name).Append("match_ambience").ToList();
            double bytes = 0.0;
            int pieces = 0;
            foreach (string name in names)
            {
                AudioClip clip = Resources.Load<AudioClip>(Audio.DIR + name);
                Assert.That(clip, Is.Not.Null, name);
                pieces++;
                bytes += clip.samples * (double)clip.channels * 2.0;
            }
            Holds("a match", pieces, SOUNDS, "sounds");
            Holds("the sounds of a match", bytes / (1024.0 * 1024.0), SOUNDS_MB, "MB");
            AllHolds();
        }

        // ---------------------------------------------------------------- the levels

        /// What a level draws with: its lines, its part of the screen, the samples of its edges, the lamps of an object and the
        /// sun's shadow map. Each costs every pixel of every picture.
        [Test]
        public void TheLevelsOwnNumbers()
        {
            for (int g = 0; g < Levels.Length; g++)
            {
                Holds(Levels[g] + "'s 3D picture", ArenaLookRules.Lines(g), LINES[g], "lines");
                Holds(Levels[g] + "'s 3D picture", ArenaLookRules.Scale3D(g), SIZES[g], "of the screen's size");
                Holds(Levels[g] + "'s 3D picture", ArenaLookRules.Msaa(g), SAMPLES[g], "samples a pixel");
                Holds("an object on " + Levels[g], ArenaLookRules.Lamps(g), LAMPS[g], "lamps besides the sun");
                if (ArenaLookRules.SunShadow(g))
                {
                    Assert.That(g, Is.Not.Zero, "LOW has no sun shadow");
                    Holds(Levels[g] + "'s shadow map", ArenaLookRules.SunShadowMap(g, false), SHADOW_MAP, "dots a side");
                    Holds(Levels[g] + "'s shadow map on a phone that holds the big one", ArenaLookRules.SunShadowMap(g, true),
                        g == 3 ? BIG_SHADOW_MAP : SHADOW_MAP, "dots a side");
                }
            }
            AllHolds();
        }
    }
}
