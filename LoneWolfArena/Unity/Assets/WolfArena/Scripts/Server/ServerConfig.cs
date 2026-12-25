using System;
using WolfArena.Core;

namespace WolfArena.Server
{
    /// <summary>
    /// Where the game's server is and how long one call may take: scripts/server_api.gd (BASE_URL,
    /// HTTP_TIMEOUT_S, STATUS_PATH, base_url, base_path). The server does not change for the Unity port: the
    /// Unity game sends it what the Godot game sends.
    /// </summary>
    public static class ServerConfig
    {
        /// <summary>server_api.gd BASE_URL (ServerApi.BASE_URL is the same): every player build's server.</summary>
        public const string BaseUrl = "https://wa-api.wolfarena.workers.dev";

        /// <summary>
        /// The server of a run that is not a player build (the Unity Editor, dotnet: PlayerBuild) when LW_SERVER_URL
        /// names none: the discard port of this machine, where nothing listens, so each call fails at once as with
        /// no internet ("net") and nothing leaves the machine by accident (the owner's rule: local tests never touch
        /// the live servers; tools/qa/run_checks.sh gives the Godot checks the same address). A run meant for a
        /// server names it in LW_SERVER_URL: a test server on this machine, or the live one, on purpose.
        /// </summary>
        public const string DeadUrl = "http://127.0.0.1:9";

        /// <summary>One call's time limit (server_api.gd HTTP_TIMEOUT_S).</summary>
        public const double HttpTimeoutS = 8.0;

        /// <summary>GET /v1/status: unsigned, also before an account exists; the runtime settings (cfg).</summary>
        public const string StatusPath = "/v1/status";

        /// <summary>
        /// PLAN 2.6, the live account budget: every hello may make an account, the live server takes at most
        /// max_accounts of them (100 now) and keeps real players' coins. While this is false (every dev and test
        /// build, the Unity Editor, dotnet and every test) the live server gets nothing but GET /v1/status: every
        /// other call of ServerApi's queue (every POST, the restore calls, the signed GETs) is answered "net" at once
        /// and never sent (MaySend), as when the server cannot be reached. A test server (LW_SERVER_URL: the mock,
        /// wrangler dev --local; without one, outside a player build, DeadUrl, where every call fails) gets every call.
        /// It is true ONLY in a release build: the scripting define BuildInfo.LiveWritesDefine (WA_LIVE_WRITES), which
        /// the release mode alone sets, for the player scripts of the one build Tools/build_apk.sh --release makes
        /// (WolfArena.EditorTools.ReleaseMode; Tools/check_project.py refuses the define anywhere else). Tests: the
        /// Server tests (false in every run of theirs), Dotnet/WolfArena.PlayerBuild.Tests (false in a player build
        /// without the define) and Dotnet/WolfArena.ReleaseBuild.Tests (true with it).
        /// </summary>
#if WA_LIVE_WRITES
        public const bool LiveWrites = true;
#else
        public const bool LiveWrites = false;
#endif

        /// <summary>
        /// THE LIVE-TEST BUILD (plan S28; LiveTestBuild, the sp-release lane): the one marked test APK that may talk to
        /// the live wa-api within LiveTestBuild's rules (its calls, the test accounts it names, no money, no quick
        /// match). True ONLY under the scripting define BuildInfo.LiveTestDefine (WA_LIVE_TEST), which the release mode
        /// sets for the one build Tools/build_apk.sh --live-test asks for (never with the release keys:
        /// WolfArena.EditorTools.ReleaseMode); Tools/check_project.py refuses the define anywhere else. LiveWrites stays
        /// false in it. Tests: Tests/Server/LiveTestBuildTests.cs (false in every run of theirs) and
        /// Dotnet/WolfArena.LiveTestBuild.Tests (true with the define) [sp-release].
        /// </summary>
#if WA_LIVE_TEST
        public const bool LiveTest = true;
#else
        public const bool LiveTest = false;
#endif

        /// <summary>
        /// THE TEST-WORLD BUILD (TestWorldBuild): the one marked test APK whose servers are the private test world its build
        /// names (WolfArena.Core.TestWorldUrl) and nothing else: no call, socket, crash report, download or web page of it
        /// ever reaches a live server (MayOpen, MayOpenPage). True ONLY under the scripting define BuildInfo.TestWorldDefine
        /// (WA_TEST_WORLD), which the release mode sets for the one build Tools/build_apk.sh --test-world asks for (never
        /// with the release keys: WolfArena.EditorTools.ReleaseMode); Tools/check_project.py refuses the define anywhere
        /// else. LiveWrites and LiveTest stay false in it. Tests: Tests/Server/TestWorldBuildTests.cs (false in every run of
        /// theirs) and Dotnet/WolfArena.TestWorldBuild.Tests (true with the define).
        /// </summary>
#if WA_TEST_WORLD
        public const bool TestWorld = true;
#else
        public const bool TestWorld = false;
#endif

