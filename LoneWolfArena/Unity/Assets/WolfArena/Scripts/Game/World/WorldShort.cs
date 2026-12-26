// The short way to the same picture, for phones whose graphics chip has little to give. The long way is Godot's own maths step by
// step (WorldLook.hlsl, WorldLighting.hlsl): right, but with seven powers and more for every pixel of the screen. Here its curves
// are drawn as one fraction each, fitted to the long way and held to it in numbers (WorldShortTests).
//  - The last step (Glow.shader's Finish): the tone, the contrast and the way back to linear light of the finished 3D picture.
//  - The interface laid over it (UiComposite.shader, UiCompositor): the way back to linear light of its colours.
//  - The match's own surfaces on LOW, MEDIUM and HIGH (the world shaders' variants _WORLD_LOW, _WORLD_MEDIUM and _WORLD_HIGH:
//    WorldLighting.hlsl WorldShortLit, WorldLook.hlsl WorldShortOut): a program for each level, with the light that level shows. What
//    they leave out: the lamps (these levels have none: ArenaLookRules.Lamps; the results' hero, who has some, is drawn the long
//    way: StageLight.Follow), and on LOW and MEDIUM the sun's highlight and the fighters' weak white rim. The fill light is two
//    numbers there, and the light itself off (MapBuilder.ApplyQuality).
// ONE SWITCH: On. False, and all of it is drawn the long way, as before.
using UnityEngine;

namespace WolfArena.Game.World
{
    public static class WorldShort
    {
        /// The switch: false draws everything the long way (the picture the short way is measured against).
        public static bool On = true;

        // ---- the levels' own programs
        /// The world shaders' variants, by graphics level. StageLight.Follow turns one on for each camera; a level beyond has none.
        public static readonly string[] KEYWORDS = { "_WORLD_LOW", "_WORLD_MEDIUM", "_WORLD_HIGH" };

        /// Whether a map is drawn with a short program at a graphics level.
        public static bool Draws(int level) => On && level >= 0 && level < KEYWORDS.Length;

        /// The fill light as the short programs have it: xyz the way towards it; rgb its colour x strength, as URP hands it on.
        public static readonly int FillDirId = Shader.PropertyToID("_WorldFillDir");
        public static readonly int FillLightId = Shader.PropertyToID("_WorldFillLight");

        /// The map's fill light (MapBuilder.BuildEnvironment), as numbers.
        internal static void SetFill(Light fill)
        {
            Vector3 to = -fill.transform.forward;
            Shader.SetGlobalVector(FillDirId, new Vector4(to.x, to.y, to.z, 0f));
            Color c = fill.color.linear * fill.intensity;
            Shader.SetGlobalVector(FillLightId, new Vector4(c.r, c.g, c.b, 0f));
        }

        // ---- the last step: WorldPost (WorldLook.hlsl) without its saturation, as (a e^2 + b e + c) / (d e^2 + f e + 1) of the 3D
        // buffer's value e. One set of numbers for each look: a white point, a contrast and a brightness of its own.
        /// The map's (white 6, contrast 1.06, a depth of 1.2: MapStyle.Depth): xyz a, b, c, w d; and f. Never less than nothing, as
        /// the long way's power has it.
        public static readonly Vector4 HALL = new Vector4(2.4188f, 0.37443f, -0.029497f, 2.1146f);
        public const float HALL_F = 0.03933f, HALL_LEAST = 0f;
        /// The lobby's (white 4, contrast 1.1).
        public static readonly Vector4 LOBBY = new Vector4(1.66937f, 0.981466f, -0.0750388f, 1.64437f);
        public const float LOBBY_F = 0.258715f;

        /// The global shader values: _WorldShortA the numbers, _WorldShortB x: f, y: adjustment_saturation, z: the least the fraction
        /// gives before the saturation (NO_LEAST: the lobby's goes under nothing, as the Godot game's contrast does).
        public static readonly int ToneAId = Shader.PropertyToID("_WorldShortA");
        public static readonly int ToneBId = Shader.PropertyToID("_WorldShortB");

        public const float NO_LEAST = -1f;

        /// A look's numbers for the last step, set where its tone is (MapLook, LobbyLook).
        internal static void WriteTone(Vector4 numbers, float f, float saturation, float least = NO_LEAST)
        {
            Shader.SetGlobalVector(ToneAId, numbers);
            Shader.SetGlobalVector(ToneBId, new Vector4(f, saturation, least, 0f));
        }

        // ---------------------------------------------------------------- the maths (the shaders' twin)

        /// WorldLook.hlsl WorldShortTone: what the post pass makes of a value of the 3D buffer, as sRGB 0..1.
        public static Vector3 Tone(Vector3 buffer, Vector4 numbers, float f, float saturation, float least = NO_LEAST)
        {
            Vector3 c = new Vector3(Curve(buffer.x, numbers, f), Curve(buffer.y, numbers, f), Curve(buffer.z, numbers, f));
            c = Vector3.Max(c, Vector3.one * least);
            Vector3 mean = Vector3.one * ((c.x + c.y + c.z) * 0.333333f);
            c = mean + (c - mean) * saturation;
            return new Vector3(Mathf.Clamp01(c.x), Mathf.Clamp01(c.y), Mathf.Clamp01(c.z));
        }

        static float Curve(float e, Vector4 n, float f) => (e * (e * n.x + n.y) + n.z) / (e * (e * n.w + f) + 1f);

        /// WorldLook.hlsl WorldShortEncode: a linear colour as a value of the 3D buffer (MapLook.Encode).
        public static Vector3 Encode(Vector3 linear) => new Vector3(Enc(linear.x), Enc(linear.y), Enc(linear.z));

        static float Enc(float x)
        {
            x = Mathf.Max(x, 0f);
            float s = Mathf.Sqrt(x);
            return Mathf.Max((x * 3.33885f + s * 1.42982f - 0.041466f) / (x * 0.215418f + s * 3.51005f + 1f), 0f);
        }

        /// Character.shader CharacterEdge of a short program: how much of the edge light a surface has that is `e` from facing the
        /// camera (0 it does, 1 its very edge), `away` 0 near .. 1 far: pow(e, lerp(3, 1.2, away)).
        public static float EdgeRim(float e, float away) => e * Mathf.Lerp(e * e, 0.62f + 0.38f * e, away);

        /// WorldLighting.hlsl WorldShortShine: the sun's highlight as a factor of a surface's reflectance, for unit vectors (`toSun`,
        /// `toCamera`) and Godot's roughness: URP's DirectBRDFSpecular, whose half vector here keeps its length.
        public static float Shine(Vector3 normal, Vector3 toSun, Vector3 toCamera, float roughness)
        {
            float r = Mathf.Max(roughness * roughness, 0.0078125f);
            Vector3 h = toSun + toCamera, off = Vector3.Cross(normal, h);
            float both = Vector3.Dot(h, h), on = r * Mathf.Max(Vector3.Dot(normal, h), 0f);
            float k = r * both / Mathf.Max(Vector3.Dot(off, off) + on * on, 0.0001f);
            return Mathf.Min(k * k / ((4f * r + 2f) * Mathf.Max(0.1f, 0.25f * both)), 1000f);
        }

        /// ShortCurve.hlsl WorldShortLinear: an sRGB number as linear light.
        public static float Linear(float c) =>
            (c * (c * (c * 1.88127f + 0.353982f) + 0.0602043f) + 0.000119394f) / (c * 1.30365f + 1f);
    }
}
