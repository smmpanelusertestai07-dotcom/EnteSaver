// Godot's FastNoiseLite (modules/noise: its get_noise_1d / 2d / 3d over the bundled FastNoiseLite library), as far as
// shield_wall.gd's wall_mesh() takes it: the noise type TYPE_SIMPLEX_SMOOTH (FastNoiseLite's OpenSimplex2S, Godot's
// default) with the fractal FRACTAL_FBM (Godot's default), in 2D and 3D, at the engine's single precision (real_t).
// Ported from FastNoiseLite: MIT licence, Copyright (c) 2023 Jordan Peck and Contributors (Licences.txt; altered: C#,
// only the parts named here), as the Godot Engine 4.7.2 bundles it (thirdparty/misc/FastNoiseLite.h; Godot Engine:
// MIT, Copyright (c) 2014-present Godot Engine contributors). Engine-free: plain C#, no UnityEngine.
using System;

namespace WolfArena.Game
{
    /// <summary>
    /// Godot's FastNoiseLite resource with its defaults (seed 0, frequency 0.01, TYPE_SIMPLEX_SMOOTH, FRACTAL_FBM with 5
    /// octaves, lacunarity 2, gain 0.5, weighted strength 0, no offset, no domain warp), of which shield_wall.gd sets
    /// the seed, the frequency and the octaves. The other noise types, fractals and the domain warp are not ported (the
    /// game uses none of them). Values are in -1 .. 1, as Godot's.
    /// </summary>
    public sealed class FastNoiseLite
    {
        const int PrimeX = 501125321;
        const int PrimeY = 1136930381;
        const int PrimeZ = 1720413743;

        int seed;
        float frequency = 0.01f;
        int octaves = 5;
        float lacunarity = 2f;
        float gain = 0.5f;
        float weightedStrength;
        float fractalBounding = 1f / 1.75f;

        public FastNoiseLite()
        {
            CalculateFractalBounding();
        }

        /// <summary>seed</summary>
        public int Seed
        {
            get => seed;
            set => seed = value;
        }

        /// <summary>frequency</summary>
        public float Frequency
        {
            get => frequency;
            set => frequency = value;
        }

        /// <summary>fractal_octaves</summary>
        public int FractalOctaves
        {
            get => octaves;
            set
            {
                octaves = value;
                CalculateFractalBounding();
            }
        }

        /// <summary>fractal_lacunarity</summary>
        public float FractalLacunarity
        {
            get => lacunarity;
            set => lacunarity = value;
        }

        /// <summary>fractal_gain</summary>
        public float FractalGain
        {
            get => gain;
            set
            {
                gain = value;
                CalculateFractalBounding();
            }
        }

        /// <summary>fractal_weighted_strength</summary>
        public float FractalWeightedStrength
        {
            get => weightedStrength;
            set => weightedStrength = value;
        }

        /// <summary>get_noise_1d(x): get_noise_2d(x, 0).</summary>
        public float GetNoise1D(float x) => GetNoise2D(x, 0f);

        /// <summary>get_noise_2d(x, y): FastNoiseLite's GetNoise(x, y) (the offset is Godot's default, 0).</summary>
        public float GetNoise2D(float x, float y)
        {
            // TransformNoiseCoordinate: the frequency, then OpenSimplex2's skew
            x *= frequency;
            y *= frequency;
            const float SQRT3 = 1.7320508075688772935274463415059f;
            const float F2 = 0.5f * (SQRT3 - 1f);
            float t = (x + y) * F2;
            x += t;
            y += t;
            // GenFractalFBm
            int s = seed;
            float sum = 0f;
            float amp = fractalBounding;
            for (int i = 0; i < octaves; i++)
            {
                float noise = SingleOpenSimplex2S(s++, x, y);
                sum += noise * amp;
                amp *= Lerp(1f, Math.Min(noise + 1f, 2f) * 0.5f, weightedStrength);
                x *= lacunarity;
                y *= lacunarity;
                amp *= gain;
            }
            return sum;
        }

