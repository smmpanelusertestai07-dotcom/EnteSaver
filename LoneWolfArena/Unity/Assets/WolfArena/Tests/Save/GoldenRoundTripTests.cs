// Data lane, STEP 1f: every golden save round-trips. Goldens/Save (make_save.gd, Godot 4.7.2, pin 19eeff1) holds the
// user:// files of 28 settings phones and 21 profile phones and the text Godot writes after loading each. SettingsTests
// and ProfileTests read every phone as Godot did and write what Godot wrote (or keep it read-only, PLAN 2.5 b, c);
// here every text Godot wrote (and every text with unknown keys that the port writes) is read on a phone of its own
// and must give what the game held when it was written and be written back byte for byte, in both cultures: a
// player who opens the Unity game after the Godot game saved finds every setting and the whole profile as saved,
// and the next save changes nothing (but for a name game.gd cut after a space, which Godot's next load strips too:
// NameCutAfterASpace). The first test keeps "every": a golden file that no round trip (or no other test) reads fails
// it. The settings are version 12 (game.gd 1.14) since sp-release ported it: their phones and Godot's writes are
// Goldens/Save/settings_v12 (make_settings_v12.gd, on make_save.gd's settings phones and three of its own), which the
// second test keeps "every" for.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Save.Tests
{
    [Category("Golden")]
    public class GoldenRoundTripTests
    {
        const string SettingsPath = "user://settings.json";
        const string ProfilePath = "user://profile.json";

        /// The goldens other than the phones and their writes, and who reads each (Goldens/Save/manifest.json lists
        /// them all). hud/: the HUD layout's phones, round-tripped by the hud lane's HudLayout (GameState.HudLayout is
        /// theirs).
        static readonly Dictionary<string, string> ValueFiles = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "settings/expected.json", "settings_v12/expected.json takes its phones (what the pin's settings v11 held and wrote: "
                + "superseded by settings_v12 since GameState is version 12)" },
            { "profile/expected.json", "ProfileTests, GuardTests and this one: the profile phones" },
            { "game_constants.json", "SettingsConstantsTests, SaveTablesTests, ProfileTests, ProfileRulesTests" },
            { "guard.json", "GuardTests, GuardDictTests" },
            { "names.json", "SettingsTests, ProfileRulesTests" },
            { "save_tables.json", "SaveTablesTests" },
        };

        [SetUp]
        public void Forget() => CarryOver.ResetForTests();

        [TearDown]
        public void ForgetAgain() => CarryOver.ResetForTests();

        [Test]
        public void EveryGoldenIsAPhoneAWriteOrAValueFileATestReads()
        {
            var manifest = (GoldenObject)((GoldenObject)GoldenJson.Load("Save", "manifest.json"))["files"];
            var covered = new HashSet<string>(StringComparer.Ordinal);
            foreach (string area in new[] { "settings", "profile" })
            {
                var cases = (GoldenObject)((GoldenObject)GoldenJson.Load("Save", area + "/expected.json"))["cases"];
                foreach (string name in cases.Keys)
                {
                    var c = (GoldenObject)cases[name];
                    var phone = (GoldenObject)c["phone"];
                    foreach (string userName in phone.Keys)
                        covered.Add((string)phone[userName]);
                    foreach (string written in Writes(c))
                    {
                        Assert.That(manifest.Has(written), area + " case " + name + ": " + written + " is a golden");
                        covered.Add(written);
                    }
                }
            }
            covered.Add("settings/two_saves.json");
            covered.Add("settings/two_saves.bak.json");
            var left = new List<string>();
            foreach (string file in manifest.Keys)
            {
                if (!covered.Contains(file) && !ValueFiles.ContainsKey(file) && !file.StartsWith("hud/", StringComparison.Ordinal))
                    left.Add(file);
            }
            Assert.That(left, Is.Empty, "golden files no test reads");
            foreach (string file in ValueFiles.Keys)
                Assert.That(manifest.Has(file), file + " is in the manifest");
            Assert.That(manifest.Keys.FindAll(f => f.StartsWith("settings/", StringComparison.Ordinal)).Count, Is.EqualTo(65));
            Assert.That(manifest.Keys.FindAll(f => f.StartsWith("profile/", StringComparison.Ordinal)).Count, Is.EqualTo(37));
        }

        /// Goldens/Save/settings_v12 (make_settings_v12.gd): each file a phone, a text Godot wrote or a value file a test
        /// reads (its manifest names them relative to the folder). [sp-release]
        [Test]
        public void EverySettingsV12GoldenIsAPhoneAWriteOrAValueFileATestReads()
        {
            const string Area = "settings_v12/";
            var manifest = (GoldenObject)GoldenJson.Load("Save", Area + "manifest.json");
            var listed = (GoldenObject)manifest["files"];
            var covered = new HashSet<string>(StringComparer.Ordinal)
            {
                Area + "expected.json",           // SettingsTests, CarryOverTests and this file
                Area + "constants.json",          // SettingsConstantsTests
                Area + "manifest.json",           // this test
                Area + "two_saves.json", Area + "two_saves.bak.json",
            };
            var cases = (GoldenObject)SettingsTests.Expected["cases"];
            Assert.That(SettingsTests.Expected["game_version"], Is.EqualTo("1.14.1"));
            Assert.That(manifest["pin"], Is.EqualTo(SettingsTests.Expected["pin"]));
            foreach (string name in cases.Keys)
            {
                var c = (GoldenObject)cases[name];
                var phone = (GoldenObject)c["phone"];
                foreach (string userName in phone.Keys)
                {
                    string golden = (string)phone[userName];
                    Assert.That(File.Exists(Path.Combine(GoldenJson.Dir("Save"), golden)), name + ": " + golden + " is there");
                    covered.Add(golden);
                }
                foreach (string written in Writes(c))
                {
                    Assert.That(listed.Has(written.Substring(Area.Length)), "case " + name + ": " + written + " is a golden");
                    covered.Add(written);
                }
            }
            var left = new List<string>();
            foreach (string file in listed.Keys)
            {
                if (!covered.Contains(Area + file))
                    left.Add(file);
            }
            Assert.That(left, Is.Empty, "settings_v12 files no test reads");
            Assert.That(listed.Keys.Count, Is.EqualTo(43));
            Assert.That(Directory.GetFiles(Path.Combine(GoldenJson.Dir("Save"), "settings_v12")).Length, Is.EqualTo(43), "every file listed");
        }

        [Test]
        public void EverySettingsTextGodotWroteReadsAsItsPhoneAndIsWrittenBackByteForByte()
        {
            var cases = (GoldenObject)SettingsTests.Expected["cases"];
            GuardTests.InEachCulture(() =>
            {
                int roundTrips = 0;
                foreach (string name in cases.Keys)
                {
                    var c = (GoldenObject)cases[name];
                    var loaded = (GoldenObject)c["loaded"];
                    foreach (string written in Writes(c))
                    {
                        GameState gs = RoundTripSettings(written);
                        GuardDictTests.AssertTyped(SettingsV13.AsV12(gs.Settings, written, new UTF8Encoding(false).GetString(GoldenBytes(written))), loaded["value"], loaded["types"], written + ": what Godot held when it wrote it");
                        roundTrips++;
                    }
                }
                Assert.That(roundTrips, Is.EqualTo(36), "31 texts Godot wrote, 5 with the unknown keys a port keeps");
                // write_json's two saves (fps 30, then fps 90): the file, and the .bak the second save left.
                Assert.That(RoundTripSettings("settings_v12/two_saves.json").Settings["fps"], Is.EqualTo(90L));
                Assert.That(RoundTripSettings("settings_v12/two_saves.bak.json").Settings["fps"], Is.EqualTo(30L));
            });
        }

        /// The one text Godot wrote that does not read back as written: game.gd's clean_text strips the edges before
        /// it cuts a name to NAME_MAX, so a name cut after a space ends in one ("COLORREDNIGHT "), which the next load
        /// strips, Godot's own load as the port's (a Godot bug, ported as it is). That load holds the name without it;
        /// its save writes that name, signed anew, and from there the text round-trips byte for byte.
        static readonly Dictionary<string, string> NameCutAfterASpace = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "profile/out_of_range.saved.json", "COLORREDNIGHT" },
        };

        [Test]
        public void EveryProfileTextGodotWroteReadsAsWhatTheGameHeldAndIsWrittenBackByteForByte()
        {
            var cases = (GoldenObject)GuardTests.Profiles["cases"];
            GuardTests.InEachCulture(() =>
            {
                int roundTrips = 0;
                foreach (string name in cases.Keys)
                {
                    var c = (GoldenObject)cases[name];
                    List<string> writes = Writes(c);
                    if (writes.Count == 0)
                        continue;
                    // What the game held when it wrote the case's save: its phone loaded (as SettingsTests and
                    // ProfileTests check against what Godot held), then saved (which stamps "created" on a first
                    // save; a read-only profile is not written and holds what it read). Of more than Godot's 50 blocks
                    // (out_of_range) Godot's text holds the first 50.
                    CarryOver.ResetForTests();
                    GameState first = ProfileTests.Loaded(SettingsTests.Phone(c), ProfileTests.TestGuard(null), null);
                    first.SaveProfile();
                    foreach (string written in writes)
                    {
                        GDict held = ProfileTests.AsGodotKeepsIt(first.Profile.Duplicate(true));
                        byte[] text = GoldenBytes(written);
                        if (NameCutAfterASpace.TryGetValue(written, out string stripped))
                        {
                            Assert.That(held["name"], Is.EqualTo(stripped + " "), written + ": a name cut after a space");
                            held["name"] = stripped;
                            byte[] next = RoundTripProfile(text, held, written, false);
                            GDict was = Parsed(text), now = Parsed(next);
                            was["name"] = stripped;
                            was.Erase("_sig");
                            now.Erase("_sig");
                            Assert.That(GV.Equal(now, was), written + ": the next save changes the name and the signature, nothing else");
                            text = next;
                        }
                        RoundTripProfile(text, held, written, true);
                        roundTrips++;
                    }
                }
                Assert.That(roundTrips, Is.EqualTo(14), "12 texts Godot wrote, 2 with unknown keys");
            });
        }

        /// A profile text read on a phone of its own (as profile.json) by the game's load, and saved again: it must
        /// read whole (verified, writable, nothing flagged, quarantined or said) as `held`, every key, value and type
        /// in its order, and (asIs) be written back byte for byte, the file read becoming the .bak. Returns what the
        /// save wrote.
        static byte[] RoundTripProfile(byte[] text, GDict held, string written, bool asIs)
        {
            CarryOver.ResetForTests();
            var files = new MemoryFiles();
            files.Files[ProfilePath] = text;
            var log = new RecordingLog();
            Guard guard = ProfileTests.TestGuard(log);
            GameState gs = ProfileTests.Loaded(files, guard, log);
            Assert.That(gs.ProfileReadOnly, Is.False, written + ": verified, this version: writable");
            Assert.That(guard.Flags, Is.Empty, written + ": nothing flagged");
            Assert.That(GodotJson.Stringify(gs.Profile, "", false), Is.EqualTo(GodotJson.Stringify(held, "", false)),
                written + ": every key, value and type in the order the game held them when it wrote it");
            gs.SaveProfile();
            if (asIs)
                Assert.That(files.Files[ProfilePath], Is.EqualTo(text), written + ": written back byte for byte");
            Assert.That(files.Files[ProfilePath + ".bak"], Is.EqualTo(text), written + ": the file read is the .bak");
            Assert.That(files.Files.Keys, Is.EquivalentTo(new[] { ProfilePath, ProfilePath + ".bak" }), written + ": nothing else");
            Assert.That(gs.Unreadable, Is.Empty, written);
            Assert.That(log.Lines, Is.Empty, written + ": nothing to say");
            return files.Files[ProfilePath];
        }

        static GDict Parsed(byte[] text) => (GDict)GodotJson.ParseString(new UTF8Encoding(false).GetString(text));

        /// A settings text read on a phone of its own (as settings.json) by the game's load, and saved again: it must
        /// read whole (writable, nothing quarantined, nothing to say) and be written back as it was, the file read
        /// becoming the .bak.
        static GameState RoundTripSettings(string written)
        {
            CarryOver.ResetForTests();
            var files = new MemoryFiles();
            byte[] text = GoldenBytes(written);
            files.Files[SettingsPath] = text;
            var log = new RecordingLog();
            var gs = new GameState(files, ProfileTests.Clock(), null, log);
            gs.LoadAll();
            Assert.That(gs.SettingsReadOnly, Is.False, written + ": this version: writable");
            gs.PersistSettings();
            Assert.That(SettingsV13.AsV12(files.Files[SettingsPath], written), Is.EqualTo(text), written + ": written back byte for byte");
            Assert.That(files.Files[SettingsPath + ".bak"], Is.EqualTo(text), written + ": the file read is the .bak");
            Assert.That(files.Files.Keys, Is.EquivalentTo(new[] { SettingsPath, SettingsPath + ".bak" }), written + ": nothing else");
            Assert.That(gs.Unreadable, Is.Empty, written);
            Assert.That(log.Lines, Is.Empty, written + ": nothing to say");
            return gs;
        }

        /// The texts a golden case holds that a game wrote: "saved" (Godot's) and "saved_with_unknown" (the port's,
        /// unknown keys kept), when there.
        static List<string> Writes(GoldenObject c)
        {
            var writes = new List<string>();
            foreach (string key in new[] { "saved", "saved_with_unknown" })
            {
                if (c.Has(key))
                    writes.Add((string)c[key]);
            }
            return writes;
        }

        static byte[] GoldenBytes(string file) => File.ReadAllBytes(Path.Combine(GoldenJson.Dir("Save"), file));
    }
}
