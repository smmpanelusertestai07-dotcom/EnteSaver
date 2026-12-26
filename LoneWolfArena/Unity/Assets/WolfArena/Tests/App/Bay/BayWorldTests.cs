// MONSOON BAY as it is drawn: what is in view from its places and landings stays under the limits of the level, and the player stands.
using System;
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using WolfArena.Core;
using WolfArena.Core.Rules.Bay;
using WolfArena.Core.Rules.Map;
using WolfArena.Core.Rules.Motion;
using WolfArena.Game;
using WolfArena.Game.Bay;
using WolfArena.Game.World;

namespace WolfArena.App.Tests
{
    public class BayWorldTests
    {
        GameObject root;
        BayMatch match;
        Camera camera;

        [SetUp]
        public void Up()
        {
            root = new GameObject("Bay test");
            camera = new GameObject("Camera", typeof(Camera)).GetComponent<Camera>();
            camera.transform.SetParent(root.transform, false);
            match = BayMatch.Create(root.transform, camera, null);
        }

        [TearDown]
        public void Down() => UnityEngine.Object.DestroyImmediate(root);

        /// <summary>After a match in the second hall the big map has its own light, not that hall's.</summary>
        [Test]
        public void ItsColoursAreTheSameAfterAMatchInTheSecondHall()
        {
            Vector4 haze = Shader.GetGlobalVector(MapLook.FogColorId);
            Down();
            GameMaps.Create(Maps.CoachShed);
            Assert.That(MapStyle.Current, Is.SameAs(MapStyle.Of(Maps.CoachShed)), "the hall's look is on");
            Up();
            Assert.That(MapStyle.Current, Is.SameAs(MapStyle.Of(Maps.First)));
            Assert.That(Shader.GetGlobalVector(MapLook.FogColorId), Is.EqualTo(haze));
        }

        /// <summary>The drawn pieces and triangles a camera of 16:9 at `at` looking along `yaw` has in view.</summary>
        (int draws, int triangles) InView(Vector3 at, float yaw)
        {
            camera.transform.SetPositionAndRotation(at, Quaternion.Euler(6f, yaw, 0f));
            camera.aspect = 16f / 9f;
            camera.fieldOfView = 60f;
            match.World.Frame(1f);
            Plane[] planes = GeometryUtility.CalculateFrustumPlanes(camera);
            float[] cull = camera.layerCullDistances;
            Vector3 ahead = camera.transform.forward;
            int draws = 0, triangles = 0;
            foreach (MeshRenderer r in match.World.Root.GetComponentsInChildren<MeshRenderer>())
                if (r.enabled && GeometryUtility.TestPlanesAABB(planes, r.bounds))
                {
                    Vector3 e = r.bounds.extents;                     // (the engine leaves out what begins behind its layer's end of the view)
                    float near = Vector3.Dot(r.bounds.center - at, ahead) - Mathf.Abs(ahead.x) * e.x - Mathf.Abs(ahead.y) * e.y - Mathf.Abs(ahead.z) * e.z, end = cull[r.gameObject.layer];
                    if (end > 0f && near > end)
                        continue;
                    draws++;
                    triangles += (int)(r.GetComponent<MeshFilter>().sharedMesh.GetIndexCount(0) / 3);
                }
            return (draws, triangles);
        }

        [TestCase(0, 70, 90000)]
        [TestCase(1, 100, 170000)]
        [TestCase(2, 120, 250000)]
        [TestCase(3, 120, 250000)]
        public void FromFortyPlacesNoMoreIsDrawnThanTheLevelMayCost(int level, int draws, int triangles)
        {
            match.World.ApplyQuality(level);
            int most = 0, mostTriangles = 0;
            BayMap map = match.World.Map;
            string where = "";
            for (int i = 0; i < 40; i++)
            {
                BayPlace p = map.Places[i % map.Places.Length];
                float a = i * 73f;
                Vector3 at = i < 20 ? new Vector3(p.X + 18f * Mathf.Sin(a), p.Field >= 0 && i < 9 ? 10.5f : 5f, -p.Z + 18f * Mathf.Cos(a))
                    : new Vector3(map.Landings[i - 20].X, map.Landings[i - 20].Y + 1.6f, -map.Landings[i - 20].Z);
                for (int turn = 0; turn < 8; turn++)
                {
                    var (d, t) = InView(at, turn * 45f);
                    if (d > most)
                        where = at + " turned " + turn * 45;
                    most = Math.Max(most, d);
                    mostTriangles = Math.Max(mostTriangles, t);
                }
            }
            Debug.Log("bay level " + level + ": at most " + most + " draws, " + mostTriangles + " triangles of " + match.World.Triangles + "; most at " + where);
            Assert.LessOrEqual(most, draws);
            Assert.LessOrEqual(mostTriangles, triangles);
        }

