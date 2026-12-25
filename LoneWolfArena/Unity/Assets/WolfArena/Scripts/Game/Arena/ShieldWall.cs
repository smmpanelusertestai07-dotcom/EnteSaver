// BackOut is Back::out of the Godot Engine 4.7.2's scene/animation/easing_equations.h (Robert Penner's Easing
// Functions): the ease of the wall's rise (its tween's TRANS_BACK, EASE_OUT), in single precision as the engine runs
// it. Ported from the Godot Engine; altered from the original: C#.
// Robert Penner's Easing Functions: Copyright (c) 2001 Robert Penner. Godot Engine: Copyright (c) 2014-present Godot
// Engine contributors (see AUTHORS.md); Copyright (c) 2007-2014 Juan Linietsky, Ariel Manzur. MIT licence (Expat):
// the copyright lines and the licence text go with the game (Assets/WolfArena/Licences.txt).
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using WolfArena.Core;
using WolfArena.Core.Rules.Motion;
using WolfArena.Game.World;

namespace WolfArena.Game
{
    /// <summary>
    /// The wall a fighter puts down, here a wall of sand bags: scripts/shield_wall.gd at the pin 19eeff1 (unity/arena STEP 2a),
    /// its rules, its size and its shape; what it is made of is the game's own (Tools/ported_from/own_look.txt). It blocks
    /// bullets, movement and line of sight until it breaks or its time is up: three box colliders along its curve on Layers.Shield
    /// (Godot's StaticBody3D on LAYER_SHIELD, collision mask 0), which the shots, the sight checks (MASK_SIGHT) and the
    /// camera's pull-in (Layers.CamMask) meet, and the same three boxes in the arena's MotionWorld (ShieldWallBoxes, on
    /// LayerShield), which the fighters' bodies meet as Godot's CharacterBody3D meets the StaticBody3D. A curved slab
    /// (ShieldWallMesh: lumpy faces, rounded ends), concave toward whoever put it down, drawn as filled jute bags one on the
    /// other (Resources/SandBags.shader, the picture Art/Textures/sandbags; solid; no shadow of its own, but the floor it stands
    /// on is dark round its foot as it is round the map's boxes: ShieldWallMesh.Foot).
    /// Place puts one down as fighter.gd deploy_shield and arena.gd's walls do (add_child, global_position, look_at; the
    /// spot, the fighter's walls and the net's walls come with the fighter, STEP 2c, and the online lanes). It rises
    /// over FORM_TIME (the mesh's height from FORM_FROM, TRANS_BACK, EASE_OUT), dusty while it comes up; TakeBullet and
    /// TakeExplosion wear MAX_HP down (a puff of dust; from half of it on sand runs out of the bags) and at 0 it breaks;
    /// after LIFETIME s it sinks into itself over its last 1.5 s. Gone (QueueFree: Object.Destroy at the end of the frame, as
    /// Godot's queue_free), it leaves the physics and the movement's boxes (OnDestroy). The "shield_walls" group is InPlay.
    /// The water and the dust it throws up and its torn bags are the effects' (Effects.ShieldForm and ShieldBreak, as
    /// _announce and _break call them: sp-fixnow); the sounds play through Services' IAudio. Numbers are GDScript's doubles;
    /// places are the wall's parent's space (Unity's; the arena's own: arena.gd's walls are its children).
    /// </summary>
    public sealed class ShieldWall : MonoBehaviour
    {
        public const double MAX_HP = 600.0;
        public const double LIFETIME = 45.0;

        /// <summary>SIZE: arc length, height, depth of the blocking volume (a Vector3: single precision).</summary>
        public static readonly GVec3 SIZE = ShieldWallBoxes.SIZE;

        /// <summary>m: the radius of the curve around the thrower (+Z side in Godot).</summary>
        public const double BEND = ShieldWallBoxes.BEND;

        /// <summary>m: the slab's thickness.</summary>
        public const double THICK = ShieldWallBoxes.THICK;

        /// <summary>m: the height of the lumps on the faces.</summary>
        public const double LUMP = 0.045;

