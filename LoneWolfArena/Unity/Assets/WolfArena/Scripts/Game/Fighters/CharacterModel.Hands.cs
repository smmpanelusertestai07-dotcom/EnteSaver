// Chars lane: character_model.gd's hands, its skeleton modifiers and the clips outside its tree, on the Unity rig.
// The bones by role (BONE_CANDIDATES, bone_position, head_up); aim_spine_modifier.gd (the chest bends with the aim's pitch
// and the recoil's kick about the model's right, and turns with the look round about the world's up) as Godot's skeleton
// update runs it, in world space: Godot's turns about an axis it names (the model's right, the world's up) turn the other
// way round in Unity's mirrored space, its turns about an axis it gets from a cross product the same way (the cross product
// mirrors too). gun_hold_ik.gd's measures of the hands (the firing hand's knuckles on the pistol grip, the support palm on
// the gun's LeftHand marker); where the gun is and how the arms reach it is the game's own (CharacterModel.Moves.cs). The
// gun in the hands (equip_weapon: the gun models of Resources/Art/weapons, a gun still being made the AR, its Muzzle and
// LeftHand markers), placed after the hold; the gun on the back (_set_holster, _place_holster); the medkit in the left hand
// while healing (_build_kit); the actions (on_punch, play_reload, play_heal, play_swap, play_hit, play_throw) and the clips
// that take the body over (play_death, revive, play_victory, play_lobby). A gun model's frame in Unity is Godot's with Z
// turned (its GLB under the holder turned by GodotSpace.GlbTurn), a bone's Godot's with X turned (glTFast's mirror).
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
        /// <summary>Where the support hand holds a handgun whose model has the mark elsewhere (the revolver's, on its barrel).</summary>
        public static readonly Vector3 HANDGUN_MARK = new Vector3(-0.014f, -0.020f, -0.004f);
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
        bool outOfHand;                             // a handgun at his hip that his hand does not have (HandgunInHand)
        Vector3 muzzleLocal = new Vector3(0f, 0.04f, 0.55f);
        Vector3 supportLocal;
        bool supportOk;
        Vector3 holdPos;                            // hold_xf / hold_fresh
        Quaternion holdRot = Quaternion.identity;
        bool holdFresh;
        Transform holster;
        string holsterModel = "";
        bool holsterShown;
        GunShape holsterShape;
        Transform kit;
        bool kitShown;
        float kitSize = -1f;

        // the hands' measures from the rest pose (hand_frame), in each hand bone's own space
        Vector3 rKnuckles, lKnuckles, lPalm;
        Quaternion axesR = Quaternion.identity, axesL = Quaternion.identity;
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
        public bool WeaponShown => weapon != null && weaponShown && !outOfHand;
        public bool HolsterShown => holster != null && holsterShown;
        public bool KitShown => kit != null && kitShown;

        /// <summary>muzzle_local: the muzzle in the gun's frame (Unity's: the holder's local space).</summary>
        public Vector3 MuzzleLocal => muzzleLocal;

        /// <summary>support_local: the gun's LeftHand marker in its frame (Unity's), or null without one.</summary>
        public Vector3? SupportLocal => supportOk && weapon != null ? supportLocal : (Vector3?)null;

        // the gun model's frame in Unity from Godot's (Z turned)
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
                rKnuckles = HandFrame(roleBone[RHandR], roleBone[RIndexR], roleBone[RPinkyR], false, out Vector3 palm);
                axesR = Quaternion.Inverse(Quaternion.LookRotation(rKnuckles, palm));
                rMeasured = true;
            }
            SetupArms();
            if (roleBone[RHandL] != null && roleBone[RIndexL] != null && roleBone[RPinkyL] != null)
            {
                lKnuckles = HandFrame(roleBone[RHandL], roleBone[RIndexL], roleBone[RPinkyL], true, out lPalm);
                axesL = Quaternion.Inverse(Quaternion.LookRotation(lKnuckles, lPalm));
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
                TurnChain(SpineChain, null, BendAxis(), total);
            if (Math.Abs(twisted) >= 0.0001)
                TurnChain(TwistChain, TwistWeights, Vector3.up, twisted);
            FlinchSpine();
        }

        // (the drawn man's right: CharacterModel.Weight.cs, ComesRound)
        Vector3 BendAxis() => behind == 0f ? aimAxis : Quaternion.AngleAxis(behind, Vector3.up) * aimAxis;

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

        // ------------------------------------------------------------------ gun_hold_ik.gd's marks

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

        // ------------------------------------------------------------------ the gun's place

        /// <summary>_aim_basis(): the aim's frame, looking along the aim (the model's forward without one).</summary>
        public Quaternion AimRotation()
        {
            Vector3 dir = aimDir.normalized;
            if (dir.magnitude < 0.5f)
                dir = transform.forward;
            return Quaternion.LookRotation(dir, Mathf.Abs(dir.y) < 0.97f ? Vector3.up : -transform.forward);
        }

        // _on_skeleton_updated(): the gun where the hands' hold put it (or GunPose)
        void OnSkeletonUpdated()
        {
            if (weapon == null || roleBone[RHandR] == null || roleBone[RLowerR] == null)
                return;
            if (gunFalls)
            {
                PlaceParts();                       // (in one piece, whatever he did to it)
                return;
            }
            if (!holdFresh)
            {
                GunPose(out holdPos, out holdRot);
                if (kicked)
                    Kick(ref holdPos, ref holdRot);
            }
            holdFresh = false;
            weapon.SetPositionAndRotation(holdPos, holdRot);
            PlaceParts();
        }

        /// <summary>
        /// place_gun(): the gun goes up now (a shot this frame: it leaves from the muzzle at the shoulder, MuzzlePosition;
        /// the drawn gun is there within GunHold's way up).
        /// </summary>
        public void PlaceGun()
        {
            RaiseGun();
            if (roleBone[RHandR] != null)
                GunPose(out _, out _);
        }

        /// <summary>arms_up(): the gun is at the shoulder (not low, not on the way up).</summary>
        public bool ArmsUp() => Locomotion.ArmsUp();

        /// <summary>
        /// muzzle_position(): where shots leave from: the muzzle, or, with the gun low or on its way up, where the muzzle is
        /// with the gun at the shoulder. A shot's kick (CharacterModel.Kick.cs) does not move it.
        /// </summary>
        public Vector3 MuzzlePosition()
        {
            if (weapon != null && (behind != 0f || wallNear > 0f || EmoteShown || !Locomotion.ArmsUp()) && aimMuzzleOk)      // (behind: he comes round to his aim)
                return aimMuzzle;
            if (weapon != null)
                return StillMuzzle();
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
        /// gun on the back (a handgun: at the hip) while another is out. Cancels a swap still on its way.
        /// </summary>
        public void EquipWeapon(string modelName)
        {
            modelName = modelName ?? "";
            if (weapon != null)
            {
                Kill(weapon.gameObject);
                weapon = null;
            }
            if (BackModel.Length > 0)
                SetHolster(modelName != BackModel ? BackModel : "");
            else
                SetHolster(modelName.Length == 0 ? Locomotion.WeaponId : "");
            Locomotion.Equip(modelName);
            aimMuzzleOk = false;
            if (modelName.Length == 0)
                return;                             // (the hands come back from where the last gun was)
            shape = GunHold.ShapeOf(modelName);
            supportOk = false;
            overR.New = overL.New = true;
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
                    if (!shape.Stock && supportLocal.magnitude >= HANDGUN_NEAR)
                        supportLocal = GunFrame(HANDGUN_MARK);
                    supportOk = true;
                }
                SetParts(inst);
            }
            else
            {
                SetParts(null);
                FallbackGun(modelName);
            }
            Prepare(weapon, ShadowCastingMode.On);
            weaponShown = Locomotion.ShowWeapon && !Locomotion.Dead;
            outOfHand = !shape.Stock && Locomotion.Work.Stow > 0.0;     // (it waits at his hip: until the hand is there)
            ShowAttachments();
        }

        // He has no holster that would hold a handgun at his hip: it is seen while his hand has it, and never hangs there alone (while
        // the hand comes over from the gun it put on his back, or works at a heal). So near to its grip the middle of his fist has
        // it, and so far from it no more (m).
        const float HANDGUN_TAKEN = 0.07f, HANDGUN_LEFT = 0.12f;

        void HandgunInHand()
        {
            Transform hand = roleBone[RHandR];
            if (falling)
                return;                             // (one he did not have in his hand does not turn up as he falls)
            if (weapon == null || hand == null || shape.Stock || !rMeasured || !Locomotion.TreeActive || Locomotion.Work.Stow <= 0.0)
            {
                outOfHand = false;
                return;
            }
            float off = Vector3.Distance(hand.position + hand.rotation * rKnuckles, weapon.position + weapon.rotation * GunFrame(KNUCKLES));
            outOfHand = off > (outOfHand ? HANDGUN_TAKEN : HANDGUN_LEFT);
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
            holsterShape = GunHold.ShapeOf(modelName);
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

        // _place_holster(): flat on the back as it is drawn, the muzzle up over the left shoulder; a handgun at the right hip
        // (CarriedGun)
        void PlaceHolster()
        {
            if (holster == null)
                return;
            if (!falling)
                holsterShown = !Locomotion.Dead && Locomotion.WeaponId != holsterModel && Locomotion.ShowWeapon;
            CarriedAt(holsterShape, out Vector3 at, out Quaternion turned);
            holster.SetPositionAndRotation(at, turned);
        }

        // the kit is in the hand once the hand has left the gun
        void TakeOutKit()
        {
            if (kit == null || !kitShown)
                return;
            float size = Mathf.Max(0.02f, (float)GunWork.Smooth((Locomotion.HealAmount - 0.35) / 0.5));
            if (size != kitSize)
                kit.localScale = Vector3.one * (kitSize = size);
        }

        static GameObject GunGlb(string modelName)
        {
            if (!gunGlbs.TryGetValue(modelName, out GameObject g))
            {
                FrameMarks.Set(FrameMarks.Asset);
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
                OwnMaterials(r);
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
            Show(weapon, Visible && weaponShown && !outOfHand);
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
        public void OnPunch()
        {
            EndEmote();
            Locomotion.OnPunch(Now());
            TellShot(true);
        }

        /// <summary>play_reload(seconds): the gun loaded in its own way in the weapon's reload time.</summary>
        public void PlayReload(float seconds) => PlayReload(seconds, 1f);

        /// <summary>The same with rounds left in the magazine: done at `over` of its seconds, the bolt as it is.</summary>
        public void PlayReload(float seconds, float over)
        {
            EndEmote();
            Locomotion.PlayReload(seconds, Now(), over);
        }

        /// <summary>A reload is given up with nothing else in the hands (a knock-down): the gun goes on from where it is.</summary>
        public void StopReload() => Locomotion.StopReload();

        /// <summary>play_heal(on): the heal's loop on the upper body, the kit in the left hand, the gun on the back.</summary>
        public void PlayHeal(bool on)
        {
            Locomotion.PlayHeal(on, Now());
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
                FrameMarks.Set(FrameMarks.Asset);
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
        /// play_swap(model, seconds): the gun goes to the back and the new one comes from there, a handgun from the hip
        /// (seconds = the weapon's equip time; "" = the fists).
        /// </summary>
        public void PlaySwap(string modelName, float seconds)
        {
            EndEmote();
            if (Locomotion.PlaySwap(modelName, seconds, Now()))
                EquipWeapon(modelName);
        }

        /// <summary>play_hit(): a short flinch away from the shot (at most one each FLINCH_GAP s), both hands on the gun.</summary>
        public void PlayHit()
        {
            EndEmote();
            Vector3 way = ShotAtMe();
            Locomotion.PlayHit(Now(), way.z, way.x);
        }

        /// <summary>play_throw(): the throw on the right arm; the left hand keeps the gun before the chest.</summary>
        public void PlayThrow()
        {
            EndEmote();
            KeepLastThrow();
            Locomotion.PlayThrow(Now());
        }

        /// <summary>play_death(): the death clip over the body (a cut to its first frame), the gun, holster and kit gone.</summary>
        public void PlayDeath()
        {
            EndLobby();
            emote.Cut();
            bool fell = StartFall();
            Locomotion.Die();
            weaponShown = gunFalls;
            holsterShown &= fell;          // _holster_off
            kitShown = false;
            ShowAttachments();
            aimPitch = 0.0;
            if (!fell && Playback.Has(CharacterClips.Death))
                Playback.Play(CharacterClips.Death, 0.15);
        }

        /// <summary>revive(): on its feet again for the next round (undoes play_death and play_victory).</summary>
        public void Revive()
        {
            EndLobby();
            emote.Cut();
            EndFall();
            Locomotion.Revive(Now());
            Playback.Stop();
        }

        /// <summary>
        /// play_victory(clip): "victory" (the cheer, the match's end) or "victory_pose" (the results); the gun goes away.
        /// </summary>
        public void PlayVictory(string clip = "victory")
        {
            EndLobby();
            EndEmote();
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

        /// <summary>The player's thumb on him in the lobby (not in Godot): his head turns to `there`, a point in the world, at
        /// once, and then he makes one of his small acts (CharacterClips.Answer). Returns whether an act comes.</summary>
        public bool AnswerThumb(Vector3 there)
        {
            Vector3 way = there - transform.position;
            way.y = 0f;
            return Playback.Answer(way.sqrMagnitude < 1e-6f ? 0.0 : -Vector3.SignedAngle(transform.forward, way, Vector3.up) * Mathf.Deg2Rad);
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
