// The fighter's own movement over his clips, on the bones after the Animator has posed them: his gun in both hands, always
// (GunHold: low and ready across the chest, up at the shoulder, on the way between the two around its butt), and both
// arms bent to it in closed form, elbows down and out as arms bend. Not in the Godot game, which carried the gun at the
// thigh in one hand (Tools/ported_from/body.txt). World space, nothing allocated.
using UnityEngine;
using WolfArena.Core.Rules.Character;

namespace WolfArena.Game
{
    public sealed partial class CharacterModel
    {
        /// <summary>
        /// The hands' turn on a gun: the hand bones' rotation in the gun's frame, as the aim clip (idle) has them round a
        /// rifle (the support hand's palm then turns to what it holds: PalmFace).
        /// </summary>
        public static readonly Quaternion GripR = new Quaternion(0.3671f, -0.6075f, -0.6993f, 0.0842f);
        public static readonly Quaternion GripL = new Quaternion(0.0287f, 0.6992f, 0.6324f, -0.3323f);

        const float ArmFull = 0.985f;             // an arm is straight from this share of its length on
        const float ForearmTwist = 0.5f;          // how much of the hand's turn about the forearm the forearm takes

        // an arm as the rig has it at rest: its bones' lengths and which way they point and bend in their own space
        struct Arm
        {
            public bool Ok;
            public float Upper, Lower;
            public Quaternion UpperBase, LowerBase, HandRest;
        }

        Arm holdR, holdL;
        GunShape shape = GunHold.ShapeOf(FallbackGunModel);
        Vector3 aimMuzzle;                        // where the muzzle is with the gun at the shoulder, along the aim now
        bool aimMuzzleOk;

        /// <summary>The measures of the gun in the hands.</summary>
        public GunShape Shape => shape;

        // the rig's rest pose, as the GLB stands when it is made (SetupHands)
        void SetupArms()
        {
            holdR = RestArm(roleBone[RUpperR], roleBone[RLowerR], roleBone[RHandR]);
            holdL = RestArm(roleBone[RUpperL], roleBone[RLowerL], roleBone[RHandL]);
        }

        static Arm RestArm(Transform upper, Transform lower, Transform hand)
        {
            var arm = new Arm();
            if (upper == null || lower == null || hand == null)
                return arm;
            Vector3 u = lower.position - upper.position, l = hand.position - lower.position;
            Vector3 hinge = Vector3.Cross(u, l);
            arm.Upper = u.magnitude;
            arm.Lower = l.magnitude;
            if (arm.Upper < 0.01f || arm.Lower < 0.01f || hinge.sqrMagnitude < 1e-8f)
                return arm;
            arm.UpperBase = Quaternion.Inverse(Quaternion.LookRotation(u, hinge)) * upper.rotation;
            arm.LowerBase = Quaternion.Inverse(Quaternion.LookRotation(l, hinge)) * lower.rotation;
            arm.HandRest = Quaternion.Inverse(lower.rotation) * hand.rotation;
            arm.Ok = true;
            return arm;
        }

        /// <summary>
        /// Where the gun is for the body's pose now (the grip point and the way it points): low across the chest, at the
        /// shoulder along the aim, or on the way between the two round its butt; in the hand of a clip that needs both
        /// hands (a reload, a heal, a gun change).
        /// </summary>
        public void GunPose(out Vector3 pos, out Quaternion rot)
        {
            CharacterLocomotion loco = Locomotion;
            Vector3 shoulder = RolePosOr(RUpperR);
            Vector3 from = shape.Stock ? shoulder : (shoulder + RolePosOr(RUpperL)) * 0.5f;
            Vector3 butt = shape.Stock ? new Vector3(0f, shape.ButtY, -shape.ButtBack) : Vector3.zero;
            Quaternion aimed = AimRotation();
            Vector3 at = from + aimed * (shape.Stock
                ? new Vector3(GunHold.ShoulderX, GunHold.ShoulderY, GunHold.ShoulderZ)
                : new Vector3(GunHold.HandX, GunHold.HandY, GunHold.HandZ));
            aimMuzzle = at + aimed * (muzzleLocal - butt);
            aimMuzzleOk = true;
            rot = aimed;
            if (!loco.TreeActive && roleBone[RHandR] != null)
            {
                // (a clip outside the tree, the win's raised gun: in the hand along the forearm, pointing where he aims)
                Vector3 fist = RolePos(RHandR);
                pos = fist + (fist - RolePosOr(RLowerR)).normalized * 0.055f;
                return;
            }
            float raised = (float)loco.GunRaised;
            if (raised < 1f)
            {
                GunPlace p = loco.LowGun(shape.Stock);
                Quaternion body = rootScene.rotation * TrunkLean();
                Vector3 lowAt = from + body * new Vector3(p.X, p.Y, p.Z);
                Quaternion low = body * Quaternion.Euler(p.Down, -p.Left, p.Roll);
                at = Vector3.Lerp(lowAt, at, raised);
                rot = Quaternion.Slerp(low, aimed, raised);
            }
            pos = at - rot * butt;
            float follow = Mathf.Clamp01((float)loco.GunFollow);
            if (follow < 0.001f || roleBone[RHandR] == null)
                return;
            Quaternion hand = RoleRot(RHandR);
            Quaternion held = hand * Quaternion.Inverse(GripR);
            Vector3 heldAt = RolePos(RHandR) + hand * rKnuckles - held * GunFrame(KNUCKLES);
            pos = Vector3.Lerp(pos, heldAt, follow);
            rot = Quaternion.Slerp(rot, held, follow);
        }