        /// <summary>s: the wall comes up and sets. Quicker than the Godot game's 0.28, and it begins at half its height (FORM_FROM; his
        /// 0.04): who asked for cover sees it at once.</summary>
        public const double FORM_TIME = 0.12;

        /// <summary>Resources names of the wall's shaders (Scripts/Game/Arena/Resources/*.shader) and their own names.</summary>
        public const string BagShaderResource = "SandBags";
        public const string BagShaderName = "WolfArena/Sand Bags";
        public const string GhostShaderResource = "ShieldGhost";
        public const string GhostShaderName = "WolfArena/Shield Ghost";

        /// <summary>The bags' picture (made by Tools/art/make_pictures.py; ShieldWallMesh lays it on the slab).</summary>
        public const string BagTexture = "Art/Textures/sandbags";

        /// <summary>The mesh's height when the wall is put down (_ready: _visual.scale = (1, FORM_FROM, 1)).</summary>
        public const float FORM_FROM = 0.5f;

        static readonly int FlashId = Shader.PropertyToID("_Flash");
        static readonly int FadeId = Shader.PropertyToID("_Fade");
        static readonly int DamageId = Shader.PropertyToID("_Damage");
        static readonly List<ShieldWall> Group = new List<ShieldWall>();

        static Shader bagShader;
        static Shader ghostShader;
        static Texture2D bagTexture;
        static Material ghost;
        static Material warmUpBags;
        static Material foot;

        MotionWorld world;
        int[] boxes;                 // the wall's boxes in `world` (null once taken out)
        Material mat;                // _mat: this wall's own material
        double formElapsed;          // the form tween's time so far

        /// <summary>hp: what is left of MAX_HP.</summary>
        public double Hp { get; private set; } = MAX_HP;

        /// <summary>_life: the seconds left before it sinks and goes.</summary>
        public double Life { get; private set; } = LIFETIME;

        /// <summary>_form: 0 .. 1 through FORM_TIME (the bags are dusty while they come up).</summary>
        public double Form { get; private set; }

        /// <summary>_flash: a hit's dust on the bags, gone at 4 a second.</summary>
        public double Flash { get; private set; }

        /// <summary>is_queued_for_deletion(): it broke or its time is up, and it goes at the end of this frame.</summary>
        public bool Queued { get; private set; }

        /// <summary>_mat: the bags' material (its flash, fade and damage are this wall's).</summary>
        public Material Material => mat;

        /// <summary>_visual: the drawn slab (its height is the form tween's).</summary>
        public Transform Visual { get; private set; }

        /// <summary>The three box colliders on Layers.Shield, from the wall's -X end.</summary>
        public BoxCollider[] Shapes { get; private set; }

        /// <summary>The wall's boxes in the movement's MotionWorld (ShieldWallBoxes.Add's), or null once it left.</summary>
        public IReadOnlyList<int> MotionBoxes => boxes;

        /// <summary>
        /// get_tree().get_nodes_in_group("shield_walls"): the walls standing now, in the order they were put down (a grenade
        /// hurts those within its radius: grenade.gd, STEP 2c).
        /// </summary>
        public static IReadOnlyList<ShieldWall> InPlay
        {
            get
            {
                Group.RemoveAll(w => w == null);
                return Group;
            }
        }

        /// <summary>
        /// A wall put down under `parent` at `position` facing `forward` (both Unity space, the parent's own; forward flat:
        /// fighter.gd shield_spot flattens it), its boxes in `world` (the arena's MotionWorld, which is the same space in
        /// Godot's coordinates): ShieldWall.new(), add_child (_ready: its layer, its group, its three box shapes, the mesh
        /// at 0.04 of its height and the tween that raises it), global_position = position, look_at(position + forward,
        /// Vector3.UP); then _announce (call_deferred: once placed) plays its sound where it stands.
        /// </summary>
        public static ShieldWall Place(Transform parent, MotionWorld world, Vector3 position, Vector3 forward)
        {
            if (parent == null)
                throw new ArgumentNullException(nameof(parent));
            if (world == null)
                throw new ArgumentNullException(nameof(world));
            GVec3 at = GodotSpace.ToGodot(position);
            GVec3 fwd = GodotSpace.ToGodot(forward);
            // (a facing look_at refuses throws here, before anything is made)
            ShieldWallBoxes.LookAtBasis(at, fwd, out _, out _, out _, out float yaw);
            var go = new GameObject("ShieldWall") { layer = Layers.Shield };
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            go.transform.localRotation = Quaternion.Euler(0f, GodotSpace.YawToUnityDeg(yaw), 0f);
            var wall = go.AddComponent<ShieldWall>();
            wall.Ready(world, at, fwd);
            wall.Announce();
            FrameMarks.Set(FrameMarks.Wall);
            return wall;
        }

