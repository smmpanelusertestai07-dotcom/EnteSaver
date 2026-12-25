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
// WITHOUT A WORLD (the build carries no address, or one TestWorldUrl refuses) it sends nothing at all, not even
// GET /v1/status, and its banner says why (BannerText).
// Its marker: the APK's version name and the login's version label end in BuildInfo.TestWorldSuffix (ReleaseMode; Label), a
// banner says Banner on every screen (App's TestWorldStart), and its start writes one line to the log (Begin). No line, no
// screen and no message ever holds the world's address: it is a secret.
// Tests: Tests/Server/TestWorldBuildTests.cs (the rules, in every build), Dotnet/WolfArena.TestWorldBuild.Tests (the
// build's own code, with the define on).
using System;
using System.Collections.Generic;
using WolfArena.Core;

namespace WolfArena.Server
{
    /// <summary>The rules of the test-world build: see the file's head.</summary>
    public static class TestWorldBuild
    {
        /// <summary>What every screen of such a build shows, and the start of the line its start writes to the log.</summary>
        public const string Banner = BuildInfo.TestWorldBanner;

        // the calls it sends its world: the method and the path without its query (the ticket's body is TicketRefusal's)
        static readonly HashSet<string> Calls = new HashSet<string>(StringComparer.Ordinal)
        {
            "GET " + ServerConfig.StatusPath, "POST /v1/hello", "GET /v1/me", "GET /v1/lobby", "POST " + LiveTestBuild.TicketPath,
            "POST /v1/reports/send", "GET /v1/reports",
            "GET /v1/notes", "POST /v1/notes/read", "GET /v1/support", "POST /v1/support/send", "POST /v1/support/read",
            "POST /v1/restore/find", "POST /v1/restore/save", "POST /v1/restore/forget",
            "GET " + CupsRules.PATH,
        };

        // what is money's (each path and everything under it): never sent, whatever the world says
        static readonly string[] Money = { "/v1/buy", "/v1/tx", "/v1/withdraw", "/v1/gift", "/v1/recover", "/v1/recovery", "/v1/pay", "/v1/t", "/v1/adult" };

        /// <summary>
        /// Whether such a build sends this call at all (its method and its path from /v1 on, any query aside), compared
        /// exactly (ordinal): Calls. The ticket's body is Refusal's.
        /// </summary>
        public static bool PathAllowed(string method, string path) =>
            method != null && path != null && (Calls.Contains(method + " " + WithoutQuery(path)) || IsCupCall(method, WithoutQuery(path)));

        /// <summary>The cups' calls (CupsApi.cs): GET /v1/cup/&lt;cid&gt; and its five steps (the list is in Calls). No cup with an
        /// entry is joined (Refusal), and the match of a cup comes through the ticket (TicketRefusal).</summary>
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
        public static string Refusal(string method, string path, string baseUrl, GDict body)
        {
            string why = PathRefusal(method, path, baseUrl);
            if (why.Length != 0)
                return why;
            string p = WithoutQuery(path);
            if (IsCupCall(method, p) && p.EndsWith("/" + CupsRules.JOIN, StringComparison.Ordinal) && !(body?.Get("entry") is long entry && entry == 0))
                return "a cup with an entry: money is off in the test-world build";
            return p == LiveTestBuild.TicketPath ? TicketRefusal(body) : "";
        }

        /// <summary>Refusal without the ticket's body: where ServerConfig.MaySend asks, which has none.</summary>
        public static string PathRefusal(string method, string path, string baseUrl)
        {
            if (!TestWorldUrl.Has)
                return "no test world: nothing is sent";
            if (!string.Equals(baseUrl, TestWorldUrl.BaseUrl, StringComparison.Ordinal))
                return "another server than this build's test world";
            if (IsMoneyPath(path))
                return (method ?? "") + " " + WithoutQuery(path) + ": money is off in the test-world build";
            if (!PathAllowed(method, path))
                return (method ?? "") + " " + WithoutQuery(path ?? "") + ": not on the test-world build's list of calls";
            return "";
        }

        /// <summary>
        /// Why a match ticket's ask (its JSON object) is not one such a build sends ("" it is), read as wa-api reads it
        /// (src/match.js askOfBody): one with a tid is a paid challenge's room, unless it says that it is a cup's match (which
        /// this build joins without an entry alone: Refusal); every other one goes (a quick match, a custom room, {leave: true}).
        /// </summary>
        public static string TicketRefusal(GDict body)
        {
            if (body == null)
                return "a match ticket's ask with no body";
            if (body.Get("leave") is bool leave && leave)
                return "";
            return body.Has("tid") && !(body.Get("cup") is bool cup && cup) ? "a paid challenge's room: money is off in the test-world build" : "";
        }

        /// <summary>The money parts such a build keeps switched off whatever its world says (the live-test build's:
        /// LiveTestBuild.MoneyOff).</summary>
        public static bool MoneyOff(string feature) => LiveTestBuild.MoneyOff(feature);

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
        public static string StartLine(string versionName) =>
            "WolfArena: " + Banner + " (" + (versionName ?? "") + "): talks to the private test world https://<host hidden> only, "
            + "never to a live server; no money";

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
