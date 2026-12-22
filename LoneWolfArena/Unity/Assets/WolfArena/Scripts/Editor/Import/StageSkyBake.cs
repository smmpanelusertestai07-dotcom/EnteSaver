// looks lane: the sky as the lobby stage's surfaces reflect it (StageLight.SKY), worked out from the sky's own colours as
// Godot does when the lobby opens (its radiance map): the sky on a cube of 256 pixels a side, and from it each smaller
// size, blurred for a rougher surface. Godot has the graphics chip do it over some frames; the lobby's sky never
// changes, so here it is a file (128 KB) that costs the phone nothing. It holds the sizes the stage's surfaces ask for
// (64 pixels and smaller: roughness 0.16 and up; a smoother one gets the first), blurred with the directions Godot's
// phone build takes.
// Menu "Wolf Arena/Write the lobby's sky reflection"; the same sky gives the same file (StageLightTests holds the file
// to the sky). To be run again when LobbyStage.SkyMaterial changes.
// Ported from the Godot Engine (ProceduralSkyMaterial's sky shader: scene/resources/3d/sky_material.cpp; the filter:
// drivers/gles3/effects/cubemap_filter.cpp and drivers/gles3/shaders/effects/cubemap_filter.glsl), MIT: Copyright (c)
// 2014-present Godot Engine contributors (see AUTHORS.md); Copyright (c) 2007-2014 Juan Linietsky, Ariel Manzur. The
// notice ships with the game (Assets/WolfArena/Licences.txt, "Godot Engine").
using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using WolfArena.App;
using WolfArena.Game.World;

namespace WolfArena.EditorTools
{
    public static class StageSkyBake
    {
        public const string FILE = "Assets/WolfArena/Resources/" + StageLight.SKY + ".bytes";

        const int GODOT_SIZE = 256;     // Godot's radiance map
        const int FIRST = 2;            // the sizes of it that are left out: 256 and 128 pixels
        const int GODOT_SIZES = 7;      // the sizes its blur is spread over
        const int DIRECTIONS = 64;      // for the roughest sizes: 4 x a phone's sky_reflections/ggx_samples

        [MenuItem("Wolf Arena/Write the lobby's sky reflection")]
        public static void Write()
        {
            Material material = LobbyStage.SkyMaterial();
            Directory.CreateDirectory(Path.GetDirectoryName(FILE));
            File.WriteAllBytes(FILE, Bake(new Sky(material)));
            UnityEngine.Object.DestroyImmediate(material);
            AssetDatabase.ImportAsset(FILE);
        }

        /// The file's bytes: the four sizes, largest first, six faces each, four bytes a pixel.
        public static byte[] Bake(Sky sky)
        {
            Cube raw = Cube.Of(sky);
            var bytes = new byte[StageLight.SkyBytes];
            int at = 0;
            for (int i = 0; i < StageLight.SKY_SIZES; i++)
            {
                int n = StageLight.SKY_SIZE >> i;
                var blur = new Blur(i + FIRST);
                for (int p = 0; p < 6 * n * n; p++, at += 4)
                {
                    // (Godot blurs around its own axes: the directions are turned to its world and back)
                    Vector3 c = blur.Of(raw, GodotVec.ToGodot(Cube.Direction(p / (n * n), p % n, p / n % n, n)));
                    for (int k = 0; k < 3; k++)
                        bytes[at + k] = (byte)Mathf.Clamp(Mathf.RoundToInt(c[k] * 255f), 0, 255);
                    bytes[at + 3] = 255;
                }
            }
            return bytes;
        }

        /// The colours of a cube's pixels, sRGB 0..1, for each of its sizes: face after face (+X, -X, +Y, -Y, +Z, -Z), each
        /// from its top left, as the graphics interfaces lay a cube out.
        public sealed class Cube
        {
            readonly Vector3[][] sizes;
            readonly int first;

            Cube(int first, Vector3[][] sizes)
            {
                this.first = first;
                this.sizes = sizes;
            }

            /// Godot's raw map of the sky, in its own world space, ten bits a channel, each size the mean of four pixels.
            public static Cube Of(Sky sky)
            {
                var sizes = new Vector3[GODOT_SIZES][];
                for (int i = 0; i < GODOT_SIZES; i++)
                {
                    int n = GODOT_SIZE >> i;
                    sizes[i] = new Vector3[6 * n * n];
                    for (int p = 0; p < sizes[i].Length; p++)
                    {
                        int face = p / (n * n), x = p % n, y = p / n % n;
                        if (i == 0)
                        {
                            Vector3 c = sky.Color(GodotVec.ToUnity(Direction(face, x, y, n)));
                            sizes[0][p] = new Vector3(Ten(c.x), Ten(c.y), Ten(c.z));
                            continue;
                        }
                        int at = 4 * face * n * n + 4 * y * n + 2 * x;      // (the larger size's rows are 2 n long)
                        Vector3[] s = sizes[i - 1];
                        sizes[i][p] = (s[at] + s[at + 1] + s[at + 2 * n] + s[at + 2 * n + 1]) * 0.25f;
                    }
                }
                return new Cube(GODOT_SIZE, sizes);
            }

