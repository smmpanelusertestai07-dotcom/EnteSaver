// Chars lane, EditMode: our own paint on the bodies' maps (tools/character/meshy_paint.py, made on the Godot game's maps,
// whose copies these are): where the maps had what looks like a brand's mark, letters or a logo, the cloth is plain, and
// what lies hidden behind it is as it was. The Godot game's own test of the same places: tests/meshy_char_unit.gd. CHEEL is
// this game's own, painted over on his own map. The pictures are read as files, as they ship.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace WolfArena.Game.Tests
{
    public class CharacterPaintTests
    {
        const string Folder = "Assets/WolfArena/Resources/Art/character/meshy/";
        const int MapPx = 2048;

        /// <summary>The outfits that wear a body of their own, by its key.</summary>
        static readonly (string Bundle, string Body)[] Bodies =
            { ("wolf", "hero_75"), ("blaze", "orange"), ("phantom", "purple"), ("strike", "yellow"), ("m_cheel", "cheel") };

        /// <summary>
        /// For each mark painted over, a place in its middle as the maps had it: the body, x and y on its base colour map
        /// (texels, from the top left), how far its square reaches to each side, the colour of the cloth there now, and what
        /// stood there.
        /// </summary>
        static readonly (string Body, int X, int Y, int Reach, int Colour, string Was)[] Painted =
        {
            ("yellow", 1564, 1003, 3, 0xE0AC2B, "the check, left shoe's outer side"),
            ("yellow", 396, 556, 3, 0xDFB64E, "the check, left shoe's inner side"),
            ("yellow", 1199, 516, 3, 0xE1B84E, "the check, right shoe's inner side"),
            ("yellow", 1458, 1182, 3, 0xEAB932, "the check, right shoe's outer side"),
            ("yellow", 1018, 156, 3, 0x2E302C, "the badge on the cap's front"),
            ("yellow", 646, 845, 3, 0x141919, "the script on the right chest"),
            ("yellow", 729, 1744, 3, 0xC39327, "the blurred emblem on the left ear cup"),
            ("yellow", 134, 836, 3, 0xC69729, "the blurred emblem on the right ear cup"),
            ("yellow", 1062, 396, 3, 0x11110F, "the blurred picture on the jacket's right front"),
            ("yellow", 208, 853, 3, 0x1B1C1B, "the small picture on the right thigh"),
            ("yellow", 801, 1954, 3, 0x161817, "the spot under it"),
            ("yellow", 1046, 1347, 3, 0x191918, "the rest of the letters on the left thigh"),
            ("yellow", 398, 1918, 3, 0x191A1A, "the scribble on the back of the left thigh"),
            ("yellow", 895, 1614, 3, 0x1D1F1E, "the scribble on the back of the right thigh"),
            ("yellow", 963, 787, 3, 0x171918, "the spot on the jacket's right side"),
            ("yellow", 893, 194, 3, 0xD6A815, "the letters on the key tag"),
            ("yellow", 605, 108, 3, 0xEDC87C, "the badge on the left tongue"),
            ("yellow", 974, 97, 3, 0xEBC66E, "the badge on the right tongue"),
            ("yellow", 1997, 640, 3, 0x272522, "the ring and the dot on the left sock"),
            ("yellow", 2002, 149, 3, 0x262320, "the small emblem inside the left sock"),
            ("yellow", 739, 385, 3, 0x252420, "the small emblem inside the right sock"),
            ("yellow", 845, 1974, 3, 0x1C1E1D, "the ring on the right thigh"),
            ("yellow", 224, 539, 3, 0x1C1E1E, "the signs on the belt's buckle"),
            ("orange", 216, 188, 3, 0x626269, "the check's strip on the left shoe's outer panel"),
            ("orange", 629, 228, 3, 0x656065, "the check's strip on the left shoe's inner panel"),
            ("orange", 900, 574, 3, 0x686367, "the check's strip on the right shoe's inner panel"),
            ("orange", 1775, 1346, 3, 0x5F616B, "the check's strip on the right shoe's outer panel"),
            ("orange", 1295, 1084, 3, 0x040406, "the letters down the right thigh"),
            ("orange", 1320, 935, 3, 0x04050D, "the small picture on the right thigh"),
            ("orange", 1280, 724, 3, 0x090A10, "the small picture on the left thigh"),
            ("orange", 516, 1623, 3, 0xB1B0C2, "the triangle and the stroke on the left chest"),
            ("orange", 293, 1580, 3, 0xAAA9BC, "the strokes under the chest pocket"),
            ("orange", 1474, 984, 3, 0xBE5619, "the badge on the left tongue"),
            ("orange", 1451, 146, 3, 0xB14E11, "the badge on the right tongue"),
            ("orange", 31, 1581, 3, 0xCC540F, "the letters on the left hem tab"),
            ("orange", 1908, 179, 3, 0xCB540F, "the letters on the right hem tab"),
            ("purple", 1582, 1058, 3, 0xC1C4D4, "the rest of the check in the left shoe's inner panel"),
            ("purple", 1988, 794, 1, 0xCBCED7, "the rest of the check in the right shoe's outer panel"),
            ("purple", 753, 106, 3, 0xC8CCD5, "the label on the left tongue"),
            ("purple", 51, 76, 3, 0xC5CCD4, "the label on the right tongue"),
            ("purple", 408, 1675, 3, 0x6D5DAC, "the emblem on the left chest"),
            ("hero_75", 523, 488, 3, 0x151515, "the script on the right chest"),
            ("hero_75", 768, 768, 3, 0x141618, "the small emblem on the hood's back"),
            ("hero_75", 435, 741, 3, 0x131416, "the crown on the left chest"),
            ("hero_75", 1136, 1408, 3, 0x14161B, "the letters down the left sleeve"),
            ("hero_75", 676, 950, 3, 0x131516, "the small badge on the right thigh"),
            ("hero_75", 72, 1467, 2, 0x37444A, "the sign on the right strap"),
            ("hero_75", 554, 687, 3, 0x313B42, "the sign on the left strap's end"),
            ("hero_75", 1660, 988, 3, 0x131419, "the spot beside the right strap's end"),
            ("hero_75", 1203, 566, 3, 0x17181C, "the script on the left ankle"),
            ("hero_75", 1427, 1686, 3, 0x242527, "the script inside the left ankle"),
            ("hero_75", 1347, 1546, 3, 0x1A1A1D, "the script inside the right ankle"),
            ("hero_75", 1419, 1295, 3, 0x1B1C20, "the script on the right ankle"),
            ("hero_75", 1873, 1475, 3, 0x303135, "the crown on the left heel"),
            ("hero_75", 1564, 1838, 3, 0x313236, "the crown on the right heel"),
            ("hero_75", 1891, 1527, 3, 0x171B1E, "the label on the left heel"),
            ("hero_75", 1556, 1911, 3, 0x17181A, "the label on the right heel"),
            ("hero_75", 1967, 1988, 3, 0xE1E3E2, "the badge on the left tongue"),
            ("hero_75", 1985, 70, 3, 0xE1E3E2, "the badge on the right tongue"),
            ("hero_75", 1217, 534, 3, 0x161719, "the rest of the check behind the left shoe's outer panel"),
            ("hero_75", 1241, 537, 1, 0xD3D3D3, "the rest of the check in the left shoe's outer panel"),
            ("hero_75", 1411, 1260, 3, 0x15161A, "the rest of the check behind the right shoe's outer panel"),
            ("hero_75", 1290, 1555, 3, 0xCFCFCE, "the rest of the check in the right shoe's inner panel"),
            ("hero_75", 678, 669, 3, 0x9D9EA1, "the emblem under the left sole"),
            ("hero_75", 1737, 1715, 3, 0x9A9EA1, "the emblem under the right sole"),
            ("hero_75", 555, 641, 3, 0x606366, "the letters under the left heel"),
            ("hero_75", 1936, 1170, 3, 0x5E6265, "the letters under the right heel"),
            ("hero_75", 856, 261, 3, 0x141616, "the sign on the mask's front, on his left"),
            ("hero_75", 1677, 644, 3, 0x151618, "the sign on the mask's front, on his right"),
            ("hero_75", 444, 544, 3, 0x151719, "the small signs down the jacket's right front"),
            ("hero_75", 1976, 1846, 3, 0x0C0D0F, "the small emblem inside the right sock"),
            ("hero_75", 836, 639, 1, 0x606264, "the script under the left toe"),
            ("hero_75", 1705, 1875, 2, 0x5F6366, "the script under the right toe"),
            ("cheel", 1763, 951, 3, 0x3C3734, "the row of signs like letters on the left sleeve"),
            ("cheel", 1786, 945, 3, 0x403A38, "the same row, near its end"),
            ("cheel", 1744, 976, 3, 0x423C3C, "the small sign under it"),
            ("cheel", 407, 666, 3, 0x362820, "the white slit in the fold at the poncho's left front"),
            ("cheel", 293, 1243, 3, 0x36281D, "the white slit beside the rolled blanket"),
            ("cheel", 718, 1515, 3, 0x34261E, "the same slit, lower down"),
            ("cheel", 818, 1643, 2, 0x3A3026, "its end at the strap"),
        };

        /// <summary>What lies hidden behind a mark painted over keeps the map's own colour (as Painted).</summary>
        static readonly (string Body, int X, int Y, int Reach, int Colour, string What)[] Kept =
        {
            ("yellow", 1954, 153, 1, 0x201F1B, "the sock behind the left tongue"),
            ("yellow", 2016, 786, 1, 0x24201C, "the sock behind the right tongue"),
            ("yellow", 883, 147, 3, 0x261C00, "the hood behind the left ear cup"),
            ("yellow", 756, 262, 3, 0x221701, "the hood behind the right ear cup"),
            ("orange", 468, 170, 3, 0x0D0200, "the sock behind the left tongue"),
            ("orange", 505, 149, 3, 0x0F0100, "the sock behind the right tongue"),
            ("orange", 179, 1947, 3, 0x000000, "the trousers behind the left hem tab"),
            ("orange", 645, 1737, 3, 0x010000, "the trousers behind the right hem tab"),
            ("hero_75", 1611, 48, 1, 0x525155, "the back of the left tongue's top"),
            ("hero_75", 2025, 1000, 1, 0x7F8485, "the back of the right tongue's top"),
        };

        /// <summary>How far a texel may be from its cloth's colour (0..1, in red, green and blue).</summary>
        const float PaintedNear = 0.08f;
        const float GlowMax = 0.02f;

        /// <summary>The middle of the check that each side panel of NIGHT ALPHA's and VOID PHANTOM's shoes had: the panel's light
        /// grey now (a value and a saturation), 7 texels square.</summary>
        static readonly (string Body, int X, int Y)[] Panels =
        {
            ("hero_75", 1300, 527), ("hero_75", 1374, 1771), ("hero_75", 1280, 1496), ("hero_75", 1338, 1240),
            ("purple", 1567, 813), ("purple", 1570, 1097), ("purple", 1236, 332), ("purple", 1972, 1742),
        };
        const int PanelReach = 3;
        const float PanelValue = 0.68f, PanelSaturation = 0.28f;

        /// <summary>GOLD STRIKE's left thigh and left chest: the cloth's black (x, y, width, height).</summary>
        static readonly RectInt[] Dark = { new RectInt(1366, 1370, 81, 111), new RectInt(1771, 7, 91, 57) };
        const float DarkMax = 0.3f;

        readonly Dictionary<string, Texture2D> maps = new Dictionary<string, Texture2D>(StringComparer.Ordinal);

        [OneTimeTearDown]
        public void LetTheMapsGo()
        {
            foreach (Texture2D t in maps.Values)
                Object.DestroyImmediate(t);
            maps.Clear();
        }

        /// A map's file as a picture (not the imported, packed one).
        Texture2D Map(string file)
        {
            if (!maps.TryGetValue(file, out Texture2D t))
            {
                t = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                maps[file] = t;
                Assert.That(ImageConversion.LoadImage(t, File.ReadAllBytes(Folder + file)), Is.True, file + " reads");
            }
            return t;
        }

        /// The texel x, y from the top left.
        static Color At(Texture2D t, int x, int y) => t.GetPixel(x, t.height - 1 - y);

        static float Brightest(Color c) => Mathf.Max(c.r, Mathf.Max(c.g, c.b));

        static string N(float v) => v.ToString("0.00", CultureInfo.InvariantCulture);

        [Test]
        public void TheClothIsPlainWhereTheMapsHadABrandsMarkLettersOrALogo()
        {
            var bad = new List<string>();
            foreach (var p in Painted)
            {
                float off = Off(p.Body, p.X, p.Y, p.Reach, p.Colour);
                if (off > PaintedNear)
                    bad.Add(p.Body + " at " + p.X + ", " + p.Y + ", once " + p.Was + ": " + N(off) + " from the cloth's colour");
            }
            Assert.That(bad, Is.Empty, string.Join("\n", bad));
            foreach (var b in Bodies)
                Assert.That(Array.Exists(Painted, p => p.Body == b.Body), Is.True, b.Body + "'s marks are listed");
        }

        [Test]
        public void WhatLiesHiddenBehindAMarkIsAsItWas()
        {
            var bad = new List<string>();
            foreach (var p in Kept)
            {
                float off = Off(p.Body, p.X, p.Y, p.Reach, p.Colour);
                if (off > PaintedNear)
                    bad.Add(p.Body + " at " + p.X + ", " + p.Y + ", " + p.What + ": " + N(off) + " from its colour");
            }
            Assert.That(bad, Is.Empty, string.Join("\n", bad));
        }

        /// The farthest any texel of a square (Painted, Kept) of a body's base colour map is from its colour.
        float Off(string body, int x, int y, int reach, int colour)
        {
            Texture2D map = Map(body + "_albedo.jpg");
            Assert.That((map.width, map.height), Is.EqualTo((MapPx, MapPx)), body);
            var want = new Color((colour >> 16) / 255f, (colour >> 8 & 255) / 255f, (colour & 255) / 255f);
            float off = 0f;
            for (int dy = -reach; dy <= reach; dy++)
                for (int dx = -reach; dx <= reach; dx++)
                {
                    Color c = At(map, x + dx, y + dy);
                    off = Mathf.Max(off, Mathf.Max(Mathf.Abs(c.r - want.r), Mathf.Max(Mathf.Abs(c.g - want.g), Mathf.Abs(c.b - want.b))));
                }
            return off;
        }

        [Test]
        public void TheShoesPanelsAreLightAndGoldStrikesPatchesBlack()
        {
            foreach (var p in Panels)
                for (int dy = -PanelReach; dy <= PanelReach; dy++)
                    for (int dx = -PanelReach; dx <= PanelReach; dx++)
                    {
                        Color c = At(Map(p.Body + "_albedo.jpg"), p.X + dx, p.Y + dy);
                        float v = Brightest(c), s = (v - Mathf.Min(c.r, Mathf.Min(c.g, c.b))) / Mathf.Max(v, 0.001f);
                        Assert.That(v >= PanelValue && s <= PanelSaturation, Is.True, p + ": the shoe's side panel is its light grey (" + N(v) + ", " + N(s) + ")");
                    }
            foreach (RectInt r in Dark)
            {
                float brightest = 0f;
                for (int y = r.yMin; y < r.yMax; y++)
                    for (int x = r.xMin; x < r.xMax; x++)
                        brightest = Mathf.Max(brightest, Brightest(At(Map("yellow_albedo.jpg"), x, y)));
                Assert.That(brightest, Is.LessThanOrEqualTo(DarkMax), "GOLD STRIKE's cloth at " + r);
            }
        }

        /// The four press studs of CHEEL's poncho (two at the back, two at the front) are dull metal: white ones looked like
        /// chips out of the cloth.
        [Test]
        public void ThePonchosStudsAreDull()
        {
            foreach (var (x, y) in new[] { (449, 1927), (431, 1292), (536, 55), (78, 1519) })
                for (int dy = -6; dy <= 6; dy++)
                    for (int dx = -6; dx <= 6; dx++)
                        Assert.That(Brightest(At(Map("cheel_albedo.jpg"), x + dx, y + dy)), Is.LessThanOrEqualTo(0.55f), (x + dx) + ", " + (y + dy));
        }

        [Test]
        public void WhatIsPaintedOverDoesNotGlowEither()
        {
            Texture2D glow = Map("hero_75_glow.png");
            Assert.That(MapPx % glow.width, Is.EqualTo(0), "the glow map is the base colour map made smaller");
            int k = MapPx / glow.width, seen = 0;
            foreach (var p in Painted)
            {
                if (p.Body != "hero_75")
                    continue;
                seen++;
                for (int dy = -p.Reach; dy <= p.Reach; dy++)
                    for (int dx = -p.Reach; dx <= p.Reach; dx++)
                        Assert.That(Brightest(At(glow, (p.X + dx) / k, (p.Y + dy) / k)), Is.LessThanOrEqualTo(GlowMax), "a light where once " + p.Was);
            }
            Assert.That(seen, Is.GreaterThan(0));
        }

        /// The model that ships draws that very picture, near and far (one material for all its levels).
        [Test]
        public void TheFightersWearThePaintedMaps()
        {
            var parent = new GameObject("CharacterPaintTests");
            var made = new List<CharacterModel>();
            try
            {
                foreach (var b in Bodies)
                {
                    CharacterModel m = CharacterModel.Create(parent.transform, b.Bundle);
                    made.Add(m);
                    Assert.That(m.BodyKey, Is.EqualTo(b.Body), b.Bundle);
                    Assert.That(m.BodyRenderer.sharedMaterials.Length, Is.EqualTo(1), b.Bundle);
                    Texture worn = m.BodyRenderer.sharedMaterial.GetTexture("_BaseMap");
                    Assert.That(AssetDatabase.GetAssetPath(worn), Is.EqualTo(Folder + b.Body + "_albedo.jpg"), b.Bundle);
                }
            }
            finally
            {
                foreach (CharacterModel m in made)
                    m.ReleaseGraph();
                Object.DestroyImmediate(parent);
            }
        }
    }
}
