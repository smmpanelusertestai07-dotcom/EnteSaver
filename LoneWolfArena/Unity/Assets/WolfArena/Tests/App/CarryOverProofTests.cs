// Data lane, STEP 3a (PLAN 2.5, the carry-over proof): THE LEDGER of the twelve kinds of files the Godot game keeps in
// user://: the eleven of Goldens/Save/user_files.json (make_user_files.gd, Godot 4.7.2 at the pin 19eeff1: each file's
// path as the game's own code gives it on a phone, and every "user://" text of its code, so a file the game starts to
// keep at a later pin fails the maker and this ledger) and the safe saves' companions (<save>.bak / <save>.tmp, game.gd
// write_json and read_json). For each: the lane that ports its reader (the relay, social, server and hud lanes own
// theirs: this ledger tracks them and never writes them), the C# reader, the tests that hold that reader to files the
// Godot game wrote (Godot-made goldens: each golden named with the Godot script under Goldens/ that made it), and the
// tests that hold it to PLAN 2.5b's quarantine (a file that does not read is copied to <name>.unreadable-<ms>, logged,
// shown and kept read-only, never written over; match_resume.bin is 2.5b's one exception: the copy first, then
// cloud.gd's own handling).
// A file is PROVEN when its reader is in this build (and not a contract stub) and every test the ledger names for it
// is in this build and runs (a test, neither [Ignore] nor [Explicit]), with every golden it names and that golden's
// maker. EveryFileHasACSharpReaderTestedAgainstAGodotGoldenAndAQuarantineTest fails for every file that is not, but
// for one whose lane has not merged its reader into this build yet: that one WAITS (an Ignore that names the lane, its
// step and the reader), so the lanes' merges keep their gates. THE PROOF ITSELF is the same test with
// LW_CARRY_OVER_PROOF=1 in the environment (uwrun passes it to the Editor): then a file that waits fails too, so it
// fails while any of the twelve is not proven; for the integrator's parity check (PLAN 10.2) and the switch-over:
//     LW_CARRY_OVER_PROOF=1 uwrun test <worktree> playmode WolfArena.App.Tests.CarryOverProofTests
// (no gate sets it, as LW_LIVE_STATUS; an [Explicit] test would not do: uwrun's filter is a regular expression, and
// one that matches an explicit test's name runs it). A lane that merges a reader whose row names no tests yet fails
// the gate until its row names them: the lane, or the integrator in the merge, fills it in.
// That test and the stub check run in the Editor only (they read every test assembly, and the Editor-only ones
// are in no player). EachOfTheTwelveIsQuarantinedOnThePhonesStore...: the quarantine itself, which every lane's reader
// calls (CarryOver.Quarantine), holds for all twelve on the phone's own store (FileStore), with its snapshot.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Save;

namespace WolfArena.App.Tests
{
    public class CarryOverProofTests
    {
        const string Pin = "19eeff1";
        const string Companions = "<save>.bak / <save>.tmp";
        static readonly string[] Lanes = { "data", "hud", "social", "relay", "server" };

        /// One kind of file the Godot game keeps in user://, and what proves that the Unity game reads it as Godot
        /// does and never destroys it (PLAN 2.5).
        public sealed class Proof
        {
            /// The user:// path on a phone (user_files.json "path"), or Companions.
            public string File;
            /// The Godot script and the constant or static function that holds the path (user_files.json "from").
            public string From;
            /// The lane that ports its reader, and that lane's step (its task file).
            public string Lane, Step;
            /// The Godot function that reads it.
            public string Godot;
            /// The C# reader: "<namespace>.<type>.<member>" in the game's code (a method or a property).
            public string Reader;
            /// The tests that hold the reader to the Godot-made goldens: "<namespace>.<class>.<method>".
            public string[] GoldenTests = new string[0];
            /// Those goldens ("<area>/<file>" under Goldens/) and the Godot script that made them ("<area>/make_x.gd").
            public string[] Goldens = new string[0];
            public string Maker;
            /// The tests that hold it to PLAN 2.5b's quarantine.
            public string[] QuarantineTests = new string[0];

            public override string ToString() => File;
        }