            static float Ten(float v) => Mathf.Round(Mathf.Clamp01(v) * 1023f) / 1023f;

            /// The file the game ships, as the graphics chip gets it (Unity's world space).
            public static Cube From(byte[] bytes)
            {
                var sizes = new Vector3[StageLight.SKY_SIZES][];
                int at = 0;
                for (int i = 0; i < sizes.Length; i++)
                {
                    int n = StageLight.SKY_SIZE >> i;
                    sizes[i] = new Vector3[6 * n * n];
                    for (int p = 0; p < sizes[i].Length; p++, at += 4)
                        sizes[i][p] = new Vector3(bytes[at], bytes[at + 1], bytes[at + 2]) / 255f;
                }
                return new Cube(StageLight.SKY_SIZE, sizes);
            }

            /// The direction of a face's pixel (x, y from the top left), not of unit length.
            public static Vector3 Direction(int face, int x, int y, int n)
            {
                float u = 2f * (x + 0.5f) / n - 1f, v = 2f * (y + 0.5f) / n - 1f;
                switch (face)
                {
                    case 0: return new Vector3(1f, -v, -u);
                    case 1: return new Vector3(-1f, -v, u);
                    case 2: return new Vector3(u, 1f, v);
                    case 3: return new Vector3(u, -1f, -v);
                    case 4: return new Vector3(u, -v, 1f);
                    default: return new Vector3(-u, -v, -1f);
                }
            }

            /// The colour toward `d`, as the graphics chip reads it: four pixels of each of the two sizes nearest `lod`.
            public Vector3 Look(Vector3 d, float lod)
            {
                float ax = Mathf.Abs(d.x), ay = Mathf.Abs(d.y), az = Mathf.Abs(d.z);
                int face;
                float u, v, m;
                if (ax >= ay && ax >= az)
                    (face, u, v, m) = d.x > 0f ? (0, -d.z, -d.y, ax) : (1, d.z, -d.y, ax);
                else if (ay >= az)
                    (face, u, v, m) = d.y > 0f ? (2, d.x, d.z, ay) : (3, d.x, -d.z, ay);
                else
                    (face, u, v, m) = d.z > 0f ? (4, d.x, -d.y, az) : (5, -d.x, -d.y, az);
                lod = Mathf.Clamp(lod, 0f, sizes.Length - 1);
                int i = (int)lod, j = Mathf.Min(i + 1, sizes.Length - 1);
                return Vector3.LerpUnclamped(Four(i, face, u / m, v / m), Four(j, face, u / m, v / m), lod - i);
            }

            Vector3 Four(int size, int face, float u, float v)
            {
                int n = first >> size;
                Vector3[] s = sizes[size];
                float x = Mathf.Clamp((u + 1f) * 0.5f * n - 0.5f, 0f, n - 1f), y = Mathf.Clamp((v + 1f) * 0.5f * n - 0.5f, 0f, n - 1f);
                int x0 = (int)x, y0 = (int)y, x1 = Mathf.Min(x0 + 1, n - 1), y1 = Mathf.Min(y0 + 1, n - 1), at = face * n * n;
                return Vector3.LerpUnclamped(Vector3.LerpUnclamped(s[at + y0 * n + x0], s[at + y0 * n + x1], x - x0),
                    Vector3.LerpUnclamped(s[at + y1 * n + x0], s[at + y1 * n + x1], x - x0), y - y0);
            }
        }

        /// WorldSky.shader's colours, from the material: sRGB as Godot's sky shader works, before the look.
        public sealed class Sky
        {
            readonly Vector3 top, horizon, groundHorizon, groundBottom, sun, toSun;
            readonly double skyPower, groundPower, energy, sunCos, sunPower;
            readonly bool hasSun;

            public Sky(Material m)
            {
                top = m.GetVector("_SkyTop");
                horizon = m.GetVector("_SkyHorizon");
                groundHorizon = m.GetVector("_GroundHorizon");
                groundBottom = m.GetVector("_GroundBottom");
                Vector4 curves = m.GetVector("_Curves");
                skyPower = curves.x;
                groundPower = curves.y;
                energy = curves.z;
                Vector4 c = m.GetVector("_SunColor");
                sun = c;
                hasSun = c.w > 0.5f;
                toSun = m.GetVector("_SunToward");
                Vector4 shape = m.GetVector("_SunShape");
                sunCos = shape.x;
                sunPower = shape.y;
            }

