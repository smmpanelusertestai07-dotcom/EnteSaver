using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Save;

namespace WolfArena.Server.Tests
{
    /// <summary>
    /// STEP 2a against Godot's own answers (Goldens/Server/account.json, made by make_account.gd from
    /// scripts/server_api.gd at the pin with Godot 4.7.2): the ledger (clean_ledger, ledger_word), the welcome bonus
    /// (bonus_row, bonus_went_back, bonus_seen, bonus_back_of), the restore (restore_row) and the recovery code
    /// (clean_code, kept_recovery, keep_recovery's bytes), each case as Godot gave it; and the two files as Godot
    /// wrote them (files.json, Goldens/Server/files/): read back here, and written here byte for byte the same.
    /// </summary>
    [Category("Golden")]
    public class ServerAccountGoldenTests
    {
        const string GOLDEN = "account.json";
        const string ID = "2d33ecef4c6207ffbef52a4bcd514cac";        // (GoldenCloud's id: files.json "id")

        static List<object> Cases(string key) => Golden.List(GOLDEN, key);

        static ServerApi Api(MemoryFiles files) => new ServerApi(null, new TestClock(), files, null, new TestLog()) { Cloud = new GoldenCloud() };

        [SetUp]
        [TearDown]
        public void ForgetQuarantines() => CarryOver.ResetForTests();     // (CarryOver.Lines: this run's, static)

        [Test]
        public void CleanLedgerIsGodotsForEveryInput()
        {
            foreach (object c in Cases("clean_ledger"))
            {
                var o = Golden.Obj(c);
                string input = Golden.Str(o["in"]);
                Assert.That(GodotJson.Stringify(ServerApi.CleanLedger(Golden.Input(input, false))), Is.EqualTo(Golden.Str(o["out"])), "clean_ledger(" + input + ")");
            }
        }

        [Test]
        public void LedgerWordIsGodotsForEveryKind()
        {
            foreach (object c in Cases("ledger_word"))
            {
                var o = Golden.Obj(c);
                Assert.That(ServerApi.LedgerWord(Golden.Str(o["in"])), Is.EqualTo(Golden.Str(o["out"])), "ledger_word(" + Golden.Str(o["in"]) + ")");
            }
        }

        [Test]
        public void BonusRowIsGodotsForEveryLedger()
        {
            foreach (object c in Cases("bonus_row"))
            {
                var o = Golden.Obj(c);
                string input = Golden.Str(o["in"]);
                Assert.That(GodotJson.Stringify(ServerApi.BonusRow((List<object>)Golden.Input(input, true))), Is.EqualTo(Golden.Str(o["out"])), "bonus_row(" + input + ")");
            }
        }

        [Test]
        public void BonusWentBackIsGodotsForEveryLedger()
        {
            foreach (object c in Cases("bonus_went_back"))
            {
                var o = Golden.Obj(c);
                string input = Golden.Str(o["in"]);
                Assert.That(ServerApi.BonusWentBack((List<object>)Golden.Input(input, true)), Is.EqualTo((bool)o["out"]), "bonus_went_back(" + input + ")");
            }
        }

        [Test]
        public void RestoreRowIsGodotsForEveryLedgerAndTime()
        {
            foreach (object c in Cases("restore_row"))
            {
                var o = Golden.Obj(c);
                string input = Golden.Str(o["in"]);
                long from = Golden.Long(o["from"]);
                Assert.That(GodotJson.Stringify(ServerApi.RestoreRow((List<object>)Golden.Input(input, true), from)), Is.EqualTo(Golden.Str(o["out"])),
                    "restore_row(" + input + ", " + from + ")");
            }
        }

        [Test]
        public void BonusBackOfIsGodotsForEveryAnswer()
        {
            Golden.NeedMath();                       // (clean_int)
            foreach (object c in Cases("bonus_back_of"))
            {
                var o = Golden.Obj(c);
                string input = Golden.Str(o["in"]);
                Assert.That(ServerApi.BonusBackOf((GDict)Golden.Input(input, false)), Is.EqualTo(Golden.Long(o["out"])), "bonus_back_of(" + input + ")");
            }
        }