        /// THE LEDGER, in PLAN 2.5's order (user_files.json's), the companions last.
        public static readonly Proof[] Ledger =
        {
            new Proof
            {
                File = "user://settings.json", From = "autoload/game.gd SETTINGS_PATH", Lane = "data", Step = "STEP 1d",
                Godot = "game.gd _ready: _apply_saved_settings(_load_json(SETTINGS_PATH))",
                Reader = "WolfArena.Save.GameState.LoadSettings",
                GoldenTests = new[]
                {
                    "WolfArena.Save.Tests.SettingsTests.EveryGoldenSettingsFileLoadsAsGodotReadsIt",
                    "WolfArena.Save.Tests.GoldenRoundTripTests.EverySettingsTextGodotWroteReadsAsItsPhoneAndIsWrittenBackByteForByte",
                },
                // (settings v12, game.gd 1.14: make_settings_v12.gd on make_save.gd's phones and its own) [sp-release]
                Goldens = new[] { "Save/settings_v12/expected.json", "Save/settings_v12/changed.json" }, Maker = "Save/make_settings_v12.gd",
                QuarantineTests = new[] { "WolfArena.Save.Tests.SettingsTests.ASettingsFileThatDoesNotReadIsQuarantinedReadOnlyAndNeverWritten" },
            },
            new Proof
            {
                File = "user://profile.json", From = "autoload/game.gd PROFILE_PATH", Lane = "data", Step = "STEP 1e",
                Godot = "game.gd _load_profile", Reader = "WolfArena.Save.GameState.LoadProfile",
                GoldenTests = new[]
                {
                    "WolfArena.Save.Tests.ProfileTests.EveryGoldenProfileLoadsAsTheCarryOverRulesSay",
                    "WolfArena.Save.Tests.GuardDictTests.AGodotSignedProfileVerifiesInCSharpAndCSharpSignsItTheSame",
                    "WolfArena.Save.Tests.GoldenRoundTripTests.EveryProfileTextGodotWroteReadsAsWhatTheGameHeldAndIsWrittenBackByteForByte",
                },
                Goldens = new[] { "Save/profile/expected.json", "Save/profile/default.json" }, Maker = "Save/make_save.gd",
                // The read-only phones' copies and lines (11 of them: a profile that does not read, does not verify or
                // is newer), then every change the player makes left in memory.
                QuarantineTests = new[]
                {
                    "WolfArena.Save.Tests.ProfileTests.EveryGoldenProfileLoadsAsTheCarryOverRulesSay",
                    "WolfArena.Save.Tests.ProfileTests.AReadOnlyProfileIsNeverWrittenWhateverThePlayerDoes",
                },
            },
            new Proof
            {
                // GameState.HudLayout is the contract member the hud lane fills with its HudLayout (hud_layout.gd); its
                // phones are Godot-made (Goldens/Save/hud by make_save.gd, Goldens/Hud by make_hud.gd: the 42 saved
                // files of hud_layout_migrations.json and the two editor saves of from_godot/ are the second test's).
                File = "user://hud_layout.json", From = "autoload/game.gd HUD_PATH", Lane = "hud", Step = "STEP 2a",
                Godot = "game.gd _ready: hud_layout = _load_json(HUD_PATH), read by hud_layout.gd",
                Reader = "WolfArena.Save.GameState.HudLayout",
                GoldenTests = new[]
                {
                    "WolfArena.Save.Tests.HudLayoutFileTests.EveryGoldenHudLayoutFileLoadsAsGodotReadsItAndIsSavedAsGodotSavesIt",
                    "WolfArena.Save.Tests.HudLayoutFileTests.EverySavedFileGodotKnowsIsReadAsGodotReadsItOrKeptReadOnly",
                },
                Goldens = new[] { "Save/hud/expected.json", "Save/hud/edited.json" }, Maker = "Save/make_save.gd",
                QuarantineTests = new[]
                {
                    "WolfArena.Save.Tests.HudLayoutFileTests.AHudLayoutFileThatDoesNotReadIsQuarantinedReadOnlyAndNeverWritten",
                    "WolfArena.Save.Tests.HudLayoutFileTests.ANewerHudLayoutIsReadOnlyAndKeptAsItIs",
                },
            },
            new Proof
            {
                File = "user://chat.json", From = "scripts/net_chat.gd CHAT_PATH", Lane = "social", Step = "STEP 1d",
                Godot = "net_chat.gd _load", Reader = "WolfArena.Net.Protocol.NetChat.Load",
                GoldenTests = new[] { "WolfArena.Net.Protocol.Tests.Social.NetChatTests.WhatGodotReadsFromEachChatFile" },
                Goldens = new[] { "Social/net_chat.txt" }, Maker = "Social/make_social.gd",
                QuarantineTests = new[] { "WolfArena.Net.Protocol.Tests.Social.NetChatFileTests.AChatJsonThatDoesNotReadIsQuarantinedAndKeptReadOnly" },
            },
            new Proof
            {
                File = "user://net_identity.key", From = "scripts/cloud.gd _key_path()", Lane = "relay", Step = "STEP 2b",
                Godot = "cloud.gd _begin_identity: CryptoKey.load(_key_path())",
                Reader = "WolfArena.Net.Protocol.Cloud.BeginIdentity",
                GoldenTests = new[]
                {
                    "WolfArena.Net.Protocol.Tests.Relay.CloudIdentityTests.AGodotKeyFileGivesGodotsPlayerIdAndSignsAsGodot",
                    "WolfArena.Net.Protocol.Tests.Relay.CloudIdentityTests.EveryKeyFileGodotLoadsGivesItsIdAndEveryOtherIsQuarantinedAndKept",
                },
                Goldens = new[] { "Crypto/key1_saved_file.txt", "Crypto/crypto_cases.txt" }, Maker = "Crypto/make_crypto.gd",
                QuarantineTests = new[]
                {
                    "WolfArena.Net.Protocol.Tests.Relay.CloudIdentityTests.AKeyFileThatDoesNotLoadIsQuarantinedOnceAndNoKeyIsEverMadeOverIt",
                    "WolfArena.Net.Protocol.Tests.Relay.CloudIdentityTests.EveryKeyFileGodotLoadsGivesItsIdAndEveryOtherIsQuarantinedAndKept",
                },
            },
            new Proof
            {
                // PLAN 2.5b's one exception: a session file that does not read is copied first, then cloud.gd deletes it.
                File = "user://match_resume.bin", From = "scripts/cloud.gd resume_path()", Lane = "relay", Step = "STEP 3a",
                Godot = "cloud.gd load_resume", Reader = "WolfArena.Net.Protocol.Cloud.LoadResume",
                GoldenTests = new[] { "WolfArena.Net.Protocol.Tests.Relay.CloudSessionFileTests.GodotsSessionFilesReadAsLoadResumeReadsThemAndTheRestIsQuarantinedThenGoes" },
                Goldens = new[] { "Relay/session_file.txt" }, Maker = "Relay/make_session_file.gd",
                QuarantineTests = new[] { "WolfArena.Net.Protocol.Tests.Relay.CloudSessionFileTests.GodotsSessionFilesReadAsLoadResumeReadsThemAndTheRestIsQuarantinedThenGoes" },
            },
            new Proof
            {
                File = "user://server_recovery.json", From = "scripts/server_api.gd RECOVERY_PATH", Lane = "server", Step = "STEP 2a",
                Godot = "server_api.gd kept_recovery", Reader = "WolfArena.Server.ServerApi.KeptRecovery",
                GoldenTests = new[] { "WolfArena.Server.Tests.ServerAccountGoldenTests.KeptRecoveryReadsEveryFileAsGodot" },
                Goldens = new[] { "Server/account.json" }, Maker = "Server/make_account.gd",
                QuarantineTests = new[] { "WolfArena.Server.Tests.ServerCarryOverTests.AnUnreadableRecoveryFileIsQuarantinedOnceAndKeptAsItWas" },
            },
            new Proof
            {
                File = "user://server_bonus.json", From = "scripts/server_api.gd BONUS_PATH", Lane = "server", Step = "STEP 2a",
                Godot = "server_api.gd bonus_seen", Reader = "WolfArena.Server.ServerApi.BonusSeen",
                GoldenTests = new[] { "WolfArena.Server.Tests.ServerAccountGoldenTests.BonusSeenReadsEveryFileAsGodot" },
                Goldens = new[] { "Server/account.json" }, Maker = "Server/make_account.gd",
                QuarantineTests = new[] { "WolfArena.Server.Tests.ServerCarryOverTests.AnUnreadableBonusFileIsNeverWrittenOver" },
            },
            new Proof
            {
                File = "user://server_last_order.json", From = "scripts/server_api.gd ORDER_PATH", Lane = "server", Step = "STEP 2b",
                Godot = "server_api.gd kept_orders", Reader = "WolfArena.Server.ServerApi.KeptOrders",
                GoldenTests = new[] { "WolfArena.Server.Tests.ServerShopGoldenTests.KeptOrdersReadsEveryFileAsGodot" },
                Goldens = new[] { "Server/shop.json" }, Maker = "Server/make_shop.gd",
                QuarantineTests = new[] { "WolfArena.Server.Tests.ServerShopCarryOverTests.AnUnreadableOrdersFileIsQuarantinedOnceAndKeptAsItWas" },
            },
            new Proof
            {
                // DeviceRestore's run (the server lane's STEP 3b): Godot's own settled and _write_state wrote the file and
                // its .bak (make_restore.gd "files"), with an earlier build's file beside them.
                File = "user://restore_state.json", From = "scripts/device_restore.gd STATE_PATH", Lane = "server", Step = "STEP 3b",
                Godot = "device_restore.gd _state_for: read_json(state_path)", Reader = "WolfArena.Server.DeviceRestore.StateFor",
                GoldenTests = new[] { "WolfArena.Server.Tests.RestoreRunTests.TheStateFileReadsAndWritesAsGodots" },
                Goldens = new[]
                {
                    "Server/restore.json", "Server/files/restore_state.json", "Server/files/restore_state.json.bak", "Server/files/restore_state_old.json",
                },
                Maker = "Server/make_restore.gd",
                QuarantineTests = new[]
                {
                    "WolfArena.Server.Tests.RestoreRunTests.AnUnreadableStateFileIsKeptAsItIs",
                    "WolfArena.Server.Tests.RestoreRunTests.AStateFileThatDoesNotReadIsQuarantinedOnceAndItsBakIsReadAsGodotReadsIt",
                },
            },
            new Proof
            {
                // Godot's own forget with no answer from the server wrote the file and its .bak (make_restore.gd "files"),
                // with an earlier build's file, a mixed one and another path's beside them.
                File = "user://restore_forget.owed", From = "scripts/device_restore.gd OWED_PATH", Lane = "server", Step = "STEP 3b",
                Godot = "device_restore.gd read_owed", Reader = "WolfArena.Server.DeviceRestore.ReadOwed",
                GoldenTests = new[] { "WolfArena.Server.Tests.RestoreRunTests.TheForgetsFileReadsAndWritesAsGodots" },
                Goldens = new[]
                {
                    "Server/restore.json", "Server/files/restore_forget.owed", "Server/files/restore_forget.owed.bak",
                    "Server/files/restore_forget_old.owed", "Server/files/restore_forget_mixed.owed", "Server/files/restore_forget_other.owed",
                },
                Maker = "Server/make_restore.gd",
                QuarantineTests = new[]
                {
                    "WolfArena.Server.Tests.RestoreRunTests.AnUnreadableForgetsFileIsKeptAsItIs",
                    "WolfArena.Server.Tests.RestoreRunTests.AForgetsFileThatDoesNotReadIsQuarantinedOnceAndTheForgetsOfItsBakAreStillOwed",
                },
            },
            new Proof
            {
                // read_json reads <save>.bak when the save is missing or does not read as a JSON object; write_json writes
                // <save>.tmp, checks it whole, then turns the old save into <save>.bak. Godot never reads a .tmp (a write
                // cut short left it; the next save writes it again): SettingsTests' and ProfileTests' write steps.
                File = Companions, From = "autoload/game.gd write_json, read_json", Lane = "data", Step = "STEP 1d",
                Godot = "game.gd read_json: the save, else <save>.bak", Reader = "WolfArena.Save.CarryOver.ReadJson",
                GoldenTests = new[]
                {
                    // The phones bak_only and broken_with_bak: what read_json read from the .bak, and wrote after it.
                    "WolfArena.Save.Tests.SettingsTests.EveryGoldenSettingsFileLoadsAsGodotReadsIt",
                    "WolfArena.Save.Tests.ProfileTests.EveryGoldenProfileLoadsAsTheCarryOverRulesSay",
                    // two_saves.bak.json: the .bak that write_json's second save left, read back.
                    "WolfArena.Save.Tests.GoldenRoundTripTests.EverySettingsTextGodotWroteReadsAsItsPhoneAndIsWrittenBackByteForByte",
                },
                Goldens = new[]
                {
                    "Save/settings/bak_only.bak.json", "Save/settings/broken_with_bak.bak.json", "Save/settings_v12/two_saves.bak.json",
                    "Save/profile/bak_only.bak.json", "Save/profile/broken_with_bak.bak.json",
                },
                Maker = "Save/make_save.gd",
                QuarantineTests = new[] { "WolfArena.Save.Tests.CarryOverTests.ReadJsonTakesTheFileOrItsBakAsGodotsReadJsonAndQuarantinesWhatDoesNotRead" },
            },
        };

