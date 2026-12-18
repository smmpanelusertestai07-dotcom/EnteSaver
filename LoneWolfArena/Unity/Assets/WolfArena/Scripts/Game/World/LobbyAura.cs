// Wardrobe lane (STEP 2): scripts/lobby_aura.gd on main (63d87e2), all of it: NIGHT ALPHA's aura in the lobby and the
// wardrobe's preview (an outfit with an aura: CharacterBundles.HasAura). Blue fire envelops the hero (tongues of flame
// rising from the platform along both sides up past his shoulders, brightest at his outline) and a spirit wolf's head
// of blue fire comes out right behind his left shoulder (the viewer's right); a soft cyan glow lies on the platform
// round his feet (FootGlow) and a few embers rise (AuraEmbers). The lobby's stage puts it on the hero (LobbyStage
// DressStage, lobby.gd _dress_stage) as a child of his model, so it follows him wherever the stage puts him; the
// podium's edge and light pool turn cyan (EDGE_COLOR, POOL_COLOR) and so does the warm rim light (RIM_COLOR).
// Cheap: two quads drawn from the art's masks with one shader (Shaders/Resources/LobbyAura.shader, which places them in
// the camera's frame at the hero's own distance and pushes them back behind him) and one flat glow. LOW graphics (or
// VISUAL EFFECTS off): the same art standing still, no embers. The fire has two layers (the art's red: the flames; its
// green: the bright outline round STAND TALL); the outline fades out (OUTLINE_FADE) while his model plays any other
// clip and back in with STAND TALL; the flames stay.
// Unity: Godot's _on_clip runs on the model's current_animation_changed; the chars lane's playback (CharacterClips)
// raises no event, so the aura reads its Current each frame (an int compared, nothing allocated) and steps the fade in
// the same Update; with no clips to follow (the capsule standing in for the model) and no fade running, or while it is
// hidden (set_shown(false): shown again, it takes the clip playing then at once), it sleeps (enabled false), as Godot's
// runs no script per frame. The embers are a Unity ParticleSystem as LobbyStage's motes:
// Godot's 14 degree cone of initial velocities is a box of velocities round it, its emission randomness (0.6: the
// births' times jittered) is not there (Unity's emission has none). Godot's materials and meshes are made per aura
// and go with it (Release).
using System;
using System.Collections.ObjectModel;
using UnityEngine;
using UnityEngine.Rendering;
using WolfArena.Core.Rules.Character;

namespace WolfArena.Game.World
{
    /// <summary>
    /// One quad of the aura (lobby_aura.gd LAYERS): its mask (Resources name), size (m), centre (m: right as seen, up
    /// from the hero's soles), strength, rise speed, wobble, push (m behind the hero), dimming (how much of what is
    /// behind it the mask hides), squash (1: narrows as he turns side-on), layered (1: the mask's green is the outline
    /// round STAND TALL, its red the flames) and turn (1: keeps to his left shoulder's side as he turns).
    /// </summary>
    public sealed class AuraLayer
    {
        public readonly string Name, Mask;
        public readonly Vector2 Size, Centre;
        public readonly float Strength, Rise, Wobble, Push, Dim, Squash, Layered, Turn;

        public AuraLayer(string name, string mask, Vector2 size, Vector2 centre, float strength, float rise, float wobble,
            float push, float dim, float squash, float layered, float turn)
        {
            Name = name;
            Mask = mask;
            Size = size;
            Centre = centre;
            Strength = strength;
            Rise = rise;
            Wobble = wobble;
            Push = push;
            Dim = dim;
            Squash = squash;
            Layered = layered;
            Turn = turn;
        }
    }

    public sealed class LobbyAura : MonoBehaviour
    {
        /// <summary>The podium's edge while the outfit is worn (neon blue).</summary>
        public static readonly Color EDGE_COLOR = new Color(0.4f, 0.85f, 1f);
        /// <summary>The light pool round the podium.</summary>
        public static readonly Color POOL_COLOR = new Color(0.25f, 0.8f, 1f, 0.6f);
        /// <summary>Both rim lights behind the hero (LobbyStage.DressStage).</summary>
        public static readonly Color RIM_COLOR = new Color(0.3f, 0.85f, 1f);
        public const int EMBERS = 10;

