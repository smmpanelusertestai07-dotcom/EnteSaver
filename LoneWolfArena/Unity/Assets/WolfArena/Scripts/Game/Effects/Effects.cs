// World lane: scripts/effects.gd at the pin 19eeff1 (lanes/world.txt STEP 3), with its four fixes up to 524c5cd (16bbdca:
// sp-fixnow, Tools/ported_from/world.txt): the game's light-weight visual effects,
// "everything created on demand and freeing itself, but the bullet holes: one MultiMesh per scene holds them all (one
// draw call), the oldest overwritten, each cleared after HOLE_LIFE_S". Mirror names (effects.gd func x -> X); Godot's
// numbers stay in the code, in Godot space (right-handed, +Y up, -Z forward), converted where a Unity Transform or
// mesh is written (GodotSpace: (x, y, z) -> (x, y, -z)). The callers (the arena lane's fighter.gd, remote_fighter.gd,
// shield_wall.gd and grenade.gd ports) give Unity-space positions and directions.
// What effects.gd makes, and the Unity of it:
//   _scene(ctx)             the current scene: here the scene ctx is in; its EffectsRunner (made on first use, a root
//                           GameObject "Effects") parents every effect and runs the timers, tweens and particles
//   _free_after             EffectsRunner.FreeAfter (game time: it waits while the game is paused)
//   _mat(...)               Mat: one material per Godot key (the same key text), the WorldEffect shader
//   _box, _quad             Box, Quad: one Godot BoxMesh / QuadMesh per size
//   CPUParticles3D (_burst) EffectBurst: Godot's simulation on the CPU, one mesh per burst; AddBurst: the first update
//                           at once, from where the burst stands (Godot's: the header of make_fx_frames.gd)
//   the holes' MultiMesh    one mesh of MAX_HOLES quads (one draw call), its vertices rewritten when a hole comes or goes
//   _hole_material          the WorldMap shader (MapMaterials.Standard) with the texture drawn here, byte for byte
//   OmniLight3D             a URP point light with Godot's colour, energy (intensity) and range, no shadows. URP's
//                           falloff is not Godot's (Godot: (1 - (d / range)^4)^2 / d with omni_attenuation 1; URP's
//                           inverse square with its smooth window): over the flash's 4 m the two agree near 1 m and
//                           URP's is about half Godot's at 2 m and twice it at 0.5 m (open: the world shaders' light
//                           loop is URP's; a flash lasts 50 ms)
//   Sprite3D (hit_splash)   a 0.3 m quad (192 px x pixel_size 0.3 / 192) of the WorldEffect shader with the splash
//                           texture, billboard, no depth test, after the other transparent surfaces (render_priority 2)
// NOT HERE: eliminated()'s "ELIMINATED" Label3D (its white burst is drawn here): the feed and the card of who fell say it. warm_up()'s
// shield wall (ShieldWall.warm_up_node: shield_wall.gd, the arena lane's) is added by WarmUpExtra (SmalluiHooks: WarmUpWall).
// MADE BEFORE THE FIRST SHOT: a match's scene has the nodes of its effects ready (WarmUp: EffectsRunner.Keep, while the match
// loads) and shows the same ones again and again; from then on a shot makes no object, no mesh, no material and no string
// (one shotgun blast at a wall made 20 objects and 16 meshes). What shows, where, how long and how much of it at each
// graphics level is Godot's as before. Unity only (Tools/ported_from/gap_fight.txt).
// Goldens/World/fx_dump.json (make_fx_dump.gd: the game's own effects.gd run by Godot, and a frame of its renderer) holds
// what each function makes; Tests/Game/World/EffectsTests.cs checks this port against it.
// Goldens/World/fx_frames_60.json and fx_frames_30.json (make_fx_frames.gd) hold when each shows, frame by frame, made
// where the game makes it (in a physics step: FixedUpdate; or in a frame's process: Update):
// Tests/Game/World/EffectFramesTests.cs replays them.
// GODOT'S FIXES PORTED (effects.gd after the pin): a burst emits only once it stands at `pos` (5406d55: before it, every
// burst was drawn from the current scene's origin: AddBurst), a hit splash taken again from the pool drops its old
// tween (cba9c5a, 16bbdca: before it, the older tween's end hid the new splash: HitSplash), and the explosion's ball
// fades on the phones too (7305756: Explosion).
// Engine routines the port computes as Godot does: Color::to_html (core/math/color.cpp: ToHtml), Image::set_pixel's
// 8-bit conversion and the RGBA8 mipmaps of Image::generate_mipmaps (core/io/image.cpp: HoleTextureBytes), a
// CPUParticles3D's first update when it is added (scene/3d/cpu_particles_3d.cpp: AddBurst); the
// holes' Basis.looking_at is GodotXform.cs's (World.GodotBasis.LookingAt). Ported from the Godot Engine, MIT:
// Copyright (c) 2014-present Godot Engine contributors (see AUTHORS.md); Copyright (c) 2007-2014 Juan Linietsky, Ariel
// Manzur. The notice ships with the game (Assets/WolfArena/Licences.txt, "Godot Engine").
using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using WolfArena.Core;
using WolfArena.Game.World;

namespace WolfArena.Game
{
    public static partial class Effects
    {
        public const int MAX_HOLES = 40;
        public const double HOLE_LIFE_S = 12.0;
        /// HIDDEN_HOLE: an empty slot, no size, far below (Transform3D(ZERO, ZERO, ZERO, (0, -1000, 0))).
        public static readonly Vector3 HIDDEN_HOLE_ORIGIN = new Vector3(0f, -1000f, 0f);
        /// The player's hit splash (round 8): a few red splat sprites reused in turn, never made per hit.
        /// The player's own hit: a soft round glow where the bullet landed, for SPLASH_LIFE s, so wide at its first and its last (m: its
        /// picture is thin outside a third of that), whole for SPLASH_HOLD of the time; as many at once as a shotgun has pellets on
        /// somebody (OWN: the Godot game's is a small red blot, four at once, for 0.25 s).
        public const int SPLASH_POOL = 8;
        public const double SPLASH_LIFE = 0.16, SPLASH_HOLD = 0.35;
        public const float SPLASH_FROM = 0.5f, SPLASH_TO = 0.95f;
        const float SPLASH_QUAD = 0.3f;
        public const int IMPACT_GAP_MS = 70;

        /// What the shield wall's bags throw about, the game's own (Tools/ported_from/own_look.txt; the Godot game's wall threw
        /// frost): sand and torn jute, dust, and water off the wet floor. sRGB; drawn over what is behind them (mixed, not
        /// added: sand does not shine). Dust is thin (the last number, of the middle of a puff: Burst's puffs).
        public static readonly Color SAND = new Color(0.70f, 0.61f, 0.46f, 1f);
        public static readonly Color JUTE = new Color(0.56f, 0.48f, 0.36f, 1f);
        public static readonly Color DUST = new Color(0.69f, 0.63f, 0.52f, 0.55f);
        public static readonly Color WATER = new Color(0.70f, 0.77f, 0.74f, 0.72f);

        /// What a bullet throws up, by what it hit (ImpactKind), the game's own too (the Godot game: sparks and a grey haze off
        /// everything): chips and DUST off concrete, splinters and sawdust off wood, drawn over what is behind them; off steel
        /// sparks alone, which are light (SPARK: the Godot game's).
        public static readonly Color CHIP = new Color(0.74f, 0.71f, 0.64f, 1f);
        public static readonly Color SPLINTER = new Color(0.72f, 0.54f, 0.35f, 1f);
        public static readonly Color SAWDUST = new Color(0.76f, 0.64f, 0.48f, 0.55f);
        public static readonly Color SPARK = new Color(1.0f, 0.75f, 0.35f, 1f);

        public const double ELIMINATED_S = 1.6;

        /// Resources names: the muzzle and glow sprites (world: Art/Textures) and the splat (the hud lane's copy of
        /// assets/ui/icons/v_splat.png, which hud.gd draws too: Art/Hud). The shader of _mat's materials.
        public const string MuzzleTexture = "Art/Textures/muzzle_flash";
        public const string GlowTexture = "Art/Textures/glow";
        public const string EffectShader = "WorldEffect";

        public static Texture2D MuzzleTex, GlowTex;
        public static bool LightsEnabled = true;
        /// Share of each burst's particles that are made (they are CPU-simulated), see Configure().
        public static double ParticleShare = 1.0;

        /// randf() (Godot's global random numbers, [0, 1)); tests put their own.
        public static Func<float> Randf = DefaultRandf;
        /// Time.get_ticks_msec() (real time, not the game's: the holes' ages); tests put their own.
        public static Func<long> TicksMsec = DefaultTicks;
        /// warm_up()'s shield wall (ShieldWall.warm_up_node), set by the shield wall's port: a node to show once.
        public static Func<GameObject> WarmUpExtra;
        /// Whether the caller runs in a physics step (FixedUpdate: Godot's _physics_process) rather than in a frame's
        /// process (Update); tests put their own.
        public static Func<bool> InPhysics = () => Time.inFixedTimeStep;
        /// The delta the last runner's tick had (EffectsRunner.ProcessDelta before a new runner's first tick).
        public static double LastFrameDelta = 1.0 / 60.0;

        static readonly System.Random random = new System.Random();
        static float DefaultRandf() => (float)random.NextDouble();
        static long DefaultTicks() => (long)(Time.realtimeSinceStartupAsDouble * 1000.0);

        static readonly Dictionary<string, Material> mats = new Dictionary<string, Material>(StringComparer.Ordinal);
        // the same materials by what a call of Mat gives (its key text is new strings: made once a material, not at each spark)
        static readonly Dictionary<Look, Material> looks = new Dictionary<Look, Material>();
        static readonly Dictionary<Look, Material> puffLooks = new Dictionary<Look, Material>();
        static readonly Dictionary<Look, Material> streakLooks = new Dictionary<Look, Material>();
        static readonly Dictionary<Vector3, Mesh> boxes = new Dictionary<Vector3, Mesh>();
        static readonly Dictionary<Vector2, Mesh> quads = new Dictionary<Vector2, Mesh>();
        static readonly List<EffectsRunner> runners = new List<EffectsRunner>();
        static Shader shader;
        static Material holeMat, splashMat, flashMat, flashLate, trailMat, trailFoe;
        static readonly Mesh[] flashQuads = new Mesh[4];
        static Texture2D holeTex;
        static Mesh lightSpot, burnSpots, splashQuad, trailStrip;
        static long impactMs, splashMs;
        static MaterialPropertyBlock block;
        static readonly int ModulateId = UnityEngine.Shader.PropertyToID("_Modulate");

