using System.Collections.Generic;
using System.Text;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Save;

namespace WolfArena.Server.Tests
{
    /// <summary>
    /// PLAN 2.5's carry-over rules on the files server_api.gd keeps (user://server_recovery.json,
    /// user://server_bonus.json): a file (or .bak) that exists but does not read as a JSON object is quarantined once
    /// (a copy, the log's line, CarryOver.Lines; the next run's quarantine names the same copy: one copy per content)
    /// and is read-only in the migration window: never moved to .bak or deleted, whatever the game does meanwhile (I
    /// SAVED IT, a shown welcome bonus, ServerApi.Forget: this run goes on in memory, the next one reads the file
    /// again). The integrator's D2 (10 Dec): a NEW recovery code must survive a restart, so once every file of the
    /// hold that could not be read has a copy with exactly its bytes (read back at the write), the code is written to
    /// the file in place: the file is never moved to .bak, and the .bak and the copies stay as they were; without such
    /// a copy, or when that write fails, the code is kept in memory as before. The welcome bonus's file keeps the
    /// in-memory rule. Once DELETE MY DATA's erase has removed the file and its .bak, the hold goes and the new
    /// account's files are written as Godot writes them. A later version's keys are written back. A write that fails
    /// leaves the file as it was (game.gd write_json).
    /// </summary>
    [Category("Golden")]
    public class ServerCarryOverTests
    {
        const string TestServer = "http://127.0.0.1:47841";
        const string ID = "2d33ecef4c6207ffbef52a4bcd514cac";        // (GoldenCloud's id)
        const string OLD_ID = "0123456789abcdef0123456789abcdef";    // (the deleted account's: files/server_recovery.json.bak's)
        const string NEW_CODE = "QRST-UVWX-YZAB";                   // (files/server_recovery.json's, for ID)
        const string REC = ServerApi.RECOVERY_PATH;
        const string BONUS = ServerApi.BONUS_PATH;

        [SetUp]
        [TearDown]
        public void ForgetQuarantines() => CarryOver.ResetForTests();     // (CarryOver.Lines: this run's, static)

        static ServerApi Api(MemoryFiles files, TestLog log, IHttp http = null) =>
            new ServerApi(http, new TestClock(), files, null, log) { Cloud = new GoldenCloud(), OrdersChecked = true };

        static string Code(string code, string id) => "{\n\t\"code\": \"" + code + "\",\n\t\"id\": \"" + id + "\"\n}";

        /// The shown welcome bonus's file as Godot's bonus_shown writes it.
        static string Seen(string id, long at) => "{\n\t\"at\": " + at.ToString(System.Globalization.CultureInfo.InvariantCulture) + ",\n\t\"id\": \"" + id + "\"\n}";

        /// The lobby shows the WELCOME BONUS of `at` (BonusDue), then says so (BonusShown).
        static void Shown(ServerApi api, long at)
        {
            api.BonusDue = new GDict { ["d"] = 10L, ["at"] = at };
            api.BonusShown();
        }

        static int Count(List<string> lines, string start)
        {
            int n = 0;
            foreach (string line in lines)
            {
                if (line.StartsWith(start, System.StringComparison.Ordinal))
                    n++;
            }
            return n;
        }

        static string Said(TestLog log) => string.Join(" | ", log.Lines);

