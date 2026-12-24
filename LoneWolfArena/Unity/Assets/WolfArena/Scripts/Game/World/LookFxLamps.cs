// JUGNU, "the light comes back" (LookFx.cs): she climbs the power poles after the flood. The hall goes darker, the two lamps on
// her chest come on, go out and stay on, their light runs along the reflecting strips of her harness to her hands and boots, the
// hall is light again, and fireflies rise and go round her. Afterwards a few of them stay.
using UnityEngine;
using WolfArena.Core.Rules.Character;

namespace WolfArena.Game.World
{
    public sealed class LookFxLamps : LookShow
    {
        /// <summary>The lamps: they come on, go out, and stay on (s); then their light runs out until RUNS_TO.</summary>
        public const float ON_AT = 0.26f, OFF_AT = 0.42f, STAY_AT = 0.7f, RUNS_TO = 1.35f;

        /// <summary>How much of the hall's light goes for a second, so that hers is seen.</summary>
        public const float DARK = 0.4f;

        /// <summary>The fireflies of the entrance and of the rest, and how long one goes round her in each (s).</summary>
        public const int FLIES = 9, FEW = 5;
        public const float ROUND_S = 2.4f, SLOW_S = 7.2f;

        /// <summary>The lamps' height on her (m): the light starts there.</summary>
        public const float LAMPS_Y = 1.37f;

        static Color Marigold => Of(Looks.MARIGOLD);

        public override Color Plate => Marigold;

        public override void Draw(LookFrame f, float t)
        {
            float runs = Ease(STAY_AT + 0.1f, RUNS_TO, t);
            f.Hall = 1f - DARK * Hill(0f, 0.22f, 1.1f, 1.8f, t);
            f.Glow = Hill(ON_AT, ON_AT + 0.05f, OFF_AT - 0.03f, OFF_AT + 0.04f, t) * 1.3f
                + Ease(STAY_AT, STAY_AT + 0.08f, t) * (1f + 0.5f * (1f - Ease(1.4f, 2.4f, t)));
            f.GlowFrom = LAMPS_Y;
            f.GlowReach = 0.055f + 1.5f * runs;
            f.GlowSoft = 0.03f + 0.12f * runs;
            f.Back = 1f - 0.5f * Hill(0f, 0.25f, 0.7f, 1.4f, t);
            f.Plate = 0.15f * Ease(0f, 0.3f, t) + 0.85f * Ease(1.1f, 1.7f, t) + 0.35f * Hill(1.1f, 1.45f, 1.6f, 2.4f, t);

            // the way round goes on where the entrance leaves it: fast, then slower and slower
            float round = t < 2.4f ? t / ROUND_S : 1f + (t - 2.4f) / SLOW_S + 0.35f * (1f - Mathf.Exp(-(t - 2.4f) * 1.2f));
            for (int i = 0; i < FLIES; i++)
            {
                float born = 0.75f + 0.09f * i, stays = i < FEW ? 1f : 1f - Ease(2.4f, 3.6f, t);
                float there = Ease(born, born + 0.35f, t) * stays;
                if (there <= 0f)
                    continue;
                float a = Chance(i + 11), b = Chance(i + 23), way = 2f * Mathf.PI * ((i + 0.6f * a) / FLIES + round * (0.85f + 0.3f * b));
                float far = 0.56f + 0.2f * a, high = 0.3f + 0.98f * ((i * 4 % FLIES) / (float)(FLIES - 1));
                float up = Ease(born, born + 0.9f, t);
                var at = new Vector3(far * Mathf.Cos(way), Mathf.Lerp(0.05f, high, up) + 0.05f * Mathf.Sin(t * (1.1f + b) + 6f * a), 0.62f * far * Mathf.Sin(way));
                // (each breathes by itself, slower than once a second, and none goes out)
                float breath = 0.72f + 0.28f * Mathf.Sin(t * (2.2f + 1.2f * a) + 9f * b);
                f.Put(LookPicture.Fly, at, Vector2.one * (0.13f + 0.05f * b), 0f, With(Marigold, there), 1.7f * breath);
            }
        }
    }
}
