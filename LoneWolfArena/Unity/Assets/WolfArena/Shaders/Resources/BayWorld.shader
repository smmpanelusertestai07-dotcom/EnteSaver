// MONSOON BAY's ground, houses and trees in one material: the paint is the corner's colour, the grain one of sixteen small grey
// pictures (_Detail), a top of the ground takes its colour from the picture of the map from above (_Ground). The light is worked
// out at the corners (an even monsoon sky and a low, soft sun), so a pixel costs two pictures and the haze.
Shader "WolfArena/Bay World"
{
    Properties
    {
        _Detail ("Grain (sixteen pictures)", 2DArray) = "white" {}
        _Ground ("The map from above", 2D) = "white" {}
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
                half4 _Up, _Side, _Down, _Sun;
                float4 _SunWay;
            CBUFFER_END
            TEXTURE2D_ARRAY(_Detail); SAMPLER(sampler_Detail);
            TEXTURE2D(_Ground); SAMPLER(sampler_Ground);
            struct Attributes { float3 positionOS : POSITION; half3 normalOS : NORMAL; half4 color : COLOR; float4 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float4 uv : TEXCOORD0; half4 paint : TEXCOORD1; half3 light : TEXCOORD2; float3 positionWS : TEXCOORD3; float3 ground : TEXCOORD4; };
            Varyings Vert(Attributes i)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(i.positionOS);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.uv = i.uv;
                half3 c = i.color.rgb;
                o.paint = half4(c * (c * (c * half(0.305306) + half(0.682171)) + half(0.012523)), i.uv.w);
                half y = i.normalOS.y;
                o.light = (lerp(_Side.rgb, y > 0.0 ? _Up.rgb : _Down.rgb, abs(y)) + _Sun.rgb * saturate(dot(i.normalOS, (half3)_SunWay.xyz))) * i.color.a;
                o.ground = float3(o.positionWS.xz * 0.0025 + 0.5, 1.0 - 0.36 * saturate((o.positionWS.y - 14.0) * 0.12));      // (what stands high stays in sight through the haze)
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                half grain = SAMPLE_TEXTURE2D_ARRAY(_Detail, sampler_Detail, i.uv.xy, i.uv.z).r;
                half3 ground = SAMPLE_TEXTURE2D(_Ground, sampler_Ground, i.ground.xy).rgb;
                half3 albedo = lerp(i.paint.rgb, ground, i.paint.a) * (grain * half(1.45));
                half haze = WorldShortHaze((half)distance(i.positionWS, _WorldSpaceCameraPos), (half)i.ground.z);
                return half4(WorldShortOut(albedo * i.light, half3(0.0, 0.0, 0.0), haze), 1.0);
            }
            ENDHLSL
        }
    }
}
