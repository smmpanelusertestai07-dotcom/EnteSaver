using System;
using System.Collections.Generic;
using System.Diagnostics;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Core.Crypto;
using WolfArena.Save;

namespace WolfArena.Server.Tests
{
    /// <summary>
    /// tests/restore_unit.gd (pin 19eeff1): one [Test] per Godot test function, the same name, each check with its
    /// Godot message. STEP 3a: _keys and _copy; STEP 3b: _ids (the phone's id) and _copy's last three checks
    /// (apply's); STEP 3c (RestoreUnitTests.Phones.cs): the functions that run phones against the fake server
    /// (RestoreServer, CloudPhone), and _quiet. And the keys on a worker thread (_need, _derive_job and tick's and
    /// reset's lines about it: BeginDerive, TakeDerived, DropDerive), which restore_unit.gd only reaches through its
    /// phones. (RestoreRunTests has STEP 3b's own checks.)
    /// </summary>
    [Category("Golden")]
    public partial class RestoreUnitTests
    {
        const string ID = "3f9a6c1e2b7d4058";
        const string OTHER = "a17c09e44b2d6f38";
        const string DEV_ID = "cb907727fb4f136696b5f8da1b26ccd052cf9c45922405f144cfa064a1e94d6c";       // ID's dev with ROUNDS
        const string DEV_ID_1000 = "a7424931d4c359a75b23a2e8370919b87b0e77ef1cc5cabd67ea1fc74f22b711";  // .. with 1000 rounds

        static List<string> Sorted(IEnumerable<string> keys)
        {
            var list = new List<string>(keys);
            list.Sort(StringComparer.Ordinal);
            return list;
        }

        static string Text(IEnumerable<string> items) => "[" + string.Join(", ", items) + "]";

        static string RandId() => GStr.HexEncode(GCrypto.GenerateRandomBytes(16));

        static byte[] Concat(byte[] a, byte[] b)
        {
            var all = new byte[a.Length + b.Length];
            Buffer.BlockCopy(a, 0, all, 0, a.Length);
            Buffer.BlockCopy(b, 0, all, a.Length, b.Length);
            return all;
        }

        static byte[] Slice(byte[] b, int begin, int end)
        {
            var part = new byte[end - begin];
            Buffer.BlockCopy(b, begin, part, 0, part.Length);
            return part;
        }

        /// Game.DEFAULT_PROFILE (the data lane's GameState.DefaultProfile()), merged with `over` (restore_unit.gd's
        /// DEFAULT_PROFILE.duplicate(true) and merge).
        static GDict Profile(GDict over)
        {
            GDict p = GameState.DefaultProfile();
            p.Merge(over, true);
            return p;
        }

        /// A copy re-made with another version byte and a valid MAC (what a newer or an unknown game would file).
        static string WithVersion(byte[] raw, long v, RestoreKeys keys)
        {
            byte[] body = Slice(raw, 0, raw.Length - 32);
            body[0] = (byte)v;
            return GStr.Base64(Concat(body, GCrypto.HmacDigest(HashType.Sha256, keys.Mac, body)));
        }

        static string Err(GDict opened) => GV.Str(opened["err"]);

        // ------------------------------------------------------------------ the keys