        static IEnumerable<string> Files()
        {
            foreach (Proof p in Ledger)
                yield return p.File;
        }

        static void EditorOnly()
        {
            if (!Application.isEditor)
                Assert.Ignore("the Editor only: it reads every test assembly, and the Editor-only ones are in no player");
        }

        [Test]
        public void TheLedgerHoldsTheTwelveFilesOfPlan25AsTheGodotGameNamesThem()
        {
            var golden = (GDict)PlatformTestKit.Golden("Save", "user_files.json");
            Assert.That(golden["pin"], Is.EqualTo(Pin), "made at the pin (make it again when the pin moves)");
            Assert.That(golden["godot"], Is.EqualTo("4.7.2-stable"));

            // The eleven files, in the same order, each as the Godot game names it.
            var files = (List<object>)golden["files"];
            Assert.That(Ledger.Length, Is.EqualTo(12), "the twelve kinds of PLAN 2.5: eleven files and their companions");
            Assert.That(files.Count, Is.EqualTo(11));
            var texts = new HashSet<string>(StringComparer.Ordinal) { "user://" };
            for (int i = 0; i < files.Count; i++)
            {
                var f = (GDict)files[i];
                Assert.That(Ledger[i].File, Is.EqualTo(f["path"]), "file " + (i + 1).ToString(CultureInfo.InvariantCulture));
                Assert.That(Ledger[i].From, Is.EqualTo(f["from"]), Ledger[i].File);
                texts.Add((string)f["text"]);
            }
            Assert.That(Ledger[11].File, Is.EqualTo(Companions), "the twelfth: the safe saves' .bak and .tmp");

            // Every user:// text of the game's code is one of them (or user:// itself, the root that CLEAR CACHE and
            // DELETE MY DATA walk): the game keeps no other file there.
            var inCode = (GDict)golden["texts"];
            foreach (KeyValuePair<string, object> t in inCode)
                Assert.That(texts.Contains(t.Key), t.Key + " (" + string.Join(", ", ((List<object>)t.Value).ConvertAll(o => (string)o)) + ") is a file of the ledger");
            Assert.That(inCode.Count, Is.EqualTo(12), "eleven files and the root");

            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (Proof p in Ledger)
            {
                Assert.That(seen.Add(p.File), Is.True, p.File + " once");
                Assert.That(Array.IndexOf(Lanes, p.Lane), Is.GreaterThanOrEqualTo(0), p.File + ": a lane of the port");
                Assert.That(p.Step, Does.StartWith("STEP "), p.File);
                Assert.That(p.Reader, Does.StartWith("WolfArena."), p.File);
                Assert.That(p.GoldenTests.Length == 0, Is.EqualTo(p.QuarantineTests.Length == 0), p.File + ": both kinds of tests named, or neither yet");
                Assert.That(p.Goldens.Length == 0, Is.EqualTo(p.GoldenTests.Length == 0), p.File + ": golden tests come with their goldens");
                if (p.Lane == "data")
                    Assert.That(p.GoldenTests, Is.Not.Empty, p.File + ": the data lane's own are named");
            }
        }

