// Chars lane: character_model.gd's hands, its skeleton modifiers and the clips outside its tree, on the Unity rig.
// The bones by role (BONE_CANDIDATES, bone_position, head_up); aim_spine_modifier.gd (the chest bends with the aim's pitch
// and the recoil's kick about the model's right, and turns with the look round about the world's up) and
// gun_hold_ik.gd (both hands on the gun: the firing hand's knuckles on the pistol grip, the support palm on the gun's
// LeftHand marker, each arm two bones in closed form) as Godot's skeleton update runs them, in world space: Godot's
// turns about an axis it names (the model's right, the world's up) turn the other way round in Unity's mirrored space,
// its turns about an axis it gets from a cross product the same way (the cross product mirrors too). The gun in the
// hands (equip_weapon: the gun models of Resources/Art/weapons, a gun still being made the AR, its Muzzle and LeftHand
// markers), placed along the aim at the firing hand's grip or eased onto the hand that carries it (gun_pose,
// _on_skeleton_updated); the gun on the back (_set_holster, _place_holster); the medkit in the left hand while healing
// (_build_kit); the actions (on_punch, play_reload, play_heal, play_swap, play_hit, play_throw) and the clips that take
// the body over (play_death, revive, play_victory, play_lobby). A gun model's frame in Unity is Godot's with Z turned
// (its GLB under the holder turned by GodotSpace.GlbTurn), a bone's Godot's with X turned (glTFast's mirror).
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using WolfArena.Core;
using WolfArena.Core.Rules.Character;
using WolfArena.Game.World;

namespace WolfArena.Game
{
    public sealed partial class CharacterModel
    {
        /// <summary>The gun models (Resources): main's assets/props/weapon_*.glb, each named by its weapon's "model".</summary>
        public const string WeaponsPath = "Art/weapons/";

        /// <summary>A gun model still being made falls back to the AR's (equip_weapon).</summary>
        public const string FallbackGunModel = "weapon_ar";

        public const string KitPath = "Art/props/medkit";

        /// <summary>KIT_OFFSET, KIT_SCALE: the medkit in the left hand bone's space (Godot's).</summary>
        public static readonly Vector3 KIT_OFFSET = new Vector3(0.025f, 0.06f, 0f);
        public static readonly Vector3 KIT_SCALE = new Vector3(0.42f, 0.22f, 0.42f);

        // ------------------------------------------------------------------ gun_hold_ik.gd's measures (Godot's gun frame)

        /// <summary>Where the firing hand's knuckles go, in the gun's frame (Godot's: +X right, +Y up, -Z the muzzle).</summary>
        public static readonly Vector3 KNUCKLES = new Vector3(0.013f, -0.015f, -0.025f);
        /// <summary>The support palm's surface lies this far from the LeftHand marker toward what it holds.</summary>
        public const float REACH = 0.028f;
        /// <summary>A handgun: LeftHand within this of the grip point.</summary>
        public const float HANDGUN_NEAR = 0.06f;
        public static readonly Vector3 HANDGUN_PALM = new Vector3(0.92f, 0.38f, 0f);
        public static readonly Vector3 HANDGUN_OUT = new Vector3(-0.022f, 0f, 0f);
        /// <summary>The palm's skin off the hand's middle plane, as a share of the wrist-to-knuckles length.</summary>
        public const float SKIN = 0.11f;

        // ------------------------------------------------------------------ the bones by role (BONE_CANDIDATES)

        const int RPelvis = 0, RSpine1 = 1, RSpine2 = 2, RSpine3 = 3, RNeck = 4, RHead = 5, RUpperL = 6, RLowerL = 7,
            RHandL = 8, RUpperR = 9, RLowerR = 10, RHandR = 11, RIndexL = 20, RPinkyL = 21, RIndexR = 22, RPinkyR = 23;
        const int RoleCount = 24;

        /// <summary>BONE_CANDIDATES' roles, in its order.</summary>
        public static readonly string[] RoleNames =
        {
            "pelvis", "spine1", "spine2", "spine3", "neck", "head", "upperarm_l", "lowerarm_l", "hand_l", "upperarm_r",
            "lowerarm_r", "hand_r", "thigh_l", "calf_l", "foot_l", "thigh_r", "calf_r", "foot_r", "ball_l", "ball_r",
            "index1_l", "pinky1_l", "index1_r", "pinky1_r",
        };

