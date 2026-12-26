// Looks lane: the glow of the lobby and of the maps from MEDIUM up, and the tone of the frame that has it: Godot's
// glow.glsl (its FILTER, DOWNSAMPLE and UPSAMPLE) and post.glsl as passes over the whole picture, run by Scripts/Game/
// World/GlowPass.cs. What they read is Godot's 3D buffer as the world shaders wrote it (WorldLook.hlsl WorldWrite: a
// quarter of the values, ten bits a colour); the glow's pictures are kept the same way. Core.Rules GlowRules says which
// sizes and values; Tests/Core.Rules/GlowRulesTests.cs does the same sums and compares them with Godot's frames (keep the
// two the same).
// One program each and no keywords, so nothing of it can be stripped; a file in a Resources folder, so it ships.
// Ported from the Godot Engine (drivers/gles3/shaders/effects/glow.glsl, drivers/gles3/shaders/effects/post.glsl), MIT:
// Copyright (c) 2014-present Godot Engine contributors (see AUTHORS.md); Copyright (c) 2007-2014 Juan Linietsky, Ariel
// Manzur. The notice ships with the game (Assets/WolfArena/Licences.txt, "Godot Engine").
Shader "WolfArena/Glow"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        ZTest Always
        ZWrite Off
        Cull Off
        Blend Off

        HLSLINCLUDE
        #pragma target 3.0
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/GlobalSamplers.hlsl"
        #include "Assets/WolfArena/Shaders/WorldLook.hlsl"

        TEXTURE2D(_GlowFrom);       // what the pass reads
        TEXTURE2D(_GlowLight);      // Finish: the glow
        float4 _GlowSides;          // xy: half a pixel of the picture the pass draws (Filter: a quarter of a pixel of
                                    // _GlowFrom, to the right and up), zw: _GlowFrom's size in pixels
        half4 _GlowValues;          // x: glow_hdr_threshold, y: glow_bloom, z: glow_intensity, w: srgb_white
        float4 _GlowFrame;          // xy: scale, zw: offset of the place read (the screen can be upside down)
        float _GlowEncoded;         // Finish: 1 when the target takes sRGB numbers as they are

        struct Attributes
        {
            uint vertexID : SV_VertexID;
        };

        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            float2 uv : TEXCOORD0;
        };

        Varyings Vert(Attributes input)
        {
            Varyings output;
            output.positionCS = GetFullScreenTriangleVertexPosition(input.vertexID);
            output.uv = GetFullScreenTriangleTexCoord(input.vertexID) * _GlowFrame.xy + _GlowFrame.zw;
            return output;
        }

        float3 Read(float2 uv)
        {
            return SAMPLE_TEXTURE2D_LOD(_GlowFrom, sampler_LinearClamp, uv, 0.0).rgb;
        }

        float3 Pixel(int2 at)
        {
            return LOAD_TEXTURE2D(_GlowFrom, clamp(at, int2(0, 0), int2(_GlowSides.zw) - 1)).rgb;
        }
        ENDHLSL

        Pass
        {
            Name "Filter"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            // Godot reads the buffer without smoothing, exactly between four of its pixels: the one up and to the right,
            // and the four round that one
            float4 Frag(Varyings input) : SV_Target
            {
                int2 at = int2(input.uv * _GlowSides.zw + _GlowSides.xy);
                float3 c = Pixel(at) * 4.0 + Pixel(at - int2(1, 1)) + Pixel(at + int2(1, 1)) + Pixel(at + int2(-1, 1))
                    + Pixel(at + int2(1, -1));
                c /= 8.0 * 0.25;
                // smoothstep(threshold, threshold + glow_hdr_scale (2.0), the brightest colour)
                float t = saturate((max(c.r, max(c.g, c.b)) - _GlowValues.x) * 0.5);
                // (glow_hdr_luminance_cap, 12.0, is more than the picture holds)
                return float4(c * max(t * t * (3.0 - 2.0 * t), _GlowValues.y) * 0.25, 1.0);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Down"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            float4 Frag(Varyings input) : SV_Target
            {
                float2 h = _GlowSides.xy;
                float3 c = Read(input.uv) * 4.0 + Read(input.uv - h) + Read(input.uv + h) + Read(input.uv + float2(-h.x, h.y))
                    + Read(input.uv + float2(h.x, -h.y));
                return float4(c / 8.0, 1.0);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Up"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            float4 Frag(Varyings input) : SV_Target
            {
                float2 h = _GlowSides.xy;
                float3 c = Read(input.uv - float2(h.x * 2.0, 0.0)) + Read(input.uv + float2(0.0, h.y * 2.0))
                    + Read(input.uv + float2(h.x * 2.0, 0.0)) + Read(input.uv - float2(0.0, h.y * 2.0));
                c += (Read(input.uv + float2(-h.x, h.y)) + Read(input.uv + h) + Read(input.uv + float2(h.x, -h.y))
                    + Read(input.uv - h)) * 2.0;
                return float4(c / 12.0, 1.0);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Finish"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            // the glow added in the buffer ("screen", up to the white point), then the frame's tone, in one curve: this pass is
            // drawn for every pixel of the screen, on every level with a glow, so nothing of it may be more than it must
            half4 Frag(Varyings input) : SV_Target
            {
                half3 c = (half3)SAMPLE_TEXTURE2D_LOD(_GlowFrom, sampler_LinearClamp, input.uv, 0.0).rgb * half(4.0);
                half3 light = (half3)SAMPLE_TEXTURE2D_LOD(_GlowLight, sampler_LinearClamp, input.uv, 0.0).rgb * (half(4.0) * _GlowValues.z);
                light = min(light, _GlowValues.w);
                c = WorldShortTone(c + light - c * light * (half(1.0) / _GlowValues.w));
                return half4(_GlowEncoded > 0.5 ? c : WorldShortLinear(c), half(1.0));
            }
            ENDHLSL
        }

        Pass
        {
            Name "FinishLong"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            // the same the long way (WorldShort.On false)
            float4 Frag(Varyings input) : SV_Target
            {
                float3 c = Read(input.uv) * 4.0;
                float3 light = SAMPLE_TEXTURE2D_LOD(_GlowLight, sampler_LinearClamp, input.uv, 0.0).rgb * (4.0 * _GlowValues.z);
                light = min(light, _GlowValues.w);
                c = WorldPost(c + light - c * light / _GlowValues.w);
                return float4(_GlowEncoded > 0.5 ? c : SRGBToLinear(c), 1.0);
            }
            ENDHLSL
        }
    }
}
