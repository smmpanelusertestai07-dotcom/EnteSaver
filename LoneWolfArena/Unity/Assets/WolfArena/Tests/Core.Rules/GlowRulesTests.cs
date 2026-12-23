// Looks lane, tests only: the glow (GlowRules, Shaders/Resources/Glow.shader) against Godot's own frames of the lobby and
// of a map (Goldens/World/glow_dump.json, made by Goldens/World/make_glow_dump.gd with the Godot game): what the renderer
// had in its 3D buffer goes through the shader's sums here, one pixel after another, and comes out as the frame Godot
// showed. The sums are Glow.shader's (keep the two the same).
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Core.Rules;

namespace WolfArena.Core.Rules.Tests
{
    [Category("Golden")]
    public sealed class GlowRulesTests
    {
        const string Pin = "c75d998";
        static GDict golden;

        /// A picture: three floats a pixel, from the top left.
        sealed class Picture
        {
            public readonly int W, H;
            public readonly float[] C;

            public Picture(int w, int h)
            {
                W = w;
                H = h;
                C = new float[w * h * 3];
            }

            public float At(int x, int y, int c) => C[(Math.Max(0, Math.Min(y, H - 1)) * W + Math.Max(0, Math.Min(x, W - 1))) * 3 + c];

            /// The sampler's linear filter, its edges held.
            public float Read(double u, double v, int c)
            {
                double x = u * W - 0.5, y = v * H - 0.5;
                int x0 = (int)Math.Floor(x), y0 = (int)Math.Floor(y);
                double fx = x - x0, fy = y - y0;
                return (float)((At(x0, y0, c) * (1 - fx) + At(x0 + 1, y0, c) * fx) * (1 - fy)
                    + (At(x0, y0 + 1, c) * (1 - fx) + At(x0 + 1, y0 + 1, c) * fx) * fy);
            }
        }

        [Test]
        public void TheFrameGlowsAsGodots([Values("lobby", "map")] string name)
        {
            GDict g = Values(name);
            Picture buffer = Buffer(name), plain = Bytes(name, "plain"), glowing = Bytes(name, "glowing");
            // the golden itself: Godot's buffer toned is Godot's frame without its glow
            (double mean, double over1, double most) off = Off(Toned(buffer, null, name), plain);
            Assert.That(off.most, Is.LessThanOrEqualTo(1.0), name + ": the buffer, toned, is the frame without the glow");
            // and with the glow it is Godot's frame. (The golden's Godot drew on the processor, whose renderer cuts what does
            // not fit the ten bits where a phone's rounds: a byte more of the lobby's faint overall bloom there.)
            off = Off(Toned(buffer, Glow(buffer, g), name), glowing);
            Assert.That(off.mean, Is.LessThan(0.4), name + ": the mean, in bytes");
            Assert.That(off.over1, Is.LessThan(0.03), name + ": pixels off by more than a byte");
            Assert.That(off.most, Is.LessThanOrEqualTo(4.0), name + ": the worst pixel");
            // which no frame without a glow is
            Assert.That(Off(plain, glowing).over1, Is.GreaterThan(0.09), name + ": the glow shows");
        }

        [Test]
        public void TheScenesOwnValues()
        {
            foreach (string name in new[] { "lobby", "map" })
            {
                GDict g = Values(name);
                (float intensity, float bloom, float threshold, float white) = Own(name);
                Assert.That(intensity, Is.EqualTo(GV.Float(g["intensity"])).Within(1e-6), name + ": glow_intensity");
                Assert.That(bloom, Is.EqualTo(GV.Float(g["bloom"])).Within(1e-6), name + ": glow_bloom");
                Assert.That(threshold, Is.EqualTo(GV.Float(g["threshold"])).Within(1e-6), name + ": glow_hdr_threshold");
                Assert.That(white, Is.EqualTo(GV.Float(g["white"])).Within(1e-6), name + ": tonemap_white");
                Assert.That(GlowRules.HDR_SCALE, Is.EqualTo(GV.Float(g["scale"])).Within(1e-6), name + ": glow_hdr_scale");
                Assert.That(GlowRules.HDR_LUMINANCE_CAP, Is.EqualTo(GV.Float(g["cap"])).Within(1e-6), name + ": glow_hdr_luminance_cap");
            }
        }

        [Test]
        public void ThePicturesHalveAndNeverVanish()
        {
            Assert.That(Sides(1080), Is.EqualTo(new[] { 540, 270, 135, 67 }));
            Assert.That(Sides(2400), Is.EqualTo(new[] { 1200, 600, 300, 150 }));
            Assert.That(Sides(90), Is.EqualTo(new[] { 45, 22, 11, 5 }));
            Assert.That(Sides(9), Is.EqualTo(new[] { 4, 4, 4, 4 }), "maxi(4)");
        }

        static int[] Sides(int pixels)
        {
            var s = new int[GlowRules.SIZES];
            for (int i = 0; i < s.Length; i++)
                s[i] = GlowRules.Side(pixels, i);
            return s;
        }

