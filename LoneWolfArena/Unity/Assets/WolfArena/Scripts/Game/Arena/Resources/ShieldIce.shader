// shield_wall.gd ice_material() (unity/arena STEP 2a): the frozen-foam wall's pale ice, blue where it is seen face on,
// frosty white toward the edges and in the foam's folds, a faint cold glow; _Flash whitens it (forming, hits), _Fade
// lets it melt away, _Damage greys it. Godot's render mode (blend_mix, depth_draw_always, cull_back, diffuse_burley,
// specular_schlick_ggx) and its fragment code: the value noise over the model's own points (Godot's, z the other way),
// the frost's bumps from the screen-space derivatives (no texture), the fresnel bloom, the albedo, roughness 0.18..0.55,
// specular 0.65, the emission and the alpha. As on Godot's Compatibility renderer (the game's): the colours (_Ice,
// _Frost) go in as written, the ALBEDO and EMISSION are sRGB and are made linear with Godot's srgb_to_linear, and each
// light lights them through Godot's light_compute (Burley's diffuse, Schlick-GGX's specular at the light's
// light_specular, its energy x PI against the BRDF's 1 / PI). On a map (its look on: _WorldLookOn) the ice takes the
// light and the look of the map's lit surfaces (Assets/WolfArena/Shaders/WorldLighting.hlsl and WorldLook.hlsl): the
// environment's ambient (WorldAmbient), the sun (light_specular 0.5, Light3D's default) with the graphics level's
// shadows, map_builder.gd's fill as URP's additional light (its cull mask leaves out only LAYER_WALLS, so it reaches the
// wall; light_specular _WorldFillSpecular), and WorldOutputLit's fog and tone map with the sun's light apart (Godot
// draws a sun that casts shadows in a pass of its own); toned per fragment, as every blended world surface is
// (WorldLook.hlsl: blends). Without a map's look (the greybox): the greybox's ambient (two hemisphere colours, linear:
// _AmbientSky, _AmbientGround, set from Greybox) and the colour as it is. No reflections (the map's environment has its
// reflected light off). Ported from the Godot Engine 4.7.2 (drivers/gles3/shaders/scene.glsl: light_compute, F0, D_GGX,
// V_GGX, SchlickFresnel), MIT: Copyright (c) 2014-present Godot Engine contributors; Copyright (c) 2007-2014 Juan
// Linietsky, Ariel Manzur (Licences.txt, "Godot Engine"). A file in a Resources folder, so it ships (ShieldWall loads it
// by name).
Shader "WolfArena/Shield Ice"
{
    Properties
    {
        _Ice ("Ice (as Godot's shader writes it)", Vector) = (0.56, 0.80, 0.98, 0)
        _Frost ("Frost (as Godot's shader writes it)", Vector) = (0.93, 0.97, 1.0, 0)
        _Flash ("Flash", Float) = 0
        _Fade ("Fade", Float) = 1
        _Damage ("Damage", Float) = 0
        _AmbientSky ("Ambient from above without a map's look (linear)", Vector) = (0.34, 0.34, 0.34, 0)
        _AmbientGround ("Ambient from below without a map's look (linear)", Vector) = (0.14, 0.14, 0.14, 0)
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            // The graphics levels' sun shadows (off on LOW, one cascade on MEDIUM and HIGH, two on EXTREME; soft from
            // HIGH up) and the map's fill light, as the map's own shaders (WorldMap.shader) take them.
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Assets/WolfArena/Shaders/WorldLighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Ice;
                float4 _Frost;
                float4 _AmbientSky;
                float4 _AmbientGround;
                float _Flash;
                float _Fade;
                float _Damage;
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
                float3 lp : TEXCOORD2;
            };

            // vertex(): lp = VERTEX, the point in the model's own space, as Godot has it (its z the other way round)
            Varyings Vert(Attributes input)
            {
                Varyings output;
                VertexPositionInputs position = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = position.positionCS;
                output.positionWS = position.positionWS;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.lp = float3(input.positionOS.x, input.positionOS.y, -input.positionOS.z);
                return output;
            }

            float H(float3 p)
            {
                return frac(sin(dot(p, float3(127.1, 311.7, 74.7))) * 43758.5453);
            }

            float VNoise(float3 p)
            {
                float3 i = floor(p);
                float3 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(lerp(H(i), H(i + float3(1, 0, 0)), f.x), lerp(H(i + float3(0, 1, 0)), H(i + float3(1, 1, 0)), f.x), f.y),
                    lerp(lerp(H(i + float3(0, 0, 1)), H(i + float3(1, 0, 1)), f.x), lerp(H(i + float3(0, 1, 1)), H(i + float3(1, 1, 1)), f.x), f.y), f.z);
            }

            float SchlickFresnel(float u)
            {
                float m = 1.0 - u;
                float m2 = m * m;
                return m2 * m2 * m;
            }

            // D_GGX without its 1 / PI: the sun's energy here is Godot's without its x PI
            float DGgx(float cosThetaM, float alpha)
            {
                float a = cosThetaM * alpha;
                float k = alpha / (1.0 - cosThetaM * cosThetaM + a * a);
                return k * k;
            }

            float VGgx(float nDotL, float nDotV, float alpha)
            {
                return 0.5 / lerp(2.0 * nDotL * nDotV, nDotL + nDotV, alpha);
            }

            // light_compute for one light: diffuse_burley (before the albedo) and specular_schlick_ggx at the light's
            // light_specular, added to diffuseLight and specularLight. A Unity light's colour is Godot's colour x
            // energy: Godot's x PI cancels the BRDFs' 1 / PI.
            void LightCompute(Light light, float3 normal, float3 view, float roughness, float3 f0, float lightSpecular,
                inout float3 diffuseLight, inout float3 specularLight)
            {
                float3 L = light.direction;
                float attenuation = light.distanceAttenuation * light.shadowAttenuation;
                float nDotL = min(dot(normal, L), 1.0);
                float cNdotL = max(nDotL, 0.0);
                float cNdotV = max(dot(normal, view), 1e-4);
                float3 h = normalize(view + L);
                float cNdotH = saturate(dot(normal, h));
                float cLdotH = saturate(dot(L, h));
                // diffuse_burley
                float fd90Minus1 = 2.0 * cLdotH * cLdotH * roughness - 0.5;
                float fdV = 1.0 + fd90Minus1 * SchlickFresnel(cNdotV);
                float fdL = 1.0 + fd90Minus1 * SchlickFresnel(cNdotL);
                diffuseLight += light.color * (fdV * fdL * cNdotL) * attenuation;
                // specular_schlick_ggx
                float alphaGgx = roughness * roughness;
                float d = DGgx(cNdotH, alphaGgx);
                float g = VGgx(cNdotL, cNdotV, alphaGgx);
                float f90 = saturate(50.0 * f0.g);
                float3 f = f0 + (f90 - f0) * SchlickFresnel(cLdotH);
                specularLight += cNdotL * d * f * g * light.color * attenuation * lightSpecular;
            }

            float4 Frag(Varyings input) : SV_Target
            {
                float n = VNoise(input.lp * 3.1) * 0.65 + VNoise(input.lp * 9.0) * 0.35;
                // frost crystals: the noise bumps the surface (screen-space derivatives, no texture); the same in any
                // space with right angles, the world's here as the view's in Godot
                float3 normal = normalize(input.normalWS);
                float3 dpx = ddx(input.positionWS);
                float3 dpy = ddy(input.positionWS);
                float3 r1 = cross(dpy, normal);
                float3 r2 = cross(normal, dpx);
                float det = dot(dpx, r1);
                float3 grad = sign(det) * (ddx(n) * r1 + ddy(n) * r2);
                normal = normalize(abs(det) * normal - 0.06 * grad);
                float3 view = GetWorldSpaceNormalizeViewDir(input.positionWS);
                float fres = pow(1.0 - saturate(dot(normal, view)), 2.2);
                float white = saturate(smoothstep(0.45, 0.85, n) * 0.7 + fres * 0.8 + _Flash);
                float3 col = lerp(_Ice.rgb, _Frost.rgb, white);
                col = lerp(col, float3(0.62, 0.70, 0.78), _Damage * 0.35 * smoothstep(0.3, 0.7, n));
                float roughness = lerp(0.18, 0.55, n);
                const float specular = 0.65;
                float3 emission = col * (0.16 + 0.9 * _Flash) + float3(0.25, 0.55, 0.95) * fres * 0.3;
                float alpha = saturate(0.86 + 0.14 * max(fres, white)) * _Fade;

                // the renderer's part: sRGB to linear (Godot's srgb_to_linear), the lights (light_compute) and the
                // environment's ambient, then the map's look
                float3 albedo = WorldSrgbToLinear(col);
                emission = WorldSrgbToLinear(emission);
                float3 f0 = 0.16 * specular * specular;                      // F0: metallic 0
                // the sun: its light_specular is Light3D's default (map_builder.gd sets none)
                Light sun = GetMainLight(TransformWorldToShadowCoord(input.positionWS), input.positionWS, half4(1, 1, 1, 1));
                float3 sunDiffuse = 0.0, sunSpecular = 0.0;
                LightCompute(sun, normal, view, roughness, f0, 0.5, sunDiffuse, sunSpecular);
                // the map's fill (its only additional light), at map_builder.gd's light_specular
                float3 fillDiffuse = 0.0, fillSpecular = 0.0;
            #if defined(_ADDITIONAL_LIGHTS)
                float lightSpecular = _WorldLookOn > 0.5 ? _WorldFillSpecular : 0.5;
                uint count = GetAdditionalLightsCount();
                for (uint i = 0u; i < count; ++i)
                {
                    Light light = GetAdditionalLight(i, input.positionWS, half4(1, 1, 1, 1));
                    LightCompute(light, normal, view, roughness, f0, lightSpecular, fillDiffuse, fillSpecular);
                }
            #endif
                float3 ambientLight = _WorldLookOn > 0.5 ? (float3)WorldAmbient((half3)normal)
                    : lerp(_AmbientGround.rgb, _AmbientSky.rgb, normal.y * 0.5 + 0.5);
                // Godot's base pass (the ambient, the fill, the emission) and the sun's light: WorldOutputLit fogs and
                // tones them as the map's surfaces are (as they are without a map's look)
                float3 baseLight = (ambientLight + fillDiffuse) * albedo + fillSpecular + emission;
                float3 sunLight = sunDiffuse * albedo + sunSpecular;
                return float4(WorldOutputLit(baseLight, sunLight, input.positionWS), alpha);
            }
            ENDHLSL
        }
    }
}
