// Chars lane: scripts/character_model.gd's character: the hero of
// Art/character/character.glb (glTFast's import, its clips Mecanim clips) wearing a bundle, drawn by one renderer of
// its own (CharacterModel.Look.cs: the outfit's meshes (manifest.json: the bundle's meshes on, the body parts it encloses
// off) in one mesh with _fix_materials' materials, the enemy outline and the glow, or a bundle's own body,
// assets/character/meshy, and its fit to the clips, CharacterModel.BodyFit.cs), and the AnimationTree of _build_tree
// evaluated as Godot does (CharacterAnimTree, engine-free) and played through a Playables graph on the GLB's Animator: one
// AnimationClipPlayable per clip of the tree, held at the tree's time (speed 0), mixed with the tree's weights, the base
// and the filtered layers (carry, fists, heal, the upper-body one-shots) an AnimationLayerMixerPlayable whose layers are
// masked to their filters' bones. The physics tick drives it as fighter.gd drives the model (Tick: update_locomotion),
// the frame advances the tree (Update: the AnimationTree's idle process), and after the Animator has posed the bones
// LateUpdate fixes the base clips' toes (_fix_base_toes), gives him his weight (CharacterModel.Weight.cs) and runs the
// skeleton's modifiers as Godot's skeleton update does (CharacterModel.Hands.cs: the aim and look bend, both hands on the
// gun, a body's fit, the gun placed, the holster and the medkit). The clips outside the tree (death, the victory, the
// lobby's idle: CharacterClips, Godot's AnimationPlayer) play on a full-body layer over the tree's. Per frame nothing is
// allocated.
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
using WolfArena.Core;
using WolfArena.Core.Rules.Character;
using WolfArena.Game.World;
using MotionStance = WolfArena.Core.Rules.Motion.Stance;

namespace WolfArena.Game
{
    /// <summary>
    /// scripts/character_model.gd: a fighter's drawn body. Create() puts one under a fighter (named "Model", on the
    /// Actors layer, as Godot's LAYER_ACTORS), wearing a bundle; null when the character's GLB is missing (the fighter
    /// keeps its capsule then).
    /// </summary>
    [DefaultExecutionOrder(100)]       // (LateUpdate after the fighters': the model is where they drew it this frame)
    public sealed partial class CharacterModel : MonoBehaviour, ICharacterModel
    {
        public const string GlbPath = "Art/character/character";
        public const string ManifestPath = "Art/character/manifest";
        static readonly string[] ExtraGlbPaths = { "Art/character/anims_extra", "Art/character/anims_extra2" };

        /// <summary>BUNDLE_INFO's ids, in its order (an unknown id wears the first: ROOKIE).</summary>
        public static readonly string[] BundleIds = CharacterBundles.Ids;

        public const float HAIR_SPECULAR = 0.2f;    // the sculpted hair's own little sheen

        // _fix_base_toes: the base clips (character.glb) and anims_extra's runx_* bend the toes the wrong way; the tree's
        // clips among them
        static readonly int[] FlippedToes =
        {
            CharacterAnimTree.Idle, CharacterAnimTree.RunFwd, CharacterAnimTree.RunBack, CharacterAnimTree.RunLeft,
            CharacterAnimTree.RunRight, CharacterAnimTree.CrouchIdle, CharacterAnimTree.CrouchMove,
        };

        // A clip that plays once holds its last frame: Mecanim's clips loop (glTFast imports them with loop time), so the
        // time stops this short of the end.
        const double EndGap = 1e-4;

        // ------------------------------------------------------------------ shared by every model

        static GameObject glb;
        static bool glbLoaded;
        static Dictionary<string, AnimationClip> clips;
        static Dictionary<string, BundleDef> bundleDefs;
        static readonly List<string> pieces = new List<string>(), pictures = new List<string>();    // the manifest's meshes and textures, by name
        static AvatarMask[] masks;

        sealed class BundleDef
        {
            public readonly List<string> Meshes = new List<string>();
            public readonly List<string> Hide = new List<string>();
        }

        // ------------------------------------------------------------------ this model

        /// <summary>The locomotion's state and the tree (character_model.gd's per-tick part, engine-free).</summary>
        public readonly CharacterLocomotion Locomotion = new CharacterLocomotion();

