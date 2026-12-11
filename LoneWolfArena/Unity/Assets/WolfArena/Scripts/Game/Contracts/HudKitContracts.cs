// CONTRACT (the hud lane's own, read only): Assets/WolfArena/Scripts/Game/Contracts/HudKitContracts.cs
// What the HUD's weapon panel and its SWITCH button read of the player's kit beyond IPlayerControls (which gives the
// weapon in hand): every carried weapon's rounds and whether the round's gun is still being picked (fighter.gd
// weapons[i].ammo / .reserve, weapons.size(), awaiting_pick; next_weapon() and can_draw() are built on them). The
// player (Player.cs, the arena lane's) may implement it; until it does, the HUD shows another slot's rounds as its
// weapon's full kit and takes every carried weapon as one it may draw.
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
}