        // _ready, with the wall's place known: the group, the three box shapes on LAYER_SHIELD (and the movement's boxes,
        // where they stand), the mesh with a material of its own, cast no shadow, at 0.04 of its height to rise.
        void Ready(MotionWorld motionWorld, GVec3 at, GVec3 fwd)
        {
            world = motionWorld;
            Group.Add(this);
            // Three boxes along the curve keep hits on the visible faces.
            Shapes = new BoxCollider[ShieldWallBoxes.SHAPES];
            for (int k = 0; k < ShieldWallBoxes.SHAPES; k++)
            {
                ShieldWallBoxes.ShapeOf(k, out GVec3 local, out float turn, out GVec3 size);
                var shape = new GameObject("Shape" + k.ToString(System.Globalization.CultureInfo.InvariantCulture))
                    { layer = Layers.Shield };
                shape.transform.SetParent(transform, false);
                shape.transform.localPosition = GodotSpace.ToUnity(local);
                shape.transform.localRotation = Quaternion.Euler(0f, GodotSpace.YawToUnityDeg(turn), 0f);
                var box = shape.AddComponent<BoxCollider>();
                box.size = new Vector3(size.x, size.y, size.z);
                Shapes[k] = box;
            }
            boxes = ShieldWallBoxes.Add(world, at, fwd);
            // the slab: Godot's visual layer 1 (Layers' rule: World), lit by the sun, no shadow of its own
            var visual = new GameObject("Visual") { layer = Layers.World };
            visual.transform.SetParent(transform, false);
            visual.AddComponent<MeshFilter>().sharedMesh = ShieldWallMesh.Shared;
            var renderer = visual.AddComponent<MeshRenderer>();
            mat = BagMaterial();
            renderer.sharedMaterial = mat;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            Visual = visual.transform;
            Visual.localScale = new Vector3(1f, FORM_FROM, 1f);
            if (!OnAFloor())
                return;
            // the dark round its foot stays on the floor while the slab rises and sinks
            var under = new GameObject("Foot") { layer = Layers.World };
            under.transform.SetParent(transform, false);
            under.AddComponent<MeshFilter>().sharedMesh = ShieldWallMesh.Foot;
            var dark = under.AddComponent<MeshRenderer>();
            dark.sharedMaterial = FootMaterial();
            dark.shadowCastingMode = ShadowCastingMode.Off;
        }

        // Whether a floor is under the wall, at its middle and at both its ends: it goes down at the height of the thrower's feet
        // (FighterBase.ShieldSpot), so beyond the edge of a container's roof, or on a ramp, it hangs in the air. Asked once, as it
        // goes down.
        bool OnAFloor()
        {
            const float near = 0.06f;           // m over and under its own height
            for (int k = 0; k < Shapes.Length; k++)
            {
                // the middle one's middle, and the outer end of those beside it
                Vector3 at = Shapes[k].transform.TransformPoint(new Vector3((k - 1) * 0.5f * Shapes[k].size.x, 0f, 0f));
                at.y = transform.position.y + near;
                if (!Physics.Raycast(at, Vector3.down, near * 2f, 1 << Layers.World, QueryTriggerInteraction.Ignore))
                    return false;
            }
            return true;
        }

