// MONSOON BAY's water: flat, solid and muddy; two layers of one ripple picture move over it. Where it is seen from the side the sky
// lies on it, from MEDIUM up with its clouds and the low sun's way of light. The same haze as the land.
Shader "WolfArena/Bay Water"
{
    Properties
    {
        _Ripple ("Ripples", 2D) = "gray" {}
        _Clouds ("Clouds (grey)", 2D) = "grey" {}
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry-10" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fragment _ _WORLD_LOW
            #define WORLD_SHORT 1
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Assets/WolfArena/Shaders/ShortCurve.hlsl"
            #include "Assets/WolfArena/Shaders/WorldLook.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Mud, _Deep, _WetHigh, _WetLow, _WetCloud, _Glint;
                float4 _SunWay;
            CBUFFER_END
            TEXTURE2D(_Ripple); SAMPLER(sampler_Ripple);
            TEXTURE2D(_Clouds); SAMPLER(sampler_Clouds);
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; float4 ripples : TEXCOORD1; };
            Varyings Vert(float3 positionOS : POSITION)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(positionOS);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                float2 p = o.positionWS.xz;
                o.ripples.xy = p / 3.3 + frac(_Time.y * float2(-0.048, 0.015));
                o.ripples.zw = float2(dot(p, float2(0.6, 0.8)), dot(p, float2(0.8, -0.6))) / 9.1 + frac(_Time.y * float2(0.012, -0.008));
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                float3 to = _WorldSpaceCameraPos - i.positionWS;
                float far = length(to);
                half3 view = (half3)(to / far);
                half4 a = SAMPLE_TEXTURE2D(_Ripple, sampler_Ripple, i.ripples.xy), b = SAMPLE_TEXTURE2D(_Ripple, sampler_Ripple, i.ripples.zw);
                half2 slope = (a.rg - half(0.5)) * half(1.1) + (b.gr - half(0.5));
                half slant = saturate(half(1.0) - view.y + dot(slope, view.xz) * half(0.42)), foam = saturate((a.b + b.b) * half(0.5) - half(0.72));
                half3 c = lerp(_Deep.rgb, _Mud.rgb, b.a), shine = lerp(_WetHigh.rgb, _WetLow.rgb, slant * slant);
            #if !defined(_WORLD_LOW)
                half cloud = SAMPLE_TEXTURE2D(_Clouds, sampler_Clouds, (to.xz / (max(to.y, 0.0) + 0.17 * far) + slope * 0.9) * -0.105 + _Time.y * float2(0.0011, 0.0006)).r;      // (the sky's own clouds: BaySky.shader)
                shine = lerp(shine, _WetCloud.rgb, saturate((cloud - half(0.42)) * half(4.0)) * saturate(half(1.75) - half(1.5) * slant));
                half sun = saturate(-dot((half2)(to.xz / far), (half2)_SunWay.xz) * half(1.35));
                shine += _Glint.rgb * (sun * sun * sun * (half(0.35) + half(3.0) * saturate(slope.x + slope.y)));
            #endif
                c = lerp(c, shine, slant * slant * slant * half(0.82)) + foam * half(0.34);
                return half4(WorldShortOut(c, half3(0.0, 0.0, 0.0), WorldShortHaze((half)far, half(1.0))), 1.0);
            }
            ENDHLSL
        }
    }
}