        static readonly string[][] RoleCandidates =
        {
            new[] { "pelvis", "Hips", "hips", "mixamorig:Hips", "root_pelvis" },
            new[] { "spine_01", "spine", "Spine", "spine01", "mixamorig:Spine" },
            new[] { "spine_02", "spine1", "Spine1", "spine02", "chest", "mixamorig:Spine1" },
            new[] { "spine_03", "spine2", "Spine2", "spine03", "upper_chest", "mixamorig:Spine2" },
            new[] { "neck_01", "neck", "Neck", "neck01", "mixamorig:Neck" },
            new[] { "head", "Head", "mixamorig:Head" },
            new[] { "upperarm_l", "upper_arm.L", "LeftArm", "mixamorig:LeftArm" },
            new[] { "lowerarm_l", "forearm.L", "LeftForeArm", "mixamorig:LeftForeArm" },
            new[] { "hand_l", "hand.L", "LeftHand", "mixamorig:LeftHand" },
            new[] { "upperarm_r", "upper_arm.R", "RightArm", "mixamorig:RightArm" },
            new[] { "lowerarm_r", "forearm.R", "RightForeArm", "mixamorig:RightForeArm" },
            new[] { "hand_r", "hand.R", "RightHand", "mixamorig:RightHand" },
            new[] { "thigh_l", "thigh.L", "LeftUpLeg", "mixamorig:LeftUpLeg" },
            new[] { "calf_l", "shin.L", "LeftLeg", "mixamorig:LeftLeg" },
            new[] { "foot_l", "foot.L", "LeftFoot", "mixamorig:LeftFoot" },
            new[] { "thigh_r", "thigh.R", "RightUpLeg", "mixamorig:RightUpLeg" },
            new[] { "calf_r", "shin.R", "RightLeg", "mixamorig:RightLeg" },
            new[] { "foot_r", "foot.R", "RightFoot", "mixamorig:RightFoot" },
            new[] { "ball_l", "toe.L", "LeftToeBase", "mixamorig:LeftToeBase" },
            new[] { "ball_r", "toe.R", "RightToeBase", "mixamorig:RightToeBase" },
            new[] { "index_01_l", "f_index.01.L", "LeftHandIndex1", "mixamorig:LeftHandIndex1" },
            new[] { "pinky_01_l", "f_pinky.01.L", "LeftHandPinky1", "mixamorig:LeftHandPinky1" },
            new[] { "index_01_r", "f_index.01.R", "RightHandIndex1", "mixamorig:RightHandIndex1" },
            new[] { "pinky_01_r", "f_pinky.01.R", "RightHandPinky1", "mixamorig:RightHandPinky1" },
        };

        // aim_mod's chains: the pitch over the spine (a third each), the look round mostly in the neck and the head
        static readonly int[] SpineChain = { RSpine1, RSpine2, RSpine3 };
        static readonly int[] TwistChain = { RSpine2, RSpine3, RNeck, RHead };
        static readonly double[] TwistWeights = { 0.15, 0.15, 0.3, 0.4 };

        readonly Transform[] roleBone = new Transform[RoleCount];
        // the pose before the modifiers, in the root scene's space (bone_position outside the skeleton's update)
        readonly Vector3[] posePos = new Vector3[RoleCount];
        readonly Quaternion[] poseRot = new Quaternion[RoleCount];
        bool poseCached, inPass;
        double spineShare = 1.0;

        // ------------------------------------------------------------------ aim_mod, the gun, the holster, the kit

        double aimPitch;                            // aim_mod.pitch
        Vector3 aimAxis = Vector3.right;            // aim_mod.axis_world
        Vector3 aimDir = Vector3.forward;           // _aim_dir (Godot's Vector3.FORWARD)

        /// <summary>aim_mod.twist: radians about the world's up (+ = to the character's left): the look round.</summary>
        public double Twist;

        /// <summary>back_model: the round's gun, on the back while another weapon (or the fists) is out (set_loadout).</summary>
        public string BackModel = "";

        Transform weapon;                           // weapon_node: the gun's holder (its grip point, along the aim)
        bool weaponShown;
        Vector3 muzzleLocal = new Vector3(0f, 0.04f, 0.55f);
        Vector3 supportLocal;
        bool supportOk;
        Vector3 holdPos;                            // hold_xf / hold_fresh
        Quaternion holdRot = Quaternion.identity;
        bool holdFresh;
        Vector3 handToGunPos;                       // _hand_to_gun / _hand_to_gun_ready
        Quaternion handToGunRot = Quaternion.identity;
        bool handToGunReady;
        Vector3 aimMuzzle;                          // _aim_muzzle / _aim_muzzle_ok
        bool aimMuzzleOk;
        Transform holster;
        string holsterModel = "";
        bool holsterShown;
        Transform kit;
        bool kitShown;

        // the hands' measures from the rest pose (hand_frame), in each hand bone's own space
        Vector3 rKnuckles, lKnuckles, lPalm;
        bool rMeasured, lMeasured;

        static readonly Dictionary<string, GameObject> gunGlbs = new Dictionary<string, GameObject>(StringComparer.Ordinal);
        static readonly Dictionary<Material, Material> glbMaterials = new Dictionary<Material, Material>();
        static Material fallbackGunMaterial;
        static GameObject kitGlb;
        static bool kitLoaded;

        /// <summary>After each run of the hands' hold, how far the knuckles and the palm stayed off their goals (m).</summary>
        public float HoldErrorRight { get; private set; }
        public float HoldErrorLeft { get; private set; }

        /// <summary>weapon_id: the gun model in the hands ("" = the fists).</summary>
        public string WeaponId => Locomotion.WeaponId;

        /// <summary>weapon_node: the gun in the hands (its grip point and the aim), null with the fists.</summary>
        public Transform Weapon => weapon;