        /// <summary>get_noise_3d(x, y, z): FastNoiseLite's GetNoise(x, y, z) (the offset is Godot's default, 0).</summary>
        public float GetNoise3D(float x, float y, float z)
        {
            // TransformNoiseCoordinate: the frequency, then TransformType3D_DefaultOpenSimplex2 (a rotation, not a skew)
            x *= frequency;
            y *= frequency;
            z *= frequency;
            const float R3 = (float)(2.0 / 3.0);
            float r = (x + y + z) * R3;
            x = r - x;
            y = r - y;
            z = r - z;
            // GenFractalFBm
            int s = seed;
            float sum = 0f;
            float amp = fractalBounding;
            for (int i = 0; i < octaves; i++)
            {
                float noise = SingleOpenSimplex2S(s++, x, y, z);
                sum += noise * amp;
                amp *= Lerp(1f, (noise + 1f) * 0.5f, weightedStrength);
                x *= lacunarity;
                y *= lacunarity;
                z *= lacunarity;
                amp *= gain;
            }
            return sum;
        }

        void CalculateFractalBounding()
        {
            float g = Math.Abs(gain);
            float amp = g;
            float ampFractal = 1f;
            for (int i = 1; i < octaves; i++)
            {
                ampFractal += amp;
                amp *= g;
            }
            fractalBounding = 1f / ampFractal;
        }

        static float Lerp(float a, float b, float t) => a + t * (b - a);

        static int FastFloor(float f) => f >= 0f ? (int)f : (int)f - 1;

        static int Hash(int seed, int xPrimed, int yPrimed)
        {
            unchecked
            {
                int hash = seed ^ xPrimed ^ yPrimed;
                hash *= 0x27d4eb2d;
                return hash;
            }
        }

        static int Hash(int seed, int xPrimed, int yPrimed, int zPrimed)
        {
            unchecked
            {
                int hash = seed ^ xPrimed ^ yPrimed ^ zPrimed;
                hash *= 0x27d4eb2d;
                return hash;
            }
        }

        static float GradCoord(int seed, int xPrimed, int yPrimed, float xd, float yd)
        {
            int hash = Hash(seed, xPrimed, yPrimed);
            hash ^= hash >> 15;
            hash &= 127 << 1;
            return xd * Gradients2D[hash] + yd * Gradients2D[hash | 1];
        }

        static float GradCoord(int seed, int xPrimed, int yPrimed, int zPrimed, float xd, float yd, float zd)
        {
            int hash = Hash(seed, xPrimed, yPrimed, zPrimed);
            hash ^= hash >> 15;
            hash &= 63 << 2;
            return xd * Gradients3D[hash] + yd * Gradients3D[hash | 1] + zd * Gradients3D[hash | 2];
        }

        // 2D OpenSimplex2S: a modified 2D simplex noise (the skew is in GetNoise2D).
        static float SingleOpenSimplex2S(int seed, float x, float y)
        {
            unchecked
            {
                const float SQRT3 = 1.7320508075688772935274463415059f;
                const float G2 = (3f - SQRT3) / 6f;

                int i = FastFloor(x);
                int j = FastFloor(y);
                float xi = x - i;
                float yi = y - j;

                i *= PrimeX;
                j *= PrimeY;
                int i1 = i + PrimeX;
                int j1 = j + PrimeY;

                float t = (xi + yi) * G2;
                float x0 = xi - t;
                float y0 = yi - t;

                float a0 = 2f / 3f - x0 * x0 - y0 * y0;
                float value = a0 * a0 * (a0 * a0) * GradCoord(seed, i, j, x0, y0);

                float a1 = 2f * (1f - 2f * G2) * (1f / G2 - 2f) * t + (-2f * (1f - 2f * G2) * (1f - 2f * G2) + a0);
                float x1 = x0 - (1f - 2f * G2);
                float y1 = y0 - (1f - 2f * G2);
                value += a1 * a1 * (a1 * a1) * GradCoord(seed, i1, j1, x1, y1);

                // Nested conditionals were faster than compact bit logic/arithmetic.
                float xmyi = xi - yi;
                if (t > G2)
                {
                    if (xi + xmyi > 1f)
                    {
                        float x2 = x0 + (3f * G2 - 2f);
                        float y2 = y0 + (3f * G2 - 1f);
                        float a2 = 2f / 3f - x2 * x2 - y2 * y2;
                        if (a2 > 0f)
                            value += a2 * a2 * (a2 * a2) * GradCoord(seed, i + (PrimeX << 1), j + PrimeY, x2, y2);
                    }
                    else
                    {
                        float x2 = x0 + G2;
                        float y2 = y0 + (G2 - 1f);
                        float a2 = 2f / 3f - x2 * x2 - y2 * y2;
                        if (a2 > 0f)
                            value += a2 * a2 * (a2 * a2) * GradCoord(seed, i, j + PrimeY, x2, y2);
                    }

                    if (yi - xmyi > 1f)
                    {
                        float x3 = x0 + (3f * G2 - 1f);
                        float y3 = y0 + (3f * G2 - 2f);
                        float a3 = 2f / 3f - x3 * x3 - y3 * y3;
                        if (a3 > 0f)
                            value += a3 * a3 * (a3 * a3) * GradCoord(seed, i + PrimeX, j + (PrimeY << 1), x3, y3);
                    }
                    else
                    {
                        float x3 = x0 + (G2 - 1f);
                        float y3 = y0 + G2;
                        float a3 = 2f / 3f - x3 * x3 - y3 * y3;
                        if (a3 > 0f)
                            value += a3 * a3 * (a3 * a3) * GradCoord(seed, i + PrimeX, j, x3, y3);
                    }
                }
                else
                {
                    if (xi + xmyi < 0f)
                    {
                        float x2 = x0 + (1f - G2);
                        float y2 = y0 - G2;
                        float a2 = 2f / 3f - x2 * x2 - y2 * y2;
                        if (a2 > 0f)
                            value += a2 * a2 * (a2 * a2) * GradCoord(seed, i - PrimeX, j, x2, y2);
                    }
                    else
                    {
                        float x2 = x0 + (G2 - 1f);
                        float y2 = y0 + G2;
                        float a2 = 2f / 3f - x2 * x2 - y2 * y2;
                        if (a2 > 0f)
                            value += a2 * a2 * (a2 * a2) * GradCoord(seed, i + PrimeX, j, x2, y2);
                    }

                    if (yi < xmyi)
                    {
                        float x2 = x0 - G2;
                        float y2 = y0 - (G2 - 1f);
                        float a2 = 2f / 3f - x2 * x2 - y2 * y2;
                        if (a2 > 0f)
                            value += a2 * a2 * (a2 * a2) * GradCoord(seed, i, j - PrimeY, x2, y2);
                    }
                    else
                    {
                        float x2 = x0 + G2;
                        float y2 = y0 + (G2 - 1f);
                        float a2 = 2f / 3f - x2 * x2 - y2 * y2;
                        if (a2 > 0f)
                            value += a2 * a2 * (a2 * a2) * GradCoord(seed, i, j + PrimeY, x2, y2);
                    }
                }

                return value * 18.24196194486065f;
            }
        }

