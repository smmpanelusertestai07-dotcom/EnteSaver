// The test-world build: Assets/WolfArena/Scripts/Server/TestWorldBuild.cs (WolfArena.Server). THE TEST-WORLD BUILD: one
// marked test APK whose servers are the private test world its build names (WolfArena.Core.TestWorldUrl: our own servers'
// code on one machine of ours, with their own empty database, their own keys and no money) and nothing else, for real
// online matches between two test phones. Not in Godot (Tools/ported_from/unity_only.txt).
// Only the scripting define BuildInfo.TestWorldDefine turns it on (ServerConfig.TestWorld, and RelayConfig.TestWorld for
// the relay), which the release mode sets for the one build Tools/build_apk.sh --test-world asks for; Tools/check_project.py
// and ProjectSetup.Check refuse that define in the project. ServerConfig.LiveWrites and LiveTest stay false in it. It is an
// app of its own (BuildInfo.TestWorldPackage, TestWorldLabel) with Unity's debug key, never the release's.
// WHERE ITS CALLS GO, whatever a server, a screen or the environment says:
//   - the accounts' server is TestWorldUrl.BaseUrl (ServerApi.BaseUrl), and a call's signature covers the path from /v1 on:
//     the world's front takes the gate off before the server sees the call (ServerApi.BasePath is "");
//   - the relay is TestWorldUrl.RelayUrl (RelayConfig), a seat's match room one under TestWorldUrl.MatchUrls;
//   - nothing else leaves the app: ServerConfig.MayOpen is asked where each request and each socket is made (UnityHttp,
//     StatusProbe, UnityWebSocketPeer), a redirect is never followed, a raw socket (the local network's play) looks no name
//     up, no web page is opened (ServerConfig.MayOpenPage; ServerApi.UpdateUrl is ""), and crash reports stay on the phone
//     (ServerConfig.DiagTarget is ""). Tests/Server/OpenPlacesTests.cs lists every place that opens something.
// WHAT IT SENDS THERE: every call of the game but the money's (Calls: hello, the reads, every match ticket but a paid
// challenge's, player reports, the INBOX and SUPPORT, the restore copy, the cups without an entry). The money parts read as
// switched off whatever the world says (MoneyOff, which ServerApi.Feature asks), so they stay hidden as a switched-off paid
// part does (the owner's rule W03). A call that is on no list here is refused, so a new one of the game must be decided
// here first (TestWorldBuildTests holds the lists to the paths the scripts name).
// THE SECOND KIND, WITH MONEY (BuildInfo.TestWorldMoneyDefine beside the first define, never alone: MoneyOn): the same build in
// all but this: it sends its own world the calls of MoneyCalls, MoneyCall says the ones with an id, a ticket with a tid and a
// sign-up for a cup with an entry too, and the money parts are what the world says. That world's coins are test coins and it
// pays nothing out, but its shop takes real rupees: the pages say both (CoinsTexts.TestMoney), and the banner says TEST COINS.
// WITHOUT A WORLD (the build carries no address, or one TestWorldUrl refuses) it sends nothing at all, not even
// GET /v1/status, and its banner says why (BannerText).
// Its marker: the APK's version name and the login's version label end in BuildInfo.TestWorldSuffix (ReleaseMode; Label), a
// banner says Banner on every screen (App's TestWorldStart), and its start writes one line to the log (Begin). No line, no
// screen and no message ever holds the world's address: it is a secret.
// Tests: Tests/Server/TestWorldBuildTests.cs (the rules, in every build), Dotnet/WolfArena.TestWorldBuild.Tests (the
// build's own code, with the define on), Dotnet/WolfArena.TestWorldMoneyBuild.Tests (.. and with both).
#if WA_TEST_WORLD_MONEY && !WA_TEST_WORLD
#error The test-world build's money define never stands alone: only the release mode sets it, beside the test-world define.
#endif
using System;
using System.Collections.Generic;
using WolfArena.Core;

