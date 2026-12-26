// COACH SHED's models (Resources/Art/map/coach_shed, made by LoneWolfArena/tools/map/coach_shed) as Unity imports them:
// each stands on its solid box (5 cm at most to any side), at the place shed_layout.json gives it, and keeps to the
// hall's budget of triangles, materials, draws and pictures. The boxes here are the hall's own list, half A; half B is the
// same turned by 180 degrees. What a box looks like from every side (no hole, no flicker) is tested where the models are
// made: check_pieces.py lays all of them over the whole box list.
using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Profiling;
using WolfArena.Core;

namespace WolfArena.Game.Tests.World
{
    public class CoachShedArtTests
    {
        const string Folder = "Art/map/coach_shed/";
        const string OnDisk = "Assets/WolfArena/Resources/" + Folder;

        /// What a model may stand out of its solid box, in metres (and what may be missing on its outermost side).
        const float Off = 0.05f, Rounding = 0.002f;

        // The hall's budget: triangles as placed on the levels from MEDIUM up and on LOW, and for one model.
        const int WholeHall = 88000, WholeHallOnLow = 50000, OneModel = 9000, NeedsASimpleOne = 1500;
        /// Draws of the whole hall without its shadows (a draw is one material of one model).
        const int Draws = 80;

        /// The four materials the models name; the map gives each its world material.
        static readonly string[] Materials = { "Shed", "ShedFloor", "ShedGlow", "ShedMarks" };

        [Serializable]
        sealed class Layout
        {
            public Piece[] pieces;
        }

        [Serializable]
        sealed class Piece
        {
            public string model, low, layer;
            public float[] at;
            public float turn;
            public bool shadow;
        }

        /// The solid boxes a model stands for, half A: centre and size in Godot's space (x along the hall, y up, z south).
        static readonly (string model, Vector3 c, Vector3 s)[] Boxes =
        {
            ("coach_1", new Vector3(-2.5f, 2.1f, 4.3f), new Vector3(15f, 4.2f, 3.4f)),
            ("bins", new Vector3(-19.8f, 1.2f, -3.4f), new Vector3(2.4f, 2.4f, 1.2f)),
            ("store", new Vector3(-17.95f, 1.3f, -12.8f), new Vector3(6.1f, 2.6f, 2.4f)),
            ("tractor", new Vector3(-16.4f, 1.3f, 1.9f), new Vector3(2.4f, 2.6f, 4.6f)),
            ("cupboards", new Vector3(-5.5f, 2.6f, -1f), new Vector3(1f, 2.8f, 3.2f)),
            ("trolley", new Vector3(-8.2f, 1.7f, -1.8f), new Vector3(2f, 1f, 1f)),
            ("deck_load", new Vector3(2.4f, 1.7f, 5.2f), new Vector3(3f, 1f, 1.2f)),
            ("tool_rack", new Vector3(-11.4f, 1.2f, 9.7f), new Vector3(1.2f, 2.4f, 3f)),
            ("sleepers", new Vector3(-3.8f, 1.2f, 12f), new Vector3(1.6f, 2.4f, 4f)),
            ("wheel_rack", new Vector3(-12.4f, 1.2f, -6.8f), new Vector3(1.2f, 2.4f, 4.2f)),
            ("wheel_frame", new Vector3(-6.2f, 0.5f, -9.4f), new Vector3(2.4f, 1f, 3.4f)),
            ("wheel_frame", new Vector3(-1f, 0.5f, -12.2f), new Vector3(3.4f, 1f, 2.4f)),
        };

        /// The side ramp of a coach stands before its box: from the lane side of the coach to z 8.6 on half A.
        const float RampEnd = 8.6f;

        static Layout layout;

        static Layout Hall
        {
            get
            {
                if (layout == null)
                {
                    TextAsset text = Resources.Load<TextAsset>(Folder + "shed_layout");
                    Assert.IsNotNull(text, "Resources/" + Folder + "shed_layout.json");
                    layout = JsonUtility.FromJson<Layout>(text.text);
                }
                return layout;
            }
        }