        /// <summary>
        /// THE TEST-WORLD BUILD WITH MONEY: a test-world build that sends its own world the game's money calls too (buying coins,
        /// withdrawing, gifts, paid rooms, cups with an entry: TestWorldBuild's list), where every coin is a test coin of that
        /// world's own database. True ONLY under the scripting define BuildInfo.TestWorldMoneyDefine (WA_TEST_WORLD_MONEY), which
        /// the release mode sets beside TestWorldDefine for the one build Tools/build_apk.sh --test-world with --test-money asks
        /// for. Alone it means nothing: TestWorldBuild.MoneyOn asks for both, and the release mode never sets it alone.
        /// Tests: as TestWorld's, and Dotnet/WolfArena.TestWorldMoneyBuild.Tests (true with both defines).
        /// </summary>
#if WA_TEST_WORLD_MONEY
        public const bool TestWorldMoney = true;
#else
        public const bool TestWorldMoney = false;
#endif

        /// <summary>
        /// Whether this build may open `url` at all: asked where each request and each socket is made (UnityHttp,
        /// StatusProbe, UnityWebSocketPeer), below every rule about what is sent. A test-world build opens its own world's
        /// addresses only (TestWorldUrl.IsMine: none without a world); every other build is left to its own gates.
        /// </summary>
        public static bool MayOpen(string url)
        {
            bool world = TestWorld;   // (a variable: the code is there in every build)
            return !world || TestWorldUrl.IsMine(url);
        }

        /// <summary>Whether a request follows a server's redirect, to wherever it points: never in a test-world build.</summary>
        public static bool MayRedirect => !TestWorld;

        /// <summary>
        /// Whether a raw socket (the local network's play, which knows the other phone by its address) may have a name
        /// looked up: never in a test-world build, whose own world is reached through MayOpen's addresses alone.
        /// </summary>
        public static bool MayLookUp => !TestWorld;

        /// <summary>Whether this build opens web pages and other apps' links (the update page): never a test-world build.</summary>
        public static bool MayOpenPage => !TestWorld;

        static readonly char[] UrlEnds = { '/', '?', '#' };

        /// <summary>
        /// Whether a call (its method and its path from /v1 on) may leave this build for the server at `baseUrl`:
        /// any call while LiveWrites is on or to a test server (IsTestServer), else only GET /v1/status, and in a
        /// live-test build (LiveTest) the calls on its list (LiveTestBuild.PathAllowed; MaySendCall reads the rest). A
        /// test-world build (TestWorld): its own world and its own list alone (TestWorldBuild.PathRefusal).
        /// </summary>
        public static bool MaySend(string method, string path, string baseUrl)
        {
            bool world = TestWorld;
            return world ? TestWorldBuild.PathRefusal(method, path, baseUrl).Length == 0
                : MaySendIn(LiveWrites, LiveTest, method, path, baseUrl);
        }

        /// <summary>MaySend in a build whose two switches are `liveWrites` and `liveTest` (the tests give both).</summary>
        public static bool MaySendIn(bool liveWrites, bool liveTest, string method, string path, string baseUrl)
        {
            if (liveWrites || IsTestServer(baseUrl))
                return true;
            if (method == "GET" && path == StatusPath)
                return true;
            return liveTest && LiveTestBuild.PathAllowed(method, path);
        }

        /// <summary>
        /// MaySend for one call as ServerApi's queue sends it, with its JSON body (null for a GET) and the phone's
        /// account id ("" none yet), which a live-test build's rules read too (LiveTestBuild.Refusal: the test
        /// accounts, a custom room's ticket only), and a test-world build's (TestWorldBuild.Refusal: no paid room's ticket, unless it is the kind with money).
        /// Every other build: MaySend.
        /// </summary>
        public static bool MaySendCall(string method, string path, string baseUrl, GDict body, string accountId)
        {
            bool world = TestWorld;
            return world ? TestWorldBuild.Refusal(method, path, baseUrl, body).Length == 0
                : MaySendCallIn(LiveWrites, LiveTest, method, path, baseUrl, body, accountId);
        }

