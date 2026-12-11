using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using WolfArena.Game;
using WolfArena.Game.World;

namespace WolfArena.App
{
    /// <summary>
    /// scripts/lobby.gd (main) _build_stage, the lobby's 3D half as the launch build has it: the dusk sky (its
    /// ProceduralSkyMaterial on WorldSky), the concrete floor, the low sun behind the yard, the hexagonal podium
    /// (_build_podium: the plate, its glowing amber edge) and the hero on it (CharacterModel: setup with the profile's
    /// outfit, no weapon, play_lobby), seen by the camera of _main_view (CAM_DIST, CAM_Y, CAM_LOOK_Y, CAM_FOV). The hero is
    /// an ICharacterModel: LobbyStage.NewHero (the chars lane's model) or a capsule stand-in. Not here yet (the
    /// lobby lane's later steps): the line-up and the members' models, the backdrop's skyline card, the motes, the key,
    /// rim, fill and face lights, the floor's and the podium's textures and the light pool, the wardrobe's camera.
    /// Godot's positions are converted with GodotSpace (its Z mirrored).
    /// </summary>
    public sealed class LobbyStage
    {
        public const float PODIUM_TOP = 0.24f;
        public const float PODIUM_BACK = 0.4f;
        public const float CAM_DIST = 3.18f;
        public const float CAM_Y = 0.95f;
        public const float CAM_LOOK_Y = 1.1f;
        public const float CAM_FOV = 38f;
        /// <summary>MODEL_YAW: "nearly square to the camera, as in the concept" (Godot radians).</summary>
        public const float MODEL_YAW = Mathf.PI - 0.12f;

        public static readonly Color PODIUM_EDGE = new Color(1f, 0.68f, 0.05f);
        public static readonly Color FLOOR = new Color(0.30f, 0.28f, 0.29f);
        public static readonly Color PLATE = new Color(0.42f, 0.42f, 0.44f);
        public static readonly Color SUN_COLOR = new Color(1f, 0.62f, 0.38f);
        public const float SUN_ENERGY = 1.1f;
        /// <summary>sun.look_at(Vector3(-0.85, -0.17, 1.0)): "low sun behind the yard, to the right: backlight".</summary>
        public static readonly Vector3 SUN_TOWARD_GODOT = new Vector3(-0.85f, -0.17f, 1f);
        // the sky: "a warm purple dusk over an orange-pink horizon"
        public static readonly Color SKY_TOP = new Color(0.12f, 0.04f, 0.32f);
        public static readonly Color SKY_HORIZON = new Color(1f, 0.46f, 0.32f);
        public const float SKY_CURVE = 0.11f;
        public static readonly Color GROUND_HORIZON = new Color(0.40f, 0.24f, 0.24f);
        public static readonly Color GROUND_BOTTOM = new Color(0.05f, 0.04f, 0.05f);
        public const float GROUND_CURVE = 0.02f;           // (ProceduralSkyMaterial's default)
        // ambient_light_source COLOR: (0.58, 0.5, 0.62) at energy 0.34
        public static readonly Color AMBIENT = new Color(0.58f, 0.5f, 0.62f);
        public const float AMBIENT_ENERGY = 0.34f;

        /// <summary>static var hero_yaw: the hero's turn (Godot radians), kept while the game runs (a drag turns him).</summary>
        public static float HeroYaw = MODEL_YAW;

        /// <summary>The hero's model under `parent` (the chars lane's CharacterModel); null: the capsule stand-in.</summary>
        public static Func<Transform, ICharacterModel> NewHero { get; set; }

        public GameObject Root { get; private set; }
        public ICharacterModel Hero { get; private set; }
        public Camera Camera { get; private set; }
        public Light Sun { get; private set; }
        public Material Sky { get; private set; }

        readonly List<UnityEngine.Object> made = new List<UnityEngine.Object>();
        Transform heroHolder;

        /// <summary>Builds the stage under `parent` and puts `camera` where _main_view has it (null: none placed);
        /// the hero wears `bundle`.</summary>
        public static LobbyStage Build(Transform parent, Camera camera, string bundle)
        {
            var s = new LobbyStage();
            s.Root = new GameObject("LobbyStage");
            s.Root.transform.SetParent(parent, false);
            s.BuildSky(camera);
            s.BuildFloor();
            s.BuildSun();
            s.BuildPodium();
            s.BuildHero(bundle);
            s.PlaceCamera(camera);
            return s;
        }

