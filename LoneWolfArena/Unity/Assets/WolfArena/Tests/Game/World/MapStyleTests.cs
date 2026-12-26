// The maps' look in numbers (MapStyle, the game's own style): what the paints of a row SHOW in the picture. Each paint is
// taken times its picture's mean colour and lit as the world shaders light it (MapLook, their C# twin: the ambient light,
// the fill light, the sun, the frame's tone), on LOW and with the sun's own pass, and measured in CIE Lab: L is the
// lightness (0 black, 100 white), the chroma how loud a colour is (grey 0; over 40 it shouts), the distance of two colours
// how well one is seen on the other. The rules of a bright day in a clean harbour town: the big paints are clear colours (blue,
// brick, orange, white) and none shouts, nothing large is green or teal, the floor is light and grey, boxes and walls stand between
// it and the shade, a fighter stands out from the ground at forty metres by his lightness alone, the enemy's yellow edge is far from
// everything behind it, and the light is one hour of one day: a warm sun, a cool light shade, clear air. The Godot game's row fails
// them (Measure_FindsTheOldPaintsLoud, OldLight_...): that is what the measure is for.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Core.Rules.Map;
using WolfArena.Game.World;

namespace WolfArena.Game.Tests.World
{
    public class MapStyleTests
    {
        /// Over this chroma a small mark shouts.
        const float LOUD = 40f;

        /// The most chroma a paint may show, by how much of a picture it fills: the long walls the least, the one short end wall more, wood
        /// as wood is, and a container or a drum a clear colour that is still no signal (the Godot game's boxes reach 78, its end wall 76).
        static float MostOf(string name, bool wall)
        {
            if (wall)
                return name.Contains("second start") ? 50f : 25f;
            return name.Contains("crate") || name.Contains("pallet") || name.Contains("floor") ? 45f : 60f;
        }
        /// An enemy's edge is at least so far from what is behind him (CIE76).
        const float SEEN = 30f;

        static readonly Dictionary<string, Vector3> means = new Dictionary<string, Vector3>(StringComparer.Ordinal);

        /// The four sides of a box, Unity space.
        static readonly Vector3[] Sides = { Vector3.right, Vector3.left, Vector3.forward, Vector3.back };

        // ---------------------------------------------------------------- what a paint shows

        /// A picture of Resources/Art/Textures: its pixels as in its file, from the bottom row up, and how many a row has.
        static (Color32[] pixels, int width) Picture(string texture)
        {
            var t = new Texture2D(2, 2);
            try
            {
                Assert.IsTrue(t.LoadImage(File.ReadAllBytes(Path.Combine(Application.dataPath,
                    "WolfArena/Resources/Art/Textures/" + texture + ".png"))), texture);
                return (t.GetPixels32(), t.width);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(t);
            }
        }

        /// Its mean colour, sRGB 0..1: of what is not see-through, right of `from` (0 the whole picture, 0.5 its right half).
        static Vector3 Mean(string texture, float from = 0f)
        {
            string id = texture + from.ToString("F2", CultureInfo.InvariantCulture);
            if (means.TryGetValue(id, out Vector3 mean))
                return mean;
            double r = 0, g = 0, b = 0;
            int n = 0;
            (Color32[] px, int width) = Picture(texture);
            for (int i = 0; i < px.Length; i++)
            {
                if (px[i].a < 128 || i % width < from * width)
                    continue;
                r += px[i].r;
                g += px[i].g;
                b += px[i].b;
                n++;
            }
            mean = new Vector3((float)(r / n), (float)(g / n), (float)(b / n)) / 255f;
            means[id] = mean;
            return mean;
        }

        static Vector3 Rgb(Color c) => new Vector3(c.r, c.g, c.b);

        /// What a paint shows `away` metres off on a surface with the normal `n`: WorldLighting.hlsl's diffuse light and
        /// WorldLook.hlsl's frame, by their C# twin, with the map's lights as they are at the level. `wall`: a wall, which
        /// the fill never reaches and the sun where the row says so; `sun`: whether it stands in the sun or in a shadow.
        static Vector3 Shown(MapBuilder map, Vector3 paint, Vector3 n, int level, bool wall = false, bool sun = true, float away = 8f)
        {
            if (MapLook.Level != level || map.Sun.intensity != SunAt(level))
                map.ApplyQuality(level);
            Vector3 albedo = MapLook.SrgbToLinear(paint);
            Vector3 Light(Light l)
            {
                Color c = l.color.linear;
                return new Vector3(c.r, c.g, c.b) * (l.intensity * Mathf.Max(0f, Vector3.Dot(n, -l.transform.forward)));
            }
            Vector3 baseLight = Vector3.Scale(albedo, MapLook.Ambient(n.y, level) + (wall ? Vector3.zero : Light(map.Fill)));
            Vector3 sunLight = sun && (!wall || MapStyle.Current.WallsLit) ? Vector3.Scale(albedo, Light(map.Sun)) : Vector3.zero;
            return MapLook.Post(MapLook.Buffer(baseLight, sunLight, away, level));
        }

        /// The sun's strength at a level.
        static float SunAt(int level) => MapStyle.Current.SunEnergy * (MapLook.SunHasItsOwnPass(level) ? 1f : MapStyle.Current.SunLow);

        /// CIE Lab (D65) of an sRGB colour.
        static Vector3 Lab(Vector3 srgb)
        {
            float r = MapLook.SrgbToLinearExact(srgb.x), g = MapLook.SrgbToLinearExact(srgb.y), b = MapLook.SrgbToLinearExact(srgb.z);
            float F(float v) => v > 0.008856f ? Mathf.Pow(v, 1f / 3f) : 7.787f * v + 16f / 116f;
            float x = F((0.4124564f * r + 0.3575761f * g + 0.1804375f * b) / 0.95047f);
            float y = F(0.2126729f * r + 0.7151522f * g + 0.0721750f * b);
            float z = F((0.0193339f * r + 0.1191920f * g + 0.9503041f * b) / 1.08883f);
            return new Vector3(116f * y - 16f, 500f * (x - y), 200f * (y - z));
        }

        static float Chroma(Vector3 lab) => Mathf.Sqrt(lab.y * lab.y + lab.z * lab.z);

        static string S(float v) => v.ToString("F1", CultureInfo.InvariantCulture);

        /// Every paint of a row with its picture, by what it is painted on: (name, the colour the light falls on, whether
        /// it is a wall, whether it is one of the containers).
        static List<(string name, Vector3 paint, bool wall, bool box)> Paints(MapStyle s)
        {
            Vector3 sheet = Mean("container_paint"), grime = Mean("wall_grime"), wood = Mean("crate_wood"),
                planks = Mean("wood_planks");
            var list = new List<(string, Vector3, bool, bool)>
            {
                ("the blue box", Vector3.Scale(sheet, Rgb(s.BoxBlue)), false, true),
                ("the sky blue box", Vector3.Scale(sheet, Rgb(s.BoxSky)), false, true),
                ("the orange box", Vector3.Scale(sheet, Rgb(s.BoxOrange)), false, true),
                ("the brick box", Vector3.Scale(sheet, Rgb(s.BoxBrick)), false, true),
                ("the white walk-through box", Vector3.Scale(sheet, Rgb(s.BoxOpen)), false, true),
                ("the pale blue walk-through box", Vector3.Scale(sheet, Rgb(s.BoxOpen2)), false, true),
                ("the white box", Vector3.Scale(sheet, Rgb(s.BoxWhite)), false, true),
                ("the lower wall", Vector3.Scale(grime, Rgb(s.WallLower)), true, false),
                ("the upper wall", Vector3.Scale(grime, Rgb(s.WallUpper)), true, false),
                ("the sheets over the doors", Vector3.Scale(grime, Rgb(s.Header)), true, false),
                ("a crate", Vector3.Scale(wood, Rgb(s.Crate)), false, false),
                ("a crate's planks", Vector3.Scale(wood, Rgb(s.CrateDark)), false, false),
                ("a pallet", Vector3.Scale(wood, Rgb(s.Pallet)), false, false),
                ("a container's floor", Vector3.Scale(planks, Rgb(s.WoodFloor)), false, false),
                ("the walk-through container's floor", Vector3.Scale(planks, Rgb(s.WoodOpen)), false, false),
                ("the roof's steel", Rgb(s.Truss), false, false),
                ("the forklift", Rgb(s.Forklift), false, false),
            };
            if (s.MarksArePainted)
                list.Add(("the lower wall at the second start", Vector3.Scale(grime, Rgb(s.WallLower2)), true, false));
            for (int i = 0; i < s.Barrels.Length; i++)
                list.Add(("barrel paint " + i.ToString(CultureInfo.InvariantCulture), Rgb(s.Barrels[i]), false, false));
            return list;
        }

        /// The map built with a row, for its lights and its look; gone when it is disposed.
        sealed class Built : IDisposable
        {
            readonly GameObject parent = new GameObject("MapStyleTests");
            readonly int levelWas = MapLook.Level;
            readonly IDisposable row;
            public readonly MapBuilder Map;

            public Built(MapStyle style)
            {
                row = GodotRow.Use(style);
                Map = new MapBuilder();
                Map.Build(parent.transform);
            }

            public void Dispose()
            {
                Map.Dispose();
                MapLook.SetLevel(levelWas);
                row.Dispose();
                UnityEngine.Object.DestroyImmediate(parent);
            }
        }

        // ---------------------------------------------------------------- the rules

        static List<string> LoudOnes(MapStyle style)
        {
            var loud = new List<string>();
            using (var b = new Built(style))
                foreach ((string name, Vector3 paint, bool wall, bool _) in Paints(style))
                    foreach (int level in new[] { 0, 2 })
                    {
                        float c = Sides.Max(n => Chroma(Lab(Shown(b.Map, paint, n, level, wall))));
                        if (c > MostOf(name, wall))
                            loud.Add(name + " on level " + level + ": chroma " + S(c));
                    }
            return loud;
        }

        /// Nothing the hall is painted with shouts: each paint stays under the chroma its size allows.
        [Test]
        public void NoPaint_Shouts()
        {
            List<string> loud = LoudOnes(MapStyle.Of(MapStyle.CARGO_CAGE));
            Assert.That(loud, Is.Empty, string.Join("\n", loud));
        }

