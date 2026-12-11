// The coins lane's: QrSvg against Godot's own pictures of the same SVGs (Goldens/Coins: qr_cases.json holds the SVGs,
// qr.json Godot 4.7.2's pictures of them, made by make_qr.gd: lobby_buy.gd qr_texture for a case of mode "texture",
// Image.load_svg_from_buffer for mode "scale"). Every case: a picture or none as Godot, of Godot's size. A case with
// no anti-aliased edge: Godot's bytes exactly. A case with anti-aliased edges (curves, slanted or stroked outlines:
// ThorVG's own coverage maths there is not copied): each pixel near Godot's, on average very near.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using NUnit.Framework;

namespace WolfArena.Server.Tests
{
    /// <summary>A golden suite (AGENTS.txt GOLDEN SUITES): plain .NET and Goldens/Coins only. Its one library call
    /// beyond the BCL's basics, DeflateStream (qr.json's pictures are zlib'd), is native code under IL2CPP too
    /// (libil2cpp's DeflateStreamNative icalls on its own zlib), so the goldens runner can run it on a phone.</summary>
    [Category("Golden")]
    public class QrSvgGoldenTests
    {
        /// <summary>An anti-aliased case's pixels: the largest difference (0..255, premultiplied) and the mean.</summary>
        const int AA_MAX = 40;

        const double AA_MEAN = 2.0;

        sealed class Case
        {
            public string Name, Svg, Mode;
            public double Scale;
            public bool Aa, Ok;
            public int W, H;
            public byte[] Rgba;
        }

        static List<Case> cases;

        static Dictionary<string, object> Read(string file)
        {
            string text = File.ReadAllText(Path.Combine(Golden.Root(), "Coins", file), new UTF8Encoding(false));
            return (Dictionary<string, object>)Golden.Json.Parse(text);
        }

        /// <summary>A zlib stream's bytes (Godot's compress(COMPRESSION_DEFLATE)): its 2-byte header skipped.</summary>
        static byte[] Inflate(byte[] zlib)
        {
            using (var input = new MemoryStream(zlib, 2, zlib.Length - 2))
            using (var deflate = new DeflateStream(input, CompressionMode.Decompress))
            using (var output = new MemoryStream())
            {
                deflate.CopyTo(output);
                return output.ToArray();
            }
        }

        static List<Case> Cases()
        {
            if (cases != null)
                return cases;
            Dictionary<string, object> made = Read("qr.json");
            Assert.That(made["godot"], Is.EqualTo("4.7.2-stable (official)"));
            var pictures = new Dictionary<string, Dictionary<string, object>>(StringComparer.Ordinal);
            foreach (object row in (List<object>)made["cases"])
            {
                var r = (Dictionary<string, object>)row;
                pictures[(string)r["name"]] = r;
            }
            var all = new List<Case>();
            foreach (object row in (List<object>)Read("qr_cases.json")["cases"])
            {
                var c = (Dictionary<string, object>)row;
                string name = (string)c["name"];
                Assert.That(pictures.ContainsKey(name), Is.True, name + " has Godot's picture");
                Dictionary<string, object> p = pictures[name];
                var one = new Case
                {
                    Name = name,
                    Svg = (string)c["svg"],
                    Mode = (string)c["mode"],
                    Scale = c.TryGetValue("scale", out object s) && s != null ? Convert.ToDouble(s, CultureInfo.InvariantCulture) : 1.0,
                    Aa = (bool)c["aa"],
                    Ok = (bool)p["ok"],
                    W = (int)(long)p["w"],
                    H = (int)(long)p["h"],
                };
                one.Rgba = one.Ok ? Inflate(Convert.FromBase64String((string)p["rgba"])) : new byte[0];
                all.Add(one);
            }
            Assert.That(all.Count, Is.EqualTo(pictures.Count), "a picture for every case and a case for every picture");
            cases = all;
            return all;
        }

        static QrImage Mine(Case c)
        {
            byte[] svg = Encoding.UTF8.GetBytes(c.Svg);
            return c.Mode == "texture" ? QrSvg.FromBase64(Convert.ToBase64String(svg)) : QrSvg.Render(svg, c.Scale);
        }

