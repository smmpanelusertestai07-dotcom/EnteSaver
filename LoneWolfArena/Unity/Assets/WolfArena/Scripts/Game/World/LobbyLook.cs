// sp-lineup lane (F05): scripts/lobby.gd _build_stage's WorldEnvironment (StageEnv) as the world shaders draw it, the
// lobby's twin of MapLook (the map's environment). WorldLook.hlsl and WorldLighting.hlsl draw Godot's look inside each
// world shader (the floor, the podium, the yard, the hero, the sky, the aura) from global shader values; this class sets
// the lobby's (Core.Rules LobbyLookRules holds them): the Filmic tone map (exposure 0.95, white 4), the adjustment
// (contrast 1.1, saturation 1.18), the exponential fog (fog_light_color (0.86, 0.58, 0.5) at density 0.0045; not on the
// sky: fog_sky_affect 0; nor on the surfaces with disable_fog: MapMaterialDef.DisableFog), the ambient colour (the same
// from every side: ambient_light_source COLOR) and the lights' light_specular (Godot's default 0.5). How the stage's lamps
// and its sky light the surfaces is StageLight.cs's and WorldStage.hlsl's.
// _apply_quality's part (SetLevel): without its glow (LOW) the 3D buffer is 8-bit and clips at 1.0; from MEDIUM up the
// key light casts its shadow, and Godot's Compatibility renderer draws a light that casts shadows in an additive pass of
// its own, whose light it encodes apart from the rest (much brighter than the same light in the base pass: a 0.15 base
// with a 0.4 key shows 0.91 for 0.76). _WorldOwnLight tells the shaders where that light is: WorldLit finds it among the
// object's lights by its position and hands its light on where WorldOutputLit puts such a pass (the map's sun when it
// casts shadows; the lobby's sun casts none, so it stays in the base pass).
// The lobby's look and a map's share the global values: whichever turned on last draws, and when it turns off the
// other one, still on, draws again (MapLook.LobbyTurnedOn / LobbyTurnedOff: the shader warm-up's map can outlive the
// boot screen into the lobby, and an arena's map can be built before the lobby's scene has gone).
// The glow (glow_intensity 0.55, glow_bloom 0.06, glow_hdr_threshold 1.0 from MEDIUM up) is GlowPass.cs, which asks here
// whether the lobby's look draws and on which level. _apply_quality's MSAA steps are LobbyEntry's (GraphicsLevels.Msaa).
// Ported from the Godot Engine (fog_process's exponential fog and the additive light passes: drivers/gles3/shaders/
// scene.glsl; the post pass's order and adjustments: drivers/gles3/shaders/effects/post.glsl), MIT: Copyright (c)
// 2014-present Godot Engine contributors (see AUTHORS.md); Copyright (c) 2007-2014 Juan Linietsky, Ariel Manzur. The
// notice ships with the game (Assets/WolfArena/Licences.txt, "Godot Engine").
using UnityEngine;
using WolfArena.Core.Rules;

namespace WolfArena.Game.World
{
    public static class LobbyLook
    {
        /// The global shader value of the light Godot draws in a pass of its own (WorldLighting.hlsl _WorldOwnLight: xyz
        /// its position, w 1 while it has that pass, 0 for none).
        public static readonly int OwnLightId = Shader.PropertyToID("_WorldOwnLight");

        static int users;

        /// Whether the lobby's look is on (a lobby stage is built and not disposed).
        public static bool IsOn => users > 0;

        /// The graphics level 0..3 (LOW..EXTREME) the look draws (SetLevel).
        public static int Level { get; private set; } = 1;

        /// Where the key light is (Unity's world space): the light with a pass of its own from MEDIUM up.
        public static Vector3 KeyLight { get; private set; }

        /// The ambient light (linear: ambient_light_color made linear, times its energy), the same from every side.
        public static Color Ambient { get; private set; }

        /// How much of its light the hall has now (1: all of it): an outfit's entrance darkens it for a moment (LookFx.cs).
        public static float Hall { get; private set; } = 1f;

        /// The hall's light, everything the lobby draws with it; the same share again changes nothing.
        public static void SetHall(float share)
        {
            share = Mathf.Clamp(share, 0.1f, 1f);
            if (share == Hall)
                return;
            Hall = share;
            if (MapLook.LobbyDraws)
                WriteTone();
        }

        /// Turns the lobby's look on (LobbyStage.Build): `level` the graphics level, `keyLight` the key light's position,
        /// `ambient` the environment's ambient light (linear). It draws over a map's look that is on (MapLook). Each
        /// Apply is undone by one Clear; the look stays on while any lobby stage is not disposed (the last Apply's values).
        public static void Apply(int level, Vector3 keyLight, Color ambient)
        {
            Level = LobbyLookRules.Level(level);
            KeyLight = keyLight;
            Ambient = ambient;
            users++;
            MapLook.LobbyTurnedOn();
        }

        /// lobby.gd _apply_quality's part of the look: the 8-bit buffer on LOW, the key light's own pass from MEDIUM up.
        public static void SetLevel(int level)
        {
            Level = LobbyLookRules.Level(level);
            if (MapLook.LobbyDraws)
                Write();
        }

        /// Undoes one Apply (LobbyStage.Dispose); the last one turns the lobby's look off: a map's look still on draws
        /// again, else no look. A Clear with none on changes nothing.
        public static void Clear()
        {
            if (users == 0 || --users > 0)
                return;
            Hall = 1f;
            MapLook.LobbyTurnedOff();
        }

