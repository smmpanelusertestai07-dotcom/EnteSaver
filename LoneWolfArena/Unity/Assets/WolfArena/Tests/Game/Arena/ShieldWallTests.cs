using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using WolfArena.Core;
using WolfArena.Core.Rules.Motion;
using GodotVec = WolfArena.Game.World.GodotVec;
using MapKit = WolfArena.Game.World.MapKit;
using Object = UnityEngine.Object;

namespace WolfArena.Game.Tests
{
    /// <summary>
    /// The shield wall (ShieldWall, ShieldWallMesh, ShieldWallBoxes: unity/arena STEP 2a) against
    /// Goldens/Arena/shield_wall.json, Godot's own shield_wall.gd at the pin (make_shield.gd): its constants; wall_mesh()'s
    /// noise and mesh (vertices, normals, triangles) and the Unity mesh made of it; a wall put down as deploy_shield puts
    /// one (its place and turn, its three box colliders on Layers.Shield where Godot's shapes stand, the movement's three
    /// boxes, the slab at 0.04 of its height in its own material, no shadow, the group, the deploy sound); the form tween's
    /// height through FORM_TIME; its life as Godot's _process, take_bullet and take_explosion run it (the flash, the
    /// damage, breaking at 0 HP with its sound, melting away at the end of LIFETIME with its fade); the shots', the sight
    /// checks' and the camera's rays meeting it and a body walking into it stopping. What it is made of is the game's own
    /// (Tools/ported_from/own_look.txt): sand bags, solid, their picture level and upright on both faces; the bags' and the
    /// ghost's shaders built for the phone's graphics APIs, the bags on a map lit and shown as the map's surfaces; the
    /// warm-up node. Its going (Object.Destroy, its boxes leaving the movement's world) is PlayMode's: ShieldWallSceneTests.
    /// </summary>
    public class ShieldWallTests
    {
        // (recorded at the speeds of that day: these runs are played at them; the game's own: FighterSpeedsTests)
        IDisposable speeds;

        [OneTimeSetUp]
        public void AtTheSpeedsOfTheRecording() => speeds = FighterMotion.Speeds(4.6, 5.5, 1.6, 0.7, 0.7);

        [OneTimeTearDown]
        public void BackToTheGamesSpeeds() => speeds.Dispose();

        static readonly UnityEditor.Rendering.ShaderCompilerPlatform[] PhoneApis =
        {
            UnityEditor.Rendering.ShaderCompilerPlatform.Vulkan, UnityEditor.Rendering.ShaderCompilerPlatform.GLES3x,
        };

        static GDict golden;

        GameObject parent;
        RecordingAudio audio;

        static GDict G => golden ??= Golden.Load("shield_wall.json");

        static GDict Placed => Golden.Obj(G["placed"]);

        [SetUp]
        public void MakeTheScene()
        {
            Services.Reset();
            audio = new RecordingAudio();
            Services.Register<IAudio>(audio);
            parent = new GameObject("ShieldWallTests");
        }

        [TearDown]
        public void RemoveTheScene()
        {
            // the materials made here: each wall's own (Godot frees it with the node; Unity's OnDestroy, which EditMode
            // does not send), a body's, and the shared ghost and warm-up bags (made again when next asked for)
            var made = new HashSet<Material>();
            foreach (var r in parent.GetComponentsInChildren<Renderer>())
                made.Add(r.sharedMaterial);
            foreach (var m in made)
                if (m != null)
                    Object.DestroyImmediate(m);
            Object.DestroyImmediate(parent);
            // the effects' runner the walls' dust and torn jute made (a root object of the scene)
            foreach (EffectsRunner r in Object.FindObjectsByType<EffectsRunner>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                r.Release();
                Object.DestroyImmediate(r.gameObject);
            }
            Physics.SyncTransforms();
            Services.Reset();
        }

        // A wall put down as the golden's (its place and facing, Godot space, in Unity space) into `world`.
        ShieldWall PlaceGoldens(MotionWorld world) =>
            ShieldWall.Place(parent.transform, world, Golden.U(Placed["at"]), Golden.U(Placed["fwd"]));

        // a floor of the map (a container's roof, a ramp: turned downward to the north by `slope` degrees), the middle of its top at `at`
        void Floor(Vector3 at, float wide, float deep, float slope = 0f)
        {
            var go = new GameObject("Floor") { layer = Layers.World };
            go.transform.SetParent(parent.transform, false);
            go.transform.localRotation = Quaternion.Euler(slope, 0f, 0f);
            go.transform.localPosition = at - go.transform.up * 0.1f;
            go.AddComponent<BoxCollider>().size = new Vector3(wide, 0.2f, deep);
            Physics.SyncTransforms();
        }

        [Test]
        public void TheConstantsAreShieldWallGds()
        {
            var c = Golden.Obj(G["constants"]);
            Assert.That(ShieldWall.MAX_HP, Is.EqualTo(Golden.D(c["MAX_HP"])));
            Assert.That(ShieldWall.LIFETIME, Is.EqualTo(Golden.D(c["LIFETIME"])));
            Assert.That(Bits(ShieldWall.SIZE), Is.EqualTo(Bits(Golden.G(c["SIZE"]))), "SIZE, a Vector3");
            Assert.That(ShieldWall.BEND, Is.EqualTo(Golden.D(c["BEND"])));
            Assert.That(ShieldWall.THICK, Is.EqualTo(Golden.D(c["THICK"])));
            Assert.That(ShieldWall.LUMP, Is.EqualTo(Golden.D(c["LUMP"])));
            Assert.That(ShieldWall.FORM_TIME, Is.EqualTo(0.12), "our own: cover is there at once");
            Assert.That(HIS_TIME, Is.EqualTo(Golden.D(c["FORM_TIME"])));
            Assert.That(MotionWorld.LayerShield, Is.EqualTo((int)Golden.D(c["LAYER_SHIELD"])), "fighter.gd LAYER_SHIELD");
            Assert.That(MotionWorld.LayerWorld, Is.EqualTo((int)Golden.D(c["LAYER_WORLD"])), "fighter.gd LAYER_WORLD");
            Assert.That(ShieldWall.FORM_FROM, Is.EqualTo(0.5f), "our own: half of it stands in the first picture");
            Assert.That(HIS_FROM, Is.EqualTo(Golden.F(Golden.List(Placed["visual_scale_at_ready"])[1])), "_ready's mesh height");
        }

        /// <summary>How long his wall took to come up, and its height when it was put down.</summary>
        const double HIS_TIME = 0.28;
        const float HIS_FROM = 0.04f;