        /// ... and none is a grey veil: the painted containers are clear colours on every side of them, in the shade too, and the white
        /// ones are white.
        [Test]
        public void Boxes_AreClearColoursAndWhite()
        {
            MapStyle style = MapStyle.Of(MapStyle.CARGO_CAGE);
            var problems = new List<string>();
            using (var b = new Built(style))
                foreach ((string name, Vector3 paint, bool wall, bool box) in Paints(style).Where(p => p.box))
                    foreach (int level in new[] { 0, 2 })
                        foreach (Vector3 n in Sides)
                        {
                            Vector3 lab = Lab(Shown(b.Map, paint, n, level, wall));
                            bool white = name.Contains("white"), pale = name.Contains("sky") || name.Contains("pale");
                            float least = white ? 0f : pale ? 10f : 28f, most = white ? 10f : 60f;
                            if (Chroma(lab) < least || Chroma(lab) > most || white && lab.x < 62f)
                                problems.Add(name + " on level " + level + ", side " + n + ": L " + S(lab.x) + ", chroma " + S(Chroma(lab)));
                        }
            Assert.That(problems, Is.Empty, string.Join("\n", problems));
        }

        /// Whether a colour is green or teal (the hue's angle in Lab: yellow 90, green 135, teal 190, sky blue 240) and not nearly grey.
        static bool GreenOrTeal(Vector3 lab)
        {
            float hue = Mathf.Repeat(Mathf.Atan2(lab.z, lab.y) * Mathf.Rad2Deg, 360f);
            return Chroma(lab) > 8f && hue > 105f && hue < 210f;
        }

        /// Nothing large in either hall is green or teal, on any side of it, in the sun or in the shade: green is a thing of the trees
        /// outside, and the game's own teal is kept for one's own side.
        [Test]
        public void NothingLarge_IsGreenOrTeal()
        {
            List<string> Green(MapStyle style)
            {
                var green = new List<string>();
                using (var b = new Built(style))
                {
                    List<(string name, Vector3 paint, bool wall, bool box)> all = Paints(style);
                    all.Add(("the floor", Vector3.Scale(Mean("floor_concrete"), Rgb(style.Floor)), false, false));
                    all.Add(("the ways", Mean("floor_way"), false, false));
                    all.Add(("the doors", Vector3.Scale(Mean("metal_painted"), Rgb(style.Shutter)), false, false));
                    all.Add(("the columns", Rgb(style.Steel), false, false));
                    all.Add(("the frames", Rgb(style.Frame), false, false));
                    all.Add(("the ironwork", Rgb(style.Iron), false, false));
                    all.Add(("the ramps' plate", Vector3.Scale(Mean("diamond_plate"), Rgb(style.RampPlate)), false, false));
                    foreach ((string name, Vector3 paint, bool wall, bool _) in all)
                        foreach (int level in new[] { 0, 2 })
                            foreach (bool sun in new[] { true, false })
                                foreach (Vector3 n in Sides.Append(Vector3.up))
                                {
                                    Vector3 lab = Lab(Shown(b.Map, paint, n, level, wall, sun));
                                    if (GreenOrTeal(lab))
                                        green.Add(name + " on level " + level + ": " + lab.ToString("F1"));
                                }
                }
                return green.Distinct().ToList();
            }
            foreach (int map in new[] { MapStyle.CARGO_CAGE, MapStyle.COACH_SHED })
            {
                List<string> green = Green(MapStyle.Of(map));
                Assert.That(green, Is.Empty, "map " + map + "\n" + string.Join("\n", green));
            }
            Assert.That(Green(GodotRow.Row).Any(g => g.StartsWith("barrel paint 4", StringComparison.Ordinal)), Is.True, "the measure itself: a green barrel");
            foreach (string picture in new[] { "hazard_stripes", "signs", "floor_hatch", "floor_way", "sandbags" })
            {
                Color32[] px = Picture(picture).pixels;
                int seen = px.Count(p => p.a >= 128), teal = px.Count(p => p.a >= 128 && GreenOrTeal(Lab(new Vector3(p.r, p.g, p.b) / 255f)));
                Assert.That((float)teal / seen, Is.LessThan(0.01f), picture + ": the green part");
            }
        }

        /// A fighter is told from what he stands on and before at forty metres, through the hall's air, by his lightness alone: white
        /// cloth lighter, dark cloth and black darker, on every way of drawing and in a full shadow; and no cloth and no skin has the
        /// colour of the place. (On the ground, where he is seen most, the dark ones have half as much room again as before the day was
        /// bright.)
        [Test]
        public void Fighters_StandOutAtFortyMetres()
        {
            var said = new StringBuilder();
            var lost = new List<string>();
            foreach (int map in new[] { MapStyle.CARGO_CAGE, MapStyle.COACH_SHED })
            {
                MapStyle own = MapStyle.Of(map);
                Vector3 grime = Mean("wall_grime");
                using (var b = new Built(own))
                    foreach ((string name, Vector3 paint, Vector3 n, bool wall, float lighter, float darker, float black) in new[]
                    {
                        ("the floor", Vector3.Scale(Mean("floor_concrete"), Rgb(own.Floor)), Vector3.up, false, 18f, 22f, 26f),
                        ("a way", Mean("floor_way"), Vector3.up, false, 11f, 30f, 34f),
                        ("the lower wall", Vector3.Scale(grime, Rgb(own.WallLower)), Vector3.back, true, 14f, 22f, 27f),
                        ("the second start's wall", Vector3.Scale(grime, Rgb(own.WallLower2)), Vector3.back, true, 25f, 12f, 17f),
                        ("a crate", Vector3.Scale(Mean("crate_wood"), Rgb(own.Crate)), Vector3.back, false, 25f, 12f, 16f),
                    })
                        foreach ((int level, bool sun) in new[] { (0, true), (2, true), (2, false) })
                        {
                            Vector3 behind = Lab(Shown(b.Map, paint, n, level, wall, sun, 40f));
                            foreach ((string cloth, string hex) in Clothes)
                            {
                                Vector3 him = Lab(Shown(b.Map, Worn(hex), Vector3.back, level, false, sun, 40f));
                                float by = him.x - behind.x;
                                string what = "map " + map + ", " + cloth + " before " + name + ", level " + level + (sun ? "" : " in a shadow") + ": " + S(by)
                                    + " of lightness, " + S((him - behind).magnitude) + " in all";
                                said.Append(what).Append('\n');
                                bool seen = cloth == "white" ? by >= lighter : cloth == "dark cloth" ? by <= -darker : cloth == "black" ? by <= -black
                                    : (him - behind).magnitude >= 9f;
                                if (!seen)
                                    lost.Add(what);
                            }
                        }
            }
            TestContext.WriteLine(said.ToString());
            Assert.That(lost, Is.Empty, string.Join("\n", lost));
        }

        /// What fighters wear, and their skin.
        static readonly (string cloth, string hex)[] Clothes =
            { ("white", "f2f2f2"), ("marigold", "f0a21c"), ("skin", "b98a68"), ("dark cloth", "3a4146"), ("black", "1a1a1a") };

        /// ... as Character.shader paints it.
        static Vector3 Worn(string hex)
        {
            Assert.That(ColorUtility.TryParseHtmlString("#" + hex, out Color c), Is.True);
            Vector3 worn = CharacterModel.Cloth(MapLook.SrgbToLinear(Rgb(c)));
            return new Vector3(MapLook.LinearToSrgb(worn.x), MapLook.LinearToSrgb(worn.y), MapLook.LinearToSrgb(worn.z));
        }

        /// The floor's lightness on LOW, and with the sun's own pass in the sun and in a shadow.
        static (float low, float sun, float shade) Floor(MapStyle style)
        {
            using (var b = new Built(style))
            {
                Vector3 paint = Vector3.Scale(Mean("floor_concrete"), Rgb(style.Floor));
                return (Lab(Shown(b.Map, paint, Vector3.up, 0)).x, Lab(Shown(b.Map, paint, Vector3.up, 2)).x,
                    Lab(Shown(b.Map, paint, Vector3.up, 2, false, false)).x);
            }
        }

        /// The floor is what a fighter is seen on most: clean light concrete on every level, never glaring (a white or a yellow shirt is
        /// lighter than it), grey and no colour, and a shadow on it is a light shade of it, no hole.
        [Test]
        public void Floor_StaysLight()
        {
            (float low, float sun, float shade) = Floor(MapStyle.Of(MapStyle.CARGO_CAGE));
            Assert.That(low, Is.InRange(64f, 71f), "LOW");
            Assert.That(sun, Is.InRange(72f, 79f), "with the sun's own pass");
            Assert.That(shade, Is.GreaterThanOrEqualTo(48f), "in a shadow");
            using (var b = new Built(MapStyle.Of(MapStyle.CARGO_CAGE)))
                foreach (int level in new[] { 0, 2 })
                    Assert.That(Chroma(Lab(Shown(b.Map, Vector3.Scale(Mean("floor_concrete"), Rgb(MapStyle.Current.Floor)), Vector3.up, level))), Is.LessThan(4f), "grey on level " + level);
        }

        /// What a white card on the floor shows (Lab) on LOW and with the sun's own pass, in the sun.
        static (Vector3 low, Vector3 sun) White(MapStyle style)
        {
            using (var b = new Built(style))
                return (Lab(Shown(b.Map, Vector3.one * 0.7f, Vector3.up, 0)), Lab(Shown(b.Map, Vector3.one * 0.7f, Vector3.up, 2)));
        }

        /// COACH SHED has a light and an air of its own: a little darker and clearly warmer than the first hall's, on every way of
        /// drawing; no other value of its row is another one than the first hall's, but for its doors, which are a paler blue.
        [Test]
        public void CoachShed_IsWarmerAndALittleDarkerThanTheFirstHall()
        {
            MapStyle first = MapStyle.Of(MapStyle.CARGO_CAGE), shed = MapStyle.Of(MapStyle.COACH_SHED);
            Assert.That(shed, Is.Not.SameAs(first));
            Assert.That(MapStyle.COACH_SHED, Is.EqualTo(Maps.CoachShed));
            (Vector3 low, Vector3 sun) a = White(first), b = White(shed);
            string seen = "first hall LOW " + a.low.ToString("F1") + ", sun " + a.sun.ToString("F1") + "; COACH SHED LOW " + b.low.ToString("F1") + ", sun "
                + b.sun.ToString("F1") + " (L, a, b)";
            TestContext.WriteLine(seen);
            Assert.That(a.low.x - b.low.x, Is.InRange(1f, 6f), "darker on LOW: " + seen);
            Assert.That(a.sun.x - b.sun.x, Is.InRange(1f, 6f), "darker with the sun's own pass: " + seen);
            Assert.That(b.low.z - a.low.z, Is.InRange(2f, 12f), "warmer on LOW: " + seen);
            Assert.That(b.sun.z - a.sun.z, Is.InRange(2f, 12f), "warmer with the sun's own pass: " + seen);
            var light = new HashSet<string>(StringComparer.Ordinal) { "SunDegrees", "SunColor", "SunEnergy", "FillDegrees", "FillColor", "FillEnergy",
                "Sky", "Haze", "HazeMost", "WindowLight", "Shutter", "SkyTop", "SkyHorizon", "GroundHorizon", "GroundBottom" };
            foreach (System.Reflection.FieldInfo f in typeof(MapStyle).GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance))
                if (!light.Contains(f.Name))
                    Assert.That(f.GetValue(shed), Is.EqualTo(f.GetValue(first)), f.Name);
        }

