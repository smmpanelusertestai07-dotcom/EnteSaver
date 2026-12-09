// World lane (lanes/world.txt STEP 1d, shared in STEP 1e): the shadow casters' clip position of the world shaders
// (WorldMap, WorldContainer), as URP's own ShadowCasterPass.hlsl computes it: the vertex pushed along the light and its
// normal by the light's shadow bias, then clamped to the near plane. Include it in a ShadowCaster pass that compiles
// the _CASTING_PUNCTUAL_LIGHT_SHADOW variant.
#ifndef WOLFARENA_WORLD_SHADOW_CASTER_INCLUDED
#define WOLFARENA_WORLD_SHADOW_CASTER_INCLUDED

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

// Set by URP for each shadow-casting light (ShadowUtils.SetupShadowCasterConstantBuffer), as its own
// ShadowCasterPass.hlsl declares them: the normal bias needs the light's direction.
float3 _LightDirection;
float3 _LightPosition;

float4 WorldShadowCasterPositionCS(float3 positionOS, float3 normalOS)
{
    float3 positionWS = TransformObjectToWorld(positionOS);
    float3 normalWS = TransformObjectToWorldNormal(normalOS);
#if _CASTING_PUNCTUAL_LIGHT_SHADOW
    float3 lightDirectionWS = normalize(_LightPosition - positionWS);
#else
    float3 lightDirectionWS = _LightDirection;
#endif
    return ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, lightDirectionWS)));
}

#endif
