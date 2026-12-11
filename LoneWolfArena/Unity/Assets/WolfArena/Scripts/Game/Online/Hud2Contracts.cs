// netarena lane: Assets/WolfArena/Scripts/Game/Online/Hud2Contracts.cs, assembly WolfArena.Game (namespace WolfArena.Game).
// TODO(hud2): a stand-in for the hud lane's own contract file, Scripts/Game/Contracts/HudKitContracts.cs, which is not
// on this lane's base. The three read-only views below carry the names and members that contract gives them, in the
// namespace the HUD looks them up in (WolfArena.Game), so the online match's controls and fighters (MatchControls,
// OnlineFighterView) implement them now. Delete this file when hud2's contract merges: the two files declare the same
// types, so the merge fails to compile until this one goes (nothing else changes: the members are the same).
// What each member means is player.gd's and fighter.gd's (the HUD reads them as hud.gd does):
//   IKitView         weapons.size(), weapons[i].ammo / .reserve, awaiting_pick (the weapon panel, SWITCH)
//   IHudFighterView  hp_max, healing, heal_left, head_position(), chest_position(), aim_yaw, velocity
//   IHudPlayerView   spectating_now(), kit_at_death, last_shot_time, can_see(point), grenade_arc(), arc_normal
using UnityEngine;
using WolfArena.Core;

namespace WolfArena.Game
{
    /// The player's kit for the HUD (kit index: GUN 0, FISTS 1, SIDE 2). TODO(hud2): hud2's contract replaces this.
    public interface IKitView
    {
        int KitSize { get; }
        int AmmoOf(int index);
        int ReserveOf(int index);
        bool AwaitingPick { get; }
    }

    /// A fighter for the HUD beyond IFighterView. TODO(hud2): hud2's contract replaces this.
    public interface IHudFighterView
    {
        float HpMax { get; }
        bool Healing { get; }
        float HealLeft { get; }
        Vector3 HeadPosition { get; }
        Vector3 ChestPosition { get; }
        float AimYawGodot { get; }
        Vector3 Velocity { get; }
    }

    /// The player for the HUD beyond IPlayerControls. TODO(hud2): hud2's contract replaces this.
    public interface IHudPlayerView
    {
        IFighterView SpectatingNow();
        GDict KitAtDeath { get; }
        double LastShotTime { get; }
        bool CanSee(Vector3 point);
        Vector3[] GrenadeArc();
        Vector3 ArcNormal { get; }
    }
}
