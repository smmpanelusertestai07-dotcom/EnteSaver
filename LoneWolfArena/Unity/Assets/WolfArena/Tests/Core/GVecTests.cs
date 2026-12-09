// GVec2 and GVec3 against Godot 4.7.2: every section of Goldens/Core/vector.json (made by Godot itself with
// Goldens/Core/make_core.gd), bit for bit: length, normalized (with Godot's error for a vector that is not finite),
// rotated, angle_to, lerp, move_toward, limit_length, slide and the rest, on ordinary vectors and on infinities,
// NaN and squares past or under float32. The golden's float32 results are widened to doubles; a NaN matches any NaN.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.CompilerServices;
using NUnit.Framework;

namespace WolfArena.Core.Tests
{
    [TestFixture]
    [Category("Golden")]
    public sealed class GVecTests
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

        static Dictionary<string, object> Golden => golden ?? (golden = Goldens.Load("vector.json"));

        static List<object> Section(string name) => (List<object>)Golden[name];

        static List<object> L(object node) => (List<object>)node;

        static Dictionary<string, object> Row(object node) => (Dictionary<string, object>)node;

        // A float32 the golden wrote widened to a double (exact both ways).
        static float F(object bits) => (float)Goldens.Bits(bits);

        static GVec2 V2(object node) => new GVec2(F(L(node)[0]), F(L(node)[1]));

        static GVec3 V3(object node) => new GVec3(F(L(node)[0]), F(L(node)[1]), F(L(node)[2]));

        static List<float> Floats(string headerKey)
        {
            var list = new List<float>();
            foreach (object bits in L(Golden[headerKey])) list.Add(F(bits));
            return list;
        }

        static string Show(float f) => ((double)f).ToString("R", CultureInfo.InvariantCulture);

        static string Show(GVec2 v) => "(" + Show(v.x) + ", " + Show(v.y) + ")";

        static string Show(GVec3 v) => "(" + Show(v.x) + ", " + Show(v.y) + ", " + Show(v.z) + ")";

        static void Same(Mismatches m, string label, string field, object bits, float actual) =>
            m.Bits(label, field, Goldens.Bits(bits), actual);

        static void Same(Mismatches m, string label, string field, object expected, GVec2 actual)
        {
            Same(m, label, field + ".x", L(expected)[0], actual.x);
            Same(m, label, field + ".y", L(expected)[1], actual.y);
        }

        static void Same(Mismatches m, string label, string field, object expected, GVec3 actual)
        {
            Same(m, label, field + ".x", L(expected)[0], actual.x);
            Same(m, label, field + ".y", L(expected)[1], actual.y);
            Same(m, label, field + ".z", L(expected)[2], actual.z);
        }

        static void Flag(Mismatches m, string label, string field, object expected, bool actual) =>
            m.Value(label, field, (bool)expected, actual);

        // The errors and warnings since the last call, against the golden's "log" list.
        void LogIs(Mismatches m, string label, string field, object expected) =>
            m.Log(label, field, Goldens.Log(expected), log.TakeProblems());

        // move_toward's deltas (make_core.gd: for d in [0.0, 0.5, 10.0]).
        static readonly float[] MoveDeltas = { 0f, 0.5f, 10f };

        // Every section of vector.json, each checked by one test below.
        static readonly string[] Sections =
        {
            "vector2", "vector2_pairs", "vector2_limit_length", "vector3", "vector3_pairs", "vector3_limit_length",
            "vector2_edge", "vector2_more", "vector2_from_angle", "vector2_approx", "vector3_edge", "vector3_more",
            "vector3_approx", "vector3_slide",
        };

        [Test]
        public void VectorGoldenSectionsAreAllKnown()
        {
            var known = new HashSet<string>(StringComparer.Ordinal)
            {
                "about", "godot", "pin", "maker", "angles", "ts", "axes", "limits", "slide_normals",
            };
            known.UnionWith(Sections);
            long rows = 0;
            foreach (var kv in Golden)
            {
                Assert.That(known.Contains(kv.Key), "vector.json has a section this test does not know: " + kv.Key);
                if (Array.IndexOf(Sections, kv.Key) >= 0) rows += L(kv.Value).Count;
            }
            foreach (string s in Sections) Assert.That(Golden.ContainsKey(s), "vector.json has no section " + s);
            Assert.That(rows, Is.EqualTo(Goldens.IndexCount("vector.json")), "rows against index.json");
            Assert.That((string)Golden["pin"], Is.EqualTo("19eeff1"));
        }

