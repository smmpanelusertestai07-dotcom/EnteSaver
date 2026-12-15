// Relay lane, STEP 3a: Cloud.SessionFile, cloud.gd's session file at the pin 19eeff1 as far as it is not the match
// resume (the OWNER CHANGE of 5 Dec 22:40: the Unity game never enters a match from the file). The file the Godot game
// left on a phone is read as load_resume reads it and handled as try_resume handles a session that is too late
// (resume_check.gd's late run: the match LEFT once in the profile if it was counted, no session file left, not in a
// session), held to Godot's own answers (Goldens/Relay/session_file.txt, make_session_file.gd): the files cloud.gd's
// own _save_resume wrote for the golden test keys, files sealed with the same keys around contents a case changed,
// packets that are no session file, and try_resume on files too late. THE CARRY-OVER RULE (PLAN 2.5b): a file that
// does not read is quarantined first (a byte-for-byte copy, the "[LoneWolf] unreadable" line with its reason, the line
// in GameState.Unreadable), then goes as Godot's does; one that cannot be copied stays as it is; with no identity
// nothing is touched. [Category("Golden")]: carry-over code, for core's IL2CPP golden runner (PLAN 3.6); each role's
// file (LW_NET_ROLE, never read in a player build) is CloudSessionFilePathTests', not on the phone.
// Waiting for other lanes (each test says so when it is ignored, and runs by itself once their code is merged): an
// all-human match's file whose "multi" part reaches NetGroup.roster_from (the social lane's NetGroup; then relay's
// catch-up points MultiFromFile at it), and a counted match recorded through GameState.RecordMatch (the data lane's).
using System;
using System.Collections.Generic;
using System.Text;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Core.Crypto;
using WolfArena.Save;

namespace WolfArena.Net.Protocol.Tests.Relay
{
    [Category("Golden")]
    public class CloudSessionFileTests
    {
        MemoryFileStore files;
        FakeClock clock;
        RecordingLog log;

        [SetUp]
        public void Fresh()
        {
            files = new MemoryFileStore();
            clock = new FakeClock();
            log = new RecordingLog();
            Services.Reset();
            CarryOver.ResetForTests();
            Cloud.KeyTextsStrict = true;
            NetGroup.Link = new Social.TestSocialLink();   // (an all-human match's roster: NetGroup.roster_from cleans its names)
        }

        [TearDown]
        public void Forget()
        {
            Services.Reset();
            CarryOver.ResetForTests();
            Cloud.KeyTextsStrict = true;
            NetGroup.Link = null;
        }

        static string Path => Cloud.ResumePath();

        /// The file's name as the lines say it ("match_resume.bin").
        static string Name => Path.Substring("user://".Length);

        /// Where CarryOver.Quarantine copies the file at the test clock's time.
        string CopyPath => Path + ".unreadable-" + clock.UnixMs.ToString(System.Globalization.CultureInfo.InvariantCulture);

        /// A phone with golden key n as its identity (as Cloud.Identity's UseKey leaves it), on this test's store, clock
        /// and log; no network, no server; `game` is its GameState (null: none, nothing to record).
        Cloud Phone(int n, GameState game = null)
        {
            var c = new Cloud(null, clock, files, game, null, log);
            c.UseKey(RelayGolden.Key(n));
            return c;
        }

        static int KeyOf(GoldenLine c) => (int)RelayGolden.Long(c, "key");

        static byte[] FileOf(GoldenLine c) => GStr.FromBase64(c.Get("file_b64"));

        static string Json(GDict d) => GodotJson.Stringify(d);

        /// A *_hex field's JSON text ("" stays "").
        static string JsonOf(GoldenLine c, string field) => c.Get(field) == "" ? "" : RelayGolden.TextOf(c, field);

        static List<GoldenLine> Cases(string kind, bool roster)
        {
            var found = new List<GoldenLine>();
            foreach (GoldenLine c in RelayGolden.SessionCases(kind))
            {
                if (RelayGolden.Bool(c, "roster") == roster)
                    found.Add(c);
            }
            Assert.That(found, Is.Not.Empty, kind + " cases with roster=" + roster);
            return found;
        }

        // ---------------------------------------------------------------- the file and its keys