        /// <summary>MaySendCall in a build whose two switches are `liveWrites` and `liveTest` (the tests give both).</summary>
        public static bool MaySendCallIn(bool liveWrites, bool liveTest, string method, string path, string baseUrl, GDict body,
            string accountId)
        {
            if (liveWrites || IsTestServer(baseUrl))
                return true;
            if (method == "GET" && path == StatusPath)
                return true;
            return liveTest && LiveTestBuild.Refusal(method, path, body, accountId).Length == 0;
        }

        /// <summary>
        /// Whether a base URL is a test server's: http(s) on this machine (localhost, 127.0.0.1, [::1], with any
        /// port) or a name that is never on the internet (RFC 6761: *.test, *.localhost, *.invalid). Anything else,
        /// the live server's URL first, is not: the host is written exactly so (lower-case letters, digits, "." and
        /// "-" only: no user name, no "\" or "%" that an HTTP stack could read as another host), the port digits.
        /// </summary>
        public static bool IsTestServer(string baseUrl)
        {
            string url = baseUrl ?? "";
            string rest;
            if (url.StartsWith("http://", StringComparison.Ordinal))
                rest = url.Substring(7);
            else if (url.StartsWith("https://", StringComparison.Ordinal))
                rest = url.Substring(8);
            else
                return false;
            int end = rest.IndexOfAny(UrlEnds);
            string host = end >= 0 ? rest.Substring(0, end) : rest;
            string port = "";
            if (host.StartsWith("[::1]", StringComparison.Ordinal))
            {
                port = host.Substring(5);
                host = "[::1]";
            }
            else
            {
                int colon = host.IndexOf(':');
                if (colon >= 0)
                {
                    port = host.Substring(colon);
                    host = host.Substring(0, colon);
                }
                if (!IsHostName(host))
                    return false;
            }
            if (port.Length > 0 && !IsPort(port))
                return false;
            return host == "localhost" || host == "127.0.0.1" || host == "[::1]"
                || (host.Length > 5 && host.EndsWith(".test", StringComparison.Ordinal))
                || (host.Length > 10 && host.EndsWith(".localhost", StringComparison.Ordinal))
                || (host.Length > 8 && host.EndsWith(".invalid", StringComparison.Ordinal));
        }