        // 3D OpenSimplex2S: two offset rotated cube grids (the rotation is in GetNoise3D).
        static float SingleOpenSimplex2S(int seed, float x, float y, float z)
        {
            unchecked
            {
                int i = FastFloor(x);
                int j = FastFloor(y);
                int k = FastFloor(z);
                float xi = x - i;
                float yi = y - j;
                float zi = z - k;

                i *= PrimeX;
                j *= PrimeY;
                k *= PrimeZ;
                int seed2 = seed + 1293373;

                int xNMask = (int)(-0.5f - xi);
                int yNMask = (int)(-0.5f - yi);
                int zNMask = (int)(-0.5f - zi);

                float x0 = xi + xNMask;
                float y0 = yi + yNMask;
                float z0 = zi + zNMask;
                float a0 = 0.75f - x0 * x0 - y0 * y0 - z0 * z0;
                float value = a0 * a0 * (a0 * a0) * GradCoord(seed,
                    i + (xNMask & PrimeX), j + (yNMask & PrimeY), k + (zNMask & PrimeZ), x0, y0, z0);

                float x1 = xi - 0.5f;
                float y1 = yi - 0.5f;
                float z1 = zi - 0.5f;
                float a1 = 0.75f - x1 * x1 - y1 * y1 - z1 * z1;
                value += a1 * a1 * (a1 * a1) * GradCoord(seed2,
                    i + PrimeX, j + PrimeY, k + PrimeZ, x1, y1, z1);

                float xAFlipMask0 = ((xNMask | 1) << 1) * x1;
                float yAFlipMask0 = ((yNMask | 1) << 1) * y1;
                float zAFlipMask0 = ((zNMask | 1) << 1) * z1;
                float xAFlipMask1 = (-2 - (xNMask << 2)) * x1 - 1f;
                float yAFlipMask1 = (-2 - (yNMask << 2)) * y1 - 1f;
                float zAFlipMask1 = (-2 - (zNMask << 2)) * z1 - 1f;

                bool skip5 = false;
                float a2 = xAFlipMask0 + a0;
                if (a2 > 0f)
                {
                    float x2 = x0 - (xNMask | 1);
                    float y2 = y0;
                    float z2 = z0;
                    value += a2 * a2 * (a2 * a2) * GradCoord(seed,
                        i + (~xNMask & PrimeX), j + (yNMask & PrimeY), k + (zNMask & PrimeZ), x2, y2, z2);
                }
                else
                {
                    float a3 = yAFlipMask0 + zAFlipMask0 + a0;
                    if (a3 > 0f)
                    {
                        float x3 = x0;
                        float y3 = y0 - (yNMask | 1);
                        float z3 = z0 - (zNMask | 1);
                        value += a3 * a3 * (a3 * a3) * GradCoord(seed,
                            i + (xNMask & PrimeX), j + (~yNMask & PrimeY), k + (~zNMask & PrimeZ), x3, y3, z3);
                    }

                    float a4 = xAFlipMask1 + a1;
                    if (a4 > 0f)
                    {
                        float x4 = (xNMask | 1) + x1;
                        float y4 = y1;
                        float z4 = z1;
                        value += a4 * a4 * (a4 * a4) * GradCoord(seed2,
                            i + (xNMask & (PrimeX * 2)), j + PrimeY, k + PrimeZ, x4, y4, z4);
                        skip5 = true;
                    }
                }

                bool skip9 = false;
                float a6 = yAFlipMask0 + a0;
                if (a6 > 0f)
                {
                    float x6 = x0;
                    float y6 = y0 - (yNMask | 1);
                    float z6 = z0;
                    value += a6 * a6 * (a6 * a6) * GradCoord(seed,
                        i + (xNMask & PrimeX), j + (~yNMask & PrimeY), k + (zNMask & PrimeZ), x6, y6, z6);
                }
                else
                {
                    float a7 = xAFlipMask0 + zAFlipMask0 + a0;
                    if (a7 > 0f)
                    {
                        float x7 = x0 - (xNMask | 1);
                        float y7 = y0;
                        float z7 = z0 - (zNMask | 1);
                        value += a7 * a7 * (a7 * a7) * GradCoord(seed,
                            i + (~xNMask & PrimeX), j + (yNMask & PrimeY), k + (~zNMask & PrimeZ), x7, y7, z7);
                    }

                    float a8 = yAFlipMask1 + a1;
                    if (a8 > 0f)
                    {
                        float x8 = x1;
                        float y8 = (yNMask | 1) + y1;
                        float z8 = z1;
                        value += a8 * a8 * (a8 * a8) * GradCoord(seed2,
                            i + PrimeX, j + (yNMask & (PrimeY << 1)), k + PrimeZ, x8, y8, z8);
                        skip9 = true;
                    }
                }

                bool skipD = false;
                float aA = zAFlipMask0 + a0;
                if (aA > 0f)
                {
                    float xA = x0;
                    float yA = y0;
                    float zA = z0 - (zNMask | 1);
                    value += aA * aA * (aA * aA) * GradCoord(seed,
                        i + (xNMask & PrimeX), j + (yNMask & PrimeY), k + (~zNMask & PrimeZ), xA, yA, zA);
                }
                else
                {
                    float aB = xAFlipMask0 + yAFlipMask0 + a0;
                    if (aB > 0f)
                    {
                        float xB = x0 - (xNMask | 1);
                        float yB = y0 - (yNMask | 1);
                        float zB = z0;
                        value += aB * aB * (aB * aB) * GradCoord(seed,
                            i + (~xNMask & PrimeX), j + (~yNMask & PrimeY), k + (zNMask & PrimeZ), xB, yB, zB);
                    }

                    float aC = zAFlipMask1 + a1;
                    if (aC > 0f)
                    {
                        float xC = x1;
                        float yC = y1;
                        float zC = (zNMask | 1) + z1;
                        value += aC * aC * (aC * aC) * GradCoord(seed2,
                            i + PrimeX, j + PrimeY, k + (zNMask & (PrimeZ << 1)), xC, yC, zC);
                        skipD = true;
                    }
                }

                if (!skip5)
                {
                    float a5 = yAFlipMask1 + zAFlipMask1 + a1;
                    if (a5 > 0f)
                    {
                        float x5 = x1;
                        float y5 = (yNMask | 1) + y1;
                        float z5 = (zNMask | 1) + z1;
                        value += a5 * a5 * (a5 * a5) * GradCoord(seed2,
                            i + PrimeX, j + (yNMask & (PrimeY << 1)), k + (zNMask & (PrimeZ << 1)), x5, y5, z5);
                    }
                }

                if (!skip9)
                {
                    float a9 = xAFlipMask1 + zAFlipMask1 + a1;
                    if (a9 > 0f)
                    {
                        float x9 = (xNMask | 1) + x1;
                        float y9 = y1;
                        float z9 = (zNMask | 1) + z1;
                        value += a9 * a9 * (a9 * a9) * GradCoord(seed2,
                            i + (xNMask & (PrimeX * 2)), j + PrimeY, k + (zNMask & (PrimeZ << 1)), x9, y9, z9);
                    }
                }

                if (!skipD)
                {
                    float aD = xAFlipMask1 + yAFlipMask1 + a1;
                    if (aD > 0f)
                    {
                        float xD = (xNMask | 1) + x1;
                        float yD = (yNMask | 1) + y1;
                        float zD = z1;
                        value += aD * aD * (aD * aD) * GradCoord(seed2,
                            i + (xNMask & (PrimeX << 1)), j + (yNMask & (PrimeY << 1)), k + PrimeZ, xD, yD, zD);
                    }
                }

                return value * 9.046026385208288f;
            }
        }

