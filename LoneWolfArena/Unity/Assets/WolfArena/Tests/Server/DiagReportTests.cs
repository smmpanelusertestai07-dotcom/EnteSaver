// Assembly WolfArena.Server.Tests (engine-free, also under dotnet): the crash reporter's report (Server/Diag/
// DiagReport.cs): the scrub held to wa-diag's own table (LoneWolfArena/server/diag/test/scrub.test.mjs: SCRUB_CASES and
// CODE_CASES copied as they are), the names, frame normalising and the hash, KindOf, the 8 KB cap, the fields wa-diag
// checks, and the log lines that never enter the ring.
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Save;

namespace WolfArena.Server.Tests
{
    [Category("Golden")]
    public sealed class DiagReportTests
    {
        // [what the phone wrote, what is stored] for log lines and Android's exit description (every rule):
        // scrub.test.mjs's SCRUB_CASES
        static readonly string[,] SCRUB_CASES =
        {
            // e-mail, UPI id
            { "mail a.b-c+x@example.com now", "mail <email> now" },
            { "from first.last@mail.example.co.in.", "from <email>." },
            { "paid to ravi.k@mybank ok", "paid to <upi> ok" },
            { "upi 5551234@wallet", "upi <upi>" },
            // IP addresses
            { "connect 203.0.113.7:443 failed", "connect <ip>:443 failed" },
            { "peer 2001:db8::8a2e:370:7334 gone", "peer <ip> gone" },
            { "peer [fe80::1]:8080", "peer [<ip>]:8080" },
            { "mapped ::ffff:198.51.100.4 seen", "mapped <ip> seen" },
            { "full 2001:0db8:0000:0000:0000:ff00:0042:8329.", "full <ip>." },
            // a URL's query
            { "GET https://api.example.net/v1/buy?pack=p10&x=1 200", "GET https://api.example.net/v1/buy?<q> 200" },
            { "POST /v1/t/abc/join?code=7 409", "POST /v1/t/abc/join?<q> 409" },
            // the phone's own folders
            { "open /data/user/0/com.wolfarena.game/files/x.json", "open <app>/files/x.json" },
            { "open /data/user/10/com.wolfarena.game", "open <app>" },
            { "open /data/data/com.wolfarena.game/cache/a", "open <app>/cache/a" },
            { "save /storage/emulated/0/Download/a.png", "save <app>/Download/a.png" },
            { "load /data/app/~~Qx3Ab9==/com.wolfarena.game-Zq7Lm2==/lib/arm64/libmain.so", "load <app>/lib/arm64/libmain.so" },
            // a recovery code
            { "code ABCD-EFGH-JKLM typed", "code <code> typed" },
            { "code ABCDEFGHJKLM typed", "code <code> typed" },
            { "code ABCD EFGH JKLM typed", "code <code> typed" },
            { "code abcd-efgh-jklm typed", "code <code> typed" },
            // ids: an account id, a room id (q-/c- and 24 hex), a paid room's, an address
            { "account 0123456789abcdef0123456789abcdef left", "account <id> left" },
            { "room q-0123456789abcdef01234567 full", "room q-<id> full" },
            { "room t-0123456789abcdef-fedcba9876543210 started", "room t-<id>-<id> started" },
            { "at 0x7f12a4b6c8d0", "at 0x<id>" },
            // tokens: a key (43 base64url characters), a room's pass in a socket url, base64
            { "key Zx9_kQ2-Lm8vN4pR7tY1uW3sA5dF6gH0jK2lC4bV6nM end", "key <tok> end" },
            { "wss://match.example.net/v1/match/q-0123456789abcdef01234567_Ab3dEf7hIj1kLm5nOp9rSt", "wss://match.example.net/v1/match/q-<id><tok>" },
            { "sig K7x+Qm2/Zp9Lr4Tn8Wv1Ys6Hb3Jc5Gd0Fe== ok", "sig <tok> ok" },
            // numbers
            { "order 1234567 failed", "order <n> failed" },
            { "ms 99999 ok", "ms 99999 ok" },
            // what does not print
            { "a\u0007b\u202Ec\u200Bd", "a b c d" },
            // text that stays as it is
            { "NullReferenceException: Object reference not set to an instance of an object", "NullReferenceException: Object reference not set to an instance of an object" },
            { "+12.3s W Arena: round 3 of 5", "+12.3s W Arena: round 3 of 5" },
            { "Android 13, build 1.15.0, 12:30:45", "Android 13, build 1.15.0, 12:30:45" },
            { "std::vector and Foo::Bar", "std::vector and Foo::Bar" },
            { "MatchSessionReconnectCoordinator.HandleSocketClosedUnexpectedly", "MatchSessionReconnectCoordinator.HandleSocketClosedUnexpectedly" },
            { "(at Assets/WolfArena/Scripts/Server/ServerApi.cs:123)", "(at Assets/WolfArena/Scripts/Server/ServerApi.cs:123)" },
            { "what? yes", "what? yes" },
        };

