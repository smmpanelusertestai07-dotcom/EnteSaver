// GDict against Godot 4.7.2's Dictionary: Goldens/Core/gdict.json (each script's return values, the order of
// the keys after each step and JSON.stringify without sorting), plus what C# code needs on top (the error of a
// missing key, literals, enumeration while it changes, the order kept through many erasures).
using System;
using System.Collections.Generic;
using NUnit.Framework;

namespace WolfArena.Core.Tests
{
    [TestFixture]
    [Category("Golden")]
    public sealed class GDictTests
    {
        RecordingLog log;

        [SetUp]
        public void SetUp()
        {
            log = new RecordingLog();
            Services.Reset();
            Services.Register<ILog>(log);
        }

        [TearDown]
        public void TearDown() => Services.Reset();

        [Test]
        public void ScriptsMatchGodotsDictionaryStepByStep()
        {
            var bad = new Mismatches("gdict.json");
            var scripts = (List<object>)Goldens.Load("gdict.json")["scripts"];
            int steps = 0;
            for (int si = 0; si < scripts.Count; si++)
            {
                var d = new GDict();
                foreach (Dictionary<string, object> step in (List<object>)scripts[si])
                {
                    var op = (List<object>)step["op"];
                    string name = (string)op[0];
                    object Arg(int i) => Goldens.Value(op[i]);
                    object ret = null;
                    switch (name)
                    {
                        case "set": d[(string)Arg(1)] = Arg(2); break;
                        case "erase": ret = d.Erase((string)Arg(1)); break;
                        case "merge": d.Merge((GDict)Arg(1), (bool)Arg(2)); break;
                        case "clear": d.Clear(); break;
                        case "get": ret = d.Get((string)Arg(1), Arg(2)); break;
                        case "has": ret = d.Has((string)Arg(1)); break;
                        case "keys": ret = new List<object>(d.Keys()); break;
                        case "values": ret = d.Values(); break;
                        case "size": ret = (long)d.Count; break;
                        case "is_empty": ret = d.IsEmpty(); break;
                        case "duplicate": ret = d.Duplicate((bool)Arg(1)); break;
                        default: Assert.Fail("unknown golden op " + name); break;
                    }
                    string label = "script " + si.ToString(System.Globalization.CultureInfo.InvariantCulture) + " " + name;
                    bad.Value(label, "ret", Goldens.Value(step["ret"]), ret);
                    bad.Value(label, "after", Goldens.Value(step["after"]), d);
                    bad.Text(label, "unsorted", Goldens.Text(step["unsorted"]), GodotJson.Stringify(d, "", false));
                    steps++;
                }
            }
            bad.AssertNone(steps);
            Assert.That(scripts.Count, Is.EqualTo(Goldens.IndexCount("gdict.json")));
            Assert.That(log.TakeProblems(), Is.Empty);
        }

        [Test]
        public void KeepsInsertionOrderThroughErasesAndPacking()
        {
            var d = new GDict();
            for (int i = 0; i < 100; i++) d["k" + i.ToString(System.Globalization.CultureInfo.InvariantCulture)] = (long)i;
            for (int i = 0; i < 100; i += 3) Assert.That(d.Erase("k" + i.ToString(System.Globalization.CultureInfo.InvariantCulture)), Is.True);
            d["k0"] = -1L;   // erased, so it goes to the end
            d["k1"] = -2L;   // there, so it keeps its place
            var expected = new List<string>();
            for (int i = 0; i < 100; i++)
            {
                if (i % 3 != 0) expected.Add("k" + i.ToString(System.Globalization.CultureInfo.InvariantCulture));
            }
            expected.Add("k0");
            Assert.That(d.Keys(), Is.EqualTo(expected));
            Assert.That(d.Count, Is.EqualTo(expected.Count));
            Assert.That(d["k1"], Is.EqualTo(-2L));
            Assert.That(d.Get("k3", "gone"), Is.EqualTo("gone"));
            var seen = new List<string>();
            foreach (var kv in d) seen.Add(kv.Key);
            Assert.That(seen, Is.EqualTo(expected));
            d.Clear();
            Assert.That(d.IsEmpty(), Is.True);
            d["z"] = 1L;
            Assert.That(d.Keys(), Is.EqualTo(new[] { "z" }));
        }

        [Test]
        public void MissingKeyIsGodotsError()
        {
            var d = new GDict { ["k"] = 1L };
            var e = Assert.Throws<KeyNotFoundException>(() => { object unused = d["missing"]; });
            Assert.That(e.Message, Is.EqualTo("Invalid access to property or key 'missing' on a base object of type 'Dictionary'."));
            Assert.That(d.Get("missing"), Is.Null);
            Assert.That(d.TryGetValue("k", out object v) && (long)v == 1L, Is.True);
            Assert.Throws<ArgumentNullException>(() => d[null] = 1L);
        }

        [Test]
        public void LiteralsRefuseAKeyTwiceAsGDScriptDoes()
        {
            var d = new GDict { { "b", 1L }, { "a", 2L } };
            Assert.That(d.Keys(), Is.EqualTo(new[] { "b", "a" }));
            Assert.Throws<ArgumentException>(() => d.Add("a", 3L));
        }

        [Test]
        public void EnumeratingWhileKeysComeOrGoFailsButNewValuesAreFine()
        {
            var d = new GDict { ["a"] = 1L, ["b"] = 2L };
            foreach (var kv in d) d[kv.Key] = (long)kv.Value * 10;
            Assert.That(d["a"], Is.EqualTo(10L));
            Assert.Throws<InvalidOperationException>(() =>
            {
                foreach (var kv in d) d["c" + kv.Key] = 0L;
            });
            Assert.Throws<InvalidOperationException>(() =>
            {
                foreach (var kv in d) d.Erase(kv.Key);
            });
        }

        [Test]
        public void DuplicateDeepCopiesWhatIsInsideAndShallowSharesIt()
        {
            var inner = new List<object> { 1L, 2L };
            var d = new GDict { ["a"] = new GDict { ["inner"] = inner }, ["b"] = 1.5 };
            GDict shallow = d.Duplicate();
            GDict deep = d.Duplicate(true);
            Assert.That(ReferenceEquals(shallow["a"], d["a"]), Is.True);
            Assert.That(ReferenceEquals(deep["a"], d["a"]), Is.False);
            Assert.That(ReferenceEquals(((GDict)deep["a"])["inner"], inner), Is.False);
            Assert.That(GV.Equal(deep, d), Is.True);
            inner.Add(3L);
            Assert.That(GV.Equal(deep, d), Is.False);
            Assert.That(GV.Equal(shallow, d), Is.True);
            var self = new GDict { ["x"] = 1L };
            self.Merge(self, true);
            Assert.That(self.Keys(), Is.EqualTo(new[] { "x" }));
        }
    }
}