        [Test]
        public void TheNoiseIsWallMeshs()
        {
            var n = Golden.Obj(G["noise"]);
            var noise = ShieldWallMesh.NewNoise();
            Assert.That(noise.Seed, Is.EqualTo((int)Golden.D(n["seed"])));
            Assert.That(noise.Frequency, Is.EqualTo(Golden.F(n["frequency"])));
            Assert.That(noise.FractalOctaves, Is.EqualTo((int)Golden.D(n["fractal_octaves"])));
            Assert.That(noise.FractalLacunarity, Is.EqualTo(Golden.F(n["fractal_lacunarity"])));
            Assert.That(noise.FractalGain, Is.EqualTo(Golden.F(n["fractal_gain"])));
            Assert.That(noise.FractalWeightedStrength, Is.EqualTo(Golden.F(n["fractal_weighted_strength"])));
            double worst = 0.0;
            string worstAt = "";
            int exact = 0, count = 0;
            foreach (object o in Golden.List(n["noise_1d"]))
            {
                var row = Golden.List(o);
                float x = Golden.F(row[0]);
                float got = noise.GetNoise1D(x), want = Golden.F(row[1]);
                if (Math.Abs(got - want) > worst)
                {
                    worst = Math.Abs(got - want);
                    worstAt = "get_noise_1d(" + x.ToString("R", CultureInfo.InvariantCulture) + ")";
                }
                exact += got == want ? 1 : 0;
                count++;
            }
            foreach (object o in Golden.List(n["noise_3d"]))
            {
                var row = Golden.List(o);
                float x = Golden.F(row[0]), y = Golden.F(row[1]), z = Golden.F(row[2]);
                float got = noise.GetNoise3D(x, y, z), want = Golden.F(row[3]);
                if (Math.Abs(got - want) > worst)
                {
                    worst = Math.Abs(got - want);
                    worstAt = "get_noise_3d(" + x.ToString("R", CultureInfo.InvariantCulture) + ", "
                        + y.ToString("R", CultureInfo.InvariantCulture) + ", " + z.ToString("R", CultureInfo.InvariantCulture) + ")";
                }
                exact += got == want ? 1 : 0;
                count++;
            }
            Debug.Log("WolfArena test: FastNoiseLite, " + exact.ToString(CultureInfo.InvariantCulture) + " of "
                + count.ToString(CultureInfo.InvariantCulture) + " samples bit for bit, at most "
                + worst.ToString("G3", CultureInfo.InvariantCulture) + " off" + (worstAt != "" ? " (" + worstAt + ")" : ""));
            Assert.That(count, Is.GreaterThan(100), "the golden's samples");
            Assert.That(worst, Is.LessThanOrEqualTo(NoiseWithin), "every sample Godot's; the worst: " + worstAt);
        }

        [Test]
        public void TheMeshIsWallMeshs()
        {
            var m = Golden.Obj(G["mesh"]);
            ShieldWallMesh.Arrays(out GVec3[] vertices, out GVec3[] normals, out int[] index);
            var gv = Golden.List(m["vertices"]);
            var gn = Golden.List(m["normals"]);
            var gi = Golden.List(m["index"]);
            Assert.That(vertices.Length, Is.EqualTo(gv.Count), "index() merged the same corners as Godot's");
            Assert.That(normals.Length, Is.EqualTo(gn.Count));
            Assert.That(index.Length, Is.EqualTo(gi.Count));
            Assert.That(index.Length, Is.EqualTo(40 * (ShieldWallMesh.Ring - 1) * 6), "a quad a column and a step of the ring");
            for (int i = 0; i < index.Length; i++)
            {
                if (index[i] != (int)Golden.D(gi[i]))
                    Assert.Fail("index[" + i.ToString(CultureInfo.InvariantCulture) + "] is " + index[i].ToString(CultureInfo.InvariantCulture)
                        + ", Godot's " + Golden.D(gi[i]).ToString(CultureInfo.InvariantCulture));
            }
            double worstPoint = 0.0, worstNormal = 0.0;
            int exact = 0;
            for (int i = 0; i < vertices.Length; i++)
            {
                GVec3 p = Golden.G(gv[i]), q = Golden.G(gn[i]);
                worstPoint = Math.Max(worstPoint, Dist(vertices[i], p));
                worstNormal = Math.Max(worstNormal, Dist(normals[i], q));
                exact += Bits(vertices[i]) == Bits(p) && Bits(normals[i]) == Bits(q) ? 1 : 0;
            }
            Debug.Log("WolfArena test: wall_mesh(), " + exact.ToString(CultureInfo.InvariantCulture) + " of "
                + vertices.Length.ToString(CultureInfo.InvariantCulture) + " vertices bit for bit (place and normal), at most "
                + worstPoint.ToString("G3", CultureInfo.InvariantCulture) + " m and " + worstNormal.ToString("G3", CultureInfo.InvariantCulture)
                + " (normal) off");
            Assert.That(worstPoint, Is.LessThanOrEqualTo(PointWithin), "every vertex where Godot's is (m)");
            Assert.That(worstNormal, Is.LessThanOrEqualTo(NormalWithin), "every normal Godot's (its 16-bit octahedral steps)");
        }

        [Test]
        public void TheUnityMeshIsTheWallsMeshInUnitySpace()
        {
            ShieldWallMesh.Arrays(out GVec3[] vertices, out GVec3[] normals, out int[] index);
            Mesh mesh = ShieldWallMesh.Shared;
            Assert.That(ShieldWallMesh.Shared, Is.SameAs(mesh), "made once, shared by every wall (shield_wall.gd's static _mesh)");
            Assert.That(mesh.name, Is.EqualTo("ShieldWall"));
            Assert.That(mesh.subMeshCount, Is.EqualTo(1));
            Assert.That(mesh.GetTopology(0), Is.EqualTo(MeshTopology.Triangles));
            Assert.That(mesh.triangles, Is.EqualTo(index), "the corners in Godot's order: clockwise on the screen either side of the mirror");
            Vector3[] points = mesh.vertices, facing = mesh.normals;
            Assert.That(points.Length, Is.EqualTo(vertices.Length));
            for (int i = 0; i < points.Length; i++)
            {
                Assert.That(points[i], Is.EqualTo(GodotSpace.ToUnity(vertices[i])), "vertex " + i.ToString(CultureInfo.InvariantCulture));
                Assert.That(facing[i], Is.EqualTo(GodotSpace.ToUnity(normals[i])), "normal " + i.ToString(CultureInfo.InvariantCulture));
            }
            // its bounds: Godot's AABB through the mirror (the ends bend toward the thrower: Unity's -Z)
            var aabb = Golden.List(Golden.Obj(G["mesh"])["aabb"]);
            GVec3 at = Golden.G(aabb[0]), size = Golden.G(aabb[1]);
            Vector3 min = new Vector3(at.x, at.y, -(at.z + size.z)), max = new Vector3(at.x + size.x, at.y + size.y, -at.z);
            Golden.Near(mesh.bounds.min, min, 1e-5f, "the mesh's bounds, low corner");
            Golden.Near(mesh.bounds.max, max, 1e-5f, "the mesh's bounds, high corner");
        }

