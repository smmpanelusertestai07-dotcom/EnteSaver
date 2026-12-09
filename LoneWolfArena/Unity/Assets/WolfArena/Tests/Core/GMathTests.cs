// GMath against Godot 4.7.2: every section of Goldens/Core/math.json (made by Godot itself with
// Goldens/Core/make_core.gd), bit for bit: @GlobalScope's rounding, snapping, modulo, wrapping, clamping,
// interpolation, easing and comparison functions, the conversions to int (with the x86-64 answers past int64),
// posmod's error, and GDScript's int arithmetic (C#'s unchecked long operators).
using System;
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;

namespace WolfArena.Core.Tests
{
    [TestFixture]
    [Category("Golden")]
    public sealed class GMathTests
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

        static List<object> Section(string name)
        {
            if (golden == null) golden = Goldens.Load("math.json");
            return (List<object>)golden[name];
        }

        static double D(object node) => Goldens.Bits(node);

        static long L(object node) => Goldens.I64(node);

        static string Show(double x) => Goldens.Show(x);

        static string Show(long x) => x.ToString(CultureInfo.InvariantCulture);

        // float -> float functions: [x, f(x)].
        static readonly Dictionary<string, Func<double, double>> Unary = new Dictionary<string, Func<double, double>>
        {
            ["roundf"] = GMath.Roundf, ["floorf"] = GMath.Floorf, ["ceilf"] = GMath.Ceilf, ["absf"] = GMath.Absf,
            ["signf"] = GMath.Signf,
        };

        // float -> int functions: [x, f(x)]; the _x86 sections are NaN, the infinities and floats past int64.
        static readonly Dictionary<string, Func<double, long>> ToInt = new Dictionary<string, Func<double, long>>
        {
            ["roundi"] = GMath.Roundi, ["floori"] = GMath.Floori, ["ceili"] = GMath.Ceili,
            ["roundi_x86"] = GMath.Roundi, ["floori_x86"] = GMath.Floori, ["ceili_x86"] = GMath.Ceili,
        };

        // Every section of math.json, each checked by one test below.
        static readonly string[] Sections =
        {
            "roundf", "floorf", "ceilf", "absf", "signf", "roundi", "roundi_x86", "floori", "floori_x86", "ceili",
            "ceili_x86", "signi", "absi", "deg_rad", "db", "snappedf", "snappedi", "fmod_fposmod", "posmod",
            "posmod_zero", "wrapf", "wrapi", "clampf", "clampi", "maxf_minf", "maxi_mini", "lerpf", "inverse_lerp",
            "remap", "lerp_angle", "angle_difference", "move_toward", "smoothstep", "ease", "is_equal_approx",
            "is_zero_approx", "int_ops", "nan_bits",
        };

