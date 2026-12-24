// The fall of a fighter who is out, on his bones: his joints are taken as the last picture drew them, whatever he did, and let
// go (FallingBody: the rules, engine-free); each picture turns the bones after them, the gun falls out of his hands and lies
// beside him. No clip: the Godot game's one fall was the same each time (Tools/ported_from/body.txt). Nothing is allocated.
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules.Character;

namespace WolfArena.Game
{
    public sealed partial class CharacterModel
    {
        const int Limbs = 4;                                    // the arms, then the legs: left, right
        const float LooksAbout = 2.4f, LooksLow = 0.45f, LooksHigh = 1.3f;      // m: how far for a wall, and how high
        const float LooksDown = 1.2f;                           // m: for the floor, from how high

        // a limb: its three bones, the joints they reach to, how each lies in the one before it
        struct Limb
        {
            public Vector3 Way0, Way1, Way2;
            public Quaternion Turn0, Turn1, Turn2;
        }

        readonly FallingBody fall = new FallingBody();
        readonly FallingGun fallGun = new FallingGun();
        readonly Limb[] limbs = new Limb[Limbs];
        bool falling, gunFalls;
        float fallSince;
        Vector3 pelvisAt, headWay, gunAt, gripIn, gunAside;
        Vector3 fallAt;                                         // where and how he stood (the joints' frame)
        Quaternion fallTurn;
        Quaternion pelvisIn, spine1In, spine1Up, spine2In, spine2Up, chestIn, neckIn, headIn, collarL, collarR, gunIn;

        static int falls;

        /// <summary>The fall of the fighter who is out (null while he is not).</summary>
        public FallingBody Fall => falling ? fall : null;

        /// <summary>Which of the many falls the next one is (0..1); below 0 (as in the game) another one each time.</summary>
        public double FallChance = -1.0;

        static GVec3 G(Vector3 v) => new GVec3(v.x, v.y, v.z);

        Vector3 HeadAxis() => roleBone[RHead].rotation * Vector3.up;