        /// <summary>The gun on the back, or null.</summary>
        public Transform Holster => holster;

        /// <summary>The medkit in the left hand (built on the first heal), or null.</summary>
        public Transform Kit => kit;

        /// <summary>The gun in the hands, the gun on the back and the kit as shown (the model's own visibility aside).</summary>
        public bool WeaponShown => weapon != null && weaponShown;
        public bool HolsterShown => holster != null && holsterShown;
        public bool KitShown => kit != null && kitShown;

        /// <summary>muzzle_local: the muzzle in the gun's frame (Unity's: the holder's local space).</summary>
        public Vector3 MuzzleLocal => muzzleLocal;

        /// <summary>support_local: the gun's LeftHand marker in its frame (Unity's), or null without one.</summary>
        public Vector3? SupportLocal => supportOk ? supportLocal : (Vector3?)null;

        /// <summary>The model's hold on the gun: the gun model's frame from Godot's (Z turned).</summary>
        static Vector3 GunFrame(Vector3 godot) => new Vector3(godot.x, godot.y, -godot.z);

        // ------------------------------------------------------------------ setup

        // _map_bones (manifest.json has no bone_roles: the candidates), aim_mod's chains, GunHoldIK.setup
        void MapRoles()
        {
            for (int r = 0; r < RoleCount; r++)
            {
                foreach (string cand in RoleCandidates[r])
                {
                    Transform t = Bone(cand);
                    if (t != null)
                    {
                        roleBone[r] = t;
                        break;
                    }
                }
            }
            int n = 0;
            foreach (int r in SpineChain)
                if (roleBone[r] != null)
                    n++;
            spineShare = 1.0 / Math.Max(n, 1);
        }

        // GunHoldIK.hand_frame on the rest pose (the GLB's as instantiated): each hand's knuckles (the middle of the index
        // and little finger roots) and the support palm's normal, in the hand bone's space. (The cross products in
        // Unity's mirrored bone space take the other order.)
        void SetupHands()
        {
            if (roleBone[RHandR] != null && roleBone[RIndexR] != null && roleBone[RPinkyR] != null)
            {
                rKnuckles = HandFrame(roleBone[RHandR], roleBone[RIndexR], roleBone[RPinkyR], false, out _);
                rMeasured = true;
            }
            if (roleBone[RHandL] != null && roleBone[RIndexL] != null && roleBone[RPinkyL] != null)
            {
                lKnuckles = HandFrame(roleBone[RHandL], roleBone[RIndexL], roleBone[RPinkyL], true, out lPalm);
                lMeasured = true;
            }
        }

        static Vector3 HandFrame(Transform hand, Transform index1, Transform pinky1, bool left, out Vector3 normal)
        {
            Quaternion inv = Quaternion.Inverse(hand.rotation);
            Vector3 i = inv * (index1.position - hand.position);
            Vector3 p = inv * (pinky1.position - hand.position);
            Vector3 k = (i + p) * 0.5f;
            normal = (left ? Vector3.Cross(i - p, k) : Vector3.Cross(k, i - p)).normalized;
            return k;
        }

        // ------------------------------------------------------------------ anchors (hitboxes, camera)

        /// <summary>
        /// bone_position(role): where a bone of the rig is (a BONE_CANDIDATES role: "head", "spine3", "hand_r", ...;
        /// world space). Outside the skeleton's update it is the pose before the modifiers (Godot restores it after
        /// them): the clips' pose, as the hit zones and the holster read it. Without the bone, a metre over the model.
        /// </summary>
        public Vector3 BonePosition(string role)
        {
            int r = Array.IndexOf(RoleNames, role);
            if (r >= 0 && roleBone[r] != null)
                return RolePos(r);
            return transform.position + Vector3.up;
        }

        /// <summary>[sp-zones] A role's index in RoleNames (-1: none), for BonePosition(int).</summary>
        public static int RoleIndex(string role) => Array.IndexOf(RoleNames, role);

        /// <summary>
        /// [sp-zones] bone_position(role) by the role's RoleIndex: the fighters' hit zones read their bones each frame
        /// without looking the names up.
        /// </summary>
        public Vector3 BonePosition(int role) =>
            role >= 0 && role < RoleCount && roleBone[role] != null ? RolePos(role) : transform.position + Vector3.up;

        /// <summary>
        /// [sp-zones] Whether the clips have posed the bones (the skeleton's update ran once): from then on bone_position()
        /// reads the drawn pose, and the fighter's hit zones stand on it (FighterBase). Before it, the GLB's own pose.
        /// </summary>
        public bool HasPose => poseCached;

        /// <summary>head_up(): the way the top of the head points (the head hit zone's; matters when prone).</summary>
        public Vector3 HeadUp()
        {
            if (roleBone[RHead] == null)
                return Vector3.up;
            Vector3 up = (RoleRot(RHead) * Vector3.up).normalized;
            return up.magnitude > 0.5f ? up : Vector3.up;
        }

        Vector3 RolePos(int r) =>
            inPass || !poseCached ? roleBone[r].position : rootScene.position + rootScene.rotation * posePos[r];