        [Test]
        public void MathGoldenSectionsAreAllKnown()
        {
            if (golden == null) golden = Goldens.Load("math.json");
            var known = new HashSet<string>(StringComparer.Ordinal) { "about", "godot", "pin", "maker" };
            known.UnionWith(Sections);
            long rows = 0;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var kv in golden)
            {
                Assert.That(known.Contains(kv.Key), "math.json has a section this test does not know: " + kv.Key);
                seen.Add(kv.Key);
                if (kv.Value is List<object> list) rows += list.Count;
            }
            foreach (string s in Sections) Assert.That(seen.Contains(s), "math.json has no section " + s);
            Assert.That(rows, Is.EqualTo(Goldens.IndexCount("math.json")));
        }

        [Test]
        public void RoundingAndSignsMatchGodot()
        {
            var bad = new Mismatches("math.json rounding");
            int count = 0;
            foreach (var kv in Unary)
            {
                foreach (List<object> row in Section(kv.Key))
                {
                    double x = D(row[0]);
                    bad.Bits(kv.Key + "(" + Show(x) + ")", "value", D(row[1]), kv.Value(x));
                    count++;
                }
            }
            foreach (var kv in ToInt)
            {
                foreach (List<object> row in Section(kv.Key))
                {
                    double x = D(row[0]);
                    bad.Value(kv.Key + "(" + Show(x) + ")", "value", L(row[1]), kv.Value(x));
                    count++;
                }
            }
            foreach (List<object> row in Section("signi"))
            {
                long x = L(row[0]);
                bad.Value("signi(" + Show(x) + ")", "value", L(row[1]), GMath.Signi(x));
                count++;
            }
            foreach (List<object> row in Section("absi"))
            {
                long x = L(row[0]);
                bad.Value("absi(" + Show(x) + ")", "value", L(row[1]), GMath.Absi(x));
                count++;
            }
            bad.AssertNone(count);
            Assert.That(log.TakeProblems(), Is.Empty);
        }

        [Test]
        public void AngleAndDecibelConversionsMatchGodot()
        {
            var bad = new Mismatches("math.json deg_rad / db");
            int count = 0;
            foreach (List<object> row in Section("deg_rad"))
            {
                double x = D(row[0]);
                bad.Bits("deg_to_rad(" + Show(x) + ")", "value", D(row[1]), GMath.DegToRad(x));
                bad.Bits("rad_to_deg(" + Show(x) + ")", "value", D(row[2]), GMath.RadToDeg(x));
                count++;
            }
            foreach (List<object> row in Section("db"))
            {
                double x = D(row[0]);
                bad.Bits("linear_to_db(" + Show(x) + ")", "value", D(row[1]), GMath.LinearToDb(x));
                bad.Bits("db_to_linear(" + Show(x) + ")", "value", D(row[2]), GMath.DbToLinear(x));
                count++;
            }
            bad.AssertNone(count);
        }

        [Test]
        public void SnappingMatchesGodot()
        {
            var bad = new Mismatches("math.json snapped");
            int count = 0;
            foreach (List<object> row in Section("snappedf"))
            {
                double x = D(row[0]), step = D(row[1]);
                bad.Bits("snappedf(" + Show(x) + ", " + Show(step) + ")", "value", D(row[2]), GMath.Snapped(x, step));
                count++;
            }
            foreach (List<object> row in Section("snappedi"))
            {
                double x = D(row[0]);
                long step = L(row[1]);
                bad.Value("snappedi(" + Show(x) + ", " + Show(step) + ")", "value", L(row[2]), GMath.Snappedi(x, step));
                count++;
            }
            bad.AssertNone(count);
        }

        [Test]
        public void ModuloMatchesGodot()
        {
            var bad = new Mismatches("math.json fmod / fposmod / posmod");
            int count = 0;
            foreach (List<object> row in Section("fmod_fposmod"))
            {
                double a = D(row[0]), b = D(row[1]);
                string label = "(" + Show(a) + ", " + Show(b) + ")";
                bad.Bits("fmod" + label, "value", D(row[2]), GMath.Fmod(a, b));
                bad.Bits("fposmod" + label, "value", D(row[3]), GMath.Fposmod(a, b));
                count++;
            }
            foreach (List<object> row in Section("posmod"))
            {
                long a = L(row[0]), b = L(row[1]);
                bad.Value("posmod(" + Show(a) + ", " + Show(b) + ")", "value", L(row[2]), GMath.Posmod(a, b));
                count++;
            }
            bad.Log("posmod", "log", new List<string>(), log.TakeProblems());
            foreach (List<object> row in Section("posmod_zero"))
            {
                long a = L(row[0]), b = L(row[1]);
                string label = "posmod(" + Show(a) + ", " + Show(b) + ")";
                bad.Value(label, "value", L(row[2]), GMath.Posmod(a, b));
                bad.Log(label, "log", Goldens.Log(row[3]), log.TakeProblems());
                count++;
            }
            // The one pair C# would refuse (long.MinValue % -1 throws): Godot's C++ has no answer for it (an x86
            // build stops there), the port gives the remainder's true value, 0.
            Assert.That(GMath.Posmod(long.MinValue, -1), Is.EqualTo(0L));
            bad.AssertNone(count);
        }

        [Test]
        public void WrappingMatchesGodot()
        {
            var bad = new Mismatches("math.json wrapf / wrapi");
            int count = 0;
            foreach (List<object> row in Section("wrapf"))
            {
                double v = D(row[0]), lo = D(row[1]), hi = D(row[2]);
                bad.Bits("wrapf(" + Show(v) + ", " + Show(lo) + ", " + Show(hi) + ")", "value", D(row[3]), GMath.Wrapf(v, lo, hi));
                count++;
            }
            foreach (List<object> row in Section("wrapi"))
            {
                long v = L(row[0]), lo = L(row[1]), hi = L(row[2]);
                bad.Value("wrapi(" + Show(v) + ", " + Show(lo) + ", " + Show(hi) + ")", "value", L(row[3]), GMath.Wrapi(v, lo, hi));
                count++;
            }
            // Ranges C# would refuse (a remainder of long.MinValue by -1) give the true remainder, as for posmod.
            Assert.That(GMath.Wrapi(long.MinValue, 0, -1), Is.EqualTo(0L));
            Assert.That(GMath.Wrapi(long.MaxValue, long.MinValue, long.MaxValue), Is.EqualTo(long.MinValue));
            bad.AssertNone(count);
        }

        [Test]
        public void ClampMaxAndMinMatchGodot()
        {
            var bad = new Mismatches("math.json clamp / max / min");
            int count = 0;
            foreach (List<object> row in Section("clampf"))
            {
                double v = D(row[0]), lo = D(row[1]), hi = D(row[2]);
                bad.Bits("clampf(" + Show(v) + ", " + Show(lo) + ", " + Show(hi) + ")", "value", D(row[3]), GMath.Clampf(v, lo, hi));
                count++;
            }
            foreach (List<object> row in Section("clampi"))
            {
                long v = L(row[0]), lo = L(row[1]), hi = L(row[2]);
                bad.Value("clampi(" + Show(v) + ", " + Show(lo) + ", " + Show(hi) + ")", "value", L(row[3]), GMath.Clampi(v, lo, hi));
                count++;
            }
            foreach (List<object> row in Section("maxf_minf"))
            {
                double a = D(row[0]), b = D(row[1]);
                string label = "(" + Show(a) + ", " + Show(b) + ")";
                bad.Bits("maxf" + label, "value", D(row[2]), GMath.Maxf(a, b));
                bad.Bits("minf" + label, "value", D(row[3]), GMath.Minf(a, b));
                count++;
            }
            foreach (List<object> row in Section("maxi_mini"))
            {
                long a = L(row[0]), b = L(row[1]);
                string label = "(" + Show(a) + ", " + Show(b) + ")";
                bad.Value("maxi" + label, "value", L(row[2]), GMath.Maxi(a, b));
                bad.Value("mini" + label, "value", L(row[3]), GMath.Mini(a, b));
                count++;
            }
            // Godot's max / min keep the second argument when they compare false (a NaN), and the first of two
            // equal zeros: unlike Math.Max / Math.Min, which return NaN, and +0 for (-0, +0).
            Assert.That(BitConverter.DoubleToInt64Bits(GMath.Maxf(-0.0, 0.0)), Is.EqualTo(BitConverter.DoubleToInt64Bits(0.0)));
            Assert.That(BitConverter.DoubleToInt64Bits(GMath.Maxf(0.0, -0.0)), Is.EqualTo(BitConverter.DoubleToInt64Bits(-0.0)));
            Assert.That(GMath.Maxf(double.NaN, 1.0), Is.EqualTo(1.0));
            Assert.That(GMath.Minf(double.NaN, 1.0), Is.EqualTo(1.0));
            bad.AssertNone(count);
        }

        [Test]
        public void InterpolationMatchesGodot()
        {
            var bad = new Mismatches("math.json lerp / remap / smoothstep / ease");
            int count = 0;
            foreach (List<object> row in Section("lerpf"))
            {
                double a = D(row[0]), b = D(row[1]), t = D(row[2]);
                bad.Bits("lerpf(" + Show(a) + ", " + Show(b) + ", " + Show(t) + ")", "value", D(row[3]), GMath.Lerp(a, b, t));
                count++;
            }
            foreach (List<object> row in Section("inverse_lerp"))
            {
                double a = D(row[0]), b = D(row[1]), v = D(row[2]);
                bad.Bits("inverse_lerp(" + Show(a) + ", " + Show(b) + ", " + Show(v) + ")", "value", D(row[3]), GMath.InverseLerp(a, b, v));
                count++;
            }
            foreach (List<object> row in Section("remap"))
            {
                double v = D(row[0]), i0 = D(row[1]), i1 = D(row[2]), o0 = D(row[3]), o1 = D(row[4]);
                bad.Bits("remap(" + Show(v) + ", " + Show(i0) + ", " + Show(i1) + ", " + Show(o0) + ", " + Show(o1) + ")", "value",
                    D(row[5]), GMath.Remap(v, i0, i1, o0, o1));
                count++;
            }
            foreach (List<object> row in Section("move_toward"))
            {
                double a = D(row[0]), b = D(row[1]), d = D(row[2]);
                bad.Bits("move_toward(" + Show(a) + ", " + Show(b) + ", " + Show(d) + ")", "value", D(row[3]), GMath.MoveToward(a, b, d));
                count++;
            }
            foreach (List<object> row in Section("smoothstep"))
            {
                double a = D(row[0]), b = D(row[1]), x = D(row[2]);
                bad.Bits("smoothstep(" + Show(a) + ", " + Show(b) + ", " + Show(x) + ")", "value", D(row[3]), GMath.Smoothstep(a, b, x));
                count++;
            }
            foreach (List<object> row in Section("ease"))
            {
                double x = D(row[0]), c = D(row[1]);
                bad.Bits("ease(" + Show(x) + ", " + Show(c) + ")", "value", D(row[2]), GMath.Ease(x, c));
                count++;
            }
            bad.AssertNone(count);
        }

        [Test]
        public void AnglesMatchGodot()
        {
            var bad = new Mismatches("math.json lerp_angle / angle_difference");
            int count = 0;
            foreach (List<object> row in Section("lerp_angle"))
            {
                double a = D(row[0]), b = D(row[1]), t = D(row[2]);
                bad.Bits("lerp_angle(" + Show(a) + ", " + Show(b) + ", " + Show(t) + ")", "value", D(row[3]), GMath.LerpAngle(a, b, t));
                count++;
            }
            foreach (List<object> row in Section("angle_difference"))
            {
                double a = D(row[0]), b = D(row[1]);
                bad.Bits("angle_difference(" + Show(a) + ", " + Show(b) + ")", "value", D(row[2]), GMath.AngleDifference(a, b));
                count++;
            }
            bad.AssertNone(count);
        }

        [Test]
        public void ApproximateComparisonsMatchGodot()
        {
            var bad = new Mismatches("math.json is_equal_approx / is_zero_approx");
            int count = 0;
            foreach (List<object> row in Section("is_equal_approx"))
            {
                double a = D(row[0]), b = D(row[1]);
                bad.Value("is_equal_approx(" + Show(a) + ", " + Show(b) + ")", "value", (bool)row[2], GMath.IsEqualApprox(a, b));
                count++;
            }
            foreach (List<object> row in Section("is_zero_approx"))
            {
                double x = D(row[0]);
                bad.Value("is_zero_approx(" + Show(x) + ")", "value", (bool)row[1], GMath.IsZeroApprox(x));
                count++;
            }
            bad.AssertNone(count);
        }

        // GDScript's int operators are C#'s unchecked long ones: / truncates toward zero, % keeps the sign of the
        // dividend, + - * wrap. A port writes them as they are (in unchecked code); no GMath call is needed.
        [Test]
        public void IntArithmeticIsCSharpsUncheckedLongArithmetic()
        {
            var bad = new Mismatches("math.json int_ops");
            int count = 0;
            foreach (List<object> row in Section("int_ops"))
            {
                long a = L(row[0]), b = L(row[1]);
                string label = "(" + Show(a) + ", " + Show(b) + ")";
                bad.Value(label, "a / b", L(row[2]), a / b);
                bad.Value(label, "a % b", L(row[3]), a % b);
                bad.Value(label, "a + b", L(row[4]), unchecked(a + b));
                bad.Value(label, "a - b", L(row[5]), unchecked(a - b));
                bad.Value(label, "a * b", L(row[6]), unchecked(a * b));
                count++;
            }
            bad.AssertNone(count);
        }

        [Test]
        public void ConstantsAreGodots()
        {
            Assert.That(GMath.PI, Is.EqualTo(Goldens.Bits("400921fb54442d18")));
            Assert.That(GMath.TAU, Is.EqualTo(Goldens.Bits("401921fb54442d18")));
            Assert.That(GMath.CMP_EPSILON, Is.EqualTo(0.00001));
            // GDScript's NAN is the positive quiet NaN; C#'s double.NaN is the negative one ("%f" writes "-nan").
            Assert.That(Goldens.BitsOf(GMath.NAN), Is.EqualTo("7ff8000000000000"));
            Assert.That(Goldens.BitsOf(GMath.INF), Is.EqualTo("7ff0000000000000"));
            Assert.That(GStr.Format("%f", GMath.NAN), Is.EqualTo("nan"));
        }

        // nan_bits: [function, [arguments], result, "%f" % result]: which NaN Godot gives. A NaN argument (always
        // GDScript's NAN, 7ff8) must come out as it went in, on every machine. fff8000000000000 in the golden is the
        // NaN the processor makes for an invalid operation (0 / 0, INF - INF, fmod(1, 0)) on the x86-64 machine
        // that made the golden; an ARM phone's processor makes 7ff8000000000000 there, for Godot and the port
        // alike, so the port must give this machine's own (DefaultNaN).
        static readonly Dictionary<string, Func<double[], double>> NanCalls = new Dictionary<string, Func<double[], double>>
        {
            ["linear_to_db"] = a => GMath.LinearToDb(a[0]), ["db_to_linear"] = a => GMath.DbToLinear(a[0]),
            ["fmod"] = a => GMath.Fmod(a[0], a[1]), ["fposmod"] = a => GMath.Fposmod(a[0], a[1]),
            ["angle_difference"] = a => GMath.AngleDifference(a[0], a[1]),
            ["lerp_angle"] = a => GMath.LerpAngle(a[0], a[1], a[2]), ["move_toward"] = a => GMath.MoveToward(a[0], a[1], a[2]),
            ["wrapf"] = a => GMath.Wrapf(a[0], a[1], a[2]), ["snappedf"] = a => GMath.Snapped(a[0], a[1]),
            ["lerpf"] = a => GMath.Lerp(a[0], a[1], a[2]), ["inverse_lerp"] = a => GMath.InverseLerp(a[0], a[1], a[2]),
            ["remap"] = a => GMath.Remap(a[0], a[1], a[2], a[3], a[4]), ["smoothstep"] = a => GMath.Smoothstep(a[0], a[1], a[2]),
            ["ease"] = a => GMath.Ease(a[0], a[1]), ["deg_to_rad"] = a => GMath.DegToRad(a[0]),
            ["rad_to_deg"] = a => GMath.RadToDeg(a[0]), ["maxf"] = a => GMath.Maxf(a[0], a[1]),
            ["minf"] = a => GMath.Minf(a[0], a[1]), ["clampf"] = a => GMath.Clampf(a[0], a[1], a[2]),
            ["absf"] = a => GMath.Absf(a[0]), ["roundf"] = a => GMath.Roundf(a[0]), ["floorf"] = a => GMath.Floorf(a[0]),
            ["ceilf"] = a => GMath.Ceilf(a[0]), ["signf"] = a => GMath.Signf(a[0]),
            ["sub"] = a => a[0] - a[1], ["div"] = a => a[0] / a[1], ["mul"] = a => a[0] * a[1],
        };

        const string X86DefaultNaN = "fff8000000000000";

        // A zero the compiler cannot see (so 0 / 0 is worked out at run time, by this processor).
        static double zero = 0.0;

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        static double DefaultNaN() => zero / zero;

        [Test]
        public void NanBitsMatchGodot()
        {
            var bad = new Mismatches("math.json nan_bits");
            string machine = Goldens.BitsOf(DefaultNaN());
            int count = 0;
            foreach (List<object> row in Section("nan_bits"))
            {
                string fn = (string)row[0];
                var args = new List<double>();
                foreach (object a in (List<object>)row[1]) args.Add(D(a));
                string expected = (string)row[2];
                Assert.That(args.Exists(a => double.IsNaN(a) && Goldens.BitsOf(a) != "7ff8000000000000"), Is.False,
                    "nan_bits: a NaN argument that is not GDScript's NAN");
                string label = fn + "(" + string.Join(", ", args.ConvertAll(Show)) + ")";
                string got = Goldens.BitsOf(NanCalls[fn](args.ToArray()));
                if (got != (expected == X86DefaultNaN ? machine : expected)) bad.Add(label, "bits", expected, got);
                // "%f" writes a NaN with its sign bit, as Godot's String::sprintf (signbit) does: "nan" or "-nan".
                bad.Text(label, "%f", Goldens.Text(row[3]), GStr.Format("%f", D(row[2])));
                count++;
            }
            bad.AssertNone(count);
            Assert.That(machine == X86DefaultNaN || machine == "7ff8000000000000", "this processor's NaN: " + machine);
        }

        // The server lane's cases (Goldens/Server clean.json): snappedf is floor(x / step + 0.5) * step, and
        // is_equal_approx's tolerance is relative (CMP_EPSILON times |a|), so inr_text writes 99999.99 as 99999.
        [Test]
        public void ServerLaneCasesMatchGodot()
        {
            Assert.That(Goldens.BitsOf(GMath.Snapped(10.555, 0.01)), Is.EqualTo("40251eb851eb851f"));
            Assert.That(GMath.Snapped(10.555, 0.01), Is.EqualTo(10.56));
            Assert.That(GMath.IsEqualApprox(99999.99, 100000.0), Is.True);
            Assert.That(GMath.IsEqualApprox(100000.0, 99999.99), Is.True);
            Assert.That(GMath.IsEqualApprox(99999.0, 100000.0), Is.False);
        }
    }
}