        /// <summary>The bags' picture on the slab: rows of 24 cm that lie level all along the wall, bags of 62 cm, both faces
        /// upright (over the top the rows go down again), nowhere stretched or squeezed by more than its lumps.</summary>
        [Test]
        public void TheBagsLieLevelAndUprightOnBothFaces()
        {
            Mesh mesh = ShieldWallMesh.Shared;
            Vector3[] points = mesh.vertices;
            Vector2[] uv = mesh.uv;
            Assert.That(uv.Length, Is.EqualTo(points.Length), "every vertex has its place in the picture");
            double sizeX = ShieldWall.SIZE.x;
            int faces = 0;
            for (int i = 0; i < points.Length; i++)
            {
                // where along the curve: the angle about its centre (BEND behind the wall's middle: Unity's -Z)
                double s = Math.Atan2(points[i].x, points[i].z + ShieldWall.BEND) * ShieldWall.BEND + sizeX * 0.5;
                string at = "vertex " + i.ToString(CultureInfo.InvariantCulture) + " " + points[i];
                Assert.That(uv[i].x * ShieldWallMesh.BAGS_ALONG, Is.EqualTo(s).Within(0.002), at + ": along the wall");
                Assert.That(uv[i].y * ShieldWallMesh.BAGS_UP, Is.InRange(points[i].y - 0.03, points[i].y + 0.16), at + ": up its nearer face");
                if (Math.Abs(mesh.normals[i].y) > 0.35 || s < 0.6 || s > sizeX - 0.6 || points[i].y > 1.6)
                    continue;
                Assert.That(uv[i].y * ShieldWallMesh.BAGS_UP, Is.EqualTo(points[i].y).Within(0.002), at + ": a face's rows are level");
                faces++;
            }
            Assert.That(faces, Is.GreaterThan(400), "both faces, most of the slab");
            Texture2D bags = Resources.Load<Texture2D>(ShieldWall.BagTexture);
            Assert.That((bags.width / ShieldWallMesh.BAGS_ALONG) / (bags.height / ShieldWallMesh.BAGS_UP), Is.InRange(0.75, 1.34),
                "a texel is about as wide as it is high");
        }

        /// <summary>The bags are jute: warm, neither blue (but for the faded stripes of some) nor white, and dark only in the gaps between them.</summary>
        [Test]
        public void TheBagsAreTheColourOfJute()
        {
            var picture = new Texture2D(2, 2, TextureFormat.RGB24, false);
            try
            {
                Assert.That(ImageConversion.LoadImage(picture, System.IO.File.ReadAllBytes(
                    "Assets/WolfArena/Resources/" + ShieldWall.BagTexture + ".png")), Is.True);
                Color32[] texels = picture.GetPixels32();
                long r = 0, g = 0, b = 0;
                int blue = 0, dark = 0, white = 0;
                foreach (Color32 c in texels)
                {
                    r += c.r;
                    g += c.g;
                    b += c.b;
                    blue += c.b > c.r + 24 ? 1 : 0;
                    dark += c.r + c.g + c.b < 210 ? 1 : 0;
                    white += c.b > 215 ? 1 : 0;
                }
                float n = texels.Length;
                Debug.Log("WolfArena test: the bags' picture is " + (r / n).ToString("0", CultureInfo.InvariantCulture) + ", "
                    + (g / n).ToString("0", CultureInfo.InvariantCulture) + ", " + (b / n).ToString("0", CultureInfo.InvariantCulture)
                    + " on average");
                Assert.That(r > g && g > b && r / n < 185 && b / n > 80, Is.True, "clay to old cream");
                Assert.That(blue / n, Is.InRange(0.01f, 0.05f), "no blue in it but the sacks' thin faded stripes");
                Assert.That(white, Is.Zero, "nor white");
                Assert.That(dark / n, Is.InRange(0.02f, 0.16f), "the gaps between the bags, no more");
            }
            finally
            {
                Object.DestroyImmediate(picture);
            }
        }

        [Test]
        public void AWallStandsWhereGodotPutsItDown()
        {
            var world = new MotionWorld();
            var wall = PlaceGoldens(world);
            var t = wall.transform;
            Assert.That(t.parent, Is.SameAs(parent.transform), "add_child: under the arena");
            Assert.That(wall.gameObject.layer, Is.EqualTo(Layers.Shield), "collision_layer = LAYER_SHIELD");
            Golden.Near(t.position, Golden.U(Placed["origin"]), 1e-6f, "global_position");
            var axes = Golden.List(Placed["axes"]);
            Golden.Near(t.right, Golden.U(axes[0]), 1e-6f, "look_at's basis: x");
            Golden.Near(t.up, Golden.U(axes[1]), 1e-6f, "look_at's basis: y");
            Golden.Near(t.forward, -Golden.U(axes[2]), 1e-6f, "look_at's basis: z (toward the thrower: Unity's back)");
            Assert.That(Golden.List(Placed["groups"]), Is.EqualTo(new object[] { "shield_walls" }));
            Assert.That(ShieldWall.InPlay, Does.Contain(wall), "the shield_walls group");
            // its three box shapes, from its -X end, where Godot's stand and as big
            Physics.SyncTransforms();
            var shapes = Golden.List(Placed["shapes"]);
            Assert.That(wall.Shapes.Length, Is.EqualTo(3));
            Assert.That(wall.GetComponentsInChildren<Collider>(), Is.EquivalentTo(wall.Shapes), "no other collider");
            for (int k = 0; k < 3; k++)
            {
                var shape = Golden.Obj(shapes[k]);
                BoxCollider box = wall.Shapes[k];
                string what = "shape " + k.ToString(CultureInfo.InvariantCulture);
                Assert.That(box.transform.parent, Is.SameAs(t), what + ": the wall's child");
                Assert.That(box.gameObject.layer, Is.EqualTo(Layers.Shield), what + ": on the shield layer");
                Assert.That(box.isTrigger, Is.False, what + ": solid");
                Assert.That(box.center, Is.EqualTo(Vector3.zero));
                GVec3 size = Golden.G(shape["size"]);
                Assert.That(box.size, Is.EqualTo(new Vector3(size.x, size.y, size.z)), what + ": BoxShape3D.size");
                Assert.That(box.transform.localPosition, Is.EqualTo(Golden.U(shape["local_origin"])), what + ": its place in the wall");
                Golden.Near(box.transform.position, Golden.U(shape["origin"]), 1e-5f, what + ": its place");
                var b = Golden.List(shape["axes"]);
                Golden.Near(box.transform.right, Golden.U(b[0]), 1e-6f, what + ": its x");
                Golden.Near(box.transform.forward, -Golden.U(b[2]), 1e-6f, what + ": its z");
                Golden.Near(box.bounds.center, Golden.U(shape["origin"]), 1e-5f, what + ": in the physics scene");
            }
            // the movement's three boxes, the same ones on LAYER_SHIELD
            Assert.That(wall.MotionBoxes, Is.EqualTo(new[] { 0, 1, 2 }));
            GVec3 at = Golden.G(Placed["at"]), fwd = Golden.G(Placed["fwd"]);
            for (int k = 0; k < 3; k++)
            {
                ShieldWallBoxes.BoxOf(k, at, fwd, out GVec3 c, out GVec3 h, out GVec3 x, out GVec3 y, out GVec3 z);
                world.GetBox(wall.MotionBoxes[k], out GVec3 c1, out GVec3 h1, out GVec3 x1, out GVec3 y1, out GVec3 z1, out int layer);
                Assert.That(new[] { Bits(c1), Bits(h1), Bits(x1), Bits(y1), Bits(z1) }, Is.EqualTo(new[] { Bits(c), Bits(h), Bits(x), Bits(y), Bits(z) }));
                Assert.That(layer, Is.EqualTo(MotionWorld.LayerShield));
                Assert.That(world.IsSolid(wall.MotionBoxes[k]), Is.True);
            }
            // the slab: the shared mesh in the wall's own material, no shadow, at 0.04 of its height to rise
            Transform visual = wall.Visual;
            Assert.That(visual.parent, Is.SameAs(t));
            Assert.That(visual.gameObject.layer, Is.EqualTo(Layers.World), "Godot's visual layer 1");
            Assert.That(visual.localScale, Is.EqualTo(new Vector3(1f, ShieldWall.FORM_FROM, 1f)));
            GVec3 scale = Golden.G(Placed["visual_scale_at_ready"]);
            Assert.That(visual.localScale, Is.EqualTo(new Vector3(scale.x, ShieldWall.FORM_FROM, scale.z)).Using(Exact), "Godot's scale at _ready but for its height");
            Assert.That(visual.GetComponent<MeshFilter>().sharedMesh, Is.SameAs(ShieldWallMesh.Shared));
            var renderer = visual.GetComponent<MeshRenderer>();
            Assert.That(renderer.sharedMaterial, Is.SameAs(wall.Material));
            Assert.That(renderer.shadowCastingMode, Is.EqualTo(ShadowCastingMode.Off), "cast_shadow off");
            Assert.That(wall.Material.shader, Is.SameAs(ShieldWall.BagShader));
            Assert.That(wall.Material.GetFloat("_Flash"), Is.EqualTo(1f), "dusty as it comes up");
            Assert.That(wall.Material.GetFloat("_Fade"), Is.EqualTo(1f));
            Assert.That(wall.Material.GetFloat("_Damage"), Is.EqualTo(0f));
            Assert.That(wall.Hp, Is.EqualTo(ShieldWall.MAX_HP));
            Assert.That(wall.Queued, Is.False);
            // _announce: the deploy sound where it stands (Godot space)
            Assert.That(audio.Calls, Is.EqualTo(new[] { "PlayAt shield_deploy 0 at (4, 0, -6)" }));
            // another wall: its own material, the same mesh, its own boxes after the first's (and the picture it comes in says so)
            FrameMarks.Take();
            var second = ShieldWall.Place(parent.transform, world, new Vector3(-6f, 0f, 2f), Vector3.right);
            Assert.That(FrameMarks.Take() & FrameMarks.Wall, Is.EqualTo(FrameMarks.Wall));
            Assert.That(second.Material, Is.Not.SameAs(wall.Material));
            Assert.That(second.Visual.GetComponent<MeshFilter>().sharedMesh, Is.SameAs(ShieldWallMesh.Shared));
            Assert.That(second.MotionBoxes, Is.EqualTo(new[] { 3, 4, 5 }));
            Assert.That(ShieldWall.InPlay, Is.EqualTo(new[] { wall, second }), "in the order they were put down");
        }

