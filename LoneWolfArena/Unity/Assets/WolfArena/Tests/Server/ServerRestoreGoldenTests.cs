using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Text.RegularExpressions;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Server.Tests
{
    /// <summary>
    /// STEP 3a against Godot's own answers (Goldens/Server/restore.json, made by make_restore.gd from
    /// scripts/device_restore.gd at the pin with Godot 4.7.2): every const; the keys (pbkdf2_sha256 on the RFC inputs
    /// and others, derive: the look-up id and both keys, with ROUNDS too); what a copy holds (fields_of, sum_of); the
    /// copy: Godot's sealed copies open here as they opened there, and sealed again here with Godot's IV they are the
    /// same text; open_blob on 121 copies made byte by byte; clean_fields. Each case as Godot gave it. The other way (a
    /// copy this port seals, opened by Godot's open_blob): ServerFromUnityTests.
    /// </summary>
    [Category("Golden")]
    public class ServerRestoreGoldenTests
    {
        const string GOLDEN = "restore.json";
        static readonly Regex UpperSnake = new Regex("^[A-Z][A-Z0-9_]*$");
        static readonly Dictionary<string, RestoreKeys> Made = new Dictionary<string, RestoreKeys>(StringComparer.Ordinal);

        static List<object> Cases(string key) => Golden.List(GOLDEN, key);

        /// JSON.stringify's text with the keys in their own order (make_restore.gd's _text: the outputs that are not
        /// Strings; clean_fields keeps the order a copy's JSON had, fields_of its own).
        static string Own(object v) => GodotJson.Stringify(v, "", false);

        /// A golden text as the Godot script's own literals were: each integer literal a long (Golden.Json), any other
        /// number a double, an object a GDict, an array a List (the seal cases' fields: ints only, 2^53 - 1 among them,
        /// which Golden.Input's "ints" would leave a double).
        static object Literal(string text) => Typed(Golden.Json.Parse(text));

        static object Typed(object v)
        {
            if (v is Dictionary<string, object> d)
            {
                var g = new GDict();
                foreach (KeyValuePair<string, object> e in d)
                    g[e.Key] = Typed(e.Value);
                return g;
            }
            if (v is List<object> list)
            {
                var a = new List<object>(list.Count);
                foreach (object x in list)
                    a.Add(Typed(x));
                return a;
            }
            return v;
        }

        /// derive(id, rounds), made once a test run (as make_restore.gd's _keys_of; ROUNDS takes a while).
        static RestoreKeys KeysOf(string id, long rounds)
        {
            string k = id + "/" + rounds.ToString(CultureInfo.InvariantCulture);
            if (!Made.TryGetValue(k, out RestoreKeys keys))
            {
                keys = DeviceRestore.Derive(id, rounds);
                Made[k] = keys;
            }
            return keys;
        }

        // ------------------------------------------------------------------ the consts

        /// Every const of device_restore.gd (JSON.stringify's text of each) is DeviceRestore's public const of the
        /// same UPPER_SNAKE name with the same value, and DeviceRestore has no other; game.gd's COUNTER_MAX, which
        /// clean_fields and _count read, is its COUNTER_MAX.
        [Test]
        public void EveryConstIsGodots()
        {
            var golden = Golden.Obj(Golden.Obj(Golden.Load(GOLDEN)["consts"])["consts"]);
            var mine = new Dictionary<string, object>(StringComparer.Ordinal);
            foreach (FieldInfo f in typeof(DeviceRestore).GetFields(BindingFlags.Public | BindingFlags.Static))
            {
                if (UpperSnake.IsMatch(f.Name) && (f.IsLiteral || f.IsInitOnly))
                    mine[f.Name] = f.GetValue(null);
            }
            var missing = new List<string>();
            foreach (string name in golden.Keys)
            {
                if (!mine.ContainsKey(name))
                    missing.Add(name);
            }
            var extra = new List<string>();
            foreach (string name in mine.Keys)
            {
                if (!golden.ContainsKey(name))
                    extra.Add(name);
            }
            Assert.That(missing, Is.Empty, "Godot's consts DeviceRestore lacks");
            Assert.That(extra, Is.Empty, "DeviceRestore consts Godot does not have");
            Assert.That(golden.Count, Is.EqualTo(27));
            foreach (var kv in golden)
                Assert.That(ServerConstsTests.GodotText(mine[kv.Key]), Is.EqualTo(Golden.Str(kv.Value)), kv.Key);
            Assert.That(DeviceRestore.COUNTER_MAX.ToString(CultureInfo.InvariantCulture),
                Is.EqualTo(Golden.Str(Golden.Obj(Golden.Load(GOLDEN)["consts"])["counter_max"])), "game.gd's COUNTER_MAX");
        }

        // ------------------------------------------------------------------ the keys

        /// pbkdf2_sha256: the RFC test vectors, derive's own input, a password longer than a block, letters of other
        /// scripts; an empty password (HMAC refuses it: 32 zero bytes, as Godot), an empty salt, 0 and fewer rounds.
        [Test]
        public void Pbkdf2IsGodots()
        {
            var cases = Cases("pbkdf2");
            Assert.That(cases.Count, Is.EqualTo(15));
            foreach (object c in cases)
            {
                var o = Golden.Obj(c);
                string pw = Golden.Str(o["pw"]), salt = Golden.Str(o["salt"]);
                long rounds = Golden.Long(o["rounds"]);
                byte[] got = DeviceRestore.Pbkdf2Sha256(GStr.HexDecode(pw), GStr.HexDecode(salt), rounds);
                Assert.That(GStr.HexEncode(got), Is.EqualTo(Golden.Str(o["out"])),
                    "pbkdf2_sha256(" + pw + ", " + salt + ", " + rounds.ToString(CultureInfo.InvariantCulture) + ")");
            }
        }

        /// derive: dev, enc and mac for restore_unit.gd's two phones (ID with ROUNDS: its DEV_ID), an empty id,
        /// capitals, other scripts' letters and a line end (derive takes any text).
        [Test]
        public void DeriveIsGodots()
        {
            var cases = Cases("derive");
            Assert.That(cases.Count, Is.EqualTo(9));
            bool withRounds = false;
            foreach (object c in cases)
            {
                var o = Golden.Obj(c);
                string id = Golden.Str(o["id"]);
                long rounds = Golden.Long(o["rounds"]);
                withRounds |= rounds == DeviceRestore.ROUNDS;
                RestoreKeys k = KeysOf(id, rounds);
                string what = "derive(" + Golden.Out(id) + ", " + rounds.ToString(CultureInfo.InvariantCulture) + ")";
                Assert.That(k.Dev, Is.EqualTo(Golden.Str(o["dev"])), what + ".dev");
                Assert.That(GStr.HexEncode(k.Enc), Is.EqualTo(Golden.Str(o["enc"])), what + ".enc");
                Assert.That(GStr.HexEncode(k.Mac), Is.EqualTo(Golden.Str(o["mac"])), what + ".mac");
            }
            Assert.That(withRounds, Is.True, "a case derives with ROUNDS, the game's own");
        }

        // ------------------------------------------------------------------ what a copy holds

        /// fields_of: a profile's numbers as ints (the game's) or as JSON.parse gives them (floats), missing, out of
        /// range, of other kinds; with an account and without; the keys in fields_of's own order.
        [Test]
        public void FieldsOfIsGodots()
        {
            var cases = Cases("fields_of");
            Assert.That(cases.Count, Is.EqualTo(14));
            foreach (object c in cases)
            {
                var o = Golden.Obj(c);
                string profile = Golden.Str(o["profile"]);
                var p = (GDict)Golden.Input(profile, (bool)o["ints"]);
                GDict got = DeviceRestore.FieldsOf(p, Golden.Str(o["id"]), Golden.Str(o["install"]), Golden.Long(o["now"]));
                Assert.That(Own(got), Is.EqualTo(Golden.Str(o["out"])), "fields_of(" + profile + ", " + Golden.Str(o["id"]) + ")");
            }
        }

        /// sum_of: fields_of's copies, and fields of other kinds (JSON.stringify's text of each, as Godot writes it).
        [Test]
        public void SumOfIsGodots()
        {
            var cases = Cases("sum_of");
            Assert.That(cases.Count, Is.EqualTo(11));
            foreach (object c in cases)
            {
                var o = Golden.Obj(c);
                string fields = Golden.Str(o["fields"]);
                Assert.That(DeviceRestore.SumOf((GDict)Golden.Input(fields, (bool)o["ints"])), Is.EqualTo(Golden.Str(o["out"])),
                    "sum_of(" + fields + ")");
            }
        }

        // ------------------------------------------------------------------ the copy

        /// The copies Godot sealed (a random IV each): each opens here as it opened there, and sealed here with its IV
        /// (the 16 bytes after the version) it is the same text, byte for byte.
        [Test]
        public void GodotsCopiesOpenHereAndSealedHereTheyAreTheSame()
        {
            var cases = Cases("seal");
            Assert.That(cases.Count, Is.EqualTo(6));
            foreach (object c in cases)
            {
                var o = Golden.Obj(c);
                string fields = Golden.Str(o["fields"]), blob = Golden.Str(o["blob"]);
                RestoreKeys keys = KeysOf(Golden.Str(o["id"]), Golden.Long(o["rounds"]));
                Assert.That(Own(DeviceRestore.OpenBlob(blob, keys)), Is.EqualTo(Golden.Str(o["out"])), "open_blob(seal(" + fields + "))");
                byte[] raw = GStr.FromBase64(blob);
                Assert.That(raw.Length, Is.GreaterThan(17), "Godot's copy of " + fields);
                var iv = new byte[16];
                Buffer.BlockCopy(raw, 1, iv, 0, 16);
                Assert.That(DeviceRestore.Seal((GDict)Literal(fields), keys, iv), Is.EqualTo(blob),
                    "seal(" + fields + ") with Godot's IV " + GStr.HexEncode(iv));
            }
        }

        /// open_blob on copies made byte by byte: Godot's own, cut short, longer, changed in each part, of other
        /// versions, with other keys, bad padding, text that is not UTF-8, a NUL or a byte order mark, JSON that is not
        /// an object, fields of the wrong kinds or sizes, the shared mark, both sides of BLOB_MAX.
        [Test]
        public void OpenBlobIsGodotsForEveryCopy()
        {
            var cases = Cases("open_blob");
            Assert.That(cases.Count, Is.EqualTo(121));
            int opened = 0, newer = 0;
            foreach (object c in cases)
            {
                var o = Golden.Obj(c);
                string want = Golden.Str(o["out"]);
                GDict got = DeviceRestore.OpenBlob(Golden.Str(o["blob"]), KeysOf(Golden.Str(o["id"]), Golden.Long(o["rounds"])));
                Assert.That(Own(got), Is.EqualTo(want), "open_blob: " + Golden.Str(o["what"]));
                opened += GV.Str(got["err"]) == "" ? 1 : 0;
                newer += GV.Str(got["err"]) == "newer" ? 1 : 0;
            }
            Assert.That(opened > 10 && newer > 2, Is.True, "the cases open, refuse and tell a newer version apart (" + opened + ", " + newer + ")");
        }

        /// clean_fields: a copy's fields as JSON.parse gives them (every number a float) and with whole numbers as ints.
        [Test]
        public void CleanFieldsIsGodots()
        {
            var cases = Cases("clean_fields");
            Assert.That(cases.Count, Is.EqualTo(40));
            foreach (object c in cases)
            {
                var o = Golden.Obj(c);
                string input = Golden.Str(o["in"]);
                bool ints = (bool)o["ints"];
                Assert.That(Own(DeviceRestore.CleanFields((GDict)Golden.Input(input, ints))), Is.EqualTo(Golden.Str(o["out"])),
                    "clean_fields(" + input + (ints ? ", ints)" : ")"));
            }
        }
    }
}
