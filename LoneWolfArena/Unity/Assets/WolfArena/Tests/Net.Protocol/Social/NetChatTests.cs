// Social lane: Assets/WolfArena/Tests/Net.Protocol/Social/NetChatTests.cs (NUnit; dotnet and Unity).
// NetChat (scripts/net_chat.gd at the pin 19eeff1) against Goldens/Social/net_chat.txt, which the real Godot 4.7.2 made
// from the game's own net_chat.gd (Goldens/Social/make_social.gd): every static helper for edge inputs, seal and
// open_message with two keys of this run, a run of the friends' store from no chat.json (each call's answer, the store
// and the chat.json and .bak it wrote, byte for byte: chat/godot_wrote.chat.json), what it reads from each
// chat/*.chat.json, and the TEAM / ROOM chat; signed.txt's message sealed by Godot verifies here. And the NetChat-only
// checks of the Godot tests (Tools/ported_from/social.txt): tests/ui3_unit.gd _chat_keep, tests/net_feature_check.gd
// _chat_text, _friend_chat (its seal / open_message half; the half that goes through Cloud is STEP 2b's) and _notices,
// and tests/run_tests.gd's forget_everything (its chat half). The carry-over rules and the reverse golden:
// NetChatFileTests.cs.
using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Core.Crypto;
using WolfArena.Save;

namespace WolfArena.Net.Protocol.Tests.Social
{
    [Category("Golden")]
    public class NetChatTests
    {
        internal const string FILE = "net_chat.txt";
        internal const long T0 = 1793800000;
        internal const long AHEAD = 4000000000;

        /// make_social.gd's ids a..e: sha256_text("friend-<x>").left(32) (the public key of <x> is the text "friend-<x>").
        internal static readonly string A = FriendId("a"), B = FriendId("b"), C = FriendId("c"), D = FriendId("d"), E = FriendId("e");

        internal static string FriendId(string x) => GStr.Left(GStr.Sha256Text("friend-" + x), 32);

        TestSocialLink link;
        SocialFiles files;
        SocialClock clock;
        SocialLog log;

        [SetUp]
        public void SetUp() => Fresh();

        [TearDown]
        public void TearDown() => Forget();

        /// A new app: no chat.json, the clock at T0, an empty store that reads chat.json at its first call.
        void Fresh()
        {
            Forget();
            files = new SocialFiles();
            clock = new SocialClock { UnixTime = T0 };
            log = new SocialLog();
            Services.Register<IFileStore>(files);
            Services.Register<IClock>(clock);
            Services.Register<ILog>(log);
            NetChat.Link = link = new TestSocialLink();
        }

        internal static void Forget()
        {
            NetChat.ResetForTest();
            NetChat.Unload();
            NetChat.Link = null;
            Services.Reset();
            CarryOver.ResetForTests();
        }

        // ---------------------------------------------------------------- the static helpers

        static readonly string[] HELPERS = { "const", "quick_text", "sticker_ok", "clean", "fchat_text", "kept", "first_words", "seal", "open_message" };
        static readonly string[] STORE_OPS = { "cache_key", "cached_key", "add", "unread", "unread_key", "mark_read", "forget", "last_received", "last_sent", "messages", "dump" };
        static readonly string[] GROUP_OPS = { "group_add", "group_unread", "group_messages", "group_mark_read" };

        [Test]
        public void EveryNetChatFunctionIsPorted()
        {
            var fns = new SortedSet<string>(StringComparer.Ordinal);
            foreach (GoldenCase c in SocialGolden.Cases(FILE))
                fns.Add(c.Fn);
            var ported = new SortedSet<string>(HELPERS, StringComparer.Ordinal) { "chat.load", "chat.unread_total_off" };
            foreach (string op in STORE_OPS)
                ported.Add("store." + op);
            ported.UnionWith(GROUP_OPS);
            Assert.That(fns, Is.EquivalentTo(ported), "every function of " + FILE + " has its test here");
        }

