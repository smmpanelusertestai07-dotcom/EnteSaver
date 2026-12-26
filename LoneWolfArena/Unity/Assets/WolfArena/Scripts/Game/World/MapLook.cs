// World lane: scripts/map_builder.gd _build_environment's WorldEnvironment at the pin 19eeff1 (lanes/world.txt STEP 1f):
// the map's look as the game's renderer (Godot's Compatibility renderer) draws it, measured from Godot's own frames in
// Goldens/World/look_dump.json (Goldens/World/make_look_dump.gd; Tests/Game/World/MapLookTests.cs compares). The sun and
// the fill light are MapBuilder's (BuildEnvironment).
// The port draws Godot's look inside the world shaders (Assets/WolfArena/Shaders/WorldLook.hlsl, at the end of each
// fragment), with the values set here as global shader values; this class holds the values and the C# twin of the
// shaders' maths (the tests check the twin against Godot's frames; keep the two the same):
//  - the ambient light: Godot's procedural sky as the ambient (ambient_light_source SKY, energy 0.5) depends only on a
//    surface's height of normal; here it is one quadratic in n.y below the horizon and one above (AMBIENT_*: the map's row,
//    MapStyle.Sky; Godot's own, which the tests build with, was fitted to its frames by Goldens/World/make_look_fit.py,
//    within 1/255 on the golden's 77 normals);
//  - the depth fog: mix(colour, fog colour, pow(smoothstep(begin, end, distance), 1) x most), the row's too (MapStyle.Haze...;
//    Godot's: 38 m, 75 m, 0.35);
//  - what Godot's post pass does to a pixel: the Filmic tone map (white 6), the brightness, contrast (1.06) and
//    saturation adjustment (MapStyle's; 1.18 in Godot), with Godot's own sRGB approximations; and between the last two a depth
//    of our own (MapStyle.Depth), without which our halls' dark parts were a grey veil;
//  - the sky: with its fog on, the Compatibility renderer draws the environment's procedural sky behind everything
//    instead of background_color (a quirk of that renderer, ported as it shows), so the background is that sky as a
//    Unity skybox (Shaders/Resources/WorldSky.shader; a camera shows it with clearFlags Skybox).
// THE GLOW (glow_enabled, intensity 0.55, glow_hdr_threshold 1.05, soft light: the Compatibility renderer always blends it
// as "screen") blurs the frame, so it is a post pass of its own, GlowPass.cs, from MEDIUM up; while it is on for a camera
// the frame is toned there, once a pixel, and not here. It adds light only around what passes 1.05 in a channel (the
// lamps, the barriers, sunlit white): 1 to 3 bytes on the golden's patches from v = 2 up, a halo a few pixels wide around
// the brightest. The renderer keeps the scene above 1.0 because the glow is on, so the tone map here sees values above 1.0
// as Godot's does. [sp-lineup] Each level's glow and its values: Core.Rules ArenaLookRules (the map's), LobbyLookRules (the
// lobby's); both from MEDIUM up.
// HOW A PIXEL IS PUT TOGETHER (Goldens/World/blend_dump.json, Goldens/World/make_blend_dump.gd; MapBlendTests): Godot's
// scene shader writes linear_to_srgb(fogged colour x exposure) into its 3D buffer (Encode) and the post pass tones the
// buffer (Post). The sun, when it casts shadows (MEDIUM up), is drawn in an additive pass of its own that adds
// linear_to_srgb(its light x (1 - fog)) to that buffer; without the glow (LOW) the buffer is 8-bit and clips at 1.0
// (Buffer, SetLevel: the world shaders do the same for an opaque surface). Transparent surfaces are blended in that buffer
// (Mix, Add): with the glow here too (GlowPass keeps the buffer and tones it at the end). Without it (LOW, the minimap)
// each fragment is toned by itself and URP blends the toned colours, up to 58 bytes off Godot for a black half-alpha
// patch (WorldLook.hlsl: blends); the decals' alpha curve brings theirs to within 10 (DECAL_ALPHA_CURVE).
// [sp-lineup] THE LOBBY'S LOOK (LobbyLook: lobby.gd's stage environment) uses the same global values: whichever look
// turned on last draws, and when it turns off, the other one, still on, draws again (Apply, Clear, LobbyTurnedOn,
// LobbyTurnedOff; the shader warm-up's map can outlive the boot screen into the lobby, and an arena's map is built
// before the lobby's scene has gone).
// Ported from the Godot Engine (linear_to_srgb, srgb_to_linear and tonemap_filmic: drivers/gles3/shaders/tonemap_inc.glsl;
// the post pass's order and adjustments: drivers/gles3/shaders/effects/post.glsl; fog_process's depth fog and the additive
// light pass: drivers/gles3/shaders/scene.glsl; Color::srgb_to_linear: core/math/color.h; ProceduralSkyMaterial's sky:
// scene/resources/3d/sky_material.cpp), MIT: Copyright (c) 2014-present Godot Engine contributors (see AUTHORS.md);
// Copyright (c) 2007-2014 Juan Linietsky, Ariel Manzur. The notice ships with the game (Assets/WolfArena/Licences.txt,
// "Godot Engine").
using UnityEngine;
using UnityEngine.SceneManagement;

