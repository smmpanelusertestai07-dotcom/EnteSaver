// arena lane: Assets/WolfArena/Scripts/Game/Contracts/LastRoundContract.cs, assembly WolfArena.Game (namespace WolfArena.Game).
// What the HUD's weapon pick asks an arena beyond IArenaView: hud.gd _last_round tests arena.has_method("last_round"), so
// an arena without it still gets the panel (its header then names no rounds). The offline Arena and the online match's
// OnlineArenaView both have it: PICK FOR ROUNDS 1-2, WAITING FOR <NAME> TO PICK FOR ROUNDS 3-4.
namespace WolfArena.Game
{
    /// arena.gd last_round(), for the pick header (HUD.LastRound).
    public interface ILastRound
    {
        /// The round the match ends with at the latest.
        int LastRound();
    }
}