        static object Const(string name)
        {
            switch (name)
            {
                case "MATCH_MAX": return NetChat.MATCH_MAX;
                case "FRIEND_MAX": return NetChat.FRIEND_MAX;
                case "RATE_S": return NetChat.RATE_S;
                case "FRIEND_RATE_MS": return NetChat.FRIEND_RATE_MS;
                case "HISTORY_MAX": return NetChat.HISTORY_MAX;
                case "CHAT_KEEP_HOURS": return NetChat.CHAT_KEEP_HOURS;
                case "EXTRA": return new List<object>(NetChat.EXTRA);
                case "QUICK": return new List<object>(NetChat.QUICK);
                case "TEAM_QUICK": return new List<object>(NetChat.TEAM_QUICK).GetRange(0, OLD_TEAM_QUICK);
                case "TEAM_BASE": return NetChat.TEAM_BASE;
                case "STICKERS": return new List<object>(NetChat.STICKERS);
                case "CHAT_PATH": return NetChat.CHAT_PATH;
                case "MAX_AGE_S": return NetChat.MAX_AGE_S;
                default: throw new ArgumentException("no such constant: " + name);
            }
        }

        /// How many phrases of the team the Godot game has; the ones after them are this game's own (TheTeamsNewPhrases...).
        const int OLD_TEAM_QUICK = 8;

        // what the Godot game shows for an id: nothing for the ones it does not know
        static string GodotQuickText(object id) =>
            NetChat.QuickText(id) is string s && NetChat.TEAM_QUICK.IndexOf(s) >= OLD_TEAM_QUICK ? "" : NetChat.QuickText(id);

        [Test]
        public void TheTeamsNewPhrasesComeAfterTheOldOnes_WhoseNumbersStay()
        {
            Assert.That(new[] { 100L, 101L, 102L, 103L, 104L, 105L, 106L, 107L }.Select(i => NetChat.QuickText(i)), Is.EqualTo(new[]
                { "NEED BACKUP", "ENEMY HERE", "ON MY WAY", "FALL BACK", "COVER ME", "NICE ONE", "HOLD", "PUSH NOW" }));
            Assert.That(new[] { 108L, 109L, 110L, 111L }.Select(i => NetChat.QuickText(i)), Is.EqualTo(new[] { "THANKS", "SORRY", "ONE DOWN", "LOW HP" }));
            Assert.That(NetChat.QuickText(108.0), Is.EqualTo("THANKS"), "as the wire gives it");
            Assert.That(NetChat.TEAM_BASE + NetChat.TEAM_QUICK.Count, Is.EqualTo(NetChat.DOWN_HERE));
            Assert.That(NetChat.QuickText(NetChat.DOWN_HERE), Is.EqualTo("DOWN HERE"), "CALL's own, not in the list");
            Assert.That(NetChat.QuickText(NetChat.DOWN_HERE + 1), Is.EqualTo(""), "a number nobody knows: dropped");
        }

        [Test]
        public void TheConstantsAreGodots() =>
            Assert.That(SocialGolden.Check(FILE, "const", c => Const((string)c.Args[0])), Is.EqualTo(13));

        [Test]
        public void QuickTextAndStickerOk()
        {
            Assert.That(SocialGolden.Check(FILE, "quick_text", c => GodotQuickText(SocialGolden.ToGodot(c.Args[0]))), Is.EqualTo(20));
            Assert.That(SocialGolden.Check(FILE, "sticker_ok", c => NetChat.StickerOk(SocialGolden.ToGodot(c.Args[0]))), Is.EqualTo(24));
        }

        [Test]
        public void Clean() =>
            Assert.That(SocialGolden.Check(FILE, "clean", c => NetChat.Clean((string)c.Args[0], (long)c.Args[1])), Is.EqualTo(112));

        [Test]
        public void FchatTextKeptAndFirstWords()
        {
            Assert.That(SocialGolden.Check(FILE, "fchat_text",
                c => NetChat.FchatText((string)c.Args[0], (string)c.Args[1], (long)c.Args[2], (string)c.Args[3])), Is.EqualTo(3));
            Assert.That(SocialGolden.Check(FILE, "kept", c => NetChat.Kept((long)c.Args[0], (long)c.Args[1])), Is.EqualTo(5));
            Assert.That(SocialGolden.Check(FILE, "first_words", c => NetChat.FirstWords((string)c.Args[0], (long)c.Args[1])), Is.EqualTo(13));
        }

