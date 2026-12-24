// The weight of a man who moves, on the bones the Animator has posed and before the hit zones read them (CharacterWeight,
// FeetOnFloor: the rules, engine-free): the whole body tilted into a start, a stop or a curve about its middle, so that the
// head stays where it can be hit; the trunk leant from the hips up, the head level; the hips turned the way he runs with the
// chest and the head still to the front; and the legs bent anew to feet that stand where they stood. Not in the Godot game
// (Tools/ported_from/body.txt). World space, nothing allocated; a man standing still costs a few comparisons, one far away
// keeps the clips' legs.
using UnityEngine;
using WolfArena.Core.Rules.Character;

namespace WolfArena.Game
{
    public sealed partial class CharacterModel
    {
        /// <summary>Fighters farther than this from the camera keep the clips' legs (m).</summary>
        public const float LEGS_FAR = 25f;

        const int RThighL = 12, RCalfL = 13, RFootL = 14, RThighR = 15, RCalfR = 16, RFootR = 17, RBallL = 18, RBallR = 19;
        const float TiltAt = 1.1f;                              // m over the floor: he tilts about this height (the head in, the feet out)
        const float BallRest = 0.008f, AnkleRest = 0.073f;      // the bones of a foot that stands flat, over the floor (m)
        const float LegFull = 0.9985f;                          // a leg is straight at this share of its length

        // a leg as the clips have it, in the world
        struct Leg
        {
            public Vector3 Hip, Knee, Ankle, Ball;
            public Quaternion Thigh, Calf, Foot;
        }

        readonly FeetOnFloor feet = new FeetOnFloor();
        float skeletonDelta, poseDelta;                         // s animated since the last skeleton update; what it was in this one
        float facing;                                           // the way he faced at it (degrees)
        bool facingOk;

        /// <summary>The feet's hold on the floor.</summary>
        public FeetOnFloor Feet => feet;