        /// The containers and the walls stand between the light floor and the shade: over all of them, and on both ways of
        /// drawing, L 58 to 70 (a bright day: they were 45 to 60 in the rain), and none of the paints far out of it.
        [Test]
        public void BoxesAndWalls_StandBetweenTheFloorAndTheShade()
        {
            MapStyle style = MapStyle.Of(MapStyle.CARGO_CAGE);
            var problems = new List<string>();
            using (var b = new Built(style))
            {
                float Mid(Vector3 paint, bool wall) => new[] { 0, 2 }.Average(level =>
                    Sides.Average(n => Lab(Shown(b.Map, paint, n, level, wall)).x));
                var boxes = new List<float>();
                foreach ((string name, Vector3 paint, bool wall, bool box) in Paints(style))
                {
                    if (!box && !wall)
                        continue;
                    float l = Mid(paint, wall);
                    if (box)
                        boxes.Add(l);
                    if (l < 45f || l > 80f)
                        problems.Add(name + ": L " + S(l));
                }
                float mean = boxes.Average();
                if (mean < 58f || mean > 70f)
                    problems.Add("the containers together: L " + S(mean));
            }
            Assert.That(problems, Is.Empty, string.Join("\n", problems));
        }

        static List<string> HidingPlaces(MapStyle style, Color line)
        {
            var near = new List<string>();
            using (var b = new Built(style))
            {
                Vector3 edge = Lab(MapLook.Display(MapLook.SrgbToLinear(new Vector3(line.r, line.g, line.b))));
                foreach ((string name, Vector3 paint, bool wall, bool _) in Paints(style))
                    foreach (int level in new[] { 0, 2 })
                    {
                        float d = Sides.Min(n => (Lab(Shown(b.Map, paint, n, level, wall)) - edge).magnitude);
                        if (d < SEEN)
                            near.Add(name + " on level " + level + ": " + S(d) + " from the enemy's edge");
                    }
            }
            return near;
        }

        /// The line round an enemy is seen in front of everything: at least 30 steps of colour from each paint.
        [Test]
        public void EnemyEdge_IsFarFromEveryPaint()
        {
            List<string> near = HidingPlaces(MapStyle.Of(MapStyle.CARGO_CAGE), CharacterModel.OUTLINE_COLOR);
            Assert.That(near, Is.Empty, string.Join("\n", near));
        }

        /// The picture's depth (MapStyle.Depth) makes the dark parts dark and hides nobody: what a fighter wears (white cloth, marigold,
        /// skin, dark cloth and black, as Character.shader paints it) is as far from the floor, the lower wall and a crate as it was
        /// without the depth, within a twentieth on LOW and in the sun and within a tenth in a full shadow.
        [Test]
        public void Depth_HidesNobody()
        {
            MapStyle own = MapStyle.Of(MapStyle.CARGO_CAGE);
            var flat = new MapStyle();
            foreach (System.Reflection.FieldInfo f in typeof(MapStyle).GetFields())
                if (!f.IsStatic && !f.IsLiteral)
                    f.SetValue(flat, f.GetValue(own));
            flat.Depth = 0f;
            flat.Saturation = 1.05f;
            var said = new StringBuilder();
            var worse = new List<string>();
            using (var b = new Built(own))
                foreach ((string cloth, string hex) in Clothes)
                {
                    Vector3 worn = Worn(hex);
                    foreach ((string name, Vector3 paint, Vector3 n, bool wall) in new[]
                    {
                        ("the floor", Vector3.Scale(Mean("floor_concrete"), Rgb(own.Floor)), Vector3.up, false),
                        ("the lower wall", Vector3.Scale(Mean("wall_grime"), Rgb(own.WallLower)), Vector3.back, true),
                        ("a crate", Vector3.Scale(Mean("crate_wood"), Rgb(own.Crate)), Vector3.back, false),
                    })
                        foreach ((int level, bool sun) in new[] { (0, true), (2, true), (2, false) })
                        {
                            float Away(MapStyle row)
                            {
                                using (GodotRow.Use(row))
                                    return (Lab(Shown(b.Map, worn, Vector3.back, level, false, sun)) - Lab(Shown(b.Map, paint, n, level, wall, sun))).magnitude;
                            }
                            float now = Away(own), before = Away(flat);
                            string what = cloth + " before " + name + ", level " + level + (sun ? "" : " in a shadow") + ": " + S(before) + " to " + S(now);
                            said.Append(what).Append('\n');
                            if (now < before * (sun ? 0.95f : 0.9f))
                                worse.Add(what);
                        }
                }
            TestContext.WriteLine(said.ToString());
            Assert.That(worse, Is.Empty, string.Join("\n", worse));
        }

        /// The measure itself: the Godot game's paints do shout, and a red box hides a red line.
        [Test]
        public void Measure_FindsTheOldPaintsLoud()
        {
            List<string> loud = LoudOnes(GodotRow.Row);
            Assert.That(loud.Count(l => l.Contains(" box ")), Is.GreaterThanOrEqualTo(6), string.Join("\n", loud));
            Assert.That(loud.Any(l => l.StartsWith("the lower wall", StringComparison.Ordinal)), Is.True, "the orange wall");
            GColor red = SaveTables.OUTLINE_COLORS[0];
            Assert.That(HidingPlaces(GodotRow.Row, new Color(red.r, red.g, red.b)).Any(l => l.StartsWith("the brick box", StringComparison.Ordinal)), Is.True,
                "the red box");
        }

        // ---------------------------------------------------------------- the boards, the plates, the crates and the closed starts

        /// The gauge boards, the enamel plates and the frames on the floor: nothing on them is yellow, and what shouts is a small part of
        /// each: the danger mark's vermilion on the boards, and on the plates the one brick plate among the blue and the white ones.
        [Test]
        public void BoardsAndPlates_AreQuiet()
        {
            foreach (string name in new[] { "hazard_stripes", "signs", "floor_hatch" })
            {
                int seen = 0, loud = 0, yellow = 0;
                Color32[] px = Picture(name).pixels;
                for (int i = 0; i < px.Length; i += 3)
                {
                    if (px[i].a < 128)
                        continue;
                    seen++;
                    Vector3 lab = Lab(new Vector3(px[i].r, px[i].g, px[i].b) / 255f);
                    if (Chroma(lab) <= LOUD)
                        continue;
                    loud++;
                    float hue = Mathf.Atan2(lab.z, lab.y) * Mathf.Rad2Deg;
                    if (hue > 60f && hue < 115f)
                        yellow++;
                }
                Assert.That(yellow, Is.Zero, name + ": yellow pixels");
                Assert.That((float)loud / seen, Is.LessThan(name == "signs" ? 0.13f : 0.05f), name + ": the part that shouts");
            }
        }

        /// The boards' dark blocks stand upright, none is slanted: a row of pixels through their upper part and one 16 lower
        /// (6 cm) are dark at the same places.
        [Test]
        public void GaugeBoards_HaveUprightMarks()
        {
            (Color32[] px, int width) = Picture("hazard_stripes");
            int height = px.Length / width, same = 0, dark = 0;
            bool Dark(int x, int fromTop)
            {
                Color32 p = px[(height - 1 - fromTop) * width + x];
                return p.r + p.g + p.b < 300;
            }
            for (int x = 0; x < width; x++)
            {
                if (Dark(x, 4) == Dark(x, 20))
                    same++;
                if (Dark(x, 4))
                    dark++;
            }
            Assert.That((float)dark / width, Is.InRange(0.4f, 0.6f), "half of the edge is blocks");
            Assert.That((float)same / width, Is.GreaterThan(0.93f), "upright");
        }

        /// The boards have numbers, so none of them may stand the wrong way round: the one over a start's mouth, seen from inside
        /// and from the hall, and the one on the floor, seen from where a player starts.
        [Test]
        public void GaugeBoards_CanBeRead()
        {
            using (var b = new Built(MapStyle.Of(MapStyle.CARGO_CAGE)))
            {
                int read = 0;
                foreach (string batch in new[] { "shell", "floor" })
                {
                    MeshRenderer r = b.Map.Batches[batch];
                    Mesh mesh = r.GetComponent<MeshFilter>().sharedMesh;
                    Vector3[] at = mesh.vertices, normals = mesh.normals;
                    Vector2[] uv = mesh.uv;
                    for (int sub = 0; sub < mesh.subMeshCount; sub++)
                    {
                        Material m = r.sharedMaterials[sub];
                        if (m.GetTexture("_BaseMap") == null || m.GetTexture("_BaseMap").name != "hazard_stripes")
                            continue;
                        Vector2 st = m.GetTextureScale("_BaseMap");
                        int[] t = mesh.GetTriangles(sub);
                        for (int i = 0; i + 2 < t.Length; i += 3)
                        {
                            Vector3 middle = (at[t[i]] + at[t[i + 1]] + at[t[i + 2]]) / 3f, n = normals[t[i]];
                            // who looks at it: before an upright one; for one on the floor, in the start behind it (Unity space)
                            bool upright = Mathf.Abs(n.y) < 0.5f;
                            if (!upright && (batch == "shell" || Mathf.Abs(middle.x) < 20f))
                                continue;              // (the beam's top and underside; the foot of a ramp)
                            Vector3 looks = upright ? -n : new Vector3(-Mathf.Sign(middle.x), 0f, 0f);
                            Vector3 right = Vector3.Cross(Vector3.up, looks), up = upright ? Vector3.up : looks;
                            // the picture's own right and up, from the triangle's corners
                            Vector3 e1 = at[t[i + 1]] - at[t[i]], e2 = at[t[i + 2]] - at[t[i]];
                            Vector2 d1 = Vector2.Scale(uv[t[i + 1]] - uv[t[i]], st), d2 = Vector2.Scale(uv[t[i + 2]] - uv[t[i]], st);
                            float det = d1.x * d2.y - d2.x * d1.y;
                            Vector3 alongU = (e1 * d2.y - e2 * d1.y) / det, alongV = (e2 * d1.x - e1 * d2.x) / det;
                            Assert.That(Vector3.Dot(alongU, right), Is.GreaterThan(0f), batch + " at " + middle + ": from left to right");
                            Assert.That(Vector3.Dot(alongV, up), Is.GreaterThan(0f), batch + " at " + middle + ": not upside down");
                            read++;
                        }
                    }
                }
                Assert.AreEqual(2 * (4 + 1) * 2, read, "two starts: a beam's four sides and a board on the floor, two triangles each");
            }
        }

