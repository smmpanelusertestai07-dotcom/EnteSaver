// World lane (lanes/world.txt STEP 1d, shared in STEP 1e, its ambient STEP 1f's): the light of every lit world shader
// (WorldMap: the map's StandardMaterial3Ds; WorldContainer: map_kit.gd's container paint), so the two draw the same
// model. Include it after URP's Lighting.hlsl (Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl).
// Godot's StandardMaterial3D as URP draws it: the main light (the sun, with the graphics level's shadows) and the
// per-pixel additional lights (the fill) through URP's direct BRDF on Godot's diffuse (albedo x (1 - metallic)) and
// Godot's reflectance F0 (0.16 x metallic_specular^2 for dielectrics, the albedo for metals; URP's Lit fixes 0.04);
// the environment's ambient light (WorldAmbient) on the diffuse only (the Godot environment's reflected light is
// disabled: no reflections). sunLit 0 is a wall of a map that keeps the sun off its walls (MapStyle.WallsLit; map_builder.gd's
// sun and fill light leave LAYER_WALLS out of their cull masks). The fog and the tone are WorldLook.hlsl's (WorldOutputLit, at
// the end of each fragment), which needs the sun's
// light apart from the rest: Godot draws the sun in a pass of its own when it casts shadows. How much of its highlight a
// light gives is WORLD_SUN_SPECULAR's and WorldLightSpecular's.
// The lobby's stage has its own sums (WorldStage.hlsl), in the variants with _WORLD_STAGE; the short programs (WorldLook.hlsl:
// _WORLD_LOW, _WORLD_MEDIUM, _WORLD_HIGH) have theirs here (WorldShortLit): the map's two lights as numbers, without a loop over lamps.
// Ported from the Godot Engine (the dielectric reflectance F0 and the diffuse of light_compute:
// drivers/gles3/shaders/scene.glsl), MIT: Copyright (c) 2014-present Godot Engine contributors (see AUTHORS.md);
// Copyright (c) 2007-2014 Juan Linietsky, Ariel Manzur. The notice ships with the game (Assets/WolfArena/Licences.txt,
// "Godot Engine").
#ifndef WOLFARENA_WORLD_LIGHTING_INCLUDED
#define WOLFARENA_WORLD_LIGHTING_INCLUDED

#include "Assets/WolfArena/Shaders/WorldLook.hlsl"

// Set by MapLook.Apply with the rest of the look (zero until a map is built).
LOOK_NUMBERS _WorldAmbientHorizon; // rgb: the ambient light at n.y = 0
LOOK_NUMBERS _WorldAmbientBelow; // rgb: its slope in n.y below the horizon; the n.y^2 term is _WorldAmbientBelow2
LOOK_NUMBERS _WorldAmbientBelow2;
LOOK_NUMBERS _WorldAmbientAbove; // the same above the horizon
LOOK_NUMBERS _WorldAmbientAbove2;
float _WorldFillSpecular;        // the fill light's light_specular (MapStyle.FillSpecular; the lobby's lights': LobbyLook)

// How much a light's highlight counts: Godot's light_specular as its Compatibility renderer hands it to light_compute. A
// DirectionalLight3D's goes there once (its default is 1.0: the sun's; the Godot map's fill has 0.2), a lamp's twice
// (specular_amount = light_specular x 2.0; an OmniLight3D's and a SpotLight3D's default is 0.5). The game's own pictures
// of each: Goldens/World/highlight_dump.json, HighlightTests.
#define WORLD_SUN_SPECULAR 1.0
#define WORLD_LAMP_SPECULAR 1.0

// [sp-lineup] The punctual light Godot's Compatibility renderer draws in an additive pass of its own because it casts
// shadows (the lobby's key light from MEDIUM up: LobbyLook): xyz its position, w 1 while it does (0: none). WorldLit
// hands its light on where WorldOutputLit puts such a pass, and the main light, which then casts none, to the base pass.
float4 _WorldOwnLight;

// [sp-lineup] Whether the object's additional light i is _WorldOwnLight's (the same position).
bool WorldIsOwnLight(uint i)
{
    if (_WorldOwnLight.w < 0.5)
        return false;
#if USE_CLUSTER_LIGHT_LOOP
    int index = (int)i;
#else
    int index = GetPerObjectLightIndex(i);
#endif
#if USE_STRUCTURED_BUFFER_FOR_LIGHT_DATA
    float3 p = _AdditionalLightsBuffer[index].position.xyz;
#else
    float3 p = _AdditionalLightsPosition[index].xyz;
#endif
    float3 d = p - _WorldOwnLight.xyz;
    return dot(d, d) < 1e-4;
}

