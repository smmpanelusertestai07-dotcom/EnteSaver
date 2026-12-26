// The weight of a man who moves, on the bones the Animator has posed and before the hit zones read them (CharacterWeight,
// FeetOnFloor: the rules, engine-free): the whole body tilted into a start, a stop or a curve about its middle, so that the
// head stays where it can be hit; the trunk leant from the hips up, the head level; the hips turned the way he runs with the
// chest and the head still to the front; and the legs bent anew to feet that stand where they stood. Not in the Godot game
// (Tools/ported_from/body.txt). World space, nothing allocated; a man standing still costs a few comparisons, one far away
// keeps the clips' legs.
using UnityEngine;
using WolfArena.Core;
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

        // A shot, the sight or an item turns a man who ran another way to his aim in one picture (Player.FaceAim): he is drawn
        // on his way there, a quarter turn in 80 ms, his gun pointing the way he faces (his shots leave from the aim's muzzle
        // all the same). Only a fighter who is hit where he is drawn (Posed: his zones stand on the drawn bones); the way
        // another phone's man faces is his room's.
        internal const float ComesRound = 20f;                  // rad/s (a run's own turns: at most 14)

        // Low in a crouch, and on the way into one and out of it, a leg the floor lets go has a long way up past him: its thigh turns
        // no faster than this and the shin goes after it (else it threw a knee 22 cm in one picture).
        const float ThighTurns = 16f;                           // rad/s

        Vector3 pointsL, pointsR;                               // where each pointed at the last skeleton update, from the way he faced (0: he stood)
        float behind;                                           // how far he is still behind the way he was turned (degrees, + = to his right)
        double twisted;                                         // how far his chest and his head look round (Twist) as drawn
        Vector3 stoodAt;                                        // where he was at the last skeleton update

        /// <summary>How far he is drawn turned off the way his hit zones face (rad, + = to his left): another of an online match who
        /// runs another way than he aims, whose zones the room has along his aim. 0: they face as he does.</summary>
        public double ZonesTurn;

        /// <summary>The feet's hold on the floor.</summary>
        public FeetOnFloor Feet => feet;

        // the way he faces as drawn, `delta` s after the last skeleton update (degrees)
        float Faces(float delta)
        {
            float yaw = transform.eulerAngles.y;
            bool comes = Posed != null && facingOk && Locomotion.TreeActive && (transform.position - stoodAt).sqrMagnitude < 1f;
            return comes ? Mathf.MoveTowardsAngle(facing, yaw, ComesRound * Mathf.Rad2Deg * delta) : yaw;
        }

        // his velocity in the frame of the man who is drawn, and the way that one faces (Godot's rad): who is still coming round
        // goes on running the way he ran
        GVec2 AsDrawn(GVec2 v, double delta, out double yaw)
        {
            yaw = GodotYaw();
            if (Posed == null)
                return v;
            float off = Mathf.DeltaAngle(transform.eulerAngles.y, Faces(skeletonDelta + (float)delta)) * Mathf.Deg2Rad;
            if (off == 0f)
                return v;
            yaw -= off;
            float c = Mathf.Cos(off), s = Mathf.Sin(off);
            return new GVec2(v.x * c - v.y * s, v.x * s + v.y * c);
        }

        // the way the drawn man faces, in the world
        Quaternion Stands => behind == 0f ? transform.rotation : transform.rotation * Quaternion.AngleAxis(behind, Vector3.up);

        void CarryWeight()
        {
            float delta = skeletonDelta;
            skeletonDelta = 0f;
            poseDelta = delta;
            CharacterLocomotion loco = Locomotion;
            CharacterWeight w = loco.Weight;
            float yaw = Faces(delta);
            float turn = facingOk && delta > 0f ? Mathf.DeltaAngle(facing, yaw) * Mathf.Deg2Rad / delta : 0f;
            facing = yaw;
            facingOk = true;
            stoodAt = transform.position;
            behind = Mathf.DeltaAngle(transform.eulerAngles.y, yaw);
            twisted = behind == 0f ? Twist : GMath.MoveToward(twisted, Twist, ComesRound * delta);
            Quaternion own = behind == 0f ? Quaternion.identity : Quaternion.AngleAxis(behind, Vector3.up);
            rootScene.SetLocalPositionAndRotation(Vector3.zero, own);
            float up = 1f - (float)loco.ProneAmount;
            Transform pelvis = roleBone[RPelvis];
            if (!loco.TreeActive || w.Off || up <= 0f || pelvis == null)
            {
                feet.Let();
                pointsL = pointsR = Vector3.zero;
                return;
            }
            Quaternion face = Quaternion.AngleAxis(yaw, Vector3.up);
            Vector3 origin = transform.position, middle = pelvis.position;
            // (as he lies down the feet let go of their places softly)
            bool stands = up > 0.98f && !loco.StandingUp(Now());
            // (with his hips lowered for a crouch his legs are bent to it however far he is: else his feet were in the floor)
            bool kneels = w.Low > 0.0, legs = kneels || ((stands || !(feet.Still || (Clear(0) && Clear(1)))) && LegsNear());
            Leg l = default, r = default;
            if (legs)
                legs = ReadLeg(RThighL, RBallL, ref l) && ReadLeg(RThighR, RBallR, ref r);

            CharacterAnimTree tree = loco.Tree;
            w.Swing(tree.ClipWeight(CharacterAnimTree.RunFwd), tree.ClipTime(CharacterAnimTree.RunFwd) / tree.ClipLength(CharacterAnimTree.RunFwd),
                tree.ClipWeight(CharacterAnimTree.Sprint), tree.ClipTime(CharacterAnimTree.Sprint) / tree.ClipLength(CharacterAnimTree.Sprint));

            // the whole body: tilted into the push about its middle, over its hit zones
            var tilt = new Vector3((float)w.TiltForward, 0f, -(float)w.TiltRight);
            float tilted = tilt.magnitude * Mathf.Rad2Deg;
            Quaternion lay = tilted > 0.01f ? Quaternion.AngleAxis(tilted, tilt) : Quaternion.identity;
            // (drawn turned away from his hit zones he runs upright: they have his head on the other side)
            float ahead = 1f - Mathf.Min(Mathf.Abs((float)ZonesTurn) / (Mathf.PI / 3f), 1f);
            var shift = new Vector3((float)w.ShiftRight * up, (float)w.Rise, (float)w.ShiftForward * up);
            var about = new Vector3(0f, TiltAt, 0f);
            // (a dive into a run and the stride move his hips over his feet, not his feet)
            var over = new Vector3(0f, 0f, (float)w.HipsForward * ahead);
            rootScene.SetLocalPositionAndRotation(own * (about - lay * about + shift + over), own * lay);

            // the trunk from the hips up; the head level again, looking to the front
            float dive = (float)(w.Dive + w.SwingLean) * ahead;
            Vector3 leanAxis = face * new Vector3((float)w.LeanForward * ahead + dive, 0f, -(float)w.LeanRight);
            float lean = leanAxis.magnitude * Mathf.Rad2Deg, hips = (float)w.HipsYaw * Mathf.Rad2Deg, chest = (float)w.ChestYaw * Mathf.Rad2Deg;
            float swing = (float)w.SwingChest * Mathf.Rad2Deg;
            bool bent = lean > 0.01f || tilted > 0.01f || Mathf.Abs(hips) > 0.01f || Mathf.Abs(chest) > 0.01f || Mathf.Abs(swing) > 0.01f;
            if (bent)
            {
                float back = (chest - hips) / 3f;
                TurnBone(RPelvis, leanAxis, lean * 0.35f, Turn(hips, Vector3.up, 0f));
                // (a stride turns his chest about the line of his trunk: bent forward as he runs, his head stays where it is)
                Vector3 trunk = swing != 0f ? RolePosOr(RNeck) - RolePosOr(RSpine1) : Vector3.up;
                Quaternion third = Turn(back, trunk, swing / 3f);
                TurnBone(RSpine1, leanAxis, lean * 0.25f, third);
                TurnBone(RSpine2, leanAxis, lean * 0.2f, third);
                TurnBone(RSpine3, leanAxis, lean * 0.2f, third);
                Vector3 level = leanAxis + face * tilt;
                float all = level.magnitude * Mathf.Rad2Deg;
                TurnBone(RNeck, level, all * -0.4f, Turn(chest * -0.4f, trunk, swing * -0.4f));
                TurnBone(RHead, level, all * -0.5f, Turn(chest * -0.6f, trunk, swing * -0.6f));
            }
            Centre(w, face, origin, shift + over, dive, (float)loco.CrouchAmount, up, delta);
            if (!legs)
            {
                feet.Let();
                NoFaster(face, ThighTurns * delta, kneels);
                return;
            }

            // the feet: where the legs' clip goes with the hips' turn and the body's place, at the clip's own height
            Quaternion round = Quaternion.AngleAxis(hips, Vector3.up);
            var low = new Vector3(0f, AnkleRest, 0f);
            Vector3 along = about + lay * (low - about) - low + shift;
            along.y = 0f;
            // (walking low in a crouch they are before him, farther apart and hardly lifted: his knees go over the floor)
            along = face * (along + new Vector3((float)w.StepRight, 0f, (float)w.StepForward)) + middle;
            Vector3 wide = face * new Vector3((float)w.Wide, 0f, 0f) + round * (face * new Vector3((float)w.StepWide, 0f, 0f));
            FootAt(l, middle, round, along - wide, out Vector3 ankleL, out Vector3 ballL);
            FootAt(r, middle, round, along + wide, out Vector3 ankleR, out Vector3 ballR);
            feet.Move(InClip(ankleL, ballL, origin.y), InClip(ankleR, ballR, origin.y), along.x, along.z, loco.Speed, turn,
                loco.OnFloor && stands, delta, w.Stoop);
            if (!bent && shift.sqrMagnitude < 1e-8f && wide.sqrMagnitude < 1e-8f && Clear(0) && Clear(1))
            {
                NoFaster(face, ThighTurns * delta, kneels);
                return;
            }
            float less = 1f - (float)w.StepLift;
            if (less > 0f)
            {
                Lower(ref ankleL, ref ballL, origin.y, less);
                Lower(ref ankleR, ref ballR, origin.y, less);
            }
            float floor = stands ? origin.y : float.NegativeInfinity;       // (else KeepOffFloor)
            SetLeg(RThighL, 0, l, ankleL, ballL, round, floor);
            SetLeg(RThighR, 1, r, ankleR, ballR, round, floor);
            NoFaster(face, ThighTurns * delta, kneels);
        }

        const float KneeRest = 0.064f;                          // a knee on the floor (m)

        // on the way down to the floor and up from it: he goes over his knees, not through the floor with them, and the shins
        // and the toes lie on it (between the clips of a stance and the next the legs would go through it)
        void KeepOffFloor()
        {
            CharacterLocomotion loco = Locomotion;
            // (the clip that gets him up is still in the pose for a moment when it is cut short)
            bool up = loco.StandingUp(Now()) || loco.Tree.ShotActive(CharacterAnimTree.ShotProneUp);
            if (!loco.TreeActive || loco.Weight.Off || (!up && (loco.ProneAmount <= 0.0 || loco.ProneAmount >= 1.0)))
                return;
            Transform kneeL = roleBone[RCalfL], kneeR = roleBone[RCalfR];
            if (kneeL == null || kneeR == null)
                return;
            float floor = transform.position.y;
            float under = floor + KneeRest - Mathf.Min(kneeL.position.y, kneeR.position.y);
            if (under > 0f)
                rootScene.localPosition += new Vector3(0f, under, 0f);
            Vector3 back = Stands * Vector3.back;
            ShinOnFloor(kneeL, roleBone[RFootL], roleBone[RBallL], floor, back);
            ShinOnFloor(kneeR, roleBone[RFootR], roleBone[RBallR], floor, back);
        }

        // a shin is turned up about its knee until the foot, turned as the clips have it (flat, on its toes, along the floor),
        // stands on the floor: the way the shin points over it, and the more it has to be turned the more to `back` (straight
        // down it points nowhere)
        static void ShinOnFloor(Transform knee, Transform ankle, Transform ball, float floor, Vector3 back)
        {
            if (ankle == null || ball == null)
                return;
            Vector3 k = knee.position, a = ankle.position, d = a - k;
            float y = floor + Mathf.Max(AnkleRest, BallRest + a.y - ball.position.y) - k.y;
            if (d.y >= y)
                return;
            float length = d.magnitude;
            Vector3 flat = new Vector3(d.x, 0f, d.z) + back * (y - d.y);
            y = Mathf.Clamp(y, -length, length);
            flat = flat.sqrMagnitude > 1e-6f ? flat.normalized : back;
            Quaternion foot = ankle.rotation;
            knee.rotation = Quaternion.FromToRotation(d, flat * Mathf.Sqrt(length * length - y * y) + new Vector3(0f, y, 0f)) * knee.rotation;
            ankle.rotation = foot;
        }

        // The trunk of a man who lies on his belly, as the lying clip has it: the turns of these bones on the ones they hang on
        // (they move by less than half a degree in it, by 4 to 6 in the crawl's). The clips of a throw, a heal and a punch are a
        // standing man's from the hips up: flat on the floor they would lay his face, his elbows and his hands into it.
        static readonly int[] TrunkChain = { RSpine1, RSpine2, RSpine3, RNeck, RHead };
        static readonly Quaternion[] TrunkLies =
        {
            new Quaternion(0.1992f, 0.0129f, 0.0020f, 0.9799f), new Quaternion(-0.1927f, 0.0131f, 0.0006f, 0.9812f),
            new Quaternion(-0.0382f, 0.0172f, 0.0030f, 0.9991f), new Quaternion(0.0407f, -0.0606f, -0.0071f, 0.9973f),
            new Quaternion(-0.4228f, -0.0835f, 0.0535f, 0.9008f),
        };

        const float ArmsAhead = 58f;                               // the lying chest looks this much more down than a standing one (degrees)

        // whatever a man who lies does with his arms, his trunk and his head stay as he lies; a throw and a punch go ahead and
        // up from him, not into the floor under his chest
        void LieOnFloor()
        {
            CharacterLocomotion loco = Locomotion;
            float prone = (float)loco.ProneAmount;
            if (prone <= 0f || !loco.TreeActive)
                return;
            CharacterAnimTree t = loco.Tree;
            float arms = (1f - t.LayerWeight(CharacterAnimTree.LayerThrow)) * (1f - t.LayerWeight(CharacterAnimTree.LayerPunchR)) *
                (1f - t.LayerWeight(CharacterAnimTree.LayerPunchL));
            float rest = arms * (1f - t.LayerWeight(CharacterAnimTree.LayerHeal));      // the share no such clip has in the pose
            if (rest >= 1f)
                return;
            float w = prone * (1f - rest * rest * rest);
            for (int i = 0; i < TrunkChain.Length; i++)
            {
                Transform b = roleBone[TrunkChain[i]];
                if (b != null)
                    b.localRotation = Quaternion.Slerp(b.localRotation, TrunkLies[i], w);
            }
            if (arms >= 1f || roleBone[RUpperL] == null || roleBone[RUpperR] == null)
                return;
            Quaternion up = Quaternion.AngleAxis(-ArmsAhead * prone * (1f - arms), Stands * Vector3.right);
            roleBone[RUpperL].rotation = up * roleBone[RUpperL].rotation;
            roleBone[RUpperR].rotation = up * roleBone[RUpperR].rotation;
        }

        const float HandClear = 0.025f, ElbowClear = 0.045f;    // the least a wrist, a knuckle and an elbow are over the floor (m)

        // the arms of a man who lies stay over the floor
        void ArmsOffFloor()
        {
            if (Locomotion.ProneAmount <= 0.0 || !holdR.Ok || !holdL.Ok)
                return;
            float floor = transform.position.y;
            Vector3 right = Stands * Vector3.right;
            ArmOffFloor(RUpperL, Lowest(RHandL, RIndexL, RPinkyL), floor, -right);
            ArmOffFloor(RUpperR, Lowest(RHandR, RIndexR, RPinkyR), floor, right);
        }

        float Lowest(int hand, int index, int pinky)
        {
            float y = roleBone[hand].position.y;
            if (roleBone[index] != null && roleBone[pinky] != null)
                y = Mathf.Min(y, Mathf.Min(roleBone[index].position.y, roleBone[pinky].position.y));
            return y;
        }

        // the hand is lifted straight up over the floor, turned as it is, and the elbow goes round the line from the shoulder to
        // the hand until it is over it, on the side it is on (`side`: the outer one)
        void ArmOffFloor(int arm, float lowest, float floor, Vector3 side)
        {
            Transform upper = roleBone[arm], lower = roleBone[arm + 1], hand = roleBone[arm + 2];
            float under = Mathf.Max(floor + HandClear - lowest, 0f);
            Vector3 s = upper.position, e = lower.position;
            if (under <= 0f && e.y >= floor + ElbowClear)
                return;
            hand.GetPositionAndRotation(out Vector3 h, out Quaternion turned);
            Vector3 u = e - s, l = h - e, to = h - s;
            to.y += under;
            float a = u.magnitude, b = l.magnitude, far = to.magnitude;
            if (a < 0.01f || b < 0.01f || far < 0.01f)
                return;
            Vector3 dir = to / far;
            float dist = Mathf.Clamp(far, Mathf.Abs(a - b) + 0.01f, (a + b) * 0.999f);
            float along = (a * a + dist * dist - b * b) / (2f * dist), round = Mathf.Sqrt(Mathf.Max(0f, a * a - along * along));
            Vector3 way = u - dir * Vector3.Dot(u, dir);
            way = way.sqrMagnitude > 1e-8f ? way.normalized : side;
            float low = floor + ElbowClear - s.y - dir.y * along, steep = Mathf.Sqrt(Mathf.Max(0f, 1f - dir.y * dir.y));
            if (round * way.y < low && round * steep > 1e-3f)
            {
                Vector3 up = (Vector3.up - dir * dir.y) / steep, across = Vector3.Cross(dir, up);
                float c = Mathf.Min(low / (round * steep), 1f), d = Mathf.Sqrt(1f - c * c);
                way = up * c + across * (Vector3.Dot(way + side * 0.5f, across) >= 0f ? d : -d);
            }
            Quaternion fore = lower.rotation;
            Vector3 elbow = dir * along + way * round;          // (off the shoulder)
            upper.rotation = Quaternion.FromToRotation(u, elbow) * upper.rotation;
            lower.rotation = Quaternion.FromToRotation(l, dir * dist - elbow) * fore;
            hand.rotation = turned;
        }

        // how far the head and the chest are off where they can be hit: the body's place follows (CharacterWeight.Centre), but not
        // what a dive or a stride adds to his lean (rad): it is over before he would be there
        void Centre(CharacterWeight w, Quaternion face, Vector3 origin, Vector3 shift, float dive, float crouch, float up, float delta)
        {
            Transform head = roleBone[RHead], a = roleBone[RSpine2], b = roleBone[RSpine3];
            if (head == null || a == null || b == null)
                return;
            Quaternion inv = Quaternion.Inverse(face);
            Vector3 h = inv * (head.position - origin) - shift, c = inv * ((a.position + b.position) * 0.5f - origin) - shift;
            CharacterWeight.Zones(crouch, ZonesTurn, out double headForward, out double headRight, out double chestForward, out double chestRight);
            headForward += dive * CharacterWeight.HEAD_GOES;
            chestForward += dive * CharacterWeight.CHEST_GOES;
            w.Centre((h.z - headForward) * up, (h.x - headRight) * up, (c.z - chestForward) * up, (c.x - chestRight) * up, delta);
        }

        // whether his legs are worth the work: he is drawn, and near enough to the camera
        bool LegsNear()
        {
            if (!DetailEnabled || !OpenEye())
                return true;
            return (transform.position - eyeAt).sqrMagnitude < LEGS_FAR * LEGS_FAR;
        }

        // turned `own` about a line of the body, then `yaw` to the right (degrees)
        static Quaternion Turn(float yaw, Vector3 line, float own) =>
            own == 0f ? Quaternion.AngleAxis(yaw, Vector3.up) : Quaternion.AngleAxis(yaw, Vector3.up) * Quaternion.AngleAxis(own, line);

        void TurnBone(int role, Vector3 axis, float lean, Quaternion turn)
        {
            Transform b = roleBone[role];
            if (b == null)
                return;
            Quaternion q = turn * b.rotation;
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

        // a lifted foot, so much of its lift lower
        static void Lower(ref Vector3 ankle, ref Vector3 ball, float floor, float share)
        {
            float lift = Mathf.Max(Mathf.Min(ball.y - BallRest, ankle.y - AnkleRest) - floor, 0f) * share;
            ankle.y -= lift;
            ball.y -= lift;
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

        void NoFaster(Quaternion face, float most, bool low)
        {
            NoFaster(RThighL, face, most, low, ref pointsL);
            NoFaster(RThighR, face, most, low, ref pointsR);
        }

        // its thigh no more than `most` (rad) from where it pointed the last time: the shin goes from there to where the ankle was to be.
        // So it is while he is low, and after it until the leg has come up with where it should be
        void NoFaster(int thigh, Quaternion face, float most, bool low, ref Vector3 pointed)
        {
            Transform hip = roleBone[thigh], knee = roleBone[thigh + 1], end = roleBone[thigh + 2];
            if ((!low && pointed == Vector3.zero) || hip == null || knee == null || end == null)
                return;
            Vector3 now = knee.position - hip.position, before = face * pointed, axis = Vector3.Cross(before, now);
            float over = Mathf.Atan2(axis.magnitude, Vector3.Dot(before, now)) - most;
            if (over > 0f && axis.sqrMagnitude > 1e-9f)
            {
                Vector3 ankle = end.position;
                Quaternion foot = end.rotation, back = Quaternion.AngleAxis(-over * Mathf.Rad2Deg, axis);
                now = back * now;
                hip.rotation = back * hip.rotation;
                knee.rotation = Quaternion.FromToRotation(end.position - knee.position, ankle - knee.position) * knee.rotation;
                end.rotation = foot;
            }
            else if (!low)
                now = Vector3.zero;
            pointed = Quaternion.Inverse(face) * now;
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
        // (to the stock the head turns on its neck, which gives back a little: its middle stays where he can be hit)
        static readonly double[] CheekWeights = { -0.3, 1.3 };

        // his cheek comes to the stock of a gun at his shoulder: the head so far down to it and so far over to its side (rad)
        const double CheekDown = 6.0 * System.Math.PI / 180.0, CheekOver = 5.0 * System.Math.PI / 180.0;

        // the head looks where the crosshair looks while the gun is low too (the chest hardly follows the camera then), a
        // little down to the gun he loads, and along the stock of the one he aims with
        void LookHead()
        {
            CharacterLocomotion loco = Locomotion;
            double up = 1.0 - loco.ProneAmount;
            double cheek = shape.Stock ? loco.GunRaised * GunWork.Smooth(loco.HoldWeight) * (1.0 - loco.Loading.Placed) * up : 0.0;
            double rest = (aimPitch * (1.0 - loco.PitchScale) * 0.75 - LooksAtGun * loco.Loading.Looks(Now())) * up;
            if (System.Math.Abs(rest) >= 0.0001)
                TurnChain(HeadChain, HeadWeights, BendAxis(), System.Math.Min(System.Math.Max(rest, -0.6), 0.6));
            if (cheek > 0.0)
            {
                TurnChain(HeadChain, CheekWeights, BendAxis(), -CheekDown * cheek);
                TurnChain(HeadChain, CheekWeights, Quaternion.AngleAxis(behind, Vector3.up) * AimRotation() * Vector3.forward, CheekOver * cheek);
            }
        }
    }
}
