// What stands behind MONSOON BAY's haze: the tops of its landmarks and the hills of the far shore, one plain colour a corner. They
// rise out of the mist: at their foot they are the sky's colour, higher up at most two thirds of it. All of it is worked out at
// the corners.
Shader "WolfArena/Bay Far"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry+10" }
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
            struct Attributes { float3 positionOS : POSITION; half3 normalOS : NORMAL; half4 color : COLOR; };
            struct Varyings { float4 positionCS : SV_POSITION; half4 paint : TEXCOORD0; };
            Varyings Vert(Attributes i)
            {
                Varyings o;
                float3 at = TransformObjectToWorld(i.positionOS);
                at.y -= 40.0 * saturate((100.0 - distance(at.xz, _WorldSpaceCameraPos.xz)) * 0.05);          // near by stands the real one: the plain one sinks into the ground
                o.positionCS = TransformWorldToHClip(at);
                half3 c = i.color.rgb;
                half far = (half)saturate((distance(at.xz, _WorldSpaceCameraPos.xz) - 200.0) * 0.0045);
                half hill = step(half(250.0), (half)length(at.xz));
                half mist = hill > half(0.5) ? saturate(half(1.0) - (half)at.y * half(0.05)) : saturate((half(20.0) - (half)at.y) * half(0.16));
                half most = lerp(half(0.62), half(0.74), max(far, hill));
                o.paint = half4(c * (c * (c * half(0.305306) + half(0.682171)) + half(0.012523)) * (half(0.62) + half(0.2) * i.normalOS.y), max(most, mist));
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                return half4(WorldShortOut(i.paint.rgb, half3(0.0, 0.0, 0.0), i.paint.a), 1.0);
            }
            ENDHLSL
        }
    }
}
