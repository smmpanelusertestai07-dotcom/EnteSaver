// The maps' look in numbers (MapStyle, the game's own style): what the paints of a row SHOW in the picture. Each paint is
// taken times its picture's mean colour and lit as the world shaders light it (MapLook, their C# twin: the ambient light,
// the fill light, the sun, the frame's tone), on LOW and with the sun's own pass, and measured in CIE Lab: L is the
// lightness (0 black, 100 white), the chroma how loud a colour is (grey 0; over 40 it shouts), the distance of two colours
// how well one is seen on the other. The rules: nothing of the hall shouts, the floor stays light, boxes and walls stand
// between the floor and the shade, and the enemy's red edge is far from everything behind it. The Godot game's row fails
// them (the last test): that is what the measure is for.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Game.World;

namespace WolfArena.Game.Tests.World
{
    public class MapStyleTests
    {
        /// Over this chroma a colour shouts.
        const float LOUD = 40f;
        /// An enemy's edge is at least so far from what is behind him (CIE76).
        const float SEEN = 30f;

        static readonly Dictionary<string, Vector3> means = new Dictionary<string, Vector3>(StringComparer.Ordinal);

        /// The four sides of a box, Unity space.
        static readonly Vector3[] Sides = { Vector3.right, Vector3.left, Vector3.forward, Vector3.back };

        // ---------------------------------------------------------------- what a paint shows

        /// The mean colour of a picture of Resources/Art/Textures, sRGB 0..1.
        static Vector3 Mean(string texture)
        {
            if (means.TryGetValue(texture, out Vector3 mean))
                return mean;
            var t = new Texture2D(2, 2);
            try
            {
                Assert.IsTrue(t.LoadImage(File.ReadAllBytes(Path.Combine(Application.dataPath,
                    "WolfArena/Resources/Art/Textures/" + texture + ".png"))), texture);
                double r = 0, g = 0, b = 0;
                Color32[] px = t.GetPixels32();
                foreach (Color32 p in px)
                {
                    r += p.r;
                    g += p.g;
                    b += p.b;
                }
                double n = 255.0 * px.Length;
                mean = new Vector3((float)(r / n), (float)(g / n), (float)(b / n));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(t);
            }
            means[texture] = mean;
            return mean;
        }

        static Vector3 Rgb(Color c) => new Vector3(c.r, c.g, c.b);

        /// What a paint shows 8 m away on a surface with the normal `n`: WorldLighting.hlsl's diffuse light and
        /// WorldLook.hlsl's frame, by their C# twin, with the lights the map was built with. `lit`: whether the sun and
        /// the fill reach the surface at all (not the walls); `sun`: whether it stands in the sun or in a shadow.
        static Vector3 Shown(MapBuilder map, Vector3 paint, Vector3 n, int level, bool lit = true, bool sun = true)
        {
            Vector3 albedo = MapLook.SrgbToLinear(paint);
            Vector3 Light(Light l)
            {
                Color c = l.color.linear;
                return new Vector3(c.r, c.g, c.b) * (l.intensity * Mathf.Max(0f, Vector3.Dot(n, -l.transform.forward)));
            }
            Vector3 baseLight = Vector3.Scale(albedo, MapLook.Ambient(n.y) + (lit ? Light(map.Fill) : Vector3.zero));
            Vector3 sunLight = lit && sun ? Vector3.Scale(albedo, Light(map.Sun)) : Vector3.zero;
            return MapLook.Post(MapLook.Buffer(baseLight, sunLight, 8f, level));
        }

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
        /// the sun reaches it, whether it is one of the containers).
        static List<(string name, Vector3 paint, bool lit, bool box)> Paints(MapStyle s)
        {
            Vector3 sheet = Mean("container_paint"), grime = Mean("wall_grime"), wood = Mean("crate_wood"),
                planks = Mean("wood_planks");
            var list = new List<(string, Vector3, bool, bool)>
            {
                ("the river green box", Vector3.Scale(sheet, Rgb(s.BoxRiver)), true, true),
                ("the second river green box", Vector3.Scale(sheet, Rgb(s.BoxRiver2)), true, true),
                ("the bottle green box", Vector3.Scale(sheet, Rgb(s.BoxBottle)), true, true),
                ("the brick box", Vector3.Scale(sheet, Rgb(s.BoxBrick)), true, true),
                ("the clay box", Vector3.Scale(sheet, Rgb(s.BoxClay)), true, true),
                ("the second clay box", Vector3.Scale(sheet, Rgb(s.BoxClay2)), true, true),
                ("the cream box", Vector3.Scale(sheet, Rgb(s.BoxCream)), true, true),
                ("the lower wall", Vector3.Scale(grime, Rgb(s.WallLower)), false, false),
                ("the upper wall", Vector3.Scale(grime, Rgb(s.WallUpper)), false, false),
                ("the sheets over the doors", Vector3.Scale(grime, Rgb(s.Header)), false, false),
                ("a crate", Vector3.Scale(wood, Rgb(s.Crate)), true, false),
                ("a crate's planks", Vector3.Scale(wood, Rgb(s.CrateDark)), true, false),
                ("a pallet", Vector3.Scale(wood, Rgb(s.Pallet)), true, false),
                ("a container's floor", Vector3.Scale(planks, Rgb(s.WoodFloor)), true, false),
                ("the walk-through container's floor", Vector3.Scale(planks, Rgb(s.WoodOpen)), true, false),
                ("the roof's steel", Rgb(s.Truss), true, false),
                ("the forklift", Rgb(s.Forklift), true, false),
            };
            for (int i = 0; i < s.Barrels.Length; i++)
                list.Add(("barrel paint " + i.ToString(CultureInfo.InvariantCulture), Rgb(s.Barrels[i]), true, false));
            return list;
        }