        // shield_wall.gd _announce: the water and the dust it throws up (Effects.shield_form(self, global_transform)) and the
        // deploy sound where the wall stands.
        void Announce()
        {
            Effects.ShieldForm(this, transform);
            if (Services.TryGet<IAudio>(out var audio))
                audio.PlayAt("shield_deploy", GodotSpace.ToGodot(transform.position), 0.0);
        }

        void Update()
        {
            Process(Time.deltaTime);
        }

        /// <summary>
        /// _process(delta) and the form tween's step (Godot's tween runs in the same frame with the same delta): the life
        /// runs down, the form up, a hit's flash fades; the bags show the flash (dust, all over them while they come up), the
        /// fade (its last 1.5 s: they sink) and the damage (their sand runs out); at the end of its life it goes (queue_free).
        /// </summary>
        public void Process(double delta)
        {
            Life -= delta;
            Form = Math.Min(Form + delta / FORM_TIME, 1.0);
            Flash = Math.Max(Flash - delta * 4.0, 0.0);
            mat.SetFloat(FlashId, (float)Math.Max(Flash, 1.0 - Form));
            mat.SetFloat(FadeId, (float)Clamp(Life / 1.5, 0.0, 1.0));
            mat.SetFloat(DamageId, (float)(1.0 - Hp / MAX_HP));
            formElapsed += delta;
            Visual.localScale = new Vector3(1f, FormScaleY(formElapsed), 1f);
            if (Life <= 0.0)
                QueueFree();
        }

        /// <summary>take_bullet(damage, from): a shot's damage; a puff of dust; at 0 HP it breaks (`from` is not used).</summary>
        public void TakeBullet(double damage, IFighterView from = null)
        {
            Hp -= damage;
            Flash = Math.Max(Flash, 0.55);
            if (Hp <= 0.0)
                Break();
        }

        /// <summary>take_explosion(damage): a grenade's (grenade.gd: 250 within its radius) wears it as a shot does.</summary>
        public void TakeExplosion(double damage) => TakeBullet(damage);

        // shield_wall.gd _break: once (a wall already going stays quiet): the effects' torn bags all along it
        // (Effects.shield_break(self, global_position)), the break sound where it stood, and it goes.
        void Break()
        {
            if (Queued)
                return;
            Effects.ShieldBreak(this, transform.position, transform.rotation);
            if (Services.TryGet<IAudio>(out var audio))
                audio.PlayAt("shield_break", GodotSpace.ToGodot(transform.position), 0.0);
            QueueFree();
        }

        /// <summary>
        /// queue_free(): the wall goes at the end of this frame (Object.Destroy: until then it still stands, collides and
        /// draws, as Godot's node does until the frame's end), and leaves the movement's boxes as it goes (OnDestroy). In
        /// the Editor outside play mode only Queued is set: the caller destroys it (EditMode tests; Unity sends no
        /// OnDestroy there).
        /// </summary>
        public void QueueFree()
        {
            if (Queued)
                return;
            Queued = true;
            if (Application.isPlaying)
                Destroy(gameObject);
        }

        void OnDestroy()
        {
            // the StaticBody3D leaves the physics space with the node: its boxes leave the movement's
            if (boxes != null)
            {
                foreach (int box in boxes)
                    world.RemoveBox(box);
                boxes = null;
            }
            Group.Remove(this);
            if (mat != null)
                Destroy(mat);
        }

        /// <summary>
        /// The mesh's height `elapsed` s after the wall was put down: the tween's value (PropertyTweener: interpolate_value
        /// from FORM_FROM by 1 - FORM_FROM, TRANS_BACK, EASE_OUT over FORM_TIME, its weight in the engine's single
        /// precision, the Vector3 lerp in single precision), 1 from FORM_TIME on (the tween's final value).
        /// </summary>
        public static float FormScaleY(double elapsed) => FormScaleY(elapsed, FORM_FROM, FORM_TIME);

        /// <summary>The same tween from `from` over `time` s (the tests hold it against the Godot game's own numbers).</summary>
        public static float FormScaleY(double elapsed, float from, double time)
        {
            if (elapsed >= time)
                return 1f;
            float w = BackOut((float)Math.Max(elapsed, 0.0), 0f, 1f, (float)time);
            return from + (1f - from) * w;
        }