        // --- Vector2 -------------------------------------------------------------------------------------------

        // vector2 and vector2_edge rows: length, length_squared, normalized (+ its log), angle, is_normalized,
        // rotated(a) for each angle; the edge rows add limit_length(l) for each limit and ZERO.direction_to(v).
        [TestCase("vector2")]
        [TestCase("vector2_edge")]
        public void Vector2Rows(string section)
        {
            var m = new Mismatches("vector.json " + section);
            List<float> angles = Floats("angles"), limits = Floats("limits");
            int n = 0;
            foreach (object node in Section(section))
            {
                Dictionary<string, object> r = Row(node);
                GVec2 v = V2(r["v"]);
                string label = section + " " + Show(v);
                log.Clear();
                Same(m, label, "length", r["length"], v.Length());
                Same(m, label, "length_squared", r["length_squared"], v.LengthSquared());
                Same(m, label, "angle", r["angle"], v.Angle());
                Flag(m, label, "is_normalized", r["is_normalized"], v.IsNormalized());
                for (int i = 0; i < angles.Count; i++)
                    Same(m, label, "rotated(" + Show(angles[i]) + ")", L(r["rotated"])[i], v.Rotated(angles[i]));
                LogIs(m, label, "log before normalized", new List<object>());
                Same(m, label, "normalized", r["normalized"], v.Normalized());
                if (r.ContainsKey("log"))
                {
                    LogIs(m, label, "log", r["log"]);
                    for (int i = 0; i < limits.Count; i++)
                        Same(m, label, "limit_length(" + Show(limits[i]) + ")", L(r["limit_length"])[i], v.LimitLength(limits[i]));
                    LogIs(m, label, "log of limit_length", new List<object>());
                    Same(m, label, "direction_from_zero", r["direction_from_zero"], GVec2.ZERO.DirectionTo(v));
                    LogIs(m, label, "direction_log", r["direction_log"]);
                }
                else
                {
                    LogIs(m, label, "log", new List<object>());
                }
                n++;
            }
            m.AssertNone(n);
        }

        [Test]
        public void Vector2Pairs()
        {
            var m = new Mismatches("vector.json vector2_pairs");
            List<float> ts = Floats("ts");
            int n = 0;
            foreach (object node in Section("vector2_pairs"))
            {
                Dictionary<string, object> r = Row(node);
                GVec2 v = V2(r["v"]), w = V2(r["w"]);
                string label = Show(v) + " with " + Show(w);
                Same(m, label, "dot", r["dot"], v.Dot(w));
                Same(m, label, "cross", r["cross"], v.Cross(w));
                Same(m, label, "distance_to", r["distance_to"], v.DistanceTo(w));
                Same(m, label, "distance_squared_to", r["distance_squared_to"], v.DistanceSquaredTo(w));
                Same(m, label, "direction_to", r["direction_to"], v.DirectionTo(w));
                Same(m, label, "angle_to", r["angle_to"], v.AngleTo(w));
                for (int i = 0; i < ts.Count; i++)
                    Same(m, label, "lerp(" + Show(ts[i]) + ")", L(r["lerp"])[i], v.Lerp(w, ts[i]));
                for (int i = 0; i < MoveDeltas.Length; i++)
                    Same(m, label, "move_toward(" + Show(MoveDeltas[i]) + ")", L(r["move_toward"])[i], v.MoveToward(w, MoveDeltas[i]));
                n++;
            }
            Assert.That(log.Problems, Is.Empty, "no vector here prints an error");
            m.AssertNone(n);
        }

        [Test]
        public void Vector2LimitLength()
        {
            var m = new Mismatches("vector.json vector2_limit_length");
            int n = 0;
            foreach (object node in Section("vector2_limit_length"))
            {
                List<object> r = L(node);
                GVec2 v = V2(r[0]);
                float l = F(r[1]);
                Same(m, Show(v), "limit_length(" + Show(l) + ")", r[2], v.LimitLength(l));
                n++;
            }
            m.AssertNone(n);
        }

