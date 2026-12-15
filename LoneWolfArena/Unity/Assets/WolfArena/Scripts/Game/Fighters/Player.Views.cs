// Squad lane (unity/squad STEP 1): spectating_now() as the HUD reads it (IHudPlayerView, HudKitContracts.cs): the fighter
// the eliminated player's camera follows (Player.Spectate.cs), for the SPECTATING card. The player's other HUD views are
// main's (Player.cs, hud F7; HudViewShims.cs until the merge). KEEP THIS FILE AT THE MERGE WITH MAIN and delete main's
// stand-in `IFighterView IHudPlayerView.SpectatingNow() => null;` in Player.cs instead (CS0111 while both stand): with
// main's line kept the HUD never shows whom the eliminated player watches (player.gd spectating_now).
namespace WolfArena.Game
{
    public sealed partial class Player : IHudPlayerView
    {
        IFighterView IHudPlayerView.SpectatingNow() => SpectatingNow() as IFighterView;
    }
}