        /// The proof's switch: with LW_CARRY_OVER_PROOF=1 a file that waits for its lane fails (PLAN 10.2).
        static bool ProofMode => Environment.GetEnvironmentVariable("LW_CARRY_OVER_PROOF") == "1";

        [TestCaseSource(nameof(Files))]
        public void EveryFileHasACSharpReaderTestedAgainstAGodotGoldenAndAQuarantineTest(string file)
        {
            EditorOnly();
            Proof p = Array.Find(Ledger, e => e.File == file);
            List<string> problems = Check(p, out string waits);
            Assert.That(problems, Is.Empty, file + " (the " + p.Lane + " lane's, " + p.Step + ") is not proven");
            if (waits == null)
                return;
            if (ProofMode)
                Assert.Fail(file + " is not proven: it " + waits);
            Assert.Ignore(waits + "; LW_CARRY_OVER_PROOF=1 fails it (the parity check)");
        }

        const string Why = "does not read (the test's)";

        [Test]
        public void EachOfTheTwelveIsQuarantinedOnThePhonesStoreByteForByteOnceAndTheSnapshotStaysAsItWas()
        {
            // PLAN 2.5b's quarantine itself (CarryOver.Quarantine, which every lane's reader calls) on the phone's own
            // store, which took the snapshot first (FileStore.OpenForGame), for every file of the ledger and a .bak and
            // a .tmp, on two starts of the app: each gets one byte-for-byte copy <name>.unreadable-<ms> beside it (the
            // second start finds it and makes none), its [LoneWolf] line on each start, the line the game shows, and
            // the file and the snapshot stay exactly as the Godot game left them.
            var paths = new List<string>();
            foreach (Proof p in Ledger)
            {
                if (p.File != Companions)
                    paths.Add(p.File);
            }
            paths.Add("user://settings.json.bak");
            paths.Add("user://profile.json.tmp");
            Assert.That(paths.Count, Is.EqualTo(13));
            string dir = PlatformTestKit.NewFolder();
            CarryOver.ResetForTests();
            try
            {
                foreach (string path in paths)
                    PlatformTestKit.Put(dir, path.Substring(FileStore.USER.Length), Damaged(path));
                SortedDictionary<string, byte[]> phone = PlatformTestKit.Files(dir);
                Assert.That(phone.Count, Is.EqualTo(13));
                var log = new TestLines();
                var clock = new StillClock { UnixTime = 1780000000.125 };
                const string Copy = CarryOver.COPY_MARK + "1780000000125";
                var unreadable = new List<string>();
                for (int start = 1; start <= 2; start++, clock.UnixTime += 60)
                {
                    CarryOver.ResetForTests();             // (a start of the app: a new run)
                    FileStore store = FileStore.OpenForGame(dir, 1001, clock, log);
                    Assert.That(store.ClosedWhy, Is.Null, "start " + start.ToString(CultureInfo.InvariantCulture));
                    foreach (string path in paths)
                    {
                        Assert.That(CarryOver.Quarantine(store, clock, log, path, Why), Is.EqualTo(path + Copy),
                            path + " on start " + start.ToString(CultureInfo.InvariantCulture) + ": its one copy");
                        unreadable.Add("print: [LoneWolf] unreadable " + path.Substring(FileStore.USER.Length) + " " + Why);
                    }
                }
                Assert.That(log.Lines.FindAll(l => l.StartsWith("print: [LoneWolf] unreadable ", StringComparison.Ordinal)), Is.EqualTo(unreadable));
                Assert.That(log.Lines.FindAll(l => l.StartsWith("error: ", StringComparison.Ordinal)), Is.Empty, "every copy was made");
                Assert.That(CarryOver.Lines(), Is.EqualTo(paths.ConvertAll(p => p.Substring(FileStore.USER.Length) + ": " + Why)),
                    "the second start's lines, which the game shows");

                // The files as they were, one copy of each beside it, the snapshot's copies and its marker: nothing else.
                var want = new SortedDictionary<string, byte[]>(StringComparer.Ordinal);
                foreach (KeyValuePair<string, byte[]> f in phone)
                {
                    want[f.Key] = f.Value;
                    want[f.Key + Copy] = f.Value;
                    want[FileStore.SNAPSHOT_PREFIX + "1001/" + f.Key] = f.Value;
                }
                want[FileStore.SNAPSHOT_MARKER] = null;
                SortedDictionary<string, byte[]> now = PlatformTestKit.Files(dir);
                Assert.That(new List<string>(now.Keys), Is.EqualTo(new List<string>(want.Keys)));
                foreach (KeyValuePair<string, byte[]> f in want)
                {
                    if (f.Value != null)
                        Assert.That(now[f.Key], Is.EqualTo(f.Value), f.Key + ", byte for byte");
                }
            }
            finally
            {
                CarryOver.ResetForTests();
                PlatformTestKit.RemoveFolder(dir);
            }
        }

