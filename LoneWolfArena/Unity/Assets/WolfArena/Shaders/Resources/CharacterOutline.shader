// Chars lane: character_model.gd's ENEMY OUTLINE hull (OUTLINE_SHADER): the skin and outfit surfaces of an enemy drawn
// again, front faces culled, unshaded, without shadows, depth writes or fog, pushed out along their normals grow_m in
// view space and width_px pixels on screen (720p pixels; more on LOW, whose picture is drawn at 0.7 of its size without
// smooth edges: _WidthLowPx; whole up to 10 m, thinner from there and gone at 20 m, a sight's zoom taken off), and drawn
// only where the stencil is not OUTLINE_STENCIL: every surface of an outlined fighter writes it (Character.shader), so
// the edge shows outside the silhouette only. The hull keeps its true depth test, so walls hide it with the fighter.
// Godot draws a material that never writes depth in its alpha pass, after every opaque surface: the Transparent queue
// here, its first (OUTLINE_QUEUE). One shared material for every enemy (CharacterModel.OutlineMaterial), its colour OUTLINE_COLOR
// (sRGB as written, srgb_to_linear as Godot's renderer converts an albedo), then the tone as every
// surface's (WorldLook.hlsl: unshaded, no fog).
// The hull is the Godot game's own outline shader (scripts/character_model.gd). Ported from the Godot Engine (an unshaded
// colour's conversion: drivers/gles3/shaders/scene.glsl), MIT: Copyright (c) 2014-present Godot Engine contributors (see
// AUTHORS.md); Copyright (c) 2007-2014 Juan Linietsky, Ariel Manzur. The notice ships with the game
// (Assets/WolfArena/Licences.txt, "Godot Engine").
Shader "WolfArena/Character Outline"
{
    Properties
    {
        _Color ("Colour (sRGB, as written)", Vector) = (1, 0.13, 0.1, 1)
        _WidthPx ("Width (pixels of a 720 high view)", Float) = 2
        _WidthLowPx ("Width on LOW", Float) = 3
        _GrowM ("Grow along the normal (m)", Float) = 0.004
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" }

        Pass
        {
            Name "Outline"
            Tags { "LightMode" = "UniversalForward" }
            Cull Front
            ZWrite Off
            ZTest LEqual
            Stencil
            {
                Ref 1
                Comp NotEqual
                Pass Keep
            }

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
            #include "Assets/WolfArena/Shaders/WorldLook.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                float _WidthPx;
                float _WidthLowPx;
                float _GrowM;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                float3 normalVS = normalize(TransformWorldToViewDir(TransformObjectToWorldNormal(input.normalOS)));
                float3 positionVS = TransformWorldToView(TransformObjectToWorld(input.positionOS.xyz)) + normalVS * _GrowM;
                float4 clip = TransformWViewToHClip(positionVS);
                float2 dir = mul((float3x3)GetViewToHClipMatrix(), normalVS).xy;
                float width = _WorldPasses.y > 0.5 ? _WidthLowPx : _WidthPx;
                float zoom = abs(GetViewToHClipMatrix()._m11) / 1.7320508;      // (1 at 60 degrees)
                float away = -positionVS.z / zoom;
                width *= saturate((20.0 - away) / 10.0);                        // whole to 10 m, gone at 20 m (CharacterModel.Line.cs)
                if (dot(dir, dir) > 1e-8)
                    clip.xy += normalize(dir) * width * (2.0 / 720.0) * float2(_ScreenParams.y / _ScreenParams.x, 1.0) * clip.w;
                output.positionCS = clip;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float3 color = WorldSrgbToLinear(_Color.rgb);
                if (_WorldLookOn < 0.5)
                    return half4(color, 1.0h);
                // the scene shader's write into the 3D buffer (8-bit on LOW: it clips at 1.0), then the post pass
                float3 buffer = WorldEncode(color);
                if (_WorldPasses.y > 0.5)
                    buffer = min(buffer, 1.0);
                return half4(WorldWrite(buffer), 1.0h);
            }
            ENDHLSL
        }
    }
}
