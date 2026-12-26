// shield_wall.gd ghost_material() (unity/arena STEP 2a): the see-through preview of where a wall would stand (the
// player's wall in hand: player.gd's item preview, STEP 2c), a pulsing glow in the colour of one's own side (flood teal; cyan
// in the Godot game: Tools/ported_from/own_look.txt), brightest at grazing angles. Godot's
// render mode (unshaded, blend_add, depth_draw_never, cull_back, shadows_disabled) and its fragment code; as on Godot's
// Compatibility renderer (the game's) the tint goes in as written and the ALBEDO is sRGB, made linear with Godot's
// srgb_to_linear (an unshaded surface shows its albedo; while the camera's target is Godot's 3D buffer, the glow on:
// WorldLook.hlsl WorldWrite, it goes in there). Godot's TIME is the time since the level loaded here. Ported
// from the Godot Engine 4.7.2 (drivers/gles3/shaders/tonemap_inc.glsl: srgb_to_linear), MIT: Copyright (c)
// 2014-present Godot Engine contributors; Copyright (c) 2007-2014 Juan Linietsky, Ariel Manzur (Licences.txt, "Godot
// Engine"). A file in a Resources folder, so it ships (ShieldWall loads it by name).
Shader "WolfArena/Shield Ghost"
{
    Properties
    {
        _Tint ("Tint (as Godot's shader writes it)", Vector) = (0.09, 0.82, 0.76, 0)
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" }

        Pass
        {
            Name "Ghost"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha One
            ZWrite Off
            Cull Back

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Assets/WolfArena/Shaders/WorldLook.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Tint;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                VertexPositionInputs position = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = position.positionCS;
                output.positionWS = position.positionWS;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                return output;
            }

            float4 Frag(Varyings input) : SV_Target
            {
                float3 normal = normalize(input.normalWS);
                float3 view = GetWorldSpaceNormalizeViewDir(input.positionWS);
                float fres = pow(1.0 - saturate(dot(normal, view)), 1.6);
                float pulse = 0.85 + 0.15 * sin(_Time.y * 6.0);
                float3 albedo = _Tint.rgb * (0.18 + 0.9 * fres) * pulse;
                float3 color = WorldSrgbToLinear(albedo);
                return float4(_WorldGlow > 0.5 ? WorldWrite(WorldEncode(color)) : color, 1.0);
            }
            ENDHLSL
        }
    }
}