        [Test]
        public void TheTownIsFewPiecesAndSmallInTheMemory()
        {
            BayWorld world = match.World;
            Assert.LessOrEqual(world.Pieces, 220);
            Assert.Less(world.Corners * 28L, 24L << 20, "the town's corners fill more than 24 MB");
            foreach (MeshFilter f in world.Root.GetComponentsInChildren<MeshFilter>())
            {
                Assert.IsFalse(f.name.StartsWith("Small -") || f.name.StartsWith("Fine -"), "what a flood takes away is one piece a group: " + f.name);
                if (f.name.StartsWith("Piece ") || f.name.StartsWith("Small ") || f.name.StartsWith("Fine "))
                    Assert.AreEqual(28, f.sharedMesh.GetVertexBufferStride(0), f.name);
            }
        }

        /// <summary>The engine leaves a piece out of the picture by its box alone: the box holds all that is drawn in it.</summary>
        [Test]
        public void TheBoxOfEveryPieceHoldsAllOfIt()
        {
            BayWorld world = match.World;
            var boxes = new List<Bounds>();
            foreach (MeshRenderer r in world.Root.GetComponentsInChildren<MeshRenderer>(true))
                if (r.name.StartsWith("Piece ") || r.name.StartsWith("Small ") || r.name.StartsWith("Fine "))
                {
                    Assert.Greater(r.bounds.size.magnitude, 0.01f, r.name + " has an empty box");
                    boxes.Add(new Bounds(r.bounds.center, r.bounds.size + Vector3.one * 0.02f));
                }
            BayProps finished = BayProps.Load(world.Map);
            int seen = 0;
            for (int i = 0; i < world.Map.Shapes.Length; i++)
            {
                BayShape s = world.Map.Shapes[i];
                if (s.Form != BayForm.Box || (s.Flags & (BayShape.HIDDEN | BayShape.GROUND)) != 0 || (s.Hides & 16) != 0 || (finished != null && finished.Takes(i))
                    || !s.Body(out var c, out var h, out var x, out var y, out var z))
                    continue;
                Vector3 top = At(c) + At(y) * h.y, side = At(x) * h.x, front = At(z) * h.z;
                Assert.IsTrue(boxes.Exists(b => b.Contains(top + side + front) && b.Contains(top + side - front) && b.Contains(top - side + front) && b.Contains(top - side - front)), "no piece reaches to all of shape " + i + " at " + top);
                seen++;
            }
            finished?.Dispose();
            Assert.Greater(seen, 1000);
            Vector3 At(GVec3 v) => new Vector3(v.x, v.y, -v.z);
        }

        [Test]
        public void NothingSmallIsMissingNearTheCamera()
        {
            BayWorld world = match.World;
            for (int level = 0; level < 4; level++)
            {
                world.ApplyQuality(level);
                Assert.Greater(BayWorld.SMALL[level], BayWorld.FINE[level]);
                foreach (BaySpot l in world.Map.Landings)
                {
                    Vector3 at = BayWorld.Spot(l);
                    InView(at, 0f);
                    foreach (MeshRenderer r in world.Root.GetComponentsInChildren<MeshRenderer>())
                        if (r.name.StartsWith("Small ") || r.name.StartsWith("Fine "))
                        {
                            Vector3 near = r.bounds.ClosestPoint(at) - at;
                            near.y = 0f;
                            Assert.AreEqual(near.magnitude < (r.name[0] == 'S' ? BayWorld.SMALL : BayWorld.FINE)[level], r.enabled, r.name + " on level " + level);
                        }
                }
            }
        }