        [Test]
        public void Keys()
        {
            byte[] pw = GStr.Utf8("password");
            byte[] salt = GStr.Utf8("salt");
            Assert.That(GStr.HexEncode(DeviceRestore.Pbkdf2Sha256(pw, salt, 1)) == "120fb6cffcf8b32c43e7225256c4f837a86548c92ccc35480805987cb70be17b"
                && GStr.HexEncode(DeviceRestore.Pbkdf2Sha256(pw, salt, 2)) == "ae4d0c95af6b46d32d0adff928f06dd02a303f8ef3c251dfd6e2d85a95474c43"
                && GStr.HexEncode(DeviceRestore.Pbkdf2Sha256(pw, salt, 4096)) == "c5e478d59288c841aa530db6845c4c8d962893a001ce4e11a4963873aa98134a",
                "restore: PBKDF2-HMAC-SHA256 gives the RFC test vectors");
            RestoreKeys k = DeviceRestore.Derive(ID);
            RestoreKeys k2 = DeviceRestore.Derive(ID, 1000);
            Assert.That(k.Dev == DEV_ID && k2.Dev == DEV_ID_1000,
                "restore: the look-up id is HMAC(PBKDF2(SHA-256(label + id)), \"dev\") with " + DeviceRestore.ROUNDS + " rounds, as made outside the game");
            RestoreKeys other = DeviceRestore.Derive(OTHER, 1000);
            Assert.That(k2.Enc.Length == 32 && k2.Mac.Length == 32 && GStr.HexEncode(k2.Enc) != GStr.HexEncode(k2.Mac)
                && k2.Dev != other.Dev && GStr.HexEncode(k2.Enc) != GStr.HexEncode(other.Enc)
                && !k2.Dev.Contains(GStr.HexEncode(k2.Enc).Substring(0, 16)),
                "restore: the AES and MAC keys are 32 bytes, unlike each other and the look-up id, and differ per phone");
        }

        // ------------------------------------------------------------------ the copy