        // [a code name, what is stored]: exception types, frames, models and scenes (the path and hex rules):
        // scrub.test.mjs's CODE_CASES
        static readonly string[,] CODE_CASES =
        {
            { "WolfArena.Online.MatchSessionReconnectCoordinator.HandleSocketClosedUnexpectedly", "WolfArena.Online.MatchSessionReconnectCoordinator.HandleSocketClosedUnexpectedly" },
            { "WolfArena.Grid.Vector3IntExtensionsForGridMapping.Snap", "WolfArena.Grid.Vector3IntExtensionsForGridMapping.Snap" },
            { "System.Collections.Generic.Dictionary`2[TKey,TValue].TryInsert", "System.Collections.Generic.Dictionary`2[TKey,TValue].TryInsert" },
            { "#00 pc 0000000000a1b2c3 /data/app/~~Qx3Ab9==/com.wolfarena.game-Zq7Lm2==/lib/arm64/libil2cpp.so", "#00 pc <id> <app>/lib/arm64/libil2cpp.so" },
            { "Room q-0123456789abcdef01234567 closed", "Room q-<id> closed" },
            { "2201117TG", "2201117TG" },
            { "SM-A145F", "SM-A145F" },
            { "Arena\u0000", "Arena " },
        };

        const string UNITY_TRACE =
            "WolfArena.Game.Arena.NextRound (System.Int32 round) (at Assets/WolfArena/Scripts/Game/Arena/Arena.cs:123)\n" +
            "WolfArena.Game.Arena+<>c__DisplayClass12_0.<Update>b__3_0 () (at Assets/WolfArena/Scripts/Game/Arena/Arena.cs:45)\n" +
            "System.Collections.Generic.Dictionary`2[TKey,TValue].TryInsert (TKey key, TValue value) (at <00000000000000000000000000000000>:0)\n" +
            "WolfArena.App.Pump:Update () (at Assets/WolfArena/Scripts/App/Pump.cs:30)\n" +
            "WolfArena.Net.Foo+<Run>d__5.MoveNext () (at Assets/WolfArena/Scripts/Net/Foo.cs:7)\n" +
            "WolfArena.App.SixthFrame.Never () (at Assets/WolfArena/Scripts/App/SixthFrame.cs:1)\n";

        static DiagDevice Phone() => new DiagDevice
        {
            Ver = "1.15.0", Code = 33, Os = "Android 13", Api = 33, Model = "SM-A145F", Gfx = "Vulkan", Mem = 3800, Scene = "Arena",
        };

        [Test]
        public void Every_Rule_In_Order_For_Log_Lines_And_Exit_Descriptions()
        {
            for (int i = 0; i < SCRUB_CASES.GetLength(0); i++)
                Assert.That(DiagReport.Scrub(SCRUB_CASES[i, 0]), Is.EqualTo(SCRUB_CASES[i, 1]), SCRUB_CASES[i, 0]);
        }