        /// seal with this run's keys (A's seals, to B's public key "THEIR_KEY"): the text wrapped for B and the signature
        /// of fchat_text are checked, then written as make_social.gd's placeholders ("<enc: TEXT>", "<signs: TEXT>").
        [Test]
        public void Seal()
        {
            CryptoKey me = TestKeys.Get(0), them = TestKeys.Get(1);
            int n = SocialGolden.Check(FILE, "seal", c =>
            {
                string text = (string)c.Args[0], their = (string)c.Args[4];
                GDict d = NetChat.Seal(text, (string)c.Args[1], (string)c.Args[2], (long)c.Args[3],
                    their == "THEIR_KEY" ? TestKeys.Pem(them) : their, me, (string)c.Args[5]);
                if (d.Count == 0)
                    return SocialGolden.FromGodot(d);
                string from = (string)d["from"], to = (string)d["to"], sealedText = (string)d["c"];
                long ts = (long)d["ts"];
                Assert.That(GCrypto.Decrypt(them, GStr.FromBase64(sealedText)), Is.EqualTo(GStr.Utf8(text)), "seal wraps the text for their key");
                Assert.That(link.VerifySigned(TestKeys.Pem(me), NetChat.FchatText(from, to, ts, sealedText), (string)d["sig"]), Is.True,
                    "seal signs fchat_text");
                var shown = new GDict();
                foreach (KeyValuePair<string, object> kv in d)
                    shown[kv.Key] = kv.Value;
                string enc = "<enc: " + text + ">";
                shown["c"] = enc;
                shown["sig"] = "<signs: " + NetChat.FchatText(from, to, ts, enc) + ">";
                return SocialGolden.FromGodot(shown);
            });
            Assert.That(n, Is.EqualTo(9));
        }

        /// make_social.gd _fill: a template of _open_cases filled in with this run's keys A and B (each "<enc ...>" once a
        /// case, so a signature covers the c the message carries).
        sealed class Filler
        {
            readonly CryptoKey a = TestKeys.Get(0), b = TestKeys.Get(1);
            readonly Dictionary<string, string> made = new Dictionary<string, string>(StringComparer.Ordinal);
            static readonly Regex Enc = new Regex("<enc ([AB]): ([^<>]*)>", RegexOptions.CultureInvariant);

            public object Fill(object v)
            {
                if (v is GDict d)
                {
                    var o = new GDict();
                    foreach (KeyValuePair<string, object> kv in d)
                        o[kv.Key] = Fill(kv.Value);
                    return o;
                }
                if (!(v is string text))
                    return v;
                string s = Ids(text);
                foreach (string who in new[] { "A", "B" })
                {
                    string head = "<signs " + who + ": ";
                    if (s.StartsWith(head, StringComparison.Ordinal) && s.EndsWith(">", StringComparison.Ordinal))
                    {
                        string signed = Encs(s.Substring(head.Length, s.Length - head.Length - 1));
                        return GStr.Base64(GCrypto.Sign(HashType.Sha256, GStr.Sha256Buffer(signed), who == "A" ? a : b));
                    }
                }
                return Encs(s);
            }

            public string Ids(string s) =>
                s.Replace("<A_PK>", TestKeys.Pem(a)).Replace("<B_PK>", TestKeys.Pem(b))
                    .Replace("<A_ID>", TestKeys.Id(a)).Replace("<B_ID>", TestKeys.Id(b));

            string Encs(string s)
            {
                string o = s;
                foreach (System.Text.RegularExpressions.Match m in Enc.Matches(s))     // (Match alone: the namespace WolfArena.Net.Protocol.Match)
                {
                    string tmpl = m.Value;
                    if (!made.ContainsKey(tmpl))
                    {
                        var pub = new CryptoKey();
                        Assert.That(pub.LoadFromString(TestKeys.Pem(m.Groups[1].Value == "A" ? a : b), true), Is.EqualTo(CryptoKey.OK));
                        made[tmpl] = GStr.Base64(GCrypto.Encrypt(pub, GStr.Utf8(m.Groups[2].Value)));
                    }
                    o = o.Replace(tmpl, made[tmpl]);
                }
                return o;
            }
        }