        /// <summary>The AnimationPlayer's own playback (death, the victory, the lobby's idle: engine-free).</summary>
        public readonly CharacterClips Playback = new CharacterClips();

        /// <summary>The bundle worn (bundle_info(id).id).</summary>
        public string Bundle { get; private set; } = "default";

        /// <summary>visible: false hides every mesh (the own model in the scope or with the camera at the head).</summary>
        public bool Visible { get; private set; } = true;

        /// <summary>root_scene: the GLB's instance (its Animator, under this transform without a turn of its own).</summary>
        public Transform RootScene => rootScene;

        public Animator Animator => animator;

        /// <summary>Whether the Playables graph runs (it is made on the first frame the model animates).</summary>
        public bool Animating => graph.IsValid();

        Transform rootScene;
        Animator animator;
        readonly List<Renderer> renderers = new List<Renderer>();
        readonly Dictionary<string, Transform> bones = new Dictionary<string, Transform>(StringComparer.Ordinal);
        Transform footL, footR, ballL, ballR;
        Quaternion ballLRest, ballRRest;

        PlayableGraph graph;
        AnimationLayerMixerPlayable layerMixer;
        AnimationMixerPlayable[] mixers;
        AnimationClipPlayable[] clipPlayables;
        readonly int[] clipInput = new int[CharacterAnimTree.ClipCount];
        AnimationMixerPlayable playbackMixer;
        AnimationClipPlayable[] playbackClips;

        // the layer over the tree's that the AnimationPlayer's clips play on (the whole body)
        const int PlaybackLayer = CharacterAnimTree.LayerCount;

        /// <summary>
        /// A model under `parent` wearing `bundleId` (fighter.gd setup_fighter: CharacterModel.new() named "Model",
        /// setup(bundle)); null without the character's GLB.
        /// </summary>
        public static CharacterModel Create(Transform parent, string bundleId, bool withWeapon = true)
        {
            GameObject src = Glb();
            if (src == null)
                return null;
            var go = new GameObject("Model") { layer = Layers.Actors };
            go.transform.SetParent(parent, false);
            var model = go.AddComponent<CharacterModel>();
            model.Locomotion.ShowWeapon = withWeapon;       // setup(bundle_id, with_weapon): show_weapon
            model.onPage = !withWeapon;
            model.Build(src, bundleId);
            return model;
        }

        /// <summary>The model's node (ICharacterModel).</summary>
        public GameObject Root => gameObject;

        /// <summary>
        /// setup(bundle_id, with_weapon): the gun shown or not, and the bundle worn (a model Create made is set up
        /// already: this wears the bundle again; one added by hand loads the GLB first).
        /// </summary>
        public void Setup(string bundleId, bool withWeapon = true)
        {
            Locomotion.ShowWeapon = withWeapon;
            onPage = !withWeapon;
            if (rootScene != null)
            {
                ApplyBundle(bundleId);
                return;
            }
            GameObject src = Glb();
            if (src != null)
                Build(src, bundleId);
        }

        static GameObject Glb()
        {
            if (!glbLoaded)
            {
                glbLoaded = true;
                FrameMarks.Set(FrameMarks.Asset);
                glb = Resources.Load<GameObject>(GlbPath);
            }
            return glb;
        }

        // setup() and _load_glb(): the instance, its layers and bones, the one renderer; the outfit
        void Build(GameObject src, string bundleId)
        {
            GameObject inst = Instantiate(src, transform, false);
            inst.name = "Character";
            rootScene = inst.transform;
            rootScene.localPosition = Vector3.zero;
            rootScene.localRotation = Quaternion.identity;      // (root_scene.rotation.y = PI: glTFast's import faces +Z already)
            rootScene.localScale = Vector3.one;
            // the GLB's own mesh nodes go: the model draws what it wears with one renderer (MakeBody, Wear)
            foreach (Renderer r in inst.GetComponentsInChildren<Renderer>(true))
            {
                if (r.transform != rootScene && r.transform.childCount == 0)
                    DestroyImmediate(r.gameObject);
                else
                    DestroyImmediate(r);
            }
            foreach (Transform t in rootScene.GetComponentsInChildren<Transform>(true))
            {
                t.gameObject.layer = Layers.Actors;              // _set_layers: LAYER_ACTORS
                if (!bones.ContainsKey(t.name))
                    bones.Add(t.name, t);
            }
            animator = inst.GetComponent<Animator>();
            if (animator == null)
                animator = inst.AddComponent<Animator>();
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;     // (the bones place the hit zones and the gun)
            footL = Bone("foot_l");
            footR = Bone("foot_r");
            ballL = Bone("ball_l");
            ballR = Bone("ball_r");
            if (ballL != null)
                ballLRest = ballL.localRotation;
            if (ballR != null)
                ballRRest = ballR.localRotation;
            MakeBody();
            MapRoles();
            SetupHands();
            ClipLengths();
            Locomotion.Setup(Now());
            ApplyBundle(bundleId);
        }