        void BuildSky(Camera camera)
        {
            Sky = new Material(MapMaterials.LoadShader(MapMaterials.SkyShader)) { name = "LobbySky" };
            Sky.SetVector("_SkyTop", Vec(SKY_TOP));
            Sky.SetVector("_SkyHorizon", Vec(SKY_HORIZON));
            Sky.SetVector("_GroundHorizon", Vec(GROUND_HORIZON));
            Sky.SetVector("_GroundBottom", Vec(GROUND_BOTTOM));
            Sky.SetVector("_Curves", new Vector4(0.6f / SKY_CURVE, 0.6f / GROUND_CURVE, 1f, 0f));
            made.Add(Sky);
            RenderSettings.skybox = Sky;        // (the Lobby scene's own settings: they go with it)
            RenderSettings.fog = false;
            if (camera != null)
                camera.clearFlags = CameraClearFlags.Skybox;
        }

        static Vector4 Vec(Color c) => new Vector4(c.r, c.g, c.b, 1f);

        Material Mat(string name, Color color, bool sunLit, Color emission = default)
        {
            var m = Greybox.NewMaterial(name, color, sunLit, emission);
            Color amb = AMBIENT.linear * AMBIENT_ENERGY;
            m.SetVector("_AmbientSky", new Vector4(amb.r, amb.g, amb.b, 0f));
            m.SetVector("_AmbientGround", new Vector4(amb.r, amb.g, amb.b, 0f));
            made.Add(m);
            return m;
        }

        GameObject Part(string name, Transform parent, Mesh mesh, Material material, Vector3 position, Vector3 scale)
        {
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            go.transform.localScale = scale;
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = ShadowCastingMode.Off;
            return go;
        }

        /// <summary>"Ground: polished concrete": a 240 m plane (here a thin box, its top at 0).</summary>
        void BuildFloor()
        {
            Part("Floor", Root.transform, Greybox.PrimitiveMesh(PrimitiveType.Cube), Mat("LobbyFloor", FLOOR, true),
                new Vector3(0f, -0.01f, 0f), new Vector3(240f, 0.02f, 240f));
        }

        void BuildSun()
        {
            var go = new GameObject("Sun");
            go.transform.SetParent(Root.transform, false);
            var toward = GodotSpace.ToUnity(new Core.GVec3(SUN_TOWARD_GODOT.x, SUN_TOWARD_GODOT.y, SUN_TOWARD_GODOT.z));
            go.transform.rotation = Quaternion.LookRotation(toward.normalized);
            Sun = go.AddComponent<Light>();
            Sun.type = LightType.Directional;
            Sun.color = SUN_COLOR;
            Sun.intensity = SUN_ENERGY;
            Sun.shadows = LightShadows.None;      // shadow_enabled = false
        }

        /// <summary>_build_podium: the hex (HexPodium, PODIUM_BACK behind the hero): its plate (a six-sided
        /// CylinderMesh, top radius 1.0, bottom 1.1, PODIUM_TOP high, turned PI / 6) and the glowing edge just under
        /// its top (radius 1.035, 0.04 high, unshaded PODIUM_EDGE).</summary>
        void BuildPodium()
        {
            var hex = new GameObject("HexPodium");
            hex.transform.SetParent(Root.transform, false);
            hex.transform.localPosition = GodotSpace.ToUnity(new Core.GVec3(0f, 0f, -PODIUM_BACK));
            var plate = HexMesh("PodiumMesh", 1f, 1.1f, PODIUM_TOP, true);
            Part("Podium", hex.transform, plate, Mat("PodiumPlate", PLATE, true), new Vector3(0f, PODIUM_TOP * 0.5f, 0f), Vector3.one);
            var edge = HexMesh("PodiumEdgeMesh", 1.035f, 1.035f, 0.04f, false);
            Part("PodiumEdge", hex.transform, edge, Mat("PodiumEdge", Color.black, false, PODIUM_EDGE),
                new Vector3(0f, PODIUM_TOP - 0.03f, 0f), Vector3.one);
        }