        [Test]
        public void Code_Names_Keep_Their_Words_Only_The_Path_And_Hex_Rules()
        {
            for (int i = 0; i < CODE_CASES.GetLength(0); i++)
                Assert.That(DiagReport.ScrubCode(CODE_CASES[i, 0]), Is.EqualTo(CODE_CASES[i, 1]), CODE_CASES[i, 0]);
            // (the token and digit rules would eat them: the full scrub is for words, never for names)
            Assert.That(DiagReport.Scrub("Vector3IntExtensionsForGridMapping"), Is.EqualTo("<tok>"));
            Assert.That(DiagReport.Scrub("2201117TG"), Is.EqualTo("<n>TG"));
        }

        [Test]
        public void A_Scrubbed_Text_Scrubbed_Again_Stays_The_Same()
        {
            for (int i = 0; i < SCRUB_CASES.GetLength(0); i++)
                Assert.That(DiagReport.Scrub(SCRUB_CASES[i, 1]), Is.EqualTo(SCRUB_CASES[i, 1]), SCRUB_CASES[i, 1]);
            for (int i = 0; i < CODE_CASES.GetLength(0); i++)
                Assert.That(DiagReport.ScrubCode(CODE_CASES[i, 1]), Is.EqualTo(CODE_CASES[i, 1]), CODE_CASES[i, 1]);
        }

        [Test]
        public void Cut_Keeps_At_Most_Max_Characters_Never_Half_Of_One()
        {
            Assert.That(DiagReport.Cut("abc", 5), Is.EqualTo("abc"));
            Assert.That(DiagReport.Cut("abcdef", 3), Is.EqualTo("abc"));
            Assert.That(DiagReport.Cut("😀😀😀", 2), Is.EqualTo("😀😀"));
            Assert.That(DiagReport.CodePoints(DiagReport.Cut("a😀b😀c", 4)), Is.EqualTo(4));
            Assert.That(DiagReport.Cut(null, 3), Is.EqualTo(""));
        }

        [Test]
        public void Emoji_And_Accents_Print_Only_Lone_Surrogates_And_Private_Use_Do_Not()
        {
            Assert.That(DiagReport.Scrub("GG 😀 JOSÉ"), Is.EqualTo("GG 😀 JOSÉ"));
            Assert.That(DiagReport.Scrub(new string(new[] { 'a', '\uD800', 'b', '\uDC00', 'c' })), Is.EqualTo("a b c"));
            Assert.That(DiagReport.Scrub("x\uE000y\u2028z"), Is.EqualTo("x y z"));
            Assert.That(DiagReport.Scrub("tag\U000E0041!"), Is.EqualTo("tag !"));    // (a tag character: one space)
        }

        [Test]
        public void Names_Of_The_Player_Friends_And_Opponents_Become_Name_Marks()
        {
            List<string> names = DiagReport.Names(new[] { "RAVI", "ravi kumar", " RAVI ", "A", "..", "PLAYER", null });
            Assert.That(names, Is.EqualTo(new[] { "ravi kumar", "PLAYER", "RAVI" }));
            Assert.That(DiagReport.Scrub("joined RAVI KUMAR, then Ravi left", names), Is.EqualTo("joined <name>, then <name> left"));
            Assert.That(DiagReport.Scrub("PlayerBanner shows player 2", names), Is.EqualTo("PlayerBanner shows <name> 2"));
            Assert.That(DiagReport.Scrub("RAVI_K and RAVIS stay; ravi.k@mybank goes", names), Is.EqualTo("RAVI_K and RAVIS stay; <name><upi> goes"));
            // (a name with 6 digits in it goes whole: the names come before the digit rule)
            Assert.That(DiagReport.Scrub("hi WOLF123456", DiagReport.Names(new[] { "WOLF123456" })), Is.EqualTo("hi <name>"));
            Assert.That(DiagReport.Scrub("no names", null), Is.EqualTo("no names"));
        }