        static IEnumerable<string> Models()
        {
            var names = new SortedSet<string>(StringComparer.Ordinal);
            foreach (Piece p in Hall.pieces)
            {
                names.Add(p.model);
                names.Add(p.low);
            }
            return names;
        }

        static (Mesh mesh, Material[] materials, Matrix4x4 place) Model(string name)
        {
            GameObject g = Resources.Load<GameObject>(Folder + name);
            Assert.IsNotNull(g, "Resources/" + Folder + name + ".glb");
            MeshFilter[] all = g.GetComponentsInChildren<MeshFilter>(true);
            Assert.AreEqual(1, all.Length, name + ": one mesh a model");
            return (all[0].sharedMesh, all[0].GetComponent<MeshRenderer>().sharedMaterials, all[0].transform.localToWorldMatrix);
        }

        static int Triangles(Mesh m)
        {
            int n = 0;
            for (int s = 0; s < m.subMeshCount; s++)
                n += (int)m.GetIndexCount(s) / 3;
            return n;
        }

        /// The model's corners where the layout puts it, in Godot's space (GodotSpace.GlbTurn undoes glTFast's mirror).
        static Bounds Placed(Piece p, string name)
        {
            (Mesh mesh, _, Matrix4x4 own) = Model(name);
            double a = p.turn * Math.PI / 180.0;
            float c = (float)Math.Cos(a), s = (float)Math.Sin(a);
            Vector3 lo = Vector3.positiveInfinity, hi = Vector3.negativeInfinity;
            foreach (Vector3 v in mesh.vertices)
            {
                GVec3 g = GodotSpace.ToGodot(GodotSpace.GlbTurn * own.MultiplyPoint3x4(v));
                var q = new Vector3(g.x * c + g.z * s + p.at[0], g.y + p.at[1], -g.x * s + g.z * c + p.at[2]);
                lo = Vector3.Min(lo, q);
                hi = Vector3.Max(hi, q);
            }
            var b = new Bounds();
            b.SetMinMax(lo, hi);
            return b;
        }

        [Test]
        public void EveryModelIsThereWithTheFourMaterialsItsNormalsAndItsColours()
        {
            Assert.AreEqual(35, Hall.pieces.Length, "the pieces of the hall");
            foreach (string name in Models())
            {
                (Mesh mesh, Material[] materials, _) = Model(name);
                Assert.Greater(mesh.vertexCount, 0, name);
                Assert.AreEqual(mesh.subMeshCount, materials.Length, name + ": a material for each part");
                foreach (Material m in materials)
                    Assert.Contains(m.name, Materials, name + ": the material " + m.name);
                Vector3[] normals = mesh.normals;
                Assert.AreEqual(mesh.vertexCount, normals.Length, name + ": a normal for each corner");
                foreach (Vector3 n in normals)
                    if (Mathf.Abs(n.magnitude - 1f) > 0.01f)
                        Assert.Fail(name + ": a normal of length " + n.magnitude);
                Assert.AreEqual(mesh.vertexCount, mesh.colors32.Length, name + ": a colour for each corner (the paint)");
                Assert.AreEqual(mesh.vertexCount, mesh.uv.Length, name + ": a place in the picture for each corner");
                if (Array.Exists(materials, m => m.name == "ShedFloor"))
                    Assert.AreEqual(mesh.vertexCount, mesh.tangents.Length, name + ": a tangent for each corner (the concrete has a normal map)");
            }
        }