        // The clips' lengths and which the GLBs have, for the tree and the playback (the tree's actions read them from
        // the first tick: play_reload's stretch, play_hit's follow).
        void ClipLengths()
        {
            CharacterAnimTree tree = Locomotion.Tree;
            for (int c = 0; c < CharacterAnimTree.ClipCount; c++)
            {
                AnimationClip clip = Clip(CharacterAnimTree.Played(c)) ?? Clip("idle");
                if (clip != null)
                    tree.SetClipLength(c, clip.length);
            }
            for (int c = 0; c < CharacterClips.ClipCount; c++)
            {
                AnimationClip clip = Clip(CharacterClips.ClipNames[c]);
                Playback.SetHas(c, clip != null);
                if (clip != null)
                    Playback.SetClipLength(c, clip.length);
            }
        }

        // Every pose of the model in its own space: 3.2 m wide and deep, from 0.7 m under its feet to 2.5 m over them.
        static readonly Bounds ModelBox = new Bounds(new Vector3(0f, 0.9f, 0f), new Vector3(3.2f, 3.2f, 3.2f));

        // ModelBox in `space` (a bone, at the bind pose: the root bone never moves; character.glb's is turned a
        // quarter about X, Blender's bones' Z up)
        Bounds PoseBox(Transform space)
        {
            Vector3 c = ModelBox.center, e = ModelBox.extents;
            var box = new Bounds(space.InverseTransformPoint(transform.TransformPoint(c)), Vector3.zero);
            for (int i = 0; i < 8; i++)
            {
                var corner = new Vector3((i & 1) != 0 ? e.x : -e.x, (i & 2) != 0 ? e.y : -e.y, (i & 4) != 0 ? e.z : -e.z);
                box.Encapsulate(space.InverseTransformPoint(transform.TransformPoint(c + corner)));
            }
            return box;
        }

        /// <summary>A bone of the rig by its name (character_model.gd's skeleton.find_bone), or null.</summary>
        public Transform Bone(string boneName) => bones.TryGetValue(boneName, out Transform t) ? t : null;

        // ------------------------------------------------------------------ a GLB's material (the guns, the kit, a frag)

        /// <summary>
        /// The materials of a GLB's model that stands in the world as it is (a gun, the holster, the kit, a thrown frag) on
        /// the world's own shader, as Godot imports them. The GLB's own, glTFast's, know nothing of the map's look, and from
        /// MEDIUM up they would write into the glow's buffer as if it were the screen (WorldLook.hlsl, WorldWrite): a frag's
        /// body at a third of its brightness, its metal light blue.
        /// </summary>
        public static void OwnMaterials(Renderer r)
        {
            Material[] own = r.sharedMaterials;
            for (int i = 0; i < own.Length; i++)
                own[i] = GlbMaterial(own[i]);
            r.sharedMaterials = own;
        }

        /// How metallic and how rough a gun is as a whole: the middle of what the thirteen guns' own pictures say (0.14 to 0.55 and
        /// 0.39 to 0.57 over a gun's surface).
        public const float GUN_METALLIC = 0.34f, GUN_ROUGHNESS = 0.49f;

