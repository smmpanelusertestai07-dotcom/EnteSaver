// The short way to the same picture, for phones whose graphics chip has little to give. The long way is Godot's own maths step by
// step (WorldLook.hlsl, WorldLighting.hlsl): right, but with seven powers and more for every pixel of the screen. Here its curves
// are drawn as one fraction each, fitted to the long way and held to it in numbers (WorldShortTests).
//  - The last step (Glow.shader's Finish): the tone, the contrast and the way back to linear light of the finished 3D picture.
//  - The interface laid over it (UiComposite.shader, UiCompositor): the way back to linear light of its colours.
// ONE SWITCH: On. False, and all of it is drawn the long way, as before.
using UnityEngine;

namespace WolfArena.Game.World
{
    public static class WorldShort
    {
        /// The switch: false draws everything the long way (the picture the short way is measured against).
        public static bool On = true;

        // ---- the last step: WorldPost (WorldLook.hlsl) without its saturation, as (a e^2 + b e + c) / (d e^2 + f e + 1) of the 3D
        // buffer's value e. One set of numbers for each look: a white point, a contrast and a brightness of its own.
        /// The map's (white 6, contrast 1.06): xyz a, b, c, w d; and f.
        public static readonly Vector4 HALL = new Vector4(1.62127f, 0.943646f, -0.0565193f, 1.64247f);
        public const float HALL_F = 0.294385f;
        /// The lobby's (white 4, contrast 1.1).
        public static readonly Vector4 LOBBY = new Vector4(1.66937f, 0.981466f, -0.0750388f, 1.64437f);
        public const float LOBBY_F = 0.258715f;

        /// The global shader values: _WorldShortA the numbers, _WorldShortB x: f, y: adjustment_saturation.
        public static readonly int ToneAId = Shader.PropertyToID("_WorldShortA");
        public static readonly int ToneBId = Shader.PropertyToID("_WorldShortB");

        /// A look's numbers for the last step, set where its tone is (MapLook, LobbyLook).
        internal static void WriteTone(Vector4 numbers, float f, float saturation)
        {
            Shader.SetGlobalVector(ToneAId, numbers);
            Shader.SetGlobalVector(ToneBId, new Vector4(f, saturation, 0f, 0f));
        }

        // ---------------------------------------------------------------- the maths (the shaders' twin)

        /// WorldLook.hlsl WorldShortTone: what the post pass makes of a value of the 3D buffer, as sRGB 0..1.
        public static Vector3 Tone(Vector3 buffer, Vector4 numbers, float f, float saturation)
        {
            Vector3 c = new Vector3(Curve(buffer.x, numbers, f), Curve(buffer.y, numbers, f), Curve(buffer.z, numbers, f));
            Vector3 mean = Vector3.one * ((c.x + c.y + c.z) * 0.333333f);
            c = mean + (c - mean) * saturation;
            return new Vector3(Mathf.Clamp01(c.x), Mathf.Clamp01(c.y), Mathf.Clamp01(c.z));
        }

        static float Curve(float e, Vector4 n, float f) => (e * (e * n.x + n.y) + n.z) / (e * (e * n.w + f) + 1f);

        /// ShortCurve.hlsl WorldShortLinear: an sRGB number as linear light.
        public static float Linear(float c) =>
            (c * (c * (c * 1.88127f + 0.353982f) + 0.0602043f) + 0.000119394f) / (c * 1.30365f + 1f);
    }
}