        /// The bags stand on the floor and do not float over it: round their foot it is dark, as it is round the map's boxes (the same
        /// picture in the same material), darkest beside the bags and nothing FOOT_REACH away. It neither rises nor sinks with the
        /// wall, and no wall needs a mesh or a material of its own for it.
        [Test]
        public void TheFloorIsDarkRoundTheWallsFoot_AsRoundABox()
        {
            var world = new MotionWorld();
            Floor(Vector3.zero, 40f, 40f);
            ShieldWall wall = PlaceGoldens(world);
            var second = ShieldWall.Place(parent.transform, world, new Vector3(-6f, 0f, 2f), Vector3.right);
            Transform foot = wall.transform.Find("Foot");
            Assert.That(foot, Is.Not.Null, "the wall has none");
            Assert.That(foot.gameObject.layer, Is.EqualTo(Layers.World));
            var renderer = foot.GetComponent<MeshRenderer>();
            Assert.That(renderer.shadowCastingMode, Is.EqualTo(ShadowCastingMode.Off));
            Assert.That(renderer.sharedMaterial.name, Is.EqualTo("decals"), "the material of the dark under the map's boxes");
            Assert.That(renderer.sharedMaterial.GetTexture("_BaseMap"), Is.SameAs(Resources.Load<Texture2D>(MapKit.TEX + "floor_decals")));
            Mesh mesh = foot.GetComponent<MeshFilter>().sharedMesh;
            Transform other = second.transform.Find("Foot");
            Assert.That(other.GetComponent<MeshFilter>().sharedMesh, Is.SameAs(mesh), "one mesh for all walls");
            Assert.That(other.GetComponent<MeshRenderer>().sharedMaterial, Is.SameAs(renderer.sharedMaterial), "one material for all walls");
            wall.Process(0.1);
            Assert.That(foot.parent, Is.SameAs(wall.transform), "it does not rise with the slab");
            Assert.That(foot.localScale, Is.EqualTo(Vector3.one));
            Assert.That(foot.localPosition, Is.EqualTo(Vector3.zero));

            Vector3[] at = mesh.vertices;
            Vector2[] uv = mesh.uv;
            int[] t = mesh.triangles;
            Assert.That(t.Length / 3, Is.LessThanOrEqualTo(64), "a phone draws it for nothing");
            Assert.That(mesh.colors.Select(c => c.a), Has.All.EqualTo(ShieldWallMesh.FOOT_DARK).Within(0.003f), "how dark: the vertices' alpha");
            Assert.That(at.Select(v => v.y), Has.All.EqualTo((float)ShieldWallMesh.FOOT_UP), "flat, just over the floor");
            for (int k = 0; k < t.Length; k += 3)
                Assert.That(Vector3.Cross(at[t[k + 1]] - at[t[k]], at[t[k + 2]] - at[t[k]]).y, Is.GreaterThan(0f), "triangle " + k / 3 + " is seen from above");

            // how near to the middle of the picture's dark cell the patch is at a place on the floor (1 there, 0 at the cell's edge;
            // -1: nothing is drawn there)
            float Near(Vector2 p)
            {
                for (int k = 0; k < t.Length; k += 3)
                {
                    Vector2 a = new Vector2(at[t[k]].x, at[t[k]].z), b = new Vector2(at[t[k + 1]].x, at[t[k + 1]].z) - a,
                        c = new Vector2(at[t[k + 2]].x, at[t[k + 2]].z) - a, d = p - a;
                    float whole = b.x * c.y - b.y * c.x, v = (d.x * c.y - d.y * c.x) / whole, w = (b.x * d.y - b.y * d.x) / whole;
                    if (v < -1e-4f || w < -1e-4f || v + w > 1f + 1e-4f)
                        continue;
                    Vector2 of = uv[t[k]] * (1f - v - w) + uv[t[k + 1]] * v + uv[t[k + 2]] * w;
                    return 1f - Mathf.Max(Mathf.Abs(of.x - 0.25f), Mathf.Abs(of.y - 0.75f)) / 0.25f;
                }
                return -1f;
            }
            Vector3[] bags = ShieldWallMesh.Shared.vertices, facing = ShieldWallMesh.Shared.normals;
            int seen = 0;
            for (int i = 0; i < bags.Length; i++)
            {
                Vector2 way = new Vector2(facing[i].x, facing[i].z);
                if (bags[i].y > 1e-4f || way.magnitude < 0.5f)
                    continue;
                seen++;
                Vector2 p = new Vector2(bags[i].x, bags[i].z);
                way = way.normalized;
                Assert.That(Near(p + way * 0.03f), Is.GreaterThan(0.8f), "dark beside the bags at " + p);
                Assert.That(Near(p + way * (float)(ShieldWallMesh.FOOT_REACH * 0.5)), Is.InRange(0.3f, 0.7f), "half way out from " + p);
                Assert.That(Near(p + way * (float)(ShieldWallMesh.FOOT_REACH + 0.05)), Is.LessThan(0.01f), "nothing out there from " + p);
            }
            Assert.That(seen, Is.GreaterThan(60), "both faces' foot");
            Assert.That(Near(Vector2.zero), Is.EqualTo(-1f), "nothing is drawn under the bags");
        }