        [Test]
        public void TheRainFallsFromMediumUpAndOnlyFartherOffUnderARoof()
        {
            Transform rain = match.World.Root.transform.Find("Rain");
            Assert.IsNotNull(rain, "there is no rain over the bay");
            var drops = rain.GetComponent<MeshRenderer>();
            for (int level = 0; level < 4; level++)
            {
                match.World.ApplyQuality(level);
                Assert.AreEqual(level > 0, drops.enabled, "level " + level);
                Assert.AreEqual(level > 0, Shader.GetGlobalVector("_BayWind").x > 0f, "the leaves sway on level " + level);
            }
            Assert.IsNotNull(match.World.Root.transform.Find("Smoke and birds"));
            BayHouse h = match.World.Map.Houses[0];
            InView(new Vector3(h.X, h.Y + 1.6f, -h.Z), 0f);
            Assert.Greater(drops.sharedMaterial.GetFloat("_Near"), 5f, "it rains in the room");
            InView(new Vector3(0f, 30f, 0f), 0f);
            Assert.Less(drops.sharedMaterial.GetFloat("_Near"), 2f, "no rain near the camera in the open");
            foreach (string name in new[] { "BayWorld", "BayWater", "BayFar", "BaySky", "BayRain", "BayAir" })
                Assert.IsTrue(Resources.Load<Shader>(name) != null && Resources.Load<Shader>(name).isSupported, name + " does not run here");
        }

        [UnityTest]
        public IEnumerator ThePlayerStandsAtTheBoatsRunsInlandAndTheGroundStopsABullet()
        {
            for (int i = 0; i < 30; i++)
                yield return new WaitForFixedUpdate();
            Assert.AreEqual(1.35f, match.You.transform.localPosition.y, 0.1f);
            Assert.IsTrue(Physics.Raycast(match.You.transform.position + Vector3.up, Vector3.down, out RaycastHit hit, 3f, 1 << Layers.World));
            Assert.AreEqual(1.35f, hit.point.y, 0.05f);
            Assert.AreEqual("bay_map", match.MinimapTexture.name, "the small map shows the bare ground");
            Assert.AreEqual(1024, match.MinimapTexture.width);
            Vector3 from = match.You.transform.localPosition;
            match.You.MoveDir = new Vector2(0f, 1f);
            match.You.SetSprint(true);
            for (int i = 0; i < 60; i++)
                yield return new WaitForFixedUpdate();
            Assert.Less(match.You.transform.localPosition.magnitude, from.magnitude - 3f, "he does not run inland from the boats");
            foreach (BayPlace p in match.World.Map.Places)
                if (p.Field >= 0)
                    Assert.IsTrue(Physics.Raycast(new Vector3(p.X, 60f, -p.Z), Vector3.down, 60f, 1 << Layers.World), p.Name);
        }
    }

    /// <summary>
    /// The windows of the houses (BayPanes) are closed for the camera and for nothing else: each pane fills an opening of the map's own
    /// walls, and a man with his back at a window is seen from his side of the wall.
    /// </summary>
    public class BayPanesTests
    {
        const float DT = 1f / 30f;

        GameObject root;
        BayMatch match;

        [OneTimeSetUp]
        public void Up()
        {
            root = new GameObject("Bay panes test");
            var camera = new GameObject("Camera", typeof(Camera)).GetComponent<Camera>();
            camera.transform.SetParent(root.transform, false);
            match = BayMatch.Create(root.transform, camera, null);
            Physics.SyncTransforms();
        }

        [OneTimeTearDown]
        public void Down() => UnityEngine.Object.DestroyImmediate(root);

        readonly struct Pane
        {
            public readonly Vector3 Middle, Through, Along;      // the middle of its outer face; into the house; sideways
            public readonly float Half, High;
            public Pane(BoxCollider outer, BoxCollider inner)
            {
                Transform t = outer.transform;
                Vector3 a = t.TransformPoint(outer.center), b = t.TransformPoint(inner.center);
                Through = (b - a).normalized;
                Along = Vector3.Cross(Vector3.up, Through);
                Middle = a;
                Half = Mathf.Max(outer.size.x, outer.size.z) * 0.5f;
                High = outer.size.y;
            }
        }

        List<Pane> Panes()
        {
            var all = new List<Pane>();
            foreach (Transform t in match.World.Root.GetComponentsInChildren<Transform>())
                if (t.gameObject.layer == PlayerCamera.PANE_LAYER)
                {
                    BoxCollider[] of = t.GetComponents<BoxCollider>();
                    for (int i = 0; i + 1 < of.Length; i += 2)
                        all.Add(new Pane(of[i], of[i + 1]));
                }
            return all;
        }

        static bool Wall(Vector3 from, Vector3 through) => Physics.Raycast(from - through * 0.1f, through, 0.4f, 1 << Layers.World);

