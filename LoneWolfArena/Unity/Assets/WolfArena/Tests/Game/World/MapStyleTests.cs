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

        // ---------------------------------------------------------------- the boards, the plates, the crates and the closed starts

        /// The gauge boards, the enamel plates and the frames on the floor: nothing on them is yellow, and what shouts is a
        /// small part of each (the danger mark's vermilion).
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
                Assert.That((float)loud / seen, Is.LessThan(0.05f), name + ": the part that shouts");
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

        /// The hall's number is painted on both shutters and on both long walls, upright and the right way round for who stands
        /// before it, just in front of the metal and clear of the containers' tops; it is seen well on both, quietly, on LOW too,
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
                    if (size.y < 0.1f)
                    {
                        Assert.That(quad.All(k => paint[k] == Color.white && uv[k].x <= 1f), Is.True, "a frame on the floor, as it was, at " + middle);
                        continue;
                    }
                    places.Add(middle);
                    Assert.That(Mathf.Abs(size.x - size.y), Is.LessThan(1e-3f), "as wide as high");
                    Assert.That(middle.y - size.y / 2f, Is.GreaterThan(1.3f), "its foot");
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
                            Assert.That((a - c).magnitude, Is.GreaterThan(15f), name + " on level " + level);
                            Assert.That(Chroma(a), Is.LessThan(LOUD), "quiet");
                        }
            }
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

        static List<string> VeiledPaints(MapStyle style)
        {
            var veiled = new List<string>();
            using (var b = new Built(style))
                foreach ((string name, Vector3 paint, bool lit, bool _) in Paints(style))
                    foreach (int level in new[] { 0, 2 })
                        foreach (float time in new[] { 0f, 1.3f, 2.9f, 5.1f })
                        {
                            Vector3 shown = Shown(b.Map, paint, Vector3.right, level, lit);
                            Vector3 lab = Lab(ThroughTheGate(shown, 0.4f, time));
                            float away = (lab - Lab(shown)).magnitude;
                            if (away > 15f || Chroma(lab) > LOUD)
                                veiled.Add(name + " on level " + level + ": " + S(away) + " from its own colour, chroma " + S(Chroma(lab)));
                        }
            return veiled;
        }

        /// Before the fight a player stands in his start and looks at the hall: what closes it is a thin mist, and every paint
        /// is seen through it nearly as it is. (The Godot game's red glow fails this.)
        [Test]
        public void ClosedStart_LetsTheHallBeSeen()
        {
            List<string> veiled = VeiledPaints(MapStyle.Of(MapStyle.CARGO_CAGE));
            Assert.That(veiled, Is.Empty, string.Join("\n", veiled));
            Assert.That(VeiledPaints(GodotRow.Row), Is.Not.Empty, "the measure itself");
        }

        /// The curtain can be seen all the same: over its foot it lifts even the light floor by 6 steps or more, and the line on
        /// the floor is teal.
        [Test]
        public void ClosedStart_CanBeSeen()
        {
            MapStyle style = MapStyle.Of(MapStyle.CARGO_CAGE);
            using (var b = new Built(style))
            {
                Vector3 floor = Shown(b.Map, Vector3.Scale(Mean("floor_concrete"), Rgb(style.Floor)), Vector3.up, 0);
                Assert.That(Lab(ThroughTheGate(floor, 0.02f, 0f)).x - Lab(floor).x, Is.GreaterThan(6f), "the curtain's foot");
                Vector3 line = MapMaterials.BarrierColor(true, new Vector2(0.5f, 0.5f), 0f);
                Assert.That(line.y > 5f * line.x && line.z > 5f * line.x, Is.True, "teal");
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
