// Data lane: GameState's profile half (autoload/game.gd at the pin 19eeff1: _load_profile, _apply_saved_profile,
// _migrate_profile, _sanitize_profile, save_profile) against the Godot-signed profiles of Goldens/Save/profile/
// (make_save.gd, Godot 4.7.2: 21 phones, what game.gd's _load_profile read from each, what it holds, the text
// save_profile then writes), and THE GUARDS of PLAN 2.5 b, c that replace Godot's keep-only-the-name-and-save: a
// profile that does not read, does not verify or is newer than this build is quarantined (a copy), read-only and never
// written, the in-memory profile showing what could be read; unknown keys are kept and written back, signed.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Core.Rules;

namespace WolfArena.Save.Tests
{
    [Category("Golden")]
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
                    GuardDictTests.AssertTyped(AsGodotKeepsIt(gs.Profile), held["value"], held["types"], name);     // keys in Godot's order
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
                    byte[] wrote = files.Files[Path0];
                    if (name == "out_of_range")         // (63 blocks in that file, which this game keeps: Godot's save has its 50)
                        wrote = SavedAsGodotKeepsIt(wrote);
                    Assert.That(wrote, Is.EqualTo(GoldenBytes(expected)), name + ": the text Godot writes");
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
        public void AFileWithMoreBlocksThanGodotKeepsLosesNone()
        {
            // Goldens/Save/profile/out_of_range.json: 67 entries, 63 players in them, each once. Godot keeps the first 50.
            var c = (GoldenObject)Cases["out_of_range"];
            MemoryFiles files = SettingsTests.Phone(c);
            var file = (GDict)GodotJson.ParseString(files.Text(Path0));
            var players = new List<object>();
            foreach (object e in (List<object>)file["blocked"])
            {
                object id = e is GDict d ? d.Get("id") : e;
                if (SaveTables.IsIdText(id as string) && !players.Contains(id))
                    players.Add(id);
            }
            Assert.That(players.Count, Is.EqualTo(63).And.GreaterThan(GodotBlocks));
            GameState gs = Loaded(files, TestGuard(null), null);
            Assert.That(((List<object>)gs.Profile["blocked"]).ConvertAll(e => ((GDict)e)["id"]), Is.EqualTo(players));
            gs.SaveProfile();
            CarryOver.ResetForTests();
            gs = Loaded(files, TestGuard(null), null);
            Assert.That(((List<object>)gs.Profile["blocked"]).ConvertAll(e => ((GDict)e)["id"]), Is.EqualTo(players), "and after a restart");
        }

        [Test]
        public void MutesHoldAfterARestart_InAFileAnOlderBuildReadsAndKeeps()
        {
            var files = SettingsTests.Phone((GoldenObject)Cases["played"]);
            var clock = Clock();
            var gs = new GameState(files, clock, TestGuard(null), null);
            gs.LoadProfile();
            string before = GodotJson.Stringify(gs.Profile, "", true);
            string loud = Id("loud"), rude = Id("rude"), quiet = Id("quiet");
            gs.Mute(loud, "Loud One");
            clock.UnixTime += 86400;
            gs.Mute(rude);
            gs.Mute(quiet, "QUIET");
            gs.Unmute(quiet);
            string said = "[{\"id\":\"" + loud + "\",\"name\":\"LOUD ONE\",\"t\":1780000000},{\"id\":\"" + rude
                + "\",\"name\":\"\",\"t\":1780086400}]";
            Assert.That(GodotJson.Stringify(gs.Profile["muted"], "", false), Is.EqualTo(said));

            CarryOver.ResetForTests();
            var log = new RecordingLog();
            GameState again = Loaded(files, TestGuard(log), log);
            Assert.That(again.ProfileVerified && !again.ProfileReadOnly, Is.True, "signed with them");
            Assert.That(log.Lines, Is.Empty);
            Assert.That(GodotJson.Stringify(again.Profile["muted"], "", false), Is.EqualTo(said), "who, their name and the day");
            Assert.That(again.IsMuted(loud) && again.IsMuted(rude) && !again.IsMuted(quiet), Is.True);

            // An older build: the profile's version is the one it knows, and "muted" a key it does not know, which it keeps and
            // writes back signed (EveryVerifiedGoldenProfileIsWrittenBackAsGodotWritesItWithItsUnknownKeys). Godot reads such a
            // file too: FromUnityTests, the phone "muted".
            var file = (GDict)GodotJson.ParseString(files.Text(Path0));
            Assert.That(GV.Int(file["profile_version"]), Is.EqualTo(3L).And.EqualTo((long)GameState.PROFILE_VERSION));
            var unknown = new List<string>(file.Keys());
            unknown.RemoveAll(k => k == "_sig" || GameState.DEFAULT_PROFILE.ContainsKey(k));
            Assert.That(unknown, Is.EqualTo(new[] { "muted" }));
            again.Unmute(loud);
            again.Unmute(rude);
            Assert.That(GodotJson.Stringify(again.Profile, "", true), Is.EqualTo(before), "nobody muted any more: the profile as it was");
        }