        /// LOW leaves the small detail on the roof and the walls out, never the signs: they say whose start it is and where the way
        /// out is.
        [Test]
        public void OnLow_TheSignsStayAndOnlyTheSmallDetailGoes()
        {
            Assert.That(MapStyle.Of(MapStyle.CARGO_CAGE).SignsOnLow && MapStyle.Of(MapStyle.COACH_SHED).SignsOnLow && !GodotRow.Row.SignsOnLow,
                Is.True, "ours alone");
            using (var b = new Built(MapStyle.Of(MapStyle.CARGO_CAGE)))
                foreach (int level in new[] { 0, 1, 3, 0 })
                {
                    b.Map.ApplyQuality(level);
                    Assert.That(b.Map.Batches["signs"].gameObject.activeInHierarchy, Is.True, "the signs on level " + level);
                    foreach (string detail in new[] { "roof_detail", "wall_detail" })
                        Assert.That(b.Map.Batches[detail].gameObject.activeInHierarchy, Is.EqualTo(level > 0), detail + " on level " + level);
                }
        }

        /// The hall's number is painted on both shutters and on both long walls, upright and the right way round for who stands
        /// before it, just in front of the metal and clear of the containers' tops; it is navy, seen well on both, on LOW too,
        /// and it is drawn with the floor's marks: the map has no renderer and no material more than without it.
        [Test]
        public void HallsNumber_IsPaintedOnTheShuttersAndTheWalls()
        {
            MapStyle own = MapStyle.Of(MapStyle.CARGO_CAGE);
            Assert.That(own.NumberPaint.HasValue && !GodotRow.Row.NumberPaint.HasValue, Is.True, "ours alone");
            (int renderers, int materials) Drawn(MapBuilder map)
            {
                MeshRenderer[] all = map.Root.GetComponentsInChildren<MeshRenderer>(true);
                return (all.Length, all.Sum(r => r.sharedMaterials.Length));
            }
            var bare = new MapStyle();
            foreach (System.Reflection.FieldInfo f in typeof(MapStyle).GetFields())
                if (!f.IsStatic && !f.IsLiteral)
                    f.SetValue(bare, f.GetValue(own));
            bare.NumberPaint = null;
            (int, int) without;
            using (var b = new Built(bare))
            {
                without = Drawn(b.Map);
                Material frame = b.Map.Batches["floor"].sharedMaterials.First(m => m.name == "hatch");
                Assert.That(frame.GetTextureScale("_BaseMap"), Is.EqualTo(new Vector2(0.5f, 1f)), "a map without a number has the frame alone on its floor");
            }
            using (var b = new Built(own))
            {
                Assert.That(Drawn(b.Map), Is.EqualTo(without), "renderers and their materials");
                b.Map.ApplyQuality(0);
                MeshRenderer floor = b.Map.Batches["floor"];
                Assert.That(floor.gameObject.activeInHierarchy, Is.True, "on LOW");
                Mesh mesh = floor.GetComponent<MeshFilter>().sharedMesh;
                int marks = Array.FindIndex(floor.sharedMaterials, m => m.name == "hatch");
                Vector3[] at = mesh.vertices;
                Vector2[] uv = mesh.uv;
                Color[] paint = mesh.colors;
                int[] t = mesh.GetTriangles(marks);
                var places = new List<Vector3>();
                for (int i = 0; i + 5 < t.Length; i += 6)
                {
                    int[] quad = t.Skip(i).Take(6).ToArray();
                    Vector3 size = quad.Select(k => at[k]).Aggregate(Vector3.Max) - quad.Select(k => at[k]).Aggregate(Vector3.Min);
                    Vector3 middle = quad.Aggregate(Vector3.zero, (sum, k) => sum + at[k]) / 6f;       // (each corner of the diagonal twice)
                    if (OnARamp(uv, quad))
                        continue;                                            // (Ramps_AreLightPlateWithBarsAndALineOnEachSide)
                    if (size.y < 0.1f)
                    {
                        Assert.That(quad.All(k => paint[k] == Color.white && uv[k].x <= 1f), Is.True, "a frame on the floor, as it was, at " + middle);
                        continue;
                    }
                    places.Add(middle);
                    Assert.That(Mathf.Abs(size.x - size.y), Is.LessThan(1e-3f), "as wide as high");
                    Assert.That(middle.y - size.y / 2f, Is.GreaterThan(2.6f), "its foot is over the containers' tops");
                    Assert.That(middle.y + size.y / 2f, Is.LessThan(Mathf.Abs(Mathf.Abs(middle.x) - 6f) < 0.1f ? 5f : 6f),
                        "its head: on the shutter under the door's beam, " + middle);
                    Assert.That(15f - Mathf.Abs(middle.z), Is.InRange(0.09f, 0.16f), "in front of the wall's metal, " + middle);
                    // who stands in the hall and looks at it (Unity space: his right is up x towards him, turned)
                    Vector3 right = Vector3.Cross(Vector3.up, new Vector3(0f, 0f, Mathf.Sign(middle.z)));
                    foreach (int k in quad)
                    {
                        Assert.That(uv[k].x > 1.5f, Is.EqualTo(Vector3.Dot(at[k] - middle, right) > 0f), "the picture's right half, the right way round");
                        Assert.That(uv[k].y > 0.5f, Is.EqualTo(at[k].y > middle.y), "upright");
                        Assert.That((Rgb(paint[k]) - Rgb(own.NumberPaint.Value)).magnitude, Is.LessThan(0.01f), "its paint");
                    }
                }
                Assert.That(places.Count, Is.EqualTo(4), string.Join(" ", places));
                foreach (Vector3 p in places)
                    Assert.That(places.Any(q => (q + p - Vector3.up * 2f * p.y).magnitude < 1e-3f), Is.True, "the same for both sides: " + p);

                // seen: the paint against the shutter and the wall behind it, on LOW and with the sun's own pass
                Vector3 number = Vector3.Scale(Mean("floor_hatch", 0.5f), Rgb(own.NumberPaint.Value));
                foreach ((string name, Vector3 behind, bool wall) in new[]
                {
                    ("the shutter", Vector3.Scale(Mean("metal_painted"), Rgb(MapMaterials.Def("shutter").Albedo)), false),
                    ("the upper wall", Vector3.Scale(Mean("wall_grime"), Rgb(own.WallUpper)), true),
                })
                    foreach (int level in new[] { 0, 2 })
                        foreach (Vector3 n in new[] { Vector3.forward, Vector3.back })
                        {
                            Vector3 a = Lab(Shown(b.Map, number, n, level)), c = Lab(Shown(b.Map, behind, n, level, wall));
                            Assert.That((a - c).magnitude, Is.GreaterThan(30f), name + " on level " + level);
                            Assert.That(Chroma(a), Is.LessThan(48f), "navy, no signal");
                        }
            }
        }

        // whether this quad of the floor's marks is painted on a ramp: its corners lie together inside the number's stroke, where the
        // picture is nothing but paint
        static bool OnARamp(Vector2[] uv, int[] quad) => quad.All(k => Mathf.Abs(uv[k].x - 1.633f) < 0.02f && Mathf.Abs(uv[k].y - uv[quad[0]].y) < 0.02f);

        /// How bright a colour looks (sRGB in, 0..255).
        static float Bright(Vector3 srgb) => (0.299f * srgb.x + 0.587f * srgb.y + 0.114f * srgb.z) * 255f;

        /// A crate is a light frame round a darker panel, not a wall of planks: one sees where a stack ends and the next one begins, on
        /// every side of it, on LOW and with the sun's own pass.
        [Test]
        public void Crates_AreALightFrameRoundADarkerPanel()
        {
            MapStyle own = MapStyle.Of(MapStyle.CARGO_CAGE);
            using (var b = new Built(own))
            {
                Vector3 wood = Mean("crate_wood");
                var said = new StringBuilder();
                float least = float.MaxValue, lit = float.MaxValue;
                foreach (int level in new[] { 0, 2 })
                {
                    float best = 0f;
                    foreach (Vector3 n in new[] { Vector3.left, Vector3.right, Vector3.forward, Vector3.back })
                    {
                        float frame = Bright(Shown(b.Map, Vector3.Scale(wood, Rgb(own.Crate)), n, level));
                        float panel = Bright(Shown(b.Map, Vector3.Scale(wood, Rgb(own.CrateDark)), n, level));
                        said.Append(" level " + level + " " + n + ": " + frame.ToString("F0", CultureInfo.InvariantCulture) + " and "
                            + panel.ToString("F0", CultureInfo.InvariantCulture) + ";");
                        least = Mathf.Min(least, frame - panel);
                        best = Mathf.Max(best, frame - panel);
                    }
                    lit = Mathf.Min(lit, best);
                }
                TestContext.WriteLine("frame and panel:" + said);
                Assert.That(lit, Is.GreaterThanOrEqualTo(45f), "on the side the light falls on:" + said);
                Assert.That(least, Is.GreaterThanOrEqualTo(35f), "on every side:" + said);
            }
        }

