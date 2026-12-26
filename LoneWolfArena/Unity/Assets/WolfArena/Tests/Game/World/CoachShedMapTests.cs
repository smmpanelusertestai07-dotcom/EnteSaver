// mapslot lane: COACH SHED in the engine (Game.World.CoachShedBuilder over DataMap): its colliders are its data's boxes; the
// bots' navigation mesh is one net over the floor, the platform and both coaches, with every ramp, door and mouth on it and
// nothing on top of what stands about; both sides have the same way; where a fighter stands a bot comes too; the bots' cover
// points; and its picture: few batches, of the shaders the warm-up draws.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.AI;
using WolfArena.Core.Rules.Map;
using WolfArena.Game.World;
using Object = UnityEngine.Object;

namespace WolfArena.Game.Tests.World
{
    public class CoachShedMapTests
    {
        const float Deck = CoachShed.DECK;
        const int World = 1 << Layers.World;

        GameObject parent;
        CoachShedBuilder map;

        [SetUp]
        public void BuildIt()
        {
            NavMesh.RemoveAllNavMeshData();
            parent = new GameObject("CoachShedMapTests");
            map = new CoachShedBuilder();
            map.Build(parent.transform);
            Physics.SyncTransforms();
        }

        [TearDown]
        public void RemoveIt()
        {
            map.Dispose();
            Object.DestroyImmediate(parent);
            Physics.SyncTransforms();
            NavMesh.RemoveAllNavMeshData();
        }

        // Godot space to the engine's, written out
        static Vector3 U(double x, double y, double z) => new Vector3((float)x, (float)y, (float)-z);

        static string At(Vector3 p) => string.Format(CultureInfo.InvariantCulture, "({0:0.##}, {1:0.##}, {2:0.##})", p.x, p.y, -p.z);

        static void None(List<string> problems, string what)
        {
            if (problems.Count > 0)
                Assert.Fail(problems.Count + " " + what + ":\n" + string.Join("\n", problems.Take(40)));
        }

        // ---------------------------------------------------------------- the boxes

        [Test]
        public void EveryBoxOfTheDataStandsAsOneCollider()
        {
            MapData data = map.Data;
            Assert.That(data, Is.SameAs(CoachShed.Data));
            Assert.That(map.Colliders.Count, Is.EqualTo(data.Boxes.Length));
            foreach (MapBox b in data.Boxes)
            {
                BoxCollider c = map.Colliders[b.Index];
                string what = "box " + b.Index + " (" + CoachShed.Pieces[b.Index] + ")";
                Assert.That(c.gameObject.layer, Is.EqualTo(Layers.World), what);
                Assert.That(c.enabled, Is.EqualTo(!b.Barrier), what + ": the barriers are down before the match");
                Vector3[] corners = Corners(c).ToArray();
                foreach (double sx in new[] { -1.0, 1.0 })
                    foreach (double sy in new[] { -1.0, 1.0 })
                        foreach (double sz in new[] { -1.0, 1.0 })
                        {
                            double x = sx * b.Hx, y = sy * b.Hy, z = sz * b.Hz;
                            Vector3 p = U(b.Cx + x * b.Xx + y * b.Yx + z * b.Zx, b.Cy + x * b.Xy + y * b.Yy + z * b.Zy, b.Cz + x * b.Xz + y * b.Yz + z * b.Zz);
                            Assert.That(corners.Min(q => Vector3.Distance(p, q)), Is.LessThan(2e-4f), what + ": its corner at " + At(p));
                        }
            }
        }

        static IEnumerable<Vector3> Corners(BoxCollider c)
        {
            for (int i = 0; i < 8; i++)
                yield return c.transform.TransformPoint(c.center + Vector3.Scale(c.size * 0.5f, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1)));
        }

        // ---------------------------------------------------------------- the bots' ground

        static bool OnMesh(Vector3 p, float reach, out Vector3 at)
        {
            bool met = NavMesh.SamplePosition(p, out NavMeshHit hit, reach, NavMesh.AllAreas);
            at = hit.position;
            return met;
        }

