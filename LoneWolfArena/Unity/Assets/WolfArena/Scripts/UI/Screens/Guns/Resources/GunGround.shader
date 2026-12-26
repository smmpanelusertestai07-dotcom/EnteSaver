// Guns lane: what stands behind and under the gun of the page GUNS (GunView.cs): one triangle over the whole window.
Shader "WolfArena/GunGround"
{
    Properties
    {
        _Window("The window (GunStage.hlsl)", Vector) = (0, 0, 1, -0.35)
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Background" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Cull Off ZWrite Off ZTest Always
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "GunStage.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Window;
            CBUFFER_END

            struct Out { float4 clip : SV_POSITION; float2 uv : TEXCOORD0; };

            Out Vert(float4 at : POSITION)
            {
                Out o;
                o.clip = float4(at.x, at.y * _ProjectionParams.x, 0.5, 1.0);
                o.uv = at.xy * 0.5 + 0.5;
                return o;
            }

            half4 Frag(Out i) : SV_Target
            {
                // (a grain finer than the eye keeps the slow ramps free of bands)
                float grain = frac(52.9829189 * frac(dot(i.clip.xy, float2(0.06711056, 0.00583715)))) - 0.5;
                float3 c = GunGround(i.uv, _Window);
                return half4(max(c + grain * (0.0008 + c * 0.02), 0.0), 1.0);
            }
            ENDHLSL
        }
    }
}