        [Test]
        public void AnUnreadableRecoveryFileIsQuarantinedOnceAndKeptAsItWas()
        {
            var files = new MemoryFiles();
            files.Put(REC, "{");
            files.Put(REC + ".bak", Code("ABCD-EFGH-JKLM", ID));
            var log = new TestLog();
            ServerApi api = Api(files, log);
            Assert.That(api.KeptRecovery(ID), Is.EqualTo("ABCD-EFGH-JKLM"), "the .bak's code, as Godot's read_json reads it");
            List<string> copies = files.Quarantined(REC);
            Assert.That(copies.Count, Is.EqualTo(1), "a copy of the file that does not read");
            Assert.That(files.Text(copies[0]), Is.EqualTo("{"), "the copy is the file, byte for byte");
            Assert.That(Count(log.Lines, "[LoneWolf] unreadable server_recovery.json is not JSON"), Is.EqualTo(1), "the log says it: " + Said(log));
            Assert.That(CarryOver.Lines().Count == 1 && CarryOver.Lines()[0].StartsWith("server_recovery.json: ", System.StringComparison.Ordinal), Is.True,
                "CarryOver.Lines has it for the UI's notice");
            SortedDictionary<string, byte[]> kept = files.Snapshot();
            Assert.That(api.KeptRecovery(ID) == "ABCD-EFGH-JKLM" && api.KeptRecovery("other") == "", Is.True, "read again: the same");
            Assert.That(files.Snapshot(), Is.EqualTo(kept), "read again: no second copy");
            api.DropRecovery();
            Assert.That(api.KeptRecovery(ID), Is.EqualTo(""), "I SAVED IT: gone for this run");
            api.DropRecovery();
            api.Forget();
            Assert.That(api.KeptRecovery(ID), Is.EqualTo(""), "DELETE MY DATA: gone for this run");
            Assert.That(files.Snapshot(), Is.EqualTo(kept), "... and the files are still as they were");
            Assert.That(Count(log.Lines, "[LoneWolf] server_recovery.json not deleted: it is read-only in this version"), Is.EqualTo(1), "said once: " + Said(log));
            var nextLog = new TestLog();
            ServerApi next = Api(files, nextLog);
            Assert.That(next.KeptRecovery(ID), Is.EqualTo("ABCD-EFGH-JKLM"), "the next run reads it again: the .bak's code");
            Assert.That(Count(nextLog.Lines, "[LoneWolf] unreadable server_recovery.json is not JSON"), Is.EqualTo(1), "... and quarantines it again: " + Said(nextLog));
            Assert.That(files.Quarantined(REC), Is.EqualTo(copies), "... with the copy made before (CarryOver: one copy per content), no second one");
            Assert.That(nextLog.Lines.Contains("WARNING: [CarryOver] server_recovery.json is kept as it was; its copy: " + SaveFiles.Name(copies[0]) + " (made before)"), Is.True,
                "the next run's log names that copy: " + Said(nextLog));
            Assert.That(files.Snapshot(), Is.EqualTo(kept), "the file, its .bak and the copy never changed, and nothing was added");
        }

        // ------------------------------------------------------------------ D2: a new recovery code survives a restart

        /// The integrator's D2: a fresh account's one-time recovery code (its hello's "recovery") must survive a
        /// restart. The file that could not be read has a copy with exactly its bytes, so the code is written to the
        /// file in place, as Godot's keep_recovery writes it (files/server_recovery.json), through a checked .tmp that
        /// takes the file's name in one rename: the file is never moved to .bak (the .bak, an older code, is left as it
        /// was) and the copy stays byte for byte. The hold then goes: the next run reads the code and quarantines
        /// nothing, and the file is the game's again (I SAVED IT deletes it and its .bak as Godot's drop_recovery does;
        /// the copy stays: only DELETE MY DATA's EraseCopies takes it).
        [Test]
        public void ANewRecoveryCodeIsWrittenOverAnUnreadableFileAndSurvivesARestart()
        {
            using var env = new ServerUrlEnv(TestServer);
            var files = new MemoryFiles();
            files.Put(REC, "{\"code\": \"ABCD-");
            byte[] bak = Golden.Bytes("files/server_recovery.json.bak");
            files.Files[REC + ".bak"] = bak;
            var http = new FakeHttp();
            var log = new TestLog();
            ServerApi api = Api(files, log, http);
            Assert.That(api.KeptRecovery(OLD_ID), Is.EqualTo("ABCD-EFGH-JKLM"), "the .bak's code, as Godot's read_json reads it");
            List<string> copies = files.Quarantined(REC);
            Assert.That(copies.Count == 1 && files.Text(copies[0]) == "{\"code\": \"ABCD-", Is.True, "the file that does not read is copied");
            byte[] copied = files.Files[copies[0]];
            files.Ops.Clear();
            int changed = 0;
            api.AccountChanged += () => changed++;
            http.Answer(200, new GDict { ["ok"] = true, ["coins"] = 100L, ["fresh"] = true, ["recovery"] = NEW_CODE, ["daily"] = 0L });
            api.Hello();
            Assert.That(api.HelloOk && changed == 1, Is.True, "hello answered, with the new account's one-time code");
            Assert.That(files.Files[REC], Is.EqualTo(Golden.Bytes("files/server_recovery.json")), "the code is written to the file, as Godot's keep_recovery writes it");
            Assert.That(files.Files[REC + ".bak"], Is.EqualTo(bak), "the .bak is left as it was: the file that could not be read never went there");
            Assert.That(files.Quarantined(REC), Is.EqualTo(copies), "no second copy");
            Assert.That(files.Files[copies[0]], Is.EqualTo(copied), "the copy is byte for byte what could not be read");
            Assert.That(files.Files.Count, Is.EqualTo(3), "the file, its .bak and the copy; no .tmp: " + string.Join(", ", files.Files.Keys));
            Assert.That(files.Ops, Is.EqualTo(new[] { "write " + REC + ".tmp", "rename " + REC + ".tmp " + REC }),
                "a checked .tmp, then one rename over the file (never the file to .bak)");
            Assert.That(log.Lines.Contains("[LoneWolf] server_recovery.json saved; what could not be read stays in " + SaveFiles.Name(copies[0])
                + "; the .bak is left as it was"), Is.True, "the log says where the file that could not be read is: " + Said(log));
            Assert.That(Count(log.Lines, "[LoneWolf] server_recovery.json not saved"), Is.EqualTo(0), Said(log));
            Assert.That(api.KeptRecovery(ID) == NEW_CODE && api.KeptRecovery(OLD_ID) == "", Is.True, "this run reads the file: the new code");
            CarryOver.ResetForTests();                               // (the restart: a new run's lines)
            var nextLog = new TestLog();
            ServerApi next = Api(files, nextLog);
            Assert.That(next.KeptRecovery(ID), Is.EqualTo(NEW_CODE), "the next run shows the new code");
            Assert.That(nextLog.Lines.Count == 0 && CarryOver.Lines().Count == 0, Is.True, "the file reads: nothing quarantined, nothing said: " + Said(nextLog));
            Assert.That(files.Files[copies[0]], Is.EqualTo(copied), "the copy is still byte for byte what could not be read");
            next.DropRecovery();
            Assert.That(files.Files.Keys, Is.EqualTo(new[] { copies[0] }), "I SAVED IT: the file and its .bak go as Godot's drop_recovery deletes them; the copy stays");
            Assert.That(files.Files[copies[0]], Is.EqualTo(copied), "... byte for byte");
        }

