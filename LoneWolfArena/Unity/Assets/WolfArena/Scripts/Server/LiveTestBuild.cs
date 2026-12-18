// sp-release: Assets/WolfArena/Scripts/Server/LiveTestBuild.cs (WolfArena.Server). THE LIVE-TEST BUILD (plan S28, lever
// L-A): one marked test APK that talks to the live wa-api for the first online test on Cloudflare, on the cloud test
// phones, for the test accounts its build names. Not in Godot (Tools/ported_from/unity_only.txt).
// It is a test build in every other way: the test app's package and Unity's debug key, never the release's; its version
// name ends in BuildInfo.LiveTestSuffix. Only the scripting define BuildInfo.LiveTestDefine turns it on
// (ServerConfig.LiveTest); Tools/check_project.py and ProjectSetup.Check refuse that define in the project, and
// ServerConfig.LiveWrites stays false in such a build. What it may send to the live server, whatever the server or a
// screen asks (PathAllowed through ServerConfig.MaySend; Refusal through ServerConfig.MaySendCall, which ServerApi's
// queue asks with the call's body and the phone's account):
//   - GET /v1/status (as every build), POST /v1/hello, GET /v1/me and GET /v1/lobby: signing in and the lobby's reads;
//   - POST /v1/match/ticket for a custom room's seat ({code: "new" or the room's six digits}) and {leave: true} only:
//     never a quick match's ask (the public queue, where a live player could be matched with a test phone) nor a paid
//     challenge's room ({tid});
//   - nothing else: no money call (buying, an order's state, the ledger, withdrawing, gifts, the recovery code), no
//     paid room or challenge (/v1/t/...), no restore copy, no player report: each is answered "net" before it leaves,
//     as a call with no internet is.
// And only for the test accounts the build names (Accounts): a phone whose account (cloud.gd's id of its key) is not
// one of them sends nothing but GET /v1/status, and AccountProblem says why in plain words. The money parts read as
// switched off whatever the server says (MoneyOff, which ServerApi.Feature asks), so they stay hidden as a switched-off
// paid part does (the owner's rule W03). The relay and crash reports stay off in it: LiveWrites alone opens them
// (NetHost's LiveRelayGate, ServerConfig.MayDiag).
// Tests: Tests/Server/LiveTestBuildTests.cs (the rules, in every build), Dotnet/WolfArena.LiveTestBuild.Tests (the
// gates with the define on), Tools/test_check_project.py (the define refused in the project).
using System;
using System.Collections.Generic;
using System.Globalization;
using WolfArena.Core;

namespace WolfArena.Server
{
    /// <summary>The rules of the live-test build: see the file's head.</summary>
    public static class LiveTestBuild
    {
        /// <summary>What every screen of such a build shows, and the start of the line its start writes to the log.</summary>
        public const string Banner = "TEST BUILD - NOT FOR PLAYERS";

        /// <summary>The match server's ticket (src/match.js TICKET_PATH, MatchSearch's ask).</summary>
        public const string TicketPath = "/v1/match/ticket";

        /// <summary>The most test accounts one such build names (the test is two phones with one account each).</summary>
        public const int MaxAccounts = 4;

        // the calls it may make (the method and the path without its query); the ticket's body is Refusal's
        static readonly HashSet<string> Calls = new HashSet<string>(StringComparer.Ordinal)
        {
            "GET " + ServerConfig.StatusPath, "POST /v1/hello", "GET /v1/me", "GET /v1/lobby", "POST " + TicketPath,
        };

        static volatile string[] accounts = Array.Empty<string>();

        /// <summary>
        /// The test accounts the build names (account ids: 32 lower-case hex digits, src/util.js ID_RE), set at its
        /// start from what the build carries (SetAccounts); none: no account may send anything but GET /v1/status.
        /// </summary>
        public static IReadOnlyList<string> Accounts => accounts;