namespace WolfArena.Server
{
    /// <summary>The rules of the test-world build: see the file's head.</summary>
    public static class TestWorldBuild
    {
        /// <summary>This build is the kind with money: both defines are on (neither does anything of this alone).</summary>
        public const bool MoneyOn = ServerConfig.TestWorld && ServerConfig.TestWorldMoney;

        /// <summary>What every screen of such a build shows, and the start of the line its start writes to the log.</summary>
        public static string Banner => BannerIn(MoneyOn);

        /// <summary>Banner of the kind with (`money`) or without money (this and the other ..In: the tests ask both kinds).</summary>
        public static string BannerIn(bool money) => money ? BuildInfo.TestWorldMoneyBanner : BuildInfo.TestWorldBanner;

        // the calls it sends its world: the method and the path without its query (the ticket's body is TicketRefusal's)
        static readonly HashSet<string> Calls = new HashSet<string>(StringComparer.Ordinal)
        {
            "GET " + ServerConfig.StatusPath, "POST /v1/hello", "GET /v1/me", "GET /v1/lobby", "POST " + LiveTestBuild.TicketPath,
            "POST /v1/reports/send", "GET /v1/reports",
            "GET /v1/notes", "POST /v1/notes/read", "GET /v1/support", "POST /v1/support/send", "POST /v1/support/read",
            "POST /v1/restore/find", "POST /v1/restore/save", "POST /v1/restore/forget",
            "GET " + CupsRules.PATH,
        };

        // the money's calls, which the kind with money alone sends its world: again the method and the exact path. Those with an id in
        // their path: MoneyCall. The server's other money calls, which the game never makes, are on no list, so they are never sent.
        static readonly HashSet<string> MoneyCalls = new HashSet<string>(StringComparer.Ordinal)
        {
            "POST " + ServerApi.ADULT_PATH, "POST /v1/buy", "GET /v1/tx", "POST /v1/withdraw", "POST /v1/gift", "GET /v1/gift/limits",
            "POST /v1/recover", "POST " + NewRecoveryCode.ASK, "POST " + NewRecoveryCode.SAVED, "GET /v1/t/open", "POST " + RoomTexts.PAID_PATH,
        };

        // an order's state (GET ORDER + its id) and a paid challenge: GET CHALLENGE + its id, POST .. + "/" + one of the steps
        const string ORDER = "/v1/buy/", CHALLENGE = "/v1/t/";
        static readonly HashSet<string> ChallengeSteps = new HashSet<string>(StringComparer.Ordinal)
        {
            "join", "leave", "kick", "cancel", "invite", "start", "beat", "result",
        };

        // what is money's (each path and everything under it): without money never sent, whatever the world says
        static readonly string[] Money = { "/v1/buy", "/v1/tx", "/v1/withdraw", "/v1/gift", "/v1/recover", "/v1/recovery", "/v1/pay", "/v1/t", "/v1/adult" };

        /// <summary>
        /// Whether such a build sends this call at all (its method and its path from /v1 on, any query aside), compared
        /// exactly (ordinal): Calls. The ticket's body is Refusal's.
        /// </summary>
        public static bool PathAllowed(string method, string path) => PathAllowedIn(MoneyOn, method, path);

        /// <summary>PathAllowed in the kind with (`money`: MoneyCalls, MoneyCall) or without money.</summary>
        public static bool PathAllowedIn(bool money, string method, string path)
        {
            if (method == null || path == null)
                return false;
            string p = WithoutQuery(path), call = method + " " + p;
            return Calls.Contains(call) || IsCupCall(method, p) || (money && (MoneyCalls.Contains(call) || MoneyCall(method, p)));
        }