        [Test]
        public void Copy()
        {
            RestoreKeys keys = DeviceRestore.Derive(ID, 1000);
            string pem = GoldenCloud.TestKey().SaveToString(false);     // (Godot: a new 2048-bit key; any private key's text)
            string me = RandId();
            GDict p = Profile(new GDict
            {
                ["name"] = "WOLFIE", ["bundle"] = "default", ["xp"] = 4321L, ["matches"] = 12L, ["wins"] = 7L, ["kills"] = 30L,
                ["friends"] = new GDict { ["f"] = new GDict { ["name"] = "FRED" } }, ["history"] = new List<object> { new GDict { ["enemy"] = "X" } },
                ["signature"] = "hello there", ["blocked"] = new List<object> { new GDict { ["id"] = "b" } },
            });
            GDict f = DeviceRestore.FieldsOf(p, me, "i1", 1700000000000);
            List<string> keysOf = Sorted(f.Keys());
            List<string> want = Sorted(DeviceRestore.FIELDS);
            Assert.That(Text(keysOf) == Text(want) && !new List<string>(DeviceRestore.FIELDS).Contains("key"),
                "restore: a copy holds exactly the listed fields, no key (" + Text(keysOf) + ")");
            string blob = DeviceRestore.Seal(f, keys);
            GDict opened = DeviceRestore.OpenBlob(blob, keys);
            var back = (GDict)opened["fields"];
            Assert.That(Err(opened) == "" && Text(Sorted(back.Keys())) == Text(want) && GV.Str(back["id"]) == me && GV.Str(back["name"]) == "WOLFIE"
                && GV.Int(back["xp"]) == 4321 && GV.Int(back["kills"]) == 30 && GV.Int(back["at"]) == 1700000000000,
                "restore: a copy opens with this phone's keys to the same fields");
            string plain = GodotJson.Stringify(f);
            Assert.That(!plain.Contains("FRED") && !plain.Contains("hello there") && !plain.Contains("enemy") && !plain.Contains("blocked")
                && !plain.Contains("PRIVATE KEY") && !plain.Contains(pem.Substring(0, 60)),
                "restore: no key, friend, history, signature line or blocked player goes into a copy");
            Assert.That(GStr.Length(blob) <= DeviceRestore.BLOB_MAX,
                "restore: a copy fits the server's " + DeviceRestore.BLOB_MAX + " characters (" + GStr.Length(blob) + ")");
            Assert.That(DeviceRestore.Seal(f, keys) != blob, "restore: each copy has its own IV");
            byte[] raw = GStr.FromBase64(blob);
            var broken = new List<string>();
            foreach (int atByte in new[] { 0, 5, 40, raw.Length - 40, raw.Length - 1 })
            {
                var b = (byte[])raw.Clone();
                b[atByte] = (byte)(b[atByte] ^ 0x01);
                if (Err(DeviceRestore.OpenBlob(GStr.Base64(b), keys)) == "")
                    broken.Add(atByte.ToString(System.Globalization.CultureInfo.InvariantCulture));
            }
            Assert.That(broken.Count == 0, "restore: a copy changed in its version, IV, text or MAC does not open (" + Text(broken) + ")");
            string cut = GStr.Base64(Slice(raw, 0, raw.Length - 16));
            Assert.That(Err(DeviceRestore.OpenBlob(cut, keys)) == "bad" && Err(DeviceRestore.OpenBlob(blob.Substring(0, blob.Length - 8), keys)) == "bad"
                && Err(DeviceRestore.OpenBlob("", keys)) == "bad" && Err(DeviceRestore.OpenBlob("not base64 at all!!", keys)) == "bad"
                && Err(DeviceRestore.OpenBlob(blob + "AAAA", keys)) == "bad" && Err(DeviceRestore.OpenBlob(blob + "\n", keys)) == "bad",
                "restore: a copy cut short, too long or not base64 does not open");
            Assert.That(Err(DeviceRestore.OpenBlob(blob, DeviceRestore.Derive(OTHER, 1000))) == "bad", "restore: another phone's keys do not open a copy");
            Assert.That(Err(DeviceRestore.OpenBlob(WithVersion(raw, DeviceRestore.VERSION + 1, keys), keys)) == "newer"
                && Err(DeviceRestore.OpenBlob(WithVersion(raw, 0, keys), keys)) == "bad",
                "restore: a newer version's copy is told apart (kept), an unknown older one does not open");
            // The earlier test build's copy (version 1) held the key: it never opens, whatever it holds.
            var v1 = new GDict
            {
                ["key"] = pem, ["name"] = "WOLFIE", ["outfit"] = "default", ["avatar"] = "", ["banner"] = "", ["xp"] = 1L, ["matches"] = 1L,
                ["wins"] = 0L, ["kills"] = 0L, ["at"] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), ["install"] = "i0",
            };
            Assert.That(Err(DeviceRestore.OpenBlob(WithVersion(GStr.FromBase64(DeviceRestore.Seal(v1, keys)), 1, keys), keys)) == "bad",
                "restore: a version 1 copy (it held the key) is never opened");
            GDict extra = f.Duplicate();
            extra["friends"] = new GDict { ["f"] = 1L };
            GDict wrongType = f.Duplicate();
            wrongType["xp"] = "lots";
            GDict notAnId = f.Duplicate();
            notAnId["id"] = "someone";
            GDict withKey = f.Duplicate();
            withKey["key"] = pem;
            GDict missing = f.Duplicate();
            missing.Erase("install");
            var refused = new List<string>();
            foreach (GDict d in new[] { extra, wrongType, notAnId, withKey, missing, new GDict { ["shared"] = "yes", ["at"] = 1L }, new GDict { ["shared"] = true } })
            {
                if (Err(DeviceRestore.OpenBlob(DeviceRestore.Seal(d, keys), keys)) == "")
                    refused.Add(Text(d.Keys()));
            }
            Assert.That(refused.Count == 0, "restore: a copy whose fields are not exactly the listed ones, of their kinds, does not open (" + Text(refused) + ")");
            GDict mark = DeviceRestore.OpenBlob(DeviceRestore.Seal(new GDict { ["shared"] = true, ["at"] = 5L }, keys), keys);
            Assert.That(Err(mark) == "" && ((GDict)mark["fields"]).Has("shared"), "restore: the shared mark opens as itself");
            // apply (STEP 3b): Game.clean_name and Game.avatar_ids are the data lane's GameState's (no Guard: it saves nothing).
            var game = new GameState(new MemoryFiles(), new TestClock(), null, new TestLog());
            GDict q = Profile(new GDict { ["xp"] = 100L, ["matches"] = 1L, ["name"] = "NEWNAME" });
            GDict pick = f.Duplicate();
            pick["avatar"] = "nobody_has_this";
            pick["banner"] = "gold_rush";
            DeviceRestore.Apply(pick, q, game);
            Assert.That(GV.Str(q["name"]) == "WOLFIE" && GV.Int(q["xp"]) == 4421 && GV.Int(q["matches"]) == 13 && GV.Int(q["wins"]) == 7
                && GV.Str(q["banner"]) == "gold_rush" && GV.Str(q["avatar"]) == GV.Str(GameState.DefaultProfile()["avatar"])
                && GV.Truthy(q["guest_ok"]) && GV.Truthy(q["name_set"]),
                "restore: a copy brings back the name, look and counts (added to this install's), skipping a picture the game does not have");
            GDict made = Profile(new GDict { ["xp"] = 100L, ["name"] = "NEWNAME", ["banner"] = "hive", ["guest_ok"] = true, ["name_set"] = true });
            DeviceRestore.Apply(pick, made, game, false);
            Assert.That(GV.Str(made["name"]) == "NEWNAME" && GV.Str(made["banner"]) == "hive" && GV.Int(made["xp"]) == 4421 && GV.Int(made["kills"]) == 30,
                "restore: without the look (a profile the player made already) only the counts are added");
            GDict lostKey = Profile(new GDict { ["xp"] = 4400L, ["matches"] = 12L, ["wins"] = 7L, ["kills"] = 31L });
            DeviceRestore.Apply(f, lostKey, game);
            Assert.That(GV.Int(lostKey["xp"]) == 4400 && GV.Int(lostKey["matches"]) == 12 && GV.Int(lostKey["wins"]) == 7 && GV.Int(lostKey["kills"]) == 31
                && GV.Str(lostKey["name"]) == "WOLFIE", "restore: a profile that already holds the copy's progress does not count it twice");
        }

