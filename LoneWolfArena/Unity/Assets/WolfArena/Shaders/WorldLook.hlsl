// World lane (lanes/world.txt STEP 1f): the map's LOOK, map_builder.gd _build_environment's WorldEnvironment as Godot's
// Compatibility renderer (the game's renderer) draws it, for every world shader: the depth fog, then what its post pass
// does to a pixel (the exposure, the Filmic tone map, the brightness / contrast / saturation adjustment), here at the end
// of each shader's fragment, so the scene needs no extra pass. The values come from MapLook.Apply (MapBuilder.Build) as
// global shader values; without a map (_WorldLookOn 0) the colour stays linear and unfogged, as URP would draw it.
// Godot's own maths, its approximations included (linear_to_srgb, srgb_to_linear: the renderer's), so a pixel shows the
// byte Godot's frame shows: Goldens/World/look_dump.json, made by Godot's frames, and Tests/Game/World/MapLookTests.cs
// check MapLook's C# twin of these functions (keep the two the same).
// The glow (map_builder.gd: glow_enabled, intensity 0.55, glow_hdr_threshold 1.05) is not drawn: a blur of the frame needs
// a post pass. With its glow on the renderer keeps the scene above 1.0 (the tone map below sees it), and the glow adds
// light only around what passes 1.05 (the lamps, the barriers, sunlit white): 1 to 3 bytes on a lit patch of the golden.
#ifndef WOLFARENA_WORLD_LOOK_INCLUDED
#define WOLFARENA_WORLD_LOOK_INCLUDED

#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"

// Set by MapLook.Apply (Shader.SetGlobal*); zero until a map is built.
float _WorldLookOn;          // 1 while a map's look is on
float4 _WorldFogColor;       // rgb: fog_light_color (linear) x fog_light_energy
float4 _WorldFogParams;      // x: fog_depth_begin, y: 1 / (fog_depth_end - fog_depth_begin), z: fog_depth_curve, w: fog_density
float4 _WorldTone;           // x: tonemap_exposure, y: 1 / filmic(tonemap_white), z: adjustment_brightness, w: unused
float4 _WorldAdjust;         // x: adjustment_contrast, y: adjustment_saturation

// Godot's linear_to_srgb ("Approximation from http://chilliant.blogspot.com/2012/08/srgb-approximations-for-hlsl.html";
// it expects non-negative input).
float3 WorldLinearToSrgb(float3 c)
{
    return max(1.055 * PositivePow(c, 0.416666667) - 0.055, 0.0);
}

// Godot's srgb_to_linear (the same page's cubic).
float3 WorldSrgbToLinear(float3 c)
{
    return c * (c * (c * 0.305306011 + 0.682171111) + 0.012522878);
}

// GLSL's smoothstep as the GPU computes it, also with edge0 > edge1 (falling from 1 to 0 between them), which Godot's
// shaders use (the zone wall, the barriers) and GLSL ES leaves undefined: written out, so every phone's GPU computes what
// Godot's frames show. ZoneWall.GodotSmoothstep is the C# twin.
float WorldSmoothstep(float edge0, float edge1, float x)
{
    float t = saturate((x - edge0) / (edge1 - edge0));
    return t * t * (3.0 - 2.0 * t);
}

// Godot's tonemap_filmic before its division by the white point: John Hable's curve with Godot's constants and its
// exposure bias of 2 baked in (A = 0.22 x 2^2, B = 0.30 x 2).
float3 WorldFilmic(float3 x)
{
    const float A = 0.88;
    const float B = 0.6;
    const float C = 0.1;
    const float D = 0.2;
    const float E = 0.01;
    const float F = 0.3;
    return ((x * (A * x + C * B) + D * E) / (x * (A * x + B) + D * F)) - E / F;
}

// The depth fog (FOG_MODE_DEPTH): mix(colour, fog colour, pow(smoothstep(begin, end, distance), curve) x density), the
// distance from the camera (Godot's length(vertex)). The scene shader does it before anything else of the look.
float3 WorldFog(float3 color, float3 positionWS)
{
    float t = saturate((distance(positionWS, _WorldSpaceCameraPos) - _WorldFogParams.x) * _WorldFogParams.y);
    float amount = PositivePow(t * t * (3.0 - 2.0 * t), _WorldFogParams.z) * _WorldFogParams.w;
    return lerp(color, _WorldFogColor.rgb, amount);
}

// What the frame shows for a linear scene colour (after its fog), as sRGB 0..1: the scene shader's exposure and
// linear_to_srgb into the 3D buffer (kept above 1.0: the glow is on), then the post pass: srgb_to_linear, the Filmic
// tone map over the white point, the brightness on linear values, linear_to_srgb, the contrast and saturation on sRGB.
float3 WorldDisplay(float3 color)
{
    float3 c = WorldSrgbToLinear(WorldLinearToSrgb(max(color * _WorldTone.x, 0.0)));
    c = WorldFilmic(c) * _WorldTone.y * _WorldTone.z;
    c = WorldLinearToSrgb(max(c, 0.0));
    c = lerp(0.5, c, _WorldAdjust.x);
    c = lerp(dot(float3(1.0, 1.0, 1.0), c) * (1.0 / 3.0), c, _WorldAdjust.y);
    return saturate(c);
}

// The colour a world shader returns for a linear scene colour: fogged and shown as Godot shows it. The camera's target
// is sRGB (a linear-space project), so the display value goes back to linear and the GPU's encoding gives its byte.
// Without a map's look: the colour as it is.
float3 WorldOutput(float3 color, float3 positionWS)
{
    if (_WorldLookOn < 0.5)
        return color;
    return SRGBToLinear(WorldDisplay(WorldFog(color, positionWS)));
}

#endif