        /// <summary>A six-sided CylinderMesh turned PI / 6 (a flat side to the camera): `top` and `bottom` radii,
        /// `height` tall about its middle, flat-shaded; `caps`: its top (the bottom is never seen).</summary>
        Mesh HexMesh(string name, float top, float bottom, float height, bool caps)
        {
            var v = new List<Vector3>();
            var n = new List<Vector3>();
            var t = new List<int>();
            float h = height * 0.5f;
            Vector3 Corner(int i, float r, float y)
            {
                float a = (30f + 60f * i) * Mathf.Deg2Rad;
                return new Vector3(Mathf.Sin(a) * r, y, Mathf.Cos(a) * r);
            }
            for (int i = 0; i < 6; i++)
            {
                var a0 = Corner(i, bottom, -h);
                var a1 = Corner(i + 1, bottom, -h);
                var b0 = Corner(i, top, h);
                var b1 = Corner(i + 1, top, h);
                var mid = (a0 + a1) * 0.5f;
                var normal = Vector3.Cross(a1 - a0, b0 - a0).normalized;
                if (Vector3.Dot(normal, new Vector3(mid.x, 0f, mid.z)) < 0f)
                    normal = -normal;           // (outwards)
                int k = v.Count;
                v.Add(a0); v.Add(a1); v.Add(b1); v.Add(b0);
                for (int j = 0; j < 4; j++)
                    n.Add(normal);
                AddQuad(t, v, k, normal);
            }
            if (caps)
            {
                int c = v.Count;
                v.Add(new Vector3(0f, h, 0f));
                n.Add(Vector3.up);
                for (int i = 0; i < 6; i++)
                {
                    v.Add(Corner(i, top, h));
                    n.Add(Vector3.up);
                }
                for (int i = 0; i < 6; i++)
                {
                    int p = c + 1 + i, q = c + 1 + (i + 1) % 6;
                    // wound so that its face looks up (a front face's (b - a) x (c - a) points out of it)
                    if (Vector3.Dot(Vector3.Cross(v[p] - v[c], v[q] - v[c]), Vector3.up) > 0f)
                    { t.Add(c); t.Add(p); t.Add(q); }
                    else
                    { t.Add(c); t.Add(q); t.Add(p); }
                }
            }
            var mesh = new Mesh { name = name };
            mesh.SetVertices(v);
            mesh.SetNormals(n);
            mesh.SetTriangles(t, 0);
            mesh.RecalculateBounds();
            made.Add(mesh);
            return mesh;
        }

        /// <summary>Two triangles of the quad at `k` (four corners in order), wound to face `normal`.</summary>
        static void AddQuad(List<int> t, List<Vector3> v, int k, Vector3 normal)
        {
            // Unity's front faces are clockwise as seen from the front: the front of (a, b, c) is where (b - a) x (c - a)
            // points (Vector3.Cross)
            bool same = Vector3.Dot(Vector3.Cross(v[k + 1] - v[k], v[k + 2] - v[k]), normal) > 0f;
            if (same)
            {
                t.Add(k); t.Add(k + 1); t.Add(k + 2);
                t.Add(k); t.Add(k + 2); t.Add(k + 3);
            }
            else
            {
                t.Add(k); t.Add(k + 2); t.Add(k + 1);
                t.Add(k); t.Add(k + 3); t.Add(k + 2);
            }
        }

        /// <summary>"Character": the model on the podium (position (0, PODIUM_TOP, 0), turned hero_yaw), set up with
        /// the profile's outfit and no weapon, then play_lobby(true).</summary>
        void BuildHero(string bundle)
        {
            var holder = new GameObject("Hero");
            holder.transform.SetParent(Root.transform, false);
            holder.transform.localPosition = new Vector3(0f, PODIUM_TOP, 0f);
            heroHolder = holder.transform;
            Hero = NewHero?.Invoke(holder.transform) ?? new CapsuleHero(holder.transform, Mat("HeroStandIn", new Color(0.86f, 0.86f, 0.9f), true),
                Mat("HeroVisor", new Color(0.1f, 0.1f, 0.12f), true));
            TurnHero(HeroYaw);
            Hero.Setup(bundle ?? "", false);
            Hero.PlayLobby(true);
        }

        /// <summary>The hero turned to `godotYaw` (radians, Godot's: rotation.y; kept in HeroYaw).</summary>
        public void TurnHero(float godotYaw)
        {
            HeroYaw = godotYaw;
            if (heroHolder != null)
                heroHolder.localRotation = Quaternion.Euler(0f, GodotSpace.YawToUnityDeg(godotYaw), 0f);
        }