        void CarryWeight()
        {
            float delta = skeletonDelta;
            skeletonDelta = 0f;
            poseDelta = delta;
            CharacterLocomotion loco = Locomotion;
            CharacterWeight w = loco.Weight;
            float yaw = transform.eulerAngles.y;
            float turn = facingOk && delta > 0f ? Mathf.DeltaAngle(facing, yaw) * Mathf.Deg2Rad / delta : 0f;
            facing = yaw;
            facingOk = true;
            rootScene.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            float up = 1f - (float)loco.ProneAmount;
            Transform pelvis = roleBone[RPelvis];
            if (!loco.TreeActive || w.Off || up <= 0f || pelvis == null)
            {
                feet.Let();
                return;
            }
            Quaternion face = Quaternion.AngleAxis(yaw, Vector3.up);
            Vector3 origin = transform.position, middle = pelvis.position;
            // (as he lies down the feet let go of their places softly)
            bool stands = up > 0.98f && !loco.StandingUp(Now());
            bool legs = (stands || !(feet.Still || (Clear(0) && Clear(1)))) && LegsNear();
            Leg l = default, r = default;
            if (legs)
                legs = ReadLeg(RThighL, RBallL, ref l) && ReadLeg(RThighR, RBallR, ref r);

            // the whole body: tilted into the push about its middle, over its hit zones
            var tilt = new Vector3((float)w.TiltForward, 0f, -(float)w.TiltRight);
            float tilted = tilt.magnitude * Mathf.Rad2Deg;
            Quaternion lay = tilted > 0.01f ? Quaternion.AngleAxis(tilted, tilt) : Quaternion.identity;
            var shift = new Vector3((float)w.ShiftRight * up, (float)w.Rise, (float)w.ShiftForward * up);
            var about = new Vector3(0f, TiltAt, 0f);
            rootScene.SetLocalPositionAndRotation(about - lay * about + shift, lay);

            // the trunk from the hips up; the head level again, looking to the front
            Vector3 leanAxis = face * new Vector3((float)w.LeanForward, 0f, -(float)w.LeanRight);
            float lean = leanAxis.magnitude * Mathf.Rad2Deg, hips = (float)w.HipsYaw * Mathf.Rad2Deg, chest = (float)w.ChestYaw * Mathf.Rad2Deg;
            bool bent = lean > 0.01f || tilted > 0.01f || Mathf.Abs(hips) > 0.01f || Mathf.Abs(chest) > 0.01f;
            if (bent)
            {
                float back = (chest - hips) / 3f;
                TurnBone(RPelvis, leanAxis, lean * 0.35f, hips);
                TurnBone(RSpine1, leanAxis, lean * 0.25f, back);
                TurnBone(RSpine2, leanAxis, lean * 0.2f, back);
                TurnBone(RSpine3, leanAxis, lean * 0.2f, back);
                Vector3 level = leanAxis + face * tilt;
                float all = level.magnitude * Mathf.Rad2Deg;
                TurnBone(RNeck, level, all * -0.4f, chest * -0.4f);
                TurnBone(RHead, level, all * -0.5f, chest * -0.6f);
            }
            Centre(w, face, origin, shift, (float)loco.CrouchAmount, up, delta);
            if (!legs)
            {
                feet.Let();
                return;
            }

            // the feet: where the legs' clip goes with the hips' turn and the body's place, at the clip's own height
            Quaternion round = Quaternion.AngleAxis(hips, Vector3.up);
            var low = new Vector3(0f, AnkleRest, 0f);
            Vector3 along = about + lay * (low - about) - low + shift;
            along.y = 0f;
            along = face * along + middle;
            Vector3 wide = face * new Vector3((float)w.Wide, 0f, 0f);
            FootAt(l, middle, round, along - wide, out Vector3 ankleL, out Vector3 ballL);
            FootAt(r, middle, round, along + wide, out Vector3 ankleR, out Vector3 ballR);
            feet.Move(InClip(ankleL, ballL, origin.y), InClip(ankleR, ballR, origin.y), along.x, along.z, loco.Speed, turn,
                loco.OnFloor && stands, delta);
            if (!bent && shift.sqrMagnitude < 1e-8f && wide.sqrMagnitude < 1e-8f && Clear(0) && Clear(1))
                return;
            float floor = stands ? origin.y : float.NegativeInfinity;       // (else KeepOffFloor)
            SetLeg(RThighL, 0, l, ankleL, ballL, round, floor);
            SetLeg(RThighR, 1, r, ankleR, ballR, round, floor);
        }

        const float KneeRest = 0.064f, AnkleOnToes = 0.13f;     // a knee on the floor; the ankle of a shin along it, over its toes (m)

        // on the way down to the floor and up from it: he goes over his knees, not through the floor with them, and the shins
        // and the toes lie on it (between the clips of a stance and the next the legs would go through it)
        void KeepOffFloor()
        {
            CharacterLocomotion loco = Locomotion;
            bool up = loco.StandingUp(Now());
            if (!loco.TreeActive || loco.Weight.Off || (!up && (loco.ProneAmount <= 0.0 || loco.ProneAmount >= 1.0)))
                return;
            Transform kneeL = roleBone[RCalfL], kneeR = roleBone[RCalfR];
            if (kneeL == null || kneeR == null)
                return;
            float floor = transform.position.y;
            float under = floor + KneeRest - Mathf.Min(kneeL.position.y, kneeR.position.y);
            if (under > 0f)
                rootScene.localPosition += new Vector3(0f, under, 0f);
            Vector3 back = -transform.forward;
            ShinOnFloor(kneeL, roleBone[RFootL], roleBone[RBallL], floor, back);
            ShinOnFloor(kneeR, roleBone[RFootR], roleBone[RBallR], floor, back);
        }