        Quaternion RoleRot(int r) => inPass || !poseCached ? roleBone[r].rotation : rootScene.rotation * poseRot[r];

        // the role's place, or Godot's stand-in without the bone
        Vector3 RolePosOr(int r) => roleBone[r] != null ? RolePos(r) : transform.position + Vector3.up;

        // The pose the Animator gave (and the toes' fix), before the modifiers.
        void CachePose()
        {
            Quaternion inv = Quaternion.Inverse(rootScene.rotation);
            Vector3 o = rootScene.position;
            for (int r = 0; r < RoleCount; r++)
            {
                Transform b = roleBone[r];
                if (b == null)
                    continue;
                b.GetPositionAndRotation(out Vector3 p, out Quaternion q);
                posePos[r] = inv * (p - o);
                poseRot[r] = inv * q;
            }
            poseCached = true;
        }

        // ------------------------------------------------------------------ aim_spine_modifier.gd

        /// <summary>
        /// set_aim(pitch, aim_dir): the chest's bend (clamped to 1.1 rad up or down, about the model's right as it is
        /// now) and the way the gun points (Unity's world space).
        /// </summary>
        public void SetAim(float pitch, Vector3 dir)
        {
            aimDir = dir;
            aimPitch = Math.Min(Math.Max(pitch, -1.1), 1.1);
            aimAxis = transform.right;
        }

        /// <summary>aim_mod.pitch: the chest's bend set last (radians).</summary>
        public double AimPitch => aimPitch;

        /// <summary>
        /// fighter.gd aim_forward() and _set_model_aim's: the way a yaw and a pitch (Godot radians) point, in Unity's
        /// world space: -(Basis(UP, yaw) * Basis(RIGHT, pitch)).z.
        /// </summary>
        public static Vector3 AimForward(double yaw, double pitch)
        {
            double c = Math.Cos(pitch);
            return new Vector3((float)(-c * Math.Sin(yaw)), (float)Math.Sin(pitch), (float)(c * Math.Cos(yaw)));
        }

        // _process_modification: the pitch and the kick over the spine, then the look round
        void AimSpine()
        {
            double total = aimPitch * Locomotion.PitchScale + Locomotion.AimKick;
            if (Math.Abs(total) >= 0.0001)
                TurnChain(SpineChain, null, aimAxis, total);
            if (Math.Abs(Twist) >= 0.0001)
                TurnChain(TwistChain, TwistWeights, Vector3.up, Twist);
        }

        // _turn: each bone by angle x its weight about the axis (world), parent first (a child turns with its parent
        // already); an axis Godot names turns the other way round in Unity's mirrored space
        void TurnChain(int[] chain, double[] weights, Vector3 axis, double angle)
        {
            for (int i = 0; i < chain.Length; i++)
            {
                Transform b = roleBone[chain[i]];
                if (b == null)
                    continue;
                double w = weights != null ? weights[i] : spineShare;
                b.rotation = Quaternion.AngleAxis((float)(-angle * w * (180.0 / Math.PI)), axis) * b.rotation;
            }
        }

        // ------------------------------------------------------------------ gun_hold_ik.gd

        // _process_modification_with_delta: weight (update_locomotion eases it) puts both hands on the gun
        void HoldGun()
        {
            double weight = Locomotion.HoldWeight;
            if (weight <= 0.0 || roleBone[RHandR] == null || roleBone[RHandL] == null)
                return;
            GunPose(out Vector3 gp, out Quaternion gr);
            holdPos = gp;
            holdRot = gr;
            holdFresh = true;
            float w = Mathf.Clamp01((float)weight);
            // 1. The firing hand: its knuckles onto the grip, its turn as the clip has it.
            Transform ru = roleBone[RUpperR], rl = roleBone[RLowerR], rh = roleBone[RHandR];
            if (ru != null && rl != null && rMeasured)
            {
                rh.GetPositionAndRotation(out Vector3 hp, out Quaternion hq);
                Vector3 goal = gp + gr * GunFrame(KNUCKLES);
                Reach(ru, rl, rh, hp + (goal - (hp + hq * rKnuckles)) * w, hq);
                HoldErrorRight = w >= 1f ? Vector3.Distance(rh.position + rh.rotation * rKnuckles, goal) : 0f;
            }
            // 2. The support hand: the palm turned to what it holds, its surface on the mark.
            Transform lu = roleBone[RUpperL], ll = roleBone[RLowerL], lh = roleBone[RHandL];
            if (lu == null || ll == null || !supportOk || !lMeasured)
                return;
            lh.GetPositionAndRotation(out Vector3 lp, out Quaternion now);
            Vector3 face = (gr * PalmFace(supportLocal, muzzleLocal)).normalized;
            Quaternion turned = now;
            Vector3 nNow = (now * lPalm).normalized;
            if (Vector3.Dot(nNow, face) > -0.999f)
                turned = Quaternion.Slerp(now, Quaternion.FromToRotation(nNow, face) * now, w);
            Vector3 surface = PalmSurface();
            Vector3 on = gp + gr * PalmGoal(supportLocal, muzzleLocal);
            Vector3 wrist = on - turned * surface;
            Reach(lu, ll, lh, Vector3.Lerp(lp, wrist, w), turned);
            HoldErrorLeft = w >= 1f ? Vector3.Distance(lh.position + lh.rotation * surface, on) : 0f;
        }

