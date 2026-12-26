// Looks lane: the softness of the map's sun shadow, map_builder.gd apply_quality's
// directional_soft_shadow_filter_set_quality (ArenaLookRules.SunSoftFilter), on URP's side: URP keeps the filter with the
// light, and a light that says nothing gets the coarsest one on every level. MapBuilder.ApplyQuality hands the sun and the
// level over (MapBuilder.SunShadowQuality). The rest of the shadow (its reach, its splits, its map) is in the levels' URP
// assets (Editor/ProjectSetup.cs LevelValues). Unity's own: EXTREME's finer filter only on a phone that holds its big map
// (ThisPhone.HoldsTheBigShadow; the map itself: GraphicsLevels.SunShadowMap).
using UnityEngine;
using UnityEngine.Rendering.Universal;
using WolfArena.Core.Rules;

namespace WolfArena.Game.World
{
    public static class SunShadow
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Install() => MapBuilder.SunShadowQuality = SetFilter;

        /// URP's filter for the graphics level `g`: its 4 taps for Godot's 5 (SOFT_LOW), its 9 for Godot's 13 (SOFT_MEDIUM, on
        /// EXTREME, on a phone that holds its big shadow map): each reaches about as far as Godot's.
        public static SoftShadowQuality Filter(int g) =>
            ArenaLookRules.SunShadowFilter(g, ThisPhone.HoldsTheBigShadow()) == ArenaLookRules.SoftFilter.SoftMedium
                ? SoftShadowQuality.Medium : SoftShadowQuality.Low;

        public static void SetFilter(Light sun, int g)
        {
            if (sun != null)
                sun.GetUniversalAdditionalLightData().softShadowQuality = Filter(g);
        }
    }
}
