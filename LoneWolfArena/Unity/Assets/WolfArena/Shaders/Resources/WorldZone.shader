// World lane (lanes/world.txt STEP 3, "the zone wall"): scripts/arena.gd _build_zone's spatial shader, the safe zone's wall,
// as one URP shader. Godot's render mode (unshaded, cull_disabled, depth_draw_never, blend_mix, shadows_disabled) and
// fragment code, with Godot's UV (V = 0 at the top of the wall: ZoneWall's mesh holds Unity's 1 - V) and Godot's TIME (here
// the time since the level loaded). The tint is sRGB as the shader code sees it (ZoneWall sets it); the ALBEDO is sRGB in
// Godot's Compatibility renderer, which makes it linear with its srgb_to_linear before the fog and the tone (WorldLook.hlsl
// WorldOutput); the alpha is kept. The edges of smoothstep(1.0, 0.35, UV.y) are the wrong way round, which GLSL ES leaves
// undefined: WorldSmoothstep writes out what Godot's GPUs compute. ZoneWall.Fragment is the C# twin (keep the two the same);
// where the wall blends is URP's, not Godot's: ZoneWall.cs says how much that shows.
// A file in a Resources folder, so it ships (ZoneWall loads it by name).
Shader "WolfArena/World Zone"
{
    Properties
    {
        _Tint ("Tint (sRGB, as the shader code sees it)", Vector) = (0.35, 0.62, 1.0, 0.42)
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" }

        Pass
        {
            Name "Zone"
            Tags { "LightMode" = "UniversalForward" }
            // blend_mix: Godot's colour blend and its alpha blend (one, one minus the source's alpha)
            Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            // a graphics level's short way out (WorldLook.hlsl)
            #pragma multi_compile_fragment _ _WORLD_LOW _WORLD_MEDIUM _WORLD_HIGH
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Assets/WolfArena/Shaders/WorldLook.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Tint;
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
                float3 positionWS : TEXCOORD1;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.uv = float2(input.uv.x, 1.0 - input.uv.y);     // Godot's UV
                return output;
            }

            float4 Frag(Varyings input) : SV_Target
            {
                float2 uv = input.uv;
                float stripes = 0.5 + 0.5 * sin((uv.x * 260.0 + uv.y * 30.0) + _Time.y * 3.0);
                float fade = WorldSmoothstep(1.0, 0.35, uv.y) * WorldSmoothstep(0.0, 0.08, uv.y);
                float3 albedo = lerp(_Tint.rgb, float3(1.0, 1.0, 1.0), 0.25 * stripes);
                float alpha = _Tint.a * (0.4 + 0.6 * stripes) * fade;
                return float4(WorldOutput(WorldSrgbToLinear(albedo), input.positionWS), alpha);
            }
            ENDHLSL
        }
    }
}