        /// What a file that does not read may hold: a save a crash cut short (with a carriage return a copy made as
        /// text would change), a profile with a byte order mark and a name that is not ASCII, the session file's
        /// binary bytes (NULs, bytes that are no UTF-8) and a .tmp a write left empty.
        static byte[] Damaged(string path)
        {
            if (path.EndsWith(".bin", StringComparison.Ordinal))
                return new byte[] { 0x00, 0xFF, 0xFE, 0x0D, 0x0A, 0x80, 0xC3, 0x00 };
            if (path.EndsWith(".tmp", StringComparison.Ordinal))
                return new byte[0];
            if (path == "user://profile.json")
                return Encoding.UTF8.GetBytes("\uFEFF{\n\t\"name\": \"\u00C9LAN\",\n\t\"_sig\": \"9f");
            return Encoding.UTF8.GetBytes("{\r\n\t\"" + path.Substring(FileStore.USER.Length) + "\": 1");
        }

        [Test]
        public void TheStubCheckKnowsAContractStub()
        {
            EditorOnly();               // (a player built with IL2CPP keeps no method bodies to read)
            MethodInfo Own(string name) => typeof(CarryOverProofTests).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static);
            Assert.That(IsStub(Own(nameof(SampleStub))), Is.True, "=> throw new NotImplementedException()");
            Assert.That(IsStub(Own(nameof(SampleStubWithWords))), Is.True, "{ throw new NotImplementedException(\"...\"); }");
            Assert.That(IsStub(typeof(CarryOverProofTests).GetProperty(nameof(SampleStubProperty), BindingFlags.NonPublic | BindingFlags.Static).GetGetMethod(true)),
                Is.True, "a property's getter");
            Assert.That(IsStub(Own(nameof(SampleOtherThrow))), Is.False, "another exception");
            Assert.That(IsStub(Own(nameof(SampleReader))), Is.False, "a method that does something");
            Assert.That(IsStub(Own(nameof(SampleStubThenMore))), Is.False, "a throw that is not all of it");
        }

