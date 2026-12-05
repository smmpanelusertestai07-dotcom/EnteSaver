// World lane (lanes/world.txt STEP 1d): map_kit.gd's two spawn-barrier shaders (_barrier_shader) as one URP shader:
// _Strip 0 is the glowing wall across an alcove mouth, _Strip 1 the floor strip in front of it. Godot's render mode
// (unshaded, cull_disabled, shadows_disabled, depth_draw_never, blend_add) and fragment code, with Godot's UV (V = 0 at
// the floor for the wall; MapKit's meshes hold Unity's 1 - V) and Godot's TIME (here the time since the level loaded).
// A file in a Resources folder, so it ships (MapMaterials loads it by name).
Shader "WolfArena/World Barrier"
{
    Properties
    {
        _Strip ("Floor strip (1) or wall (0)", Float) = 0
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" }

        Pass
        {
            Name "Barrier"
            Tags { "LightMode" = "UniversalForward" }
            Blend One One
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _Strip;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = float2(input.uv.x, 1.0 - input.uv.y);     // Godot's UV
                return output;
            }

            float4 Frag(Varyings input) : SV_Target
            {
                float2 uv = input.uv;
                float t = _Time.y;
                float3 color;
                if (_Strip > 0.5)
                {
                    float edge = smoothstep(0.0, 0.35, uv.y) * smoothstep(1.0, 0.65, uv.y);
                    float pulse = 0.8 + 0.2 * sin(t * 5.0);
                    color = float3(1.0, 0.16, 0.08) * (0.6 + 1.6 * edge) * pulse;
                }
                else
                {
                    // UV.y = 0 at the floor, 1 at the top of the barrier
                    float h = uv.y;
                    float bands = 0.5 + 0.5 * sin(h * 40.0 - t * 3.0);
                    float grid = smoothstep(0.85, 1.0, sin(uv.x * 120.0) * 0.5 + 0.5) * 0.35;
                    float baseGlow = exp(-h * 6.0);
                    float k = (0.12 + 0.16 * bands + grid * 0.5) * smoothstep(1.0, 0.55, h) + 1.3 * baseGlow;
                    color = float3(1.0, 0.13, 0.07) * k;
                }
                return float4(color, 1.0);
            }
            ENDHLSL
        }
    }
}