        // the bots' way from one place to another, m (infinite: none)
        static float Way(Vector3 from, Vector3 to)
        {
            var path = new NavMeshPath();
            if (!OnMesh(from, 0.8f, out Vector3 a) || !OnMesh(to, 0.8f, out Vector3 b)
                || !NavMesh.CalculatePath(a, b, NavMesh.AllAreas, path) || path.status != NavMeshPathStatus.PathComplete)
                return float.PositiveInfinity;
            float sum = 0f;
            Vector3[] corners = path.corners;
            for (int i = 1; i < corners.Length; i++)
                sum += Vector3.Distance(corners[i - 1], corners[i]);
            return sum;
        }

        // whether a body of this radius and height stands at `feet` with floor under its middle
        static bool Fits(Vector3 feet, float radius, float height) =>
            !Physics.CheckCapsule(feet + Vector3.up * (radius + 0.03f), feet + Vector3.up * (height - radius), radius, World, QueryTriggerInteraction.Ignore)
            && Floor(feet);

        static bool Floor(Vector3 feet) => Physics.Raycast(feet + Vector3.up * 0.1f, Vector3.down, 0.15f, World, QueryTriggerInteraction.Ignore);

        // whether there is floor under all of a body of this radius
        static bool FloorAll(Vector3 feet, float radius) =>
            Enumerable.Range(0, 8).All(i => Floor(feet + Quaternion.Euler(0f, 45f * i, 0f) * Vector3.forward * radius));

        // whether one walks onto what is under `feet`: the floor, the platform, a coach's (not the top of what stands about)
        bool Ground(Vector3 feet)
        {
            foreach (MapBox b in map.Data.Boxes)
            {
                ShedPiece piece = CoachShed.Pieces[b.Index];
                if ((piece == ShedPiece.Floor || piece == ShedPiece.Platform || piece == ShedPiece.CoachFloor)
                    && Math.Abs(feet.x - b.Cx) <= b.Hx && Math.Abs(-feet.z - b.Cz) <= b.Hz && Math.Abs(feet.y - (b.Cy + b.Hy)) < 0.01)
                    return true;
            }
            return false;
        }

        static IEnumerable<Vector3> Grid(double step)
        {
            for (double x = -26.5; x <= 26.5; x += step)
                for (double z = -13.5; z <= 13.5; z += step)
                    foreach (double y in new double[] { 0.0, Deck })
                        yield return U(x, y, z);
        }

        [Test]
        public void EveryDoorRampAndMouthIsOnTheBotsWayOnBothSides()
        {
            map.Nav.Bake(false);
            var ways = new (string Name, Vector3 From, Vector3 To, float Most)[]
            {
                ("out of the start room", U(-23, 0, 11), U(-18, 0, 11), 6f),
                ("up the platform's ramp", U(-13.6, 0, 1.1), U(-9, Deck, 1.1), 5.6f),
                ("from the platform into the coach", U(-7.5, Deck, 1.5), U(-7.5, Deck, 3.9), 3.1f),
                ("past the coach's partition", U(-7.4, Deck, 4.6), U(-2.6, Deck, 4.8), 5.8f),
                ("out of the coach's end onto its deck", U(-2.4, Deck, 4.3), U(0.8, Deck, 4.3), 4f),
                ("from the coach to its lane", U(-2.5, Deck, 4.8), U(-2.5, 0, 9.7), 5.9f),
                ("from the platform onto the deck", U(1.6, Deck, 1.5), U(1.6, Deck, 3.8), 2.9f),
                ("along the lane behind the coach", U(-14, 0, 7.4), U(6, 0, 7.4), 23f),
            };
            var problems = new List<string>();
            foreach ((string name, Vector3 from, Vector3 to, float most) in ways)
                foreach (float turn in new[] { 1f, -1f })
                {
                    var half = new Vector3(turn, 1f, turn);
                    float way = Way(Vector3.Scale(from, half), Vector3.Scale(to, half));
                    if (way > most)
                        problems.Add(name + (turn > 0f ? "" : " (side B)") + ": " + way.ToString("0.00", CultureInfo.InvariantCulture) + " m, not " + most.ToString("0.0", CultureInfo.InvariantCulture));
                }
            None(problems, "ways a bot does not have");
        }

