// World lane: scripts/map_builder.gd _build_environment's WorldEnvironment at the pin 19eeff1 (lanes/world.txt STEP 1f):
// the map's look as the game's renderer (Godot's Compatibility renderer) draws it, measured from Godot's own frames in
// Goldens/World/look_dump.json (Goldens/World/make_look_dump.gd; Tests/Game/World/MapLookTests.cs compares). The sun and
// the fill light are MapBuilder's (BuildEnvironment).
// The port draws Godot's look inside the world shaders (Assets/WolfArena/Shaders/WorldLook.hlsl, at the end of each
// fragment), with the values set here as global shader values; this class holds the values and the C# twin of the
// shaders' maths (the tests check the twin against Godot's frames; keep the two the same):
//  - the ambient light: Godot's procedural sky as the ambient (ambient_light_source SKY, energy 0.5) depends only on a
//    surface's height of normal; here it is one quadratic in n.y below the horizon and one above (AMBIENT_*), fitted to
//    Godot's frames by Goldens/World/make_look_fit.py (within 1/255 on the golden's 77 normals);
//  - the depth fog: mix(colour, fog colour, pow(smoothstep(38, 75, distance), 1) x 0.35);
//  - what Godot's post pass does to a pixel: the Filmic tone map (white 6), the brightness, contrast (1.06) and
//    saturation (1.18) adjustment, with Godot's own sRGB approximations;
//  - the sky: with its fog on, the Compatibility renderer draws the environment's procedural sky behind everything
//    instead of background_color (a quirk of that renderer, ported as it shows), so the background is that sky as a
//    Unity skybox (Shaders/Resources/WorldSky.shader; a camera shows it with clearFlags Skybox).
// NOT DRAWN: the glow (glow_enabled, intensity 0.55, glow_hdr_threshold 1.05, soft light: the Compatibility renderer
// always blends it as "screen"). It blurs the frame, which needs a post pass. It adds light only around what passes 1.05
// in a channel (the lamps, the barriers, sunlit white): 1 to 3 bytes on the golden's patches from v = 2 up, a halo a few
// pixels wide around the brightest. The renderer keeps the scene above 1.0 because the glow is on, so the tone map here
// sees values above 1.0 as Godot's does.
using UnityEngine;

namespace WolfArena.Game.World
{
    public static class MapLook
    {
        // ---- map_builder.gd _build_environment's Environment (and the ProceduralSkyMaterial's defaults it keeps)
        /// background_mode BG_COLOR, background_color: not drawn in the game (with the fog on the renderer draws the sky).
        public static readonly Vector3 BACKGROUND_COLOR = new Vector3(0.6f, 0.62f, 0.65f);
        /// "Ambient from a neutral "indoor" sky: bright from above and the sides (windows, walls), darker from below, so
        /// shapes read even where the sun does not reach." (sRGB, as the sky's shader code sees them)
        public static readonly Vector3 SKY_TOP_COLOR = new Vector3(0.78f, 0.8f, 0.84f);
        public static readonly Vector3 SKY_HORIZON_COLOR = new Vector3(0.9f, 0.89f, 0.86f);
        public static readonly Vector3 GROUND_HORIZON_COLOR = new Vector3(0.62f, 0.6f, 0.57f);
        public static readonly Vector3 GROUND_BOTTOM_COLOR = new Vector3(0.5f, 0.49f, 0.47f);
        public const float SKY_CURVE = 0.15f;           // ProceduralSkyMaterial defaults: sky_curve, ground_curve
        public const float GROUND_CURVE = 0.02f;
        public const float SKY_ENERGY = 1f;             // energy_multiplier x sky_energy_multiplier (defaults)
        public const float AMBIENT_LIGHT_ENERGY = 0.5f; // in the fit below; reflected_light_source DISABLED
        public const float TONEMAP_EXPOSURE = 1f;       // tonemap_mode FILMIC
        public const float TONEMAP_WHITE = 6f;
        public const float ADJUSTMENT_BRIGHTNESS = 1f;
        public const float ADJUSTMENT_CONTRAST = 1.06f;
        public const float ADJUSTMENT_SATURATION = 1.18f;
        public const float GLOW_INTENSITY = 0.55f;      // not drawn (above)
        public const float GLOW_HDR_THRESHOLD = 1.05f;
        /// "light indoor haze on long views only: it starts beyond 38 m, so the top-down minimap render (camera 30 m above
        /// the floor) stays crisp" (FOG_MODE_DEPTH; fog_sky_affect 0, the fog's other values Godot's defaults).
        public static readonly Vector3 FOG_LIGHT_COLOR = new Vector3(0.78f, 0.8f, 0.83f);
        public const float FOG_LIGHT_ENERGY = 1f;
        public const float FOG_DENSITY = 0.35f;
        public const float FOG_DEPTH_BEGIN = 38f;
        public const float FOG_DEPTH_END = 75f;
        public const float FOG_DEPTH_CURVE = 1f;

