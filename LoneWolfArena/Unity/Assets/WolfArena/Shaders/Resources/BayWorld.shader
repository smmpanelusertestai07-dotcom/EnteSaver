// MONSOON BAY's ground, houses and trees in one material: the paint is the corner's colour, the grain one of sixteen small grey
// pictures (_Detail), a top of the ground takes its colour from the picture of the map from above (_Ground), whose fourth number
// says how wet it is: there the sky lies on it. The light is worked out at the corners (an even monsoon sky and a low, warm sun),
// so a pixel costs two pictures, the puddles and the haze. uv.w: 0 paint, 1 ground, 2 a lamp, below 0 a leaf and how far it sways.
Shader "WolfArena/Bay World"
{
    Properties
    {
        _Detail ("Grain (seventeen pictures)", 2DArray) = "white" {}
        _Ground ("The map from above", 2D) = "white" {}
        _Clouds ("Clouds (grey)", 2D) = "grey" {}
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry" }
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
                half4 _Up, _Side, _Down, _Sun, _WetHigh, _WetLow, _WetCloud, _Glint;
                float4 _SunWay;
            CBUFFER_END
            float4 _BayWind;                                     // x: how far a leaf's tip moves (m), y: how fast; still on LOW
            TEXTURE2D_ARRAY(_Detail); SAMPLER(sampler_Detail);
            TEXTURE2D(_Ground); SAMPLER(sampler_Ground);
            TEXTURE2D(_Clouds); SAMPLER(sampler_Clouds);
            struct Attributes { float3 positionOS : POSITION; half3 normalOS : NORMAL; half4 color : COLOR; float4 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float4 uv : TEXCOORD0; half4 paint : TEXCOORD1; half3 light : TEXCOORD2; float3 positionWS : TEXCOORD3; float3 ground : TEXCOORD4; };
            Varyings Vert(Attributes i)
            {
                Varyings o;
                float w = i.uv.w;
                o.positionWS = TransformObjectToWorld(i.positionOS);
                float beat = _Time.y * _BayWind.y + dot(o.positionWS.xz, float2(0.31, 0.23)), gust = 0.6 + 0.4 * sin(_Time.y * 0.78 - dot(o.positionWS.xz, float2(0.021, 0.014)));
                o.positionWS += float3(0.8, 0.12, 0.5) * (max(-w, 0.0) * _BayWind.x * gust * (0.6 + sin(beat) + 0.35 * sin(beat * 2.7 + o.positionWS.y)));
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.uv = i.uv;
                half3 c = i.color.rgb;
                o.paint = half4(c * (c * (c * half(0.305306) + half(0.682171)) + half(0.012523)), step(0.5, w) * step(w, 1.5));
                half y = i.normalOS.y;
                half3 light = (lerp(_Side.rgb, y > 0.0 ? _Up.rgb : _Down.rgb, abs(y)) + _Sun.rgb * saturate(dot(i.normalOS, (half3)_SunWay.xyz))) * i.color.a;
                o.light = w > 1.5 ? half3(2.2, 2.0, 1.8) : light;
                o.ground = float3(o.positionWS.xz * 0.0025 + 0.5, 1.0 - 0.36 * saturate((o.positionWS.y - 14.0) * 0.12));      // (what stands high stays in sight through the haze)
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                half grain = SAMPLE_TEXTURE2D_ARRAY(_Detail, sampler_Detail, i.uv.xy, i.uv.z).r;
                half4 ground = SAMPLE_TEXTURE2D(_Ground, sampler_Ground, i.ground.xy);
                float3 to = _WorldSpaceCameraPos - i.positionWS;
                float far = length(to);
                half wet = saturate((ground.a + (half(0.75) - grain) * half(0.8) - half(0.5)) * half(6.0)) * i.paint.a;       // (water stands first where the grain is deep)
                half along = half(1.0) - saturate((half)(to.y / far)), mirror = wet * (half(0.10) + half(0.76) * along * along * along);
                half3 c = lerp(i.paint.rgb, ground.rgb, i.paint.a) * (grain * (half(1.45) - half(0.5) * wet)) * i.light;
                half3 shine = lerp(_WetHigh.rgb, _WetLow.rgb, along * along);
            #if !defined(_WORLD_LOW)
                half cloud = SAMPLE_TEXTURE2D(_Clouds, sampler_Clouds, to.xz / (max(to.y, 0.0) + 0.17 * far) * -0.105 + _Time.y * float2(0.0011, 0.0006)).r;      // (the sky's own clouds: BaySky.shader)
                shine = lerp(shine, _WetCloud.rgb, saturate((cloud - half(0.42)) * half(4.0)) * saturate(half(1.6) - half(1.5) * along));
                half sun = saturate(-dot((half2)(to.xz / far), (half2)_SunWay.xz) * half(1.35));
                shine += _Glint.rgb * (sun * sun * sun * along);
            #endif
                return half4(WorldShortOut(lerp(c, shine, mirror), half3(0.0, 0.0, 0.0), WorldShortHaze((half)far, (half)i.ground.z)), 1.0);
            }
            ENDHLSL
        }
    }
}
