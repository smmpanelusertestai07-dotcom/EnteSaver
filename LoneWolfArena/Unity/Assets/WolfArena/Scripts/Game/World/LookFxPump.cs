// GARAJ, "the pump starts" (LookFx.cs): he keeps the last water pump of the town running. One hit with the wrench, its sparks fall
// on the plate and jump once, the water runs out over the plate to its edge, and the wet climbs his overalls from the boots to
// the belt. Afterwards a drop falls from the wrench every few seconds, and the wet runs up the cloth again (the bands of his
// light: Looks, LookGlow).
using UnityEngine;
using WolfArena.Core.Rules.Character;

namespace WolfArena.Game.World
{
    public sealed class LookFxPump : LookShow
    {
        /// <summary>The hit, the water, and the wet that climbs him (s).</summary>
        public const float HIT_AT = 0.3f, WATER_AT = 0.8f, WATER_S = 0.95f, WET_AT = 1f, WET_S = 0.85f;

        /// <summary>The rest: a drop in so many seconds.</summary>
        public const float EVERY_S = 5f;

        public const int SPARKS = 14;
        const float Gravity = 9.8f, Bounce = 0.38f, Drops_S = 0.42f;

        // the wrench in his belt, from his hips' middle (m, as seen from the front)
        static readonly Vector3 Wrench = new Vector3(0.1f, 0.03f, 0.17f);

        static Color Teal => Of(Looks.TEAL);
        static Color Marigold => Of(Looks.MARIGOLD);

        public override Color Plate => Teal;

        public override void Draw(LookFrame f, float t)
        {
            float water = Mathf.Clamp01((t - WATER_AT) / WATER_S), edge = Hill(WATER_AT + 0.7f * WATER_S, WATER_AT + WATER_S, WATER_AT + WATER_S + 0.1f, 2.4f, t);
            f.Plate = 0.3f * Ease(0f, 0.3f, t) + 0.7f * Ease(WATER_AT, WATER_AT + WATER_S, t) + 0.6f * edge;
            f.Back = 1f - 0.3f * Hill(0f, 0.2f, 0.3f, 0.7f, t);
            f.Glow = t < WET_AT ? 0f : 1f + 1.4f * Hill(WET_AT, WET_AT + 0.2f, WET_AT + WET_S, 2.4f, t);
            f.GlowReach = 0.05f + 1.15f * Ease(WET_AT, WET_AT + WET_S, t);
            f.GlowSoft = 0.14f;

            Vector3 wrench = f.Hips + Wrench;
            wrench.z = Mathf.Max(wrench.z, 0.2f);
            float hit = t - HIT_AT;
            if (hit > 0f && hit < 0.22f)
                f.Put(LookPicture.Flake, wrench, Vector2.one * (0.2f + 0.7f * hit), 0.4f, With(Of(Looks.LAMP_WHITE), 1f - hit / 0.22f), 1.5f);
            for (int i = 0; i < SPARKS; i++)
                Spark(f, hit - 0.012f * i, wrench, i);

            // the water: one thin ring to the plate's edge and a softer one after it
            if (water > 0f && water < 1f)
            {
                float out1 = 1f - (1f - water) * (1f - water);
                f.Ring(new Vector3(0f, 0.016f, 0f), 0.2f + 0.8f * out1, 0.09f, true, With(Teal, 0.95f * Hill(0f, 0.12f, 0.6f, 1f, water)), 1.6f);
                float late = Mathf.Clamp01(water * 1.25f - 0.25f);
                if (late > 0f)
                    f.Ring(new Vector3(0f, 0.015f, 0f), 0.12f + 0.7f * late, 0.05f, true, With(Teal, 0.6f * Hill(0f, 0.2f, 0.6f, 1f, late)), 1.4f);
            }

            if (t >= LookFx.REST_S)
                Drop(f, (t - LookFx.REST_S + 3.6f) % EVERY_S, wrench);
        }

        // one spark: it flies from the wrench, falls, jumps once and dies
        static void Spark(LookFrame f, float t, Vector3 from, int i)
        {
            if (t <= 0f)
                return;
            float a = Chance(i), b = Chance(i + 31), c = Chance(i + 77);
            // (a fan to both sides and towards the camera, none higher than his chin)
            var v = new Vector3((i % 2 == 0 ? -1f : 1f) * (0.35f + 1.5f * a), 0.7f + 1.7f * b, 0.25f + 0.9f * c);
            float land = (v.y + Mathf.Sqrt(v.y * v.y + 2f * Gravity * from.y)) / Gravity, live = land + 0.2f;
            if (t >= live)
                return;
            Vector3 at;
            if (t < land)
            {
                at = from + v * t + Vector3.down * (0.5f * Gravity * t * t);
                v.y -= Gravity * t;
            }
            else
            {
                float s = t - land, up = Bounce * (Gravity * land - v.y) * 0.8f;
                at = from + new Vector3(v.x, 0f, v.z) * (land + 0.5f * s);
                at.y = 0.02f + up * s - 0.5f * Gravity * s * s;
                v = new Vector3(v.x * 0.5f, up - Gravity * s, v.z * 0.5f);
            }
            at.y = Mathf.Max(at.y, 0.02f);
            float speed = new Vector2(v.x, v.y).magnitude, old = t / live;
            f.Put(LookPicture.Spark, at, new Vector2(0.075f, 0.05f + 0.035f * speed), Mathf.Atan2(v.y, v.x) - 0.5f * Mathf.PI,
                With(Color.Lerp(Marigold, Of(Looks.VERMILION), old * old), 1f - Ease(0.75f, 1f, old)), 2.1f - 0.8f * old);
        }

        // a drop from the wrench, and its ring on the wet plate
        static void Drop(LookFrame f, float t, Vector3 from)
        {
            Color c = Teal;
            if (t < Drops_S)
            {
                float u = t / Drops_S;
                f.Put(LookPicture.Drop, new Vector3(from.x, Mathf.Lerp(from.y - 0.1f, 0.03f, u * u), from.z + 0.04f), new Vector2(0.05f, 0.08f), 0f, With(c, Ease(0f, 0.1f, u)), 1.8f);
                return;
            }
            float s = (t - Drops_S) / 0.8f;
            if (s < 1f)
                f.Lay(LookPicture.Ring, new Vector3(from.x, 0.015f, from.z + 0.04f), Vector2.one * (0.08f + 0.42f * Mathf.Sqrt(s)), 0f, With(c, 0.9f * (1f - s)), 1.6f);
        }
    }
}
