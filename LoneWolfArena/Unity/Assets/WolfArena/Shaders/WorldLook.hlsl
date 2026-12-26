// World lane (lanes/world.txt STEP 1f): the map's LOOK, map_builder.gd _build_environment's WorldEnvironment as Godot's
// Compatibility renderer (the game's renderer) draws it, for every world shader: the depth fog, then what its post pass
// does to a pixel (the exposure, the Filmic tone map, the brightness / contrast / saturation adjustment), here at the end
// of each shader's fragment, so the scene needs no extra pass. The values come from MapLook.Apply (MapBuilder.Build) as
// global shader values; without a map (_WorldLookOn 0) the colour stays linear and unfogged, as URP would draw it.
// Godot's own maths, its approximations included (linear_to_srgb, srgb_to_linear: the renderer's), so a pixel shows the
// byte Godot's frame shows: Goldens/World/look_dump.json and blend_dump.json, made by Godot's frames, and
// Tests/Game/World/MapLookTests.cs and MapBlendTests.cs check MapLook's C# twin of these functions (keep the two the same).
// HOW GODOT PUTS A PIXEL TOGETHER (Goldens/World/make_blend_dump.gd): the scene shader writes linear_to_srgb(fogged
// colour x exposure) into its 3D buffer and the post pass tones that buffer. A directional light that casts shadows (the
// map's sun from MEDIUM up: arena.gd apply_graphics) is drawn in an additive pass of its own, which adds
// linear_to_srgb(its light x (1 - fog)) to the buffer: much brighter than the same light in the base pass (a 0.2 grey in
// the sun: about 200 against 155). Without its glow (LOW) the buffer is 8-bit and clips at 1.0. WorldBuffer does all three
// (_WorldPasses, set by MapLook.SetLevel), exactly for an opaque surface.
// TWO WAYS TO DRAW IT, one switch (_WorldGlow, GlowPass.cs):
//  - with the glow, from MEDIUM up, as Godot: the camera's target is that 3D buffer (ten bits a colour, a quarter of the
//    values: up to 4.0), every shader writes its value of it (WorldWrite), URP blends there, and one pass at the end adds
//    the glow and tones the frame (Glow.shader), so blended surfaces come out as Godot's;
//  - without it (LOW, a camera that draws into a texture, a phone without the format, the glow switched off): each
//    fragment is toned here and nothing else runs. NOT THE SAME FOR BLENDED SURFACES then: URP blends the toned colours
//    (linear, in the camera's sRGB target). A black half-alpha patch over a 131/255 floor shows 94 and 58 in Godot;
//    MapBlendTests measures it per case (up to 58 bytes for black, 66 for a dim colour or an additive one over a dark
//    floor) and the decals' alpha curve (_AlphaCurve, MapLook.DECAL_ALPHA_CURVE) brings the black decals to within 10.
// LOW'S SHORT WAY (_WorldLow, WorldOutputLow): there every pixel of the world runs the whole tone, nine powers, on the phones
// whose GPU has the least to give. On LOW it is one curve of one number, so it is drawn as one: a fraction in the light's square
// root and a polynomial, within 1 byte of the long way everywhere (MapLook.LowDisplay, MapLookTests).
// THE SHORT PROGRAMS (_WORLD_LOW, _WORLD_MEDIUM, _WORLD_HIGH): a graphics level's own program, with the light and the way out it shows and
// nothing it would work out and throw away. StageLight.Follow turns one of them on for each camera, WorldShort.cs says when; with
// none of them on every shader draws the long way above. Here: WorldShortOut, in WorldOutputLit; the light: WorldLighting.hlsl.
// THEY WORK IN HALF NUMBERS, which cost a phone's graphics chip half of full ones; full are the places of things, their distances and
// the places in the shadow map. One full number makes a whole sum a full one: so half(0.5) and not 0.5h (Unity's shader compiler
// takes that for a full number), and the look's numbers below are half numbers there (WorldShortTests holds the finished text to it).
// Ported from the Godot Engine (linear_to_srgb, srgb_to_linear and tonemap_filmic: drivers/gles3/shaders/tonemap_inc.glsl;
// the post pass's order and adjustments: drivers/gles3/shaders/effects/post.glsl; the depth fog of fog_process and the
// additive light pass: drivers/gles3/shaders/scene.glsl), MIT: Copyright (c) 2014-present Godot Engine contributors (see
// AUTHORS.md); Copyright (c) 2007-2014 Juan Linietsky, Ariel Manzur. The notice ships with the game
// (Assets/WolfArena/Licences.txt, "Godot Engine").
#ifndef WOLFARENA_WORLD_LOOK_INCLUDED
#define WOLFARENA_WORLD_LOOK_INCLUDED