        static void ShinOnFloor(Transform knee, Transform ankle, Transform ball, float floor, Vector3 back)
        {
            if (ankle == null || ball == null)
                return;
            Vector3 k = knee.position;
            float drop = 1.15f * (k.y - floor - AnkleOnToes) / Mathf.Max(Vector3.Distance(k, ankle.position), 0.01f);
            float level = 1f - Mathf.Clamp01(drop * drop);                  // (0: the shin upright, 1: along the floor)
            EndOverFloor(knee, ankle, floor + Mathf.Lerp(AnkleRest, AnkleOnToes, level), back);
            EndOverFloor(ankle, ball, floor + BallRest, back);
        }

        // a bone whose end would be lower than `height` is turned up about its start, the way it points over the floor (straight
        // down: `back`)
        static void EndOverFloor(Transform bone, Transform end, float height, Vector3 back)
        {
            Vector3 d = end.position - bone.position;
            float y = height - bone.position.y;
            if (d.y >= y)
                return;
            float length = d.magnitude;
            y = Mathf.Clamp(y, -length, length);
            var flat = new Vector3(d.x, 0f, d.z);
            flat = flat.sqrMagnitude > 1e-6f ? flat.normalized : back;
            bone.rotation = Quaternion.FromToRotation(d, flat * Mathf.Sqrt(length * length - y * y) + new Vector3(0f, y, 0f)) * bone.rotation;
        }

        // how far the head and the chest are off where they can be hit: the body's place follows (CharacterWeight.Centre)
        void Centre(CharacterWeight w, Quaternion face, Vector3 origin, Vector3 shift, float crouch, float up, float delta)
        {
            Transform head = roleBone[RHead], a = roleBone[RSpine2], b = roleBone[RSpine3];
            if (head == null || a == null || b == null)
                return;
            Quaternion inv = Quaternion.Inverse(face);
            Vector3 h = inv * (head.position - origin) - shift, c = inv * ((a.position + b.position) * 0.5f - origin) - shift;
            CharacterWeight.Zones(crouch, out double headForward, out double headRight, out double chestForward, out double chestRight);
            w.Centre((h.z - headForward) * up, (h.x - headRight) * up, (c.z - chestForward) * up, (c.x - chestRight) * up, delta);
        }

        // whether his legs are worth the work: he is drawn, and near enough to the camera
        bool LegsNear()
        {
            if (!DetailEnabled || !OpenEye())
                return true;
            return (transform.position - eyeAt).sqrMagnitude < LEGS_FAR * LEGS_FAR;
        }

        void TurnBone(int role, Vector3 axis, float lean, float yaw)
        {
            Transform b = roleBone[role];
            if (b == null)
                return;
            Quaternion q = Quaternion.AngleAxis(yaw, Vector3.up) * b.rotation;
            b.rotation = Mathf.Abs(lean) > 0.001f ? Quaternion.AngleAxis(lean, axis) * q : q;
        }

        bool ReadLeg(int thigh, int ball, ref Leg leg)
        {
            Transform a = roleBone[thigh], b = roleBone[thigh + 1], c = roleBone[thigh + 2], t = roleBone[ball];
            if (a == null || b == null || c == null || t == null)
                return false;
            a.GetPositionAndRotation(out leg.Hip, out leg.Thigh);
            b.GetPositionAndRotation(out leg.Knee, out leg.Calf);
            c.GetPositionAndRotation(out leg.Ankle, out leg.Foot);
            leg.Ball = t.position;
            return true;
        }

        static void FootAt(in Leg leg, Vector3 middle, Quaternion round, Vector3 to, out Vector3 ankle, out Vector3 ball)
        {
            ankle = to + round * (leg.Ankle - middle);
            ball = to + round * (leg.Ball - middle);
        }

        static FootInClip InClip(Vector3 ankle, Vector3 ball, float floor) => new FootInClip
        {
            X = ball.x, Z = ball.z, Yaw = System.Math.Atan2(ball.x - ankle.x, ball.z - ankle.z),
            Height = Mathf.Min(ball.y - BallRest, ankle.y - AnkleRest) - floor,
        };

        bool Clear(int side) => System.Math.Abs(feet.OffX(side)) + System.Math.Abs(feet.OffZ(side)) + System.Math.Abs(feet.OffYaw(side)) + feet.Lift(side) < 1e-4;

