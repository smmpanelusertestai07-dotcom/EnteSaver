// World lane (lanes/world.txt STEP 3, "effects.gd"): the material of scripts/effects.gd _mat() (the tracers, the muzzle
// flashes, the particle bursts, the explosion's ball) and of its hit splash (a Sprite3D's material), as one URP shader.
// Godot's StandardMaterial3D with shading_mode UNSHADED, transparency ALPHA, blend_mode ADD or MIX, cull_mode DISABLED,
// depth_draw_mode OPAQUE_ONLY (no depth writes for a transparent surface), vertex_color_use_as_albedo, and for the muzzle
// flash its albedo texture and billboard_mode ENABLED with billboard_keep_scale; the splash's no_depth_test and
// render_priority 2 come from its material's _ZTest and render queue. The meshes carry no vertex colour (Godot's COLOR
// is then white, as the bursts' particle colour is), so the albedo is _BaseColor x the texture x _Modulate.
// Colours as the Compatibility renderer computes them: albedo_color as written (sRGB), the texture's sRGB bytes (the
// sampler decodes them, LinearToSRGB gives them back), _Modulate (a Sprite3D's modulate, sRGB; an instance's
// transparency in its alpha) multiplied, the product made linear with Godot's srgb_to_linear, then the map's fog and tone
// (WorldLook.hlsl WorldOutput), as every unshaded world surface. The blends are Godot's: MIX (src alpha, one minus src
// alpha; the alpha channel one, one minus src alpha), ADD (src alpha, one; the alpha channel src alpha, one); where the
// blend happens is URP's, not Godot's (WorldLook.hlsl says how much that shows).
// BILLBOARD (Godot's BaseMaterial3D code): MODELVIEW_MATRIX = VIEW_MATRIX * mat4(INV_VIEW_MATRIX[0], INV_VIEW_MATRIX[1],
// INV_VIEW_MATRIX[2], MODEL_MATRIX[3]), then the model's scale kept (the lengths of its three axes): the quad faces the
// camera with the camera's own up, so a roll of the model (effects.gd muzzle_flash's rotate_object_local) never shows.
// PUFFS (_Billboard 2, the game's own: a burst's dust, smoke and fire, EffectBurst.cs): a burst's mesh is many flat pieces, and the
// eight corners of each stand at its middle: every corner is moved out toward the camera's right and up by the puff's radius
// (TEXCOORD1: the radius in metres, and how much of the puff is left). It is drawn round, whole in its middle and nothing from its
// edge on (Effects.PuffAlpha is its C# twin); close before the camera it thins out and is gone (Effects.PuffNear). TEXCOORD1 is read
// for them alone: no other mesh of the effects has it.
// FLASHES (_Billboard 3, the game's own: Effects.MuzzleFlash): a billboard that keeps the model's turn about its own front, so a
// flash's tongue lies along its barrel (Effects.FlashTurn), and never takes more than FLASH_MOST of the picture's height (Effects.FlashDrawn is its C# twin).
// TRAILS (_Billboard 4, the game's own: Effects.Tracer): a bullet's strip along the model's Z, turned to the camera about it, some
// lines of the picture wide however far it is (Effects.TrailDrawn is its C# twin), _BaseColor in its middle and _Modulate at its
// edges, thin where it begins; the length of the model's X says how much of it shows.
// STREAKS (_Billboard 5, the game's own: a hit's sparks, EffectBurst.cs): a burst's strips along the way each of them flies, turned to
// the camera about it as a trail is and coloured as one; every corner stands on its strip's middle line and has that way in TEXCOORD1
// (EffectBurst.Way), and is moved out by half the strip's width: 1.2 cm, never less than two lines of a picture 960 high.
// FLAT SHADES (_Billboard 6, the game's own: the dark place under a fighter's feet, FighterFootShade.cs): flat pieces that lie where
// their corners are, drawn as a puff is: whole in the middle, nothing at the edge, TEXCOORD1.y of it left. Below 0 it is the sun's
// shadow of a body (FighterFootShade.Sun.cs): uv.x across, 0.36 m to each side, uv.y from his feet to his head.
// Ported from the Godot Engine (scene/resources/material.cpp, BaseMaterial3D's billboard code), MIT: Copyright (c)
// 2014-present Godot Engine contributors (see AUTHORS.md); Copyright (c) 2007-2014 Juan Linietsky, Ariel Manzur. The
// notice ships with the game (Assets/WolfArena/Licences.txt, "Godot Engine").
// A file in a Resources folder, so it ships (Effects loads it by name).
Shader "WolfArena/World Effect"
{
    Properties
    {
        _BaseColor ("Albedo (sRGB, as written)", Vector) = (1, 1, 1, 1)
        _BaseMap ("Albedo texture (sRGB)", 2D) = "white" {}
        _Modulate ("Instance colour (sRGB) and transparency", Vector) = (1, 1, 1, 1)
        _Billboard ("Billboard, keeping the scale (1), a burst's puffs (2), a flash (3), a trail (4), a burst's streaks (5), flat shades (6)", Float) = 0
        _SrcBlend ("Colour source blend", Float) = 5
        _DstBlend ("Colour destination blend", Float) = 1
        _SrcBlendA ("Alpha source blend", Float) = 5
        _DstBlendA ("Alpha destination blend", Float) = 1
        _ZTest ("Depth test", Float) = 4
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" }

        Pass
        {
            Name "Effect"
            Tags { "LightMode" = "UniversalForward" }
            Blend [_SrcBlend] [_DstBlend], [_SrcBlendA] [_DstBlendA]
            ZWrite Off
            ZTest [_ZTest]
            Cull Off

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            // a graphics level's short way out (WorldLook.hlsl)
            #pragma multi_compile_fragment _ _WORLD_LOW _WORLD_MEDIUM _WORLD_HIGH
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Assets/WolfArena/Shaders/WorldLook.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                float4 _BaseMap_ST;
                half4 _Modulate;
                float _Billboard;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                float2 puff : TEXCOORD1;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                float left : TEXCOORD2;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.left = input.puff.y;
                if (_Billboard < 0.5 || _Billboard > 5.5)
                {
                    output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                    output.positionCS = TransformWorldToHClip(output.positionWS);
                }
                else if (_Billboard > 4.5)
                {
                    float3 way = float3(input.puff, 1.0 - abs(input.puff.x) - abs(input.puff.y));
                    if (way.z < 0.0)
                        way.xy = (1.0 - abs(way.yx)) * float2(way.x < 0.0 ? -1.0 : 1.0, way.y < 0.0 ? -1.0 : 1.0);
                    float3 positionVS = TransformWorldToView(TransformObjectToWorld(input.positionOS.xyz));
                    float3 side = cross(mul((float3x3)UNITY_MATRIX_V, way), positionVS);
                    side *= rsqrt(max(dot(side, side), 1e-6));
                    float px = 2.0 * max(-positionVS.z, 0.0) / (abs(UNITY_MATRIX_P._m11) * 960.0);
                    positionVS += side * ((input.uv.x - 0.5) * max(0.020, 4.0 * px));       // (Effects.STREAK_WIDE, STREAK_LEAST_PX)
                    output.left = 1.0;
                    output.positionWS = mul(UNITY_MATRIX_I_V, float4(positionVS, 1.0)).xyz;
                    output.positionCS = TransformWViewToHClip(positionVS);
                }
                else if (_Billboard > 3.5)
                {
                    // from a to b; what is nearer than 0.4 m, or behind the camera, is cut off
                    float3 a = TransformWorldToView(TransformObjectToWorld(float3(0.0, 0.0, -0.5)));
                    float3 b = TransformWorldToView(TransformObjectToWorld(float3(0.0, 0.0, 0.5)));
                    float t = input.positionOS.z + 0.5, run = a.z - b.z;
                    float cut = saturate((0.4 + a.z) / (abs(run) < 1e-3 ? 1e-3 : run));
                    if (-a.z < 0.4)
                        t = -b.z < 0.4 ? 0.0 : max(t, cut);
                    else if (-b.z < 0.4)
                        t = min(t, cut);
                    float3 positionVS = lerp(a, b, t);
                    float3 side = cross(b - a, a);                       // (to the camera: the same all along it)
                    side *= rsqrt(max(dot(side, side), 1e-6));
                    // a line of a picture 960 high there: 3 (Effects.TRAIL_LEAST_PX) to 7 of them, 2.2 cm in between
                    float px = 2.0 * max(-positionVS.z, 0.0) / (abs(UNITY_MATRIX_P._m11) * 960.0);
                    positionVS += side * (input.positionOS.x * 0.5 * clamp(0.022, 3.0 * px, 7.0 * px));
                    output.left = length(UNITY_MATRIX_M._m00_m10_m20);
                    output.positionWS = mul(UNITY_MATRIX_I_V, float4(positionVS, 1.0)).xyz;
                    output.positionCS = TransformWViewToHClip(positionVS);
                }
                else if (_Billboard > 2.5)
                {
                    float3 positionVS = TransformWorldToView(TransformObjectToWorld(float3(0.0, 0.0, 0.0)));
                    float size = length(UNITY_MATRIX_M._m00_m10_m20);
                    // 0.2 of the picture's height at its distance (Effects.FLASH_MOST)
                    float most = 0.2 * 2.0 * max(-positionVS.z, 0.0) / abs(UNITY_MATRIX_P._m11);
                    positionVS.xy += mul((float2x2)UNITY_MATRIX_M, input.positionOS.xy) * min(1.0, most / max(size, 1e-4));
                    output.positionWS = mul(UNITY_MATRIX_I_V, float4(positionVS, 1.0)).xyz;
                    output.positionCS = TransformWViewToHClip(positionVS);
                }
                else if (_Billboard > 1.5)
                {
                    float3 positionVS = TransformWorldToView(TransformObjectToWorld(input.positionOS.xyz));
                    // nothing of it nearer than 0.6 m, all of it from 1.5 m on (Effects.PuffNear)
                    float near = saturate((-positionVS.z - 0.6) / (1.5 - 0.6));
                    output.left *= near;
                    positionVS.xy += (input.uv * 2.0 - 1.0) * (near > 0.0 ? input.puff.x : 0.0);
                    output.positionWS = mul(UNITY_MATRIX_I_V, float4(positionVS, 1.0)).xyz;
                    output.positionCS = TransformWViewToHClip(positionVS);
                }
                else
                {
                    // the camera's right and up at the model's origin, each axis scaled by the model's own scale
                    float3 scale = float3(length(UNITY_MATRIX_M._m00_m10_m20), length(UNITY_MATRIX_M._m01_m11_m21),
                        length(UNITY_MATRIX_M._m02_m12_m22));
                    float3 originVS = TransformWorldToView(TransformObjectToWorld(float3(0.0, 0.0, 0.0)));
                    float3 positionVS = originVS + input.positionOS.xyz * scale;
                    output.positionWS = mul(UNITY_MATRIX_I_V, float4(positionVS, 1.0)).xyz;
                    output.positionCS = TransformWViewToHClip(positionVS);
                }
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                return output;
            }

            float4 Frag(Varyings input) : SV_Target
            {
                half4 texel = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv);
#if defined(WORLD_SHORT)
                half4 albedo = half4(WorldTexelSrgb(texel.rgb), texel.a) * _BaseColor * _Modulate;
#else
                float4 albedo = float4(LinearToSRGB(texel.rgb), texel.a) * _BaseColor * _Modulate;
#endif
                if ((_Billboard > 1.5 && _Billboard < 2.5) || _Billboard > 5.5)
                {
                    float2 p = input.uv * 2.0 - 1.0;
                    float soft = saturate(1.0 - dot(p, p));
                    UNITY_BRANCH
                    if (input.left < 0.0)
                    {
                        // how far inside legs, trunk or head it lies (m; FighterFootShade.SUN_HALF, SUN_STANDS); 8 cm are the soft edge
                        float x = abs(p.x) * 0.36, y = input.uv.y, wide = smoothstep(0.0, 0.5, y), legs = 0.065 + 0.04 * wide - abs(x - 0.15 + 0.10 * wide);
                        float trunk = 0.17 + 0.085 * smoothstep(0.44, 0.66, y) - 0.15 * smoothstep(0.72, 0.86, y) - x;
                        float inside = max(min(legs, (0.54 - y) * 1.9), min(trunk, (y - 0.42) * 1.9));
                        inside = max(min(inside, min(y, 0.875 - y) * 1.9), 0.13 - length(float2(x, (y - 0.91) * 1.9)));
                        albedo = float4(0.118, 0.141, 0.188, saturate(inside * 12.5 + 0.5) * -input.left);
                    }
                    else
                        albedo.a *= soft * soft * input.left;
                }
                if (_Billboard > 3.5 && _Billboard < 5.5)
                {
                    float across = abs(input.uv.x * 2.0 - 1.0);
                    albedo.rgb = lerp(_BaseColor.rgb, _Modulate.rgb, smoothstep(0.3, 0.6, across));
                    albedo.a = (1.0 - smoothstep(0.7, 1.0, across)) * smoothstep(0.0, 0.3, input.uv.y) * input.left;
                }
                return float4(WorldOutput(WorldSrgbToLinear(albedo.rgb), input.positionWS), albedo.a);
            }
            ENDHLSL
        }
    }
}