        // A GLB's material as Godot imports it (a gun's, the holster's, the medkit's, a frag's: the map's shader,
        // MapMaterials.Standard): albedo colour sRGB, its texture, normal map, roughness, metallic, two-sided as the glTF
        // says; MASK and BLEND become alpha scissor 0.45 and two-sided.
        static Material CharacterMaterial(Material src, string mesh)
        {
            var d = new MapMaterialDef { Key = src != null ? src.name : mesh };
            Texture2D albedo = null, normal = null;
            float roughness = 1f;
            if (src != null)
            {
                if (src.HasProperty("baseColorFactor"))
                {
                    // glTFast stores the glTF factor's sRGB (baseColorLinear.gamma): Godot's albedo_color (linear_to_srgb)
                    Vector4 c = src.GetVector("baseColorFactor");
                    d.Albedo = new Color(c.x, c.y, c.z, c.w);
                }
                if (src.HasProperty("baseColorTexture"))
                    albedo = src.GetTexture("baseColorTexture") as Texture2D;
                if (src.HasProperty("normalTexture"))
                    normal = src.GetTexture("normalTexture") as Texture2D;
                if (normal != null && src.HasProperty("normalTexture_scale"))
                    d.NormalScale = src.GetFloat("normalTexture_scale");
                if (src.HasProperty("metallicFactor"))
                    d.Metallic = src.GetFloat("metallicFactor");
                if (src.HasProperty("roughnessFactor"))
                    roughness = src.GetFloat("roughnessFactor");
                // A gun's GLB says in a second picture which of its parts are metal and how rough they are. The map's shader reads
                // none, and all of the gun was bare metal, which no light of a match reaches but the sun's highlight: a black shape.
                if (src.HasProperty("metallicRoughnessTexture") && src.GetTexture("metallicRoughnessTexture") != null)
                {
                    d.Metallic *= GUN_METALLIC;
                    roughness *= GUN_ROUGHNESS;
                }
                d.CullMode = TwoSided(src) ? 2 : 0;      // doubleSided: cull_mode disabled
                if (Scissored(src))
                {
                    d.Transparency = 2;
                    d.AlphaScissor = 0.45f;
                    d.CullMode = 2;
                }
            }
            d.Roughness = roughness;
            return MapMaterials.Standard(d, albedo, normal, true);
        }

        // ------------------------------------------------------------------ bundles

        /// <summary>bundle_info(id).id: a known bundle's id, else ROOKIE's ("default").</summary>
        public static string BundleId(string id) => CharacterBundles.Id(id);

        /// <summary>
        /// apply_bundle(): wears a bundle: its own body (bundle_body.gd, BundleBody.key_of: NIGHT ALPHA and the three
        /// bodies after it; none while BodiesEnabled is false) when it has one that loads, else its outfit of
        /// character.glb (every body mesh on and every outfit mesh off, then the bundle's meshes on and the body parts it
        /// encloses off; a bundle without an entry in the manifest wears ROOKIE's).
        /// </summary>
        public void ApplyBundle(string bundleId)
        {
            bundleId = BundleId(bundleId);
            Bundle = bundleId;
            SetupPagePose();
            if (body == null)
                return;
            string key = BodyOf(bundleId);
            if ((key.Length > 0 || bodyLook != null) && WearBody(key))
                return;
            glow = GlowWanted();                        // (_apply_skins: _glow)
            Wear(OutfitLook(bundleId));
        }

        /// <summary>Whether the bundle worn shows a mesh (by its glTF node name; a body's is Char_ and its key).</summary>
        public bool Shows(string mesh) => look != null && look.Pieces.Contains(mesh);

        /// <summary>The model's renderers: the one that draws what it wears.</summary>
        public IReadOnlyList<Renderer> Renderers => renderers;

        /// <summary>visible = on (player.gd _update_fade: hidden in the scope and with the camera at the head).</summary>
        public void SetVisible(bool on)
        {
            if (Visible == on)
                return;
            Visible = on;
            if (body != null)
                body.enabled = on;
            ShowAttachments();
        }

        // the manifest's entry of a bundle (bundle_def), null when it has none
        static BundleDef Def(string bundleId)
        {
            if (bundleDefs == null)
                bundleDefs = LoadManifest();
            return bundleDefs.TryGetValue(bundleId, out BundleDef d) ? d : null;
        }