// How much the highlight of the object's additional light i counts: the map's fill's (the only directional one: URP keeps
// a 0 in its position's w) or a lamp's (a shot's flash, an explosion's light).
half WorldLightSpecular(uint i)
{
#if USE_CLUSTER_LIGHT_LOOP
    int index = (int)i;
#else
    int index = GetPerObjectLightIndex(i);
#endif
#if USE_STRUCTURED_BUFFER_FOR_LIGHT_DATA
    float lamp = _AdditionalLightsBuffer[index].position.w;
#else
    float lamp = _AdditionalLightsPosition[index].w;
#endif
    return lamp < 0.5 && _WorldLookOn > 0.5 ? (half)_WorldFillSpecular : (half)WORLD_LAMP_SPECULAR;
}

// The environment's ambient light for a surface facing normalWS (unit): the sky's light of the map's row (MapStyle.Sky),
// which depends only on the normal's height, as one quadratic in n.y below the horizon and one above (Godot's own sky
// ambient fits such a pair within 1/255: GodotRow). Without a map's look: Unity's ambient probe.
half3 WorldAmbient(half3 normalWS)
{
    if (_WorldLookOn < 0.5)
        return SampleSH(normalWS);
    float y = normalWS.y;
    float3 slope = y < 0.0 ? _WorldAmbientBelow.rgb + _WorldAmbientBelow2.rgb * y
                           : _WorldAmbientAbove.rgb + _WorldAmbientAbove2.rgb * y;
    return (half3)max(_WorldAmbientHorizon.rgb + slope * y, 0.0);
}

#if defined(_WORLD_STAGE)
#include "Assets/WolfArena/Shaders/WorldStage.hlsl"
#endif

#if defined(WORLD_SHORT)
// WHERE A PIXEL IS, for a short program: not its place but what is asked of it, worked out by the vertex program (each is one and the
// same sum of the place, the sun's shadow map too, so a triangle's corners are enough): the way to the camera, for the haze, the end
// of the shadows and a fighter's edge light, and from MEDIUM up the pixel's places in the near and the far part of the shadow map and
// in the sphere the near part reaches. A shader declares, sets and reads them with the three WORLD_SHORT_PLACES, and has then:
static half3 WorldToCamera;
static half WorldMetres;             // how long that way is
static half WorldHaze;               // how much of the pixel the haze takes
static half WorldSunSeen = 1.0;      // from MEDIUM up: how much of the sun's light reaches the pixel and then the camera

void WorldShortPlace(half3 toCamera, half fogged)
{
    WorldToCamera = toCamera;
    WorldMetres = sqrt(dot(toCamera, toCamera));
    WorldHaze = WorldShortHaze(WorldMetres, fogged);
    WorldSunSeen = half(1.0) - WorldHaze;
}
#endif

#if defined(WORLD_SHORT) && !defined(_WORLD_LOW) && (defined(_MAIN_LIGHT_SHADOWS) || defined(_MAIN_LIGHT_SHADOWS_CASCADE))
// How much of the sun a pixel sees: on MEDIUM one read, which the GPU itself smooths over four texels, on HIGH URP's four around the
// place; the shadows end where URP's do.
half WorldShortShadow(float3 near, float3 far, float3 middle, half receives)
{
#if defined(_MAIN_LIGHT_SHADOWS_CASCADE)
    float3 place = dot(middle, middle) < _CascadeShadowSplitSphereRadii.x ? near : far;
#else
    float3 place = near;
#endif
#if defined(_WORLD_HIGH)
    half4 reads;
    reads.x = SAMPLE_TEXTURE2D_SHADOW(_MainLightShadowmapTexture, sampler_LinearClampCompare, float3(place.xy + _MainLightShadowOffset0.xy, place.z));
    reads.y = SAMPLE_TEXTURE2D_SHADOW(_MainLightShadowmapTexture, sampler_LinearClampCompare, float3(place.xy + _MainLightShadowOffset0.zw, place.z));
    reads.z = SAMPLE_TEXTURE2D_SHADOW(_MainLightShadowmapTexture, sampler_LinearClampCompare, float3(place.xy + _MainLightShadowOffset1.xy, place.z));
    reads.w = SAMPLE_TEXTURE2D_SHADOW(_MainLightShadowmapTexture, sampler_LinearClampCompare, float3(place.xy + _MainLightShadowOffset1.zw, place.z));
    half shadow = dot(reads, half(0.25));
#else
    half shadow = SAMPLE_TEXTURE2D_SHADOW(_MainLightShadowmapTexture, sampler_LinearClampCompare, place);
#endif
    half ends = saturate(dot(WorldToCamera, WorldToCamera) * (half)_MainLightShadowParams.z + (half)_MainLightShadowParams.w);
    half counts = unity_OrthoParams.w > 0.5 ? half(0.0) : receives;       // (the top-down map has none: WorldLit)
    counts -= counts * ends;
    return shadow * counts + (half(1.0) - counts);
}
#define WORLD_SHORT_PLACES(a, b, c, d) half3 toCamera : TEXCOORD##a; float3 shadowNear : TEXCOORD##b; \
    float3 shadowFar : TEXCOORD##c; float3 shadowMiddle : TEXCOORD##d;