        /// The lobby's global shader values (MapLook calls it when the lobby's look draws again).
        internal static void Write()
        {
            Vector3 fog = FogColor;
            Shader.SetGlobalVector(MapLook.FogColorId, new Vector4(fog.x, fog.y, fog.z, LobbyLookRules.FOG_DENSITY));
            Shader.SetGlobalVector(MapLook.FogParamsId, Vector4.zero);       // (the depth fog's, unused by the exponential)
            WriteTone();
            Shader.SetGlobalVector(MapLook.AdjustId, new Vector4(LobbyLookRules.ADJUSTMENT_CONTRAST,
                LobbyLookRules.ADJUSTMENT_SATURATION, 0f, 0f));
            WorldShort.WriteTone(WorldShort.LOBBY, WorldShort.LOBBY_F, LobbyLookRules.ADJUSTMENT_SATURATION);
            Shader.SetGlobalVector(MapLook.AmbientHorizonId, new Vector4(Ambient.r, Ambient.g, Ambient.b, 0f));
            Shader.SetGlobalVector(MapLook.AmbientBelowId, Vector4.zero);
            Shader.SetGlobalVector(MapLook.AmbientBelow2Id, Vector4.zero);
            Shader.SetGlobalVector(MapLook.AmbientAboveId, Vector4.zero);
            Shader.SetGlobalVector(MapLook.AmbientAbove2Id, Vector4.zero);
            Shader.SetGlobalFloat(MapLook.FillSpecularId, LobbyLookRules.LIGHT_SPECULAR);
            bool own = LobbyLookRules.KeyHasItsOwnPass(Level);
            Shader.SetGlobalVector(MapLook.PassesId, new Vector4(own ? 1f : 0f, LobbyLookRules.BufferClips(Level) ? 1f : 0f, 0f, 0f));
            Shader.SetGlobalVector(OwnLightId, own ? new Vector4(KeyLight.x, KeyLight.y, KeyLight.z, 1f) : Vector4.zero);
            Shader.SetGlobalFloat(MapLook.LookOnId, 1f);
            StageLight.Write();
        }

        // the tone map's numbers; the hall's share of its light goes into the exposure
        static void WriteTone() => Shader.SetGlobalVector(MapLook.ToneId, new Vector4(LobbyLookRules.TONEMAP_EXPOSURE * Hall,
            1f / MapLook.Filmic(LobbyLookRules.TONEMAP_WHITE), LobbyLookRules.ADJUSTMENT_BRIGHTNESS, 0f));

        // ---------------------------------------------------------------- the maths (WorldLook.hlsl's twin, the lobby's values)

        /// The fog's colour, linear: fog_light_color made linear (Godot's Color.srgb_to_linear), times fog_light_energy.
        public static Vector3 FogColor => new Vector3(MapLook.SrgbToLinearExact(LobbyLookRules.FOG_R),
            MapLook.SrgbToLinearExact(LobbyLookRules.FOG_G), MapLook.SrgbToLinearExact(LobbyLookRules.FOG_B))
            * LobbyLookRules.FOG_LIGHT_ENERGY;

        /// The scene shader's write into the 3D buffer: the exposure, then linear_to_srgb (kept above 1.0: the glow).
        public static Vector3 Encode(Vector3 linear) => new Vector3(Enc(linear.x), Enc(linear.y), Enc(linear.z));

        static float Enc(float v) => MapLook.LinearToSrgb(Mathf.Max(v * LobbyLookRules.TONEMAP_EXPOSURE, 0f));

        /// The post pass on a value of the 3D buffer, as sRGB 0..1: srgb_to_linear, the Filmic tone map over the white
        /// point, the brightness, linear_to_srgb, the contrast, the saturation.
        public static Vector3 Post(Vector3 buffer)
        {
            float white = 1f / MapLook.Filmic(LobbyLookRules.TONEMAP_WHITE);
            var c = new Vector3(Tone(buffer.x, white), Tone(buffer.y, white), Tone(buffer.z, white));
            c = new Vector3(Contrast(c.x), Contrast(c.y), Contrast(c.z));
            float mean = (c.x + c.y + c.z) * (1f / 3f);
            return new Vector3(Saturate(mean, c.x), Saturate(mean, c.y), Saturate(mean, c.z));
        }

        static float Tone(float e, float white) => MapLook.LinearToSrgb(Mathf.Max(
            MapLook.Filmic(MapLook.SrgbToLinear(Mathf.Max(e, 0f))) * white * LobbyLookRules.ADJUSTMENT_BRIGHTNESS, 0f));

        static float Contrast(float c) => 0.5f + (c - 0.5f) * LobbyLookRules.ADJUSTMENT_CONTRAST;

        static float Saturate(float mean, float c) => Mathf.Clamp01(mean + (c - mean) * LobbyLookRules.ADJUSTMENT_SATURATION);

        /// The 3D buffer's value of an opaque fragment `distance` metres from the camera at the graphics level `level`
        /// (WorldLook.hlsl WorldBuffer): baseLight its colour with the base pass's light (the ambient, the sun, the rims,
        /// the fill, the face light, the emission), keyLight the key light's.
        public static Vector3 Buffer(Vector3 baseLight, Vector3 keyLight, float distance, int level)
        {
            float amount = LobbyLookRules.FogAmount(distance);
            Vector3 e = LobbyLookRules.KeyHasItsOwnPass(level)
                ? Encode(Vector3.Lerp(baseLight, FogColor, amount)) + Encode(keyLight * (1f - amount))
                : Encode(Vector3.Lerp(baseLight + keyLight, FogColor, amount));
            return LobbyLookRules.BufferClips(level) ? Vector3.Min(e, Vector3.one) : e;
        }

        /// The frame's colour (sRGB 0..1) of that fragment: Post(Buffer(...)).
        public static Vector3 Display(Vector3 baseLight, Vector3 keyLight, float distance, int level) =>
            Post(Buffer(baseLight, keyLight, distance, level));
    }
}
