// Assembly WolfArena.Server.Tests (engine-free, also under dotnet): the phone's log in a release build (Server/Diag/
// LogScrub.cs, the sp-secure lane): which players filter and scrub it, a log call's text in the invariant culture, and
// that no line keeps an e-mail, a UPI id, an IP address, a URL's query, the app's folder, a recovery code, an id, a token,
// a long number or a player's name, nor a line of an exception's stack text that is not a frame (Java's own lines at the
// head of an AndroidJavaException's), which the crash report never takes for a frame either (DiagReport.FramesOf). App's
// ReleaseLog (the handler on Unity's log): Tests/App/ReleaseLogTests.cs.
using System;
using System.Globalization;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Server.Tests
{
    [Category("Golden")]
    public sealed class LogScrubTests
    {
        [Test]
        public void OnlyAReleaseOrAHardenedPlayerScrubsItsLog()
        {
            Assert.That(LogScrub.AppliesTo(BuildInfo.ReleasePackage, false, false), Is.True, "the release");
            Assert.That(LogScrub.AppliesTo("com.lonewolf.arena.unity", true, false), Is.True, "a hardened test APK");
            Assert.That(LogScrub.AppliesTo("com.lonewolf.arena.unity", false, false), Is.False, "a test APK");
            Assert.That(LogScrub.AppliesTo("com.lonewolf.arena.unity.goldens", false, false), Is.False, "the goldens APK");
            Assert.That(LogScrub.AppliesTo(BuildInfo.ReleasePackage, true, true), Is.False, "the Editor");
            Assert.That(LogScrub.AppliesTo(null, false, false), Is.False);
        }

        [Test]
        public void ALogCallsTextIsUnitysInTheInvariantCulture()
        {
            Assert.That(LogScrub.Format("{0}", new object[] { "as it is {1}" }), Is.EqualTo("as it is {1}"));
            var before = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = new CultureInfo("de-DE");
                Assert.That(LogScrub.Format("fps {0} at {1}", new object[] { 59.5, 1.25f }), Is.EqualTo("fps 59.5 at 1.25"));
            }
            finally
            {
                CultureInfo.CurrentCulture = before;
            }
            Assert.That(LogScrub.Format("a {{b}}", null), Is.EqualTo("a {b}"), "as string.Format with no arguments");
            Assert.That(LogScrub.Format("a {1}", new object[] { "x" }), Is.EqualTo("a {1}"), "arguments that do not fit");
            Assert.That(LogScrub.Format(null, new object[] { "x" }), Is.EqualTo(""));
            Assert.That(LogScrub.Format("v {0}", new object[] { new Throws() }), Is.EqualTo("v {0}"), "an argument that throws");
            Assert.That(LogScrub.Format("{0}", new object[] { null }), Is.EqualTo(""));
        }

        sealed class Throws
        {
            public override string ToString() => throw new InvalidOperationException("no text");
        }

        [Test]
        public void NoLineKeepsAPlayersData()
        {
            var names = DiagReport.Names(new[] { "Ravi Kumar", "WolfQueen" });
            string[,] cases =
            {
                { "login failed for ravi.k@example.com", "login failed for <email>" },
                { "paid to ravi.k@mybank", "paid to <upi>" },
                { "relay 203.0.113.7:443 closed", "relay <ip>:443 closed" },
                { "GET https://wa-api.example.test/v1/me?token=abc", "GET https://wa-api.example.test/v1/me?<q>" },
                { "saved /data/user/0/com.lonewolf.arena/files/profile.json", "saved <app>/files/profile.json" },
                { "recovery ABCD-EFGH-JKLM shown", "recovery <code> shown" },
                { "account 3f2a9c4b7e1d8a6f joined", "account <id> joined" },
                { "key MIIBIjANBgkqhkiG9w0BAQEFAAOC0 read", "key <tok> read" },
                { "phone 9876543210 linked", "phone <n> linked" },
                { "Ravi Kumar beat WolfQueen 5-3", "<name> beat <name> 5-3" },
            };
            for (int i = 0; i < cases.GetLength(0); i++)
                Assert.That(LogScrub.Line(cases[i, 0], names), Is.EqualTo(cases[i, 1]), cases[i, 0]);
            Assert.That(LogScrub.Line("[LoneWolf] match over, 3 kills", names), Is.EqualTo("[LoneWolf] match over, 3 kills"), "nothing to take out");
        }

        [Test]
        public void ALineBreakStaysOneAndEveryLineIsScrubbed()
        {
            Assert.That(LogScrub.Line("first a@b.co\nsecond 203.0.113.7\r\nthird", null),
                Is.EqualTo("first <email>\nsecond <ip>\nthird"));
            Assert.That(LogScrub.Line("", null), Is.EqualTo(""));
            Assert.That(LogScrub.Line(null, null), Is.EqualTo(""));
            Assert.That(LogScrub.Line("tab\there", null), Is.EqualTo("tab here"), "what does not print is a space");
        }

        [Test]
        public void AnExceptionsMessageIsRewrittenOnlyWhenItCarriesSomething()
        {
            Assert.That(LogScrub.ExceptionMessage("Object reference not set to an instance of an object", null), Is.Null);
            Assert.That(LogScrub.ExceptionMessage("no profile for ravi.k@example.com", null), Is.EqualTo("no profile for <email>"));
            Assert.That(LogScrub.ExceptionMessage("Ravi Kumar left", DiagReport.Names(new[] { "Ravi Kumar" })), Is.EqualTo("<name> left"));
            Assert.That(LogScrub.ExceptionMessage("", null), Is.Null);
            Assert.That(LogScrub.ExceptionMessage(null, null), Is.Null);
        }

        [Test]
        public void ARewrittenExceptionsCrashReportKeepsTheOriginalType()
        {
            // Unity's condition text of an exception App's ReleaseLog rewrote (its ScrubbedException, message "Type: Message").
            const string condition = "ScrubbedException: KeyNotFoundException: The given key '<ip>' was not present in the dictionary.";
            Assert.That(condition.StartsWith(LogScrub.WrapperPrefix, StringComparison.Ordinal), Is.True);
            Assert.That(LogScrub.Unwrapped(condition), Is.EqualTo("KeyNotFoundException: The given key '<ip>' was not present in the dictionary."));
            Assert.That(DiagReport.TypeOf(condition), Is.EqualTo("KeyNotFoundException"));
            Assert.That(DiagReport.TypeOf("ScrubbedException: InvalidOperationException"), Is.EqualTo("InvalidOperationException"),
                "an original without a message");
            Assert.That(DiagReport.TypeOf("System.InvalidOperationException: Collection was modified"), Is.EqualTo("System.InvalidOperationException"),
                "any other condition as before");
            Assert.That(LogScrub.Unwrapped("NullReferenceException: x"), Is.EqualTo("NullReferenceException: x"));
            Assert.That(LogScrub.Unwrapped(null), Is.EqualTo(""));
            Assert.That(DiagReport.TypeOf(null), Is.EqualTo("Exception"));

            var device = new DiagDevice { Os = "Android 13", Api = 33, Model = "Pixel 7", Gfx = "Vulkan", Mem = 7800, Scene = "Lobby" };
            DiagReport wrapped = DiagReport.ForException(condition, "  at Ns.Friends.Find () [0x00000] in <00000000000000000000000000000000>:0",
                new string[0], device, 1, null);
            DiagReport plain = DiagReport.ForException("KeyNotFoundException: The given key 'x' was not present in the dictionary.",
                "  at Ns.Friends.Find () [0x00000] in <00000000000000000000000000000000>:0", new string[0], device, 1, null);
            Assert.That(wrapped.Type, Is.EqualTo("KeyNotFoundException"));
            Assert.That(wrapped.Hash, Is.EqualTo(plain.Hash), "the same bug groups as one on the server, rewritten or not");
        }

        /// <summary>An AndroidJavaException's stack text as Unity's AndroidJNISafe makes it: Java's own text
        /// (android.util.Log.getStackTraceString: the Java exception's "class: message", its frames, a "Caused by:" line for
        /// each cause, "... N more"), then the managed frames.</summary>
        const string JavaStack =
            "java.io.IOException: connect to 203.0.113.7 failed\n" +
            "\tat com.example.net.Link.open(Link.java:42)\n" +
            "\tSuppressed: java.io.IOException: retry from 198.51.100.4\n" +
            "Caused by: java.lang.SecurityException: denied for ravi.k@example.com\n" +
            "\tat com.example.net.Gate.check(Gate.java:7)\n" +
            "\t... 1 more\n" +
            "  at UnityEngine.AndroidJNISafe.CheckException () [0x00000] in <00000000000000000000000000000000>:0\n";

        [Test]
        public void AStackTextsLinesThatAreNotFramesAreScrubbedAndItsFramesKept()
        {
            var names = DiagReport.Names(new[] { "Ravi Kumar" });
            Assert.That(LogScrub.StackText(JavaStack, names), Is.EqualTo(
                "java.io.IOException: connect to <ip> failed\n" +
                "\tat com.example.net.Link.open(Link.java:42)\n" +
                "\tSuppressed: java.io.IOException: retry from <ip>\n" +
                "Caused by: java.lang.SecurityException: denied for <email>\n" +
                "\tat com.example.net.Gate.check(Gate.java:7)\n" +
                "\t... 1 more\n" +
                "  at UnityEngine.AndroidJNISafe.CheckException () [0x00000] in <00000000000000000000000000000000>:0\n"),
                "each line keeps its indent; the frames (\"at ...\") stay as they are, their ids too");
            Assert.That(LogScrub.StackText("Caused by: java.lang.IllegalStateException: no friend Ravi Kumar\n\tat a.B.c(B.java:1)", names),
                Is.EqualTo("Caused by: java.lang.IllegalStateException: no friend <name>\n\tat a.B.c(B.java:1)"), "the names too");

            const string managed = "  at Ns.Friends.Find (System.String id) [0x00012] in <a1b2c3d4e5f60718293a4b5c6d7e8f90>:0\n" +
                "  --- End of inner exception stack trace ---\n" +
                "  at Ns.Pump.Update () [0x00000] in <a1b2c3d4e5f60718293a4b5c6d7e8f90>:0";
            Assert.That(LogScrub.StackText(managed, names), Is.Null, "frames and separators only: as it is");
            Assert.That(LogScrub.StackText("java.io.IOException: closed\n\tat a.B.c(B.java:1)\n\t... 3 more\n", names), Is.Null,
                "Java's own lines with nothing to take out: as it is");
            Assert.That(LogScrub.StackText("", names), Is.Null);
            Assert.That(LogScrub.StackText(null, names), Is.Null);
        }

        [Test]
        public void ACrashReportNeverTakesAnExceptionsOwnLineForAFrame()
        {
            // Unity's text of the same stack (StackTraceUtility: every line trimmed, "at " taken off), as the crash log gets it
            const string unity = "java.io.IOException: connect to 203.0.113.7 failed\n" +
                "com.example.net.Link.open(Link.java:42)\n" +
                "Suppressed: java.io.IOException: retry from 198.51.100.4\n" +
                "Caused by: java.lang.SecurityException: denied for ravi.k@example.com\n" +
                "com.example.net.Gate.check(Gate.java:7)\n" +
                "... 1 more\n" +
                "UnityEngine.AndroidJNISafe.CheckException () (at <00000000000000000000000000000000>:0)\n";
            var device = new DiagDevice { Os = "Android 13", Api = 33, Model = "Pixel 7", Gfx = "Vulkan", Mem = 7800, Scene = "Lobby" };
            DiagReport r = DiagReport.ForException("AndroidJavaException: java.io.IOException: connect to 203.0.113.7 failed", unity,
                new string[0], device, 1, null);
            Assert.That(r.Type, Is.EqualTo("AndroidJavaException"));
            Assert.That(r.Frames, Is.EqualTo(new[] { "com.example.net.Link.open", "com.example.net.Gate.check", "UnityEngine.AndroidJNISafe.CheckException" }));
            string json = r.ToJson();
            Assert.That(json, Does.Not.Contain("203.0.113.7").And.Not.Contain("198.51.100.4").And.Not.Contain("ravi.k@example.com"));

            foreach (string line in new[]
            {
                "java.io.IOException: connect to 203.0.113.7 failed", "Caused by: java.lang.SecurityException: x", "Caused by: x",
                "Suppressed: java.io.IOException: y", "... 12 more", "NullReferenceException: Object reference not set",
            })
                Assert.That(DiagReport.ExceptionLine(line), Is.True, line);
            foreach (string line in new[]
            {
                "WolfArena.Game.Arena.NextRound (System.Int32 round) (at Assets/WolfArena/Scripts/Game/Arena/Arena.cs:123)",
                "WolfArena.App.Pump:Update () (at Assets/WolfArena/Scripts/App/Pump.cs:30)",
                "at A.B () [0x00001] in <x>:0", "com.example.net.Link.open(Link.java:42)",
                "System.Collections.Generic.Dictionary`2[TKey,TValue].TryInsert (TKey key, TValue value) (at <00000000000000000000000000000000>:0)",
                "", null,
            })
                Assert.That(DiagReport.ExceptionLine(line), Is.False, line ?? "null");
        }
    }
}
