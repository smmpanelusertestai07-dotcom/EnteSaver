// Hud lane: GameState's HUD layout file (game.gd hud_layout, save_hud_layout; user://hud_layout.json) against the
// Godot-made phones of Goldens/Save/hud (make_save.gd: what _ready read, what HudLayout.current() made of it and the
// bytes the two saves wrote), the 42 saved files of Goldens/Hud/hud_layout_migrations.json and the two HUD editor
// saves Godot wrote byte for byte (Goldens/Hud/from_godot); and THE GUARDS of PLAN 2.5 b, c that replace Godot's
// start-fresh-over-it: a file that does not read is quarantined, read-only and never written; a newer "_v" is
// read-only; DELETE MY DATA lifts it.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Save.Tests
{
    [Category("Golden")]
    public class HudLayoutFileTests
    {
        const string Path0 = GameState.HUD_PATH;
        const string Bak = GameState.HUD_PATH + ".bak";
        const string Copy = GameState.HUD_PATH + ".unreadable-1780000000500";
        const string NotSaved = "print: [LoneWolf] HUD layout not saved: hud_layout.json is read-only in this version";

        static GoldenObject expected;
        static GoldenObject Expected => expected ??= (GoldenObject)GoldenJson.Load("Save", "hud/expected.json");

        [SetUp]
        public void Forget()
        {
            CarryOver.ResetForTests();
            HudLayout.Inset = GVec2.ZERO;
        }

        [TearDown]
        public void ForgetAgain() => CarryOver.ResetForTests();

        [Test]
        public void EveryGoldenHudLayoutFileLoadsAsGodotReadsItAndIsSavedAsGodotSavesIt()
        {
            using var his = new HisPlaces();
            var cases = (GoldenObject)Expected["cases"];
            Assert.That(cases.Keys, Is.EquivalentTo(new[] { "default", "edited", "v6", "broken" }));
            GuardTests.InEachCulture(() =>
            {
                foreach (string name in cases.Keys)
                {
                    CarryOver.ResetForTests();
                    var c = (GoldenObject)cases[name];
                    MemoryFiles files = SettingsTests.Phone(c);
                    var log = new RecordingLog();
                    GameState gs = Loaded(files, log);
                    var loaded = (GoldenObject)c["loaded"];
                    GuardDictTests.AssertTyped(gs.HudLayout, loaded["value"], loaded["types"], name + ": hud_layout as read");
                    GDict current = HudLayout.Current(gs.HudLayout);
                    var cur = (GoldenObject)c["current"];
                    GuardDictTests.AssertTyped(current, cur["value"], cur["types"], name + ": HudLayout.current()");
                    object v = gs.HudLayout.Get("_v", 0L);
                    Assert.That(GV.IsNum(v) && GV.Int(v) == HudLayout.VERSION, Is.EqualTo(c["uses_saved"]), name + ": uses the saved layout");

                    bool readOnly = name == "v6" || name == "broken";       // (newer; does not read: Godot wrote over both)
                    Assert.That(gs.HudLayoutReadOnly, Is.EqualTo(readOnly), name + ": read-only");
                    SortedDictionary<string, byte[]> before = files.Snapshot();
                    gs.SaveHudLayout(gs.HudLayout);                                     // saved as it was read
                    if (!readOnly)
                        Assert.That(files.Files[Path0], Is.EqualTo(GoldenBytes((string)c["saved_as_is"])), name + ": saved as read, as Godot");
                    gs.SaveHudLayout(HudLayout.ToSave(HudLayout.Current(gs.HudLayout)));      // the HUD editor's SAVE
                    if (!readOnly)
                    {
                        Assert.That(files.Files[Path0], Is.EqualTo(GoldenBytes((string)c["saved"])), name + ": the HUD editor's save, as Godot");
                        Assert.That(files.Files[Bak], Is.EqualTo(GoldenBytes((string)c["saved_as_is"])), name + ": the save before is the .bak");
                        continue;
                    }
                    Assert.That(files.Files.Keys, Is.EquivalentTo(before.Keys), name + ": nothing written");
                    foreach (KeyValuePair<string, byte[]> e in before)
                        Assert.That(files.Files[e.Key], Is.EqualTo(e.Value), name + ": " + e.Key + " as it was");
                    Assert.That(log.Lines.FindAll(l => l == NotSaved).Count, Is.EqualTo(1), name + ": said once");
                }
            });
        }

        [Test]
        public void EverySavedFileGodotKnowsIsReadAsGodotReadsItOrKeptReadOnly()
        {
            using var his = new HisPlaces();
            var cases = (List<object>)HudLayoutTests.Migrations["cases"];
            Assert.That(cases.Count, Is.EqualTo(42));
            int readOnlyCount = 0;
            foreach (GoldenObject c in cases)
            {
                CarryOver.ResetForTests();
                string name = (string)c["name"];
                var files = new MemoryFiles();
                if (c["file"] != null)
                    files.Files[Path0] = Encoding.UTF8.GetBytes((string)c["file"]);
                if (c["bak"] != null)
                    files.Files[Bak] = Encoding.UTF8.GetBytes((string)c["bak"]);
                SortedDictionary<string, byte[]> before = files.Snapshot();
                var log = new RecordingLog();
                GameState gs = Loaded(files, log);

                string readFrom = (string)c["read_from"];
                object text = readFrom == "file" ? c["file"] : readFrom == "bak" ? c["bak"] : null;
                Assert.That(GV.Equal(gs.HudLayout, text == null ? new GDict() : GodotJson.ParseString((string)text)), name + ": what Godot read (" + readFrom + ")");
                HudLayoutTests.Same(HudLayout.Current(gs.HudLayout), c["current"], name + ": current()");
                HudLayoutTests.Same(HudLayout.ToSave(HudLayout.Current(gs.HudLayout)), c["to_save"], name + ": to_save(current())");

                bool unreadable = (c["file"] != null && !IsObject((string)c["file"])) || (c["bak"] != null && !IsObject((string)c["bak"]));
                bool newer = text != null && GV.IsNum(gs.HudLayout.Get("_v")) && GV.Float(gs.HudLayout.Get("_v")) >= HudLayout.VERSION + 1;
                Assert.That(gs.HudLayoutReadOnly, Is.EqualTo(unreadable || newer), name + ": read-only");
                Assert.That(files.Files.ContainsKey(Copy), Is.EqualTo(unreadable && c["file"] != null && !IsObject((string)c["file"]) || newer && readFrom == "file"),
                    name + ": the quarantine copy");
                gs.SaveHudLayout(HudLayout.ToSave(HudLayout.Current(gs.HudLayout)));
                if (gs.HudLayoutReadOnly)
                {
                    readOnlyCount++;
                    foreach (KeyValuePair<string, byte[]> e in before)
                        Assert.That(files.Files[e.Key], Is.EqualTo(e.Value), name + ": " + e.Key + " as it was");
                }
                else
                {
                    // (written as Godot writes JSON, 15 digits: the next start's layout saves the same again)
                    var written = GodotJson.ParseString(files.ReadText(Path0)) as GDict;
                    Assert.That(written, Is.Not.Null, name + ": the save reads back");
                    HudLayoutTests.Same(HudLayout.ToSave(HudLayout.Current(written)), c["to_save"], name + ": the save read back");
                }
            }
            Assert.That(readOnlyCount, Is.EqualTo(6), "five that do not read and one newer layout");
        }

        [Test]
        public void TwoHudEditorSavesWriteTheFilesGodotWroteByteForByte()
        {
            using var his = new HisPlaces();
            // from_godot/: the files Game.write_json wrote for two HUD editor saves, the default layout first (now
            // the .bak), then the player's own (custom_layout as it was in memory).
            var files = new MemoryFiles();
            GameState gs = Loaded(files, new RecordingLog());
            Assert.That(gs.HudLayoutReadOnly, Is.False, "no file: a first run");
            Assert.That(gs.HudLayout.Count, Is.EqualTo(0));
            gs.SaveHudLayout(HudLayout.ToSave(HudLayout.Resolve(new GDict())));
            gs.SaveHudLayout(HudLayout.ToSave(HudLayoutTests.ToGDict(HudLayoutTests.Migrations["custom_layout"])));
            Assert.That(files.Files[Path0], Is.EqualTo(HudBytes("from_godot/hud_layout.json")));
            Assert.That(files.Files[Bak], Is.EqualTo(HudBytes("from_godot/hud_layout.json.bak")));

            // ... and the next start reads the player's layout back, as Godot does.
            CarryOver.ResetForTests();
            GameState again = Loaded(files, new RecordingLog());
            Assert.That(again.HudLayoutReadOnly, Is.False);
            Assert.That(GV.Equal(again.HudLayout, GodotJson.ParseString(Encoding.UTF8.GetString(HudBytes("from_godot/hud_layout.json")))), "read back as written");
            GDict mine = HudLayout.Resolve(HudLayoutTests.ToGDict(HudLayoutTests.Migrations["custom_layout"]));   // (kept on screen)
            GDict current = HudLayout.Current(again.HudLayout);
            foreach (string id in mine.Keys())
            {
                foreach (string k in new[] { "x", "y", "s" })
                    Assert.That(GV.Float(((GDict)current[id])[k]), Is.EqualTo(GV.Float(((GDict)mine[id])[k])).Within(0.00051), id + "." + k + " as the player left it");
                Assert.That(((GDict)current[id])["a"], Is.EqualTo(((GDict)mine[id])["a"]), id + ".a");
            }
        }

        // ------------------------------------------------------------ THE GUARDS (PLAN 2.5 b, c)

        [Test]
        public void AHudLayoutFileThatDoesNotReadIsQuarantinedReadOnlyAndNeverWritten()
        {
            var cases = new Dictionary<string, string>
            {
                ["cut short"] = "{\"_v\": 5, \"fire_r\": {\"x\": 0.3",
                ["an array"] = "[1, 2, 3]",
                ["empty"] = "",
                ["text after it"] = "{\"_v\": 5, \"fire_r\": {\"x\": 0.3}} x",
            };
            foreach (KeyValuePair<string, string> k in cases)
            {
                CarryOver.ResetForTests();
                string name = k.Key;
                var files = new MemoryFiles();
                files.Files[Path0] = Encoding.UTF8.GetBytes(k.Value);
                SortedDictionary<string, byte[]> before = files.Snapshot();
                var log = new RecordingLog();
                GameState gs = Loaded(files, log);

                Assert.That(gs.HudLayoutReadOnly, Is.True, name);
                Assert.That(gs.HudLayout.Count, Is.EqualTo(0), name + ": the default layout in memory");
                Assert.That(files.Files[Copy], Is.EqualTo(before[Path0]), name + ": the copy is the file's bytes");
                Assert.That(gs.Unreadable.Count, Is.EqualTo(1), name);
                string why = gs.Unreadable[0];
                Assert.That(why, Does.StartWith(name == "an array" ? "hud_layout.json: is not a JSON object" : "hud_layout.json: is not JSON (line "), name);
                Assert.That(log.Lines, Does.Contain("print: [LoneWolf] unreadable " + why.Replace("hud_layout.json: ", "hud_layout.json ")), name);

                GDict mine = HudLayout.Resolve(new GDict());            // the player edits the HUD and saves: it plays, unsaved
                HudLayout.Place((GDict)mine["jump"], new GVec2(640, 360), new GVec2(1280, 720));
                gs.SaveHudLayout(HudLayout.ToSave(mine));
                gs.SaveHudLayout(HudLayout.ToSave(mine));
                Assert.That(HudLayout.Current(gs.HudLayout)["jump"], Is.Not.Null);
                Assert.That(GV.Float(((GDict)HudLayout.Current(gs.HudLayout)["jump"])["x"]), Is.EqualTo(0.5).Within(1e-4), name + ": the layout in memory is the player's");
                Assert.That(files.Files.Keys, Is.EquivalentTo(new[] { Path0, Copy }), name + ": nothing but the copy");
                Assert.That(files.Files[Path0], Is.EqualTo(before[Path0]), name + ": the file as it was");
                Assert.That(log.Lines.FindAll(l => l.StartsWith("print: [LoneWolf] HUD layout not saved", StringComparison.Ordinal)),
                    Is.EqualTo(new[] { NotSaved }), name + ": said once");
            }
        }

        [Test]
        public void ANewerHudLayoutIsReadOnlyAndKeptAsItIs()
        {
            var c = (GoldenObject)((GoldenObject)Expected["cases"])["v6"];
            MemoryFiles files = SettingsTests.Phone(c);
            SortedDictionary<string, byte[]> before = files.Snapshot();
            var log = new RecordingLog();
            GameState gs = Loaded(files, log);

            Assert.That(gs.HudLayoutReadOnly, Is.True);
            Assert.That(gs.Unreadable, Is.EqualTo(new[] { "hud_layout.json: _v 6 is newer than this game's 5" }));
            Assert.That(log.Lines[0], Is.EqualTo("print: [LoneWolf] unreadable hud_layout.json _v 6 is newer than this game's 5"));
            Assert.That(files.Files[Copy], Is.EqualTo(before[Path0]));
            Assert.That(GV.Int(gs.HudLayout["_v"]), Is.EqualTo(6), "in memory what was read (HudLayout.Current ignores it, as Godot)");
            gs.SaveHudLayout(HudLayout.ToSave(HudLayout.Current(gs.HudLayout)));
            Assert.That(files.Files.Keys, Is.EquivalentTo(new[] { Path0, Copy }), "nothing written with a lower version");
            Assert.That(files.Files[Path0], Is.EqualTo(before[Path0]));

            foreach (string version in new[] { "5.9", "4", "\"7\"", "[]", "-1", "1e400" })
            {
                CarryOver.ResetForTests();
                var other = new MemoryFiles();
                other.Files[Path0] = Encoding.UTF8.GetBytes("{\"_v\": " + version + ", \"jump\": {\"x\": 0.5}}");
                GameState o = Loaded(other, new RecordingLog());
                bool newer = version == "1e400";                  // (infinity: newer than any build)
                Assert.That(o.HudLayoutReadOnly, Is.EqualTo(newer), "_v " + version);
                Assert.That(other.Files.ContainsKey(Copy), Is.EqualTo(newer), "_v " + version);
            }
        }

        [Test]
        public void ABakAloneIsReadAndAMissingFileIsAFirstRun()
        {
            using var his = new HisPlaces();
            var files = new MemoryFiles();
            files.Files[Bak] = Encoding.UTF8.GetBytes("{\n\t\"_v\": 5,\n\t\"jump\": {\n\t\t\"a\": \"c\",\n\t\t\"x\": 0.5,\n\t\t\"y\": 0.5\n\t}\n}");
            GameState gs = Loaded(files, new RecordingLog());
            Assert.That(gs.HudLayoutReadOnly, Is.False);
            Assert.That(GV.Float(((GDict)HudLayout.Current(gs.HudLayout)["jump"])["x"]), Is.EqualTo(0.5));
            Assert.That(gs.Unreadable, Is.Empty);

            CarryOver.ResetForTests();
            var none = new MemoryFiles();
            GameState first = Loaded(none, new RecordingLog());
            Assert.That(first.HudLayoutReadOnly, Is.False);
            Assert.That(first.HudLayout.Count, Is.EqualTo(0));
            first.SaveHudLayout(HudLayout.ToSave(HudLayout.Current(first.HudLayout)));
            Assert.That(none.Files[Path0], Is.EqualTo(GoldenBytes("hud/default.saved.json")), "a first run's save: the default layout, as Godot writes it");
        }

        [Test]
        public void TheLayoutIsReadOnlyUntilLoadedAndASaveIsANewDictionary()
        {
            var files = new MemoryFiles();
            var log = new RecordingLog();
            var gs = new GameState(files, Clock(), null, log);
            Assert.That(gs.HudLayoutReadOnly, Is.True, "fail closed: not loaded yet");
            Assert.That(gs.HudLayout, Is.Not.Null.And.Empty);
            gs.SaveHudLayout(HudLayout.ToSave(HudLayout.Resolve(new GDict())));
            Assert.That(files.Files, Is.Empty, "nothing written before the load");
            Assert.That(log.Lines, Is.EqualTo(new[] { NotSaved }));

            gs.LoadAll();
            GDict seen = gs.HudLayout;
            GDict layout = HudLayout.ToSave(HudLayout.Resolve(new GDict()));
            gs.SaveHudLayout(layout);
            Assert.That(gs.HudLayout, Is.Not.SameAs(seen), "is_same(_hud_seen, Game.hud_layout) is false after a save");
            Assert.That(gs.HudLayout, Is.Not.SameAs(layout), "save_hud_layout keeps a copy (duplicate(true))");
            Assert.That(gs.HudLayout["jump"], Is.Not.SameAs(layout["jump"]), "a deep one");
            ((GDict)layout["jump"])["x"] = 0.1;
            Assert.That(GV.Float(((GDict)gs.HudLayout["jump"])["x"]), Is.EqualTo(GV.Float(((GDict)HudLayout.DEFAULTS["jump"])["x"])).Within(1e-4));
            gs.HudLayout = null;
            Assert.That(gs.HudLayout, Is.Not.Null.And.Empty, "forget_everything: Game.hud_layout = {}");
        }

        [Test]
        public void DeleteMyDataLiftsAReadOnlyHudLayoutOnceItsFileIsGone()
        {
            using var his = new HisPlaces();
            foreach (bool refused in new[] { false, true })
            {
                string what = refused ? "hud_layout.json not removed" : "removed";
                CarryOver.ResetForTests();
                var files = new MemoryFiles();
                files.Files[Path0] = Encoding.UTF8.GetBytes("{\"_v\": 5, ");
                GameState gs = Loaded(files, null);
                Assert.That(gs.HudLayoutReadOnly, Is.True, what);
                gs.HudLayout = new GDict();                               // forget_everything
                if (refused)
                    files.FailRemove.Add(Path0);
                CarryOverTests.GodotEraseFiles(files);
                Assert.That(CarryOver.EraseCopies(files), Is.EqualTo(1), what);
                gs.AfterDeleteMyData();
                Assert.That(gs.HudLayoutReadOnly, Is.EqualTo(refused), what);
                gs.SaveHudLayout(HudLayout.ToSave(HudLayout.Current(gs.HudLayout)));
                if (refused)
                {
                    Assert.That(Encoding.UTF8.GetString(files.Files[Path0]), Is.EqualTo("{\"_v\": 5, "), what + ": as it was");
                    continue;
                }
                Assert.That(files.Files[Path0], Is.EqualTo(GoldenBytes("hud/default.saved.json")), what + ": the new install's layout written");
            }
        }

        // ------------------------------------------------------------ helpers

        static bool IsObject(string text) => GodotJson.TryParse(text, out object data, out _, out _) && data is GDict;

        static GameState Loaded(MemoryFiles files, RecordingLog log)
        {
            var gs = new GameState(files, Clock(), null, log);
            gs.LoadAll();
            return gs;
        }

        static FakeClock Clock() => new FakeClock { UnixTime = 1780000000.5 };

        static byte[] GoldenBytes(string file) => File.ReadAllBytes(Path.Combine(GoldenJson.Dir("Save"), file));

        static byte[] HudBytes(string file) => File.ReadAllBytes(Path.Combine(GoldenJson.Dir("Hud"), file));
    }
}