        // ---- the ambient light (linear), Goldens/World/make_look_fit.py's fit of Godot's frames: at n.y = 0, then the
        // n.y and n.y^2 terms below the horizon and above it
        public static readonly Vector3 AMBIENT_HORIZON = new Vector3(0.387851f, 0.387491f, 0.385639f);
        public static readonly Vector3 AMBIENT_BELOW_1 = new Vector3(0.223211f, 0.235972f, 0.268785f);
        public static readonly Vector3 AMBIENT_BELOW_2 = new Vector3(0.077678f, 0.079719f, 0.094917f);
        public static readonly Vector3 AMBIENT_ABOVE_1 = new Vector3(0.212624f, 0.227292f, 0.263314f);
        public static readonly Vector3 AMBIENT_ABOVE_2 = new Vector3(-0.100257f, -0.097495f, -0.099680f);

        // ---- the global shader values (WorldLook.hlsl, WorldLighting.hlsl)
        public static readonly int LookOnId = Shader.PropertyToID("_WorldLookOn");
        public static readonly int FogColorId = Shader.PropertyToID("_WorldFogColor");
        public static readonly int FogParamsId = Shader.PropertyToID("_WorldFogParams");
        public static readonly int ToneId = Shader.PropertyToID("_WorldTone");
        public static readonly int AdjustId = Shader.PropertyToID("_WorldAdjust");
        public static readonly int AmbientHorizonId = Shader.PropertyToID("_WorldAmbientHorizon");
        public static readonly int AmbientBelowId = Shader.PropertyToID("_WorldAmbientBelow");
        public static readonly int AmbientBelow2Id = Shader.PropertyToID("_WorldAmbientBelow2");
        public static readonly int AmbientAboveId = Shader.PropertyToID("_WorldAmbientAbove");
        public static readonly int AmbientAbove2Id = Shader.PropertyToID("_WorldAmbientAbove2");

        static int users;
        static Material skyMaterial;
        static Material previousSkybox;
        static bool previousFog;

        /// Whether a map's look is on (some built map has not been disposed).
        public static bool IsOn => users > 0;

        /// The sky material while the look is on (RenderSettings.skybox), else null.
        public static Material SkyMaterial => skyMaterial;

        // ---------------------------------------------------------------- the maths (WorldLook.hlsl's twin)

        /// Godot's linear_to_srgb (its approximation; non-negative input).
        public static float LinearToSrgb(float c) => Mathf.Max(1.055f * Mathf.Pow(Mathf.Max(c, 0f), 0.416666667f) - 0.055f, 0f);

        /// Godot's srgb_to_linear (its cubic approximation).
        public static float SrgbToLinear(float c) => c * (c * (c * 0.305306011f + 0.682171111f) + 0.012522878f);

        /// Godot's Color.srgb_to_linear (exact), as its renderer makes the fog colour linear.
        public static float SrgbToLinearExact(float c) =>
            c < 0.04045f ? c * (1f / 12.92f) : Mathf.Pow((c + 0.055f) * (1f / 1.055f), 2.4f);