namespace WolfArena.Game.World
{
    public static class MapLook
    {
        // ---- map_builder.gd _build_environment's Environment (and the ProceduralSkyMaterial's defaults it keeps)
        /// background_mode BG_COLOR, background_color: not drawn in the game (with the fog on the renderer draws the sky).
        public static readonly Vector3 BACKGROUND_COLOR = new Vector3(0.6f, 0.62f, 0.65f);
        /// "Ambient from a neutral "indoor" sky: bright from above and the sides (windows, walls), darker from below, so
        /// shapes read even where the sun does not reach." (sRGB, as the sky's shader code sees them)
        /// (these and every other colour, distance and strength of the look that is not a const: the current map's row, MapStyle)
        public static Vector3 SKY_TOP_COLOR => Rgb(MapStyle.Current.SkyTop);
        public static Vector3 SKY_HORIZON_COLOR => Rgb(MapStyle.Current.SkyHorizon);
        public static Vector3 GROUND_HORIZON_COLOR => Rgb(MapStyle.Current.GroundHorizon);
        public static Vector3 GROUND_BOTTOM_COLOR => Rgb(MapStyle.Current.GroundBottom);
        public const float SKY_CURVE = 0.15f;           // ProceduralSkyMaterial defaults: sky_curve, ground_curve
        public const float GROUND_CURVE = 0.02f;
        public const float SKY_ENERGY = 1f;             // energy_multiplier x sky_energy_multiplier (defaults)
        public const float AMBIENT_LIGHT_ENERGY = 0.5f; // in the fit below; reflected_light_source DISABLED
        public const float TONEMAP_EXPOSURE = 1f;       // tonemap_mode FILMIC
        public const float TONEMAP_WHITE = 6f;
        public const float ADJUSTMENT_BRIGHTNESS = 1f;
        public const float ADJUSTMENT_CONTRAST = 1.06f;
        /// How deep the picture's dark parts are (MapStyle.Depth): after the contrast each value is DEPTH_LIGHT x its power of this, so
        /// the light parts stay and what is dark is dark, not grey. 0: none, as in the Godot game.
        public static float DEPTH => MapStyle.Current.Depth;
        public const float DEPTH_LIGHT = 1.06f;
        /// (Godot's 1.18 made every paint louder than it is: MapStyle, one row a map)
        public static float ADJUSTMENT_SATURATION => MapStyle.Current.Saturation;
        public const float GLOW_INTENSITY = 0.55f;      // drawn by GlowPass (above)
        public const float GLOW_HDR_THRESHOLD = 1.05f;
        /// The haze (FOG_MODE_DEPTH; fog_sky_affect 0, the fog's other values Godot's defaults). Godot's begins beyond 38 m, "so
        /// the top-down minimap render (camera 30 m above the floor) stays crisp"; here the shaders leave it out of such a
        /// picture (WorldLook.hlsl WorldFogAmount), and a row can begin it where it looks right.
        public static Vector3 FOG_LIGHT_COLOR => Rgb(MapStyle.Current.Haze);
        public const float FOG_LIGHT_ENERGY = 1f;
        public static float FOG_DENSITY => MapStyle.Current.HazeMost;
        public static float FOG_DEPTH_BEGIN => MapStyle.Current.HazeBegin;
        public static float FOG_DEPTH_END => MapStyle.Current.HazeEnd;
        public const float FOG_DEPTH_CURVE = 1f;

