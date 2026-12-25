// MONSOON BAY's finished things and plants (Game/Bay/BayProps): one picture for all things, one with cut-out edges for all plants and for
// the things from afar. The light is worked out at the corners like that of the houses (Bay World), so a pixel costs one picture and the
// haze. Many things are drawn as one; each corner knows the middle of its own thing and stays out of the picture while that is nearer or
// farther than this form is meant for (_Range), measured from _BayEye, the place BayProps last looked from: no thing is drawn twice.
Shader "WolfArena/Bay Props"
{
    Properties
    {
        _MainTex ("Picture", 2D) = "white" {}
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull", Float) = 2
        _Up ("Light on what looks up", Vector) = (0.66, 0.74, 0.81, 0)
        _Side ("Light on what stands", Vector) = (0.43, 0.48, 0.53, 0)
        _Down ("Light on what looks down", Vector) = (0.30, 0.28, 0.25, 0)
        _Sun ("Sun", Vector) = (1.00, 0.82, 0.54, 0)
        _SunWay ("Toward the sun", Vector) = (0, 1, 0, 0)
        _Range ("From, from for a plant, to", Vector) = (0, 0, 1000000, 0)
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Cull [_Cull]
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fragment _ _WORLD_LOW
            #pragma multi_compile_local _ _LEAVES
            #define WORLD_SHORT 1
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Assets/WolfArena/Shaders/ShortCurve.hlsl"
            #include "Assets/WolfArena/Shaders/WorldLook.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Up, _Side, _Down, _Sun;
                float4 _SunWay;
                float4 _Range;                       // x: from here on, y: the same for a plant, z: up to here, m
            CBUFFER_END
            float4 _BayEye;                          // x, z of the place BayProps last looked from
            float4 _BayWind;                         // x: how far a tip moves, m, y: how fast; both 0 on LOW (BayWorld)
            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            // positionOS.w: how far the wind moves the corner; normalOS.w: how much farther a big thing's distances reach, below 0 for a plant
            struct Attributes { float4 positionOS : POSITION; float4 normalOS : NORMAL; float2 uv : TEXCOORD0; float2 middle : TEXCOORD1; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; half4 light : TEXCOORD1; float3 positionWS : TEXCOORD2; };
            Varyings Vert(Attributes i)
            {
                Varyings o;
                float3 at = TransformObjectToWorld(i.positionOS.xyz);
                float2 away = i.middle * 400.0 - 200.0 - _BayEye.xy;
                float d = dot(away, away), reach = 1.0 + 3.0 * abs(i.normalOS.w), from = (i.normalOS.w < 0.0 ? _Range.y : _Range.x) * reach, to = _Range.z * reach;
            #if defined(_LEAVES)
                float phase = _Time.y * _BayWind.y + dot(i.middle, float2(310.0, 170.0));
                float sway = i.positionOS.w * i.positionOS.w * (sin(phase) + 0.5 * sin(phase * 2.23 + at.y)) * 0.67 * _BayWind.x;
                at.xz += float2(sway, sway * 0.6);
            #endif
                o.positionWS = at;
                o.positionCS = d < from * from || d >= to * to ? float4(2.0, 2.0, 2.0, 1.0) : TransformWorldToHClip(at);
                o.uv = i.uv;
                half3 n = (half3)TransformObjectToWorldDir(i.normalOS.xyz);
                o.light.rgb = lerp(_Side.rgb, n.y > 0.0 ? _Up.rgb : _Down.rgb, abs(n.y)) + _Sun.rgb * saturate(dot(n, (half3)_SunWay.xyz));
                o.light.a = half(1.0 - 0.36 * saturate((at.y - 14.0) * 0.12));      // (what stands high stays in sight through the haze)
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                half4 paint = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv);
                float away = distance(i.positionWS, _WorldSpaceCameraPos);
            #if defined(_LEAVES)
                // a leaf right before the eye thins out grain by grain: gone at 0.9 m, whole from 1.8 m on, so it never covers the screen
                float grain = frac(52.9829 * frac(dot(i.positionCS.xy, float2(0.06711056, 0.00583715))));
                clip(min(paint.a - 0.45, (away - 0.9) * 1.12 - grain));
            #endif
                half haze = WorldShortHaze((half)away, i.light.a);
                return half4(WorldShortOut(paint.rgb * i.light.rgb, half3(0.0, 0.0, 0.0), haze), 1.0);
            }
            ENDHLSL
        }
    }
}