        /// <summary>The aura's art (Resources/Art/Aura: Scripts/Editor/Import/AuraImport.cs imports it).</summary>
        public const string ArtPath = "Art/Aura/";
        public const string NOISE = ArtPath + "aura_noise";
        /// <summary>Shaders/Resources/LobbyAura.shader.</summary>
        public const string ShaderName = "LobbyAura";
        public const string FlamesName = "AuraFlames";
        public const string WolfName = "AuraWolf";

        /// <summary>LAYERS: the fire round his body (its quad and the silhouette in its mask: tools/media/make_aura.py
        /// FIRE_QUAD, FIRE_Y0; tests/aura_silhouette.gd bakes it from the model under the solo view's camera) and the
        /// wolf by his left shoulder.</summary>
        public static readonly ReadOnlyCollection<AuraLayer> LAYERS = Array.AsReadOnly(new[]
        {
            new AuraLayer(FlamesName, ArtPath + "aura_flames", new Vector2(1.5f, 2.3f), new Vector2(0f, 1.11f), 1.3f, 0.34f,
                0.03f, 0.45f, 0.8f, 1f, 1f, 0f),
            new AuraLayer(WolfName, ArtPath + "aura_wolf", new Vector2(0.7f, 0.7f), new Vector2(0.28f, 1.565f), 1.8f, 0.16f,
                0.02f, 0.6f, 1f, 0f, 0f, 1f),
        });

        /// <summary>Seconds the outline takes to fade out (another clip) or back in (STAND TALL again).</summary>
        public const float OUTLINE_FADE = 0.35f;

        /// <summary>LINEUP_WOLF: the wolf in the group's line-up (set_lineup): [size, centre], a little smaller and
        /// closer to his head, clear of the member beside him.</summary>
        public static readonly Vector2 LINEUP_WOLF_SIZE = new Vector2(0.6f, 0.6f);
        public static readonly Vector2 LINEUP_WOLF_CENTRE = new Vector2(0.26f, 1.56f);

        /// <summary>FOOT_GLOW: the glow on the platform round his feet: [size (m), colour], just over it.</summary>
        public static readonly Vector2 FOOT_GLOW_SIZE = new Vector2(2f, 1.4f);
        public static readonly Color FOOT_GLOW_COLOR = new Color(0.25f, 0.8f, 1f, 1f);
        public const float FOOT_GLOW_Y = 0.012f;

        // _make_embers: GPUParticles3D and its ParticleProcessMaterial
        public const float EMBER_LIFETIME = 2.6f;           // lifetime, and preprocess as long
        public const float EMBER_SIZE = 0.06f;              // the draw pass's quad
        public const float EMBER_SCALE_MIN = 0.5f, EMBER_SCALE_MAX = 1.2f;
        public static readonly Vector3 EMBER_EXTENTS = new Vector3(0.5f, 0.05f, 0.3f);
        public const float EMBER_SPREAD = 14f;              // degrees round straight up
        public const float EMBER_SPEED_MIN = 0.3f, EMBER_SPEED_MAX = 0.65f;
        public const float EMBER_GRAVITY = 0.12f;           // up
        /// <summary>The embers' node, in Godot's space (0.1 m to the hero's front).</summary>
        public static readonly Vector3 EMBERS_POS_GODOT = new Vector3(0f, 0.05f, -0.1f);
        public static readonly float[] EMBER_RAMP_AT = { 0f, 0.15f, 0.7f, 1f };
        public static readonly Color[] EMBER_RAMP =
        {
            new Color(0.3f, 0.85f, 1f, 0f), new Color(0.75f, 0.97f, 1f, 1f), new Color(0.2f, 0.7f, 1f, 0.7f),
            new Color(0.1f, 0.4f, 1f, 0f),
        };

        /// <summary>custom_aabb: the shader moves a quad up to 2.5 m from the node, so it is culled with a box that holds
        /// it (AABB(-2, -0.5, -2) of size (4, 3.5, 4)).</summary>
        public static readonly Bounds CULL_BOUNDS = new Bounds(new Vector3(0f, 1.25f, 0f), new Vector3(4f, 3.5f, 4f));

