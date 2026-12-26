// The lobby's rain (Unity's own: the Godot game's monsoon yard stands dry). One mesh a layer (App/Scenes/LobbyStage.Rain.cs),
// moved by the vertex program alone, so nothing is computed on the processor in a frame:
//   a streak  falls down its column along the wind and begins again at the top, each time in another place;
//   a ring    opens on the wet ground and fades, then another one near by;
//   a drop    hangs at the lamp's edge, falls ever faster and begins again.
// Each quad's vertices carry in uv0 (its side -1..1, along it 0..1, its phase 0..1, its kind: 0 streak, 1 ring, 2 drop) and in
// uv1 a streak's (height of its top, metres it falls, length, half its width), a ring's (0, seconds from one to the next, its
// radius, 0), a drop's (height of the edge, seconds from one to the next, length, half its width).
// The colours are the stage's: sRGB as written, toned as everything else in the yard (WorldLook.hlsl), without its fog, added
// to the picture. The tone is computed once a vertex; a pixel costs a few multiplications and no texture.
// A file in a Resources folder, so it ships (LobbyStage loads it by name).
Shader "WolfArena/Lobby Rain"
{
    Properties
    {
        _Rain ("A streak and a ring (sRGB, as written) and how strong", Vector) = (0.72, 0.80, 0.84, 0.2)
        _Drop ("A drop at the lamp (sRGB, as written) and how strong", Vector) = (1, 0.84, 0.6, 0.6)
        _Fall ("How fast a streak falls (m/s) and how far the wind takes it across (m a metre)", Vector) = (8, 0.12, 0, 0)
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" }

        Pass
        {
            Name "Rain"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha One, Zero One
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Assets/WolfArena/Shaders/WorldLook.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Rain;
                float4 _Drop;
                float4 _Fall;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float4 what : TEXCOORD0;
                float4 how : TEXCOORD1;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half4 colour : TEXCOORD0;
                half3 shape : TEXCOORD1;        // its side, along it, a ring (1) or not (0)
            };

            // a number 0..1 for a quad's n-th turn
            float Chance(float n, float phase)
            {
                return frac(sin(dot(float2(n, phase * 311.7), float2(12.9898, 78.233))) * 43758.5453);
            }

            Varyings Vert(Attributes input)
            {
                float side = input.what.x, along = input.what.y, phase = input.what.z, kind = input.what.w;
                float3 at = TransformObjectToWorld(input.positionOS.xyz);
                float4 colour = _Rain;
                Varyings output;
                if (kind > 0.5 && kind < 1.5)
                {
                    // a ring: open for the first half of its turn, wide quickly, then ever slower
                    float turn = phase + _Time.y / input.how.y, n = floor(turn), t = saturate((turn - n) * 2.0);
                    float r = input.how.z * sqrt(t);
                    at.x += (Chance(n, phase) - 0.5) * 0.7 + side * r;
                    at.z += (Chance(n, phase + 0.37) - 0.5) * 0.7 + (along * 2.0 - 1.0) * r;
                    colour.a *= 2.2 * (1.0 - t) * step(0.02, t);
                    output.positionCS = TransformWorldToHClip(at);
                }
                else
                {
                    float3 way;
                    if (kind < 0.5)
                    {
                        float turn = phase + _Time.y * _Fall.x / input.how.y, n = floor(turn), fallen = (turn - n) * input.how.y;
                        at.x += (Chance(n, phase) - 0.5) * 1.2 + fallen * _Fall.y;
                        at.y = input.how.x - fallen;
                        way = normalize(float3(_Fall.y, -1.0, 0.0));
                    }
                    else
                    {
                        // a drop: it grows at the edge for the first third of its turn, then falls
                        float t = frac(phase + _Time.y / input.how.y), falls = saturate(t * 1.5 - 0.5);
                        at.y = input.how.x * (1.0 - falls * falls);
                        way = float3(0.0, -1.0, 0.0);
                        colour = _Drop;
                        colour.a *= saturate(t * 3.0);
                    }
                    at -= way * (input.how.z * along);
                    at.y = max(at.y, 0.0);
                    // never thinner than a pixel, but paler then: a thin line does not flicker
                    float depth = max(-TransformWorldToView(at).z, 0.1);
                    float pixel = depth / (_ScaledScreenParams.y * abs(UNITY_MATRIX_P._m11)) * 1.2, w = max(input.how.w, pixel);
                    colour.a *= input.how.w / w;
                    at += normalize(cross(way, at - GetCameraPositionWS())) * (side * w);
                    output.positionCS = TransformWorldToHClip(at);
                }
                float3 lit = WorldSrgbToLinear(colour.rgb);
                output.colour = half4(_WorldLookOn > 0.5 ? WorldWrite(WorldEncode(lit)) : lit, colour.a);
                output.shape = half3(side, along, kind > 0.5 && kind < 1.5 ? 1.0 : 0.0);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half2 s = input.shape.xy;
                half streak = (half(1.0) - s.x * s.x) * (half(1.0) - s.y);
                half2 from = half2(s.x, s.y * half(2.0) - half(1.0));
                half ring = saturate(half(1.0) - abs(length(from) - half(0.82)) * half(6.0));
                return half4(input.colour.rgb, input.colour.a * lerp(streak, ring, input.shape.z));
            }
            ENDHLSL
        }
    }
}
