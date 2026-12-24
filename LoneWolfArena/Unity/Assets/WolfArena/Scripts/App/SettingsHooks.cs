// What the SETTINGS pages show of the match's own screen and cannot draw themselves (they are in the UI's assembly, the HUD is not):
// the crosshair of the gun in hand, drawn by the HUD's own painter (HudCross), so the picture is always today's crosshair.
using UnityEngine;
using WolfArena.Save;
using WolfArena.UI;
using WolfArena.UI.Hud;

namespace WolfArena.App
{
    /// <summary>The settings pages' hooks (SettingsPanel.PaintCross), set before the first scene loads.</summary>
    public static class SettingsHooks
    {
        /// How far a walking player's shots spread, in screen heights: the picture of DYNAMIC shows the crosshair opened by it.
        const double WALKING = 0.021;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void BeforeTheFirstScene() => Install();

        public static void Install() => SettingsPanel.PaintCross = Cross;

        /// How far from the middle its forms stand (HUD.CrossWanted, for a player who walks).
        public static double Open(HudCross.Kind kind, bool widens) =>
            GameState.CROSSHAIR_SCALE * (kind == HudCross.Kind.Drop ? HudCross.OPEN_DROP : widens ? HudCross.Opening(WALKING) : HudCross.OPEN_FIXED);

        static void Cross(ICanvas2D ci, Vector2 c, double u, string gun, bool widens)
        {
            HudCross.Kind kind = HudCross.Of(HudKit.Crosshair(gun));
            HudCross.Draw(ci, c, u, kind, Open(kind, widens) * u, false);
        }
    }
}