        /// <summary>
        /// Sets Accounts from the text a build carries: account ids separated by commas, spaces or line breaks, 1 to
        /// MaxAccounts of them. Returns the problem ("" none); with one, Accounts is empty (nothing is sent).
        /// </summary>
        public static string SetAccounts(string text)
        {
            var ids = new List<string>();
            foreach (string part in (text ?? "").Split(new[] { ',', ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (!IsAccountId(part))
                {
                    accounts = Array.Empty<string>();
                    return "not an account id (32 lower-case hex digits): " + part;
                }
                if (!ids.Contains(part))
                    ids.Add(part);
            }
            if (ids.Count == 0 || ids.Count > MaxAccounts)
            {
                accounts = Array.Empty<string>();
                return "a live-test build names 1 to " + MaxAccounts.ToString(CultureInfo.InvariantCulture) + " test accounts, not "
                    + ids.Count.ToString(CultureInfo.InvariantCulture);
            }
            accounts = ids.ToArray();
            return "";
        }

        /// <summary>Whether `id` is an account id: 32 lower-case hex digits (src/util.js ID_RE).</summary>
        public static bool IsAccountId(string id)
        {
            if (id == null || id.Length != 32)
                return false;
            foreach (char c in id)
            {
                if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f')))
                    return false;
            }
            return true;
        }

        /// <summary>Whether `id` is one of Accounts.</summary>
        public static bool IsTestAccount(string id) => !string.IsNullOrEmpty(id) && Array.IndexOf(accounts, id) >= 0;

        /// <summary>
        /// Whether such a build may send a call (its method, its path from /v1 on with any query) to the live server at
        /// all: GET /v1/status, POST /v1/hello, GET /v1/me, GET /v1/lobby, POST /v1/match/ticket, compared exactly
        /// (ordinal; the query aside). Its body and the account are Refusal's.
        /// </summary>
        public static bool PathAllowed(string method, string path)
        {
            if (method == null || path == null)
                return false;
            int query = path.IndexOf('?');
            return Calls.Contains(method + " " + (query >= 0 ? path.Substring(0, query) : path));
        }

        /// <summary>
        /// Why such a build may not send this call to the live server ("" it may): GET /v1/status always goes; any
        /// other only from a test account (Accounts: `accountId`, the phone's), only on PathAllowed's list, and the
        /// ticket only for a custom room's seat or a leave (`body`, the call's JSON object).
        /// </summary>
        public static string Refusal(string method, string path, GDict body, string accountId)
        {
            if (method == "GET" && path == ServerConfig.StatusPath)
                return "";
            if (!PathAllowed(method, path))
                return (method ?? "") + " " + (path ?? "") + ": not a call of the live-test build (no money, no paid room, no report)";
            if (!IsTestAccount(accountId))
                return AccountProblem(accountId);
            int query = path.IndexOf('?');
            if ((query >= 0 ? path.Substring(0, query) : path) == TicketPath)
                return TicketRefusal(body);
            return "";
        }

        /// <summary>
        /// Why a match ticket's ask (its JSON object) is not one such a build sends ("" it is), read as wa-api reads it
        /// (src/match.js askOfBody): {leave: true} goes; one with a tid is a paid challenge's room; one whose code is
        /// "new" or six digits is a custom room's seat and goes; anything else is a quick match's ask.
        /// </summary>
        public static string TicketRefusal(GDict body)
        {
            if (body == null)
                return "a match ticket's ask with no body";
            if (body.Get("leave") is bool leave && leave)
                return "";
            if (body.Has("tid"))
                return "a paid challenge's room: no money in the live-test build";
            if (body.Get("code") is string code && (code == "new" || IsRoomCode(code)))
                return "";
            return "a quick match's ask: the public queue is off in the live-test build (custom rooms only)";
        }

        // src/match.js CODE_RE: six digits
        static bool IsRoomCode(string code)
        {
            if (code.Length != 6)
                return false;
            foreach (char c in code)
            {
                if (c < '0' || c > '9')
                    return false;
            }
            return true;
        }

        /// <summary>
        /// The plain words for a phone whose account is not one of this build's test accounts ("" for one that is):
        /// the banner shows them, with the account id, so the build can be made again for it.
        /// </summary>
        public static string AccountProblem(string accountId)
        {
            if (IsTestAccount(accountId))
                return "";
            string who = string.IsNullOrEmpty(accountId) ? "this phone has no account yet" : "this phone's account " + accountId + " is not one of them";
            return "this test build signs in only its own test accounts: " + who + ", so nothing goes to the server";
        }

        /// <summary>The money parts such a build keeps switched off whatever the server says: "buy", "paid", "withdraw", "gift".</summary>
        public static bool MoneyOff(string feature) => feature == "buy" || feature == "paid" || feature == "withdraw" || feature == "gift";

        /// <summary>The line the build's start writes to the log once (`versionName`: the APK's version name).</summary>
        public static string StartLine(string versionName) =>
            "WolfArena: " + Banner + " (" + (versionName ?? "") + "): talks to the live server for "
            + accounts.Length.ToString(CultureInfo.InvariantCulture) + " test account(s) only: custom rooms, no quick match, no money";
    }
}