        static Dictionary<string, BundleDef> LoadManifest()
        {
            var defs = new Dictionary<string, BundleDef>(StringComparer.Ordinal);
            var text = Resources.Load<TextAsset>(ManifestPath);
            if (text == null)
                return defs;
            if (!(GodotJson.ParseString(text.text) is GDict man) || !(man.Get("bundles") is List<object> list))
                return defs;
            Names("meshes", pieces);
            Names("textures", pictures);
            foreach (object o in list)
            {
                if (!(o is GDict b))
                    continue;
                var d = new BundleDef();
                if (b.Get("meshes") is List<object> meshes)
                    foreach (object m in meshes)
                        d.Meshes.Add(GV.Str(m));
                if (b.Get("hide") is List<object> hide)
                    foreach (object m in hide)
                        d.Hide.Add(GV.Str(m));
                defs[GV.Str(b.Get("id", ""))] = d;
            }
            return defs;

            void Names(string key, List<string> to)
            {
                to.Clear();
                if (man.Get(key) is List<object> entries)
                    foreach (object o in entries)
                        if (o is GDict e)
                            to.Add(GV.Str(e.Get("name", "")));
            }
        }

        // ------------------------------------------------------------------ the per-tick API (fighter.gd's calls)

        /// <summary>
        /// fighter.gd at the end of _physics_process: model.sprint, model.aiming, then update_locomotion(v, stance,
        /// on_floor, delta) with v the local velocity (m/s, x right, y forward: CharacterGait.LocalVelocity).
        /// </summary>
        public void Tick(GVec2 v, MotionStance stance, bool onFloor, bool sprint, bool aiming, double delta)
        {
            double now = Now();
            // (update_locomotion's start: a swap's gun at the lowest point of its clip)
            if (Locomotion.TakeDueEquip(now, out string due))
                EquipWeapon(due);
            Locomotion.Sprint = sprint;
            Locomotion.Aiming = aiming;
            Locomotion.StridePhase = StridePhase();
            emoteStands = stance == MotionStance.Stand;
            v = AsDrawn(v, delta, out double yaw);
            Locomotion.UpdateLocomotion(v, stance, onFloor, delta, now, yaw);
            if (!Locomotion.Dead && weapon != null && Locomotion.HasWeapon)
                weaponShown = Locomotion.GunShown();         // weapon_node.visible
        }

        /// <summary>update_locomotion() (ICharacterModel's form).</summary>
        public void UpdateLocomotion(Vector2 v, int stance, bool onFloor, float delta) =>
            Tick(new GVec2(v.x, v.y), (MotionStance)stance, onFloor, Locomotion.Sprint, Locomotion.Aiming, delta);

        /// <summary>on_jump(): the take-off.</summary>
        public void OnJump()
        {
            EndEmote();
            Locomotion.OnJump();
        }

        /// <summary>on_fire(): the gun up along the aim and a kick, the man's (his chest's) and the gun's own (StartKick).</summary>
        public void OnFire()
        {
            EndEmote();
            Locomotion.OnFire(firedAt = Now());
            wallWait = 0;                                       // (up with it now, wall or none)
            StartKick();
            TellShot(false);
        }

        /// <summary>raise_gun().</summary>
        public void RaiseGun()
        {
            EndEmote();
            Locomotion.RaiseGun(Now());
        }

        /// <summary>gun_up().</summary>
        public bool GunUp() => Locomotion.GunUp(Now());

        /// <summary>standing_up(): prone_up playing.</summary>
        public bool StandingUp() => Locomotion.StandingUp(Now());

        /// <summary>land_dip().</summary>
        public float LandDip() => (float)Locomotion.LandDip();

        // _stride_phase(): 0..1, which fist leads (0 = the left one), read from the feet along the model's forward
        double StridePhase()
        {
            if (footL == null || footR == null)
                return 0.5;
            float d = Vector3.Dot(footL.position - footR.position, Stands * Vector3.forward);
            return Math.Min(Math.Max(0.5 + d / 1.1, 0.0), 1.0);     // the long run stride spreads the feet up to ~0.55 m
        }

        // global_rotation.y (Godot radians) of the model
        double GodotYaw() => -transform.eulerAngles.y * Mathf.Deg2Rad;