        [Test]
        public void NamesOf_Reads_The_Profiles_Names()
        {
            var game = new GameState(new MemoryFiles(), new TestClock(), null, new TestLog());
            GDict p = game.Profile;
            p["name"] = "WOLF KING";
            p["friends"] = new GDict { ["0123456789abcdef0123456789abcdef"] = new GDict { ["name"] = "RAVI" } };
            p["friend_in"] = new GDict { ["1123456789abcdef0123456789abcdef"] = new GDict { ["name"] = "ASHA", ["t"] = 1L } };
            p["friend_out"] = new GDict { ["2123456789abcdef0123456789abcdef"] = new GDict { ["name"] = "MEERA", ["t"] = 1L } };
            p["recent"] = new List<object> { new GDict { ["id"] = "3123456789abcdef0123456789abcdef", ["name"] = "KABIR", ["t"] = 1L } };
            p["blocked"] = new List<object> { new GDict { ["id"] = "4123456789abcdef0123456789abcdef", ["name"] = "", ["t"] = 1L } };
            p["muted"] = new List<object> { new GDict { ["id"] = "5123456789abcdef0123456789abcdef", ["name"] = "ANANYA", ["t"] = 1L } };
            Assert.That(DiagReport.NamesOf(game), Is.EqualTo(new[] { "WOLF KING", "ANANYA", "KABIR", "MEERA", "ASHA", "RAVI" }));
            Assert.That(DiagReport.NamesOf(null), Is.Empty);
        }

        [Test]
        public void A_Frame_Is_Normalised_The_Same_On_Every_Phone_And_Build()
        {
            Assert.That(DiagReport.NormaliseFrame("  at WolfArena.Game.Arena.NextRound (System.Int32 round) [0x00012] in <a1b2c3d4e5f60718293a4b5c6d7e8f90>:0"),
                Is.EqualTo("WolfArena.Game.Arena.NextRound"));
            Assert.That(DiagReport.NormaliseFrame("WolfArena.Game.Arena.NextRound () (at Assets/WolfArena/Scripts/Game/Arena/Arena.cs:123)"),
                Is.EqualTo("WolfArena.Game.Arena.NextRound"));
            Assert.That(DiagReport.NormaliseFrame("WolfArena.Game.Arena+<>c__DisplayClass12_0.<Update>b__3_0 (System.Int32 x) [0x0001a] in /build/src/Arena.cs:42"),
                Is.EqualTo("WolfArena.Game.Arena+<>c.<Update>b"));
            Assert.That(DiagReport.NormaliseFrame("System.Collections.Generic.Dictionary`2[TKey,TValue].TryInsert (TKey key, TValue value) (at <00000000000000000000000000000000>:0)"),
                Is.EqualTo("System.Collections.Generic.Dictionary[TKey,TValue].TryInsert"));
            Assert.That(DiagReport.NormaliseFrame("WolfArena.App.Pump:Update () (at Assets/WolfArena/Scripts/App/Pump.cs:30)"), Is.EqualTo("WolfArena.App.Pump.Update"));
            Assert.That(DiagReport.NormaliseFrame("WolfArena.Net.Foo+<Run>d__5.MoveNext ()"), Is.EqualTo("WolfArena.Net.Foo+<Run>d.MoveNext"));
            Assert.That(DiagReport.NormaliseFrame("WolfArena.Ui.Bar.<Draw>g__Edge|3_0 ()"), Is.EqualTo("WolfArena.Ui.Bar.<Draw>g__Edge"));
            Assert.That(DiagReport.NormaliseFrame("(wrapper managed-to-native) UnityEngine.Object.Destroy(UnityEngine.Object,single)"),
                Is.EqualTo("UnityEngine.Object.Destroy"));
            Assert.That(DiagReport.NormaliseFrame("WolfArena.Native.Call <0x7f12a4b6c8d0> ()"), Is.EqualTo("WolfArena.Native.Call"));
        }