        // ------------------------------------------------------------------ Glow.shader's sums

        static Picture Glow(Picture buffer, GDict g)
        {
            float threshold = (float)GV.Float(g["threshold"]), bloom = (float)GV.Float(g["bloom"]);
            var size = new Picture[GlowRules.SIZES];
            for (int i = 0; i < size.Length; i++)
                size[i] = new Picture(GlowRules.Side(buffer.W, i), GlowRules.Side(buffer.H, i));
            Filter(buffer, size[0], threshold, bloom);
            for (int i = 1; i < size.Length; i++)
                Down(size[i - 1], size[i]);
            for (int i = size.Length - 2; i >= GlowRules.SHOWN; i--)
                Up(size[i + 1], size[i]);
            return size[GlowRules.SHOWN];
        }

        // the buffer's own pixels, not smoothed: the one up and to the right of the middle, and the four round it
        static void Filter(Picture from, Picture to, float threshold, float bloom)
        {
            var c = new float[3];
            for (int y = 0; y < to.H; y++)
            {
                for (int x = 0; x < to.W; x++)
                {
                    int px = (int)Math.Floor((x + 0.5) / to.W * from.W + 0.25), py = (int)Math.Floor((y + 0.5) / to.H * from.H - 0.25);
                    for (int k = 0; k < 3; k++)
                        c[k] = (from.At(px, py, k) * 4f + from.At(px - 1, py - 1, k) + from.At(px + 1, py + 1, k)
                            + from.At(px - 1, py + 1, k) + from.At(px + 1, py - 1, k)) / 8f;
                    float feedback = GlowRules.Feedback(Math.Max(c[0], Math.Max(c[1], c[2])), threshold, bloom);
                    for (int k = 0; k < 3; k++)
                        to.C[(y * to.W + x) * 3 + k] = Stored(Math.Min(c[k] * feedback, GlowRules.HDR_LUMINANCE_CAP));
                }
            }
        }

        static void Down(Picture from, Picture to) => Each(to, (u, v, a, b, k) => (from.Read(u, v, k) * 4f + from.Read(u - a, v - b, k)
            + from.Read(u + a, v + b, k) + from.Read(u - a, v + b, k) + from.Read(u + a, v - b, k)) / 8f);

        static void Up(Picture from, Picture to) => Each(to, (u, v, a, b, k) => (from.Read(u - 2 * a, v, k) + from.Read(u, v + 2 * b, k)
            + from.Read(u + 2 * a, v, k) + from.Read(u, v - 2 * b, k) + 2f * (from.Read(u - a, v + b, k) + from.Read(u + a, v + b, k)
            + from.Read(u + a, v - b, k) + from.Read(u - a, v - b, k))) / 12f);

        static void Each(Picture to, Func<double, double, double, double, int, float> sum)
        {
            double a = 0.5 / to.W, b = 0.5 / to.H;
            for (int y = 0; y < to.H; y++)
                for (int x = 0; x < to.W; x++)
                    for (int k = 0; k < 3; k++)
                        to.C[(y * to.W + x) * 3 + k] = Stored(sum((x + 0.5) / to.W, (y + 0.5) / to.H, a, b, k));
        }

        // a quarter of the value in ten bits, what is over cut off (the little more: a whole number stays one)
        static float Stored(float v) => (float)(Math.Floor(Math.Max(0f, Math.Min(v * GlowRules.LUMINANCE, 1f)) * 1023.0 + 0.001)
            / 1023.0 / GlowRules.LUMINANCE);

        // the last pass: the glow added in the buffer, then WorldLook.hlsl's WorldPost
        static Picture Toned(Picture buffer, Picture glow, string name)
        {
            (float intensity, _, _, float white) = Own(name);
            float top = GlowRules.White(white);
            var shown = new Picture(buffer.W, buffer.H);
            var c = new double[3];
            for (int y = 0; y < buffer.H; y++)
            {
                for (int x = 0; x < buffer.W; x++)
                {
                    for (int k = 0; k < 3; k++)
                    {
                        double b = buffer.At(x, y, k);
                        if (glow != null)
                        {
                            double light = Math.Max(0.0, Math.Min(glow.Read((x + 0.5) / buffer.W, (y + 0.5) / buffer.H, k) * intensity, top));
                            b += light - b * light / top;
                        }
                        c[k] = b;
                    }
                    Post(c, name);
                    for (int k = 0; k < 3; k++)
                        shown.C[(y * buffer.W + x) * 3 + k] = (float)c[k];
                }
            }
            return shown;
        }

