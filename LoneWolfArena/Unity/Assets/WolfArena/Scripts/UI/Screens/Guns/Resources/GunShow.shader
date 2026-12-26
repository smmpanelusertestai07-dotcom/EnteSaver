// Guns lane: one gun alone on the page GUNS, up close (GunView.cs). It brings its own light: a low warm lamp from the upper left,
// a warm one behind it at the right that draws its upper edge, the cool sky from behind at the left and from below, and what a
// polished part mirrors of them. So no lamp of a scene is needed, and none reaches it. Its two pictures are baked by
// LoneWolfArena/tools/guns/paint_guns.py: the colour, and roughness, metal and height.
Shader "WolfArena/GunShow"
{
    Properties
    {
        [NoScaleOffset] _Base("Colour", 2D) = "grey" {}
        [NoScaleOffset] _Mask("Roughness, metal, height", 2D) = "grey" {}
        _Bump("Height (m)", Float) = 0.0011
        _Shown("How much light is on it", Range(0, 1)) = 1
        _Mirror("Its reflection in the plate", Range(0, 1)) = 0
        _Floor("The plate's height (m)", Float) = -1
        _Depth("How far down the plate shows it (m)", Float) = 0.1
        _Window("The window (GunStage.hlsl)", Vector) = (0, 0, 1, -0.35)
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Cull Back
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "GunStage.hlsl"

            TEXTURE2D(_Base); SAMPLER(sampler_Base);
            TEXTURE2D(_Mask); SAMPLER(sampler_Mask);
            CBUFFER_START(UnityPerMaterial)
                float4 _Window;
                float _Bump;
                float _Shown;
                float _Mirror;
                float _Floor;
                float _Depth;
            CBUFFER_END

            struct In { float4 at : POSITION; float3 normal : NORMAL; float2 uv : TEXCOORD0; };
            struct Out { float4 clip : SV_POSITION; float3 at : TEXCOORD0; float3 normal : TEXCOORD1; float2 uv : TEXCOORD2; float4 screen : TEXCOORD3; };

            Out Vert(In i)
            {
                Out o;
                o.at = TransformObjectToWorld(i.at.xyz);
                o.clip = TransformWorldToHClip(o.at);
                o.normal = TransformObjectToWorldNormal(i.normal);
                o.uv = i.uv;
                o.screen = float4(GunScreen(o.clip), _Floor - o.at.y);
                // the reflection is lit where the gun itself is: over the plate
                float3 over = float3(1.0, _Mirror > 0.5 ? -1.0 : 1.0, 1.0);
                o.at.y = _Mirror > 0.5 ? 2.0 * _Floor - o.at.y : o.at.y;
                o.normal *= over;
                return o;
            }

            // the lamps: toward them, and their light
            static const float3 KEY = float3(-0.50, 0.68, -0.54), KEY_LIGHT = float3(3.3, 2.75, 2.0);
            static const float3 RIM = float3(0.52, 0.50, 0.69), RIM_LIGHT = float3(4.76, 3.36, 1.89);
            static const float3 SKY = float3(-0.74, 0.18, 0.65), SKY_LIGHT = float3(1.5, 2.5, 2.6);
            static const float3 LOW = float3(0.42, -0.50, -0.76), LOW_LIGHT = float3(0.30, 0.52, 0.52);

            float3 Lamp(float3 l, float3 light, float3 n, float3 v, float3 paint, float3 shine, float a2, float k)
            {
                float nl = saturate(dot(n, l));
                float3 h = normalize(l + v);
                float nh = saturate(dot(n, h)), lh = saturate(dot(l, h));
                float d = nh * nh * (a2 - 1.0) + 1.0;
                float gloss = min(a2 / (d * d * max(0.12, lh * lh) * k), 24.0);
                return (paint + shine * gloss) * light * nl;
            }

            half4 Frag(Out i) : SV_Target
            {
                float3 colour = SAMPLE_TEXTURE2D(_Base, sampler_Base, i.uv).rgb;
                float3 mask = SAMPLE_TEXTURE2D(_Mask, sampler_Mask, i.uv).rgb;
                float3 eye = GetCameraPositionWS();
                eye.y = _Mirror > 0.5 ? 2.0 * _Floor - eye.y : eye.y;
                float3 v = normalize(eye - i.at);
                float3 n = normalize(i.normal);
                // the height bends the normal (from the picture's change across the screen: no tangents)
                float3 px = ddx(i.at), py = ddy(i.at);
                float3 r1 = cross(py, n), r2 = cross(n, px);
                float det = dot(px, r1);
                float3 slope = sign(det) * (ddx(mask.b) * r1 + ddy(mask.b) * r2);
                n = normalize(abs(det) * n - slope * _Bump * (1.0 - _Mirror));
                float rough = clamp(mask.r, 0.08, 1.0), metal = mask.g;
                float a = rough * rough, a2 = a * a, k = rough * 4.0 + 2.0;
                float3 shine = lerp(0.04, colour, metal), paint = colour * (1.0 - metal) * 0.62;
                float3 light = Lamp(KEY, KEY_LIGHT, n, v, paint, shine, a2, k)
                             + Lamp(RIM, RIM_LIGHT, n, v, paint, shine, a2, k)
                             + Lamp(SKY, SKY_LIGHT, n, v, paint, shine, a2, k)
                             + Lamp(LOW, LOW_LIGHT, n, v, paint, shine, a2, k);
                // what it mirrors: dark ground, a cool sky above, the lamp's wide warm window and a thin warm line at the horizon
                float3 r = reflect(-v, n);
                float3 round = lerp(float3(0.020, 0.032, 0.036), float3(0.255, 0.34, 0.355), smoothstep(-0.25, 0.9, r.y));
                round += float3(2.4, 1.92, 1.31) * pow(saturate(dot(r, normalize(float3(-0.42, 0.74, -0.52)))), lerp(42.0, 3.5, rough));
                round += float3(0.75, 0.52, 0.30) * exp(-abs(r.y - 0.10) * lerp(22.0, 5.0, rough)) * smoothstep(-0.2, 0.7, r.x);
                float rim = pow(1.0 - saturate(dot(n, v)), 4.0);
                float3 mirrored = shine * (1.0 - 0.45 * rough) + rim * (1.0 - rough) * 0.5;
                light += round * mirrored + paint * lerp(float3(0.10, 0.13, 0.14), float3(0.30, 0.33, 0.33), n.y * 0.5 + 0.5);
                light = GunFilm(light);
                if (_Mirror > 0.5)
                {
                    float deep = saturate(1.0 - i.screen.w / _Depth);
                    return half4(lerp(GunGround(GunWindowPlace(i.screen.xyz), _Window), light, 0.34 * deep * deep * _Shown), 1.0);
                }
                return half4(light * _Shown, 1.0);
            }
            ENDHLSL
        }
    }
}
