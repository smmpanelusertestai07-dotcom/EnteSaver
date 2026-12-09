// GColor against Godot 4.7.2: every section of Goldens/Core/color.json (made by Godot itself with
// Goldens/Core/make_core.gd), bit for bit: Color.html and html_is_valid on good and bad codes (with Godot's error
// text), the game's Color("rrggbb") constants, darkened, lightened, lerp, to_html (also of channels no byte
// holds: NaN, infinities, values past int32 once times 255) and Color(c, alpha).
using System;
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;

namespace WolfArena.Core.Tests
{
    [TestFixture]
    [Category("Golden")]
    public sealed class GColorTests
    {
        RecordingLog log;
        static Dictionary<string, object> golden;

        [SetUp]
        public void SetUp()
        {
            log = new RecordingLog();
            Services.Reset();
            Services.Register<ILog>(log);
        }

        [TearDown]
        public void TearDown() => Services.Reset();

        static Dictionary<string, object> Golden => golden ?? (golden = Goldens.Load("color.json"));

        static List<object> Section(string name) => (List<object>)Golden[name];

        static List<object> L(object node) => (List<object>)node;

        static float F(object bits) => (float)Goldens.Bits(bits);

        static GColor C(object node) => new GColor(F(L(node)[0]), F(L(node)[1]), F(L(node)[2]), F(L(node)[3]));

        static string Show(float f) => ((double)f).ToString("R", CultureInfo.InvariantCulture);

        static string Show(GColor c) => "(" + Show(c.r) + ", " + Show(c.g) + ", " + Show(c.b) + ", " + Show(c.a) + ")";

        static void Same(Mismatches m, string label, string field, object expected, GColor actual)
        {
            m.Bits(label, field + ".r", Goldens.Bits(L(expected)[0]), actual.r);
            m.Bits(label, field + ".g", Goldens.Bits(L(expected)[1]), actual.g);
            m.Bits(label, field + ".b", Goldens.Bits(L(expected)[2]), actual.b);
            m.Bits(label, field + ".a", Goldens.Bits(L(expected)[3]), actual.a);
        }

        static readonly string[] Sections = { "html", "string_ctor", "named", "colors", "to_html_edge" };

        // lerp's weights (make_core.gd: for t in [0.0, 0.3, 0.5, 1.0, 2.0, -1.0]), narrowed to float32 as Godot does.
        static readonly double[] LerpWeights = { 0.0, 0.3, 0.5, 1.0, 2.0, -1.0 };

        [Test]
        public void ColorGoldenSectionsAreAllKnown()
        {
            var known = new HashSet<string>(StringComparer.Ordinal) { "about", "godot", "pin", "maker", "amounts" };
            known.UnionWith(Sections);
            long rows = 0;
            foreach (var kv in Golden)
            {
                Assert.That(known.Contains(kv.Key), "color.json has a section this test does not know: " + kv.Key);
                if (Array.IndexOf(Sections, kv.Key) >= 0) rows += L(kv.Value).Count;
            }
            foreach (string s in Sections) Assert.That(Golden.ContainsKey(s), "color.json has no section " + s);
            Assert.That(rows, Is.EqualTo(Goldens.IndexCount("color.json")), "rows against index.json");
            Assert.That((string)Golden["pin"], Is.EqualTo("19eeff1"));
        }

        [Test]
        public void HtmlAndHtmlIsValid()
        {
            var m = new Mismatches("color.json html");
            int n = 0;
            foreach (object node in Section("html"))
            {
                List<object> r = L(node);
                string code = Goldens.Text(r[0]);
                string label = Goldens.Quote(code);
                log.Clear();
                m.Value(label, "html_is_valid", (bool)r[1], GColor.HtmlIsValid(code));
                m.Log(label, "log of html_is_valid", new List<string>(), log.TakeProblems());
                Same(m, label, "html", r[2], GColor.Html(code));
                m.Log(label, "log", Goldens.Log(r[3]), log.TakeProblems());
                n++;
            }
            m.AssertNone(n);
        }

        [Test]
        public void TheGamesColorConstants()
        {
            var m = new Mismatches("color.json string_ctor");
            int n = 0;
            foreach (object node in Section("string_ctor"))
            {
                List<object> r = L(node);
                string code = (string)r[0];
                // Color("rrggbb") of a valid code is Color.html(code) (Godot's String constructor: html_is_valid,
                // then html; the game names no colour by name).
                Assert.That(GColor.HtmlIsValid(code), code);
                Same(m, code, "Color(text)", r[1], GColor.Html(code));
                Same(m, code, "Color.html(text)", r[2], GColor.Html(code));
                n++;
            }
            Assert.That(log.Problems, Is.Empty);
            m.AssertNone(n);
        }

