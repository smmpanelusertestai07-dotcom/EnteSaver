// The fighter's own movement over his clips, on the bones after the Animator has posed them: his gun in both hands, always
// (GunHold: low and ready across the chest, up at the shoulder, on the way between the two around its butt), and both
// arms bent to it in closed form, elbows down and out as arms bend. Not in the Godot game, which carried the gun at the
// thigh in one hand (Tools/ported_from/body.txt). World space, nothing allocated.
using UnityEngine;
using WolfArena.Core;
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
        const float ArmBent = 0.85f;              // the left arm of a man with his long gun low is stretched no farther (its hand comes nearer to the grip)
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

        // where the gun would be with both hands on it (the other hand waits there while the gun is on the back)
        Vector3 restPos;
        Quaternion restRot = Quaternion.identity;

        // a hand on its way from the gun it had to the one it is given: where it was at the last picture (in the body's frame),
        // and how far off the new one's place it still is
        struct HandOver
        {
            public const float Time = 0.12f;      // s
            public Vector3 Was, Off;
            public Quaternion TurnWas, Turn;
            public bool Ok, New;
            public float Left;
        }

        HandOver overR, overL;
        Vector3 poleR;                            // where the firing hand's elbow goes at the gun (in the body's frame)

        Quaternion chestRest = Quaternion.identity, pelvisRest = Quaternion.identity;     // in the root scene's space, at rest

        /// <summary>The measures of the gun in the hands.</summary>
        public GunShape Shape => shape;

        // the rig's rest pose, as the GLB stands when it is made (SetupHands)
        void SetupArms()
        {
            Quaternion inv = Quaternion.Inverse(rootScene.rotation);
            if (roleBone[RSpine3] != null)
                chestRest = inv * roleBone[RSpine3].rotation;
            if (roleBone[RPelvis] != null)
                pelvisRest = inv * roleBone[RPelvis].rotation;
            holdR = RestArm(roleBone[RUpperR], roleBone[RLowerR], roleBone[RHandR]);
            holdL = RestArm(roleBone[RUpperL], roleBone[RLowerL], roleBone[RHandL]);
            throwBones = new[]
            {
                roleBone[RSpine1], roleBone[RSpine2], roleBone[RSpine3], roleBone[RNeck], roleBone[RHead],
                holdL.Ok ? roleBone[RUpperL].parent : null, roleBone[RUpperL], roleBone[RLowerL], roleBone[RHandL],
                holdR.Ok ? roleBone[RUpperR].parent : null, roleBone[RUpperR], roleBone[RLowerR], roleBone[RHandR],
            };
            throwWas = new Quaternion[throwBones.Length];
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
        /// shoulder along the aim, or on the way between the two round its butt; before the chest while it is loaded
        /// (CharacterModel.Reload.cs); in the left hand alone while the right one throws; on its way to the back and there (a
        /// heal, a gun change).
        /// </summary>
        public void GunPose(out Vector3 pos, out Quaternion rot)
        {
            CharacterLocomotion loco = Locomotion;
            Vector3 shoulder = RolePosOr(RUpperR);
            Vector3 from = shape.Stock ? shoulder : (shoulder + RolePosOr(RUpperL)) * 0.5f;
            Vector3 butt = shape.Stock ? new Vector3(0f, shape.ButtY, -shape.ButtBack) : Vector3.zero;
            Vector3 held = shape.Stock ? new Vector3(GunHold.ShoulderX, GunHold.ShoulderY, GunHold.ShoulderZ)
                : new Vector3(GunHold.HandX, GunHold.HandY, GunHold.HandZ);
            Quaternion aimed = AimRotation();
            aimMuzzle = from + aimed * (held + muzzleLocal - butt);
            aimMuzzleOk = true;
            if (behind != 0f)                   // (he is still coming round to it, and the gun with him)
                aimed = Quaternion.AngleAxis(behind, Vector3.up) * aimed;
            Vector3 at = from + aimed * held;
            rot = aimed;
            if (!loco.TreeActive && roleBone[RHandR] != null)
            {
                // (a clip outside the tree, the win's raised gun: in the hand along the forearm, pointing where he aims)
                Vector3 fist = RolePos(RHandR);
                pos = fist + (fist - RolePosOr(RLowerR)).normalized * 0.055f;
                restPos = pos;
                restRot = rot;
                return;
            }
            float raised = (float)loco.GunRaised, thrown = (float)(GunWork.Smooth(loco.Work.Throwing) * (1.0 - loco.ProneAmount)), stow = (float)GunWork.Swing(loco.Work.Stow);
            float loads = (float)loco.Loading.Placed;
            Quaternion body = raised < 1f || thrown > 0f || stow > 0f || loads > 0f ? rootScene.rotation * TrunkLean() * ChestTurn() : Quaternion.identity;
            if (raised < 1f)
            {
                GunPlace p = loco.LowGun(shape.Stock);
                Vector3 lowAt = from + body * At(p);
                Quaternion low = body * Turned(p);
                at = Vector3.Lerp(lowAt, at, raised);
                // (between the two a stock's butt goes out round the front of his chest, wherever he looks, not straight through it, and
                // the gun is canted, the more the longer its magazine is, which would meet his knee)
                float between = shape.Stock ? 4f * raised * (1f - raised) * (1f - (float)loco.ProneAmount) : 0f;
                at += body * new Vector3(0f, 0f, ButtRound * between);
                low *= Quaternion.Euler(0f, 0f, -shape.MagY * MagCant * between);
                // (as he goes down to the floor the barrel comes into his aim before the gun is at the shoulder: it would stand in it)
                rot = Quaternion.Slerp(low, aimed, Mathf.Max(raised, 0.8f * (float)loco.ProneAmount));
            }
            pos = at - rot * butt;
            if (raised < 1f && loco.ProneAmount > 0.0)          // (on his way down or up: over the floor, not through it)
                pos.y += Mathf.Max(transform.position.y - pos.y - LowestOfGun(rot), 0f);
            if (loads > 0f)
            {
                LoadingPlace(loco.Loading, body, aimed, from, butt, out Vector3 there, out Quaternion turned);
                pos = Vector3.Lerp(pos, there, loads);
                rot = Quaternion.Slerp(rot, turned, loads);
            }
            if (thrown > 0f)
            {
                GunPlace p = shape.Stock ? CarriedGun.LongInLeft : CarriedGun.HandInLeft;
                Quaternion turn = body * Turned(p);
                // (his raised knee is high before him in a crouch: the gun over it)
                Vector3 over = new Vector3(0f, OverKnee * (float)loco.CrouchAmount, 0f);
                pos = Vector3.Lerp(pos, RolePosOr(RUpperL) + body * At(p) - turn * supportLocal + over, thrown);
                rot = Quaternion.Slerp(rot, turn, thrown);
            }
            restPos = pos;
            restRot = rot;
            if (stow > 0f)
            {
                // round his right side: out ahead of him, past his side, and onto the back (a curve through both places)
                GunPlace a = shape.Stock ? CarriedGun.LongAhead : CarriedGun.HandAhead, b = shape.Stock ? CarriedGun.LongBeside : CarriedGun.HandBeside;
                float prone = (float)loco.ProneAmount;
                Vector3 clear = rootScene.rotation * new Vector3(0.18f * prone, 0f, 0f);        // (lying, farther from his side)
                Vector3 pa = shoulder + body * At(a) + clear, pb = shoulder + body * At(b) + clear;
                Quaternion ra = body * Turned(a), rb = body * Turned(b);
                CarriedAt(shape, out Vector3 end, out Quaternion ends);
                float t = stow, u = 1f - stow;
                pos = pos * (u * u * u) + pa * (3f * u * u * t) + pb * (3f * u * t * t) + end * (t * t * t);
                Quaternion q = Quaternion.Slerp(ra, rb, t);
                rot = Quaternion.Slerp(Quaternion.Slerp(Quaternion.Slerp(rot, ra, t), q, t), Quaternion.Slerp(q, Quaternion.Slerp(rb, ends, t), t), t);
                if (prone > 0f)                                 // (and along the floor, not through it)
                    pos.y += Mathf.Max(transform.position.y - pos.y - LowestOfGun(rot), 0f) * prone * Mathf.Min(t * 4f, 1f);
            }
        }

        const float OverKnee = 0.085f;            // m the gun in the left hand is higher in a crouch

        // how far under its grip point the gun reaches, turned as `q` (a negative number, with the hand's thickness round the grip)
        float LowestOfGun(Quaternion q)
        {
            float y = -0.04f;
            y = Mathf.Min(y, (q * new Vector3(0f, shape.ButtY - shape.ButtHalf, -shape.ButtBack)).y);
            y = Mathf.Min(y, (q * new Vector3(0f, shape.ButtY + shape.ButtHalf, -shape.ButtBack)).y);
            y = Mathf.Min(y, (q * new Vector3(0f, shape.MagY, shape.MagZ)).y);
            return Mathf.Min(y, (q * new Vector3(0f, shape.BoreY, shape.MuzzleZ)).y - 0.015f);
        }

        static Vector3 V(GVec3 v) => new Vector3(v.x, v.y, v.z);

        static Vector3 At(in GunPlace p) => new Vector3(p.X, p.Y, p.Z);

        static Quaternion Turned(in GunPlace p) => Quaternion.Euler(p.Down, -p.Left, p.Roll);

        static Quaternion Turned(in CarryPlace p) => Quaternion.LookRotation(V(p.Barrel), V(p.Top));

        // where a gun out of the hands is on the drawn body: on the back, a handgun at the hip
        void CarriedAt(in GunShape s, out Vector3 pos, out Quaternion rot)
        {
            CarryPlace p = s.Stock ? CarriedGun.OnBack(s) : CarriedGun.AtHip;
            Transform bone = roleBone[s.Stock ? RSpine3 : RPelvis];
            Quaternion part = bone != null ? bone.rotation * Quaternion.Inverse(s.Stock ? chestRest : pelvisRest) : transform.rotation;
            pos = (bone != null ? bone.position : transform.position + Vector3.up) + part * V(p.At);
            rot = part * Turned(p);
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

        // ... and turns with his chest: the line through his shoulders against the way he stands (33 degrees to his right
        // standing, 3 at a sprint, 49 running to his right)
        Quaternion ChestTurn()
        {
            Vector3 line = Quaternion.Inverse(rootScene.rotation) * (RolePosOr(RUpperR) - RolePosOr(RUpperL));
            return line.x * line.x + line.z * line.z < 1e-6f ? Quaternion.identity
                : Quaternion.AngleAxis(Mathf.Atan2(-line.z, line.x) * Mathf.Rad2Deg, Vector3.up);
        }

        // lying, the right arm goes round his side to his back and from there with its elbow over it (it has no room under it);
        // with no gun to bring along it comes down again behind it, to his fists
        static readonly Vector3 ElbowOver = new Vector3(0.15f, 1.5f, 0f), ElbowBehind = new Vector3(0.8f, 1f, -0.5f);

        const float ButtRound = 0.062f;                 // how far out the butt is half way between low and the shoulder (m)
        const float MagCant = 65f;                      // how far the gun's top is turned over to the left there (degrees for each metre of its magazine)
        // where his elbows point while the gun is low: out at his sides as he moves; of a man who stands with a long gun the right one
        // is back and a little out, so that the gun is seen from behind between his arm and his ribs
        static readonly Vector3 ElbowLow = new Vector3(0.55f, -0.75f, -0.35f), ElbowHangs = new Vector3(0.70f, -0.41f, -0.80f),
            LeftElbowLow = new Vector3(-0.5f, -0.85f, -0.1f), LeftElbowOut = new Vector3(-0.80f, -0.58f, -0.12f);

        // both hands on the gun, by the hold's weight (0 with none) and each by what it does besides (a throw, a heal, a gun
        // change: GunWork; loading the gun: GunLoading)
        void HoldGun()
        {
            float w = (float)GunWork.Smooth(Locomotion.HoldWeight);
            if (w <= 0f || !holdR.Ok || !holdL.Ok || !rMeasured)
            {
                overR.Ok = overL.Ok = false;
                return;
            }
            GunPose(out Vector3 gp, out Quaternion gr);
            if (kicked)
            {
                Kick(ref gp, ref gr);
                Kick(ref restPos, ref restRot);
            }
            MindTheWall(gp, gr);
            AlongTheWall(ref gp, ref gr);
            AlongTheWall(ref restPos, ref restRot);
            Vector3 near = ToHisArm(gp, gr);
            gp += near;
            restPos += near;
            holdPos = gp;
            holdRot = gr;
            holdFresh = true;
            Quaternion body = rootScene.rotation;
            float raised = (float)Locomotion.GunRaised, prone = (float)Locomotion.ProneAmount, stow = (float)Locomotion.Work.Stow;
            float firing = w * (float)Locomotion.Work.FiringHand, support = w * (1f - (float)GunWork.Smooth(Locomotion.HealAmount));
            // the firing hand: its knuckles round the grip; a long stock takes the shoulder a little forward
            Quaternion hand = gr * GripR;
            Vector3 grip = gp + gr * GunFrame(KNUCKLES);
            Vector3 wrist = grip - hand * rKnuckles;
            Vector3 pole = Vector3.Lerp(ElbowLow, ElbowHangs, shape.Stock ? (float)Locomotion.Quiet : 0f);
            pole = Vector3.Lerp(Vector3.Lerp(pole, new Vector3(0.62f, -0.75f, -0.10f), raised), new Vector3(0.9f, -0.35f, 0f), prone);
            pole = Vector3.Lerp(pole, new Vector3(0.9f, -0.1f, -0.55f), stow) + ElbowOver * (4f * stow * (1f - stow) * prone);
            bool atWork = LoadRight(gp, gr, ref wrist, ref hand, ref pole);
            poleR = pole;
            pole = body * pole;
            FromGunToGun(ref overR, body, ref wrist, ref hand);
            if (firing >= 1f || stow <= 0f)                     // (else it is on its way round his side: HealHands)
            {
                Protract(roleBone[RUpperR], wrist, holdR, firing);
                ArmTo(roleBone[RUpperR], roleBone[RLowerR], roleBone[RHandR], holdR, wrist, hand, pole, firing);
            }
            HoldErrorRight = firing >= 1f && overR.Left <= 0f && !atWork
                ? Vector3.Distance(roleBone[RHandR].position + roleBone[RHandR].rotation * rKnuckles, grip) : 0f;
            // the support hand: the palm turned to what it holds, its surface on the mark, nearer to the grip on a gun too
            // long for the arm
            if (!supportOk || !lMeasured || support <= 0f)
            {
                overL.Ok = false;
                HoldErrorLeft = 0f;
                return;
            }
            gp = restPos;
            gr = restRot;
            hand = gr * GripL;
            Vector3 face = gr * PalmFace(supportLocal, muzzleLocal);
            Vector3 now = hand * lPalm;
            if (Vector3.Dot(now, face) > -0.999f)
                hand = Quaternion.FromToRotation(now, face) * hand;
            Vector3 surface = hand * PalmSurface();
            Vector3 mark = gp + gr * PalmGoal(supportLocal, muzzleLocal);
            wrist = mark - surface;
            Protract(roleBone[RUpperL], wrist, holdL, support);
            if (shape.Stock)
            {
                Vector3 from = roleBone[RUpperL].position, barrel = gr * Vector3.forward;
                float arm = holdL.Upper + holdL.Lower;
                float back = Mathf.Min(SlideBack(from, wrist, barrel, arm * ArmFull), Mathf.Max(0f, supportLocal.z - shape.ForeNear));
                if (raised < 1f)
                    back = Mathf.Max(back, Mathf.Min(SlideBack(from, wrist, barrel, arm * Mathf.Lerp(ArmBent, ArmFull, raised)), supportLocal.z - shape.BeforeMag));
                wrist -= gr * new Vector3(0f, 0f, back);
                mark -= gr * new Vector3(0f, 0f, back);
            }
            pole = Vector3.Lerp(Vector3.Lerp(shape.Stock ? LeftElbowOut : LeftElbowLow, new Vector3(-0.3f, -0.95f, 0f), raised),
                new Vector3(-0.85f, -0.45f, 0f), prone);
            atWork = LoadLeft(gp, gr, 1f - (float)GunWork.Smooth(Locomotion.Work.Throwing), ref wrist, ref hand, ref pole);
            float down = (float)Locomotion.HandDown;
            if (down > 0f)
            {
                HandOnFloor(body, down, ref wrist, ref hand, ref pole);
                atWork = true;
            }
            pole = body * pole;
            FromGunToGun(ref overL, body, ref wrist, ref hand);
            ArmTo(roleBone[RUpperL], roleBone[RLowerL], roleBone[RHandL], holdL, wrist, hand, pole, support);
            HoldErrorLeft = support >= 1f && stow <= 0f && overL.Left <= 0f && !atWork ? Vector3.Distance(roleBone[RHandL].position + roleBone[RHandL].rotation * PalmSurface(), mark) : 0f;
        }

        // the left hand of a man on his way down to the floor, or up from it: flat on it before his left shoulder (off the shoulder, m;
        // the wrist over the floor), or the arm stretched toward it as long as it is too far
        static readonly Vector3 PropsAt = new Vector3(-0.08f, 0.065f, 0.20f);

        void HandOnFloor(Quaternion body, float down, ref Vector3 wrist, ref Quaternion hand, ref Vector3 pole)
        {
            Vector3 at = RolePosOr(RUpperL) + body * new Vector3(PropsAt.x, 0f, PropsAt.z);
            at.y = transform.position.y + PropsAt.y;
            wrist = Vector3.Lerp(wrist, at, down);
            hand = Quaternion.Slerp(hand, body * HandTurned(true, new Vector3(0.2f, 0f, 0.98f), Vector3.down), down);
            pole = Vector3.Lerp(pole, new Vector3(-0.85f, 0.2f, -0.5f), down);
        }

        // a hand bone's rotation with its fingers pointing along `fingers` and its palm facing `palm`
        Quaternion HandTurned(bool left, Vector3 fingers, Vector3 palm) => Quaternion.LookRotation(fingers, palm) * (left ? axesL : axesR);

        // lying, the left hand has the kit on the floor before him: its wrist off the middle between the shoulders (m, y over the
        // floor), the hand turned as the clip has it standing, its fingers farther ahead
        static readonly Vector3 KitBefore = new Vector3(-0.07f, 0.10f, 0.27f);
        static readonly Quaternion KitHand = Quaternion.AngleAxis(-45f, Vector3.up) * new Quaternion(0.7908f, 0.3887f, 0.2694f, -0.3886f);

        // where the firing hand passes his right side on its way between the gun on his back (a handgun at his hip) and what it
        // does before him: off his shoulder, in the chest's frame; lying, in the body's (m)
        static readonly Vector3 BesideHim = new Vector3(0.30f, -0.30f, -0.02f), BesideLying = new Vector3(0.75f, -0.12f, 0.04f);

        // The hands of a heal: the left one has the kit (the clip), the right one works at it. And the right one's way between
        // the gun on his back and what it does before him, the kit or his fists: round his side, not through him.
        void HealHands()
        {
            float on = (float)GunWork.Smooth(Locomotion.HealAmount), stow = (float)Locomotion.Work.Stow;
            float firing = (float)(GunWork.Smooth(Locomotion.HoldWeight) * Locomotion.Work.FiringHand);
            bool round = firing > 0f && firing < 1f && stow > 0f && overR.Ok;
            if ((on <= 0f && !round) || !holdR.Ok || !holdL.Ok || roleBone[RHandL] == null)
                return;
            Quaternion root = rootScene.rotation;
            float prone = (float)Locomotion.ProneAmount;
            if (on > 0f && prone > 0f)
            {
                Vector3 to = (RolePosOr(RUpperL) + RolePosOr(RUpperR)) * 0.5f + root * new Vector3(KitBefore.x, 0f, KitBefore.z);
                to.y = transform.position.y + KitBefore.y;
                ArmTo(roleBone[RUpperL], roleBone[RLowerL], roleBone[RHandL], holdL, to, root * KitHand, root * new Vector3(-0.9f, -0.3f, -0.2f), on * prone);
            }
            if (firing >= 1f)
                return;
            Transform upper = roleBone[RUpperR], lower = roleBone[RLowerR], end = roleBone[RHandR];
            Quaternion body = root * Quaternion.Slerp(TrunkLean(), Quaternion.identity, prone), hand = Quaternion.identity;
            Vector3 wrist = Vector3.zero, pole = Vector3.zero;
            if (on > 0f)
            {
                float beat = (float)(Locomotion.Tree.ClipTime(CharacterAnimTree.Heal) / Locomotion.Tree.ClipLength(CharacterAnimTree.Heal)) * 2f * Mathf.PI;
                Vector3 at = roleBone[RHandL].position + body * new Vector3(0.115f + 0.02f * Mathf.Sin(beat), 0.05f + 0.03f * Mathf.Sin(beat * 2f), 0.045f);
                hand = body * HandTurned(false, new Vector3(-0.78f, -0.15f, 0.6f), new Vector3(-0.45f, -0.85f, -0.2f));
                wrist = at - hand * rKnuckles;
                pole = body * new Vector3(0.75f, -0.6f, -0.3f);
            }
            if (!round)
            {
                ArmTo(upper, lower, end, holdR, wrist, hand, pole, on * (1f - firing));
                return;
            }
            // (before him it is where the clip has it, and at the kit as far as he heals)
            end.GetPositionAndRotation(out Vector3 clip, out Quaternion clipHand);
            wrist = Vector3.Lerp(clip, wrist, on);
            hand = Quaternion.Slerp(clipHand, hand, on);
            pole = Vector3.Lerp((lower.position - upper.position).normalized, pole, on);
            float t = 1f - firing, a = firing * firing, b = 2f * firing * t, c = t * t;
            Vector3 gun = rootScene.position + root * overR.Was;
            Vector3 beside = upper.position + Vector3.Lerp(body * ChestTurn() * BesideHim, root * BesideLying, prone);
            // (straight to it once the gun itself comes past his side: a shot that asks for it)
            beside = Vector3.Lerp((gun + wrist) * 0.5f, beside, (stow - 0.5f) * 2.5f);
            wrist = gun * a + beside * b + wrist * c;
            hand = Quaternion.Slerp(hand, root * overR.TurnWas, firing);
            pole = root * poleR * (a + b * 0.5f * (1f - prone)) + root * Vector3.Lerp(ElbowBehind, ElbowOver, on) * (b * prone) + pole * (c + b * 0.5f * (1f - prone));
            Protract(upper, wrist, holdR, firing);
            ArmTo(upper, lower, end, holdR, wrist, hand, pole, Mathf.Min(Mathf.Max(on, firing) * 4f, 1f));
        }

        // An elbow goes round the line from its shoulder to its wrist no faster than this: where the way it is asked to point
        // passes that line (a gun swung round his side, a fist that goes to his hip) it would be on the other side in one picture.
        const float ElbowRound = 6f;              // m/s

        // which way an elbow was off that line at the last picture (both in the body's frame)
        struct ElbowSide
        {
            public Vector3 Line, Off;
            public bool Ok;
        }

        ElbowSide sideR, sideL;

        void KeepElbows()
        {
            if (!Locomotion.TreeActive || !holdR.Ok || !holdL.Ok || !LegsNear())
            {
                sideR.Ok = sideL.Ok = false;
                return;
            }
            KeepElbow(ref sideR, roleBone[RUpperR], roleBone[RLowerR], roleBone[RHandR]);
            KeepElbow(ref sideL, roleBone[RUpperL], roleBone[RLowerL], roleBone[RHandL]);
        }

        void KeepElbow(ref ElbowSide side, Transform upper, Transform lower, Transform end)
        {
            Quaternion root = rootScene.rotation, inv = Quaternion.Inverse(root);
            Vector3 shoulder = upper.position;
            end.GetPositionAndRotation(out Vector3 wrist, out Quaternion hand);
            Vector3 line = (inv * (wrist - shoulder)).normalized, elbow = inv * (lower.position - shoulder);
            Vector3 off = elbow - line * Vector3.Dot(elbow, line);
            float round = off.magnitude;
            if (round < 0.005f)
            {
                side.Ok = false;
                return;
            }
            off /= round;
            if (side.Ok)
            {
                Vector3 was = Quaternion.FromToRotation(side.Line, line) * side.Off;
                float turn = Vector3.SignedAngle(was, off, line), most = ElbowRound * poseDelta / round * Mathf.Rad2Deg;
                if (Mathf.Abs(turn) > most)
                {
                    Quaternion back = Quaternion.AngleAxis(Mathf.Clamp(turn, -most, most) - turn, line);
                    off = back * off;
                    upper.rotation = root * back * inv * upper.rotation;
                    end.rotation = hand;
                }
            }
            side.Line = line;
            side.Off = off;
            side.Ok = true;
        }

        // a hand goes from the gun it had to the one it is given: off the new place by what it was off it when it got it, over
        // HandOver.Time
        void FromGunToGun(ref HandOver over, Quaternion body, ref Vector3 wrist, ref Quaternion hand)
        {
            Quaternion inv = Quaternion.Inverse(body);
            Vector3 origin = rootScene.position;
            if (over.New)
            {
                over.New = false;
                over.Left = over.Ok ? 1f : 0f;
                over.Off = over.Was - inv * (wrist - origin);
                over.Turn = over.TurnWas * Quaternion.Inverse(inv * hand);
            }
            if (over.Left > 0f)
            {
                float k = (float)GunWork.Smooth(over.Left);
                wrist += body * (over.Off * k);
                hand = body * (Quaternion.Slerp(Quaternion.identity, over.Turn, k) * (inv * hand));
                over.Left -= poseDelta / HandOver.Time;
            }
            over.Was = inv * (wrist - origin);
            over.TurnWas = inv * hand;
            over.Ok = true;
        }

        // ------------------------------------------------------------------ a throw in the middle of a throw

        // the clip of the next one starts over at once: from where the last one had his upper body, he comes into it in this long
        const float NextThrow = 0.15f;            // s
        Transform[] throwBones;
        Quaternion[] throwWas;                    // how they were in the last picture of a throw, each on the bone it hangs on
        bool throws;                              // the last picture was one
        float lastThrow;                          // how much of the last throw there still is in this one (1 to 0)

        void KeepLastThrow() => lastThrow = throws && Locomotion.Tree.ShotActive(CharacterAnimTree.ShotThrow) ? 1f : 0f;

        // on the clips' pose, before anything is bent on it
        void OverLastThrow()
        {
            throws = Locomotion.TreeActive && Locomotion.Tree.ShotActive(CharacterAnimTree.ShotThrow);
            if (!throws)
            {
                lastThrow = 0f;
                return;
            }
            lastThrow = Mathf.Max(lastThrow - skeletonDelta / NextThrow, 0f);
            float k = (float)GunWork.Smooth(lastThrow);
            for (int i = 0; i < throwBones.Length; i++)
            {
                if (throwBones[i] == null)
                    continue;
                Quaternion q = throwBones[i].localRotation;
                if (k > 0f)
                    throwBones[i].localRotation = q = Quaternion.Slerp(q, throwWas[i], k);
                throwWas[i] = q;
            }
        }

        // ------------------------------------------------------------------ shots and hits

        // the last shots and punches of all fighters: whom one hits flinches away from it, and falls the way it flies
        struct ShotSeen
        {
            public double At;
            public Vector3 From, Way;
            public int By;
            public bool Punch;
        }

        static readonly ShotSeen[] shotsSeen = new ShotSeen[16];
        static int shotsNext;
        const double ShotLasts = 0.6;             // s a hit may come after the shot that made it (a room's answer)
        const float ShotPasses = 1.5f, PunchReach = 3f;     // m: how near him its line goes

        void TellShot(bool punch)
        {
            shotsSeen[shotsNext] = new ShotSeen { At = Now(), From = transform.position + Vector3.up, Way = aimDir.normalized, By = GetInstanceID(), Punch = punch };
            shotsNext = (shotsNext + 1) % shotsSeen.Length;
        }

        // the way the shot flew that hits him now, level, as he faces (z ahead, x to his right); zero when none is known
        Vector3 ShotAtMe()
        {
            double now = Now();
            Vector3 me = transform.position + Vector3.up;
            int own = GetInstanceID(), best = -1;
            float least = float.MaxValue;
            for (int i = 0; i < shotsSeen.Length; i++)
            {
                double age = now - shotsSeen[i].At;
                if (shotsSeen[i].By == own || shotsSeen[i].By == 0 || age < 0.0 || age > ShotLasts)
                    continue;
                Vector3 d = me - shotsSeen[i].From;
                float along = Vector3.Dot(d, shotsSeen[i].Way);
                float off = (d - shotsSeen[i].Way * along).magnitude;
                if (along <= 0f || off > ShotPasses + 0.03f * along || (shotsSeen[i].Punch && along > PunchReach))
                    continue;
                off += (float)age;
                if (off < least)
                {
                    least = off;
                    best = i;
                }
            }
            if (best < 0)
                return Vector3.zero;
            Vector3 way = Quaternion.Inverse(transform.rotation) * shotsSeen[best].Way;
            way.y = 0f;
            return way.normalized;
        }

        // the flinch of a hit: the trunk away from the shot, the head less than the chest
        void FlinchSpine()
        {
            Flinch f = Locomotion.Flinch;
            var lean = new Vector3((float)f.Forward, 0f, -(float)f.Right);
            float deg = lean.magnitude * Mathf.Rad2Deg * (1f - 0.7f * (float)Locomotion.ProneAmount);
            if (deg < 0.02f)
                return;
            Vector3 axis = transform.rotation * lean;
            TurnBone(RSpine1, axis, deg * 0.35f, Quaternion.identity);
            TurnBone(RSpine2, axis, deg * 0.35f, Quaternion.identity);
            TurnBone(RSpine3, axis, deg * 0.3f, Quaternion.identity);
            TurnBone(RNeck, axis, deg * -0.25f, Quaternion.identity);
            TurnBone(RHead, axis, deg * -0.25f, Quaternion.identity);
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
