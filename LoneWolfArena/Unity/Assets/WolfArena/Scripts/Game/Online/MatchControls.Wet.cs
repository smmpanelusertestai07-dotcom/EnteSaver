// Where the room gives the player no med kit (combat.js useMedkit, inFlood): the HUD says so over the button.
namespace WolfArena.Game.Online
{
    public sealed partial class MatchControls
    {
        /// <summary>He stands in the water outside the zone.</summary>
        public bool InFlood => HasMe && View != null && View.Round.ZoneCloses && !View.InZone(Me.X, Me.Z, Me.Tick);
    }
}