        /// <summary>
        /// palm_face(mark, muzzle): which way the support palm faces in the gun's frame (Unity's) for a LeftHand mark: on
        /// a long gun from the mark toward the bore, on a handgun against the firing hand.
        /// </summary>
        public static Vector3 PalmFace(Vector3 mark, Vector3 muzzle)
        {
            if (mark.magnitude < HANDGUN_NEAR)
                return HANDGUN_PALM.normalized;
            var f = new Vector3(-mark.x, muzzle.y - mark.y, 0f);
            return f.magnitude > 0.001f ? f.normalized : Vector3.up;
        }

        /// <summary>palm_goal(mark, muzzle): where the support palm's surface goes in the gun's frame (Unity's).</summary>
        public static Vector3 PalmGoal(Vector3 mark, Vector3 muzzle)
        {
            if (mark.magnitude < HANDGUN_NEAR)
                return mark + HANDGUN_OUT;
            return mark + PalmFace(mark, muzzle) * REACH;
        }

        // palm_surface(): halfway to the knuckles, on the palm's skin, in the left hand bone's space
        Vector3 PalmSurface() => lKnuckles * 0.5f + lPalm * (lKnuckles.magnitude * SKIN);

        // _reach: the elbow bends so the shoulder-to-wrist distance is the reach to the goal, then the shoulder swings
        // the wrist onto it; the hand ends turned as `handRot` (world)
        static void Reach(Transform upper, Transform lower, Transform hand, Vector3 goal, Quaternion handRot)
        {
            Vector3 a = upper.position, b = lower.position, c = hand.position;
            float l1 = Vector3.Distance(a, b);
            float l2 = Vector3.Distance(b, c);
            if (l1 < 0.01f || l2 < 0.01f)
                return;
            float reach = Mathf.Clamp(Vector3.Distance(a, goal), Mathf.Abs(l1 - l2) + 0.002f, l1 + l2 - 0.002f);
            Vector3 u = (a - b) / l1;
            Vector3 v = (c - b) / l2;
            Vector3 axis = Vector3.Cross(u, v);
            if (axis.sqrMagnitude < 1e-8f)
            {
                // A straight arm: it bends with the elbow going down.
                axis = Vector3.Cross(u, Vector3.down);
                if (axis.sqrMagnitude < 1e-8f)
                    return;
            }
            float want = Mathf.Acos(Mathf.Clamp((l1 * l1 + l2 * l2 - reach * reach) / (2f * l1 * l2), -1f, 1f));
            TurnBone(lower, axis.normalized, want - AngleTo(u, v));
            Vector3 from = hand.position - a;
            Vector3 to = goal - a;
            Vector3 swing = Vector3.Cross(from, to);
            if (swing.sqrMagnitude > 1e-12f)
                TurnBone(upper, swing.normalized, AngleTo(from, to));
            hand.rotation = handRot;
        }

        // _turn: a bone about an axis (world, from a cross product) through its own origin
        static void TurnBone(Transform bone, Vector3 axis, float angle)
        {
            if (Mathf.Abs(angle) < 0.00001f)
                return;
            bone.rotation = Quaternion.AngleAxis(angle * Mathf.Rad2Deg, axis) * bone.rotation;
        }

        // the angle between two directions (radians), as GDScript's angle_to
        static float AngleTo(Vector3 a, Vector3 b) => Mathf.Atan2(Vector3.Cross(a, b).magnitude, Vector3.Dot(a, b));

        // ------------------------------------------------------------------ the gun's place

        /// <summary>
        /// gun_pose(): where the gun is for the skeleton's pose now: its grip point in the right hand, along the aim,
        /// eased onto the hand while it follows it (reload, heal, swap, the flinch, carried low, a sprint).
        /// </summary>
        public void GunPose(out Vector3 pos, out Quaternion rot)
        {
            Vector3 hand = RolePosOr(RHandR), fore = RolePosOr(RLowerR);
            Vector3 grip = hand + (hand - fore).normalized * 0.055f;
            Quaternion aimed = AimRotation();
            double follow = Locomotion.GunFollow;
            if (follow < 0.001 || !handToGunReady || roleBone[RHandR] == null)
            {
                pos = grip;
                rot = aimed;
                return;
            }
            Quaternion hr = RoleRot(RHandR);
            float f = Mathf.Clamp01((float)follow);
            pos = Vector3.Lerp(grip, hand + hr * handToGunPos, f);
            rot = Quaternion.Slerp(aimed, hr * handToGunRot, f);
        }

        /// <summary>_aim_basis(): the aim's frame, looking along the aim (the model's forward without one).</summary>
        public Quaternion AimRotation()
        {
            Vector3 dir = aimDir.normalized;
            if (dir.magnitude < 0.5f)
                dir = transform.forward;
            return Quaternion.LookRotation(dir, Mathf.Abs(dir.y) < 0.97f ? Vector3.up : -transform.forward);
        }

