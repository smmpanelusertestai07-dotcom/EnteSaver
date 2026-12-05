// Data lane: CarryOver (Save/GameState.cs), PLAN 2.5's carry-over guards every lane calls on a file the Godot game
// wrote: Quarantine (a byte-for-byte copy to <path>.unreadable-<unix ms>, one per content however often the app
// starts, the "[LoneWolf] unreadable" line, the line GameState.Unreadable shows; the original only read; a store or a
// log that throws cannot stop the copy), Lines, MayWrite, and ReadJson (game.gd read_json with the quarantine; a store
// that throws is a file that could not be read) against the Godot-made settings files of Goldens/Save/settings/
// (make_save.gd, Godot 4.7.2, pin 19eeff1). ReadJson needs the foundation lane's GDict and GodotJson: its tests are
// skipped until they are merged (Runtime.NeedJson); Quarantine needs nothing of it.
using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Save.Tests
{
    public class CarryOverTests
    {
        const string Settings = "user://settings.json";
        const long Now = 1780000000500;

        [SetUp]
        public void Forget() => CarryOver.ResetForTests();

        [TearDown]
        public void ForgetAgain() => CarryOver.ResetForTests();

        [Test]
        public void QuarantineCopiesTheFileByteForByteAndOnlyReadsTheOriginal()
        {
            // A BOM, a NUL, a CR and bytes that are not UTF-8: the copy must keep every one of them.
            byte[] odd = { 0xEF, 0xBB, 0xBF, (byte)'{', 0x00, (byte)'\r', 0xFF, 0xC3, 0x28, (byte)'"' };
            var files = new MemoryFiles();
            files.Files[Settings] = (byte[])odd.Clone();
            var log = new RecordingLog();

            string copy = CarryOver.Quarantine(files, Clock(), log, Settings, "is not JSON");

            Assert.That(copy, Is.EqualTo("user://settings.json.unreadable-1780000000500"));
            Assert.That(files.Files[copy], Is.EqualTo(odd), "the copy is the file's bytes");
            Assert.That(files.Files[Settings], Is.EqualTo(odd), "the original is as it was");
            Assert.That(files.Ops, Is.EqualTo(new[] { "write " + copy }), "nothing but the copy is written");
            Assert.That(files.Files.Keys, Is.EqualTo(new[] { Settings, copy }));
        }

        [Test]
        public void QuarantineLogsTheLoneWolfLineAndRemembersTheLineTheUiShows()
        {
            var files = new MemoryFiles();
            files.Files[Settings] = new byte[] { (byte)'[' };
            var log = new RecordingLog();

            CarryOver.Quarantine(files, Clock(), log, Settings, "is not JSON (line 1: Unexpected end)");

            Assert.That(log.Lines, Is.EqualTo(new[] {
                "print: [LoneWolf] unreadable settings.json is not JSON (line 1: Unexpected end)",
                "warn: [CarryOver] settings.json is kept as it was; its copy: settings.json.unreadable-1780000000500" }));
            Assert.That(CarryOver.Lines(), Is.EqualTo(new[] { "settings.json: is not JSON (line 1: Unexpected end)" }));
        }

        [Test]
        public void QuarantineNeverReplacesAnEarlierCopy()
        {
            var files = new MemoryFiles();
            files.Files[Settings] = new byte[] { 1 };
            string first = CarryOver.Quarantine(files, Clock(), null, Settings, "one");
            files.Files[Settings] = new byte[] { 2 };
            string second = CarryOver.Quarantine(files, Clock(), null, Settings, "two");       // the same millisecond
            files.Files[Settings] = new byte[] { 3 };
            string third = CarryOver.Quarantine(files, Clock(), null, Settings, "three");

            Assert.That(new[] { first, second, third }, Is.EqualTo(new[] {
                "user://settings.json.unreadable-1780000000500", "user://settings.json.unreadable-1780000000501",
                "user://settings.json.unreadable-1780000000502" }));
            Assert.That(files.Files[first], Is.EqualTo(new byte[] { 1 }));
            Assert.That(files.Files[second], Is.EqualTo(new byte[] { 2 }));
            Assert.That(files.Files[third], Is.EqualTo(new byte[] { 3 }));
            Assert.That(CarryOver.Lines(), Is.EqualTo(new[] { "settings.json: one", "settings.json: two", "settings.json: three" }));
        }

        [Test]
        public void AFileThatCannotBeReadOrCopiedIsStillLoggedAndRememberedAndLeftAsItIs()
        {
            var files = new MemoryFiles();
            files.Files[Settings] = new byte[] { 7 };
            files.FailRead.Add(Settings);
            var log = new RecordingLog();
            Assert.That(CarryOver.Quarantine(files, Clock(), log, Settings, "could not be read"), Is.EqualTo(""));
            Assert.That(log.Lines, Is.EqualTo(new[] {
                "print: [LoneWolf] unreadable settings.json could not be read",
                "error: [CarryOver] settings.json could not be read, so no copy was made; the file is left as it is" }));
            Assert.That(files.Ops, Is.Empty);

            files.FailRead.Clear();
            files.FailWrite.Add("user://settings.json.unreadable-1780000000500");
            log.Lines.Clear();
            Assert.That(CarryOver.Quarantine(files, Clock(), log, Settings, "is not a JSON object"), Is.EqualTo(""));
            Assert.That(log.Lines, Is.EqualTo(new[] {
                "print: [LoneWolf] unreadable settings.json is not a JSON object",
                "error: [CarryOver] settings.json could not be copied; the file is left as it is" }));
            Assert.That(files.Files.Keys, Is.EqualTo(new[] { Settings }));
            Assert.That(files.Files[Settings], Is.EqualTo(new byte[] { 7 }));
            Assert.That(CarryOver.Lines(), Is.EqualTo(new[] { "settings.json: could not be read", "settings.json: is not a JSON object" }));
        }

        [Test]
        public void TheLinesAreACopyNamedWithoutUserAndEachIsKeptOnce()
        {
            var files = new MemoryFiles();
            files.Files["user://chat.json"] = new byte[] { 0 };
            files.Files["user://sub/restore_state.json"] = new byte[] { 0 };
            CarryOver.Quarantine(files, Clock(), null, "user://chat.json", "is not JSON");
            CarryOver.Quarantine(files, Clock(), null, "user://chat.json", "is not JSON");     // (a second load in one run)
            CarryOver.Quarantine(files, Clock(), null, "user://sub/restore_state.json", "is not a JSON object");
            List<string> lines = CarryOver.Lines();
            Assert.That(lines, Is.EqualTo(new[] { "chat.json: is not JSON", "sub/restore_state.json: is not a JSON object" }));
            lines.Clear();
            Assert.That(CarryOver.Lines().Count, Is.EqualTo(2), "Lines() hands out a copy");
            CarryOver.ResetForTests();
            Assert.That(CarryOver.Lines(), Is.Empty);
        }

        [Test]
        public void QuarantineKeepsOneCopyPerContentHoweverOftenTheAppStarts()
        {
            // A file that stays unreadable (or newer than the build) is quarantined at every start: the first start
            // copies it, the later ones find that copy by its bytes and make none (PLAN 2.5: copies are never deleted,
            // so a copy per start would pile up for the whole migration window).
            byte[] cut = new System.Text.UTF8Encoding(false).GetBytes("{\"fps\": 90,");
            var files = new MemoryFiles();
            files.Files[Settings] = cut;
            const string First = Settings + ".unreadable-1780000000500";
            var log = new RecordingLog();
            for (int start = 0; start < 5; start++)
            {
                CarryOver.ResetForTests();                                       // (a new run)
                log.Lines.Clear();
                files.Ops.Clear();
                string copy = CarryOver.Quarantine(files, Clock(Now + start * 86400000L), log, Settings, "is not JSON");
                Assert.That(copy, Is.EqualTo(First), "start " + start);
                Assert.That(files.Ops, Is.EqualTo(start == 0 ? new[] { "write " + First } : new string[0]), "start " + start);
                Assert.That(log.Lines, Is.EqualTo(new[] {
                    "print: [LoneWolf] unreadable settings.json is not JSON",
                    "warn: [CarryOver] settings.json is kept as it was; its copy: settings.json.unreadable-1780000000500"
                        + (start == 0 ? "" : " (made before)") }), "start " + start);
                Assert.That(CarryOver.Lines(), Is.EqualTo(new[] { "settings.json: is not JSON" }), "start " + start);
            }
            Assert.That(files.Files.Keys, Is.EqualTo(new[] { Settings, First }), "one copy after five starts");

            // Other bytes are another copy; the same bytes again find their first copy.
            byte[] other = { (byte)'[' };
            files.Files[Settings] = other;
            string second = CarryOver.Quarantine(files, Clock(Now + 9 * 86400000L), null, Settings, "is not JSON");
            Assert.That(second, Is.EqualTo(Settings + ".unreadable-1780777600500"));
            Assert.That(files.Files[second], Is.EqualTo(other));
            files.Files[Settings] = cut;
            Assert.That(CarryOver.Quarantine(files, Clock(Now + 10 * 86400000L), null, Settings, "is not JSON"), Is.EqualTo(First));

            // Only a copy of this very file counts: not the .bak's, not a file whose name is not <name>.unreadable-<digits>,
            // not one in another folder, not one with more or fewer bytes.
            files = new MemoryFiles();
            files.Files[Settings] = cut;
            files.Files[Settings + ".bak"] = cut;
            files.Files[Settings + ".bak.unreadable-1"] = cut;                    // the .bak's copy
            files.Files[Settings + ".unreadable-2.tmp"] = cut;
            files.Files[Settings + ".unreadable-"] = cut;
            files.Files[Settings + ".unreadable-x3"] = cut;
            files.Files["user://sub/settings.json.unreadable-4"] = cut;          // another folder
            files.Files[Settings + ".unreadable-5"] = new System.Text.UTF8Encoding(false).GetBytes("{\"fps\": 90");
            files.Files[Settings + ".unreadable-6"] = new System.Text.UTF8Encoding(false).GetBytes("{\"fps\": 90,\n");
            Assert.That(CarryOver.Quarantine(files, Clock(), null, Settings, "is not JSON"), Is.EqualTo(First), "none of those is a copy of it");
            Assert.That(CarryOver.Quarantine(files, Clock(), null, Settings + ".bak", "is not JSON"), Is.EqualTo(Settings + ".bak.unreadable-1"),
                "the .bak finds its own copy");

            // A copy in a sub-folder is found there.
            files = new MemoryFiles();
            files.Files["user://sub/restore_state.json"] = cut;
            string sub = CarryOver.Quarantine(files, Clock(), null, "user://sub/restore_state.json", "is not JSON");
            Assert.That(sub, Is.EqualTo("user://sub/restore_state.json.unreadable-1780000000500"));
            Assert.That(CarryOver.Quarantine(files, Clock(Now + 1000), null, "user://sub/restore_state.json", "is not JSON"), Is.EqualTo(sub));
            Assert.That(files.Files.Count, Is.EqualTo(2));
        }

        [Test]
        public void QuarantineHoldsAgainstAStoreThatThrows()
        {
            // IFileStore's contract says null or false, but a store that lets an I/O error through (a full or
            // read-only phone) must not stop a load half way: the line is remembered and logged, the original is
            // left as it is, and the error line says what happened.
            byte[] bad = { (byte)'{' };
            const string Copy = Settings + ".unreadable-1780000000500";
            foreach (string[] t in new[] {
                new[] { "write", Copy, "error: [CarryOver] settings.json could not be copied; the file is left as it is (IOException: test store: write " + Copy + ")" },
                new[] { "exists", Copy, "error: [CarryOver] settings.json could not be copied; the file is left as it is (IOException: test store: exists " + Copy + ")" },
                new[] { "read", Settings, "error: [CarryOver] settings.json could not be read, so no copy was made; the file is left as it is (IOException: test store: read " + Settings + ")" } })
            {
                CarryOver.ResetForTests();
                var files = new MemoryFiles();
                files.Files[Settings] = bad;
                files.Throws = (op, path) => op == t[0] && path == t[1];
                var log = new RecordingLog();
                string copy = null;
                Assert.DoesNotThrow(() => copy = CarryOver.Quarantine(files, Clock(), log, Settings, "is not JSON"), t[0]);
                Assert.That(copy, Is.EqualTo(""), t[0]);
                Assert.That(log.Lines, Is.EqualTo(new[] { "print: [LoneWolf] unreadable settings.json is not JSON", t[2] }), t[0]);
                Assert.That(CarryOver.Lines(), Is.EqualTo(new[] { "settings.json: is not JSON" }), t[0]);
                Assert.That(files.Files[Settings], Is.EqualTo(bad), t[0] + ": the original is as it was");
            }

            // A folder that cannot be listed hides any earlier copy: a new one is made (one too many, never none).
            {
                CarryOver.ResetForTests();
                var files = new MemoryFiles();
                files.Files[Settings] = bad;
                files.Files[Copy] = bad;
                files.Throws = (op, path) => op == "list";
                var log = new RecordingLog();
                Assert.That(CarryOver.Quarantine(files, Clock(), log, Settings, "is not JSON"), Is.EqualTo(Settings + ".unreadable-1780000000501"));
                Assert.That(files.Files[Settings + ".unreadable-1780000000501"], Is.EqualTo(bad));
                Assert.That(log.Lines[1], Is.EqualTo("warn: [CarryOver] settings.json is kept as it was; its copy: settings.json.unreadable-1780000000501"));
            }
        }

        [Test]
        public void QuarantineMakesItsCopyBeforeItLogs()
        {
            // Even a log that throws (anything that ends a load half way) comes after the copy and the remembered line.
            var files = new MemoryFiles();
            files.Files[Settings] = new byte[] { (byte)'{' };
            var log = new ThrowingLog("[LoneWolf] unreadable");
            Assert.Throws<InvalidOperationException>(() => CarryOver.Quarantine(files, Clock(), log, Settings, "is not JSON"));
            Assert.That(files.Files[Settings + ".unreadable-1780000000500"], Is.EqualTo(new byte[] { (byte)'{' }));
            Assert.That(CarryOver.Lines(), Is.EqualTo(new[] { "settings.json: is not JSON" }));
        }

        [Test]
        public void MayWriteOnlyAVersionThisBuildKnows()
        {
            Assert.That(CarryOver.MayWrite(11, GameState.SETTINGS_VERSION), Is.True);
            Assert.That(CarryOver.MayWrite(1, GameState.SETTINGS_VERSION), Is.True);
            Assert.That(CarryOver.MayWrite(12, GameState.SETTINGS_VERSION), Is.False);
            Assert.That(CarryOver.MayWrite(3, GameState.PROFILE_VERSION), Is.True);
            Assert.That(CarryOver.MayWrite(4, GameState.PROFILE_VERSION), Is.False);
            Assert.That(CarryOver.MayWrite(long.MaxValue, GameState.SETTINGS_VERSION), Is.False);
        }

        [Test]
        public void TheMigrationWindowIsOpenAndTheNoticeIsPlansWords()
        {
            Assert.That(CarryOver.MIGRATION_WINDOW, Is.True);
            Assert.That(CarryOver.NOTICE, Is.EqualTo("Your saved data could not be read; nothing was changed"));
        }

        // ------------------------------------------------------------ ReadJson (game.gd read_json + PLAN 2.5b)

        [Test]
        public void ReadJsonTakesTheFileOrItsBakAsGodotsReadJsonAndQuarantinesWhatDoesNotRead()
        {
            Runtime.NeedJson();
            var cases = (GoldenObject)SettingsTests.Expected["cases"];
            foreach (string name in cases.Keys)
            {
                CarryOver.ResetForTests();
                var c = (GoldenObject)cases[name];
                MemoryFiles files = SettingsTests.Phone(c);
                SortedDictionary<string, byte[]> before = files.Snapshot();
                var log = new RecordingLog();

                GDict data = CarryOver.ReadJson(files, Clock(), log, Settings, out bool unreadable, out string readFrom);

                string godot = (string)c["read_from"];
                Assert.That(readFrom, Is.EqualTo(godot.Length == 0 ? "" : "user://" + godot), name + ": the file Godot read");
                Assert.That(data, Is.Not.Null, name);
                if (godot.Length == 0)
                    Assert.That(data.Count, Is.EqualTo(0), name + ": nothing read is an empty dictionary");
                // The files that exist but do not read (Godot passed over them): each quarantined, nothing else.
                var broken = new List<string>();
                foreach (string f in new[] { Settings, Settings + ".bak" })
                {
                    if (f == readFrom)
                        break;
                    if (before.ContainsKey(f))
                        broken.Add(f);
                }
                Assert.That(unreadable, Is.EqualTo(broken.Count > 0), name + ": unreadable");
                var copies = new List<string>();
                foreach (string f in broken)
                {
                    string copy = f + ".unreadable-1780000000500";
                    Assert.That(files.Files.ContainsKey(copy), name + ": " + f + " has its copy");
                    Assert.That(files.Files[copy], Is.EqualTo(before[f]), name + ": the copy is " + f + "'s bytes");
                    copies.Add(copy);
                }
                foreach (KeyValuePair<string, byte[]> e in before)
                    Assert.That(files.Files[e.Key], Is.EqualTo(e.Value), name + ": " + e.Key + " is as it was");
                Assert.That(files.Files.Count, Is.EqualTo(before.Count + copies.Count), name + ": nothing else is written");
                Assert.That(CarryOver.Lines().Count, Is.EqualTo(broken.Count), name + ": one line per quarantined file");
            }
        }

        [Test]
        public void ReadJsonSaysWhyAFileDoesNotRead()
        {
            Runtime.NeedJson();
            var files = new MemoryFiles();
            files.Files[Settings] = new System.Text.UTF8Encoding(false).GetBytes("[1, 2, 3]\n");
            files.Files[Settings + ".bak"] = new byte[] { (byte)'{', (byte)'"', (byte)'a' };
            CarryOver.ReadJson(files, Clock(), null, Settings, out bool unreadable, out string readFrom);
            Assert.That(unreadable, Is.True);
            Assert.That(readFrom, Is.EqualTo(""));
            List<string> lines = CarryOver.Lines();
            Assert.That(lines.Count, Is.EqualTo(2));
            Assert.That(lines[0], Is.EqualTo("settings.json: is not a JSON object"));
            Assert.That(GodotJson.TryParse("{\"a", out object _, out int line, out string message), Is.False);
            Assert.That(lines[1], Is.EqualTo("settings.json.bak: is not JSON (line " + line.ToString(System.Globalization.CultureInfo.InvariantCulture)
                + ": " + message + ")"));

            CarryOver.ResetForTests();
            files.Files.Clear();
            files.Files[Settings] = new byte[] { (byte)'{', (byte)'}' };
            files.FailRead.Add(Settings);
            GDict data = CarryOver.ReadJson(files, Clock(), null, Settings, out unreadable, out readFrom);
            Assert.That(unreadable, Is.True);
            Assert.That(data.Count, Is.EqualTo(0));
            Assert.That(CarryOver.Lines(), Is.EqualTo(new[] { "settings.json: could not be read" }));
        }

        [Test]
        public void ReadJsonCountsAFileTheStoreThrowsOnAsUnreadable()
        {
            // A store that throws cannot say whether the file is there: that is not a first run but a file that could
            // not be read (the caller keeps the save read-only), and ReadJson itself does not throw.
            Runtime.NeedJson();
            byte[] good = new System.Text.UTF8Encoding(false).GetBytes("{\"fps\": 30}");
            foreach (string op in new[] { "exists", "read" })
            {
                CarryOver.ResetForTests();
                var files = new MemoryFiles();
                files.Files[Settings] = good;
                files.Files[Settings + ".bak"] = good;
                files.Throws = (o, path) => o == op && path == Settings;
                var log = new RecordingLog();
                GDict data = CarryOver.ReadJson(files, Clock(), log, Settings, out bool unreadable, out string readFrom);
                Assert.That(unreadable, Is.True, op);
                Assert.That(readFrom, Is.EqualTo(Settings + ".bak"), op + ": the .bak is read");
                Assert.That(data.Count, Is.EqualTo(1), op);
                Assert.That(CarryOver.Lines(), Is.EqualTo(new[] { "settings.json: could not be read (IOException)" }), op);
                Assert.That(log.Lines[0], Is.EqualTo("print: [LoneWolf] unreadable settings.json could not be read (IOException)"), op);
                Assert.That(files.Files[Settings], Is.EqualTo(good), op);

                CarryOver.ResetForTests();
                files.Throws = (o, path) => o == op;                              // the .bak too: nothing could be read
                data = CarryOver.ReadJson(files, Clock(), null, Settings, out unreadable, out readFrom);
                Assert.That(unreadable, Is.True, op);
                Assert.That(readFrom, Is.EqualTo(""), op);
                Assert.That(data.Count, Is.EqualTo(0), op);
                Assert.That(CarryOver.Lines(), Is.EqualTo(new[] {
                    "settings.json: could not be read (IOException)", "settings.json.bak: could not be read (IOException)" }), op);
            }
        }

        static FakeClock Clock() => new FakeClock { UnixTime = Now / 1000.0 };

        static FakeClock Clock(long unixMs) => new FakeClock { UnixTime = unixMs / 1000.0 };
    }
}