        /// D2's condition: the code goes to the file only when every file of the hold that could not be read, and is
        /// still there, has a copy with exactly its bytes, read back at the write. Without one (the copy changed or gone
        /// since, none could be made, the file changed since, a store that throws) or when the write fails (the .tmp
        /// cannot be written, does not read back as written, or cannot take the file's name), nothing is written: the
        /// files as they were, no .tmp, and the code in memory for this run, as before D2 (the log says why, once).
        [Test]
        public void ANewRecoveryCodeIsKeptInMemoryWithoutACheckedCopy()
        {
            const string NoCopy = "[LoneWolf] server_recovery.json not saved: no copy of server_recovery.json with its exact bytes was found (kept for this run only)";
            const string NotWritten = "[LoneWolf] server_recovery.json not saved: it could not be written (kept for this run only)";
            var cases = new (string what, System.Action<MemoryFiles, string> spoil, string said)[]
            {
                ("the copy changed since", (f, copy) => f.Put(copy, "{ "), NoCopy),
                ("the copy gone since", (f, copy) => f.Put(copy, null), NoCopy),
                ("none could be made", null, NoCopy),
                ("the file changed since", (f, copy) => f.Put(REC, "]"), NoCopy),
                ("a store that throws", (f, copy) => f.ThrowExists = true, NoCopy),
                ("the .tmp cannot be written", (f, copy) => f.FailWrite.Add(REC + ".tmp"), NotWritten),
                ("the .tmp does not read back as written", (f, copy) => f.GarbleWrite.Add(REC + ".tmp"), NotWritten),
                ("the .tmp cannot take the file's name", (f, copy) => f.FailRename.Add(REC + ".tmp"), NotWritten),
            };
            foreach (var (what, spoil, said) in cases)
            {
                CarryOver.ResetForTests();
                var files = new MemoryFiles();
                files.Put(REC, "{");
                files.Put(REC + ".bak", Code("ABCD-EFGH-JKLM", ID));
                if (spoil == null)
                    files.FailWrite.Add(REC + CarryOver.COPY_MARK + "1764950400000");   // (TestClock's ms: the copy's name)
                var log = new TestLog();
                ServerApi api = Api(files, log);
                Assert.That(api.KeptRecovery(ID), Is.EqualTo("ABCD-EFGH-JKLM"), what + ": the .bak's code");
                List<string> copies = files.Quarantined(REC);
                Assert.That(copies.Count, Is.EqualTo(spoil == null ? 0 : 1), what + ": " + Said(log));
                spoil?.Invoke(files, copies.Count > 0 ? copies[0] : "");
                SortedDictionary<string, byte[]> before = files.Snapshot();
                Assert.That(api.KeepRecovery(NEW_CODE, ID), Is.False, what + ": not written");
                Assert.That(api.KeepRecovery(NEW_CODE, ID), Is.False, what + ": not written (twice)");
                files.ThrowExists = false;
                Assert.That(files.Snapshot(), Is.EqualTo(before), what + ": the files as they were, and no .tmp");
                Assert.That(api.KeptRecovery(ID), Is.EqualTo(NEW_CODE), what + ": this run shows the new code all the same");
                Assert.That(Count(log.Lines, "[LoneWolf] server_recovery.json not saved") == 1 && log.Lines.Contains(said), Is.True, what + ": said once: " + Said(log));
                Assert.That(Count(log.Lines, "[LoneWolf] server_recovery.json saved"), Is.EqualTo(0), what + ": " + Said(log));
            }
        }