        // the leg to its foot: the clip's place, the hold's way off it, never in the floor
        void SetLeg(int thigh, int side, in Leg leg, Vector3 ankle, Vector3 ball, Quaternion round, float floor)
        {
            float own = (float)feet.OffYaw(side) * Mathf.Rad2Deg;
            Quaternion turned = Quaternion.AngleAxis(own, Vector3.up);
            Vector3 to = ball + new Vector3((float)feet.OffX(side), (float)feet.Lift(side), (float)feet.OffZ(side));
            Vector3 heel = to + turned * (ankle - ball);
            float under = Mathf.Min(to.y - floor - BallRest, heel.y - floor - AnkleRest);
            if (under < 0f)
                heel.y -= under;
            LegTo(roleBone[thigh], roleBone[thigh + 1], roleBone[thigh + 2], leg, heel, turned * round * leg.Foot,
                Quaternion.AngleAxis(own * 0.5f, Vector3.up) * round);
        }

        // a leg bent in its own plane, turned by `turn`, so that the ankle is at `ankle` (as near as the leg reaches), the foot
        // turned as `foot`: thigh and shin keep the turn about themselves the clip gives them
        static void LegTo(Transform thigh, Transform calf, Transform end, in Leg leg, Vector3 ankle, Quaternion foot, Quaternion turn)
        {
            Vector3 d0 = leg.Ankle - leg.Hip, k0 = leg.Knee - leg.Hip;
            float la = k0.magnitude, lb = Vector3.Distance(leg.Ankle, leg.Knee), far0 = d0.magnitude;
            if (la < 0.01f || lb < 0.01f || far0 < 0.01f)
                return;
            Vector3 dir0 = d0 / far0, side0 = k0 - dir0 * Vector3.Dot(k0, dir0);
            if (side0.sqrMagnitude < 1e-7f)                     // (straight: the knee bends the way the foot points)
                side0 = leg.Ball - leg.Ankle - dir0 * Vector3.Dot(leg.Ball - leg.Ankle, dir0);
            Vector3 d1 = ankle - thigh.position;
            float far = d1.magnitude;
            if (far < 0.01f)
                return;
            Vector3 dir1 = d1 / far, side1 = turn * side0;
            side1 -= dir1 * Vector3.Dot(side1, dir1);
            float far1 = Mathf.Clamp(far, Mathf.Abs(la - lb) + 0.01f, (la + lb) * LegFull);
            float hip = Corner(la, far1, lb) - Corner(la, far0, lb), heel = Corner(lb, far1, la) - Corner(lb, far0, la);
            Quaternion from = Quaternion.Inverse(Quaternion.LookRotation(dir0, side0)), to = Quaternion.LookRotation(dir1, side1);
            thigh.rotation = to * Quaternion.AngleAxis(-hip, Vector3.right) * from * leg.Thigh;
            calf.rotation = to * Quaternion.AngleAxis(heel, Vector3.right) * from * leg.Calf;
            end.rotation = foot;
        }

        // the angle (degrees) between a triangle's sides a and b
        static float Corner(float a, float b, float opposite) =>
            Mathf.Acos(Mathf.Clamp((a * a + b * b - opposite * opposite) / (2f * a * b), -1f, 1f)) * Mathf.Rad2Deg;

        static readonly int[] HeadChain = { RNeck, RHead };
        static readonly double[] HeadWeights = { 0.35, 0.65 };

        // the head looks where the crosshair looks while the gun is low too (the chest hardly follows the camera then), and a
        // little down to the gun he loads
        void LookHead()
        {
            double rest = (aimPitch * (1.0 - Locomotion.PitchScale) * 0.75 - LooksAtGun * Locomotion.Loading.Looks(Now())) * (1.0 - Locomotion.ProneAmount);
            if (System.Math.Abs(rest) >= 0.0001)
                TurnChain(HeadChain, HeadWeights, aimAxis, System.Math.Min(System.Math.Max(rest, -0.6), 0.6));
        }
    }
}