        /// Godot's tonemap_filmic before its division by the white point (its exposure bias 2 baked in).
        public static float Filmic(float x)
        {
            const float A = 0.88f, B = 0.6f, C = 0.1f, D = 0.2f, E = 0.01f, F = 0.3f;
            return ((x * (A * x + C * B) + D * E) / (x * (A * x + B) + D * F)) - E / F;
        }

        /// The frame's colour (sRGB 0..1) for a linear scene colour after its fog: the scene shader's exposure and
        /// linear_to_srgb into the 3D buffer (above 1.0 kept: the glow is on), then the post pass: srgb_to_linear, the
        /// Filmic tone map over the white point, the brightness, linear_to_srgb, the contrast, the saturation.
        public static Vector3 Display(Vector3 linear)
        {
            float white = 1f / Filmic(TONEMAP_WHITE);
            var c = new Vector3(Tone(linear.x, white), Tone(linear.y, white), Tone(linear.z, white));
            c = new Vector3(Contrast(c.x), Contrast(c.y), Contrast(c.z));
            float mean = (c.x + c.y + c.z) * (1f / 3f);
            return new Vector3(Saturate(mean, c.x), Saturate(mean, c.y), Saturate(mean, c.z));
        }

        static float Tone(float v, float white)
        {
            float c = SrgbToLinear(LinearToSrgb(Mathf.Max(v * TONEMAP_EXPOSURE, 0f)));
            return LinearToSrgb(Mathf.Max(Filmic(c) * white * ADJUSTMENT_BRIGHTNESS, 0f));
        }

        static float Contrast(float c) => 0.5f + (c - 0.5f) * ADJUSTMENT_CONTRAST;

        static float Saturate(float mean, float c) => Mathf.Clamp01(mean + (c - mean) * ADJUSTMENT_SATURATION);

        /// The fog's colour, linear: fog_light_color x fog_light_energy.
        public static Vector3 FogColor => new Vector3(SrgbToLinearExact(FOG_LIGHT_COLOR.x), SrgbToLinearExact(FOG_LIGHT_COLOR.y),
            SrgbToLinearExact(FOG_LIGHT_COLOR.z)) * FOG_LIGHT_ENERGY;

        /// How much of the fog colour a surface `distance` metres from the camera takes.
        public static float FogAmount(float distance)
        {
            float t = Mathf.Clamp01((distance - FOG_DEPTH_BEGIN) / (FOG_DEPTH_END - FOG_DEPTH_BEGIN));
            return Mathf.Pow(t * t * (3f - 2f * t), FOG_DEPTH_CURVE) * FOG_DENSITY;
        }

        /// A linear colour seen `distance` metres away, fogged.
        public static Vector3 Fog(Vector3 color, float distance) => Vector3.Lerp(color, FogColor, FogAmount(distance));

        /// The environment's ambient light (linear) on a surface whose unit normal has the height `ny`.
        public static Vector3 Ambient(float ny)
        {
            Vector3 slope = ny < 0f ? AMBIENT_BELOW_1 + AMBIENT_BELOW_2 * ny : AMBIENT_ABOVE_1 + AMBIENT_ABOVE_2 * ny;
            Vector3 a = AMBIENT_HORIZON + slope * ny;
            return new Vector3(Mathf.Max(a.x, 0f), Mathf.Max(a.y, 0f), Mathf.Max(a.z, 0f));
        }

        /// The sky's shader code's colour (sRGB) for a view direction of height `y`: Godot 4.7's ProceduralSkyMaterial,
        /// whose shader takes 0.6 / sky_curve and 0.6 / ground_curve as its powers.
        public static Vector3 SkySrgb(float y)
        {
            y = Mathf.Clamp(y, -1f, 1f);
            Vector3 c = y >= 0f
                ? Vector3.Lerp(SKY_TOP_COLOR, SKY_HORIZON_COLOR, Mathf.Clamp01(Mathf.Pow(1f - y, 0.6f / SKY_CURVE)))
                : Vector3.Lerp(GROUND_BOTTOM_COLOR, GROUND_HORIZON_COLOR, Mathf.Clamp01(Mathf.Pow(1f + y, 0.6f / GROUND_CURVE)));
            return c * SKY_ENERGY;
        }

