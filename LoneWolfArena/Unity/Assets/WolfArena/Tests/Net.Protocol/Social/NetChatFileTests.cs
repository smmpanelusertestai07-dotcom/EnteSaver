// Social lane: Assets/WolfArena/Tests/Net.Protocol/Social/NetChatFileTests.cs (NUnit; dotnet and Unity).
// NetChat's user://chat.json under THE CARRY-OVER RULES (PLAN 2.5 b, c): a chat.json (or .bak) that exists but does not
// read, or holds a value net_chat.gd's _load skips for its type (a message, a msgs list, a pk, last, sent or unread), is
// quarantined (a copy, the log line, a line in GameState.Unreadable: again at every start, one copy) and kept READ-ONLY:
// new messages are kept in memory, nothing is written over it; a newer game's chat.json is read and never written back;
// the keys net_chat.gd does not know are kept; a load that cannot finish writes nothing (fail closed); an automated run
// never touches it. DELETE MY DATA (ForgetAll) neither reads nor copies chat.json and leaves no chat on the phone once
// erase_files has run (with the quarantine copies: the integrator note in NetChat.ForgetAll).
// And THE REVERSE GOLDEN (PLAN 3.5): Goldens/Social/from_unity/*.chat.json are chat.json files this C# wrote (each
// test below checks it still writes them byte for byte), and Goldens/Social/read_from_unity.txt is what the Godot
// game's own net_chat.gd read from each (Goldens/Social/read_from_unity.gd): the same as this port reads.
// To make the from_unity files again (after a change of what NetChat writes, then read_from_unity.gd again):
//   WA_WRITE_FROM_UNITY=1 Tools/dotnet_test.sh "FullyQualifiedName~NetChatFileTests"
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Save;

namespace WolfArena.Net.Protocol.Tests.Social
{
    [Category("Golden")]
    public class NetChatFileTests
    {
        const string CHAT = "user://chat.json";
        const string BAK = "user://chat.json.bak";
        const string NOT_SAVED = "print: [LoneWolf] chat not saved: chat.json is read-only in this version";
        const long AHEAD = NetChatTests.AHEAD;
        static readonly string A = NetChatTests.A, B = NetChatTests.B, C = NetChatTests.C, D = NetChatTests.D;
        static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);

        TestSocialLink link;
        SocialFiles files;
        SocialClock clock;
        SocialLog log;

        [SetUp]
        public void SetUp() => Fresh();

        [TearDown]
        public void TearDown() => NetChatTests.Forget();

        void Fresh()
        {
            NetChatTests.Forget();
            files = new SocialFiles();
            clock = new SocialClock { UnixTime = NetChatTests.T0 };
            log = new SocialLog();
            Services.Register<IFileStore>(files);
            Services.Register<IClock>(clock);
            Services.Register<ILog>(log);
            NetChat.Link = link = new TestSocialLink();
        }

        void Put(string path, string text) => files.Files[path] = Utf8.GetBytes(text);

        void PutGolden(string name)
        {
            string f = "chat/" + name + ".chat.json";
            if (NetChatTests.HasGolden(f))
                files.Files[CHAT] = NetChatTests.GoldenBytes(f);
            if (NetChatTests.HasGolden(f + ".bak"))
                files.Files[BAK] = NetChatTests.GoldenBytes(f + ".bak");
        }

        /// The copies CarryOver made: path -> bytes.
        SortedDictionary<string, byte[]> Copies()
        {
            var found = new SortedDictionary<string, byte[]>(StringComparer.Ordinal);
            foreach (KeyValuePair<string, byte[]> kv in files.Files)
            {
                if (kv.Key.Contains(".unreadable-"))
                    found[kv.Key] = kv.Value;
            }
            return found;
        }

        /// The calls that changed chat.json, its .bak or its .tmp.
        List<string> ChatWrites()
        {
            var found = new List<string>();
            foreach (string op in files.Ops)
            {
                if (!op.Contains(".unreadable-"))
                    found.Add(op);
            }
            return found;
        }

        static string Ms(long v) => v.ToString(System.Globalization.CultureInfo.InvariantCulture);

        // ---------------------------------------------------------------- PLAN 2.5b: what does not read