        // ---- the ambient light (linear), the row's (SkyLight): at n.y = 0, then the n.y and n.y^2 terms below the horizon
        // and above it
        public static Vector3 AMBIENT_HORIZON => MapStyle.Current.Sky.Side;
        public static Vector3 AMBIENT_BELOW_1 => MapStyle.Current.Sky.Below1;
        public static Vector3 AMBIENT_BELOW_2 => MapStyle.Current.Sky.Below2;
        public static Vector3 AMBIENT_ABOVE_1 => MapStyle.Current.Sky.Above1;
        public static Vector3 AMBIENT_ABOVE_2 => MapStyle.Current.Sky.Above2;

        static Vector3 Rgb(Color c) => new Vector3(c.r, c.g, c.b);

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
        public static readonly int PassesId = Shader.PropertyToID("_WorldPasses");
        public static readonly int LowId = Shader.PropertyToID("_WorldLow");
        public static readonly int SlantMipId = Shader.PropertyToID("_WorldSlantMip");
        public static readonly int FillSpecularId = Shader.PropertyToID("_WorldFillSpecular");

        /// The decals' alpha curve (WorldMap.shader _AlphaCurve: alpha' = 1 - (1 - alpha)^curve): the decals are black
        /// (floor_decals.png: contact shadows, oil, grime, tyre marks), and a black surface of alpha a darkens Godot's
        /// encoded buffer by (1 - a), which shows darker than URP's linear blend of the toned colours; this curve, fitted
        /// to Godot's black patches over grey floors (blend_dump.json), keeps the port within 10 bytes of them (58 with
        /// the alpha as it is).
        public const float DECAL_ALPHA_CURVE = 2.2f;

        /// How many mip levels finer the floor's picture (MapMaterialDef.Slanted) is read on each graphics level. HIGH and EXTREME
        /// have the Godot game's slant filter (four samples); LOW and MEDIUM have none (ProjectSetup), and a GPU then picks the
        /// level by the floor's far side, where one pixel covers many times what it covers across: a grey blur after a few metres.
        /// Three quarters of a level finer shows half as much again of the picture, for no sample more and no memory, and is
        /// still no finer than a pixel is wide from three metres on, so it does not flicker.
        public static readonly float[] SLANT_MIP = { -0.75f, -0.75f, 0f, 0f };

        /// The graphics level the look draws (SetLevel; MapBuilder.ApplyQuality). HIGH until one is set.
        public static int Level { get; private set; } = 2;

        /// The samples a pixel that a match at that level has on this phone (ThisPhone.Samples), asked as the level is set: whoever
        /// needs them in a frame has them from here.
        public static int Samples => samples > 0 ? samples : samples = ThisPhone.Samples(Level);
        static int samples;

