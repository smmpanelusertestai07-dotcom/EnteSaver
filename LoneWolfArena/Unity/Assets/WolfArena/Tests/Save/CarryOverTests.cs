// Data lane: CarryOver (Save/GameState.cs), PLAN 2.5's carry-over guards every lane calls on a file the Godot game
// wrote: Quarantine (a byte-for-byte copy to <path>.unreadable-<unix ms>, the "[LoneWolf] unreadable" line, the line
// GameState.Unreadable shows; the original only read), Lines, MayWrite, and ReadJson (game.gd read_json with the
// quarantine) against the Godot-made settings files of Goldens/Save/settings/ (make_save.gd, Godot 4.7.2, pin 19eeff1).
// ReadJson needs the foundation lane's GodotJson: its tests are skipped until that is merged (Runtime.Need).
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
            Runtime.Need();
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
            Runtime.Need();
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

        static FakeClock Clock() => new FakeClock { UnixTime = Now / 1000.0 };
    }
}
