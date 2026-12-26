// Where a fighter's gun is when it is not at his shoulder or low in both hands, engine-free: on his back, a handgun at his
// right hip, on its way there round his right side, and before his chest in the left hand alone while the right one throws.
using System;

namespace WolfArena.Core.Rules.Character
{
    /// <summary>
    /// A place on the body for a gun: its grip off a bone (metres: x right, y up, z ahead, in that part of the body's own
    /// frame) and the ways its barrel and its top point there.
    /// </summary>
    public readonly struct CarryPlace
    {
        public readonly GVec3 At, Barrel, Top;

        public CarryPlace(GVec3 at, GVec3 barrel, GVec3 top)
        {
            At = at;
            Barrel = barrel;
            Top = top;
        }
    }

    public static class CarriedGun
    {
        /// <summary>
        /// A long gun flat on the back (off the upper chest bone): the muzzle over the left shoulder, the grip to the right
        /// for the hand that reaches for it. A long one lies lower, so that its middle stays on the back.
        /// </summary>
        public static CarryPlace OnBack(in GunShape s)
        {
            float middle = Math.Min(Math.Max((s.MuzzleZ - s.ButtBack) * 0.5f, 0.05f), 0.20f);
            return new CarryPlace(new GVec3(BackBarrel.x * -middle, BackBarrel.y * -middle + 0.02f, BackZ), BackBarrel, BackTop);
        }

        const float BackZ = -0.158f;
        static readonly GVec3 BackBarrel = new GVec3(-0.5f, 0.8660254f, 0f), BackTop = new GVec3(-0.8660254f, -0.5f, 0f);

        /// <summary>A handgun at the right hip (off the pelvis), beside the thigh, the muzzle down.</summary>
        public static readonly CarryPlace AtHip = new CarryPlace(new GVec3(0.222f, -0.015f, -0.02f), new GVec3(0.12f, -0.978f, -0.17f), new GVec3(0f, -0.171f, 0.985f));

        /// <summary>
        /// On its way between the chest and the back: where its grip is off the right shoulder joint, as his chest faces. A long
        /// gun goes out ahead of him as its muzzle comes up, and past his right side upright, its magazine away from him; a
        /// handgun goes round the front of the right hip.
        /// </summary>
        public static readonly GunPlace LongAhead = new GunPlace(0.128f, -0.276f, 0.353f, 56f, -22f, -24f);
        public static readonly GunPlace LongBeside = new GunPlace(0.266f, -0.209f, -0.086f, -50f, -72f, -8f);
        public static readonly GunPlace HandAhead = new GunPlace(0.108f, -0.336f, 0.204f, 8f, 48f, 0f);
        public static readonly GunPlace HandBeside = new GunPlace(0.179f, -0.354f, 0.084f, -20f, 55f, 2f);

        /// <summary>
        /// In the left hand alone: where the hand's mark on the gun is off the left shoulder joint, as his chest faces; a long
        /// gun lies across the chest, a handgun low before the belly.
        /// </summary>
        public static readonly GunPlace LongInLeft = new GunPlace(-0.093f, -0.244f, 0.275f, 69f, -9f, 15f);
        public static readonly GunPlace HandInLeft = new GunPlace(-0.005f, -0.316f, 0.263f, 27f, 25f, 0f);
    }
}