        [Test]
        public void CleanCodeIsGodotsForEveryTypedCode()
        {
            foreach (object c in Cases("clean_code"))
            {
                var o = Golden.Obj(c);
                Assert.That(ServerApi.CleanCode(Golden.Str(o["in"])), Is.EqualTo(Golden.Str(o["out"])), "clean_code(" + Golden.Str(o["in"]) + ")");
            }
        }

        /// A golden case's file and .bak ("main" / "bak": UTF-8 text; "main_hex": bytes) put at `path`.
        static void Put(MemoryFiles files, string path, Dictionary<string, object> c)
        {
            foreach (var pair in new[] { ("main", path), ("bak", path + ".bak") })
            {
                if (c.TryGetValue(pair.Item1 + "_hex", out object hex))
                    files.Files[pair.Item2] = GStr.HexDecode(Golden.Str(hex));
                else if (c.TryGetValue(pair.Item1, out object text))
                    files.Put(pair.Item2, Golden.Str(text));
            }
        }

        /// kept_recovery over the files Godot read (a byte order mark, a later version's key, a code that is not a
        /// text, a file that is not JSON next to a good .bak, ...): each id's answer Godot's. (A file this build
        /// cannot read is also quarantined: ServerCarryOverTests.)
        [Test]
        public void KeptRecoveryReadsEveryFileAsGodot()
        {
            const string path = "user://account_golden_recovery.json";
            foreach (object c in Cases("kept_recovery"))
            {
                var o = Golden.Obj(c);
                var files = new MemoryFiles();
                Put(files, path, o);
                ServerApi api = Api(files);
                foreach (KeyValuePair<string, object> e in Golden.Obj(o["kept_recovery"]))
                    Assert.That(api.KeptRecovery(e.Key, path), Is.EqualTo(Golden.Str(e.Value)), "kept_recovery(\"" + e.Key + "\") of " + Golden.Out(Describe(o)));
            }
        }

        [Test]
        public void BonusSeenReadsEveryFileAsGodot()
        {
            const string path = "user://account_golden_bonus.json";
            foreach (object c in Cases("bonus_seen"))
            {
                var o = Golden.Obj(c);
                var files = new MemoryFiles();
                Put(files, path, o);
                ServerApi api = Api(files);
                var asks = (List<object>)o["ask"];
                var said = (List<object>)o["bonus_seen"];
                for (int i = 0; i < asks.Count; i++)
                {
                    var a = (List<object>)asks[i];
                    Assert.That(api.BonusSeen(Golden.Str(a[0]), Golden.Long(a[1]), path), Is.EqualTo((bool)said[i]),
                        "bonus_seen(\"" + Golden.Str(a[0]) + "\", " + Golden.Long(a[1]) + ") of " + Golden.Out(Describe(o)));
                }
            }
        }

        /// keep_recovery's bytes: write_json's (tab-indented, keys sorted, Godot's escapes, no LF at the end); a second
        /// write leaves the first as .bak; drop_recovery leaves none of the three.
        [Test]
        public void KeepRecoveryWritesGodotsBytes()
        {
            const string path = "user://account_golden_keep.json";
            var files = new MemoryFiles();
            ServerApi api = Api(files);
            foreach (object c in Cases("keep_recovery"))
            {
                var o = Golden.Obj(c);
                string code = Golden.Str(o["code"]), id = Golden.Str(o["id"]);
                Assert.That(api.KeepRecovery(code, id, path), Is.EqualTo((bool)o["ok"]), "keep_recovery(" + code + ", " + id + ")");
                Assert.That(files.Text(path), Is.EqualTo(Golden.Str(o["text"])), "the file after keep_recovery(" + code + ", " + id + ")");
                Assert.That(files.Text(path + ".bak"), Is.EqualTo(o["bak"] == null ? null : Golden.Str(o["bak"])), "its .bak");
                Assert.That(files.Exists(path + ".tmp"), Is.False, "no .tmp left");
            }
            api.DropRecovery(path);
            Assert.That(files.Exists(path) || files.Exists(path + ".bak") || files.Exists(path + ".tmp"), Is.False, "drop_recovery leaves none of the three");
        }

        // ------------------------------------------------------------------ the files Godot wrote (files.json)

        static byte[] GodotFile(string name) => File.ReadAllBytes(Path.Combine(Golden.Root(), "Server", "files", name));