            /// The colour in the direction `d` (Unity's world space).
            public Vector3 Color(Vector3 d)
            {
                d = d.normalized;
                double y = Math.Max(-1.0, Math.Min(1.0, d.y));
                if (y < 0.0)
                    return Vector3.LerpUnclamped(groundBottom, groundHorizon, (float)Unit(Math.Pow(1.0 + y, groundPower))) * (float)energy;
                Vector3 c = Vector3.LerpUnclamped(top, horizon, (float)Unit(Math.Pow(1.0 - y, skyPower)));
                double near = Vector3.Dot(toSun, d);
                if (hasSun && near > sunCos)
                    c = Vector3.LerpUnclamped(c, sun, (float)Unit(Math.Pow(Math.Max(0.0, 1.0 - (1.0 - near) / (1.0 - sunCos)), sunPower)));
                return c * (float)energy;
            }

            static double Unit(double v) => Math.Max(0.0, Math.Min(1.0, v));
        }

        /// How a pixel of one of Godot's sizes is gathered from the raw map: the directions of a GGX lobe, how blurred a
        /// size of the raw map each reads, and their weights.
        sealed class Blur
        {
            readonly Vector4[] around;
            readonly float weight;

            public Blur(int size)
            {
                int directions = size >= 4 ? DIRECTIONS : DIRECTIONS >> (5 - size), n = GODOT_SIZE >> size, count = 0;
                double r = (double)size / (GODOT_SIZES - 1);
                double r8 = Math.Pow(r, 8.0);        // (its "roughness4": the size's share squared, to the fourth)
                double pixel = 4.0 * Math.PI / (6.0 * n * n);
                around = new Vector4[directions];
                for (int i = 0; i < directions; i++)
                {
                    double x = (double)i / directions, y = Reversed((uint)i);
                    double cos = Math.Sqrt((1.0 - y) / (1.0 + (r8 - 1.0) * y)), sin = Math.Sqrt(Math.Max(0.0, 1.0 - cos * cos));
                    double z = 2.0 * cos * cos - 1.0;
                    if (z <= 0.0)
                        continue;
                    double spread = cos * cos * (r8 - 1.0) + 1.0;
                    double pdf = r8 / (Math.PI * spread * spread) / 4.0 + 0.0001;
                    double share = 1.0 / (directions * pdf + 0.0001);
                    double from = Math.Max(0.5 * Math.Log(share / pixel, 2.0) + Math.Max(1, size - 3), 1.0);
                    around[count++] = new Vector4((float)(2.0 * cos * sin * Math.Cos(2.0 * Math.PI * x)),
                        (float)(2.0 * cos * sin * Math.Sin(2.0 * Math.PI * x)), (float)z, (float)from);
                    weight += (float)z;
                }
                Array.Resize(ref around, count);
            }

            /// The sky around `n` (Godot's world space), gathered in linear light, as sRGB.
            public Vector3 Of(Cube raw, Vector3 n)
            {
                n = n.normalized;
                Vector3 up = Mathf.Abs(n.z) < 0.999f ? new Vector3(0f, 0f, 1f) : new Vector3(1f, 0f, 0f);
                Vector3 t = Vector3.Cross(up, n).normalized, b = Vector3.Cross(n, t), sum = Vector3.zero;
                foreach (Vector4 a in around)
                {
                    Vector3 c = raw.Look(a.x * t + a.y * b + a.z * n, a.w);
                    sum += new Vector3(MapLook.SrgbToLinear(c.x), MapLook.SrgbToLinear(c.y), MapLook.SrgbToLinear(c.z)) * a.z;
                }
                sum /= weight;
                return new Vector3(MapLook.LinearToSrgb(sum.x), MapLook.LinearToSrgb(sum.y), MapLook.LinearToSrgb(sum.z));
            }

            static double Reversed(uint bits)
            {
                bits = (bits << 16) | (bits >> 16);
                bits = ((bits & 0x55555555u) << 1) | ((bits & 0xAAAAAAAAu) >> 1);
                bits = ((bits & 0x33333333u) << 2) | ((bits & 0xCCCCCCCCu) >> 2);
                bits = ((bits & 0x0F0F0F0Fu) << 4) | ((bits & 0xF0F0F0F0u) >> 4);
                bits = ((bits & 0x00FF00FFu) << 8) | ((bits & 0xFF00FF00u) >> 8);
                return bits * 2.3283064365386963e-10;
            }
        }
    }
}