        /// A file and a .bak that both do not read are both quarantined; D2 writes a new code only once BOTH have a copy
        /// with exactly their bytes (the .bak stays where it is, but a later write moves the file to .bak over it, and
        /// I SAVED IT deletes it): the file then gets the code, and the .bak is left as it was.
        [Test]
        public void AFileAndBakThatDoNotReadAreBothQuarantined()
        {
            var files = new MemoryFiles();
            files.Put(REC, "[1, 2]");
            files.Put(REC + ".bak", "");
            var log = new TestLog();
            ServerApi api = Api(files, log);
            Assert.That(api.KeptRecovery(ID), Is.EqualTo(""), "nothing to read (Godot: {})");
            List<string> copies = files.Quarantined(REC);
            List<string> bakCopies = files.Quarantined(REC + ".bak");
            Assert.That(copies.Count == 1 && bakCopies.Count == 1, Is.True, "both copied");
            Assert.That(Count(log.Lines, "[LoneWolf] unreadable server_recovery.json is not a JSON object") == 1
                && Count(log.Lines, "[LoneWolf] unreadable server_recovery.json.bak is not JSON") == 1, Is.True, Said(log));
            files.Put(bakCopies[0], "x");
            Assert.That(api.KeepRecovery(NEW_CODE, ID) == false && api.KeptRecovery(ID) == NEW_CODE && files.Text(REC) == "[1, 2]" && files.Text(REC + ".bak") == "",
                Is.True, "the .bak's copy is not its bytes: kept in memory, the files untouched");
            Assert.That(log.Lines.Contains("[LoneWolf] server_recovery.json not saved: no copy of server_recovery.json.bak with its exact bytes was found (kept for this run only)"),
                Is.True, Said(log));
            files.Put(bakCopies[0], "");
            Assert.That(api.KeepRecovery(NEW_CODE, ID), Is.True, "both copied byte for byte: written");
            Assert.That(files.Files[REC], Is.EqualTo(Golden.Bytes("files/server_recovery.json")), "as Godot's keep_recovery writes it");
            Assert.That(files.Text(REC + ".bak") == "" && files.Text(copies[0]) == "[1, 2]" && files.Text(bakCopies[0]) == "" && files.Files.Count == 4, Is.True,
                "the .bak and both copies left as they were: " + string.Join(", ", files.Files.Keys));
            Assert.That(log.Lines.Contains("[LoneWolf] server_recovery.json saved; what could not be read stays in " + SaveFiles.Name(copies[0]) + ", "
                + SaveFiles.Name(bakCopies[0]) + "; the .bak is left as it was"), Is.True, Said(log));
            ServerApi next = Api(files, new TestLog());
            Assert.That(next.KeptRecovery(ID), Is.EqualTo(NEW_CODE), "the next run reads the file");
        }

        /// A .bak that does not read with no file beside it (the file gone): nothing is there to replace, so once the
        /// .bak has a copy with exactly its bytes the new code is written as the file; the .bak is left as it was.
        [Test]
        public void AnUnreadableBakAloneIsLeftAsItWas()
        {
            var files = new MemoryFiles();
            files.Put(REC + ".bak", "{");
            var log = new TestLog();
            ServerApi api = Api(files, log);
            Assert.That(api.KeptRecovery(ID), Is.EqualTo(""), "nothing to read (Godot: {})");
            List<string> bakCopies = files.Quarantined(REC + ".bak");
            Assert.That(bakCopies.Count == 1 && files.Quarantined(REC).Count == 0, Is.True, "the .bak copied");
            files.Ops.Clear();
            Assert.That(api.KeepRecovery(NEW_CODE, ID), Is.True, "written");
            Assert.That(files.Files[REC], Is.EqualTo(Golden.Bytes("files/server_recovery.json")), "as Godot's keep_recovery writes it");
            Assert.That(files.Text(REC + ".bak") == "{" && files.Text(bakCopies[0]) == "{" && files.Files.Count == 3, Is.True, "the .bak and its copy as they were");
            Assert.That(files.Ops, Is.EqualTo(new[] { "write " + REC + ".tmp", "rename " + REC + ".tmp " + REC }), "a checked .tmp, one rename");
            Assert.That(log.Lines.Contains("[LoneWolf] server_recovery.json saved; what could not be read stays in " + SaveFiles.Name(bakCopies[0])
                + "; the .bak is left as it was"), Is.True, Said(log));
        }