        /// make_social.gd's inputs that do not read whole, with the files that do not read as a JSON object and why
        /// ("is not JSON ..." is GodotJson's error after it).
        [TestCase("not_json", new[] { "chat.json: is not JSON (line " })]
        [TestCase("empty_file", new[] { "chat.json: is not JSON (line " })]
        [TestCase("not_object", new[] { "chat.json: is not a JSON object" })]
        [TestCase("both_bad", new[] { "chat.json: is not JSON (line ", "chat.json.bak: is not a JSON object" })]
        [TestCase("not_json_bak_good", new[] { "chat.json: is not JSON (line " })]
        [TestCase("friends_not_object", new[] { "chat.json: its friends are not a JSON object" })]
        public void AChatJsonThatDoesNotReadIsQuarantinedAndKeptReadOnly(string name, string[] why)
        {
            PutGolden(name);
            SortedDictionary<string, byte[]> before = files.Snapshot();
            Assert.That(NetChat.FileReadOnly, Is.True, "read-only in the migration window");
            // the copies: one per file that does not read, byte for byte, at the clock's millisecond
            SortedDictionary<string, byte[]> copies = Copies();
            Assert.That(copies, Has.Count.EqualTo(why.Length));
            foreach (KeyValuePair<string, byte[]> kv in copies)
            {
                string of = kv.Key.Substring(0, kv.Key.IndexOf(".unreadable-", StringComparison.Ordinal));
                Assert.That(kv.Key, Is.EqualTo(of + ".unreadable-" + Ms(clock.UnixMs)));
                Assert.That(kv.Value, Is.EqualTo(before[of]), "the copy of " + of + " is the file as it was");
            }
            List<string> lines = CarryOver.Lines();
            Assert.That(lines, Has.Count.EqualTo(why.Length), "GameState.Unreadable's lines");
            for (int i = 0; i < why.Length; i++)
            {
                Assert.That(lines[i], Does.StartWith(why[i]));
                string file = lines[i].Substring(0, lines[i].IndexOf(": ", StringComparison.Ordinal));
                Assert.That(log.Lines, Does.Contain("print: [LoneWolf] unreadable " + file + " " + lines[i].Substring(file.Length + 2)),
                    "the log line");
            }
            // new messages: in memory only, and said once in the log
            NetChat.Add(A, AHEAD + 100, false, "NEW ONE");
            NetChat.Add(A, AHEAD + 101, true, "NEW TWO");
            NetChat.MarkRead(A);
            NetChat.Forget(B);
            List<object> msgs = NetChat.Messages(A);
            Assert.That((string)((List<object>)msgs[msgs.Count - 1])[2], Is.EqualTo("NEW TWO"), "the new messages show");
            Assert.That(ChatWrites(), Is.Empty, "nothing written over chat.json, its .bak or a .tmp");
            foreach (KeyValuePair<string, byte[]> kv in before)
                Assert.That(files.Files[kv.Key], Is.EqualTo(kv.Value), kv.Key + " is as it was");
            Assert.That(log.Count(NOT_SAVED), Is.EqualTo(1));
        }

        /// not_json_bak_good: the .bak is read, as Godot reads it (net_chat.txt's chat.load), and chat.json that did not
        /// read stays as it is: the .bak is not written over it either.
        [Test]
        public void AGoodBakIsReadWhileChatJsonStaysAsItIs()
        {
            PutGolden("not_json_bak_good");
            Assert.That(NetChat.Messages(A), Has.Count.EqualTo(2));
            Assert.That(NetChat.CachedKey(A), Is.EqualTo("friend-a"));
            NetChat.Add(A, AHEAD + 100, false, "NEW");
            Assert.That(NetChat.Messages(A), Has.Count.EqualTo(3));
            Assert.That(ChatWrites(), Is.Empty);
        }

        /// only_bak: a .bak that reads while chat.json is missing (a write cut short) is no carry-over case: the next
        /// message is written as Godot writes it, and the .bak it was read from stays until then.
        [Test]
        public void OnlyABakIsWrittenOverAsGodotDoes()
        {
            PutGolden("only_bak");
            byte[] bak = files.Files[BAK];
            Assert.That(NetChat.FileReadOnly, Is.False);
            NetChat.Add(A, AHEAD + 100, false, "NEW");
            Assert.That(files.Ops, Is.EqualTo(new[] { "write user://chat.json.tmp", "rename user://chat.json.tmp user://chat.json" }));
            Assert.That(files.Files[BAK], Is.EqualTo(bak));
            Assert.That(Copies(), Is.Empty);
            Assert.That(CarryOver.Lines(), Is.Empty);
        }

        /// A store that cannot be read at all (FileAccess cannot open it): quarantined without a copy (none can be made),
        /// read-only.
        [Test]
        public void AChatJsonThatCannotBeOpenedIsNeverWritten()
        {
            PutGolden("plain");
            files.FailRead.Add(CHAT);
            Assert.That(NetChat.FileReadOnly, Is.True);
            Assert.That(CarryOver.Lines(), Is.EqualTo(new[] { "chat.json: could not be read" }));
            NetChat.Add(A, AHEAD + 100, false, "NEW");
            Assert.That(ChatWrites(), Is.Empty);
            Assert.That(Copies(), Is.Empty);
        }

        /// Fail closed: a load that stops half way (here: no file service) leaves the file read-only for the run.
        [Test]
        public void ALoadThatStopsHalfWayWritesNothing()
        {
            Services.Reset();
            Services.Register<IClock>(clock);
            Services.Register<ILog>(log);
            Assert.Throws<InvalidOperationException>(() => NetChat.Messages(A), "no IFileStore: the load stops");
            Assert.That(NetChat.FileReadOnly, Is.True);
            Services.Register<IFileStore>(files);
            NetChat.Add(A, AHEAD + 100, false, "NEW");
            Assert.That(NetChat.Messages(A), Has.Count.EqualTo(1), "kept in memory");
            Assert.That(files.Ops, Is.Empty);
            Assert.That(log.Count(NOT_SAVED), Is.EqualTo(1));
        }