        static int users;
        /// The row of values the look was last written with (Apply: a map with another row writes its own).
        static MapStyle written;
        // [sp-lineup] whether the lobby's look turned on after the map's (it draws: LobbyDraws), and the map's fill
        // light_specular (SetFillSpecular; -1: none set), written again when the map's look draws again
        static bool lobbyOver;
        static float fillSpecular = -1f;
        static Shader skyShader;
        static Material skyMaterial;
        // the scene whose RenderSettings the look has (BindScene), and what that scene had before
        static bool sceneBound;
        static Scene lookScene;
        static Material previousSkybox;
        static bool previousFog;

        /// Whether a map's look is on (some built map has not been disposed).
        public static bool IsOn => users > 0;

        /// The sky material while the look is on (RenderSettings.skybox), else null.
        public static Material SkyMaterial => skyMaterial;

        /// The sky's shader, loaded once and then held for the session, as Godot holds ProceduralSkyMaterial's shaders
        /// (shared by every sky, freed only at exit): with no map built it would otherwise be unloaded with the next
        /// scene, and the next sky would compile it again (ShaderWarmup warms it during the boot). The map's own shaders
        /// are held the same way (MapMaterials).
        public static Shader SkyShader
        {
            get
            {
                if (skyShader == null)
                    skyShader = MapMaterials.LoadShader(MapMaterials.SkyShader);
                return skyShader;
            }
        }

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

        /// The frame's colour (sRGB 0..1) for a linear scene colour after its fog: Post(Encode(linear)).
        public static Vector3 Display(Vector3 linear) => Post(Encode(linear));

        /// The scene shader's write into the 3D buffer: the exposure, then linear_to_srgb (kept above 1.0: the glow).
        public static Vector3 Encode(Vector3 linear) =>
            new Vector3(Enc(linear.x), Enc(linear.y), Enc(linear.z));

        static float Enc(float v) => LinearToSrgb(Mathf.Max(v * TONEMAP_EXPOSURE, 0f));

        /// The post pass on a value of the 3D buffer, as sRGB 0..1: srgb_to_linear, the Filmic tone map over the white
        /// point, the brightness, linear_to_srgb, the contrast, the depth, the saturation.
        public static Vector3 Post(Vector3 buffer)
        {
            float white = 1f / Filmic(TONEMAP_WHITE);
            var c = new Vector3(Tone(buffer.x, white), Tone(buffer.y, white), Tone(buffer.z, white));
            c = new Vector3(Contrast(c.x), Contrast(c.y), Contrast(c.z));
            float mean = (c.x + c.y + c.z) * (1f / 3f);
            return new Vector3(Saturate(mean, c.x), Saturate(mean, c.y), Saturate(mean, c.z));
        }

        static float Tone(float e, float white) =>
            LinearToSrgb(Mathf.Max(Filmic(SrgbToLinear(Mathf.Max(e, 0f))) * white * ADJUSTMENT_BRIGHTNESS, 0f));

        /// LOW's short way (WorldLook.hlsl WorldOutputLow, its twin): the frame's colour (sRGB 0..1) for a linear scene colour
        /// after its fog, as Post(Buffer) gives it where the buffer clips at 1.0, by one fraction in the light's square root
        /// for the encoding, the tone map, the encoding again, the contrast and the depth (exposure 1, white 6, contrast 1.06 and a
        /// depth of 1.2: the maps', not the Godot game's).
        public static Vector3 LowDisplay(Vector3 linear)
        {
            var c = new Vector3(LowTone(linear.x), LowTone(linear.y), LowTone(linear.z));
            float mean = (c.x + c.y + c.z) * (1f / 3f);
            return new Vector3(Saturate(mean, c.x), Saturate(mean, c.y), Saturate(mean, c.z));
        }

        static float LowTone(float v)
        {
            float s = Mathf.Sqrt(Mathf.Clamp01(v));
            return Mathf.Max(s * (4.76172f * s + 0.22171f) - 0.03578f, 0f) / (s * (3.82017f * s + 0.80437f) + 1f);
        }

