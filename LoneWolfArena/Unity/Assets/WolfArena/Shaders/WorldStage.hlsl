// looks lane: the lobby stage's light (scripts/lobby.gd _build_stage) as Godot's Compatibility renderer computes it, for
// the lit world shaders while the lobby's stage is what a camera shows (the keyword _WORLD_STAGE: StageLight). The map's
// light goes on through URP's own sums (WorldLighting.hlsl's WorldLit), so a match pays nothing for this one: there
// the sun and one weak fill light a rough yard, and the two agree within what a screen shows. The stage is lit by five
// lamps close to polished metal under an evening sky, and there they do not:
//  - a lamp fades with the distance to the power of its own attenuation (1; the key light 0.8), not with its square, and
//    from the middle of its cone to the edge in a straight line (the face light: spot_angle_attenuation 1.6);
//  - its highlight is GGX with the exact visibility and Fresnel, at twice its light_specular (0.5; the face light 0.3;
//    the sun's 1.0 once);
//  - the sky lies on every surface as a reflection, blurred by the roughness (reflected_light_source, the
//    environment's default: the podium's plate is purple with it and black without): a small cube of Godot's own filter
//    (StageLight.Sky), its darkening by the ambient light and Lazarov's curve for how much of it a surface returns.
// Tests/Editor/StageLightTests.cs has these sums in C#, held to Godot's pictures of the stage
// (Goldens/World/stage_dump.json).
// Ported from the Godot Engine (light_compute, get_omni_spot_attenuation, light_process_spot, the shadow's normal offset,
// the radiance map's part of the fragment: drivers/gles3/shaders/scene.glsl), MIT: Copyright (c) 2014-present Godot
// Engine contributors (see AUTHORS.md); Copyright (c) 2007-2014 Juan Linietsky, Ariel Manzur. The notice ships with the
// game (Assets/WolfArena/Licences.txt, "Godot Engine").
#ifndef WOLFARENA_WORLD_STAGE_INCLUDED
#define WOLFARENA_WORLD_STAGE_INCLUDED

// Set by StageLight with the rest of the look: x the key light's attenuation, y the face light's highlight (twice its
// light_specular), z 1 / its spot_angle_attenuation, w the sun's light_specular.
float4 _WorldStageShape;
// The sky as the surfaces reflect it, sRGB as Godot stores it: Godot's radiance map from its third size on.
TEXTURECUBE(_WorldStageSky);
SAMPLER(sampler_WorldStageSky);

// Which of the lamps a light is, by what URP has of each (StageLightTests holds it): the face light is the only
// narrow cone (9 degrees: 1 / (1 - cos) = 81, the others' at most 9, an omni light's 0), the key light the only one that
// reaches further than 11 m.
#define WORLD_STAGE_NARROW 40.0
#define WORLD_STAGE_FAR (1.0 / 121.0)
// A lamp's shadow is looked up off the surface, along its normal: shadow_normal_bias (1) x 10 texels of the lamp's map
// (1024) for each metre to the lamp, less the more the surface faces it. So the hem of a shirt, a few centimetres off the
// shorts, throws no blot on them.
#define WORLD_STAGE_LIFT (10.0 / 1024.0)

struct WorldStageSurface
{
    float3 normal;
    float3 view;
    float3 diffuse;      // albedo x (1 - metallic)
    float3 f0;
    float f90;
    float alpha;         // roughness^2
    float NdotV;
};

// What a lamp of the colour 1 in the direction toLight (unit) gives: Godot's Lambert diffuse (a phone's: its
// force_lambert_over_burley) and its Schlick-GGX highlight times `highlight`.
float3 WorldStageLamp(WorldStageSurface s, float3 toLight, float highlight)
{
    float NdotL = saturate(dot(s.normal, toLight));
    float3 halfway = normalize(s.view + toLight);
    float NdotH = saturate(dot(s.normal, halfway));
    float LdotH = saturate(dot(toLight, halfway));
    float a = NdotH * s.alpha;
    float d = s.alpha / max(1.0 - NdotH * NdotH + a * a, 1e-7);
    float v = 0.5 / max(lerp(2.0 * NdotL * s.NdotV, NdotL + s.NdotV, s.alpha), 1e-6);
    float m = 1.0 - LdotH;
    float m2 = m * m;
    float3 f = s.f0 + (s.f90 - s.f0) * (m2 * m2 * m);
    return (s.diffuse + f * (d * d * v * highlight)) * NdotL;
}

int WorldStageLampIndex(uint i)
{
#if USE_CLUSTER_LIGHT_LOOP
    return (int)i;
#else
    return GetPerObjectLightIndex(i);
#endif
}

half4 WorldStageFade(int index)
{
#if USE_STRUCTURED_BUFFER_FOR_LIGHT_DATA
    return _AdditionalLightsBuffer[index].attenuation;
#else
    return _AdditionalLightsAttenuation[index];
#endif
}

