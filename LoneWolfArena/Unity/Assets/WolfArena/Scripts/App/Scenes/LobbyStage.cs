using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Game;
using WolfArena.Game.World;
using WolfArena.UI;

namespace WolfArena.App
{
    /// <summary>
    /// scripts/lobby.gd (main) _build_stage, the lobby's 3D half as the launch build has it: the sky (its
    /// ProceduralSkyMaterial on WorldSky) and the environment's ambient colour, the concrete floor, the low sun
    /// behind the yard, the hexagonal podium (_build_podium: the diamond plate, its edge, the light pool on
    /// the floor), the yard behind (_build_backdrop: the container stacks in their paint, our emblem on the long one, the
    /// skyline card on the horizon, the lamp), the dust motes (_build_motes), the hero on the podium
    /// (CharacterModel: setup with the profile's outfit, no weapon, play_lobby) and his lights (the warm key, the cool and
    /// the warm rim, the soft fill, the face light), seen by the camera of _main_view (CAM_DIST, CAM_Y, CAM_LOOK_Y,
    /// CAM_FOV). The hero is an ICharacterModel: LobbyStage.NewHero (the chars lane's model) or a capsule stand-in.
    /// Everything is drawn with the world shader (MapMaterials.Standard: StandardMaterial3D's model, the spot and omni
    /// lights per pixel), as the chars lane draws the fighters. Godot's positions are converted with GodotSpace (its Z
    /// mirrored). The group's line-up (the round platforms, the members' models and lights, the row's camera frame) is
    /// LobbyStage.Lineup.cs, the wardrobe's camera and the aura LobbyStage.Wardrobe.cs. [sp-lineup] The environment's
    /// fog (exponential, not on the sky nor on what has disable_fog), tone map and adjustments and the key light's pass
    /// of its own: LobbyLook (the world shaders draw them, as a map's look), on while the stage is built; the key light's
    /// shadow follows the graphics level (SetQuality). The glow from MEDIUM up is Game/World/GlowPass.cs (by the look's
    /// level). The stage's MSAA steps are LobbyEntry's (ApplyQuality).
    /// Its colours are the game's own and not lobby.gd's (Tools/ported_from/look.txt, THE LOBBY'S YARD): a yard on a clear
    /// evening of the monsoon, a deep blue sky with lit clouds over one warm band, the ground wet and dark with the sky's blue
    /// in it, the stacks in strong paint with their shadow under them, one lamp, the works with their lit windows behind, and
    /// near him an open container with its lamp on (LobbyStage.Near.cs).
    /// </summary>
    public sealed partial class LobbyStage
    {
        public const float PODIUM_TOP = 0.24f;
        public const float PODIUM_BACK = 0.4f;
        public const float CAM_DIST = 3.18f;
        public const float CAM_Y = 0.95f;
        public const float CAM_LOOK_Y = 1.1f;
        public const float CAM_FOV = 38f;
        /// <summary>MODEL_YAW: "nearly square to the camera, as in the concept" (Godot radians).</summary>
        public const float MODEL_YAW = Mathf.PI - 0.12f;

        /// <summary>The podium's edge: worn slate. Teal is what goes (PLAY), not the ground.</summary>
        public static readonly Color PODIUM_EDGE = new Color(0x6E / 255f, 0x78 / 255f, 0x7C / 255f);
        /// <summary>The edge is a thin line just under the plate's top (m): the hero and PLAY shout, not the ground.</summary>
        public const float PODIUM_EDGE_H = 0.016f;
        /// <summary>How far the podium's soft shadow reaches past its foot (m).</summary>
        public const float PODIUM_SHADOW = 0.8f;
        public static readonly Color PODIUM_POOL = new Color(0.93f, 0.84f, 0.68f, 0.24f);
        /// <summary>The wet ground: dark, with the evening sky's blue in it.</summary>
        public static readonly Color FLOOR = new Color(0.17f, 0.24f, 0.27f);
        /// <summary>The wet ground's roughness: it gives the sky's band back, broken by the concrete's own grain.</summary>
        public const float FLOOR_ROUGHNESS = 0.3f;
        /// <summary>The podium's steel, worn and dull, a little lighter than the wet ground round it: dark trousers and shoes and the
        /// shade under them (LobbyStage.Feet.cs) stand out on it.</summary>
        public static readonly Color PLATE = new Color(0.27f, 0.32f, 0.33f);
        public const float PLATE_ROUGHNESS = 0.5f, PLATE_METALLIC = 0.35f;
        public static readonly Color SUN_COLOR = new Color(1f, 0.74f, 0.48f);
        public const float SUN_ENERGY = 1.1f;
        public const float SUN_ANGLE_MAX = 30f, SUN_CURVE = 0.1f;     // its glow in the sky (sun_angle_max, sun_curve)
        /// <summary>sun.look_at(Vector3(-0.85, -0.17, 1.0)): "low sun behind the yard, to the right: backlight".</summary>
        public static readonly Vector3 SUN_TOWARD_GODOT = new Vector3(-0.85f, -0.17f, 1f);
        // the sky: a deep blue, one warm band over the horizon
        public static readonly Color SKY_TOP = new Color(0.25f, 0.37f, 0.45f);
        public static readonly Color SKY_HORIZON = new Color(1f, 0.72f, 0.42f);
        public const float SKY_CURVE = 0.06f;
        public static readonly Color GROUND_HORIZON = new Color(0.33f, 0.35f, 0.34f);
        public static readonly Color GROUND_BOTTOM = new Color(0.05f, 0.07f, 0.075f);
        public const float GROUND_CURVE = 0.02f;           // (ProceduralSkyMaterial's default)
        // ambient_light_source COLOR, "low, so white fabric keeps its folds and shading": the shade is cool. (Godot's energy is
        // 0.34: with it the shaded sides of the stacks were nearly black before the new sky)
        public static readonly Color AMBIENT = new Color(0.54f, 0.62f, 0.64f);
        public const float AMBIENT_ENERGY = 0.44f;

        // the floor: "polished concrete", a 240 m plane, its texture 42 times across ("about 5.7 m per tile")
        public const float FLOOR_SIZE = 240f;
        public const float FLOOR_UV = 42f;
        // the podium's metal: diamond plate "projected along each axis" (uv1_triplanar, uv1_scale 1.3)
        public const float PLATE_UV = 1.3f;
        public const float POOL_SIZE = 5.5f;

