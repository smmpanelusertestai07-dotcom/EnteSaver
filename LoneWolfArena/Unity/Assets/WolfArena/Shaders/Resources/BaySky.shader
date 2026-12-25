// The sky over MONSOON BAY: warm mist at the edge of the view, over it one bright band where the low sun stands behind the rain,
// high above slate-blue clouds that drift (their picture: _Clouds, seen as a flat layer, so they grow smaller toward the edge).
// LOW reads that picture once, the others twice.
Shader "WolfArena/Bay Sky"
{
    Properties { _Clouds ("Clouds (grey)", 2D) = "grey" {} }
    SubShader
    {
        Tags { "Queue" = "Background" "RenderType" = "Background" "RenderPipeline" = "UniversalPipeline" "PreviewType" = "Skybox" }
        Cull Off
        ZWrite Off
        Pass
        {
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
                half4 _Haze, _Top, _Band, _Light, _Dark;
                float4 _SunWay;
            CBUFFER_END
            TEXTURE2D(_Clouds); SAMPLER(sampler_Clouds);
            struct Varyings { float4 positionCS : SV_POSITION; float3 way : TEXCOORD0; };
            Varyings Vert(float4 positionOS : POSITION)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(positionOS.xyz);
                o.way = positionOS.xyz;                       // (the sky's mesh is centred on the camera, unturned)
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                float3 d = normalize(i.way);
                half e = saturate((half)d.y), sun = saturate((half)dot(d.xz, _SunWay.xz) * half(0.5) + half(0.5));
                float2 p = d.xz / (max(d.y, 0.0) + 0.17);
                half n = SAMPLE_TEXTURE2D(_Clouds, sampler_Clouds, p * 0.105 + _Time.y * float2(0.0011, 0.0006)).r;
            #if !defined(_WORLD_LOW)
                n = n * half(0.64) + SAMPLE_TEXTURE2D(_Clouds, sampler_Clouds, p * 0.31 - _Time.y * float2(0.0007, 0.0016)).r * half(0.36);
            #endif
                half3 c = lerp(_Haze.rgb, _Top.rgb, saturate(e * half(2.1)) * (half(1.6) - half(0.6) * saturate(e * half(2.1))));
                half cover = smoothstep(half(0.40), half(0.60), n) * saturate(e * half(7.0) - half(0.25));
                c = lerp(c, lerp(_Light.rgb, _Dark.rgb, smoothstep(half(0.46), half(0.74), n)), cover * half(0.9));
                half band = saturate(half(1.0) - abs(e - half(0.085)) * half(11.0));
                c += _Band.rgb * (band * band * (half(3.0) - half(2.0) * band) * (half(0.22) + half(0.78) * sun * sun));
                return half4(WorldShortOut(c, half3(0.0, 0.0, 0.0), half(0.0)), 1.0);
            }
            ENDHLSL
        }
    }
}