        /// <summary>The money's calls that name one order or one challenge: its id as the server writes it, and nothing else.</summary>
        static bool MoneyCall(string method, string path)
        {
            if (path.StartsWith(ORDER, StringComparison.Ordinal))
            {
                string oid = path.Substring(ORDER.Length);
                return method == "GET" && oid.Length == 26 && oid.StartsWith("WA", StringComparison.Ordinal) && AllOf(oid.Substring(2), "0123456789ABCDEF");
            }
            if (!path.StartsWith(CHALLENGE, StringComparison.Ordinal))
                return false;
            string rest = path.Substring(CHALLENGE.Length);
            int slash = rest.IndexOf('/');
            string tid = slash < 0 ? rest : rest.Substring(0, slash);
            if (tid.Length != 16 || !AllOf(tid, "0123456789abcdef"))
                return false;
            return slash < 0 ? method == "GET" : method == "POST" && ChallengeSteps.Contains(rest.Substring(slash + 1));
        }

        static bool AllOf(string text, string letters)
        {
            foreach (char c in text)
            {
                if (letters.IndexOf(c) < 0)
                    return false;
            }
            return true;
        }

        /// <summary>The cups' calls (CupsApi.cs): GET /v1/cup/&lt;cid&gt; and its five steps (the list is in Calls). Without money no cup
        /// with an entry is joined (Refusal), and the match of a cup comes through the ticket (TicketRefusal).</summary>
        static bool IsCupCall(string method, string path)
        {
            if (!path.StartsWith(CupsRules.CUP_PATH, StringComparison.Ordinal))
                return false;
            string rest = path.Substring(CupsRules.CUP_PATH.Length);
            int slash = rest.IndexOf('/');
            if (!CupsData.IsId(slash < 0 ? rest : rest.Substring(0, slash)))
                return false;
            if (slash < 0)
                return method == "GET";
            string step = rest.Substring(slash + 1);
            return method == "POST" && (step == CupsRules.JOIN || step == CupsRules.LEAVE || step == CupsRules.CHECK_IN || step == CupsRules.READY || step == CupsRules.STOP);
        }

        /// <summary>Whether a path (any query aside) is one of the money's: buying, the ledger, withdrawing, gifts, the
        /// recovery code, paid rooms and challenges, and the question before them (ServerApi.ADULT_PATH).</summary>
        public static bool IsMoneyPath(string path)
        {
            string p = WithoutQuery(path ?? "");
            foreach (string money in Money)
            {
                if (p.StartsWith(money, StringComparison.Ordinal) && (p.Length == money.Length || p[money.Length] == '/'))
                    return true;
            }
            return false;
        }

        static string WithoutQuery(string path)
        {
            int query = path.IndexOf('?');
            return query >= 0 ? path.Substring(0, query) : path;
        }

        /// <summary>
        /// Why such a build does not send this call to the server at `baseUrl` ("" it does): there is no world, that server
        /// is not its world, the call is the money's or on no list, or its ticket is a paid challenge's (`body`, the call's
        /// JSON object). Never the address.
        /// </summary>
        public static string Refusal(string method, string path, string baseUrl, GDict body) => RefusalIn(MoneyOn, method, path, baseUrl, body);

        /// <summary>Refusal in the kind with (`money`) or without money.</summary>
        public static string RefusalIn(bool money, string method, string path, string baseUrl, GDict body)
        {
            string why = PathRefusalIn(money, method, path, baseUrl);
            if (why.Length != 0)
                return why;
            string p = WithoutQuery(path);
            if (!money && IsCupCall(method, p) && p.EndsWith("/" + CupsRules.JOIN, StringComparison.Ordinal) && !(body?.Get("entry") is long entry && entry == 0))
                return "a cup with an entry: money is off in the test-world build";
            return p == LiveTestBuild.TicketPath ? TicketRefusalIn(money, body) : "";
        }

        /// <summary>Refusal without the ticket's body: where ServerConfig.MaySend asks, which has none.</summary>
        public static string PathRefusal(string method, string path, string baseUrl) => PathRefusalIn(MoneyOn, method, path, baseUrl);