        // Godot's easing_equations.h Back::out(t, b, c, d) in real_t (single precision).
        static float BackOut(float t, float b, float c, float d)
        {
            const float s = 1.70158f;
            t = t / d - 1f;
            return c * (t * t * ((s + 1f) * t + s) + 1f) + b;
        }

        // ------------------------------------------------------------------ the materials (shield_wall.gd's statics)

        /// <summary>The bags' shader; it throws when the build lost it (the walls would draw nothing).</summary>
        public static Shader BagShader => bagShader != null ? bagShader : bagShader = LoadShader(BagShaderResource);

        /// <summary>The ghost shader (the see-through preview of a wall in hand).</summary>
        public static Shader GhostShader => ghostShader != null ? ghostShader : ghostShader = LoadShader(GhostShaderResource);

        /// <summary>
        /// The bags (ice_material() in the Godot game): solid, in the colour of jute; its flash is dust on them, its fade lets
        /// the wall sink, its damage lets the sand run out from half of the wall's strength on. A new material each call
        /// (each wall's own), its flash at 1. On a map it is lit and shown as the map's surfaces are (its ambient, sun and
        /// fill, its fog and tone map: SandBags.shader); the greybox's ambient lights it where no map's look is on.
        /// </summary>
        public static Material BagMaterial()
        {
            if (bagTexture == null)
                bagTexture = Resources.Load<Texture2D>(BagTexture);
            if (bagTexture == null)
                throw new InvalidOperationException("WolfArena: the shield wall's picture Resources/" + BagTexture + " is not in this build");
            var m = new Material(BagShader) { name = "ShieldWall bags" };
            m.SetTexture("_BaseMap", bagTexture);
            m.SetFloat(FlashId, 1f);
            m.SetVector("_AmbientSky", Greybox.AmbientAbove);
            m.SetVector("_AmbientGround", Greybox.AmbientBelow);
            return m;
        }

        /// <summary>ghost_material(): the see-through preview of where a wall would stand (the player's wall in hand); one, shared.</summary>
        public static Material GhostMaterial()
        {
            if (ghost == null)
                ghost = new Material(GhostShader) { name = "ShieldWall ghost" };
            return ghost;
        }

        /// <summary>The dark on the floor round a wall's foot: the material of that round the map's boxes (MapMaterials "decals"); one, shared.</summary>
        public static Material FootMaterial()
        {
            if (foot == null)
            {
                MapMaterialDef decals = MapMaterials.Def("decals");
                foot = MapMaterials.Standard(decals, Resources.Load<Texture2D>(MapKit.TEX + decals.AlbedoTexture), null);
            }
            return foot;
        }

        /// <summary>
        /// warm_up_node(): a wall mesh for the effects' shader warm-up (no collision, no sound): the mesh in the bags'
        /// material, and under it the mesh in the ghost material, under `parent`. The bags' material is one kept for the
        /// warm-up (its look is not this wall's): the caller destroys only the node.
        /// </summary>
        public static GameObject WarmUpNode(Transform parent)
        {
            if (warmUpBags == null)
                warmUpBags = BagMaterial();
            var mi = NewMeshNode("ShieldWallWarmUp", parent, warmUpBags);
            NewMeshNode("Ghost", mi.transform, GhostMaterial());
            return mi;
        }

        static GameObject NewMeshNode(string name, Transform parent, Material material)
        {
            var go = new GameObject(name);
            if (parent != null)
                go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = ShieldWallMesh.Shared;
            go.AddComponent<MeshRenderer>().sharedMaterial = material;
            return go;
        }

        static Shader LoadShader(string resource)
        {
            var shader = Resources.Load<Shader>(resource);
            if (shader == null)
                throw new InvalidOperationException("WolfArena: the shield wall's shader Resources/" + resource
                    + ".shader is not in this build");
            return shader;
        }

        static double Clamp(double v, double min, double max) => v < min ? min : v > max ? max : v;
    }
}
