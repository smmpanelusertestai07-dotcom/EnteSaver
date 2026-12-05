// Data lane: Guard's signed dictionaries (guard.gd _canonical, sign_dict and verify_dict on dictionaries) against
// Goldens/Save/guard.json and the Godot-signed profiles of Goldens/Save/profile/ (make_save.gd, Godot 4.7.2, pin
// 19eeff1). The signature is over Godot's JSON text of the canonical body, so these need the foundation lane's
// GDict and GodotJson: while this branch has only their contract stubs, each test here is skipped with that
// reason (Ignore); once they are merged, every test runs as it is. Ported Godot tests: run_tests.gd _test_guard's
// signed-profile checks.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Save.Tests
{
    public class GuardDictTests
    {
        static GoldenObject Golden => GuardTests.Golden;

        [Test]
        public void CanonicalOfEveryGoldenValueIsGodots()
        {
            NeedGodotJson();
            var cases = (List<object>)Golden["canonical"];
            Assert.That(cases.Count, Is.EqualTo(29));
            foreach (GoldenObject c in cases)
            {
                string json = (string)c["json"];
                object canonical = Guard.Canonical(GodotJson.ParseString(json));
                var want = (GoldenObject)c["canonical"];
                AssertTyped(canonical, want["value"], want["types"], json);
                Assert.That(GodotJson.Stringify(canonical, "", true), Is.EqualTo(c["signed_as"]), json);
            }
        }

        [Test]
        public void SignDictSignsTheSortedCompactTextOfTheCanonicalBody()
        {
            NeedGodotJson();
            var guard = new Guard(GuardTests.TestId, "dev", null);
            var cases = (List<object>)Golden["sign_dict"];
            Assert.That(cases.Count, Is.EqualTo(4));
            GuardTests.InEachCulture(() =>
            {
                foreach (GoldenObject c in cases)
                {
                    string json = (string)c["json"];
                    var data = (GDict)GodotJson.ParseString(json);
                    string before = GodotJson.Stringify(data, "", false);
                    GDict signed = guard.SignDict(data);
                    var want = (GoldenObject)c["signed"];
                    AssertTyped(signed, want["value"], want["types"], json);   // the input's key order, "_sig" last
                    GDict body = signed.Duplicate(true);
                    body.Erase("_sig");
                    Assert.That(GodotJson.Stringify(body, "", true), Is.EqualTo(c["signed_text"]), json);
                    Assert.That(GodotJson.Stringify(signed, "\t"), Is.EqualTo(c["file_text"]), json);
                    Assert.That(GodotJson.Stringify(data, "", false), Is.EqualTo(before), "sign_dict leaves its input as it was");
                }
            });
        }

        [Test]
        public void VerifyDictAcceptsOnlyAnUnchangedBodySignedForThisDevice()
        {
            NeedGodotJson();
            var guard = new Guard(GuardTests.TestId, "dev", null);
            var cases = (List<object>)Golden["verify_dict"];
            Assert.That(cases.Count, Is.EqualTo(10));
            GuardTests.InEachCulture(() =>
            {
                foreach (GoldenObject c in cases)
                {
                    string what = (string)c["case"];
                    var input = (GoldenObject)c["input"];
                    GDict result = guard.VerifyDict((GDict)ToGodot(input["value"]));
                    Assert.That(result.Keys(), Is.EqualTo(new[] { "ok", "data" }), what);
                    Assert.That(result["ok"], Is.EqualTo(c["ok"]), what);
                    var data = (GoldenObject)c["data"];
                    AssertTyped(result["data"], data["value"], data["types"], what);
                }
            });
        }

        [Test]
        public void AGodotSignedProfileVerifiesInCSharpAndCSharpSignsItTheSame()
        {
            NeedGodotJson();
            var mine = new Guard(GuardTests.TestId, "dev", null);
            var other = new Guard(GuardTests.OtherId, "dev", null);
            var cases = (GoldenObject)GuardTests.Profiles["cases"];
            GuardTests.InEachCulture(() =>
            {
                int read = 0;
                foreach (string name in cases.Keys)
                {
                    var c = (GoldenObject)cases[name];
                    if (c["signed_text"] == null)
                        continue;                              // nothing read: broken, not an object, empty
                    string file = (string)((GoldenObject)c["phone"])[(string)c["read_from"]];
                    var parsed = (GDict)GodotJson.ParseString(File.ReadAllText(Path.Combine(GoldenJson.Dir("Save"), file),
                        new UTF8Encoding(false, true)));
                    GDict result = mine.VerifyDict(parsed);
                    Assert.That(result["ok"], Is.EqualTo(c["verified"]), name);
                    var data = (GDict)result["data"];
                    Assert.That(GodotJson.Stringify(data, "", true), Is.EqualTo(c["signed_text"]), name + ": the signed text");
                    string sig = GuardTests.FileSignature(file);
                    if ((bool)c["verified"])
                        Assert.That(mine.SignDict(data)["_sig"], Is.EqualTo(sig), name + ": C# signs it as Godot did");
                    if (name == "other_device")
                        Assert.That(other.VerifyDict(parsed)["ok"], Is.EqualTo(true), "other_device verifies on its own device");
                    read++;
                }
                Assert.That(read, Is.EqualTo(18));
            });
        }

        [Test]
        public void TestGuard_SignedProfile()
        {
            // run_tests.gd _test_guard: its signed-profile checks, check for check.
            NeedGodotJson();
            var guard = new Guard(GuardTests.TestId, "dev", null);
            var data = Dict("name", "ROOKIE", "xp", 1250L, "wins", 3L);
            GDict signed = guard.SignDict(data);
            Assert.That(signed.Has("_sig"), "profile gets a signature");
            var parsed = (GDict)GodotJson.ParseString(GodotJson.Stringify(signed));
            Assert.That(guard.VerifyDict(parsed)["ok"], Is.EqualTo(true), "signature survives a JSON round trip (ints become floats)");
            parsed["xp"] = 999999L;
            Assert.That(guard.VerifyDict(parsed)["ok"], Is.EqualTo(false), "edited profile is rejected");
            Assert.That(guard.VerifyDict(Dict("name", "OLD", "xp", 99999L))["ok"], Is.EqualTo(false), "an unsigned profile is rejected");
            Assert.That(guard.VerifyDict(Dict("name", "OLD", "_sig", 12345L))["ok"], Is.EqualTo(false),
                "a profile with a malformed signature is rejected");
            Assert.That(guard.VerifyDict(Dict("_sig", new List<object>()))["ok"], Is.EqualTo(false),
                "a profile with a malformed signature is rejected");
        }

        // ------------------------------------------------------------ helpers

        /// The foundation lane's GDict and GodotJson (its STEP 1b) are the contract's stubs until they are merged:
        /// then the probe works and every test here runs.
        static void NeedGodotJson()
        {
            try
            {
                var probe = new GDict();
                probe["probe"] = 1L;
                GodotJson.Stringify(probe, "", true);
                GodotJson.ParseString("{}");
            }
            catch (NotImplementedException)
            {
                Assert.Ignore("waits for the foundation lane's GDict and GodotJson (contract stubs on this branch)");
            }
        }

        static GDict Dict(params object[] keysAndValues)
        {
            var d = new GDict();
            for (int i = 0; i < keysAndValues.Length; i += 2)
                d[(string)keysAndValues[i]] = keysAndValues[i + 1];
            return d;
        }

        /// A golden value (GoldenObject, List, long, double, string, bool, null) as the game holds it.
        internal static object ToGodot(object v)
        {
            if (v is GoldenObject o)
            {
                var d = new GDict();
                foreach (string k in o.Keys)
                    d[k] = ToGodot(o[k]);
                return d;
            }
            if (v is List<object> a)
                return a.ConvertAll(ToGodot);
            return v;
        }

        /// actual is the golden's value with the golden's Godot types: dictionaries with the same keys in the same
        /// order, ints as long, floats as the same double.
        internal static void AssertTyped(object actual, object value, object types, string where)
        {
            if (types is GoldenObject keys)
            {
                Assert.That(actual, Is.TypeOf<GDict>(), where);
                var d = (GDict)actual;
                Assert.That(d.Keys(), Is.EqualTo(keys.Keys), where + ": the keys in order");
                foreach (string k in keys.Keys)
                    AssertTyped(d[k], ((GoldenObject)value)[k], keys[k], where + "." + k);
                return;
            }
            if (types is List<object> items)
            {
                Assert.That(actual, Is.TypeOf<List<object>>(), where);
                var a = (List<object>)actual;
                Assert.That(a.Count, Is.EqualTo(items.Count), where + ": the size");
                for (int i = 0; i < items.Count; i++)
                    AssertTyped(a[i], ((List<object>)value)[i], items[i], where + "[" + i.ToString(CultureInfo.InvariantCulture) + "]");
                return;
            }
            switch ((string)types)
            {
                case "int":
                    Assert.That(actual, Is.TypeOf<long>(), where);
                    Assert.That(actual, Is.EqualTo((long)value), where);
                    break;
                case "float":
                    Assert.That(actual, Is.TypeOf<double>(), where);
                    Assert.That(GuardTests.Bits((double)actual), Is.EqualTo(GuardTests.Bits(GuardTests.Num(value))), where);
                    break;
                case "String":
                    Assert.That(actual, Is.TypeOf<string>().And.EqualTo(value), where);
                    break;
                case "bool":
                    Assert.That(actual, Is.TypeOf<bool>().And.EqualTo(value), where);
                    break;
                case "Nil":
                    Assert.That(actual, Is.Null, where);
                    break;
                default:
                    Assert.Fail(where + ": a golden type this test does not know: " + types);
                    break;
            }
        }
    }
}
