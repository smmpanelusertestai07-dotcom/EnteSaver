// EditMode tests of RecordingCanvas (hud lane): it records every ICanvas2D call by Godot's method and parameter
// names, the names Godot's own recorders wrote into the goldens, so that a ported _draw() can be compared with what
// the Godot code drew (here: every call of hud_draw_calls.json replayed and compared).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using NUnit.Framework;
using UnityEngine;

namespace WolfArena.UI.Tests
{
    public class RecordingCanvasTests
    {
        sealed class HalfEm : ITextMetrics
        {
            public float StringWidth(string fontKind, string text, int fontSize) => 0.5f * fontSize * text.Length;
            public float Ascent(string fontKind, int fontSize) => 0.75f * fontSize;
            public float Descent(string fontKind, int fontSize) => 0.25f * fontSize;
        }

        /// One call of each ICanvas2D method.
        static void EveryCall(ICanvas2D c, Texture texture)
        {
            var pts = new[] { Vector2.zero, new Vector2(10f, 0f), new Vector2(0f, 10f), new Vector2(10f, 10f) };
            c.DrawRect(new Rect(1f, 2f, 3f, 4f), Color.red, false, 2f, true);
            c.DrawCircle(new Vector2(5f, 6f), 7f, Color.green, true, -1f, true);
            c.DrawArc(new Vector2(5f, 6f), 7f, 0.5f, 1.5f, 12, Color.blue, 1.2f, true);
            c.DrawLine(Vector2.zero, Vector2.one, Color.white, 3f);
            c.DrawPolyline(pts, Color.white, 2f, true);
            c.DrawMultiline(pts, Color.white, 1.6f, true);
            c.DrawColoredPolygon(pts, Color.black);
            c.DrawPolygon(pts, new[] { Color.red, Color.green, Color.blue, Color.white });
            c.DrawString("number", new Vector2(1f, 2f), "12", HAlign.Center, 40f, 19, Color.white);
            c.DrawStringOutline("number", new Vector2(1f, 2f), "12", HAlign.Center, 40f, 19, 2, Color.black);
            c.DrawTextureRect(texture, new Rect(0f, 0f, 8f, 8f), Color.white);
            c.DrawTextureRectRegion(texture, new Rect(0f, 0f, 8f, 8f), new Rect(0f, 0f, 1f, 1f), Color.white);
            c.DrawSetTransform(new Vector2(3f, 4f), 0.25f, new Vector2(2f, 2f));
            c.DrawSetTransform(new Vector2(3f, 4f));
            c.DrawSetTransformMatrix(Transform2D.Identity);
            c.ResetTransform();
        }

        [Test]
        public void RecordsEveryCallByGodotsNames()
        {
            // the parameter names Godot's recorders wrote: make_hud.gd's (the HUD's calls) and make_canvas.gd's
            var godot = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
            foreach (var file in new[] { "hud_draw_calls.json", "canvas_bounds.json" })
                foreach (var c in CanvasGolden.Cases(CanvasGolden.Load("Hud", file)))
                    foreach (var d in CanvasGolden.Calls(c))
                    {
                        var names = new HashSet<string>(d.Keys, StringComparer.Ordinal);
                        names.Remove("op");
                        string op = (string)d["op"];
                        if (godot.TryGetValue(op, out var had))
                            Assert.That(names.SetEquals(had), Is.True, op + " written with two sets of names");
                        else
                            godot[op] = names;
                    }
            Assert.That(godot.Count, Is.EqualTo(14));
            // the one no golden has, by Godot's own signature
            godot["reset_transform"] = new HashSet<string>();

            var texture = new Texture2D(2, 2) { name = "v_fire" };
            try
            {
                var rec = new RecordingCanvas();
                EveryCall(rec, texture);
                Assert.That(rec.Calls.Count, Is.EqualTo(16));
                var seen = new HashSet<string>(StringComparer.Ordinal);
                foreach (var call in rec.Calls)
                {
                    Assert.That(godot.ContainsKey(call.Op), Is.True, call.Op + " is no Godot call");
                    Assert.That(call.Names, Is.EquivalentTo(godot[call.Op]), call.Op);
                    Assert.That(call.Values.Length, Is.EqualTo(call.Names.Length), call.Op);
                    seen.Add(call.Op);
                }
                Assert.That(seen, Is.EquivalentTo(godot.Keys), "every call recorded");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(texture);
            }
        }

        [Test]
        public void RecordsWhatTheGodotHudDrew()
        {
            // every call scripts/hud_draw.gd's helpers made in Godot, replayed: recorded, it is Godot's call again
            var textures = new Dictionary<string, Texture>(StringComparer.Ordinal);
            Texture Named(string name)
            {
                if (!textures.TryGetValue(name, out var t))
                    textures[name] = t = new Texture2D(2, 2) { name = name };
                return t;
            }
            try
            {
                int calls = 0;
                foreach (var c in CanvasGolden.Cases(CanvasGolden.Load("Hud", "hud_draw_calls.json")))
                {
                    var rec = new RecordingCanvas();
                    var golden = CanvasGolden.Calls(c);
                    foreach (var d in golden)
                        CanvasGolden.Apply(rec, d, Named);
                    Assert.That(rec.Calls.Count, Is.EqualTo(golden.Count), (string)c["fn"]);
                    for (int i = 0; i < golden.Count; i++)
                        Assert.That(CanvasGolden.Mismatch(rec.Calls[i], golden[i], 1e-6f), Is.Null, (string)c["fn"]);
                    calls += golden.Count;
                }
                Assert.That(calls, Is.GreaterThan(100));
            }
            finally
            {
                foreach (var t in textures.Values)
                    UnityEngine.Object.DestroyImmediate(t);
            }
        }