        // he is out: his joints are let go as they are drawn now. False: a body without them.
        bool StartFall()
        {
            falling = gunFalls = false;
            for (int r = 0; r <= RFootR; r++)
                if (roleBone[r] == null)
                    return false;
            if (roleBone[RBallL] == null || roleBone[RBallR] == null || !holdR.Ok || !holdL.Ok)
                return false;
            Quaternion inv = Quaternion.Inverse(transform.rotation);
            Vector3 origin = transform.position;
            GVec3[] at = fall.At;
            GVec3 Joint(int role) => G(inv * (roleBone[role].position - origin));
            at[FallingBody.HipL] = Joint(RThighL);
            at[FallingBody.HipR] = Joint(RThighR);
            at[FallingBody.Waist] = Joint(RSpine1);
            at[FallingBody.Chest] = Joint(RSpine3);
            at[FallingBody.ShoulderL] = Joint(RUpperL);
            at[FallingBody.ShoulderR] = Joint(RUpperR);
            at[FallingBody.Neck] = Joint(RNeck);
            at[FallingBody.Head] = G(inv * (roleBone[RHead].position + HeadAxis() * 0.10f - origin));
            at[FallingBody.ElbowL] = Joint(RLowerL);
            at[FallingBody.ElbowR] = Joint(RLowerR);
            at[FallingBody.HandL] = Joint(RHandL);
            at[FallingBody.HandR] = Joint(RHandR);
            at[FallingBody.KneeL] = Joint(RCalfL);
            at[FallingBody.KneeR] = Joint(RCalfR);
            at[FallingBody.AnkleL] = Joint(RFootL);
            at[FallingBody.AnkleR] = Joint(RFootR);
            at[FallingBody.ToeL] = Joint(RBallL);
            at[FallingBody.ToeR] = Joint(RBallR);

            // how the bones lie on them now
            Quaternion hips = HipsFrame(), chest = ChestFrame();
            Quaternion fromHips = Quaternion.Inverse(hips), fromChest = Quaternion.Inverse(chest);
            Quaternion Own(int role) => inv * roleBone[role].rotation;
            pelvisAt = fromHips * (inv * (roleBone[RPelvis].position - origin) - HipsMiddle());
            pelvisIn = fromHips * Own(RPelvis);
            spine1In = fromHips * Own(RSpine1);
            spine1Up = fromChest * Own(RSpine1);
            spine2In = fromHips * Own(RSpine2);
            spine2Up = fromChest * Own(RSpine2);
            chestIn = fromChest * Own(RSpine3);
            neckIn = fromChest * Own(RNeck);
            headIn = fromChest * Own(RHead);
            headWay = fromChest * V(at[FallingBody.Head] - at[FallingBody.Neck]);
            if (roleBone[RUpperL].parent != roleBone[RSpine3])
                collarL = fromChest * (inv * roleBone[RUpperL].parent.rotation);
            if (roleBone[RUpperR].parent != roleBone[RSpine3])
                collarR = fromChest * (inv * roleBone[RUpperR].parent.rotation);
            for (int i = 0; i < Limbs; i++)
            {
                LimbBones(i, out int a, out int b, out int c, out int p0, out int p1, out int p2, out int p3);
                Quaternion fromBody = i < 2 ? fromChest : fromHips, r0 = Own(a), r1 = Own(b);
                limbs[i].Turn0 = fromBody * r0;
                limbs[i].Way0 = fromBody * V(at[p1] - at[p0]);
                limbs[i].Turn1 = Quaternion.Inverse(r0) * r1;
                limbs[i].Way1 = Quaternion.Inverse(r0) * V(at[p2] - at[p1]);
                limbs[i].Turn2 = Quaternion.Inverse(r1) * Own(c);
                limbs[i].Way2 = i < 2 ? Vector3.forward : Quaternion.Inverse(r1) * V(at[p3] - at[p2]);
            }

            GVec3 shot = G(ShotAtMe()), run = G(Quaternion.AngleAxis(behind, Vector3.up) * new Vector3(Locomotion.Velocity.x, 0f, Locomotion.Velocity.y));
            LookAbout(inv, origin, shot, run);
            fall.Start(shot, run, FallChance >= 0.0 ? FallChance : ++falls * 0.61803398875 % 1.0);
            LetGoOfTheGun(inv, origin, V(run));
            fallSince = 0f;
            fallAt = origin;
            fallTurn = transform.rotation;
            falling = true;
            return true;
        }

        // the floor and the walls about him, once: a crate, a step, a slope, a wall he falls against
        void LookAbout(Quaternion inv, Vector3 origin, GVec3 shot, GVec3 run)
        {
            fall.Clear(shot, run);
            Quaternion root = transform.rotation;
            const int mask = 1 << Layers.World;
            for (int i = 0; i < FallingBody.Cells * FallingBody.Cells; i++)
            {
                Vector3 from = origin + root * V(fall.CellAt(i)) + Vector3.up * LooksDown;
                if (Physics.Raycast(from, Vector3.down, out RaycastHit floor, LooksDown + 8f, mask))
                    fall.SetFloor(i, floor.point.y - origin.y);
            }
            for (int i = 0; i < 16; i++)
            {
                Vector3 way = root * (Quaternion.AngleAxis((i & 7) * 45f, Vector3.up) * Vector3.forward);
                if (Physics.Raycast(origin + Vector3.up * (i < 8 ? LooksLow : LooksHigh), way, out RaycastHit wall, LooksAbout, mask) && Mathf.Abs(wall.normal.y) < 0.5f)
                {
                    Vector3 facing = inv * wall.normal;
                    facing.y = 0f;
                    fall.AddWall(G(inv * (wall.point - origin)), G(facing.normalized), i < 8 ? 0.9f : 9f);
                }
            }
        }