        /// A ramp is a light steel plate with a big, shallow pattern, six blue bars across it and a marigold line along each
        /// side, a centimetre over the plate and inside it: one sees from anywhere that it is a way up. The paint is drawn with the
        /// floor's marks: no renderer and no material more; and what one walks on is as it was.
        [Test]
        public void Ramps_AreLightPlateWithBarsAndALineOnEachSide()
        {
            MapStyle own = MapStyle.Of(MapStyle.CARGO_CAGE);
            Assert.That(own.RampTread.HasValue && own.RampLine.HasValue && !GodotRow.Row.RampTread.HasValue && !GodotRow.Row.RampLine.HasValue,
                Is.True, "ours alone");
            Assert.That((Vector3.Scale(Mean("diamond_plate"), Rgb(own.RampPlate)) - Rgb(new Color32(0xae, 0xba, 0xc5, 255))).magnitude,
                Is.LessThan(0.02f), "the plate is light steel");
            Vector3 cream = Mean("floor_hatch", 0.5f);
            Assert.That((Vector3.Scale(cream, Rgb(own.RampTread.Value)) - Rgb(new Color32(0x35, 0x63, 0x9d, 255))).magnitude, Is.LessThan(0.02f), "the bars are blue");
            Vector3 line = Vector3.Scale(cream, Rgb(own.RampLine.Value));
            Assert.That(line.x > line.y && line.y > 3f * line.z, Is.True, "the lines are marigold: " + line);
            (int renderers, int materials, int colliders) Has(MapStyle row)
            {
                using (var b = new Built(row))
                {
                    MeshRenderer[] all = b.Map.Root.GetComponentsInChildren<MeshRenderer>(true);
                    return (all.Length, all.Sum(r => r.sharedMaterials.Length), b.Map.Root.GetComponentsInChildren<Collider>(true).Length);
                }
            }
            var bare = new MapStyle();
            foreach (System.Reflection.FieldInfo f in typeof(MapStyle).GetFields())
                if (!f.IsStatic && !f.IsLiteral)
                    f.SetValue(bare, f.GetValue(own));
            bare.RampTread = bare.RampLine = null;
            Assert.That(Has(own), Is.EqualTo(Has(bare)), "renderers, their materials, colliders");
            using (var b = new Built(own))
            {
                Mesh plates = b.Map.Batches["ramps"].GetComponent<MeshFilter>().sharedMesh;
                int plate = Array.FindIndex(b.Map.Batches["ramps"].sharedMaterials, m => m.name == "diamond");
                Vector3[] on = plates.vertices;
                int[] p = plates.GetTriangles(plate);
                MeshRenderer floor = b.Map.Batches["floor"];
                Mesh mesh = floor.GetComponent<MeshFilter>().sharedMesh;
                Vector3[] at = mesh.vertices;
                Vector2[] uv = mesh.uv;
                Color[] paint = mesh.colors;
                int[] t = mesh.GetTriangles(Array.FindIndex(floor.sharedMaterials, m => m.name == "hatch"));
                int ramps = 0;
                for (int r = 0; r + 5 < p.Length; r += 6)
                {
                    Vector3[] deck = p.Skip(r).Take(6).Select(k => on[k]).ToArray();
                    Vector3 middle = deck.Aggregate(Vector3.zero, (sum, v) => sum + v) / 6f, n = Vector3.Cross(deck[1] - deck[0], deck[2] - deck[0]).normalized;
                    n *= Mathf.Sign(n.y);
                    Vector3 across = Vector3.Cross(Vector3.up, n).normalized, up = Vector3.Cross(n, across).normalized;
                    float half = deck.Max(v => Mathf.Abs(Vector3.Dot(v - middle, across))), reach = deck.Max(v => Mathf.Abs(Vector3.Dot(v - middle, up)));
                    int bars = 0, lines = 0;
                    for (int i = 0; i + 5 < t.Length; i += 6)
                    {
                        int[] quad = t.Skip(i).Take(6).ToArray();
                        Vector3 c = quad.Aggregate(Vector3.zero, (sum, k) => sum + at[k]) / 6f - middle;
                        if (!OnARamp(uv, quad) || Mathf.Abs(Vector3.Dot(c, across)) > half || Mathf.Abs(Vector3.Dot(c, up)) > reach || Mathf.Abs(Vector3.Dot(c, n)) > 0.5f)
                            continue;
                        foreach (int k in quad)
                        {
                            Vector3 v = at[k] - middle;
                            Assert.That(Vector3.Dot(v, n), Is.EqualTo(0.01f).Within(1e-3f), "a centimetre over the plate");
                            Assert.That(Mathf.Abs(Vector3.Dot(v, across)), Is.LessThan(half), "inside its sides");
                            Assert.That(Mathf.Abs(Vector3.Dot(v, up)), Is.LessThan(reach + 1e-3f), "inside its ends");
                        }
                        bool bar = (Rgb(paint[quad[0]]) - Rgb(own.RampTread.Value)).magnitude < 0.01f;
                        Assert.That(bar || (Rgb(paint[quad[0]]) - Rgb(own.RampLine.Value)).magnitude < 0.01f, Is.True, "its paint " + paint[quad[0]]);
                        bars += bar ? 1 : 0;
                        lines += bar ? 0 : 1;
                    }
                    Assert.That((bars, lines), Is.EqualTo((6, 2)), "the ramp at " + middle);
                    ramps++;
                }
                Assert.That(ramps, Is.EqualTo(2), "one for each half of the hall");
                // seen: the line and the bars against the plate, on LOW and with the sun's own pass
                foreach (int level in new[] { 0, 2 })
                {
                    Vector3 steel = Lab(Shown(b.Map, Vector3.Scale(Mean("diamond_plate"), Rgb(own.RampPlate)), Vector3.up, level));
                    Assert.That((Lab(Shown(b.Map, line, Vector3.up, level)) - steel).magnitude, Is.GreaterThan(30f), "the line on level " + level);
                    Assert.That((Lab(Shown(b.Map, Vector3.Scale(cream, Rgb(own.RampTread.Value)), Vector3.up, level)) - steel).magnitude, Is.GreaterThan(30f),
                        "a bar on level " + level);
                }
            }
        }

        /// Over the middle of our hall hangs a crane: one mesh in one paint, there on LOW too, looks alone, and so high that who stands on one
        /// container's roof sees who stands on the other's.
        [Test]
        public void Crane_HangsOverTheHallAndHidesNobody()
        {
            int bodies;
            using (var b = new Built(GodotRow.Row))
            {
                Assert.That(b.Map.Batches.ContainsKey("crane"), Is.False, "ours alone");
                bodies = b.Map.Root.GetComponentsInChildren<Collider>(true).Length;
            }
            using (var b = new Built(MapStyle.Of(MapStyle.CARGO_CAGE)))
            {
                Assert.That(b.Map.Root.GetComponentsInChildren<Collider>(true).Length, Is.EqualTo(bodies), "nothing one can walk into or shoot at");
                b.Map.ApplyQuality(0);
                MeshRenderer crane = b.Map.Batches["crane"];
                Assert.That(crane.gameObject.activeInHierarchy, Is.True, "on LOW");
                Assert.That(crane.sharedMaterials.Length, Is.EqualTo(1), "one draw call");
                Assert.That(crane.gameObject.layer, Is.EqualTo(Layers.Roof), "the small map does not show it");
                Assert.That(crane.shadowCastingMode, Is.EqualTo(UnityEngine.Rendering.ShadowCastingMode.Off), "no shadow of its own");
                Mesh mesh = crane.GetComponent<MeshFilter>().sharedMesh;
                TestContext.WriteLine(mesh.triangles.Length / 3 + " triangles, " + mesh.bounds.min.ToString("F2") + " to " + mesh.bounds.max.ToString("F2"));
                Assert.That(mesh.triangles.Length / 3, Is.LessThanOrEqualTo(500));
                Assert.That(mesh.bounds.min.y, Is.GreaterThan((float)MapBuilder.C_H + 2.2f), "over the head of who stands on a container");
                Assert.That(mesh.bounds.max.y, Is.LessThan((float)MapBuilder.WALL_H), "under the trusses");
                Assert.That(Mathf.Max(mesh.bounds.max.z, -mesh.bounds.min.z), Is.LessThan((float)MapBuilder.HZ - 0.45f), "before the columns");
                Vector3[] at = mesh.vertices;
                Color[] paint = mesh.colors;
                Assert.That(paint.Length, Is.EqualTo(at.Length), "its colours are its corners'");
                Assert.That(at.Where((v, i) => Mathf.Abs(v.x) < 0.3f && v.y > 7.5f).Any(), Is.True, "the beam lies across the middle");
                foreach (GodotXform lamp in b.Map.Kit.FindSet("lamps").Xforms)
                {
                    Vector3 l = GodotVec.ToUnity(lamp.Origin);
                    Assert.That(at.Any(v => Mathf.Abs(v.x - l.x) < 0.75f && Mathf.Abs(v.z - l.z) < 0.2f && v.y > l.y - 1.3f), Is.False, "not in the lamp at " + l);
                }
            }
        }

        /// Old painted ways lead round the containers of our hall and before both starts, the same for both sides: sky blue, seen on the
        /// floor at a glance and quiet, the bare floor in their holes; and the dark round boxes and under feet lies on them.
        [Test]
        public void Ways_ArePaintedOnTheFloorUnderTheShade()
        {
            using (var b = new Built(GodotRow.Row))
                Assert.That(b.Map.Batches["floor"].sharedMaterials.Any(m => m.name == MapMaterials.WAY), Is.False, "ours alone");
            MapStyle own = MapStyle.Of(MapStyle.CARGO_CAGE);
            using (var b = new Built(own))
            {
                MeshRenderer floor = b.Map.Batches["floor"];
                int way = Array.FindIndex(floor.sharedMaterials, m => m.name == MapMaterials.WAY);
                Material paint = floor.sharedMaterials[way];
                Assert.That(paint.renderQueue, Is.GreaterThan((int)UnityEngine.Rendering.RenderQueue.GeometryLast), "after all that is solid");
                Assert.That(paint.renderQueue, Is.LessThan(floor.sharedMaterials.First(m => m.name == "decals").renderQueue), "under the dark round the boxes");
                Assert.That(paint.renderQueue, Is.LessThan(Effects.ShadeMat().renderQueue), "under the dark under feet");
                Assert.That(paint.GetFloat("_ZWrite"), Is.Zero, "nothing that lies on the floor is hidden by it");
                Mesh mesh = floor.GetComponent<MeshFilter>().sharedMesh;
                Vector3[] at = mesh.vertices;
                int[] t = mesh.GetTriangles(way);
                Assert.That(t.Length / 3, Is.InRange(20, 60));
                double area = 0.0;
                for (int i = 0; i < t.Length; i += 3)
                {
                    Vector3 up = Vector3.Cross(at[t[i + 1]] - at[t[i]], at[t[i + 2]] - at[t[i]]);
                    Assert.That(up.y, Is.GreaterThan(0f), "seen from above");
                    area += up.magnitude * 0.5;
                }
                Assert.That(area / MapBuilder.WAY_WIDE, Is.InRange(90.0, 110.0), "metres of way");
                foreach (Vector3 v in t.Select(k => at[k]))
                {
                    Assert.That(v.y, Is.EqualTo((float)MapBuilder.WAY_Y).Within(1e-4f), "on the floor at " + v);
                    Assert.That(Mathf.Abs(v.x) <= MapBuilder.HX - 0.4 && Mathf.Abs(v.z) <= 7.4f, Is.True, "inside the hall at " + v);
                    Assert.That(Mathf.Abs(v.x) < 18f && Mathf.Abs(v.z) < 5.4f, Is.False, "round the containers, not under them, at " + v);
                    Assert.That(t.Any(k => (at[k] + v - Vector3.up * 2f * v.y).magnitude < 1e-3f), Is.True, "the same for both sides: " + v);
                }
                Vector3 blue = Mean("floor_way"), ground = Vector3.Scale(Mean("floor_concrete"), Rgb(own.Floor));
                Assert.That((blue - Rgb(own.BoxSky)).magnitude, Is.LessThan(0.1f), "the sky blue box's " + blue);
                (Color32[] px, int _) = Picture("floor_way");
                Assert.That(px.Count(p => p.a < 60) / (double)px.Length, Is.InRange(0.04, 0.25), "worn through here and there");
                foreach (int level in new[] { 0, 2 })
                {
                    Vector3 on = Lab(Shown(b.Map, blue, Vector3.up, level)), beside = Lab(Shown(b.Map, ground, Vector3.up, level));
                    TestContext.WriteLine("level " + level + ": way " + on.ToString("F1") + ", floor " + beside.ToString("F1"));
                    Assert.That((on - beside).magnitude, Is.InRange(8f, 26f), "seen, not shouting, on level " + level);
                    Assert.That(Chroma(on), Is.LessThan(25f), "quiet on level " + level);
                }
            }
        }

