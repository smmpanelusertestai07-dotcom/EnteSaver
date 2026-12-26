// EditMode tests of CanvasSum (hud lane), the number of a drawing by which a canvas of the match knows whether what it would
// draw is what is on the glass already (Canvas2D.OnlyWhenChanged). A change that is not in the number is a button or a number
// that stands still on the screen, so: every call of ICanvas2D and every argument of it counts, by its smallest step (found by
// reflection: a call or an argument added later is in the test by itself); the near misses, each pair a drawing and one that is
// almost it; two hundred thousand neighbours of one button have as many numbers; a text is as wide as the canvas makes it; and
// nothing is allocated.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace WolfArena.UI.Tests
{
    public class CanvasSumTests
    {
        static readonly Vector2 Screen1280 = new Vector2(1280f, 720f);

        UiFonts fonts;
        FontMetrics metrics;
        CanvasSum sum;
        Texture2D one, two;

        [OneTimeSetUp]
        public void Make()
        {
            fonts = new UiFonts();
            metrics = new FontMetrics(HudFonts.Of(fonts));
            sum = new CanvasSum(metrics);
            one = new Texture2D(8, 8);
            two = new Texture2D(8, 8);
        }

        [OneTimeTearDown]
        public void Free()
        {
            UnityEngine.Object.DestroyImmediate(one);
            UnityEngine.Object.DestroyImmediate(two);
            fonts.Dispose();
        }

        ulong Number(Action<ICanvas2D> draw, Vector2? size = null, float pixelsPerPoint = 1f, int fontsGiven = 1)
        {
            sum.Begin(size ?? Screen1280, pixelsPerPoint, fontsGiven);
            draw?.Invoke(sum);
            return sum.Value;
        }

        static float Next(float f) => BitConverter.Int32BitsToSingle(BitConverter.SingleToInt32Bits(f) + 1);

        // ------------------------------------------------------------------------------- every call, every argument

        /// ICanvas2D's calls that draw or set the transform: all but its size and the three that measure a text.
        static IEnumerable<MethodInfo> Calls() => typeof(ICanvas2D).GetMethods().Where(m => m.ReturnType == typeof(void));

        object Plain(Type type, int at)
        {
            if (type == typeof(Rect)) return new Rect(10f, 20f, 30f, 40f);
            if (type == typeof(Color)) return new Color(0.1f, 0.2f, 0.3f, 0.4f);
            if (type == typeof(Vector2)) return new Vector2(5f + at, 6f + at);
            if (type == typeof(float)) return 1.5f + at;
            if (type == typeof(int)) return 12 + at;
            if (type == typeof(bool)) return false;
            if (type == typeof(string)) return at == 0 ? "bold" : "READY";
            if (type == typeof(HAlign)) return HAlign.Left;
            if (type == typeof(Texture)) return one;
            if (type == typeof(Transform2D)) return new Transform2D(new Vector2(1f, 2f), new Vector2(3f, 4f), new Vector2(5f, 6f));
            if (type == typeof(IReadOnlyList<Vector2>)) return new[] { new Vector2(1f, 2f), new Vector2(3f, 4f), new Vector2(5f, 6f), new Vector2(7f, 8f) };
            if (type == typeof(IReadOnlyList<Color>)) return new[] { Color.red, Color.green, Color.blue, Color.white };
            throw new NotSupportedException("a call of ICanvas2D takes a " + type + ": the sum has to take it in, and this test to change it");
        }

        /// Everything that is `value` but for its smallest step, once for each part of it.
        IEnumerable<(string what, object value)> Steps(object value)
        {
            switch (value)
            {
                case Rect r:
                    yield return ("x", new Rect(Next(r.x), r.y, r.width, r.height));
                    yield return ("y", new Rect(r.x, Next(r.y), r.width, r.height));
                    yield return ("width", new Rect(r.x, r.y, Next(r.width), r.height));
                    yield return ("height", new Rect(r.x, r.y, r.width, Next(r.height)));
                    break;
                case Color c:
                    for (int i = 0; i < 4; i++)
                    {
                        Color d = c;
                        d[i] = Next(c[i]);
                        yield return ("channel " + i, d);
                    }
                    break;
                case Vector2 v:
                    yield return ("x", new Vector2(Next(v.x), v.y));
                    yield return ("y", new Vector2(v.x, Next(v.y)));
                    break;
                case float f:
                    yield return ("its last bit", Next(f));
                    yield return ("its sign", -f);
                    break;
                case int n:
                    yield return ("one more", n + 1);
                    break;
                case bool b:
                    yield return ("the other way", !b);
                    break;
                case string s:
                    yield return ("its last letter", s.Substring(0, s.Length - 1) + "#");
                    yield return ("its first letter", "#" + s.Substring(1));
                    yield return ("a letter more", s + " ");
                    yield return ("a letter less", s.Substring(0, s.Length - 1));
                    yield return ("empty", "");
                    yield return ("none", null);
                    break;
                case HAlign _:
                    yield return ("centre", HAlign.Center);
                    yield return ("right", HAlign.Right);
                    break;
                case Texture _:
                    yield return ("another picture", two);
                    yield return ("none", null);
                    break;
                case Transform2D t:
                    yield return ("x.x", new Transform2D(new Vector2(Next(t.X.x), t.X.y), t.Y, t.Origin));
                    yield return ("x.y", new Transform2D(new Vector2(t.X.x, Next(t.X.y)), t.Y, t.Origin));
                    yield return ("y.x", new Transform2D(t.X, new Vector2(Next(t.Y.x), t.Y.y), t.Origin));
                    yield return ("y.y", new Transform2D(t.X, new Vector2(t.Y.x, Next(t.Y.y)), t.Origin));
                    yield return ("origin.x", new Transform2D(t.X, t.Y, new Vector2(Next(t.Origin.x), t.Origin.y)));
                    yield return ("origin.y", new Transform2D(t.X, t.Y, new Vector2(t.Origin.x, Next(t.Origin.y))));
                    break;
                case Vector2[] points:
                    for (int i = 0; i < points.Length; i++)
                    {
                        Vector2[] x = (Vector2[])points.Clone(), y = (Vector2[])points.Clone();
                        x[i].x = Next(x[i].x);
                        y[i].y = Next(y[i].y);
                        yield return ("point " + i + " x", x);
                        yield return ("point " + i + " y", y);
                    }
                    yield return ("a point less", points.Take(points.Length - 1).ToArray());
                    yield return ("a point twice", points.Append(points[points.Length - 1]).ToArray());
                    yield return ("the other way round", points.Reverse().ToArray());
                    yield return ("no points", new Vector2[0]);
                    yield return ("none", null);
                    break;
                case Color[] colors:
                    for (int i = 0; i < colors.Length; i++)
                    {
                        for (int channel = 0; channel < 4; channel++)
                        {
                            var d = (Color[])colors.Clone();
                            d[i][channel] = Next(d[i][channel]);
                            yield return ("colour " + i + ", channel " + channel, d);
                        }
                    }
                    yield return ("a colour less", colors.Take(colors.Length - 1).ToArray());
                    yield return ("the other way round", colors.Reverse().ToArray());
                    yield return ("no colours", new Color[0]);
                    yield return ("none", null);
                    break;
                default:
                    throw new NotSupportedException("a " + value.GetType());
            }
        }

        object[] Arguments(MethodInfo call) => call.GetParameters().Select((p, i) => Plain(p.ParameterType, i)).ToArray();

        [Test]
        public void EveryArgumentOfEveryCallCountsByItsSmallestStep()
        {
            int calls = 0, steps = 0;
            foreach (MethodInfo call in Calls())
            {
                object[] plain = Arguments(call);
                ulong number = Number(ci => call.Invoke(ci, plain));
                Assert.That(Number(ci => call.Invoke(ci, plain)), Is.EqualTo(number), call + ": the same again");
                calls++;
                ParameterInfo[] parameters = call.GetParameters();
                for (int i = 0; i < plain.Length; i++)
                {
                    foreach ((string what, object value) in Steps(plain[i]))
                    {
                        var changed = (object[])plain.Clone();
                        changed[i] = value;
                        Assert.That(Number(ci => call.Invoke(ci, changed)), Is.Not.EqualTo(number), call.Name + ", " + parameters[i].Name + ": " + what);
                        steps++;
                    }
                }
            }
            Assert.That(calls, Is.EqualTo(16), "the calls of ICanvas2D that draw or set the transform");
            Assert.That(steps, Is.GreaterThan(200));
        }

        [Test]
        public void EveryCallHasANumberOfItsOwn()
        {
            var seen = new Dictionary<ulong, string> { [Number(null)] = "nothing drawn" };
            foreach (MethodInfo call in Calls())
            {
                object[] plain = Arguments(call);
                ulong number = Number(ci => call.Invoke(ci, plain));
                Assert.That(seen.TryGetValue(number, out string other), Is.False, call + " has the number of " + other);
                seen[number] = call.ToString();
            }
            // the calls that take the same things: only their kind tells them apart
            var a = new Vector2(1f, 2f);
            var points = new[] { a, new Vector2(3f, 4f) };
            Assert.That(Number(ci => ci.DrawPolyline(points, Color.red, 2f)), Is.Not.EqualTo(Number(ci => ci.DrawMultiline(points, Color.red, 2f))));
            Assert.That(Number(ci => ci.DrawSetTransform(a)), Is.Not.EqualTo(Number(ci => ci.DrawSetTransform(a, 0f, Vector2.one))));
            Assert.That(Number(ci => ci.DrawString("bold", a, "7", HAlign.Left, -1f, 20, Color.red)),
                Is.Not.EqualTo(Number(ci => ci.DrawStringOutline("bold", a, "7", HAlign.Left, -1f, 20, 0, Color.red))));
        }

        // ---------------------------------------------------------------------------------------- the near misses

        static void Text(ICanvas2D ci, string text, float x = 100f, string kind = "bold") =>
            ci.DrawString(kind, new Vector2(x, 100f), text, HAlign.Left, -1f, 20, Color.white);

        static void Dot(ICanvas2D ci, float x, float y = 50f) => ci.DrawCircle(new Vector2(x, y), 8f, Color.white, true, -1f, true);

        [Test]
        public void ADrawingThatIsAlmostTheOneOnTheGlassHasAnotherNumber()
        {
            var a = new Vector2(1f, 2f);
            var b = new Vector2(3f, 4f);
            var c = new Vector2(5f, 6f);
            var pairs = new (string what, Action<ICanvas2D> first, Action<ICanvas2D> second)[]
            {
                ("two texts swapped", ci => { Text(ci, "30", 100f); Text(ci, "120", 200f); }, ci => { Text(ci, "120", 100f); Text(ci, "30", 200f); }),
                ("two digits swapped", ci => Text(ci, "12"), ci => Text(ci, "21")),
                ("a letter gone over to the next text", ci => { Text(ci, "AB"); Text(ci, "C"); }, ci => { Text(ci, "A"); Text(ci, "BC"); }),
                ("a letter five places on", ci => Text(ci, "PLAYER ONE"), ci => Text(ci, "PLAYER ONF")),
                ("an empty text and none", ci => Text(ci, ""), ci => Text(ci, null)),
                ("an empty text and no call", ci => Text(ci, ""), null),
                ("a text and its face changed", ci => Text(ci, "bold", 100f, "number"), ci => Text(ci, "number", 100f, "bold")),
                ("a call left out", ci => { Dot(ci, 1f); Dot(ci, 2f); }, ci => Dot(ci, 1f)),
                ("a call made twice", ci => Dot(ci, 1f), ci => { Dot(ci, 1f); Dot(ci, 1f); }),
                ("two calls exchanged", ci => { Dot(ci, 1f); Dot(ci, 2f); }, ci => { Dot(ci, 2f); Dot(ci, 1f); }),
                ("across and down exchanged", ci => Dot(ci, 40f, 50f), ci => Dot(ci, 50f, 40f)),
                ("two points moved by the same step", ci => { Dot(ci, 1f); Dot(ci, 2f); }, ci => { Dot(ci, 2f); Dot(ci, 3f); }),
                ("one step there, one step back", ci => { Dot(ci, 1f); Dot(ci, 2f); }, ci => { Dot(ci, Next(1f)); Dot(ci, BitConverter.Int32BitsToSingle(BitConverter.SingleToInt32Bits(2f) - 1)); }),
                ("0 and -0", ci => Dot(ci, 0f), ci => Dot(ci, -0f)),
                ("a point gone over to the next line", ci => { ci.DrawPolyline(new[] { a, b }, Color.red); ci.DrawPolyline(new[] { c }, Color.red); },
                    ci => { ci.DrawPolyline(new[] { a }, Color.red); ci.DrawPolyline(new[] { b, c }, Color.red); }),
                ("the transform put back a call later", ci => { ci.DrawSetTransform(a); Dot(ci, 1f); ci.ResetTransform(); Dot(ci, 2f); },
                    ci => { ci.DrawSetTransform(a); Dot(ci, 1f); Dot(ci, 2f); ci.ResetTransform(); }),
                ("a full bar and an empty one", ci => ci.DrawRect(new Rect(0f, 0f, 90f, 8f), Color.white), ci => ci.DrawRect(new Rect(0f, 0f, 0f, 8f), Color.white)),
                ("a colour seen through a little less", ci => ci.DrawRect(new Rect(0f, 0f, 9f, 9f), new Color(1f, 1f, 1f, 0.5f)),
                    ci => ci.DrawRect(new Rect(0f, 0f, 9f, 9f), new Color(1f, 1f, 1f, Next(0.5f)))),
            };
            foreach ((string what, Action<ICanvas2D> first, Action<ICanvas2D> second) in pairs)
            {
                ulong n = Number(first), m = Number(second);
                Assert.That(m, Is.Not.EqualTo(n), what);
                Assert.That(Number(first), Is.EqualTo(n), what + ": the first again");
                Assert.That(Number(second), Is.EqualTo(m), what + ": the second again");
            }
        }

        [Test]
        public void TheCanvasItIsDrawnOnCounts()
        {
            void Draw(ICanvas2D ci) => Dot(ci, 40f);
            ulong number = Number(Draw);
            Assert.That(Number(Draw, new Vector2(1280f, Next(720f))), Is.Not.EqualTo(number), "its size");
            Assert.That(Number(Draw, new Vector2(720f, 1280f)), Is.Not.EqualTo(number), "turned");
            Assert.That(Number(Draw, null, 1.5f), Is.Not.EqualTo(number), "its pixels per point (thin lines, the sizes of texts)");
            Assert.That(Number(Draw, null, 1f, 2), Is.Not.EqualTo(number), "fonts given to it again");
            Assert.That(Number(ci => Assert.That(ci.Size, Is.EqualTo(new Vector2(1600f, 720f))), new Vector2(1600f, 720f)), Is.Not.EqualTo(Number(null)));
        }

        /// The kinds stand for other font assets (another set of fonts behind the same object, as a language brings it).
        sealed class Swapped : IUiFonts
        {
            readonly IUiFonts inner;
            public bool On;

            public Swapped(IUiFonts inner) => this.inner = inner;

            string Kind(string kind) => !On ? kind : kind == "bold" ? "title" : kind == "title" ? "bold" : kind;
            public Font Font(string kind = "bold") => inner.Font(Kind(kind));
            public UnityEngine.TextCore.Text.FontAsset FontAsset(string kind = "bold") => inner.FontAsset(Kind(kind));
            public FontStyle Style(string kind = "bold") => inner.Style(Kind(kind));
        }

        [Test]
        public void AnotherFontBehindATextCounts()
        {
            var swapped = new Swapped(fonts);
            var other = new CanvasSum(new FontMetrics(HudFonts.Of(swapped)));
            Assert.That(swapped.FontAsset("bold"), Is.Not.SameAs(swapped.FontAsset("title")), "two assets to swap");
            ulong Of()
            {
                other.Begin(Screen1280, 1f, 1);
                Text(other, "READY");
                return other.Value;
            }
            ulong before = Of();
            swapped.On = true;
            Assert.That(Of(), Is.Not.EqualTo(before));
            swapped.On = false;
            Assert.That(Of(), Is.EqualTo(before));
        }

        [Test]
        public void APictureCountsByWhatIsInItNow()
        {
            var t = new Texture2D(8, 8);
            try
            {
                void Draw(ICanvas2D ci) => ci.DrawTextureRect(t, new Rect(0f, 0f, 8f, 8f), Color.white);
                void Part(ICanvas2D ci) => ci.DrawTextureRectRegion(t, new Rect(0f, 0f, 8f, 8f), new Rect(0f, 0f, 4f, 4f), Color.white);
                ulong whole = Number(Draw), part = Number(Part);
                Assert.That(Number(Draw), Is.EqualTo(whole));
                t.SetPixel(1, 1, Color.red);
                t.Apply();
                Assert.That(Number(Draw), Is.Not.EqualTo(whole), "other pixels in the same picture");
                Assert.That(Number(Part), Is.Not.EqualTo(part));
                whole = Number(Draw);
                part = Number(Part);
                Assert.That(t.Reinitialize(16, 8), Is.True);
                t.Apply();
                Assert.That(Number(Draw), Is.Not.EqualTo(whole), "another size");
                Assert.That(Number(Part), Is.Not.EqualTo(part));
                whole = Number(Draw);
                UnityEngine.Object.DestroyImmediate(t);
                ulong gone = Number(Draw);
                Assert.That(gone, Is.Not.EqualTo(whole), "gone");
                Assert.That(gone, Is.EqualTo(Number(ci => ci.DrawTextureRect(null, new Rect(0f, 0f, 8f, 8f), Color.white))), "as one that never was: both draw nothing");
            }
            finally
            {
                if (t != null)
                    UnityEngine.Object.DestroyImmediate(t);
            }
        }

        // -------------------------------------------------------------------------------------- how it is mixed

        [Test]
        public void TwoHundredThousandNeighboursHaveAsManyNumbers()
        {
            // A button moved, tinted, grown and counted down in the smallest steps a HUD makes, as many as chance would already
            // give the same half of a number to a few times: the whole number never repeats, and neither half repeats more often
            // than chance has it (about 5 of 200,000 in 32 bits), so nothing of a change is lost on the way.
            const int N = 200000;
            var whole = new HashSet<ulong>();
            var low = new HashSet<uint>();
            var high = new HashSet<uint>();
            var glyph = one;
            var place = new Vector2(1000f, 500f);
            for (int i = 0; i < N; i++)
            {
                int k = i / 8;
                sum.Begin(Screen1280, 1f, 1);
                Vector2 at = place + (i % 8 == 0 ? new Vector2(k / 256f, 0f) : i % 8 == 1 ? new Vector2(0f, (k + 1) / 256f) : i % 8 == 2 ? new Vector2((k + 1) / 256f, (k + 1) / 256f) : Vector2.zero);
                float alpha = i % 8 == 3 ? (k + 1) / 65536f : 0.44f;
                float radius = i % 8 == 4 ? 40f + (k + 1) / 1024f : 40f;
                string count = i % 8 == 5 ? (k + 100000).ToString(System.Globalization.CultureInfo.InvariantCulture) : "3";
                float turn = i % 8 == 6 ? (k + 1) / 8192f : 0f;
                float sweep = i % 8 == 7 ? (k + 1) / 8192f : 6.28f;
                sum.DrawCircle(at, radius, new Color(0.075f, 0.08f, 0.09f, alpha), true, -1f, true);
                sum.DrawTextureRect(glyph, new Rect(at.x - 20f, at.y - 20f, 40f, 40f), Color.white);
                sum.DrawArc(at, radius, turn, turn + sweep, 72, Color.white, 2f, true);
                sum.DrawString("bold", at, count, HAlign.Left, -1f, 20, Color.white);
                whole.Add(sum.Value);
                low.Add((uint)sum.Value);
                high.Add((uint)(sum.Value >> 32));
            }
            Assert.That(whole.Count, Is.EqualTo(N));
            Assert.That(N - low.Count, Is.LessThan(30), "the lower half");
            Assert.That(N - high.Count, Is.LessThan(30), "the upper half");
        }

        // ------------------------------------------------------------------------------- texts, and the frame's cost

        [Test]
        public void ATextIsAsWideAsTheCanvasMakesIt()
        {
            var canvas = new Canvas2D(fonts) { Size = Screen1280, PixelsPerPoint = 1.5f };
            canvas.Rebuild();
            var own = new CanvasSum(canvas.Metrics);
            foreach (string kind in new[] { "bold", "semi", "number", "light", "title" })
            {
                foreach (int size in new[] { 11, 20, 43 })
                {
                    Assert.That(own.StringWidth(kind, "HOLD TO FIRE 30/120", size), Is.EqualTo(canvas.StringWidth(kind, "HOLD TO FIRE 30/120", size)).And.GreaterThan(0f), kind);
                    Assert.That(own.FontAscent(kind, size), Is.EqualTo(canvas.FontAscent(kind, size)).And.GreaterThan(0f), kind);
                    Assert.That(own.FontDescent(kind, size), Is.EqualTo(canvas.FontDescent(kind, size)), kind);
                }
                Assert.That(own.StringWidth(kind, "", 20), Is.EqualTo(0f));
                Assert.That(own.StringWidth(kind, null, 20), Is.EqualTo(0f));
            }
        }

        [Test]
        public void ADrawingAddedUpAllocatesNothing()
        {
            var array = new[] { new Vector2(1f, 2f), new Vector2(3f, 4f), new Vector2(5f, 6f) };
            var list = new List<Vector2>(array);
            var colors = new[] { Color.red, Color.green, Color.blue };
            ulong all = 0;
            QuietFrame.AllocatesNothing(() =>
            {
                sum.Begin(Screen1280, 1.5f, 1);
                for (int i = 0; i < 20; i++)
                {
                    sum.DrawRect(new Rect(i, 0f, 10f, 10f), Color.red);
                    HudDraw.Button(sum, new Vector2(100f + i, 50f), 30.0, one, 0.8, false, true);
                    sum.DrawPolyline(array, Color.red, 2f, true);
                    sum.DrawColoredPolygon(list, Color.red);
                    sum.DrawPolygon(array, colors);
                    sum.DrawTextureRectRegion(one, new Rect(0f, 0f, 8f, 8f), new Rect(0f, 0f, 4f, 4f), Color.white);
                    HudDraw.Text(sum, "READY 30/120", new Vector2(10f, 20f), 20, Color.white, 1, 3);
                    sum.DrawSetTransformMatrix(Transform2D.Identity);
                    sum.ResetTransform();
                }
                all ^= sum.Value;
            }, "a drawing added up");
            Assert.That(all, Is.Not.EqualTo(1UL));
        }
    }
}