        static void LimbBones(int limb, out int a, out int b, out int c, out int p0, out int p1, out int p2, out int p3)
        {
            bool right = (limb & 1) == 1;
            if (limb < 2)
            {
                a = right ? RUpperR : RUpperL;
                p0 = right ? FallingBody.ShoulderR : FallingBody.ShoulderL;
                p1 = right ? FallingBody.ElbowR : FallingBody.ElbowL;
                p2 = p3 = right ? FallingBody.HandR : FallingBody.HandL;
            }
            else
            {
                a = right ? RThighR : RThighL;
                p0 = right ? FallingBody.HipR : FallingBody.HipL;
                p1 = right ? FallingBody.KneeR : FallingBody.KneeL;
                p2 = right ? FallingBody.AnkleR : FallingBody.AnkleL;
                p3 = right ? FallingBody.ToeR : FallingBody.ToeL;
            }
            b = a + 1;
            c = a + 2;
        }

        Vector3 HipsMiddle() => V((fall.At[FallingBody.HipL] + fall.At[FallingBody.HipR]) * 0.5f);

        Quaternion HipsFrame()
        {
            Vector3 right = V(fall.At[FallingBody.HipR] - fall.At[FallingBody.HipL]), up = V(fall.At[FallingBody.Waist]) - HipsMiddle();
            return Quaternion.LookRotation(Vector3.Cross(right, up), up);
        }

        Quaternion ChestFrame()
        {
            Vector3 right = V(fall.At[FallingBody.ShoulderR] - fall.At[FallingBody.ShoulderL]), up = V(fall.At[FallingBody.Neck] - fall.At[FallingBody.Chest]);
            return Quaternion.LookRotation(Vector3.Cross(right, up), up);
        }

        // one picture: the joints go on, the bones after them
        void FallDown(float delta)
        {
            fall.Step(delta);
            fallSince += delta;
            sideR.Ok = sideL.Ok = false;          // (his next round's elbows do not go round from here)
            Quaternion root = fallTurn;
            Vector3 origin = fallAt;
            GVec3[] at = fall.At;
            Quaternion hips = HipsFrame(), chest = ChestFrame();
            roleBone[RPelvis].SetPositionAndRotation(origin + root * (HipsMiddle() + hips * pelvisAt), root * hips * pelvisIn);
            roleBone[RSpine1].rotation = root * Quaternion.Slerp(hips * spine1In, chest * spine1Up, 0.33f);
            roleBone[RSpine2].rotation = root * Quaternion.Slerp(hips * spine2In, chest * spine2Up, 0.67f);
            Vector3 On(int joint) => origin + root * V(fall.At[joint]);
            Swing(roleBone[RSpine1], roleBone[RSpine3], On(FallingBody.Chest), 60f);
            roleBone[RSpine3].rotation = root * chest * chestIn;
            // (the shoulders go with the joints too: he had both arms ahead for his gun, and lies flat on them)
            for (int i = 0; i < 2; i++)
            {
                Transform arm = roleBone[i == 0 ? RUpperL : RUpperR], collar = arm.parent;
                if (collar == roleBone[RSpine3])
                    continue;
                collar.rotation = root * chest * (i == 0 ? collarL : collarR);
                Swing(collar, arm, On(i == 0 ? FallingBody.ShoulderL : FallingBody.ShoulderR), 45f);
            }
            Quaternion nod = Quaternion.FromToRotation(headWay, Quaternion.Inverse(chest) * V(at[FallingBody.Head] - at[FallingBody.Neck]));
            roleBone[RNeck].rotation = root * chest * Quaternion.Slerp(Quaternion.identity, nod, 0.5f) * neckIn;
            roleBone[RHead].rotation = root * chest * nod * headIn;
            float loose = Mathf.Clamp01(fallSince / 0.35f);
            Quaternion back = Quaternion.Inverse(root);
            for (int i = 0; i < Limbs; i++)
            {
                // (each bone from where it is drawn to where its joint ends: so an error at a shoulder is gone at the hand)
                LimbBones(i, out int a, out int b, out int c, out _, out int p1, out int p2, out int p3);
                Vector3 Drawn(int role) => back * (roleBone[role].position - origin);
                Quaternion r0 = Along(ref limbs[i].Way0, ref limbs[i].Turn0, i < 2 ? chest : hips, V(at[p1]) - Drawn(a));
                roleBone[a].rotation = root * r0;
                Quaternion r1 = Along(ref limbs[i].Way1, ref limbs[i].Turn1, r0, V(at[p2]) - Drawn(b));
                roleBone[b].rotation = root * r1;
                roleBone[c].rotation = root * (i < 2 ? r1 * Quaternion.Slerp(limbs[i].Turn2, i == 0 ? holdL.HandRest : holdR.HandRest, loose)
                    : Along(ref limbs[i].Way2, ref limbs[i].Turn2, r1, V(at[p3]) - Drawn(c)));
            }
            if (gunFalls && weapon != null)
            {
                Transform hand = roleBone[RHandR];
                Vector3 grip = back * (hand.position + hand.rotation * gripIn - origin);
                fallGun.Step(delta, G(grip), G(gunAside), fall);
                GunFrameNow(out Vector3 g, out Quaternion q);
                weapon.SetPositionAndRotation(origin + root * (g + q * gunAt), root * q * gunIn);
            }
        }