        /// Each thing a player hides behind is as large as the box the server counts with, on both halves of the hall.
        [Test]
        public void EveryThingStandsOnItsSolidBox()
        {
            var used = new HashSet<Piece>();
            for (int half = 0; half < 2; half++)
            {
                float turn = half == 0 ? 1f : -1f;
                foreach ((string model, Vector3 c, Vector3 s) in Boxes)
                {
                    string name = half == 1 && model == "coach_1" ? "coach_2" : model;
                    var centre = new Vector3(c.x * turn, c.y, c.z * turn);
                    Vector3 lo = centre - s / 2f, hi = centre + s / 2f;
                    if (model == "coach_1")
                    {
                        lo.z = Mathf.Min(lo.z, RampEnd * turn);
                        hi.z = Mathf.Max(hi.z, RampEnd * turn);
                    }
                    Piece best = null;
                    foreach (Piece p in Hall.pieces)
                        if (p.model == name && !used.Contains(p) && (best == null || Away(p, centre) < Away(best, centre)))
                            best = p;
                    Assert.IsNotNull(best, name + " in the layout");
                    used.Add(best);
                    foreach (string file in new[] { best.model, best.low })
                    {
                        Bounds b = Placed(best, file);
                        for (int k = 0; k < 3; k++)
                        {
                            string where = file + " at " + centre + ", axis " + "xyz"[k] + ": the model from " + b.min[k] + " to " + b.max[k]
                                + ", its box from " + lo[k] + " to " + hi[k];
                            Assert.LessOrEqual(Mathf.Abs(b.min[k] - lo[k]), Off + Rounding, where);
                            Assert.LessOrEqual(Mathf.Abs(b.max[k] - hi[k]), Off + Rounding, where);
                        }
                    }
                }
            }
        }

        static float Away(Piece p, Vector3 c) => new Vector2(p.at[0] - c.x, p.at[2] - c.z).sqrMagnitude;

        /// Half B is half A turned by 180 degrees: both teams see the same hall.
        [Test]
        public void BothHalvesAreTheSame()
        {
            Piece[] all = Hall.pieces;
            for (int i = 0; i + 1 < all.Length; i += 2)
            {
                Piece a = all[i], b = all[i + 1];
                Assert.AreEqual(a.model == "coach_1" ? "coach_2" : a.model, b.model);
                Assert.AreEqual(-a.at[0], b.at[0], 1e-4f, a.model);
                Assert.AreEqual(a.at[1], b.at[1], 1e-4f, a.model);
                Assert.AreEqual(-a.at[2], b.at[2], 1e-4f, a.model);
                Assert.AreEqual((a.turn + 180f) % 360f, b.turn, 1e-3f, a.model);
                Assert.AreEqual(a.layer, b.layer, a.model);
                Assert.AreEqual(a.shadow, b.shadow, a.model);
            }
            Assert.AreEqual("marks", all[all.Length - 1].model, "the paint of both halves is one model");
        }

        [Test]
        public void TheHallKeepsToItsTriangles()
        {
            int high = 0, low = 0, draws = 0;
            foreach (Piece p in Hall.pieces)
            {
                Mesh h = Model(p.model).mesh, l = Model(p.low).mesh;
                int a = Triangles(h), b = Triangles(l);
                Assert.LessOrEqual(a, OneModel, p.model);
                Assert.LessOrEqual(b, a, p.low);
                if (a > NeedsASimpleOne)
                    Assert.LessOrEqual(b, a * 0.75f, p.model + " is heavy: it needs a simple version for LOW");
                high += a;
                low += b;
                draws += h.subMeshCount;
            }
            Assert.LessOrEqual(high, WholeHall, "the whole hall");
            Assert.LessOrEqual(low, WholeHallOnLow, "the whole hall on LOW");
            Assert.LessOrEqual(draws, Draws, "the hall's draws");
        }

