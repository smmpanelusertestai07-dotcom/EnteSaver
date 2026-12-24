// The gun's kick as one sees it: with every shot, one's own and another's, the gun goes back into the shoulder and its muzzle up,
// both hands with it, and lies where he aims again before the next shot (it lay as if nailed there: a shot was a line and a
// sound). A shotgun's and a sniper's is heavier and takes longer. Drawn only: where a shot leaves from and where it goes is the
// gun's place without it (MuzzlePosition).
using UnityEngine;
using WolfArena.Core.Rules.Character;
using WolfArena.Core.Rules.Combat;

namespace WolfArena.Game
{
    public sealed partial class CharacterModel
    {
        /// <summary>A shot's kick: the gun back (m), its muzzle up (degrees), and gone after this (s).</summary>
        public const float KICK_BACK = 0.03f, KICK_UP = 2f, KICK_S = 0.09f;

        /// <summary>... a shotgun's and a sniper's: higher and longer (farther back, and the stock is in his chest: GunClearOfBodyTests).</summary>
        public const float KICK_UP_BIG = 5f, KICK_S_BIG = 0.17f;

        double kickedAt = double.NegativeInfinity;
        bool kickBig;
        string kickGun;                            // the gun kickBig was asked for
        bool kicked;                               // the kick is in the gun's drawn place
        Vector3 kickMove;                          // ... in the gun's own space
        Quaternion kickTurn = Quaternion.identity;

        /// <summary>How much of a kick is left `t` s after the shot (0 to 1): all of it with the shot, softly gone after `whole` s.</summary>
        public static float KickLeft(double t, float whole)
        {
            if (!(t >= 0.0) || t >= whole)
                return 0f;
            float x = (float)t / whole;
            return 1f - x * x * (3f - 2f * x);
        }

        /// <summary>Whether a gun ("weapon_ar" ...) kicks as a shotgun and a sniper do.</summary>
        public static bool KicksBig(string gunModel)
        {
            if (gunModel == null || !gunModel.StartsWith("weapon_", System.StringComparison.Ordinal))
                return false;
            string c = Weapons.DefOrDefault(gunModel.Substring("weapon_".Length)).Class;
            return c == "SG" || c == "SNIPER";
        }

        // on_fire(): the gun in his hands kicks from now on
        void StartKick()
        {
            kickedAt = Now();
            if (kickGun == shape.Model)
                return;
            kickGun = shape.Model;
            kickBig = KicksBig(kickGun);
        }

        // this frame's kick, about the butt that lies at the shoulder (a handgun: about the grip); a gun still on its way up to
        // the shoulder goes back only as far as it is there: before, his chest is in the way
        void KickFrame()
        {
            float left = falling ? 0f : KickLeft(Now() - kickedAt, kickBig ? KICK_S_BIG : KICK_S);
            kicked = left > 0f;
            if (!kicked)
                return;
            kickTurn = Quaternion.AngleAxis(-left * (kickBig ? KICK_UP_BIG : KICK_UP), Vector3.right);
            Vector3 butt = shape.Stock ? new Vector3(0f, shape.ButtY, -shape.ButtBack) : Vector3.zero;
            float back = left * KICK_BACK * (float)Locomotion.GunRaised;
            kickMove = butt - kickTurn * butt - new Vector3(0f, 0f, back);
        }

        // a place of the gun with the frame's kick in it
        void Kick(ref Vector3 pos, ref Quaternion rot)
        {
            pos += rot * kickMove;
            rot *= kickTurn;
        }

        // the muzzle of the gun as it is drawn, without the kick
        Vector3 StillMuzzle()
        {
            if (!kicked)
                return weapon.position + weapon.rotation * muzzleLocal;
            Quaternion still = weapon.rotation * Quaternion.Inverse(kickTurn);
            return weapon.position + still * (muzzleLocal - kickMove);
        }
    }
}