#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
#include "Assets/WolfArena/Shaders/ShortCurve.hlsl"

#if defined(_WORLD_LOW) || defined(_WORLD_MEDIUM) || defined(_WORLD_HIGH)
#define WORLD_SHORT 1
#define LOOK_NUMBERS half4
#else
#define LOOK_NUMBERS float4
#endif

// Set by MapLook.Apply (Shader.SetGlobal*); zero until a map is built.
float _WorldLookOn;          // 1 while a map's look is on
float4 _WorldPasses;         // x: 1 when the sun has a pass of its own (it casts shadows), y: 1 when the 3D buffer clips at 1.0
LOOK_NUMBERS _WorldFogColor; // rgb: fog_light_color (linear) x fog_light_energy; w: [sp-lineup] the exponential fog's
                             // density (FOG_MODE_EXPONENTIAL: the lobby's, LobbyLook), 0 for the depth fog (the map's)
LOOK_NUMBERS _WorldFogParams; // x: fog_depth_begin, y: 1 / (fog_depth_end - fog_depth_begin), z: fog_depth_curve, w: fog_density
float4 _WorldTone;           // x: tonemap_exposure, y: 1 / filmic(tonemap_white), z: adjustment_brightness, w: how deep the dark
                             // parts of a map's picture are (MapStyle.Depth, a power; 0: as in the Godot game and in the lobby)
LOOK_NUMBERS _WorldAdjust;   // x: adjustment_contrast, y: adjustment_saturation
float _WorldGlow;            // 1 while the camera's target is the 3D buffer (GlowPass sets it for each camera)
float _WorldLow;             // 1 while a map's look draws on LOW (MapLook.SetLevel): the short way
half4 _WorldShortA;          // the last step's one curve (WorldShort.cs): its numbers a, b, c, d
half4 _WorldShortB;          // x: its number f, y: adjustment_saturation, z: the least it gives before that
float _WorldSlantMip;        // how many mip levels finer the floor's picture is read (negative; MapLook.SLANT_MIP), 0 where the
                             // graphics level has the slant filter

// Godot's linear_to_srgb ("Approximation from http://chilliant.blogspot.com/2012/08/srgb-approximations-for-hlsl.html";
// it expects non-negative input).
float3 WorldLinearToSrgb(float3 c)
{
    return max(1.055 * PositivePow(c, 0.416666667) - 0.055, 0.0);
}

// The sRGB value of a texture's colour, which the sampler has made linear: URP's LinearToSRGB (three powers) as a fraction in
// its square root, within 0.7 of a byte (MapLook.TexelSrgb).
half3 WorldTexelSrgb(half3 texel)
{
    half3 s = sqrt(texel);
    return s * (s * (s * half(74.882) + half(20.5001)) - half(0.0527)) / (s * (s * half(84.3097) + half(9.7737)) + half(1.0));
}

// Godot's srgb_to_linear (the same page's cubic).
#if defined(WORLD_SHORT)
half3 WorldSrgbToLinear(half3 c)
{
    return c * (c * (c * half(0.305306) + half(0.682171)) + half(0.0125229));
}
#else
float3 WorldSrgbToLinear(float3 c)
{
    return c * (c * (c * 0.305306011 + 0.682171111) + 0.012522878);
}
#endif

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
// The depth fog's amount at positionWS: pow(smoothstep(begin, end, distance), curve) x density; none in an orthographic
// camera's picture (the top-down map, taken from 30 m up: Godot's fog began beyond that).
// [sp-lineup] With _WorldFogColor.w set, the exponential fog (FOG_MODE_EXPONENTIAL, the lobby's: lobby.gd _build_stage)
// instead: fog_process's 1 - exp(min(0, -distance x density)).
float WorldFogAmount(float3 positionWS)
{
    float d = distance(positionWS, _WorldSpaceCameraPos);
    if (_WorldFogColor.w > 0.0)
        return 1.0 - exp(min(0.0, -d * _WorldFogColor.w));
    float t = unity_OrthoParams.w > 0.5 ? 0.0 : saturate((d - _WorldFogParams.x) * _WorldFogParams.y);
    return PositivePow(t * t * (3.0 - 2.0 * t), _WorldFogParams.z) * _WorldFogParams.w;
}