        // Time.get_ticks_msec() / 1000.0: the fighters' clock too, one for both as in Godot (tests hold it)
        internal static double Now() => FighterBase.Clock();

        // ------------------------------------------------------------------ the frame

        // The AnimationTree's process (idle, each frame, after the frame's physics ticks).
        void Update()
        {
            Animate(Time.deltaTime);
        }

        /// <summary>One frame of the tree (`delta` s), its times and weights handed to the graph.</summary>
        public void Animate(float delta)
        {
            if (animator == null)
                return;
            skeletonDelta += delta;
            if (!graph.IsValid())
                BuildGraph();
            if (Locomotion.TreeActive)
            {
                CharacterAnimTree tree = Locomotion.Tree;
                tree.Process(delta);
                for (int c = 0; c < CharacterAnimTree.ClipCount; c++)
                {
                    int layer = CharacterAnimTree.ClipLayer[c];
                    mixers[layer].SetInputWeight(clipInput[c], tree.ClipWeight(c));
                    double t = tree.ClipTime(c);
                    if (!tree.Loops(c))
                        t = Math.Min(t, Math.Max(0.0, tree.ClipLength(c) - EndGap));
                    clipPlayables[c].SetTime(t);
                }
                // (his hands load the gun: CharacterModel.Reload.cs; and while he stands, the carry's arms are the stand's own,
                // so that their layer rests: a clip less to sample for each man who stands)
                bool stands = tree.ClipWeight(CharacterAnimTree.Idle) > 0.9999f;
                for (int l = 1; l < CharacterAnimTree.LayerCount; l++)
                    layerMixer.SetInputWeight(l, l == CharacterAnimTree.LayerReload || (stands && l == CharacterAnimTree.LayerCarry) ? 0f : tree.LayerWeight(l));
            }
            // the model's _process (the lobby's idle), then the AnimationPlayer's (Godot processes a parent first)
            if (Playback.InLobby)
            {
                Playback.ProcessLobby(delta, Pcg32.Global, CharacterBundles.HasAura(Bundle));
                Twist = Playback.Look;                         // aim_mod.twist = _look
            }
            Playback.Process(delta);
            for (int c = 0; c < CharacterClips.ClipCount; c++)
            {
                playbackMixer.SetInputWeight(c, Playback.Weight(c));
                double t = Playback.Time(c);
                if (!Playback.Loops(c))
                    t = Math.Min(t, Math.Max(0.0, Playback.ClipLength(c) - EndGap));
                playbackClips[c].SetTime(t);
            }
            layerMixer.SetInputWeight(PlaybackLayer, Playback.Enabled ? 1f : 0f);
        }

        // After the Animator posed the bones (and after the fighters drew the model this frame): the far fighter's mesh, the
        // skeleton's update.
        void LateUpdate()
        {
            UpdateDetail();
            if (graph.IsValid())
                UpdateSkeleton();
        }

        /// <summary>
        /// Godot's skeleton update on the pose the Animator gave the bones: the toes of the base clips, the weight of a man
        /// who moves (CharacterModel.Weight.cs), then the modifiers in their order (the aim and look bend, a body's fit, both
        /// hands on the gun; on a page our own people's shoulders, CharacterModel.PagePose.cs), the gun placed on the modified
        /// pose (skeleton_updated); bone_position() reads the pose from before the modifiers
        /// (Godot puts it back after its update). Then the holster on the back, as update_locomotion places it.
        /// LateUpdate runs it; a test in the editor calls it after it evaluated the graph.
        /// </summary>
        public void UpdateSkeleton()
        {
            FixToes();
            OverLastThrow();
            LieOnFloor();
            CarryWeight();
            if (falling)
                FallDown(poseDelta);
            else
                KeepOffFloor();
            CachePose();
            inPass = true;
            AimSpine();
            LookHead();
            if (bodyLook != null)
                FitBody(Time.deltaTime);
            KickFrame();
            HoldGun();
            if (!falling)
            {
                HealHands();
                KeepElbows();
                ArmsOffFloor();
            }
            if (onPage)
                DrawEmote();
            if (ShouldersIn > 0f)
                PagePose();
            OnSkeletonUpdated();
            inPass = false;
            if (Locomotion.TreeActive || falling)
                PlaceHolster();
            TakeOutKit();
            HandgunInHand();
            ShowAttachments();
            Posed?.Invoke();                // [sp-zones] the fighter's hit zones go on this pose (fighter.gd _process)
            if (!onPage)
                DrawEmote();                // (a picture over it: CharacterModel.Emote.cs)
        }