        [Test]
        public void An_Exception_Report_Takes_Its_Type_And_Top_Five_Frames()
        {
            DiagReport r = DiagReport.ForException("NullReferenceException: Object reference not set to an instance of an object",
                UNITY_TRACE, new[] { "+1.0s I start" }, Phone(), 1765000000000, null);
            Assert.That(r.Kind, Is.EqualTo("exception"));
            Assert.That(r.Type, Is.EqualTo("NullReferenceException"));
            Assert.That(r.Frames, Is.EqualTo(new[]
            {
                "WolfArena.Game.Arena.NextRound", "WolfArena.Game.Arena+<>c.<Update>b", "System.Collections.Generic.Dictionary[TKey,TValue].TryInsert",
                "WolfArena.App.Pump.Update", "WolfArena.Net.Foo+<Run>d.MoveNext",
            }));
            Assert.That(r.Hash, Is.EqualTo(GStr.Left(GStr.Sha256Text("NullReferenceException\n" + string.Join("\n", r.Frames)), 16)));
            Assert.That(r.Hash, Does.Match("^[0-9a-f]{16}$"));
            Assert.That(r.Log, Is.EqualTo(new[] { "+1.0s I start" }));
            Assert.That(r.At, Is.EqualTo(1765000000000));
            Assert.That(r.Count, Is.EqualTo(1));
            Assert.That(DiagReport.TypeOf("System.InvalidOperationException: Collection was modified"), Is.EqualTo("System.InvalidOperationException"));
            Assert.That(DiagReport.TypeOf("something broke without a type"), Is.EqualTo("Exception"));
            Assert.That(DiagReport.TypeOf(null), Is.EqualTo("Exception"));
            Assert.That(DiagReport.FramesOf("Rethrow as ArgumentException: x\n--- End of inner exception stack trace ---\n\n  at A.B () [0x00001] in <x>:0\n"),
                Is.EqualTo(new[] { "A.B" }));
        }

        [Test]
        public void The_Hash_Holds_Across_Builds_And_Lines_But_Not_Across_Methods()
        {
            DiagReport a = DiagReport.ForException("NullReferenceException: a", UNITY_TRACE, null, Phone(), 1, null);
            string moved = UNITY_TRACE.Replace("Arena.cs:123", "Arena.cs:140").Replace("DisplayClass12_0", "DisplayClass14_1").Replace("b__3_0", "b__7_2")
                .Replace("d__5", "d__9");
            DiagReport b = DiagReport.ForException("NullReferenceException: another message", moved, new[] { "x" }, Phone(), 2, null);
            string mono = "  at WolfArena.Game.Arena.NextRound (System.Int32 round) [0x00012] in <a1b2c3d4e5f60718293a4b5c6d7e8f90>:0\n" +
                "  at WolfArena.Game.Arena+<>c__DisplayClass12_0.<Update>b__3_0 () [0x00001] in <a1b2c3d4e5f60718293a4b5c6d7e8f90>:0\n" +
                "  at System.Collections.Generic.Dictionary`2[TKey,TValue].TryInsert (TKey key, TValue value) [0x0007e] in <x>:0\n" +
                "  at WolfArena.App.Pump.Update () [0x00000] in <x>:0\n  at WolfArena.Net.Foo+<Run>d__5.MoveNext () [0x00002] in <x>:0\n";
            DiagReport c = DiagReport.ForException("NullReferenceException: a", mono, null, Phone(), 3, null);
            DiagReport d = DiagReport.ForException("NullReferenceException: a", UNITY_TRACE.Replace("NextRound", "FirstRound"), null, Phone(), 4, null);
            DiagReport e = DiagReport.ForException("ArgumentException: a", UNITY_TRACE, null, Phone(), 5, null);
            Assert.That(b.Hash, Is.EqualTo(a.Hash));
            Assert.That(c.Hash, Is.EqualTo(a.Hash));
            Assert.That(d.Hash, Is.Not.EqualTo(a.Hash));
            Assert.That(e.Hash, Is.Not.EqualTo(a.Hash));
        }