        /// open_message's checks of a friend's message as it comes off the relay, each case one change of a good one (A
        /// sends, B reads with its private key): what B reads, "" refused. The 8 good ones read, as in Godot.
        [Test]
        public void OpenMessage()
        {
            int read = 0;
            int n = SocialGolden.Check(FILE, "open_message", c =>
            {
                var filler = new Filler();
                var d = (GDict)filler.Fill(SocialGolden.ToGodot(c.Args[1]));
                string got = NetChat.OpenMessage(d, filler.Ids((string)c.Args[2]), filler.Ids((string)c.Args[3]), TestKeys.Get(1),
                    (long)c.Args[4], (long)c.Args[5]);
                if (got != "")
                    read++;
                return got;
            });
            Assert.That(n, Is.EqualTo(37));
            Assert.That(read, Is.EqualTo(8), "open_message: the 8 good cases read");
        }

        /// signed.txt: a message Godot sealed with its own key: its signature verifies over this port's fchat_text, and it
        /// has seal's shape here (the same keys in the same order, ts an int).
        [Test]
        public void AMessageGodotSealedVerifiesHere()
        {
            List<GoldenCase> cases = SocialGolden.Of("signed.txt", "seal");
            Assert.That(cases, Has.Count.EqualTo(1));
            GoldenCase c = cases[0];
            var d = (GDict)SocialGolden.ToGodot(c.Out);
            string pk = (string)c.Args[5], from = (string)c.Args[1], to = (string)c.Args[2];
            long ts = (long)c.Args[3];
            var keys = new List<string>();
            foreach (KeyValuePair<string, object> kv in d)
                keys.Add(kv.Key);
            Assert.That(keys, Is.EqualTo(new[] { "t", "from", "to", "ts", "c", "pk", "sig" }));
            Assert.That(d["ts"], Is.EqualTo(ts));
            Assert.That(d["from"], Is.EqualTo(GStr.Left(GStr.Sha256Text(pk), 32)));
            Assert.That(link.VerifySigned(pk, NetChat.FchatText(from, to, ts, (string)d["c"]), (string)d["sig"]), Is.True,
                "Godot's signature over fchat_text");
            Assert.That(link.VerifySigned(pk, NetChat.FchatText(from, to, ts + 1, (string)d["c"]), (string)d["sig"]), Is.False,
                "not over another ts");
            // (B's private key was the run's only: the text cannot be read here; OpenMessage stops at its key, after the checks)
            Assert.That(NetChat.OpenMessage(d, from, to, TestKeys.Get(1), T0, 0), Is.EqualTo(""));
        }

        // ---------------------------------------------------------------- the friends' store

        /// Runs the golden's cases whose function starts with `prefix`, in the file's order (each acts on the state the
        /// one before left), failing with every case that went wrong. Returns how many ran.
        static int RunInOrder(string prefix, Func<GoldenCase, object> run)
        {
            var wrong = new StringBuilder();
            int n = 0;
            foreach (GoldenCase c in SocialGolden.Cases(FILE))
            {
                if (!c.Fn.StartsWith(prefix, StringComparison.Ordinal))
                    continue;
                n++;
                object got;
                try
                {
                    got = run(c);
                }
                catch (Exception e) when (!(e is AssertionException))
                {
                    wrong.Append(c).Append("\n    threw ").Append(e.GetType().Name).Append(": ").Append(e.Message).Append('\n');
                    continue;
                }
                if (!SocialGolden.Same(c.Out, got))
                    wrong.Append(c).Append("\n    Godot: ").Append(c.OutText).Append("\n    C#:    ").Append(SocialGolden.Show(got)).Append('\n');
            }
            if (wrong.Length > 0)
                Assert.Fail(prefix + ": the C# port differs from Godot (" + FILE + ")\n" + wrong);
            return n;
        }