        // _on_skeleton_updated(): the gun where the hands' hold put it (or gun_pose); while the arms are up and the gun
        // does not follow the hand, how it sits in the hand and (standing) where its muzzle is
        void OnSkeletonUpdated()
        {
            if (weapon == null || roleBone[RHandR] == null || roleBone[RLowerR] == null)
                return;
            Vector3 p;
            Quaternion r;
            if (holdFresh)
            {
                p = holdPos;
                r = holdRot;
            }
            else
            {
                GunPose(out p, out r);
            }
            holdFresh = false;
            weapon.SetPositionAndRotation(p, r);
            if (Locomotion.GunFollow < 0.001 && Locomotion.ArmsUp())
            {
                Quaternion hand = RoleRot(RHandR);
                Quaternion inv = Quaternion.Inverse(hand);
                handToGunRot = inv * r;
                handToGunPos = inv * (p - RolePos(RHandR));
                handToGunReady = true;
                if (roleBone[RSpine3] != null && ((Locomotion.CrouchAmount < 0.01 && Locomotion.ProneAmount < 0.01) || !aimMuzzleOk))
                {
                    aimMuzzle = Quaternion.Inverse(r) * (p + r * muzzleLocal - RolePos(RSpine3));
                    aimMuzzleOk = true;
                }
            }
        }

        /// <summary>place_gun(): the gun up and at the hand along the aim now (a body turned to the crosshair this frame).</summary>
        public void PlaceGun()
        {
            RaiseGun();
            OnSkeletonUpdated();
        }

        /// <summary>arms_up(): the arms are in the aim pose (not carried, not pumping in a sprint, not on the way up).</summary>
        public bool ArmsUp() => Locomotion.ArmsUp();

        /// <summary>
        /// muzzle_position(): where shots leave from. While the gun is carried low (or pumps in a sprint) a shot leaves
        /// from where the muzzle is in the aim pose, not from the hip.
        /// </summary>
        public Vector3 MuzzlePosition()
        {
            if (!Locomotion.ArmsUp() && aimMuzzleOk)
                return RolePosOr(RSpine3) + AimRotation() * aimMuzzle;
            if (weapon != null)
                return weapon.position + weapon.rotation * muzzleLocal;
            if (roleBone[RHandR] != null)
                return RolePos(RHandR) + aimDir * 0.3f;
            return transform.position + Vector3.up * 1.4f;
        }

        // ------------------------------------------------------------------ weapons

        /// <summary>
        /// A weapon's "model" (weapons.gd): every gun's is "weapon_" and its id; the fists have none.
        /// </summary>
        public static string GunModel(string weaponId) =>
            string.IsNullOrEmpty(weaponId) || weaponId == "fists" ? "" : "weapon_" + weaponId;

        /// <summary>
        /// set_loadout's model part: the round's gun in the hands and, while another weapon is out, on the back
        /// (back_model).
        /// </summary>
        public void SetLoadout(string gunModel)
        {
            BackModel = gunModel ?? "";
            EquipWeapon(gunModel);
        }

        /// <summary>empty_hands(): nothing in the hands and nothing on the back (a pick round before its pick).</summary>
        public void EmptyHands()
        {
            EquipWeapon("");
            SetHolster("");
        }

        /// <summary>
        /// equip_weapon(model): the gun model in the hands ("" = the fists; a model not made yet the AR's), the round's
        /// gun on the back while another is out. Cancels a swap still on its way.
        /// </summary>
        public void EquipWeapon(string modelName)
        {
            modelName = modelName ?? "";
            if (weapon != null)
            {
                Kill(weapon.gameObject);
                weapon = null;
            }
            supportOk = false;
            if (BackModel.Length > 0)
                SetHolster(modelName != BackModel ? BackModel : "");
            else
                SetHolster(modelName.Length == 0 ? Locomotion.WeaponId : "");
            Locomotion.Equip(modelName);
            // (_hand_to_gun stays valid: every gun model's origin is its grip point)
            if (modelName.Length == 0)
                return;
            GameObject src = GunGlb(modelName) ?? GunGlb(FallbackGunModel);
            var holder = new GameObject("Weapon") { layer = Layers.Actors };
            holder.transform.SetParent(transform, false);
            weapon = holder.transform;
            if (src != null)
            {
                Transform inst = Instantiate(src, weapon, false).transform;
                inst.localPosition = Vector3.zero;
                inst.localRotation = GodotSpace.GlbTurn;
                Transform muzzle = Find(inst, "Muzzle");
                if (muzzle != null)
                    muzzleLocal = weapon.InverseTransformPoint(muzzle.position);
                Transform support = Find(inst, "LeftHand");
                if (support != null)
                {
                    supportLocal = weapon.InverseTransformPoint(support.position);
                    supportOk = true;
                }
            }
            else
            {
                FallbackGun(modelName);
            }
            Prepare(weapon, ShadowCastingMode.On);
            weaponShown = Locomotion.ShowWeapon && !Locomotion.Dead;
            ShowAttachments();
        }