        [Test]
        public void An_Exit_Report_Has_No_Frames_And_Its_Hash_Is_Kind_Reason_Scene_Ver()
        {
            DiagReport r = DiagReport.ForExit("anr", "6", "Input dispatching timed out (user 0 com.example/.Main, ip 10.1.2.3)",
                new[] { "+3.0s I a", "+4.0s W b" }, Phone(), 1765000000000, null);
            Assert.That(r.Kind, Is.EqualTo("anr"));
            Assert.That(r.Type, Is.EqualTo(""));
            Assert.That(r.Frames, Is.Empty);
            Assert.That(r.Reason, Is.EqualTo("Input dispatching timed out (user 0 com.example/.Main, ip <ip>)"));
            Assert.That(r.Hash, Is.EqualTo(GStr.Left(GStr.Sha256Text("anr|6|Arena|1.15.0"), 16)));
            DiagDevice other = Phone();
            other.Scene = "Lobby";
            Assert.That(DiagReport.ForExit("anr", "6", null, null, other, 1, null).Hash, Is.Not.EqualTo(r.Hash));
            Assert.That(DiagReport.ForExit("killed", "", null, null, Phone(), 1, null).Hash, Is.EqualTo(GStr.Left(GStr.Sha256Text("killed||Arena|1.15.0"), 16)));
            Assert.That(DiagReport.ForExit("exception", "", null, null, Phone(), 1, null), Is.Null);
            Assert.That(DiagReport.ForExit("reboot", "", null, null, Phone(), 1, null), Is.Null);
        }

        [Test]
        public void KindOf_Reads_Androids_Exit_Reasons()
        {
            Assert.That(DiagReport.KindOf(4, 0, 400, false), Is.EqualTo("crash"));
            Assert.That(DiagReport.KindOf(5, 0, 400, false), Is.EqualTo("native"));
            Assert.That(DiagReport.KindOf(6, 0, 400, false), Is.EqualTo("anr"));
            Assert.That(DiagReport.KindOf(7, 0, 400, false), Is.EqualTo("start_fail"));
            Assert.That(DiagReport.KindOf(3, 0, 100, false), Is.EqualTo("oom"));
            Assert.That(DiagReport.KindOf(3, 0, 200, false), Is.EqualTo("oom"));
            Assert.That(DiagReport.KindOf(3, 0, 230, true), Is.Null);
            Assert.That(DiagReport.KindOf(2, 9, 125, false), Is.EqualTo("killed"));
            Assert.That(DiagReport.KindOf(2, 9, 400, true), Is.Null);
            Assert.That(DiagReport.KindOf(2, 15, 100, true), Is.Null);
            Assert.That(DiagReport.KindOf(9, 0, 100, false), Is.EqualTo("killed"));
            Assert.That(DiagReport.KindOf(9, 0, 300, false), Is.Null);
            Assert.That(DiagReport.KindOf(0, 0, 400, true), Is.EqualTo("killed"));
            Assert.That(DiagReport.KindOf(0, 0, 100, false), Is.Null);
            foreach (int skipped in new[] { 1, 8, 10, 11, 12, 13, 14, 15, 16, 17, 18 })
                Assert.That(DiagReport.KindOf(skipped, 9, 100, true), Is.Null, skipped.ToString(CultureInfo.InvariantCulture));
        }

        [Test]
        public void Fields_Are_Held_To_What_Wa_Diag_Takes()
        {
            var device = new DiagDevice
            {
                Ver = "1.15.0-unity.1", Code = 0, Os = "Android 13 / API-33 (TP1A.220624.014/A145FXXU1AWA2)", Api = 140,
                Model = "Xiaomi 2201117TG/华为 Phone with a very long model name indeed", Gfx = "OpenGLES3 0123456789abcdef", Mem = 100000,
                Scene = "Arena-1 (copy)",
            };
            DiagReport r = DiagReport.ForException("Bad Type Name: x", "", null, device, -5, null);
            Assert.That(r.Ver, Is.EqualTo("1.15.0"));
            Assert.That(r.Code, Is.EqualTo(BuildInfo.VersionCode));
            Assert.That(r.Os, Is.EqualTo("Android 13 / API-33 (TP1"));
            Assert.That(r.Api, Is.EqualTo(99));
            Assert.That(r.Model, Is.EqualTo("Xiaomi 2201117TG___ Phone with a very lo"));
            Assert.That(r.Gfx, Is.EqualTo("OpenGLES3 <id>"));
            Assert.That(r.Mem, Is.EqualTo(65536));
            Assert.That(r.Scene, Is.EqualTo("Arena_1__copy_"));
            Assert.That(r.Type, Is.EqualTo("Exception"));
            Assert.That(r.At, Is.EqualTo(0));
            Assert.That(DiagReport.Parse(r.ToJson()), Is.Not.Null, "wa-diag takes it");
        }