        /// A wall goes down at the height of its thrower's feet, so beyond the edge of a container's roof, or on a ramp, it hangs in the
        /// air: no dark hangs there with it.
        [Test]
        public void BeyondAnEdgeOrOnARamp_NoDarkHangsInTheAir()
        {
            var world = new MotionWorld();
            const float roof = 2.6f, ramp = 1.3f;
            Floor(Vector3.zero, 60f, 60f);
            Floor(new Vector3(0f, roof, 0f), 12f, 2.4f);
            Floor(new Vector3(0f, ramp, 12f), 2.4f, 5.4f, 28f);
            bool Dark(Vector3 at, Vector3 forward) => ShieldWall.Place(parent.transform, world, at, forward).transform.Find("Foot") != null;

            Assert.That(Dark(new Vector3(0f, 0f, -8f), Vector3.forward), Is.True, "on the hall's floor");
            Assert.That(Dark(new Vector3(2f, roof, 0f), Vector3.forward), Is.True, "along a container's roof");
            Assert.That(Dark(new Vector3(2f, roof, 2f), Vector3.forward), Is.False, "beyond the roof's edge");
            Assert.That(Dark(new Vector3(-2f, roof, 0f), Vector3.right), Is.False, "across the roof, its ends beyond the edges");
            Assert.That(Dark(new Vector3(0f, ramp, 14f), Vector3.forward), Is.False, "down a ramp");
            Assert.That(Dark(new Vector3(0f, ramp, 10f), Vector3.back), Is.False, "up a ramp");
        }

        [Test]
        public void ALookAtGodotRefusesPutsNoWallDown()
        {
            var world = new MotionWorld();
            Assert.Throws<ArgumentException>(() => ShieldWall.Place(parent.transform, world, Vector3.zero, Vector3.zero), "no facing");
            Assert.Throws<ArgumentException>(() => ShieldWall.Place(parent.transform, world, Vector3.zero, Vector3.up), "straight up");
            Assert.Throws<ArgumentException>(() => ShieldWall.Place(parent.transform, world, Vector3.zero, new Vector3(0.6f, 0.2f, 0.8f)),
                "a wall stands upright: its facing is flat (shield_spot flattens it)");
            Assert.Throws<ArgumentNullException>(() => ShieldWall.Place(null, world, Vector3.zero, Vector3.forward));
            Assert.Throws<ArgumentNullException>(() => ShieldWall.Place(parent.transform, null, Vector3.zero, Vector3.forward));
            Assert.That(parent.transform.childCount, Is.Zero, "nothing was made");
            Assert.That(world.Count, Is.Zero, "no box was added");
            Assert.That(audio.Calls, Is.Empty, "no sound");
        }

        [Test]
        public void TheWallRisesAsGodotsTween()
        {
            var form = Golden.Obj(G["form"]);
            Assert.That(HIS_FROM, Is.EqualTo(Golden.F(form["from"])));
            foreach (object o in Golden.List(form["rows"]))
            {
                var row = Golden.List(o);
                double at = Golden.D(row[0]);
                Assert.That(ShieldWall.FormScaleY(at, HIS_FROM, HIS_TIME), Is.EqualTo(Golden.D(row[1])).Within(1e-6),
                    "scale.y " + at.ToString("R", CultureInfo.InvariantCulture) + " s in (TRANS_BACK, EASE_OUT)");
            }
            Assert.That(ShieldWall.FormScaleY(0.0), Is.EqualTo(ShieldWall.FORM_FROM));
            Assert.That(ShieldWall.FormScaleY(ShieldWall.FORM_TIME), Is.EqualTo(1f), "the tween's final value");
            Assert.That(ShieldWall.FormScaleY(3.0), Is.EqualTo(1f));
            Assert.That(ShieldWall.FormScaleY(0.16, HIS_FROM, HIS_TIME), Is.GreaterThan(1.09f), "TRANS_BACK overshoots before it sets");
            Assert.That(ShieldWall.FormScaleY(1.0 / 30.0), Is.GreaterThan(0.85f), "nearly all of it in the second picture of a slow phone");
            // each frame's _process steps the tween with the frame's delta
            var wall = PlaceGoldens(new MotionWorld());
            wall.Process(0.04);
            Assert.That(wall.Visual.localScale.y, Is.EqualTo(ShieldWall.FormScaleY(0.04)));
            wall.Process(0.03);
            Assert.That(wall.Visual.localScale.y, Is.EqualTo(ShieldWall.FormScaleY(0.07)).Within(1e-6f));
            wall.Process(0.2);
            Assert.That(wall.Visual.localScale, Is.EqualTo(Vector3.one), "set");
        }