        // _fallback_gun(): a dark box of the gun's length when no gun model loads
        void FallbackGun(string modelName)
        {
            float length = 0.85f;
            if (modelName == "weapon_sg" || modelName == "weapon_lever")
                length = 0.95f;
            else if (modelName == "weapon_pistol" || modelName == "weapon_sidearm")
                length = 0.22f;
            var body = new GameObject("Body") { layer = Layers.Actors };
            body.transform.SetParent(weapon, false);
            body.transform.localPosition = GunFrame(new Vector3(0f, 0.03f, -length * 0.4f));
            body.transform.localScale = new Vector3(0.06f, 0.1f, length);
            body.AddComponent<MeshFilter>().sharedMesh = Greybox.PrimitiveMesh(PrimitiveType.Cube);
            if (fallbackGunMaterial == null)
            {
                fallbackGunMaterial = MapMaterials.Standard(new MapMaterialDef
                {
                    Key = "fallback_gun", Albedo = new Color(0.12f, 0.12f, 0.14f), Metallic = 0.6f, Roughness = 0.4f,
                }, null, null, true);
            }
            body.AddComponent<MeshRenderer>().sharedMaterial = fallbackGunMaterial;
            muzzleLocal = GunFrame(new Vector3(0f, 0.04f, -length * 0.9f));
        }

        // _set_holster(model): the gun on the back (no shadow), "" for none
        void SetHolster(string modelName)
        {
            modelName = modelName ?? "";
            if (holster != null && modelName == holsterModel)
                return;
            holsterModel = modelName;
            if (holster != null)
            {
                Kill(holster.gameObject);
                holster = null;
            }
            if (modelName.Length == 0)
                return;
            GameObject src = GunGlb(modelName);
            if (src == null)
                return;
            var go = new GameObject("Holster") { layer = Layers.Actors };
            go.transform.SetParent(transform, false);
            holster = go.transform;
            Transform inst = Instantiate(src, holster, false).transform;
            inst.localPosition = Vector3.zero;
            inst.localRotation = GodotSpace.GlbTurn;
            Prepare(holster, ShadowCastingMode.Off);
            holsterShown = Locomotion.TreeActive;      // (placed with the tree's pose; a clip outside it hides it)
            ShowAttachments();
        }

        // _place_holster(): across the back, the muzzle up over a shoulder, the gun's top away from the back
        void PlaceHolster()
        {
            if (holster == null)
                return;
            holsterShown = !Locomotion.Dead && Locomotion.WeaponId != holsterModel && Locomotion.ShowWeapon;
            Vector3 fwd = transform.forward;
            Vector3 right = Vector3.Cross(Vector3.up, fwd).normalized;
            Vector3 z = -(Vector3.up * 0.75f - right * 0.66f).normalized;     // Godot's basis z (the muzzle along -z)
            Vector3 x = Vector3.Cross(fwd, z).normalized;
            Vector3 y = Vector3.Cross(x, z);
            holster.SetPositionAndRotation(RolePosOr(RSpine3) - fwd * 0.2f - Vector3.up * 0.05f, Quaternion.LookRotation(-z, y));
        }

        static GameObject GunGlb(string modelName)
        {
            if (!gunGlbs.TryGetValue(modelName, out GameObject g))
            {
                g = Resources.Load<GameObject>(WeaponsPath + modelName);
                gunGlbs[modelName] = g;
            }
            return g;
        }

