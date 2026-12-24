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

        /// <summary>A handgun at the right hip (off the pelvis), the muzzle down.</summary>
        public static readonly CarryPlace AtHip = new CarryPlace(new GVec3(0.192f, -0.015f, -0.02f), new GVec3(0f, -0.985f, -0.17f), new GVec3(0f, -0.17f, 0.985f));

        /// <summary>
        /// On the way (off the right shoulder joint): a long gun beside the right flank, the muzzle up; a handgun before the
        /// right hip, the muzzle down.
        /// </summary>
        public static readonly CarryPlace BesideHim = new CarryPlace(new GVec3(0.105f, -0.335f, 0.01f), new GVec3(-0.10f, 0.86f, 0.50f), new GVec3(-0.80f, -0.34f, -0.50f));
        public static readonly CarryPlace BeforeHip = new CarryPlace(new GVec3(0.07f, -0.42f, 0.13f), new GVec3(0.05f, -0.80f, 0.60f), new GVec3(0.05f, 0.60f, 0.80f));

        /// <summary>
        /// In the left hand alone, off the left shoulder joint: where the hand's mark on the gun is, a long gun with its muzzle
        /// up to the left, a handgun low before the belly.
        /// </summary>
        public static readonly CarryPlace LongInLeft = new CarryPlace(new GVec3(0.035f, -0.265f, 0.245f), new GVec3(-0.42f, 0.55f, 0.72f), new GVec3(0.15f, 0.82f, -0.54f));
        public static readonly CarryPlace HandInLeft = new CarryPlace(new GVec3(0.095f, -0.325f, 0.215f), new GVec3(0.10f, -0.45f, 0.89f), new GVec3(0.05f, 0.89f, 0.45f));
    }
}