        /// <summary>_build_backdrop's stacks: [prop, position (Godot), yaw (degrees), colour]: one either side, singles further out,
        /// a long one far behind (its door opens). Low, so that the sky is over the hero, and painted: the yard has its colours in
        /// the rain too.</summary>
        public static readonly (string file, Vector3 position, float yaw, Color color)[] STACKS =
        {
            ("container", new Vector3(-9.6f, 0f, -17f), 10f, new Color(0.22f, 0.70f, 0.52f)),          // river green
            ("container", new Vector3(-16.5f, 0f, -24f), -4f, new Color(1f, 0.72f, 0.30f)),            // turmeric
            ("container", new Vector3(10.6f, 0f, -18f), -8f, new Color(1f, 0.44f, 0.29f)),             // brick
            ("container", new Vector3(17f, 0f, -26f), 4f, new Color(0.36f, 0.56f, 0.46f)),             // bottle green
            ("container_40", new Vector3(2f, 0f, -33f), 0f, new Color(0.86f, 0.80f, 0.66f)),           // cream
        };
        /// <summary>A stack's box when its prop is missing (BoxMesh 6.06 x 2.59 x 2.44, its foot on the floor).</summary>
        public static readonly Vector3 STACK_FALLBACK = new Vector3(6.06f, 2.59f, 2.44f);
        /// <summary>The long one's length (container_40).</summary>
        public const float STACK_LONG = 12.19f;
        /// <summary>The soft shadow under every stack that stands on the ground: how far it reaches past the stack's foot (m), and its
        /// colour under the stack.</summary>
        public const float STACK_SHADOW = 1.1f;
        public static readonly Color STACK_SHADOW_COLOR = new Color(0.02f, 0.035f, 0.04f, 0.82f);
        /// <summary>SKYLINE: the painted card (the works with their lit windows, brick stacks, trees and palms under a clear evening
        /// sky with lit clouds: Tools/look/monsoon_hall.py, view yard, and yard_card.py), SKYLINE_W wide at SKYLINE_XZ, its lower 8 %
        /// under the floor.</summary>
        public const string SKYLINE = "Art/UI/lobby_skyline";
        public const float SKYLINE_W = 215f;
        public static readonly Vector2 SKYLINE_XZ = new Vector2(14f, -96f);
        /// <summary>"Plain blocks only if the card is missing": [centre, size] (Godot).</summary>
        public static readonly (Vector3 centre, Vector3 size)[] SKYLINE_FALLBACK =
        {
            (new Vector3(-22f, 9f, -84f), new Vector3(2.4f, 18f, 2.4f)), (new Vector3(-46f, 4f, -80f), new Vector3(34f, 8f, 12f)),
            (new Vector3(34f, 5f, -82f), new Vector3(30f, 10f, 12f)),
        };
        // one lamp by the left stack: its post and arm, a warm head, the glow round it and its light on the wet ground, a long
        // streak from its foot toward the camera (the glow's picture, stretched)
        public static readonly Color DARK = new Color(0.15f, 0.19f, 0.19f);
        public static readonly Vector3 LAMP_POS = new Vector3(-5.6f, 0f, -14.5f);
        public const float LAMP_H = 5f, LAMP_POST = 0.12f, LAMP_ARM = 0.9f;
        public static readonly Vector3 HEAD_SIZE = new Vector3(0.55f, 0.13f, 0.24f);
        public static readonly Color HEAD = new Color(1f * 2.4f, 0.80f * 2.4f, 0.52f * 2.4f);
        public const float LAMP_GLOW = 2.4f;
        public static readonly Color LAMP_GLOW_COLOR = new Color(1f, 0.76f, 0.46f, 0.5f);
        public static readonly Vector2 LAMP_STREAK = new Vector2(1.5f, 13f);
        public static readonly Color LAMP_STREAK_COLOR = new Color(1f, 0.74f, 0.44f, 0.34f);

        // the hero's lights (_build_stage: "warm key from the side with the only shadow, cool + warm rims, soft fill";
        // face_light())
        public static readonly Vector3 KEY_POS = new Vector3(3.1f, 4f, 2.7f);
        public static readonly Vector3 KEY_AT = new Vector3(0f, 1f, 0f);
        public const float KEY_ENERGY = 2.75f, KEY_RANGE = 12f, KEY_ANGLE = 28f;     // (its attenuation: StageLight)
        public static readonly Color KEY_COLOR = new Color(1f, 0.9f, 0.8f);
        public static readonly Vector3 RIM_POS = new Vector3(-2.6f, 3f, -2.6f);
        public static readonly Vector3 RIM_AT = new Vector3(0f, 1.25f, 0f);
        public const float RIM_ENERGY = 6f, RIM_RANGE = 10f, RIM_ANGLE = 30f;
        public static readonly Color RIM_COLOR = new Color(0.55f, 0.80f, 0.86f);
        public static readonly Vector3 RIM2_POS = new Vector3(2.8f, 2.6f, -2.4f);
        public static readonly Vector3 RIM2_AT = new Vector3(0f, 1.2f, 0f);
        public const float RIM2_ENERGY = 5f, RIM2_RANGE = 10f, RIM2_ANGLE = 30f;
        public static readonly Color RIM2_COLOR = new Color(1f, 0.70f, 0.42f);
        public static readonly Vector3 FILL_POS = new Vector3(-1.6f, 1.5f, 2.6f);
        public const float FILL_ENERGY = 0.65f, FILL_RANGE = 6f;
        public static readonly Color FILL_COLOR = new Color(0.76f, 0.88f, 0.90f);
        public static readonly Vector3 FACE_LIGHT_POS = new Vector3(0.45f, 2.25f, 2.7f);
        public static readonly Vector3 FACE_LIGHT_AT = new Vector3(0f, PODIUM_TOP + 1.63f, 0f);
        public const float FACE_LIGHT_ENERGY = 0.9f, FACE_LIGHT_RANGE = 5f, FACE_LIGHT_ANGLE = 9f;
        public static readonly Color FACE_LIGHT_COLOR = new Color(1f, 0.93f, 0.85f);

        // the motes: "warm dust motes drifting up through the light around the podium" (one CPUParticles3D of 30)
        public const int MOTES = 30;
        public const float MOTE_LIFETIME = 9f, MOTE_SIZE = 0.045f;
        public static readonly Vector3 MOTES_POS = new Vector3(0.4f, 1.3f, -1.6f);
        public static readonly Vector3 MOTES_EXTENTS = new Vector3(4.5f, 1.3f, 2.5f);

        /// <summary>static var hero_yaw: the hero's turn (Godot radians), kept while the game runs (a drag turns him).</summary>
        public static float HeroYaw = MODEL_YAW;

        /// <summary>The hero's model under `parent` (the chars lane's CharacterModel); null: the capsule stand-in.</summary>
        public static Func<Transform, ICharacterModel> NewHero { get; set; }

