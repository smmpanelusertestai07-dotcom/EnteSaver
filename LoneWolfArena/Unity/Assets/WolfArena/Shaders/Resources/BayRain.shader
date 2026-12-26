// Rain over MONSOON BAY: some hundred fine streaks in a box round the camera, moved by the vertex program alone. A drop keeps its
// place in the world while the camera walks; what leaves the box on one side comes in again on the other. Under a roof (_Near)
// only the rain farther off is seen. LOW has none.
Shader "WolfArena/Bay Rain"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent" }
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
            CBUFFER_START(UnityPerMaterial)
                half4 _Colour;
                float4 _Fall;                                    // the way of the drops (m/s)
                float _Near;                                     // from how far on they are seen (m)
            CBUFFER_END
            struct Attributes { float3 cell : POSITION; float4 how : TEXCOORD0; };      // how: which side, which end, its speed, its strength
            struct Varyings { float4 positionCS : SV_POSITION; half2 paint : TEXCOORD0; };
            Varyings Vert(Attributes i)
            {
                const float3 box = float3(24.0, 14.0, 24.0);
                Varyings o;
                float3 fall = _Fall.xyz * (0.85 + 0.3 * i.how.z);
                float3 at = frac(i.cell + frac(fall * _Time.y / box) - _WorldSpaceCameraPos / box) - 0.5;       // -0.5 to 0.5 round the camera
                float3 p = at * box, way = normalize(fall);
                float far = length(p);
                half fade = (half)(saturate((far - _Near) * 0.8) * saturate((0.5 - max(abs(at.x), abs(at.z))) * 8.0));
                p += way * (i.how.y * 0.62);
                p += normalize(cross(way, p)) * (i.how.x * (0.0025 + 0.0009 * far));
                o.positionCS = TransformWorldToHClip(p + _WorldSpaceCameraPos);
                o.paint = half2((half)i.how.x, fade * (half)i.how.w * _Colour.a);
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                return half4(WorldShortOut(_Colour.rgb, half3(0.0, 0.0, 0.0), half(0.0)), i.paint.y * (half(1.0) - abs(i.paint.x)));
            }
            ENDHLSL
        }
    }
}
