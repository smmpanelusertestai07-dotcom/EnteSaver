// Looks lane: the glow of the lobby and of the maps without an engine, as Godot's Compatibility renderer makes it from
// MEDIUM up (LobbyLookRules.Glow, ArenaLookRules.Glow: which levels; their GLOW_* values: each scene's own). The renderer
// keeps the frame before its tone map in a 3D buffer (linear_to_srgb of the scene's colours, up to 4.0), takes what is
// brighter than the threshold out of it into a picture half as large, makes that smaller three times and larger again,
// each step a little blur, and adds the result to the buffer ("screen") before it tones the frame. Scripts/Game/World/
// GlowPass.cs runs the steps, Shaders/Resources/Glow.shader draws them; Tests/Core.Rules/GlowRulesTests.cs does the same
// sums on a picture and compares them with Godot's frames (Goldens/World/glow_dump.json).
// One step of Godot's is left out: its last enlargement, from a quarter to a half of the frame. The frame reads the
// quarter-size picture itself: on the golden's pictures no pixel moves by more than a byte, and a phone draws one large
// pass less.
// Ported from the Godot Engine (drivers/gles3/effects/glow.cpp, drivers/gles3/shaders/effects/glow.glsl and post.glsl,
// drivers/gles3/storage/render_scene_buffers_gles3.cpp; Environment's glow defaults: scene/resources/environment.h), MIT:
// Copyright (c) 2014-present Godot Engine contributors (see AUTHORS.md); Copyright (c) 2007-2014 Juan Linietsky, Ariel
// Manzur. The notice ships with the game (Assets/WolfArena/Licences.txt, "Godot Engine").
using System;

namespace WolfArena.Core.Rules
{
    /// <summary>Godot's glow (glow.cpp, glow.glsl, post.glsl): its sizes and its few numbers.</summary>
    public static class GlowRules
    {
        /// <summary>Glow::Level levels[4]: how many sizes it blurs over.</summary>
        public const int SIZES = 4;

        /// <summary>The size the frame reads (0: a half, 1: a quarter): Godot's 0, one enlargement less here.</summary>
        public const int SHOWN = 1;

        /// <summary>The 3D buffer and the glow's pictures hold a quarter of their values, ten bits a colour: "we can fake a
        /// little HDR to do glow", up to 4.0.</summary>
        public const float LUMINANCE = 0.25f;

        /// <summary>glow_hdr_scale and glow_hdr_luminance_cap: neither scene sets them, so Godot's defaults.</summary>
        public const float HDR_SCALE = 2f;
        public const float HDR_LUMINANCE_CAP = 12f;

        /// <summary>check_glow_buffers: a side of the picture of size `size` (0..3) for a frame of `pixels`: halved each
        /// time, never under 4.</summary>
        public static int Side(int pixels, int size)
        {
            for (int i = 0; i <= size; i++)
                pixels = Math.Max(pixels >> 1, 4);
            return pixels;
        }

        /// <summary>srgb_white: tonemap_white as the buffer has it, the most a pixel can glow up to.</summary>
        public static float White(float tonemapWhite) => 1.055f * (float)Math.Pow(tonemapWhite, 1.0 / 2.4) - 0.055f;

        /// <summary>glow.glsl MODE_FILTER: how much of a pixel glows, by its brightest colour: from none at the threshold to
        /// all of it HDR_SCALE above, never less than glow_bloom.</summary>
        public static float Feedback(float brightest, float threshold, float bloom)
        {
            float t = Math.Max(0f, Math.Min((brightest - threshold) / HDR_SCALE, 1f));
            return Math.Max(t * t * (3f - 2f * t), bloom);
        }
    }
}