        [Test]
        public void ItsLifeIsShieldWallGds([Values("breaks", "melts")] string run)
        {
            var wall = PlaceGoldens(new MotionWorld());
            audio.Calls.Clear();
            var rows = Golden.List(Golden.Obj(G["life"])[run]);
            int n = 0;
            float dust = 0f;
            foreach (object o in rows)
            {
                var row = Golden.Obj(o);
                var op = Golden.List(row["op"]);
                string kind = Golden.S(op[0]);
                double amount = Golden.D(op[1]);
                switch (kind)
                {
                    case "ready":
                        break;
                    case "process":
                        wall.Process(amount);
                        break;
                    case "bullet":
                        wall.TakeBullet(amount);
                        break;
                    case "explosion":
                        wall.TakeExplosion(amount);
                        break;
                    default:
                        Assert.Fail("an op the test does not know: " + kind);
                        break;
                }
                string what = run + " row " + n.ToString(CultureInfo.InvariantCulture) + " (" + kind + " "
                    + amount.ToString("R", CultureInfo.InvariantCulture) + ")";
                // GDScript's doubles, the same sums; the golden's numbers as GodotJson reads them (Godot's own strtod: a
                // 17-digit decimal can land an ulp or so off the double it names), hence 1e-12 and not the bits
                Assert.That(wall.Hp, Is.EqualTo(Golden.D(row["hp"])).Within(1e-12), what + ": hp");
                Assert.That(wall.Life, Is.EqualTo(Golden.D(row["life"])).Within(1e-12), what + ": _life");
                // (Godot's wall forms in 0.35 s, this one in FORM_TIME)
                Assert.That(wall.Form, Is.EqualTo(Math.Min(Golden.D(row["form"]) * HIS_TIME / ShieldWall.FORM_TIME, 1.0)).Within(1e-12), what + ": _form");
                Assert.That(wall.Flash, Is.EqualTo(Golden.D(row["flash"])).Within(1e-12), what + ": _flash");
                // the shader's parameters (unset before the first _process: the uniforms' defaults, fade 1 and damage 0)
                // (its flash is dust, as much as the wall has still to come up: Godot's rule, with this wall's time)
                float godots = Param(row["param_flash"], 0f);
                if (kind == "ready")
                    dust = godots;
                if (kind == "process")
                {
                    Assert.That(godots, Is.EqualTo((float)Math.Max(Golden.D(row["flash"]), 1.0 - Golden.D(row["form"]))).Within(1e-6f), what + ": Godot's rule");
                    dust = (float)Math.Max(Golden.D(row["flash"]), 1.0 - wall.Form);
                }
                Assert.That(wall.Material.GetFloat("_Flash"), Is.EqualTo(dust).Within(1e-6f), what + ": flash");
                Assert.That(wall.Material.GetFloat("_Fade"), Is.EqualTo(Param(row["param_fade"], 1f)), what + ": fade");
                Assert.That(wall.Material.GetFloat("_Damage"), Is.EqualTo(Param(row["param_damage"], 0f)), what + ": damage");
                Assert.That(wall.Queued, Is.EqualTo((bool)row["queued"]), what + ": is_queued_for_deletion()");
                n++;
            }
            Assert.That(wall.Queued, Is.True, "it went");
            if (run == "breaks")
            {
                Assert.That(audio.Calls, Is.EqualTo(new[] { "PlayAt shield_break 0 at (4, 0, -6)" }), "the break's sound where it stood");
                wall.TakeBullet(50.0);
                wall.TakeExplosion(250.0);
                Assert.That(audio.Calls.Count, Is.EqualTo(1), "a wall already going breaks no more");
            }
            else
            {
                Assert.That(audio.Calls, Is.Empty, "it melts away quietly");
            }
        }

        /// <summary>shield_wall.gd _announce's Effects.shield_form(self, global_transform) and _break's
        /// Effects.shield_break(self, global_position): a wall put down throws up water and dust where it stands (three
        /// bursts along its base and the dust, turned with it), a broken one its torn bags where it stood, once; a wall
        /// whose time is up shows none.</summary>
        [Test]
        public void TheSplashAndTheTornBagsAreTheEffectsWhereTheWallStands()
        {
            var wall = PlaceGoldens(new MotionWorld());
            EffectsRunner fx = Effects.Scene(wall);
            Assert.That(fx, Is.Not.Null, "the effects of the wall's scene");
            Transform t = wall.transform;
            Assert.That(fx.Bursts.Count, Is.EqualTo(4), "shield_form: three bursts along the base and the dust");
            for (int k = 0; k < 3; k++)
                Golden.Near(GodotVec.ToUnity(fx.Bursts[k].GodotOrigin),
                    t.position + t.rotation * GodotVec.ToUnity(new Vector3((k - 1) * 1.1f, 0.15f, 0.15f)), 1e-5f, "water " + k);
            Golden.Near(GodotVec.ToUnity(fx.Bursts[3].GodotOrigin),
                t.position + t.rotation * GodotVec.ToUnity(new Vector3(0f, 0.8f, 0.3f)), 1e-5f, "the dust");
            for (int k = 0; k < 4; k++)
                Assert.That((fx.Bursts[k].GodotEmittedAt - fx.Bursts[k].GodotOrigin).magnitude, Is.LessThan(1e-5f),
                    "burst " + k + " emits where it stands, not at the scene's origin");
            Vector3 at = t.position;
            wall.TakeBullet(ShieldWall.MAX_HP);
            Assert.That(wall.Queued, Is.True, "broken");
            Assert.That(fx.Bursts.Count, Is.EqualTo(6), "shield_break: the torn bags and their dust");
            Golden.Near(GodotVec.ToUnity(fx.Bursts[4].GodotOrigin), at + Vector3.up, 1e-5f, "the torn bags over where it stood");
            Golden.Near(GodotVec.ToUnity(fx.Bursts[5].GodotOrigin), at + Vector3.up * 0.8f, 1e-5f, "their dust");
            wall.TakeExplosion(250.0);
            Assert.That(fx.Bursts.Count, Is.EqualTo(6), "a wall already going breaks no more");

            var melting = ShieldWall.Place(parent.transform, new MotionWorld(), new Vector3(-6f, 0f, 2f), Vector3.right);
            Assert.That(fx.Bursts.Count, Is.EqualTo(10), "its water and dust");
            melting.Process(ShieldWall.LIFETIME + 0.1);
            Assert.That(melting.Queued, Is.True, "melted away");
            Assert.That(fx.Bursts.Count, Is.EqualTo(10), "no torn bags");
        }

        [Test]
        public void TheShotsTheSightAndTheCameraMeetIt()
        {
            var world = new MotionWorld();
            var wall = PlaceGoldens(world);
            Physics.SyncTransforms();
            Vector3 at = Golden.U(Placed["at"]), fwd = Golden.U(Placed["fwd"]).normalized;
            Vector3 eye = at + Vector3.up * 1.5f;
            float face = (float)((ShieldWall.THICK + 0.06) * 0.5);
            foreach (int mask in new[] { Arena.MASK_SIGHT, Layers.CamMask, 1 << Layers.Shield })
            {
                string what = "mask " + mask.ToString(CultureInfo.InvariantCulture);
                Assert.That(Physics.Raycast(eye - fwd * 3f, fwd, out RaycastHit hit, 10f, mask), Is.True, what + ": from the thrower's side");
                Assert.That(hit.collider, Is.SameAs(wall.Shapes[1]), what + ": the middle shape");
                Assert.That(hit.distance, Is.EqualTo(3f - face).Within(1e-4f), what + ": at its hollow face");
                Assert.That(Physics.Raycast(eye + fwd * 3f, -fwd, out hit, 10f, mask), Is.True, what + ": from behind");
                Assert.That(hit.distance, Is.EqualTo(3f - face).Within(1e-4f), what + ": at its back");
            }
            Assert.That(Physics.Raycast(eye - fwd * 3f, fwd, 10f, 1 << Layers.World), Is.False, "the map's layer alone passes it");
            Assert.That(Physics.Raycast(eye - fwd * 3f, fwd, 10f, Physics.DefaultRaycastLayers & ~(1 << Layers.Shield)), Is.False);
            // over it (2 m tall) the sight goes on
            Assert.That(Physics.Raycast(at - fwd * 3f + Vector3.up * 2.2f, fwd, 10f, Arena.MASK_SIGHT), Is.False, "over its top");
        }