#define WORLD_SHORT_PLACES_OUT(output) \
    output.toCamera = (half3)GetWorldSpaceViewDir(output.positionWS); \
    output.shadowNear = mul(_MainLightWorldToShadow[0], float4(output.positionWS, 1.0)).xyz; \
    output.shadowFar = mul(_MainLightWorldToShadow[1], float4(output.positionWS, 1.0)).xyz; \
    output.shadowMiddle = output.positionWS - _CascadeShadowSplitSpheres0.xyz;
#define WORLD_SHORT_PLACES_IN(input, fogged, receives) WorldShortPlace(input.toCamera, fogged); \
    WorldSunSeen *= WorldShortShadow(input.shadowNear, input.shadowFar, input.shadowMiddle, receives);
#elif defined(WORLD_SHORT)
#define WORLD_SHORT_PLACES(a, b, c, d) half3 toCamera : TEXCOORD##a;
#define WORLD_SHORT_PLACES_OUT(output) output.toCamera = (half3)GetWorldSpaceViewDir(output.positionWS);
#define WORLD_SHORT_PLACES_IN(input, fogged, receives) WorldShortPlace(input.toCamera, fogged);
#else
#define WORLD_SHORT_PLACES(a, b, c, d)
#define WORLD_SHORT_PLACES_OUT(output)
#define WORLD_SHORT_PLACES_IN(input, fogged, receives)
#endif

#if defined(WORLD_SHORT)
// The map's fill light as two numbers (WorldShort.SetFill): the light itself is off while a short program draws (MapBuilder).
half4 _WorldFillDir;         // xyz: towards it
half4 _WorldFillLight;       // rgb: its colour x strength, linear
// 0 for what the fill light's culling mask leaves out, the walls (the material's _FillLit); a shader without one keeps the 1.
static half WorldFillLit = 1.0;

// Godot's normal map in fewer steps: normalize(mix(NORMAL, the mapped normal, normal_map_depth)), the mix worked out in the map's own
// space (relief: its normal there, 0 0 1 where it is flat).
half3 WorldShortRelief(half3 normalWS, half4 tangentWS, half3 relief, half depth)
{
    relief = relief * depth + half3(0.0, 0.0, half(1.0) - depth);
    return normalize(tangentWS.xyz * relief.x + cross(normalWS, tangentWS.xyz) * (tangentWS.w * relief.y) + normalWS * relief.z);
}

#if defined(_WORLD_HIGH)
// The sun's highlight as a factor of the reflectance: URP's DirectBRDFSpecular, r^2 / (d^2 x max(0.1, l.h^2) x (4 r + 2)) with
// d = n.h^2 x (r^2 - 1) + 1, h halfway between the ways to the sun and to the camera. Here h keeps its length (its square is `both`,
// four times l.h^2), and d is worked out as |n x h|^2 + (r x n.h)^2, the same without the difference of two numbers close to each other:
// so it is right in half numbers. WorldShort.Shine is the C# twin.
half WorldShortShine(half3 normalWS, half3 viewWS, half roughness)
{
    half r = max(roughness * roughness, half(0.0078125));
    half3 h = (half3)_MainLightPosition.xyz + viewWS, off = cross(normalWS, h);
    half both = dot(h, h), on = r * max(dot(normalWS, h), half(0.0));
    half k = r * both / max(dot(off, off) + on * on, half(0.0001));
    return min(k * k / ((half(4.0) * r + half(2.0)) * max(half(0.1), half(0.25) * both)), half(1000.0));
}
#endif