        /// make_social.gd _store_op: one call of the store run (null: a call that gives nothing).
        internal static object StoreOp(string op, List<object> a)
        {
            switch (op)
            {
                case "cache_key": NetChat.CacheKey((string)a[0], (string)a[1]); return null;
                case "cached_key": return NetChat.CachedKey((string)a[0]);
                case "add": NetChat.Add((string)a[0], (long)a[1], (bool)a[2], (string)a[3]); return null;
                case "unread": return NetChat.Unread((string)a[0]);
                case "unread_key": return NetChat.UnreadKey();
                case "unread_total": return NetChat.UnreadTotal();
                case "mark_read": NetChat.MarkRead((string)a[0]); return null;
                case "forget": NetChat.Forget((string)a[0]); return null;
                case "last_received": return NetChat.LastReceived((string)a[0]);
                case "last_sent": return NetChat.LastSent((string)a[0]);
                case "messages": return SocialGolden.FromGodot(NetChat.Messages((string)a[0]));
                case "dump": return SocialGolden.FromGodot(NetChat.StoreForTests);
                default: throw new ArgumentException("no such store call: " + op);
            }
        }

        /// The store from no chat.json, in a player's game (Game.autotest ""): each call's answer as Godot's, and the
        /// chat.json and .bak it wrote are the ones Godot wrote, byte for byte.
        [Test]
        public void TheStoreRunWritesWhatGodotWrote()
        {
            int n = RunInOrder("store.", c => StoreOp(c.Fn.Substring("store.".Length), c.Args));
            Assert.That(n, Is.EqualTo(83));
            Assert.That(files.Files["user://chat.json"], Is.EqualTo(GoldenBytes("chat/godot_wrote.chat.json")), "chat.json as Godot wrote it");
            Assert.That(files.Files["user://chat.json.bak"], Is.EqualTo(GoldenBytes("chat/godot_wrote.chat.json.bak")), "its .bak as Godot's");
            Assert.That(files.Paths(), Is.EqualTo(new[] { "user://chat.json", "user://chat.json.bak" }), "nothing else (no .tmp left)");
            Assert.That(NetChat.FileReadOnly, Is.False);
        }

        internal static byte[] GoldenBytes(string name) => File.ReadAllBytes(Path.Combine(SocialGolden.Dir(), name));

        internal static bool HasGolden(string name) => File.Exists(Path.Combine(SocialGolden.Dir(), name));

        /// make_social.gd _chat_reads: chat.json (and .bak) holding `text` / `bak` (null: no such file) is loaded in the
        /// profile friends a, b, d, blocked c, FRIENDS CHAT on: {store (right after the load), reads, file_after, bak_after}.
        internal static object LoadAndRead(TestSocialLink link, SocialFiles files, byte[] text, byte[] bak)
        {
            link.Friends.UnionWith(new[] { A, B, D });
            link.Blocked.Add(C);
            if (text != null)
                files.Files["user://chat.json"] = text;
            if (bak != null)
                files.Files["user://chat.json.bak"] = bak;
            NetChat.Unload();
            NetChat.LoadForTests();
            object store = SocialGolden.FromGodot(NetChat.StoreForTests);
            var reads = new GDict();
            foreach (string id in new[] { A, B, C, D })
            {
                reads[id] = new GDict
                {
                    { "messages", NetChat.Messages(id) }, { "unread", NetChat.Unread(id) }, { "last_received", NetChat.LastReceived(id) },
                    { "last_sent", NetChat.LastSent(id) }, { "cached_key", NetChat.CachedKey(id) },
                };
            }
            reads["unread_key"] = NetChat.UnreadKey();
            reads["unread_total"] = NetChat.UnreadTotal();
            var o = new GoldenObject();
            o.Add("store", store);
            o.Add("reads", SocialGolden.FromGodot(reads));
            o.Add("file_after", files.Text("user://chat.json"));
            o.Add("bak_after", files.Text("user://chat.json.bak"));
            return o;
        }

        /// What net_chat.gd reads from each chat/<case>.chat.json (and .bak): the store, every read, and the files after
        /// the load (a load that deletes old messages saves at once), as Godot's.
        [Test]
        public void WhatGodotReadsFromEachChatFile()
        {
            int n = SocialGolden.Check(FILE, "chat.load", c =>
            {
                Fresh();
                string name = (string)c.Args[0];
                string f = "chat/" + name + ".chat.json";
                return LoadAndRead(link, files, HasGolden(f) ? GoldenBytes(f) : null, HasGolden(f + ".bak") ? GoldenBytes(f + ".bak") : null);
            });
            Assert.That(n, Is.EqualTo(15));
        }

