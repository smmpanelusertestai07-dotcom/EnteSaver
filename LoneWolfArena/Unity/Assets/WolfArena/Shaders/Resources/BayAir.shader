// What moves over MONSOON BAY by itself: smoke that rises from the kiln's chimney, the tea house and the kitchens, and birds that turn
// over the roofs. One mesh, one draw; the vertex program moves all of it.
Shader "WolfArena/Bay Air"
{
    Properties { _Clouds ("Clouds (grey)", 2D) = "grey" {} }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent-10" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha, Zero One
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fragment _ _WORLD_LOW
            #define WORLD_SHORT 1
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Assets/WolfArena/Shaders/ShortCurve.hlsl"
            #include "Assets/WolfArena/Shaders/WorldLook.hlsl"
            TEXTURE2D(_Clouds); SAMPLER(sampler_Clouds);
            // what: the corner (x, y), its turn in the row (0 to 1), smoke 0 or bird 1; how: radius, height, strength, speed
            struct Attributes { float3 positionOS : POSITION; half4 color : COLOR; float4 what : TEXCOORD0; float4 how : TEXCOORD1; };
            struct Varyings { float4 positionCS : SV_POSITION; half4 paint : TEXCOORD0; float4 uv : TEXCOORD1; };      // uv: from the middle, in the picture
            Varyings Vert(Attributes i)
            {
                Varyings o;
                float3 c = TransformObjectToWorld(i.positionOS), p;
                float bird = i.what.w, turn = i.what.z;
                half cover;
                if (bird < 0.5)
                {
                    float life = frac(turn + _Time.y * i.how.w), s = i.how.x * (1.0 + 4.2 * life);
                    c += float3(i.how.y * 0.62 * life * life + 0.5 * i.how.x * sin(_Time.y * 0.7 + turn * 40.0) * life, i.how.y * life * (1.35 - 0.35 * life), i.how.y * 0.34 * life * life);
                    p = c + (UNITY_MATRIX_V[0].xyz * i.what.x + UNITY_MATRIX_V[1].xyz * i.what.y) * s;
                    cover = (half)(i.how.z * saturate(life * 10.0) * (1.0 - life) * (1.0 - life));
                }
                else
                {
                    float a = turn * 6.2832 + _Time.y * i.how.w, r = i.how.x * (0.72 + 0.28 * sin(turn * 40.0));
                    float3 side = float3(cos(a), 0.0, sin(a)), ahead = float3(-side.z, 0.0, side.x);
                    c += side * r + float3(0.0, 2.5 * sin(a * 1.7 + turn * 20.0), 0.0);
                    float beat = sin(_Time.y * 10.0 + turn * 60.0) * saturate(sin(_Time.y * 0.6 + turn * 31.0) * 3.0);     // it beats its wings, then it glides
                    p = c + ahead * (i.what.y * 0.36) + side * (i.what.x * 0.66) + float3(0.0, abs(i.what.x) * (0.14 + 0.36 * beat), 0.0);
                    cover = (half)i.how.z;
                }
                o.positionCS = TransformWorldToHClip(p);
                half3 paint = i.color.rgb * i.color.rgb;
                half haze = WorldShortHaze((half)distance(p, _WorldSpaceCameraPos), half(0.6));
                o.paint = half4(lerp(paint, _WorldFogColor.rgb, haze), cover);
                o.uv = float4(i.what.xy * (1.0 - bird), i.what.xy * 0.13 + turn * float2(3.7, 7.3));
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                half2 m = (half2)i.uv.xy;
                half round_ = saturate(half(1.0) - dot(m, m)), torn = SAMPLE_TEXTURE2D(_Clouds, sampler_Clouds, i.uv.zw).r;
                half a = i.paint.a * saturate(round_ * (half(0.5) + half(1.2) * torn) * half(1.5) - (half(1.0) - round_) * half(0.3));
                return half4(WorldShortOut(i.paint.rgb, half3(0.0, 0.0, 0.0), half(0.0)), a);
            }
            ENDHLSL
        }
    }
}