        /// The welcome bonus's file keeps the data lane's rule (D2 is for the recovery code and the orders only): a
        /// shown bonus is kept in memory while the file does not read, even with a copy of it byte for byte.
        [Test]
        public void AnUnreadableBonusFileIsNeverWrittenOver()
        {
            using var env = new ServerUrlEnv(TestServer);
            var files = new MemoryFiles();
            files.Put(BONUS, "not json");
            var http = new FakeHttp();
            var log = new TestLog();
            ServerApi api = Api(files, log, http);
            long at = 1764950400000 - 5000;
            GDict me = new GDict
            {
                ["ok"] = true, ["coins"] = 10L, ["win_coins"] = 0L, ["now"] = 1764950400000,
                ["ledger"] = new List<object> { new GDict { ["d"] = 10L, ["kind"] = "bonus", ["ref"] = "", ["at"] = at, ["bal"] = 10L } },
            };
            int ready = 0;
            api.BonusReady += () => ready++;
            http.Answer(200, me);
            api.FetchMe();
            Assert.That(ready == 1 && files.Quarantined(BONUS).Count == 1, Is.True, "not seen (nothing could be read): due; the file quarantined");
            Assert.That(files.Text(files.Quarantined(BONUS)[0]), Is.EqualTo("not json"), "its copy, byte for byte");
            api.BonusShown();
            Assert.That(api.BonusDue.IsEmpty() && api.BonusSeen(ID, at), Is.True, "shown: seen for this run");
            Assert.That(files.Text(BONUS) == "not json" && !files.Exists(BONUS + ".bak") && files.Quarantined(BONUS).Count == 1, Is.True, "the file never written over");
            Assert.That(Count(log.Lines, "[LoneWolf] server_bonus.json not saved: it is read-only in this version"), Is.EqualTo(1), Said(log));
            http.Answer(200, me);
            api.FetchMe();
            Assert.That(ready == 1 && api.BonusDue.IsEmpty(), Is.True, "not due again this run");
        }

        // ------------------------------------------------------------------ DELETE MY DATA (settings_account.gd run_delete)

        /// DELETE MY DATA as Godot's run_delete makes it: ServerApi.Forget (forget_everything), then erase_files and
        /// CarryOver.EraseCopies (MemoryFiles.EraseAsDeleteMyData). A recovery file this build could not read is kept
        /// by Forget (read-only: its drop_recovery goes on in memory); once the erase has removed it, its .bak and its
        /// copy, nothing is left to keep: the new account's one-time code (its first hello: OnHello's KeepRecovery) is
        /// written as Godot's keep_recovery writes it (files/server_recovery.json, byte for byte, no .bak: nothing was
        /// there) and the next run shows it. Godot's drop_recovery and erase_files leave no file either, and its
        /// keep_recovery writes the code.
        [Test]
        public void DeleteMyDataLetsAnUnreadableRecoveryFileGoAndTheNewAccountsCodeIsKept()
        {
            var files = new MemoryFiles();
            files.Put(REC, "{");
            files.Put(REC + ".bak", Code("ABCD-EFGH-JKLM", OLD_ID));
            var log = new TestLog();
            ServerApi api = Api(files, log);
            Assert.That(api.KeptRecovery(OLD_ID), Is.EqualTo("ABCD-EFGH-JKLM"), "the deleted account's code: the .bak's");
            api.Forget();
            SortedDictionary<string, byte[]> kept = files.Snapshot();
            Assert.That(kept.Count == 3 && files.Text(REC) == "{" && files.Quarantined(REC).Count == 1, Is.True, "Forget keeps the file, its .bak and the copy");
            Assert.That(api.KeptRecovery(OLD_ID), Is.EqualTo(""), "... the code gone for this run");
            Assert.That(files.EraseAsDeleteMyData(), Is.EqualTo(3), "erase_files: the file and its .bak; EraseCopies: its copy");
            Assert.That(files.Files, Is.Empty, "nothing of the deleted account is left");
            Assert.That(CarryOver.Lines(), Is.Empty, "the notice's line went with the file and its copies (EraseCopies)");
            Assert.That(api.KeptRecovery(ID) == "" && api.KeptRecovery(OLD_ID) == "", Is.True, "no code kept: the folder is read again, as Godot reads it");
            Assert.That(api.KeepRecovery(NEW_CODE, ID), Is.True, "the new account's one-time code is written");
            Assert.That(files.Files[REC], Is.EqualTo(Golden.Bytes("files/server_recovery.json")), "as Godot's keep_recovery writes it");
            Assert.That(files.Files.Count, Is.EqualTo(1), "no .bak, no .tmp, no copy: " + string.Join(", ", files.Files.Keys));
            Assert.That(Count(log.Lines, "[LoneWolf] server_recovery.json and its .bak are gone: no longer read-only"), Is.EqualTo(1), "said once: " + Said(log));
            Assert.That(Count(log.Lines, "[LoneWolf] server_recovery.json not deleted"), Is.EqualTo(1), "Forget's drop kept the file, said once: " + Said(log));
            api.DropRecovery();
            Assert.That(files.Files, Is.Empty, "I SAVED IT: the new file goes as Godot's drop_recovery deletes it");
            Assert.That(api.KeepRecovery(NEW_CODE, ID), Is.True);
            var nextLog = new TestLog();
            ServerApi next = Api(files, nextLog);
            Assert.That(next.KeptRecovery(ID), Is.EqualTo(NEW_CODE), "the next run shows the new account's code");
            Assert.That(next.KeptRecovery(OLD_ID), Is.EqualTo(""), "... and never the deleted account's");
            Assert.That(CarryOver.Lines().Count == 0 && nextLog.Lines.Count == 0, Is.True, "nothing quarantined, nothing said: " + Said(nextLog));
        }