        [Test]
        public void TheFilesAreThisVersionsForTheGamesRelay()
        {
            GoldenLine meta = RelayGolden.SessionCases("meta")[0];
            Assert.That(RelayGolden.Long(meta, "resume_v"), Is.EqualTo(Cloud.RESUME_V));
            Assert.That(meta.Get("relay"), Is.EqualTo(Cloud.RELAY_URL), "the relay the files were written with: the game's own");
        }

        [Test]
        public void TheFileKeysComeFromThePrivateKeyTextAndTheIdAsGodotsDo()
        {
            foreach (GoldenLine k in RelayGolden.SessionCases("keys"))
            {
                Cloud c = Phone(KeyOf(k));
                byte[][] keys = c.ResumeKeys();
                Assert.That(c.MyId, Is.EqualTo(k.Get("id")), k.ToString());
                Assert.That(RelayGolden.HexOf(keys[0]), Is.EqualTo(k.Get("aes")), "key " + k.Get("key") + ": the file's AES key");
                Assert.That(RelayGolden.HexOf(keys[1]), Is.EqualTo(k.Get("mac")), "key " + k.Get("key") + ": the file's HMAC key");
            }
        }

        // ---------------------------------------------------------------- load_resume

        /// Why each file that must not read does not (the quarantine line's reason; Godot only gives {}).
        static readonly Dictionary<string, string> Why = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["other_keys"] = "its HMAC is not these keys' (sealed with other keys, or changed since)",
            ["cut"] = "it is no sealed packet (608 bytes, version byte 1)",
            ["flipped"] = "its HMAC is not these keys' (sealed with other keys, or changed since)",
            ["empty"] = "it is no sealed packet (0 bytes)",
            ["one_byte"] = "it is no sealed packet (1 byte, version byte 1)",
            ["version_byte"] = "it is no sealed packet (609 bytes, version byte 2)",
            ["f_other"] = "it is another player's",
            ["me_other"] = "it is another player's",
            ["v1"] = "its version is 1, not 2",
            ["v_missing"] = "its version is 0, not 2",
            ["room_bad"] = "its room is no room id",
            ["room_number"] = "its room is no room id",
            ["aes_31"] = "its room keys are not 32 bytes each",
            ["aes_not_base64"] = "its room keys are not 32 bytes each",
            ["mac_number"] = "its \"mac\" is no text",
            ["relay_missing"] = "its \"relay\" is no text",
            ["opp_no_id"] = "its \"opp\" has no id",
            ["opp_id_number"] = "its \"opp\" has no id",
            ["opp_array"] = "its \"opp\" has no id",
            ["seq_text"] = "its \"seq\" is no number",
            ["their_missing"] = "its \"their\" is no number",
            ["t_text"] = "its \"t\" is no number",
            ["host_number"] = "its \"host\" is no bool",
            ["note_array"] = "its \"note\" is no dictionary",
            ["multi_not_dict"] = "its \"multi\" part does not check",
            ["multi_no_host"] = "its \"multi\" part does not check",
            ["multi_size_text"] = "its \"multi\" part does not check",
            ["multi_seqs_array"] = "its \"multi\" part does not check",
            ["multi_not_me"] = "its \"multi\" part does not check",
            ["multi_left_host"] = "its \"multi\" part does not check",
            ["multi_left_text"] = "its \"multi\" part does not check",
            ["multi_seq_stranger"] = "its \"multi\" part does not check",
            ["multi_seq_text"] = "its \"multi\" part does not check",
            ["multi_bad_roster"] = "its \"multi\" part does not check",
            ["plain_array"] = "it holds no message with its sender",
            ["plain_no_f"] = "it holds no message with its sender",
            ["plain_n_text"] = "its counter is not a number",
            ["plain_not_json"] = "it holds no message with its sender",
            ["plain_pad_0"] = "its padding (0) is not 1 to 16",
            ["plain_pad_17"] = "its padding (17) is not 1 to 16",
        };

