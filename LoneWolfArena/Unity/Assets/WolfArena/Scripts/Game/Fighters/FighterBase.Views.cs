// Squad lane (unity/squad STEP 1): the hud lane's view of a fighter in DUO / SQUAD (ITeamFighterView, HudTeamContracts.cs;
// until it merges, HudViewShims.cs) over FighterBase's own team members (FighterBase.Team.cs: knocked, knock_hp,
// reviving), for the player and the bots alike; explicit where FighterBase's member of the same name is a double or a
// FighterBase. The other HUD views of a fighter are main's (IHudFighterView in FighterBase.cs, IKitView in Player.cs: hud
// F7); HudViewShims.cs stands in for them until the merge.
namespace WolfArena.Game
{
    public abstract partial class FighterBase : ITeamFighterView
    {
        float ITeamFighterView.KnockHp => (float)KnockHp;
        IFighterView ITeamFighterView.Reviving => reviving as IFighterView;
    }
}