        static readonly int ArtId = Shader.PropertyToID("_Art");
        static readonly int NoiseId = Shader.PropertyToID("_Noise");
        static readonly int CentreId = Shader.PropertyToID("_Centre");
        static readonly int StrengthId = Shader.PropertyToID("_Strength");
        static readonly int FlowId = Shader.PropertyToID("_Flow");
        static readonly int RiseId = Shader.PropertyToID("_Rise");
        static readonly int WobbleId = Shader.PropertyToID("_Wobble");
        static readonly int PushId = Shader.PropertyToID("_Push");
        static readonly int DimId = Shader.PropertyToID("_Dim");
        static readonly int SquashId = Shader.PropertyToID("_Squash");
        static readonly int LayeredId = Shader.PropertyToID("_Layered");
        static readonly int OutlineId = Shader.PropertyToID("_Outline");
        static readonly int TurnId = Shader.PropertyToID("_Turn");

        // Godot's QuadMesh: UV (0, 0) at its top left
        static readonly Vector2[] QuadUvs = { new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(1f, 0f), new Vector2(0f, 0f) };
        static readonly int[] QuadTriangles = { 0, 2, 1, 0, 3, 2 };

        readonly MeshRenderer[] quads = new MeshRenderer[2];
        readonly Mesh[] quadMeshes = new Mesh[2];
        readonly Material[] quadMats = new Material[2];
        readonly Vector2[] quadSizes = new Vector2[2];
        readonly Vector3[] corners = new Vector3[4];
        MeshRenderer foot;
        Mesh footMesh;
        Material footMat;
        ParticleSystem embers;
        Material emberMat;

        bool animated = true;
        bool outlineOn = true;
        bool shown = true;
        float outline = 1f;             // the layered quads' outline (the shader's uniform, 1 by default)
        bool fading;
        float fadeFrom, fadeTo, fadeTime;
        CharacterClips clips;
        int clip = int.MinValue;        // the clip last seen playing

        /// <summary>The aura on `model` (lobby.gd _dress_stage: LobbyAura.new(), model.add_child): its quads, the glow at
        /// his feet and the embers (_init), the outline following `clips` (_enter_tree; null: the model plays none, the
        /// outline stays on).</summary>
        public static LobbyAura Create(Transform model, CharacterClips clips = null)
        {
            var go = new GameObject("LobbyAura");
            go.transform.SetParent(model, false);
            var aura = go.AddComponent<LobbyAura>();
            aura.Build();
            aura.Follow(clips);
            return aura;
        }

        /// <summary>The fire's quad and the wolf's (MeshInstance3D "AuraFlames", "AuraWolf"), the glow at his feet
        /// ("FootGlow") and the embers ("AuraEmbers").</summary>
        public MeshRenderer Flames => quads[0];
        public MeshRenderer Wolf => quads[1];
        public MeshRenderer FootGlow => foot;
        public ParticleSystem Embers => embers;

        /// <summary>A quad's material (0 the fire, 1 the wolf: LAYERS' order).</summary>
        public Material QuadMaterial(int i) => quadMats[i];

        /// <summary>A quad's size (m), as its QuadMesh's.</summary>
        public Vector2 QuadSize(int i) => quadSizes[i];

        /// <summary>The glow's material.</summary>
        public Material FootMaterial => footMat;

        /// <summary>visible: shown with the outfit (set_shown).</summary>
        public bool Shown => shown;

        /// <summary>animated(): whether the fire moves (from MEDIUM up with VISUAL EFFECTS on).</summary>
        public bool Animated => animated;

        /// <summary>outline_on(): whether the outline round STAND TALL shows (or is fading in): his model plays STAND
        /// TALL.</summary>
        public bool OutlineOn => outlineOn;

        /// <summary>The outline's value now (the fire's uniform: 0 gone, 1 shown; between while it fades).</summary>
        public float Outline => outline;

        /// <summary>Whether the outline fades now (the fade's tween runs).</summary>
        public bool Fading => fading;

        /// <summary>The embers rise (visible and emitting).</summary>
        public bool EmbersOn => embers != null && embers.gameObject.activeSelf;

