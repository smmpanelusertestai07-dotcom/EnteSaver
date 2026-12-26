// People lane, EditMode: JUGNU's long hair and her outline (tools/character/jugnu_hair.py). Her hair was tied up under the
// goggles, and from ten metres she looked like a man. What one sees of her body at rest is looked up with rays, in the
// colours of her own map: of the whole mesh, and of the two simpler ones a far fighter is drawn with. (In the mesh as Unity
// has it her left side is at x below 0; she looks along z.)
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace WolfArena.Game.Tests
{
    public sealed class JugnuHairTests
    {
        const string Body = "Art/character/meshy/jugnu", Map = "Assets/WolfArena/Resources/Art/character/meshy/jugnu_albedo.jpg";

        /// The whole mesh, and the levels of detail that follow it.
        static readonly int[] Levels = { 0, 1, 2 };

        Vector3[] points;
        Vector2[] uvs;
        int[][] triangles;
        Mesh mesh;
        Texture2D colours;

        [OneTimeSetUp]
        public void Load()
        {
            SkinnedMeshRenderer r = Resources.Load<GameObject>(Body).GetComponentInChildren<SkinnedMeshRenderer>(true);
            mesh = r.sharedMesh;
            points = mesh.vertices;
            uvs = mesh.uv;
            CharacterDetail.Level[] far = Resources.Load<CharacterDetail>(Body + "_far").Of(r.name, 0);
            triangles = new[] { mesh.triangles }.Concat(far.Take(Levels.Length - 1).Select(l => l.Indices.Select(i => (int)i).ToArray())).ToArray();
            colours = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            Assert.That(ImageConversion.LoadImage(colours, File.ReadAllBytes(Map)), Is.True);
        }

        [OneTimeTearDown]
        public void LetItGo() => Object.DestroyImmediate(colours);

        /// Where a ray first meets her, and the colour there; false when it misses her.
        bool See(int level, Vector3 from, Vector3 to, out Vector3 at, out Color colour)
        {
            float first = float.PositiveInfinity;
            Vector2 uv = default;
            int[] list = triangles[level];
            for (int i = 0; i < list.Length; i += 3)
            {
                int p = list[i], q = list[i + 1], r = list[i + 2];
                Vector3 a = points[p], ab = points[q] - a, ac = points[r] - a, h = Vector3.Cross(to, ac), s = from - a, k = Vector3.Cross(s, ab);
                float det = Vector3.Dot(ab, h);
                if (Mathf.Abs(det) < 1e-12f)
                    continue;
                float u = Vector3.Dot(s, h) / det, v = Vector3.Dot(to, k) / det, t = Vector3.Dot(ac, k) / det;
                if (u < 0f || v < 0f || u + v > 1f || t <= 0f || t >= first)
                    continue;
                first = t;
                uv = uvs[p] * (1f - u - v) + uvs[q] * u + uvs[r] * v;
            }
            at = from + to * first;
            colour = float.IsInfinity(first) ? default : colours.GetPixelBilinear(uv.x, uv.y);
            return !float.IsInfinity(first);
        }

        static bool Dark(Color c) => Mathf.Max(c.r, Mathf.Max(c.g, c.b)) < 0.3f;

        static bool Marigold(Color c) => c.r > 0.4f && c.r > c.g * 1.25f && c.b < 0.35f;

        /// The jacket's front between the two straps of her harness, from the chest strap to the collar: all of it was lime.
        [TestCaseSource(nameof(Levels))]
        public void AThickPlaitLiesOnTheFrontOfHerJacket(int level)
        {
            for (int y = 126; y <= 146; y += 2)
            {
                int hair = 0;
                for (int x = -50; x <= 50; x += 5)
                    if (See(level, new Vector3(x / 1000f, y / 100f, 1f), Vector3.back, out _, out Color c) && Dark(c))
                        hair++;
                Assert.That(hair * 5, Is.InRange(20, 65), "millimetres of hair across, " + y + " cm above the floor");
            }
        }

        [TestCase(0)]
        [TestCase(1)]
        public void ABandOfMarigoldTiesItsEnd(int level)
        {
            int seen = 0;
            for (int y = 121; y <= 126; y++)
                for (int x = -50; x <= 50; x += 5)
                    if (See(level, new Vector3(x / 1000f, y / 100f, 1f), Vector3.back, out _, out Color c) && Marigold(c))
                        seen++;
            Assert.That(seen, Is.GreaterThanOrEqualTo(8), "of the places 5 by 10 mm over the plait's end");
        }

        /// From the front, beside her neck and chin: there a gun held low across the chest hides nothing. All of it was air or collar.
        [TestCaseSource(nameof(Levels))]
        public void HairHangsOnBothSidesOfHerNeck(int level)
        {
            foreach (int side in new[] { -1, 1 })
                for (int y = 152; y <= 162; y += 2)
                {
                    int hair = 0;
                    for (int x = 45; x <= 110; x += 5)
                        if (See(level, new Vector3(side * x / 1000f, y / 100f, 1f), Vector3.back, out _, out Color c) && Dark(c))
                            hair++;
                    Assert.That(hair * 5, Is.GreaterThanOrEqualTo(15), "millimetres of hair on her " + (side < 0 ? "left, " : "right, ") + y + " cm above the floor");
                }
        }

        [TestCaseSource(nameof(Levels))]
        public void HairLiesOverBothEars(int level)
        {
            foreach (float side in new[] { -1f, 1f })
                for (int y = 161; y <= 165; y++)
                    for (int z = 10; z <= 30; z += 10)
                    {
                        string where = (side < 0 ? "left" : "right") + " ear, " + y + " cm above the floor, " + z + " mm forward";
                        Assert.That(See(level, new Vector3(side, y / 100f, z / 1000f), Vector3.left * side, out _, out Color c), Is.True, where);
                        Assert.That(Dark(c), Is.True, where + ": " + c);
                    }
        }

        /// The arms reach far out of the jacket in every pose: hair that hung on them would be torn from the plait.
        [Test]
        public void NoHairInFrontOfHerHangsOnAnArm()
        {
            var bones = Resources.Load<GameObject>(Body).GetComponentInChildren<SkinnedMeshRenderer>(true).bones.Select(b => b.name).ToArray();
            BoneWeight[] weights = mesh.boneWeights;
            int hair = 0;
            for (int i = 0; i < points.Length; i++)
            {
                // the plait stands off the jacket by its own thickness, and its colours are her hair's or the band's
                Vector3 p = points[i];
                Color c = colours.GetPixelBilinear(uvs[i].x, uvs[i].y);
                if (p.y < 1.2f || p.y > 1.45f || p.z < 0.1f || Mathf.Abs(p.x) > 0.055f || !(Dark(c) || Marigold(c)))
                    continue;
                hair++;
                BoneWeight w = weights[i];
                foreach (var (bone, share) in new[] { (w.boneIndex0, w.weight0), (w.boneIndex1, w.weight1), (w.boneIndex2, w.weight2), (w.boneIndex3, w.weight3) })
                    if (share > 0f)
                        Assert.That(bones[bone], Does.Match("^(spine|neck|head|clavicle)"), "a point of the plait at " + p.ToString("F3"));
            }
            Assert.That(hair, Is.GreaterThan(150), "the plait's points");
        }

        /// A woman's outline on the skeleton everybody has: the shoulder falls towards the arm, the waist goes in over the hips.
        [Test]
        public void HerShouldersFallAndHerWaistGoesIn()
        {
            foreach (float side in new[] { -1f, 1f })
            {
                Assert.That(See(0, new Vector3(0.21f * side, 2f, 0f), Vector3.down, out Vector3 at, out _), Is.True);
                Assert.That(at.y, Is.InRange(1.41f, 1.44f), "her shoulder 21 cm from the middle");
            }
            float wide = 0f;
            for (int z = -30; z <= 40; z += 10)
                if (See(0, new Vector3(-1f, 1.14f, z / 1000f), Vector3.right, out Vector3 left, out _) && See(0, new Vector3(1f, 1.14f, z / 1000f), Vector3.left, out Vector3 right, out _))
                    wide = Mathf.Max(wide, right.x - left.x);
            Assert.That(wide, Is.InRange(0.30f, 0.327f), "metres across her waist");
        }

        [Test]
        public void SheKeepsToTwentyThousandTriangles() => Assert.That(triangles[0].Length / 3, Is.InRange(19000, 20000));

        /// The importer takes nothing away at an open edge, in none of the simpler bodies: hair with open ends kept its triangles
        /// while her own arms and legs lost theirs.
        [Test]
        public void HerHairIsClosedLikeTheRestOfHer()
        {
            var places = new Dictionary<Vector3, int>();
            int Place(int point)
            {
                if (!places.TryGetValue(points[point], out int place))
                    places.Add(points[point], place = places.Count);
                return place;
            }
            var sides = new Dictionary<(int, int), int>();
            for (int i = 0; i < triangles[0].Length; i++)
            {
                int a = Place(triangles[0][i]), b = Place(triangles[0][i % 3 == 2 ? i - 2 : i + 1]);
                (int, int) edge = (Mathf.Min(a, b), Mathf.Max(a, b));
                sides.TryGetValue(edge, out int n);
                sides[edge] = n + 1;
            }
            Assert.That(sides.Values.Count(n => n < 2), Is.Zero, "edges with a triangle on one side only");
        }
    }
}