        /// One "load" case: the file as Godot left it on this phone, load_resume, and what it did, as Godot (json_hex,
        /// kept), with the carry-over rule for a file that does not read.
        void LoadAsGodot(GoldenLine c)
        {
            Fresh();
            string name = c.Get("name");
            byte[] bytes = FileOf(c);
            files.Files[Path] = bytes;
            Cloud phone = Phone(KeyOf(c));
            GDict d = phone.LoadResume();
            string godot = JsonOf(c, "json_hex");
            bool kept = RelayGolden.Bool(c, "kept");
            Assert.That(files.Exists(Path), Is.EqualTo(kept), name + ": the file kept as Godot keeps it");
            if (godot != "")
            {
                Assert.That(Json(d), Is.EqualTo(godot), name + ": what the file holds, as load_resume gives it");
                Assert.That(files.Files[Path], Is.EqualTo(bytes), name + ": the file as it was");
                Assert.That(files.Ops, Is.Empty, name + ": nothing written or removed");
                Assert.That(log.Lines, Is.Empty, name);
                Assert.That(CarryOver.Lines(), Is.Empty, name + ": no error to show");
                return;
            }
            Assert.That(d.Count, Is.EqualTo(0), name + ": {}");
            Assert.That(Why.ContainsKey(name), Is.True, name + " has a reason in Why");
            string why = Why[name];
            Assert.That(files.Ops, Is.EqualTo(new[] { "write " + CopyPath, "remove " + Path }), name + ": the copy first, then the file goes");
            Assert.That(files.Files[CopyPath], Is.EqualTo(bytes), name + ": the copy is the file byte for byte");
            Assert.That(log.Lines, Is.EqualTo(new[]
            {
                "print: [LoneWolf] unreadable " + Name + " " + why,
                "warn: [CarryOver] " + Name + " is kept as it was; its copy: " + CopyPath.Substring("user://".Length),
            }), name + ": the lines");
            Assert.That(CarryOver.Lines(), Is.EqualTo(new[] { Name + ": " + why }), name + ": the error the UI shows");
        }

        [Test]
        public void GodotsSessionFilesReadAsLoadResumeReadsThemAndTheRestIsQuarantinedThenGoes()
        {
            int read = 0, unread = 0;
            foreach (GoldenLine c in Cases("load", false))
            {
                LoadAsGodot(c);
                if (c.Get("json_hex") != "")
                    read++;
                else
                    unread++;
            }
            Assert.That(read, Is.GreaterThanOrEqualTo(5), "files that read (the three Godot wrote, a version as text and as a float, an unknown key)");
            Assert.That(unread, Is.GreaterThanOrEqualTo(30), "files that do not");
        }

        [Test]
        public void AllHumanMatchFilesReadAsLoadResumeReadsThem()
        {
            var waiting = new List<string>();
            foreach (GoldenLine c in Cases("load", true))
            {
                try
                {
                    LoadAsGodot(c);
                }
                catch (NotImplementedException)
                {
                    waiting.Add(c.Get("name"));
                }
            }
            if (waiting.Count > 0)
                Assert.Ignore("waits for the social lane's NetGroup.RosterFrom (net_group.gd roster_from, social STEP 1c): relay's catch-up " +
                              "after its merge points MultiFromFile at it (" + string.Join(", ", waiting) + ")");
        }

        [Test]
        public void WithNoIdentityTheFileIsNotTouched()
        {
            byte[] bytes = FileOf(RelayGolden.SessionCases("load")[0]);
            files.Files[Path] = bytes;
            var none = new Cloud(null, clock, files, null, null, log);
            Assert.That(none.LoadResume().Count, Is.EqualTo(0), "no key: nothing to open it with");
            Assert.That(none.TryResume(), Is.False);
            Assert.That(files.Ops, Is.Empty, "nothing written or removed");
            Assert.That(files.Files[Path], Is.EqualTo(bytes));

            // The key file there but unreadable (Cloud.Identity quarantines it, the identity stays absent): the session
            // file is the same key's, so it is left as it is too.
            files.Files[Cloud.KeyPath()] = Encoding.ASCII.GetBytes("-----BEGIN RSA PRIVATE KEY-----\nnot a key\n-----END RSA PRIVATE KEY-----\n");
            var c = new Cloud(null, clock, files, null, null, log);
            c.PrepareIdentity();
            Assert.That(c.HasIdentity(), Is.False);
            Assert.That(c.TryResume(), Is.False);
            Assert.That(files.Files[Path], Is.EqualTo(bytes), "the session file as it was");
            Assert.That(files.Ops, Has.None.Contains(Path), "nothing done to the session file");
            Assert.That(CarryOver.Lines(), Has.None.StartsWith(Name), "no line for the session file");
        }