        static object SampleStub() => throw new NotImplementedException();
        static object SampleStubWithWords() { throw new NotImplementedException("the hud lane fills it"); }
        static object SampleStubProperty => throw new NotImplementedException();
        static object SampleOtherThrow() => throw new InvalidOperationException();
        static object SampleReader() => new GDict();
        static object SampleStubThenMore(bool b)
        {
            if (b)
                throw new NotImplementedException();
            return null;
        }

        // ------------------------------------------------------------ the checks

        /// What keeps the file from being proven in this build ([] = proven, or waiting); waits = why it waits for its
        /// lane (null: it does not): another lane's reader not in this build yet (missing or still the contract stub),
        /// with none of the tests the ledger names for it.
        static List<string> Check(Proof p, out string waits)
        {
            waits = null;
            var problems = new List<string>();
            string reader = ReaderState(p.Reader);
            var tests = new List<string>(p.GoldenTests);
            tests.AddRange(p.QuarantineTests);
            var testsIn = tests.FindAll(t => TestMethod(t, out _) != null);
            if (reader != null)
            {
                if (p.Lane == "data")
                    problems.Add("the reader " + p.Reader + " " + reader);
                else if (testsIn.Count > 0)
                    problems.Add("its tests are in this build (" + string.Join(", ", testsIn) + ") but its reader " + p.Reader + " " + reader
                        + ": the ledger's reader is out of date");
                else
                    waits = "waits for the " + p.Lane + " lane (" + p.Step + "): " + p.File + "'s reader " + p.Reader + " " + reader
                        + " (Godot: " + p.Godot + ")";
                return problems;
            }
            if (p.GoldenTests.Length == 0)
                problems.Add("its reader " + p.Reader + " is in this build: name its golden tests (and their goldens) in the ledger");
            if (p.QuarantineTests.Length == 0)
                problems.Add("its reader " + p.Reader + " is in this build: name its quarantine tests in the ledger");
            foreach (string t in tests)
            {
                if (TestMethod(t, out string why) == null)
                    problems.Add(t + " " + why);
            }
            string root = GoldensRoot();
            foreach (string g in p.Goldens)
            {
                var info = new FileInfo(Path.Combine(root, g));
                if (!info.Exists || info.Length == 0)
                    problems.Add("the golden Goldens/" + g + " is not there");
                else if (!g.StartsWith(Area(p.Maker), StringComparison.Ordinal))
                    problems.Add("the golden Goldens/" + g + " is not in its maker's folder (Goldens/" + Area(p.Maker) + ")");
            }
            if (p.Goldens.Length > 0)
            {
                string maker = Path.Combine(root, p.Maker ?? "");
                if (p.Maker == null || !File.Exists(maker) || !p.Maker.EndsWith(".gd", StringComparison.Ordinal))
                    problems.Add("the goldens' maker Goldens/" + p.Maker + " is not there");
                else if (!FirstLine(maker).Equals("extends SceneTree", StringComparison.Ordinal))
                    problems.Add("Goldens/" + p.Maker + " is no Godot script that a headless Godot runs (extends SceneTree)");
            }
            return problems;
        }

