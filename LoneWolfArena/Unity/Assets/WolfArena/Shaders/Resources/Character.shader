// Chars lane: a fighter's surfaces (character_model.gd: the character's StandardMaterial3Ds after _fix_materials, and a
// bundle body's own material, bundle_body.gd) as one URP shader, lit as the map's are (WorldLighting.hlsl: the sun with
// the graphics level's shadows, the fill, Godot's diffuse and F0, the environment's ambient; WorldLook.hlsl: the fog and
// the tone), with what the map's materials do not use: the rim light (rim_enabled: rim 0.25, rim_tint 0.6 on every
// surface _fix_materials makes), a roughness / metallic map (a body's ORM: G and B), the glow map (a body's emission
// texture, EMISSION_OP_MULTIPLY with a white emission; our own looks': its colour, bands and end, Core.Rules LookGlow), grow (the ROOKIE tee's TEE_GROW_M) and the enemy outline's
// stencil (every surface of an outlined fighter writes OUTLINE_STENCIL: the hull, CharacterOutline.shader, shows only
// outside the silhouette). CharacterModel.Look.cs makes its materials.
// THE EDGE LIGHT (_Edge, CharacterEdge; not Godot's): in a match a light from behind and above lies on the rim of what is seen
// of each fighter, red on the other side's, teal on one's own, whatever he wears; it covers more of him the farther away he is.
// The rim as Godot's Compatibility renderer lights it (light_compute): per light, pow(max(1e-4, 1 - N.V), (1 -
// roughness) x 16) x rim x mix(1, albedo, rim_tint) x the light's colour, not shadowed (a directional light's is
// outside its attenuation, an omni light's by its distance), and later x albedo x (1 - metallic) with the diffuse. The
// renderer's lights carry energy x PI (non-physical units: Godot's diffuse divides it by PI again, URP's never
// multiplied), so the rim here is x PI. The sun's goes with the sun's light (WorldOutputLit: Godot draws a sun that casts
// shadows in a pass of its own).
// The albedo as the map's: the texture's sRGB value x the colour (sRGB, set raw), then srgb_to_linear (Godot's cubic);
// the glow map's sRGB value x the energy, then srgb_to_linear, as Godot converts its emission.
// Ported from the Godot Engine (light_compute's rim, the albedo's and the emission's conversion, the normal map's depth:
// drivers/gles3/shaders/scene.glsl; grow: BaseMaterial3D), MIT: Copyright (c) 2014-present Godot Engine contributors
// (see AUTHORS.md); Copyright (c) 2007-2014 Juan Linietsky, Ariel Manzur. The notice ships with the game
// (Assets/WolfArena/Licences.txt, "Godot Engine").
Shader "WolfArena/Character"
{
    Properties
    {
        _BaseColor ("Albedo colour (sRGB, as written)", Vector) = (1, 1, 1, 1)
        _BaseMap ("Albedo texture", 2D) = "white" {}
        [Normal] _BumpMap ("Normal map", 2D) = "bump" {}
        _BumpScale ("Normal map depth (0: none)", Float) = 0
        _OrmMap ("Roughness (G) and metallic (B) texture, linear", 2D) = "white" {}
        _Roughness ("Roughness", Range(0, 1)) = 1
        _Metallic ("Metallic", Range(0, 1)) = 0
        _Specular ("Specular (metallic_specular)", Range(0, 1)) = 0.5
        _Rim ("Rim", Float) = 0
        _RimTint ("Rim tint", Float) = 0
        _Edge ("Edge light: colour (linear), a: on", Vector) = (0, 0, 0, 0)
        _EdgeShape ("Edge light: cover near and far, from (m), 1 / (to - from)", Vector) = (0, 0, 0, 0)
        _Grow ("Grow along the normal (m)", Float) = 0
        _EmissionMap ("Emission texture (sRGB)", 2D) = "black" {}
        _EmissionEnergy ("Emission energy (white x the texture)", Float) = 0
        _EmissionTint ("Emission colour (sRGB, x the texture)", Vector) = (1, 1, 1, 1)
        _EmissionBand ("Its bands: a metre, a second, how deep; 8 / the metres it ends at (0: never)", Vector) = (0, 0, 0, 0)
        _EmissionWay ("How far it has come: from the height (m), its reach (m), 1 / its soft end (m)", Vector) = (0, 1000, 1, 0)
        [Toggle(_ALPHATEST_ON)] _AlphaClip ("Alpha scissor (the keyword's variant: MapMaterials.SetCutOut)", Float) = 0
        _Cutoff ("Alpha scissor threshold", Range(0, 1)) = 0.5
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull", Float) = 2
        [Enum(UnityEngine.Rendering.StencilOp)] _StencilPass ("Stencil (Replace: an outlined fighter's silhouette)", Float) = 0
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
        #include "Assets/WolfArena/Shaders/WorldLook.hlsl"

        // One layout for every pass: the SRP Batcher draws these materials without a per-material upload.
        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            half _BumpScale;
            half _Roughness;
            half _Metallic;
            half _Specular;
            half _Rim;
            half _RimTint;
            float _Grow;
            half4 _Edge;
            half4 _EdgeShape;
            half _EmissionEnergy;
            half _Cutoff;
            half4 _EmissionTint;
            float4 _EmissionBand;
            half4 _EmissionWay;
        CBUFFER_END

        TEXTURE2D(_BaseMap);
        SAMPLER(sampler_BaseMap);
        TEXTURE2D(_BumpMap);
        SAMPLER(sampler_BumpMap);
        TEXTURE2D(_OrmMap);
        SAMPLER(sampler_OrmMap);
        TEXTURE2D(_EmissionMap);
        SAMPLER(sampler_EmissionMap);

        // Godot's albedo and alpha, before srgb_to_linear: the texture's sRGB value x the colour
        half4 CharacterAlbedoSrgb(float2 uv)
        {
            half4 texel = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv);
            return half4(WorldTexelSrgb(texel.rgb), texel.a) * _BaseColor;
        }

        // grow: VERTEX += NORMAL * grow (every pass, the shadow's too)
        float3 CharacterGrow(float3 positionOS, float3 normalOS)
        {
            return positionOS + normalOS * _Grow;
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Cull [_Cull]
            Stencil
            {
                Ref 1
                Comp Always
                Pass [_StencilPass]
            }

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            // the graphics levels, as the map's (WorldMap.shader)
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            // whose light, as the map's (WorldMap.shader)
            #pragma multi_compile _ _WORLD_STAGE _WORLD_LOW _WORLD_MEDIUM _WORLD_HIGH
            // [sp-lineup] the lobby's key light casts its shadow from MEDIUM up (lobby.gd _apply_quality; URP draws it
            // once the level's pipeline asset has additional-light shadows: the integrator's)
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            // the cut-out (the brows, the lashes, some hair), a variant of its own as the map's (WorldMap.shader)
            #pragma multi_compile_local_fragment _ _ALPHATEST_ON
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Assets/WolfArena/Shaders/WorldLighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float4 tangentOS : TANGENT;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                half3 normalWS : TEXCOORD2;
                half4 tangentWS : TEXCOORD3;
                WORLD_SHORT_PLACES(4, 5, 6, 7)
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                VertexPositionInputs position = GetVertexPositionInputs(CharacterGrow(input.positionOS.xyz, input.normalOS));
                VertexNormalInputs normal = GetVertexNormalInputs(input.normalOS, input.tangentOS);
                output.positionCS = position.positionCS;
                output.positionWS = position.positionWS;
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                output.normalWS = normal.normalWS;
                output.tangentWS = half4(normal.tangentWS, input.tangentOS.w * GetOddNegativeScale());
                WORLD_SHORT_PLACES_OUT(output)
                return output;
            }

            // light_compute's rim of a light of this colour (its distance attenuation in it), x albedo x (1 - metallic)
            half3 CharacterRim(half3 rimFactor, Light light)
            {
                return rimFactor * light.color * light.distanceAttenuation;
            }

            // How much of a pixel the edge light takes (CharacterModel.EdgeCover, its twin): the rim of what is seen, more
            // of it on the shoulders and the head than under the arms, more and broader with the distance.
            half CharacterEdge(half3 normalWS, float3 positionWS)
            {
#if defined(WORLD_SHORT)
                // the same without a power: the rim's exponent goes from 3 near to 1.2 far (WorldShort.EdgeRim, its twin)
                half farther = saturate(WorldMetres * _EdgeShape.w - _EdgeShape.z * _EdgeShape.w);
                half e = half(1.0) - saturate(dot(normalWS, WorldToCamera) / WorldMetres);
                return e * lerp(e * e, half(0.62) + half(0.38) * e, farther) * lerp(_EdgeShape.x, _EdgeShape.y, farther)
                    * (half(0.7) + half(0.3) * normalWS.y);
#else
                float3 toView = _WorldSpaceCameraPos - positionWS;
                float d = length(toView);
                half away = (half)saturate((d - _EdgeShape.z) * _EdgeShape.w);
                half facing = (half)saturate(dot((float3)normalWS, toView / d));
                half rim = pow(max(1.0h - facing, 0.001h), lerp(3.0h, 1.2h, away));
                return rim * (half)lerp(_EdgeShape.x, _EdgeShape.y, away) * (0.7h + 0.3h * normalWS.y);
#endif
            }

            half4 Frag(Varyings input, FRONT_FACE_TYPE frontFace : FRONT_FACE_SEMANTIC) : SV_Target
            {
                half4 albedo = CharacterAlbedoSrgb(input.uv);
#if defined(_ALPHATEST_ON)
                clip(albedo.a - _Cutoff);
#endif
                albedo.rgb = WorldSrgbToLinear(albedo.rgb);
                // no cloth is black (CharacterModel.Cloth, its twin; not Godot's): a phone's screen shows no fold in it
                albedo.rgb = max(albedo.rgb, albedo.rgb * half(0.5) + half3(0.018, 0.020, 0.022));
                half4 orm = SAMPLE_TEXTURE2D(_OrmMap, sampler_OrmMap, input.uv);
                half roughness = _Roughness * orm.g;
                half metallic = _Metallic * orm.b;
                half3 normalWS = normalize(input.normalWS);
                half3 smoothWS = IS_FRONT_VFACE(frontFace, normalWS, -normalWS);
                if (_BumpScale != 0.0h)
                {
                    // Godot: normalize(mix(NORMAL, the mapped normal, normal_map_depth))
                    half3 tangentNormal = UnpackNormal(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, input.uv));
#if defined(WORLD_SHORT)
                    normalWS = WorldShortRelief(normalWS, input.tangentWS, tangentNormal, _BumpScale);
#else
                    half3 tangentWS = normalize(input.tangentWS.xyz);
                    half3 bitangentWS = input.tangentWS.w * cross(normalWS, tangentWS);
                    half3 mapped = TransformTangentToWorld(tangentNormal, half3x3(tangentWS, bitangentWS, normalWS));
                    normalWS = normalize(lerp(normalWS, mapped, _BumpScale));
#endif
                }
                // a two-sided surface is lit on the side it is seen from (Godot flips the back face's normal)
                normalWS = IS_FRONT_VFACE(frontFace, normalWS, -normalWS);

#if defined(WORLD_SHORT)
                WORLD_SHORT_PLACES_IN(input, 1.0, 1.0)
                half cover = 0.0;                  // (the edge light's, which the sun does not shine through)
                UNITY_BRANCH
                if (_Edge.a > 0.0)
                    cover = CharacterEdge(smoothWS, input.positionWS);
                WorldSunSeen *= half(1.0) - cover;
#else
                half3 rimFactor = 0.0h;
                if (_Rim > 0.0h)
                {
                    float3 viewWS = GetWorldSpaceNormalizeViewDir(input.positionWS);
                    float cNdotV = max(dot((float3)normalWS, viewWS), 1e-4);
                    float rimLight = pow(max(1e-4, 1.0 - cNdotV), max(0.0, (1.0 - (float)roughness) * 16.0));
                    rimFactor = (half3)(rimLight * _Rim * PI) * lerp((half3)1.0h, albedo.rgb, _RimTint)
                        * albedo.rgb * (1.0h - metallic);
                }
#endif
#if defined(_WORLD_STAGE)
                WorldStageRim = rimFactor;       // (the stage's lamps add it with their own light)
#endif
                half3 sunLight;
                half3 baseLight = WorldLit(albedo.rgb, 1.0h, metallic, _Specular, roughness, normalWS, input.positionWS,
                    1.0h, 1.0h, sunLight);
#if defined(_WORLD_HIGH)
                // the rim of the long way above, in half numbers, of the sun and of the fill light (LOW and MEDIUM leave this weak
                // white line out)
                half away = max(half(1.0) - max(dot(normalWS, WorldToCamera) / WorldMetres, half(0.0001)), half(0.0001));
                half3 rim = lerp((half3)half(1.0), albedo.rgb, _RimTint) * albedo.rgb
                    * (pow(away, half(16.0) - half(16.0) * roughness) * (half(1.0) - metallic) * (_Rim * half(PI)));
                baseLight += rim * _WorldFillLight.rgb;
                sunLight += rim * (_MainLightColor.rgb * ((half(1.0) - cover) * (half(1.0) - WorldHaze)));      // (no shadow on it)
#endif
#if !defined(_WORLD_STAGE) && !defined(WORLD_SHORT)
                if (_Rim > 0.0h)
                {
                    // [sp-lineup] each rim goes with its light's pass: with a light of a pass of its own (WorldLit's
                    // _WorldOwnLight, the lobby's key) the sun is in the base pass
                    half3 sunRim = CharacterRim(rimFactor, GetMainLight());
                    if (_WorldOwnLight.w > 0.5)
                        baseLight += sunRim;
                    else
                        sunLight += sunRim;
#if defined(_ADDITIONAL_LIGHTS)
                    uint count = GetAdditionalLightsCount();
                    for (uint i = 0u; i < count; ++i)
                    {
                        half3 rim = CharacterRim(rimFactor, GetAdditionalLight(i, input.positionWS, half4(1, 1, 1, 1)));
                        if (WorldIsOwnLight(i))
                            sunLight += rim;
                        else
                            baseLight += rim;
                    }
#endif
                }
#endif
                UNITY_BRANCH
                if (_EmissionEnergy > 0.0h)        // (a lit outfit's alone, from MEDIUM up)
                {
                    half3 glow = WorldTexelSrgb(SAMPLE_TEXTURE2D(_EmissionMap, sampler_EmissionMap, input.uv).rgb) * _EmissionEnergy;
                    // a look of this game's own (Core.Rules, LookGlow; NIGHT ALPHA's is white, without bands): its colour, soft
                    // bands of it that climb the clothes, as far as it has come (an entrance: LookFx), out at its end in a match
                    // (in full numbers only the place in the band: the clock is in it)
                    half climb = abs(half(frac(input.positionWS.y * _EmissionBand.x - _Time.y * _EmissionBand.y)) * half(2.0) - half(1.0));
                    glow *= _EmissionTint.rgb * lerp(half(1.0) - half(_EmissionBand.z), half(1.0), smoothstep(half(0.0), half(1.0), climb));
                    glow *= saturate((_EmissionWay.y - abs(half(input.positionWS.y) - _EmissionWay.x)) * _EmissionWay.z);
#if defined(WORLD_SHORT)
                    half metres = WorldMetres;
#else
                    half metres = half(distance(input.positionWS, _WorldSpaceCameraPos));
#endif
                    glow *= saturate(half(8.0) - metres * half(_EmissionBand.w));
                    baseLight += WorldSrgbToLinear(glow);
                }
#if defined(WORLD_SHORT)
                return half4(WorldShortOut(lerp(baseLight, _Edge.rgb, cover), sunLight, WorldHaze), 1.0h);
#else
                UNITY_BRANCH
                if (_Edge.a > 0.0h)
                {
                    half cover = CharacterEdge(smoothWS, input.positionWS);
                    baseLight = lerp(baseLight, _Edge.rgb, cover);
                    sunLight *= 1.0h - cover;
                }
                return half4(WorldOutputLit(baseLight, sunLight, input.positionWS), 1.0h);
#endif
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull [_Cull]

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex ShadowVert
            #pragma fragment ShadowFrag
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #pragma multi_compile_local_fragment _ _ALPHATEST_ON
            #include "Assets/WolfArena/Shaders/WorldShadowCaster.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            Varyings ShadowVert(Attributes input)
            {
                Varyings output;
                output.positionCS = WorldShadowCasterPositionCS(CharacterGrow(input.positionOS.xyz, input.normalOS),
                    input.normalOS);
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                return output;
            }

            half4 ShadowFrag(Varyings input) : SV_Target
            {
#if defined(_ALPHATEST_ON)
                clip(CharacterAlbedoSrgb(input.uv).a - _Cutoff);
#endif
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R
            Cull [_Cull]

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex DepthVert
            #pragma fragment DepthFrag
            #pragma multi_compile_local_fragment _ _ALPHATEST_ON

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            Varyings DepthVert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(CharacterGrow(input.positionOS.xyz, input.normalOS));
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                return output;
            }

            half DepthFrag(Varyings input) : SV_Target
            {
#if defined(_ALPHATEST_ON)
                clip(CharacterAlbedoSrgb(input.uv).a - _Cutoff);
#endif
                return input.positionCS.z;
            }
            ENDHLSL
        }
    }
}