        public GameObject Root { get; private set; }
        public ICharacterModel Hero { get; private set; }
        public Camera Camera { get; private set; }
        public Light Sun { get; private set; }
        public Material Sky { get; private set; }
        /// <summary>KeyLight, RimLight, RimLight2, FillLight and FaceLight, in that order.</summary>
        public Light[] Lights { get; private set; }
        /// <summary>The yard behind the hero: the stacks and their shadows, the skyline, the lamp.</summary>
        public GameObject Backdrop { get; private set; }
        /// <summary>The dust motes (from MEDIUM up, with VISUAL EFFECTS on: SetQuality).</summary>
        public ParticleSystem Motes { get; private set; }

        readonly List<UnityEngine.Object> made = new List<UnityEngine.Object>();
        Transform heroHolder;
        bool lookOn;                    // [sp-lineup] this stage turned the lobby's look on (LobbyLook.Apply)

        /// <summary>Builds the stage under `parent` and puts `camera` where _main_view has it (null: none placed);
        /// the hero wears `bundle`; `graphics` and `effects`: the settings' graphics level and VISUAL EFFECTS.</summary>
        public static LobbyStage Build(Transform parent, Camera camera, string bundle, int graphics = 1, bool effects = true)
        {
            var s = new LobbyStage();
            s.Root = new GameObject("LobbyStage");
            s.Root.transform.SetParent(parent, false);
            s.BuildSky(camera);
            s.BuildFloor();
            s.BuildSun();
            s.BuildPodium();
            s.BuildLineup();            // (lobby.gd _build_lineup: the line-up's round platforms, hidden)
            s.BuildPlaces();            // (not in Godot: LobbyStage.Places.cs)
            s.BuildBackdrop();
            s.BuildNear();              // (not in Godot: LobbyStage.Near.cs)
            s.BuildDoor();              // (not in Godot: LobbyStage.Door.cs)
            s.BuildMotes();
            s.BuildRain();              // (not in Godot: LobbyStage.Rain.cs)
            s.BuildHero(bundle);
            s.BuildShoes();             // (not in Godot: LobbyStage.Feet.cs)
            s.BuildGroupView();         // (group_view and _build_member_lights)
            s.BuildLights();
            s.PlaceCamera(camera);
            // [sp-lineup] _build_stage's environment (StageEnv) for the world shaders: the key light is the one with a
            // pass of its own from MEDIUM up
            LobbyLook.Apply(graphics, s.Lights[0].transform.position, AmbientLinear);
            s.lookOn = true;
            s.SetQuality(graphics, effects);
            return s;
        }

        /// <summary>_apply_quality's part of the stage: the hero's outfit glow (set_glow(g >= 1): "an outfit's emission
        /// (CharacterModel.glow_wanted): off on LOW"), the dust motes only from MEDIUM up and with VISUAL EFFECTS on
        /// ("CPU-simulated: LOW and VISUAL EFFECTS off drop them"); the line-up's members' glow and lights (SetLineupQuality:
        /// "set_glow(g >= 1)" on every member too, _sync_member_lights). [sp-lineup] And the look's (LobbyLook.SetLevel:
        /// the 8-bit buffer on LOW, the key light's pass of its own from MEDIUM up) and the key light's shadow
        /// (key_light.shadow_enabled = g >= 1, soft: ProjectSetup's URP assets draw it from MEDIUM up).</summary>
        public void SetQuality(int graphics, bool effects)
        {
            Hero?.SetGlow(graphics >= 1);
            SetLineupQuality(graphics);
            if (lookOn)
                LobbyLook.SetLevel(graphics);
            KeepTheShade();
            if (Lights != null && Lights.Length > 0 && Lights[0] != null)
                Lights[0].shadows = LobbyLookRules.KeyShadow(graphics) ? LightShadows.Soft : LightShadows.None;
            SetRain(graphics, effects);
            if (Motes == null)
                return;
            bool on = LobbyLookRules.Motes(graphics, effects);
            Motes.gameObject.SetActive(on);
            if (on && !Motes.isPlaying)
                Motes.Play();
        }

        /// <summary>The environment: its ProceduralSkyMaterial (WorldSky) and its ambient light, a colour ([sp-lineup] the
        /// world shaders take it from LobbyLook; Unity's ambient probe holds it too, for any other shader).</summary>
        void BuildSky(Camera camera)
        {
            Sky = SkyMaterial();
            made.Add(Sky);
            RenderSettings.skybox = Sky;        // (the Lobby scene's own settings: they go with it)
            RenderSettings.fog = false;
            Color ambient = AmbientLinear;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = ambient.gamma;
            var probe = new SphericalHarmonicsL2();
            probe.AddAmbientLight(ambient);
            RenderSettings.ambientProbe = probe;
            if (camera != null)
                camera.clearFlags = CameraClearFlags.Skybox;
        }

        /// <summary>The yard's look, its sky and its air again, when something out of sight has put its own on while the yard is on the
        /// screen (the hall of the start's shader warm-up: StartWatch). Not in Godot, where each viewport has a world of its own.</summary>
        public void TakeTheLook()
        {
            if (!lookOn || Root == null)
                return;
            LobbyLook.Apply(LobbyLook.Level, LobbyLook.KeyLight, LobbyLook.Ambient);       // (the last one that comes on draws)
            LobbyLook.Clear();
            KeepTheShade();
            RenderSettings.skybox = Sky;
            RenderSettings.fog = false;
        }

        /// <summary>The ambient light, linear: Godot's ambient_light_color made linear, times its energy.</summary>
        public static Color AmbientLinear
        {
            get
            {
                Color a = AMBIENT.linear * AMBIENT_ENERGY;
                a.a = 1f;
                return a;
            }
        }

        static Vector4 Vec(Color c) => new Vector4(c.r, c.g, c.b, 1f);

        static Texture2D Tex(string name) => Resources.Load<Texture2D>(MapKit.TEX + name);

        /// <summary>A StandardMaterial3D of the stage (the world shader): `albedo` as Godot writes it (sRGB),
        /// `uv`: uv1_scale.</summary>
        Material Std(string name, Color albedo, float roughness, float metallic, Texture2D texture = null,
            Texture2D normal = null, float normalScale = 1f, float uv = 1f)
        {
            var d = new MapMaterialDef
            {
                Key = name, Albedo = albedo, Roughness = roughness, Metallic = metallic, NormalScale = normalScale,
                Uv1Scale = new Vector3(uv, uv, 1f),
            };
            var m = MapMaterials.Standard(d, texture, normal);
            made.Add(m);
            return m;
        }