        [Test]
        public void UnreadTotalIsNoneWhileFriendsChatIsOff()
        {
            int n = SocialGolden.Check(FILE, "chat.unread_total_off", c =>
            {
                Fresh();
                string f = "chat/" + (string)c.Args[0] + ".chat.json";
                files.Files["user://chat.json"] = GoldenBytes(f);
                files.Files["user://chat.json.bak"] = GoldenBytes(f + ".bak");
                link.Friends.UnionWith(new[] { A, B, D });
                link.Blocked.Add(C);
                link.Settings["friend_chat"] = false;
                long off = NetChat.UnreadTotal();
                link.Settings["friend_chat"] = true;
                Assert.That(NetChat.UnreadTotal(), Is.GreaterThan(0), "and some with it on");
                return off;
            });
            Assert.That(n, Is.EqualTo(1));
        }

        /// The TEAM / ROOM chat (memory only), in the golden's order.
        [Test]
        public void TheGroupChat()
        {
            NetChat.ResetForTest();
            int n = RunInOrder("group_", c =>
            {
                List<object> a = c.Args;
                switch (c.Fn)
                {
                    case "group_add":
                        NetChat.GroupAdd((string)a[0], (long)a[1], (bool)a[2], (string)a[3], (string)a[4], (string)a[5]);
                        return null;
                    case "group_unread": return NetChat.GroupUnread((string)a[0]);
                    case "group_messages": return SocialGolden.FromGodot(NetChat.GroupMessages((string)a[0]));
                    case "group_mark_read": NetChat.GroupMarkRead((string)a[0]); return null;
                    default: throw new ArgumentException("no such group call: " + c.Fn);
                }
            });
            Assert.That(n, Is.EqualTo(69));
            Assert.That(files.Ops, Is.Empty, "the TEAM / ROOM chat is never saved");
        }

        [Test]
        public void GroupAddsFromNobodyByDefault()
        {
            NetChat.ResetForTest();
            NetChat.GroupAdd("g1", T0, true, "ME", "HI");
            Assert.That(SocialGolden.FromGodot(NetChat.GroupMessages("g1")),
                Is.EqualTo(SocialGolden.FromGodot(new List<object> { new List<object> { T0, true, "ME", "HI", "" } })));
            Assert.That(NetChat.GroupUnread("g1"), Is.EqualTo(0), "my own message is not unread");
        }

        [Test]
        public void WithoutItsLinkNetChatSaysSo()
        {
            NetChat.Link = null;
            NetChat.Unload();
            var e = Assert.Throws<InvalidOperationException>(() => NetChat.Unread(A));
            Assert.That(e.Message, Does.Contain("NetChat.Link is not set"));
            Assert.That(NetChat.Clean("gg", 60), Is.EqualTo("GG"), "the text helpers need no link");
        }

        // ---------------------------------------------------------------- the Godot tests' checks

        /// tests/ui3_unit.gd _chat_keep (efe328e): messages older than 24 hours go, the unread count follows; the TEAM /
        /// ROOM chat is never in the saved store. (An automated run, as Godot's: memory only.)
        [Test]
        public void ChatKeep_Ui3Unit()
        {
            link.Autotest = "ui3_unit";
            NetChat.ResetForTest();
            Assert.That(NetChat.CHAT_KEEP_HOURS, Is.EqualTo(24), "chat: messages kept 24 hours");
            string id = new string('f', 32);
            long now = (long)clock.UnixTime;
            NetChat.Add(id, now - 25 * 3600, false, "OLD");
            NetChat.Add(id, now - 24 * 3600 - 5, true, "OLD MINE");
            NetChat.Add(id, now - 3600, false, "NEW");
            Assert.That(NetChat.Unread(id), Is.EqualTo(2), "chat: two unread");
            List<object> msgs = NetChat.Messages(id);
            Assert.That(msgs.Count == 1 && (string)((List<object>)msgs[0])[2] == "NEW" && NetChat.Unread(id) == 1, Is.True,
                "chat: older than 24 hours deleted, the unread count follows");
            Assert.That(!NetChat.Prune(now) && NetChat.Kept(now - 60, now) && !NetChat.Kept(now - 24 * 3600, now), Is.True,
                "chat: nothing more to delete");
            NetChat.GroupAdd("g1", now - 48 * 3600, false, "A", "HI", "x");
            Assert.That(NetChat.GroupMessages("g1").Count == 1 && !NetChat.StoreForTests.Has("g1"), Is.True,
                "chat: TEAM / ROOM chat in memory only, never in the saved store");
            Assert.That(files.Ops, Is.Empty, "an automated run writes no chat.json");
        }

