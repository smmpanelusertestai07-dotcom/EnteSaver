// Data lane: GameState's settings half (autoload/game.gd's settings at v12, 1.14: [sp-release]) against the Godot-made
// settings files of Goldens/Save/settings_v12/ (make_settings_v12.gd, Godot 4.7.2 on the game at 1.14.1: make_save.gd's
// 28 phones of Goldens/Save/settings/ and three of its own, what game.gd _ready read from each, what it holds, the text
// persist_settings then writes) and names.json; and THE GUARDS of PLAN 2.5 b, c that replace Godot's
// start-fresh-over-it: a file that does not read is quarantined, read-only and never written; a newer
// settings_version is read-only; unknown keys are kept and written back (but those an older version left).
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Save.Tests
{
    [Category("Golden")]
    public class SettingsTests
    {
        const string Path0 = "user://settings.json";
        const string Bak = "user://settings.json.bak";
        const string Tmp = "user://settings.json.tmp";
        const string Copy = "user://settings.json.unreadable-1780000000500";
        /// The golden phones whose settings Unity keeps read-only (PLAN 2.5 b, c): Godot started fresh over the first
        /// five, and v13 is newer than this build.
        static readonly string[] ReadOnlyCases = { "broken", "broken_with_bak", "not_object", "empty", "zeros", "v13" };

        static GoldenObject expected, names;
        internal static GoldenObject Expected => expected ??= (GoldenObject)GoldenJson.Load("Save", "settings_v12/expected.json");
        static GoldenObject Names => names ??= (GoldenObject)GoldenJson.Load("Save", "names.json");

        [SetUp]
        public void Forget() => CarryOver.ResetForTests();

        [TearDown]
        public void ForgetAgain() => CarryOver.ResetForTests();

        [Test]
        public void EveryGoldenSettingsFileLoadsAsGodotReadsIt()
        {
            var cases = (GoldenObject)Expected["cases"];
            Assert.That(cases.Keys.Count, Is.EqualTo(31));
            GuardTests.InEachCulture(() =>
            {
                foreach (string name in cases.Keys)
                {
                    CarryOver.ResetForTests();
                    var c = (GoldenObject)cases[name];
                    MemoryFiles files = Phone(c);
                    string file = files.Files.ContainsKey(Path0) ? files.Text(Path0) : null;
                    GameState gs = Loaded(files, new RecordingLog());
                    var loaded = (GoldenObject)c["loaded"];
                    GuardDictTests.AssertTyped(SettingsV13.AsV12(gs.Settings, name, file), loaded["value"], loaded["types"], name);   // keys in Godot's order
                    Assert.That(gs.SettingsReadOnly, Is.EqualTo(Array.IndexOf(ReadOnlyCases, name) >= 0), name + ": read-only");
                }
            });
        }

        [Test]
        public void EveryReadableGoldenFileIsWrittenBackAsGodotWritesItWithItsUnknownKeys()
        {
            var cases = (GoldenObject)Expected["cases"];
            GuardTests.InEachCulture(() =>
            {
                int written = 0;
                foreach (string name in cases.Keys)
                {
                    if (Array.IndexOf(ReadOnlyCases, name) >= 0)
                        continue;
                    CarryOver.ResetForTests();
                    var c = (GoldenObject)cases[name];
                    MemoryFiles files = Phone(c);
                    SortedDictionary<string, byte[]> before = files.Snapshot();
                    var log = new RecordingLog();
                    GameState gs = Loaded(files, log);
                    gs.PersistSettings();

                    // (a file whose unknown keys are only the settings version 6 or 12 dropped is written as Godot writes it)
                    List<string> kept = KeptUnknownKeys(c);
                    string golden = kept.Count > 0 ? (string)c["saved_with_unknown"] : (string)c["saved"];
                    Assert.That(SettingsV13.AsV12(files.Files[Path0], name), Is.EqualTo(GoldenBytes(golden)), name + ": the text written (" + golden + ")");
                    // write_json's .bak step: the file read before becomes the .bak; with no file the .bak is untouched.
                    if (before.ContainsKey(Path0))
                        Assert.That(files.Files[Bak], Is.EqualTo(before[Path0]), name + ": the old file is the .bak");
                    else if (before.ContainsKey(Bak))
                        Assert.That(files.Files[Bak], Is.EqualTo(before[Bak]), name + ": the .bak is untouched");
                    else
                        Assert.That(files.Files.ContainsKey(Bak), Is.False, name + ": no .bak");
                    Assert.That(files.Files.Keys, Is.EquivalentTo(Names2(Path0, before.ContainsKey(Path0) || before.ContainsKey(Bak) ? Bak : null)),
                        name + ": no .tmp, no copy, nothing else");
                    Assert.That(gs.Unreadable, Is.Empty, name);
                    Assert.That(log.Lines, Is.Empty, name + ": nothing to say");
                    var loaded = (GoldenObject)c["loaded"];
                    string read = before.ContainsKey(Path0) ? Encoding.UTF8.GetString(before[Path0]) : null;
                    GuardDictTests.AssertTyped(SettingsV13.AsV12(gs.Settings, name, read), loaded["value"], loaded["types"], name + ": saving changes nothing in memory");
                    written++;
                }
                Assert.That(written, Is.EqualTo(25));
            });
        }

        /// The golden file's unknown keys that Unity keeps and writes back: all but the settings version 6 dropped
        /// (GameState.DROPPED_IN_V6, which MigrateSettings erases from an older file) and those version 12 dropped
        /// (GameState.REMOVED_V12, never kept from any file): the golden's "kept_keys".
        static List<string> KeptUnknownKeys(GoldenObject c)
        {
            var kept = new List<string>();
            foreach (string k in ((GoldenObject)((GoldenObject)c["unknown_keys"])["value"]).Keys)
            {
                if (!GameState.DROPPED_IN_V6.Contains(k) && !GameState.REMOVED_V12.Contains(k) && !GameState.DEFAULT_SETTINGS.ContainsKey(k))
                    kept.Add(k);
            }
            var golden = new List<string>();
            foreach (object k in (List<object>)c["kept_keys"])
                golden.Add((string)k);
            Assert.That(kept, Is.EqualTo(golden), "the keys make_settings_v12.gd says a port keeps");
            return kept;
        }

        [Test]
        public void TheSettingsVersion6DroppedAreNotKeptAsUnknownKeys()
        {
            // game.gd's merge drops crosshair_color, crosshair_size and vol_master from a version 5 file; keeping them
            // as unknown keys would write them back for good. A version 5 file is written as Godot writes it, and a
            // key no version of the game knows is still kept.
            var cases = (GoldenObject)Expected["cases"];
            foreach (string name in new[] { "v5", "v5_master_default" })
            {
                CarryOver.ResetForTests();
                var c = (GoldenObject)cases[name];
                Assert.That(((GoldenObject)((GoldenObject)c["unknown_keys"])["value"]).Keys, Is.Not.Empty,
                    name + ": Godot's file holds what version 6 dropped");
                Assert.That(c.Has("saved_with_unknown"), Is.False, name + ": nothing a port keeps");
                Assert.That(KeptUnknownKeys(c), Is.Empty, name);
                MemoryFiles files = Phone(c);
                GameState gs = Loaded(files, null);
                gs.PersistSettings();
                Assert.That(SettingsV13.AsV12(files.Files[Path0], name), Is.EqualTo(GoldenBytes((string)c["saved"])), name + ": as Godot writes it");
                foreach (string k in GameState.DROPPED_IN_V6)
                    Assert.That(files.Text(Path0), Does.Not.Contain("\"" + k + "\""), name + ": " + k);
            }
            var v4 = (GoldenObject)cases["v4"];
            Assert.That(KeptUnknownKeys(v4), Is.EqualTo(new[] { "bogus" }), "v4: an unknown key is kept");
            GDict saved = GodotJson.ParseString("{\"settings_version\": 5, \"vol_master\": 85, \"future_key\": 1}") as GDict;
            GameState.MigrateSettings(saved);
            Assert.That(saved.Has("vol_master"), Is.False);
            Assert.That(saved.Has("future_key"), Is.True);
        }

        [Test]
        public void TheHitSettingsVersion12DroppedAreGoneFromEveryFileAndNeverWrittenBack()
        {
            // game.gd 1.14 (settings v12): HIT FEEDBACK's ten settings go. A 1.13 file (version 11, every setting
            // changed, the hit look too: make_save.gd's "changed") keeps every other choice, DAMAGE NUMBERS among them;
            // a file that says 12 but still holds them (a hand edit) loses them too, while a key no version knows stays.
            // [sp-release]
            var cases = (GoldenObject)Expected["cases"];
            foreach (string name in new[] { "v11", "v12_old_keys" })
            {
                CarryOver.ResetForTests();
                var c = (GoldenObject)cases[name];
                MemoryFiles files = Phone(c);
                string old = files.Text(Path0);
                foreach (string k in GameState.REMOVED_V12)
                    Assert.That(old, Does.Contain("\"" + k + "\""), name + ": the file has " + k);
                GameState gs = Loaded(files, null);
                Assert.That(gs.SettingsReadOnly, Is.False, name);
                Assert.That(gs.Unreadable, Is.Empty, name);
                gs.PersistSettings();
                foreach (string k in GameState.REMOVED_V12)
                {
                    Assert.That(gs.Settings.Has(k), Is.False, name + ": " + k);
                    Assert.That(files.Text(Path0), Does.Not.Contain("\"" + k + "\""), name + ": " + k + " not written back");
                }
                Assert.That(SettingsV13.AsV12(files.Files[Path0], name), Is.EqualTo(GoldenBytes((string)(KeptUnknownKeys(c).Count > 0 ? c["saved_with_unknown"] : c["saved"]))),
                    name + ": as Godot writes it");
            }
            var v11 = (GoldenObject)((GoldenObject)((GoldenObject)cases["v11"])["loaded"])["value"];
            Assert.That(v11["damage_numbers"], Is.EqualTo(false), "v11: its DAMAGE NUMBERS off stays");
            Assert.That(v11["fps"], Is.EqualTo(120L), "v11: its other choices stay");
            Assert.That(GameState.REMOVED_V12, Has.No.Member("damage_numbers"));
            GDict saved = GodotJson.ParseString("{\"settings_version\": 11, \"hit_sound\": false, \"damage_numbers\": false}") as GDict;
            GameState.MigrateSettings(saved);
            Assert.That(saved.Has("hit_sound"), Is.False);
            Assert.That(saved["damage_numbers"], Is.EqualTo(false));
            saved = GodotJson.ParseString("{\"settings_version\": 12, \"hit_sound\": false}") as GDict;
            GameState.MigrateSettings(saved);
            Assert.That(saved.Has("hit_sound"), Is.True, "version 12: the merge drops it, not the migration (as game.gd's)");
        }

        [Test]
        public void AWrittenFileReadsBackTheSameAndIsWrittenTheSameAgain()
        {
            var cases = (GoldenObject)Expected["cases"];
            foreach (string name in cases.Keys)
            {
                if (Array.IndexOf(ReadOnlyCases, name) >= 0)
                    continue;
                var c = (GoldenObject)cases[name];
                MemoryFiles files = Phone(c);
                GameState first = Loaded(files, null);
                first.PersistSettings();
                byte[] once = files.Files[Path0];
                GameState second = Loaded(files, null);
                var loaded = (GoldenObject)c["loaded"];
                GuardDictTests.AssertTyped(SettingsV13.AsV12(second.Settings, name, Encoding.UTF8.GetString(once)), loaded["value"], loaded["types"], name + ": read back");
                second.PersistSettings();
                Assert.That(files.Files[Path0], Is.EqualTo(once), name + ": the same text again, unknown keys and all");
                Assert.That(files.Files[Bak], Is.EqualTo(once), name + ": the .bak is the first write");
            }
        }

        // ------------------------------------------------------------ THE GUARDS (PLAN 2.5 b, c)

        [Test]
        public void ASettingsFileThatDoesNotReadIsQuarantinedReadOnlyAndNeverWritten()
        {
            var cases = (GoldenObject)Expected["cases"];
            foreach (string name in new[] { "broken", "broken_with_bak", "not_object", "empty", "zeros" })
            {
                CarryOver.ResetForTests();
                var c = (GoldenObject)cases[name];
                MemoryFiles files = Phone(c);
                SortedDictionary<string, byte[]> before = files.Snapshot();
                var log = new RecordingLog();
                var calls = new List<string>();
                GameState gs = Loaded(files, log);
                gs.ApplySettingsHook = () => calls.Add("apply");
                gs.SettingsChanged += () => calls.Add("changed");

                Assert.That(gs.SettingsReadOnly, Is.True, name);
                Assert.That(files.Files[Copy], Is.EqualTo(before[Path0]), name + ": the copy is the file's bytes");
                Assert.That(gs.Unreadable.Count, Is.EqualTo(1), name);
                string why = gs.Unreadable[0];
                Assert.That(why, Does.StartWith(name == "not_object" ? "settings.json: is not a JSON object" : "settings.json: is not JSON (line "), name);
                Assert.That(log.Lines[0], Is.EqualTo("print: [LoneWolf] unreadable " + why.Replace("settings.json: ", "settings.json ")), name);

                gs.Settings["fps"] = 120L;           // the player changes something: it plays, it is not saved
                gs.PersistSettings();
                gs.SaveSettings();
                gs.ResetSettings();
                gs.SaveSettings();
                Assert.That(calls, Is.EqualTo(new[] { "apply", "changed", "apply", "apply", "changed" }), name + ": applied all the same");
                Assert.That(files.Files.Keys, Is.EquivalentTo(Names2(Copy, before.Keys)), name + ": nothing but the copy");
                foreach (KeyValuePair<string, byte[]> e in before)
                    Assert.That(files.Files[e.Key], Is.EqualTo(e.Value), name + ": " + e.Key + " is as it was");
                Assert.That(log.Lines.FindAll(l => l.StartsWith("print: [LoneWolf] settings not saved", StringComparison.Ordinal)),
                    Is.EqualTo(new[] { "print: [LoneWolf] settings not saved: settings.json is read-only in this version" }),
                    name + ": said once");
            }
        }

        [Test]
        public void ANewerSettingsVersionIsReadOnlyAndKeptAsItIs()
        {
            var c = (GoldenObject)((GoldenObject)Expected["cases"])["v13"];
            MemoryFiles files = Phone(c);
            SortedDictionary<string, byte[]> before = files.Snapshot();
            var log = new RecordingLog();
            GameState gs = Loaded(files, log);

            Assert.That(gs.SettingsReadOnly, Is.True);
            Assert.That(gs.Unreadable, Is.EqualTo(new[] { "settings.json: settings_version 14 is newer than this game's 13" }));
            Assert.That(log.Lines[0], Is.EqualTo("print: [LoneWolf] unreadable settings.json settings_version 14 is newer than this game's 13"));
            Assert.That(files.Files[Copy], Is.EqualTo(before[Path0]));
            var loaded = (GoldenObject)c["loaded"];
            GuardDictTests.AssertTyped(SettingsV13.AsV12(gs.Settings, "a newer file"), loaded["value"], loaded["types"], "a newer file: what could be read");
            gs.SaveSettings();
            gs.PersistSettings();
            Assert.That(files.Files.Keys, Is.EquivalentTo(Names2(Copy, before.Keys)), "nothing written with a lower version");
            Assert.That(files.Files[Path0], Is.EqualTo(before[Path0]));
        }

        /// The switch of the line round enemies: a phone's own choice of 1.13 counts, a file without the key starts on, and what is no
        /// yes or no is the default. Saved and read again it is what it was.
        [Test]
        public void EveryOlderFileGetsTheEnemyOutlinesSwitchAndAChoiceStays()
        {
            foreach ((string file, bool on) in new[]
            {
                ("{\"settings_version\": 11, \"enemy_outline\": false, \"outline_color\": 3}", false),
                ("{\"settings_version\": 11, \"enemy_outline\": true}", true),
                ("{\"settings_version\": 11}", true),
                ("{\"settings_version\": 12, \"enemy_outline\": false}", false),
                ("{\"settings_version\": 12, \"enemy_outline\": true}", true),
                ("{\"settings_version\": 12, \"fps\": 30}", true),
                ("{\"settings_version\": 13, \"enemy_outline\": false}", false),
                ("{\"settings_version\": 13, \"enemy_outline\": 0}", true),
                ("{\"settings_version\": 1}", true),
            })
            {
                CarryOver.ResetForTests();
                var files = new MemoryFiles();
                files.Files[Path0] = new UTF8Encoding(false).GetBytes(file);
                GameState gs = Loaded(files, null);
                Assert.That(gs.SettingsReadOnly, Is.False, file);
                Assert.That(gs.Settings["enemy_outline"], Is.EqualTo(on), file);
                Assert.That(gs.Settings.Has("outline_color"), Is.False, file + ": one colour, no choice");
                gs.PersistSettings();
                Assert.That(Loaded(files, null).Settings["enemy_outline"], Is.EqualTo(on), file + ": saved and read again");
            }
            Assert.That(GameState.DEFAULT_SETTINGS["enemy_outline"], Is.EqualTo(true), "a new install");
            Assert.That(GameState.BOOL_SETTINGS_R8, Does.Contain("enemy_outline"));
        }

        [Test]
        public void TheVersionGateReadsTheWholePartAndANumberPastALongsRangeAsNewer()
        {
            // [settings_version as written, the line Unreadable shows (null: read and written as usual)]
            foreach (string[] t in new[] {
                new[] { "1e20", "settings.json: settings_version 1E+20 is newer than this game's 13" },
                new[] { "14.0", "settings.json: settings_version 14 is newer than this game's 13" },
                new[] { "13.9", null },                // int(): 13
                new[] { "-1e20", null },
                new[] { "\"14\"", null } })            // not a number: version 1
            {
                CarryOver.ResetForTests();
                var files = new MemoryFiles();
                byte[] text = new System.Text.UTF8Encoding(false).GetBytes("{\"fps\": 90, \"settings_version\": " + t[0] + "}");
                files.Files[Path0] = text;
                GameState gs = Loaded(files, null);
                bool newer = t[1] != null;

                Assert.That(gs.SettingsReadOnly, Is.EqualTo(newer), t[0]);
                Assert.That(gs.Unreadable, Is.EqualTo(newer ? new[] { t[1] } : new string[0]), t[0]);
                Assert.That(gs.Settings["fps"], Is.EqualTo(90L), t[0] + ": what could be read plays");
                gs.SaveSettings();
                if (newer)
                {
                    Assert.That(files.Files.Keys, Is.EquivalentTo(new[] { Path0, Copy }), t[0] + ": nothing written");
                    Assert.That(files.Files[Path0], Is.EqualTo(text), t[0]);
                }
                else
                {
                    Assert.That(files.Files.Keys, Is.EquivalentTo(new[] { Path0, Bak }), t[0] + ": written as usual");
                    Assert.That(files.Text(Path0), Does.Contain("\t\"settings_version\": 13,\n"), t[0]);
                }
            }
        }

        [Test]
        public void TheUnknownKeysAreKeptExactlyAndWrittenBackButNeverInSettings()
        {
            var c = (GoldenObject)((GoldenObject)Expected["cases"])["unknown_key"];
            MemoryFiles files = Phone(c);
            GameState gs = Loaded(files, null);
            var unknown = (GoldenObject)c["unknown_keys"];
            Assert.That(unknown.Keys.Count, Is.GreaterThan(0));
            foreach (string k in ((GoldenObject)unknown["value"]).Keys)
                Assert.That(gs.Settings.Has(k), Is.False, k + " is not a setting (Godot's settings have no such key)");
            gs.Settings["fps"] = 90L;
            gs.SaveSettings();
            GameState again = Loaded(files, null);
            again.PersistSettings();
            string text = files.Text(Path0);
            foreach (string line in new[] { "\t\"future_level\": 3.0,", "\t\"future_ratio\": 0.25,", "\t\"future_toggle\": true,",
                "\t\"zz_last\": null", "\t\"fps\": 90," })
                Assert.That(text, Does.Contain(line + "\n"), "kept through two loads and saves: " + line);
            Assert.That(text, Does.Contain("\t\"future_map\": {\n\t\t\"a\": \"x\",\n\t\t\"b\": 2.0\n\t},\n"));
            Assert.That(text, Does.Contain("\t\"future_list\": [\n\t\t1.0,\n\t\t\"two\",\n\t\tfalse\n\t],\n"));
        }

        [Test]
        public void AMissingFileIsAFirstRunAndABakAloneIsReadAndKept()
        {
            var files = new MemoryFiles();
            GameState gs = Loaded(files, null);
            Assert.That(gs.SettingsReadOnly, Is.False);
            gs.PersistSettings();
            Assert.That(SettingsV13.AsV12(files.Files[Path0], "a new install"), Is.EqualTo(GoldenBytes("settings_v12/default.saved.json")));
            Assert.That(files.Files.Keys, Is.EquivalentTo(new[] { Path0 }));

            var c = (GoldenObject)((GoldenObject)Expected["cases"])["bak_only"];
            files = Phone(c);
            byte[] bak = files.Files[Bak];
            gs = Loaded(files, null);
            Assert.That(gs.SettingsReadOnly, Is.False);
            Assert.That(gs.Settings["fps"], Is.EqualTo(30L));
            gs.PersistSettings();
            Assert.That(files.Files[Bak], Is.EqualTo(bak), "the first save leaves the .bak (write_json renames only an existing file)");
            Assert.That(SettingsV13.AsV12(files.Files[Path0], "written"), Is.EqualTo(GoldenBytes((string)c["saved"])));
        }

        [Test]
        public void TheGuardsHoldWhenTheStoreThrows()
        {
            // IFileStore's contract says null or false; a store that throws all the same (a full or read-only phone)
            // must still leave the settings read-only and the file as it was: never the defaults written over an
            // unreadable or newer file (the settings panel saves when the app goes to the background).
            var cases = (GoldenObject)Expected["cases"];
            // [the golden phone, the store call that throws: op, the path it starts with]
            foreach (string[] t in new[] {
                new[] { "broken", "write", Path0 + ".unreadable-" },     // the quarantine copy cannot be written
                new[] { "v13", "write", Path0 + ".unreadable-" },
                new[] { "broken", "read", Path0 },                       // the file itself cannot be read
                new[] { "unknown_key", "exists", Path0 },                // nor be looked for: maybe there, maybe not
                new[] { "changed", "read", Path0 } })
            {
                string where = t[0] + ", " + t[1] + " " + t[2] + " throws";
                CarryOver.ResetForTests();
                MemoryFiles files = Phone((GoldenObject)cases[t[0]]);
                SortedDictionary<string, byte[]> before = files.Snapshot();
                files.Throws = (op, path) => op == t[1] && path.StartsWith(t[2], StringComparison.Ordinal);
                var log = new RecordingLog();
                var gs = new GameState(files, Clock(), null, log);

                Assert.DoesNotThrow(() => gs.LoadAll(), where);
                Assert.That(gs.SettingsReadOnly, Is.True, where);
                Assert.That(gs.Unreadable, Is.Not.Empty, where + ": the error the UI shows");
                Assert.That(log.Lines.FindAll(l => l.StartsWith("error: [CarryOver] settings.json", StringComparison.Ordinal)), Is.Not.Empty,
                    where + ": the error line");
                files.Throws = null;                                     // (the phone has room again: still nothing written)
                gs.Settings["fps"] = 120L;
                gs.PersistSettings();
                gs.SaveSettings();
                foreach (KeyValuePair<string, byte[]> e in before)
                    Assert.That(files.Files[e.Key], Is.EqualTo(e.Value), where + ": " + e.Key + " is as it was");
                foreach (string f in files.Files.Keys)
                    Assert.That(before.ContainsKey(f) || f.StartsWith(Path0 + ".unreadable-", StringComparison.Ordinal), where + ": " + f + " written");
                Assert.That(files.Ops.FindAll(o => !o.StartsWith("write " + Path0 + ".unreadable-", StringComparison.Ordinal)), Is.Empty,
                    where + ": nothing but a copy was even tried");
            }
        }

        [Test]
        public void ALoadThatStopsHalfWayLeavesTheSettingsReadOnly()
        {
            // Fail closed: whatever ends a load early (here a log that throws on the quarantine line), the settings
            // stay read-only, so the defaults they hold are never written over the file.
            var c = (GoldenObject)((GoldenObject)Expected["cases"])["broken"];
            MemoryFiles files = Phone(c);
            SortedDictionary<string, byte[]> before = files.Snapshot();
            var gs = new GameState(files, Clock(), null, new ThrowingLog("[LoneWolf] unreadable"));
            Assert.That(gs.SettingsReadOnly, Is.True, "not loaded yet");
            Assert.Throws<InvalidOperationException>(() => gs.LoadAll());
            Assert.That(gs.SettingsReadOnly, Is.True, "stopped half way");
            Assert.That(files.Files[Copy], Is.EqualTo(before[Path0]), "the copy was made before the log line");
            gs.PersistSettings();
            gs.SaveSettings();
            gs.ResetSettings();
            gs.PersistSettings();
            Assert.That(files.Files.Keys, Is.EquivalentTo(Names2(Copy, before.Keys)), "nothing but the copy");
            Assert.That(files.Files[Path0], Is.EqualTo(before[Path0]));

            // A GameState that never loaded writes nothing either, not even a reset's defaults.
            files = new MemoryFiles();
            files.Files[Path0] = before[Path0];
            gs = new GameState(files, Clock(), null, null);
            gs.ResetSettings();
            gs.PersistSettings();
            gs.SaveSettings();
            Assert.That(files.Files.Keys, Is.EquivalentTo(new[] { Path0 }));
            Assert.That(files.Files[Path0], Is.EqualTo(before[Path0]));
        }

        [Test]
        public void EachStartFindsTheCopyOfAnUnreadableOrNewerFileAndMakesNoOther()
        {
            // The guards run at every start: a file that stays unreadable or newer is quarantined once, however often
            // the app starts, and every start still says so (the log line, the UI's error).
            foreach (string name in new[] { "broken", "v13", "broken_with_bak", "both broken" })
            {
                MemoryFiles files;
                if (name == "both broken")
                {
                    files = new MemoryFiles();
                    files.Files[Path0] = new byte[] { (byte)'{' };
                    files.Files[Bak] = new byte[] { (byte)'[' };
                }
                else
                    files = Phone((GoldenObject)((GoldenObject)Expected["cases"])[name]);
                SortedDictionary<string, byte[]> before = files.Snapshot();
                for (int start = 0; start < 5; start++)
                {
                    CarryOver.ResetForTests();                           // (a new run)
                    var log = new RecordingLog();
                    var gs = new GameState(files, new FakeClock { UnixTime = 1780000000.5 + start * 86400.0 }, null, log);
                    gs.LoadAll();
                    gs.PersistSettings();
                    Assert.That(gs.SettingsReadOnly, Is.True, name + ", start " + start);
                    Assert.That(gs.Unreadable, Is.Not.Empty, name + ", start " + start);
                    Assert.That(log.Lines[0], Does.StartWith("print: [LoneWolf] unreadable settings.json"), name + ", start " + start);
                    if (start > 0)
                        Assert.That(log.Lines[1], Does.EndWith(" (made before)"), name + ", start " + start);
                }
                var copies = new List<string>();
                foreach (string f in files.Files.Keys)
                {
                    if (!before.ContainsKey(f))
                        copies.Add(f);
                }
                Assert.That(copies, Is.EqualTo(name == "both broken" ? new[] { Bak + ".unreadable-1780000000500", Copy } : new[] { Copy }),
                    name + ": one copy of each unreadable or newer file after five starts");
                foreach (string copy in copies)
                    Assert.That(files.Files[copy], Is.EqualTo(before[copy.Substring(0, copy.IndexOf(".unreadable-", StringComparison.Ordinal))]),
                        name + ": " + copy + " is its file's bytes");
                foreach (KeyValuePair<string, byte[]> e in before)
                    Assert.That(files.Files[e.Key], Is.EqualTo(e.Value), name + ": " + e.Key + " is as it was");
            }
        }

        [Test]
        public void TheGamesGameStateLogsToTheLogRegisteredAfterIt()
        {
            // GameState(files, clock, guard) logs to Services' ILog as it is when a line is logged: one made before
            // the platform registered its log still says "[LoneWolf] unreadable ...".
            Services.Reset();
            try
            {
                MemoryFiles files = Phone((GoldenObject)((GoldenObject)Expected["cases"])["broken"]);
                var gs = new GameState(files, Clock(), null);
                var log = new RecordingLog();
                Services.Register<ILog>(log);
                gs.LoadAll();
                gs.PersistSettings();
                Assert.That(log.Lines[0], Does.StartWith("print: [LoneWolf] unreadable settings.json is not JSON (line "));
                Assert.That(log.Lines, Does.Contain("print: [LoneWolf] settings not saved: settings.json is read-only in this version"));
            }
            finally
            {
                Services.Reset();
            }
        }

        // ------------------------------------------------------------ write_json

        [Test]
        public void TwoSavesLeaveTheSecondAsTheFileAndTheFirstAsItsBak()
        {
            var files = new MemoryFiles();
            GameState gs = Loaded(files, null);
            gs.Settings["fps"] = 30L;
            gs.PersistSettings();
            gs.Settings["fps"] = 90L;
            gs.PersistSettings();
            Assert.That(SettingsV13.AsV12(files.Files[Path0], "two saves"), Is.EqualTo(GoldenBytes("settings_v12/two_saves.json")));
            Assert.That(SettingsV13.AsV12(files.Files[Bak], "the first save"), Is.EqualTo(GoldenBytes("settings_v12/two_saves.bak.json")));
            Assert.That(files.Files.ContainsKey(Tmp), Is.False, "write_json leaves no .tmp");
            Assert.That(files.Ops, Is.EqualTo(new[] {
                "write " + Tmp, "rename " + Tmp + " " + Path0,
                "write " + Tmp, "rename " + Path0 + " " + Bak, "rename " + Tmp + " " + Path0 }));
        }

        [Test]
        public void WriteJsonLeavesTheOldFileWhenAnyStepFails()
        {
            var data = new GDict();
            data["b"] = 2L;
            data["a"] = "x";
            byte[] old = { (byte)'o', (byte)'l', (byte)'d' };

            var files = new MemoryFiles();
            files.Files[Path0] = old;
            Assert.That(GameState.WriteJson(files, Path0, data), Is.True);
            Assert.That(files.Text(Path0), Is.EqualTo("{\n\t\"a\": \"x\",\n\t\"b\": 2\n}"), "tab-indented, keys sorted, no newline at the end");
            Assert.That(files.Files[Bak], Is.EqualTo(old));

            files = new MemoryFiles();
            files.Files[Path0] = old;
            files.FailWrite.Add(Tmp);                          // a full phone
            Assert.That(GameState.WriteJson(files, Path0, data), Is.False);
            Assert.That(files.Files.Keys, Is.EquivalentTo(new[] { Path0 }));
            Assert.That(files.Files[Path0], Is.EqualTo(old));

            files = new MemoryFiles();
            files.Files[Path0] = old;
            files.ReadBack = (path, text) => path == Tmp ? text.Substring(0, text.Length - 1) : text;   // written short
            Assert.That(GameState.WriteJson(files, Path0, data), Is.False);
            Assert.That(files.Files.Keys, Is.EquivalentTo(new[] { Path0 }), "the .tmp is removed");
            Assert.That(files.Files[Path0], Is.EqualTo(old));

            files = new MemoryFiles();
            files.Files[Path0] = old;
            files.FailRename.Add(Path0);                       // the old file cannot become the .bak
            Assert.That(GameState.WriteJson(files, Path0, data), Is.False);
            Assert.That(files.Files.Keys, Is.EquivalentTo(new[] { Path0 }), "the .tmp is removed");
            Assert.That(files.Files[Path0], Is.EqualTo(old));
        }

        // ------------------------------------------------------------ the engine half's hooks, SettingsChanged

        [Test]
        public void SaveWritesAppliesThenSaysSoAndPersistOnlyWrites()
        {
            var files = new MemoryFiles();
            var calls = new List<string>();
            var gs = new GameState(files, Clock(), null, null);
            gs.ApplySettingsHook = () => calls.Add("apply" + (files.Exists(Path0) ? " (written)" : ""));
            gs.StartAutoGraphicsHook = () => calls.Add("auto");
            gs.SettingsChanged += () => calls.Add("changed");

            gs.LoadAll();
            Assert.That(calls, Is.EqualTo(new[] { "auto", "apply" }), "a new install: AUTO graphics' first run, then applied");
            calls.Clear();
            gs.SaveSettings();
            Assert.That(calls, Is.EqualTo(new[] { "apply (written)", "changed" }));
            calls.Clear();
            gs.PersistSettings();
            gs.EmitSettingsChanged();
            Assert.That(calls, Is.EqualTo(new[] { "changed" }));

            gs.Settings["graphics_auto_done"] = true;
            gs.SaveSettings();
            gs.ApplySettingsHook = () => calls.Add("apply");      // (the file is there from now on)
            calls.Clear();
            gs.LoadAll();
            Assert.That(calls, Is.EqualTo(new[] { "apply" }), "measured once: no new guess");
            gs.Settings["graphics_auto"] = false;
            gs.SaveSettings();
            calls.Clear();
            gs.LoadAll();
            Assert.That(calls, Is.EqualTo(new[] { "apply" }), "AUTO off: no guess");
        }

        /// Unity's own: the level the player picked by hand that a match was too slow for, and in how many runs, lie beside the
        /// settings in their file (no key of the pin's settings), come back with them and go with a reset.
        [Test]
        public void TheGraphicsPickThatWasTooSlowIsKeptBesideTheSettings()
        {
            var c = (GoldenObject)((GoldenObject)Expected["cases"])["default"];
            MemoryFiles files = Phone(c);
            GameState gs = Loaded(files, null);
            Assert.That((gs.GraphicsPick, gs.GraphicsPickFailed), Is.EqualTo((-1L, 0L)), "none");
            gs.PersistSettings();
            Assert.That(SettingsV13.AsV12(files.Files[Path0], "written"), Is.EqualTo(GoldenBytes("settings_v12/default.saved.json")), "nothing more in the file");
            gs.GraphicsPick = 3;
            gs.GraphicsPickFailed = 1;
            gs.Settings["graphics"] = 2L;
            gs.PersistSettings();
            Assert.That(gs.Settings.Has("graphics_pick"), Is.False, "no setting");
            gs = Loaded(files, null);
            Assert.That((gs.GraphicsPick, gs.GraphicsPickFailed, gs.Settings["graphics"]), Is.EqualTo((3L, 1L, (object)2L)), "the next start");
            gs.GraphicsPick = 77;
            gs.GraphicsPickFailed = 9;
            Assert.That((gs.GraphicsPick, gs.GraphicsPickFailed), Is.EqualTo((3L, 2L)), "an edited file");
            gs.GraphicsPick = -1;
            gs.GraphicsPickFailed = 0;
            gs.Settings["graphics"] = 1L;
            gs.PersistSettings();
            Assert.That(SettingsV13.AsV12(files.Files[Path0], "written"), Is.EqualTo(GoldenBytes("settings_v12/default.saved.json")), "gone again");
            gs.GraphicsPick = 3;
            gs.ResetSettings();
            Assert.That(gs.GraphicsPick, Is.EqualTo(-1), "a new install");
        }

        /// Unity's own: what PLAY starts in place of the mode lies beside the settings too; a mode picked ends it.
        [Test]
        public void WhatPlayStartsInPlaceOfTheModeIsKeptBesideTheSettings()
        {
            var c = (GoldenObject)((GoldenObject)Expected["cases"])["default"];
            MemoryFiles files = Phone(c);
            GameState gs = Loaded(files, null);
            string mode = gs.Mode;
            Assert.That(gs.Way, Is.EqualTo(""), "none");
            foreach (string w in GameState.WAYS)
            {
                gs.Way = w;
                Assert.That((gs.Way, gs.Mode), Is.EqualTo((w, mode)), "the mode stays as it is");
                gs.PersistSettings();
                Assert.That(gs.Settings.Has("way"), Is.False, "no setting");
                gs = Loaded(files, null);
                Assert.That((gs.Way, gs.Mode), Is.EqualTo((w, mode)), "the next start");
            }
            gs.Way = "somewhere";
            Assert.That(gs.Way, Is.EqualTo(""), "a word nobody knows");
            gs.Way = "bay";
            gs.Mode = "training";
            Assert.That((gs.Way, gs.Mode), Is.EqualTo(("", "training")), "a mode picked ends it");
            gs.Mode = mode;
            gs.PersistSettings();
            Assert.That(SettingsV13.AsV12(files.Files[Path0], "written"), Is.EqualTo(GoldenBytes("settings_v12/default.saved.json")), "gone again");
            gs.Way = "counter";
            gs.ResetSettings();
            Assert.That(gs.Way, Is.EqualTo(""), "a new install");
        }

        [Test]
        public void ResetIsANewInstallsSettingsWritesNothingAndDropsTheUnknownKeys()
        {
            var c = (GoldenObject)((GoldenObject)Expected["cases"])["unknown_key"];
            MemoryFiles files = Phone(c);
            GameState gs = Loaded(files, null);
            gs.Settings["vol_sfx"] = 12L;
            var calls = new List<string>();
            gs.ApplySettingsHook = () => calls.Add("apply");
            gs.StartAutoGraphicsHook = () => calls.Add("auto");
            gs.SettingsChanged += () => calls.Add("changed");
            SortedDictionary<string, byte[]> before = files.Snapshot();

            gs.ResetSettings();
            Assert.That(calls, Is.EqualTo(new[] { "auto", "apply" }));
            Assert.That(files.Files.Keys, Is.EquivalentTo(before.Keys), "reset writes nothing");
            Assert.That(files.Files[Path0], Is.EqualTo(before[Path0]));
            var defaults = (GoldenObject)((GoldenObject)((GoldenObject)Expected["cases"])["default"])["loaded"];
            GuardDictTests.AssertTyped(SettingsV13.AsV12(gs.Settings, "reset"), defaults["value"], defaults["types"], "reset");
            gs.PersistSettings();
            Assert.That(SettingsV13.AsV12(files.Files[Path0], "written"), Is.EqualTo(GoldenBytes("settings_v12/default.saved.json")), "as on a new install: no unknown keys");
        }

        [Test]
        public void DeleteMyDataLeavesNoCopyAndTheNewSettingsAreSavedAsOnAFirstRun()
        {
            // settings_account.gd: forget_everything (reset_settings), then erase_files, which the ui lane's port
            // follows with CarryOver.EraseCopies and GameState.AfterDeleteMyData. A read-only settings file gone with
            // its .bak and its copy leaves nothing to protect: the new install's settings are written from then on.
            // One the store did not remove stays read-only, and its line stays.
            var cases = (GoldenObject)Expected["cases"];
            foreach (string name in ReadOnlyCases)
            {
                foreach (bool refused in new[] { false, true })
                {
                    string what = name + (refused ? ", settings.json not removed" : "");
                    CarryOver.ResetForTests();
                    MemoryFiles files = Phone((GoldenObject)cases[name]);
                    GameState gs = Loaded(files, null);
                    Assert.That(files.Files.ContainsKey(Copy), what + ": quarantined");
                    gs.ResetSettings();                                    // forget_everything
                    if (refused)
                        files.FailRemove.Add(Path0);
                    CarryOverTests.GodotEraseFiles(files);
                    Assert.That(files.Files.ContainsKey(Copy), what + ": erase_files' rule alone keeps the copy");
                    Assert.That(CarryOver.EraseCopies(files), Is.EqualTo(1), what);
                    gs.AfterDeleteMyData();

                    Assert.That(gs.SettingsReadOnly, Is.EqualTo(refused), what);
                    Assert.That(gs.Unreadable.Count, Is.EqualTo(refused ? 1 : 0), what);
                    SortedDictionary<string, byte[]> before = files.Snapshot();
                    files.Ops.Clear();
                    gs.PersistSettings();
                    if (refused)
                    {
                        Assert.That(files.Ops, Is.Empty, what + ": nothing written");
                        Assert.That(files.Files[Path0], Is.EqualTo(before[Path0]), what);
                        continue;
                    }
                    Assert.That(files.Files.Keys, Is.EqualTo(new[] { Path0 }), what);
                    Assert.That(SettingsV13.AsV12(files.Files[Path0], what), Is.EqualTo(GoldenBytes("settings_v12/default.saved.json")), what + ": as on a new install");
                }
            }
        }

        // ------------------------------------------------------------ the accessors (names.json)

        [Test]
        public void TheModeTeamSizeAndVibrationAccessorsAreGameGds()
        {
            GameState gs = Loaded(new MemoryFiles(), null);
            gs.Mode = "battle";
            Assert.That(gs.Settings["mode"], Is.EqualTo(Names["mode = \"battle\" stores"]));
            gs.Mode = null;
            Assert.That(gs.Mode, Is.EqualTo("training"));
            gs.Mode = "lonewolf";
            Assert.That(gs.Mode, Is.EqualTo("lonewolf"));

            foreach (List<object> row in (List<object>)Names["team_size = n [n, stored, read]"])
            {
                gs.TeamSize = (int)(long)row[0];
                Assert.That(gs.Settings["team_size"], Is.EqualTo(row[1]), "team_size = " + row[0]);
                Assert.That(gs.TeamSize, Is.EqualTo((int)(long)row[2]), "team_size = " + row[0]);
            }
            gs.Settings["team_size"] = 2.0;           // a number of another type still reads as its int
            Assert.That(gs.TeamSize, Is.EqualTo(2));

            gs = Loaded(new MemoryFiles(), null);
            foreach (List<object> row in (List<object>)Names["vibration_on [kind, result]"])
                Assert.That(gs.VibrationOn((string)row[0]), Is.EqualTo(row[1]), "vibration_on(" + row[0] + ")");
            Assert.That(gs.VibrationOn(null), Is.False);

            Assert.That(gs.Practice, Is.False);
            gs.Practice = true;
            Assert.That(gs.Settings["practice"], Is.EqualTo(true));
            gs.Settings["practice"] = 1L;             // not a bool: off, as game.gd's getter
            Assert.That(gs.Practice, Is.False);
            gs.Duel = true;
            Assert.That(gs.Duel, Is.True);
            gs.Settings["duel"] = "yes";
            Assert.That(gs.Duel, Is.False);
            Assert.That(gs.CrosshairScale(), Is.EqualTo(GameState.CROSSHAIR_SCALE));
        }

        [Test]
        public void FpsOptionsForOffersWhatTheScreenCanShow()
        {
            foreach (List<object> row in (List<object>)Names["fps_options_for [hz, options]"])
            {
                double hz = GuardTests.Num(row[0]);
                Assert.That(GameState.FpsOptionsFor(hz), Is.EqualTo(row[1]), "fps_options_for(" + GuardTests.Text(hz) + ")");
            }
            Assert.That(GameState.FpsOptionsFor(double.NaN), Is.EqualTo(new[] { 30L, 60L }));
        }

        // ------------------------------------------------------------ helpers

        /// A golden case's phone: its user:// files as Godot wrote or found them.
        internal static MemoryFiles Phone(GoldenObject c)
        {
            var files = new MemoryFiles();
            var phone = (GoldenObject)c["phone"];
            foreach (string userName in phone.Keys)
                files.Files["user://" + userName] = GoldenBytes((string)phone[userName]);
            // (the golden's newer file says 13, which is this game's own version now: here it is one newer again)
            string text = files.Files.ContainsKey(Path0) ? files.Text(Path0) : null;
            if (text != null && text.Contains("\"settings_version\": 13"))
                files.Files[Path0] = new UTF8Encoding(false).GetBytes(text.Replace("\"settings_version\": 13", "\"settings_version\": 14"));
            return files;
        }

        static byte[] GoldenBytes(string file) => File.ReadAllBytes(Path.Combine(GoldenJson.Dir("Save"), file));

        static GameState Loaded(MemoryFiles files, RecordingLog log)
        {
            var gs = new GameState(files, Clock(), null, log);
            gs.LoadAll();
            return gs;
        }

        static FakeClock Clock() => new FakeClock { UnixTime = 1780000000.5 };

        static List<string> Names2(string first, string second)
        {
            var l = new List<string> { first };
            if (second != null)
                l.Add(second);
            return l;
        }

        static List<string> Names2(string first, IEnumerable<string> rest)
        {
            var l = new List<string> { first };
            l.AddRange(rest);
            return l;
        }
    }
}