        /// DELETE MY DATA after a new code went to a file that could not be read (D2): that file is the game's again,
        /// so Forget's drop_recovery deletes it and its .bak as Godot's does; the copy of what could not be read stays
        /// until EraseCopies takes it with the player's other saves; the new account's code is then written as Godot
        /// writes it.
        [Test]
        public void DeleteMyDataAfterANewCodeOverAnUnreadableFile()
        {
            var files = new MemoryFiles();
            files.Put(REC, "{");
            files.Put(REC + ".bak", Code("ABCD-EFGH-JKLM", OLD_ID));
            var log = new TestLog();
            ServerApi api = Api(files, log);
            Assert.That(api.KeepRecovery("WXYZ-WXYZ-WXYZ", OLD_ID) && api.KeptRecovery(OLD_ID) == "WXYZ-WXYZ-WXYZ", Is.True, "D2: written");
            string copy = files.Quarantined(REC)[0];
            api.Forget();
            Assert.That(files.Files.Keys, Is.EqualTo(new[] { copy }), "Forget: the file and its .bak deleted, the copy kept");
            Assert.That(files.Text(copy), Is.EqualTo("{"), "... byte for byte");
            Assert.That(files.EraseAsDeleteMyData(), Is.EqualTo(1), "EraseCopies: the copy");
            Assert.That(files.Files.Count == 0 && CarryOver.Lines().Count == 0, Is.True, "nothing of the deleted account is left");
            Assert.That(api.KeepRecovery(NEW_CODE, ID), Is.True, "the new account's one-time code is written");
            Assert.That(files.Files[REC], Is.EqualTo(Golden.Bytes("files/server_recovery.json")), "as Godot's keep_recovery writes it");
            Assert.That(files.Files.Count, Is.EqualTo(1), string.Join(", ", files.Files.Keys));
            Assert.That(Count(log.Lines, "[LoneWolf] server_recovery.json not "), Is.EqualTo(0), "nothing refused: " + Said(log));
        }

        /// The welcome bonus's file likewise (Forget does not drop it: Godot's forget leaves it to erase_files): a
        /// file this build could not read keeps the deleted account's WELCOME BONUS shown in memory only; after the
        /// erase, the new account's bonus shows (nothing seen: the folder read again) and BonusShown writes it as
        /// Godot's bonus_shown does (files/server_bonus.json); the next run has it as seen.
        [Test]
        public void DeleteMyDataLetsAnUnreadableBonusFileGoAndTheNewAccountsBonusIsKept()
        {
            var files = new MemoryFiles();
            files.Put(BONUS, "not json");
            var log = new TestLog();
            ServerApi api = Api(files, log);
            Shown(api, 1764900000000L);
            Assert.That(api.BonusSeen(ID, 1764900000000L) && files.Text(BONUS) == "not json" && files.Quarantined(BONUS).Count == 1, Is.True,
                "read-only: shown for this run only, the file untouched");
            api.Forget();
            Assert.That(api.BonusSeen(ID, 1764900000000L) && files.Text(BONUS) == "not json", Is.True, "Forget leaves the file (and this run's memory of it)");
            Assert.That(files.EraseAsDeleteMyData(), Is.EqualTo(2), "erase_files: the file; EraseCopies: its copy");
            Assert.That(api.BonusSeen(ID, 1764900000000L), Is.False, "the folder is read again: nothing seen (as Godot reads it)");
            Shown(api, 1764990000000L);
            Assert.That(files.Files[BONUS], Is.EqualTo(Golden.Bytes("files/server_bonus.json")), "the new account's bonus, as Godot's bonus_shown writes it");
            Assert.That(files.Files.Count, Is.EqualTo(1), string.Join(", ", files.Files.Keys));
            Assert.That(Count(log.Lines, "[LoneWolf] server_bonus.json not saved"), Is.EqualTo(1), Said(log));
            ServerApi next = Api(files, new TestLog());
            Assert.That(next.BonusSeen(ID, 1764990000000L) && !next.BonusSeen(ID, 1764900000000L), Is.True, "the next run has the new bonus as seen");
        }