        /// "<area>/" of "<area>/make_x.gd".
        static string Area(string maker)
        {
            int slash = (maker ?? "").IndexOf('/');
            return slash < 0 ? "?" : maker.Substring(0, slash + 1);
        }

        static string FirstLine(string path)
        {
            foreach (string line in File.ReadAllLines(path, new UTF8Encoding(false, true)))
            {
                if (line.Trim().Length > 0)
                    return line.Trim();
            }
            return "";
        }

        /// Goldens/ (LoneWolfArena/Unity/Goldens): the first folder up from the working folder (the project folder in
        /// Unity) that has it.
        static string GoldensRoot()
        {
            for (var d = new DirectoryInfo(Directory.GetCurrentDirectory()); d != null; d = d.Parent)
            {
                string g = Path.Combine(d.FullName, "Goldens");
                if (Directory.Exists(g))
                    return g;
            }
            throw new DirectoryNotFoundException("no Goldens/ above the working folder");
        }

        /// null when the reader is in this build (a member of that name in the game's code that is not a contract
        /// stub, overloads counted together); else why not.
        static string ReaderState(string fullName)
        {
            int dot = fullName.LastIndexOf('.');
            Type type = FindType(fullName.Substring(0, dot), tests: false);
            if (type == null)
                return "is not in this build (no type " + fullName.Substring(0, dot) + ")";
            bool stub = false;
            foreach (MemberInfo m in type.GetMember(fullName.Substring(dot + 1),
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static))
            {
                MethodBase code = m is PropertyInfo prop ? prop.GetGetMethod(true) : m as MethodBase;
                if (code == null)
                    continue;                                   // (a field or an event reads no file)
                if (!IsStub(code))
                    return null;
                stub = true;
            }
            return stub ? "is still the contract stub (NotImplementedException)" : "is not in this build";
        }

