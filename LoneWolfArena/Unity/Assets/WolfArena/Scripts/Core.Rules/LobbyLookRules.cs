// sp-lineup lane (F05): the lobby stage's look without an engine. Ported from the Godot game's scripts/lobby.gd:
// _build_stage's Environment (StageEnv: the Filmic tone map, the brightness / contrast / saturation adjustment, the fog,
// the glow) and _apply_quality's choices per graphics level (STAGE_QUALITY's 3D scale and MSAA, FXAA on LOW, and from
// MEDIUM up the glow, the key light's shadow and the dust motes), with the exponential fog as Godot's Compatibility
// renderer computes it (fog_process, FOG_MODE_EXPONENTIAL: the Environment's default fog mode). The world shaders draw
// the look (Scripts/Game/World/LobbyLook.cs sets their values); LobbyStage and LobbyEntry follow the level.
// Ported from the Godot Engine (fog_process's exponential fog: drivers/gles3/shaders/scene.glsl), MIT: Copyright (c)
// 2014-present Godot Engine contributors (see AUTHORS.md); Copyright (c) 2007-2014 Juan Linietsky, Ariel Manzur. The
// notice ships with the game (Assets/WolfArena/Licences.txt, "Godot Engine").
using System;

namespace WolfArena.Core.Rules
{
    /// <summary>lobby.gd's stage look: StageEnv's values and what each graphics level draws of it.</summary>
    public static class LobbyLookRules
    {
        // ---------------------------------------------------------------- _build_stage's Environment

        /// <summary>tonemap_mode FILMIC, tonemap_exposure 0.95, tonemap_white 4.0: "roll off highlights (white outfits)
        /// instead of clipping".</summary>
        public const float TONEMAP_EXPOSURE = 0.95f;
        public const float TONEMAP_WHITE = 4f;

        /// <summary>adjustment_enabled: brightness (Godot's default 1.0), contrast 1.1, saturation 1.18.</summary>
        public const float ADJUSTMENT_BRIGHTNESS = 1f;
        public const float ADJUSTMENT_CONTRAST = 1.1f;
        public const float ADJUSTMENT_SATURATION = 1.18f;

        /// <summary>fog_enabled: fog_light_color (sRGB), fog_light_energy (Godot's default 1.0),
        /// fog_density 0.0045, fog_sky_affect 0 (the sky stays clear), the fog mode Godot's default, exponential. The colour is
        /// the game's own: a monsoon haze, slate green and light, not lobby.gd's (0.86, 0.58, 0.5) of a dusk
        /// (Tools/ported_from/look.txt, THE LOBBY'S YARD).</summary>
        public const float FOG_R = 0.60f, FOG_G = 0.67f, FOG_B = 0.67f;
        public const float FOG_LIGHT_ENERGY = 1f;
        public const float FOG_DENSITY = 0.0045f;
        public const float FOG_SKY_AFFECT = 0f;

        /// <summary>glow_intensity 0.55, glow_bloom 0.06, glow_hdr_threshold 1.0: "glow on from MEDIUM (_apply_quality)".</summary>
        public const float GLOW_INTENSITY = 0.55f;
        public const float GLOW_BLOOM = 0.06f;
        public const float GLOW_HDR_THRESHOLD = 1f;

        /// <summary>Light3D.light_specular as the stage's lights keep it: Godot's default 0.5 (KeyLight, RimLight,
        /// RimLight2, FillLight); face_light() sets 0.3.</summary>
        public const float LIGHT_SPECULAR = 0.5f;
        public const float FACE_LIGHT_SPECULAR = 0.3f;

        // ---------------------------------------------------------------- _apply_quality

        /// <summary>The graphics levels STAGE_QUALITY has: LOW 0, MEDIUM 1, HIGH 2, EXTREME 3.</summary>
        public const int LEVELS = 4;

        static readonly float[] SCALE_3D = { 0.85f, 1f, 1f, 1f };
        static readonly int[] MSAA = { 1, 2, 2, 4 };

        /// <summary>clampi(int(Game.settings.graphics), 0, STAGE_QUALITY.size() - 1).</summary>
        public static int Level(long graphics) => (int)Math.Max(0L, Math.Min(graphics, LEVELS - 1));

        /// <summary>STAGE_QUALITY[g][0]: the 3D view's scale ("the stage [...] is a little lighter than the arena, so each
        /// level gets a bit more than in a match").</summary>
        public static float Scale3D(int g) => SCALE_3D[Level(g)];

        // Unity's own (Tools/ported_from/lobby.txt): the most lines the stage is drawn with, a step more than in a match
        // (ArenaLookRules.Lines) for the reason the share is: one hero, close by, and little else.
        static readonly int[] LINES = { 720, 900, 1080, 1080 };

        /// <summary>The most lines (pixels along the screen's short side) of the stage's 3D picture.</summary>
        public static int Lines(int g) => LINES[Level(g)];

        /// <summary>The stage's 3D scale on a screen whose short side is `shortSide` pixels: its share, never more than its
        /// Lines (ArenaLookRules.Scale3D).</summary>
        public static float Scale3D(int g, int shortSide) => PictureSize.Scale(Scale3D(g), Lines(g), shortSide);

        /// <summary>STAGE_QUALITY[g][1]: MSAA's samples, 1 for none ("MEDIUM (what AUTO picks on most phones) keeps 2x
        /// MSAA: [...] without it the hero's outline shows jagged steps on a phone"; EXTREME 4x).</summary>
        public static int Msaa(int g) => MSAA[Level(g)];

        /// <summary>The lamps besides its sun that the stage's hero stands in, on every level: key, two rims, fill, face. (Unity's
        /// URP takes an object's most lamps in one number, a match's levels have fewer: ArenaLookRules.Lamps.)</summary>
        public const int LAMPS = 5;

        /// <summary>"LOW has no MSAA but gets FXAA" (screen_space_aa FXAA if g == 0).</summary>
        public static bool Fxaa(int g) => Level(g) == 0;

        /// <summary>glow_enabled = g >= 1.</summary>
        public static bool Glow(int g) => Level(g) >= 1;

        /// <summary>key_light.shadow_enabled = g >= 1: "warm key from the side with the only shadow".</summary>
        public static bool KeyShadow(int g) => Level(g) >= 1;

        /// <summary>The dust motes: "CPU-simulated: LOW and VISUAL EFFECTS off drop them".</summary>
        public static bool Motes(int g, bool effects) => Level(g) >= 1 && effects;

        /// <summary>Without its glow (LOW) the renderer's 3D buffer is 8-bit and clips at 1.0 (MapLook.BufferClips: the
        /// same renderer, the same rule).</summary>
        public static bool BufferClips(int g) => !Glow(g);

        /// <summary>A light that casts shadows is drawn in an additive pass of its own by Godot's Compatibility renderer:
        /// the key light from MEDIUM up.</summary>
        public static bool KeyHasItsOwnPass(int g) => KeyShadow(g);

        // ---------------------------------------------------------------- the fog

        /// <summary>fog_process's exponential fog: how much of the fog's colour a surface `distance` metres from the
        /// camera takes, 1 - exp(min(0, -distance x fog_density)).</summary>
        public static float FogAmount(float distance) => (float)(1.0 - Math.Exp(Math.Min(0.0, -(double)distance * FOG_DENSITY)));
    }
}