        /// The graphics level and the VISUAL EFFECTS setting (full): lights on muzzle flashes and explosions on EXTREME alone
        /// (Unity's own: Tools/ported_from/world.txt; Godot's from HIGH up) and only with the effects on; particle bursts at
        /// half on LOW and at half again with the effects off (a burst keeps 2 particles at least, so hits still spark). Every
        /// match calls it (ArenaSetup.Apply).
        public static void Configure(int level, bool full)
        {
            LightsEnabled = level >= 3 && full;
            ParticleShare = (level <= 0 ? 0.5 : 1.0) * (full ? 1.0 : 0.5);
        }

        // ------------------------------------------------------------------ materials and meshes

        // what a call of Mat gives
        readonly struct Look : IEquatable<Look>
        {
            readonly Color color;
            readonly bool additive, billboard;
            readonly Texture2D tex;
            readonly int over;

            public Look(Color color, bool additive, Texture2D tex, bool billboard, int over = 0)
            {
                this.over = over;
                this.color = color;
                this.additive = additive;
                this.tex = tex;
                this.billboard = billboard;
            }

            public bool Equals(Look o) => color.Equals(o.color) && additive == o.additive && billboard == o.billboard && over == o.over
                && ReferenceEquals(tex, o.tex);

            public override bool Equals(object o) => o is Look look && Equals(look);

            public override int GetHashCode() => color.GetHashCode() * 4 + (additive ? 2 : 0) + (billboard ? 1 : 0);
        }

        /// _mat(): an unshaded, transparent, two-sided material, added or mixed, with a texture and a billboard;
        /// one per key (Godot's key text: "<colour.to_html()>|<additive>|<texture's res:// path>|<billboard>").
        public static Material Mat(Color color, bool additive = true, Texture2D tex = null, bool billboard = false)
        {
            var look = new Look(color, additive, tex, billboard);
            if (looks.TryGetValue(look, out Material m) && m != null)
                return m;
            looks[look] = m = KeyMaterial(color, additive, tex, billboard);
            return m;
        }

        static Material KeyMaterial(Color color, bool additive, Texture2D tex, bool billboard)
        {
            string key = MatKey(color, additive, tex, billboard);
            if (mats.TryGetValue(key, out Material m) && m != null)
                return m;
            mats[key] = m = NewMaterial(key, color, additive, tex, billboard ? 1f : 0f);
            return m;
        }

        static Material NewMaterial(string name, Color color, bool additive, Texture2D tex, float billboard)
        {
            var m = new Material(Shader()) { name = name };
            m.SetVector("_BaseColor", new Vector4(color.r, color.g, color.b, color.a));    // sRGB, as written
            m.SetTexture("_BaseMap", tex != null ? tex : Texture2D.whiteTexture);
            m.SetFloat("_Billboard", billboard);
            SetBlend(m, additive);
            m.SetFloat("_ZTest", (float)CompareFunction.LessEqual);
            m.renderQueue = (int)RenderQueue.Transparent;
            return m;
        }

        /// Mat's material for a burst of soft puffs (EffectBurst.Puffs), one a colour: its name ends with PUFFS. over: so many places
        /// behind the other see-through things in the order they are drawn in, so it lies over them.
        public static Material PuffMat(Color color, bool additive, int over = 0)
        {
            var look = new Look(color, additive, null, false, over);
            if (!puffLooks.TryGetValue(look, out Material m) || m == null)
            {
                puffLooks[look] = m = NewMaterial(MatKey(color, additive, null, false) + PUFFS, color, additive, null, 2f);
                m.renderQueue += over;
            }
            return m;
        }

        public const string PUFFS = "|puffs";

        /// The material of a burst of streaks (EffectBurst.Streaks), one for each colour of their edge: drawn over the picture, as a trail,
        /// and after a hit's glow and a blast's ball.
        public static Material StreakMat(Color edge)
        {
            var look = new Look(edge, false, null, false);
            if (!streakLooks.TryGetValue(look, out Material m) || m == null)
            {
                streakLooks[look] = m = NewMaterial(MatKey(edge, false, null, false) + STREAKS, STREAK_CORE, false, null, 5f);
                m.SetVector(ModulateId, new Vector4(edge.r, edge.g, edge.b, 1f));
                m.renderQueue += STREAKS_OVER;
            }
            return m;
        }

        public const string STREAKS = "|streaks";
        const int STREAKS_OVER = 5;

        /// The one material of the dark places under everybody's feet (FighterFootShade): black, drawn before all else one sees through.
        public static Material ShadeMat()
        {
            Material m = NewMaterial("shade", Color.black, false, null, 6f);
            m.renderQueue = (int)RenderQueue.Transparent - 10;
            return m;
        }

        /// Metres before the camera: a puff nearer than the first is not drawn, one farther than the second is whole
        /// (WorldEffect.shader): dust that flies past the camera never covers the picture.
        public const float PUFF_NEAR_NONE = 0.6f, PUFF_NEAR_ALL = 1.5f;

        /// How much of a puff `ahead` metres before the camera shows, WorldEffect.shader's C# twin.
        public static float PuffNear(float ahead) => Mathf.Clamp01((ahead - PUFF_NEAR_NONE) / (PUFF_NEAR_ALL - PUFF_NEAR_NONE));

        /// How much of a puff's colour shows at a place of it (uv: 0 .. 1 is its width), WorldEffect.shader's C# twin: all in the
        /// middle, nothing from its edge on.
        public static float PuffAlpha(Vector2 uv)
        {
            float soft = Mathf.Clamp01(1f - (uv * 2f - Vector2.one).sqrMagnitude);
            return soft * soft;
        }

        /// The key _mat() files a material under.
        public static string MatKey(Color color, bool additive, Texture2D tex, bool billboard) =>
            ToHtml(color) + "|" + (additive ? "true" : "false") + "|" + (tex != null ? ResPath(tex) : "") + "|"
            + (billboard ? "true" : "false");

        /// Godot's Color.to_html() (with alpha): each channel round(c * 255) clamped, two lower-case hex digits.
        public static string ToHtml(Color c) => Hex2(c.r) + Hex2(c.g) + Hex2(c.b) + Hex2(c.a);

        static string Hex2(float v)
        {
            // _to_hex multiplies in float: 0.9 * 255 is 229.5 there (round: 230, "e6") but 229.49999 in double
            float p = (float)(v * 255f);
            int i = (int)Math.Round(p, MidpointRounding.AwayFromZero);
            i = Math.Max(0, Math.Min(255, i));
            return i.ToString("x2", CultureInfo.InvariantCulture);
        }

        /// The Godot path of a texture Effects loads (the material key names it).
        public static string ResPath(Texture2D tex)
        {
            if (tex == null)
                return "";
            if (tex == MuzzleTex)
                return "res://assets/textures/muzzle_flash.png";
            if (tex == GlowTex)
                return "res://assets/textures/glow.png";
            return tex.name;
        }