        // The lowered gun stays at the chest of a man who leans: it goes along with this share of what his trunk (from the
        // hips to the middle between the shoulders) leans over what it does standing still (degrees).
        const float LeanAlong = 0.65f, TrunkStands = 11f, TrunkMost = 30f;

        Quaternion TrunkLean()
        {
            Vector3 up = Quaternion.Inverse(rootScene.rotation) * ((RolePosOr(RUpperR) + RolePosOr(RUpperL)) * 0.5f - RolePosOr(RPelvis));
            float lean = Mathf.Atan2(up.z, up.y) * Mathf.Rad2Deg - TrunkStands;
            return Quaternion.AngleAxis(Mathf.Clamp(lean, -TrunkMost, TrunkMost) * LeanAlong, Vector3.right);
        }

        // both hands on the gun, by the hold's weight (0 while a clip needs the hands)
        void HoldGun()
        {
            float w = Mathf.Clamp01((float)Locomotion.HoldWeight);
            if (w <= 0f || !holdR.Ok || !holdL.Ok || !rMeasured)
                return;
            GunPose(out Vector3 gp, out Quaternion gr);
            holdPos = gp;
            holdRot = gr;
            holdFresh = true;
            Quaternion body = rootScene.rotation;
            float raised = (float)Locomotion.GunRaised, prone = (float)Locomotion.ProneAmount;
            // the firing hand: its knuckles round the grip; a long stock takes the shoulder a little forward
            Quaternion hand = gr * GripR;
            Vector3 grip = gp + gr * GunFrame(KNUCKLES);
            Vector3 wrist = grip - hand * rKnuckles;
            Protract(roleBone[RUpperR], wrist, holdR, w);
            Vector3 pole = body * Vector3.Lerp(Vector3.Lerp(new Vector3(0.55f, -0.75f, -0.35f), new Vector3(0.42f, -0.9f, -0.05f), raised),
                new Vector3(0.9f, -0.35f, 0f), prone);
            ArmTo(roleBone[RUpperR], roleBone[RLowerR], roleBone[RHandR], holdR, wrist, hand, pole, w);
            HoldErrorRight = w >= 1f ? Vector3.Distance(roleBone[RHandR].position + roleBone[RHandR].rotation * rKnuckles, grip) : 0f;
            // the support hand: the palm turned to what it holds, its surface on the mark, nearer to the grip on a gun too
            // long for the arm
            if (!supportOk || !lMeasured)
                return;
            hand = gr * GripL;
            Vector3 face = gr * PalmFace(supportLocal, muzzleLocal);
            Vector3 now = hand * lPalm;
            if (Vector3.Dot(now, face) > -0.999f)
                hand = Quaternion.FromToRotation(now, face) * hand;
            Vector3 surface = hand * PalmSurface();
            Vector3 mark = gp + gr * PalmGoal(supportLocal, muzzleLocal);
            wrist = mark - surface;
            Protract(roleBone[RUpperL], wrist, holdL, w);
            if (shape.Stock)
            {
                float back = SlideBack(roleBone[RUpperL].position, wrist, gr * Vector3.forward, (holdL.Upper + holdL.Lower) * ArmFull);
                back = Mathf.Min(back, Mathf.Max(0f, supportLocal.z - shape.ForeNear));
                wrist -= gr * new Vector3(0f, 0f, back);
                mark -= gr * new Vector3(0f, 0f, back);
            }
            pole = body * Vector3.Lerp(Vector3.Lerp(new Vector3(-0.5f, -0.85f, -0.1f), new Vector3(-0.3f, -0.95f, 0f), raised),
                new Vector3(-0.85f, -0.45f, 0f), prone);
            ArmTo(roleBone[RUpperL], roleBone[RLowerL], roleBone[RHandL], holdL, wrist, hand, pole, w);
            HoldErrorLeft = w >= 1f ? Vector3.Distance(roleBone[RHandL].position + roleBone[RHandL].rotation * PalmSurface(), mark) : 0f;
        }

