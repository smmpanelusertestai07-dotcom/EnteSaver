// CHEEL, "the kite over the yard" (LookFx.cs): he watches the sky from the water tank, and a kite, the bird, watches him. It
// glides past behind his head, its shadow crosses his body and the plate, the sun comes back behind him and lights the cream
// edges of his poncho from the hem up, and three of the bird's feathers turn down beside him and stay on the plate for a
// moment. Afterwards one feather comes down every few seconds.
using UnityEngine;
using WolfArena.Core.Rules.Character;

namespace WolfArena.Game.World
{
    public sealed class LookFxKite : LookShow
    {
        /// <summary>The bird's shadow: when it comes, and how long it needs (s).</summary>
        public const float BIRD_AT = 0.15f, BIRD_S = 1.05f;

        /// <summary>The feathers of the rest: one in so many seconds, and how long one falls.</summary>
        public const float EVERY_S = 6f, FALL_S = 3.4f;

        const float FROM_Y = 2.15f;         // (just over the picture's upper edge)
        const float LONG = 0.27f;           // a feather's cell (m)
        const float FLAT = 0.24f;           // how wide a feather on the plate is seen, of its width
        const float LIES_S = 0.5f, GOES_S = 0.6f;

        // the entrance's three: when each starts, how long it falls, where (right as seen, towards the camera), its first swing
        static readonly float[] Start = { 0.62f, 0.8f, 1.02f }, Fall = { 1.75f, 1.65f, 1.7f };
        static readonly Vector2[] Where = { new Vector2(-0.66f, 0.16f), new Vector2(0.7f, 0.02f), new Vector2(0.52f, 0.34f) };
        static readonly float[] Swing = { 0.6f, 3.4f, 1.9f };

        static Color Cream => Of(Looks.LAMP_WHITE);

        public override Color Plate => Cream;

        public override void Draw(LookFrame f, float t)
        {
            Bird(f, (t - BIRD_AT) / BIRD_S);
            float sun = Ease(0.55f, 0.95f, t);
            f.Plate = 0.35f * Ease(0f, 0.3f, t) + 0.65f * sun + 0.35f * Hill(0.6f, 0.95f, 1.2f, 2.2f, t);
            f.Back = 1f - 0.35f * Hill(0.1f, 0.4f, 0.5f, 0.8f, t) + 1.5f * Hill(0.55f, 0.9f, 1.15f, 2.2f, t);
            f.Glow = 1f + 0.9f * Hill(0.6f, 1f, 1.2f, 2.3f, t);
            f.GlowReach = 0.6f + 1.6f * Ease(0.55f, 1.25f, t);     // (from the ground up: the hem is at 1.0 m, the hood at 1.75)
            f.GlowSoft = 0.35f;
            if (t < 0.55f)
                f.Glow = 0f;
            for (int i = 0; i < Start.Length; i++)
                Feather(f, t - Start[i], Fall[i], Where[i], Swing[i]);
            if (t < LookFx.REST_S)
                return;
            float now = t - LookFx.REST_S - 0.8f;
            int n = Mathf.FloorToInt(now / EVERY_S);
            if (n < 0)
                return;
            float side = (n & 1) == 0 ? -1f : 1f;
            Feather(f, now - n * EVERY_S, FALL_S, new Vector2(side * (0.55f + 0.25f * Chance(n)), 0.3f * Chance(n + 50)), 6f * Chance(n + 90));
        }

        // the shadow of the bird: over the plate and over whatever of him stands there, from his right to his left
        static void Bird(LookFrame f, float way)
        {
            if (way <= 0f || way >= 1f)
                return;
            float dark = Hill(0f, 0.2f, 0.75f, 1f, way), turn = -1.15f + 0.25f * way;
            f.Put(LookPicture.Kite, new Vector3(-1.15f + 2.3f * way, 1.52f + 0.3f * Mathf.Sin(1.9f * way), -0.75f), new Vector2(0.52f, 0.52f),
                -1.3f + 0.35f * way, new Color(0f, 0f, 0f, 0.82f * Hill(0f, 0.12f, 0.88f, 1f, way)), 1f, 1f);
            f.Lay(LookPicture.Kite, new Vector3(-1.05f + 2.1f * way, 0.014f, 0.5f - 0.35f * way), new Vector2(0.72f, 0.72f), turn,
                new Color(0f, 0f, 0f, 0.55f * dark), 1f, 1f);
            f.ShadowAt = new Vector3(-0.78f + 1.56f * way, 1.12f - 0.12f * way, -0.5f);
            f.ShadowSize = 0.72f;
            f.ShadowTurn = turn;
            f.Shadow = 0.6f * dark;
        }

        // one feather, `t` seconds after it let go: it swings down to the plate, turning on its long axis, lies there and goes
        static void Feather(LookFrame f, float t, float fall, Vector2 where, float swing)
        {
            if (t <= 0f || t >= fall + LIES_S + GOES_S)
                return;
            float u = Mathf.Min(t / fall, 1f), s = swing + t * 5.2f, down = Ease(0.86f, 1f, u);
            float side = Mathf.Sign(where.x);
            float x = where.x + 0.085f * Mathf.Sin(s) * (1f - down), y = Mathf.Lerp(FROM_Y, 0.02f, u + 0.012f * Mathf.Sin(2f * s) * (1f - u));
            float turn = Mathf.Lerp(0.75f * Mathf.Cos(s) - side * 0.35f, side * 1.45f, down);
            float wide = Mathf.Lerp(0.45f + 0.55f * Mathf.Abs(Mathf.Cos(0.5f * s + 0.4f)), FLAT, down);
            float there = Ease(0f, 0.06f, u) * (1f - Ease(fall + LIES_S, fall + LIES_S + GOES_S, t));
            float near = Ease(0.55f, 1f, u);
            f.Lay(LookPicture.Smoke, new Vector3(x, 0.013f, where.y), new Vector2(0.34f, 0.3f), 0f, new Color(0f, 0f, 0f, 0.42f * near * there), 1f, 1f);
            f.Put(LookPicture.Feather, new Vector3(x, y, where.y), new Vector2(LONG * wide, LONG), turn, With(Cream, there), 0.94f, 1f);
        }
    }
}
