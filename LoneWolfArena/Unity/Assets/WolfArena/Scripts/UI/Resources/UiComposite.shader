// The UI's composite (Scripts/UI/UiCompositor.cs): the panel's texture laid over the camera's picture. UI Toolkit
// draws the panel into it with forceGammaRendering, so the texture holds its colours as their sRGB numbers, mixed as
// Godot's 2D mixes them, premultiplied by their coverage (its blend is SrcAlpha, OneMinusSrcAlpha on colour and One,
// OneMinusSrcAlpha on alpha, from a transparent clear). The screen of a Linear project takes linear light: each
// colour goes back to linear light by the exact sRGB curve (so a pixel the UI covers keeps its number on the
// screen, which stores it again as sRGB), premultiplied again, and blended One, OneMinusSrcAlpha. A uGUI overlay
// draws it (pass 0, no lights), in a Resources folder so it ships and code loads it by name.
// That curve costs three powers a pixel of the screen, so it is drawn as one fraction, which gives each of the 256 numbers back
// as itself (ShortCurve.hlsl); EXACT_CURVE takes the curve itself (WorldShort.On false: UiCompositor).
Shader "WolfArena/UI Composite"
{
    Properties
    {
        [PerRendererData] _MainTex ("The panel's texture", 2D) = "black" {}
    }

    SubShader
    {
        Tags { "Queue" = "Transparent" "IgnoreProjector" = "True" "RenderType" = "Transparent" "PreviewType" = "Plane" }

        Cull Off
        Lighting Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend One OneMinusSrcAlpha

        Pass
        {
            CGPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_local_fragment _ EXACT_CURVE
            #include "UnityCG.cginc"
            #include "Assets/WolfArena/Shaders/ShortCurve.hlsl"

            sampler2D _MainTex;

            struct Attributes
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 position : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                o.position = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                return o;
            }

        #if defined(EXACT_CURVE)
            // The sRGB curve (IEC 61966-2-1): number to linear light.
            float3 SrgbToLinear(float3 c)
            {
                float3 low = c / 12.92;
                float3 high = pow((c + 0.055) / 1.055, 2.4);
                return lerp(high, low, step(c, 0.04045));
            }

            float4 Frag(Varyings i) : SV_Target
            {
                float4 texel = tex2D(_MainTex, i.uv);
                if (texel.a <= 0.0)
                    return float4(0.0, 0.0, 0.0, 0.0);
                float3 straight = saturate(texel.rgb / texel.a);
                return float4(SrgbToLinear(straight) * texel.a, texel.a);
            }
        #else
            half4 Frag(Varyings i) : SV_Target
            {
                half4 texel = tex2D(_MainTex, i.uv);
                if (texel.a <= half(0.0))
                    return half4(half(0.0), half(0.0), half(0.0), half(0.0));
                half3 straight = saturate(texel.rgb / texel.a);
                return half4(WorldShortLinear(straight) * texel.a, texel.a);
            }
        #endif
            ENDCG
        }
    }
}