        [Test]
        public void TheMeshIsOneNetOverEveryGroundAndOverNothingElse()
        {
            map.Nav.Bake(false);
            NavMeshTriangulation t = NavMesh.CalculateTriangulation();
            Assert.That(t.vertices, Is.Not.Empty);
            Assert.That(t.vertices.Max(v => v.y), Is.LessThan(Deck + 0.5f), "no mesh on top of what stands about");
            Assert.That(t.vertices.Max(v => Mathf.Abs(v.x)), Is.LessThan(CoachShed.HX + CoachShed.AL_D), "none outside");
            Assert.That(t.vertices.Max(v => Mathf.Abs(v.z)), Is.LessThan(CoachShed.HZ), "none outside");
            double area = 0.0;
            for (int i = 0; i + 2 < t.indices.Length; i += 3)
                area += Vector3.Cross(t.vertices[t.indices[i + 1]] - t.vertices[t.indices[i]], t.vertices[t.indices[i + 2]] - t.vertices[t.indices[i]]).magnitude * 0.5;
            Debug.Log("WolfArena test: COACH SHED's navigation mesh: " + area.ToString("0", CultureInfo.InvariantCulture) + " m2, " + t.indices.Length / 3 + " triangles");
            Assert.That(area, Is.InRange(560.0, 900.0), "m2 for the bots");

            var problems = new List<string>();
            int places = 0;
            foreach (Vector3 p in Grid(1.0))
            {
                if (!Fits(p, 0.55f, 1.75f) || !Ground(p) || !FloorAll(p, 0.55f))
                    continue;
                places++;
                if (float.IsPositiveInfinity(Way(map.SpawnA, p)))
                    problems.Add(At(p));
            }
            Assert.That(places, Is.GreaterThan(450));
            None(problems, "places a bot's body fits and no way leads to from a start");
        }

        [Test]
        public void ABotComesToEveryPlaceAFighterStandsOnFoot()
        {
            map.Nav.Bake(false);
            var problems = new List<string>();
            int places = 0, nooks = 0;
            foreach (Vector3 p in Grid(0.25))
            {
                if (!Fits(p, 0.36f, 1.8f) || !Ground(p))
                    continue;
                places++;
                // a bot's body is wider than a fighter's and keeps off an edge: it looks into a nook from beside or below it
                if (!OnMesh(p, 1.5f, out Vector3 at))
                    problems.Add(At(p));
                else if (Mathf.Abs(at.y - p.y) > 0.6f || new Vector2(at.x - p.x, at.z - p.z).magnitude > 0.6f)
                    nooks++;
            }
            Debug.Log("WolfArena test: COACH SHED: " + places + " places on foot, " + nooks + " of them in nooks a bot only looks into");
            Assert.That(places, Is.GreaterThan(9000));
            None(problems, "places a fighter fits and a bot does not come near");
            Assert.That(nooks, Is.LessThan(places / 50), "places a bot only comes near");
        }

        [Test]
        public void BothSidesHaveTheSameWayToTheMiddleAndToEachOther()
        {
            map.Nav.Bake(false);
            float across = Way(map.SpawnA, map.SpawnB);
            Debug.Log("WolfArena test: COACH SHED from start to start: " + across.ToString("0.0", CultureInfo.InvariantCulture) + " m");
            Assert.That(across, Is.InRange(50f, 60f), "about ten seconds at a sprint");
            foreach (Vector3 to in new[] { U(0, Deck, 0), U(-8, Deck, 1), U(2, Deck, 4), U(-3, 0, 8.6), U(0, 0, -7.5) })
            {
                float a = Way(map.SpawnA, to), b = Way(map.SpawnB, Vector3.Scale(to, new Vector3(-1f, 1f, -1f)));
                Assert.That(a, Is.LessThan(70f), At(to));
                Assert.That(b, Is.EqualTo(a).Within(0.6f), "to " + At(to) + " and to its copy");
            }
        }