        void Build()
        {
            Shader shader = MapMaterials.LoadShader(ShaderName);
            Texture2D noise = Resources.Load<Texture2D>(NOISE);
            for (int i = 0; i < LAYERS.Count; i++)
            {
                AuraLayer l = LAYERS[i];
                var mat = new Material(shader) { name = l.Name };
                mat.SetTexture(ArtId, Resources.Load<Texture2D>(l.Mask));
                mat.SetTexture(NoiseId, noise);
                mat.SetVector(CentreId, l.Centre);
                mat.SetFloat(StrengthId, l.Strength);
                mat.SetFloat(RiseId, l.Rise);
                mat.SetFloat(WobbleId, l.Wobble);
                mat.SetFloat(PushId, l.Push);
                mat.SetFloat(DimId, l.Dim);
                mat.SetFloat(SquashId, l.Squash);
                mat.SetFloat(LayeredId, l.Layered);
                mat.SetFloat(TurnId, l.Turn);
                var mesh = new Mesh { name = l.Name };
                quadMeshes[i] = mesh;
                SetQuad(i, l.Size);
                mesh.uv = QuadUvs;
                mesh.triangles = QuadTriangles;
                mesh.bounds = CULL_BOUNDS;
                var go = new GameObject(l.Name, typeof(MeshFilter), typeof(MeshRenderer));
                go.transform.SetParent(transform, false);
                go.GetComponent<MeshFilter>().sharedMesh = mesh;
                var r = go.GetComponent<MeshRenderer>();
                r.sharedMaterial = mat;
                Plain(r);
                quads[i] = r;
                quadMats[i] = mat;
            }
            BuildFootGlow();
            BuildEmbers();
        }

        // cast_shadow off; unshaded, so no shadows, probes or lightmaps either
        static void Plain(Renderer r)
        {
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.lightProbeUsage = LightProbeUsage.Off;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off;
        }

        // the quad's corners (QuadMesh.size): centred on the node, in its XY plane
        void SetQuad(int i, Vector2 size)
        {
            float x = size.x * 0.5f, y = size.y * 0.5f;
            corners[0] = new Vector3(-x, -y, 0f);
            corners[1] = new Vector3(x, -y, 0f);
            corners[2] = new Vector3(x, y, 0f);
            corners[3] = new Vector3(-x, y, 0f);
            quadMeshes[i].SetVertices(corners);
            quadMeshes[i].bounds = CULL_BOUNDS;
            quadSizes[i] = size;
        }