        /// <summary>A GLB's own material as Godot imports it (a StandardMaterial3D of its colour, metallic and roughness, seen
        /// from both sides), drawn by the world shader like the rest of the stage, one for all the stacks: the material glTFast
        /// makes has a shader of its own, which knows neither the stage's fog and tone map nor the glow's buffer (GlowPass).
        /// </summary>
        Material Own(Material glb)
        {
            if (glb == null)
                return null;
            string name = "Own_" + glb.name;
            foreach (var o in made)
                if (o is Material known && known.name == name)
                    return known;
            Vector4 c = glb.HasProperty("baseColorFactor") ? glb.GetVector("baseColorFactor") : Vector4.one;     // (sRGB)
            var d = new MapMaterialDef
            {
                Key = name, Albedo = new Color(c.x, c.y, c.z, 1f), CullMode = 2,
                Metallic = glb.HasProperty("metallicFactor") ? glb.GetFloat("metallicFactor") : 0f,
                Roughness = glb.HasProperty("roughnessFactor") ? glb.GetFloat("roughnessFactor") : 1f,
            };
            var m = MapMaterials.Standard(d, null, null);
            made.Add(m);
            return m;
        }

        /// <summary>lobby.gd _unshaded(c, additive, tex): an unshaded StandardMaterial3D; additive: alpha-blended, added
        /// to what is behind, two-sided and out of the fog (disable_fog).</summary>
        Material Unshaded(string name, Color c, bool additive = false, Texture2D texture = null)
        {
            var d = new MapMaterialDef { Key = name, Albedo = c, ShadingMode = 0 };
            if (c.a < 1f)
                d.Transparency = 1;         // (a colour one sees through)
            if (additive)
            {
                d.Transparency = 1;
                d.CullMode = 2;
                d.DisableFog = true;        // [sp-lineup]
            }
            var m = MapMaterials.Standard(d, texture, null);
            if (additive)
                m.SetFloat("_DstBlend", (float)BlendMode.One);      // BLEND_MODE_ADD: src x alpha + dst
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

        /// <summary>A Godot BoxMesh of `size` centred at `centre` (Godot space) under `parent`.</summary>
        GameObject Box(string name, Transform parent, Material material, Vector3 centre, Vector3 size) =>
            Part(name, parent, Greybox.PrimitiveMesh(PrimitiveType.Cube), material, GodotVec.ToUnity(centre), size);

        /// <summary>A flat quad of `size` about its middle with UVs 0..1 across it (Godot's PlaneMesh and QuadMesh, the
        /// texture the right way round from the side they face): `up` lies on the floor facing up, else it stands facing
        /// the camera (Godot's +Z). Normals, and tangents for a normal map.</summary>
        Mesh Quad(string name, Vector2 size, bool up)
        {
            float w = size.x * 0.5f, h = size.y * 0.5f;
            Vector3 normal = up ? Vector3.up : Vector3.back;
            Vector3 P(float x, float y) => up ? new Vector3(x, 0f, y) : new Vector3(x, y, 0f);
            var v = new List<Vector3> { P(-w, -h), P(w, -h), P(w, h), P(-w, h) };
            var uv = new List<Vector2> { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0f, 1f) };
            var n = new List<Vector3> { normal, normal, normal, normal };
            var t = new List<int>();
            AddQuad(t, v, 0, normal);
            var mesh = new Mesh { name = name };
            mesh.SetVertices(v);
            mesh.SetNormals(n);
            mesh.SetUVs(0, uv);
            mesh.SetTriangles(t, 0);
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();
            made.Add(mesh);
            return mesh;
        }

        /// <summary>"Ground: polished concrete", wet: a 240 m plane, floor_concrete.png 42 times across with its normal map at
        /// 0.35 ("polished concrete, not rippled sand"). The key light's shadow never lies on it: Godot looks a lamp's
        /// shadow up from a surface's corners, lifted off it by a share of their distance to the lamp, and this plane's
        /// corners are 170 m away (1.6 m up on a computer, 3.3 m on a phone, over all that casts one).</summary>
        void BuildFloor()
        {
            var floor = Std("LobbyFloor", FLOOR, FLOOR_ROUGHNESS, 0.15f, Tex("floor_concrete"), Tex("floor_concrete_n"), 0.35f, FLOOR_UV);
            floor.SetFloat("_ReceiveShadows", 0f);
            Part("Floor", Root.transform, Quad("FloorMesh", new Vector2(FLOOR_SIZE, FLOOR_SIZE), true), floor,
                Vector3.zero, Vector3.one);
        }

        /// <summary>The ProceduralSkyMaterial with the stage's sun in it, for WorldSky.shader and for the reflection the
        /// stage's surfaces have of it (Editor/Import/StageSkyBake.cs, to be run again when a value here changes: its test
        /// says so).</summary>
        public static Material SkyMaterial() =>
            SkyMaterial(SKY_TOP, SKY_HORIZON, SKY_CURVE, GROUND_HORIZON, GROUND_BOTTOM, SUN_COLOR);

        /// <summary>The same sky in these colours.</summary>
        public static Material SkyMaterial(Color top, Color horizon, float curve, Color groundHorizon, Color groundBottom, Color sun)
        {
            var sky = new Material(MapMaterials.LoadShader(MapMaterials.SkyShader)) { name = "LobbySky" };
            sky.SetVector("_SkyTop", Vec(top));
            sky.SetVector("_SkyHorizon", Vec(horizon));
            sky.SetVector("_GroundHorizon", Vec(groundHorizon));
            sky.SetVector("_GroundBottom", Vec(groundBottom));
            sky.SetVector("_Curves", new Vector4(0.6f / curve, 0.6f / GROUND_CURVE, 1f, 0f));
            sky.SetVector("_SunColor", new Vector4(sun.r * SUN_ENERGY, sun.g * SUN_ENERGY, sun.b * SUN_ENERGY, 1f));
            sky.SetVector("_SunToward", -GodotVec.ToUnity(SUN_TOWARD_GODOT).normalized);
            sky.SetVector("_SunShape", new Vector4(Mathf.Cos(SUN_ANGLE_MAX * Mathf.Deg2Rad), 1.6f / Mathf.Pow(SUN_CURVE, 1.4f), 0f, 0f));
            return sky;
        }

        void BuildSun()
        {
            var go = new GameObject("Sun");
            go.transform.SetParent(Root.transform, false);
            var toward = GodotSpace.ToUnity(new GVec3(SUN_TOWARD_GODOT.x, SUN_TOWARD_GODOT.y, SUN_TOWARD_GODOT.z));
            go.transform.rotation = Quaternion.LookRotation(toward.normalized);
            Sun = go.AddComponent<Light>();
            Sun.type = LightType.Directional;
            Sun.color = SUN_COLOR;
            Sun.intensity = SUN_ENERGY;
            Sun.shadows = LightShadows.None;      // shadow_enabled = false
        }