        [Test]
        public void NamedConstants()
        {
            var m = new Mismatches("color.json named");
            var mine = new Dictionary<string, GColor>(StringComparer.Ordinal)
            {
                ["WHITE"] = GColor.WHITE,
                ["BLACK"] = GColor.BLACK,
                ["TRANSPARENT"] = GColor.TRANSPARENT,
            };
            int n = 0;
            foreach (object node in Section("named"))
            {
                List<object> r = L(node);
                string name = (string)r[0];
                Assert.That(mine.ContainsKey(name), "GColor has no constant " + name);
                Same(m, name, "value", r[1], mine[name]);
                n++;
            }
            m.AssertNone(n);
        }

        [Test]
        public void ToHtmlDarkenedLightenedLerpAndAlpha()
        {
            var m = new Mismatches("color.json colors");
            var amounts = new List<float>();
            foreach (object bits in L(Golden["amounts"])) amounts.Add(F(bits));
            int n = 0;
            foreach (object node in Section("colors"))
            {
                var r = (Dictionary<string, object>)node;
                GColor c = C(r["c"]);
                string label = Show(c);
                m.Text(label, "to_html", (string)r["to_html"], c.ToHtml());
                m.Text(label, "to_html(false)", (string)r["to_html_no_alpha"], c.ToHtml(false));
                for (int i = 0; i < amounts.Count; i++)
                {
                    Same(m, label, "darkened(" + Show(amounts[i]) + ")", L(r["darkened"])[i], c.Darkened(amounts[i]));
                    Same(m, label, "lightened(" + Show(amounts[i]) + ")", L(r["lightened"])[i], c.Lightened(amounts[i]));
                }
                GColor to = C(r["lerp_to"]);
                for (int i = 0; i < LerpWeights.Length; i++)
                    Same(m, label, "lerp(" + Show(to) + ", " + LerpWeights[i].ToString("R", CultureInfo.InvariantCulture) + ")",
                        L(r["lerp"])[i], c.Lerp(to, (float)LerpWeights[i]));
                Same(m, label, "Color(c, 0.25)", r["with_alpha_quarter"], c.WithAlpha(0.25f));
                n++;
            }
            Assert.That(log.Problems, Is.Empty);
            m.AssertNone(n);
        }

        [Test]
        public void ToHtmlOfChannelsNoByteHolds()
        {
            // round(v * 255) to an int as Godot's x86-64 build converts it (NaN and past int32: INT_MIN), then
            // clamped to 0..255: NaN, INF and 1e10 all write "00" (an ARM build would write "ff" for INF).
            var m = new Mismatches("color.json to_html_edge");
            int n = 0;
            foreach (object node in Section("to_html_edge"))
            {
                List<object> r = L(node);
                GColor c = C(r[0]);
                m.Text(Show(c), "to_html", (string)r[1], c.ToHtml());
                m.Text(Show(c), "to_html(false)", (string)r[2], c.ToHtml(false));
                n++;
            }
            m.AssertNone(n);
        }

        // --- what no golden needs ------------------------------------------------------------------------------

        [Test]
        public void EqualityIsGodotsExactCompare()
        {
            Assert.That(GColor.Html("#ff8000") == new GColor(1f, 128f / 255f, 0f), Is.True);
            Assert.That(new GColor(1f, 0.5f, 0f) != new GColor(1f, 0.5f, 0f, 0.5f), Is.True);
            Assert.That(new GColor(float.NaN, 0f, 0f) == new GColor(float.NaN, 0f, 0f), Is.False);
            Assert.That(new GColor(0f, 0f, 0f) == new GColor(-0f, 0f, 0f), Is.True);
            Assert.That(GColor.BLACK.Equals((object)new GColor(0f, 0f, 0f, 1f)), Is.True);
            Assert.That(GColor.BLACK.Equals((object)GVec3.ZERO), Is.False);
            var keys = new Dictionary<GColor, int> { [GColor.WHITE] = 1, [GColor.TRANSPARENT] = 2 };
            Assert.That(keys[new GColor(1f, 1f, 1f, 0f)], Is.EqualTo(2));
            Assert.That(GColor.WHITE.IsEqualApprox(new GColor(1f, 0.999995f, 1f)), Is.True);
            Assert.That(GColor.WHITE.IsEqualApprox(new GColor(1f, 0.99998f, 1f)), Is.False);
        }

        [Test]
        public void HtmlOfANullCodeIsTheEmptyCode()
        {
            // (a GDScript String is never null; the port treats null as "", which Godot answers quietly)
            Assert.That(GColor.Html(null) == new GColor(0f, 0f, 0f, 1f), Is.True);
            Assert.That(GColor.HtmlIsValid(null), Is.False);
            Assert.That(log.Problems, Is.Empty);
        }
    }
}
