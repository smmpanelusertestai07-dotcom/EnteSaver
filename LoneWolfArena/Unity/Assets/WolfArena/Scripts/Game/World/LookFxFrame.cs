// One frame of what flies round an outfit in the lobby (LookFx.cs): at most PIECES small flat pictures of one sheet
// (Art/Aura/look_sheet, drawn by Tools/art/look_sheet.py) and the light that goes with them. A show (LookShow) fills it anew
// every frame from nothing but the time; everything is made once, so a frame allocates nothing.
// The space: metres from the hero's soles, x to the right as seen, y up, z towards the camera. So a show can keep his face free
// whichever way he is turned.
using System;
using System.Collections.ObjectModel;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Rendering;
using WolfArena.Core;

namespace WolfArena.Game.World
{
    /// <summary>The sheet's pictures, row by row from its top left (Tools/art/look_sheet.py has the same names).</summary>
    public enum LookPicture { Fly, Flake, Spark, Tail, Drop, Ring, Rain, Puff, Feather, Leaf, Petal, Petal2, Paper, Fork, Smoke, Kite }

    public sealed class LookFrame
    {
        /// <summary>The most pieces alive at once (a big ring is one).</summary>
        public const int PIECES = 24;

        /// <summary>The big rings among them, drawn as strips of this many steps: a thin line stays thin however wide it is.</summary>
        public const int RINGS = 3, STEPS = 40;

        const int CellsAcross = 4;

        /// <summary>The part of its cell each picture fills (left, bottom, right, top; 0 .. 1 of the cell): the quad is no larger than
        /// that, so nothing empty is drawn.</summary>
        public static readonly ReadOnlyCollection<Vector4> BOXES = Array.AsReadOnly(new[]
        {
            new Vector4(0.10f, 0.10f, 0.90f, 0.90f), new Vector4(0.14f, 0.10f, 0.86f, 0.90f),       // fly, flake
            new Vector4(0.34f, 0.11f, 0.66f, 0.97f), new Vector4(0.43f, 0.16f, 0.57f, 0.98f),       // spark, tail
            new Vector4(0.31f, 0.21f, 0.69f, 0.88f), new Vector4(0.06f, 0.06f, 0.94f, 0.94f),       // drop, ring
            new Vector4(0.43f, 0.03f, 0.57f, 0.97f), new Vector4(0.10f, 0.06f, 0.95f, 0.88f),       // rain, puff
            new Vector4(0.25f, 0.02f, 0.68f, 0.98f), new Vector4(0.37f, 0.01f, 0.72f, 0.93f),       // feather, leaf
            new Vector4(0.25f, 0.08f, 0.72f, 0.87f), new Vector4(0.30f, 0.08f, 0.70f, 0.88f),       // petal, petal2
            new Vector4(0.12f, 0.21f, 0.86f, 0.81f), new Vector4(0.19f, 0.01f, 0.83f, 0.99f),       // paper, fork
            new Vector4(0.03f, 0.03f, 0.90f, 0.96f), new Vector4(0.01f, 0.08f, 0.99f, 0.82f),       // smoke, kite
        });

        /// <summary>A corner as the graphics chip gets it.</summary>
        [StructLayout(LayoutKind.Sequential)]
        public struct Corner
        {
            public Vector3 At;
            public Vector4 Light;       // sRGB, and how much of it is there
            public Vector3 Uv;          // z: how much it covers
        }

        internal static readonly VertexAttributeDescriptor[] LAYOUT =
        {
            new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
            new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.Float32, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 3),
        };

        internal const int RingCorners = (STEPS + 1) * 3;

        /// <summary>All corners: the small pictures' first, four each, then the big rings'.</summary>
        internal const int CORNERS = PIECES * 4 + RINGS * RingCorners;

        // ---------------------------------------------------------------- what a show sets

        /// <summary>The light in his clothes: how strong (1: as the look's LookGlow), and how far it has come: from this height (m),
        /// this far up and down (m), with an end this soft (m).</summary>
        public float Glow, GlowFrom, GlowReach, GlowSoft;