        // _set_layers and the shadows of an attachment; its GLB materials on the map's shader as Godot imports them
        static void Prepare(Transform root, ShadowCastingMode shadows)
        {
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                t.gameObject.layer = Layers.Actors;
            foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true))
            {
                Material[] own = r.sharedMaterials;
                var made = new Material[own.Length];
                for (int i = 0; i < own.Length; i++)
                    made[i] = GlbMaterial(own[i]);
                r.sharedMaterials = made;
                r.shadowCastingMode = shadows;
            }
        }

        static Material GlbMaterial(Material src)
        {
            if (src == null)
                return null;
            if (!glbMaterials.TryGetValue(src, out Material m) || m == null)
            {
                m = CharacterMaterial(src, src.name);
                glbMaterials[src] = m;
            }
            return m;
        }

        static Transform Find(Transform t, string nodeName)
        {
            if (string.Equals(t.name, nodeName, StringComparison.Ordinal))
                return t;
            for (int i = 0; i < t.childCount; i++)
            {
                Transform found = Find(t.GetChild(i), nodeName);
                if (found != null)
                    return found;
            }
            return null;
        }

        static void Kill(GameObject go)
        {
            go.SetActive(false);
            if (Application.isPlaying)
                Destroy(go);
            else
                DestroyImmediate(go);
        }

        void ShowAttachments()
        {
            Show(weapon, Visible && weaponShown);
            Show(holster, Visible && holsterShown);
            Show(kit, Visible && kitShown);
        }

        static void Show(Transform t, bool on)
        {
            if (t != null && t.gameObject.activeSelf != on)
                t.gameObject.SetActive(on);
        }

        // ------------------------------------------------------------------ the actions (fighter.gd's calls)

        /// <summary>on_punch(): a jab, the right and left hand in turn.</summary>
        public void OnPunch() => Locomotion.OnPunch(Now());

        /// <summary>play_reload(seconds): the upper-body reload stretched to the weapon's reload time.</summary>
        public void PlayReload(float seconds) => Locomotion.PlayReload(seconds, Now());

        /// <summary>play_heal(on): the heal's loop on the upper body, the kit in the left hand.</summary>
        public void PlayHeal(bool on)
        {
            Locomotion.PlayHeal(on);
            if (on && kit == null && Clip("heal") != null)
                BuildKit();
            if (kit != null)
            {
                kitShown = on && !Locomotion.Dead;
                ShowAttachments();
            }
        }

        // _build_kit(): the medkit on the left hand bone (BoneAttachment3D), its long side along the fingers (the bone's
        // Y), the face with the cross out of the palm's back; no shadow
        void BuildKit()
        {
            if (!kitLoaded)
            {
                kitLoaded = true;
                kitGlb = Resources.Load<GameObject>(KitPath);
            }
            Transform hand = Bone("hand_l");
            if (kitGlb == null || hand == null)
                return;
            var att = new GameObject("KitHand") { layer = Layers.Actors };
            att.transform.SetParent(hand, false);
            Transform k = Instantiate(kitGlb, att.transform, false).transform;
            // Godot's Basis(Y, -X, Z) x KIT_SCALE at KIT_OFFSET, in the bone's mirrored space: a quarter turn back
            // about Z, the offset's X turned
            k.localPosition = new Vector3(-KIT_OFFSET.x, KIT_OFFSET.y, KIT_OFFSET.z);
            k.localRotation = Quaternion.AngleAxis(-90f, Vector3.forward);
            k.localScale = KIT_SCALE;
            kit = att.transform;
            Prepare(kit, ShadowCastingMode.Off);
        }

        /// <summary>
        /// play_swap(model, seconds): the gun dips and the new model appears at the lowest point of the clip (seconds =
        /// the weapon's equip time; "" = the fists).
        /// </summary>
        public void PlaySwap(string modelName, float seconds)
        {
            if (Locomotion.PlaySwap(modelName, seconds, Now()))
                EquipWeapon(modelName);
        }

        /// <summary>play_hit(): a short upper-body flinch (at most one each FLINCH_GAP s).</summary>
        public void PlayHit() => Locomotion.PlayHit(Now());

        /// <summary>play_throw(): the throw on the upper body; the gun is hidden for most of it.</summary>
        public void PlayThrow() => Locomotion.PlayThrow(Now());

        /// <summary>play_death(): the death clip over the body (a cut to its first frame), the gun, holster and kit gone.</summary>
        public void PlayDeath()
        {
            EndLobby();
            Locomotion.Die();
            weaponShown = false;
            holsterShown = false;          // _holster_off
            kitShown = false;
            ShowAttachments();
            aimPitch = 0.0;
            if (Playback.Has(CharacterClips.Death))
                Playback.Play(CharacterClips.Death, 0.15);
        }

        /// <summary>revive(): on its feet again for the next round (undoes play_death and play_victory).</summary>
        public void Revive()
        {
            EndLobby();
            Locomotion.Revive(Now());
            Playback.Stop();
        }

        /// <summary>
        /// play_victory(clip): "victory" (the cheer, the match's end) or "victory_pose" (the results); the gun goes away.
        /// </summary>
        public void PlayVictory(string clip = "victory")
        {
            EndLobby();
            weaponShown = false;
            Locomotion.ShowWeapon = false;
            holsterShown = false;
            ShowAttachments();
            aimPitch = 0.0;
            int c = CharacterClips.ClipOf(clip);
            if (c < 0 || !Playback.Has(c))
                c = CharacterClips.Victory;
            if (!Playback.Has(c))
                return;
            Locomotion.StopTree();
            Playback.Play(c, 0.25);
        }

        /// <summary>pose_choice: what the hero does in the lobby (STANCE, a gesture clip, or "" for a random gesture).</summary>
        public string PoseChoice
        {
            get => Playback.PoseChoice;
            set => Playback.PoseChoice = value ?? "";
        }

        /// <summary>has_aura(): the outfit worn has a lobby aura (NIGHT ALPHA).</summary>
        public bool HasAura() => CharacterBundles.HasAura(Bundle);

        /// <summary>
        /// play_lobby(cheer): the lobby's loop with gestures and looks round now and then (with `cheer` the victory
        /// cheer too, never with a lobby aura); no gun.
        /// </summary>
        public void PlayLobby(bool cheer = false)
        {
            Locomotion.ShowWeapon = false;
            weaponShown = false;
            holsterShown = false;
            ShowAttachments();
            Locomotion.StopTree();
            Playback.PlayLobby(cheer, Pcg32.Global);
        }

        // _end_lobby()
        void EndLobby()
        {
            if (!Playback.InLobby)
                return;
            Playback.EndLobby();
            Twist = 0.0;
        }
    }
}