// How much of the object's lamp i arrives at positionWS (no shadow in it), from where (unit) and from how far.
float WorldStageArrives(uint i, float3 positionWS, out float3 toLight, out float d)
{
    int index = WorldStageLampIndex(i);
#if USE_STRUCTURED_BUFFER_FOR_LIGHT_DATA
    float3 at = _AdditionalLightsBuffer[index].position.xyz;
    float3 axis = _AdditionalLightsBuffer[index].spotDirection.xyz;
#else
    float3 at = _AdditionalLightsPosition[index].xyz;
    float3 axis = _AdditionalLightsSpotDir[index].xyz;
#endif
    float4 fade = WorldStageFade(index);
    float3 away = at - positionWS;
    float d2 = max(dot(away, away), 1e-8);
    d = sqrt(d2);
    toLight = away / d;
    float n = d2 * fade.x;                       // (distance / range)^2
    float window = max(1.0 - n * n, 0.0);
    float reach = fade.x < WORLD_STAGE_FAR ? pow(d, -_WorldStageShape.x) : 1.0 / d;
    float rim = max(1.0 - saturate(dot(axis, toLight) * fade.z + fade.w), 1e-4);
    float cone = 1.0 - (fade.z > WORLD_STAGE_NARROW ? pow(rim, _WorldStageShape.z) : rim);
    return window * window * reach * cone;
}

float WorldStageHighlight(uint i)
{
    return WorldStageFade(WorldStageLampIndex(i)).z > WORLD_STAGE_NARROW ? _WorldStageShape.y : 1.0;
}

// The sky's reflection, under the ambient light `ambient` (the same from every side on the stage).
float3 WorldStageSky(WorldStageSurface s, float metallic, float roughness, float3 ambient)
{
    float3 toward = lerp(reflect(-s.view, s.normal), s.normal, roughness * roughness);
    float horizon = min(1.0 + dot(toward, s.normal), 1.0);
    float3 sky = WorldSrgbToLinear(SAMPLE_TEXTURECUBE_LOD(_WorldStageSky, sampler_WorldStageSky, toward,
        max(sqrt(roughness) * 5.0 - 2.0, 0.0)).rgb);
    float occlusion = min(dot(ambient, float3(0.3, 0.59, 0.11)) * 8.0, 1.0);
    occlusion = max(min((1.0 - roughness) * metallic * occlusion * 10.0, 1.0), occlusion);
    float4 r = roughness * float4(-1.0, -0.0275, -0.572, 0.022) + float4(1.0, 0.0425, 1.04, -0.04);
    float a = min(r.x * r.x, exp2(-9.28 * saturate(dot(s.normal, s.view)))) * r.x + r.y;
    float2 env = float2(-1.04, 1.04) * a + r.zw;
    return sky * (horizon * horizon * occlusion) * (env.x * s.f0 + env.y * clamp(50.0 * s.f0.g, metallic, 1.0));
}

// The rim light of a fighter's surface for a lamp of the colour 1 (Character.shader sets it before WorldLit): each lamp
// adds it with its own light, as light_compute does, so the lamps are gone through once.
static float3 WorldStageRim = 0.0;

// WorldLit on the stage: the light of Godot's base pass; `own` is that of the lamp with a pass of its own
// (_WorldOwnLight: the key light from MEDIUM up). The stage's sun casts no shadow.
half3 WorldStageLit(half3 albedo, half metallic, half specular, half roughness, half3 normalWS, float3 positionWS,
    half receiveShadows, half sunLit, out half3 own)
{
    WorldStageSurface s;
    s.normal = normalWS;
    s.view = GetWorldSpaceNormalizeViewDir(positionWS);
    s.diffuse = albedo * (1.0 - metallic);
    s.f0 = lerp((0.16 * specular * specular).xxx, albedo, metallic);
    s.f90 = saturate(50.0 * s.f0.g);
    s.alpha = (float)roughness * roughness;
    s.NdotV = max(dot(s.normal, s.view), 1e-4);

    float3 ambient = WorldAmbient(normalWS);
    float3 still = ambient * s.diffuse + WorldStageSky(s, metallic, roughness, ambient);
    Light sun = GetMainLight();
    float3 lamps = (WorldStageLamp(s, sun.direction, _WorldStageShape.w) + WorldStageRim) * sun.color;
    float3 apart = 0.0;
#if defined(_ADDITIONAL_LIGHTS)
    uint count = GetAdditionalLightsCount();
    for (uint i = 0u; i < count; ++i)
    {
        float3 toLight;
        float d;
        float arrives = WorldStageArrives(i, positionWS, toLight, d);
        float3 lifted = positionWS + s.normal * ((1.0 - abs(dot(s.normal, toLight))) * d * WORLD_STAGE_LIFT);
        Light light = GetAdditionalLight(i, lifted, half4(1, 1, 1, 1));      // (its colour and its shadow)
        arrives *= lerp(1.0h, light.shadowAttenuation, receiveShadows);
        float3 lit = (WorldStageLamp(s, toLight, WorldStageHighlight(i)) + WorldStageRim) * light.color * arrives;
        if (WorldIsOwnLight(i))
            apart += lit;
        else
            lamps += lit;
    }
#endif
    own = (half3)(apart * sunLit);
    return (half3)(still + lamps * sunLit);
}

#endif