        /// The installed version's name as wa-diag takes a version: the 2 to 4 numbers it begins with; a name that begins
        /// with none (null here) is the build's own version.
        [TestCase("1.15.0", "1.15.0")]
        [TestCase("2.0", "2.0")]
        [TestCase("1.15.0.7", "1.15.0.7")]
        [TestCase("1.15.0-unity.3", "1.15.0")]
        [TestCase("1.15.0-unity.3-LIVETEST", "1.15.0")]
        [TestCase("1.15.0.7.9", "1.15.0.7")]
        [TestCase("", null)]
        [TestCase(null, null)]
        [TestCase("7", null)]
        [TestCase("v1.15.0", null)]
        [TestCase("1.2026", null)]
        public void The_Version_Is_The_Numbers_Of_The_Installed_Name(string name, string ver)
        {
            DiagDevice device = Phone();
            device.Ver = name;
            DiagReport r = DiagReport.ForException("NullReferenceException: x", UNITY_TRACE, null, device, 1765000000000, null);
            Assert.That(r.Ver, Is.EqualTo(ver ?? BuildInfo.Version));
            Assert.That(DiagReport.Parse(r.ToJson()), Is.Not.Null, "wa-diag takes it");
        }

        /// Two releases: an exception's group is one for both, and the later one's report carries the later code (wa-diag
        /// opens a FIXED group again from its fixed_in on); an exit has no frames, so its group is its own release's, a test
        /// build's the release's it is made of.
        [Test]
        public void A_Later_Releases_Report_Says_Its_Own_Code()
        {
            DiagDevice first = Phone(), later = Phone(), test = Phone();
            first.Ver = "1.15.0";
            first.Code = 33;
            later.Ver = "1.16.0";
            later.Code = 34;
            test.Ver = "1.15.0-unity.3";
            test.Code = 1003;
            DiagReport was = DiagReport.ForException("NullReferenceException: x", UNITY_TRACE, null, first, 1, null);
            DiagReport back = DiagReport.ForException("NullReferenceException: x", UNITY_TRACE, null, later, 2, null);
            Assert.That(back.Hash, Is.EqualTo(was.Hash), "one group");
            Assert.That(was.Code, Is.EqualTo(33));
            Assert.That(back.Code, Is.EqualTo(34));
            string exit = DiagReport.ForExit("native", "5", null, null, first, 1, null).Hash;
            Assert.That(DiagReport.ForExit("native", "5", null, null, later, 2, null).Hash, Is.Not.EqualTo(exit), "its own release's");
            Assert.That(DiagReport.ForExit("native", "5", null, null, test, 3, null).Hash, Is.EqualTo(exit), "the version without its suffix");
        }

        [Test]
        public void The_Json_Is_At_Most_8192_Bytes_The_Oldest_Log_Lines_Going_First()
        {
            var log = new List<string>();
            for (int i = 0; i < 60; i++)
                log.Add("+" + i.ToString(CultureInfo.InvariantCulture) + ".0s W " + new string('x', 10) + new StringBuilder().Insert(0, "😀", 200));
            DiagReport r = DiagReport.ForException("NullReferenceException: x", UNITY_TRACE, log, Phone(), 1765000000000, null);
            Assert.That(r.Log.Count, Is.EqualTo(DiagReport.LOG_MAX));
            Assert.That(r.Log[0], Does.StartWith("+10.0s W "));
            Assert.That(DiagReport.CodePoints(r.Log[0]), Is.EqualTo(DiagReport.LINE_MAX));
            string json = r.ToJson();
            Assert.That(Encoding.UTF8.GetByteCount(json), Is.LessThanOrEqualTo(DiagReport.MAX_BYTES));
            DiagReport back = DiagReport.Parse(json);
            Assert.That(back, Is.Not.Null);
            Assert.That(back.Log.Count, Is.InRange(1, 49));
            Assert.That(back.Log[back.Log.Count - 1], Does.StartWith("+59.0s W "));
            Assert.That(back.Frames, Is.EqualTo(r.Frames));
            Assert.That(back.Hash, Is.EqualTo(r.Hash));
            Assert.That(r.Log.Count, Is.EqualTo(DiagReport.LOG_MAX), "the report itself keeps its lines");
        }