        /// The sky as the scene has it (linear, before the look): "Convert to Linear for tonemapping so color matches scene
        /// shader better".
        public static Vector3 Sky(float y)
        {
            Vector3 s = SkySrgb(y);
            return new Vector3(SrgbToLinear(s.x), SrgbToLinear(s.y), SrgbToLinear(s.z));
        }

        // ---------------------------------------------------------------- on and off

        /// Turns the map's look on for every world shader (MapBuilder.Build): the global shader values, the sky as the
        /// skybox, URP's own fog off (the world shaders draw Godot's). Each Apply is undone by one Clear; the look stays
        /// on while any built map is not disposed.
        public static void Apply()
        {
            if (users++ > 0)
                return;
            Vector3 fog = FogColor;
            Shader.SetGlobalVector(FogColorId, new Vector4(fog.x, fog.y, fog.z, 0f));
            Shader.SetGlobalVector(FogParamsId, new Vector4(FOG_DEPTH_BEGIN, 1f / (FOG_DEPTH_END - FOG_DEPTH_BEGIN),
                FOG_DEPTH_CURVE, FOG_DENSITY));
            Shader.SetGlobalVector(ToneId, new Vector4(TONEMAP_EXPOSURE, 1f / Filmic(TONEMAP_WHITE), ADJUSTMENT_BRIGHTNESS, 0f));
            Shader.SetGlobalVector(AdjustId, new Vector4(ADJUSTMENT_CONTRAST, ADJUSTMENT_SATURATION, 0f, 0f));
            Shader.SetGlobalVector(AmbientHorizonId, AMBIENT_HORIZON);
            Shader.SetGlobalVector(AmbientBelowId, AMBIENT_BELOW_1);
            Shader.SetGlobalVector(AmbientBelow2Id, AMBIENT_BELOW_2);
            Shader.SetGlobalVector(AmbientAboveId, AMBIENT_ABOVE_1);
            Shader.SetGlobalVector(AmbientAbove2Id, AMBIENT_ABOVE_2);
            Shader.SetGlobalFloat(LookOnId, 1f);

            skyMaterial = new Material(MapMaterials.LoadShader(MapMaterials.SkyShader)) { name = "WorldSky" };
            skyMaterial.SetVector("_SkyTop", SKY_TOP_COLOR);
            skyMaterial.SetVector("_SkyHorizon", SKY_HORIZON_COLOR);
            skyMaterial.SetVector("_GroundHorizon", GROUND_HORIZON_COLOR);
            skyMaterial.SetVector("_GroundBottom", GROUND_BOTTOM_COLOR);
            skyMaterial.SetVector("_Curves", new Vector4(0.6f / SKY_CURVE, 0.6f / GROUND_CURVE, SKY_ENERGY, 0f));
            previousSkybox = RenderSettings.skybox;
            previousFog = RenderSettings.fog;
            RenderSettings.skybox = skyMaterial;
            RenderSettings.fog = false;
        }

        /// Undoes one Apply (MapBuilder.Dispose); the last one turns the look off and puts the scene's skybox and fog back.
        public static void Clear()
        {
            if (users == 0 || --users > 0)
                return;
            Shader.SetGlobalFloat(LookOnId, 0f);
            Shader.SetGlobalVector(FogParamsId, Vector4.zero);
            if (RenderSettings.skybox == skyMaterial)
                RenderSettings.skybox = previousSkybox;
            RenderSettings.fog = previousFog;
            previousSkybox = null;
            if (skyMaterial != null)
            {
                if (Application.isPlaying)
                    Object.Destroy(skyMaterial);
                else
                    Object.DestroyImmediate(skyMaterial);
            }
            skyMaterial = null;
        }
    }
}