        /// <summary>
        /// [sp-zones] After each skeleton update (UpdateSkeleton: the clips' pose cached, bone_position() reads it): the
        /// fighter puts its hit zones on the bones, as fighter.gd _process calls _update_hitboxes() each frame.
        /// </summary>
        public event Action Posed;

        /// <summary>The graph, evaluated now (a test in the editor, where the Animator does not run).</summary>
        public void EvaluateGraph()
        {
            if (graph.IsValid())
                graph.Evaluate();
        }

        /// <summary>
        /// _fix_base_toes, on the pose: the base clips bend the toes the wrong way (each ball bone's rotation off its rest
        /// about the bone's own X, mirrored). Godot flips those clips' keys once; here the posed ball bones are flipped by
        /// the share those clips have in the base (all of it in the stand's and the crouch's spaces).
        /// </summary>
        public void FixToes()
        {
            float share = 0f;
            if (Playback.Enabled)
            {
                // (the clips of character.glb among the AnimationPlayer's: Godot flips their toes too)
                share = Playback.Weight(CharacterClips.Death) + Playback.Weight(CharacterClips.Victory)
                    + Playback.Weight(CharacterClips.LobbyIdle) + Playback.Weight(CharacterClips.Idle);
            }
            else
            {
                CharacterAnimTree tree = Locomotion.Tree;
                foreach (int c in FlippedToes)
                    share += tree.ClipWeight(c);
            }
            if (share <= 0f)
                return;
            share = Math.Min(share, 1f);
            FlipToe(ballL, ballLRest, share);
            FlipToe(ballR, ballRRest, share);
        }

        static void FlipToe(Transform ball, Quaternion rest, float share)
        {
            if (ball == null)
                return;
            Quaternion q = ball.localRotation;
            Quaternion d = Quaternion.Inverse(rest) * q;
            Quaternion flipped = rest * new Quaternion(-d.x, d.y, d.z, d.w);
            ball.localRotation = share >= 1f ? flipped : Quaternion.Slerp(q, flipped, share);
        }

        // ------------------------------------------------------------------ the graph

        void BuildGraph()
        {
            Dictionary<string, AnimationClip> all = Clips();
            AvatarMask[] layerMasks = Masks(rootScene);
            CharacterAnimTree tree = Locomotion.Tree;
            graph = PlayableGraph.Create("CharacterModel");
            graph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);
            var output = AnimationPlayableOutput.Create(graph, "Character", animator);
            layerMixer = AnimationLayerMixerPlayable.Create(graph, CharacterAnimTree.LayerCount + 1);
            output.SetSourcePlayable(layerMixer);
            mixers = new AnimationMixerPlayable[CharacterAnimTree.LayerCount];
            var inputs = new int[CharacterAnimTree.LayerCount];
            for (int c = 0; c < CharacterAnimTree.ClipCount; c++)
                inputs[CharacterAnimTree.ClipLayer[c]]++;
            for (int l = 0; l < CharacterAnimTree.LayerCount; l++)
            {
                mixers[l] = AnimationMixerPlayable.Create(graph, inputs[l]);
                graph.Connect(mixers[l], 0, layerMixer, l);
                layerMixer.SetInputWeight(l, l == CharacterAnimTree.LayerBase ? 1f : 0f);
                if (l != CharacterAnimTree.LayerBase)
                    layerMixer.SetLayerMaskFromAvatarMask((uint)l, layerMasks[l]);
                inputs[l] = 0;
            }
            clipPlayables = new AnimationClipPlayable[CharacterAnimTree.ClipCount];
            all.TryGetValue("idle", out AnimationClip idle);
            for (int c = 0; c < CharacterAnimTree.ClipCount; c++)
            {
                // _anim_node: a clip the GLBs lack plays the idle
                if (!all.TryGetValue(CharacterAnimTree.Played(c), out AnimationClip clip))
                    clip = idle;
                AnimationClipPlayable p = AnimationClipPlayable.Create(graph, clip);
                p.SetApplyFootIK(false);
                p.SetApplyPlayableIK(false);
                p.SetSpeed(0.0);
                int layer = CharacterAnimTree.ClipLayer[c];
                clipInput[c] = inputs[layer]++;
                graph.Connect(p, 0, mixers[layer], clipInput[c]);
                clipPlayables[c] = p;
                if (clip != null)
                    tree.SetClipLength(c, clip.length);
            }
            // the AnimationPlayer's clips: the whole body, over the tree's (weight 1 while one plays)
            playbackMixer = AnimationMixerPlayable.Create(graph, CharacterClips.ClipCount);
            graph.Connect(playbackMixer, 0, layerMixer, PlaybackLayer);
            layerMixer.SetInputWeight(PlaybackLayer, 0f);
            playbackClips = new AnimationClipPlayable[CharacterClips.ClipCount];
            for (int c = 0; c < CharacterClips.ClipCount; c++)
            {
                if (!all.TryGetValue(CharacterClips.ClipNames[c], out AnimationClip clip))
                    clip = idle;
                AnimationClipPlayable p = AnimationClipPlayable.Create(graph, clip);
                p.SetApplyFootIK(false);
                p.SetApplyPlayableIK(false);
                p.SetSpeed(0.0);
                graph.Connect(p, 0, playbackMixer, c);
                playbackMixer.SetInputWeight(c, 0f);
                playbackClips[c] = p;
            }
            graph.Play();
        }

