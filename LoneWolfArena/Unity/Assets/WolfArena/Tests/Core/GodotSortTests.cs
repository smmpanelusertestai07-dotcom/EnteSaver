// GodotSort (GV.Sort, GV.SortCustom) against Godot 4.7.2: Goldens/Core/sort.json, made by Godot itself with
// Goldens/Core/make_core.gd. sort_custom by key call by call (which pairs the comparator is asked about, in which
// order, and the order the equal keys are left in), comparators that are not a strict order (Godot's "bad
// comparison function" error), Array.sort() with Variant's "<", and the packed arrays' sort().
using System;
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;

namespace WolfArena.Core.Tests
{
    [TestFixture]
    [Category("Golden")]
    public sealed class GodotSortTests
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
            if (golden == null) golden = Goldens.Load("sort.json");
            return (List<object>)golden[name];
        }

        static readonly string[] Sections = { "custom", "bad", "variant", "packed" };

        [Test]
        public void SortGoldenSectionsAreAllKnown()
        {
            if (golden == null) golden = Goldens.Load("sort.json");
            var known = new HashSet<string>(StringComparer.Ordinal) { "about", "godot", "pin", "maker" };
            known.UnionWith(Sections);
            long rows = 0;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var kv in golden)
            {
                Assert.That(known.Contains(kv.Key), "sort.json has a section this test does not know: " + kv.Key);
                seen.Add(kv.Key);
                if (kv.Value is List<object> list) rows += list.Count;
            }
            foreach (string s in Sections) Assert.That(seen.Contains(s), "sort.json has no section " + s);
            Assert.That(rows, Is.EqualTo(Goldens.IndexCount("sort.json")));
        }

        // make_core.gd's _sort_by_key: [key, id] items sorted by key with a comparator that records its calls.
        sealed class Item
        {
            public long Key;
            public long Id;
        }

        sealed class Sorted
        {
            public readonly List<object> Ids = new List<object>();
            public readonly List<object> Trace = new List<object>();
            public long Fnv;
        }

        static Sorted SortByKey(List<object> keys, string less)
        {
            var items = new List<Item>();
            for (int i = 0; i < keys.Count; i++) items.Add(new Item { Key = (long)keys[i], Id = i });
            var result = new Sorted();
            Func<Item, Item, bool> compare;
            switch (less)
            {
                case "lt":
                    compare = (x, y) => Record(result, x, y, x.Key < y.Key);
                    break;
                case "le":
                    compare = (x, y) => Record(result, x, y, x.Key <= y.Key);
                    break;
                case "true":
                    compare = (x, y) => Record(result, x, y, true);
                    break;
                default:
                    throw new ArgumentException("no comparator " + less);
            }
            GV.SortCustom(items, compare);
            foreach (Item item in items) result.Ids.Add(item.Id);
            // FNV-1a over the calls, 32 bits, as make_core.gd computes it.
            ulong h = 2166136261;
            foreach (List<object> call in result.Trace)
            {
                h = ((h ^ (ulong)(long)call[0]) * 16777619UL) & 0xFFFFFFFFUL;
                h = ((h ^ (ulong)(long)call[1]) * 16777619UL) & 0xFFFFFFFFUL;
            }
            result.Fnv = (long)h;
            return result;
        }

        static bool Record(Sorted result, Item x, Item y, bool answer)
        {
            result.Trace.Add(new List<object> { x.Id, y.Id });
            return answer;
        }

        static string Show(List<object> keys)
        {
            string text = Goldens.Show(keys);
            return text.Length > 120 ? text.Substring(0, 120) + "...(" + keys.Count.ToString(CultureInfo.InvariantCulture) + " keys)" : text;
        }

        [Test]
        public void SortCustomMatchesGodotCallByCall()
        {
            var bad = new Mismatches("sort.json custom");
            List<object> rows = Section("custom");
            foreach (List<object> row in rows)
            {
                var keys = (List<object>)row[0];
                string label = "sort_custom " + Show(keys);
                Sorted got = SortByKey(keys, "lt");
                bad.Value(label, "ids", row[1], got.Ids);
                bad.Value(label, "calls", row[2], (long)got.Trace.Count);
                bad.Value(label, "fnv", row[3], got.Fnv);
                if (row[4] != null) bad.Value(label, "trace", row[4], got.Trace);
                bad.Log(label, "log", new List<string>(), log.TakeProblems());
            }
            bad.AssertNone(rows.Count);
        }

        [Test]
        public void ComparatorsThatAreNotAStrictOrderMatchGodot()
        {
            // Godot checks sort_custom's comparator where a broken one would run past the array: it prints "bad
            // comparison function; sorting will be broken", stops that scan and goes on.
            var bad = new Mismatches("sort.json bad");
            List<object> rows = Section("bad");
            int errors = 0;
            foreach (List<object> row in rows)
            {
                string less = (string)row[0];
                var keys = (List<object>)row[1];
                string label = less + " " + Show(keys);
                Sorted got = SortByKey(keys, less);
                bad.Value(label, "ids", row[2], got.Ids);
                bad.Value(label, "calls", row[3], (long)got.Trace.Count);
                bad.Value(label, "fnv", row[4], got.Fnv);
                List<string> expected = Goldens.Log(row[5]);
                errors += expected.Count;
                bad.Log(label, "log", expected, log.TakeProblems());
            }
            bad.AssertNone(rows.Count);
            Assert.That(errors, Is.GreaterThan(0), "sort.json bad: no case made Godot print its error");
        }

        [Test]
        public void ArraySortWithVariantLessMatchesGodot()
        {
            var bad = new Mismatches("sort.json variant");
            List<object> rows = Section("variant");
            foreach (List<object> row in rows)
            {
                var list = (List<object>)Goldens.Value(row[0]);
                string label = "sort " + Goldens.Show(list);
                if (label.Length > 160) label = label.Substring(0, 160) + "...";
                GV.Sort(list);
                bad.Value(label, "sorted", Goldens.Value(row[1]), list);
                bad.Log(label, "log", Goldens.Log(row[2]), log.TakeProblems());
            }
            bad.AssertNone(rows.Count);
        }

        [Test]
        public void PackedArraySortsMatchGodot()
        {
            var bad = new Mismatches("sort.json packed");
            List<object> rows = Section("packed");
            foreach (List<object> row in rows)
            {
                string kind = (string)row[0];
                var input = (List<object>)row[1];
                var expected = (List<object>)row[2];
                switch (kind)
                {
                    case "float64":
                    {
                        var list = new List<double>();
                        foreach (object x in input) list.Add(Goldens.Bits(x));
                        GV.Sort(list);
                        var bits = new List<object>();
                        foreach (double x in list) bits.Add(Goldens.BitsOf(x));
                        bad.Value("PackedFloat64Array " + Goldens.Show(input), "sorted", expected, bits);
                        break;
                    }
                    case "int64":
                    {
                        var list = new List<long>();
                        foreach (object x in input) list.Add(Goldens.I64(x));
                        GV.Sort(list);
                        var want = new List<object>();
                        foreach (object x in expected) want.Add(Goldens.I64(x));
                        bad.Value("PackedInt64Array " + Goldens.Show(input), "sorted", want, list.ConvertAll(x => (object)x));
                        break;
                    }
                    case "string":
                    {
                        var list = new List<string>();
                        foreach (object x in input) list.Add(Goldens.Text(x));
                        GV.Sort(list);
                        var want = new List<object>();
                        foreach (object x in expected) want.Add(Goldens.Text(x));
                        bad.Value("PackedStringArray", "sorted", want, list.ConvertAll(x => (object)x));
                        break;
                    }
                    default:
                        bad.Add(kind, "kind", "float64 / int64 / string", kind);
                        break;
                }
                bad.Log(kind, "log", new List<string>(), log.TakeProblems());
            }
            bad.AssertNone(rows.Count);
        }

        // The reviewer's three keys: Godot's insertion sort leaves the two 3s in their order (ids 2, 0, 1), where
        // List<T>.Sort gives 2, 1, 0. Past 16 elements Godot's sort is not stable at all (sort.json "custom").
        [Test]
        public void EqualKeysEndUpInGodotsOrder()
        {
            Sorted got = SortByKey(new List<object> { 3L, 3L, 1L }, "lt");
            Assert.That(got.Ids, Is.EqualTo(new List<object> { 2L, 0L, 1L }));
            var words = new List<string> { "！", "\U0001F600", "a" };
            GV.Sort(words);
            // By code point (U+FF01 before U+1F600), not by UTF-16 unit as string.CompareOrdinal would have it.
            Assert.That(words, Is.EqualTo(new List<string> { "a", "！", "\U0001F600" }));
        }
    }
}