        /// <summary>The plate's edge and pool: how strong the look's colour is in them (0: the stage's own, 1: as at rest, over 1: it
        /// shines).</summary>
        public float Plate;

        /// <summary>The warm light behind him: how strong (1: as always).</summary>
        public float Back;

        /// <summary>How much of its light the hall has (1: all).</summary>
        public float Hall;

        /// <summary>The shadow that crosses him: its middle, how wide it is, its turn, how dark (0: none).</summary>
        public Vector3 ShadowAt;
        public float ShadowSize, ShadowTurn, Shadow;

        // ---------------------------------------------------------------- what a show may ask

        /// <summary>His head's middle, his two hands (as seen: the left one on the left) and his hips, now.</summary>
        public Vector3 Head, HandLeft, HandRight, Hips;

        /// <summary>Which way he is turned: 1 to the camera, -1 his back to it.</summary>
        public float Facing;

        /// <summary>How much of each piece there is (LookFx: in at the start of a rest, out when the entrance is cut).</summary>
        public float Fade;

        // ---------------------------------------------------------------- the pieces

        /// <summary>The corners of the frame drawn last, four a picture (left bottom, right bottom, right top, left top).</summary>
        public readonly Corner[] Corners = new Corner[CORNERS];

        Vector3 camRight, camUp, right, toward;
        int pictures, rings;

        /// <summary>How many pieces are drawn (pictures and big rings).</summary>
        public int Count => pictures + rings;

        /// <summary>A new frame: nothing drawn, every light as at rest. The axes are the camera's (world space).</summary>
        internal void Begin(Vector3 cameraRight, Vector3 cameraUp, Vector3 levelRight, Vector3 levelToward)
        {
            camRight = cameraRight;
            camUp = cameraUp;
            right = levelRight;
            toward = levelToward;
            pictures = rings = 0;
            Glow = Plate = Back = Hall = 1f;
            GlowFrom = 0f;
            GlowReach = 1000f;
            GlowSoft = 1f;
            Shadow = 0f;
            Fade = 1f;
        }

        /// <summary>A place of the show's space, from his soles, in the world's axes.</summary>
        internal Vector3 World(Vector3 at) => new Vector3(right.x * at.x + toward.x * at.z, at.y, right.z * at.x + toward.z * at.z);

        /// <summary>A picture that faces the camera. `size`: the whole cell's (m, wide and high), `turn`: radians, against the clock as
        /// seen; `light`: its colour (sRGB) and how much of it is there; `shine`: x the colour (over 1 it shines), `cover`: 0 light,
        /// 1 cloth.</summary>
        public void Put(LookPicture picture, Vector3 at, Vector2 size, float turn, Color light, float shine = 1f, float cover = 0f) =>
            Quad(picture, World(at), camRight, camUp, size, turn, light, shine, cover);

        /// <summary>A picture that lies on the plate, its top away from the camera.</summary>
        public void Lay(LookPicture picture, Vector3 at, Vector2 size, float turn, Color light, float shine = 1f, float cover = 0f) =>
            Quad(picture, World(at), right, -toward, size, turn, light, shine, cover);

        void Quad(LookPicture picture, Vector3 at, Vector3 across, Vector3 up, Vector2 size, float turn, Color light, float shine, float cover)
        {
            float there = light.a * Fade;
            if (there < 0.004f || pictures + rings >= PIECES)
                return;
            int cell = (int)picture, n = pictures++ * 4;
            Vector4 box = BOXES[cell];
            float s = Mathf.Sin(turn), c = Mathf.Cos(turn);
            Vector3 x = (across * c + up * s) * size.x, y = (up * c - across * s) * size.y;
            var colour = new Vector4(light.r * shine, light.g * shine, light.b * shine, Mathf.Min(there, 1f));
            float left = (cell % CellsAcross) / (float)CellsAcross, bottom = (CellsAcross - 1 - cell / CellsAcross) / (float)CellsAcross;
            for (int i = 0; i < 4; i++)
            {
                float u = i == 0 || i == 3 ? box.x : box.z, v = i < 2 ? box.y : box.w;
                ref Corner k = ref Corners[n + i];
                k.At = at + x * (u - 0.5f) + y * (v - 0.5f);
                k.Light = colour;
                k.Uv = new Vector3(left + u / CellsAcross, bottom + v / CellsAcross, cover);
            }
        }

