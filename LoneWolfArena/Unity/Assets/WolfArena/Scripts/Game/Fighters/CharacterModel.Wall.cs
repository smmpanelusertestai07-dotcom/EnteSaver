// A gun before a wall (25 Dec, the game's own: Tools/ported_from/body.txt). A man may stand a third of a metre from a wall, and his gun
// reaches farther: low across his chest its barrel points to his left, at his shoulder a metre ahead of him. It stood in the steel and
// came out on the other side. With a wall there he has it low, nearer to him and turned along the wall, as people do; a shot, or his aim,
// has it up at once. Only what is drawn: where his shots leave from is not asked here.
using UnityEngine;
using WolfArena.Core.Rules.Character;

namespace WolfArena.Game
{
    public sealed partial class CharacterModel
    {
        // He looks for a wall in every third picture, the figures in turns, and has the gun down or up again in an eighth of a second.
        const int WALL_EVERY = 3;
        const float WALL_EASE = 8f;
        // s after a shot in which he keeps it up
        const double WALL_SHOT_S = 0.6;
        // What stays between the gun and the wall and between his fists and the wall, and how far they come nearer to him for it at most (m:
        // he has a handgun farther before him than a rifle's grip).
        const float GUN_FREE = 0.04f, FISTS_FREE = 0.12f, FISTS_BACK = 0.28f;

        static int wallTurns;
        int wallWait = wallTurns++ % WALL_EVERY;
        double firedAt = double.NegativeInfinity;
        float wallNear;                                             // 0 no wall is in his gun's way .. 1 it is down for one
        bool wallThere;
        Vector3 wallAt, wallOut = Vector3.back;                     // a place on that wall, and the way out of it

        /// <summary>How far his gun is down because a wall is where it points (0 .. 1).</summary>
        public float WallNear => wallNear;

        // A picture's: now and then a look for a wall, and the gun as far down as that asks. `pos` and `rot`: where it is without one.
        void MindTheWall(Vector3 pos, Quaternion rot)
        {
            if (--wallWait <= 0)
            {
                wallWait = WALL_EVERY;
                wallThere = WallInTheWay(pos, rot, out RaycastHit hit);
                if (wallThere)
                {
                    wallAt = hit.point;
                    wallOut = hit.normal;
                }
            }
            wallNear = Mathf.MoveTowards(wallNear, wallThere ? 1f : 0f, poseDelta * WALL_EASE);
            Locomotion.PulledIn = GunWork.Smooth(wallNear);
        }

        // A wall (or a crate, a shield wall) between him and his gun's muzzle as it is now; and one where that would be with the gun up at
        // his shoulder, while nothing but the wall has it down.
        bool WallInTheWay(Vector3 pos, Quaternion rot, out RaycastHit hit)
        {
            hit = default;
            if (weapon == null || !weaponShown || onPage || falling || !Locomotion.TreeActive || Locomotion.Aiming || Locomotion.ProneAmount > 0.5
                || !Locomotion.Work.InHands || Locomotion.Loading.On || Now() - firedAt < WALL_SHOT_S || !LegsNear())
                return false;
            Vector3 middle = transform.position, muzzle = pos + rot * new Vector3(0f, shape.BoreY, shape.MuzzleZ);
            middle.y = muzzle.y;
            Vector3 way = muzzle - middle;
            float far = way.magnitude;
            if (far > 0.01f && Physics.Raycast(middle, way / far, out hit, far + GUN_FREE, Layers.CamMask, QueryTriggerInteraction.Ignore))
                return true;
            if (Locomotion.Raised <= 0.0)
                return false;
            Vector3 from = shape.Stock ? RolePosOr(RUpperR) : (RolePosOr(RUpperR) + RolePosOr(RUpperL)) * 0.5f;
            float reach = shape.MuzzleZ + (shape.Stock ? GunHold.ShoulderZ + shape.ButtBack : GunHold.HandZ);
            return Physics.Raycast(from, AimRotation() * Vector3.forward, out hit, reach + GUN_FREE, Layers.CamMask, QueryTriggerInteraction.Ignore);
        }

        // The gun at `pos` (its grip), turned as `rot`: nearer to him and along the wall, as far as it would stand in it.
        void AlongTheWall(ref Vector3 pos, ref Quaternion rot)
        {
            if (wallNear <= 0f)
                return;
            pos += wallOut * (Mathf.Clamp(FISTS_FREE - Vector3.Dot(pos - wallAt, wallOut), 0f, FISTS_BACK) * wallNear);
            // (from the grip straight to the muzzle, which lies over it: a gun on its side has its muzzle nearer to the wall than its
            // barrel's own way tells)
            Vector3 muzzle = new Vector3(0f, shape.BoreY, Mathf.Max(shape.MuzzleZ, 0.1f));
            float far = muzzle.magnitude, room = Mathf.Max(Vector3.Dot(pos - wallAt, wallOut) - GUN_FREE, 0f), may = Mathf.Min(room / far, 1f);
            Vector3 way = rot * (muzzle / far);
            if (-Vector3.Dot(way, wallOut) <= may)
                return;
            // (one that points straight at the wall goes to his left and down)
            Vector3 along = Vector3.ProjectOnPlane(way - transform.right * 0.2f + Vector3.down * 0.15f, wallOut).normalized;
            Vector3 to = along * Mathf.Sqrt(1f - may * may) - wallOut * may;
            rot = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(way, to), wallNear) * rot;
        }

        // How much nearer to him the gun comes then for his firing arm to reach it (a long one turned about its grip has that up to 6 cm
        // out of his hand).
        Vector3 ToHisArm(Vector3 pos, Quaternion rot)
        {
            if (wallNear <= 0f)
                return Vector3.zero;
            Vector3 way = roleBone[RUpperR].position - (pos + rot * GunFrame(KNUCKLES) - rot * GripR * rKnuckles);
            float over = way.magnitude - (holdR.Upper + holdR.Lower) * ArmFull;
            return over > 0f ? way.normalized * (over * wallNear) : Vector3.zero;
        }
    }
}