        // ------------------------------------------------------------------ the phone (STEP 3b)

        [Test]
        public void Ids()
        {
            Assert.That(DeviceRestore.PlausibleId(ID) && DeviceRestore.PlausibleId(OTHER), "restore: a random-looking 16-hex id is taken");
            string[] bad = { "", "9774d56d682e549c", "0000000000000000", "ffffffffffffffff", "abababababababab", "1234123412341234",
                "0123456789abcdef", "3F9A6C1E2B7D4058", "3f9a6c1e2b7d405", "3f9a6c1e2b7d40581", "3f9a6c1e2b7d405g", "-f9a6c1e2b7d4058" };
            var taken = new List<string>();
            foreach (string id in bad)
            {
                if (DeviceRestore.PlausibleId(id))
                    taken.Add(id);
            }
            Assert.That(taken.Count == 0, "restore: off for ids that are empty, shared, repeated or not 16 lowercase hex digits (" + Text(taken) + ")");
            Assert.That(DeviceRestore.LooksEmulated("sdk_gphone64_x86_64", "arm64") && DeviceRestore.LooksEmulated("Android SDK built for x86", "arm64")
                && DeviceRestore.LooksEmulated("Pixel 7", "x86_64") && !DeviceRestore.LooksEmulated("SM-A155F", "arm64")
                && !DeviceRestore.LooksEmulated("Redmi Note 12", "arm32"), "restore: off on an emulator (its model name or an x86 build)");
            // (Godot asks the OS it runs on: a desktop. Here the IPlatform the game registers says it; none is no phone.)
            var desktop = new TestPlatform { OsName = "Linux", UniqueId = ID };
            var here = new DeviceRestore();
            Assert.That(DeviceRestore.PhoneId(desktop) == "" && DeviceRestore.PhoneId(null) == "" && !here.Enabled(),
                "restore: off where the game is not on an Android phone");
            using var env = new ServerUrlEnv("http://127.0.0.1:47841");
            var server = new RestoreServer();
            var log = new TestLog();
            var api = new ServerApi(server, new TestClock(), new MemoryFiles(), null, log);
            var c = new TestPhone();
            api.Cloud = c;
            var r = new DeviceRestore(api, null, new MemoryFiles(), new TestClock(), log, desktop);
            r.BeginLookup(c);
            Assert.That(r.Answer == "off" && server.Paths(DeviceRestore.FIND_PATH) == 0 && !r.Busy(), "restore: a desktop's first run makes no look-up");
        }