        // a bone turned so that `end` comes toward `to`, by `most` degrees
        static void Swing(Transform bone, Transform end, Vector3 to, float most)
        {
            Vector3 at = bone.position;
            bone.rotation = Quaternion.RotateTowards(Quaternion.identity, Quaternion.FromToRotation(end.position - at, to - at), most) * bone.rotation;
        }

        // a bone that points `way` now, turned with the one before it and swung from where it pointed, never about itself
        static Quaternion Along(ref Vector3 was, ref Quaternion turn, Quaternion before, Vector3 way)
        {
            Vector3 now = Quaternion.Inverse(before) * way;
            if (now.sqrMagnitude > 1e-8f && was.sqrMagnitude > 1e-8f)
            {
                turn = (Quaternion.FromToRotation(was, now) * turn).normalized;
                was = now;
            }
            return before * turn;
        }

        void LetGoOfTheGun(Quaternion inv, Vector3 origin, Vector3 run)
        {
            if (weapon == null || !weapon.gameObject.activeSelf)
                return;
            Vector3 At(Vector3 local) => inv * (weapon.TransformPoint(local) - origin);
            fallGun.At[FallingGun.Muzzle] = G(At(new Vector3(0f, shape.BoreY, shape.MuzzleZ)));
            fallGun.At[FallingGun.Butt] = G(At(new Vector3(0f, shape.Stock ? shape.ButtY : shape.BoreY, -Mathf.Max(shape.ButtBack, 0.05f))));
            fallGun.At[FallingGun.Grip] = G(At(new Vector3(0f, -0.10f, 0.02f)));
            GunFrameNow(out Vector3 g, out Quaternion q);
            Quaternion from = Quaternion.Inverse(q);
            gunAt = from * (inv * (weapon.position - origin) - g);
            gunIn = from * (inv * weapon.rotation);
            Transform hand = roleBone[RHandR];
            gripIn = Quaternion.Inverse(hand.rotation) * (origin + transform.rotation * V(fallGun.At[FallingGun.Grip]) - hand.position);
            gunAside = new Vector3(0.7f, 0.2f, 0.1f);           // (to his right, so that he does not lie on it)
            fallGun.Start(G(run * 0.6f));
            gunFalls = true;
        }

        void GunFrameNow(out Vector3 at, out Quaternion turn)
        {
            Vector3 m = V(fallGun.At[FallingGun.Muzzle]), b = V(fallGun.At[FallingGun.Butt]), g = V(fallGun.At[FallingGun.Grip]);
            at = (m + b) * 0.5f;
            turn = Quaternion.LookRotation(m - b, at - g);
        }

        void EndFall() => falling = gunFalls = false;
    }
}
