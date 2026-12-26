// World lane (lanes/world.txt STEP 1e): map_kit.gd's container shader (_container_material: "paint", "paint_fine",
// "wood_open"), which draws the containers of the prop sets: "texture x tint x per-instance colour, same roughness /
// metallic / specular" as the StandardMaterial3D look it replaces, plus
//  - "rib shading: faces of the corrugation that slope away from the wall plane (or the roof plane) are up to `rib`
//    darker, so the ribs read under the soft indoor light even on the deep-blue paint (geometry normals in the prop's
//    own space, so it costs no texture)";
//  - "for the walk-through container (`open_inside`), a fake ambient occlusion on the inside faces: they only see the
//    sky through the open ends, so they darken with the distance from the nearest end and toward the ceiling (prop
//    space: 6.06 m along X, 2.44 m along Z)".
// Godot runs it in the Compatibility renderer, where a spatial shader's code works on sRGB values (OUTPUT_IS_SRGB: the
// source_color texture and tint as stored, COLOR not made linear) and the renderer makes ALBEDO linear after it; so
// here the texture (an sRGB asset, which the GPU reads linear) goes back to sRGB, the tint (_Tint) and the instance
// colour (the vertex colour) are the sRGB values, and the shaded colour is made linear for the light with Godot's
// srgb_to_linear (WorldLook.hlsl's WorldSrgbToLinear, the renderer's cubic), as Godot does.
// The prop's own space: MapKit merges every placement of a prop into one mesh in the map's space (Godot draws a
// MultiMesh), so the vertex's place and normal in the prop (Godot's VERTEX and NORMAL in vertex()) come in uv1 and uv2,
// in Godot's axes. Light and shadows: WorldLighting.hlsl and WorldShadowCaster.hlsl, then the fog and the tone:
// WorldLook.hlsl (as WorldMap).
// A file in a Resources folder, so it ships (MapMaterials loads it by name).
Shader "WolfArena/World Container"
{
    Properties
    {
        _BaseMap ("Paint texture (albedo_tex)", 2D) = "white" {}
        _Tint ("Tint (sRGB, as Godot's shader code sees it)", Vector) = (1, 1, 1, 1)
        _InstanceColors ("Instance colours (the vertex colour)", Float) = 1
        _Roughness ("Roughness", Range(0, 1)) = 0.6
        _Metallic ("Metallic", Range(0, 1)) = 0
        _Specular ("Specular", Range(0, 1)) = 0.45
        _Rib ("Rib shading", Range(0, 1)) = 0
        _OpenInside ("Darker inside (walk-through container)", Float) = 0
        _SunLit ("Lit by the sun and the fill light", Float) = 1
        _FillLit ("Lit by the fill light (WorldMap)", Float) = 1
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"

        // One layout for every pass: the SRP Batcher draws these materials without a per-material upload.
        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _Tint;
            half _InstanceColors;
            half _Roughness;
            half _Metallic;
            half _Specular;
            half _Rib;
            half _OpenInside;
            half _SunLit;
            half _FillLit;
        CBUFFER_END

        TEXTURE2D(_BaseMap);
        SAMPLER(sampler_BaseMap);
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Cull Back

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            // the graphics levels, as WorldMap
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            // whose light, as the map's (WorldMap.shader)
            #pragma multi_compile _ _WORLD_STAGE _WORLD_LOW _WORLD_MEDIUM _WORLD_HIGH
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Assets/WolfArena/Shaders/WorldLighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                float3 propPosition : TEXCOORD1;
                float3 propNormal : TEXCOORD2;
                half4 color : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                half3 normalWS : TEXCOORD2;
                float3 propPosition : TEXCOORD3;
                half3 propNormal : TEXCOORD4;
                half4 color : TEXCOORD5;
                WORLD_SHORT_PLACES(6, 7, 8, 9)
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                VertexPositionInputs position = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = position.positionCS;
                output.positionWS = position.positionWS;
                // Godot: UV = UV * uv_scale + uv_offset (MapMaterials puts both in _BaseMap_ST, V up)
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.propPosition = input.propPosition;
                output.propNormal = (half3)input.propNormal;
                output.color = _InstanceColors > 0.5h ? half4(_Tint.rgb * input.color.rgb, 1.0h) : half4(_Tint.rgb, 1.0h);
                WORLD_SHORT_PLACES_OUT(output)
                return output;
            }

            // _container_material's fragment(), in sRGB values: the paint (its tint and the container's own colour come from the vertex
            // program) and its shade
            half3 PaintSrgb(Varyings input)
            {
                half3 base = WorldTexelSrgb(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv).rgb) * input.color.rgb;
                half3 n = input.propNormal;
                half shade = 1.0;
                UNITY_BRANCH
                if (_Rib > 0.0)
                {
                    // Godot: n = normalize(n); h = normalize(n.xz); slope = abs(n.y) > 0.7 ? length(n.xz) * 1.6 : min(abs(h.x), abs(h.y)),
                    // and smoothstep(0.03, 0.3, slope) of the rib shade: here with one root, of the slope's square over / under
                    half all = dot(n, n), flat = dot(n.xz, n.xz), least = min(abs(n.x), abs(n.z));
                    bool top = n.y * n.y > half(0.49) * all;
                    half over = top ? half(2.56) * flat : least * least, under = top ? all : flat;
                    half slope = over * rsqrt(max(over * under, half(0.0001)));
                    half t = saturate(slope * half(3.7037) - half(0.111111));
                    shade = half(1.0) - _Rib * (t * t * (half(3.0) - half(2.0) * t));
                }
                UNITY_BRANCH
                if (_OpenInside > 0.5)
                {
                    // (in full numbers, as Godot's: Unity's shader compiler fails on step() of half ones)
                    float3 p = input.propPosition, side = normalize((float3)n);
                    float walls = step(0.4, -sign(p.z) * side.z) * step(abs(p.z), 1.2);
                    // (behind the wall's outer side alone, not as Godot's: its top rail's under-edge was black too, teeth along the roof)
                    float ceilIn = step(0.4, -side.y) * step(1.0, p.y) * step(p.y, 2.53) * step(abs(p.z), 1.167);
                    float floorIn = step(0.4, side.y) * step(p.y, 0.3) * step(abs(p.z), 1.2);
                    float deep = smoothstep(0.1, 1.9, 3.03 - abs(p.x));
                    float up = smoothstep(0.4, 2.45, p.y);
                    shade *= (half)(1.0 - max(walls, ceilIn) * (0.16 + 0.34 * deep) * (0.8 + 0.2 * up) - floorIn * 0.3 * deep);
                }
                return base * shade;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                // Godot's renderer makes ALBEDO linear after the shader code, with its srgb_to_linear (the cubic)
                half3 albedo = WorldSrgbToLinear(PaintSrgb(input));
                WORLD_SHORT_PLACES_IN(input, 1.0, 1.0)
#if defined(WORLD_SHORT)
                WorldFillLit = _FillLit;
#endif
                half3 sunLight;
                half3 color = WorldLit(albedo, 1.0h, _Metallic, _Specular, _Roughness, normalize(input.normalWS),
                    input.positionWS, 1.0h, _SunLit, sunLight);
#if defined(WORLD_SHORT)
                return half4(WorldShortOut(color, sunLight, WorldHaze), 1.0h);
#else
                return half4(WorldOutputLit(color, sunLight, input.positionWS), 1.0h);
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
            Cull Back

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex ShadowVert
            #pragma fragment ShadowFrag
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Assets/WolfArena/Shaders/WorldShadowCaster.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
            };

            Varyings ShadowVert(Attributes input)
            {
                Varyings output;
                output.positionCS = WorldShadowCasterPositionCS(input.positionOS.xyz, input.normalOS);
                return output;
            }

            half4 ShadowFrag(Varyings input) : SV_Target
            {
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
            Cull Back

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex DepthVert
            #pragma fragment DepthFrag

            struct Attributes
            {
                float4 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
            };

            Varyings DepthVert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                return output;
            }

            half DepthFrag(Varyings input) : SV_Target
            {
                return input.positionCS.z;
            }
            ENDHLSL
        }
    }
}