        [Test]
        public void ABodyWalkingIntoItStops()
        {
            // the motion golden's floor and the wall, the boxes Place puts into the movement's world
            var world = new MotionWorld();
            var floor = Golden.Obj(Golden.List(Golden.Obj(G["walks"])["stage"])[0]);
            GVec3 floorSize = Golden.G(floor["size"]);
            var floorAxes = Golden.List(floor["axes"]);
            world.AddBox(Golden.G(floor["center"]), new GVec3(floorSize.x * 0.5f, floorSize.y * 0.5f, floorSize.z * 0.5f),
                Golden.G(floorAxes[0]), Golden.G(floorAxes[1]), Golden.G(floorAxes[2]), MotionWorld.LayerWorld);
            PlaceGoldens(world);
            var run = Golden.Named(Golden.Obj(G["walks"])["runs"], "into_hollow");
            var camera = new GameObject("ShieldWallTests camera", typeof(Camera)).GetComponent<Camera>();
            camera.transform.SetParent(parent.transform, false);
            var player = Player.Create(parent.transform, camera, world);
            // make_shield.gd: the Player's first two ticks at the run's start, then reset_for_round (the floor state
            // carries on), SETTLE ticks, then the stick forward
            player.ResetForRound(Golden.U(run["start"]), 0.0);
            player.Tick();
            player.Tick();
            player.ResetForRound(Golden.U(run["start"]), Golden.D(run["yaw"]));
            for (int i = 0; i < (int)Golden.D(Golden.Obj(G["walks"])["settle"]); i++)
                player.Tick();
            player.MoveDir = new Vector2(0f, 1f);
            var ticks = Golden.List(run["ticks"]);
            for (int i = 0; i < ticks.Count; i++)
                player.Tick();
            var last = Golden.List(ticks[ticks.Count - 1]);
            GVec3 godot = new GVec3(Golden.F(last[0]), Golden.F(last[1]), Golden.F(last[2]));
            Golden.Near(player.transform.localPosition, GodotSpace.ToUnity(godot), (float)FighterMotionBound, "where Godot's body stopped");
            GVec3 at = Golden.G(Placed["at"]), fwd = Golden.G(Placed["fwd"]);
            GVec3 feet = GodotSpace.ToGodot(player.transform.localPosition);
            double along = (feet.x - at.x) * fwd.x + (feet.z - at.z) * fwd.z;
            Assert.That(along, Is.LessThan(-0.3), "it stopped on the hollow side");
        }

        [Test]
        public void TheShadersShipAndBuildForThePhone()
        {
            var bags = Resources.Load<Shader>(ShieldWall.BagShaderResource);
            var ghost = Resources.Load<Shader>(ShieldWall.GhostShaderResource);
            Assert.That(bags, Is.Not.Null, "Resources/" + ShieldWall.BagShaderResource + ".shader");
            Assert.That(ghost, Is.Not.Null, "Resources/" + ShieldWall.GhostShaderResource + ".shader");
            Assert.That(bags.name, Is.EqualTo(ShieldWall.BagShaderName));
            Assert.That(ghost.name, Is.EqualTo(ShieldWall.GhostShaderName));
            Assert.That(ShieldWall.BagShader, Is.SameAs(bags));
            Assert.That(ShieldWall.GhostShader, Is.SameAs(ghost));
            Assert.That(ShaderUtil.ShaderHasError(bags), Is.False, Messages(ShaderUtil.GetShaderMessages(bags)));
            Assert.That(ShaderUtil.ShaderHasError(ghost), Is.False, Messages(ShaderUtil.GetShaderMessages(ghost)));
            Assert.That(bags.renderQueue, Is.EqualTo((int)RenderQueue.Geometry), "solid: drawn with the map, over what is behind it");
            Assert.That(ghost.renderQueue, Is.EqualTo((int)RenderQueue.Transparent));
            // the bags: the greybox (no fill; the sun's shadows or not) and what a graphics level can ask for on a map (LOW: no
            // shadows; from MEDIUM up soft ones in two cascades; the rest for a level that changes), the fill as an additional light
            int compiled = Compile(bags, new[]
                {
                    new string[0], new[] { "_MAIN_LIGHT_SHADOWS" }, new[] { "_MAIN_LIGHT_SHADOWS_CASCADE" },
                    new[] { "_ADDITIONAL_LIGHTS" }, new[] { "_MAIN_LIGHT_SHADOWS", "_ADDITIONAL_LIGHTS" },
                    new[] { "_MAIN_LIGHT_SHADOWS", "_SHADOWS_SOFT", "_ADDITIONAL_LIGHTS" },
                    new[] { "_MAIN_LIGHT_SHADOWS_CASCADE", "_SHADOWS_SOFT", "_ADDITIONAL_LIGHTS" },
                })
                + Compile(ghost, new[] { new string[0] });
            Assert.That(compiled, Is.EqualTo(36), "the bags' 7 keyword sets and their depth, and the ghost's 1, each stage for each API");
        }

        [Test]
        public void OnAMapTheBagsTakeTheMapsLightAndLook()
        {
            // The bags' colour as a match on a map draws it (the sun's shadows, the fill as an additional light): the
            // uniforms its fragment program reads, for each phone API (the compiler's reflection of the program, which
            // a compile for an external tool keeps; a global the program does not use is compiled out). They are the
            // fill (URP's additional lights and the map's light_specular for it), the map's look (MapLook: the
            // environment's ambient fit, the sun's own pass and the 8-bit buffer, the fog, the tone map and the
            // adjustment) and, without a map's look, the greybox's two ambient colours; and the wall's own three.
            var pass = ShaderUtil.GetShaderData(ShieldWall.BagShader).GetSubshader(0).GetPass(0);
            string[] reads =
            {
                "_AdditionalLightsCount", "_AdditionalLightsColor", "_WorldFillSpecular", "_WorldLookOn", "_WorldAmbientHorizon",
                "_WorldAmbientAbove", "_WorldAmbientAbove2", "_WorldAmbientBelow", "_WorldAmbientBelow2", "_WorldPasses",
                "_WorldFogColor", "_WorldFogParams", "_WorldTone", "_WorldAdjust", "_AmbientSky", "_AmbientGround", "_Flash", "_Damage",
            };
            foreach (var api in PhoneApis)
            {
                var result = pass.CompileVariant(UnityEditor.Rendering.ShaderType.Fragment,
                    new[] { "_MAIN_LIGHT_SHADOWS", "_ADDITIONAL_LIGHTS" }, api, BuildTarget.Android, true);
                Assert.That(result.Success, Is.True, api + ": " + Messages(result.Messages));
                var read = new HashSet<string>(result.ConstantBuffers.SelectMany(b => b.Fields).Select(f => f.Name));
                Assert.That(read, Is.SupersetOf(reads), api + ": the fragment program reads "
                    + string.Join(" ", read.OrderBy(n => n, StringComparer.Ordinal)));
            }
        }