        void OnDestroy()
        {
            if (graph.IsValid())
                graph.Destroy();
            ForgetThinned();
            TakeOffBody();
        }

        /// <summary>Stops the graph and takes a body off (a test in the editor, where OnDestroy does not run).</summary>
        public void ReleaseGraph()
        {
            if (graph.IsValid())
                graph.Destroy();
            ForgetThinned();
            TakeOffBody();
        }

        // Every clip of the character's GLBs by name; the extra GLBs add the names character.glb lacks
        // (_merge_extra_animations).
        static Dictionary<string, AnimationClip> Clips()
        {
            if (clips != null)
                return clips;
            clips = new Dictionary<string, AnimationClip>(StringComparer.Ordinal);
            Add(GlbPath);
            foreach (string path in ExtraGlbPaths)
                Add(path);
            EmoteKeys();
            return clips;

            static void Add(string path)
            {
                FrameMarks.Set(FrameMarks.Asset);
                foreach (AnimationClip clip in Resources.LoadAll<AnimationClip>(path))
                    if (clip != null && !clips.ContainsKey(clip.name))
                        clips.Add(clip.name, clip);
            }
        }

        /// <summary>The clip of the character's GLBs with this name, or null.</summary>
        public static AnimationClip Clip(string clipName) => Clips().TryGetValue(clipName, out AnimationClip c) ? c : null;

        // Each layer's mask: every transform under the Animator listed, the filter's bones (CharacterAnimTree.LayerBones)
        // active, the rest not (the same rig for every model: made once).
        static AvatarMask[] Masks(Transform root)
        {
            if (masks != null)
                return masks;
            var paths = new List<string>();
            var names = new List<string>();
            Collect(root, "");
            masks = new AvatarMask[CharacterAnimTree.LayerCount];
            for (int l = 1; l < CharacterAnimTree.LayerCount; l++)
            {
                var on = new HashSet<string>(CharacterAnimTree.LayerBones(l), StringComparer.Ordinal);
                var m = new AvatarMask { name = "CharacterLayer" + l.ToString(System.Globalization.CultureInfo.InvariantCulture) };
                m.transformCount = paths.Count;
                for (int i = 0; i < paths.Count; i++)
                {
                    m.SetTransformPath(i, paths[i]);
                    m.SetTransformActive(i, on.Contains(names[i]));
                }
                masks[l] = m;
            }
            return masks;

            void Collect(Transform t, string path)
            {
                paths.Add(path);
                names.Add(t.name);
                for (int i = 0; i < t.childCount; i++)
                {
                    Transform c = t.GetChild(i);
                    Collect(c, path.Length == 0 ? c.name : path + "/" + c.name);
                }
            }
        }
    }
}