        /// The hall is painted for a sunny day: of what its models show as many square metres as are worth the word are blue, brick, apricot
        /// and white, and nearly nothing is green or teal (hue 105 to 210 in Lab, and not nearly grey). Outside stand trees.
        [Test]
        public void NothingLargeIsGreenOrTeal()
        {
            Vector3 Lab(Color c)
            {
                float r = Mathf.GammaToLinearSpace(c.r), g = Mathf.GammaToLinearSpace(c.g), b = Mathf.GammaToLinearSpace(c.b);
                float F(float v) => v > 0.008856f ? Mathf.Pow(v, 1f / 3f) : 7.787f * v + 16f / 116f;
                float x = F((0.4124564f * r + 0.3575761f * g + 0.1804375f * b) / 0.95047f), y = F(0.2126729f * r + 0.7151522f * g + 0.0721750f * b),
                    z = F((0.0193339f * r + 0.1191920f * g + 0.9503041f * b) / 1.08883f);
                return new Vector3(116f * y - 16f, 500f * (x - y), 200f * (y - z));
            }
            float floor = 0f, floorArea = 0f;
            foreach (string name in Models())
            {
                (Mesh mesh, Material[] _, Matrix4x4 _) = Model(name);
                Vector3[] at = mesh.vertices;
                Color[] paint = mesh.colors;
                int[] t = mesh.triangles;
                float all = 0f, green = 0f;
                for (int i = 0; i + 2 < t.Length; i += 3)
                {
                    float area = Vector3.Cross(at[t[i + 1]] - at[t[i]], at[t[i + 2]] - at[t[i]]).magnitude * 0.5f;
                    Vector3 lab = Lab((paint[t[i]] + paint[t[i + 1]] + paint[t[i + 2]]) / 3f);
                    float hue = Mathf.Repeat(Mathf.Atan2(lab.z, lab.y) * Mathf.Rad2Deg, 360f);
                    all += area;
                    if (new Vector2(lab.y, lab.z).magnitude > 8f && hue > 105f && hue < 210f)
                        green += area;
                    if (name == "floor")
                    {
                        floor += lab.x * area;
                        floorArea += area;
                    }
                }
                Assert.That(green / all, Is.LessThan(name.StartsWith("outside", StringComparison.Ordinal) ? 0.1f : 0.03f), name + ": the green part");
            }
            Assert.That(floor / floorArea, Is.GreaterThan(85f), "the floor's paint is light (its picture is the first hall's concrete)");
        }

        /// Two pictures of 1024 for the whole hall, in the phone's own compression, with their small copies.
        [Test]
        public void TheHallHasTwoPicturesOf1024()
        {
            string[] files = Directory.GetFiles(OnDisk, "*.png");
            Assert.AreEqual(2, files.Length, string.Join(", ", files));
            foreach (string name in new[] { "shed_atlas", "shed_marks" })
            {
                Texture2D t = Resources.Load<Texture2D>(Folder + name);
                Assert.IsNotNull(t, name);
                Assert.AreEqual(1024, t.width, name);
                Assert.AreEqual(1024, t.height, name);
                Assert.AreEqual(11, t.mipmapCount, name + ": all its small copies");
                Assert.AreEqual(TextureWrapMode.Repeat, t.wrapModeU, name + ": its bands go on along a wall");
                var importer = (TextureImporter)AssetImporter.GetAtPath(OnDisk + name + ".png");
                Assert.AreNotEqual(TextureImporterCompression.Uncompressed, importer.textureCompression, name);
                Assert.IsTrue(importer.sRGBTexture, name);
            }
        }

        /// What the hall adds to the app: the models' numbers and the two pictures (about 0.6 MB each on a phone).
        [Test]
        public void TheHallIsSmall()
        {
            long bytes = 0;
            foreach (string name in Models())
                bytes += Profiler.GetRuntimeMemorySizeLong(Model(name).mesh);
            Assert.Less(bytes, 12L * 1024 * 1024, "the models in memory");
            long files = 0;
            foreach (string f in Directory.GetFiles(OnDisk))
                if (!f.EndsWith(".meta", StringComparison.Ordinal))
                    files += new FileInfo(f).Length;
            Assert.Less(files, 6L * 1024 * 1024, "the files of the hall");
        }
    }
}