        [Test]
        public void TheGhostIsOneMaterialAndTheWarmUpNodeDrawsBoth()
        {
            Material ghost = ShieldWall.GhostMaterial();
            Assert.That(ShieldWall.GhostMaterial(), Is.SameAs(ghost), "ghost_material(): one, shared");
            Assert.That(ghost.shader, Is.SameAs(ShieldWall.GhostShader));
            Material bags = ShieldWall.BagMaterial(), another = ShieldWall.BagMaterial();
            try
            {
                Assert.That(bags.shader, Is.SameAs(ShieldWall.BagShader));
                Assert.That(another, Is.Not.SameAs(bags), "a new one each call (each wall's own)");
                Assert.That(bags.GetFloat("_Flash"), Is.EqualTo(1f), "set_shader_parameter(\"flash\", 1.0)");
                Assert.That(bags.GetVector("_AmbientSky"), Is.EqualTo(Greybox.AmbientAbove), "the greybox's light (no map's look)");
                Assert.That(bags.GetVector("_AmbientGround"), Is.EqualTo(Greybox.AmbientBelow));
                Assert.That(bags.GetTexture("_BaseMap"), Is.SameAs(Resources.Load<Texture2D>(ShieldWall.BagTexture)), "the bags' picture");
            }
            finally
            {
                Object.DestroyImmediate(bags);
                Object.DestroyImmediate(another);
            }
            var node = ShieldWall.WarmUpNode(parent.transform);
            Assert.That(node.transform.parent, Is.SameAs(parent.transform));
            Assert.That(node.GetComponent<MeshFilter>().sharedMesh, Is.SameAs(ShieldWallMesh.Shared));
            Assert.That(node.GetComponent<MeshRenderer>().sharedMaterial.shader, Is.SameAs(ShieldWall.BagShader));
            Assert.That(node.transform.childCount, Is.EqualTo(1));
            var child = node.transform.GetChild(0);
            Assert.That(child.GetComponent<MeshFilter>().sharedMesh, Is.SameAs(ShieldWallMesh.Shared));
            Assert.That(child.GetComponent<MeshRenderer>().sharedMaterial, Is.SameAs(ghost));
            Assert.That(node.GetComponentsInChildren<Collider>(), Is.Empty, "no collision");
            Assert.That(node.GetComponentsInChildren<ShieldWall>(), Is.Empty, "not a wall: not in play");
            Assert.That(audio.Calls, Is.Empty, "no sound");
        }

        // ------------------------------------------------------------------ helpers

        // The Editor's Mono may keep float sums in double precision (ArenaGolden.WideFloats): FastNoiseLite's floats,
        // and the mesh made of them, then differ from Godot's in their last bits (under .NET's single precision the 194
        // noise samples and the mesh's 1094 vertices, normals and 6480 corners are Godot's bit for bit). The 3D noise is
        // sampled up to 44 units out (40.3 x the frequency 1.1), where a float's step is 4e-6: there the wider sums move
        // a sample by 1e-5.
        static readonly bool WideFloats = SumOf(16777216f, 1f) != 0f;
        static readonly double NoiseWithin = WideFloats ? 1e-4 : 0.0;
        static readonly double PointWithin = WideFloats ? 1e-5 : 0.0;
        static readonly double NormalWithin = WideFloats ? 1e-3 : 0.0;
        static readonly double FighterMotionBound = WideFloats ? 0.002 : 0.001;

        [MethodImpl(MethodImplOptions.NoInlining)]
        static float SumOf(float a, float b) => a + b - a;

        static readonly IEqualityComparer<Vector3> Exact = new ExactVectors();

        static float Param(object v, float unset) => v == null ? unset : (float)Golden.D(v);

        static (int, int, int) Bits(GVec3 v) =>
            (BitConverter.SingleToInt32Bits(v.x), BitConverter.SingleToInt32Bits(v.y), BitConverter.SingleToInt32Bits(v.z));

        static double Dist(GVec3 a, GVec3 b)
        {
            double x = a.x - b.x, y = a.y - b.y, z = a.z - b.z;
            return Math.Sqrt(x * x + y * y + z * z);
        }

        static int Compile(Shader shader, string[][] keywordSets)
        {
            var data = ShaderUtil.GetShaderData(shader);
            Assert.That(data.SubshaderCount, Is.EqualTo(1), shader.name);
            var subshader = data.GetSubshader(0);
            var lightMode = new ShaderTagId("LightMode");
            Assert.That(subshader.GetPass(0).FindTagValue(lightMode).name, Is.EqualTo("UniversalForward"), shader.name + ": URP's forward");
            // (a solid thing's second pass: its depth alone, which takes no keyword)
            Assert.That(subshader.PassCount, Is.EqualTo(shader.renderQueue < (int)RenderQueue.Transparent ? 2 : 1), shader.name);
            int compiled = 0;
            for (int i = 0; i < subshader.PassCount; i++)
            {
                var pass = subshader.GetPass(i);
                if (i > 0)
                    Assert.That(pass.FindTagValue(lightMode).name, Is.EqualTo("DepthOnly"), shader.name);
                foreach (var keywords in i == 0 ? keywordSets : new[] { new string[0] })
                    foreach (var api in PhoneApis)
                        foreach (var stage in new[] { UnityEditor.Rendering.ShaderType.Vertex, UnityEditor.Rendering.ShaderType.Fragment })
                        {
                            var result = pass.CompileVariant(stage, keywords, api, BuildTarget.Android);
                            Assert.That(result.Success, Is.True, shader.name + " " + stage + " for " + api + " with ["
                                + string.Join(" ", keywords) + "]: " + Messages(result.Messages));
                            compiled++;
                        }
            }
            return compiled;
        }

        static string Messages(ShaderMessage[] messages)
        {
            if (messages == null || messages.Length == 0)
                return "no messages";
            var sb = new StringBuilder();
            foreach (var m in messages)
                sb.Append(m.severity).Append(' ').Append(m.message).Append(" (").Append(m.file).Append(':')
                    .Append(m.line.ToString(CultureInfo.InvariantCulture)).Append(") ");
            return sb.ToString();
        }

        sealed class ExactVectors : IEqualityComparer<Vector3>
        {
            public bool Equals(Vector3 a, Vector3 b) => a.x.Equals(b.x) && a.y.Equals(b.y) && a.z.Equals(b.z);
            public int GetHashCode(Vector3 v) => v.GetHashCode();
        }

        /// <summary>autoload/audio.gd as the wall calls it: "PlayAt sound volume_db at (x, y, z)" (Godot space).</summary>
        sealed class RecordingAudio : IAudio
        {
            public readonly List<string> Calls = new List<string>();

            static string N(double v) => v.ToString(CultureInfo.InvariantCulture);

            public void Play(string soundName, double volumeDb = 0.0, double pitch = 1.0) => Calls.Add("Play " + soundName + " " + N(volumeDb));

            public void PlayAt(string soundName, GVec3 godotPos, double volumeDb = 0.0, double pitch = 1.0, double maxDistance = 90.0) =>
                Calls.Add("PlayAt " + soundName + " " + N(volumeDb) + " at (" + N(godotPos.x) + ", " + N(godotPos.y) + ", " + N(godotPos.z) + ")");

            public void PlayMusic(string soundName, double volumeDb = -3.0) => Calls.Add("PlayMusic " + soundName);
            public void StopMusic() => Calls.Add("StopMusic");
            public void DuckMusic(double db) => Calls.Add("DuckMusic " + N(db));
            public void PlayAmbience(string soundName, double volumeDb = -10.0) => Calls.Add("PlayAmbience " + soundName);
            public void StopAmbience() => Calls.Add("StopAmbience");
        }
    }
}