        /// The two ends of our hall are two colours: pale blue at the first start, brick at the second, in the starts as well; and the
        /// letter over each start's mouth is so big that it is read from the other end.
        [Test]
        public void Ends_HaveTwoColoursAndBigLetters()
        {
            MapStyle own = MapStyle.Of(MapStyle.CARGO_CAGE);
            using (var b = new Built(own))
            {
                MapKit.PropSet bays = b.Map.Kit.FindSet("bay");
                int brick = 0;
                for (int i = 0; i < bays.Xforms.Count; i++)
                {
                    bool second = bays.Xforms[i].Origin.x > MapBuilder.HX - 0.1;
                    Assert.That(bays.Colors[i], Is.EqualTo(second ? own.WallLower2 : own.WallLower), "the wall at " + bays.Xforms[i].Origin);
                    brick += second ? 1 : 0;
                }
                Assert.That(brick, Is.EqualTo(7), "two bays on each side of the mouth, three round the start");
                MapMaterialDef wall = MapMaterials.Def("wall_lower");
                Assert.That((wall.VertexColorAsAlbedo, wall.Albedo), Is.EqualTo((true, Color.white)), "its paint is the bay's");
                foreach (int level in new[] { 0, 2 })
                {
                    Vector3 grime = Mean("wall_grime");
                    Vector3 one = Lab(Shown(b.Map, Vector3.Scale(grime, Rgb(own.WallLower)), Vector3.right, level, true)),
                        other = Lab(Shown(b.Map, Vector3.Scale(grime, Rgb(own.WallLower2)), Vector3.left, level, true));
                    Assert.That((one - other).magnitude, Is.GreaterThan(40f), "told apart on level " + level + ": " + one.ToString("F1") + ", " + other.ToString("F1"));
                }
                Mesh signs = b.Map.Batches["signs"].GetComponent<MeshFilter>().sharedMesh;
                Vector3[] at = signs.vertices;
                int[] t = signs.triangles;
                int letters = 0;
                for (int i = 0; i + 5 < t.Length; i += 6)
                {
                    float low = Enumerable.Range(i, 6).Min(k => at[t[k]].y), high = Enumerable.Range(i, 6).Max(k => at[t[k]].y);
                    if (high - low < 3f)
                        continue;
                    letters++;
                    Assert.That((high + low) * 0.5f, Is.EqualTo(6.8f).Within(0.01f));
                    Assert.That(low, Is.GreaterThan((float)MapBuilder.AL_H + 0.5f), "over the mouth and its lamps' middle");
                }
                Assert.That(letters, Is.EqualTo(2), "one over each mouth");
            }
        }

        /// The first hall's doors and one long container are the harbour's blue, plainly and on every side of them, never teal and never
        /// violet. COACH SHED stands in a warmer light, and its doors are a paler blue on every side.
        [Test]
        public void TheFirstHall_HasTheHarboursBlue()
        {
            MapStyle first = MapStyle.Of(MapStyle.CARGO_CAGE), shed = MapStyle.Of(MapStyle.COACH_SHED);
            Vector3 metal = Mean("metal_painted");
            using (var b = new Built(first))
                foreach ((string name, Vector3 paint) in new[]
                    { ("the sky blue box", Vector3.Scale(Mean("container_paint"), Rgb(first.BoxSky))), ("the doors", Vector3.Scale(metal, Rgb(first.Shutter))) })
                    foreach (int level in new[] { 0, 2 })
                        foreach (Vector3 n in Sides)
                        {
                            Vector3 lab = Lab(Shown(b.Map, paint, n, level));
                            float hue = Mathf.Repeat(Mathf.Atan2(lab.z, lab.y) * Mathf.Rad2Deg, 360f);
                            string what = name + " on level " + level + ", side " + n + ": chroma " + S(Chroma(lab)) + ", hue " + S(hue);
                            Assert.That(Chroma(lab), Is.InRange(18f, 33f), what);
                            Assert.That(hue, Is.InRange(230f, 270f), what);
                        }
            using (var b = new Built(shed))
                foreach (Vector3 n in Sides)
                    Assert.That(Chroma(Lab(Shown(b.Map, Vector3.Scale(metal, Rgb(shed.Shutter)), n, 2))), Is.InRange(10f, 24.5f), "its doors, side " + n);
        }

        /// The tyres, the seals of the doors and the small dark things are dark, not holes in the picture: where the light falls, 20 of
        /// 255 or more, in both halls and on both ways of drawing. (The Godot game's showed nothing at all.)
        [Test]
        public void DarkThings_AreNoHoles()
        {
            foreach ((MapStyle style, float least, float most) in new[] { (MapStyle.Of(MapStyle.CARGO_CAGE), 20f, 60f), (MapStyle.Of(MapStyle.COACH_SHED), 20f, 60f), (GodotRow.Row, 0f, 19f) })
                using (var b = new Built(style))
                    foreach (string key in new[] { "rubber", "black" })
                        foreach (int level in new[] { 0, 2 })
                            Assert.That(Sides.Max(n => Bright(Shown(b.Map, Rgb(MapMaterials.Def(key).Albedo), n, level))), Is.InRange(least, most), key + " on level " + level);
        }

        /// The windows show a place, not a white hole: the harbour, a white town with palms on its far side, clouds in a blue sky, by its
        /// own daylight. Nothing in it glares or shouts; the sky is plainly blue and the palms stand out from it.
        [Test]
        public void Windows_ShowTheHarbour()
        {
            MapStyle own = MapStyle.Of(MapStyle.CARGO_CAGE);
            using (GodotRow.Use(own))
            {
                MapMaterialDef d = MapMaterials.Def("window");
                Assert.That((d.AlbedoTexture, d.ShadingMode, d.EmissionEnabled), Is.EqualTo(("window_view", 0, false)), "a picture by its own light");
                (Color32[] px, int width) = Picture(d.AlbedoTexture);
                int height = px.Length / width;
                float[] rows = new float[height];
                float most = 0f, loudest = 0f, palm = 100f;
                for (int y = 0; y < height; y++)
                    for (int x = 0; x < width; x++)
                    {
                        Color32 p = px[y * width + x];
                        Vector3 light = MapLook.SrgbToLinear(Vector3.Scale(new Vector3(p.r, p.g, p.b) / 255f, Rgb(d.Albedo)));
                        Vector3 lab = Lab(MapLook.Post(MapLook.Encode(light)));
                        rows[y] += lab.x / width;
                        most = Mathf.Max(most, lab.x);
                        loudest = Mathf.Max(loudest, Chroma(lab));
                        if (y > height * 0.6f)
                            palm = Mathf.Min(palm, lab.x);
                    }
                Assert.That(most, Is.LessThan(92f), "the lightest: no glare");
                Assert.That(loudest, Is.LessThan(45f), "the strongest colour");
                float sky = rows.Skip(height * 7 / 10).Average();
                Assert.That(sky, Is.InRange(60f, 78f), "the sky");
                Assert.That(px.Skip(width * (height * 7 / 10)).Average(p => p.b - p.r), Is.GreaterThan(90f), "and blue");
                Assert.That(sky - palm, Is.GreaterThan(12f), "a palm before it");
            }
            using (GodotRow.Use())
                Assert.That((MapMaterials.Def("window").AlbedoTexture, MapMaterials.Def("window").EmissionEnabled), Is.EqualTo(((string)null, true)));
        }

        /// The view goes on from window to window along a wall, and the panes show the picture from a little over its lower edge to
        /// a little under its upper one.
        [Test]
        public void Windows_ViewGoesOnAlongTheWall()
        {
            using (var b = new Built(MapStyle.Of(MapStyle.CARGO_CAGE)))
            {
                MapKit.PropSet bays = b.Map.Kit.FindSet("bay");
                const float BAY = (float)MapBuilder.BAY;
                float all = BAY * MapMaterials.WINDOW_BAYS;
                int pairs = 0;
                var stretches = new HashSet<float>();
                foreach (GodotXform left in bays.Xforms)
                {
                    stretches.Add(MapKit.AlongTheView(bays, left));
                    foreach (GodotXform right in bays.Xforms)
                    {
                        Vector3 way = right.Origin - left.Origin;
                        if ((way - left.Basis * Vector3.left * BAY).magnitude > 0.01f || Vector3.Dot(left.Basis * Vector3.back, right.Basis * Vector3.back) < 0.99f)
                            continue;
                        pairs++;
                        float on = MapKit.AlongTheView(bays, right) - MapKit.AlongTheView(bays, left) - BAY;
                        Assert.That(Mathf.Abs(on - all * Mathf.Round(on / all)), Is.LessThan(1e-3f), "from " + left.Origin + " to " + right.Origin);
                    }
                }
                Assert.That(pairs, Is.GreaterThan(15), "bays beside each other");
                Assert.That(stretches, Is.EquivalentTo(new[] { 0f, BAY, 2f * BAY }), "all of the picture is seen");

                MapMaterialDef d = MapMaterials.Def("window");
                foreach (MapKit.PropPart part in b.Map.Kit.PropParts("wall_bay"))
                    foreach (MapKit.PartSurface s in part.Surfaces.Where(s => s.GlbMaterial == "Glass"))
                        foreach (Vector2 uv in s.Uvs)
                            Assert.That(uv.y * d.Uv1Scale.y + d.Uv1Offset.y, Is.InRange(0.005f, 0.995f), "a pane's edge in the picture");
            }
        }