        // ---------------------------------------------------------------- PLAN 2.5b: what _load skips for its type

        /// A chat.json (v 1) with friend A's entry: its pk, last, sent and unread (`values`) and its msgs.
        static string EntryFile(string values, string msgs) =>
            "{\"v\": 1, \"friends\": {\"" + A + "\": {" + values + ", \"msgs\": " + msgs + "}}}";

        const string VALUES = "\"pk\": \"friend-a\", \"last\": 4000000005, \"sent\": 4000000000, \"unread\": 1";

        /// A value net_chat.gd's _load skips for its type, so that its next write would drop it (a message that is not
        /// [ts, mine, text]: a later game's fourth field, an object, a text ts, a number mine or text, two fields, a
        /// number; a msgs that is not a list) or put "" or 0 in its place (a pk that is not a text, a last, sent or unread
        /// that is not a number): what can be read is read as net_chat.gd reads it, and the file is quarantined once, with
        /// its reasons, and kept as it is (new messages in memory only).
        [TestCase(VALUES, "[[4000000000, false, \"OK\"], [4000000001, false, \"FOUR\", 1], {\"ts\": 4000000002}]",
            "2 of its messages cannot be read", 1)]
        [TestCase(VALUES, "[[\"4000000001\", false, \"TS AS TEXT\"], [4000000002, 1, \"MINE AS 1\"], [4000000003, false, 5], "
            + "[4000000004, false], 7, [4000000000, false, \"OK\"]]", "5 of its messages cannot be read", 1)]
        [TestCase(VALUES, "{\"a\": [4000000000, false, \"OK\"]}", "the messages of 1 of its friends are not a JSON array", 0)]
        [TestCase(VALUES, "null", "the messages of 1 of its friends are not a JSON array", 0)]
        [TestCase("\"pk\": 7, \"last\": \"5\", \"sent\": null, \"unread\": true", "[[4000000000, false, \"OK\"]]",
            "4 of its pk, last, sent and unread values cannot be read", 1)]
        public void AValueLoadSkipsKeepsChatJsonAsItIs(string values, string msgs, string why, int read)
        {
            Put(CHAT, EntryFile(values, msgs));
            byte[] was = files.Files[CHAT];
            Assert.That(NetChat.Messages(A), Has.Count.EqualTo(read), "what can be read shows");
            Assert.That(NetChat.FileReadOnly, Is.True, "read-only in the migration window");
            Assert.That(CarryOver.Lines(), Is.EqualTo(new[] { "chat.json: " + why }));
            Assert.That(log.Lines, Does.Contain("print: [LoneWolf] unreadable chat.json " + why));
            Assert.That(Copies().Values, Is.EqualTo(new[] { was }), "one copy, byte for byte");
            NetChat.Add(A, AHEAD + 100, false, "NEW");
            NetChat.MarkRead(A);
            NetChat.CacheKey(B, "friend-b");
            Assert.That(NetChat.Messages(A), Has.Count.EqualTo(read + 1), "the new message shows");
            Assert.That(ChatWrites(), Is.Empty, "nothing written over chat.json");
            Assert.That(files.Files[CHAT], Is.EqualTo(was));
            Assert.That(log.Count(NOT_SAVED), Is.EqualTo(1));
        }

        /// All the reasons of one file go in one quarantine: one copy, one line.
        [Test]
        public void EveryReasonOfAFileGoesInOneQuarantine()
        {
            Put(CHAT, "{\"v\": 3, \"friends\": {\"" + A + "\": {\"pk\": 7, \"msgs\": [[4000000000, false, \"OK\"], [1, 2, 3]]}, \""
                + B + "\": {\"msgs\": \"none\"}}}");
            byte[] was = files.Files[CHAT];
            Assert.That(NetChat.FileReadOnly, Is.True);
            Assert.That(CarryOver.Lines(), Is.EqualTo(new[] { "chat.json: v 3 is newer than this game's 1; 1 of its messages cannot be read; "
                + "the messages of 1 of its friends are not a JSON array; 1 of its pk, last, sent and unread values cannot be read" }));
            Assert.That(Copies().Values, Is.EqualTo(new[] { was }));
            Fresh();
            Put(CHAT, "{\"v\": 2, \"friends\": [1]}");
            Assert.That(NetChat.FileReadOnly, Is.True);
            Assert.That(CarryOver.Lines(), Is.EqualTo(new[] { "chat.json: v 2 is newer than this game's 1; its friends are not a JSON object" }));
            Assert.That(Copies(), Has.Count.EqualTo(1));
        }