        /// <summary>A big ring round `at`: its radius and the width of its line (m); it faces the camera, or lies on the plate.</summary>
        public void Ring(Vector3 at, float radius, float width, bool lies, Color light, float shine = 1f, float cover = 0f)
        {
            float there = light.a * Fade;
            if (there < 0.004f || rings >= RINGS || pictures + rings >= PIECES)
                return;
            int n = PIECES * 4 + rings++ * RingCorners;
            Vector3 middle = World(at), across = lies ? right : camRight, up = lies ? -toward : camUp;
            var colour = new Vector4(light.r * shine, light.g * shine, light.b * shine, Mathf.Min(there, 1f));
            for (int i = 0; i <= STEPS; i++)
            {
                Vector2 way = STEP_WAYS[i];
                Vector3 outward = across * way.x + up * way.y;
                for (int j = 0; j < 3; j++)
                {
                    ref Corner k = ref Corners[n + i * 3 + j];
                    k.At = middle + outward * (radius + (j - 1) * width * 0.5f);
                    k.Light = colour;
                    k.Uv = new Vector3(j == 0 ? LineLeft : j == 1 ? (LineLeft + LineRight) * 0.5f : LineRight, LineAt, cover);
                }
            }
        }

        /// <summary>A ribbon that winds round him from one height to another (m): `turns` times at this distance, begun at the
        /// angle `start` (radians, 0 at his side as seen on the right, on towards the camera); drawn from `tail` to `head` of its
        /// way (0 .. 1), thin at both ends. It is one of the big rings (RINGS).</summary>
        public void Ribbon(float low, float high, float far, float turns, float start, float tail, float head, float width, Color light,
            float shine = 1f, float cover = 0f)
        {
            float there = light.a * Fade;
            if (there < 0.004f || head - tail < 0.01f || rings >= RINGS || pictures + rings >= PIECES)
                return;
            int n = PIECES * 4 + rings++ * RingCorners;
            for (int i = 0; i <= STEPS; i++)
            {
                float k = i / (float)STEPS, u = Mathf.Lerp(tail, head, k), way = start + turns * 2f * Mathf.PI * u;
                Vector3 middle = World(new Vector3(far * Mathf.Cos(way), Mathf.Lerp(low, high, u), far * Mathf.Sin(way)));
                float ends = Mathf.Min(1f, 5f * Mathf.Min(k, 1f - k));
                var colour = new Vector4(light.r * shine, light.g * shine, light.b * shine, Mathf.Min(there, 1f) * ends);
                for (int j = 0; j < 3; j++)
                {
                    ref Corner c = ref Corners[n + i * 3 + j];
                    c.At = middle + Vector3.up * ((j - 1) * width * 0.5f * (0.35f + 0.65f * ends));
                    c.Light = colour;
                    c.Uv = new Vector3(j == 0 ? LineLeft : j == 1 ? (LineLeft + LineRight) * 0.5f : LineRight, LineAt, cover);
                }
            }
        }

        // across the middle of the rain's line: soft, bright, soft
        const float LineLeft = ((int)LookPicture.Rain % CellsAcross + 0.43f) / CellsAcross, LineRight = ((int)LookPicture.Rain % CellsAcross + 0.57f) / CellsAcross;
        const float LineAt = (CellsAcross - 1 - (int)LookPicture.Rain / CellsAcross + 0.5f) / CellsAcross;

        static readonly Vector2[] STEP_WAYS = Ways();

        static Vector2[] Ways()
        {
            var w = new Vector2[STEPS + 1];
            for (int i = 0; i <= STEPS; i++)
                w[i] = new Vector2(Mathf.Cos(i * 2f * Mathf.PI / STEPS), Mathf.Sin(i * 2f * Mathf.PI / STEPS));
            return w;
        }

