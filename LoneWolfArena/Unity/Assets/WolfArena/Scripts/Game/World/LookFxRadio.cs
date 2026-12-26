// KOEL, "on air" (LookFx.cs): she reads the flood warnings on the radio. It rains round her, but not on her; the small lamp of
// the radio at her belt comes on, and three thin rings go out from her headset, one after the other. Afterwards the lamp stays
// lit, a little rain goes on, and one ring goes out every few seconds.
using UnityEngine;
using WolfArena.Core.Rules.Character;

namespace WolfArena.Game.World
{
    public sealed class LookFxRadio : LookShow
    {
        /// <summary>The lamp, the first ring of three, the time between them, and how long a ring goes out (s).</summary>
        public const float LAMP_AT = 0.35f, RINGS_AT = 0.7f, APART_S = 0.4f, RING_S = 0.9f;

        /// <summary>The rest: one ring in so many seconds.</summary>
        public const float EVERY_S = 5f;

        /// <summary>The lines of rain alive at once: in the entrance, and at rest.</summary>
        public const int RAIN = 13, THIN_RAIN = 6;

        const float Dry = 0.62f, Falls_S = 0.42f, Splash_S = 0.36f, FROM_Y = 2.25f;

        static Color Cream => Of(Looks.LAMP_WHITE);

        public override Color Plate => Cream;

        public override void Draw(LookFrame f, float t)
        {
            float on = Ease(LAMP_AT, LAMP_AT + 0.08f, t);
            f.Glow = on * (1f + 0.8f * Hill(LAMP_AT, LAMP_AT + 0.1f, 1.2f, 2.2f, t));
            f.Plate = 0.25f * Ease(0f, 0.3f, t) + 0.75f * Ease(RINGS_AT, 1.5f, t) + 0.2f * Hill(RINGS_AT, 1.2f, 1.6f, 2.4f, t);
            f.Back = 1f - 0.25f * Hill(0f, 0.3f, 0.7f, 1.5f, t);
            f.Hall = 1f - 0.12f * Hill(0f, 0.35f, 1.4f, 2.3f, t);

            // the rings go out behind her head: her face stays free
            Vector3 set = f.Head + new Vector3(0f, 0.02f, 0f);
            set.z = Mathf.Min(set.z, 0f) - 0.16f;
            for (int i = 0; i < 3; i++)
                Ring(f, set, (t - RINGS_AT - APART_S * i) / RING_S, 1f);
            if (t >= LookFx.REST_S)
                Ring(f, set, (t - LookFx.REST_S + 4f) % EVERY_S / (1.4f * RING_S), 0.75f);

            int all = t < LookFx.ENTRANCE_S ? RAIN : THIN_RAIN;
            float strong = Ease(0f, 0.3f, t);
            for (int i = 0; i < all; i++)
            {
                float last = i < THIN_RAIN ? 1f : 1f - Ease(1.9f, 2.4f, t);
                Rain(f, t, i, strong * last);
            }
        }

        static void Ring(LookFrame f, Vector3 at, float u, float there)
        {
            if (u <= 0f || u >= 1f)
                return;
            float far = 1f - (1f - u) * (1f - u);
            f.Ring(at, 0.2f + 0.9f * far, 0.022f + 0.02f * u, false, With(Cream, there * Hill(0f, 0.08f, 0.35f, 1f, u)), 1.15f);
        }

        // one line of rain again and again, each time at another place round her, and the small ring where it ends
        static void Rain(LookFrame f, float t, int i, float there)
        {
            const float Round = Falls_S + Splash_S;
            float s = t + Round * Chance(i + 300);
            int n = Mathf.FloorToInt(s / Round);
            s -= n * Round;
            float way = 2f * Mathf.PI * Chance(n * 37 + i), far = Dry + 0.42f * Chance(n * 53 + i + 7);
            float x = far * Mathf.Cos(way), z = 0.75f * far * Mathf.Sin(way);
            if (z > 0f && Mathf.Abs(x) < 0.5f)
                x = (x < 0f ? -1f : 1f) * (0.5f + 0.3f * Mathf.Abs(x));      // (in front of her it falls at her sides)
            if (s < Falls_S)
            {
                float y = Mathf.Lerp(FROM_Y, 0.17f, s / Falls_S);
                f.Put(LookPicture.Rain, new Vector3(x, y, z), new Vector2(0.12f, 0.34f), 0f, With(Cream, 0.55f * there), 0.95f);
                return;
            }
            float u = (s - Falls_S) / Splash_S;
            f.Lay(LookPicture.Ring, new Vector3(x, 0.014f, z), Vector2.one * (0.05f + 0.17f * u), 0f, With(Cream, 0.6f * there * (1f - u)), 1f);
        }
    }
}