        /// <summary>_build_podium: the hex (HexPodium, PODIUM_BACK behind the hero): its plate (a six-sided
        /// CylinderMesh, top radius 1.0, bottom 1.1, PODIUM_TOP high, turned PI / 6) of diamond plate (PLATE_METALLIC,
        /// PLATE_ROUGHNESS, the plate's texture and normal map PLATE_UV times a metre: HexMesh), the edge
        /// just under its top (radius 1.02, PODIUM_EDGE_H high, unshaded PODIUM_EDGE), its soft shadow
        /// and the light pool on the floor round it (PodiumPool: a 5.5 m plane of glow.png in PODIUM_POOL, added to the
        /// floor).</summary>
        void BuildPodium()
        {
            var hex = new GameObject("HexPodium");
            hex.transform.SetParent(Root.transform, false);
            hex.transform.localPosition = GodotSpace.ToUnity(new GVec3(0f, 0f, -PODIUM_BACK));
            var plate = HexMesh("PodiumMesh", 1f, 1.1f, PODIUM_TOP, true);
            var metal = Std("PodiumPlate", PLATE, PLATE_ROUGHNESS, PLATE_METALLIC, Tex("diamond_plate"), Tex("diamond_plate_n"));
            plateMat = metal;               // (_plate_mat: "Its metal also tops the line-up's round platforms")
            // (it casts no shadow, though Godot's does: the key light's could lie on the floor alone, where none is seen)
            Part("Podium", hex.transform, plate, metal, new Vector3(0f, PODIUM_TOP * 0.5f, 0f), Vector3.one);
            var edge = HexMesh("PodiumEdgeMesh", 1.02f, 1.02f, PODIUM_EDGE_H, false);
            Part("PodiumEdge", hex.transform, edge, Unshaded("PodiumEdge", PODIUM_EDGE), new Vector3(0f, PODIUM_TOP - PODIUM_EDGE_H, 0f),
                Vector3.one);
            Part("PodiumShadow", hex.transform, HexShadow(1.1f), ShadowMaterial(), Vector3.zero, Vector3.one);
            var glow = Tex("glow");
            if (glow != null)
                Part("PodiumPool", hex.transform, Quad("PodiumPoolMesh", new Vector2(POOL_SIZE, POOL_SIZE), true),
                    Unshaded("PodiumPool", PODIUM_POOL, true, glow), new Vector3(0f, 0.01f, 0f), Vector3.one);
        }

        /// <summary>The soft shadow round a six-sided foot of radius `foot` (its corners as HexMesh's): dark at the foot,
        /// nothing PODIUM_SHADOW past it.</summary>
        Mesh HexShadow(float foot)
        {
            var v = new List<Vector3>();
            var n = new List<Vector3>();
            var uv = new List<Vector2>();
            var c = new List<Color>();
            var t = new List<int>();
            for (int i = 0; i < 6; i++)
            {
                float a = (30f + 60f * i) * Mathf.Deg2Rad;
                var way = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
                for (int ring = 0; ring < 2; ring++)
                {
                    v.Add(way * (ring == 0 ? foot * 0.98f : foot + PODIUM_SHADOW) + new Vector3(0f, 0.014f, 0f));
                    n.Add(Vector3.up);
                    uv.Add(Vector2.zero);
                    c.Add(ring == 0 ? STACK_SHADOW_COLOR : WithAlpha(STACK_SHADOW_COLOR, 0f));
                }
            }
            for (int i = 0; i < 6; i++)
            {
                int k = i * 2, next = (i + 1) % 6 * 2;
                AddTri(t, v, k, k + 1, next + 1, Vector3.up);
                AddTri(t, v, k, next + 1, next, Vector3.up);
            }
            return FlatMesh("PodiumShadow", v, n, uv, c, t);
        }