// WorldLit of a short program: the same sums, but the sun's highlight on HIGH alone (LOW and MEDIUM leave it out).
// On LOW, where the sun has no pass of its own, all of the light is what it returns.
half3 WorldShortLit(half3 albedo, half metallic, half specular, half roughness, half3 normalWS, half sunLit, out half3 sunLight)
{
    half3 diffuse = albedo * (half(1.0) - metallic);
    half y = normalWS.y;
    half3 slope = y < 0.0 ? _WorldAmbientBelow.rgb + _WorldAmbientBelow2.rgb * y : _WorldAmbientAbove.rgb + _WorldAmbientAbove2.rgb * y;
    half3 light = max(_WorldAmbientHorizon.rgb + slope * y, half(0.0));
    light += _WorldFillLight.rgb * (saturate(dot(normalWS, _WorldFillDir.xyz)) * (WorldFillLit * sunLit));
    half sun = saturate(dot(normalWS, (half3)_MainLightPosition.xyz)) * sunLit;
#if defined(_WORLD_LOW)
    light += _MainLightColor.rgb * sun;
    sunLight = 0.0;
#else
    half3 reflects = diffuse;
#if defined(_WORLD_HIGH)
    reflects += lerp((half3)(half(0.16) * specular * specular), albedo, metallic) * WorldShortShine(normalWS, WorldToCamera / WorldMetres, roughness);
#endif
    sunLight = reflects * (_MainLightColor.rgb * (sun * WorldSunSeen));
#endif
    return diffuse * light;
}
#endif

// The lit colour of a surface without its emission: albedo linear, normalWS unit (facing the viewer on a two-sided
// surface), receiveShadows 0 or 1 (disable_receive_shadows), sunLit 0 or 1. Returns the light of Godot's base pass (the
// ambient, the fill); sunLight is the sun's, shadowed (WorldOutputLit puts the two together as Godot does). [sp-lineup]
// With _WorldOwnLight set, sunLight is that light's instead and the sun's is in the base pass.
half3 WorldLit(half3 albedo, half alpha, half metallic, half specular, half roughness, half3 normalWS, float3 positionWS,
    half receiveShadows, half sunLit, out half3 sunLight)
{
#if defined(_WORLD_STAGE)
    return WorldStageLit(albedo, metallic, specular, roughness, normalWS, positionWS, receiveShadows, sunLit, sunLight);
#elif defined(WORLD_SHORT)
    return WorldShortLit(albedo, metallic, specular, roughness, normalWS, sunLit, sunLight);
#else
    half3 f0 = lerp((0.16h * specular * specular).xxx, albedo, metallic);
    half reflectivity = max(f0.r, max(f0.g, f0.b));
    BRDFData brdf;
    InitializeBRDFDataDirect(albedo, albedo * (1.0h - metallic), f0, reflectivity, 1.0h - reflectivity, 1.0h - roughness,
        alpha, brdf);

#if defined(MAIN_LIGHT_CALCULATE_SHADOWS)
    // the top-down map (an orthographic camera's picture) is a floor plan: a low sun's long shadows would look like things
    // that stand there
    if (unity_OrthoParams.w > 0.5)
        receiveShadows = 0.0h;
#endif
    half3 viewWS = GetWorldSpaceNormalizeViewDir(positionWS);
    Light sun = GetMainLight(TransformWorldToShadowCoord(positionWS), positionWS, half4(1, 1, 1, 1));
    sun.shadowAttenuation = lerp(1.0h, sun.shadowAttenuation, receiveShadows);
    sunLight = LightingPhysicallyBased(brdf, sun, normalWS, viewWS) * sunLit;
    half3 direct = 0.0h;
    half3 own = 0.0h;                // [sp-lineup] _WorldOwnLight's
#if defined(_ADDITIONAL_LIGHTS)
    uint count = GetAdditionalLightsCount();
    for (uint i = 0u; i < count; ++i)
    {
        Light light = GetAdditionalLight(i, positionWS, half4(1, 1, 1, 1));
        light.shadowAttenuation = lerp(1.0h, light.shadowAttenuation, receiveShadows);
        // URP's LightingPhysicallyBased (the sun's above: its highlight counts in full) with the light's own amount
        half3 radiance = light.color * (light.distanceAttenuation * light.shadowAttenuation
            * saturate(dot(normalWS, light.direction)));
        half3 reflects = brdf.diffuse;
        half highlight = WorldLightSpecular(i);
        UNITY_BRANCH
        if (highlight > 0.0h)            // (a map's fill can have none: MapStyle.FillSpecular)
            reflects += brdf.specular * DirectBRDFSpecular(brdf, normalWS, light.direction, viewWS) * highlight;
        half3 lit = reflects * radiance;
        if (WorldIsOwnLight(i))
            own += lit;
        else
            direct += lit;
    }
#endif
    half3 baseLight = WorldAmbient(normalWS) * brdf.diffuse + direct * sunLit;
    if (_WorldOwnLight.w > 0.5)
    {
        // [sp-lineup] the lobby: its sun casts no shadow (Godot's base pass), its key light does (a pass of its own)
        baseLight += sunLight;
        sunLight = own * sunLit;
    }
    return baseLight;
#endif
}

#endif
