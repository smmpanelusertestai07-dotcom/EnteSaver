// World lane (lanes/world.txt STEP 1d): the map's StandardMaterial3D as one URP shader. map_kit.gd's materials are
// Godot StandardMaterial3Ds (mat(), _std(): albedo colour and texture with uv1 scale and offset, roughness, metallic,
// metallic_specular, a normal map, emission, alpha blend or scissor, unshaded, culling, depth writes, vertex colour as
// albedo); MapMaterials.cs makes one material of this shader per key with Godot's values.
// A file in a Resources folder, so it ships (MapMaterials loads it by name): a build holds only the shaders something
// in it references, and URP's Lit is not one of them when its materials are made at run time. It also keeps what Lit
// cannot: Godot's dielectric reflectance F0 = 0.16 * metallic_specular^2 (Lit fixes 0.04), Godot's normal map depth
// (a mix of the vertex normal and the mapped one), and the walls the sun and the fill light leave out (_SunLit 0:
// map_builder.gd's light cull masks skip LAYER_WALLS).
// Light: Assets/WolfArena/Shaders/WorldLighting.hlsl (shared with WorldContainer: the sun with the graphics level's
// shadows, the fill, Godot's diffuse and F0, the environment's ambient), emission added; unshaded surfaces are their
// albedo. Then the environment's fog and tone (WorldLook.hlsl WorldOutput, STEP 1f), on every surface as Godot does.
// Shadow casting: WorldShadowCaster.hlsl.
// The albedo as Godot's Compatibility renderer makes it: the texture's sRGB value x albedo_color (sRGB, set raw) x the
// vertex colour when it is the albedo, then its srgb_to_linear (the cubic) on the product; vertex_color_is_srgb changes
// nothing there (the renderer's OUTPUT_IS_SRGB), as Goldens/World/blend_dump.json shows. The emission comes made linear
// the same way (MapMaterials). The decals' alpha follows _AlphaCurve (WorldLook.hlsl: blends).
// Ported from the Godot Engine (the albedo's conversion and the normal map's depth: drivers/gles3/shaders/scene.glsl),
// MIT: Copyright (c) 2014-present Godot Engine contributors (see AUTHORS.md); Copyright (c) 2007-2014 Juan Linietsky,
// Ariel Manzur. The notice ships with the game (Assets/WolfArena/Licences.txt, "Godot Engine").
Shader "WolfArena/World Map"
{
    Properties
    {
        _BaseColor ("Albedo colour (sRGB, as written)", Vector) = (1, 1, 1, 1)
        _BaseMap ("Albedo texture", 2D) = "white" {}
        [Normal] _BumpMap ("Normal map", 2D) = "bump" {}
        _BumpScale ("Normal map depth (0: none)", Float) = 0
        _Roughness ("Roughness", Range(0, 1)) = 1
        _Metallic ("Metallic", Range(0, 1)) = 0
        _Specular ("Specular (metallic_specular)", Range(0, 1)) = 0.5
        _Emission ("Emission (linear: Godot's srgb_to_linear of colour x energy)", Vector) = (0, 0, 0, 0)
        _UseVertexColor ("Vertex colour as albedo", Float) = 0
        _Unshaded ("Unshaded", Float) = 0
        _ReceiveShadows ("Receives shadows", Float) = 1
        _SunLit ("Lit by the sun and the fill light", Float) = 1
        _FillLit ("Lit by the fill light (the short programs': the light's culling mask)", Float) = 1
        [Toggle(_ALPHATEST_ON)] _AlphaClip ("Alpha scissor (the keyword's variant: MapMaterials.SetCutOut)", Float) = 0
        _Cutoff ("Alpha scissor threshold", Range(0, 1)) = 0.5
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull", Float) = 2
        [Enum(UnityEngine.Rendering.BlendMode)] _SrcBlend ("Source blend", Float) = 1
        [Enum(UnityEngine.Rendering.BlendMode)] _DstBlend ("Destination blend", Float) = 0
        _ZWrite ("Depth write", Float) = 1
        _AlphaCurve ("Alpha curve (1 - (1 - a)^curve; 1: none)", Float) = 1
        _NoFog ("Out of the fog (disable_fog)", Float) = 0
        _Slanted ("Seen at a slant from everywhere: finer mip levels where there is no slant filter (_WorldSlantMip)", Float) = 0
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
        #include "Assets/WolfArena/Shaders/WorldLook.hlsl"

        // One layout for every pass: the SRP Batcher draws these materials without a per-material upload.
        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            half4 _Emission;
            half _BumpScale;
            half _Roughness;
            half _Metallic;
            half _Specular;
            half _UseVertexColor;
            half _AlphaCurve;
            half _NoFog;
            half _Unshaded;
            half _ReceiveShadows;
            half _SunLit;
            half _Cutoff;
            half _Slanted;
            half _FillLit;
        CBUFFER_END

        TEXTURE2D(_BaseMap);
        SAMPLER(sampler_BaseMap);
        TEXTURE2D(_BumpMap);
        SAMPLER(sampler_BumpMap);

        // The colour a surface's texture is multiplied by, from the vertex program: albedo_color, x the vertex colour when it is the
        // albedo.
        half4 WorldPaint(half4 vertexColor)
        {
            return _UseVertexColor > 0.5h ? _BaseColor * vertexColor : _BaseColor;
        }

        // Godot's albedo and alpha: the texture's sRGB value x that colour, then srgb_to_linear on the product (Godot's cubic).
        half4 WorldAlbedo(float2 uv, half4 paint)
        {
            half4 texel = SAMPLE_TEXTURE2D_BIAS(_BaseMap, sampler_BaseMap, uv, _Slanted * _WorldSlantMip);
            half4 albedo = half4(WorldTexelSrgb(texel.rgb), texel.a) * paint;
            return half4(WorldSrgbToLinear(albedo.rgb), albedo.a);
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Blend [_SrcBlend] [_DstBlend]
            ZWrite [_ZWrite]
            Cull [_Cull]

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            // The graphics levels: sun shadows off (LOW) or, from MEDIUM up, in two splits with soft edges;
            // per-pixel additional lights (the fill) on every level (Forward: the project's rendering path).
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            // whose light (one of them on, or none: StageLight.Follow): the lobby stage's (WorldStage.hlsl), a graphics level's short
            // program (WorldLook.hlsl), else the long way. The vertex program hands the short ones the shadow's place.
            #pragma multi_compile _ _WORLD_STAGE _WORLD_LOW _WORLD_MEDIUM _WORLD_HIGH
            // [sp-lineup] the lobby's key light casts its shadow from MEDIUM up (lobby.gd _apply_quality; URP draws it
            // once the level's pipeline asset has additional-light shadows: the integrator's)
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            // the cut-out (_AlphaClip) is a variant of its own, on the few materials that have one: a program with a discard in
            // it, reached or not, keeps a phone's GPU from leaving out what is hidden before it is shaded
            #pragma multi_compile_local_fragment _ _ALPHATEST_ON
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Assets/WolfArena/Shaders/WorldLighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float4 tangentOS : TANGENT;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                half3 normalWS : TEXCOORD2;
                half4 tangentWS : TEXCOORD3;
                half4 color : TEXCOORD4;
                WORLD_SHORT_PLACES(5, 6, 7, 8)
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                VertexPositionInputs position = GetVertexPositionInputs(input.positionOS.xyz);
                VertexNormalInputs normal = GetVertexNormalInputs(input.normalOS, input.tangentOS);
                output.positionCS = position.positionCS;
                output.positionWS = position.positionWS;
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                output.normalWS = normal.normalWS;
                output.tangentWS = half4(normal.tangentWS, input.tangentOS.w * GetOddNegativeScale());
                output.color = WorldPaint(input.color);
                WORLD_SHORT_PLACES_OUT(output)
                return output;
            }

            half4 Frag(Varyings input, FRONT_FACE_TYPE frontFace : FRONT_FACE_SEMANTIC) : SV_Target
            {
                half4 albedo = WorldAlbedo(input.uv, input.color);
#if defined(_ALPHATEST_ON)
                clip(albedo.a - _Cutoff);
#endif
                WORLD_SHORT_PLACES_IN(input, half(1.0) - _NoFog, _ReceiveShadows)
                half3 color = albedo.rgb;
                half3 sunLight = 0.0h;
                if (_Unshaded < 0.5h)
                {
                    half3 normalWS = normalize(input.normalWS);
                    if (_BumpScale != 0.0h)
                    {
                        // Godot: normalize(mix(NORMAL, the mapped normal, normal_map_depth))
                        half3 tangentNormal = UnpackNormal(SAMPLE_TEXTURE2D_BIAS(_BumpMap, sampler_BumpMap, input.uv, _Slanted * _WorldSlantMip));
#if defined(WORLD_SHORT)
                        normalWS = WorldShortRelief(normalWS, input.tangentWS, tangentNormal, _BumpScale);
#else
                        half3 tangentWS = normalize(input.tangentWS.xyz);
                        half3 bitangentWS = input.tangentWS.w * cross(normalWS, tangentWS);
                        half3 mapped = TransformTangentToWorld(tangentNormal, half3x3(tangentWS, bitangentWS, normalWS));
                        normalWS = normalize(lerp(normalWS, mapped, _BumpScale));
#endif
                    }
                    // a two-sided surface is lit on the side it is seen from (Godot flips the back face's normal)
                    normalWS = IS_FRONT_VFACE(frontFace, normalWS, -normalWS);

#if defined(WORLD_SHORT)
                    WorldFillLit = _FillLit;
#endif
                    color = WorldLit(albedo.rgb, albedo.a, _Metallic, _Specular, _Roughness, normalWS, input.positionWS,
                        _ReceiveShadows, _SunLit, sunLight) + _Emission.rgb;
                }
#if defined(WORLD_SHORT)
                half alpha = albedo.a;
                UNITY_BRANCH
                if (_AlphaCurve != 1.0 && _WorldGlow < 0.5)      // (a decal where URP blends: below)
                    alpha = half(1.0) - pow(saturate(half(1.0) - alpha), _AlphaCurve);
                return half4(WorldShortOut(color, sunLight, WorldHaze), alpha);
#else
                // [sp-lineup] disable_fog (the lobby's additive glows and its skyline card): fogged as at the camera, not at all
                float3 fogAt = _NoFog > 0.5h ? _WorldSpaceCameraPos : input.positionWS;
                // (in Godot's own buffer the alpha is Godot's)
                return half4(WorldOutputLit(color, sunLight, fogAt), _AlphaCurve == 1.0h || _WorldGlow > 0.5 ? albedo.a
                    : 1.0h - pow(saturate(1.0h - albedo.a), _AlphaCurve));
#endif
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull [_Cull]

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex ShadowVert
            #pragma fragment ShadowFrag
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #pragma multi_compile_local_fragment _ _ALPHATEST_ON
            #include "Assets/WolfArena/Shaders/WorldShadowCaster.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                half4 color : TEXCOORD1;
            };

            Varyings ShadowVert(Attributes input)
            {
                Varyings output;
                output.positionCS = WorldShadowCasterPositionCS(input.positionOS.xyz, input.normalOS);
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                output.color = WorldPaint(input.color);
                return output;
            }

            half4 ShadowFrag(Varyings input) : SV_Target
            {
#if defined(_ALPHATEST_ON)
                clip(WorldAlbedo(input.uv, input.color).a - _Cutoff);
#endif
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R
            Cull [_Cull]

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex DepthVert
            #pragma fragment DepthFrag
            #pragma multi_compile_local_fragment _ _ALPHATEST_ON

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                half4 color : TEXCOORD1;
            };

            Varyings DepthVert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                output.color = WorldPaint(input.color);
                return output;
            }

            half DepthFrag(Varyings input) : SV_Target
            {
#if defined(_ALPHATEST_ON)
                clip(WorldAlbedo(input.uv, input.color).a - _Cutoff);
#endif
                return input.positionCS.z;
            }
            ENDHLSL
        }
    }
}