        /// <summary>_make_foot_glow: the soft cyan glow on the platform round his feet: one flat plane (PlaneMesh
        /// FOOT_GLOW_SIZE) just over it (his shoes hide its middle), unshaded, alpha-blended and added (BLEND_MODE_ADD)
        /// glow.png in FOOT_GLOW_COLOR, out of the fog (disable_fog: [sp-lineup] the stage's fog, LobbyLook), static.</summary>
        void BuildFootGlow()
        {
            var d = new MapMaterialDef
            {
                Key = "FootGlow", Albedo = FOOT_GLOW_COLOR, ShadingMode = 0, Transparency = 1, DisableFog = true,
            };
            footMat = MapMaterials.Standard(d, Resources.Load<Texture2D>(MapKit.TEX + "glow"), null);
            footMat.SetFloat("_DstBlend", (float)BlendMode.One);       // src x alpha + dst
            float x = FOOT_GLOW_SIZE.x * 0.5f, z = FOOT_GLOW_SIZE.y * 0.5f;
            footMesh = new Mesh { name = "FootGlow" };
            footMesh.vertices = new[]
            {
                new Vector3(-x, 0f, -z), new Vector3(-x, 0f, z), new Vector3(x, 0f, z), new Vector3(x, 0f, -z),
            };
            // PlaneMesh's UV (u along +X, v along Godot's +Z), V up the image here (Unity's)
            footMesh.uv = new[] { new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(1f, 0f) };
            footMesh.normals = new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up };
            footMesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };       // facing up (cull_mode back)
            footMesh.RecalculateBounds();
            var go = new GameObject("FootGlow", typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0f, FOOT_GLOW_Y, 0f);
            go.GetComponent<MeshFilter>().sharedMesh = footMesh;
            foot = go.GetComponent<MeshRenderer>();
            foot.sharedMaterial = footMat;
            Plain(foot);
        }

        /// <summary>_make_embers: EMBERS cyan embers rising round the hero from the platform, built once: quads of
        /// glow.png EMBER_SIZE wide (scaled EMBER_SCALE_MIN to EMBER_SCALE_MAX) facing the camera, living EMBER_LIFETIME s
        /// (all there from the start: preprocess as long), born in a box of extents EMBER_EXTENTS round the node, rising
        /// at EMBER_SPEED_MIN to EMBER_SPEED_MAX m/s within EMBER_SPREAD degrees of straight up and EMBER_GRAVITY m/s/s
        /// faster, in world space (local_coords off), coloured by the ramp over their life (the vertex colour as albedo),
        /// unshaded and added.</summary>
        void BuildEmbers()
        {
            var go = new GameObject("AuraEmbers", typeof(ParticleSystem));
            go.transform.SetParent(transform, false);
            go.transform.localPosition = GodotVec.ToUnity(EMBERS_POS_GODOT);
            var p = go.GetComponent<ParticleSystem>();
            p.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = p.main;
            main.duration = EMBER_LIFETIME;
            main.loop = true;
            main.prewarm = true;
            main.startLifetime = EMBER_LIFETIME;
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(EMBER_SIZE * EMBER_SCALE_MIN, EMBER_SIZE * EMBER_SCALE_MAX);
            main.startColor = Color.white;
            main.maxParticles = EMBERS;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.playOnAwake = true;
            var emission = p.emission;
            emission.rateOverTime = EMBERS / EMBER_LIFETIME;
            var shape = p.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = EMBER_EXTENTS * 2f;
            // the cone of initial velocities (direction up, spread) as a box of velocities round it
            float side = EMBER_SPEED_MAX * Mathf.Sin(EMBER_SPREAD * Mathf.Deg2Rad);
            var velocity = p.velocityOverLifetime;
            velocity.enabled = true;
            velocity.space = ParticleSystemSimulationSpace.Local;
            velocity.x = new ParticleSystem.MinMaxCurve(-side, side);
            velocity.y = new ParticleSystem.MinMaxCurve(EMBER_SPEED_MIN * Mathf.Cos(EMBER_SPREAD * Mathf.Deg2Rad), EMBER_SPEED_MAX);
            velocity.z = new ParticleSystem.MinMaxCurve(-side, side);
            var force = p.forceOverLifetime;
            force.enabled = true;
            force.space = ParticleSystemSimulationSpace.World;
            force.x = new ParticleSystem.MinMaxCurve(0f);
            force.y = new ParticleSystem.MinMaxCurve(EMBER_GRAVITY);
            force.z = new ParticleSystem.MinMaxCurve(0f);
            var colour = p.colorOverLifetime;
            colour.enabled = true;
            var colours = new GradientColorKey[EMBER_RAMP.Length];
            var alphas = new GradientAlphaKey[EMBER_RAMP.Length];
            for (int i = 0; i < EMBER_RAMP.Length; i++)
            {
                colours[i] = new GradientColorKey(EMBER_RAMP[i], EMBER_RAMP_AT[i]);
                alphas[i] = new GradientAlphaKey(EMBER_RAMP[i].a, EMBER_RAMP_AT[i]);
            }
            var ramp = new Gradient();
            ramp.SetKeys(colours, alphas);
            colour.color = ramp;
            var d = new MapMaterialDef
            {
                Key = "AuraEmbers", ShadingMode = 0, Transparency = 1, CullMode = 2, VertexColorAsAlbedo = true,
                DisableFog = true,          // [sp-lineup] disable_fog
            };
            emberMat = MapMaterials.Standard(d, Resources.Load<Texture2D>(MapKit.TEX + "glow"), null);
            emberMat.SetFloat("_DstBlend", (float)BlendMode.One);
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Billboard;
            r.sharedMaterial = emberMat;
            Plain(r);
            embers = p;
            p.Play();
        }

        /// <summary>_enter_tree: the outline follows the clip his model plays (null: none to follow), at once for the
        /// clip playing now.</summary>
        public void Follow(CharacterClips playback)
        {
            clips = playback;
            if (clips != null)
            {
                clip = clips.Current;
                SetOutline(clip == CharacterClips.LobbyStance, false);
            }
            Wake();
        }

        // The frame runs while there is something to follow or a fade to step, and only while the aura shows.
        void Wake() => enabled = shown && (clips != null || fading);

        // _on_clip: his model started another clip (current_animation_changed); the fade
        void Update()
        {
            if (clips != null)
            {
                int c = clips.Current;
                if (c != clip)
                {
                    clip = c;
                    SetOutline(c == CharacterClips.LobbyStance, true);
                }
            }
            if (fading)
                StepFade(Time.deltaTime);
        }

        /// <summary>_on_clip(clip): the outline round STAND TALL shows in STAND TALL only (the clip's name,
        /// CharacterClips.ClipNames; "" none).</summary>
        public void OnClip(string clipName) =>
            SetOutline(string.Equals(clipName, CharacterClips.STANCE, StringComparison.Ordinal), true);

        /// <summary>_set_outline(on, fade): over OUTLINE_FADE s (linear, from where it is) or at once; a fade to where it
        /// is going already changes nothing.</summary>
        public void SetOutline(bool on, bool fade)
        {
            if (on == outlineOn && fade)
                return;
            outlineOn = on;
            fading = false;
            float to = on ? 1f : 0f;
            if (fade)
            {
                fadeFrom = outline;
                fadeTo = to;
                fadeTime = 0f;
                fading = true;
            }
            else
            {
                outline = to;
                ApplyOutline();
            }
            Wake();
        }

        /// <summary>The fade's next `delta` seconds (Godot's tween step; tests: custom_step).</summary>
        public void StepFade(float delta)
        {
            if (!fading)
                return;
            fadeTime += delta;
            float k = fadeTime >= OUTLINE_FADE ? 1f : fadeTime / OUTLINE_FADE;
            outline = fadeFrom + (fadeTo - fadeFrom) * k;
            ApplyOutline();
            if (k >= 1f)
            {
                fading = false;
                Wake();
            }
        }

        void ApplyOutline()
        {
            for (int i = 0; i < LAYERS.Count; i++)
                if (LAYERS[i].Layered > 0f && quadMats[i] != null)
                    quadMats[i].SetFloat(OutlineId, outline);
        }

        /// <summary>set_quality(graphics, effects): the graphics level (0 LOW .. 3) and VISUAL EFFECTS: from MEDIUM up
        /// with the effects on, the fire moves and the embers rise; else the same art stands still and the embers are
        /// off.</summary>
        public void SetQuality(int graphics, bool effects)
        {
            animated = graphics >= 1 && effects;
            for (int i = 0; i < quadMats.Length; i++)
                if (quadMats[i] != null)
                    quadMats[i].SetFloat(FlowId, animated ? 1f : 0f);
            UpdateEmbers();
        }

        /// <summary>set_shown(on): shown or hidden with the outfit (the embers stop while it is hidden). Hidden, its
        /// frame sleeps; shown again, the outline is the one of the clip his model plays then, at once (Godot's
        /// _on_clip kept it while hidden).</summary>
        public void SetShown(bool on)
        {
            bool was = shown;
            shown = on;
            for (int i = 0; i < quads.Length; i++)
                if (quads[i] != null)
                    quads[i].gameObject.SetActive(on);
            if (foot != null)
                foot.gameObject.SetActive(on);
            UpdateEmbers();
            if (on && !was && clips != null)
            {
                clip = clips.Current;
                SetOutline(clip == CharacterClips.LobbyStance, false);
            }
            Wake();
        }

        void UpdateEmbers()
        {
            if (embers == null)
                return;
            bool on = shown && animated;
            embers.gameObject.SetActive(on);
            if (on && !embers.isPlaying)
                embers.Play();
        }

        /// <summary>set_lineup(on): the group's line-up stands (the wolf a little smaller and closer: LINEUP_WOLF) or the
        /// hero is alone (LAYERS). Two values set on a change, nothing per frame.</summary>
        public void SetLineup(bool on)
        {
            for (int i = 0; i < LAYERS.Count; i++)
            {
                AuraLayer l = LAYERS[i];
                if (!string.Equals(l.Name, WolfName, StringComparison.Ordinal) || quadMeshes[i] == null)
                    continue;
                SetQuad(i, on ? LINEUP_WOLF_SIZE : l.Size);
                quadMats[i].SetVector(CentreId, on ? LINEUP_WOLF_CENTRE : l.Centre);
            }
        }

        /// <summary>The materials and meshes made for this aura go (OnDestroy; an edit-mode caller calls it before
        /// DestroyImmediate, where OnDestroy does not run).</summary>
        public void Release()
        {
            for (int i = 0; i < quadMats.Length; i++)
            {
                Drop(quadMats[i]);
                Drop(quadMeshes[i]);
                quadMats[i] = null;
                quadMeshes[i] = null;
            }
            Drop(footMat);
            Drop(footMesh);
            Drop(emberMat);
            footMat = null;
            footMesh = null;
            emberMat = null;
            clips = null;
        }

        void OnDestroy() => Release();

        static void Drop(UnityEngine.Object o)
        {
            if (o == null)
                return;
            if (Application.isPlaying)
                Destroy(o);
            else
                DestroyImmediate(o);
        }
    }
}