        [Test]
        public void EachPaneFillsAnOpeningOfTheMapsOwnWalls()
        {
            List<Pane> panes = Panes();
            int floors = 0;
            foreach (BayHouse h in match.World.Map.Houses)
                floors += h.Floors == 1 ? 4 : 4 + 5 * (h.Floors - 1);
            Assert.That(panes.Count, Is.EqualTo(floors).And.GreaterThan(40));
            var wrong = new List<string>();
            foreach (Pane p in panes)
            {
                Vector3 up = Vector3.up * (p.High * 0.5f);
                int open = 0, shut = 0;
                foreach (float x in new[] { -0.8f, 0f, 0.8f })
                    foreach (float y in new[] { -0.8f, 0f, 0.8f })
                        open += Wall(p.Middle + p.Along * (p.Half * x) + up * y, p.Through) ? 0 : 1;
                foreach (Vector3 edge in new[] { p.Along * (p.Half + 0.05f), -p.Along * (p.Half + 0.05f), up * (1f + 0.05f / up.y), -up * (1f + 0.05f / up.y) })
                    shut += Wall(p.Middle + edge, p.Through) ? 1 : 0;
                if (open < 9 || shut < 4)
                    wrong.Add($"{p.Middle}: open at {open} of 9 places, wall at {shut} of 4 edges");
            }
            Assert.That(wrong, Is.Empty, string.Join("\n", wrong));
        }

        [Test]
        public void NothingButTheCameraMeetsAPane()
        {
            foreach (Pane p in Panes())
            {
                Vector3 from = p.Middle - p.Through * 0.1f;
                Assert.That(Physics.Raycast(from, p.Through, 0.4f), Is.False, "a ray of anyone else's at " + p.Middle);
                Assert.That(Physics.SphereCast(from, 0.1f, p.Through, out _, 0.4f), Is.False, "a throw");
                Assert.That(Physics.Raycast(from, p.Through, 0.4f, Layers.HitscanMask, QueryTriggerInteraction.Collide), Is.False, "a shot");
                Assert.That(Physics.Raycast(from, p.Through, 0.4f, 1 << PlayerCamera.PANE_LAYER, QueryTriggerInteraction.Collide), Is.True, "the camera");
            }
        }

        // his back at the window, half a metre from the wall, on either side of it; then he walks along the wall past it
        [Test]
        public void HisBackAtAWindowHeIsSeenFromHisOwnSideOfTheWall([Values(false, true)] bool online, [Values(1, -1)] int side)
        {
            int asked = 0;
            foreach (Pane p in Panes())
            {
                Vector3 off = -p.Through * side;       // (from the wall to him)
                Vector3 face = side > 0 ? p.Middle : p.Middle + p.Through * 0.25f;
                Vector3 feet = face + off * 0.5f;
                feet.y = p.Middle.y - p.High * 0.5f - 0.95f;
                if (Physics.CheckCapsule(feet + Vector3.up * 0.5f, feet + Vector3.up * 1.7f, 0.3f, 1 << Layers.World))
                    continue;                          // (something stands there)
                if (!Physics.Raycast(feet + Vector3.up * 0.5f, Vector3.down, 1f, 1 << Layers.World))
                    continue;                          // (outside upstairs)
                asked++;
                PlayerCamera rig = NewRig(online);
                double yaw = -Math.Atan2(off.x, off.z);
                for (int i = -20; i <= 20; i++)
                    foreach (double turn in new[] { 0.0, 0.5, -0.5 })
                    {
                        Picture(rig, feet + Vector3.Cross(Vector3.up, off) * (i * 0.08f), yaw + turn);
                        Vector3 lens = rig.Camera.transform.position;
                        Assert.That(Vector3.Dot(lens - face, off), Is.GreaterThan(-0.02f), $"the window at {p.Middle}, {i * 0.08f:0.00} m along the wall, turned {turn}: the lens at {lens}");
                    }
                UnityEngine.Object.DestroyImmediate(rig.Camera.gameObject);
            }
            TestContext.WriteLine(asked + " windows");
            Assert.That(asked, Is.GreaterThan(20));
        }

        PlayerCamera NewRig(bool online)
        {
            var go = new GameObject("Bay panes test eye", typeof(Camera));
            go.transform.SetParent(root.transform, false);
            return new PlayerCamera(go.GetComponent<Camera>()) { RoomRig = online };
        }

        static void Picture(PlayerCamera rig, Vector3 feet, double yaw)
        {
            if (!rig.RoomRig && rig.NeedsSweep(yaw, 0.0))
            {
                rig.SyncAim(yaw, 0.0);
                rig.ProcessSpring();
            }
            rig.Follow(feet, PlayerCamera.CAM_HEIGHT, yaw, 0.0, Stance.Stand, false, DT);
            if (rig.RoomRig)
                rig.SweepNow();
        }
    }
}