        [Test]
        public void ACallMadeOfOtherNumbersIsNotGodots()
        {
            var golden = new Dictionary<string, object>(StringComparer.Ordinal)
            {
                ["op"] = "draw_line", ["from"] = new List<object> { 0.0, 0.0 }, ["to"] = new List<object> { 10.0, 0.0 },
                ["color"] = new List<object> { 1.0, 1.0, 1.0, 1.0 }, ["width"] = 2.0, ["antialiased"] = true,
            };
            var rec = new RecordingCanvas();
            rec.DrawLine(Vector2.zero, new Vector2(10f, 0f), Color.white, 2f, true);
            rec.DrawLine(Vector2.zero, new Vector2(10f, 0.001f), Color.white, 2f, true);
            rec.DrawLine(Vector2.zero, new Vector2(10f, 0f), Color.white, 2f, false);
            rec.DrawPolyline(new[] { Vector2.zero, new Vector2(10f, 0f) }, Color.white, 2f, true);
            Assert.That(CanvasGolden.Mismatch(rec.Calls[0], golden, 1e-6f), Is.Null);
            Assert.That(CanvasGolden.Mismatch(rec.Calls[1], golden, 1e-6f), Does.Contain(" to: "));
            Assert.That(CanvasGolden.Mismatch(rec.Calls[2], golden, 1e-6f), Does.Contain(" antialiased: "));
            Assert.That(CanvasGolden.Mismatch(rec.Calls[3], golden, 1e-6f), Does.StartWith("op draw_polyline"));
        }

        [Test]
        public void KeepsItsOwnCopyOfEveryList()
        {
            var pts = new List<Vector2> { Vector2.zero, Vector2.one, new Vector2(2f, 0f) };
            var colors = new List<Color> { Color.red, Color.green, Color.blue };
            var rec = new RecordingCanvas();
            rec.DrawPolygon(pts, colors);
            pts[0] = new Vector2(9f, 9f);
            colors[0] = Color.black;
            Assert.That(((Vector2[])rec.Calls[0]["points"])[0], Is.EqualTo(Vector2.zero));
            Assert.That(((Color[])rec.Calls[0]["colors"])[0], Is.EqualTo(Color.red));
            Assert.That(((Vector2[])rec.Calls[0]["uvs"]).Length, Is.EqualTo(0));
            Assert.That(rec.Calls[0]["texture"], Is.Null);
            Assert.That(rec.Calls[0].Has("color"), Is.False);
            Assert.Throws<KeyNotFoundException>(() => _ = rec.Calls[0]["color"]);
        }

        [Test]
        public void RecordsGodotsDefaultsAndAsksItsMetrics()
        {
            var rec = new RecordingCanvas(new HalfEm());
            rec.DrawSetTransform(new Vector2(3f, 4f));
            rec.DrawString("number", Vector2.zero, "12", HAlign.Right, 40f, 19, Color.white);
            Assert.That(rec.Calls[0]["rotation"], Is.EqualTo(0f));
            Assert.That(rec.Calls[0]["scale"], Is.EqualTo(Vector2.one));
            Assert.That(rec.Calls[1]["alignment"], Is.EqualTo(2), "Godot's HORIZONTAL_ALIGNMENT_RIGHT");
            Assert.That(rec.Calls[1]["font"], Is.EqualTo("number"));
            Assert.That(rec.StringWidth("number", "12", 19), Is.EqualTo(19f));
            Assert.That(new RecordingCanvas().StringWidth("number", "12", 19), Is.EqualTo(0f));
            Assert.That(rec.FontAscent("number", 20), Is.EqualTo(15f));
            Assert.That(rec.FontDescent("number", 20), Is.EqualTo(5f));
            Assert.That(new RecordingCanvas().FontAscent("number", 20), Is.EqualTo(0f));
            Assert.That(new RecordingCanvas().FontDescent("number", 20), Is.EqualTo(0f));
            Assert.That(rec.Size, Is.EqualTo(new Vector2(1280f, 720f)), "the design canvas");
            rec.Clear();
            Assert.That(rec.Calls.Count, Is.EqualTo(0));
        }

        [Test]
        public void PrintsTheSameInEveryCulture()
        {
            var rec = new RecordingCanvas();
            rec.DrawLine(new Vector2(0.5f, 1.25f), new Vector2(1000.5f, 2f), new Color(1f, 0.5f, 0.25f, 1f), 1.5f, true);
            var culture = Thread.CurrentThread.CurrentCulture;
            try
            {
                Thread.CurrentThread.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
                Assert.That(rec.Calls[0].ToString(), Is.EqualTo(
                    "draw_line(from=(0.5, 1.25), to=(1000.5, 2), color=Color(1, 0.5, 0.25, 1), width=1.5, antialiased=true)"));
            }
            finally
            {
                Thread.CurrentThread.CurrentCulture = culture;
            }
        }
    }
}
