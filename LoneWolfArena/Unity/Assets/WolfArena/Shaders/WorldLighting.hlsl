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
// The lobby's stage has its own sums (WorldStage.hlsl), in the variants with _WORLD_STAGE.
// Ported from the Godot Engine (the dielectric reflectance F0 and the diffuse of light_compute:
// drivers/gles3/shaders/scene.glsl), MIT: Copyright (c) 2014-present Godot Engine contributors (see AUTHORS.md);
// Copyright (c) 2007-2014 Juan Linietsky, Ariel Manzur. The notice ships with the game (Assets/WolfArena/Licences.txt,
// "Godot Engine").
#ifndef WOLFARENA_WORLD_LIGHTING_INCLUDED
#define WOLFARENA_WORLD_LIGHTING_INCLUDED

#include "Assets/WolfArena/Shaders/WorldLook.hlsl"

// Set by MapLook.Apply with the rest of the look (zero until a map is built).
float4 _WorldAmbientHorizon;     // rgb: the ambient light at n.y = 0
float4 _WorldAmbientBelow;       // rgb: its slope in n.y below the horizon; the n.y^2 term is _WorldAmbientBelow2
float4 _WorldAmbientBelow2;
float4 _WorldAmbientAbove;       // the same above the horizon
float4 _WorldAmbientAbove2;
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

// The lit colour of a surface without its emission: albedo linear, normalWS unit (facing the viewer on a two-sided
// surface), receiveShadows 0 or 1 (disable_receive_shadows), sunLit 0 or 1. Returns the light of Godot's base pass (the
// ambient, the fill); sunLight is the sun's, shadowed (WorldOutputLit puts the two together as Godot does). [sp-lineup]
// With _WorldOwnLight set, sunLight is that light's instead and the sun's is in the base pass.
half3 WorldLit(half3 albedo, half alpha, half metallic, half specular, half roughness, half3 normalWS, float3 positionWS,
    half receiveShadows, half sunLit, out half3 sunLight)
{
#if defined(_WORLD_STAGE)
    return WorldStageLit(albedo, metallic, specular, roughness, normalWS, positionWS, receiveShadows, sunLit, sunLight);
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