        /// What the Godot game writes reads whole: none of make_social.gd's chat.json files that Godot wrote (or could
        /// have: compact, with a BOM, without friends) is quarantined or kept as it is; the next message is written.
        [TestCase("godot_wrote")]
        [TestCase("plain")]
        [TestCase("compact")]
        [TestCase("bom")]
        [TestCase("old_messages")]
        [TestCase("only_bak")]
        [TestCase("empty_friends")]
        [TestCase("no_friends")]
        public void AChatJsonGodotWroteIsWrittenAsGodotWritesIt(string name)
        {
            PutGolden(name);
            Assert.That(NetChat.FileReadOnly, Is.False);
            Assert.That(CarryOver.Lines(), Is.Empty);
            Assert.That(Copies(), Is.Empty);
            NetChat.Add(A, AHEAD + 100, false, "NEW");
            Assert.That(files.Text(CHAT), Does.Contain("\"NEW\""));
        }

        /// A chat.json that stays as it is is quarantined again at every start: its GameState.Unreadable line and its log
        /// line every time, never a write; and one copy of it (CarryOver.Quarantine keeps one copy per content, the data
        /// lane's ulane/data d1e1815. CATCH-UP data: until that is merged here, each start makes one copy, and never more).
        [TestCase("not_json", "chat.json: is not JSON (line ")]
        [TestCase("newer", "chat.json: v 2 is newer than this game's 1")]
        [TestCase("friends_list", "chat.json: its friends are not a JSON object")]
        [TestCase("bad_message", "chat.json: 1 of its messages cannot be read")]
        public void EveryStartSaysItAgainAndKeepsOneCopy(string kind, string line)
        {
            bool onePerContent = CarryOverKeepsOneCopyPerContent();
            PutSecret(kind);
            byte[] was = files.Files[CHAT];
            const int STARTS = 3;
            for (int start = 1; start <= STARTS; start++)
            {
                NetChat.Unload();                   // (a new start: nothing read yet, no line yet)
                CarryOver.ResetForTests();
                clock.UnixTime += 60;
                Assert.That(NetChat.FileReadOnly, Is.True);
                List<string> lines = CarryOver.Lines();
                Assert.That(lines.Count == 1 && lines[0].StartsWith(line, StringComparison.Ordinal), Is.True,
                    "start " + start + ": " + string.Join(" | ", lines));
                Assert.That(log.Lines.FindAll(l => l.StartsWith("print: [LoneWolf] unreadable chat.json ", StringComparison.Ordinal)),
                    Has.Count.EqualTo(start), "the log line at every start");
                NetChat.Add(B, AHEAD + start, false, "NEW");
            }
            Assert.That(ChatWrites(), Is.Empty);
            Assert.That(files.Files[CHAT], Is.EqualTo(was));
            foreach (byte[] copy in Copies().Values)
                Assert.That(copy, Is.EqualTo(was));
            Assert.That(Copies(), Has.Count.EqualTo(onePerContent ? 1 : STARTS),
                onePerContent ? "one copy per content" : "one copy per start until CarryOver keeps one per content (CATCH-UP data)");
        }

        /// Whether CarryOver.Quarantine keeps one copy per content: two quarantines of the same bytes make one copy.
        static bool CarryOverKeepsOneCopyPerContent()
        {
            var probe = new SocialFiles();
            probe.Files["user://probe.json"] = new byte[] { 1, 2, 3 };
            CarryOver.Quarantine(probe, new SocialClock { UnixTime = 1 }, null, "user://probe.json", "probe");
            CarryOver.Quarantine(probe, new SocialClock { UnixTime = 2 }, null, "user://probe.json", "probe");
            CarryOver.ResetForTests();
            return probe.Files.Count == 2;
        }

        // ---------------------------------------------------------------- PLAN 2.5c: a newer game's file

        /// A chat.json a newer game wrote ("v" above 1) is read as net_chat.gd reads it, quarantined (a copy) and never
        /// written back with a lower version; a "v" that is not above 1 is this game's (net_chat.gd never reads it).
        [TestCase("2", true, "v 2 is newer than this game's 1")]
        [TestCase("7.9", true, "v 7 is newer than this game's 1")]
        [TestCase("1e400", true, "v 9223372036854775807 is newer than this game's 1")]
        [TestCase("1", false, null)]
        [TestCase("1.9", false, null)]
        [TestCase("0", false, null)]
        [TestCase("\"7\"", false, null)]
        [TestCase("null", false, null)]
        public void ANewerGamesChatJsonIsReadButNeverWritten(string v, bool newer, string why)
        {
            Put(CHAT, "{\"v\": " + v + ", \"friends\": {\"" + A + "\": {\"pk\": \"friend-a\", \"unread\": 1, \"msgs\": [[4000000000, false, \"hi\"]]}}}");
            byte[] was = files.Files[CHAT];
            Assert.That(NetChat.Messages(A), Has.Count.EqualTo(1), "read as net_chat.gd reads it");
            Assert.That((string)((List<object>)NetChat.Messages(A)[0])[2], Is.EqualTo("HI"));
            Assert.That(NetChat.FileReadOnly, Is.EqualTo(newer));
            NetChat.Add(A, AHEAD + 100, false, "NEW");
            if (newer)
            {
                Assert.That(CarryOver.Lines(), Is.EqualTo(new[] { "chat.json: " + why }));
                Assert.That(Copies().Values, Is.EqualTo(new[] { was }));
                Assert.That(ChatWrites(), Is.Empty);
                Assert.That(files.Files[CHAT], Is.EqualTo(was));
            }
            else
            {
                Assert.That(CarryOver.Lines(), Is.Empty);
                Assert.That(files.Files[BAK], Is.EqualTo(was), "written as Godot writes: the old file is the .bak");
                Assert.That(GodotJson.ParseString(files.Text(CHAT)) is GDict d && GV.Equal(d.Get("v"), 1.0), Is.True, "v 1");
            }
        }

