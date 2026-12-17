// Wardrobe lane (STEP 2): the fire's outline on NIGHT ALPHA himself (tests/bundle_unit.gd _aura_outline on main, 63d87e2,
// with tests/aura_silhouette.gd: AuraSilhouette.cs) and the silhouette that outline was drawn round (aura_silhouette.gd's
// bake against the one Godot's wrote: Goldens/Wardrobe/aura_stance.png, the Godot game's tools/media/aura_stance.png
// as its bake left it).
// The hero in STAND TALL as the lobby's camera sees him (the model where the lobby stands him, the solo view's camera,
// what he wears posed and projected onto the fire's quad as the aura's shader places it), at his shins, knees, forearms,
// upper arms and head, at two moments of the loop (the weight on each foot): the outline's brightest texel stands
// outside his body, at most 2.5 cm off, and inside the gap between his legs it stands in the gap, beside each leg. They
// fail when STAND TALL, the outfit, the lobby's camera or where the shader puts the quad change in Unity apart from
// the art Godot made (Godot bakes the silhouette again and makes the aura's textures: tests/aura_silhouette.gd,
// tools/media/make_aura.py; the art comes over as it is).
// Measured as Godot's bundle_unit measures it, with the outfits' bodies off (BundleBody.enabled false:
// CharacterModel.BodiesEnabled): NIGHT ALPHA in his pieces of character.glb, the outfit Godot's bake drew the outline
// round (aura_stance.png is cc4f139's, from before the outfits had bodies of their own, f706aaf).
using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Game;
using WolfArena.Game.World;
using Object = UnityEngine.Object;

namespace WolfArena.App.Tests
{
    public class AuraSilhouetteTests
    {
        const string FlamesArt = "Assets/WolfArena/Resources/Art/Aura/aura_flames.png";

        GameObject parent;

        [SetUp]
        public void SetUp()
        {
            CharacterModel.BodiesEnabled = false;       // bundle_unit's run: BundleBody.enabled = false
            parent = new GameObject("AuraSilhouetteTests");
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(parent);
            CharacterModel.BodiesEnabled = true;
        }

        /// <summary>A PNG's channel (0 red, 1 green, 2 blue; a grey picture's one value for each), the top row first as
        /// Godot counts its rows, read without the renderer.</summary>
        static byte[] Channel(string path, int channel, out int w, out int h)
        {
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            try
            {
                Assert.That(tex.LoadImage(File.ReadAllBytes(path)), Is.True, path + " loads");
                w = tex.width;
                h = tex.height;
                bool grey = tex.format == TextureFormat.R8 || tex.format == TextureFormat.R16 || tex.format == TextureFormat.Alpha8;
                Color32[] px = tex.GetPixels32();
                var o = new byte[w * h];
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        Color32 c = px[(h - 1 - y) * w + x];
                        o[y * w + x] = tex.format == TextureFormat.Alpha8 ? c.a : grey ? c.r : channel == 0 ? c.r : channel == 1 ? c.g : c.b;
                    }
                return o;
            }
            finally
            {
                Object.DestroyImmediate(tex);
            }
        }

        // the Goldens folder: the first one up from the working folder (the project folder in Unity)
        static string Golden(string area, string file)
        {
            for (var d = new DirectoryInfo(Directory.GetCurrentDirectory()); d != null; d = d.Parent)
            {
                string g = Path.Combine(d.FullName, "Goldens");
                if (Directory.Exists(g))
                    return Path.Combine(g, area, file);
            }
            throw new DirectoryNotFoundException("no Goldens folder above " + Directory.GetCurrentDirectory());
        }