        /// The hold goes only when the file AND its .bak are gone: one left (a store that refused a deletion), or a
        /// store that throws when asked, keeps the file read-only (the welcome bonus's: no D2 there).
        [Test]
        public void AFileOrBakStillThereKeepsTheHold()
        {
            var files = new MemoryFiles();
            files.Put(BONUS, "{");
            files.Put(BONUS + ".bak", Seen(OLD_ID, 1764900000000L));
            var log = new TestLog();
            ServerApi api = Api(files, log);
            Assert.That(api.BonusSeen(OLD_ID, 1764900000000L), Is.True, "the .bak's, as Godot's read_json reads it");
            api.Forget();
            files.EraseAsDeleteMyData();
            files.Put(BONUS + ".bak", Seen(OLD_ID, 1764900000000L));          // (as if its deletion had been refused)
            Shown(api, 1764990000000L);
            Assert.That(files.Files.Count == 1 && files.Text(BONUS + ".bak") == Seen(OLD_ID, 1764900000000L), Is.True, "the .bak is still there: read-only, untouched");
            files.Put(BONUS + ".bak", null);
            files.Put(BONUS, "{");                                             // (the file's deletion refused)
            Shown(api, 1764990000000L);
            Assert.That(files.Files.Count == 1 && files.Text(BONUS) == "{", Is.True, "the file is still there: read-only, untouched");
            files.Put(BONUS, null);
            files.ThrowExists = true;
            Shown(api, 1764990000000L);
            files.ThrowExists = false;
            Assert.That(files.Files, Is.Empty, "a store that throws: read-only, nothing written");
            Shown(api, 1764990000000L);
            Assert.That(api.BonusSeen(ID, 1764990000000L), Is.True, "both gone: written");
            Assert.That(files.Files[BONUS], Is.EqualTo(Golden.Bytes("files/server_bonus.json")));
        }

        /// A file held again after its hold went (unreadable again: another program wrote it) is a new hold: it is
        /// quarantined again and its lines are said again.
        [Test]
        public void AFileHeldAgainAfterItWentIsSaidAgain()
        {
            var files = new MemoryFiles();
            files.Put(BONUS, "{");
            var log = new TestLog();
            ServerApi api = Api(files, log);
            Shown(api, 1764900000000L);
            Shown(api, 1764900000000L);
            Assert.That(api.BonusSeen(ID, 1764900000000L) && files.Text(BONUS) == "{", Is.True, "unreadable: read-only (twice: said once)");
            files.Put(BONUS, null);
            Assert.That(api.BonusSeen(ID, 1764900000000L), Is.False, "gone: the hold went, and what it kept in memory with it");
            files.Put(BONUS, "]");
            Shown(api, 1764900000000L);
            Assert.That(files.Text(BONUS), Is.EqualTo("]"), "unreadable again: a new hold, never written over");
            Assert.That(Count(log.Lines, "[LoneWolf] unreadable server_bonus.json"), Is.EqualTo(2), "quarantined each time: " + Said(log));
            Assert.That(files.Quarantined(BONUS).Count, Is.EqualTo(2), "a copy of each content");
            Assert.That(Count(log.Lines, "[LoneWolf] server_bonus.json not saved"), Is.EqualTo(2), "said once by each hold: " + Said(log));
            Assert.That(Count(log.Lines, "[LoneWolf] server_bonus.json and its .bak are gone"), Is.EqualTo(1), Said(log));
        }