        // ---------------------------------------------------------------- PLAN 2.5c: unknown keys

        /// A chat.json with keys net_chat.gd does not read (a later game's): chat.json's own, a friend's entry's, and
        /// entries it does not read (not a player id, not an object); C# keeps each and writes it back.
        static string UnknownKeptStart() =>
            "{\"v\": 1, \"x\": \"kept\", \"later\": {\"b\": [1, 2.5, \"three\"], \"a\": null}, \"friends\": {"
            + "\"" + A + "\": {\"pk\": \"friend-a\", \"last\": 4000000005, \"sent\": 4000000000, \"unread\": 1, "
            + "\"msgs\": [[4000000000, true, \"HELLO\"], [4000000005, false, \"HI\"]], \"muted\": true, \"nick\": \"ACE\"}, "
            + "\"ABCDEF0123456789ABCDEF0123456789\": {\"msgs\": [[4000000000, false, \"UPPER CASE ID\"]]}, "
            + "\"" + D + "\": \"not an entry\"}}";

        [Test]
        public void TheKeysNetChatDoesNotKnowAreKept()
        {
            Put(CHAT, UnknownKeptStart());
            var start = (GDict)GodotJson.ParseString(UnknownKeptStart());
            RunUnknownKept();
            var wrote = (GDict)GodotJson.ParseString(files.Text(CHAT));
            Assert.That(wrote.Get("x"), Is.EqualTo("kept"));
            Assert.That(GodotJson.Stringify(wrote.Get("later")), Is.EqualTo(GodotJson.Stringify(start.Get("later"))));
            var friends = (GDict)wrote["friends"];
            var startFriends = (GDict)start["friends"];
            var a = (GDict)friends[A];
            Assert.That(a.Get("muted"), Is.EqualTo(true));
            Assert.That(a.Get("nick"), Is.EqualTo("ACE"));
            Assert.That(((List<object>)a["msgs"]).Count, Is.EqualTo(3), "and the new message");
            Assert.That(GV.Int(a["unread"]), Is.EqualTo(0));
            Assert.That(GodotJson.Stringify(friends["ABCDEF0123456789ABCDEF0123456789"]),
                Is.EqualTo(GodotJson.Stringify(startFriends["ABCDEF0123456789ABCDEF0123456789"])));
            Assert.That(friends[D], Is.EqualTo("not an entry"));
            Assert.That(((GDict)friends[B])["pk"], Is.EqualTo("friend-b"));
            Assert.That(files.Bytes(CHAT), Is.EqualTo(NetChatTests.GoldenBytes("from_unity/unknown_kept.chat.json")), "the reverse golden's file");
            // what goes with its id: an entry that takes the id's place, and forget
            NetChat.Add(D, AHEAD + 20, false, "NOW AN ENTRY");
            NetChat.Forget(A);
            friends = (GDict)((GDict)GodotJson.ParseString(files.Text(CHAT)))["friends"];
            Assert.That(friends.Has(A), Is.False, "forget: the friend's entry, its kept keys too");
            Assert.That(((GDict)friends[D]).Get("unread"), Is.EqualTo(1.0));
            NetChat.Forget("ABCDEF0123456789ABCDEF0123456789");
            friends = (GDict)((GDict)GodotJson.ParseString(files.Text(CHAT)))["friends"];
            Assert.That(friends.Has("ABCDEF0123456789ABCDEF0123456789"), Is.False, "forget: an entry it could not read");
            Assert.That(Copies(), Is.Empty);
            Assert.That(CarryOver.Lines(), Is.Empty);
        }

        void RunUnknownKept()
        {
            NetChat.Add(A, AHEAD + 6, false, "HOW ARE YOU?");
            NetChat.Add(B, AHEAD + 7, true, "GG");
            NetChat.CacheKey(B, "friend-b");
            NetChat.MarkRead(A);
        }

        // ---------------------------------------------------------------- DELETE MY DATA and automated runs