        [Test]
        public void TheBotsCoverPointsStandBesideCoversOnTheirGround()
        {
            map.Nav.Bake(false);
            IReadOnlyList<Vector3> points = map.CoverPoints;
            Assert.That(points.Count, Is.InRange(80, 260));
            var problems = new List<string>();
            foreach (Vector3 p in points)
            {
                if (!Fits(p, 0.4f, 1.75f))
                    problems.Add(At(p) + ": no room");
                if (!OnMesh(p, 0.9f, out Vector3 at) || Mathf.Abs(at.y - p.y) > 0.6f)
                    problems.Add(At(p) + ": off the mesh");
                if (!Enumerable.Range(0, 8).Any(i => Physics.Raycast(p + Vector3.up * 0.7f, Quaternion.Euler(0f, 45f * i, 0f) * Vector3.forward, 1.6f, World, QueryTriggerInteraction.Ignore)))
                    problems.Add(At(p) + ": nothing to hide behind");
            }
            None(problems, "cover points that are none");
            // a bot looks at the first 40 within 20 m (Bot.FindCover): some of them are near wherever it stands
            foreach (Vector3 from in new[] { map.SpawnA, map.SpawnB, U(0, Deck, 0), U(-15, 0, -8), U(15, 0, 8), U(-5, 0, 9), U(5, 0, -9), U(-7.5, Deck, 4.4) })
            {
                Vector3[] seen = points.Where(p => Vector3.Distance(p, from) <= 20f && Vector3.Distance(p, from) >= 1.5f).Take(40).ToArray();
                Assert.That(seen.Min(p => Vector3.Distance(p, from)), Is.LessThan(9f), "from " + At(from));
            }
        }

        // ---------------------------------------------------------------- the picture

        // what a phone compiles a material's program for: its shader and the keywords it turns on
        static string Variant(Material m) => m.shader.name + " " + string.Join(" ", m.shaderKeywords.OrderBy(k => k, StringComparer.Ordinal));

        static Material[] MaterialsOf(GameObject root) =>
            root.GetComponentsInChildren<Renderer>(true).SelectMany(r => r.sharedMaterials).ToArray();

        static int Triangles(Renderer r) =>
            r.GetComponent<MeshFilter>() is MeshFilter f && f.sharedMesh != null
                ? Enumerable.Range(0, f.sharedMesh.subMeshCount).Sum(i => (int)f.sharedMesh.GetIndexCount(i) / 3) : 0;

        // what one picture of the whole hall costs without shadows: its draw calls and its triangles
        (int Draws, int Triangles) Cost()
        {
            Renderer[] on = map.Root.GetComponentsInChildren<Renderer>(false).Where(r => r.enabled).ToArray();
            return (on.Sum(r => r.sharedMaterials.Length), on.Sum(Triangles));
        }

        [Test]
        public void ItsPictureNeedsOnlyTheShadersTheWarmUpDraws()
        {
            Material[] materials = MaterialsOf(map.Root);
            Assert.That(materials, Has.All.Not.Null);
            // the warm-up draws the first arena (ShaderWarmup.BuildStage): what this one needs is compiled with it
            IGameMap first = GameMaps.Create(Maps.First);
            first.Build(parent.transform);
            var warm = new HashSet<string>(MaterialsOf(first.Root).Select(Variant), StringComparer.Ordinal);
            first.Dispose();
            foreach (Material m in materials.Distinct())
                Assert.That(warm, Does.Contain(Variant(m)), m.name);
        }

        [Test]
        public void ThePictureStaysInsideItsBudgetAndLowDrawsTheLightHalf()
        {
            map.SetBarriers(true);
            map.ApplyQuality(3);
            (int highDraws, int highTriangles) = Cost();
            map.ApplyQuality(0);
            (int lowDraws, int lowTriangles) = Cost();
            string seen = "HIGH " + highDraws + " draws, " + highTriangles + " triangles; LOW " + lowDraws + " draws, " + lowTriangles + " triangles";
            Assert.That(highDraws, Is.LessThanOrEqualTo(80), seen);
            Assert.That(highTriangles, Is.LessThanOrEqualTo(100000), seen);
            Assert.That(lowDraws, Is.LessThanOrEqualTo(80), seen);
            Assert.That(lowTriangles, Is.LessThanOrEqualTo(highTriangles * 0.6), seen);
            map.ApplyQuality(3);
            Assert.That(Cost(), Is.EqualTo((highDraws, highTriangles)), "and back");
            map.SetBarriers(false);
            Assert.That(Cost().Draws, Is.LessThan(highDraws), "the barriers' wall and fog");
            TestContext.WriteLine(seen);
        }
    }
}
