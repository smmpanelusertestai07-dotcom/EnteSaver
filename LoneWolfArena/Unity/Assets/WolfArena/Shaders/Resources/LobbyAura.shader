// Wardrobe lane (STEP 2): lobby_aura.gd's SHADER on main (63d87e2), the two quads of NIGHT ALPHA's aura in the lobby
// (Scripts/Game/World/LobbyAura.cs): Godot's render mode (unshaded, blend_premul_alpha, depth_draw_never,
// cull_disabled, fog_disabled, shadows_disabled, skip_vertex_transform) and its vertex and fragment code.
// The vertex code places the quad itself (Godot's skip_vertex_transform): its centre from the node's origin along the
// camera's right and the world's up, in the camera's frame at the hero's distance, sized in his metres, narrower as he
// turns side-on (_Squash), the outline layer gone once he is turned more than about 30 degrees (_Layered), the wolf on
// his left shoulder's side as he turns (_Turn), then pushed back along the line of sight (_Push: the same size on the
// screen, behind him for the depth test). In Unity's space (Godot's Z mirrored): the model faces its +Z (Godot's -Z),
// his left shoulder is still his -X, and Godot's turn test against (to_cam.y, -to_cam.x) is the test against
// (-to_cam.y, to_cam.x) here (the mirror keeps dot products and turns the perpendicular round); the camera's right,
// UNITY_MATRIX_I_V's first column, is Godot's INV_VIEW_MATRIX[0] mirrored; view space is Godot's (x right, y up, the
// camera looking down -z). Godot's UV (V = 0 at the quad's top, LobbyAura's mesh holds it as it is) is read from the
// textures at (u, 1 - v) (Unity's V goes up the image).
// The fragment: a scrolling noise read by the time makes the masks rise and flicker (_Flow 0: still), the masks give the
// fire's brightness (the flames' red, the outline's green; the wolf's grey), coloured deep blue, neon blue, white-hot.
// The colours as Godot's Compatibility renderer computes them: the source_color uniforms as stored (sRGB), ALBEDO made
// linear with srgb_to_linear (WorldLook.hlsl WorldSrgbToLinear, as every Godot shader's); the masks have no
// source_color hint, so their bytes are read as they are (Scripts/Editor/Import/AuraImport.cs imports them linear).
// The blend is Godot's premultiplied one (src one, dst one minus src alpha: ALBEDO adds the blue, ALPHA dims what is
// behind first); where the blend happens is URP's, not Godot's (WorldLook.hlsl says how much that shows). No fog
// (fog_disabled), the stage's tone and adjustment while its look is on ([sp-lineup] LobbyLook), no shadows, no depth
// write. One material per quad, never batched
// (the vertex code reads the model's own matrix).
// Ported from the Godot game's own shader (scripts/lobby_aura.gd).
// A file in a Resources folder, so it ships (LobbyAura loads it by name).
Shader "WolfArena/Lobby Aura"
{
    Properties
    {
        [NoScaleOffset] _Art ("Mask (the flames' red and outline's green, or the wolf's grey)", 2D) = "black" {}
        [NoScaleOffset] _Noise ("Scrolling noise", 2D) = "black" {}
        _Deep ("Deep blue (sRGB, as Godot's shader code sees it)", Vector) = (0.02, 0.16, 0.70, 1)
        _Mid ("Neon blue (sRGB)", Vector) = (0.08, 0.45, 1.00, 1)
        _Core ("White-hot core (sRGB)", Vector) = (0.80, 0.96, 1.00, 1)
        _Centre ("Centre (m: right as seen, up from his soles)", Vector) = (0, 0, 0, 0)
        _Strength ("Strength", Float) = 1
        _Flow ("Flow (1 rises and flickers, 0 still)", Float) = 1
        _Rise ("Rise speed", Float) = 0.3
        _Wobble ("Wobble", Float) = 0.03
        _Push ("Push (m behind him)", Float) = 0.5
        _Dim ("Dimming of what is behind", Float) = 0.6
        _Squash ("Squash (narrows side-on)", Float) = 0
        _Layered ("Layered (the green is the outline round STAND TALL)", Float) = 0
        _Outline ("Outline (STAND TALL)", Float) = 1
        _Turn ("Turn (keeps to his left shoulder)", Float) = 0
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent"
            "DisableBatching" = "True" "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "Aura"
            Tags { "LightMode" = "UniversalForward" }
            Blend One OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Assets/WolfArena/Shaders/WorldLook.hlsl"

            TEXTURE2D(_Art);
            SAMPLER(sampler_Art);
            TEXTURE2D(_Noise);
            SAMPLER(sampler_Noise);

            CBUFFER_START(UnityPerMaterial)
                float4 _Deep;
                float4 _Mid;
                float4 _Core;
                float4 _Centre;
                float _Strength;
                float _Flow;
                float _Rise;
                float _Wobble;
                float _Push;
                float _Dim;
                float _Squash;
                float _Layered;
                float _Outline;
                float _Turn;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;          // Godot's UV (V = 0 at the top), mirrored with the wolf
                float shown : TEXCOORD1;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                float4x4 m = GetObjectToWorldMatrix();
                float sc = length(float3(m._m00, m._m10, m._m20));
                float3 right = normalize(float3(UNITY_MATRIX_I_V._m00, UNITY_MATRIX_I_V._m10, UNITY_MATRIX_I_V._m20));
                float3 o = float3(m._m03, m._m13, m._m23);
                // how square he stands to the camera, level: his front (+Z here) against the way from him to the
                // camera (1 facing it, -1 his back to it)
                float2 toCam = normalize(GetCameraPositionWS().xz - o.xz + float2(1e-4, 0.0));
                float face = dot(normalize(float2(m._m02, m._m22) + float2(1e-4, 0.0)), toCam);
                float2 at = _Centre.xy;
                float2 uv = input.uv;
                float shown = 1.0;
                if (_Layered > 0.0)
                {
                    // the outline is STAND TALL's from the front: gone once he is turned more than about 30 deg
                    shown = _Outline * smoothstep(0.77, 0.9, face);
                }
                if (_Turn > 0.0)
                {
                    // his left shoulder (-X) on the screen's right from the front, on its left with his back to the
                    // camera: the wolf goes with it, mirrored (still looking away from him); side-on it fades
                    float s = dot(normalize(float2(-m._m00, -m._m20) + float2(1e-4, 0.0)), float2(-toCam.y, toCam.x));
                    if (s < 0.0)
                    {
                        at.x = -at.x;
                        uv.x = 1.0 - uv.x;
                    }
                    shown = smoothstep(0.35, 0.6, abs(s));
                }
                float3 c = o + (right * at.x + float3(0.0, at.y, 0.0)) * sc;
                float2 corner = input.positionOS.xy * sc;
                if (_Squash > 0.0)
                {
                    // side-on he is narrower: the fire draws in
                    corner.x *= lerp(1.0, lerp(0.62, 1.0, abs(face)), _Squash);
                }
                float3 v = TransformWorldToView(c) + float3(corner, 0.0);
                // pushed back along the line of sight: the same size on screen, behind him for the depth test
                v *= 1.0 + _Push * sc / max(-v.z, 0.1);
                output.positionCS = TransformWViewToHClip(v);
                output.uv = uv;
                output.shown = shown;
                return output;
            }

            // texture(t, uv) with Godot's UV
            float4 AuraArt(float2 uv)
            {
                return SAMPLE_TEXTURE2D(_Art, sampler_Art, float2(uv.x, 1.0 - uv.y));
            }

            float4 AuraNoise(float2 uv)
            {
                return SAMPLE_TEXTURE2D(_Noise, sampler_Noise, float2(uv.x, 1.0 - uv.y));
            }

            float4 Frag(Varyings input) : SV_Target
            {
                float2 base = input.uv;
                float2 uv = base;
                float flick = 1.0;
                if (_Flow > 0.0)
                {
                    float t = frac(_Time.y * _Rise * _Flow);
                    float2 n = AuraNoise(base * float2(1.3, 0.9) + float2(0.0, t)).rg - 0.5;
                    uv += n * _Wobble * (1.35 - base.y);
                    flick = 0.72 + 0.56 * AuraNoise(base * float2(2.1, 1.4) + float2(0.37, frac(t * 1.7))).b;
                }
                float3 a = AuraArt(uv).rgb;
                float i = _Layered > 0.0 ? max(a.r, a.g * input.shown) : a.r * input.shown;
                i *= lerp(flick, 1.0, smoothstep(0.6, 0.95, i));        // the white-hot parts hold, the flames flicker
                float3 col = lerp(_Deep.rgb, _Mid.rgb, smoothstep(0.12, 0.57, i));
                col = lerp(col, _Core.rgb, smoothstep(0.72, 1.0, i));
                float3 lit = WorldSrgbToLinear(col * i * _Strength);
                // [sp-lineup] the stage's look (LobbyLook): Godot's post pass tones the aura with the rest (no fog)
                if (_WorldLookOn > 0.5)
                    lit = SRGBToLinear(WorldDisplay(lit));
                return float4(lit, clamp(i * _Dim, 0.0, 0.8));
            }
            ENDHLSL
        }
    }
}