        [Test]
        public void AFileThatCannotBeCopiedIsLeftAsItIs()
        {
            GoldenLine flipped = RelayGolden.SessionCases("load").Find(c => c.Get("name") == "flipped");
            byte[] bytes = FileOf(flipped);

            files.Files[Path] = bytes;
            files.FailWrite.Add(CopyPath);
            Assert.That(Phone(1).LoadResume().Count, Is.EqualTo(0));
            Assert.That(files.Files[Path], Is.EqualTo(bytes), "no copy, so the file stays");
            Assert.That(files.Ops, Is.EqualTo(new[] { "write " + CopyPath }), "the copy was tried, nothing removed");
            Assert.That(log.Starting("[CarryOver] " + Name + " could not be copied"), Has.Count.EqualTo(1));

            Fresh();
            files.Files[Path] = bytes;
            files.FailRead.Add(Path);
            Assert.That(Phone(1).LoadResume().Count, Is.EqualTo(0), "a file that cannot be read does not read");
            Assert.That(files.Files[Path], Is.EqualTo(bytes), "and stays");
            Assert.That(files.Ops, Is.Empty);
            Assert.That(log.Starting("[LoneWolf] unreadable " + Name + " it is no sealed packet (0 bytes)"), Has.Count.EqualTo(1));
            Assert.That(log.Starting("[CarryOver] " + Name + " could not be read, so no copy was made"), Has.Count.EqualTo(1));
        }

        // ---------------------------------------------------------------- try_resume

        /// One "late" case: the file on this phone (busy as the case says), try_resume, and what it did, as Godot.
        void LateAsGodot(GoldenLine c, GameState game)
        {
            string name = c.Get("name");
            files.Files[Path] = FileOf(c);
            Cloud phone = Phone(KeyOf(c), game);
            if (c.Get("busy") == "session")
                phone.InSession = true;
            else if (c.Get("busy") == "room")
                phone.Room = "0123456789abcdef0123456789abcdef";
            Assert.That(phone.TryResume(), Is.EqualTo(RelayGolden.Bool(c, "resumed")), name + ": never entered");
            Assert.That(files.Exists(Path), Is.EqualTo(RelayGolden.Bool(c, "kept")), name + ": the file");
            Assert.That(phone.InSession, Is.EqualTo(RelayGolden.Bool(c, "in_session")), name + ": in session");
            Assert.That(phone.Resumed, Is.False, name);
            Assert.That(Json(phone.Opponent), Is.EqualTo(JsonOf(c, "opponent_hex")), name + ": opponent");
            Assert.That(Json(phone.ResumeNote), Is.EqualTo(JsonOf(c, "note_hex")), name + ": resume_note");
        }

        [Test]
        public void ASessionNotCountedOrNotReadOrWithThePhoneBusyGoesAsGodotsTryResumeSays()
        {
            int n = 0;
            foreach (GoldenLine c in Cases("late", false))
            {
                if (c.Get("recorded_hex") != "")
                    continue;
                Fresh();
                LateAsGodot(c, null);      // (no GameState: nothing may be recorded)
                n++;
            }
            Assert.That(n, Is.EqualTo(4), "not counted, unreadable, in a session, in a room");
        }

        [Test]
        public void WhatALateCountedSessionRecordsIsGodots()
        {
            // What try_resume hands Game.record_match for a counted session too late: the file's note and opponent, as
            // TryResume sets them before RecordResumeLeft (the record itself: the next test).
            int n = 0;
            foreach (GoldenLine c in Cases("late", false))
            {
                if (c.Get("recorded_hex") == "")
                    continue;
                Fresh();
                files.Files[Path] = FileOf(c);
                Cloud phone = Phone(KeyOf(c));
                GDict d = phone.LoadResume();
                Assert.That(d.Count, Is.GreaterThan(0), c.Get("name"));
                phone.ResumeNote = ((GDict)d.Get("note")).Duplicate();
                phone.Opponent = (GDict)d.Get("opp");
                Assert.That(Json(phone.ResumeLeftResult()), Is.EqualTo(JsonOf(c, "recorded_hex")), c.Get("name") + ": the LEFT Godot records");
                n++;
            }
            Assert.That(n, Is.EqualTo(1));
        }