        /// <summary>A host name of lower-case letters, digits, "." and "-" only.</summary>
        static bool IsHostName(string s)
        {
            if (s.Length == 0)
                return false;
            foreach (char c in s)
            {
                if (!((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '.' || c == '-'))
                    return false;
            }
            return true;
        }

        /// <summary>":" and 1 to 5 digits.</summary>
        static bool IsPort(string s)
        {
            if (s.Length < 2 || s.Length > 6 || s[0] != ':')
                return false;
            for (int i = 1; i < s.Length; i++)
            {
                if (s[i] < '0' || s[i] > '9')
                    return false;
            }
            return true;
        }

        /// <summary>
        /// Whether this run is a player build (an APK: Godot's "template" feature, an exported game), which talks to
        /// BaseUrl and never reads LW_SERVER_URL. The Unity Editor (its EditMode and PlayMode tests, uwrun's shots)
        /// and dotnet (the engine-free tests) are not. The defines say which, as EnvUrl reads them (UNITY_EDITOR;
        /// dotnet has no UNITY_5_3_OR_NEWER): this assembly is engine-free, so not UnityEngine's Application.isEditor,
        /// which agrees with them in every Unity run. The goldens app is none either: it holds tests, no game, and its build
        /// alone has the define WA_GOLDENS (WolfArena.EditorTools.GoldenBuild.Define), so that the server suites run on a phone
        /// too, each against its own stand-in.
        /// </summary>
        public static bool PlayerBuild
        {
            get
            {
#if UNITY_EDITOR || !UNITY_5_3_OR_NEWER || WA_GOLDENS
                return false;
#else
                return true;
#endif
            }
        }

        /// <summary>
        /// The environment's LW_SERVER_URL (tests, a local server), read only where Godot reads it: never in an
        /// exported game (Godot's "template" feature; here any player build: the read is not even in its code), so a
        /// player's phone always talks to BASE_URL. In the Unity Editor, under dotnet and in the goldens app it is read (and
        /// without it they talk to DeadUrl).
        /// </summary>
        public static string EnvUrl()
        {
#if UNITY_EDITOR || !UNITY_5_3_OR_NEWER || WA_GOLDENS
            return Environment.GetEnvironmentVariable("LW_SERVER_URL") ?? "";
#else
            return "";
#endif
        }

        /// <summary>
        /// server_api.gd base_url() for the environment's value `env` ("" none) in a player build or not: a player
        /// build talks to BaseUrl whatever `env` is (it never reads the environment: EnvUrl); any other run to `env`,
        /// and without one to DeadUrl, never to the live server by accident; without one trailing "/"
        /// (String.trim_suffix drops it once). ServerApi.BaseUrl() passes EnvUrl() and PlayerBuild. A test-world build
        /// (TestWorld): its world's, whatever `env` and `playerBuild` say, and without a world DeadUrl.
        /// </summary>
        public static string BaseUrlFrom(string env, bool playerBuild)
        {
            bool world = TestWorld;
            if (world)
                return TestWorldUrl.Has ? TestWorldUrl.BaseUrl : DeadUrl;
            string url = playerBuild ? BaseUrl : string.IsNullOrEmpty(env) ? DeadUrl : env;
            return url.EndsWith("/", StringComparison.Ordinal) ? url.Substring(0, url.Length - 1) : url;
        }

        /// <summary>
        /// wa-diag, the server of the Unity game's crash reports (not in Godot: Tools/ported_from/unity_only.txt).
        /// </summary>
        public const string DiagUrl = "https://wa-diag.wolfarena.workers.dev";

        /// <summary>wa-diag's call for one crash report: POST, unsigned, the report's JSON (DiagReport.ToJson).</summary>
        public const string DiagPath = "/v1/diag";

        /// <summary>
        /// Where this run sends crash reports: a player build (PlayerBuild) to DiagUrl, and it never reads the
        /// environment; the Unity Editor and dotnet only to the environment's LW_DIAG_URL (a test server: the mock,
        /// wrangler dev --local), as BaseUrlFrom's runs read LW_SERVER_URL, and without one nowhere (""): never to the
        /// live wa-diag by accident. DiagTargetFrom(the variable, PlayerBuild): PlayerBuild holds the defines. A test-world
        /// build (TestWorld) sends none: "".
        /// </summary>
        public static string DiagTarget()
        {
            bool world = TestWorld;
            if (world)
                return "";
            bool player = PlayerBuild;
            return DiagTargetFrom(player ? "" : Environment.GetEnvironmentVariable("LW_DIAG_URL") ?? "", player);
        }

        /// <summary>
        /// DiagTarget for the environment's value `env` ("" none): a player build DiagUrl whatever `env` is (it never
        /// reads the environment); any other run `env` without one trailing "/", or "" (send nothing) without one.
        /// </summary>
        public static string DiagTargetFrom(string env, bool playerBuild)
        {
            if (playerBuild)
                return DiagUrl;
            string url = env ?? "";
            return url.EndsWith("/", StringComparison.Ordinal) ? url.Substring(0, url.Length - 1) : url;
        }

        /// <summary>
        /// LiveWrites' gate for crash reports, as MaySend's for wa-api: a report leaves this build for `target`
        /// (DiagTarget) only while LiveWrites is on (a release build: the live wa-diag gets player reports from the
        /// switch-over's release on) or when `target` is a test server; never for "", and never in a test-world build.
        /// </summary>
        public static bool MayDiag(string target)
        {
            bool live = LiveWrites, world = TestWorld;
            if (world || string.IsNullOrEmpty(target))
                return false;
            return live || IsTestServer(target);
        }

        /// <summary>
        /// server_api.gd base_path(): the path part of a base URL as base_url() gives it ("" for a bare host): it
        /// starts every signed path. GDScript: base_url().get_slice("://", 1), then from its first "/" on.
        /// Godot's get_slice gives the WHOLE text when "://" is not in it ("x.test/api" -> "/api"), and the text
        /// between the first and the second "://" otherwise.
        /// </summary>
        public static string BasePath(string baseUrl)
        {
            string rest = baseUrl ?? "";
            int scheme = rest.IndexOf("://", StringComparison.Ordinal);
            if (scheme >= 0)
            {
                rest = rest.Substring(scheme + 3);
                int next = rest.IndexOf("://", StringComparison.Ordinal);
                if (next >= 0)
                    rest = rest.Substring(0, next);
            }
            int at = rest.IndexOf('/');
            return at >= 0 ? rest.Substring(at) : "";
        }
    }
}
