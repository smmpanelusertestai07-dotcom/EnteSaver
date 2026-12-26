// Guns lane: what stands behind and under the gun of the page GUNS (GunView.cs): one triangle over the whole window, clear but for a
// pool of quiet light behind the gun and one soft shadow under it, both in the page's own colours. The page shows through the rest, so
// the window has no edge.
Shader "WolfArena/GunGround"
{
    Properties
    {
        // xy the window's middle seen from the gun's middle (in windows), z how much closer the eye is, w the shadow's place under the
        // gun's middle (in windows' heights)
        _Window("The window", Vector) = (0, 0, 1, -0.35)
        _Half("Half the gun's length (in windows)", Float) = 0.4
        _Glow("The light behind it", Color) = (0.05, 0.23, 0.26, 1)
        _Shade("The shadow under it", Color) = (0.04, 0.10, 0.12, 1)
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

            CBUFFER_START(UnityPerMaterial)
                float4 _Window;
                float4 _Glow;
                float4 _Shade;
                float _Half;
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
                float2 p = (i.uv - 0.5) / _Window.z + _Window.xy;       // from the gun's middle, in windows
                float2 g = p * float2(2.0, 2.1);
                float lit = saturate(1.0 - dot(g, g));
                lit *= lit * 0.85;
                float2 s = float2(p.x / (_Half * 1.08), (p.y - _Window.w) / 0.052);
                float dark = saturate(1.0 - dot(s, s));
                dark *= dark * (3.0 - 2.0 * dark) * 0.9;
                // (a grain finer than the eye keeps the slow ramps free of bands)
                float grain = frac(52.9829189 * frac(dot(i.clip.xy, float2(0.06711056, 0.00583715)))) - 0.5;
                lit = saturate(lit + grain * 0.012 * step(0.001, lit));
                // the shadow over the light, over nothing
                float a = 1.0 - (1.0 - lit) * (1.0 - dark);
                float3 c = (_Glow.rgb * lit * (1.0 - dark) + _Shade.rgb * dark) / max(a, 0.001);
                return half4(a > 0.001 ? c : _Glow.rgb, a);
            }
            ENDHLSL
        }
    }
}