        [Test]
        public void Vector2More()
        {
            var m = new Mismatches("vector.json vector2_more");
            int n = 0;
            foreach (object node in Section("vector2_more"))
            {
                Dictionary<string, object> r = Row(node);
                GVec2 v = V2(r["v"]);
                string label = Show(v);
                Flag(m, label, "is_finite", r["is_finite"], v.IsFinite());
                Flag(m, label, "is_zero_approx", r["is_zero_approx"], v.IsZeroApprox());
                Same(m, label, "abs", r["abs"], v.Abs());
                Same(m, label, "round", r["round"], v.Round());
                Same(m, label, "sign", r["sign"], v.Sign());
                Same(m, label, "clamp_unit", r["clamp_unit"], v.Clamp(new GVec2(-1f, -1f), new GVec2(1f, 1f)));
                Same(m, label, "min_half", r["min_half"], v.Min(new GVec2(0.5f, 0.5f)));
                Same(m, label, "max_half", r["max_half"], v.Max(new GVec2(0.5f, 0.5f)));
                n++;
            }
            m.AssertNone(n);
        }

        [Test]
        public void Vector2FromAngle()
        {
            var m = new Mismatches("vector.json vector2_from_angle");
            int n = 0;
            foreach (object node in Section("vector2_from_angle"))
            {
                List<object> r = L(node);
                // (GDScript's angle is a double; from_angle narrows it to float32)
                float a = (float)Goldens.Bits(r[0]);
                Same(m, "from_angle(" + Show(a) + ")", "v", r[1], GVec2.FromAngle(a));
                n++;
            }
            m.AssertNone(n);
        }

        [Test]
        public void Vector2IsEqualApprox()
        {
            var m = new Mismatches("vector.json vector2_approx");
            int n = 0;
            foreach (object node in Section("vector2_approx"))
            {
                List<object> r = L(node);
                GVec2 v = V2(r[0]), w = V2(r[1]);
                string label = Show(v) + " with " + Show(w);
                Flag(m, label, "v.is_equal_approx(w)", r[2], v.IsEqualApprox(w));
                Flag(m, label, "w.is_equal_approx(v)", r[3], w.IsEqualApprox(v));
                n++;
            }
            m.AssertNone(n);
        }

        // --- Vector3 -------------------------------------------------------------------------------------------

        // vector3 and vector3_edge rows: length, length_squared, normalized (+ its log), is_normalized,
        // rotated(axis, a) axis-major; the edge rows add limit_length(l) and ZERO.direction_to(v).
        [TestCase("vector3")]
        [TestCase("vector3_edge")]
        public void Vector3Rows(string section)
        {
            var m = new Mismatches("vector.json " + section);
            List<float> angles = Floats("angles"), limits = Floats("limits");
            var axes = new List<GVec3>();
            foreach (object ax in L(Golden["axes"])) axes.Add(V3(ax));
            int n = 0;
            foreach (object node in Section(section))
            {
                Dictionary<string, object> r = Row(node);
                GVec3 v = V3(r["v"]);
                string label = section + " " + Show(v);
                log.Clear();
                Same(m, label, "length", r["length"], v.Length());
                Same(m, label, "length_squared", r["length_squared"], v.LengthSquared());
                Flag(m, label, "is_normalized", r["is_normalized"], v.IsNormalized());
                int k = 0;
                foreach (GVec3 axis in axes)
                {
                    foreach (float a in angles)
                        Same(m, label, "rotated(" + Show(axis) + ", " + Show(a) + ")", L(r["rotated"])[k++], v.Rotated(axis, a));
                }
                LogIs(m, label, "log before normalized", new List<object>());
                Same(m, label, "normalized", r["normalized"], v.Normalized());
                if (r.ContainsKey("log"))
                {
                    LogIs(m, label, "log", r["log"]);
                    for (int i = 0; i < limits.Count; i++)
                        Same(m, label, "limit_length(" + Show(limits[i]) + ")", L(r["limit_length"])[i], v.LimitLength(limits[i]));
                    LogIs(m, label, "log of limit_length", new List<object>());
                    Same(m, label, "direction_from_zero", r["direction_from_zero"], GVec3.ZERO.DirectionTo(v));
                    LogIs(m, label, "direction_log", r["direction_log"]);
                }
                else
                {
                    LogIs(m, label, "log", new List<object>());
                }
                n++;
            }
            m.AssertNone(n);
        }