float3 WorldFog(float3 color, float3 positionWS)
{
    return lerp(color, _WorldFogColor.rgb, WorldFogAmount(positionWS));
}

// The scene shader's write into the 3D buffer: the exposure, then linear_to_srgb.
float3 WorldEncode(float3 color)
{
    return WorldLinearToSrgb(max(color * _WorldTone.x, 0.0));
}

// The post pass on a value of the 3D buffer, as sRGB 0..1: srgb_to_linear, the Filmic tone map over the white point,
// the brightness on linear values, linear_to_srgb, the contrast (and a map's depth, which is not Godot's) and saturation on sRGB.
float3 WorldPost(float3 buffer)
{
    float3 c = WorldSrgbToLinear(max(buffer, 0.0));
    c = WorldFilmic(c) * _WorldTone.y * _WorldTone.z;
    c = WorldLinearToSrgb(max(c, 0.0));
    c = lerp(0.5, c, _WorldAdjust.x);
    UNITY_BRANCH
    if (_WorldTone.w > 0.0)
        c = 1.06 * PositivePow(max(c, 0.0), _WorldTone.w);
    c = lerp(dot(float3(1.0, 1.0, 1.0), c) * (1.0 / 3.0), c, _WorldAdjust.y);
    return saturate(c);
}

// The same in one curve, for the last step of the finished picture (Glow.shader's Finish): the way back to linear light, the tone
// map, linear_to_srgb, the contrast and a map's depth are one fraction of the buffer's value, within half a byte of WorldPost for
// every grey and a byte (the lobby's most vivid colours: 1.3) for every colour. WorldShort.Tone is the C# twin.
half3 WorldShortTone(half3 e)
{
    half3 c = max((e * (e * _WorldShortA.x + _WorldShortA.y) + _WorldShortA.z)
        / (e * (e * _WorldShortA.w + _WorldShortB.x) + half(1.0)), _WorldShortB.z);
    half grey = (c.r + c.g + c.b) * half(0.333333);
    return saturate(grey + (c - grey) * _WorldShortB.y);
}

// What the frame shows for a linear scene colour (after its fog), as sRGB 0..1 (kept above 1.0 in the buffer: the glow
// is on).
float3 WorldDisplay(float3 color)
{
    return WorldPost(WorldEncode(color));
}

// The 3D buffer's value of a fragment: baseLight its colour with every light of Godot's base pass (the ambient, the
// fill, the emission; an unshaded colour), sunLight the sun's light, which Godot draws in a pass of its own when it casts
// shadows and in the base pass when it does not (LOW).
float3 WorldBuffer(float3 baseLight, float3 sunLight, float3 positionWS)
{
    float amount = WorldFogAmount(positionWS);
    float3 e;
    if (_WorldPasses.x > 0.5)
        e = WorldEncode(lerp(baseLight, _WorldFogColor.rgb, amount)) + WorldEncode(sunLight * (1.0 - amount));
    else
        e = WorldEncode(lerp(baseLight + sunLight, _WorldFogColor.rgb, amount));
    return _WorldPasses.y > 0.5 ? min(e, 1.0) : e;
}

// What a world shader returns for its value of the 3D buffer: that value (a quarter of it: GlowRules.LUMINANCE) when the
// target is the buffer, else what the frame shows. The camera's target is sRGB then (a linear-space project), so the
// display value goes back to linear and the GPU's encoding gives its byte.
float3 WorldWrite(float3 buffer)
{
    if (_WorldGlow > 0.5)
        return buffer * 0.25;
    return SRGBToLinear(WorldPost(buffer));
}

