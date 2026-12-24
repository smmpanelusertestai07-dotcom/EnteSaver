// One's own man as a chalk drawing one looks through (CharacterModel.Chalk.cs): with a wall at his back the camera stands close
// behind him, and whole he would hide what he aims at. Two materials of this shader, drawn after everything else that is seen
// through, one queue after the other:
//  - "Depth": the nearest of his surfaces, his gun's among them, goes into the depth buffer, and no colour (it casts his shadow
//    too, as a whole man does);
//  - "Chalk": only those nearest surfaces, once: a thin even veil, clear at the edge, where a surface turns away from the eye.
//    So nothing of his inside shows, no sleeve through the coat and no gun through the hand.
// "Solid" does both in one pass for the med kit in his hand, whose three surfaces share no mesh. Unlit and without fog, then the
// tone as every surface's (WorldLook.hlsl, as CharacterOutline.shader writes it). Which of the passes a material draws is said
// by its light mode names (Material.SetShaderPassEnabled).
Shader "WolfArena/Own Chalk"
{
    Properties
    {
        _Color ("Chalk (sRGB, as written)", Vector) = (0.953, 0.922, 0.847, 1)
        _Fill ("How much of the chalk covers", Float) = 0.34
        _Edge ("... and at the edge", Float) = 0.9
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Assets/WolfArena/Shaders/WorldLook.hlsl"

        CBUFFER_START(UnityPerMaterial)
            half4 _Color;
            half _Fill;
            half _Edge;
        CBUFFER_END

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
            output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
            output.positionCS = TransformWorldToHClip(output.positionWS);
            output.normalWS = (half3)TransformObjectToWorldNormal(input.normalOS);
            return output;
        }

        half4 Chalk(Varyings input) : SV_Target
        {
            half3 eye = (half3)normalize(_WorldSpaceCameraPos - input.positionWS);
            half turned = half(1.0) - abs(dot(normalize(input.normalWS), eye));
            half cover = lerp(_Fill, _Edge, smoothstep(half(0.62), half(0.92), turned));
            float3 color = WorldSrgbToLinear(_Color.rgb);
            if (_WorldLookOn < 0.5)
                return half4(color, cover);
            float3 buffer = WorldEncode(color);
            if (_WorldPasses.y > 0.5)
                buffer = min(buffer, 1.0);
            return half4(WorldWrite(buffer), cover);
        }
        ENDHLSL

        Pass
        {
            Name "Depth"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Cull Off
            ZWrite On
            ZTest LEqual
            ColorMask 0

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Nothing

            half4 Nothing(Varyings input) : SV_Target
            {
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "Chalk"
            Tags { "LightMode" = "UniversalForward" }
            Cull Off
            ZWrite Off
            ZTest LEqual
            Offset -1, -1
            Blend SrcAlpha OneMinusSrcAlpha, Zero One

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Chalk
            ENDHLSL
        }

        Pass
        {
            Name "Solid"
            Tags { "LightMode" = "UniversalForwardOnly" }
            Cull Back
            ZWrite On
            ZTest LEqual
            Blend SrcAlpha OneMinusSrcAlpha, Zero One

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Chalk
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            Cull Off
            ZWrite On
            ZTest LEqual
            ColorMask 0

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex ShadowVert
            #pragma fragment ShadowFrag
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Assets/WolfArena/Shaders/WorldShadowCaster.hlsl"

            float4 ShadowVert(Attributes input) : SV_POSITION
            {
                return WorldShadowCasterPositionCS(input.positionOS.xyz, input.normalOS);
            }

            half4 ShadowFrag() : SV_Target
            {
                return 0;
            }
            ENDHLSL
        }
    }
}