        /// <summary>The frame is full: the corners of the pieces that are not there lie on one point, and nothing of them is drawn.</summary>
        internal void End()
        {
            Array.Clear(Corners, pictures * 4, (PIECES - pictures) * 4);
            Array.Clear(Corners, PIECES * 4 + rings * RingCorners, (RINGS - rings) * RingCorners);
        }

        /// <summary>The shadow that crosses him: the kite's picture, dark, on a quad that faces the camera.</summary>
        internal void Shade(Corner[] corners)
        {
            const int cell = (int)LookPicture.Kite;
            Vector4 box = BOXES[cell];
            float s = Mathf.Sin(ShadowTurn) * ShadowSize, c = Mathf.Cos(ShadowTurn) * ShadowSize;
            Vector3 at = World(ShadowAt), x = camRight * c + camUp * s, y = camUp * c - camRight * s;
            var colour = new Vector4(0f, 0f, 0f, Mathf.Clamp01(Shadow * Fade));
            for (int i = 0; i < 4; i++)
            {
                float u = i == 0 || i == 3 ? box.x : box.z, v = i < 2 ? box.y : box.w;
                corners[i] = new Corner
                {
                    At = at + x * (u - 0.5f) + y * (v - 0.5f), Light = colour,
                    Uv = new Vector3((cell % CellsAcross + u) / CellsAcross, (CellsAcross - 1 - cell / CellsAcross + v) / CellsAcross, 1f),
                };
            }
        }

        /// <summary>The triangles, the same in every frame.</summary>
        internal static ushort[] Triangles()
        {
            var t = new ushort[PIECES * 6 + RINGS * STEPS * 12];
            int k = 0;
            void Two(int a, int b, int c, int d)
            {
                t[k++] = (ushort)a; t[k++] = (ushort)b; t[k++] = (ushort)c;
                t[k++] = (ushort)a; t[k++] = (ushort)c; t[k++] = (ushort)d;
            }
            for (int r = 0; r < RINGS; r++)                 // (the big rings lie under the small pictures)
                for (int i = 0; i < STEPS; i++)
                    for (int j = 0; j < 2; j++)
                    {
                        int n = PIECES * 4 + r * RingCorners + i * 3 + j;
                        Two(n, n + 1, n + 4, n + 3);
                    }
            for (int p = 0; p < PIECES; p++)
                Two(p * 4, p * 4 + 1, p * 4 + 2, p * 4 + 3);
            return t;
        }
    }

    /// <summary>What an outfit's light does in the lobby and the WARDROBE: its entrance of LookFx.ENTRANCE_S and, from
    /// LookFx.REST_S on, its quiet rest without an end. Nothing is kept: the same time gives the same picture.</summary>
    public abstract class LookShow
    {
        /// <summary>The plate's edge, its pool of light and the light behind him while the outfit stands there (sRGB).</summary>
        public abstract Color Plate { get; }

        /// <summary>Everything `t` seconds after the start. `f` begins empty, with every light as at rest.</summary>
        public abstract void Draw(LookFrame f, float t);

        /// <summary>0 before `a`, 1 after `b`, softly between.</summary>
        protected static float Ease(float a, float b, float t)
        {
            t = Mathf.Clamp01((t - a) / (b - a));
            return t * t * (3f - 2f * t);
        }

        /// <summary>In from `a` to `b`, out from `c` to `d`.</summary>
        protected static float Hill(float a, float b, float c, float d, float t) => Ease(a, b, t) * (1f - Ease(c, d, t));

        /// <summary>A number of `n` that looks like chance, 0 .. 1, the same every time.</summary>
        protected static float Chance(int n)
        {
            unchecked
            {
                uint x = (uint)n * 0x9E3779B1u;
                x = (x ^ (x >> 15)) * 0x85EBCA77u;
                return ((x ^ (x >> 13)) & 0xFFFFFF) / 16777216f;
            }
        }

        /// <summary>A colour of the table (Looks.LIGHTS).</summary>
        protected static Color Of(GColor c) => new Color(c.r, c.g, c.b);

        /// <summary>The colour, this much of it there.</summary>
        protected static Color With(Color c, float there) => new Color(c.r, c.g, c.b, there);
    }
}