        /// The roof of our hall is glass: a blue sky with white clouds by its own daylight, in one picture and no lamp's sum (the sheets
        /// had two pictures and the light), calm behind the trusses: lighter than the shade, no glare, no strong colour. Each truss
        /// stands under a sheet of the picture's white metal, whichever way the picture repeats along the hall.
        [Test]
        public void Roof_IsGlassWithTheSkyOverIt()
        {
            MapStyle own = MapStyle.Of(MapStyle.CARGO_CAGE);
            using (GodotRow.Use(own))
            {
                MapMaterialDef d = MapMaterials.Def("roof");
                Assert.That((d.AlbedoTexture, d.ShadingMode, d.EmissionEnabled, d.NormalTexture), Is.EqualTo(("roof_sky", 0, false, (string)null)), "one picture by its own light");
                (Color32[] px, int width) = Picture(d.AlbedoTexture);
                int height = px.Length / width;
                Assert.That(width * height, Is.LessThanOrEqualTo(1024 * 512), "no larger than the hall's other pictures");
                float light = 0f, most = 0f, loudest = 0f, blue = 0f;
                int seen = 0;
                for (int i = 0; i < px.Length; i += 7, seen++)
                {
                    Vector3 lab = Lab(MapLook.Post(MapLook.Encode(MapLook.SrgbToLinear(Vector3.Scale(new Vector3(px[i].r, px[i].g, px[i].b) / 255f, Rgb(d.Albedo))))));
                    light += lab.x;
                    most = Mathf.Max(most, lab.x);
                    loudest = Mathf.Max(loudest, Chroma(lab));
                    blue += px[i].b - px[i].r;
                    Assert.That(GreenOrTeal(lab) && Chroma(lab) > 12f, Is.False, "blue, not teal: " + lab.ToString("F1"));
                }
                Assert.That(light / seen, Is.InRange(62f, 76f), "a light roof");
                Assert.That(most, Is.LessThan(90f), "no glare");
                Assert.That(loudest, Is.LessThan(LOUD), "no strong colour");
                Assert.That(blue / seen, Is.GreaterThan(35f), "blue");
                // (the roof's UVs are half its metres along the hall: MapBuilder)
                foreach (double x in MapBuilder.TRUSS_X)
                {
                    float at = Mathf.Repeat((float)x * 0.5f * d.Uv1Scale.x + d.Uv1Offset.x, 1f);
                    for (int row = 0; row < height; row += 16)
                    {
                        Color32 p = px[row * width + Mathf.FloorToInt(at * width) % width];
                        Assert.That(Mathf.Max(p.r, Mathf.Max(p.g, p.b)) - Mathf.Min(p.r, Mathf.Min(p.g, p.b)), Is.LessThan(30), "white metal over the truss at " + x);
                    }
                }
            }
            using (GodotRow.Use())
                Assert.That(MapMaterials.Def("roof").AlbedoTexture, Is.EqualTo("metal_painted"), "the Godot game's sheets stay in its own row");
        }

        /// How many of a crate's triangles lie slantwise on it, and how many it has.
        static (int slanted, int all) CratePlanks(MapStyle style)
        {
            using (var b = new Built(style))
            {
                int slanted = 0, all = 0;
                foreach (MapKit.PropPart part in b.Map.Kit.FindSet("crate").Parts)
                    foreach (MapKit.PartSurface s in part.Surfaces)
                        for (int t = 0; t + 2 < s.Indices.Length; t += 3)
                        {
                            Vector3 p = s.Positions[s.Indices[t]], q = s.Positions[s.Indices[t + 1]], r = s.Positions[s.Indices[t + 2]];
                            all++;
                            if (new[] { q - p, r - q, p - r }.Count(MapKit.AlongAnAxis) < 2)
                                slanted++;
                        }
                return (slanted, all);
            }
        }

        /// A crate's sides are plain boards in a frame: no plank lies slantwise across them (two side by side made a cross). The
        /// model has one on each of its four sides, five faces of two triangles each; everything else of it is drawn.
        [Test]
        public void Crates_HaveNoSlantedPlank()
        {
            (int slanted, int all) = CratePlanks(MapStyle.Of(MapStyle.CARGO_CAGE));
            (int modelSlanted, int modelAll) = CratePlanks(GodotRow.Row);
            Assert.AreEqual(4 * 5 * 2, modelSlanted, "the model's");
            Assert.AreEqual(0, slanted);
            Assert.AreEqual(modelAll - modelSlanted, all, "the straight ones are all there");
        }

        /// A colour of the hall seen through a closed start: through the air in it, then the curtain's light added (as the GPU
        /// does both, in linear), `up` of the way up the curtain at shader time `time`.
        static Vector3 ThroughTheGate(Vector3 shown, float up, float time)
        {
            Color air = MapMaterials.Def("barrier_fog").Albedo;
            Vector3 mist = MapLook.Display(MapLook.SrgbToLinear(Rgb(air)));
            Vector3 light = MapLook.Display(MapMaterials.BarrierColor(false, new Vector2(0.4f, up), time));
            Vector3 seen;
            seen.x = One(shown.x, mist.x, light.x);
            seen.y = One(shown.y, mist.y, light.y);
            seen.z = One(shown.z, mist.z, light.z);
            return seen;
            float One(float behind, float inAir, float added) => MapLook.LinearToSrgb(Mathf.Min(1f,
                Mathf.Lerp(MapLook.SrgbToLinearExact(behind), MapLook.SrgbToLinearExact(inAir), air.a) + MapLook.SrgbToLinearExact(added)));
        }

        /// How far a paint may be from its own colour behind a closed start (CIE76).
        const float VEIL = 9f;

        static List<string> VeiledPaints(MapStyle style)
        {
            var veiled = new List<string>();
            using (var b = new Built(style))
                foreach ((string name, Vector3 paint, bool wall, bool _) in Paints(style))
                    foreach (int level in new[] { 0, 2 })
                        foreach (float time in new[] { 0f, 1.3f, 2.9f, 5.1f })
                        {
                            Vector3 shown = Shown(b.Map, paint, Vector3.right, level, wall);
                            Vector3 lab = Lab(ThroughTheGate(shown, 0.4f, time));
                            float away = (lab - Lab(shown)).magnitude;
                            if (away > VEIL || Chroma(lab) > MostOf(name, wall))
                                veiled.Add(name + " on level " + level + ": " + S(away) + " from its own colour, chroma " + S(Chroma(lab)));
                        }
            return veiled;
        }

        /// Before the fight a player stands in his start and looks at the hall: what closes it is a thin mist, every paint is seen
        /// through it nearly as it is, and what is dark there is dark, not grey. (The Godot game's red glow fails this.)
        [Test]
        public void ClosedStart_LetsTheHallBeSeen()
        {
            List<string> veiled = VeiledPaints(MapStyle.Of(MapStyle.CARGO_CAGE));
            Assert.That(veiled, Is.Empty, string.Join("\n", veiled));
            Assert.That(VeiledPaints(GodotRow.Row), Is.Not.Empty, "the measure itself");
            using (var b = new Built(MapStyle.Of(MapStyle.CARGO_CAGE)))
                foreach (float time in new[] { 0f, 1.3f, 2.9f, 5.1f })
                    Assert.That(Bright(ThroughTheGate(Vector3.zero, 0.4f, time)), Is.LessThan(40f), "black behind it at " + S(time) + " s");
        }

        /// The curtain can be seen all the same: over its foot it lifts even the light floor by 6 steps or more, and the line on
        /// the floor is blue.
        [Test]
        public void ClosedStart_CanBeSeen()
        {
            MapStyle style = MapStyle.Of(MapStyle.CARGO_CAGE);
            using (var b = new Built(style))
            {
                Vector3 floor = Shown(b.Map, Vector3.Scale(Mean("floor_concrete"), Rgb(style.Floor)), Vector3.up, 0);
                Assert.That(Lab(ThroughTheGate(floor, 0.02f, 0f)).x - Lab(floor).x, Is.GreaterThan(6f), "the curtain's foot");
                Vector3 line = MapMaterials.BarrierColor(true, new Vector2(0.5f, 0.5f), 0f);
                Assert.That(line.z > 1.5f * line.y && line.y > 5f * line.x, Is.True, "blue: " + line);
                Material curtain = b.Map.Batches["barrier"].sharedMaterials[0], strip = b.Map.Batches["barrier"].sharedMaterials[1];
                foreach ((Material m, Color tint, Vector4 amount, float drift) in new[]
                    { (curtain, style.GateCurtain, style.GateCurtainAmount, style.GateDrift), (strip, style.GateLine, style.GateLineAmount, 0f) })
                {
                    Assert.AreEqual(Rgb(tint), (Vector3)m.GetVector("_Tint"), m.name);
                    Assert.AreEqual(amount, m.GetVector("_Amount"), m.name);
                    Assert.AreEqual(drift, m.GetFloat("_Drift"), m.name);
                }
            }
        }

        // ---------------------------------------------------------------- the light

        /// The four sides of a grey box at a level: the lightest and the darkest of them, in Lab.
        static (Vector3 lit, Vector3 shade) GreyBox(MapBuilder map, int level)
        {
            var grey = new Vector3(0.5f, 0.5f, 0.5f);
            Vector3[] sides = Sides.Select(n => Lab(Shown(map, grey, n, level))).OrderBy(c => c.x).ToArray();
            return (sides[3], sides[0]);
        }

        /// One hour of one day, on every level: the sun stands at the morning's height and is warm, so of a grey box the lit side is warmer than
        /// the shaded one and plainly lighter, and the shaded one is cooler than grey and light (it was 35 and more in the rain).
        [Test]
        public void Sun_IsWarm_TheShadeCoolAndLight()
        {
            using (var b = new Built(MapStyle.Of(MapStyle.CARGO_CAGE)))
            {
                float up = Mathf.Asin(-b.Map.Sun.transform.forward.y) * Mathf.Rad2Deg;
                Assert.That(up, Is.InRange(25f, 45f), "the sun's height over the floor, degrees");
                Color sun = b.Map.Sun.color;
                Assert.That(sun.r > sun.g && sun.g > sun.b, Is.True, "a warm sun: " + sun);
                foreach (int level in new[] { 0, 2 })
                {
                    (Vector3 lit, Vector3 shade) = GreyBox(b.Map, level);
                    string what = "level " + level + ": lit " + lit.ToString("F1") + ", shade " + shade.ToString("F1");
                    Assert.That(lit.x - shade.x, Is.InRange(8f, 30f), what);
                    Assert.That(lit.z - shade.z, Is.GreaterThan(7f), what + " (warmer)");
                    Assert.That(shade.z, Is.LessThan(0f), what + " (cool)");
                    Assert.That(shade.x, Is.GreaterThan(43f), what + " (a light shade)");
                }
            }
        }

