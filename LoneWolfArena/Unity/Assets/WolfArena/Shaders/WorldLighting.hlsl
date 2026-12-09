// World lane (lanes/world.txt STEP 1d, shared in STEP 1e, its ambient STEP 1f's): the light of every lit world shader
// (WorldMap: the map's StandardMaterial3Ds; WorldContainer: map_kit.gd's container paint), so the two draw the same
// model. Include it after URP's Lighting.hlsl (Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl).
// Godot's StandardMaterial3D as URP draws it: the main light (the sun, with the graphics level's shadows) and the
// per-pixel additional lights (the fill) through URP's direct BRDF on Godot's diffuse (albedo x (1 - metallic)) and
// Godot's reflectance F0 (0.16 x metallic_specular^2 for dielectrics, the albedo for metals; URP's Lit fixes 0.04);
// the environment's ambient light (WorldAmbient) on the diffuse only (the Godot environment's reflected light is
// disabled: no reflections). sunLit 0 is a wall: map_builder.gd's sun and fill light leave LAYER_WALLS out of their cull
// masks. The fog and the tone are WorldLook.hlsl's (WorldOutput, at the end of each fragment).
#ifndef WOLFARENA_WORLD_LIGHTING_INCLUDED
#define WOLFARENA_WORLD_LIGHTING_INCLUDED

#include "Assets/WolfArena/Shaders/WorldLook.hlsl"

// Set by MapLook.Apply with the rest of the look (zero until a map is built).
float4 _WorldAmbientHorizon;     // rgb: the ambient light at n.y = 0
float4 _WorldAmbientBelow;       // rgb: its slope in n.y below the horizon; the n.y^2 term is _WorldAmbientBelow2
float4 _WorldAmbientBelow2;
float4 _WorldAmbientAbove;       // the same above the horizon
float4 _WorldAmbientAbove2;

// The environment's ambient light for a surface facing normalWS (unit): Godot's sky ambient (map_builder.gd: the
// procedural sky's radiance, ambient_light_energy 0.5), which depends only on the normal's height, as one quadratic in
// n.y below the horizon and one above (MapLook: fitted to Godot's frames, within 1/255). Without a map's look: Unity's
// ambient probe.
half3 WorldAmbient(half3 normalWS)
{
    if (_WorldLookOn < 0.5)
        return SampleSH(normalWS);
    float y = normalWS.y;
    float3 slope = y < 0.0 ? _WorldAmbientBelow.rgb + _WorldAmbientBelow2.rgb * y
                           : _WorldAmbientAbove.rgb + _WorldAmbientAbove2.rgb * y;
    return (half3)max(_WorldAmbientHorizon.rgb + slope * y, 0.0);
}

// The lit colour of a surface without its emission: albedo linear, normalWS unit (facing the viewer on a two-sided
// surface), receiveShadows 0 or 1 (disable_receive_shadows), sunLit 0 or 1.
half3 WorldLit(half3 albedo, half alpha, half metallic, half specular, half roughness, half3 normalWS, float3 positionWS,
    half receiveShadows, half sunLit)
{
    half3 f0 = lerp((0.16h * specular * specular).xxx, albedo, metallic);
    half reflectivity = max(f0.r, max(f0.g, f0.b));
    BRDFData brdf;
    InitializeBRDFDataDirect(albedo, albedo * (1.0h - metallic), f0, reflectivity, 1.0h - reflectivity, 1.0h - roughness,
        alpha, brdf);

    half3 viewWS = GetWorldSpaceNormalizeViewDir(positionWS);
    Light sun = GetMainLight(TransformWorldToShadowCoord(positionWS), positionWS, half4(1, 1, 1, 1));
    sun.shadowAttenuation = lerp(1.0h, sun.shadowAttenuation, receiveShadows);
    half3 direct = LightingPhysicallyBased(brdf, sun, normalWS, viewWS);
#if defined(_ADDITIONAL_LIGHTS)
    uint count = GetAdditionalLightsCount();
    for (uint i = 0u; i < count; ++i)
    {
        Light light = GetAdditionalLight(i, positionWS, half4(1, 1, 1, 1));
        light.shadowAttenuation = lerp(1.0h, light.shadowAttenuation, receiveShadows);
        direct += LightingPhysicallyBased(brdf, light, normalWS, viewWS);
    }
#endif
    return WorldAmbient(normalWS) * brdf.diffuse + direct * sunLit;
}

#endif
