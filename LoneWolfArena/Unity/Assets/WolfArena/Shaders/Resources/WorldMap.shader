// World lane (lanes/world.txt STEP 1d): the map's StandardMaterial3D as one URP shader. map_kit.gd's materials are
// Godot StandardMaterial3Ds (mat(), _std(): albedo colour and texture with uv1 scale and offset, roughness, metallic,
// metallic_specular, a normal map, emission, alpha blend or scissor, unshaded, culling, depth writes, vertex colour as
// albedo); MapMaterials.cs makes one material of this shader per key with Godot's values.
// A file in a Resources folder, so it ships (MapMaterials loads it by name): a build holds only the shaders something
// in it references, and URP's Lit is not one of them when its materials are made at run time. It also keeps what Lit
// cannot: Godot's dielectric reflectance F0 = 0.16 * metallic_specular^2 (Lit fixes 0.04), Godot's normal map depth
// (a mix of the vertex normal and the mapped one), and the walls the sun and the fill light leave out (_SunLit 0:
// map_builder.gd's light cull masks skip LAYER_WALLS).
// Light: the main light (the sun, with the graphics level's shadows) and the per-pixel additional lights (the fill)
// through URP's direct BRDF on Godot's diffuse (albedo x (1 - metallic)) and F0; ambient from Unity's ambient probe on
// the diffuse only (the Godot environment's reflected light is disabled: no reflections); emission added; the scene's
// fog. Unshaded surfaces are their albedo. The environment that feeds it (ambient, fog, tone) is STEP 1f's.
// Vertex colours are used as they are, or made linear from sRGB first (vertex_color_is_srgb), as Godot does.
Shader "WolfArena/World Map"
{
    Properties
    {
        _BaseColor ("Albedo colour", Color) = (1, 1, 1, 1)
        _BaseMap ("Albedo texture", 2D) = "white" {}
        [Normal] _BumpMap ("Normal map", 2D) = "bump" {}
        _BumpScale ("Normal map depth (0: none)", Float) = 0
        _Roughness ("Roughness", Range(0, 1)) = 1
        _Metallic ("Metallic", Range(0, 1)) = 0
        _Specular ("Specular (metallic_specular)", Range(0, 1)) = 0.5
        _Emission ("Emission (linear, times its energy)", Vector) = (0, 0, 0, 0)
        _UseVertexColor ("Vertex colour as albedo", Float) = 0
        _VertexColorSrgb ("Vertex colour is sRGB", Float) = 0
        _Unshaded ("Unshaded", Float) = 0
        _ReceiveShadows ("Receives shadows", Float) = 1
        _SunLit ("Lit by the sun and the fill light", Float) = 1
        _AlphaClip ("Alpha scissor", Float) = 0
        _Cutoff ("Alpha scissor threshold", Range(0, 1)) = 0.5
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull", Float) = 2
        [Enum(UnityEngine.Rendering.BlendMode)] _SrcBlend ("Source blend", Float) = 1
        [Enum(UnityEngine.Rendering.BlendMode)] _DstBlend ("Destination blend", Float) = 0
        _ZWrite ("Depth write", Float) = 1
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"

        // One layout for every pass: the SRP Batcher draws these materials without a per-material upload.
        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            half4 _Emission;
            half _BumpScale;
            half _Roughness;
            half _Metallic;
            half _Specular;
            half _UseVertexColor;
            half _VertexColorSrgb;
            half _Unshaded;
            half _ReceiveShadows;
            half _SunLit;
            half _AlphaClip;
            half _Cutoff;
        CBUFFER_END

        TEXTURE2D(_BaseMap);
        SAMPLER(sampler_BaseMap);
        TEXTURE2D(_BumpMap);
        SAMPLER(sampler_BumpMap);

        // Godot's albedo and alpha: colour x texture, x the vertex colour when it is the albedo.
        half4 WorldAlbedo(float2 uv, half4 vertexColor)
        {
            half4 albedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv) * _BaseColor;
            if (_UseVertexColor > 0.5h)
            {
                half4 vc = vertexColor;
                if (_VertexColorSrgb > 0.5h)
                    vc.rgb = SRGBToLinear(vc.rgb);
                albedo *= vc;
            }
            return albedo;
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Blend [_SrcBlend] [_DstBlend]
            ZWrite [_ZWrite]
            Cull [_Cull]

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            // The graphics levels: sun shadows off (LOW) or with one or two cascades, soft on HIGH and EXTREME;
            // per-pixel additional lights (the fill) on every level (Forward: the project's rendering path).
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float4 tangentOS : TANGENT;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                half3 normalWS : TEXCOORD2;
                half4 tangentWS : TEXCOORD3;
                half4 color : TEXCOORD4;
                half fogFactor : TEXCOORD5;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                VertexPositionInputs position = GetVertexPositionInputs(input.positionOS.xyz);
                VertexNormalInputs normal = GetVertexNormalInputs(input.normalOS, input.tangentOS);
                output.positionCS = position.positionCS;
                output.positionWS = position.positionWS;
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                output.normalWS = normal.normalWS;
                output.tangentWS = half4(normal.tangentWS, input.tangentOS.w * GetOddNegativeScale());
                output.color = input.color;
                output.fogFactor = ComputeFogFactor(position.positionCS.z);
                return output;
            }

            half4 Frag(Varyings input, FRONT_FACE_TYPE frontFace : FRONT_FACE_SEMANTIC) : SV_Target
            {
                half4 albedo = WorldAlbedo(input.uv, input.color);
                if (_AlphaClip > 0.5h)
                    clip(albedo.a - _Cutoff);
                half3 color = albedo.rgb;
                if (_Unshaded < 0.5h)
                {
                    half3 normalWS = normalize(input.normalWS);
                    if (_BumpScale != 0.0h)
                    {
                        // Godot: normalize(mix(NORMAL, the mapped normal, normal_map_depth))
                        half3 tangentNormal = UnpackNormal(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, input.uv));
                        half3 tangentWS = normalize(input.tangentWS.xyz);
                        half3 bitangentWS = input.tangentWS.w * cross(normalWS, tangentWS);
                        half3 mapped = TransformTangentToWorld(tangentNormal, half3x3(tangentWS, bitangentWS, normalWS));
                        normalWS = normalize(lerp(normalWS, mapped, _BumpScale));
                    }
                    // a two-sided surface is lit on the side it is seen from (Godot flips the back face's normal)
                    normalWS = IS_FRONT_VFACE(frontFace, normalWS, -normalWS);

                    half metallic = _Metallic;
                    half3 f0 = lerp((0.16h * _Specular * _Specular).xxx, albedo.rgb, metallic);
                    half reflectivity = max(f0.r, max(f0.g, f0.b));
                    half alpha = albedo.a;
                    BRDFData brdf;
                    InitializeBRDFDataDirect(albedo.rgb, albedo.rgb * (1.0h - metallic), f0, reflectivity,
                        1.0h - reflectivity, 1.0h - _Roughness, alpha, brdf);

                    half3 viewWS = GetWorldSpaceNormalizeViewDir(input.positionWS);
                    Light sun = GetMainLight(TransformWorldToShadowCoord(input.positionWS), input.positionWS, half4(1, 1, 1, 1));
                    sun.shadowAttenuation = lerp(1.0h, sun.shadowAttenuation, _ReceiveShadows);
                    half3 direct = LightingPhysicallyBased(brdf, sun, normalWS, viewWS);
                #if defined(_ADDITIONAL_LIGHTS)
                    uint count = GetAdditionalLightsCount();
                    for (uint i = 0u; i < count; ++i)
                    {
                        Light light = GetAdditionalLight(i, input.positionWS, half4(1, 1, 1, 1));
                        light.shadowAttenuation = lerp(1.0h, light.shadowAttenuation, _ReceiveShadows);
                        direct += LightingPhysicallyBased(brdf, light, normalWS, viewWS);
                    }
                #endif
                    color = SampleSH(normalWS) * brdf.diffuse + direct * _SunLit + _Emission.rgb;
                }
                color = MixFog(color, input.fogFactor);
                return half4(color, albedo.a);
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
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            // Set by URP for each shadow-casting light (ShadowUtils.SetupShadowCasterConstantBuffer), as its own
            // ShadowCasterPass.hlsl declares them: the normal bias needs the light's direction.
            float3 _LightDirection;
            float3 _LightPosition;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                half4 color : TEXCOORD1;
            };

            Varyings ShadowVert(Attributes input)
            {
                Varyings output;
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(input.normalOS);
            #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                float3 lightDirectionWS = normalize(_LightPosition - positionWS);
            #else
                float3 lightDirectionWS = _LightDirection;
            #endif
                output.positionCS = ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, lightDirectionWS)));
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                output.color = input.color;
                return output;
            }

            half4 ShadowFrag(Varyings input) : SV_Target
            {
                if (_AlphaClip > 0.5h)
                    clip(WorldAlbedo(input.uv, input.color).a - _Cutoff);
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

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                half4 color : TEXCOORD1;
            };

            Varyings DepthVert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                output.color = input.color;
                return output;
            }

            half DepthFrag(Varyings input) : SV_Target
            {
                if (_AlphaClip > 0.5h)
                    clip(WorldAlbedo(input.uv, input.color).a - _Cutoff);
                return input.positionCS.z;
            }
            ENDHLSL
        }
    }
}
