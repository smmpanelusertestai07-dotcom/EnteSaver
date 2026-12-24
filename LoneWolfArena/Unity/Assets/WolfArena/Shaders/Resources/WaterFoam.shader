// The flood (Tools/ported_from/flood_ring.txt: new in Unity, no Godot source): all of it that is not the water itself, in
// one draw: the torn line of foam at the water's edge, the curtain of rain that falls in that line and shows it over boxes
// and from far away, the ring round everybody who stands in the water, the splashes at his feet. WaterSurface.cs makes the
// one mesh for all of them, which never changes, and says where they are. Every piece reads WaterRipple.png once and mixes ready
// colours (Water.shader says how they are made), so the curtain, which can fill the screen, costs less than the wall of light
// that stood here before (Tests/Game/World/PictureBudgetTests.cs holds it to that).
Shader "WolfArena/Water Foam"
{
    Properties
    {
        [NoScaleOffset] _Ripple ("Ripples, foam, silt (linear)", 2D) = "gray" {}
        [HideInInspector] _Place ("The dry circle", Vector) = (0, 0, 1, 0)
        [HideInInspector] _Foam ("The foam", Vector) = (1, 1, 1, 1)
        [HideInInspector] _FoamGlow ("The foam, for the glow", Vector) = (1, 1, 1, 1)
        [HideInInspector] _Rain ("The rain", Vector) = (1, 1, 1, 1)
        [HideInInspector] _RainGlow ("The rain, for the glow", Vector) = (1, 1, 1, 1)
        [HideInInspector] _Drop ("A drop of it", Vector) = (1, 1, 1, 1)
        [HideInInspector] _DropGlow ("A drop of it, for the glow", Vector) = (1, 1, 1, 1)
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent-10" }

        Pass
        {
            Name "Foam"
            Tags { "LightMode" = "UniversalForward" }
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

            #define SPOTS 24                    // WaterSurface.PEOPLE + SPLASHES
            #define TILE_M 3.5                  // m: the rain's tile of _Ripple on the floor plan
            #define FALL_M 1.6                  // m from one drop's head to the next in the same place
            #define FALL_MPS 9.0

            CBUFFER_START(UnityPerMaterial)
                float4 _Place;                  // the dry circle: xy its middle (x, z), z its radius, w the floor's height
                half4 _Foam, _FoamGlow, _Rain, _RainGlow, _Drop, _DropGlow;
            CBUFFER_END

            float4 _WaterSpots[SPOTS];          // the rings and the splashes: xyz the place, w half its width (0: there is none)
            float4 _WaterSpotsHow[SPOTS];       // x: how strong, y: its age, 0 .. 1, z: its own piece of _Ripple, w: a splash's height

            TEXTURE2D(_Ripple);
            SAMPLER(sampler_Ripple);

            struct Attributes
            {
                float4 positionOS : POSITION;   // round the circle: x, z the way out from its middle, y m over the floor; a spot: its corner
                float4 uv : TEXCOORD0;          // x: m outside the circle, or the spot's number; y: how thick; z: 0 the edge, 1 the rain, 2 a ring, 3 a splash
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 tile : TEXCOORD0;
                float3 away : TEXCOORD1;        // from the eye
                half4 how : TEXCOORD2;          // x: how strong, y: the edge's thickness, the ring's age, where a drop is, z: the kind
                half2 at : TEXCOORD3;           // a spot's corner
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                float3 p;
                float kind = input.uv.z;
                output.at = 0.0;
                output.how = half4(1.0, input.uv.y, kind, 0.0);
                if (kind < 1.5)
                {
                    p.xz = _Place.xy + input.positionOS.xz * (_Place.z + input.uv.x);
                    p.y = _Place.w + input.positionOS.y;
                    if (kind < 0.5)
                        output.tile = p.xz / 2.4 + frac(_Time.y * float2(0.031, -0.023));
                    else
                    {
                        output.tile = p.xz / TILE_M;
                        output.how.x = (half)input.uv.y;
                        output.how.y = (half)(input.positionOS.y / FALL_M + frac(_Time.y * (FALL_MPS / FALL_M)));
                    }
                }
                else
                {
                    int i = (int)(input.uv.x + 0.5);
                    float4 spot = _WaterSpots[i], how = _WaterSpotsHow[i];
                    float2 corner = input.positionOS.xy;
                    // a ring lies on the water, a splash stands in it and looks at the eye
                    p = spot.xyz + (kind < 2.5 ? float3(corner.x, 0.0, corner.y) * spot.w
                        : float3(UNITY_MATRIX_V[0].x, 0.0, UNITY_MATRIX_V[0].z) * (corner.x * spot.w) + float3(0.0, corner.y * how.w, 0.0));
                    output.tile = how.z + corner * (spot.w * 0.3);
                    output.how.xy = (half2)how.xy;
                    output.at = (half2)corner;
                }
                output.away = p - _WorldSpaceCameraPos;
                output.positionCS = TransformWorldToHClip(p);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
            #if defined(_WORLD_LOW)
                half glow = half(0.0);
            #else
                half glow = (half)_WorldGlow;
            #endif
                half4 tile = SAMPLE_TEXTURE2D(_Ripple, sampler_Ripple, input.tile);
                half4 shown;
                UNITY_BRANCH
                if (abs(input.how.z - half(1.0)) < half(0.5))
                {
                    // the rain: every place of the floor plan has drops of its own, so they stay where they fall while the line moves;
                    // bright at a drop's head, gone at its tail, and nothing of it right before the eye
                    half tail = frac(input.how.y + tile.r * half(3.0) + tile.g * half(2.0));
                    half drop = saturate(tile.b * half(3.0) - half(1.6)) * (half(1.0) - tail) * (half(1.0) - tail);
                    half near = (half)saturate(dot(input.away, input.away) * 0.6 - 0.35);
                    shown.rgb = lerp(lerp(_Rain, _RainGlow, glow).rgb, lerp(_Drop, _DropGlow, glow).rgb, drop);
                    shown.a = input.how.x * (half(0.65) + half(0.4) * tile.b + half(1.6) * drop) * near;
                }
                else
                {
                    half shape = input.how.y;
                    half2 at = input.at;
                    if (input.how.z > half(2.5))
                    {
                        // a splash: thick low down, thrown higher at both sides than in the middle, its foot torn like its top
                        half side = at.x * at.x;
                        shape = saturate(half(1.15) - at.y * (half(1.5) - half(0.75) * side))
                            * saturate(min((half(1.0) - side) * half(3.0), at.y * half(6.0) + half(0.3) - side * half(0.3)));
                    }
                    else if (input.how.z > half(1.5))
                    {
                        // a ring: a collar of foam round the legs, and one wave that runs out from it
                        half r = length(at), age = input.how.y;
                        half collar = saturate(half(1.0) - abs(r - half(0.34)) * half(4.2));
                        half wave = saturate(half(1.0) - abs(r - (half(0.4) + half(0.55) * age)) * half(9.0)) * (half(1.0) - age) * half(0.8);
                        shape = max(collar, wave) * step(r, half(1.0));
                    }
                    shown.rgb = lerp(_Foam, _FoamGlow, glow).rgb;
                    shown.a = saturate((tile.b + shape * half(1.1) - half(1.0)) * half(4.0)) * input.how.x;
                }
                return shown;
            }
            ENDHLSL
        }
    }
}
