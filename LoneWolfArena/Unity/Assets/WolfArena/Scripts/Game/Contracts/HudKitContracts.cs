// CONTRACT (the hud lane's own, read only): Assets/WolfArena/Scripts/Game/Contracts/HudKitContracts.cs
// What the HUD reads of the player and the fighters beyond IPlayerControls and IFighterView, each a narrow read-only
// view a fighter may implement (Player.cs and Bot.cs are the arena and combat lanes'); until one does, the HUD goes on
// without it (HudPlayer says how). IKitView: the weapon panel's and SWITCH's kit (fighter.gd weapons[i].ammo /
// .reserve, weapons.size(), awaiting_pick; next_weapon() and can_draw() are built on them): without it another slot
// shows its weapon's full kit and every carried weapon counts as one to draw. IHudFighterView: the HP block's full
// health and heal, the hit boxes the damage numbers, the red X and the gunshot alerts hang from, the minimap's yaw.
// IHudPlayerView: the camera's subject out of the round, the SPECTATING card's kit, the firing noise cue, the
// minimap's line of sight and the grenade's arc.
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

    /// Read-only view of a fighter for the HUD (fighter.gd), beyond IFighterView. Without it: Fighter.MAX_HP, no heal
    /// (the player's own Healing aside), the hit boxes at a standing fighter's heights over its feet, the yaw it is
    /// drawn at, and a footstep's footprint along that yaw.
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
        /// [Unity only] The feet are off the floor (the HUD's JUMP is on from the take-off to the landing).
        bool InAir => false;
    }

    /// Read-only view of the player for the HUD (player.gd), beyond IPlayerControls. Without it: no spectating, no kit
    /// at death, no noise cue, every fighter in front of the camera seen, no grenade arc (the centre dot alone).
    public interface IHudPlayerView
    {
        /// spectating_now(): out of the round, the fighter the camera follows (null otherwise).
        IFighterView SpectatingNow();
        /// kit_at_death: {"walls", "frags", "medkits"} the player carried when eliminated, {} otherwise.
        GDict KitAtDeath { get; }
        /// last_shot_time: the player's last shot, in seconds of the app's clock (Time.get_ticks_msec() / 1000; -99
        /// before the first). In Unity that clock is the registered IClock's TicksMs / 1000, else
        /// Time.realtimeSinceStartupAsDouble: the HUD reads it through UiTime.TicksMs.
        double LastShotTime { get; }
        /// can_see(point): nothing solid between the player's eyes and `point` (Unity space).
        bool CanSee(Vector3 point);
        /// grenade_arc(): where a frag thrown now would fly, Unity space, ending where it lands (empty: no grenade).
        Vector3[] GrenadeArc();
        /// arc_normal: the surface the last GrenadeArc() ends on (Unity space, unit length).
        Vector3 ArcNormal { get; }
        /// [Unity only] He stands in the water where no med kit is begun (FighterBase.InFlood; online as the room has it).
        bool InFlood => false;
    }
}
