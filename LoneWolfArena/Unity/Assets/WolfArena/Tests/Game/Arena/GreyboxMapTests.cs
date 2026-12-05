using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using WolfArena.Core;

namespace WolfArena.Game.Tests
{
    /// <summary>
    /// The TRAINING GROUND greybox (unity/arena STEP 1b) against Goldens/Arena/greybox.json, which Godot 4.7.2 wrote
    /// by running map_builder.gd at the pin: the shell's 19 box colliders (kind, centre, size, turn), each built as a
    /// collider on Layers.World and a drawn box on its Godot visual layer, the spawns, name, rect and zone, the sun.
    /// </summary>
    public class GreyboxMapTests
    {
        const float Mm = 1e-4f;          // 0.1 mm
        Dictionary<string, object> golden;
        GameObject parent;

        [OneTimeSetUp]
        public void LoadTheGolden()
        {
            golden = Golden.Load("greybox.json");
        }

        [TearDown]
        public void RemoveTheMap()
        {
            if (parent == null)
                return;
            foreach (var r in parent.GetComponentsInChildren<Renderer>())
                Object.DestroyImmediate(r.sharedMaterial);
            Object.DestroyImmediate(parent);
        }

        GreyboxMap Build()
        {
            parent = new GameObject("GreyboxMapTests");
            var map = new GreyboxMap();
            map.Build(parent.transform);
            return map;
        }

        static float TurnBetween(float a, float b) => Mathf.Abs(Mathf.DeltaAngle(a * Mathf.Rad2Deg, b * Mathf.Rad2Deg));

        [Test]
        public void TheConstantsAreMapBuilders()
        {
            var c = Golden.Obj(golden["constants"]);
            Assert.That(GreyboxMap.HX, Is.EqualTo(Golden.F(c["HX"])));
            Assert.That(GreyboxMap.HZ, Is.EqualTo(Golden.F(c["HZ"])));
            Assert.That(GreyboxMap.WALL_H, Is.EqualTo(Golden.F(c["WALL_H"])));
            Assert.That(GreyboxMap.AL_D, Is.EqualTo(Golden.F(c["AL_D"])));
            Assert.That(GreyboxMap.AL_HW, Is.EqualTo(Golden.F(c["AL_HW"])));
            Assert.That(GreyboxMap.AL_H, Is.EqualTo(Golden.F(c["AL_H"])));
            Assert.That(GreyboxMap.ZONE_START_R, Is.EqualTo(Golden.F(c["ZONE_START_R"])));
        }

        [Test]
        public void TheBoxesAreMapBuildersColliders()
        {
            var expected = Golden.List(golden["boxes"]);
            var boxes = GreyboxMap.Boxes();
            Assert.That(boxes.Count, Is.EqualTo(19), "3 floors, 12 walls, 2 alcove ceilings, 2 lintels");
            Assert.That(boxes.Count, Is.EqualTo(expected.Count));
            for (int i = 0; i < boxes.Count; i++)
            {
                var e = Golden.Obj(expected[i]);
                var box = boxes[i];
                Assert.That(box.Kind, Is.EqualTo(Golden.S(e["kind"])), "box " + i);
                Golden.Near(box.Center, Golden.G(e["center"]), Mm, "box " + i + " (" + box.Kind + ") centre");
                Golden.Near(box.Size, Golden.G(e["size"]), Mm, "box " + i + " (" + box.Kind + ") size");
                Assert.That(TurnBetween(box.Yaw, Golden.F(e["yaw"])), Is.LessThan(1e-3f), "box " + i + " (" + box.Kind + ") turn");
            }
        }

        [Test]
        public void EachBoxIsAColliderOnWorldAndADrawnBox()
        {
            var map = Build();
            var expected = Golden.List(golden["boxes"]);
            var root = map.Root.transform;
            Assert.That(root.parent, Is.SameAs(parent.transform));
            Assert.That(root.childCount, Is.EqualTo(expected.Count + 1), "the boxes and the sun");
            for (int i = 0; i < expected.Count; i++)
            {
                var e = Golden.Obj(expected[i]);
                string kind = Golden.S(e["kind"]);
                string what = "box " + i + " (" + kind + ")";
                var t = root.GetChild(i);
                int layer = kind == "floor" ? Layers.World : kind == "alcove_ceiling" ? Layers.Roof : Layers.Walls;
                Assert.That(t.gameObject.layer, Is.EqualTo(layer), what + ": its renderer's layer");
                var renderer = t.GetComponent<MeshRenderer>();
                Assert.That(renderer, Is.Not.Null, what);
                Assert.That(renderer.shadowCastingMode, Is.EqualTo(ShadowCastingMode.Off), what + " casts no shadow");
                Assert.That(renderer.sharedMaterial.shader.name, Is.EqualTo(Greybox.ShaderName), what);
                Assert.That(t.GetComponent<MeshFilter>().sharedMesh, Is.SameAs(Greybox.PrimitiveMesh(PrimitiveType.Cube)), what);

                var colliders = t.GetComponentsInChildren<Collider>();
                Assert.That(colliders, Has.Length.EqualTo(1), what + ": one collider");
                var box = colliders[0] as BoxCollider;
                Assert.That(box, Is.Not.Null, what + ": a box collider");
                Assert.That(box.gameObject.layer, Is.EqualTo(Layers.World), what + ": every map collider is on World");
                var bt = box.transform;
                Golden.Near(bt.TransformPoint(box.center), Golden.U(e["center"]), Mm, what + " centre");
                var size = Golden.G(e["size"]);
                Golden.Near(Vector3.Scale(bt.lossyScale, box.size), new Vector3(size.x, size.y, size.z), Mm, what + " size");
                // its own axes: Godot's Basis(UP, yaw) columns X = (cos, 0, -sin) and Z = (sin, 0, cos), mirrored
                float yaw = Golden.F(e["yaw"]);
                var x = GodotSpace.ToUnity(new GVec3(Mathf.Cos(yaw), 0f, -Mathf.Sin(yaw)));
                var z = GodotSpace.ToUnity(new GVec3(Mathf.Sin(yaw), 0f, Mathf.Cos(yaw)));
                Golden.Near(bt.TransformDirection(Vector3.right), x, 1e-5f, what + " x axis");
                Golden.Near(-bt.TransformDirection(Vector3.forward), z, 1e-5f, what + " z axis (Godot's +Z is Unity's -Z)");
            }
        }

