// Data lane: GameState's profile half (autoload/game.gd at the pin 19eeff1: _load_profile, _apply_saved_profile,
// _migrate_profile, _sanitize_profile, save_profile) against the Godot-signed profiles of Goldens/Save/profile/
// (make_save.gd, Godot 4.7.2: 21 phones, what game.gd's _load_profile read from each, what it holds, the text
// save_profile then writes), and THE GUARDS of PLAN 2.5 b, c that replace Godot's keep-only-the-name-and-save: a
// profile that does not read, does not verify or is newer than this build is quarantined (a copy), read-only and never
// written, the in-memory profile showing what could be read; unknown keys are kept and written back, signed. These need
// the foundation lane's GDict, GV, GodotJson and GStr (Runtime.NeedProfile), not its GMath: the profile clamps without
// it. LoadAll, which loads the settings first, waits for GMath (Runtime.Need).
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Save.Tests
{
    public class ProfileTests
    {
        const string Path0 = "user://profile.json";
        const string Bak = "user://profile.json.bak";
        const string Tmp = "user://profile.json.tmp";
        const string Copy = "user://profile.json.unreadable-1780000000500";
        const string NotSaved = "print: [LoneWolf] profile not saved: profile.json is read-only in this version";
        const long ClockUnix = 1780000000;      // profile/expected.json clock_unix: int() of Clock()'s time

        /// The golden phones whose profile Unity keeps read-only (PLAN 2.5 b, c) and why (the line Unreadable shows
        /// after "profile.json: "; one ending in "(line " is the start of the JSON parser's words): Godot saved over
        /// the six whose signature fails (keeping only the name), started fresh over the three it could not read, read
        /// profile.json.bak past a broken profile.json, and v4 is newer than this build.
        static readonly Dictionary<string, string> ReadOnlyCases = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "tampered", "has a signature that does not match" },
            { "unsigned", "is not signed" },
            { "sig_number", "has a malformed signature" },
            { "sig_empty", "has a malformed signature" },
            { "sig_array", "has a malformed signature" },
            { "other_device", "has a signature that does not match" },
            { "v4", "profile_version 4 is newer than this game's 3" },
            { "broken", "is not JSON (line " },
            { "broken_with_bak", "is not JSON (line " },
            { "not_object", "is not a JSON object" },
            { "empty", "is not JSON (line " },
        };

        static GoldenObject Cases => (GoldenObject)GuardTests.Profiles["cases"];

        [SetUp]
        public void Forget() => CarryOver.ResetForTests();

        [TearDown]
        public void ForgetAgain() => CarryOver.ResetForTests();

        [Test]
        public void EveryGoldenProfileLoadsAsTheCarryOverRulesSay()
        {
            Runtime.NeedProfile();
            Assert.That(Cases.Keys.Count, Is.EqualTo(21));
            GuardTests.InEachCulture(() =>
            {
                foreach (string name in Cases.Keys)
                {
                    CarryOver.ResetForTests();
                    var c = (GoldenObject)Cases[name];
                    MemoryFiles files = SettingsTests.Phone(c);
                    SortedDictionary<string, byte[]> before = files.Snapshot();
                    var log = new RecordingLog();
                    Guard guard = TestGuard(log);
                    GameState gs = Loaded(files, guard, log);

                    // In memory: what game.gd holds, but for a signature that fails what the file holds (game.gd keeps
                    // only the name and saves over the file: not in the migration window).
                    var held = (GoldenObject)(c.Has("loaded_unverified") ? c["loaded_unverified"] : c["loaded"]);
                    GuardDictTests.AssertTyped(gs.Profile, held["value"], held["types"], name);     // keys in Godot's order
                    Assert.That(guard.Flags, Is.EqualTo(c["flags"]), name + ": Guard.flags as Godot's");
                    bool readOnly = ReadOnlyCases.TryGetValue(name, out string why);
                    Assert.That(gs.ProfileReadOnly, Is.EqualTo(readOnly), name + ": read-only");
                    if (Equals(c["verified"], false) || (bool)c["godot_saved_over"])
                        Assert.That(readOnly, name + ": Godot wrote over this file, so Unity keeps it read-only");
                    if (!readOnly)
                    {
                        Assert.That(files.Ops, Is.Empty, name + ": a load writes nothing");
                        Assert.That(gs.Unreadable, Is.Empty, name);
                        Assert.That(log.Lines, Is.Empty, name);
                        continue;
                    }
                    // The quarantine: one byte-for-byte copy of profile.json (the file Godot would have written over),
                    // the line the UI shows, the log lines; the original is only read.
                    Assert.That(files.Files.Keys, Is.EquivalentTo(Plus(before.Keys, Copy)), name + ": nothing but the copy");
                    Assert.That(files.Files[Copy], Is.EqualTo(before[Path0]), name + ": the copy is profile.json's bytes");
                    foreach (KeyValuePair<string, byte[]> e in before)
                        Assert.That(files.Files[e.Key], Is.EqualTo(e.Value), name + ": " + e.Key + " is as it was");
                    Assert.That(gs.Unreadable.Count, Is.EqualTo(1), name);
                    bool exact = !why.EndsWith("(line ", StringComparison.Ordinal);
                    if (exact)
                        Assert.That(gs.Unreadable[0], Is.EqualTo("profile.json: " + why), name);
                    else
                        Assert.That(gs.Unreadable[0], Does.StartWith("profile.json: " + why), name);
                    string said = "print: [LoneWolf] unreadable " + gs.Unreadable[0].Replace("profile.json: ", "profile.json ");
                    var lines = new List<string> {
                        said, "warn: [CarryOver] profile.json is kept as it was; its copy: profile.json.unreadable-1780000000500" };
                    if (Equals(c["verified"], false))
                        lines.AddRange(new[] { "warn: [Guard] integrity check failed: save", "print: [LoneWolf] integrity flag: save" });
                    Assert.That(log.Lines, Is.EqualTo(lines), name + ": the log");
                }
            });
        }

        [Test]
        public void EveryVerifiedGoldenProfileIsWrittenBackAsGodotWritesItWithItsUnknownKeys()
        {
            Runtime.NeedProfile();
            GuardTests.InEachCulture(() =>
            {
                int written = 0;
                foreach (string name in Cases.Keys)
                {
                    if (ReadOnlyCases.ContainsKey(name))
                        continue;
                    CarryOver.ResetForTests();
                    var c = (GoldenObject)Cases[name];
                    MemoryFiles files = SettingsTests.Phone(c);
                    var log = new RecordingLog();
                    GameState gs = Loaded(files, TestGuard(log), log);
                    SortedDictionary<string, byte[]> before = files.Snapshot();
                    long created = GV.Int(gs.Profile["created"]);

                    gs.SaveProfile();

                    // The golden "saved" is game.gd's save_profile text; Unity writes the file's unknown keys back too.
                    string expected = (string)(c.Has("saved_with_unknown") ? c["saved_with_unknown"] : c["saved"]);
                    Assert.That(files.Files[Path0], Is.EqualTo(GoldenBytes(expected)), name + ": the text Godot writes");
                    if (before.ContainsKey(Path0))
                    {
                        Assert.That(files.Files[Bak], Is.EqualTo(before[Path0]), name + ": the old file is the .bak");
                        Assert.That(files.Ops, Is.EqualTo(new[] { "write " + Tmp, "rename " + Path0 + " " + Bak, "rename " + Tmp + " " + Path0 }), name);
                    }
                    else
                    {
                        Assert.That(files.Files[Bak], Is.EqualTo(before[Bak]), name + ": the first save leaves the .bak");
                        Assert.That(files.Ops, Is.EqualTo(new[] { "write " + Tmp, "rename " + Tmp + " " + Path0 }), name);
                    }
                    Assert.That(files.Files.ContainsKey(Tmp), Is.False, name);
                    Assert.That(gs.Profile["created"], Is.EqualTo(created > 0 ? created : ClockUnix),
                        name + ": only the first save stamps created");
                    Assert.That(log.Lines, Is.Empty, name);
                    written++;
                }
                Assert.That(written, Is.EqualTo(10));
            });
        }

        [Test]
        public void AReadOnlyProfileIsNeverWrittenWhateverThePlayerDoes()
        {
            // Every change the game saves at once (a friend, a block, a counted match, DELETE MY DATA's new profile)
            // stays in memory: profile.json is left exactly as Godot wrote it, and the log says so once.
            Runtime.NeedProfile();
            foreach (string name in ReadOnlyCases.Keys)
            {
                CarryOver.ResetForTests();
                MemoryFiles files = SettingsTests.Phone((GoldenObject)Cases[name]);
                var log = new RecordingLog();
                GameState gs = Loaded(files, TestGuard(log), log);
                SortedDictionary<string, byte[]> loaded = files.Snapshot();
                files.Ops.Clear();
                long matches = GV.Int(gs.Profile["matches"]);
                string friend = Id("friend"), foe = Id("foe");

                gs.SaveProfile();
                gs.AddFriend(friend, "BUDDY");
                gs.Block(foe, "FOE");
                gs.CountMatch("lonewolf");
                gs.RecordMatch(Dict("won", true, "kills", 2L, "xp", 50L, "mode_id", "lonewolf", "enemy", "RIVAL",
                    "enemy_id", Id("rival"), "score_player", 5L, "score_bot", 1L));
                Assert.That(gs.IsFriend(friend) && gs.IsBlocked(foe), name + ": the changes are in memory");
                Assert.That(gs.Profile["matches"], Is.EqualTo(matches + 1), name);
                gs.Unblock(foe);
                gs.RemoveFriend(friend);
                gs.Profile = GameState.DefaultProfile();          // DELETE MY DATA: a new install's profile
                gs.SaveProfile();

                Assert.That(gs.ProfileReadOnly, Is.True, name);
                Assert.That(files.Ops, Is.Empty, name + ": nothing was even tried");
                Assert.That(files.Files.Keys, Is.EquivalentTo(loaded.Keys), name);
                foreach (KeyValuePair<string, byte[]> e in loaded)
                    Assert.That(files.Files[e.Key], Is.EqualTo(e.Value), name + ": " + e.Key + " is as it was");
                Assert.That(log.Lines.FindAll(l => l == NotSaved).Count, Is.EqualTo(1), name + ": said once");
                Assert.That(gs.Profile["created"], Is.EqualTo(0L), name + ": nothing stamped, nothing saved");
            }
        }

        [Test]
        public void ALoadThatStopsHalfWayLeavesTheProfileReadOnly()
        {
            // Fail closed: a GameState that has not loaded the profile, or whose load stopped half way (here a log
            // that throws on the quarantine line, then a Guard whose log throws on the "save" flag), never writes it.
            Runtime.NeedProfile();
            var played = (GoldenObject)Cases["played"];
            MemoryFiles files = SettingsTests.Phone(played);
            SortedDictionary<string, byte[]> before = files.Snapshot();
            var gs = new GameState(files, Clock(), TestGuard(null), null);
            Assert.That(gs.ProfileReadOnly, Is.True, "not loaded yet");
            Assert.That(GV.Equal(gs.Profile, GameState.DefaultProfile()), "the default profile until the load");
            gs.SaveProfile();
            gs.AddFriend(Id("friend"), "BUDDY");
            gs.CountMatch();
            Assert.That(files.Ops, Is.Empty, "never loaded: nothing written");

            var tampered = (GoldenObject)Cases["tampered"];
            files = SettingsTests.Phone(tampered);
            before = files.Snapshot();
            gs = new GameState(files, Clock(), TestGuard(null), new ThrowingLog("[LoneWolf] unreadable"));
            Assert.Throws<InvalidOperationException>(() => gs.LoadProfile());
            Assert.That(gs.ProfileReadOnly, Is.True, "stopped at the quarantine line");
            Assert.That(files.Files[Copy], Is.EqualTo(before[Path0]), "the copy was made before the log line");
            gs.SaveProfile();
            gs.CountMatch();
            Assert.That(files.Files.Keys, Is.EquivalentTo(Plus(before.Keys, Copy)), "nothing but the copy");
            Assert.That(files.Files[Path0], Is.EqualTo(before[Path0]));

            CarryOver.ResetForTests();
            files = SettingsTests.Phone(tampered);
            gs = new GameState(files, Clock(), TestGuard(new ThrowingLog("[Guard]")), new RecordingLog());
            Assert.Throws<InvalidOperationException>(() => gs.LoadProfile());
            Assert.That(gs.ProfileReadOnly, Is.True, "stopped at the flag");
            Assert.That(gs.Unreadable, Is.EqualTo(new[] { "profile.json: has a signature that does not match" }),
                "quarantined before the profile was taken in");
            gs.SaveProfile();
            Assert.That(files.Files.Keys, Is.EquivalentTo(Plus(before.Keys, Copy)), "nothing but the copy");
            Assert.That(files.Files[Path0], Is.EqualTo(before[Path0]));
        }

        [Test]
        public void TheGuardsHoldWhenTheStoreThrows()
        {
            // IFileStore's contract says null or false; a store that throws all the same must still leave the profile
            // read-only and profile.json as it was.
            Runtime.NeedProfile();
            // [the golden phone, the store call that throws: op, the path it starts with]
            foreach (string[] t in new[] {
                new[] { "tampered", "write", Path0 + ".unreadable-" },  // the quarantine copy cannot be written
                new[] { "v4", "write", Path0 + ".unreadable-" },
                new[] { "played", "read", Path0 },                       // the file itself cannot be read
                new[] { "played", "exists", Path0 } })                   // nor be looked for: maybe there, maybe not
            {
                string where = t[0] + ", " + t[1] + " " + t[2] + " throws";
                CarryOver.ResetForTests();
                MemoryFiles files = SettingsTests.Phone((GoldenObject)Cases[t[0]]);
                SortedDictionary<string, byte[]> before = files.Snapshot();
                files.Throws = (op, path) => op == t[1] && path.StartsWith(t[2], StringComparison.Ordinal);
                var log = new RecordingLog();
                var gs = new GameState(files, Clock(), TestGuard(log), log);

                Assert.DoesNotThrow(() => gs.LoadProfile(), where);
                Assert.That(gs.ProfileReadOnly, Is.True, where);
                Assert.That(gs.Unreadable, Is.Not.Empty, where + ": the error the UI shows");
                Assert.That(log.Lines.FindAll(l => l.StartsWith("error: [CarryOver] profile.json", StringComparison.Ordinal)), Is.Not.Empty,
                    where + ": the error line");
                files.Throws = null;                                     // (the phone has room again: still nothing written)
                gs.CountMatch();
                gs.SaveProfile();
                foreach (KeyValuePair<string, byte[]> e in before)
                    Assert.That(files.Files[e.Key], Is.EqualTo(e.Value), where + ": " + e.Key + " is as it was");
                foreach (string f in files.Files.Keys)
                    Assert.That(before.ContainsKey(f) || f.StartsWith(Path0 + ".unreadable-", StringComparison.Ordinal), where + ": " + f + " written");
                Assert.That(files.Ops.FindAll(o => !o.StartsWith("write " + Path0 + ".unreadable-", StringComparison.Ordinal)), Is.Empty,
                    where + ": nothing but a copy was even tried");
            }
        }

        [Test]
        public void TheVersionGateReadsTheWholePartAndANumberPastALongsRangeAsNewer()
        {
            Runtime.NeedProfile();
            // [profile_version as signed, the line Unreadable shows (null: read and written as usual)]
            foreach (object[] t in new[] {
                new object[] { 3L, null },
                new object[] { 4L, "profile.json: profile_version 4 is newer than this game's 3" },
                new object[] { 1e20, "profile.json: profile_version 1E+20 is newer than this game's 3" },
                new object[] { 3.99, null },             // int(): 3
                new object[] { -1e20, null },
                new object[] { "9", null },              // not a number: version 1 (migrated as one)
                new object[] { true, null } })
            {
                string where = "profile_version " + GV.Str(t[0]);
                CarryOver.ResetForTests();
                var files = new MemoryFiles();
                byte[] text = SignedFile(Dict("name", "versioned", "xp", 700L, "name_set", true, "profile_version", t[0]));
                files.Files[Path0] = text;
                var log = new RecordingLog();
                GameState gs = Loaded(files, TestGuard(log), log);
                bool newer = t[1] != null;

                Assert.That(gs.ProfileReadOnly, Is.EqualTo(newer), where);
                Assert.That(gs.Unreadable, Is.EqualTo(newer ? new[] { (string)t[1] } : new string[0]), where);
                Assert.That(gs.Profile["name"], Is.EqualTo("VERSIONED"), where + ": what could be read is there");
                Assert.That(gs.Profile["xp"], Is.EqualTo(700L), where);
                Assert.That(gs.Profile["profile_version"], Is.EqualTo(3L), where);
                gs.SaveProfile();
                if (newer)
                {
                    Assert.That(files.Files.Keys, Is.EquivalentTo(new[] { Path0, Copy }), where + ": nothing written");
                    Assert.That(files.Files[Path0], Is.EqualTo(text), where);
                }
                else
                {
                    Assert.That(files.Files.Keys, Is.EquivalentTo(new[] { Path0, Bak }), where + ": written as usual");
                    Assert.That(files.Text(Path0), Does.Contain("\t\"profile_version\": 3,\n"), where);
                }
            }
        }

        [Test]
        public void TheUnknownKeysAreKeptSignedAndWrittenBackButNeverInTheProfile()
        {
            Runtime.NeedProfile();
            var c = (GoldenObject)Cases["unknown_key"];
            var unknown = (GoldenObject)((GoldenObject)c["unknown_keys"])["value"];
            Assert.That(unknown.Keys, Is.EqualTo(new[] { "future_key", "zz_flag" }));
            MemoryFiles files = SettingsTests.Phone(c);
            Guard guard = TestGuard(null);
            GameState gs = Loaded(files, guard, null);
            foreach (string k in unknown.Keys)
                Assert.That(gs.Profile.Has(k), Is.False, k + " is not a profile key (Godot's profile has no such key)");
            gs.RecordMatch(Dict("won", true, "kills", 1L, "mode_id", "training", "enemy", "BOT"));

            // A second start reads them back, and its save writes them again: signed with the rest.
            CarryOver.ResetForTests();
            GameState again = Loaded(files, guard, null);
            Assert.That(again.ProfileReadOnly, Is.False);
            Assert.That(GodotJson.Stringify(again.Profile, "", false), Is.EqualTo(GodotJson.Stringify(gs.Profile, "", false)));
            again.SaveProfile();
            var parsed = (GDict)GodotJson.ParseString(files.Text(Path0));
            GDict check = guard.VerifyDict(parsed);
            Assert.That(check["ok"], Is.EqualTo(true), "the file verifies: the unknown keys are signed with the rest");
            var data = (GDict)check["data"];
            foreach (string k in unknown.Keys)
                Assert.That(GV.Equal(data[k], GuardDictTests.ToGodot(unknown[k])), k + " kept exactly");

            // DELETE MY DATA's new profile has none (a new install has none).
            again.Profile = GameState.DefaultProfile();
            again.SaveProfile();
            Assert.That(files.Files[Path0], Is.EqualTo(GoldenBytes("profile/default.saved.json")));
        }

        [Test]
        public void ANewerProfileThatDoesNotVerifyIsCopiedOnceAndNamesBothReasons()
        {
            Runtime.NeedProfile();
            var files = new MemoryFiles();
            GDict signed = TestGuard(null).SignDict(Dict("name", "future", "xp", 900L, "profile_version", 4L));
            signed["xp"] = 901L;                                     // edited after signing
            byte[] text = new UTF8Encoding(false).GetBytes(GodotJson.Stringify(signed, "\t"));
            files.Files[Path0] = text;
            var log = new RecordingLog();
            Guard guard = TestGuard(log);
            GameState gs = Loaded(files, guard, log);
            Assert.That(gs.ProfileReadOnly, Is.True);
            Assert.That(gs.Unreadable, Is.EqualTo(new[] {
                "profile.json: profile_version 4 is newer than this game's 3", "profile.json: has a signature that does not match" }));
            Assert.That(files.Files.Keys, Is.EquivalentTo(new[] { Path0, Copy }), "one copy for both");
            Assert.That(files.Files[Copy], Is.EqualTo(text));
            Assert.That(guard.Flags, Is.EqualTo(new[] { "save" }));
            Assert.That(gs.Profile["name"], Is.EqualTo("FUTURE"), "what could be read is there");
            Assert.That(gs.Profile["xp"], Is.EqualTo(901L));
            gs.SaveProfile();
            Assert.That(files.Files[Path0], Is.EqualTo(text), "never written");
        }

        [Test]
        public void ApplySavedProfileTakesInWhatVerifiesAndNeverSignsWhatDoesNot()
        {
            // _apply_saved_profile (run_tests.gd and menus_unit.gd call it: STEP 1f ports their cases): a profile that
            // verifies is migrated, merged and sanitized; one that does not is flagged and taken in as it reads (PLAN
            // 2.5b: nothing is reset; Godot keeps only its name), and from then on the profile is read-only, so this
            // build never signs what did not verify.
            Runtime.NeedProfile();
            var files = new MemoryFiles();
            Guard guard = TestGuard(null);
            GameState gs = Loaded(files, guard, null);                // a first run: writable
            GDict signed = guard.SignDict(Dict("name", "Old Timer", "matches", 12L, "wins", 5L, "xp", 2400L, "name_set", true));
            var raw = (GDict)GodotJson.ParseString(GodotJson.Stringify(signed));
            Assert.That(gs.ApplySavedProfile(raw), Is.True);
            Assert.That(gs.Profile["name"], Is.EqualTo("OLD TIMER"));
            Assert.That(gs.Profile["guest_ok"], Is.EqualTo(true), "version 1: a chosen name skips the guest login");
            Assert.That(GodotJson.Stringify(((GDict)gs.Profile["modes"])["training"], "", false),
                Is.EqualTo("{\"matches\":12,\"wins\":5,\"kills\":0}"), "version 1: the totals are TRAINING GROUND's numbers");
            Assert.That(guard.Flags, Is.Empty);
            Assert.That(gs.ProfileReadOnly, Is.False);

            raw["xp"] = 999999.0;                                     // an edited save
            Assert.That(gs.ApplySavedProfile(raw), Is.False);
            Assert.That(gs.Profile["xp"], Is.EqualTo(999999L), "taken in as it reads");
            Assert.That(guard.Flags, Is.EqualTo(new[] { "save" }));
            Assert.That(gs.ProfileReadOnly, Is.True, "never signed by this build");
            gs.SaveProfile();
            Assert.That(files.Files.ContainsKey(Path0), Is.False);
            Assert.Throws<InvalidOperationException>(() => new GameState(files, Clock(), null, null).ApplySavedProfile(raw),
                "nothing to verify with");
        }

        [Test]
        public void AMissingFileIsAFirstRunWhoseFirstSaveStampsCreated()
        {
            Runtime.NeedProfile();
            var files = new MemoryFiles();
            var log = new RecordingLog();
            var clock = Clock();
            var gs = new GameState(files, clock, TestGuard(log), log);
            gs.LoadProfile();
            var defaults = (GoldenObject)((GoldenObject)((GoldenObject)GoldenJson.Load("Save", "game_constants.json"))["constants"])["DEFAULT_PROFILE"];
            GuardDictTests.AssertTyped(gs.Profile, defaults["value"], defaults["types"], "first run");
            Assert.That(gs.ProfileReadOnly, Is.False);
            Assert.That(files.Ops, Is.Empty);
            Assert.That(log.Lines, Is.Empty);
            Assert.That(gs.Unreadable, Is.Empty);

            gs.SaveProfile();
            Assert.That(gs.Profile["created"], Is.EqualTo(ClockUnix));
            Assert.That(files.Files[Path0], Is.EqualTo(GoldenBytes("profile/default.saved.json")), "the default profile as Godot's first save writes it");
            Assert.That(files.Ops, Is.EqualTo(new[] { "write " + Tmp, "rename " + Tmp + " " + Path0 }));

            clock.UnixTime += 3600;                       // later saves keep the first save's time
            gs.SaveProfile();
            Assert.That(gs.Profile["created"], Is.EqualTo(ClockUnix));
            Assert.That(files.Files[Path0], Is.EqualTo(GoldenBytes("profile/default.saved.json")));
            Assert.That(files.Files[Bak], Is.EqualTo(GoldenBytes("profile/default.saved.json")));

            // An empty object is no profile either (Godot's first run: it holds nothing to lose).
            files = new MemoryFiles();
            files.Files[Path0] = Encoding.UTF8.GetBytes("{}");
            gs = Loaded(files, TestGuard(null), null);
            Assert.That(gs.ProfileReadOnly, Is.False);
            Assert.That(gs.Unreadable, Is.Empty);
            Assert.That(GV.Equal(gs.Profile, GameState.DefaultProfile()));
        }

        [Test]
        public void AGameStateWithoutAGuardNeverTouchesTheProfile()
        {
            // Without a Guard nothing can be verified or signed: the default profile, read-only, no file read or
            // written, nothing logged (the settings tests and tools make such a GameState).
            Runtime.NeedProfile();
            MemoryFiles files = SettingsTests.Phone((GoldenObject)Cases["played"]);
            SortedDictionary<string, byte[]> before = files.Snapshot();
            var log = new RecordingLog();
            var gs = new GameState(files, Clock(), null, log);
            gs.LoadProfile();
            Assert.That(GV.Equal(gs.Profile, GameState.DefaultProfile()));
            Assert.That(gs.ProfileReadOnly, Is.True);
            gs.SaveProfile();
            gs.CountMatch();
            gs.AddFriend(Id("friend"), "BUDDY");
            Assert.That(files.Ops, Is.Empty);
            Assert.That(files.Files.Keys, Is.EquivalentTo(before.Keys));
            Assert.That(log.Lines, Is.Empty);
            Assert.That(gs.Unreadable, Is.Empty);
        }

        [Test]
        public void AProfileLoadsBackExactlyAsItWasSaved()
        {
            Runtime.NeedProfile();
            GuardTests.InEachCulture(() =>
            {
                CarryOver.ResetForTests();
                MemoryFiles files = SettingsTests.Phone((GoldenObject)Cases["floats"]);
                Guard guard = TestGuard(null);
                GameState gs = Loaded(files, guard, null);
                gs.CountMatch("duo");                    // (the game counts a fight when it starts, records it at its end)
                gs.RecordMatch(Dict("won", true, "kills", 4L, "xp", 125L, "mode_id", "duo", "enemy", "rival", "enemy_id", Id("rival"),
                    "score_player", 5L, "score_bot", 3L, "damage", 912.5, "headshots", 2L, "shots", 30L, "hits", 12L, "time", 241.9,
                    "team", true, "team_size", 2L, "bots", 2L, "with", "buddy"));
                gs.Block(Id("foe"), "foe");
                gs.AddFriend(Id("friend"), "Buddy");
                byte[] saved = files.Files[Path0];

                CarryOver.ResetForTests();
                GameState again = Loaded(files, guard, null);
                Assert.That(again.ProfileReadOnly, Is.False);
                Assert.That(GodotJson.Stringify(again.Profile, "", false), Is.EqualTo(GodotJson.Stringify(gs.Profile, "", false)),
                    "every key, value and type in the same order");
                again.SaveProfile();
                Assert.That(files.Files[Path0], Is.EqualTo(saved), "written back byte for byte");
            });
        }

        [Test]
        public void TheGamesGameStateLogsTheProfileLinesToTheLogRegisteredAfterIt()
        {
            Runtime.NeedProfile();
            Services.Reset();
            try
            {
                MemoryFiles files = SettingsTests.Phone((GoldenObject)Cases["tampered"]);
                var gs = new GameState(files, Clock(), TestGuard(null));
                var log = new RecordingLog();
                Services.Register<ILog>(log);
                gs.LoadProfile();
                gs.SaveProfile();
                Assert.That(log.Lines[0], Is.EqualTo("print: [LoneWolf] unreadable profile.json has a signature that does not match"));
                Assert.That(log.Lines, Does.Contain(NotSaved));
            }
            finally
            {
                Services.Reset();
            }
        }

        [Test]
        public void LoadAllLoadsTheProfileAfterTheSettings()
        {
            // game.gd _ready: the settings (and AUTO graphics' first run), then the profile, then apply_settings().
            Runtime.Need();
            var files = SettingsTests.Phone((GoldenObject)((GoldenObject)SettingsTests.Expected["cases"])["broken"]);
            MemoryFiles profile = SettingsTests.Phone((GoldenObject)Cases["tampered"]);
            foreach (KeyValuePair<string, byte[]> e in profile.Files)
                files.Files[e.Key] = e.Value;
            var log = new RecordingLog();
            var gs = new GameState(files, Clock(), TestGuard(log), log);
            var order = new List<string>();
            gs.StartAutoGraphicsHook = () => order.Add("auto graphics, profile read-only: " + gs.ProfileReadOnly + ", " + gs.Unreadable.Count);
            gs.ApplySettingsHook = () => order.Add("apply, unreadable: " + gs.Unreadable.Count);
            gs.LoadAll();
            Assert.That(gs.Unreadable.Count, Is.EqualTo(2));
            Assert.That(gs.Unreadable[0], Does.StartWith("settings.json: is not JSON (line "));
            Assert.That(gs.Unreadable[1], Is.EqualTo("profile.json: has a signature that does not match"));
            Assert.That(order, Is.EqualTo(new[] { "auto graphics, profile read-only: True, 1", "apply, unreadable: 2" }));
            Assert.That(gs.Profile["name"], Is.EqualTo("NIGHT HOWLER"));
            Assert.That(gs.ProfileReadOnly && gs.SettingsReadOnly);
        }

        // ------------------------------------------------------------ helpers

        internal static Guard TestGuard(ILog log) => new Guard(GuardTests.TestId, "dev", null, null, log);

        internal static GameState Loaded(MemoryFiles files, Guard guard, ILog log)
        {
            var gs = new GameState(files, Clock(), guard, log);
            gs.LoadProfile();
            return gs;
        }

        internal static FakeClock Clock() => new FakeClock { UnixTime = 1780000000.5 };

        /// A player id as make_save.gd makes them: the first 32 characters of the seed's SHA-256 (hex).
        internal static string Id(string seed) => GStr.Left(GStr.Sha256Text(seed), 32);

        internal static GDict Dict(params object[] keysAndValues)
        {
            var d = new GDict();
            for (int i = 0; i < keysAndValues.Length; i += 2)
                d[(string)keysAndValues[i]] = keysAndValues[i + 1];
            return d;
        }

        /// data signed with the test key and written as write_json writes a save.
        static byte[] SignedFile(GDict data) =>
            new UTF8Encoding(false).GetBytes(GodotJson.Stringify(TestGuard(null).SignDict(data), "\t"));

        static byte[] GoldenBytes(string file) => File.ReadAllBytes(Path.Combine(GoldenJson.Dir("Save"), file));

        static List<string> Plus(IEnumerable<string> keys, string more)
        {
            var l = new List<string>(keys);
            l.Add(more);
            return l;
        }
    }
}
