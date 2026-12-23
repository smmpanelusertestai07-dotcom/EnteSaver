using System.Collections.Generic;
using System.IO;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules.Combat;
using WolfArena.Core.Rules.Motion;
using Object = UnityEngine.Object;

namespace WolfArena.Game.Tests
{
    /// <summary>
    /// The thrown grenade and the throw's arc through Unity's physics against Goldens/Combat/grenade.json (Godot's own
    /// grenade.gd and player.gd on main 041233d, over a floor whose top is at y 0): a grenade let go at the golden's
    /// launch flies as Godot's tick by tick (the world's damping, then the gravity, and Godot's CCD stopping it at the
    /// floor: Grenade.PhysicsTick before PhysX's step) up to its first bounce, bounces off the floor as Godot's (PhysX's
    /// contact on the ball's surface) without going through it, rolls on and goes off on the tick 181 (its fuse in
    /// doubles) where Godot's does; the player's grenade_arc() (its points and where it lands) for each of the golden's
    /// aims; its model's materials, Godot's own (Goldens/World/glb_dump.json) on the world's shader.
    /// </summary>
    [Category("Golden")]
    public class GrenadeTests
    {
        GameObject root;
        Camera camera;
        SimulationMode keepMode;
        Vector3 keepGravity;

        static GDict golden;

        static GDict Golden()
        {
            if (golden != null)
                return golden;
            golden = Read("Combat", "grenade.json");
            Assert.That(golden["main"], Is.EqualTo("041233d"));
            return golden;
        }

        static GDict Read(string folder, string file)
        {
            string dir = Directory.GetCurrentDirectory();
            while (dir != null && !File.Exists(Path.Combine(dir, "Goldens", folder, file)))
                dir = Path.GetDirectoryName(dir);
            Assert.That(dir, Is.Not.Null, "Goldens/" + folder + "/" + file + " above " + Directory.GetCurrentDirectory());
            string text = File.ReadAllText(Path.Combine(dir, "Goldens", folder, file), Encoding.UTF8);
            Assert.That(GodotJson.TryParse(text, out object data, out int line, out string error), Is.True, "line " + line + ": " + error);
            return (GDict)data;
        }

        static List<object> L(object o) => (List<object>)o;
        static float F(object o) => (float)(double)o;

        static Vector3 U(object v)
        {
            var l = L(v);
            return GodotSpace.ToUnity(new GVec3(F(l[0]), F(l[1]), F(l[2])));
        }

        [SetUp]
        public void MakeTheFloor()
        {
            Services.Reset();
            keepMode = Physics.simulationMode;
            keepGravity = Physics.gravity;
            Physics.gravity = new Vector3(0f, -9.8f, 0f);       // (ProjectSetup's: Godot's 9.8)
            root = new GameObject("GrenadeTests");
            var floor = new GameObject("Floor") { layer = Layers.World };
            floor.transform.SetParent(root.transform, false);
            floor.transform.localPosition = new Vector3(0f, -1f, 0f);
            floor.AddComponent<BoxCollider>().size = new Vector3(400f, 2f, 400f);
            camera = new GameObject("GrenadeTests camera", typeof(Camera)).GetComponent<Camera>();
            Physics.SyncTransforms();
        }