        /// The darkest side of what the hall is framed with (columns, rails, window frames, the containers' iron, the ramps'
        /// plates), away from the sun and in a shadow: its lightness, over both kinds of level. Metal gives the daylight on it back
        /// weaker than a paint (WorldLighting.hlsl).
        static float DarkestSteel(MapStyle style, List<string> loud)
        {
            float darkest = 100f;
            using (var b = new Built(style))
                foreach (string key in new[] { "steel", "frame", "metal_dark", "diamond" })
                {
                    MapMaterialDef d = MapMaterials.Def(key);
                    Vector3 paint = d.AlbedoTexture == null ? Rgb(d.Albedo) : Vector3.Scale(Mean(d.AlbedoTexture), Rgb(d.Albedo));
                    Vector3 light = MapLook.SrgbToLinear(paint) * (1f - d.Metallic);
                    paint = new Vector3(MapLook.LinearToSrgb(light.x), MapLook.LinearToSrgb(light.y), MapLook.LinearToSrgb(light.z));
                    foreach (int level in new[] { 0, 2 })
                        foreach (Vector3 n in Sides)
                        {
                            Vector3 lab = Lab(Shown(b.Map, paint, n, level, false, false));
                            darkest = Mathf.Min(darkest, lab.x);
                            if (Chroma(lab) > 33f)
                                loud.Add(key + " on level " + level);
                        }
                }
            return darkest;
        }

        /// Columns and frames draw the hall's lines in a clear blue, darker than the walls and never a black hole. (The Godot game's were
        /// nearly black.)
        [Test]
        public void Steel_IsBlueAndNeverBlack()
        {
            var loud = new List<string>();
            Assert.That(DarkestSteel(MapStyle.Of(MapStyle.CARGO_CAGE), loud), Is.InRange(23f, 40f));
            Assert.That(loud, Is.Empty);
            Assert.That(DarkestSteel(GodotRow.Row, loud), Is.LessThan(10f), "the measure itself");
        }

        /// The old light by the same measure: a sun nearly overhead gives a box four sides of the same grey on LOW.
        [Test]
        public void OldLight_LeavesABoxFlat()
        {
            using (var b = new Built(GodotRow.Row))
            {
                (Vector3 lit, Vector3 shade) = GreyBox(b.Map, 0);
                string what = "lit " + lit.ToString("F1") + ", shade " + shade.ToString("F1");
                Assert.That(lit.x - shade.x, Is.LessThan(7f), what);
                Assert.That(lit.z - shade.z, Is.LessThan(5.5f), what);
            }
        }

        /// The sun reaches the walls where the row says so: their materials are the lit ones and the light's mask has them.
        /// The fill leaves them out in every map (a light more on each wall is a sum more for each of its pixels).
        [Test]
        public void Walls_AreInTheSun()
        {
            foreach (MapStyle style in new[] { MapStyle.Of(MapStyle.CARGO_CAGE), GodotRow.Row })
                using (var b = new Built(style))
                {
                    int walls = 1 << Layers.Walls;
                    Assert.AreEqual(style.WallsLit, (b.Map.Sun.cullingMask & walls) != 0, "the sun's mask");
                    Assert.AreEqual(0, b.Map.Fill.cullingMask & walls, "the fill's mask");
                    int seen = 0;
                    foreach (MeshRenderer mr in b.Map.Root.GetComponentsInChildren<MeshRenderer>(true))
                        foreach (Material m in mr.sharedMaterials)
                            if (m.HasProperty("_SunLit"))
                            {
                                bool wall = mr.gameObject.layer == Layers.Walls;
                                seen += wall ? 1 : 0;
                                Assert.AreEqual(wall && !style.WallsLit ? 0f : 1f, m.GetFloat("_SunLit"), mr.name + ": " + m.name);
                            }
                    Assert.That(seen, Is.GreaterThan(3), "wall materials");
                }
        }

        /// LOW draws the sun with the rest of the light and shows the same light darker: there the sun and the sky's light have
        /// the row's own strengths, and the level gives them back.
        [Test]
        public void Levels_HaveTheirOwnStrengthOfLight()
        {
            MapStyle style = MapStyle.Of(MapStyle.CARGO_CAGE);
            using (var b = new Built(style))
                foreach (int level in new[] { 0, 1, 0, 3, 2 })
                {
                    b.Map.ApplyQuality(level);
                    float sky = level == 0 ? style.SkyLow : 1f;
                    Assert.AreEqual(style.SunEnergy * (level == 0 ? style.SunLow : 1f), b.Map.Sun.intensity, "the sun on level " + level);
                    Assert.AreEqual(sky, MapLook.SkyStrength(level), "the sky on level " + level);
                    Assert.AreEqual(style.Sky.Side * sky, (Vector3)Shader.GetGlobalVector(MapLook.AmbientHorizonId), "level " + level);
                    Assert.AreEqual(style.Sky.Above1 * sky, (Vector3)Shader.GetGlobalVector(MapLook.AmbientAboveId), "level " + level);
                }
        }

        /// Clear air: nothing is hazy within twenty metres, a fighter 30 m off is all himself, and even the far end of the hall lies
        /// behind no more than a breath of light blue.
        [Test]
        public void Haze_BeginsAfterTwentyMetres()
        {
            using (GodotRow.Use(MapStyle.Of(MapStyle.CARGO_CAGE)))
            {
                Assert.AreEqual(0f, MapLook.FogAmount(20f));
                Assert.That(MapLook.FogAmount(30f), Is.InRange(0.01f, 0.04f), "30 m");
                Assert.That(MapLook.FogAmount(45f), Is.InRange(0.06f, 0.12f), "45 m, the hall's length");
                Vector3 haze = Lab(MapLook.Display(MapLook.FogColor));
                Assert.That(Chroma(haze), Is.LessThan(12f), "a quiet haze");
                Assert.That(haze.x, Is.InRange(78f, 88f), "lighter than what stands in it");
            }
        }

        /// The small map's picture is taken once, from straight above (ArenaMinimap: the only orthographic camera that sees the
        /// map), and it is a floor plan: the haze is not on it, though it is taken from farther up than the haze begins, and the
        /// low sun's shadows are not in it, which are longer than the things are high and would look like things themselves.
        /// (Read from the shaders' text: a test draws nothing.)
        [Test]
        public void SmallMap_IsAPlainFloorPlan()
        {
            MapStyle row = MapStyle.Current;
            Assert.That(row.HazeBegin, Is.LessThan(30f), "the camera's height: the haze would lie on all of it");
            Assert.That(1f / Mathf.Tan(-row.SunDegrees.x * Mathf.Deg2Rad), Is.GreaterThan(1f), "shadows longer than things are high");
            string look = File.ReadAllText("Assets/WolfArena/Shaders/WorldLook.hlsl");
            string lighting = File.ReadAllText("Assets/WolfArena/Shaders/WorldLighting.hlsl");
            StringAssert.IsMatch(@"float t = unity_OrthoParams\.w > 0\.5 \? 0\.0 : ", look, "the haze");
            StringAssert.IsMatch(@"#if defined\(MAIN_LIGHT_CALCULATE_SHADOWS\)\s(\s*//[^\n]*\n)*\s*if \(unity_OrthoParams\.w > 0\.5\)\s*"
                + @"receiveShadows = 0\.0h;\s*#endif[^#]*lerp\(1\.0h, sun\.shadowAttenuation, receiveShadows\)", lighting, "the sun's shadows");
        }

        /// What a sky gives a surface that looks straight up, sideways and straight down is what the row was given.
        [Test]
        public void SkyLight_GivesWhatItWasMadeFrom()
        {
            Vector3 up = new Vector3(0.7f, 0.8f, 0.9f), side = new Vector3(0.5f, 0.5f, 0.6f), down = new Vector3(0.3f, 0.2f, 0.1f);
            SkyLight s = SkyLight.From(up, side, down);
            Assert.AreEqual(side, s.Side);
            Assert.That((s.Side + s.Above1 + s.Above2 - up).magnitude, Is.LessThan(1e-5f), "up");
            Assert.That((s.Side - s.Below1 + s.Below2 - down).magnitude, Is.LessThan(1e-5f), "down");
        }

        // ---------------------------------------------------------------- the row and the map

        /// The map is painted from the row that is current as it is built, and its picture is coloured with it, also when
        /// the first map (the shader warm-up's) is still there with another row.
        [Test]
        public void Map_IsBuiltWithTheCurrentRow()
        {
            MapStyle own = MapStyle.Of(MapStyle.CARGO_CAGE);
            Assert.AreSame(own, MapStyle.Current, "the first map's row until another is set");
            Assert.AreSame(own, MapStyle.Of(99), "a map without a row of its own is painted as the first");
            using (var first = new Built(GodotRow.Row))
            {
                Assert.AreEqual(1.18f, Shader.GetGlobalVector(MapLook.AdjustId).y);
                using (var b = new Built(own))
                {
                    CollectionAssert.AreEqual(new[] { own.BoxBlue, own.BoxOrange, own.BoxSky, own.BoxBrick },
                        b.Map.Kit.FindSet("c40").Colors, "the four long containers");
                    CollectionAssert.AreEqual(new[] { own.BoxOpen, own.BoxOpen2 }, b.Map.Kit.FindSet("copen").Colors);
                    Assert.AreEqual(own.Saturation, Shader.GetGlobalVector(MapLook.AdjustId).y, "the second map's picture");
                    Assert.AreEqual(Rgb(own.SkyTop), (Vector3)MapLook.SkyMaterial.GetVector("_SkyTop"), "the second map's sky");
                    Assert.AreEqual(1f / (own.HazeEnd - own.HazeBegin), Shader.GetGlobalVector(MapLook.FogParamsId).y, "its haze");
                    Material floor = b.Map.Batches["floor"].sharedMaterials[0];
                    Assert.AreEqual(Rgb(own.Floor), (Vector3)floor.GetVector("_BaseColor"), floor.name);
                }
                Assert.AreEqual(Rgb(GodotRow.Row.Floor),
                    (Vector3)first.Map.Batches["floor"].sharedMaterials[0].GetVector("_BaseColor"), "the first map keeps its own");
            }
            Assert.AreSame(own, MapStyle.Current);
        }
    }
}