        /// The map built with a row, for its lights and its look; gone when it is disposed.
        sealed class Built : IDisposable
        {
            readonly GameObject parent = new GameObject("MapStyleTests");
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
                row.Dispose();
                UnityEngine.Object.DestroyImmediate(parent);
            }
        }

        // ---------------------------------------------------------------- the rules

        static List<string> LoudOnes(MapStyle style)
        {
            var loud = new List<string>();
            using (var b = new Built(style))
                foreach ((string name, Vector3 paint, bool lit, bool _) in Paints(style))
                    foreach (int level in new[] { 0, 2 })
                    {
                        float c = Sides.Max(n => Chroma(Lab(Shown(b.Map, paint, n, level, lit))));
                        if (c > LOUD)
                            loud.Add(name + " on level " + level + ": chroma " + S(c));
                    }
            return loud;
        }

        /// Nothing the hall is painted with shouts: the loud colours are kept for what a player must see at once.
        [Test]
        public void NoPaint_Shouts()
        {
            List<string> loud = LoudOnes(MapStyle.Of(MapStyle.CARGO_CAGE));
            Assert.That(loud, Is.Empty, string.Join("\n", loud));
        }

        static (float low, float sun) Floor(MapStyle style)
        {
            using (var b = new Built(style))
            {
                Vector3 paint = Vector3.Scale(Mean("floor_concrete"), Rgb(style.Floor));
                return (Lab(Shown(b.Map, paint, Vector3.up, 0)).x, Lab(Shown(b.Map, paint, Vector3.up, 2)).x);
            }
        }

        /// The floor is what a fighter is seen on most: it stays light on every level.
        [Test]
        public void Floor_StaysLight()
        {
            (float low, float sun) = Floor(MapStyle.Of(MapStyle.CARGO_CAGE));
            Assert.That(low, Is.GreaterThanOrEqualTo(58f), "LOW");
            Assert.That(sun, Is.GreaterThanOrEqualTo(58f), "with the sun's own pass");
        }

        /// The containers and the walls stand between the light floor and the shade: over all of them, and on both ways of
        /// drawing, L 45 to 60, and none of the paints far out of it.
        [Test]
        public void BoxesAndWalls_StandBetweenTheFloorAndTheShade()
        {
            MapStyle style = MapStyle.Of(MapStyle.CARGO_CAGE);
            var problems = new List<string>();
            using (var b = new Built(style))
            {
                float Mid(Vector3 paint, bool lit) => new[] { 0, 2 }.Average(level =>
                    Sides.Average(n => Lab(Shown(b.Map, paint, n, level, lit)).x));
                var boxes = new List<float>();
                foreach ((string name, Vector3 paint, bool lit, bool box) in Paints(style))
                {
                    if (!box && lit)
                        continue;
                    float l = Mid(paint, lit);
                    if (box)
                        boxes.Add(l);
                    if (l < 42f || l > 66f)
                        problems.Add(name + ": L " + S(l));
                }
                float mean = boxes.Average();
                if (mean < 45f || mean > 60f)
                    problems.Add("the containers together: L " + S(mean));
            }
            Assert.That(problems, Is.Empty, string.Join("\n", problems));
        }

        static List<string> HidingPlaces(MapStyle style)
        {
            var near = new List<string>();
            GColor red = CharacterModel.OutlineColor(0);
            using (var b = new Built(style))
            {
                Vector3 edge = Lab(MapLook.Display(MapLook.SrgbToLinear(new Vector3(red.r, red.g, red.b))));
                foreach ((string name, Vector3 paint, bool lit, bool _) in Paints(style))
                    foreach (int level in new[] { 0, 2 })
                    {
                        float d = Sides.Min(n => (Lab(Shown(b.Map, paint, n, level, lit)) - edge).magnitude);
                        if (d < SEEN)
                            near.Add(name + " on level " + level + ": " + S(d) + " from the enemy's edge");
                    }
            }
            return near;
        }

        /// The red edge round an enemy is seen in front of everything: at least 30 steps of colour from each paint.
        [Test]
        public void EnemyEdge_IsFarFromEveryPaint()
        {
            List<string> near = HidingPlaces(MapStyle.Of(MapStyle.CARGO_CAGE));
            Assert.That(near, Is.Empty, string.Join("\n", near));
        }

        /// The measure itself: the Godot game's paints do shout, and a red box hides the red edge.
        [Test]
        public void Measure_FindsTheOldPaintsLoud()
        {
            List<string> loud = LoudOnes(GodotRow.Row);
            Assert.That(loud.Count(l => l.Contains(" box ")), Is.GreaterThanOrEqualTo(6), string.Join("\n", loud));
            Assert.That(loud.Any(l => l.StartsWith("the lower wall", StringComparison.Ordinal)), Is.True, "the orange wall");
            Assert.That(HidingPlaces(GodotRow.Row).Any(l => l.StartsWith("the brick box", StringComparison.Ordinal)), Is.True,
                "the red box");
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
                    CollectionAssert.AreEqual(new[] { own.BoxRiver, own.BoxBottle, own.BoxRiver2, own.BoxBrick },
                        b.Map.Kit.FindSet("c40").Colors, "the four long containers");
                    CollectionAssert.AreEqual(new[] { own.BoxClay, own.BoxClay2 }, b.Map.Kit.FindSet("copen").Colors);
                    Assert.AreEqual(own.Saturation, Shader.GetGlobalVector(MapLook.AdjustId).y, "the second map's picture");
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