        [Test]
        public void SavedMutesAreCleanedAsBlocksAre()
        {
            // Valid ids only, each once, at most MAX_MUTED; names cleaned; a bare id is a mute without a name.
            string a = Id("a"), b = Id("b"), c = Id("c");
            GDict p = GameState.DefaultProfile();
            p["muted"] = new List<object> { Dict("id", a, "name", "  loud one! ", "t", 1700000000L), Dict("id", a, "name", "AGAIN"),
                Dict("id", "zz"), Dict("name", "X"), b, 42L, Dict("id", c, "name", 5L, "t", -4L) };
            p["blocked"] = ((List<object>)p["muted"]).ConvertAll(e => e);
            GameState gs = SignedPhone(p);
            Assert.That(GodotJson.Stringify(gs.Profile["muted"], "", false), Is.EqualTo("[{\"id\":\"" + a
                + "\",\"name\":\"LOUD ONE\",\"t\":1700000000},{\"id\":\"" + b + "\",\"name\":\"\",\"t\":0},{\"id\":\"" + c
                + "\",\"name\":\"\",\"t\":0}]"));
            Assert.That(GodotJson.Stringify(gs.Profile["muted"]), Is.EqualTo(GodotJson.Stringify(gs.Profile["blocked"])), "the same rules");

            var many = new List<object>();
            for (int i = 0; i < 205; i++)
                many.Add(Dict("id", Id("m" + GV.Str((long)i)), "name", "", "t", 1L));
            p["muted"] = many;
            gs = SignedPhone(p);
            Assert.That(((List<object>)gs.Profile["muted"]).Count, Is.EqualTo(GameState.MAX_MUTED));

            foreach (object junk in new object[] { "text", 5L, null, new GDict(), new List<object>(), new List<object> { 7L, "zz" } })
            {
                p["muted"] = junk;
                gs = SignedPhone(p);
                Assert.That(gs.ProfileVerified && !gs.Profile.Has("muted"), Is.True, GodotJson.Stringify(junk) + ": nobody is muted");
                Assert.That(gs.IsMuted(a), Is.False);
                gs.Mute(a, "A");
                Assert.That(gs.IsMuted(a), Is.True);
            }
        }

        /// A phone whose profile.json is `p`, signed; read as the game's start reads it.
        static GameState SignedPhone(GDict p)
        {
            CarryOver.ResetForTests();
            var files = new MemoryFiles();
            Assert.That(GameState.WriteJson(files, Path0, TestGuard(null).SignDict(p)), Is.True);
            return Loaded(files, TestGuard(null), null);
        }

