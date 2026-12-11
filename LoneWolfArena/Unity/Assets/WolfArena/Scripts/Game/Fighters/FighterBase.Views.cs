// Squad lane (unity/squad STEP 1): the hud lane's read-only views of a fighter (IKitView, IHudFighterView,
// ITeamFighterView: HudKitContracts.cs, HudTeamContracts.cs; until they merge, HudViewShims.cs) over FighterBase's own
// members, for the player and the bots alike. Explicit where a member of the same name is FighterBase's in another
// shape (a double, a method).
using UnityEngine;

namespace WolfArena.Game
{
    public abstract partial class FighterBase : IKitView, IHudFighterView, ITeamFighterView
    {
        // ------------------------------------------------------------------ IKitView

        /// <summary>weapons.size().</summary>
        public int KitSize => weapons.Count;

        /// <summary>weapons[index].ammo (0 for an index not carried).</summary>
        public int AmmoOf(int index) => index >= 0 && index < weapons.Count ? weapons[index].Ammo : 0;

        /// <summary>weapons[index].reserve (0 for an index not carried).</summary>
        public int ReserveOf(int index) => index >= 0 && index < weapons.Count ? weapons[index].Reserve : 0;

        // ------------------------------------------------------------------ IHudFighterView

        float IHudFighterView.HpMax => (float)HpMax;
        bool IHudFighterView.Healing => motion.Healing;
        float IHudFighterView.HealLeft => (float)HealLeft;
        Vector3 IHudFighterView.HeadPosition => HeadPosition();
        Vector3 IHudFighterView.ChestPosition => ChestPosition();
        float IHudFighterView.AimYawGodot => (float)motion.AimYaw;

        /// <summary>velocity in Unity space (the motion state's is Godot space, in the arena's own axes).</summary>
        Vector3 IHudFighterView.Velocity
        {
            get
            {
                Vector3 v = GodotSpace.ToUnity(motion.Velocity);
                Transform parent = transform.parent;
                return parent == null ? v : parent.TransformDirection(v);
            }
        }

        // ------------------------------------------------------------------ ITeamFighterView

        float ITeamFighterView.KnockHp => (float)KnockHp;
        IFighterView ITeamFighterView.Reviving => reviving as IFighterView;
    }
}
