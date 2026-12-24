// People lane, EditMode: the clothes of the first looks as they lie in their files. ROOKIE's T-shirt lies on his shoulders and
// ends in one level line (tools/character/tee_shape.py), and the hood of BLAZE RUNNER has no hole
// (tools/character/meshy_mend.py), and no point of our own people's bodies stands out alone. Measured on the models at rest,
// in metres, the clothes by rays against their triangles.
using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core.Rules.Character;

namespace WolfArena.Game.Tests
{
    public sealed class ClothesTests
    {
        static (Vector3[] points, int[] triangles) Mesh(string glb, params string[] names)
        {
            var model = Resources.Load<GameObject>(glb);
            Assert.That(model, Is.Not.Null, glb);
            var points = new List<Vector3>();
            var triangles = new List<int>();
            foreach (SkinnedMeshRenderer r in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (names.Length > 0 && !names.Contains(r.name))
                    continue;
                int first = points.Count;
                points.AddRange(r.sharedMesh.vertices);
                triangles.AddRange(r.sharedMesh.triangles.Select(i => i + first));
            }
            Assert.That(triangles, Is.Not.Empty, glb + ": " + string.Join(", ", names));
            return (points.ToArray(), triangles.ToArray());
        }

        /// How far from the start a ray first meets the mesh, from either side of its triangles; infinite when it misses.
        static float Ray((Vector3[] points, int[] triangles) mesh, Vector3 from, Vector3 to)
        {
            float first = float.PositiveInfinity;
            for (int i = 0; i < mesh.triangles.Length; i += 3)
            {
                Vector3 a = mesh.points[mesh.triangles[i]], ab = mesh.points[mesh.triangles[i + 1]] - a, ac = mesh.points[mesh.triangles[i + 2]] - a;
                Vector3 h = Vector3.Cross(to, ac), s = from - a, q = Vector3.Cross(s, ab);
                float det = Vector3.Dot(ab, h);
                if (Mathf.Abs(det) < 1e-12f)
                    continue;
                float u = Vector3.Dot(s, h) / det, v = Vector3.Dot(to, q) / det, t = Vector3.Dot(ac, q) / det;
                if (u >= 0f && v >= 0f && u + v <= 1f && t > 0f)
                    first = Mathf.Min(first, t);
            }
            return first;
        }

        /// Points at one place are one: the number of each point's place.
        static int[] Places(Vector3[] points)
        {
            var places = new Dictionary<Vector3Int, int>();
            return points.Select(p =>
            {
                var key = Vector3Int.RoundToInt(p * 100000f);
                if (!places.TryGetValue(key, out int n))
                    places[key] = n = places.Count;
                return n;
            }).ToArray();
        }

        [Test]
        public void TheFirstShirtLiesOnTheShoulders()
        {
            // it stood 10 to 16 mm off the shoulders all round and the game grows it by 6 more: two balloons
            var shirt = Mesh(CharacterModel.GlbPath, "Outfit_default_Top");
            var skin = Mesh(CharacterModel.GlbPath, "Body_Torso", "Body_Head", "Body_ArmsUpper");
            Assert.That(shirt.triangles.Length / 3, Is.EqualTo(2068), "the Godot game's shirt has as many triangles");
            foreach (float x in new[] { -0.23f, -0.21f, -0.19f, -0.17f, -0.15f, -0.13f, 0.13f, 0.15f, 0.17f, 0.19f, 0.21f, 0.23f })
                foreach (float z in new[] { -0.02f, 0f, 0.02f })
                {
                    var above = new Vector3(x, 2f, z);
                    float off = Ray(skin, above, Vector3.down) - Ray(shirt, above, Vector3.down);
                    Assert.That(off, Is.InRange(0.001f, 0.008f), "over the shoulder at " + x + ", " + z + ": metres between the shirt and the skin");
                }
        }