        [Test]
        public void Vector3Pairs()
        {
            var m = new Mismatches("vector.json vector3_pairs");
            List<float> ts = Floats("ts");
            int n = 0;
            foreach (object node in Section("vector3_pairs"))
            {
                Dictionary<string, object> r = Row(node);
                GVec3 v = V3(r["v"]), w = V3(r["w"]);
                string label = Show(v) + " with " + Show(w);
                Same(m, label, "dot", r["dot"], v.Dot(w));
                Same(m, label, "cross", r["cross"], v.Cross(w));
                Same(m, label, "distance_to", r["distance_to"], v.DistanceTo(w));
                Same(m, label, "distance_squared_to", r["distance_squared_to"], v.DistanceSquaredTo(w));
                Same(m, label, "direction_to", r["direction_to"], v.DirectionTo(w));
                Same(m, label, "angle_to", r["angle_to"], v.AngleTo(w));
                Same(m, label, "signed_angle_to_up", r["signed_angle_to_up"], v.SignedAngleTo(w, GVec3.UP));
                for (int i = 0; i < ts.Count; i++)
                    Same(m, label, "lerp(" + Show(ts[i]) + ")", L(r["lerp"])[i], v.Lerp(w, ts[i]));
                for (int i = 0; i < MoveDeltas.Length; i++)
                    Same(m, label, "move_toward(" + Show(MoveDeltas[i]) + ")", L(r["move_toward"])[i], v.MoveToward(w, MoveDeltas[i]));
                n++;
            }
            Assert.That(log.Problems, Is.Empty, "no vector here prints an error");
            m.AssertNone(n);
        }

        [Test]
        public void Vector3LimitLength()
        {
            var m = new Mismatches("vector.json vector3_limit_length");
            int n = 0;
            foreach (object node in Section("vector3_limit_length"))
            {
                List<object> r = L(node);
                GVec3 v = V3(r[0]);
                float l = F(r[1]);
                Same(m, Show(v), "limit_length(" + Show(l) + ")", r[2], v.LimitLength(l));
                n++;
            }
            m.AssertNone(n);
        }

        [Test]
        public void Vector3More()
        {
            var m = new Mismatches("vector.json vector3_more");
            int n = 0;
            var lo = new GVec3(-1f, -1f, -1f);
            var hi = new GVec3(1f, 1f, 1f);
            var half = new GVec3(0.5f, 0.5f, 0.5f);
            foreach (object node in Section("vector3_more"))
            {
                Dictionary<string, object> r = Row(node);
                GVec3 v = V3(r["v"]);
                string label = Show(v);
                Flag(m, label, "is_finite", r["is_finite"], v.IsFinite());
                Flag(m, label, "is_zero_approx", r["is_zero_approx"], v.IsZeroApprox());
                Same(m, label, "abs", r["abs"], v.Abs());
                Same(m, label, "round", r["round"], v.Round());
                Same(m, label, "sign", r["sign"], v.Sign());
                Same(m, label, "clamp_unit", r["clamp_unit"], v.Clamp(lo, hi));
                Same(m, label, "min_half", r["min_half"], v.Min(half));
                Same(m, label, "max_half", r["max_half"], v.Max(half));
                n++;
            }
            m.AssertNone(n);
        }

        [Test]
        public void Vector3IsEqualApprox()
        {
            var m = new Mismatches("vector.json vector3_approx");
            int n = 0;
            foreach (object node in Section("vector3_approx"))
            {
                List<object> r = L(node);
                GVec3 v = V3(r[0]), w = V3(r[1]);
                string label = Show(v) + " with " + Show(w);
                Flag(m, label, "v.is_equal_approx(w)", r[2], v.IsEqualApprox(w));
                Flag(m, label, "w.is_equal_approx(v)", r[3], w.IsEqualApprox(v));
                n++;
            }
            m.AssertNone(n);
        }

        [Test]
        public void Vector3Slide()
        {
            var m = new Mismatches("vector.json vector3_slide");
            var normals = new List<GVec3>();
            foreach (object nn in L(Golden["slide_normals"])) normals.Add(V3(nn));
            int n = 0;
            foreach (object node in Section("vector3_slide"))
            {
                List<object> r = L(node);
                GVec3 v = V3(r[0]);
                for (int i = 0; i < normals.Count; i++)
                    Same(m, Show(v), "slide(" + Show(normals[i]) + ")", L(r[1])[i], v.Slide(normals[i]));
                n++;
            }
            Assert.That(log.Problems, Is.Empty, "every normal here is normalized");
            m.AssertNone(n);
        }

        // --- what no golden needs ------------------------------------------------------------------------------