        static void Post(double[] c, string name)
        {
            bool lobby = name == "lobby";
            double white = Filmic(lobby ? LobbyLookRules.TONEMAP_WHITE : 6.0), contrast = lobby ? LobbyLookRules.ADJUSTMENT_CONTRAST : 1.06;
            for (int k = 0; k < 3; k++)
                c[k] = 0.5 + (ToSrgb(Filmic(ToLinear(c[k])) / white) - 0.5) * contrast;
            double mean = (c[0] + c[1] + c[2]) / 3.0;
            for (int k = 0; k < 3; k++)
                c[k] = Math.Max(0.0, Math.Min(mean + (c[k] - mean) * 1.18, 1.0));
        }

        static double Filmic(double x) => (x * (0.88 * x + 0.06) + 0.002) / (x * (0.88 * x + 0.6) + 0.06) - 0.01 / 0.3;
        static double ToSrgb(double c) => Math.Max(1.055 * Math.Pow(Math.Max(c, 0.0), 0.416666667) - 0.055, 0.0);
        static double ToLinear(double c) => c * (c * (c * 0.305306011 + 0.682171111) + 0.012522878);

        static (float intensity, float bloom, float threshold, float white) Own(string name) => name == "lobby"
            ? (LobbyLookRules.GLOW_INTENSITY, LobbyLookRules.GLOW_BLOOM, LobbyLookRules.GLOW_HDR_THRESHOLD, LobbyLookRules.TONEMAP_WHITE)
            : (ArenaLookRules.GLOW_INTENSITY, ArenaLookRules.GLOW_BLOOM, ArenaLookRules.GLOW_HDR_THRESHOLD, ArenaLookRules.TONEMAP_WHITE);

        // ------------------------------------------------------------------ the golden

        static (double mean, double over1, double most) Off(Picture a, Picture b)
        {
            double sum = 0, most = 0;
            int over = 0;
            for (int i = 0; i < a.W * a.H; i++)
            {
                double worst = 0;
                for (int k = 0; k < 3; k++)
                {
                    double d = Math.Abs(Math.Round(a.C[i * 3 + k] * 255.0) - Math.Round(b.C[i * 3 + k] * 255.0));
                    sum += d;
                    worst = Math.Max(worst, d);
                }
                over += worst > 1.0 ? 1 : 0;
                most = Math.Max(most, worst);
            }
            return (sum / a.C.Length, over / (double)(a.W * a.H), most);
        }

        /// The 3D buffer from its two pictures (the script says how they were drawn): "dark" up to 1.0, "bright" above.
        static Picture Buffer(string name)
        {
            Picture dark = Bytes(name, "dark"), bright = Bytes(name, "bright");
            double by = GV.Float(Golden()["bright_by"]);
            for (int i = 0; i < dark.C.Length; i++)
                dark.C[i] = dark.C[i] < 254.5f / 255f ? Undo(dark.C[i], 1.0) : Math.Max(1f, Undo(bright.C[i], by));
            return dark;
        }

        // what `shown` was before srgb_to_linear, a brightness and linear_to_srgb
        static float Undo(double shown, double brightness)
        {
            double linear = Math.Pow((shown + 0.055) / 1.055, 2.4) / brightness, lo = 0.0, hi = 4.2;
            for (int i = 0; i < 40; i++)
            {
                double mid = (lo + hi) * 0.5;
                if (ToLinear(mid) < linear)
                    lo = mid;
                else
                    hi = mid;
            }
            return (float)lo;
        }

        static GDict Values(string name) => (GDict)((GDict)Golden()[name])["glow"];

        static Picture Bytes(string name, string kind)
        {
            var p = new Picture((int)GV.Float(Golden()["width"]), (int)GV.Float(Golden()["height"]));
            byte[] packed = Convert.FromBase64String((string)((GDict)Golden()[name])[kind]);
            using var stream = new DeflateStream(new MemoryStream(packed, 2, packed.Length - 2), CompressionMode.Decompress);   // (past zlib's header)
            using var bytes = new MemoryStream();
            stream.CopyTo(bytes);
            Assert.That(bytes.Length, Is.EqualTo(p.C.Length), name + " " + kind);
            byte[] rgb = bytes.ToArray();
            for (int i = 0; i < rgb.Length; i++)
                p.C[i] = rgb[i] / 255f;
            return p;
        }

        static GDict Golden()
        {
            if (golden != null)
                return golden;
            string path = Find(Directory.GetCurrentDirectory()) ?? Find(TestContext.CurrentContext.TestDirectory);
            if (path == null)
                throw new FileNotFoundException("no Goldens/World/glow_dump.json above " + Directory.GetCurrentDirectory());
            golden = (GDict)GodotJson.ParseString(File.ReadAllText(path, Encoding.UTF8));
            Assert.That(golden["pin"], Is.EqualTo(Pin), "glow_dump.json was made at the pin");
            return golden;
        }

        static string Find(string start)
        {
            for (string dir = start; dir != null; dir = Path.GetDirectoryName(dir))
            {
                string path = Path.Combine(dir, "Goldens", "World", "glow_dump.json");
                if (File.Exists(path))
                    return path;
            }
            return null;
        }
    }
}