        /// <summary>A six-sided CylinderMesh turned PI / 6 (a flat side to the camera): `top` and `bottom` radii,
        /// `height` tall about its middle; `caps`: its top (the bottom is never seen). Its sides' normals look away from
        /// its middle at each corner, as Godot's do (the light runs softly round the edges). Its UVs lay the texture on it
        /// at PLATE_UV a metre as the plate's triplanar UVs do, along the axes the mesh has before its turn: the top from
        /// above, each side from the axis that faces it most (Godot blends the others in by the normal).</summary>
        Mesh HexMesh(string name, float top, float bottom, float height, bool caps)
        {
            var v = new List<Vector3>();
            var n = new List<Vector3>();
            var uv = new List<Vector2>();
            var t = new List<int>();
            float h = height * 0.5f;
            Vector3 Corner(int i, float r, float y)
            {
                float a = (30f + 60f * i) * Mathf.Deg2Rad;
                return new Vector3(Mathf.Sin(a) * r, y, Mathf.Cos(a) * r);
            }
            Vector3 Away(int i) => (Corner(i, height, 0f) + new Vector3(0f, bottom - top, 0f)).normalized;
            // a point of the turned mesh along the axes it had before the turn (x, z)
            float cos = Mathf.Cos(Mathf.PI / 6f), sin = Mathf.Sin(Mathf.PI / 6f);
            Vector2 Own(Vector3 p) => new Vector2(p.x * cos + p.z * sin, p.z * cos - p.x * sin);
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
                Vector2 faces = Own(mid);
                bool fromX = Mathf.Abs(faces.x) > Mathf.Abs(faces.y);
                int k = v.Count;
                v.Add(a0); v.Add(a1); v.Add(b1); v.Add(b0);
                n.Add(Away(i)); n.Add(Away(i + 1)); n.Add(Away(i + 1)); n.Add(Away(i));
                for (int j = 0; j < 4; j++)
                {
                    Vector2 own = Own(v[k + j]);
                    uv.Add(new Vector2(fromX ? own.y : own.x, v[k + j].y) * PLATE_UV);
                }
                AddQuad(t, v, k, normal);
            }
            if (caps)
            {
                int c = v.Count;
                v.Add(new Vector3(0f, h, 0f));
                n.Add(Vector3.up);
                uv.Add(Vector2.zero);
                for (int i = 0; i < 6; i++)
                {
                    var p = Corner(i, top, h);
                    v.Add(p);
                    n.Add(Vector3.up);
                    uv.Add(Own(p) * PLATE_UV);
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
            mesh.SetUVs(0, uv);
            mesh.SetTriangles(t, 0);
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();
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

        /// <summary>_build_backdrop: the stacks (STACKS: the prop GLBs; each surface whose GLB material has "paint" in its
        /// name repainted: the stack's colour on container_paint.png, roughness 0.78, metallic 0.2, corrugated_n.png at
        /// 0.55, "rougher, softer ribs than in the match: far away, sharp rib highlights turn into sparkling lines"; the
        /// other surfaces keep the GLB's own materials: Own), their shadow on the ground (no emblem on the long one: it lay behind
        /// the hero's hand), the skyline card (or its plain blocks) and the lamp.</summary>
        void BuildBackdrop()
        {
            Backdrop = new GameObject("Backdrop");
            Backdrop.transform.SetParent(Root.transform, false);
            var kit = new MapKit();
            var props = new Dictionary<string, (Mesh mesh, string[] names, Material[] own)>(StringComparer.Ordinal);
            Texture2D paint = Tex("container_paint"), ribs = Tex("corrugated_n");
            for (int i = 0; i < STACKS.Length; i++)
            {
                var s = STACKS[i];
                if (!props.TryGetValue(s.file, out var prop))
                {
                    prop = PropMesh(kit, s.file);
                    props[s.file] = prop;
                }
                var node = new GameObject("Stack_" + i);
                node.transform.SetParent(Backdrop.transform, false);
                node.transform.localPosition = GodotVec.ToUnity(s.position);
                node.transform.localRotation = Quaternion.Euler(0f, GodotSpace.YawToUnityDeg(s.yaw * Mathf.Deg2Rad), 0f);
                if (prop.mesh == null)
                {
                    Part("Box", node.transform, Greybox.PrimitiveMesh(PrimitiveType.Cube), Std("StackBox_" + i, s.color, 1f, 0f),
                        new Vector3(0f, STACK_FALLBACK.y * 0.5f, 0f), STACK_FALLBACK);
                    continue;
                }
                Material painted = null;
                var mats = new Material[prop.names.Length];
                for (int k = 0; k < mats.Length; k++)
                {
                    if (GStr.ToLower(prop.names[k]).IndexOf("paint", StringComparison.Ordinal) >= 0)
                        mats[k] = painted ??= Std("StackPaint_" + i, s.color, 0.78f, 0.2f, paint, ribs, 0.55f);
                    else
                        mats[k] = Own(prop.own[k]);
                }
                var go = Part(s.file, node.transform, prop.mesh, mats[0], Vector3.zero, Vector3.one);
                go.GetComponent<MeshRenderer>().sharedMaterials = mats;
            }
            BuildStackShadows();
            if (!BuildSkyline())
            {
                var dark = Std("SkylineBlocks", DARK, 0.9f, 0f);
                foreach (var b in SKYLINE_FALLBACK)
                    Box("SkylineBlock", Backdrop.transform, dark, b.centre, b.size);
            }
            BuildLamp();
        }

        /// <summary>The soft shadow under every stack that stands on the ground (STACK_SHADOW past its foot, dark under it, nothing at
        /// its edge), so that the boxes stand and do not float: one flat mesh for all, lit by nothing.</summary>
        void BuildStackShadows()
        {
            var v = new List<Vector3>();
            var n = new List<Vector3>();
            var uv = new List<Vector2>();
            var c = new List<Color>();
            var t = new List<int>();
            Color dark = STACK_SHADOW_COLOR, none = WithAlpha(dark, 0f);
            foreach (var s in STACKS)
            {
                if (s.position.y > 0.01f)
                    continue;
                float x = (s.file == "container_40" ? STACK_LONG : STACK_FALLBACK.x) * 0.5f, z = STACK_FALLBACK.z * 0.5f;
                Quaternion turn = Quaternion.Euler(0f, GodotSpace.YawToUnityDeg(s.yaw * Mathf.Deg2Rad), 0f);
                Vector3 at = GodotVec.ToUnity(s.position) + new Vector3(0f, 0.014f, 0f);
                int k = v.Count;
                for (int ring = 0; ring < 2; ring++)
                    for (int i = 0; i < 4; i++)
                    {
                        float past = ring * STACK_SHADOW, sx = i == 1 || i == 2 ? 1f : -1f, sz = i >= 2 ? 1f : -1f;
                        v.Add(at + turn * new Vector3(sx * (x + past), 0f, sz * (z + past)));
                        n.Add(Vector3.up);
                        uv.Add(Vector2.zero);
                        c.Add(ring == 0 ? dark : none);
                    }
                AddTri(t, v, k, k + 1, k + 2, Vector3.up);
                AddTri(t, v, k, k + 2, k + 3, Vector3.up);
                for (int i = 0; i < 4; i++)
                {
                    int i1 = (i + 1) % 4;
                    AddTri(t, v, k + i, k + i1, k + 4 + i1, Vector3.up);
                    AddTri(t, v, k + i, k + 4 + i1, k + 4 + i, Vector3.up);
                }
            }
            Part("StackShadows", Backdrop.transform, FlatMesh("StackShadows", v, n, uv, c, t), ShadowMaterial(), Vector3.zero, Vector3.one);
        }

        /// <summary>A shadow's mesh with its own colours.</summary>
        Mesh FlatMesh(string name, List<Vector3> v, List<Vector3> n, List<Vector2> uv, List<Color> c, List<int> t)
        {
            var mesh = new Mesh { name = name };
            mesh.SetVertices(v);
            mesh.SetNormals(n);
            mesh.SetUVs(0, uv);
            mesh.SetColors(c);
            mesh.SetTriangles(t, 0);
            mesh.RecalculateBounds();
            made.Add(mesh);
            return mesh;
        }

        /// <summary>The one material of all soft shadows on the ground: the mesh's own colours, lit by nothing.</summary>
        Material ShadowMaterial()
        {
            if (shadowMat == null)
            {
                shadowMat = MapMaterials.Standard(new MapMaterialDef { Key = "Shadows", ShadingMode = 0, Transparency = 1, VertexColorAsAlbedo = true },
                    null, null);
                made.Add(shadowMat);
            }
            return shadowMat;
        }

        Material shadowMat;

        /// <summary>The yard's lamp (LAMP_POS): a thin post with an arm to the right, a warm head under it, the glow round the head and
        /// its light on the wet ground, which runs from under it toward the camera.</summary>
        void BuildLamp()
        {
            var lamp = new GameObject("Lamp");
            lamp.transform.SetParent(Backdrop.transform, false);
            var post = Std("LampPost", DARK, 0.6f, 0.2f);
            Vector3 head = LAMP_POS + new Vector3(LAMP_ARM, LAMP_H - 0.1f, 0f);
            Box("Post", lamp.transform, post, LAMP_POS + new Vector3(0f, LAMP_H * 0.5f, 0f), new Vector3(LAMP_POST, LAMP_H, LAMP_POST));
            Box("Arm", lamp.transform, post, LAMP_POS + new Vector3(LAMP_ARM * 0.5f, LAMP_H, 0f), new Vector3(LAMP_ARM + LAMP_POST, LAMP_POST * 0.8f, LAMP_POST * 0.8f));
            Box("LampHead", lamp.transform, Unshaded("LampHead", HEAD), head, HEAD_SIZE);
            Texture2D glow = Tex("glow");
            if (glow == null)
                return;
            Part("LampGlow", lamp.transform, Quad("LampGlowMesh", new Vector2(LAMP_GLOW, LAMP_GLOW), false),
                Unshaded("LampGlow", LAMP_GLOW_COLOR, true, glow), GodotVec.ToUnity(head + new Vector3(0f, 0f, 0.2f)), Vector3.one);
            // (toward the camera's own foot: a wet ground gives a lamp back in that line)
            Vector3 foot = GodotVec.ToUnity(new Vector3(head.x, 0f, head.z)), eye = GodotVec.ToUnity(new Vector3(0f, 0f, CAM_DIST));
            Vector3 way = (eye - foot).normalized;
            GameObject streak = Part("LampStreak", lamp.transform, Quad("LampStreakMesh", LAMP_STREAK, true),
                Unshaded("LampStreak", LAMP_STREAK_COLOR, true, glow), foot + way * (LAMP_STREAK.y * 0.46f) + new Vector3(0f, 0.018f, 0f), Vector3.one);
            streak.transform.localRotation = Quaternion.LookRotation(way);
        }

        /// <summary>A prop GLB (MapKit.PropParts: Resources Art/props/<file> read into Godot space) as one Unity mesh in the
        /// prop's own space, a submesh per surface, with each surface's GLB material name and the material glTFast made
        /// of it; no mesh when the file is missing.</summary>
        (Mesh mesh, string[] names, Material[] own) PropMesh(MapKit kit, string file)
        {
            var parts = kit.PropParts(file);
            if (parts.Count == 0)
                return (null, Array.Empty<string>(), Array.Empty<Material>());
            var v = new List<Vector3>();
            var n = new List<Vector3>();
            var uv = new List<Vector2>();
            var subs = new List<int[]>();
            var names = new List<string>();
            var own = new List<Material>();
            foreach (var part in parts)
            {
                foreach (var ps in part.Surfaces)
                {
                    int at = v.Count;
                    for (int k = 0; k < ps.Positions.Length; k++)
                    {
                        v.Add(GodotVec.ToUnity(part.Local * ps.Positions[k]));
                        n.Add(GodotVec.ToUnity((part.Local.Basis * ps.Normals[k]).normalized));
                        uv.Add(new Vector2(ps.Uvs[k].x, 1f - ps.Uvs[k].y));
                    }
                    // the triangles keep their order (MapKit: the mirror keeps a front face a front face)
                    var t = new int[ps.Indices.Length];
                    for (int k = 0; k < t.Length; k++)
                        t[k] = at + ps.Indices[k];
                    subs.Add(t);
                    names.Add(ps.GlbMaterial ?? "");
                    own.Add(ps.Own);
                }
            }
            var mesh = new Mesh { name = "Lobby_" + file };
            mesh.indexFormat = v.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            mesh.SetVertices(v);
            mesh.SetNormals(n);
            mesh.SetUVs(0, uv);
            mesh.subMeshCount = subs.Count;
            for (int i = 0; i < subs.Count; i++)
                mesh.SetTriangles(subs[i], i, false);
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();         // (the paint's normal map)
            made.Add(mesh);
            return (mesh, names.ToArray(), own.ToArray());
        }

        /// <summary>_build_skyline: "one big unshaded quad far behind the yard (one draw call), its texture painted with
        /// transparency above the silhouettes, so the procedural [...] sky shows through. Its lower edge sits under the
        /// floor." SKYLINE_W wide, as tall as the texture's shape makes it (its clouds are painted too: they fade into the
        /// sky at its upper edge); false when the card is missing.</summary>
        bool BuildSkyline()
        {
            var tex = Resources.Load<Texture2D>(SKYLINE);
            if (tex == null)
                return false;
            float w = SKYLINE_W;
            float h = w * tex.height / tex.width;
            // disable_fog: "the card's haze is painted in (far layers paler)" [sp-lineup]
            var d = new MapMaterialDef
            {
                Key = "Skyline", ShadingMode = 0, Transparency = 1, DisableReceiveShadows = true, DisableFog = true,
            };
            var m = MapMaterials.Standard(d, tex, null);
            made.Add(m);
            Part("Skyline", Backdrop.transform, Quad("SkylineMesh", new Vector2(w, h), false), m,
                GodotVec.ToUnity(new Vector3(SKYLINE_XZ.x, h * 0.5f - h * 0.08f, SKYLINE_XZ.y)), Vector3.one);
            return true;
        }

        /// <summary>_build_motes: "warm dust motes drifting up through the light around the podium": MOTES additive quads
        /// of glow.png (MOTE_SIZE, scaled 0.5 to 1.3) living MOTE_LIFETIME s (all there from the start: preprocess 9),
        /// born in a box of extents MOTES_EXTENTS round MOTES_POS, drifting up and to the right (direction (0.3, 1, 0)
        /// within 35 degrees at 0.05 to 0.18 m/s, gravity (0.03, 0.02, 0)) and fading in and out on the colour ramp. Unity's
        /// particle system: the spread is a box of velocities round Godot's cone (x -0.056..0.141, y 0.031..0.18,
        /// z +-0.103 m/s).</summary>
        void BuildMotes()
        {
            var go = new GameObject("Motes", typeof(ParticleSystem));
            go.transform.SetParent(Root.transform, false);
            go.transform.localPosition = GodotVec.ToUnity(MOTES_POS);
            var p = go.GetComponent<ParticleSystem>();
            p.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = p.main;
            main.duration = MOTE_LIFETIME;
            main.loop = true;
            main.prewarm = true;
            main.startLifetime = MOTE_LIFETIME;
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(MOTE_SIZE * 0.5f, MOTE_SIZE * 1.3f);
            main.startColor = Color.white;
            main.maxParticles = MOTES;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.playOnAwake = true;
            var emission = p.emission;
            emission.rateOverTime = MOTES / MOTE_LIFETIME;
            var shape = p.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = MOTES_EXTENTS * 2f;
            var velocity = p.velocityOverLifetime;
            velocity.enabled = true;
            velocity.space = ParticleSystemSimulationSpace.World;
            velocity.x = new ParticleSystem.MinMaxCurve(-0.056f, 0.141f);
            velocity.y = new ParticleSystem.MinMaxCurve(0.031f, 0.18f);
            velocity.z = new ParticleSystem.MinMaxCurve(-0.103f, 0.103f);
            var force = p.forceOverLifetime;
            force.enabled = true;
            force.space = ParticleSystemSimulationSpace.World;
            force.x = new ParticleSystem.MinMaxCurve(0.03f);
            force.y = new ParticleSystem.MinMaxCurve(0.02f);
            force.z = new ParticleSystem.MinMaxCurve(0f);
            var colour = p.colorOverLifetime;
            colour.enabled = true;
            var ramp = new Gradient();
            ramp.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(0.96f, 0.88f, 0.74f), 0f), new GradientColorKey(new Color(0.96f, 0.88f, 0.74f), 0.25f),
                    new GradientColorKey(new Color(0.90f, 0.86f, 0.76f), 0.75f), new GradientColorKey(new Color(0.90f, 0.86f, 0.76f), 1f),
                },
                new[]
                {
                    new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.5f, 0.25f), new GradientAlphaKey(0.35f, 0.75f),
                    new GradientAlphaKey(0f, 1f),
                });
            colour.color = ramp;
            var d = new MapMaterialDef
            {
                // (_unshaded(Color.WHITE, true, glow): additive, out of the fog [sp-lineup])
                Key = "Motes", ShadingMode = 0, Transparency = 1, CullMode = 2, VertexColorAsAlbedo = true, DisableFog = true,
            };
            var m = MapMaterials.Standard(d, Tex("glow"), null);
            m.SetFloat("_DstBlend", (float)BlendMode.One);
            made.Add(m);
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Billboard;
            r.sharedMaterial = m;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            Motes = p;
            p.Play();
        }

        /// <summary>"Character": the model on the podium (position (0, PODIUM_TOP, 0), turned hero_yaw), set up with
        /// the profile's outfit and no weapon, then play_lobby(true).</summary>
        void BuildHero(string bundle)
        {
            var holder = new GameObject("Hero");
            holder.transform.SetParent(Root.transform, false);
            holder.transform.localPosition = new Vector3(0f, PODIUM_TOP, 0f);
            heroHolder = holder.transform;
            Hero = NewHero?.Invoke(holder.transform) ?? new CapsuleHero(holder.transform,
                Std("HeroStandIn", new Color(0.86f, 0.86f, 0.9f), 0.7f, 0f), Std("HeroVisor", new Color(0.1f, 0.1f, 0.12f), 0.4f, 0f));
            TurnHero(HeroYaw);
            Hero.Setup(bundle ?? "", false);
            if (Hero is CharacterModel man)
                man.PoseChoice = PoseIn(man.PoseChoice, man.Bundle);
            Hero.PlayLobby(true);
        }

        /// <summary>The hero's lights (_build_stage and face_light()): KeyLight, RimLight, RimLight2 (RIM2_COLOR: no aura
        /// here), FillLight, FaceLight. Godot's spot_angle is half of URP's cone; the key's shadow follows the graphics
        /// level (SetQuality). Their intensity is Godot's light_energy: the stage's shaders work out how each fades, its cone
        /// and its highlight as Godot does (WorldStage.hlsl, with StageLight's numbers).</summary>
        void BuildLights()
        {
            Lights = new[]
            {
                Spot("KeyLight", KEY_POS, KEY_AT, KEY_ENERGY, KEY_RANGE, KEY_ANGLE, KEY_COLOR),
                Spot("RimLight", RIM_POS, RIM_AT, RIM_ENERGY, RIM_RANGE, RIM_ANGLE, RIM_COLOR),
                Spot("RimLight2", RIM2_POS, RIM2_AT, RIM2_ENERGY, RIM2_RANGE, RIM2_ANGLE, RIM2_COLOR),
                Omni("FillLight", FILL_POS, FILL_ENERGY, FILL_RANGE, FILL_COLOR),
                Spot("FaceLight", FACE_LIGHT_POS, FACE_LIGHT_AT, FACE_LIGHT_ENERGY, FACE_LIGHT_RANGE, FACE_LIGHT_ANGLE,
                    FACE_LIGHT_COLOR),
            };
        }

        Light NewLight(string name, Vector3 godotPos, LightType type, Color color, float energy, float range)
        {
            var go = new GameObject(name);
            go.transform.SetParent(Root.transform, false);
            go.transform.localPosition = GodotVec.ToUnity(godotPos);
            var l = go.AddComponent<Light>();
            l.type = type;
            l.color = color;
            l.intensity = energy;
            l.range = range;
            l.shadows = LightShadows.None;
            return l;
        }

        /// <summary>A SpotLight3D at `godotPos` that look_at(`godotAt`): spot_angle `angle` (half the cone), spot_range
        /// `range`.</summary>
        Light Spot(string name, Vector3 godotPos, Vector3 godotAt, float energy, float range, float angle, Color color)
        {
            var l = NewLight(name, godotPos, LightType.Spot, color, energy, range);
            Vector3 from = GodotVec.ToUnity(godotPos), to = GodotVec.ToUnity(godotAt);
            l.transform.localRotation = Quaternion.LookRotation(to - from);
            l.spotAngle = angle * 2f;
            l.innerSpotAngle = 0f;
            return l;
        }

        /// <summary>An OmniLight3D at `godotPos` (omni_range `range`).</summary>
        Light Omni(string name, Vector3 godotPos, float energy, float range, Color color) =>
            NewLight(name, godotPos, LightType.Point, color, energy, range);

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
            camera.transform.position = GodotSpace.ToUnity(new GVec3(0f, CAM_Y, CAM_DIST));
            camera.transform.LookAt(GodotSpace.ToUnity(new GVec3(0f, CAM_LOOK_Y, 0f)));
        }

        /// <summary>The meshes and materials made here go (the scene's objects go with the scene), and the stage's look
        /// (LobbyLook) with them.</summary>
        public void Dispose()
        {
            foreach (var o in made)
                if (o != null)
                    UnityEngine.Object.Destroy(o);
            made.Clear();
            if (lookOn)
                LobbyLook.Clear();          // [sp-lineup]
            lookOn = false;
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
        public void PlaySwap(string modelName, float seconds) { }
        public void PlayHit() { }
        public void PlayThrow() { }
        public void PlayDeath() { }
        public void Revive() { }
        public void PlayVictory(string clip = "victory") { }
        public void PlayLobby(bool cheer = false) => LobbyPlays++;
        public Vector3 HeadUp() => Root.transform.position + Vector3.up * (HEIGHT + 0.1f);
        public void EmptyHands() { }
        public void EquipWeapon(string modelName) { }
        public Vector3 MuzzlePosition() => Root.transform.position + Vector3.up * 1.4f;
        public bool ArmsUp() => false;
        public void PlaceGun() { }
        public Vector3 BonePosition(string role) => Root.transform.position + Vector3.up * HEIGHT * 0.5f;
    }
}