        [Test]
        public void EveryCaseIsGodotsSize()
        {
            List<Case> all = Cases();
            Assert.That(all.Count, Is.EqualTo(52));
            var wrong = new List<string>();
            foreach (Case c in all)
            {
                QrImage img = Mine(c);
                string mine = img == null ? "none" : img.Width + "x" + img.Height;
                string godot = c.Ok ? c.W + "x" + c.H : "none";
                if (mine != godot)
                    wrong.Add(c.Name + ": " + mine + ", Godot's " + godot);
                else if (img != null)
                    Assert.That(img.Rgba.Length, Is.EqualTo(c.Rgba.Length), c.Name);
            }
            Assert.That(wrong, Is.Empty);
        }

        [Test]
        public void CrispCasesAreGodotsBytes()
        {
            int n = 0;
            var wrong = new List<string>();
            foreach (Case c in Cases())
            {
                if (c.Aa || !c.Ok)
                    continue;
                n++;
                QrImage img = Mine(c);
                if (img == null || img.Width != c.W || img.Height != c.H)
                {
                    wrong.Add(c.Name + ": the size");
                    continue;
                }
                for (int i = 0; i < c.Rgba.Length; i += 4)
                {
                    if (img.Rgba[i] != c.Rgba[i] || img.Rgba[i + 1] != c.Rgba[i + 1] || img.Rgba[i + 2] != c.Rgba[i + 2] || img.Rgba[i + 3] != c.Rgba[i + 3])
                    {
                        int px = i / 4;
                        wrong.Add(c.Name + ": pixel " + px % c.W + "," + px / c.W + " " + img.At(px % c.W, px / c.W).ToString("x8")
                            + ", Godot's " + ((uint)c.Rgba[i] << 24 | (uint)c.Rgba[i + 1] << 16 | (uint)c.Rgba[i + 2] << 8 | c.Rgba[i + 3]).ToString("x8"));
                        break;
                    }
                }
            }
            Assert.That(n, Is.EqualTo(42), "the cases with no anti-aliased edge");
            Assert.That(wrong, Is.Empty);
        }

        [Test]
        public void AntiAliasedCasesAreNearGodots()
        {
            int n = 0;
            var wrong = new List<string>();
            foreach (Case c in Cases())
            {
                if (!c.Aa)
                    continue;
                n++;
                QrImage img = Mine(c);
                Assert.That(img, Is.Not.Null, c.Name);
                Assert.That(img.Width * 10000 + img.Height, Is.EqualTo(c.W * 10000 + c.H), c.Name);
                int max = 0;
                long sum = 0;
                for (int i = 0; i < c.Rgba.Length; i += 4)
                {
                    int a = c.Rgba[i + 3], b = img.Rgba[i + 3];
                    int d = Math.Abs(a - b);
                    for (int k = 0; k < 3; k++)
                        d = Math.Max(d, Math.Abs(c.Rgba[i + k] * a / 255 - img.Rgba[i + k] * b / 255));
                    max = Math.Max(max, d);
                    sum += d;
                }
                double mean = (double)sum / (c.Rgba.Length / 4);
                if (max > AA_MAX || mean > AA_MEAN)
                    wrong.Add(c.Name + ": max " + max + ", mean " + mean.ToString("0.00", CultureInfo.InvariantCulture));
            }
            Assert.That(n, Is.EqualTo(9), "the cases with anti-aliased edges");
            Assert.That(wrong, Is.Empty);
        }

        [Test]
        public void TheQrsAreGodotsWhereItMatters()
        {
            // the four QR cases' every module centre and the pictures' crisp parts: the dark and light of the QR
            // exactly Godot's wherever Godot's pixel is wholly dark or wholly light
            foreach (Case c in Cases())
            {
                if (!c.Name.StartsWith("q_", StringComparison.Ordinal))
                    continue;
                QrImage img = Mine(c);
                int differ = 0;
                for (int i = 0; i < c.Rgba.Length; i += 4)
                {
                    bool whole = c.Rgba[i + 3] == 255 && (c.Rgba[i] == 0 || c.Rgba[i] == 255) || c.Rgba[i + 3] == 0;
                    if (!whole)
                        continue;
                    if (Math.Abs(img.Rgba[i + 3] - c.Rgba[i + 3]) > 128 || Math.Abs(img.Rgba[i] * img.Rgba[i + 3] / 255 - c.Rgba[i] * c.Rgba[i + 3] / 255) > 128)
                        differ++;
                }
                Assert.That(differ, Is.EqualTo(0), c.Name);
            }
        }
    }
}