        /// tests/net_feature_check.gd _chat_text (4ee92fe), NetChat's checks. (Its NetChat.MAX_AGE_S ==
        /// Cloud.REQUEST_MAX_AGE_S: CATCH-UP relay, with Cloud.cs; the golden holds MAX_AGE_S's value.)
        [Test]
        public void ChatText_NetFeatureCheck()
        {
            Assert.That(NetChat.Clean("gg, wp!!", 60) == "GG, WP!!" && NetChat.Clean("  héllo \t\n  world ", 60) == "HELLO WORLD", Is.True,
                "chat text: upper case, accents folded, one space");
            Assert.That(NetChat.Clean("hi <script>{x}; ☺ 你好 @all", 60), Is.EqualTo("HI SCRIPTX ALL"), "other characters are left out");
            Assert.That(GStr.Length(NetChat.Clean(new string('A', 80), NetChat.MATCH_MAX)) == 60
                && NetChat.Clean("wait?! (2) #1: ok/no + 'go'", 60) == "WAIT?! (2) #1: OK/NO + 'GO'", Is.True,
                "basic punctuation stays, the length is capped");
            foreach (string q in NetChat.QUICK)
                Assert.That(NetChat.Clean(q, NetChat.MATCH_MAX), Is.EqualTo(q), "the quick messages are clean chat text");
            Assert.That(NetChat.QUICK, Does.Contain("GG").And.Contain("REMATCH?"));
            foreach (string q in NetChat.CHAT_QUICK)        // [Unity] the lobby's chat has its own
                Assert.That(NetChat.Clean(q, NetChat.FRIEND_MAX), Is.EqualTo(q));
        }

        /// tests/net_feature_check.gd _friend_chat (4ee92fe): seal and open_message with two keys. (What Cloud does with a
        /// message, _on_friend_chat and send_friend_chat, is STEP 2b's: Cloud.Chat.cs.)
        [Test]
        public void FriendChat_NetFeatureCheck()
        {
            CryptoKey ka = TestKeys.Get(0), kb = TestKeys.Get(1);
            string pa = TestKeys.Pem(ka), pb = TestKeys.Pem(kb), ida = TestKeys.Id(ka), idb = TestKeys.Id(kb);
            long now = (long)clock.UnixTime;
            string text = "SEE YOU AT 9? " + new string('X', 86);
            GDict d = NetChat.Seal(text, ida, idb, now, pb, ka, pa);
            Assert.That(d.Count > 0 && GStr.Length(text) == NetChat.FRIEND_MAX && !GodotJson.Stringify(d).Contains("SEE YOU"), Is.True,
                "a 100-character message fits the friend's key and travels encrypted");
            Assert.That(NetChat.OpenMessage(d, ida, idb, kb, now, 0), Is.EqualTo(text), "the friend's phone opens it");
            Assert.That(NetChat.OpenMessage(d, ida, idb, ka, now, 0) == "" && NetChat.OpenMessage(d, ida, ida, ka, now, 0) == "", Is.True,
                "nobody else can read it, nor is it taken for one to another player");
            var pub = new CryptoKey();
            Assert.That(pub.LoadFromString(pb, true), Is.EqualTo(CryptoKey.OK));
            var changed = new GDict
            {
                { "c", GStr.Base64(GCrypto.Encrypt(pub, GStr.Utf8("HACKED"))) }, { "ts", now - 5 }, { "from", idb }, { "pk", pb },
                { "sig", NetChat.Seal("OTHER", ida, idb, now, pb, ka, pa)["sig"] },
            };
            foreach (KeyValuePair<string, object> kv in changed)
            {
                var bad = new GDict();
                foreach (KeyValuePair<string, object> f in d)
                    bad[f.Key] = f.Value;
                bad[kv.Key] = kv.Value;
                Assert.That(NetChat.OpenMessage(bad, ida, idb, kb, now, 0), Is.EqualTo(""), "a message with a changed " + kv.Key + " is rejected");
            }
            Assert.That(NetChat.OpenMessage(d, ida, idb, kb, now, now) == "" && NetChat.OpenMessage(d, ida, idb, kb, now + NetChat.MAX_AGE_S + 1, 0) == "",
                Is.True, "a message read already (or older) and one past its age are rejected");
            link.Autotest = "net_feature_check";
            NetChat.ResetForTest();
            for (int i = 0; i < NetChat.HISTORY_MAX + 5; i++)
                NetChat.Add(ida, now + 10 + i, i % 2 == 0, "M" + i.ToString(System.Globalization.CultureInfo.InvariantCulture));
            List<object> msgs = NetChat.Messages(ida);
            Assert.That(msgs.Count == NetChat.HISTORY_MAX && (string)((List<object>)msgs[msgs.Count - 1])[2] == "M54", Is.True,
                "the last 50 messages per friend are kept");
        }