        static void SetBlend(Material m, bool additive)
        {
            // BLEND_MODE_ADD: (src alpha, one) and for the alpha (src alpha, one); MIX: (src alpha, one minus src alpha)
            // and for the alpha (one, one minus src alpha): the Compatibility renderer's glBlendFuncSeparate
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)(additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
            m.SetFloat("_SrcBlendA", (float)(additive ? BlendMode.SrcAlpha : BlendMode.One));
            m.SetFloat("_DstBlendA", (float)(additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
        }

        static Shader Shader()
        {
            if (shader == null)
                shader = MapMaterials.LoadShader(EffectShader);
            return shader;
        }

        /// _box(size): Godot's BoxMesh of that size, centred (one per size). The effects' materials draw both faces and
        /// no texture, so its eight corners make the same picture as Godot's 24 vertices.
        public static Mesh Box(Vector3 size)
        {
            if (boxes.TryGetValue(size, out Mesh m) && m != null)
                return m;
            m = new Mesh { name = "box" };
            var v = new Vector3[8];
            for (int c = 0; c < 8; c++)
                v[c] = new Vector3(((c & 1) != 0 ? 0.5f : -0.5f) * size.x, ((c & 2) != 0 ? 0.5f : -0.5f) * size.y,
                    ((c & 4) != 0 ? 0.5f : -0.5f) * size.z);
            m.vertices = v;
            m.triangles = new[]
            {
                0, 2, 3, 0, 3, 1, 4, 5, 7, 4, 7, 6, 0, 1, 5, 0, 5, 4, 2, 6, 7, 2, 7, 3, 0, 4, 6, 0, 6, 2, 1, 3, 7, 1, 7, 5,
            };
            m.RecalculateBounds();
            boxes[size] = m;
            return m;
        }

        /// _quad(size): Godot's QuadMesh (FACE_Z: facing Godot's +Z, which is Unity's -Z; Godot's UV (0, 0) at its top
        /// left, held as Unity's (0, 1)), one per size.
        public static Mesh Quad(Vector2 size)
        {
            if (quads.TryGetValue(size, out Mesh m) && m != null)
                return m;
            m = QuadMesh(size);
            quads[size] = m;
            return m;
        }

        static Mesh QuadMesh(Vector2 size)
        {
            float x = size.x * 0.5f, y = size.y * 0.5f;
            var m = new Mesh { name = "quad" };
            m.vertices = new[] { new Vector3(-x, y, 0f), new Vector3(x, y, 0f), new Vector3(x, -y, 0f), new Vector3(-x, -y, 0f) };
            m.normals = new[] { Vector3.back, Vector3.back, Vector3.back, Vector3.back };
            m.uv = new[] { new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(1f, 0f), new Vector2(0f, 0f) };
            m.triangles = new[] { 0, 1, 2, 0, 2, 3 };   // front face toward Unity -Z (Godot's +Z)
            m.RecalculateBounds();
            return m;
        }

        /// The mesh and material caches (tests: what _mats and _meshes hold).
        public static IReadOnlyDictionary<string, Material> Materials => mats;
        public static IReadOnlyDictionary<Vector3, Mesh> Boxes => boxes;
        public static IReadOnlyDictionary<Vector2, Mesh> Quads => quads;

        // ------------------------------------------------------------------ the scene and its clock

        /// _scene(ctx): the runner of the scene ctx is in (made on first use), null when ctx is not in a loaded scene.
        public static EffectsRunner Scene(Component ctx)
        {
            if (ctx == null)
                return null;
            UnityEngine.SceneManagement.Scene scene = ctx.gameObject.scene;
            if (!scene.IsValid() || !scene.isLoaded)
                return null;
            for (int i = runners.Count - 1; i >= 0; i--)
            {
                EffectsRunner r = runners[i];
                if (r == null)
                {
                    runners.RemoveAt(i);
                    continue;
                }
                if (r.gameObject.scene == scene)
                    return r;
            }
            var go = new GameObject("Effects") { layer = Layers.World };
            SceneManager.MoveGameObjectToScene(go, scene);
            EffectsRunner made = go.AddComponent<EffectsRunner>();
            runners.Add(made);
            return made;
        }

        internal static void Forget(EffectsRunner r) => runners.Remove(r);

        /// Destroys an object made here (in the Editor's edit mode at once: tests).
        public static void Free(UnityEngine.Object o)
        {
            if (o == null)
                return;
            if (Application.isPlaying)
                UnityEngine.Object.Destroy(o);
            else
                UnityEngine.Object.DestroyImmediate(o);
        }

        /// load_textures().
        public static void LoadTextures()
        {
            if (MuzzleTex == null)
                MuzzleTex = Resources.Load<Texture2D>(MuzzleTexture);
            if (GlowTex == null)
                GlowTex = Resources.Load<Texture2D>(GlowTexture);
        }

        /// A child of the runner with a mesh and a material (a MeshInstance3D: Godot's default visual layer 1, no shadow).
        static GameObject MeshNode(EffectsRunner parent, string name, Mesh mesh, Material mat, out MeshRenderer mr)
        {
            var go = new GameObject(name) { layer = Layers.World };
            go.transform.SetParent(parent.transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            mr.lightProbeUsage = LightProbeUsage.Off;
            mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
            return go;
        }

        /// A node of an effect that shows for a moment (EffectsRunner.Take: made, or one that waited), with all of it that is
        /// the same every time; the effect itself puts it in its place.
        internal static EffectsRunner.Piece NewPiece(EffectsRunner parent, EffectsRunner.Kind kind)
        {
            var p = new EffectsRunner.Piece();
            switch (kind)
            {
                case EffectsRunner.Kind.Tracer:
                    p.Node = MeshNode(parent, "Tracer", TrailStrip(), TrailMat(false), out p.Renderer);
                    break;
                case EffectsRunner.Kind.Flash:
                    p.Node = MeshNode(parent, "MuzzleFlash", FlashQuad(0), FlashMat(false), out p.Renderer);
                    p.Filter = p.Node.GetComponent<MeshFilter>();
                    break;
                case EffectsRunner.Kind.MuzzleLight:
                    p.Node = PointLight(parent, "MuzzleLight", new Color(1.0f, 0.75f, 0.4f), 4.0f, out p.Light);
                    break;
                case EffectsRunner.Kind.BlastLight:
                    GameObject lit = p.Node = MeshNode(parent, "BlastLight", LightSpot(), FlatMat(ref blastLight, "blast light", BLAST_LIGHT, true), out _);
                    p.Tween = new EffectsRunner.Tween
                    {
                        Node = lit, Length = BLAST_LIGHT_S,
                        Apply = t => SetModulate(lit, new Color(1f, 1f, 1f, 1f - 0.7f * t)),
                    };
                    break;
                case EffectsRunner.Kind.Burn:
                    GameObject burn = p.Node = MeshNode(parent, "Burn", BurnSpots(), FlatMat(ref burnMat, "burn", BURN, false), out _);
                    p.Tween = new EffectsRunner.Tween
                    {
                        Node = burn, Length = BURN_S,
                        Apply = t => SetModulate(burn, new Color(1f, 1f, 1f, Mathf.Clamp01((1f - t) * BURN_GOES))),
                    };
                    break;
                case EffectsRunner.Kind.ExplosionLight:
                    p.Node = PointLight(parent, "ExplosionLight", new Color(1.0f, 0.65f, 0.3f), 12.0f, out Light light);
                    p.Light = light;
                    p.Tween = new EffectsRunner.Tween
                    {
                        Node = p.Node, Length = 0.4,
                        Apply = t => light.intensity = 6.0f * (1f - t),
                    };
                    break;
            }
            p.At = p.Node.transform;
            p.Rest = () => parent.PutBy(kind, p);
            if (p.Tween != null)
                p.Tween.Done = p.Rest;
            return p;
        }

        // ------------------------------------------------------------------ the effects

        /// A bullet's trail is seen for this long and in so many pictures: 6 of them at 60 a second, 3 at 30 and below.
        public const double TRAIL_S = 0.09;
        public const int TRAIL_PICTURES = 3;
        /// Its end stays near the hit, its beginning runs after the bullet: where it begins in its first picture and in each later
        /// thirtieth of a second (shares of the way), and how much of it shows.
        public const float TRAIL_TO = 0.97f, TRAIL_FROM = 0.08f;
        static readonly float[] TrailFrom = { TRAIL_FROM, 0.45f, 0.72f, 0.9f }, TrailShows = { 1f, 0.8f, 0.5f, 0.2f };
        /// How wide it is (m), and never less nor more than so many lines of a picture 960 lines high (TrailDrawn).
        public const float TRAIL_WIDE = 0.022f, TRAIL_LEAST_PX = 3f, TRAIL_MOST_PX = 7f;
        /// Its bright middle, its edge, and the edge of a foe's.
        public static readonly Color TRAIL_CORE = new Color(1f, 241f / 255f, 200f / 255f), TRAIL_EDGE = new Color(240f / 255f, 162f / 255f, 28f / 255f),
            TRAIL_FOE = new Color(232f / 255f, 69f / 255f, 44f / 255f);

        /// tracer(): the trail of a bullet from the muzzle toward the hit, a strip of light one sees go: in its first picture nearly
        /// the whole way, then its beginning runs after the bullet. Drawn over the picture, not added to it: it shows on a pale
        /// floor as on a dark container. `foe`: a bullet of the other side's, its edge vermilion. (The Godot game: a thin yellow
        /// box, added, for 45 ms: one picture on a phone that shows 30 a second; Tools/ported_from/own_look.txt.)
        public static void Tracer(Component ctx, Vector3 from, Vector3 to, bool foe = false)
        {
            EffectsRunner parent = Scene(ctx);
            if (parent == null)
                return;
            float dist = Vector3.Distance(from, to);
            if (dist < 0.6f)
                return;
            EffectsRunner.Piece t = parent.TakeTrail();
            t.Place = from;
            t.Dir = to - from;
            t.Size = dist;
            t.At.localRotation = Quaternion.LookRotation(t.Dir, Mathf.Abs(t.Dir.y) < 0.98f * dist ? Vector3.up : Vector3.right);
            Material mat = TrailMat(foe);
            if (!ReferenceEquals(t.Renderer.sharedMaterial, mat))
                t.Renderer.sharedMaterial = mat;
            DrawTrail(t);
        }

        /// Where a trail begins (a share of its way) and how much of it shows, `age` s after its first picture, in its `picture`th.
        public static void TrailAt(double age, int picture, out float from, out float shows)
        {
            float k = Mathf.Clamp(Mathf.Min((float)age * 30f, picture - 1), 0f, 3f);
            int i = Mathf.Min((int)k, 2);
            from = Mathf.Lerp(TrailFrom[i], TrailFrom[i + 1], k - i);
            shows = Mathf.Lerp(TrailShows[i], TrailShows[i + 1], k - i);
        }

        /// How wide a trail is drawn `ahead` metres before a camera (FlashDrawn's halfHeight), WorldEffect.shader's C# twin.
        public static float TrailDrawn(float ahead, float halfHeight)
        {
            float line = 2f * halfHeight * Mathf.Max(ahead, 0f) / 960f;
            return Mathf.Clamp(TRAIL_WIDE, TRAIL_LEAST_PX * line, TRAIL_MOST_PX * line);
        }

        // (the strip lies along its own Z; how wide it is drawn is the shader's: its X says how much of it shows)
        internal static void DrawTrail(EffectsRunner.Piece t)
        {
            TrailAt(t.Age, t.Pictures, out float from, out float shows);
            t.At.localPosition = t.Place + t.Dir * ((from + TRAIL_TO) * 0.5f);
            t.At.localScale = new Vector3(shows, 1f, t.Size * (TRAIL_TO - from));
        }

        static Material TrailMat(bool foe)
        {
            Material m = foe ? trailFoe : trailMat;
            if (m != null)
                return m;
            m = NewMaterial(foe ? "trail|foe" : "trail", TRAIL_CORE, false, null, 4f);
            Color edge = foe ? TRAIL_FOE : TRAIL_EDGE;
            m.SetVector(ModulateId, new Vector4(edge.r, edge.g, edge.b, 1f));
            if (foe)
                trailFoe = m;
            else
                trailMat = m;
            return m;
        }

        static Mesh TrailStrip()
        {
            if (trailStrip != null)
                return trailStrip;
            var m = new Mesh { name = "trail" };
            m.vertices = new[] { new Vector3(-1f, 0f, -0.5f), new Vector3(1f, 0f, -0.5f), new Vector3(1f, 0f, 0.5f), new Vector3(-1f, 0f, 0.5f) };
            m.uv = new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0f, 1f) };
            m.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            m.bounds = new Bounds(Vector3.zero, new Vector3(2f, 2f, 1f));     // (the shader turns it about its Z)
            return trailStrip = m;
        }

        /// How big a gun's flash is.
        public enum Flash { Small, Middle, Big }

        /// A flash's width in metres: a pistol's and an SMG's, a rifle's, a shotgun's and a sniper's rifle's.
        public const float FLASH_SMALL = 0.46f, FLASH_MIDDLE = 0.60f, FLASH_BIG = 0.80f;
        /// Never more of the picture's height than this, however near the camera is to the gun (WorldEffect.shader).
        public const float FLASH_MOST = 0.2f;
        /// It goes when it has been seen for this long and in so many pictures: 4 of them at 60 a second, 2 at 30 (some 67 ms at any
        /// rate); its second half is smaller and thinner. The next shot of the same gun takes its place.
        public const double FLASH_S = 0.06;
        public const int FLASH_PICTURES = 2;
        public const float FLASH_LATE_SIZE = 0.85f, FLASH_LATE_ALPHA = 0.85f;
        /// Its long tongue is up to so much off the barrel, by chance; a barrel that is less than this off the line one sees it along
        /// has no way of its own in the picture (degrees).
        public const float FLASH_LOOSE = 15f, FLASH_END_ON = 20f;
        /// How far before the muzzle its middle is.
        const float FLASH_AHEAD = 0.08f;

        /// The flash of a gun by its class (Weapons' and OnlineGuns').
        public static Flash FlashOf(string gunClass)
        {
            switch (gunClass)
            {
                case "PISTOL": case "SMG": return Flash.Small;
                case "SG": case "SNIPER": return Flash.Big;
                default: return Flash.Middle;
            }
        }

        public static float FlashSize(Flash kind) => kind == Flash.Small ? FLASH_SMALL : kind == Flash.Big ? FLASH_BIG : FLASH_MIDDLE;

        /// How wide a flash of `size` metres is drawn `ahead` metres before a camera whose picture is this high there (its half
        /// height at 1 m: the tangent of half its field of view), WorldEffect.shader's C# twin.
        public static float FlashDrawn(float size, float ahead, float halfHeight) => Mathf.Min(size, FLASH_MOST * 2f * halfHeight * Mathf.Max(ahead, 0f));

        /// How the flash of a muzzle at `at` is turned in the picture (degrees from the right, against the clock): its long tongue
        /// lies along the barrel `dir` as `eye` sees it there, a little off it by its luck (0 to 1); any way round where the barrel
        /// points toward the eye or away from it, as one's own does, and without an eye.
        public static float FlashTurn(Vector3 dir, Vector3 at, Transform eye, float luck)
        {
            if (eye != null)
            {
                Vector3 d = eye.InverseTransformDirection(dir), p = eye.InverseTransformPoint(at);
                float off = Vector3.Angle(d, p);
                if (p.z > 0f && off > FLASH_END_ON && off < 180f - FLASH_END_ON)
                    return Mathf.Atan2(d.y * p.z - p.y * d.z, d.x * p.z - p.x * d.z) * Mathf.Rad2Deg + (luck * 2f - 1f) * FLASH_LOOSE;
            }
            return luck * 360f;
        }

        /// muzzle_flash(): one of the four single flashes of the picture, chosen by chance and turned (FlashTurn), 8 cm before the muzzle; it
        /// stays at the muzzle of `gun` (whoever holds it; none: where it was made) while it is seen (EffectsRunner.StepFlashes): another's
        /// where his gun is drawn (`seen`), one's own where the shots leave from, for his back hides a gun that still comes up; on EXTREME
        /// a short orange light with it. The Godot game drew all four of its picture at once, small, for 50 ms (one picture on a
        /// phone that shows 30 a second), and its billboard took the turn back (Tools/ported_from/own_look.txt).
        public static void MuzzleFlash(Component ctx, Vector3 pos, Vector3 dir, Flash kind = Flash.Middle, ICharacterModel gun = null, bool seen = false)
        {
            EffectsRunner parent = Scene(ctx);
            if (parent == null)
                return;
            EffectsRunner.Piece f = parent.TakeFlash(gun);
            f.Dir = dir;
            f.Seen = seen;
            f.Size = FlashSize(kind);
            f.Filter.sharedMesh = FlashQuad(Mathf.Min((int)(Randf() * 4f), 3));
            f.Luck = Randf();
            DrawFlash(f, f.Place = pos);
            if (LightsEnabled)
            {
                EffectsRunner.Piece l = parent.Take(EffectsRunner.Kind.MuzzleLight);
                l.Light.intensity = kind == Flash.Big ? 2.2f : 1.4f;
                l.At.localPosition = pos;
                parent.After(0.05, l.Rest);
            }
        }

        /// A flash as its age has it, its gun's muzzle at `muzzle`.
        internal static void DrawFlash(EffectsRunner.Piece f, Vector3 muzzle)
        {
            bool late = f.Age >= FLASH_S * 0.5;
            f.At.localPosition = muzzle + f.Dir * FLASH_AHEAD;
            if (f.Pictures < 2)                 // (as it is seen first: it keeps that turn)
            {
                Camera camera = CharacterModel.DetailCamera != null ? CharacterModel.DetailCamera : Camera.main;
                f.At.localRotation = Quaternion.AngleAxis(FlashTurn(f.Dir, muzzle, camera != null ? camera.transform : null, f.Luck), Vector3.forward);
            }
            f.At.localScale = Vector3.one * (late ? f.Size * FLASH_LATE_SIZE : f.Size);
            Material mat = FlashMat(late);
            if (!ReferenceEquals(f.Renderer.sharedMaterial, mat))
                f.Renderer.sharedMaterial = mat;
        }

        /// The flashes' two materials, whole and late: the picture as it is, drawn over what is behind it (its colours stay what they
        /// are before a bright wall; Godot's was light added to it).
        public static Material FlashMat(bool late)
        {
            Material m = late ? flashLate : flashMat;
            if (m != null)
                return m;
            LoadTextures();
            m = NewMaterial(late ? "flash|late" : "flash", new Color(1f, 1f, 1f, late ? FLASH_LATE_ALPHA : 1f), false, MuzzleTex, 3f);
            if (late)
                flashLate = m;
            else
                flashMat = m;
            return m;
        }

        /// A quad 1 m wide with one of the picture's four flashes (2 x 2: 0 and 1 in its upper row).
        public static Mesh FlashQuad(int which)
        {
            Mesh m = flashQuads[which];
            if (m != null)
                return m;
            flashQuads[which] = m = QuadMesh(Vector2.one);
            m.name = "flash";
            float u = (which & 1) * 0.5f, v = (which & 2) != 0 ? 0f : 0.5f;
            m.uv = new[] { new Vector2(u, v + 0.5f), new Vector2(u + 0.5f, v + 0.5f), new Vector2(u + 0.5f, v), new Vector2(u, v) };
            return m;
        }

        /// An OmniLight3D: no shadows (shadow_enabled false), Godot's colour and range (its energy: the effect's, each time).
        static GameObject PointLight(EffectsRunner parent, string name, Color color, float range, out Light l)
        {
            var go = new GameObject(name) { layer = Layers.World };
            go.transform.SetParent(parent.transform, false);
            l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = color;
            l.range = range;
            l.shadows = LightShadows.None;
            l.renderMode = LightRenderMode.ForcePixel;
            return go;
        }

        /// _burst(): amount particles (at least 2 after ParticleShare), speed between half and all of speed, boxes of
        /// size x size x 3 size, life seconds (a double, as GDScript's float: the burst's end compares its age with
        /// it), freed 0.2 s after. pos and normal in Unity space. adds: the colour is light added to the picture, as all of
        /// Godot's; else it is drawn over it. puffs: soft round puffs as big as the boxes are long (dust, smoke, fire). wide:
        /// they start all over an upright plane of this half size and not at pos (EffectBurst.GodotWide, in Unity space). length: streaks
        /// so long along their way and size thick, bright in their middle and of this colour at their edge (EffectBurst.Streaks). least:
        /// so many of them on LOW too. after: so many seconds from now. fan: EffectBurst.Fan. over: PuffMat's. thins: puffs that soon
        /// let one see through (EffectBurst.Thins).
        public static EffectBurst Burst(EffectsRunner parent, Vector3 pos, Vector3 normal, Color color, int amount,
            float speed, float size, double life, float gravity = -9.0f, bool adds = true, bool puffs = false, Vector3 wide = default,
            float length = 0f, int least = 2, double after = 0.0, float fan = 0f, int over = 0, bool thins = false)
        {
            int n = Math.Max((int)Math.Round(amount * ParticleShare, MidpointRounding.AwayFromZero), least);
            bool streaks = length > 0f;
            Vector3 at = GodotVec.ToGodot(pos), dir = GodotVec.ToGodot(normal), box = streaks ? new Vector3(size, length, size) : new Vector3(size, size, size * 3.0f);
            Material mat = streaks ? StreakMat(color) : puffs ? PuffMat(color, adds, over) : Mat(color, adds);
            Vector3 from = GodotVec.ToGodot(wide);
            EffectBurst b = parent.TakeBurst(n);
            if (b != null)
                b.Again(at, dir, mat, n, speed * 0.5f, speed, box, life, gravity, at, puffs, from, streaks);
            else
                b = new EffectBurst(parent.transform, at, dir, mat, n, speed * 0.5f, speed, box, life, gravity, at, puffs, from, streaks);
            b.Wait = after;
            b.Fan = fan;
            b.Thins = thins;
            AddBurst(parent, b);
            return b;
        }

        /// _burst()'s emitting = false, parent.add_child(p), global_position, emitting = true and _free_after(p, life +
        /// 0.2) (effects.gd _burst, 5406d55: "Not emitting until it stands at pos"). Once placed, emitting = true gives
        /// the burst its first update at once (CPUParticles3D::set_emitting at time 0: CPUParticles3D::_update_internal
        /// with get_process_delta_time(): during a physics step the last frame's delta, ProcessDelta; during the process
        /// the frame's own), and that first update emits the particles where the node stands: at `pos`
        /// (b.GodotEmittedAt). The frame's process steps a burst made in a physics step once more (it is drawn 2 steps
        /// old, as Godot's) and passes one made in it by (1 step old): SkipTick. Godot: Goldens/World/fx_frames_*.json
        /// "probes" and "place".
        public static void AddBurst(EffectsRunner parent, EffectBurst b)
        {
            parent.Add(b);
            double over = b.Wait + b.Lifetime + 0.2;
            bool physics = InPhysics();
            b.Step(physics || !Application.isPlaying ? parent.ProcessDelta : Time.deltaTime, Randf);
            b.SkipTick = !physics;
            if (b.Rest != null)
                parent.After(over, b.Rest);
            else
                parent.FreeAfter(b.Node, over);
        }

        /// impact(): what the bullet throws up off the surface (ImpactDust) and its hole (ImpactHole). pellet: one of a blast's many.
        public static void Impact(Component ctx, Vector3 pos, Vector3 normal, Vector3 from = default, bool pellet = false)
        {
            ImpactDust(ctx, pos, normal, from, pellet);
            ImpactHole(ctx, pos, normal);
        }

        /// What a bullet throws up off a surface, by what it hit (the numbers, speeds and times are the Godot game's; steel gives no
        /// dust; earth gives clods and a low cloud: Effects.Ground.cs); a blast's pellet a few chips alone, its dust is the blast's one
        /// cloud (BlastCloud). Under water it is the water that is hit, where the shot from `from` goes into it.
        public static void ImpactDust(Component ctx, Vector3 pos, Vector3 normal, Vector3 from = default, bool pellet = false)
        {
            EffectsRunner parent = Scene(ctx);
            if (parent == null)
                return;
            float level = WaterAt(pos);
            if (pos.y < level)                             // (never where there is none: NaN)
            {
                IntoTheWater(parent, level, pos, from);
                return;
            }
            Ground on = Met(parent, pos, normal, true);
            if (on == Ground.Earth)
            {
                Burst(parent, pos + normal * 0.02f, normal, CLOD, pellet ? PELLET_CHIPS : 5, 3.5f, 0.03f, 0.3, adds: false);
                if (!pellet)
                    Burst(parent, pos + normal * 0.06f, normal, EARTH_DUST, 4, 1.0f, 0.12f, 0.5, 0.5f, adds: false, puffs: true);
                return;
            }
            bool steel = on == Ground.Metal, wood = on == Ground.Wood;
            Burst(parent, pos + normal * 0.02f, normal, steel ? SPARK : wood ? SPLINTER : CHIP, pellet ? PELLET_CHIPS : 7, 5.0f, 0.025f, 0.22, adds: steel);
            if (!steel && !pellet)
                Burst(parent, pos + normal * 0.05f, normal, wood ? SAWDUST : DUST, 4, 1.2f, 0.09f, 0.45, 0.5f, adds: false, puffs: true);
        }

        /// A bullet's hole in the scene's ring of MAX_HOLES; none under water, and earth keeps none.
        public static void ImpactHole(Component ctx, Vector3 pos, Vector3 normal)
        {
            EffectsRunner parent = Scene(ctx);
            if (parent == null || pos.y < WaterAt(pos) || GroundOf != null && Met(parent, pos, normal) == Ground.Earth)
                return;
            Vector3 gn = GodotVec.ToGodot(normal), gp = GodotVec.ToGodot(pos);
            Vector3 up = Mathf.Abs(gn.y) < 0.95f ? Vector3.up : Vector3.right;
            HoleLayer(parent);
            SetHole(parent, parent.HoleNext, GodotBasis.LookingAt(-gn, up), gp + gn * 0.012f);
            parent.HoleBorn[parent.HoleNext] = TicksMsec();
            parent.HoleNext = (parent.HoleNext + 1) % MAX_HOLES;
        }

        /// The cloud of a blast (the game's own: Tools/ported_from/own_look.txt; the Godot game gave each pellet a bullet's puffs): so many
        /// puffs, so fast (m/s), seen so long (s), each as large as a man's head at first and twice that at last; at most so many clouds at
        /// once in a scene. It is thick for a moment and thins out at once: nobody behind it is hidden for a third of a second
        /// (EffectsTests). Off steel a few grey puffs. A pellet of a blast throws so many chips.
        public const int CLOUD_PUFFS = 10, CLOUD_STEEL = 4, CLOUDS = 2, PELLET_CHIPS = 3;
        public const float CLOUD_SIZE = 0.22f, CLOUD_SPEED = 0.9f;
        public const double CLOUD_S = 0.8;
        public static readonly Color CLOUD_STONE = new Color(0.812f, 0.769f, 0.671f, 0.45f), CLOUD_WOOD = new Color(0.561f, 0.502f, 0.412f, 0.45f),
            CLOUD_GREY = new Color(0.62f, 0.64f, 0.64f, 0.4f), CLOUD_EARTH = new Color(EARTH_DUST.r, EARTH_DUST.g, EARTH_DUST.b, 0.45f);

        /// The pellets of one blast that met the map, for its cloud: the first of them and those that met the same side near it (the rest
        /// went past its edge and met something behind).
        public struct Blast
        {
            const float NEAR = 1.5f, SAME_SIDE = 0.7f;
            Vector3 first, side, all;
            int n;

            public void Add(Vector3 pos, Vector3 normal)
            {
                if (n == 0)
                    (first, side) = (pos, normal);
                else if ((pos - first).sqrMagnitude > NEAR * NEAR || Vector3.Dot(normal, side) < SAME_SIDE)
                    return;
                all += pos;
                n++;
            }

            /// Its cloud, in their middle; none when no pellet met the map.
            public void Cloud(Component ctx)
            {
                if (n > 0)
                    BlastCloud(ctx, all / n, side, first);
            }
        }

        /// A blast's one cloud of dust at `middle` off a side of `normal`, by what stands at `on`, a place of that side.
        public static void BlastCloud(Component ctx, Vector3 middle, Vector3 normal, Vector3 on)
        {
            EffectsRunner parent = Scene(ctx);
            if (parent == null || on.y < WaterAt(on))
                return;
            int free = -1;
            for (int i = 0; i < CLOUDS && free < 0; i++)
                if (parent.Clouds[i] == null || !parent.Clouds[i].Showing || !parent.Clouds[i].Thins)
                    free = i;
            if (free < 0)
                return;
            Ground of = Met(parent, on, normal);
            bool steel = of == Ground.Metal;
            parent.Clouds[free] = Burst(parent, middle + normal * 0.08f, normal,
                steel ? CLOUD_GREY : of == Ground.Wood ? CLOUD_WOOD : of == Ground.Earth ? CLOUD_EARTH : CLOUD_STONE, steel ? CLOUD_STEEL : CLOUD_PUFFS, CLOUD_SPEED, CLOUD_SIZE, CLOUD_S, 0.3f, adds: false, puffs: true, thins: true);
        }

        /// A bullet into the flood (the game's own: Tools/ported_from/own_look.txt): a few drops, and at most every so many ms a splash of
        /// this size (a step's is 1), so that the shots of a fast gun do not take the splashes of those who walk in it.
        public const int SPLASH_GAP_MS = 70;
        public const float SHOT_SPLASH = 0.7f;

        static void IntoTheWater(EffectsRunner parent, float level, Vector3 pos, Vector3 from)
        {
            // (back along the shot to the surface; straight up when nobody knows where it came from, or it came in over dry ground)
            Vector3 way = from - pos, at = new Vector3(pos.x, level, pos.z);
            if (from != default && way.y > 0.01f)
            {
                Vector3 into = pos + way * Mathf.Clamp01((level - pos.y) / way.y);
                if (WaterAt(into) > level - 0.01f)
                    at = new Vector3(into.x, level, into.z);
            }
            Burst(parent, at, Vector3.up, WATER, 5, 3.2f, 0.14f, 0.4, adds: false, puffs: true, least: 4);
            long now = TicksMsec();
            if (now >= splashMs && now - splashMs < SPLASH_GAP_MS)
                return;
            splashMs = now;
            WaterSplash?.Invoke(at, SHOT_SPLASH);
        }

        /// impact_kind(): the bullet's impact sound by what it hit (round 8): metal (containers, barrels, the
        /// forklift), wood (crates, pallets) or concrete (walls, floor, anything else): a group "metal" / "wood" on the
        /// collider or its parent first (ImpactGroup), else its name. col: a Component or GameObject (null: concrete).
        public static string ImpactKind(UnityEngine.Object col)
        {
            GameObject n = col is Component c ? (c != null ? c.gameObject : null) : col as GameObject;
            if (n == null)
                return "concrete";
            Transform parent = n.transform.parent;
            for (int k = 0; k < 2; k++)
            {
                GameObject node = k == 0 ? n : parent != null ? parent.gameObject : null;
                if (node == null)
                    continue;
                if (ImpactGroup.Has(node, "metal"))
                    return "metal";
                if (ImpactGroup.Has(node, "wood"))
                    return "wood";
                string nm = GStr.ToLower(node.name);
                foreach (string w in MetalWords)
                    if (nm.IndexOf(w, StringComparison.Ordinal) >= 0)
                        return "metal";
                foreach (string w in WoodWords)
                    if (nm.IndexOf(w, StringComparison.Ordinal) >= 0)
                        return "wood";
            }
            return "concrete";
        }

        static readonly string[] MetalWords = { "container", "barrel", "tank", "fork", "metal", "cabinet", "rail", "truss", "shelf" };
        static readonly string[] WoodWords = { "crate", "pallet", "wood", "box", "plank" };

        /// impact_sound(): "impact_<kind>" at the hit, -6 dB (Godot: -8, with other sounds), pitch 0.92 .. 1.08, heard to 40 m; at most one every
        /// IMPACT_GAP_MS (real time). What ImpactDust found at this place is what is heard: earth a dull, low knock, water a splash.
        public static void ImpactSound(Component ctx, Vector3 pos, UnityEngine.Object col)
        {
            if (ctx == null || !ctx.gameObject.scene.IsValid() || !ctx.gameObject.scene.isLoaded)
                return;
            long now = TicksMsec();
            if (now >= impactMs && now - impactMs < IMPACT_GAP_MS)     // (a clock behind the last impact is another one: a test's)
                return;
            impactMs = now;
            if (Services.TryGet(out IAudio audio))
            {
                Vector3 g = GodotVec.ToGodot(pos);
                bool wet = pos.y < WaterAt(pos), known = !wet && GroundOf != null && pos == metAt, earth = known && met == Ground.Earth;
                float dice = Randf();
                audio.PlayAt(wet ? WaterSounds.STEPS[(int)(dice * 3.99f)] : known ? NameOf(met) : ImpactName(Scene(ctx), col), new GVec3(g.x, g.y, g.z),
                    earth || wet ? -9.0 : -6.0, (0.92 + 0.16 * dice) * (earth ? 0.62 : wet ? 1.25 : 1.0), 40.0);
            }
        }

        // "impact_<kind>": asked for once a collider in its scene (a name, and its lower case, are new strings each time)
        static string ImpactName(EffectsRunner parent, UnityEngine.Object col)
        {
            int id = col != null ? col.GetInstanceID() : 0;
            if (!parent.ImpactNames.TryGetValue(id, out string name))
                parent.ImpactNames[id] = name = "impact_" + ImpactKind(col);
            return name;
        }

        // ------------------------------------------------------------------ the bullet holes

        /// _hole_layer(): the scene's one mesh of MAX_HOLES quads ("BulletHoles"), every slot empty (HIDDEN_HOLE).
        static void HoleLayer(EffectsRunner parent)
        {
            if (parent.HoleNode != null)
                return;
            var mesh = new Mesh { name = "BulletHoles" };
            mesh.MarkDynamic();
            parent.HoleVerts = new Vector3[MAX_HOLES * 4];
            parent.HoleNormals = new Vector3[MAX_HOLES * 4];
            var uv = new Vector2[MAX_HOLES * 4];
            var tris = new int[MAX_HOLES * 6];
            for (int i = 0; i < MAX_HOLES; i++)
            {
                uv[i * 4] = new Vector2(0f, 1f);
                uv[i * 4 + 1] = new Vector2(1f, 1f);
                uv[i * 4 + 2] = new Vector2(1f, 0f);
                uv[i * 4 + 3] = new Vector2(0f, 0f);
                int[] q = { 0, 1, 2, 0, 2, 3 };
                for (int k = 0; k < 6; k++)
                    tris[i * 6 + k] = i * 4 + q[k];
            }
            mesh.vertices = parent.HoleVerts;
            mesh.normals = parent.HoleNormals;
            mesh.uv = uv;
            mesh.triangles = tris;
            GameObject go = MeshNode(parent, "BulletHoles", mesh, HoleMaterial(), out _);
            parent.HoleNode = go;
            parent.HoleMesh = mesh;
            parent.HoleNext = 0;
            parent.HoleLeft = 1.0;            // the Timer's autostart
            for (int i = 0; i < MAX_HOLES; i++)
            {
                parent.HoleBorn[i] = -1;
                Hide(parent, i);
            }
            Upload(parent);
        }

        static readonly Vector3[] QuadCorners =
        {
            new Vector3(-0.035f, 0.035f, 0f), new Vector3(0.035f, 0.035f, 0f), new Vector3(0.035f, -0.035f, 0f),
            new Vector3(-0.035f, -0.035f, 0f),
        };

        /// A slot's transform (Godot space: the quad of 0.07 m under basis b at origin o), written into the mesh.
        static void SetHole(EffectsRunner parent, int i, GodotBasis b, Vector3 o)
        {
            parent.HoleSlots[i] = ToUnityMatrix(b, o);
            Vector3 n = GodotVec.ToUnity(b.Z);
            for (int c = 0; c < 4; c++)
            {
                Vector3 g = QuadCorners[c];       // Godot's QuadMesh corners (z 0: the same in both spaces)
                parent.HoleVerts[i * 4 + c] = GodotVec.ToUnity(b * g + o);
                parent.HoleNormals[i * 4 + c] = n;
            }
            Upload(parent);
        }

        static void Hide(EffectsRunner parent, int i)
        {
            parent.HoleSlots[i] = Matrix4x4.zero;
            parent.HoleSlots[i].m13 = HIDDEN_HOLE_ORIGIN.y;
            parent.HoleSlots[i].m33 = 1f;
            for (int c = 0; c < 4; c++)
            {
                parent.HoleVerts[i * 4 + c] = HIDDEN_HOLE_ORIGIN;
                parent.HoleNormals[i * 4 + c] = Vector3.zero;
            }
        }

        static void Upload(EffectsRunner parent)
        {
            parent.HoleMesh.vertices = parent.HoleVerts;
            parent.HoleMesh.normals = parent.HoleNormals;
            parent.HoleMesh.RecalculateBounds();
        }

        /// A Godot transform as the Unity matrix of the same placement (S * M * S, S the mirror of Z).
        public static Matrix4x4 ToUnityMatrix(GodotBasis b, Vector3 o)
        {
            Vector3 x = GodotVec.ToUnity(b.X), y = GodotVec.ToUnity(b.Y), z = -GodotVec.ToUnity(b.Z);
            var m = new Matrix4x4();
            m.SetColumn(0, new Vector4(x.x, x.y, x.z, 0f));
            m.SetColumn(1, new Vector4(y.x, y.y, y.z, 0f));
            m.SetColumn(2, new Vector4(z.x, z.y, z.z, 0f));
            Vector3 p = GodotVec.ToUnity(o);
            m.SetColumn(3, new Vector4(p.x, p.y, p.z, 1f));
            return m;
        }

        /// _clear_old_holes(): every hole more than HOLE_LIFE_S old (real time) goes.
        public static void ClearOldHoles(EffectsRunner parent)
        {
            if (parent == null || parent.HoleNode == null)
                return;
            long now = TicksMsec();
            bool changed = false;
            for (int i = 0; i < MAX_HOLES; i++)
            {
                if (parent.HoleBorn[i] >= 0 && now - parent.HoleBorn[i] > (long)(HOLE_LIFE_S * 1000.0))
                {
                    parent.HoleBorn[i] = -1;
                    Hide(parent, i);
                    changed = true;
                }
            }
            if (changed)
                Upload(parent);
        }

        /// hole_count(): the bullet holes showing now in ctx's scene.
        public static int HoleCount(Component ctx)
        {
            EffectsRunner r = ctx != null ? Find(ctx.gameObject.scene) : null;
            if (r == null || r.HoleNode == null)
                return 0;
            int n = 0;
            for (int i = 0; i < MAX_HOLES; i++)
                n += r.HoleBorn[i] >= 0 ? 1 : 0;
            return n;
        }

        static EffectsRunner Find(UnityEngine.SceneManagement.Scene scene)
        {
            foreach (EffectsRunner r in runners)
                if (r != null && r.gameObject.scene == scene)
                    return r;
            return null;
        }

        /// _hole_material(): a dark round core with a soft edge and a faint chipped rim, lit like the surface it sits on
        /// (a StandardMaterial3D: alpha, roughness 1; the texture drawn once).
        public static Material HoleMaterial()
        {
            if (holeMat != null)
                return holeMat;
            holeTex = HoleTexture();
            var def = new MapMaterialDef { Key = "bullet_hole", Albedo = Color.white, Roughness = 1f, Transparency = 1,
                Specular = 0.5f, TextureFilter = 3 };
            holeMat = MapMaterials.Standard(def, holeTex, null);
            return holeMat;
        }

        /// The hole texture's bytes as Godot's Image holds them (RGBA8, 64 x 64, then its mipmaps), byte for byte:
        /// the pixel maths in Godot's precision (Vector2.length() in floats, the rest in doubles, Color in floats) and
        /// Image.set_pixel's conversion (truncated), each mipmap the rounded mean of four texels
        /// (Image.generate_mipmaps for RGBA8: (a + b + c + d + 2) >> 2).
        public static byte[] HoleTextureBytes()
        {
            const int n = 64;
            var bytes = new List<byte>(21844);
            var level = new byte[n * n * 4];
            float c0r = 0.03f, c0g = 0.028f, c0b = 0.025f, c1r = 0.34f, c1g = 0.31f, c1b = 0.27f;
            for (int y = 0; y < n; y++)
            {
                for (int x = 0; x < n; x++)
                {
                    float fx = (float)(x + 0.5 - n * 0.5), fy = (float)(y + 0.5 - n * 0.5);
                    double r = (double)(float)Math.Sqrt((double)(fx * fx + fy * fy)) / (n * 0.5);
                    float w = (float)Math.Min(Math.Max((r - 0.3) / 0.25, 0.0), 1.0);
                    float cr = c0r + (c1r - c0r) * w, cg = c0g + (c1g - c0g) * w, cb = c0b + (c1b - c0b) * w;
                    float a = (float)Math.Max((1.0 - Smoothstep(0.26, 0.4, r)) * 0.95, (1.0 - Smoothstep(0.4, 0.95, r)) * 0.35);
                    int o = (y * n + x) * 4;
                    level[o] = ToByte(cr);
                    level[o + 1] = ToByte(cg);
                    level[o + 2] = ToByte(cb);
                    level[o + 3] = ToByte(a);
                }
            }
            bytes.AddRange(level);
            int size = n;
            while (size > 1)
            {
                int half = size / 2;
                var next = new byte[half * half * 4];
                for (int y = 0; y < half; y++)
                    for (int x = 0; x < half; x++)
                        for (int ch = 0; ch < 4; ch++)
                        {
                            int a = level[((2 * y) * size + 2 * x) * 4 + ch], b = level[((2 * y) * size + 2 * x + 1) * 4 + ch];
                            int c = level[((2 * y + 1) * size + 2 * x) * 4 + ch];
                            int d = level[((2 * y + 1) * size + 2 * x + 1) * 4 + ch];
                            next[(y * half + x) * 4 + ch] = (byte)((a + b + c + d + 2) >> 2);
                        }
                bytes.AddRange(next);
                level = next;
                size = half;
            }
            return bytes.ToArray();
        }

        static byte ToByte(float c) => (byte)Math.Min(Math.Max((double)c * 255.0, 0.0), 255.0);

        static double Smoothstep(double from, double to, double s)
        {
            double t = Math.Min(Math.Max((s - from) / (to - from), 0.0), 1.0);
            return t * t * (3.0 - 2.0 * t);
        }

        /// The hole texture: Godot's rows top-down are Unity's bottom-up, so each mip level's rows are flipped (the
        /// quads hold Unity's V); sRGB, trilinear (TEXTURE_FILTER_LINEAR_WITH_MIPMAPS), repeating.
        static Texture2D HoleTexture()
        {
            byte[] all = HoleTextureBytes();
            var t = new Texture2D(64, 64, TextureFormat.RGBA32, 7, false) { name = "bullet_hole", filterMode = FilterMode.Trilinear,
                wrapMode = TextureWrapMode.Repeat, anisoLevel = 1 };
            int off = 0, size = 64;
            for (int mip = 0; mip < 7; mip++)
            {
                var flipped = new byte[size * size * 4];
                for (int y = 0; y < size; y++)
                    Buffer.BlockCopy(all, off + (size - 1 - y) * size * 4, flipped, y * size * 4, size * 4);
                t.SetPixelData(flipped, mip);
                off += size * size * 4;
                size = Math.Max(1, size / 2);
            }
            t.Apply(false, true);
            return t;
        }

        // ------------------------------------------------------------------ hits, shields, explosions

        /// A hit on somebody throws streaks of light: how many off a body and off a head, and at least so many on LOW, which draws
        /// half of a burst; how thick (never thinner than so many lines of a picture 960 lines high: WorldEffect.shader) and how long one
        /// is (m), how fast the fastest flies (m/s), how long they are seen (s), and how much less than it would each flies toward the
        /// shooter: one that comes straight at him is a dot, so they go out to all sides like a star.
        public const int HIT_STREAKS = 10, HEAD_STREAKS = 14, HIT_LEAST = 8, HEAD_LEAST = 10;
        public const float STREAK_WIDE = 0.02f, STREAK_LEAST_PX = 4f, STREAK_LONG = 0.26f, STREAK_SPEED = 5f, HIT_FAN = 0.8f;
        public const double STREAK_S = 0.19;
        /// Their bright middle, and their edge off a body and off a head; a hit's glow has the edge's colour.
        public static readonly Color STREAK_CORE = new Color(1f, 241f / 255f, 208f / 255f), HIT_EDGE = new Color(240f / 255f, 162f / 255f, 28f / 255f),
            HEAD_EDGE = new Color(232f / 255f, 69f / 255f, 44f / 255f);

        /// hit_spark(): streaks off a body, marigold, and more of them off a head, vermilion, drawn over the picture so that they show on
        /// a pale shirt as on a dark container; when the player shot (ctx is the Player) also its hit splash. (The Godot game: six
        /// small red boxes, ten yellow ones off a head, light added to the picture: Tools/ported_from/own_look.txt.)
        public static void HitSpark(Component ctx, Vector3 pos, Vector3 normal, bool headshot) =>
            HitSpark(ctx, pos, normal, headshot, ctx is Player);

        /// hit_spark() where the player is no Player node (the online match: OnlineArenaView): `byPlayer` says whose hit it
        /// is, as Godot's `ctx is Player` does (its online player is one).
        public static void HitSpark(Component ctx, Vector3 pos, Vector3 normal, bool headshot, bool byPlayer)
        {
            EffectsRunner parent = Scene(ctx);
            if (parent == null)
                return;
            Burst(parent, pos, normal, headshot ? HEAD_EDGE : HIT_EDGE, headshot ? HEAD_STREAKS : HIT_STREAKS, STREAK_SPEED, STREAK_WIDE, STREAK_S,
                adds: false, length: STREAK_LONG, least: headshot ? HEAD_LEAST : HIT_LEAST, fan: HIT_FAN);
            if (byPlayer)
                HitSplash(ctx, pos, headshot);
        }

        /// hit_splash(): the player's hit, a glow where the bullet landed, marigold on a body and vermilion on a head (one of SPLASH_POOL
        /// sprites in turn: grows and fades in SPLASH_LIFE s, drawn over the body so it reads at range). Godot's tween on a sprite
        /// takes its start scale and alpha at its first step and sets only the scale and the modulate's alpha
        /// ("modulate:a"). A splash on a sprite whose tween still runs (more than SPLASH_POOL splashes within
        /// SPLASH_LIFE: the pellets of a blast) first kills that tween (effects.gd hit_splash, cba9c5a and 16bbdca: "A
        /// reused splash's last tween may still run: killed, or the two fight over its scale and alpha and the old one's
        /// end hides the new splash early"; its "splash_tween" meta is EffectsRunner.SplashTweens; EffectsRunner.Run): the
        /// old one writes nothing more and its hide() never runs. Goldens/World/fx_frames_*.json "splash".
        public static void HitSplash(Component ctx, Vector3 pos, bool headshot = false)
        {
            EffectsRunner parent = Scene(ctx);
            if (parent == null)
                return;
            LoadTextures();
            if (GlowTex == null)
                return;
            parent.Splash.RemoveAll(s => s == null);
            GameObject sp;
            if (parent.Splash.Count < SPLASH_POOL)
                sp = NewSplash(parent);
            else
            {
                sp = parent.Splash[parent.SplashNext % parent.Splash.Count];
                parent.SplashNext++;
            }
            sp.transform.localPosition = pos;
            // rotation.z = randf() * TAU (the billboard draws no roll)
            sp.transform.localRotation = Quaternion.AngleAxis(-Randf() * 360f, Vector3.forward);
            sp.SetActive(true);
            sp.transform.localScale = Vector3.one * (SPLASH_FROM / SPLASH_QUAD);
            SetModulate(sp, headshot ? HEAD_EDGE : HIT_EDGE);
            EffectsRunner.Tween grow = parent.SplashTweens[sp];
            grow.To = SPLASH_TO / SPLASH_QUAD;
            parent.Run(grow);
        }

        /// A sprite of the pool, off, and its tween (one, run again for every splash on it).
        internal static GameObject NewSplash(EffectsRunner parent)
        {
            GameObject sp = MeshNode(parent, "HitSplash", SplashQuad(), SplashMaterial(), out _);
            sp.SetActive(false);
            float s0 = 0f, a0 = 0f;
            var grow = new EffectsRunner.Tween { Node = sp, Length = SPLASH_LIFE };
            grow.Start = () =>
            {
                s0 = sp.transform.localScale.x;
                a0 = Modulate(sp).a;
            };
            grow.Apply = t =>
            {
                // scale: TRANS_QUAD, EASE_OUT; alpha: whole at first, then softly to nothing (Godot's is linear); the colour as it is
                sp.transform.localScale = Vector3.one * (s0 + (grow.To - s0) * (t * (2f - t)));
                Color c = Modulate(sp);
                c.a = a0 * (float)(1.0 - Smoothstep(SPLASH_HOLD, 1.0, t));
                SetModulate(sp, c);
            };
            grow.Done = () => sp.SetActive(false);
            parent.Splash.Add(sp);
            parent.SplashTweens[sp] = grow;
            return sp;
        }

        static Mesh SplashQuad()
        {
            if (splashQuad == null)
                splashQuad = QuadMesh(new Vector2(SPLASH_QUAD, SPLASH_QUAD));
            return splashQuad;
        }

        /// The splash's material: a Sprite3D's (unshaded, alpha, both faces, billboard keeping its scale, no depth
        /// test, render_priority 2), its modulate per sprite.
        static Material SplashMaterial()
        {
            if (splashMat == null)
            {
                splashMat = new Material(Shader()) { name = "hit_splash" };
                splashMat.SetVector("_BaseColor", Vector4.one);
                splashMat.SetFloat("_Billboard", 1f);
                SetBlend(splashMat, false);
                splashMat.SetFloat("_ZTest", (float)CompareFunction.Always);
                splashMat.renderQueue = (int)RenderQueue.Transparent + 2;
            }
            if (splashMat.GetTexture("_BaseMap") != GlowTex)
                splashMat.SetTexture("_BaseMap", GlowTex);
            return splashMat;
        }

        /// A node's instance colour (Sprite3D modulate; GeometryInstance3D transparency as 1 - alpha).
        static void SetModulate(GameObject go, Color c)
        {
            var mr = go.GetComponent<MeshRenderer>();
            if (mr == null)
                return;
            if (block == null)
                block = new MaterialPropertyBlock();
            mr.GetPropertyBlock(block);
            block.SetVector(ModulateId, new Vector4(c.r, c.g, c.b, c.a));
            mr.SetPropertyBlock(block);
        }

        /// The modulate a node shows (tests).
        public static Color Modulate(GameObject go)
        {
            var mr = go.GetComponent<MeshRenderer>();
            if (mr == null || !mr.HasPropertyBlock())
                return Color.white;
            if (block == null)
                block = new MaterialPropertyBlock();
            mr.GetPropertyBlock(block);
            Vector4 v = block.GetVector(ModulateId);
            return new Color(v.x, v.y, v.z, v.w);
        }

        /// WorldEffect.shader's colour, its C# twin (EffectsTests compares it with Godot's frame): the material's albedo
        /// (sRGB, as written) x the texel (sRGB) x the instance's modulate, made linear with Godot's srgb_to_linear
        /// (before the map's fog and tone, WorldLook.hlsl WorldOutput), and the alpha.
        public static Vector4 Fragment(Material m, Color texel, Color modulate)
        {
            Vector4 b = m.GetVector("_BaseColor");
            Vector3 linear = MapLook.SrgbToLinear(new Vector3(b.x * texel.r * modulate.r, b.y * texel.g * modulate.g,
                b.z * texel.b * modulate.b));
            return new Vector4(linear.x, linear.y, linear.z, b.w * texel.a * modulate.a);
        }

        /// Whether a WorldEffect material adds (Godot's BLEND_MODE_ADD) rather than mixes (BLEND_MODE_MIX).
        public static bool Adds(Material m) => (int)m.GetFloat("_DstBlend") == (int)BlendMode.One;

        /// shield_hit(): sand out of a shield wall's bags.
        public static void ShieldHit(Component ctx, Vector3 pos, Vector3 normal)
        {
            EffectsRunner parent = Scene(ctx);
            if (parent == null)
                return;
            Burst(parent, pos, normal, SAND, 8, 3.0f, 0.03f, 0.3, -2.0f, false);
        }

        /// A shield wall's dust and jute start all along it (Burst's wide; the wall is 3.5 m wide and 2 m high).
        static readonly Vector3 WALL_WIDE = new Vector3(1.5f, 0.7f, 0f);

        /// shield_break(): a shield wall bursting, turned by `rotation` (none: not turned): torn bags and their dust.
        public static void ShieldBreak(Component ctx, Vector3 pos, Quaternion? rotation = null)
        {
            EffectsRunner parent = Scene(ctx);
            if (parent == null)
                return;
            Vector3 wide = (rotation ?? Quaternion.identity) * WALL_WIDE;
            Burst(parent, pos + Vector3.up, Vector3.up, JUTE, 46, 6.5f, 0.07f, 0.9, adds: false, wide: wide);
            Burst(parent, pos + Vector3.up * 0.8f, Vector3.up, DUST, 14, 1.6f, 0.4f, 1.0, 0.4f, adds: false, puffs: true, wide: wide);
        }

        /// eliminated(): a fighter eliminated (on every phone, whoever it is): one short white burst over the body
        /// (Unity only: no "ELIMINATED" over it; the kill feed and the card of whoever is out say it: Tools/ported_from/growth.txt).
        public static void Eliminated(Component ctx, Vector3 pos)
        {
            EffectsRunner parent = Scene(ctx);
            if (parent == null)
                return;
            FrameMarks.Set(FrameMarks.Fall);
            Burst(parent, pos + Vector3.up * 1.0f, Vector3.up, new Color(1f, 1f, 1f, 0.85f), 12, 2.6f, 0.05f, 0.5, -4.0f);
        }

        /// shield_form(): a wall coming up: water splashes off the wet floor along its base, with a puff of dust. wall: the
        /// shield wall's node (Godot's xf, its global transform; the wall is not scaled).
        public static void ShieldForm(Component ctx, Transform wall)
        {
            if (wall != null)
                ShieldForm(ctx, wall.position, wall.rotation);
        }

        /// shield_form() for a wall at position, turned by rotation (Unity space).
        public static void ShieldForm(Component ctx, Vector3 position, Quaternion rotation)
        {
            EffectsRunner parent = Scene(ctx);
            if (parent == null)
                return;
            for (int k = 0; k < 3; k++)
                Burst(parent, position + rotation * GodotVec.ToUnity(new Vector3((k - 1) * 1.1f, 0.15f, 0.15f)), Vector3.up,
                    WATER, 10, 4.0f, 0.07f, 0.45, adds: false);
            // xf.basis.z: the wall's Godot +Z, Unity's back (-forward)
            Burst(parent, position + rotation * GodotVec.ToUnity(new Vector3(0f, 0.8f, 0.3f)), rotation * Vector3.back,
                DUST, 12, 1.5f, 0.35f, 0.9, 0.5f, adds: false, puffs: true, wide: rotation * WALL_WIDE);
        }

        // ------------------------------------------------------------------ an explosion (the game's own: Tools/ported_from/own_look.txt)

        /// The light it throws on the floor, its ball, the fire's inside and outside, its smoke, its mark on the floor.
        public static readonly Color BLAST_LIGHT = new Color(1f, 217f / 255f, 160f / 255f, 0.6f), BLAST_BALL = new Color(1f, 244f / 255f, 220f / 255f),
            BLAST_FIRE = HIT_EDGE, BLAST_FLAME = HEAD_EDGE, BLAST_SMOKE = new Color(90f / 255f, 79f / 255f, 67f / 255f, 0.7f),
            BURN = new Color(0.07f, 0.055f, 0.045f, 0.8f);
        /// How wide the light on the floor and the mark are (m).
        public const float BLAST_LIGHT_M = 6f, BURN_M = 1.6f;
        /// How long each is seen (s): the light, the ball, the fire, the smoke from its beginning on; the mark, which goes in its last second.
        public const double BLAST_LIGHT_S = 0.07, BLAST_BALL_S = 0.15, BLAST_FIRE_S = 0.45, BLAST_SMOKE_AFTER = 0.15, BLAST_SMOKE_S = 1.2, BURN_S = 12.0;
        const float BURN_GOES = 12f;
        /// So far over the floor (m) it still lights it, and still marks it.
        const float LIGHTS_FROM = 3f, BURNS_FROM = 1f;

        static Material blastLight, burnMat;

        /// explosion(): a flash (its light on the floor and a white ball), then fire and sparks, and smoke as the fire goes; a dark mark
        /// stays on the floor for a while. In the flood it throws up water and leaves no mark. From HIGH up a light fading in 0.4 s (the
        /// Godot game's). LOW has half of the fire and the sparks.
        public static void Explosion(Component ctx, Vector3 pos)
        {
            EffectsRunner parent = Scene(ctx);
            if (parent == null)
                return;
            FrameMarks.Set(FrameMarks.Blast);
            float level = WaterAt(pos);
            bool wet = pos.y < level;
            if (wet)
            {
                pos.y = level;
                WaterSplash?.Invoke(pos, BLAST_SPLASH);
                Burst(parent, pos, Vector3.up, WATER, 16, 8f, 0.2f, 0.7, adds: false, puffs: true, over: 3);
                Lay(parent, EffectsRunner.Kind.BlastLight, pos, Vector3.up, BLAST_LIGHT_M);
            }
            else if (Physics.Raycast(pos + Vector3.up * 0.2f, Vector3.down, out RaycastHit floor, 0.2f + LIGHTS_FROM, 1 << Layers.World,
                QueryTriggerInteraction.Ignore))
            {
                Lay(parent, EffectsRunner.Kind.BlastLight, floor.point, floor.normal, BLAST_LIGHT_M);
                // (no wider than what it lies on: a crate's top)
                Bounds on = floor.collider.bounds;
                float wide = 2f * Mathf.Min(BURN_M * 0.5f, Mathf.Min(Mathf.Min(floor.point.x - on.min.x, on.max.x - floor.point.x),
                    Mathf.Min(floor.point.z - on.min.z, on.max.z - floor.point.z)));
                if (floor.distance < 0.2f + BURNS_FROM && wide > BURN_M * 0.35f)
                    Lay(parent, EffectsRunner.Kind.Burn, floor.point, floor.normal, wide);
            }
            // (one over the other: the smoke, the fire's outside, its inside, the water it throws up, the ball; the sparks over them all)
            Burst(parent, pos, Vector3.up, BLAST_BALL, 1, 0.01f, 1.0f, BLAST_BALL_S, 0f, adds: false, puffs: true, least: 1, over: 4);
            Burst(parent, pos, Vector3.up, BLAST_FLAME, 14, 7.0f, 0.3f, BLAST_FIRE_S, 0f, adds: false, puffs: true, over: 1);
            Burst(parent, pos, Vector3.up, BLAST_FIRE, wet ? 8 : 14, 4.5f, 0.27f, BLAST_FIRE_S * 0.8, 0f, adds: false, puffs: true, over: 2);
            Burst(parent, pos + Vector3.up * 0.4f, Vector3.up, BLAST_SMOKE, 12, 2.4f, 0.5f, BLAST_SMOKE_S, 0.6f, adds: false, puffs: true, least: 8,
                after: BLAST_SMOKE_AFTER);
            Burst(parent, pos, Vector3.up, BLAST_FIRE, 8, 12.0f, STREAK_WIDE, 0.5, -6.0f, adds: false, length: 0.4f);
            if (LightsEnabled)
            {
                EffectsRunner.Piece l = parent.Take(EffectsRunner.Kind.ExplosionLight);
                l.At.localPosition = pos + Vector3.up;
                l.Light.intensity = 6.0f;
                parent.Run(l.Tween);
            }
        }

        /// How big a splash an explosion in the flood makes (a step's is 1).
        public const float BLAST_SPLASH = 3f;

        // something flat on the floor for a while: `wide` metres, turned by chance
        static EffectsRunner.Piece Lay(EffectsRunner parent, EffectsRunner.Kind kind, Vector3 at, Vector3 up, float wide)
        {
            EffectsRunner.Piece p = parent.Take(kind);
            p.At.localPosition = at + up * 0.012f;
            p.At.localRotation = Quaternion.FromToRotation(Vector3.up, up) * Quaternion.Euler(0f, Randf() * 360f, 0f);
            p.At.localScale = new Vector3(wide, 1f, wide);
            SetModulate(p.Node, Color.white);
            parent.Run(p.Tween);
            return p;
        }

        /// The material of what lies flat on the floor (WorldEffect.shader's flat shades), under all else one sees through.
        static Material FlatMat(ref Material m, string name, Color color, bool adds)
        {
            if (m == null)
            {
                m = NewMaterial(name, color, adds, null, 6f);
                m.renderQueue = (int)RenderQueue.Transparent - 10;
            }
            return m;
        }

        static Mesh LightSpot() => lightSpot != null ? lightSpot : lightSpot = Spots("blast light", new Vector4(0f, 0f, 1f, 1f));

        // a mark that is no circle: one spot, and smaller ones round it
        static Mesh BurnSpots() => burnSpots != null ? burnSpots : burnSpots = Spots("burn", new Vector4(0f, 0f, 0.86f, 1f), new Vector4(0.27f, 0.06f, 0.44f, 0.8f),
            new Vector4(0.08f, 0.29f, 0.36f, 0.7f), new Vector4(-0.2f, 0.2f, 0.46f, 0.75f), new Vector4(-0.29f, -0.07f, 0.34f, 0.8f),
            new Vector4(-0.1f, -0.26f, 0.42f, 0.7f), new Vector4(0.2f, -0.22f, 0.38f, 0.75f));

        // flat round spots in one mesh, a metre wide in all: each at x and z, z metres wide, w of its dark
        static Mesh Spots(string name, params Vector4[] spots)
        {
            var at = new Vector3[spots.Length * 4];
            var uv = new Vector2[at.Length];
            var left = new Vector2[at.Length];
            var tris = new int[spots.Length * 6];
            for (int i = 0; i < at.Length; i++)
            {
                Vector4 s = spots[i / 4];
                uv[i] = new Vector2(i % 4 < 2 ? 0f : 1f, i % 4 == 1 || i % 4 == 2 ? 1f : 0f);
                at[i] = new Vector3(s.x + (uv[i].x - 0.5f) * s.z, 0f, s.y + (uv[i].y - 0.5f) * s.z);
                left[i] = new Vector2(0f, s.w);
            }
            for (int i = 0; i < tris.Length; i++)
                tris[i] = i / 6 * 4 + (i % 6 < 3 ? i % 6 : i % 6 == 3 ? 0 : i % 6 - 2);
            var m = new Mesh { name = name, vertices = at, uv = uv, uv2 = left, triangles = tris };
            m.RecalculateBounds();
            return m;
        }

        // ------------------------------------------------------------------ warm_up

        /// warm_up(): every effect once far below the floor (0, -50, 0), shown to a 64 x 64 camera of its own for
        /// 0.6 s, so their shaders compile during the prep phase instead of stuttering on the first shot or explosion.
        /// They sit on the actors' layer (Layers.Actors), which the minimap's top-down render skips.
        /// Before them the match's own nodes are made (EffectsRunner.Keep: the warm-up shows some of those) and what a bullet
        /// sounds like on each collider of the scene is found (ImpactName).
        public static void WarmUp(Component ctx)
        {
            LoadTextures();
            EffectsRunner parent = Scene(ctx);
            if (parent == null)
                return;
            parent.Keep();
            foreach (Collider c in UnityEngine.Object.FindObjectsByType<Collider>(FindObjectsSortMode.None))
                if (c.gameObject.scene == parent.gameObject.scene)
                    ImpactName(parent, c);
            Vector3 p = GodotVec.ToUnity(new Vector3(0f, -50f, 0f));
            Tracer(ctx, p, p + GodotVec.ToUnity(new Vector3(0f, 0f, -5f)));
            Vector3 forward = GodotVec.ToUnity(new Vector3(0f, 0f, -1f));
            for (int i = 0; i < 4; i++)
                FlashQuad(i);
            FlashMat(true);                          // (its later half: the same program, another material)
            TrailMat(true);                          // (a foe's: likewise)
            MuzzleFlash(ctx, p, forward);
            MuzzleFlash(ctx, p, forward, Flash.Big);
            Impact(ctx, p, Vector3.up);
            Mat(SPLINTER, false);                    // (what a bullet throws up off wood and steel: the same program as concrete's)
            PuffMat(SAWDUST, false);
            BlastCloud(ctx, p, Vector3.up, p);
            PuffMat(CLOUD_WOOD, false);
            PuffMat(CLOUD_GREY, false);
            Mat(SPARK);
            HitSpark(ctx, p, Vector3.up, false);
            HitSpark(ctx, p, Vector3.up, true);
            HitSplash(ctx, p);
            ShieldHit(ctx, p, Vector3.up);
            ShieldBreak(ctx, p);
            ShieldForm(ctx, p, Quaternion.identity);
            Explosion(ctx, p);
            Lay(parent, EffectsRunner.Kind.BlastLight, p, Vector3.up, 1f);
            Lay(parent, EffectsRunner.Kind.Burn, p, Vector3.up, 1f).Tween.Elapsed = BURN_S - 0.6;     // (it goes with the rest)
            if (WarmUpExtra != null)
            {
                GameObject wall = WarmUpExtra();
                if (wall != null)
                {
                    wall.transform.SetParent(parent.transform, false);
                    wall.transform.position = p;
                    parent.FreeAfter(wall, 0.6);
                }
            }
            for (int i = 0; i < parent.transform.childCount; i++)
                if (parent.transform.GetChild(i).gameObject.activeSelf)
                    SetLayers(parent.transform.GetChild(i), Layers.Actors);
            var camGo = new GameObject("WarmUpCamera") { layer = Layers.Actors };
            camGo.transform.SetParent(parent.transform, false);
            Camera cam = camGo.AddComponent<Camera>();
            cam.cullingMask = 1 << Layers.Actors;
            // (in the formats and with the samples the match's camera draws with: on Vulkan a program is made for both)
            var rt = new RenderTexture(World.GraphicsLevels.ViewTarget(64, 64, World.MapLook.Samples)) { name = "WarmUp" };
            cam.targetTexture = rt;
            // look_at_from_position(p + (0, 1, 6), p): Godot's -Z toward p, Unity's +Z
            Vector3 eye = p + GodotVec.ToUnity(new Vector3(0f, 1f, 6f));
            camGo.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(p - eye, Vector3.up));
            // (nothing to draw where there is no GPU, as at the boot: no programs to make, and URP takes a texture whose samples
            // the Null device does not make for an error in every frame)
            cam.enabled = ShaderWarmup.CanRun;
            // _free_after(vp, 0.6): the viewport (here the camera and its target) goes with the timer
            parent.FreeAfter(camGo, 0.6, () =>
            {
                cam.targetTexture = null;
                Free(rt);
            });
        }

        /// _set_layers(): a node and everything under it on one layer.
        internal static void SetLayers(Transform t, int layer)
        {
            t.gameObject.layer = layer;
            for (int i = 0; i < t.childCount; i++)
                SetLayers(t.GetChild(i), layer);
        }
    }
}