        [Test]
        public void ALateCountedSessionIsRecordedLeftOnceAndItsFileGoes()
        {
            // resume_check.gd's late run: the match in HISTORY as LEFT, counted once (its "matches" not counted again),
            // no session file left, not in a session.
            var waiting = new List<string>();
            foreach (GoldenLine c in RelayGolden.SessionCases("late"))
            {
                if (c.Get("recorded_hex") == "")
                    continue;
                Fresh();
                var game = new GameState(files, clock, new Guard("0123456789abcdef", "", new List<string>(), clock, log), log);
                try
                {
                    game.LoadAll();
                    var history = (List<object>)game.Profile["history"];
                    int before = history.Count;
                    long matches = GV.Int(game.Profile["matches"]);
                    LateAsGodot(c, game);
                    history = (List<object>)game.Profile["history"];
                    Assert.That(history.Count, Is.EqualTo(before + 1), c.Get("name") + ": one entry");
                    Assert.That(GV.Str(((GDict)history[0])["result"]), Is.EqualTo(c.Get("history")), c.Get("name"));
                    Assert.That(GV.Int(game.Profile["matches"]) - matches, Is.EqualTo(RelayGolden.Long(c, "matches")), c.Get("name"));
                }
                catch (NotImplementedException e)
                {
                    waiting.Add(c.Get("name") + " (" + (e.TargetSite != null ? e.TargetSite.DeclaringType?.Name + "." + e.TargetSite.Name : e.Message) + ")");
                }
            }
            if (waiting.Count > 0)
                Assert.Ignore("waits for other lanes' code that is a stub on this branch (each case names the one that threw): GameState's " +
                              "profile and RecordMatch (the data lane's game.gd record_match, with what it uses) and, for an all-human match, " +
                              "the social lane's NetGroup.RosterFrom: " + string.Join(", ", waiting));
        }

        [Test]
        public void ASessionInTimeIsNeverEnteredAgainEither()
        {
            // [C#] Godot enters the file's session again while it is in time (resume_left_ms > 0); this game never does
            // (OWNER CHANGE): one second after the file's time the session goes as one too late.
            GoldenLine rules = RelayGolden.SessionCases("load").Find(c => c.Get("name") == "godot_rules");
            files.Files[Path] = FileOf(rules);
            Cloud phone = Phone(3);
            GDict d = phone.LoadResume();
            Assert.That(d.Count, Is.GreaterThan(0), "godot_rules reads");
            clock.UnixTime = GV.Float(d.Get("t")) + 1.0;
            Assert.That(phone.TryResume(), Is.False);
            Assert.That(files.Exists(Path), Is.False, "the file goes");
            Assert.That(phone.InSession || phone.Resumed || phone.Room != "", Is.False, "no session entered");
            Assert.That(phone.Aes, Is.Empty, "no room keys taken");
            Assert.That(phone.Opponent.Count + phone.ResumeNote.Count, Is.EqualTo(0));
            Assert.That(CarryOver.Lines(), Is.Empty, "a file that read: no error");
        }
    }

    /// resume_path's role (LW_NET_ROLE): read only where Godot reads it, never in a player build, so not for the
    /// IL2CPP golden runner (no Golden category), as CloudKeyPathTests.
    public class CloudSessionFilePathTests
    {
        [Test]
        public void TheFileIsWhereGodotKeepsItForEachRole()
        {
            string had = Environment.GetEnvironmentVariable("LW_NET_ROLE");
            try
            {
                foreach (GoldenLine p in RelayGolden.SessionCases("path"))
                {
                    Environment.SetEnvironmentVariable("LW_NET_ROLE", p.Get("role") == "" ? null : p.Get("role"));
                    Assert.That(Cloud.ResumePath(), Is.EqualTo(p.Get("path")), "LW_NET_ROLE \"" + p.Get("role") + "\"");
                }
            }
            finally
            {
                Environment.SetEnvironmentVariable("LW_NET_ROLE", had);
            }
        }
    }
}
