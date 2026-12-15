// The qa lane (STEP 3): GodotVariant's unit tests, with values Godot 4.7.2 printed (var_to_str, hash() and str() of
// the values tests/thumb.gd and tests/aim_lab.gd make). ThumbGoldenTests holds the many more Godot made in one run.
// Engine-free: dotnet runs them (Dotnet/WolfArena.Tour.Tests, also under de-DE), Unity too (WolfArena.Tour.Tests).
using System.Collections.Generic;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Tour.Tests
{
    public class GodotVariantTests
    {
        [Test]
        public void APlanIsWrittenAsVarToStrWritesIt()
        {
            var plan = new GDict
            {
                { "family", "tap" },
                { "fires", new List<object> { new List<object> { 0L, 3L } } },
                {
                    "strokes", new List<object>
                    {
                        new List<object>
                        {
                            0L, true,
                            new List<GVec2> { new GVec2(0.1f, -0.25f), new GVec2(0f, 1f), new GVec2(1e-7f, 123456.7f) },
                        },
                        new List<object> { 2L, true, new List<object>(), 1.25, 5L },
                    }
                },
                { "comp", 0.0 },
                { "size", 0.05 },
                { "len", 4L },
                { "plain", true },
            };
            const string text = "{\n\"comp\": 0.0,\n\"family\": \"tap\",\n\"fires\": [[0, 3]],\n\"len\": 4,\n\"plain\": true,\n" +
                                "\"size\": 0.05,\n\"strokes\": [[0, true, Array[Vector2]([Vector2(0.1, -0.25), Vector2(0, 1), " +
                                "Vector2(1e-07, 123456.7)])], [2, true, [], 1.25, 5]]\n}";
            Assert.That(GodotVariant.VarToStr(plan), Is.EqualTo(text), "keys sorted, one a line; a typed array named");
            Assert.That(GStr.Hash(text), Is.EqualTo(4037009841u), "Godot's var_to_str(plan).hash()");
            Assert.That(GodotVariant.VarToStr(new GDict()), Is.EqualTo("{}"));
        }

        [Test]
        public void FloatsAreSpelledAsVarToStrSpellsThem()
        {
            Assert.That(GodotVariant.FloatText(0.0), Is.EqualTo("0.0"));
            Assert.That(GodotVariant.FloatText(-0.0), Is.EqualTo("0.0"));
            Assert.That(GodotVariant.FloatText(0.1), Is.EqualTo("0.1"));
            Assert.That(GodotVariant.FloatText(0.1f), Is.EqualTo("0.1"), "a float32 held exactly: its own shortest digits");
            Assert.That(GodotVariant.FloatText(0.3f), Is.EqualTo("0.3"));
            Assert.That(GodotVariant.FloatText(1e-5), Is.EqualTo("1e-05"));
            Assert.That(GodotVariant.FloatText(1e15), Is.EqualTo("1e+15"));
            Assert.That(GodotVariant.FloatText(1e10), Is.EqualTo("10000000000.0"));
            Assert.That(GodotVariant.FloatText(1.0 / 3.0), Is.EqualTo("0.3333333333333333"), "any other double: its own shortest digits");
            Assert.That(GodotVariant.FloatText(new Pcg32(7).RandfRange(0.3, 0.9)), Is.EqualTo("0.5589042"),
                "rng.seed = 7; var_to_str(rng.randf_range(0.3, 0.9))");
            Assert.That(GodotVariant.VarToStr(new GVec2(16777216f, -0f)), Is.EqualTo("Vector2(16777216, 0)"));
            Assert.That(GodotVariant.VarToStr(new GVec2(1e16f, 123456789f)), Is.EqualTo("Vector2(1e+16, 123456790)"));
            Assert.That(GodotVariant.VarToStr(new GVec2(1f / 3f, 0.7f)), Is.EqualTo("Vector2(0.33333334, 0.7)"));
        }

        [Test]
        public void StringsListsAndTheRestAreWrittenAsGodotsAre()
        {
            Assert.That(GodotVariant.VarToStr("a\"b\\c\nd"), Is.EqualTo("\"a\\\"b\\\\c\nd\""), "only \\ and \" escaped");
            Assert.That(GodotVariant.VarToStr(new List<object>()), Is.EqualTo("[]"));
            Assert.That(GodotVariant.VarToStr(new List<GVec2>()), Is.EqualTo("Array[Vector2]([])"));
            Assert.That(GodotVariant.VarToStr(new List<object> { null, false, -3L, 2 }), Is.EqualTo("[null, false, -3, 2]"));
            Assert.Throws<System.ArgumentException>(() => GodotVariant.VarToStr(new object()));
        }

        [Test]
        public void ArraysHashAsGodotsHash()
        {
            Assert.That(GodotVariant.Hash(new List<object> { 1L, "ar", "5", "stand", "on" }), Is.EqualTo(4287662280L));
            Assert.That(GodotVariant.Hash(new List<object> { 12345L, 0L }), Is.EqualTo(811254935L));
            Assert.That(GodotVariant.Hash(new List<object> { 12345L, 0L, "strafe" }), Is.EqualTo(1972658279L));
            Assert.That(GodotVariant.Hash("abc"), Is.EqualTo((long)GStr.Hash("abc")), "a String: its djb2");
        }

        [Test]
        public void Vector3sAreWrittenAsStrWritesThem()
        {
            Assert.That(GodotVariant.Vector3Str(new GVec3(1.25f, 0f, -3.4f)), Is.EqualTo("(1.25, 0.0, -3.4)"));
            Assert.That(GodotVariant.Vector3Str(new GVec3(12.3f, 0.1f, -3.45678f)), Is.EqualTo("(12.3, 0.1, -3.45678)"));
            GVec3 snapped = GodotVariant.Snapped(new GVec3(1.26f, -0.04f, 7.951f), 0.1f);
            Assert.That(snapped.x, Is.EqualTo(1.3f).Within(1e-6f));
            Assert.That(snapped.y, Is.EqualTo(0f).Within(1e-6f));
            Assert.That(snapped.z, Is.EqualTo(8f).Within(1e-6f));
        }
    }
}