        static Dictionary<string, object> Files(string key) => Golden.Obj(Golden.Load("files.json")[key]);

        /// The recovery code and the shown welcome bonus are written here as Godot wrote them (files.json: the same
        /// calls in the same order, with the goldens' TEST key's account): the same bytes, the first as .bak.
        [Test]
        public void TheFilesAreWrittenAsGodotWroteThem()
        {
            Assert.That(Golden.Str(Golden.Load("files.json")["id"]), Is.EqualTo(new GoldenCloud().MyId), "files.json's account is the TEST key's");
            var files = new MemoryFiles();
            ServerApi api = Api(files);
            var recovery = Files("recovery");
            string path = Golden.Str(recovery["path"]);
            Assert.That(path, Is.EqualTo(ServerApi.RECOVERY_PATH));
            foreach (object pair in (List<object>)recovery["keep_recovery"])
            {
                var p = (List<object>)pair;
                Assert.That(api.KeepRecovery(Golden.Str(p[0]), Golden.Str(p[1])), Is.True, "keep_recovery " + Golden.Str(p[0]));
            }
            Assert.That(files.Files[path], Is.EqualTo(GodotFile("server_recovery.json")), "server_recovery.json as Godot wrote it");
            Assert.That(files.Files[path + ".bak"], Is.EqualTo(GodotFile("server_recovery.json.bak")), "server_recovery.json.bak as Godot wrote it");
            var bonus = Files("bonus");
            path = Golden.Str(bonus["path"]);
            Assert.That(path, Is.EqualTo(ServerApi.BONUS_PATH));
            foreach (object shown in (List<object>)bonus["bonus_shown"])
            {
                var due = Golden.Obj(shown);
                api.BonusDue = new GDict { ["d"] = Golden.Long(due["d"]), ["at"] = Golden.Long(due["at"]) };
                api.BonusShown();
                Assert.That(api.BonusDue.IsEmpty(), Is.True, "bonus_shown lets the bonus go");
            }
            Assert.That(files.Files[path], Is.EqualTo(GodotFile("server_bonus.json")), "server_bonus.json as Godot wrote it");
            Assert.That(files.Files[path + ".bak"], Is.EqualTo(GodotFile("server_bonus.json.bak")), "server_bonus.json.bak as Godot wrote it");
        }

        /// Godot's files read here as the Godot game reads them: the file first, its .bak when the file is gone.
        [Test]
        public void GodotsFilesAreReadAsGodotReadsThem()
        {
            var files = new MemoryFiles();
            foreach (string name in new[] { "server_recovery.json", "server_recovery.json.bak", "server_bonus.json", "server_bonus.json.bak" })
                files.Files["user://" + name] = GodotFile(name);
            ServerApi api = Api(files);
            Assert.That(api.KeptRecovery(ID), Is.EqualTo("QRST-UVWX-YZAB"), "the newest code of this account");
            Assert.That(api.KeptRecovery("0123456789abcdef0123456789abcdef"), Is.EqualTo(""), "the .bak's account: not while the file is there");
            Assert.That(api.BonusSeen(ID, 1764990000000) && !api.BonusSeen(ID, 1764900000000), Is.True, "the bonus shown last");
            files.Files.Remove(ServerApi.RECOVERY_PATH);
            files.Files.Remove(ServerApi.BONUS_PATH);
            Assert.That(api.KeptRecovery("0123456789abcdef0123456789abcdef") == "ABCD-EFGH-JKLM" && api.KeptRecovery(ID) == "", Is.True, "no file: its .bak");
            Assert.That(api.BonusSeen(ID, 1764900000000) && !api.BonusSeen(ID, 1764990000000), Is.True, "no file: its .bak");
            Assert.That(CarryOver.Lines(), Is.Empty, "nothing quarantined");
        }

        /// A case's files (for the messages): its "main", "main_hex" and "bak" as the golden has them.
        static string Describe(Dictionary<string, object> c)
        {
            var parts = new List<string>();
            foreach (string key in new[] { "main", "main_hex", "bak" })
            {
                if (c.TryGetValue(key, out object v))
                    parts.Add(key + " " + GodotJson.Stringify(v));
            }
            return parts.Count > 0 ? string.Join(", ", parts) : "no file";
        }
    }
}
