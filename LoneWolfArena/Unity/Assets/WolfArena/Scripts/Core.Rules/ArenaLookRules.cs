// sp-lineup lane (audit F17): the match's look per graphics level without an engine, from the Godot game's
// scripts/arena.gd apply_graphics (the sun's shadow, the directional shadow atlas, the environment's glow, the 3D MSAA)
// and scripts/map_builder.gd apply_quality (the directional lights' soft-shadow filter) with _build_environment's glow
// values. The Unity arena follows the level for the sun's shadow, the shadow map and MSAA (Arena.ApplyGraphics: the
// level's URP asset); the soft-shadow filter is in URP's pipeline assets (Editor/ProjectSetup.cs), the glow a pass of its
// own (Game/World/GlowPass.cs, GlowRules): both read their per-level choices here.
using System;

namespace WolfArena.Core.Rules
{
    /// <summary>arena.gd apply_graphics' and map_builder.gd apply_quality's look per graphics level (LOW 0 .. EXTREME 3).</summary>
    public static class ArenaLookRules
    {
        /// <summary>Godot's directional soft-shadow filters the map uses (RenderingServer.ShadowQuality).</summary>
        public enum SoftFilter
        {
            /// <summary>SHADOW_QUALITY_SOFT_LOW: the Compatibility renderer's 5-tap PCF.</summary>
            SoftLow,
            /// <summary>SHADOW_QUALITY_SOFT_MEDIUM: 13 taps.</summary>
            SoftMedium,
        }

        /// <summary>map_builder.gd _build_environment: glow_intensity 0.55, glow_strength 1.0, glow_bloom 0.0,
        /// glow_hdr_threshold 1.05, GLOW_BLEND_MODE_SOFTLIGHT (the Compatibility renderer blends it as "screen").</summary>
        public const float GLOW_INTENSITY = 0.55f;
        public const float GLOW_STRENGTH = 1f;
        public const float GLOW_BLOOM = 0f;
        public const float GLOW_HDR_THRESHOLD = 1.05f;

        /// <summary>map_builder.gd _build_environment: tonemap_white 6.0 (MapLook.TONEMAP_WHITE), which the glow needs.</summary>
        public const float TONEMAP_WHITE = 6f;

        /// <summary>The graphics levels: LOW 0, MEDIUM 1, HIGH 2, EXTREME 3.</summary>
        public const int LEVELS = 4;

        static readonly float[] SCALE_3D = { 0.7f, 0.85f, 1f, 1f };

        /// <summary>clampi(g, 0, 3).</summary>
        public static int Level(long graphics) => (int)Math.Max(0L, Math.Min(graphics, LEVELS - 1));

        /// <summary>vp.scaling_3d_scale = [0.7, 0.85, 1.0, 1.0][clampi(g, 0, 3)].</summary>
        public static float Scale3D(int g) => SCALE_3D[Level(g)];

        // Unity's own (Tools/ported_from/world.txt): the most lines a level draws its 3D picture with.
        static readonly int[] LINES = { 540, 720, 900, 1080 };

        /// <summary>The most lines (pixels along the screen's short side) of a level's 3D picture in a match.</summary>
        public static int Lines(int g) => LINES[Level(g)];

        /// <summary>A level's 3D scale on a screen whose short side is `shortSide` pixels: its share of the screen, and never
        /// more than its Lines. A share alone let one level draw four times the pixels on one phone than on another.</summary>
        public static float Scale3D(int g, int shortSide) => PictureSize.Scale(Scale3D(g), Lines(g), shortSide);

        /// <summary>vp.msaa_3d = MSAA_2X if g >= 2 else MSAA_DISABLED: the samples, 1 for none.</summary>
        public static int Msaa(int g) => Level(g) >= 2 ? 2 : 1;

        /// <summary>sun.shadow_enabled = g >= 1.</summary>
        public static bool SunShadow(int g) => Level(g) >= 1;

        /// <summary>directional_shadow_atlas_set_size(4096 if g >= 3 else 2048, true): the sun's shadow map, in texels.</summary>
        public static int ShadowAtlas(int g) => Level(g) >= 3 ? 4096 : 2048;

        /// <summary>directional_soft_shadow_filter_set_quality(SOFT_MEDIUM if g >= 3 else SOFT_LOW): soft on every level
        /// that has the sun's shadow (from MEDIUM up), the finer filter on EXTREME.</summary>
        public static SoftFilter SunSoftFilter(int g) => Level(g) >= 3 ? SoftFilter.SoftMedium : SoftFilter.SoftLow;

        // Unity's own (Tools/ported_from/world.txt): the biggest shadow map a phone gets unless it holds a bigger one.
        const int SHADOW_MAP = 2048;

        /// <summary>The sun's shadow map on this phone, in texels: Godot's, but EXTREME's 4096 only where the phone holds it
        /// (`big`: PhoneHolds.BigShadow). It is four times the work and the memory of 2048 for an edge a little finer.</summary>
        public static int SunShadowMap(int g, bool big) => big ? ShadowAtlas(g) : Math.Min(ShadowAtlas(g), SHADOW_MAP);

        /// <summary>The sun's soft-shadow filter on this phone: EXTREME's finer one goes with the big map alone.</summary>
        public static SoftFilter SunShadowFilter(int g, bool big) => big ? SunSoftFilter(g) : SoftFilter.SoftLow;

        /// <summary>Unity's own (Tools/ported_from/world.txt): the most lamps besides the sun that light one object in a match, each
        /// worked out for every pixel of it. The sky's fill light is always one; on EXTREME alone three lamps of shots and blasts
        /// come to it, the brightest first.</summary>
        public static int Lamps(int g) => Level(g) >= 3 ? 4 : 1;

        /// <summary>env.environment.glow_enabled = g >= 1.</summary>
        public static bool Glow(int g) => Level(g) >= 1;

        /// <summary>Whether two levels draw as much on this phone: the 3D picture's size, its samples, the sun's shadow and the glow
        /// are the same. (EXTREME draws HIGH's picture on a screen of up to 900 lines where the big shadow is not held.)</summary>
        public static bool DrawAlike(int a, int b, int shortSide, bool big) =>
            Scale3D(a, shortSide) == Scale3D(b, shortSide) && Msaa(a) == Msaa(b) && Glow(a) == Glow(b)
            && SunShadow(a) == SunShadow(b) && SunShadowMap(a, big) == SunShadowMap(b, big);

        /// <summary>Without its glow (LOW) the renderer's 3D buffer is 8-bit and clips at 1.0 (MapLook.BufferClips).</summary>
        public static bool BufferClips(int g) => !Glow(g);
    }
}