        [Test]
        public void The_Json_Reads_Back_And_What_Wa_Diag_Refuses_Does_Not()
        {
            DiagReport r = DiagReport.ForException("NullReferenceException: x", UNITY_TRACE, new[] { "+1.0s I a" }, Phone(), 1765000000000, null);
            string json = r.ToJson();
            Assert.That(json, Does.StartWith("{\"api\":33,\"app\":\"unity\",\"at\":1765000000000,\"code\":33,\"count\":1,\"frames\":[\"WolfArena.Game.Arena.NextRound\","));
            Assert.That(json, Does.Contain("\"kind\":\"exception\",\"log\":[\"+1.0s I a\"],\"mem\":3800,\"model\":\"SM-A145F\",\"os\":\"Android 13\",\"reason\":\"\",\"scene\":\"Arena\""));
            Assert.That(json, Does.EndWith("\"type\":\"NullReferenceException\",\"v\":1,\"ver\":\"1.15.0\"}"));
            DiagReport back = DiagReport.Parse(json);
            Assert.That(back.ToJson(), Is.EqualTo(json));
            Assert.That(DiagReport.Parse(json.Replace("\"v\":1", "\"v\":2")), Is.Null);
            Assert.That(DiagReport.Parse(json.Replace("\"kind\":\"exception\"", "\"kind\":\"reboot\"")), Is.Null);
            Assert.That(DiagReport.Parse(json.Replace("\"ver\":\"1.15.0\"", "\"ver\":\"1.15.0-unity.1\"")), Is.Null);
            Assert.That(DiagReport.Parse(json.Replace("\"count\":1", "\"count\":1001")), Is.Null);
            Assert.That(DiagReport.Parse(json.Replace("\"count\":1", "\"count\":1.5")), Is.Null);
            Assert.That(DiagReport.Parse(json.Replace("\"model\":\"SM-A145F\"", "\"model\":\"SM/A145F\"")), Is.Null);
            Assert.That(DiagReport.Parse(json.Replace("\"hash\":\"" + r.Hash + "\"", "\"hash\":\"" + GStr.ToUpper(r.Hash) + "x\"")), Is.Null);
            Assert.That(DiagReport.Parse(json.Replace(",\"reason\":\"\"", "")), Is.Not.Null, "reason is optional");
            Assert.That(DiagReport.Parse("[]"), Is.Null);
            Assert.That(DiagReport.Parse("{\"v\":1"), Is.Null);
            Assert.That(DiagReport.Parse(null), Is.Null);
        }

        [Test]
        public void The_Chat_Voice_And_Social_Codes_Lines_Never_Enter_The_Ring()
        {
            foreach (string line in new[]
            {
                "VOICE ch=group mic=OPEN spk=ON capturing=true sent=10 heard=4 talkers=1",
                "voice: no input",
                "[LoneWolf] chat not saved: chat.json is read-only in this version",
                "Cloud: not a topic the relay takes: wa/u/0123456789abcdef0123456789abcdef/x",
                "Cloud: no more than 40 subscriptions on the relay: wa/g/abc is not listened to",
                "Chat: RAVI said hello", "[LoneWolf] Talk: who=x", "WolfArena: friend request from ASHA", "Group invite from KABIR",
                "invite: q-0123", "FRIENDS: 3",
            })
                Assert.That(DiagReport.Denied(line), Is.True, line);
            foreach (string line in new[]
            {
                "[LoneWolf] snapshot user: 3 files", "WolfArena: scene Arena has no entry registered (SceneEntry.Register): it stays empty",
                "NullReferenceException: Object reference not set to an instance of an object", "[LoneWolf] relay: live writes off in this build",
                "Cloud: a deferred call failed: x", "", null, "cha", "[LoneWolf] ",
            })
                Assert.That(DiagReport.Denied(line), Is.False, line ?? "null");
        }
    }
}