        /// The way back in WorldOutputLow: the linear value the sRGB target makes the display value of again.
        public static float LowLinear(float c) =>
            c * (c * (c * (c * (c * 0.39368f - 0.90669f) + 1.12663f) + 0.3318f) + 0.06304f);

        /// WorldLook.hlsl WorldTexelSrgb's twin: a texture's sRGB value from the linear one its sampler gives.
        public static float TexelSrgb(float linear)
        {
            float s = Mathf.Sqrt(linear);
            return s * (s * (s * 74.882f + 20.5001f) - 0.0527f) / (s * (s * 84.3097f + 9.7737f) + 1f);
        }

        /// arena.gd apply_graphics: the sun casts shadows from MEDIUM up, and a directional light that casts shadows is
        /// drawn in an additive pass of its own.
        public static bool SunHasItsOwnPass(int level) => level >= 1;

        /// arena.gd apply_graphics: the glow is off on LOW, and without it the 3D buffer is 8-bit (it clips at 1.0).
        public static bool BufferClips(int level) => level < 1;

        /// The 3D buffer's value of an opaque fragment `distance` metres from the camera (WorldLook.hlsl WorldBuffer):
        /// baseLight its colour with the base pass's light (the ambient, the fill, the emission), sunLight the sun's.
        public static Vector3 Buffer(Vector3 baseLight, Vector3 sunLight, float distance, int level)
        {
            float amount = FogAmount(distance);
            Vector3 e = SunHasItsOwnPass(level)
                ? Encode(Vector3.Lerp(baseLight, FogColor, amount)) + Encode(sunLight * (1f - amount))
                : Encode(Vector3.Lerp(baseLight + sunLight, FogColor, amount));
            return BufferClips(level) ? Vector3.Min(e, Vector3.one) : e;
        }

        /// A transparent surface (buffer value src, alpha) over the buffer value dst, as Godot blends it: in the 3D
        /// buffer, before the post pass (BLEND_MODE_MIX).
        public static Vector3 Mix(Vector3 src, float alpha, Vector3 dst) => src * alpha + dst * (1f - alpha);

        /// The same for BLEND_MODE_ADD.
        public static Vector3 Add(Vector3 src, float alpha, Vector3 dst) => src * alpha + dst;

        /// Godot's srgb_to_linear on three channels (a material's albedo or emission, Godot's Compatibility renderer).
        public static Vector3 SrgbToLinear(Vector3 c) => new Vector3(SrgbToLinear(c.x), SrgbToLinear(c.y), SrgbToLinear(c.z));

        static float Contrast(float c)
        {
            c = 0.5f + (c - 0.5f) * ADJUSTMENT_CONTRAST;
            float depth = DEPTH;
            return depth > 0f ? DEPTH_LIGHT * Mathf.Pow(Mathf.Max(c, 0f), depth) : c;
        }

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

        /// How many times as strong the sky's light is at a graphics level: the row's SkyLow on LOW, where the sun has no pass
        /// of its own to brighten the picture, else 1.
        public static float SkyStrength(int level) => SunHasItsOwnPass(level) ? 1f : MapStyle.Current.SkyLow;