        [Test]
        public void ConstantsAreGodots()
        {
            // Vector2's UP is (0, -1) (2D y goes down); Vector3's FORWARD is (0, 0, -1).
            Assert.That(new[] { GVec2.ZERO.x, GVec2.ZERO.y, GVec2.ONE.x, GVec2.ONE.y }, Is.EqualTo(new[] { 0f, 0f, 1f, 1f }));
            Assert.That(new[] { GVec2.UP.x, GVec2.UP.y, GVec2.DOWN.y, GVec2.LEFT.x, GVec2.RIGHT.x }, Is.EqualTo(new[] { 0f, -1f, 1f, -1f, 1f }));
            Assert.That(float.IsPositiveInfinity(GVec2.INF.x) && float.IsPositiveInfinity(GVec2.INF.y));
            Assert.That(new[] { GVec3.UP.y, GVec3.DOWN.y, GVec3.LEFT.x, GVec3.RIGHT.x, GVec3.FORWARD.z, GVec3.BACK.z }, Is.EqualTo(new[] { 1f, -1f, -1f, 1f, -1f, 1f }));
            Assert.That(new[] { GVec3.ONE.x, GVec3.ONE.y, GVec3.ONE.z, GVec3.ZERO.x }, Is.EqualTo(new[] { 1f, 1f, 1f, 0f }));
            Assert.That(float.IsPositiveInfinity(GVec3.INF.z));
        }

        [Test]
        public void OperatorsWorkComponentByComponentInFloat32()
        {
            var a = new GVec2(1.5f, -2f);
            var b = new GVec2(0.25f, 4f);
            Assert.That(Show(a + b), Is.EqualTo("(1.75, 2)"));
            Assert.That(Show(a - b), Is.EqualTo("(1.25, -6)"));
            Assert.That(Show(-a), Is.EqualTo("(-1.5, 2)"));
            Assert.That(Show(a * 2f), Is.EqualTo("(3, -4)"));
            Assert.That(Show(2f * a), Is.EqualTo("(3, -4)"));
            Assert.That(Show(a * b), Is.EqualTo("(0.375, -8)"));
            Assert.That(Show(a / 2f), Is.EqualTo("(0.75, -1)"));
            Assert.That(Show(a / b), Is.EqualTo("(6, -0.5)"));
            // float32 all the way: 0.1f + 0.2f is 0.3f's neighbour 0.30000001192092896 widened, never 0.3
            Assert.That(Show(new GVec2(0.1f, 0f) + new GVec2(0.2f, 0f)), Is.EqualTo("(0.30000001192092896, 0)"));
            var c = new GVec3(1f, 2f, 3f);
            var d = new GVec3(-1f, 0.5f, 2f);
            Assert.That(Show(c + d), Is.EqualTo("(0, 2.5, 5)"));
            Assert.That(Show(c - d), Is.EqualTo("(2, 1.5, 1)"));
            Assert.That(Show(-c), Is.EqualTo("(-1, -2, -3)"));
            Assert.That(Show(c * 0.5f), Is.EqualTo("(0.5, 1, 1.5)"));
            Assert.That(Show(0.5f * c), Is.EqualTo("(0.5, 1, 1.5)"));
            Assert.That(Show(c * d), Is.EqualTo("(-1, 1, 6)"));
            Assert.That(Show(c / 2f), Is.EqualTo("(0.5, 1, 1.5)"));
            Assert.That(Show(c / d), Is.EqualTo("(-1, 4, 1.5)"));
            Assert.That(c[0] + c[1] + c[2], Is.EqualTo(6f));
            c[2] = 9f;
            Assert.That(c.z, Is.EqualTo(9f));
            Assert.Throws<ArgumentOutOfRangeException>(() => { float unused = c[3]; });
            Assert.That(a[1], Is.EqualTo(-2f));
            Assert.Throws<ArgumentOutOfRangeException>(() => { float unused = a[2]; });
        }

