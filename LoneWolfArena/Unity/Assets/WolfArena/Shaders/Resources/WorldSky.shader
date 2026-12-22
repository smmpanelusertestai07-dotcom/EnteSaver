// World lane (lanes/world.txt STEP 1f): what Godot draws behind everything on the map. map_builder.gd's environment
// clears to background_color, but with its fog on the Compatibility renderer draws the environment's SKY there instead
// (the ProceduralSkyMaterial that gives the ambient light; Goldens/World/look_dump.json "sky_column"), so this is that
// sky as a Unity skybox (MapLook sets RenderSettings.skybox; a camera shows it with clearFlags Skybox). Godot's sky
// shader (4.7's ProceduralSkyMaterial; map_builder.gd's light is SKY_MODE_LIGHT_ONLY, so no sun disc; the lobby's sun
// glows in its sky: _SunColor, LobbyStage.SkyMaterial), worked in the
// colours as given (sRGB: the Compatibility renderer makes the result linear after the sky code), then the sky's own
// energy, the fog's sky_affect (0: none) and the look (WorldLook.hlsl: the exposure and the post pass).
// A file in a Resources folder, so it ships (MapLook loads it by name).
// Ported from the Godot Engine (ProceduralSkyMaterial's sky shader: scene/resources/3d/sky_material.cpp; the sky's
// conversion to linear for the tone map: drivers/gles3/shaders/sky.glsl), MIT: Copyright (c) 2014-present Godot Engine
// contributors (see AUTHORS.md); Copyright (c) 2007-2014 Juan Linietsky, Ariel Manzur. The notice ships with the game
// (Assets/WolfArena/Licences.txt, "Godot Engine").
Shader "WolfArena/World Sky"
{
    Properties
    {
        _SkyTop ("sky_top_color (sRGB)", Vector) = (0.78, 0.8, 0.84, 1)
        _SkyHorizon ("sky_horizon_color (sRGB)", Vector) = (0.9, 0.89, 0.86, 1)
        _GroundHorizon ("ground_horizon_color (sRGB)", Vector) = (0.62, 0.6, 0.57, 1)
        _GroundBottom ("ground_bottom_color (sRGB)", Vector) = (0.5, 0.49, 0.47, 1)
        _Curves ("x: 0.6 / sky_curve, y: 0.6 / ground_curve, z: sky energy", Vector) = (4, 30, 1, 0)
        _SunColor ("The sun's colour (sRGB) x its energy, w 1: it glows in the sky", Vector) = (0, 0, 0, 0)
        _SunToward ("Toward the sun (unit)", Vector) = (0, 1, 0, 0)
        _SunShape ("x: cos(sun_angle_max), y: 1.6 / sun_curve^1.4", Vector) = (0.866, 24.9, 0, 0)
    }

    SubShader
    {
        Tags { "Queue" = "Background" "RenderType" = "Background" "RenderPipeline" = "UniversalPipeline" "PreviewType" = "Skybox" }
        Cull Off
        ZWrite Off

        Pass
        {
            Name "Sky"

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Assets/WolfArena/Shaders/WorldLook.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _SkyTop;
                float4 _SkyHorizon;
                float4 _GroundHorizon;
                float4 _GroundBottom;
                float4 _Curves;
                float4 _SunColor;
                float4 _SunToward;
                float4 _SunShape;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 direction : TEXCOORD0;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.direction = input.positionOS.xyz;   // the skybox mesh is centred on the camera, unturned
                return output;
            }

            float4 Frag(Varyings input) : SV_Target
            {
                // Godot: v_angle = clamp(EYEDIR.y, -1, 1) (+Y is up in both engines)
                float3 direction = normalize(input.direction);
                float y = clamp(direction.y, -1.0, 1.0);
                float3 sky = lerp(_SkyTop.rgb, _SkyHorizon.rgb, saturate(PositivePow(1.0 - y, _Curves.x)));
                float nearSun = dot(_SunToward.xyz, direction);
                if (_SunColor.w > 0.5 && nearSun > _SunShape.x)
                    sky = lerp(sky, _SunColor.rgb, saturate(PositivePow(1.0 - (1.0 - nearSun) / (1.0 - _SunShape.x), _SunShape.y)));
                float3 ground = lerp(_GroundBottom.rgb, _GroundHorizon.rgb, saturate(PositivePow(1.0 + y, _Curves.y)));
                float3 color = (y >= 0.0 ? sky : ground) * _Curves.z;
                // "Convert to Linear for tonemapping so color matches scene shader better"
                color = WorldSrgbToLinear(color);
                if (_WorldLookOn < 0.5)
                    return float4(color, 1.0);
                return float4(WorldWrite(WorldEncode(color)), 1.0);
            }
            ENDHLSL
        }
    }
}