        /// settings_account.gd forget_everything (NetChat.ForgetAll): the store empties and is not read from the file
        /// again; the next message is written alone, without what the file held.
        [Test]
        public void ForgetAllEmptiesTheStoreForGood()
        {
            Put(CHAT, UnknownKeptStart());
            Assert.That(NetChat.Messages(A), Has.Count.EqualTo(2));
            NetChat.ForgetAll();
            Assert.That(NetChat.Messages(A), Is.Empty);
            Assert.That(files.Ops, Is.Empty, "nothing written yet");
            NetChat.Add(B, AHEAD + 1, false, "AFTER");
            var wrote = (GDict)GodotJson.ParseString(files.Text(CHAT));
            Assert.That(wrote.Count, Is.EqualTo(2), "{v, friends}");
            Assert.That(((GDict)wrote["friends"]).Count, Is.EqualTo(1));
        }

        const string SECRET = "HELLO FRIEND SECRET";

        /// The chat.json files of the DELETE MY DATA tests, each holding SECRET from friend A: as Godot writes one
        /// (plain), one that does not parse, a newer game's, one whose friends are a list, one whose only message _load
        /// cannot read, and one that does not parse beside a .bak that does.
        static readonly string[] SECRET_FILES = { "plain", "not_json", "newer", "friends_list", "bad_message", "not_json_bak" };

        void PutSecret(string kind)
        {
            string entry = "\"" + A + "\": {\"pk\": \"friend-a\", \"last\": 4000000000, \"sent\": 0, \"unread\": 1, \"msgs\": [[4000000000, false, \""
                + SECRET + "\"]]}";
            string plain = "{\"v\": 1, \"friends\": {" + entry + "}}";
            string cut = plain.Substring(0, plain.Length - 2);         // (no closing braces: not JSON)
            switch (kind)
            {
                case "plain": Put(CHAT, plain); break;
                case "not_json": Put(CHAT, cut); break;
                case "newer": Put(CHAT, "{\"v\": 2, \"friends\": {" + entry + "}}"); break;
                case "friends_list": Put(CHAT, "{\"v\": 1, \"friends\": [{" + entry + "}]}"); break;
                case "bad_message": Put(CHAT, "{\"v\": 1, \"friends\": {\"" + A + "\": {\"msgs\": [[4000000000, false, \"" + SECRET + "\", 1]]}}}"); break;
                case "not_json_bak": Put(CHAT, cut); Put(BAK, plain); break;
                default: throw new ArgumentException("no such file: " + kind);
            }
        }

        /// The reads of chat.json and its .bak (a write also reads its .tmp back: GameState.WriteJson).
        List<string> FileReads() => files.Reads.FindAll(p => p == CHAT || p == BAK);

        /// The files that hold SECRET.
        List<string> WithSecret()
        {
            var found = new List<string>();
            foreach (KeyValuePair<string, byte[]> kv in files.Files)
            {
                if (Utf8.GetString(kv.Value).IndexOf(SECRET, StringComparison.Ordinal) >= 0)
                    found.Add(kv.Key);
            }
            return found;
        }

        /// settings_account.gd erase_files("user://") at the pin, for the saves: every file at the top of user:// whose
        /// get_extension() (what follows its last ".") is one of SAVE_EXTENSIONS goes (CacheCleaner's shader caches and
        /// logs hold no chat). "chat.json.unreadable-<ms>".get_extension() is "unreadable-<ms>": Godot's rule keeps a
        /// quarantine copy.
        static readonly string[] SAVE_EXTENSIONS = { "json", "key", "bak", "tmp", "bin" };

        static void GodotEraseFiles(SocialFiles store)
        {
            foreach (string path in store.Paths())
            {
                string name = path.Substring("user://".Length);
                int dot = name.LastIndexOf('.');
                if (name.IndexOf('/') < 0 && dot >= 0 && Array.IndexOf(SAVE_EXTENSIONS, name.Substring(dot + 1)) >= 0)
                    store.Remove(path);
            }
        }

        /// What the integrator note (NetChat.ForgetAll) asks the ported erase_files to delete as well: CarryOver's
        /// quarantine copies at the top of user:// (<save>.unreadable-<digits>).
        static void EraseQuarantineCopies(SocialFiles store)
        {
            foreach (string path in store.Paths())
            {
                if (path.IndexOf('/', "user://".Length) < 0 && Regex.IsMatch(path, "\\.unreadable-[0-9]+$"))
                    store.Remove(path);
            }
        }

        /// DELETE MY DATA reads nothing of chat.json and makes no copy of it (settings_account.gd forget_everything only
        /// sets NetChat's store empty and loaded): a copy would be the player's chats in a file Godot's erase_files keeps.
        [TestCaseSource(nameof(SECRET_FILES))]
        public void ForgetAllNeitherReadsNorCopiesChatJson(string kind)
        {
            PutSecret(kind);
            SortedDictionary<string, byte[]> before = files.Snapshot();
            NetChat.ForgetAll();
            Assert.That(NetChat.Messages(A), Is.Empty, "the store is empty, and chat.json is not read again");
            Assert.That(files.Reads, Is.Empty, "chat.json and its .bak are not read");
            Assert.That(files.Ops, Is.Empty, "no file written");
            Assert.That(files.Files, Is.EqualTo(before));
            Assert.That(CarryOver.Lines(), Is.Empty);
            Assert.That(log.Lines, Is.Empty);
            Assert.That(NetChat.FileReadOnly, Is.True, "a chat.json this run did not read stays as it is until erase_files");
        }

