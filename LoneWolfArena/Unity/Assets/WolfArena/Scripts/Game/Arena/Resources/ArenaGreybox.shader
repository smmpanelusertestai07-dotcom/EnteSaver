// The TRAINING GROUND greybox's material (unity/arena STEP 1b), until the world lane's MapBuilder replaces the
// greybox. A small URP shader kept as a file (PLAN 2.8), not URP's Lit: an APK holds a shader only when
// something in it references that shader, and URP's Lit is referenced only by Editor-side settings (URP's
// default material is null in a player build), so a material made in code from URP's Lit would draw nothing on
// the phone. This file sits in a Resources folder, so it always ships and code loads it by name
// (Greybox.Shader).
// Light as map_builder.gd's _build_environment sets it up: the sun (URP's main light, with its shadows) on the
// surfaces Godot lets it reach (_SunLit 0 for the walls: the sun's cull mask leaves LAYER_WALLS out), the sky's
// ambient as two hemisphere colours (linear), and a self-light (_Emission, linear: the alcove ceiling's). While the
// camera's target is Godot's 3D buffer (the glow on: WorldLook.hlsl WorldWrite) the colour goes in there: a fighter's
// stand-in on a map.
Shader "WolfArena/Arena Greybox"
{
    Properties
    {
        _BaseColor ("Base colour", Color) = (1, 1, 1, 1)
        _SunLit ("Lit by the sun (0 or 1)", Float) = 1
        _AmbientSky ("Ambient from above (linear)", Vector) = (0.34, 0.34, 0.34, 0)
        _AmbientGround ("Ambient from below (linear)", Vector) = (0.14, 0.14, 0.14, 0)
        _Emission ("Self-light (linear)", Vector) = (0, 0, 0, 0)
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        // One layout for every pass: the SRP Batcher draws these materials without a per-material upload.
        CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor;
            half4 _AmbientSky;
            half4 _AmbientGround;
            half4 _Emission;
            half _SunLit;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            // The graphics levels' sun shadows: off (LOW), in two splits from MEDIUM up (here with a hard edge: this shader
            // has no variants for the soft one).
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Assets/WolfArena/Shaders/WorldLook.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                VertexPositionInputs position = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = position.positionCS;
                output.positionWS = position.positionWS;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half3 normal = normalize(input.normalWS);
                half3 ambient = lerp(_AmbientGround.rgb, _AmbientSky.rgb, normal.y * 0.5h + 0.5h);
                // (no baked shadow mask: 1; this overload fades the shadows out at the shadow distance)
                Light sun = GetMainLight(TransformWorldToShadowCoord(input.positionWS), input.positionWS, half4(1, 1, 1, 1));
                half lit = saturate(dot(normal, sun.direction)) * sun.distanceAttenuation * sun.shadowAttenuation * _SunLit;
                half3 color = _BaseColor.rgb * (ambient + sun.color * lit) + _Emission.rgb;
                return half4(_WorldGlow > 0.5 ? WorldWrite(WorldEncode(color)) : color, 1.0h);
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
            Cull Back

            HLSLPROGRAM
            #pragma vertex ShadowVert
            #pragma fragment ShadowFrag
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            // Set by URP for each shadow-casting light (ShadowUtils.SetupShadowCasterConstantBuffer), as URP's own
            // ShadowCasterPass.hlsl declares them: the normal bias needs the light's direction.
            float3 _LightDirection;
            float3 _LightPosition;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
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
                return output;
            }

            half4 ShadowFrag(Varyings input) : SV_Target
            {
                return 0;
            }
            ENDHLSL
        }
    }
}