        [Test]
        public void EqualityIsGodotsExactCompare()
        {
            // Godot's == compares each component exactly: 0.0 == -0.0, NaN is never equal.
            Assert.That(new GVec2(0f, 1f) == new GVec2(-0f, 1f), Is.True);
            Assert.That(new GVec2(float.NaN, 1f) == new GVec2(float.NaN, 1f), Is.False);
            Assert.That(new GVec2(float.NaN, 1f) != new GVec2(float.NaN, 1f), Is.True);
            Assert.That(new GVec3(1f, 2f, 3f) == new GVec3(1f, 2f, 3f), Is.True);
            Assert.That(new GVec3(1f, 2f, 3f) != new GVec3(1f, 2f, 3.0000002f), Is.True);
            Assert.That(new GVec3(0f, 0f, 0f) == GVec3.ZERO, Is.True);
            // Equals is C#'s (a NaN equals itself), so a vector with a NaN is still found as a dictionary key.
            var nan = new GVec3(float.NaN, 0f, 0f);
            var keys = new Dictionary<GVec3, int> { [nan] = 1, [GVec3.UP] = 2 };
            Assert.That(keys[nan], Is.EqualTo(1));
            Assert.That(keys[new GVec3(0f, 1f, 0f)], Is.EqualTo(2));
            Assert.That(new GVec2(1f, 2f).Equals((object)new GVec2(1f, 2f)), Is.True);
            Assert.That(new GVec2(1f, 2f).Equals((object)new GVec3(1f, 2f, 0f)), Is.False);
        }

        // A float from somewhere the compiler and the JIT cannot fold.
        [MethodImpl(MethodImplOptions.NoInlining)]
        static float Opaque(float f) => f;

        [Test]
        public void EveryStepIsRoundedToFloat32()
        {
            // Godot rounds every float operation to float32. C# lets a runtime keep a float intermediate wider (Unity's
            // Mono, the Editor's runtime, keeps it in double; .NET and IL2CPP round each step) and only a cast is sure
            // to round it, so the port casts every step. With a = 1 + 2^-12, a * a is 1 + 2^-11 + 2^-24, a tie that
            // float32 rounds to 1 + 2^-11 (to even): (float)(a * a) - 1 is 2^-11 on every runtime.
            float a = Opaque(1f + 1f / 4096f);
            float b = Opaque(1f / 4096f);
            float one = Opaque(1f);
            Assert.That(Show((float)((float)(a * a) - one)), Is.EqualTo(Show(1f / 2048f)));
            // |(a, b)|^2 rounds a * a to 1 + 2^-11, adds b * b (2^-24) and rounds that tie back to 1 + 2^-11, where
            // unrounded products sum to 1 + 2^-11 + 2^-23: a step the port left uncast shows on Unity's Mono, in
            // Core.Tests' EditMode run (.NET rounds each step anyway).
            float sum = 1f + 1f / 2048f;
            Assert.That(Show(new GVec2(a, b).LengthSquared()), Is.EqualTo(Show(sum)));
            Assert.That(Show(new GVec2(a, b).Dot(new GVec2(a, b))), Is.EqualTo(Show(sum)));
            Assert.That(Show(new GVec2(a, b).DistanceSquaredTo(GVec2.ZERO)), Is.EqualTo(Show(sum)));
            Assert.That(Show(new GVec3(a, 0f, b).LengthSquared()), Is.EqualTo(Show(sum)));
            Assert.That(Show(new GVec3(a, b, 0f).Dot(new GVec3(a, b, 0f))), Is.EqualTo(Show(sum)));
            GVec2 squares = new GVec2(a, a) * new GVec2(a, a) + new GVec2(b, b) * new GVec2(b, b);
            Assert.That(Show(squares), Is.EqualTo(Show(new GVec2(sum, sum))));
            GVec3 squares3 = new GVec3(a, a, a) * new GVec3(a, a, a) + new GVec3(b, b, b) * new GVec3(b, b, b);
            Assert.That(Show(squares3), Is.EqualTo(Show(new GVec3(sum, sum, sum))));
            // lerp(1 -> 0.1, 1) is 0.10000002 in float32, as in Godot: 0.1 - 1 rounds to -0.89999998 before the
            // 1 is added back (kept in double it would give 0.1 exactly).
            float tenth = Opaque(0.1f);
            Assert.That(Show(new GColor(one, 0f, 0f).Lerp(new GColor(tenth, 0f, 0f), one).r),
                Is.EqualTo(Show(1677722f / 16777216f)));
            Assert.That(Show(new GVec2(one, 0f).Lerp(new GVec2(tenth, 0f), one).x),
                Is.EqualTo(Show(1677722f / 16777216f)));
        }

        [Test]
        public void NormalizedWithoutALogStillGivesZero()
        {
            // No ILog registered (dotnet tests, early start): Godot's error is dropped, the answer is the same.
            Services.Reset();
            GVec3 v = new GVec3(float.PositiveInfinity, 0f, 0f).Normalized();
            Assert.That(v == GVec3.ZERO, Is.True);
            Assert.That(new GVec2(float.NaN, 0f).Normalized() == GVec2.ZERO, Is.True);
        }
    }
}