        /// <summary>bundle_unit._aura_outline: the outline round STAND TALL stands just outside him.</summary>
        [Test]
        public void TheFiresBrightOutlineStandsJustOutsideHim()
        {
            byte[] green = Channel(FlamesArt, 1, out int iw, out int ih);
            AuraLayer l = AuraSilhouette.Flames();
            Vector2 size = l.Size, centre = l.Centre;
            float[] bands = { 0.3f, 0.55f, 1.1f, 1.35f, 1.7f };
            var outer = new Dictionary<int, Vector2>();
            var inner = new Dictionary<int, Vector2>();
            CharacterModel m = AuraSilhouette.Hero(parent.transform);
            Assert.That(m, Is.Not.Null, "NIGHT ALPHA's model (the character's GLB)");
            AuraSilhouette.Cam cam = AuraSilhouette.Camera();
            var tris = new List<int>();
            try
            {
                foreach (float f in new[] { 1.5f, 4.5f })
                {
                    AuraSilhouette.Pose(m, f);
                    AuraSilhouette.Frame frame = AuraSilhouette.QuadFrame(m, cam);
                    Vector3[] pts = AuraSilhouette.Posed(m, tris);
                    var q = new Vector2[pts.Length];
                    for (int v = 0; v < pts.Length; v++)
                    {
                        Vector2 uv = AuraSilhouette.ToQuad(frame, pts[v]);
                        q[v] = new Vector2((uv.x - 0.5f) * size.x, centre.y + (0.5f - uv.y) * size.y);
                    }
                    for (int i = 0; i + 2 < tris.Count; i += 3)
                    {
                        Vector2 a = q[tris[i]], b2 = q[tris[i + 1]], c = q[tris[i + 2]];
                        float y0 = Math.Min(a.y, Math.Min(b2.y, c.y));
                        float y1 = Math.Max(a.y, Math.Max(b2.y, c.y));
                        for (int bi = 0; bi < bands.Length; bi++)
                        {
                            float b = bands[bi];
                            if (b < y0 || b > y1)
                                continue;
                            Vector2 span = AuraSilhouette.RowSpan(a, b2, c, b);
                            Vector2 o = outer.TryGetValue(bi, out Vector2 was) ? was
                                : new Vector2(float.PositiveInfinity, float.NegativeInfinity);
                            outer[bi] = new Vector2(Math.Min(o.x, span.x), Math.Max(o.y, span.y));
                            if (b < 0.8f)
                            {
                                Vector2 n = inner.TryGetValue(bi, out Vector2 nw) ? nw
                                    : new Vector2(float.NegativeInfinity, float.PositiveInfinity);
                                if (span.y < 0f)
                                    n.x = Math.Max(n.x, span.y);
                                else if (span.x > 0f)
                                    n.y = Math.Min(n.y, span.x);
                                inner[bi] = n;
                            }
                        }
                    }
                }
            }
            finally
            {
                AuraSilhouette.Free(m);
            }
            // [the body's edge (m), the way out of the body (+1 to the right as seen)] at each band
            var worst = new Vector2(float.PositiveInfinity, float.NegativeInfinity);
            string where = "";
            bool ok = outer.Count == bands.Length && inner.Count == 2;
            for (int bi = 0; bi < bands.Length; bi++)
            {
                float b = bands[bi];
                if (!outer.TryGetValue(bi, out Vector2 ob))
                    continue;
                var edges = new List<(float x, int dir)> { (ob.x, -1), (ob.y, 1) };
                if (inner.TryGetValue(bi, out Vector2 ib))
                {
                    edges.Add((ib.x, 1));
                    edges.Add((ib.y, -1));
                }
                int row = Mathf.Clamp((int)((0.5f - (b - centre.y) / size.y) * ih), 0, ih - 1);
                foreach ((float xb, int dir) in edges)
                {
                    if (float.IsInfinity(xb))
                    {
                        ok = false;
                        where = $"{b:F2} m up: no edge";
                        continue;
                    }
                    int tb = (int)((xb / size.x + 0.5f) * iw);
                    int best = -1, at = tb;
                    for (int k = -2; k < 7; k++)
                    {
                        int tx = Mathf.Clamp(tb + k * dir, 0, iw - 1);
                        int g = green[row * iw + tx];
                        if (g > best)
                        {
                            best = g;
                            at = tx;
                        }
                    }
                    float off = (((at + 0.5f) / iw - 0.5f) * size.x - xb) * dir;
                    if (off < worst.x)
                        worst.x = off;
                    if (off > worst.y)
                    {
                        worst.y = off;
                        where = $"{b:F2} m up, " + (b < 0.8f && Math.Abs(xb) < 0.15f ? "inside the legs' gap" : "outside");
                    }
                    ok = ok && off >= -0.004f && off <= 0.025f;
                }
            }
            Assert.That(ok, Is.True, "the fire's bright outline stands just outside him, at his legs, arms and head and in the gap "
                + $"between his legs ({worst.x * 100f:F1} to {worst.y * 100f:F1} cm off; the most at {where}; "
                + $"{outer.Count} bands, {inner.Count} with the gap)");
        }

        /// <summary>aura_silhouette.gd's bake (run): the silhouette of STAND TALL through its loop, as Unity's lobby shows
        /// him, is the one Godot's bake made the fire's art round (tools/media/aura_stance.png), to about a texel of the
        /// fire's texture.</summary>
        [Test]
        public void TheBakeIsTheSilhouetteGodotDrewTheFireRound()
        {
            byte[] mask = AuraSilhouette.Bake(parent.transform, out int triangles);
            Assert.That(mask, Is.Not.Null, "NIGHT ALPHA's model (the character's GLB)");
            Vector2Int size = AuraSilhouette.TEX * AuraSilhouette.SS;
            Assert.That(mask.Length, Is.EqualTo(1024 * 2048), "TEX x SS");
            Assert.That(triangles, Is.GreaterThan(AuraSilhouette.FRAMES.Length * 1000), "every triangle he wears, at each frame");
            byte[] golden = Channel(Golden("Wardrobe", "aura_stance.png"), 0, out int gw, out int gh);
            Assert.That((gw, gh), Is.EqualTo((size.x, size.y)), "Godot's mask: the same size");
            // texel by texel of the fire's texture: inside where most of its SS x SS samples are
            int union = 0, both = 0, apart = 0;
            const int half = AuraSilhouette.SS * AuraSilhouette.SS / 2;
            for (int ty = 0; ty < AuraSilhouette.TEX.y; ty++)
                for (int tx = 0; tx < AuraSilhouette.TEX.x; tx++)
                {
                    int mine = 0, godots = 0;
                    for (int sy = 0; sy < AuraSilhouette.SS; sy++)
                        for (int sx = 0; sx < AuraSilhouette.SS; sx++)
                        {
                            int i = (ty * AuraSilhouette.SS + sy) * size.x + tx * AuraSilhouette.SS + sx;
                            if (mask[i] >= 128)
                                mine++;
                            if (golden[i] >= 128)
                                godots++;
                        }
                    bool a = mine > half, b = godots > half;
                    if (a || b)
                        union++;
                    if (a && b)
                        both++;
                    else if (a != b)
                        apart++;
                }
            int texels = AuraSilhouette.TEX.x * AuraSilhouette.TEX.y;
            Assert.That(union, Is.GreaterThan(texels / 10), "a body on the quad");
            Assert.That(union, Is.LessThan(texels / 2), "not the whole quad");
            double share = apart / (double)Math.Max(union, 1);
            Assert.That(share, Is.LessThan(0.05), $"Unity's silhouette and Godot's apart on {apart} of {union} texels ({share:P1}); "
                + $"together on {both}");
        }
    }
}