        [Test]
        public void AReadOnlyProfileIsNeverWrittenWhateverThePlayerDoes()
        {
            // Every change the game saves at once (a friend, a block, a counted match, DELETE MY DATA's new profile)
            // stays in memory: profile.json is left exactly as Godot wrote it, and the log says so once.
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

        // ------------------------------------------------------------ what leaves the phone (ProfileToShare)

        [Test]
        public void WhatLeavesThePhoneIsGodotsProfileForEveryGoldenPhone()
        {
            // PLAN 2.5b keeps a profile whose signature fails in memory as it reads (the player sees it), but what
            // other players are shown and the game's server is sent (ProfileToShare: Cloud.my_card, my_look) is what
            // game.gd holds: for those six, a new install's profile with only the name kept. Godot then saves it over
            // the file, which stamps created; Unity writes nothing, so created stays 0.
            GuardTests.InEachCulture(() =>
            {
                foreach (string name in Cases.Keys)
                {
                    CarryOver.ResetForTests();
                    var c = (GoldenObject)Cases[name];
                    GameState gs = Loaded(SettingsTests.Phone(c), TestGuard(null), null);
                    bool verified = !Equals(c["verified"], false);
                    Assert.That(gs.ProfileVerified, Is.EqualTo(verified), name + ": verified");
                    GDict shared = gs.ProfileToShare();
                    var godot = (GoldenObject)c["loaded"];
                    if (verified)
                    {
                        Assert.That(shared, Is.SameAs(gs.Profile), name + ": the profile itself");
                        GuardDictTests.AssertTyped(AsGodotKeepsIt(shared), godot["value"], godot["types"], name);
                        continue;
                    }
                    Assert.That((bool)c["godot_saved_over"], name + ": Godot kept only the name");
                    Assert.That(gs.ProfileReadOnly, name);
                    Assert.That(shared["created"], Is.EqualTo(0L), name + ": nothing saved, nothing stamped");
                    GDict stamped = shared.Duplicate(true);
                    stamped["created"] = ClockUnix;                // (what Godot's save over the file stamps)
                    GuardDictTests.AssertTyped(stamped, godot["value"], godot["types"], name + ": game.gd's profile");
                    var held = (GoldenObject)c["loaded_unverified"];
                    GuardDictTests.AssertTyped(gs.Profile, held["value"], held["types"], name + ": the player still sees the file");
                    Assert.That(gs.ProfileToShare(), Is.Not.SameAs(shared), name + ": a new dictionary each call");
                    Assert.That(GameState.LevelOf(shared), Is.EqualTo(1), name);
                }
            });
        }

        [Test]
        public void AProfileThatDidNotVerifyNeverLeavesThePhone()
        {
            // An edited profile (or one from another phone, or in the port a bug): its numbers stay on the phone
            // whatever the player does next, even what is played since (it cannot be told apart from what did not
            // verify); the name, a free choice, goes out as it is. A new install's profile (DELETE MY DATA) holds
            // nothing of the file: it goes out again.
            var files = new MemoryFiles();
            Guard guard = TestGuard(null);
            GameState gs = Loaded(files, guard, null);                // a first run: writable and verified
            Assert.That(gs.ProfileVerified, Is.True);
            Assert.That(gs.ProfileToShare(), Is.SameAs(gs.Profile));
            GDict signed = guard.SignDict(Dict("name", "Old Timer", "matches", 12L, "wins", 5L, "kills", 30L, "xp", 2400L,
                "name_set", true, "profile_version", 3L));
            var raw = (GDict)GodotJson.ParseString(GodotJson.Stringify(signed));
            Assert.That(gs.ApplySavedProfile(raw), Is.True);
            Assert.That(gs.ProfileVerified, Is.True, "a profile that verifies goes out");
            Assert.That(gs.ProfileToShare(), Is.SameAs(gs.Profile));
            Assert.That(GameState.LevelOf(gs.ProfileToShare()), Is.EqualTo(gs.Level()));

            raw["xp"] = 999999.0;                                     // an edited save
            raw["wins"] = 12.0;
            raw["friends"] = Dict(Id("friend"), Dict("name", "PAL"));
            Assert.That(gs.ApplySavedProfile(raw), Is.False);
            Assert.That(gs.ProfileVerified, Is.False);
            Assert.That(gs.Profile["xp"], Is.EqualTo(999999L), "the player sees what the file holds");
            Assert.That(gs.Level(), Is.GreaterThan(1));
            GDict godot = GameState.DefaultProfile();                 // _apply_saved_profile: only the name is kept
            godot["name"] = "OLD TIMER";
            Assert.That(GodotJson.Stringify(gs.ProfileToShare(), "", false), Is.EqualTo(GodotJson.Stringify(godot, "", false)));
            Assert.That(GameState.LevelOf(gs.ProfileToShare()), Is.EqualTo(1));

            gs.CountMatch("lonewolf");
            gs.RecordMatch(Dict("won", true, "kills", 3L, "xp", 150L, "mode_id", "lonewolf", "enemy", "RIVAL",
                "enemy_id", Id("rival"), "score_player", 5L, "score_bot", 2L));
            gs.AddFriend(Id("buddy"), "BUDDY");
            gs.Profile["name"] = "NEW NAME";                          // (the name panel sets it)
            GDict shared = gs.ProfileToShare();
            godot["name"] = "NEW NAME";
            Assert.That(GodotJson.Stringify(shared, "", false), Is.EqualTo(GodotJson.Stringify(godot, "", false)),
                "the new name and nothing else");
            shared["xp"] = 5L;
            Assert.That(gs.Profile["xp"], Is.Not.EqualTo(5L), "a copy: changing it changes nothing");

            gs.Profile = GameState.DefaultProfile();                  // DELETE MY DATA: a new install's profile
            Assert.That(gs.ProfileVerified, Is.True);
            Assert.That(gs.ProfileToShare(), Is.SameAs(gs.Profile));
            Assert.That(gs.ProfileReadOnly, Is.True, "until AfterDeleteMyData finds the file gone");
            Assert.That(GameState.LevelOf(null), Is.EqualTo(1));
        }

        // ------------------------------------------------------------ DELETE MY DATA (AfterDeleteMyData)

        [Test]
        public void DeleteMyDataLeavesNoCopyAndTheNewProfileIsSavedAsOnAFirstRun()
        {
            // settings_account.gd: forget_everything (a new install's profile), then erase_files, which the ui lane's
            // port follows with CarryOver.EraseCopies and GameState.AfterDeleteMyData. For each read-only golden
            // phone: no copy is left, no line is shown, and the guest login's save writes the new profile as on a
            // first run.
            foreach (string name in ReadOnlyCases.Keys)
            {
                CarryOver.ResetForTests();
                MemoryFiles files = SettingsTests.Phone((GoldenObject)Cases[name]);
                GameState gs = Loaded(files, TestGuard(null), null);
                Assert.That(files.Files.ContainsKey(Copy), name + ": quarantined");
                Assert.That(gs.Unreadable, Is.Not.Empty, name);

                gs.Profile = GameState.DefaultProfile();               // forget_everything
                CarryOverTests.GodotEraseFiles(files);
                Assert.That(files.Files.ContainsKey(Copy), name + ": erase_files' rule alone keeps the copy");
                Assert.That(CarryOver.EraseCopies(files), Is.EqualTo(1), name);
                gs.AfterDeleteMyData();

                Assert.That(files.Files, Is.Empty, name + ": nothing of the profile is left");
                Assert.That(gs.Unreadable, Is.Empty, name + ": no line about a file that is gone");
                Assert.That(gs.ProfileReadOnly, Is.False, name);
                files.Ops.Clear();
                gs.SaveProfile();                                      // the guest login's
                Assert.That(files.Files[Path0], Is.EqualTo(GoldenBytes("profile/default.saved.json")), name);
                Assert.That(files.Ops, Is.EqualTo(new[] { "write " + Tmp, "rename " + Tmp + " " + Path0 }), name);
            }
        }

        [Test]
        public void AfterDeleteMyDataKeepsTheProfileReadOnlyWhileAnythingOfItIsLeft()
        {
            // [the golden phone, what goes wrong, whether forget_everything ran]
            foreach (string[] t in new[] {
                new[] { "broken", "profile.json is not removed", "reset" },
                new[] { "broken_with_bak", "profile.json.bak is not removed", "reset" },
                new[] { "tampered", "exists throws", "reset" },
                new[] { "tampered", "the profile that did not verify is still in memory", "" } })
            {
                string what = t[0] + ", " + t[1];
                CarryOver.ResetForTests();
                MemoryFiles files = SettingsTests.Phone((GoldenObject)Cases[t[0]]);
                var log = new RecordingLog();
                GameState gs = Loaded(files, TestGuard(log), log);
                if (t[2] == "reset")
                    gs.Profile = GameState.DefaultProfile();
                if (t[1] == "profile.json is not removed")
                    files.FailRemove.Add(Path0);
                if (t[1] == "profile.json.bak is not removed")
                    files.FailRemove.Add(Bak);
                CarryOverTests.GodotEraseFiles(files);
                CarryOver.EraseCopies(files);
                if (t[1] == "exists throws")
                    files.Throws = (op, path) => op == "exists";
                Assert.DoesNotThrow(() => gs.AfterDeleteMyData(), what);
                files.Throws = null;
                Assert.That(gs.ProfileReadOnly, Is.True, what);
                SortedDictionary<string, byte[]> before = files.Snapshot();
                files.Ops.Clear();
                gs.SaveProfile();
                Assert.That(files.Ops, Is.Empty, what + ": nothing written");
                Assert.That(files.Files.Keys, Is.EquivalentTo(before.Keys), what);
            }

            // Without a Guard nothing is ever signed: the profile stays read-only (and SaveProfile writes nothing).
            var none = new GameState(new MemoryFiles(), Clock(), null, null);
            none.LoadProfile();
            none.AfterDeleteMyData();
            Assert.That(none.ProfileReadOnly, Is.True);
        }

        [Test]
        public void AMissingFileIsAFirstRunWhoseFirstSaveStampsCreated()
        {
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
            Services.Reset();
            try
            {
                MemoryFiles files = SettingsTests.Phone((GoldenObject)Cases["tampered"]);
                // (a test build's, as RegisterData makes it there; a release build's: SaveSecretTests)
                var gs = new GameState(files, Clock(), TestGuard(null)) { ReleaseBuild = false };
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

        /// game.gd MAX_BLOCKED (Goldens/Save/game_constants.json): the blocks a Godot profile holds at most.
        internal static int GodotBlocks => (int)(long)((GoldenObject)((GoldenObject)((GoldenObject)GoldenJson.Load("Save",
            "game_constants.json"))["constants"])["MAX_BLOCKED"])["value"];

        /// A profile of this game as the Godot game keeps it: the first of its blocks, as many as Godot keeps (this game keeps
        /// GameState.MAX_BLOCKED), and not the key only this game has ("muted"). Any other profile is itself.
        internal static GDict AsGodotKeepsIt(GDict profile)
        {
            GDict kept = profile.Duplicate();
            kept.Erase("muted");
            if (kept.Get("blocked") is List<object> all && all.Count > GodotBlocks)
                kept["blocked"] = all.GetRange(0, GodotBlocks);
            return kept;
        }

        /// The bytes of a saved profile with only what the Godot game keeps of it, signed and written again.
        static byte[] SavedAsGodotKeepsIt(byte[] saved)
        {
            GDict check = TestGuard(null).VerifyDict((GDict)GodotJson.ParseString(new UTF8Encoding(false).GetString(saved)));
            Assert.That(check["ok"], Is.EqualTo(true), "the save verifies");
            var files = new MemoryFiles();
            Assert.That(GameState.WriteJson(files, Path0, TestGuard(null).SignDict(AsGodotKeepsIt((GDict)check["data"]))), Is.True);
            return files.Files[Path0];
        }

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