        [Test]
        public void TheFirstShirtEndsInOneLevelLine()
        {
            // its lower edge was in teeth, as if torn: 28 mm from the highest to the lowest point
            var (points, triangles) = Mesh(CharacterModel.GlbPath, "Outfit_default_Top");
            int[] at = Places(points);              // an edge that only one triangle has is the shirt's own edge
            var edges = new Dictionary<(int, int), (int count, int a, int b)>();
            for (int i = 0; i < triangles.Length; i++)
            {
                int a = triangles[i], b = triangles[i % 3 == 2 ? i - 2 : i + 1];
                var key = (Math.Min(at[a], at[b]), Math.Max(at[a], at[b]));
                edges[key] = (edges.TryGetValue(key, out var e) ? e.count + 1 : 1, a, b);
            }
            var hem = edges.Values.Where(e => e.count == 1 && points[e.a].y < 1.1f && points[e.b].y < 1.1f).ToList();
            Assert.That(hem, Has.Count.GreaterThan(30), "the edge goes all round him");
            float low = hem.Min(e => Mathf.Min(points[e.a].y, points[e.b].y)), high = hem.Max(e => Mathf.Max(points[e.a].y, points[e.b].y));
            Assert.That(high - low, Is.LessThan(0.012f), "from the lowest to the highest point of the edge");
            Assert.That(hem.Max(e => Mathf.Abs(points[e.a].y - points[e.b].y)), Is.LessThan(0.003f), "from one point of the edge to the next");
        }

        [Test]
        public void TheHoodOfBlazeRunnerHasNoHole()
        {
            // on his left a triangle of the outer shell was missing: one looked at the dark lining, 73 to 106 mm from his middle
            var body = Mesh("Art/character/meshy/orange");
            foreach (float side in new[] { 1f, -1f })
                for (float y = 1.53f; y < 1.551f; y += 0.005f)
                    for (float z = 0.012f; z < 0.033f; z += 0.005f)
                    {
                        float far = 1f - Ray(body, new Vector3(side, y, z), Vector3.left * side);
                        Assert.That(far, Is.InRange(0.110f, 0.150f), "the white shell from the side at " + side + ", " + y + ", " + z);
                    }
        }

        [Test]
        public void NoPointOfOurOwnPeopleStandsOutLikeANeedle()
        {
            // one point of CHEEL's left glove stood 10 cm out of the middle of the six round it: a thin blade under his wrist
            var needles = new List<string>();
            LookInfo[] ours = Looks.All.Where(l => l.Id.StartsWith("w_", StringComparison.Ordinal) || l.Id.StartsWith("m_", StringComparison.Ordinal)).ToArray();
            Assert.That(ours, Has.Length.GreaterThanOrEqualTo(4));
            foreach (LookInfo look in ours)
            {
                var (points, triangles) = Mesh("Art/character/meshy/" + look.Body);
                int[] at = Places(points);
                var place = new Vector3[at.Max() + 1];
                for (int i = 0; i < points.Length; i++)
                    place[at[i]] = points[i];
                HashSet<int>[] round = place.Select(_ => new HashSet<int>()).ToArray();
                for (int i = 0; i < triangles.Length; i++)
                {
                    int a = at[triangles[i]], b = at[triangles[i % 3 == 2 ? i - 2 : i + 1]];
                    if (a != b && round[a].Add(b))
                        round[b].Add(a);
                }
                for (int i = 0; i < place.Length; i++)
                {
                    Vector3[] to = round[i].Select(n => place[n] - place[i]).ToArray();
                    Vector3 line = to.Aggregate(Vector3.zero, (sum, d) => sum + d.normalized);
                    // every point it hangs on is more than 12 mm away, and all of them lie one way
                    if (to.Length >= 3 && to.All(d => d.magnitude > 0.012f && Vector3.Angle(line, d) < 25f))
                        needles.Add(look.Name + " at " + place[i].ToString("F3"));
                }
            }
            Assert.That(needles, Is.Empty, string.Join("\n", needles));
        }
    }
}