        /// tests/net_feature_check.gd _notices (4ee92fe): the unread badge's count and a message's first words.
        [Test]
        public void Notices_NetFeatureCheck()
        {
            link.Autotest = "net_feature_check";
            NetChat.ResetForTest();
            string a = Repeat("c3", 16), b = Repeat("d4", 16), stranger = Repeat("e5", 16);
            long now = (long)clock.UnixTime;
            link.Friends.UnionWith(new[] { a, b });
            link.Settings["friend_chat"] = true;
            NetChat.Add(a, now, false, "ONE");
            NetChat.Add(a, now + 1, false, "TWO");
            NetChat.Add(a, now + 2, true, "MINE");
            NetChat.Add(b, now, false, "HI");
            NetChat.Add(stranger, now, false, "NOT A FRIEND");
            Assert.That(NetChat.UnreadTotal(), Is.EqualTo(3), "the ONLINE 1 VS 1 badge counts the friends' unread messages");
            link.Blocked.Add(b);
            Assert.That(NetChat.UnreadTotal(), Is.EqualTo(2), "not a blocked player's");
            link.Settings["friend_chat"] = false;
            Assert.That(NetChat.UnreadTotal(), Is.EqualTo(0), "and none while FRIENDS CHAT is off");
            link.Settings["friend_chat"] = true;
            NetChat.MarkRead(a);
            Assert.That(NetChat.UnreadTotal(), Is.EqualTo(0), "read, they leave the badge");
            link.Blocked.Clear();
            Assert.That(NetChat.FirstWords("SEE YOU AT 9") == "SEE YOU AT 9"
                && NetChat.FirstWords("SEE YOU AT 9? BRING THE SNIPER AND THE SHOTGUN TOO") == "SEE YOU AT 9? BRING THE SNIPER AND..."
                && NetChat.FirstWords("SEE YOU AT 9? BRING THE SNIPERRIFLE") == "SEE YOU AT 9? BRING THE..."
                && NetChat.FirstWords(new string('X', 60)) == new string('X', 34) + "...", Is.True, "a notice shows a message's first words");
        }

        /// tests/run_tests.gd (ab0fb96), forget_everything's chat half: settings_account.gd sets NetChat's store empty
        /// and loaded (NetChat.ForgetAll here): no chats after DELETE MY DATA.
        [Test]
        public void ForgetEverything_RunTests()
        {
            string f = TestKeys.Id(TestKeys.Get(2));
            link.Friends.Add(f);
            NetChat.ResetForTest();
            NetChat.Add(f, 100, true, "SEE YOU");
            NetChat.ForgetAll();
            Assert.That(NetChat.Messages(f).Count == 0 && NetChat.UnreadTotal() == 0, Is.True, "forget_everything: no chats");
        }

        static string Repeat(string s, int n)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < n; i++)
                sb.Append(s);
            return sb.ToString();
        }
    }
}
