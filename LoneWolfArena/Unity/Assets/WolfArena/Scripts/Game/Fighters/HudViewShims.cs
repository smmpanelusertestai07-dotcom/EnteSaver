// TODO(hud2): a stand-in for the hud lane's own contracts, Scripts/Game/Contracts/HudKitContracts.cs (IKitView,
// IHudFighterView, IHudPlayerView) and HudTeamContracts.cs (ITeamFighterView), which are not on this lane's base yet:
// the same interfaces with the same members, so that the fighters implement them now (FighterBase.Views.cs,
// Player.Views.cs). Delete this file (and its .meta) when those files merge: they declare the same types.
using UnityEngine;
using WolfArena.Core;

namespace WolfArena.Game
{
    /// Read-only view of the player's kit for the HUD (kit index: GUN 0, FISTS 1, SIDE 2).
    public interface IKitView
    {
        /// weapons.size(): the weapons carried (the fists and the sidearm come with the round's gun).
        int KitSize { get; }
        /// weapons[index].ammo (0 for an index not carried).
        int AmmoOf(int index);
        /// weapons[index].reserve (0 for an index not carried).
        int ReserveOf(int index);
        /// Fighter.awaiting_pick: the round's gun is still being picked (only the fists may be drawn).
        bool AwaitingPick { get; }
    }

    /// Read-only view of a fighter for the HUD (fighter.gd), beyond IFighterView.
    public interface IHudFighterView
    {
        /// hp_max: a room's HP rule (Fighter.MAX_HP, 200, otherwise).
        float HpMax { get; }
        /// healing: a medkit is being used.
        bool Healing { get; }
        /// heal_left: the seconds of healing still to come.
        float HealLeft { get; }
        /// head_position(): the head hit box's centre, Unity space.
        Vector3 HeadPosition { get; }
        /// chest_position(): the chest hit box's centre, Unity space.
        Vector3 ChestPosition { get; }
        /// aim_yaw: where it looks, Godot radians about +Y (0 faces Godot's -Z).
        float AimYawGodot { get; }
        /// velocity, Unity space (a footstep's footprint points along it).
        Vector3 Velocity { get; }
    }

    /// Read-only view of the player for the HUD (player.gd), beyond IPlayerControls.
    public interface IHudPlayerView
    {
        /// spectating_now(): out of the round, the fighter the camera follows (null otherwise).
        IFighterView SpectatingNow();
        /// kit_at_death: {"walls", "frags", "medkits"} the player carried when eliminated, {} otherwise.
        GDict KitAtDeath { get; }
        /// last_shot_time: the player's last shot, in seconds of the app's clock (-99 before the first): the
        /// registered IClock's TicksMs / 1000, else Time.realtimeSinceStartupAsDouble.
        double LastShotTime { get; }
        /// can_see(point): nothing solid between the player's eyes and `point` (Unity space).
        bool CanSee(Vector3 point);
        /// grenade_arc(): where a frag thrown now would fly, Unity space, ending where it lands (empty: no grenade).
        Vector3[] GrenadeArc();
        /// arc_normal: the surface the last GrenadeArc() ends on (Unity space, unit length).
        Vector3 ArcNormal { get; }
    }

    /// A fighter in DUO / SQUAD (fighter.gd): knocked and what is left of its knock HP, the teammate it revives.
    public interface ITeamFighterView
    {
        /// knocked: down on the floor, waiting for a revive.
        bool Knocked { get; }
        /// knock_hp: what is left of Fighter.KNOCK_HP (100) while knocked.
        float KnockHp { get; }
        /// reviving: the knocked teammate it revives now (null: none).
        IFighterView Reviving { get; }
    }
}
