// The flood (Tools/ported_from/flood_ring.txt: new in Unity, no Godot source): muddy water over the floor of a hall, all of it
// outside the dry circle, one flat solid surface. WaterSurface.cs makes its mesh, sets it and says what each value is. It is
// drawn before the ground it hides, so what is under it costs a phone nothing, and no pixel of it is cut out: its torn edge is
// foam that WaterFoam.shader lays over the line. No depth picture, no copy of the screen, nothing seen through it.
// Colours come ready for the frame: WaterSurface has put the hall's light on them, then the map's fog and tone (MapLook)
// once for each, both for a target that is the picture (rgb as linear) and for the 3D buffer the glow needs (the ...Glow
// ones: WorldLook.hlsl, _WorldGlow). So a pixel mixes ready colours and pays for no tone of its own.
// _Ripple is WaterRipple.png (tools/media/make_water.py says what its channels hold), _Ground is WaterGround.Picture.
// _WORLD_LOW is LOW's light half (WorldShort.cs): the same mud, foam and mirror, without the ripples and their glints.
// Both files are in a Resources folder, so they ship (WaterSurface loads them by name).
Shader "WolfArena/Water"
{
    Properties
    {
        [NoScaleOffset] _Ripple ("Ripples, foam, silt (linear)", 2D) = "gray" {}
        [NoScaleOffset] _Ground ("What comes out of it (linear)", 2D) = "black" {}
        [HideInInspector] _Place ("The dry circle", Vector) = (0, 0, 1, 0)
        [HideInInspector] _GroundArea ("Where the picture lies", Vector) = (0, 0, 1, 1)
        [HideInInspector] _Mud ("The mud", Vector) = (0, 0, 0, 1)
        [HideInInspector] _MudGlow ("The mud, for the glow", Vector) = (0, 0, 0, 1)
        [HideInInspector] _Walls ("The walls it mirrors", Vector) = (0, 0, 0, 1)
        [HideInInspector] _WallsGlow ("The walls it mirrors, for the glow", Vector) = (0, 0, 0, 1)
        [HideInInspector] _Roof ("The roof it mirrors", Vector) = (0, 0, 0, 1)
        [HideInInspector] _RoofGlow ("The roof it mirrors, for the glow", Vector) = (0, 0, 0, 1)
        [HideInInspector] _Glint ("The glints", Vector) = (0, 0, 0, 1)
        [HideInInspector] _GlintGlow ("The glints, for the glow", Vector) = (0, 0, 0, 1)
        [HideInInspector] _Foam ("The foam", Vector) = (0, 0, 0, 1)
        [HideInInspector] _FoamGlow ("The foam, for the glow", Vector) = (0, 0, 0, 1)
        [HideInInspector] _Far ("The haze", Vector) = (0, 0, 0, 1)
        [HideInInspector] _FarGlow ("The haze, for the glow", Vector) = (0, 0, 0, 1)
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry-50" }

        Pass
        {
            Name "Water"
            Tags { "LightMode" = "UniversalForward" }
            ZWrite On
            Cull Off

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fragment _ _WORLD_LOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Assets/WolfArena/Shaders/WorldLook.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Place;        // the dry circle: xy its middle (x, z), z its radius, w the floor's height
                float4 _GroundArea;   // xy: the picture's corner (x, z), zw: 1 / its size
                half4 _Mud, _Walls, _Roof, _Glint, _Foam, _Far;
                half4 _MudGlow, _WallsGlow, _RoofGlow, _GlintGlow, _FoamGlow, _FarGlow;
            CBUFFER_END

            TEXTURE2D(_Ripple);
            SAMPLER(sampler_Ripple);
            TEXTURE2D(_Ground);
            SAMPLER(sampler_Ground);

            struct Attributes
            {
                float4 positionOS : POSITION;   // x, z: the way out from the circle's middle; y: m over the floor
                float2 uv : TEXCOORD0;          // x: m outside the circle
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float4 ripples : TEXCOORD1;
                float2 ground : TEXCOORD2;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                float3 p;
                p.xz = _Place.xy + input.positionOS.xz * (_Place.z + input.uv.x);
                p.y = _Place.w + input.positionOS.y;
                output.positionWS = p;
                output.positionCS = TransformWorldToHClip(p);
                // two layers of ripples, a small one and one three times as large, each on a way of its own
                output.ripples.xy = p.xz / 3.3 + frac(_Time.y * float2(-0.048, 0.015));
                output.ripples.zw = float2(dot(p.xz, float2(0.6, 0.8)), dot(p.xz, float2(0.8, -0.6))) / 9.1 + frac(_Time.y * float2(0.012, -0.008));
                output.ground = (p.xz - _GroundArea.xy) * _GroundArea.zw;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
            #if defined(_WORLD_LOW)
                half glow = half(0.0);
            #else
                half glow = (half)_WorldGlow;
            #endif
                float3 to = _WorldSpaceCameraPos - input.positionWS;
                float square = dot(to, to), inv = rsqrt(square);
                half3 view = (half3)(to * inv);
                half4 b = SAMPLE_TEXTURE2D(_Ripple, sampler_Ripple, input.ripples.zw);

                // the mud, in streaks of silt; at a flat angle it mirrors the hall, walls low, roof high
                half3 color = lerp(_Mud, _MudGlow, glow).rgb * (half(0.72) + half(0.56) * b.a);
            #if defined(_WORLD_LOW)
                half torn = b.b, facing = view.y;
            #else
                half4 a = SAMPLE_TEXTURE2D(_Ripple, sampler_Ripple, input.ripples.xy);
                half torn = (a.b + b.b) * half(0.5);
                half2 slope = (a.rg - half(0.5)) * half(1.1) + (b.gr - half(0.5));
                half facing = view.y - dot(slope, view.xz) * half(0.42);
            #endif
                half slant = saturate(half(1.0) - facing);
                half high = saturate((half(2.0) * facing - view.y - half(0.12)) * half(1.6));
                color = lerp(color, lerp(lerp(_Walls, _WallsGlow, glow).rgb, lerp(_Roof, _RoofGlow, glow).rgb, high), slant * slant * slant * half(0.6));
            #if !defined(_WORLD_LOW)
                half glint = saturate(-dot(slope, half2(1.76, 1.32)) - half(0.55));
                color += glint * glint * lerp(_Glint, _GlintGlow, glow).rgb;
            #endif

                // the foam where something comes out of the water: torn, thick at the thing itself, and a few flecks everywhere
                half shore = saturate((SAMPLE_TEXTURE2D(_Ground, sampler_Ground, input.ground).r - half(0.33)) * half(2.4));
                half foam = max(shore > half(0.0) ? saturate((torn + shore * half(1.05) - half(1.0)) * half(5.0)) : half(0.0),
                    saturate((torn - half(0.86)) * half(7.0)) * half(0.45));
                color = lerp(color, lerp(_Foam, _FoamGlow, glow).rgb, foam);

                half mist = (half)saturate((square * inv - _WorldFogParams.x) * _WorldFogParams.y);
                mist *= mist * (half(3.0) - half(2.0) * mist) * (half)_WorldFogParams.w;
                return half4(lerp(color, lerp(_Far, _FarGlow, glow).rgb, mist), 1.0);
            }
            ENDHLSL
        }
    }
}