        [Test]
        public void TheSpawnsNameRectAndZoneAreMapBuilders()
        {
            var map = new GreyboxMap();
            Assert.That(map.MapName, Is.EqualTo(Golden.S(golden["map_name"])));
            var rect = Golden.List(golden["map_rect"]);
            Assert.That(map.MapRect.x, Is.EqualTo(Golden.F(rect[0])).Within(1e-5f));
            Assert.That(map.MapRect.y, Is.EqualTo(Golden.F(rect[1])).Within(1e-5f));
            Assert.That(map.MapRect.width, Is.EqualTo(Golden.F(rect[2])).Within(1e-5f));
            Assert.That(map.MapRect.height, Is.EqualTo(Golden.F(rect[3])).Within(1e-5f));
            Golden.Near(map.SpawnA, Golden.U(golden["spawn_a"]), 1e-6f, "spawn A");
            Golden.Near(map.SpawnA, new Vector3(-23f, 0f, 0f), 1e-6f, "spawn A in Unity space");
            Assert.That(map.SpawnAYaw, Is.EqualTo(Golden.F(golden["spawn_a_yaw"])).Within(1e-6f));
            Golden.Near(map.SpawnB, Golden.U(golden["spawn_b"]), 1e-6f, "spawn B");
            Assert.That(map.SpawnBYaw, Is.EqualTo(Golden.F(golden["spawn_b_yaw"])).Within(1e-6f));
            Golden.Near(map.ZoneCenter, Golden.U(golden["zone_center"]), 1e-6f, "zone centre");
            Assert.That(map.ZoneStartRadius, Is.EqualTo(Golden.F(golden["zone_start_radius"])));
            Assert.That(map.Obstacles, Is.Empty, "the shell leaves no footprint");
            Assert.That(map.CoverPoints, Is.Empty);
            Assert.That(map.BarrierBodies(), Is.Empty, "the greybox has no spawn barriers");
            Assert.That(map.Root, Is.Null, "nothing is built before Build");
        }

        [Test]
        public void TheSunAndTheBackgroundAreMapBuilders()
        {
            var map = Build();
            var g = Golden.Obj(golden["sun"]);
            var sun = map.Sun;
            Assert.That(sun, Is.Not.Null);
            Assert.That(sun.transform.parent, Is.SameAs(map.Root.transform));
            Assert.That(sun.type, Is.EqualTo(LightType.Directional));
            Golden.Near(sun.transform.forward, Golden.U(g["direction"]), 1e-5f, "the sun's direction");
            Assert.That(sun.intensity, Is.EqualTo(Golden.F(g["energy"])).Within(1e-6f));
            var color = Golden.List(g["color"]);
            Assert.That(sun.color.r, Is.EqualTo(Golden.F(color[0])).Within(1e-6f));
            Assert.That(sun.color.g, Is.EqualTo(Golden.F(color[1])).Within(1e-6f));
            Assert.That(sun.color.b, Is.EqualTo(Golden.F(color[2])).Within(1e-6f));
            Assert.That((bool)g["shadow"], Is.True);
            Assert.That(sun.shadows, Is.Not.EqualTo(LightShadows.None));
            Assert.That(sun.cullingMask & (1 << Layers.Walls), Is.Zero, "the sun leaves the walls out");
            foreach (int lit in new[] { Layers.World, Layers.Roof, Layers.Actors })
                Assert.That(sun.cullingMask & (1 << lit), Is.Not.Zero, "the sun lights layer " + lit);
            var bg = Golden.List(golden["background"]);
            Assert.That(GreyboxMap.Background.r, Is.EqualTo(Golden.F(bg[0])).Within(1e-6f));
            Assert.That(GreyboxMap.Background.g, Is.EqualTo(Golden.F(bg[1])).Within(1e-6f));
            Assert.That(GreyboxMap.Background.b, Is.EqualTo(Golden.F(bg[2])).Within(1e-6f));
        }

        [Test]
        public void BuildRunsOnce()
        {
            var map = Build();
            Assert.Throws<System.InvalidOperationException>(() => map.Build(parent.transform));
        }
    }
}