        // ------------------------------------------------------------------ the keys on a worker thread

        /// TakeDerived every few milliseconds (tick does every frame) until the worker's keys are taken: false the
        /// while (the keys not there yet), then true once.
        static void TakeWhenMade(DeviceRestore r)
        {
            var clock = Stopwatch.StartNew();
            while (!r.TakeDerived())
            {
                Assert.That(r.Keys, Is.Null, "no keys before the worker made them");
                Assert.That(r.Deriving, Is.True, "the worker is still making them");
                Assert.That(clock.Elapsed.TotalSeconds, Is.LessThan(120.0), "the worker made the keys");
                System.Threading.Thread.Sleep(5);
            }
        }

        /// _need starts the derivation on a worker thread from the phone's id as it is then; tick takes the keys once
        /// they are made (once); none starts again while one runs or once the keys are there.
        [Test]
        public void KeysAreMadeOnAWorkerThread()
        {
            var r = new DeviceRestore(ID) { Rounds = 1000 };
            Assert.That(r.Keys == null && !r.Deriving && !r.TakeDerived(), "restore: no keys and no worker before they are needed");
            r.BeginDerive();
            Assert.That(r.Deriving, "restore: the keys are made on a worker thread");
            r.Device = OTHER;                   // (the worker took the id it was started with)
            r.BeginDerive();                    // (one at a time)
            TakeWhenMade(r);
            Assert.That(r.Keys.Dev == DEV_ID_1000 && !r.Deriving, "restore: the keys of the id the worker was started with, taken on the main thread");
            Assert.That(r.DerivedOn != 0 && r.DerivedOn != Environment.CurrentManagedThreadId,
                "restore: PBKDF2 ran on another thread than the one that takes its keys");
            Assert.That(!r.TakeDerived() && r.Keys.Dev == DEV_ID_1000, "restore: the keys are taken once");
            r.BeginDerive();
            Assert.That(!r.Deriving && r.Keys.Dev == DEV_ID_1000, "restore: no worker once the keys are there");
        }

        /// reset: a derivation still running is waited for and its keys dropped; the next _need starts again (here
        /// with ROUNDS, the game's own: restore_unit.gd's DEV_ID). Keys already taken stay (they are the phone's).
        [Test]
        public void ResetDropsADerivationStillRunning()
        {
            var r = new DeviceRestore(ID);
            Assert.That(r.Rounds, Is.EqualTo(DeviceRestore.ROUNDS));
            r.BeginDerive();
            r.DropDerive();
            Assert.That(r.Keys == null && !r.Deriving && !r.TakeDerived(), "restore: reset drops the keys of a derivation it waited for");
            r.BeginDerive();
            Assert.That(r.Deriving, "restore: the next look-up or save starts the derivation again");
            TakeWhenMade(r);
            Assert.That(r.Keys.Dev, Is.EqualTo(DEV_ID), "restore: the keys with ROUNDS rounds, made on the worker thread");
            r.DropDerive();
            Assert.That(r.Keys != null && r.Keys.Dev == DEV_ID && !r.Deriving, "restore: reset keeps the keys already taken");
        }
    }
}