        /// <summary>_main_view: the camera at (x, CAM_Y, CAM_DIST) looking at (x, CAM_LOOK_Y, 0), x = _cam_x(HERO_X):
        /// 0 for the hero in the middle; vertical field of view CAM_FOV.</summary>
        void PlaceCamera(Camera camera)
        {
            Camera = camera;
            if (camera == null)
                return;
            camera.fieldOfView = CAM_FOV;
            camera.nearClipPlane = 0.05f;
            camera.farClipPlane = 400f;
            camera.transform.position = GodotSpace.ToUnity(new Core.GVec3(0f, CAM_Y, CAM_DIST));
            camera.transform.LookAt(GodotSpace.ToUnity(new Core.GVec3(0f, CAM_LOOK_Y, 0f)));
        }

        /// <summary>The meshes and materials made here go (the scene's objects go with the scene).</summary>
        public void Dispose()
        {
            foreach (var o in made)
                if (o != null)
                    UnityEngine.Object.Destroy(o);
            made.Clear();
        }
    }

    /// <summary>
    /// The hero's stand-in until the chars lane's CharacterModel comes (LobbyStage.NewHero): a light capsule as tall as
    /// a fighter with a dark visor on its front (so a drag's turn shows), standing at its holder's feet. It answers
    /// character_model.gd's calls and does nothing with them.
    /// </summary>
    public sealed class CapsuleHero : ICharacterModel
    {
        public const float HEIGHT = 1.8f;
        public const float WIDTH = 0.55f;

        public GameObject Root { get; }

        public string Bundle { get; private set; } = "";
        public int LobbyPlays { get; private set; }

        public CapsuleHero(Transform parent, Material body, Material visor)
        {
            Root = new GameObject("HeroStandIn");
            Root.transform.SetParent(parent, false);
            var capsule = new GameObject("Body", typeof(MeshFilter), typeof(MeshRenderer));
            capsule.transform.SetParent(Root.transform, false);
            capsule.transform.localPosition = new Vector3(0f, HEIGHT * 0.5f, 0f);
            capsule.transform.localScale = new Vector3(WIDTH, HEIGHT * 0.5f, WIDTH);
            capsule.GetComponent<MeshFilter>().sharedMesh = Greybox.PrimitiveMesh(PrimitiveType.Capsule);
            capsule.GetComponent<MeshRenderer>().sharedMaterial = body;
            var front = new GameObject("Visor", typeof(MeshFilter), typeof(MeshRenderer));
            front.transform.SetParent(Root.transform, false);
            // the model's front: Godot's -Z, Unity's +Z
            front.transform.localPosition = new Vector3(0f, HEIGHT - 0.2f, WIDTH * 0.42f);
            front.transform.localScale = new Vector3(0.32f, 0.09f, 0.12f);
            front.GetComponent<MeshFilter>().sharedMesh = Greybox.PrimitiveMesh(PrimitiveType.Cube);
            front.GetComponent<MeshRenderer>().sharedMaterial = visor;
        }

        public void Setup(string bundleId, bool withWeapon = true) => Bundle = bundleId ?? "";
        public void ApplyBundle(string bundleId) => Bundle = bundleId ?? "";
        public void SetOutline(bool on) { }
        public void SetGlow(bool on) { }
        public void UpdateLocomotion(Vector2 v, int stance, bool onFloor, float delta) { }
        public bool GunUp() => false;
        public void RaiseGun() { }
        public bool StandingUp() => true;
        public float LandDip() => 0f;
        public void SetAim(float pitch, Vector3 aimDir) { }
        public void OnFire() { }
        public void OnPunch() { }
        public void OnJump() { }
        public void PlayReload(float seconds) { }
        public void PlayHeal(bool on) { }
        public void PlaySwap(string modelName, Color tint, float seconds) { }
        public void PlayHit() { }
        public void PlayThrow() { }
        public void PlayDeath() { }
        public void Revive() { }
        public void PlayVictory(string clip = "victory") { }
        public void PlayLobby(bool cheer = false) => LobbyPlays++;
        public Vector3 HeadUp() => Root.transform.position + Vector3.up * (HEIGHT + 0.1f);
        public void EmptyHands() { }
        public void EquipWeapon(string modelName, Color tint) { }
        public Vector3 MuzzlePosition() => Root.transform.position + Vector3.up * 1.4f;
        public bool ArmsUp() => false;
        public void PlaceGun() { }
        public Vector3 BonePosition(string role) => Root.transform.position + Vector3.up * HEIGHT * 0.5f;
    }
}
