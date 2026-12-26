// A man at the lens (Thinning in Scripts/Game/Fighters/CharacterModel.Thin.cs says which parts of him and how much): with a wall at his back the camera
// stands close behind one's own man, and whole he would fill the picture and hide what he aims at. He keeps his clothes, his
// colours, his light and his shadow; single pixels of him are left out, in a fixed pattern of 8 x 8, so the hall is seen between them
// and nothing is blended: one pass, solid things' queue, no surface shows through another of his own.
// The light is Character.shader's in a level's short program, line for line (its tests: Tests/Game/Fighters/ThinnedTests.cs), and
// his gun's (WorldMap.shader's Standard) the same sums. CharacterModel.Thin.cs makes a material of this shader from each of his own:
// the properties have the names they have there.
// Ported from the Godot Engine as Character.shader is (light_compute's rim, the albedo's conversion, the normal map's depth:
// drivers/gles3/shaders/scene.glsl; grow: BaseMaterial3D), MIT: Copyright (c) 2014-present Godot Engine contributors
// (see AUTHORS.md); Copyright (c) 2007-2014 Juan Linietsky, Ariel Manzur. The notice ships with the game
// (Assets/WolfArena/Licences.txt, "Godot Engine").
Shader "WolfArena/Thinned"
{
    Properties
    {
        _BaseColor ("Albedo colour (sRGB, as written)", Vector) = (1, 1, 1, 1)
        _BaseMap ("Albedo texture", 2D) = "white" {}
        [Normal] _BumpMap ("Normal map", 2D) = "bump" {}
        _BumpScale ("Normal map depth (0: none)", Float) = 0
        _OrmMap ("Roughness (G) and metallic (B) texture, linear", 2D) = "white" {}
        _Roughness ("Roughness", Range(0, 1)) = 1
        _Metallic ("Metallic", Range(0, 1)) = 0
        _Specular ("Specular (metallic_specular)", Range(0, 1)) = 0.5
        _Rim ("Rim", Float) = 0
        _RimTint ("Rim tint", Float) = 0
        _Edge ("Edge light: colour (linear), a: on", Vector) = (0, 0, 0, 0)
        _EdgeShape ("Edge light: cover near and far, from (m), 1 / (to - from)", Vector) = (0, 0, 0, 0)
        _Grow ("Grow along the normal (m)", Float) = 0
        _Emission ("Emission of a gun's surface (linear)", Vector) = (0, 0, 0, 0)
        _EmissionMap ("Emission texture (sRGB)", 2D) = "black" {}
        _EmissionEnergy ("Emission energy (white x the texture)", Float) = 0
        _EmissionTint ("Emission colour (sRGB, x the texture)", Vector) = (1, 1, 1, 1)
        _EmissionBand ("Its bands: a metre, a second, how deep; 8 / the metres it ends at (0: never)", Vector) = (0, 0, 0, 0)
        _EmissionWay ("How far it has come: from the height (m), its reach (m), 1 / its soft end (m)", Vector) = (0, 1000, 1, 0)
        [Toggle(_ALPHATEST_ON)] _AlphaClip ("Alpha scissor (the keyword's variant: MapMaterials.SetCutOut)", Float) = 0
        _Cutoff ("Alpha scissor threshold", Range(0, 1)) = 0.5
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull", Float) = 2
        [Enum(UnityEngine.Rendering.StencilOp)] _StencilPass ("Stencil (Replace: an outlined fighter's silhouette)", Float) = 0
        _ThinNear ("Thinned by the metres to the lens (Thinning.Near)", Vector) = (0, 1, 0, 1)
        _ThinLine ("Thinned by the metres from the crosshair's line (Thinning.Line)", Vector) = (0, 0, 0, 0)
    }

    SubShader
    {
        Tags { "RenderType" = "TransparentCutout" "RenderPipeline" = "UniversalPipeline" "Queue" = "AlphaTest" }

        HLSLINCLUDE
        #if !defined(_WORLD_LOW) && !defined(_WORLD_MEDIUM) && !defined(_WORLD_HIGH)
        #define _WORLD_MEDIUM 1
        #endif
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Assets/WolfArena/Shaders/WorldLook.hlsl"

        // One layout for every pass: the SRP Batcher draws these materials without a per-material upload.
        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            half _BumpScale;
            half _Roughness;
            half _Metallic;
            half _Specular;
            half _Rim;
            half _RimTint;
            float _Grow;
            half4 _Edge;
            half4 _EdgeShape;
            half _EmissionEnergy;
            half _Cutoff;
            half4 _Emission;
            half4 _EmissionTint;
            float4 _EmissionBand;
            half4 _EmissionWay;
            half4 _ThinNear;
            half4 _ThinLine;
        CBUFFER_END

        TEXTURE2D(_BaseMap);
        SAMPLER(sampler_BaseMap);
        TEXTURE2D(_BumpMap);
        SAMPLER(sampler_BumpMap);
        TEXTURE2D(_OrmMap);
        SAMPLER(sampler_OrmMap);
        TEXTURE2D(_EmissionMap);
        SAMPLER(sampler_EmissionMap);

        half4 CharacterAlbedoSrgb(float2 uv)
        {
            half4 texel = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv);
            return half4(WorldTexelSrgb(texel.rgb), texel.a) * _BaseColor;
        }

        float3 CharacterGrow(float3 positionOS, float3 normalOS)
        {
            return positionOS + normalOS * _Grow;
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Cull [_Cull]
            Stencil
            {
                Ref 1
                Comp Always
                Pass [_StencilPass]
            }

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            // a match alone draws it: a graphics level's short program (WorldLook.hlsl), MEDIUM's where none is on
            #pragma multi_compile _WORLD_MEDIUM _WORLD_LOW _WORLD_HIGH
            #pragma multi_compile_local_fragment _ _ALPHATEST_ON
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Assets/WolfArena/Shaders/WorldLighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float4 tangentOS : TANGENT;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                half3 normalWS : TEXCOORD2;
                half4 tangentWS : TEXCOORD3;
                WORLD_SHORT_PLACES(4, 5, 6, 7)
                half2 fromLine : TEXCOORD8;        // metres from the line through the middle of the picture: right, up
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                VertexPositionInputs position = GetVertexPositionInputs(CharacterGrow(input.positionOS.xyz, input.normalOS));
                VertexNormalInputs normal = GetVertexNormalInputs(input.normalOS, input.tangentOS);
                output.positionCS = position.positionCS;
                output.positionWS = position.positionWS;
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                output.normalWS = normal.normalWS;
                output.tangentWS = half4(normal.tangentWS, input.tangentOS.w * GetOddNegativeScale());
                WORLD_SHORT_PLACES_OUT(output)
                output.fromLine = (half2)position.positionVS.xy;
                return output;
            }

            // The pattern: each pixel of a square of 8 x 8 has a height of its own between 0 and 1, neighbours far apart.
            half Bayer(float2 pixel)
            {
                pixel = floor(pixel);
                return (half)frac(pixel.x * 0.5 + pixel.y * pixel.y * 0.75);
            }

            half Pattern(float2 pixel)
            {
                pixel = fmod(pixel, 8.0);
                return Bayer(pixel) + half(0.25) * Bayer(pixel * 0.5) + half(0.0625) * Bayer(pixel * 0.25) + half(0.0078125);
            }

            // How many of a place's pixels are drawn, 0 to 1 (Thinning.Share, its twin).
            half Share(half metres, half2 fromLine)
            {
                half near = half(1.0) - saturate(metres * _ThinNear.x + _ThinNear.y);
                half on = saturate(_ThinLine.y - length(fromLine) * _ThinLine.z);
                half gone = half(1.0) - saturate(metres * _ThinNear.z + _ThinNear.w);
                return half(1.0) - max(near * half(0.65), on * _ThinLine.x) - gone * half(0.35);
            }

            half CharacterEdge(half3 normalWS, float3 positionWS)
            {
                half farther = saturate(WorldMetres * _EdgeShape.w - _EdgeShape.z * _EdgeShape.w);
                half e = half(1.0) - saturate(dot(normalWS, WorldToCamera) / WorldMetres);
                return e * lerp(e * e, half(0.62) + half(0.38) * e, farther) * lerp(_EdgeShape.x, _EdgeShape.y, farther)
                    * (half(0.7) + half(0.3) * normalWS.y);
            }

            half4 Frag(Varyings input, FRONT_FACE_TYPE frontFace : FRONT_FACE_SEMANTIC) : SV_Target
            {
                clip(Share(length(input.toCamera), input.fromLine) - Pattern(input.positionCS.xy));
                half4 albedo = CharacterAlbedoSrgb(input.uv);
#if defined(_ALPHATEST_ON)
                clip(albedo.a - _Cutoff);
#endif
                albedo.rgb = WorldSrgbToLinear(albedo.rgb);
                // no cloth is black (CharacterModel.Cloth, its twin; not Godot's): a phone's screen shows no fold in it
                albedo.rgb = max(albedo.rgb, albedo.rgb * half(0.5) + half3(0.018, 0.020, 0.022));
                half4 orm = SAMPLE_TEXTURE2D(_OrmMap, sampler_OrmMap, input.uv);
                half roughness = _Roughness * orm.g;
                half metallic = _Metallic * orm.b;
                half3 normalWS = normalize(input.normalWS);
                half3 smoothWS = IS_FRONT_VFACE(frontFace, normalWS, -normalWS);
                UNITY_BRANCH
                if (_BumpScale != 0.0h)
                {
                    half3 tangentNormal = UnpackNormal(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, input.uv));
                    normalWS = WorldShortRelief(normalWS, input.tangentWS, tangentNormal, _BumpScale);
                }
                normalWS = IS_FRONT_VFACE(frontFace, normalWS, -normalWS);

                WORLD_SHORT_PLACES_IN(input, 1.0, 1.0)
                half cover = 0.0;                  // (the edge light's, which the sun does not shine through)
                UNITY_BRANCH
                if (_Edge.a > 0.0)
                    cover = CharacterEdge(smoothWS, input.positionWS);
                WorldSunSeen *= half(1.0) - cover;
                half3 sunLight;
                half3 baseLight = WorldLit(albedo.rgb, 1.0h, metallic, _Specular, roughness, normalWS, input.positionWS,
                    1.0h, 1.0h, sunLight);
#if defined(_WORLD_HIGH)
                half away = max(half(1.0) - max(dot(normalWS, WorldToCamera) / WorldMetres, half(0.0001)), half(0.0001));
                half3 rim = lerp((half3)half(1.0), albedo.rgb, _RimTint) * albedo.rgb
                    * (pow(away, half(16.0) - half(16.0) * roughness) * (half(1.0) - metallic) * (_Rim * half(PI)));
                baseLight += rim * _WorldFillLight.rgb;
                sunLight += rim * (_MainLightColor.rgb * ((half(1.0) - cover) * (half(1.0) - WorldHaze)));      // (no shadow on it)
#endif
                UNITY_BRANCH
                if (_EmissionEnergy > 0.0h)        // (a lit outfit's alone, from MEDIUM up)
                {
                    half3 glow = WorldTexelSrgb(SAMPLE_TEXTURE2D(_EmissionMap, sampler_EmissionMap, input.uv).rgb) * _EmissionEnergy;
                    half climb = abs(half(frac(input.positionWS.y * _EmissionBand.x - _Time.y * _EmissionBand.y)) * half(2.0) - half(1.0));
                    glow *= _EmissionTint.rgb * lerp(half(1.0) - half(_EmissionBand.z), half(1.0), smoothstep(half(0.0), half(1.0), climb));
                    glow *= saturate((_EmissionWay.y - abs(half(input.positionWS.y) - _EmissionWay.x)) * _EmissionWay.z);
                    half metres = WorldMetres;
                    glow *= saturate(half(8.0) - metres * half(_EmissionBand.w));
                    baseLight += WorldSrgbToLinear(glow);
                }
                baseLight += _Emission.rgb;
                return half4(WorldShortOut(lerp(baseLight, _Edge.rgb, cover), sunLight, WorldHaze), 1.0h);
            }
            ENDHLSL
        }

        // the shadow of the whole man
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
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            Varyings ShadowVert(Attributes input)
            {
                Varyings output;
                output.positionCS = WorldShadowCasterPositionCS(CharacterGrow(input.positionOS.xyz, input.normalOS),
                    input.normalOS);
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                return output;
            }

            half4 ShadowFrag(Varyings input) : SV_Target
            {
#if defined(_ALPHATEST_ON)
                clip(CharacterAlbedoSrgb(input.uv).a - _Cutoff);
#endif
                return 0;
            }
            ENDHLSL
        }
    }
}