        /// DELETE MY DATA end to end: ForgetAll, a message in the FLUSH_S before erase_files, erase_files, a message
        /// after it. Whether or not the lobby read chat.json before (its unread badge, which quarantines a file it
        /// cannot read): nothing of the old chats is left on the phone once erase_files has also deleted the quarantine
        /// copies an earlier load made (the integrator note: Godot's own rule keeps them), and the store is then
        /// written as Godot writes it (a fresh chat.json, FileReadOnly false).
        [Test]
        public void DeleteMyDataLeavesNoChatOnThePhone([ValueSource(nameof(SECRET_FILES))] string kind, [Values] bool readBefore)
        {
            PutSecret(kind);
            if (readBefore)
                NetChat.UnreadTotal();
            SortedDictionary<string, byte[]> copies = Copies();
            Assert.That(copies.Count > 0, Is.EqualTo(readBefore && kind != "plain"), "a load quarantines a file it cannot read");
            files.Reads.Clear();
            NetChat.ForgetAll();
            Assert.That(Copies().Keys, Is.EqualTo(copies.Keys), "ForgetAll makes no copy");
            NetChat.Add(B, AHEAD + 1, false, "WINDOW");
            // before erase_files: a chat.json this run could not read (or did not read) is not written over (PLAN 2.5b);
            // one it read is, as Godot does (the old one becomes the .bak, which erase_files deletes)
            bool kept = !(readBefore && kind == "plain");
            Assert.That(NetChat.FileReadOnly, Is.EqualTo(kept));
            if (kept)
                Assert.That(ChatWrites(), Is.Empty);
            Assert.That(NetChat.Messages(B), Has.Count.EqualTo(1), "the message shows");
            GodotEraseFiles(files);
            Assert.That(files.Paths(), Is.EqualTo(new List<string>(copies.Keys)), "Godot's rule keeps only an earlier load's copies");
            EraseQuarantineCopies(files);
            Assert.That(files.Paths(), Is.Empty);
            NetChat.Add(B, AHEAD + 2, false, "AFTER");
            Assert.That(NetChat.FileReadOnly, Is.False, "nothing left to keep: written as Godot writes it");
            Assert.That(files.Paths(), Is.EqualTo(new[] { CHAT }));
            var wrote = (GDict)GodotJson.ParseString(files.Text(CHAT));
            Assert.That(wrote.Count, Is.EqualTo(2), "{v, friends}");
            var friends = (GDict)wrote["friends"];
            Assert.That(friends.Count, Is.EqualTo(1));
            var msgs = (List<object>)((GDict)friends[B])["msgs"];
            Assert.That(msgs.Count == 2 && GV.Int(((List<object>)msgs[0])[0]) == AHEAD + 1 && (string)((List<object>)msgs[0])[2] == "WINDOW"
                && GV.Int(((List<object>)msgs[1])[0]) == AHEAD + 2 && (string)((List<object>)msgs[1])[2] == "AFTER", Is.True,
                "both new messages, nothing old");
            Assert.That(WithSecret(), Is.Empty, "no file under user:// holds the old chats");
            if (!readBefore)
                Assert.That(FileReads(), Is.Empty, "chat.json was never read");
        }

        /// After DELETE MY DATA a chat.json this run did not read stays as it is while it or its .bak is there (an
        /// erase_files that has not run yet, or could not delete one of them), and the store is written once both are gone.
        [Test]
        public void ForgetAllKeepsAFileItDidNotReadUntilBothAreGone()
        {
            PutSecret("not_json_bak");
            NetChat.ForgetAll();
            NetChat.Add(B, AHEAD + 1, false, "ONE");
            files.Remove(CHAT);
            NetChat.Add(B, AHEAD + 2, false, "TWO");
            Assert.That(NetChat.FileReadOnly, Is.True, "its .bak is still there");
            Assert.That(log.Count(NOT_SAVED), Is.EqualTo(1));
            files.Remove(BAK);
            files.Ops.Clear();
            NetChat.Add(B, AHEAD + 3, false, "THREE");
            Assert.That(files.Ops, Is.EqualTo(new[] { "write user://chat.json.tmp", "rename user://chat.json.tmp user://chat.json" }));
            Assert.That(NetChat.Messages(B), Has.Count.EqualTo(3));
            Assert.That(NetChat.FileReadOnly, Is.False);
            Assert.That(FileReads(), Is.Empty, "chat.json was never read");
        }

        /// Game.autotest: an automated run keeps the store in memory only, never reading or writing chat.json.
        [Test]
        public void AnAutomatedRunNeverTouchesChatJson()
        {
            link.Autotest = "net_feature_check";
            PutGolden("plain");
            Assert.That(NetChat.Messages(A), Is.Empty, "not read");
            NetChat.Add(A, AHEAD + 1, false, "IN MEMORY");
            Assert.That(NetChat.Messages(A), Has.Count.EqualTo(1));
            Assert.That(files.Ops, Is.Empty, "not written");
            Assert.That(NetChat.FileReadOnly, Is.True);
        }