        /// The test "<namespace>.<class>.<method>" when it is in this build and runs: a test of NUnit or of Unity's
        /// test framework, neither it nor its class [Ignore]d or [Explicit]; else null and why.
        static MethodInfo TestMethod(string fullName, out string why)
        {
            int dot = fullName.LastIndexOf('.');
            Type type = FindType(fullName.Substring(0, dot), tests: true);
            string name = fullName.Substring(dot + 1);
            MethodInfo[] named = type == null ? new MethodInfo[0]
                : Array.FindAll(type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static), m => m.Name == name);
            if (named.Length == 0)
            {
                why = "is not in this build";
                return null;
            }
            MethodInfo method = Array.Find(named, IsTest);     // (of overloads, the one that is a test)
            if (method == null)
            {
                why = "is no test";
                return null;
            }
            for (MemberInfo at = method; at != null; at = at.DeclaringType)
            {
                foreach (object a in at.GetCustomAttributes(true))
                {
                    if (a is IgnoreAttribute || a is ExplicitAttribute)
                    {
                        why = "does not run (" + a.GetType().Name.Replace("Attribute", "") + " on " + at.Name + ")";
                        return null;
                    }
                }
            }
            why = null;
            return method;
        }

        /// A test of NUnit or of Unity's test framework.
        static bool IsTest(MethodInfo method)
        {
            foreach (object a in method.GetCustomAttributes(true))
            {
                string n = a.GetType().Name;
                if (n == "TestAttribute" || n == "TestCaseAttribute" || n == "TestCaseSourceAttribute" || n == "TheoryAttribute"
                    || n == "UnityTestAttribute")
                    return true;
            }
            return false;
        }

        /// A type of the game's code (an assembly WolfArena.*) or of its tests (WolfArena.*.Tests).
        static Type FindType(string fullName, bool tests)
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                string name = a.GetName().Name;
                if (!name.StartsWith("WolfArena.", StringComparison.Ordinal) || name.EndsWith(".Tests", StringComparison.Ordinal) != tests)
                    continue;
                Type t = a.GetType(fullName, false);
                if (t != null)
                    return t;
            }
            return null;
        }

        /// Whether a method's whole body is a contract stub: [nop] [ldstr "..."] newobj NotImplementedException::.ctor
        /// throw (what "=> throw new NotImplementedException()" and its block form compile to).
        static bool IsStub(MethodBase method)
        {
            byte[] il = method?.GetMethodBody()?.GetILAsByteArray();
            if (il == null)
                return false;
            int i = 0;
            while (i < il.Length && il[i] == 0x00)              // nop
                i++;
            if (i + 5 <= il.Length && il[i] == 0x72)            // ldstr <token>
                i += 5;
            if (i + 5 > il.Length || il[i] != 0x73)             // newobj <token>
                return false;
            MethodBase made;
            try
            {
                made = method.Module.ResolveMethod(BitConverter.ToInt32(il, i + 1));
            }
            catch (ArgumentException)
            {
                return false;
            }
            i += 5;
            return made != null && made.DeclaringType == typeof(NotImplementedException) && i == il.Length - 1 && il[i] == 0x7A;   // throw
        }
    }
}