        // FastNoiseLite's Lookup::Gradients2D: 24 directions, 7.5 degrees off the axes and 15 degrees apart, five times
        // over, then the 8 at 22.5 degrees off the axes (128 gradients: x, y).
        static readonly float[] Gradients2D = Build2D();

        // FastNoiseLite's Lookup::Gradients3D: the 12 directions to a cube's edges, five times over, then 4 of them again
        // (64 gradients: x, y, z, 0).
        static readonly float[] Gradients3D = Build3D();

        static float[] Build2D()
        {
            float[] ring =
            {
                0.130526192220052f, 0.99144486137381f, 0.38268343236509f, 0.923879532511287f, 0.608761429008721f, 0.793353340291235f, 0.793353340291235f, 0.608761429008721f,
                0.923879532511287f, 0.38268343236509f, 0.99144486137381f, 0.130526192220051f, 0.99144486137381f, -0.130526192220051f, 0.923879532511287f, -0.38268343236509f,
                0.793353340291235f, -0.60876142900872f, 0.608761429008721f, -0.793353340291235f, 0.38268343236509f, -0.923879532511287f, 0.130526192220052f, -0.99144486137381f,
                -0.130526192220052f, -0.99144486137381f, -0.38268343236509f, -0.923879532511287f, -0.608761429008721f, -0.793353340291235f, -0.793353340291235f, -0.608761429008721f,
                -0.923879532511287f, -0.38268343236509f, -0.99144486137381f, -0.130526192220052f, -0.99144486137381f, 0.130526192220051f, -0.923879532511287f, 0.38268343236509f,
                -0.793353340291235f, 0.608761429008721f, -0.608761429008721f, 0.793353340291235f, -0.38268343236509f, 0.923879532511287f, -0.130526192220052f, 0.99144486137381f,
            };
            float[] tail =
            {
                0.38268343236509f, 0.923879532511287f, 0.923879532511287f, 0.38268343236509f, 0.923879532511287f, -0.38268343236509f, 0.38268343236509f, -0.923879532511287f,
                -0.38268343236509f, -0.923879532511287f, -0.923879532511287f, -0.38268343236509f, -0.923879532511287f, 0.38268343236509f, -0.38268343236509f, 0.923879532511287f,
            };
            return Repeat(ring, 5, tail, 256);
        }

        static float[] Build3D()
        {
            float[] edges =
            {
                0, 1, 1, 0, 0, -1, 1, 0, 0, 1, -1, 0, 0, -1, -1, 0,
                1, 0, 1, 0, -1, 0, 1, 0, 1, 0, -1, 0, -1, 0, -1, 0,
                1, 1, 0, 0, -1, 1, 0, 0, 1, -1, 0, 0, -1, -1, 0, 0,
            };
            float[] tail = { 1, 1, 0, 0, 0, -1, 1, 0, -1, 1, 0, 0, 0, -1, -1, 0 };
            return Repeat(edges, 5, tail, 256);
        }

        static float[] Repeat(float[] block, int times, float[] tail, int length)
        {
            var all = new float[block.Length * times + tail.Length];
            for (int n = 0; n < times; n++)
                Array.Copy(block, 0, all, n * block.Length, block.Length);
            Array.Copy(tail, 0, all, block.Length * times, tail.Length);
            if (all.Length != length)
                throw new InvalidOperationException("WolfArena: FastNoiseLite's gradient table has " + all.Length.ToString(System.Globalization.CultureInfo.InvariantCulture) + " entries");
            return all;
        }
    }
}