        // ---------------------------------------------------------------- the reverse golden

        /// The chat.json files this C# writes for the reverse golden: name -> its run (from no file but `start`).
        static readonly string[] FROM_UNITY = { "pruned", "store_run", "unknown_kept" };

        byte[] Write(string name)
        {
            Fresh();
            switch (name)
            {
                case "store_run":
                    // net_chat.txt's run of the store from no chat.json
                    foreach (GoldenCase c in SocialGolden.Cases(NetChatTests.FILE))
                    {
                        if (c.Fn.StartsWith("store.", StringComparison.Ordinal))
                            NetChatTests.StoreOp(c.Fn.Substring("store.".Length), c.Args);
                    }
                    break;
                case "pruned":
                    // chat/old_messages.chat.json: the load deletes the old messages and saves at once
                    PutGolden("old_messages");
                    NetChat.LoadForTests();
                    Assert.That(files.Ops, Is.Not.Empty, "the load saved");
                    break;
                case "unknown_kept":
                    Put(CHAT, UnknownKeptStart());
                    RunUnknownKept();
                    break;
                default:
                    throw new ArgumentException("no such run: " + name);
            }
            Assert.That(NetChat.FileReadOnly, Is.False);
            return files.Bytes(CHAT);
        }

        /// Goldens/Social/from_unity/<name>.chat.json is what this C# writes, byte for byte (WA_WRITE_FROM_UNITY=1 writes
        /// them instead).
        [Test]
        public void TheFromUnityFilesAreWhatCSharpWrites()
        {
            string dir = Path.Combine(SocialGolden.Dir(), "from_unity");
            bool make = Environment.GetEnvironmentVariable("WA_WRITE_FROM_UNITY") == "1";
            var names = new List<string>();
            foreach (string name in FROM_UNITY)
            {
                byte[] wrote = Write(name);
                string path = Path.Combine(dir, name + ".chat.json");
                if (make)
                {
                    Directory.CreateDirectory(dir);
                    File.WriteAllBytes(path, wrote);
                }
                Assert.That(File.Exists(path), Is.True, path + " (WA_WRITE_FROM_UNITY=1 writes it)");
                Assert.That(wrote, Is.EqualTo(File.ReadAllBytes(path)), name + ": C# writes the reverse golden's file");
                names.Add(name);
            }
            var there = new List<string>();
            foreach (string path in Directory.GetFiles(dir, "*.chat.json"))
                there.Add(Path.GetFileName(path).Replace(".chat.json", ""));
            there.Sort(StringComparer.Ordinal);
            Assert.That(there, Is.EqualTo(names), "every file in from_unity is one of these runs");
            Assert.That(NetChatTests.GoldenBytes("from_unity/store_run.chat.json"), Is.EqualTo(NetChatTests.GoldenBytes("chat/godot_wrote.chat.json")),
                "the store run writes what Godot wrote");
        }

        /// read_from_unity.txt: what the Godot game's net_chat.gd read from each from_unity file (the profile of
        /// net_chat.txt's chat.load) is what this port reads from it; and it read every message and key C# wrote.
        [Test]
        public void GodotReadsWhatCSharpWrote()
        {
            const string READ = "read_from_unity.txt";
            Assert.That(SocialGolden.Head(READ), Does.Contain("Goldens/Social/read_from_unity.gd"));
            var names = new List<string>();
            int n = SocialGolden.Check(READ, "read_from_unity", c =>
            {
                string name = (string)c.Args[0];
                names.Add(name);
                Fresh();
                return NetChatTests.LoadAndRead(link, files, NetChatTests.GoldenBytes("from_unity/" + name + ".chat.json"), null);
            });
            Assert.That(names, Is.EqualTo(FROM_UNITY), "Godot read every from_unity file");
            // unknown_kept: Godot reads every entry C# had when it wrote, as C# had it (every text in it clean; the file
            // holds them in Godot's sorted order, C#'s store in the order they came)
            foreach (GoldenCase c in SocialGolden.Of(READ, "read_from_unity"))
            {
                if ((string)c.Args[0] != "unknown_kept")
                    continue;
                Write("unknown_kept");
                var godot = (GoldenObject)((GoldenObject)c.Out)["store"];
                var mine = (GoldenObject)SocialGolden.FromGodot(NetChat.StoreForTests);
                Assert.That(godot.Keys, Is.EquivalentTo(mine.Keys), "the same friends");
                foreach (string id in mine.Keys)
                    Assert.That(SocialGolden.Same(godot[id], mine[id]), Is.True, "Godot's entry of " + id + " from C#'s file is C#'s");
            }
            Assert.That(n, Is.EqualTo(FROM_UNITY.Length));
        }
    }
}