        /// <summary>PathRefusal in the kind with (`money`) or without money.</summary>
        public static string PathRefusalIn(bool money, string method, string path, string baseUrl)
        {
            if (!TestWorldUrl.Has)
                return "no test world: nothing is sent";
            if (!string.Equals(baseUrl, TestWorldUrl.BaseUrl, StringComparison.Ordinal))
                return "another server than this build's test world";
            if (!money && IsMoneyPath(path))
                return (method ?? "") + " " + WithoutQuery(path) + ": money is off in the test-world build";
            if (!PathAllowedIn(money, method, path))
                return (method ?? "") + " " + WithoutQuery(path ?? "") + ": not on the test-world build's list of calls";
            return "";
        }

        /// <summary>
        /// Why a match ticket's ask (its JSON object) is not one such a build sends ("" it is), read as wa-api reads it
        /// (src/match.js askOfBody): one with a tid is a paid challenge's room, unless it says that it is a cup's match (which
        /// this build joins without an entry alone: Refusal); every other one goes (a quick match, a custom room, {leave: true}).
        /// The kind with money sends each.
        /// </summary>
        public static string TicketRefusal(GDict body) => TicketRefusalIn(MoneyOn, body);

        /// <summary>TicketRefusal in the kind with (`money`) or without money.</summary>
        public static string TicketRefusalIn(bool money, GDict body)
        {
            if (body == null)
                return "a match ticket's ask with no body";
            if (body.Get("leave") is bool leave && leave)
                return "";
            return !money && body.Has("tid") && !(body.Get("cup") is bool cup && cup) ? "a paid challenge's room: money is off in the test-world build" : "";
        }

        /// <summary>The money parts such a build keeps switched off whatever its world says (the live-test build's:
        /// LiveTestBuild.MoneyOff); the kind with money none: there they are what its world says.</summary>
        public static bool MoneyOff(string feature) => MoneyOffIn(MoneyOn, feature);

        /// <summary>MoneyOff in the kind with (`money`) or without money.</summary>
        public static bool MoneyOffIn(bool money, string feature) => !money && LiveTestBuild.MoneyOff(feature);

        // why the build has no world ("" it has one): Begin's, for the banner
        static volatile string problem = "";

        /// <summary>
        /// The test-world build's start (App's TestWorldStart, before the first scene and so before any call): the world is
        /// the one the build carries (`addressText`: BuildInfo.TestWorldResource's text, null when it has none), and the one
        /// line its start writes to the log is returned: StartLine, or why there is no world. `versionName`: the APK's.
        /// </summary>
        public static string Begin(string addressText, string versionName)
        {
            problem = TestWorldUrl.Take(addressText);
            return problem.Length == 0 ? StartLine(versionName)
                : "WolfArena: " + Banner + " (" + (versionName ?? "") + "): " + problem + ", so nothing is sent";
        }

        /// <summary>The line of a build that has its world (`versionName`: the APK's version name).</summary>
        public static string StartLine(string versionName) => StartLineIn(MoneyOn, versionName);

        /// <summary>StartLine of the kind with (`money`) or without money.</summary>
        public static string StartLineIn(bool money, string versionName) =>
            "WolfArena: " + BannerIn(money) + " (" + (versionName ?? "") + "): talks to the private test world https://<host hidden> only, "
            + "never to a live server; " + (money ? "with money: test coins, nothing is paid out, buying takes real rupees" : "no money");

        /// <summary>
        /// What the banner on every screen of such a build says: Banner, and without a world, on a second line, the plain
        /// words why (so the first screen says why nothing works).
        /// </summary>
        public static string BannerText() => problem.Length == 0 ? Banner : Banner + "\nno online play: " + problem + ". Build it again with its address";

        /// <summary>
        /// The version the game shows (`version`: BuildInfo.Version, the login's label) with the test-world marker
        /// (BuildInfo.TestWorldSuffix) in such a build (ServerConfig.TestWorld), as it is in every other build.
        /// </summary>
        public static string Label(string version) => LabelIn(ServerConfig.TestWorld, version);

        /// <summary>Label for a build with (`testWorld`) or without the test-world define (the tests ask both).</summary>
        public static string LabelIn(bool testWorld, string version) => testWorld ? (version ?? "") + BuildInfo.TestWorldSuffix : version ?? "";
    }
}