        // how far back along `axis` a point must go to be within `reach` of `from` (0 when it is)
        static float SlideBack(Vector3 from, Vector3 to, Vector3 axis, float reach)
        {
            Vector3 d = to - from;
            float c = d.sqrMagnitude - reach * reach;
            if (c <= 0f)
                return 0f;
            float b = Vector3.Dot(d, axis);
            float disc = b * b - c;
            return disc <= 0f ? Mathf.Max(0f, b) : Mathf.Max(0f, b - Mathf.Sqrt(disc));
        }

        // a hand farther out than its arm likes takes the shoulder with it (the collar bone turns, a few centimetres)
        const float ShoulderGives = 0.90f, ShoulderMax = 14f;
        static void Protract(Transform upper, Vector3 wrist, in Arm arm, float w)
        {
            Transform clavicle = upper.parent;
            if (clavicle == null)
                return;
            float reach = (arm.Upper + arm.Lower) * ShoulderGives;
            Vector3 s = upper.position;
            Vector3 d = wrist - s;
            float over = d.magnitude - reach;
            if (over <= 0f)
                return;
            Vector3 c = clavicle.position;
            Vector3 bone = s - c;
            Quaternion turn = Quaternion.FromToRotation(bone, bone + d.normalized * over);
            turn = Quaternion.RotateTowards(Quaternion.identity, turn, ShoulderMax * w);
            clavicle.rotation = turn * clavicle.rotation;
        }

        // an arm bent so that its hand is at `wrist` turned as `hand`, the elbow toward `pole`, by `w` of the way from the
        // clip's; the forearm takes a part of the hand's turn
        static void ArmTo(Transform upper, Transform lower, Transform end, in Arm arm, Vector3 wrist, Quaternion hand, Vector3 pole, float w)
        {
            Vector3 a = upper.position;
            Vector3 d = wrist - a;
            float far = d.magnitude;
            float dist = Mathf.Clamp(far, Mathf.Abs(arm.Upper - arm.Lower) + 0.01f, (arm.Upper + arm.Lower) * 0.999f);
            Vector3 dir = far > 1e-5f ? d / far : Vector3.forward;
            float along = (arm.Upper * arm.Upper + dist * dist - arm.Lower * arm.Lower) / (2f * dist);
            float side = Mathf.Sqrt(Mathf.Max(0f, arm.Upper * arm.Upper - along * along));
            Vector3 outward = pole - dir * Vector3.Dot(pole, dir);
            outward = outward.sqrMagnitude > 1e-8f ? outward.normalized : Vector3.Cross(dir, Vector3.right).normalized;
            Vector3 elbow = dir * along + outward * side;               // (off the shoulder)
            Vector3 u = elbow, l = dir * dist - elbow;
            Vector3 hinge = Vector3.Cross(u, l);
            if (hinge.sqrMagnitude < 1e-10f)
                hinge = Vector3.Cross(dir, outward);
            Quaternion uq = Quaternion.LookRotation(u, hinge) * arm.UpperBase;
            Quaternion lq = Quaternion.LookRotation(l, hinge) * arm.LowerBase;
            lq = Quaternion.AngleAxis(TwistAbout(hand * Quaternion.Inverse(lq * arm.HandRest), l) * ForearmTwist, l) * lq;
            if (w < 1f)
            {
                lower.GetPositionAndRotation(out _, out Quaternion lNow);
                Quaternion hNow = end.rotation;
                uq = Quaternion.Slerp(upper.rotation, uq, w);
                lq = Quaternion.Slerp(lNow, lq, w);
                hand = Quaternion.Slerp(hNow, hand, w);
            }
            upper.rotation = uq;
            lower.rotation = lq;
            end.rotation = hand;
        }

        // the turn of `q` about `axis`, in degrees (-180..180)
        static float TwistAbout(Quaternion q, Vector3 axis)
        {
            axis = axis.normalized;
            float along = q.x * axis.x + q.y * axis.y + q.z * axis.z;
            float deg = 2f * Mathf.Atan2(along, q.w) * Mathf.Rad2Deg;
            return deg > 180f ? deg - 360f : deg < -180f ? deg + 360f : deg;
        }
    }
}