        /// PLAN 2.5c: the keys a later version wrote are written back (as Godot's JSON reads them: a number is a float).
        [Test]
        public void KeysOfALaterVersionAreWrittenBack()
        {
            var files = new MemoryFiles();
            string newer = "{\"code\": \"C\", \"id\": \"abc\", \"newer\": {\"by\": \"a later version\", \"n\": 3}}";
            files.Put(REC, newer);
            ServerApi api = Api(files, new TestLog());
            Assert.That(api.KeptRecovery("abc"), Is.EqualTo("C"));
            Assert.That(api.KeepRecovery("ABCD-EFGH-JKLM", "abc"), Is.True);
            Assert.That(files.Text(REC), Is.EqualTo("{\n\t\"code\": \"ABCD-EFGH-JKLM\",\n\t\"id\": \"abc\",\n\t\"newer\": {\n\t\t\"by\": \"a later version\",\n\t\t\"n\": 3.0\n\t}\n}"),
                "the new code with the later version's key");
            Assert.That(files.Text(REC + ".bak"), Is.EqualTo(newer), "the file before it: its .bak");
            files.Put(BONUS, "{\"at\": 1, \"id\": \"abc\", \"by\": [\"x\", true]}");
            api.BonusDue = new GDict { ["d"] = 10L, ["at"] = 5L };
            api.BonusShown();
            Assert.That(files.Text(BONUS), Is.EqualTo("{\n\t\"at\": 5,\n\t\"by\": [\n\t\t\"x\",\n\t\ttrue\n\t],\n\t\"id\": \"" + ID + "\"\n}"),
                "the shown bonus with the later version's key");
            Assert.That(CarryOver.Lines(), Is.Empty, "nothing quarantined");
        }

        /// game.gd write_json: a write that fails leaves the file as it was, and no .tmp; nothing is held (as Godot).
        [Test]
        public void AFailedWriteLeavesTheFileAsItWas()
        {
            var files = new MemoryFiles();
            files.Put(REC, Code("ABCD-EFGH-JKLM", ID));
            ServerApi api = Api(files, new TestLog());
            files.FailWrite.Add(REC + ".tmp");
            Assert.That(api.KeepRecovery(NEW_CODE, ID), Is.False, "a full phone: not written");
            Assert.That(files.Text(REC) == Code("ABCD-EFGH-JKLM", ID) && !files.Exists(REC + ".tmp") && !files.Exists(REC + ".bak")
                && api.KeptRecovery(ID) == "ABCD-EFGH-JKLM", Is.True, "the file as it was");
            files.FailWrite.Clear();
            files.FailRename.Add(REC);
            Assert.That(api.KeepRecovery(NEW_CODE, ID), Is.False, "the old file cannot become .bak: not written");
            Assert.That(files.Text(REC) == Code("ABCD-EFGH-JKLM", ID) && !files.Exists(REC + ".tmp") && api.KeptRecovery(ID) == "ABCD-EFGH-JKLM", Is.True,
                "the file as it was, no .tmp");
            files.FailRename.Clear();
            files.Put(REC + ".tmp", "{\"code\": \"half");
            Assert.That(api.KeepRecovery(NEW_CODE, ID) && api.KeptRecovery(ID) == NEW_CODE && files.Text(REC + ".bak") == Code("ABCD-EFGH-JKLM", ID)
                && !files.Exists(REC + ".tmp"), Is.True, "a .tmp left by a write cut short is written over");
            files.Put(REC + ".tmp", "{");
            api.DropRecovery();
            Assert.That(files.Exists(REC) || files.Exists(REC + ".bak") || files.Exists(REC + ".tmp"), Is.False, "drop_recovery: the file, its .bak and its .tmp");
            Assert.That(CarryOver.Lines(), Is.Empty, "nothing quarantined");
        }

        [Test]
        public void WithNoFileStoreNothingIsReadOrWritten()
        {
            var api = new ServerApi(null, new TestClock(), null, null, new TestLog()) { Cloud = new GoldenCloud() };
            Assert.That(api.KeepRecovery("ABCD-EFGH-JKLM", ID), Is.False);
            Assert.That(api.KeptRecovery(ID), Is.EqualTo(""));
            Assert.That(api.BonusSeen("", -1) && !api.BonusSeen(ID, 5), Is.True, "as no file (read_json: {})");
            api.DropRecovery();
            api.Forget();
        }

        /// A file with a byte order mark (another program's) reads as Godot reads it.
        [Test]
        public void AByteOrderMarkIsRead()
        {
            var files = new MemoryFiles();
            byte[] text = new UTF8Encoding(false).GetBytes(Code("ABCD-EFGH-JKLM", ID));
            var bytes = new byte[text.Length + 3];
            bytes[0] = 0xEF;
            bytes[1] = 0xBB;
            bytes[2] = 0xBF;
            System.Array.Copy(text, 0, bytes, 3, text.Length);
            files.Files[REC] = bytes;
            ServerApi api = Api(files, new TestLog());
            Assert.That(api.KeptRecovery(ID), Is.EqualTo("ABCD-EFGH-JKLM"));
            Assert.That(CarryOver.Lines(), Is.Empty, "nothing quarantined");
        }
    }
}