        /// The environment's ambient light (linear) on a surface whose unit normal has the height `ny`, at a graphics level.
        public static Vector3 Ambient(float ny, int level = 2)
        {
            Vector3 slope = ny < 0f ? AMBIENT_BELOW_1 + AMBIENT_BELOW_2 * ny : AMBIENT_ABOVE_1 + AMBIENT_ABOVE_2 * ny;
            Vector3 a = (AMBIENT_HORIZON + slope * ny) * SkyStrength(level);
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
        /// on while any built map is not disposed. Each Apply gives the active scene the sky and the fog off (BindScene),
        /// also when the look is on already.
        public static void Apply()
        {
            bool lobbyDrew = LobbyDraws;     // [sp-lineup] a map built while the lobby's look draws draws over it
            lobbyOver = false;
            if (users++ == 0)
                TurnOn();
            else if (lobbyDrew || !ReferenceEquals(written, MapStyle.Current))
            {
                PaintSky();
                WriteGlobals();
            }
            BindScene();
        }

        static void TurnOn()
        {
            WriteGlobals();
            skyMaterial = new Material(SkyShader) { name = "WorldSky" };
            PaintSky();
        }

        static void PaintSky()
        {
            skyMaterial.SetVector("_SkyTop", SKY_TOP_COLOR);
            skyMaterial.SetVector("_SkyHorizon", SKY_HORIZON_COLOR);
            skyMaterial.SetVector("_GroundHorizon", GROUND_HORIZON_COLOR);
            skyMaterial.SetVector("_GroundBottom", GROUND_BOTTOM_COLOR);
            skyMaterial.SetVector("_Curves", new Vector4(0.6f / SKY_CURVE, 0.6f / GROUND_CURVE, SKY_ENERGY, 0f));
        }

        /// The map's global shader values ([sp-lineup] also when the map's look draws again after the lobby's: no light
        /// of a pass of its own but the sun, the fill's specular as MapBuilder set it).
        static void WriteGlobals()
        {
            written = MapStyle.Current;
            Vector3 fog = FogColor;
            Shader.SetGlobalVector(FogColorId, new Vector4(fog.x, fog.y, fog.z, 0f));
            Shader.SetGlobalVector(FogParamsId, new Vector4(FOG_DEPTH_BEGIN, 1f / (FOG_DEPTH_END - FOG_DEPTH_BEGIN),
                FOG_DEPTH_CURVE, FOG_DENSITY));
            Shader.SetGlobalVector(ToneId, new Vector4(TONEMAP_EXPOSURE, 1f / Filmic(TONEMAP_WHITE), ADJUSTMENT_BRIGHTNESS, DEPTH));
            Shader.SetGlobalVector(AdjustId, new Vector4(ADJUSTMENT_CONTRAST, ADJUSTMENT_SATURATION, 0f, 0f));
            WorldShort.WriteTone(WorldShort.HALL, WorldShort.HALL_F, ADJUSTMENT_SATURATION, WorldShort.HALL_LEAST);
            Shader.SetGlobalFloat(LookOnId, 1f);
            Shader.SetGlobalVector(LobbyLook.OwnLightId, Vector4.zero);
            if (fillSpecular >= 0f)
                Shader.SetGlobalFloat(FillSpecularId, fillSpecular);
            SetPasses();
        }

        /// The active scene's RenderSettings (Unity keeps them per scene) take the look's sky and URP's fog off, once per
        /// scene, and what the scene had is kept for Clear. So a map built while the look is on for a map of an earlier
        /// scene (the shader warm-up's, which can outlive the boot screen: ShaderWarmup) still shows its sky in its own
        /// scene. The earlier scene is not given its own back: the game loads one scene at a time, so it is gone.
        static void BindScene()
        {
            Scene scene = SceneManager.GetActiveScene();
            if (sceneBound && scene == lookScene)
                return;
            sceneBound = true;
            lookScene = scene;
            previousSkybox = RenderSettings.skybox;
            previousFog = RenderSettings.fog;
            RenderSettings.skybox = skyMaterial;
            RenderSettings.fog = false;
        }

        /// The graphics level 0..3 (LOW..EXTREME) the look draws: the sun's own pass from MEDIUM up, the clip at 1.0 and the
        /// row's own strength of the sky's light on LOW (MapBuilder.ApplyQuality calls it with the level arena.gd's
        /// apply_graphics gets).
        public static void SetLevel(int level)
        {
            Level = Mathf.Clamp(level, 0, 3);
            samples = ThisPhone.Samples(Level);
            if (!LobbyDraws)                // [sp-lineup] the lobby's look draws its own (LobbyLook.SetLevel)
                SetPasses();
        }

        /// [sp-lineup] The map's fill light's light_specular (MapBuilder.BuildEnvironment: _WorldFillSpecular), kept and
        /// written again when the map's look draws again after the lobby's (whose lights have their own).
        public static void SetFillSpecular(float specular)
        {
            fillSpecular = specular;
            if (!LobbyDraws)
                Shader.SetGlobalFloat(FillSpecularId, specular);
        }

        /// [sp-lineup] Whether the lobby's look draws: it is on, and no map's look turned on after it.
        internal static bool LobbyDraws => LobbyLook.IsOn && (users == 0 || lobbyOver);

        /// [sp-lineup] LobbyLook.Apply: the lobby's look draws, over a map's that is on.
        internal static void LobbyTurnedOn()
        {
            lobbyOver = true;
            LobbyWrites();
        }

        /// The lobby's look draws: its own values (its tone is another: never the short way).
        static void LobbyWrites()
        {
            Shader.SetGlobalFloat(LowId, 0f);
            LobbyLook.Write();
        }

        /// [sp-lineup] LobbyLook.Clear: a map's look still on draws again (if the lobby's drew over it), else the look
        /// goes off.
        internal static void LobbyTurnedOff()
        {
            bool drew = users == 0 || lobbyOver;
            lobbyOver = false;
            if (users == 0)
                TurnOffGlobals();
            else if (drew)
                WriteGlobals();
        }

        /// No look: the world shaders draw the colour as it is.
        static void TurnOffGlobals()
        {
            Shader.SetGlobalFloat(LookOnId, 0f);
            Shader.SetGlobalVector(FogParamsId, Vector4.zero);
            Shader.SetGlobalVector(FogColorId, Vector4.zero);           // [sp-lineup] (w: no exponential fog)
            Shader.SetGlobalVector(LobbyLook.OwnLightId, Vector4.zero); // [sp-lineup]
        }

        /// What of the look follows the level.
        static void SetPasses()
        {
            Shader.SetGlobalVector(PassesId, new Vector4(SunHasItsOwnPass(Level) ? 1f : 0f, BufferClips(Level) ? 1f : 0f, 0f, 0f));
            Shader.SetGlobalFloat(LowId, !SunHasItsOwnPass(Level) && BufferClips(Level) ? 1f : 0f);
            Shader.SetGlobalFloat(SlantMipId, SLANT_MIP[Level]);
            float sky = SkyStrength(Level);
            Shader.SetGlobalVector(AmbientHorizonId, AMBIENT_HORIZON * sky);
            Shader.SetGlobalVector(AmbientBelowId, AMBIENT_BELOW_1 * sky);
            Shader.SetGlobalVector(AmbientBelow2Id, AMBIENT_BELOW_2 * sky);
            Shader.SetGlobalVector(AmbientAboveId, AMBIENT_ABOVE_1 * sky);
            Shader.SetGlobalVector(AmbientAbove2Id, AMBIENT_ABOVE_2 * sky);
        }

        /// Undoes one Apply (MapBuilder.Dispose); the last one turns the look off and gives the scene BindScene last changed
        /// its own skybox and fog back, while it is still the active one (RenderSettings are the active scene's): a map
        /// can be disposed after the next scene is in (the shader warm-up's outlives the boot screen; a map dies with its
        /// scene as the next one loads), and that next scene's own skybox and fog stay as they are.
        public static void Clear()
        {
            if (users == 0 || --users > 0)
                return;
            // [sp-lineup] the lobby's look, still on, draws again
            if (LobbyLook.IsOn)
            {
                if (!lobbyOver)
                    LobbyWrites();
                lobbyOver = false;
            }
            else
            {
                TurnOffGlobals();
            }
            if (sceneBound && SceneManager.GetActiveScene() == lookScene)
            {
                if (RenderSettings.skybox == skyMaterial)
                    RenderSettings.skybox = previousSkybox;
                RenderSettings.fog = previousFog;
            }
            sceneBound = false;
            lookScene = default;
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