        [TearDown]
        public void RemoveTheFloor()
        {
            foreach (Grenade g in Object.FindObjectsByType<Grenade>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                Object.DestroyImmediate(g.gameObject);
            foreach (EffectsRunner r in Object.FindObjectsByType<EffectsRunner>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                r.Release();
                Object.DestroyImmediate(r.gameObject);
            }
            foreach (var r in root.GetComponentsInChildren<Renderer>())
                Object.DestroyImmediate(r.sharedMaterial);
            Object.DestroyImmediate(root);
            Object.DestroyImmediate(camera.gameObject);
            Physics.simulationMode = keepMode;
            Physics.gravity = keepGravity;
            Physics.SyncTransforms();
            Services.Reset();
        }

        [Test]
        public void ItFliesAsGodotsBouncesOffTheFloorAndGoesOffOnTheTick181()
        {
            GDict flight = (GDict)Golden()["flight"];
            GDict start = (GDict)flight["start"];
            List<object> rows = L(flight["rows"]);
            Physics.simulationMode = SimulationMode.Script;
            Grenade g = Grenade.Spawn(root.transform, null, U(start["position"]), U(start["linear_velocity"]));
            // (the golden's own spin for the random one: the bounce turns part of it into its roll, up to 0.13 m/s of it)
            g.Body.angularVelocity = -U(start["angular_velocity"]);
            Assert.That(g.Body.mass, Is.EqualTo(0.45f));
            Assert.That(g.Body.linearDamping, Is.Zero, "Godot's damping is PhysicsTick's");
            int firstBounce = -1;
            float lowest = float.MaxValue;
            bool upAgain = false;
            for (int k = 0; k < rows.Count; k++)
            {
                List<object> r = L(rows[k]);
                int tick = (int)(double)r[0];
                if ((bool)r[7] && firstBounce < 0)
                    firstBounce = tick;
                g.PhysicsTick(FighterMotion.Dt);
                Assert.That(g.Exploded, Is.False, "tick " + tick);
                Physics.Simulate((float)FighterMotion.Dt);
                Assert.That(g.Fuse, Is.EqualTo((double)r[8]).Within(1e-12), "the fuse after tick " + tick);
                if (firstBounce < 0)
                {
                    // the free flight, and the tick before the first bounce: Godot's CCD stops it just within the floor
                    Vector3 want = GodotSpace.ToUnity(new GVec3(F(r[1]), F(r[2]), F(r[3])));
                    Vector3 wantV = GodotSpace.ToUnity(new GVec3(F(r[4]), F(r[5]), F(r[6])));
                    Assert.That((g.Body.position - want).magnitude, Is.LessThan(2e-3f), "tick " + tick + ": its place");
                    Assert.That((g.Body.linearVelocity - wantV).magnitude, Is.LessThan(2e-3f), "tick " + tick + ": its velocity");
                }
                if (tick == firstBounce)
                {
                    // PhysX's bounce off the floor with its contact on the ball's surface, as Godot's (GodotContacts)
                    Vector3 wantV = GodotSpace.ToUnity(new GVec3(F(r[4]), F(r[5]), F(r[6])));
                    Assert.That(g.Body.linearVelocity.z, Is.EqualTo(wantV.z).Within(0.1f), "the bounce rolls on at Godot's speed");
                    Assert.That(g.Body.linearVelocity.y, Is.EqualTo(wantV.y).Within(0.1f), "and goes up as Godot's (bounce 0.35)");
                }
                lowest = Mathf.Min(lowest, g.Body.position.y);
                if (firstBounce > 0 && g.Body.linearVelocity.y > 0.5f)
                    upAgain = true;
            }
            Assert.That(firstBounce, Is.EqualTo(110), "Godot's first contact");
            Assert.That(upAgain, Is.True, "it bounced back up (bounce 0.35)");
            // Godot's lowest is 0.035 m (tick 137): its CCD lets the ball's lower side into the floor, never through it
            Assert.That(lowest, Is.GreaterThan(0.02f), "never through the floor");
            List<object> lastRow = L(rows[rows.Count - 1]);
            Vector3 godotEnd = GodotSpace.ToUnity(new GVec3(F(lastRow[1]), F(lastRow[2]), F(lastRow[3])));
            float apart = (g.Body.position - godotEnd).magnitude;
            Debug.Log("WolfArena test: the grenade goes off " + GStr.Num(apart, 3) + " m from Godot's (PhysX's bounces)");
            // (after the bounce it rolls on as Godot's, 7 m in 70 ticks: 2 cm apart along it, its random spin's drift aside)
            Assert.That(apart, Is.LessThan(0.5f), "where it goes off: near Godot's");
            g.PhysicsTick(FighterMotion.Dt);
            Assert.That(g.Exploded, Is.True, "the tick " + (rows.Count + 1));
            Assert.That(g == null, Is.True, "gone");
            Assert.That(rows.Count + 1, Is.EqualTo((int)(double)flight["gone_at_tick"]));
        }

        /// The GLB's own materials know nothing of the map's look: with the glow on the frag's body would be nearly black and
        /// its metal light blue.
        [Test]
        public void ItsModelHasGodotsMaterialsOnTheWorldsShader()
        {
            var want = new Dictionary<string, GDict>();
            foreach (object o in L(Read("World", "glb_dump.json")["materials"]))
                if ((string)((GDict)o)["file"] == "grenade.glb")
                    want.Add((string)((GDict)o)["name"], (GDict)o);
            Assert.That(want.Keys, Is.EquivalentTo(new[] { "GrenadeBody", "Metal" }));
            Grenade g = Grenade.Spawn(root.transform, null, Vector3.up, Vector3.zero);
            var seen = new List<string>();
            foreach (Renderer r in g.GetComponentsInChildren<Renderer>(true))
                foreach (Material m in r.sharedMaterials)
                {
                    seen.Add(m.name);
                    Assert.That(m.shader.name, Is.EqualTo("WolfArena/World Map"), m.name);
                    GDict w = want[m.name];
                    Vector4 colour = m.GetVector("_BaseColor");
                    List<object> albedo = L(w["albedo_color"]);
                    for (int k = 0; k < 4; k++)
                        Assert.That(colour[k], Is.EqualTo(F(albedo[k])).Within(1e-3f), m.name + ": albedo_color, channel " + k);
                    Assert.That(m.GetFloat("_Metallic"), Is.EqualTo(F(w["metallic"])).Within(1e-5f), m.name + ": metallic");
                    Assert.That(m.GetFloat("_Roughness"), Is.EqualTo(F(w["roughness"])).Within(1e-5f), m.name + ": roughness");
                    Assert.That(m.GetFloat("_Cull"), Is.EqualTo((float)UnityEngine.Rendering.CullMode.Off), m.name + ": cull_mode disabled");
                    Assert.That((double)w["cull_mode"], Is.EqualTo(2.0));
                }
            Assert.That(seen, Is.EquivalentTo(want.Keys));
        }

        [Test]
        public void TheArcIsGodotsForEachAim()
        {
            var world = new MotionWorld();
            world.AddBox(new GVec3(0f, -0.5f, 0f), new GVec3(200f, 0.5f, 200f), 0f);
            Player p = Player.Create(root.transform, camera, world);
            p.ResetForRound(Vector3.zero, 0.0);
            foreach (object o in L(Golden()["arc"]))
            {
                var row = (GDict)o;
                p.AimYaw = (double)row["aim_yaw"];
                p.AimPitch = (double)row["aim_pitch"];
                string at = "aim " + GStr.Num(p.AimYaw) + " / " + GStr.Num(p.AimPitch);
                IReadOnlyList<Vector3> arc = p.GrenadeArc();
                List<object> points = L(row["points"]);
                Assert.That(arc.Count, Is.EqualTo(points.Count), at + ": its points");
                for (int i = 0; i < points.Count; i++)
                    Assert.That((arc[i] - U(points[i])).magnitude, Is.LessThan(1e-3f), at + ": point " + i);
                Assert.That((p.ArcNormal - U(row["normal"])).magnitude, Is.LessThan(1e-4f), at + ": arc_normal");
            }
        }
    }
}