// What WorldWrite(WorldBuffer()) returns on LOW for the fogged light of a pixel, the short way: the tone of a buffer that clips
// at 1.0, the contrast, the depth, the saturation, and the display value made linear for the sRGB target. For the map's tone alone
// (an exposure of 1, a white of 6, a contrast of 1.06 and a depth of 1.2: MapLook's, whose twin of this is LowDisplay).
half3 WorldOutputLow(half3 light)
{
    half3 s = sqrt(saturate(light));
    half3 c = max(s * (half(4.76172) * s + half(0.22171)) - half(0.03578), half(0.0)) / (s * (half(3.82017) * s + half(0.80437)) + half(1.0));
    // the saturation, away from that colour's grey
    half saturation = (half)_WorldAdjust.y;
    c = saturate(c * saturation + (c.r + c.g + c.b) * ((half(1.0) - saturation) * half(0.333333)));
    return c * (c * (c * (c * (c * half(0.39368) - half(0.90669)) + half(1.12663)) + half(0.3318)) + half(0.06304));
}

#if defined(WORLD_SHORT)
// linear_to_srgb for the 3D buffer (WorldEncode, for the map's exposure of 1) as one fraction in the square root: within a tenth of
// a byte of what the frame shows for a value (WorldShort.Encode is the C# twin).
half3 WorldShortEncode(half3 x)
{
    x = max(x, half(0.0));
    half3 s = sqrt(x);
    return max((x * half(3.33885) + s * half(1.42982) - half(0.041466)) / (x * half(0.215418) + s * half(3.51005) + half(1.0)), half(0.0));
}

// How much of a pixel this far from the camera the haze takes: the depth fog of WorldFogAmount, whose curve is 1 (no power).
half WorldShortHaze(half metres, half fogged)
{
    half t = saturate(metres * _WorldFogParams.y - _WorldFogParams.x * _WorldFogParams.y);
    return t * t * (half(3.0) - half(2.0) * t) * (_WorldFogParams.w * (unity_OrthoParams.w > 0.5 ? half(0.0) : fogged));
}

// What a pixel of a map's surface returns, the short way: on LOW its whole light through the haze and the one curve above, else
// Godot's two layers for the 3D buffer, the base through the haze and the sun's (sunLight, the haze's part gone from it: nothing on
// LOW). A camera that draws into a picture has no buffer (the small map; a phone without the format): the last step is here then.
half3 WorldShortOut(half3 baseLight, half3 sunLight, half haze)
{
#if defined(_WORLD_LOW)
    return WorldOutputLow(lerp(baseLight, _WorldFogColor.rgb, haze));
#else
    half3 e = WorldShortEncode(lerp(baseLight, _WorldFogColor.rgb, haze)) + WorldShortEncode(sunLight);
    half3 shown;                       // (an else, not a second return: the compiler would work out both ways and take one)
    UNITY_BRANCH
    if (_WorldGlow > 0.5)
        shown = e * half(0.25);
    else
        shown = WorldShortLinear(WorldShortTone(e));
    return shown;
#endif
}
#endif

// The colour a lit world shader returns: fogged and shown as Godot shows it. Without a map's look: the colour as it is.
float3 WorldOutputLit(float3 baseLight, float3 sunLight, float3 positionWS)
{
#if defined(_WORLD_LOW)
    return WorldShortOut((half3)(baseLight + sunLight), 0.0, WorldShortHaze((half)distance(positionWS, _WorldSpaceCameraPos), half(1.0)));
#elif defined(WORLD_SHORT)
    half haze = WorldShortHaze((half)distance(positionWS, _WorldSpaceCameraPos), half(1.0));
    return WorldShortOut((half3)baseLight, (half3)sunLight * (half(1.0) - haze), haze);
#else
    if (_WorldLookOn < 0.5)
        return baseLight + sunLight;
    UNITY_BRANCH
    if (_WorldLow > 0.5)
        return WorldOutputLow((half3)lerp(baseLight + sunLight, _WorldFogColor.rgb, WorldFogAmount(positionWS)));
    return WorldWrite(WorldBuffer(baseLight, sunLight, positionWS));
#endif
}

// The same for a colour without the sun (unshaded surfaces, the barriers, the zone wall).
float3 WorldOutput(float3 color, float3 positionWS)
{
    return WorldOutputLit(color, 0.0, positionWS);
}

#endif
