// The shield wall's sand bags (shield_wall.gd's wall in the game's own style; Unity only: Tools/ported_from/own_look.txt):
// filled jute bags in running bond (Resources/Art/Textures/sandbags.png, made by Tools/art/make_pictures.py), solid, so
// nobody is seen through the wall. The wall's three numbers are shield_wall.gd's (ShieldWall sets them), and show so:
//   _Flash   dust on the bags: 1 as the wall comes up, 0.55 at a hit, gone in a moment
//   _Damage  0 whole .. 1 gone: from half on sand runs out of the bags in thin streams, more and more of them, and lies at
//            the wall's foot
//   _Fade    1 .. 0 over the wall's last 1.5 s: it sinks into itself, most of the way at the very end (it stops bullets and
//            bodies until then)
// The light is the map's surfaces' own (WorldLighting.hlsl WorldLit: the sky's ambient, the sun with the graphics level's
// shadows, the fill and a shot's flash) and so is the picture (WorldLook.hlsl WorldOutputLit: the fog and the tone map).
// Without a map's look (the greybox) its two ambient colours light it (_AmbientSky, _AmbientGround: Greybox). One texture
// read, no noise: cheaper than the ice it was, and drawn with the solid things, so nothing behind it is drawn for nothing. A
// file in a Resources folder, so it ships (ShieldWall loads it by name).
Shader "WolfArena/Sand Bags"
{
    Properties
    {
        [NoScaleOffset] _BaseMap ("The bags", 2D) = "gray" {}
        _Paint ("The bags' colour (sRGB) x this", Vector) = (1, 1, 1, 0)
        _Sand ("The sand that runs out, and the dust (sRGB)", Vector) = (0.80, 0.73, 0.60, 0)
        _Flash ("Dust", Float) = 0
        _Fade ("Fade", Float) = 1
        _Damage ("Damage", Float) = 0
        _AmbientSky ("Ambient from above without a map's look (linear)", Vector) = (0.34, 0.34, 0.34, 0)
        _AmbientGround ("Ambient from below without a map's look (linear)", Vector) = (0.14, 0.14, 0.14, 0)
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            half4 _Paint;
            half4 _Sand;
            float4 _AmbientSky;
            float4 _AmbientGround;
            half _Flash;
            float _Fade;
            float _Damage;
        CBUFFER_END

        // The wall's height left in its last moments: whole at _Fade 1, still nine tenths at half of it, a third at 0.1, flat
        // at 0.
        float Standing()
        {
            float gone = 1.0 - saturate(_Fade);
            return 1.0 - gone * gone * gone * gone;
        }

        // How much sand has run out: 0 until half of the wall's strength is gone.
        float Running()
        {
            return smoothstep(0.5, 1.0, _Damage);
        }

        // The slab's point (its base on y = 0): the foot's sand pushed out, then the whole wall sunk and spread.
        float3 Shape(float3 p, float3 normalOS)
        {
            float2 away = normalOS.xz / max(length(normalOS.xz), 1e-3);
            float foot = saturate(1.0 - p.y * 5.0);
            float standing = Standing();
            p.xz += away * (0.16 * foot * Running() + 0.10 * (1.0 - standing));
            p.y *= max(standing, 0.03);
            return p;
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            // The graphics levels' sun shadows (off on LOW, from MEDIUM up two cascades with soft edges) and the map's
            // fill light, as the map's own shaders (WorldMap.shader) take them.
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            // a graphics level's short program, as the map's (WorldMap.shader)
            #pragma multi_compile _ _WORLD_LOW _WORLD_MEDIUM _WORLD_HIGH
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Assets/WolfArena/Shaders/WorldLighting.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                float4 uv : TEXCOORD2;          // the picture's, then metres along the wall and up it
                WORLD_SHORT_PLACES(3, 4, 5, 6)
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                float3 normalOS = input.normalOS;
                normalOS.y += 0.9 * saturate(1.0 - input.positionOS.y * 5.0) * Running();      // the foot's sand lies flatter
                VertexPositionInputs position = GetVertexPositionInputs(Shape(input.positionOS.xyz, input.normalOS));
                output.positionCS = position.positionCS;
                output.positionWS = position.positionWS;
                output.normalWS = TransformObjectToWorldNormal(normalOS);
                output.uv = float4(input.uv, input.uv.x * 1.24, input.positionOS.y);
                WORLD_SHORT_PLACES_OUT(output)
                return output;
            }

            // The sand's streams at `at` (metres along the wall and up it), 0 .. 1: each from a hole of its own, the first at
            // half of the wall's strength, about one every 0.22 m at its end; they flicker as they run.
            half Streams(float2 at, float running)
            {
                float x = at.x * 4.5;
                float n = floor(x);
                float a = frac(sin(n * 12.9898) * 43758.5453);
                float b = frac(a * 91.7 + 0.37);
                float open = saturate((running - a * 0.75) * 5.0);
                float middle = 0.32 + 0.36 * b + 0.05 * sin(at.y * 9.0 + n);
                float off = abs(x - n - middle);
                float top = 0.45 + 1.15 * b;
                float below = saturate((top - at.y) * 9.0);
                float wide = 0.05 + 0.07 * (top - at.y);
                float flow = 0.78 + 0.22 * sin(at.y * 38.0 + _Time.y * 21.0 + a * 6.28);
                return (half)(open * below * smoothstep(wide, wide * 0.35, off) * flow);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half3 colour = WorldTexelSrgb(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv.xy).rgb) * _Paint.rgb;
                half up = (half)input.uv.w;
                // the lowest bags lie in the shade of those above them (the wall throws no shadow on the floor: without this it
                // seems to float over it)
                colour *= lerp(half(0.5), half(1.0), smoothstep(half(0.0), half(0.2), up));
                // the sand at the foot and the streams, on a wall that has less than half of its strength left; the dust of a hit
                float running = Running();
                UNITY_BRANCH
                if (running > 0.0)
                {
                    half sand = max(saturate(half(1.4) - up * half(9.0)) * (half)running, half(0.85) * Streams(input.uv.zw, running));
                    colour = lerp(colour, _Sand.rgb * half(0.88), sand);
                }
                colour = lerp(colour, _Sand.rgb, half(0.45) * _Flash);

                half3 albedo = (half3)WorldSrgbToLinear(colour);
                half3 normalWS = normalize(input.normalWS);
                WORLD_SHORT_PLACES_IN(input, 1.0, 1.0)
                half3 sunLight;
                half3 light = WorldLit(albedo, 1.0h, 0.0h, 0.25h, 0.95h, normalWS, input.positionWS, 1.0h, 1.0h, sunLight);
#if defined(WORLD_SHORT)
                return half4(WorldShortOut(light, sunLight, WorldHaze), 1.0h);
#else
                if (_WorldLookOn < 0.5)            // (a short program draws a map's look alone)
                    light += (half3)lerp(_AmbientGround.rgb, _AmbientSky.rgb, normalWS.y * 0.5 + 0.5) * albedo;
                return half4(WorldOutputLit(light, sunLight, input.positionWS), 1.0h);
#endif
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
                float3 normalOS : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
            };

            Varyings DepthVert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(Shape(input.positionOS.xyz, input.normalOS));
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
