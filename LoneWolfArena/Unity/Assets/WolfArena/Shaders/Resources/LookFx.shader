// The small pictures that fly round an outfit in the lobby (Scripts/Game/World/LookFx.cs): feathers, sparks, drops, rings.
// Every piece of a frame is in one mesh, so all of them are one draw, whether a piece adds its light (a spark) or covers what is
// behind it (a feather): the colour goes in multiplied by how much of the piece is there, and a piece's own cover (the mesh's
// uv.z: 0 light, 1 cloth) says how much of what is behind it that takes away. A second material of the same shader draws the
// shadow that crosses the hero: its quad stands behind him and is drawn only where something stands before it (_ZTest 5).
// The colours are the game's look's (WorldLook.hlsl), worked out once a corner, not once a pixel: a pixel costs one picture and
// four products. No fog, no shadows, no depth written, no keyword: one program.
// A file in a Resources folder, so it ships (LookFx loads it by name).
Shader "WolfArena/Look Fx"
{
    Properties
    {
        [NoScaleOffset] _Sheet ("Sixteen pictures (red: how bright, alpha: how much is there)", 2D) = "black" {}
        [Enum(UnityEngine.Rendering.CompareFunction)] _ZTest ("Depth test (4: hidden by what stands before it, 5: only on it)", Float) = 4
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent+10"
            "DisableBatching" = "True" "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "Look"
            Tags { "LightMode" = "UniversalForward" }
            Blend One OneMinusSrcAlpha
            ZWrite Off
            ZTest [_ZTest]
            Cull Off

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Assets/WolfArena/Shaders/WorldLook.hlsl"

            TEXTURE2D(_Sheet);
            SAMPLER(sampler_Sheet);

            CBUFFER_START(UnityPerMaterial)
                float _ZTest;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float4 color : COLOR;           // its light (sRGB; over 1: it shines), and how much of it is there
                float3 uv : TEXCOORD0;          // z: how much it covers
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half4 color : TEXCOORD0;
                float3 uv : TEXCOORD1;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                float3 light = WorldSrgbToLinear(input.color.rgb);
                if (_WorldLookOn > 0.5)
                    light = WorldWrite(WorldEncode(light));
                output.color = half4(half3(light), half(input.color.a));
                output.uv = input.uv;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half4 piece = SAMPLE_TEXTURE2D(_Sheet, sampler_Sheet, input.uv.xy);
                half there = piece.a * input.color.a;
                return half4(input.color.rgb * (piece.r * there), there * half(input.uv.z));
            }
            ENDHLSL
        }
    }
}
