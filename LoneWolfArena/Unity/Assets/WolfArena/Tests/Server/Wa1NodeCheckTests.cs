using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Server.Tests
{
    /// <summary>
    /// THE NODE CHECK (PLAN 2.6, PLAN 7 kind 8): the requests this game signs in C# go through the game server's own
    /// verifier, LoneWolfArena/server/src (auth.js authHeaders, keyFor, signedText and verifySig; POST /v1/hello as
    /// accounts.js takes it), run by node on this machine through Goldens/Server/check_wa1.mjs: no network, no npm.
    /// The requests, each as UnityHttp sends it (the URL, the "Name: value" header lines, the body's UTF-8 bytes):
    /// Godot's 15 golden requests (signing.json) signed again here with the relay lane's Core.Crypto, and what
    /// ServerApi's request machine sends (hello, a signed GET with a query, a POST whose body is not ASCII, a call
    /// sent again after 409 "ts" and after 401 "hello", one signed beforehand); and copies changed after signing (the
    /// body, the query, the time, a base URL's path left out of the signature, another id), which the server must
    /// refuse: so the check itself can fail. It runs where node is on the PATH: under dotnet on the worktree's server
    /// code, in a Unity slot (which holds only the Unity project) on the code LW_SERVER_CODE names (`uwrun test` names
    /// the worktree's: ServerCode) [sp-release]; elsewhere it is skipped with the reason.
    /// </summary>
    public class Wa1NodeCheckTests
    {
        /// A test server for the request machine (ServerConfig.MaySend lets every call go to it): the lane's mock port.
        /// FakeHttp keeps the requests; nothing is sent anywhere.
        const string TestServer = "http://127.0.0.1:47841";

        /// The file the requests are written to (the test's own folder: the build output, which git ignores; in a Unity
        /// slot, where NUnit names no such folder, the machine's temp folder [sp-release]), kept after the run:
        /// `node Goldens/Server/check_wa1.mjs <it>` checks them again by hand.
        const string RequestsFile = "wa1_node_check.json";

        /// device_restore.gd FORGET_PATH (DeviceRestore: STEP 3), the call it signs beforehand.
        const string ForgetPath = "/v1/restore/forget";

        [Test]
        public void TheServersOwnVerifierTakesEveryRequestTheGameSigns()
        {
            // (the worktree's own script in a Unity slot: its imports by relative path reach the server's code) [sp-release]
            string server = ServerCode.Tree();
            if (server == null || !File.Exists(Path.Combine(server, "server", "src", "auth.js")))
                Assert.Ignore("the server's code (LoneWolfArena/server/src/auth.js) is neither beside this Unity project nor named by "
                    + ServerCode.EnvName + " (a Unity slot mirrors only the project): Tools/dotnet_test.sh runs the node check");
            string script = Path.Combine(server, "Unity", "Goldens", "Server", "check_wa1.mjs");
            string node = NodeOnPath();
            if (node == null)
                Assert.Ignore("node is not on the PATH: the node check (check_wa1.mjs, the server's own WA1 verifier) did not run here");

            var requests = new List<object>();
            GoldenRequests(requests);
            List<GDict> made = MachineRequests(requests);
            ChangedAfterSigning(requests, made);

            var file = new GDict();
            file["requests"] = requests;
            string folder = TestContext.CurrentContext.WorkDirectory;
            if (string.IsNullOrEmpty(folder))
                folder = Path.GetTempPath();   // (Unity's NUnit names no work folder) [sp-release]
            string path = Path.Combine(folder, RequestsFile);
            File.WriteAllText(path, GodotJson.Stringify(file), new UTF8Encoding(false));

            string output = RunNode(node, script, path, out int exit);
            TestContext.WriteLine(output);
            Assert.That(exit, Is.EqualTo(0), "check_wa1.mjs: the server's verifier did not take every request as expected ("
                + path + "):\n" + output);
            StringAssert.Contains("check_wa1: " + requests.Count + " of " + requests.Count + " as expected", output);
        }

        /// Godot's golden requests (signing.json "signed": 15, without LW_SERVER_URL (DEAD_BASE_URL since the pin
        /// 2e3ed58, the live base URL before: both have the path "") and on a test server with a path of its own),
        /// signed again here: ServerApi.SignedHeaders over Core.Crypto (GoldenCloud), sent to BaseUrl() + path
        /// (without LW_SERVER_URL this run's is ServerConfig.DeadUrl: the check reads the path, not the host).
        static void GoldenRequests(List<object> requests)
        {
            var cloud = new GoldenCloud();
            foreach (object c in Golden.List("signing.json", "signed"))
            {
                var e = Golden.Obj(c);
                using (new ServerUrlEnv(Golden.Str(e["env"])))
                {
                    string method = Golden.Str(e["method"]);
                    string path = Golden.Str(e["path"]);
                    string body = Golden.Str(e["body"]);
                    string[] headers = ServerApi.SignedHeaders(cloud, method, path, body, Golden.Long(e["ts"]));
                    requests.Add(Entry("golden " + method + " " + ServerApi.BaseUrl() + path, method, ServerApi.BaseUrl() + path,
                        headers, body, cloud.PublicKeyPem(), "ok"));
                }
            }
        }

        /// What ServerApi's request machine sends (FakeHttp keeps each request): every one must verify.
        static List<GDict> MachineRequests(List<object> requests)
        {
            var made = new List<GDict>();
            using (new ServerUrlEnv(TestServer))
            {
                var http = new FakeHttp();
                var cloud = new GoldenCloud();
                var api = new ServerApi(http, new TestClock(), null, null, new TestLog()) { Cloud = cloud };
                api.CfgT = 1.0e9;              // (no GET /v1/status from Process: never run here anyway)
                api.OrdersChecked = true;      // (hello's deferred check of kept orders: STEP 2b)
                GDict helloOk = Dict("ok", true, "id", cloud.MyId, "coins", 200L, "fresh", false, "recovery", "", "daily", 0L, "now", 1764950400500L);

                // hello (its body: the public key text, the name, the version name)
                http.Answer(200, helloOk);
                api.Hello();
                // a signed GET with a query (the lobby's poll)
                http.Answer(200, Dict("ok", true, "coins", 200L, "now", 1764950400600L));
                api.Request("GET", "/v1/lobby?since=1764950400000", null);
                // a POST whose body is not ASCII (2-, 3- and 4-byte UTF-8: the server hashes the bytes it gets)
                http.Answer(200, Dict("ok", true, "now", 1764950400700L));
                api.Request("POST", "/v1/t/create", Dict("fee", 10L, "size", 2L, "public", true, "name", "Ārya ₹10 狼 🐺 \"x\"\\"));
                // 409 "ts": sent again with a time above the server's last
                http.Answer(409, Dict("ok", false, "err", "ts", "now", 1764950460000L, "last", 1764950460005L));
                http.Answer(200, Dict("ok", true, "now", 1764950460010L));
                api.Request("POST", "/v1/t/abc/join", Dict("code", "AB12CD", "team", 1L));
                // 401 "hello": hello, then the call again
                http.Answer(401, Dict("ok", false, "err", "hello"));
                http.Answer(200, helloOk);
                http.Answer(200, Dict("ok", true, "now", 1764950460100L));
                api.Request("GET", "/v1/me", null);
                // a call signed beforehand (device_restore.gd's forget: JSON.stringify({}) signed for a time of its own)
                string[] pre = ServerApi.SignedHeaders(cloud, "POST", ForgetPath, GodotJson.Stringify(new GDict()), 1764950470000L);
                http.Answer(200, Dict("ok", true, "now", 1764950470001L));
                api.RequestSigned(ForgetPath, pre, null);

                var paths = new List<string>();
                foreach (HttpReq r in http.Sent)
                    paths.Add(r.Method + " " + FakeHttp.PathOf(r));
                Assert.That(paths, Is.EqualTo(new[] { "POST /v1/hello", "GET /v1/lobby?since=1764950400000", "POST /v1/t/create",
                    "POST /v1/t/abc/join", "POST /v1/t/abc/join", "GET /v1/me", "POST /v1/hello", "GET /v1/me", "POST /v1/restore/forget" }),
                    "the request machine sent these, in this order");
                for (int i = 0; i < http.Sent.Count; i++)
                {
                    HttpReq r = http.Sent[i];
                    GDict entry = Entry("sent " + (i + 1) + ": " + r.Method + " " + r.Url, r.Method, r.Url, r.Headers, r.Body, cloud.PublicKeyPem(), "ok");
                    requests.Add(entry);
                    made.Add(entry);
                }
            }
            return made;
        }

        /// Copies of the machine's requests changed after signing: the server must refuse each (the check can fail).
        static void ChangedAfterSigning(List<object> requests, List<GDict> made)
        {
            GDict post = made[2];     // POST /v1/t/create, the body not ASCII
            GDict get = made[1];      // GET /v1/lobby?since=...
            GDict hello = made[0];    // POST /v1/hello

            GDict body = Copy(post, "changed: the body (one character)");
            body["body"] = GV.Str(post["body"]).Replace("\"fee\":10", "\"fee\":11");
            Assert.That(GV.Str(body["body"]), Is.Not.EqualTo(GV.Str(post["body"])));
            requests.Add(Expect(body, "401 sig"));

            GDict query = Copy(get, "changed: the query");
            query["url"] = GV.Str(get["url"]).Replace("since=1764950400000", "since=1764950400001");
            requests.Add(Expect(query, "401 sig"));

            GDict time = Copy(get, "changed: X-WA-Ts");
            time["headers"] = Changed((List<object>)get["headers"], "X-WA-Ts: ", ts => (long.Parse(ts, System.Globalization.CultureInfo.InvariantCulture) + 1)
                .ToString(System.Globalization.CultureInfo.InvariantCulture));
            requests.Add(Expect(time, "401 sig"));

            GDict id = Copy(hello, "changed: X-WA-Id (not the hash of hello's key)");
            id["headers"] = Changed((List<object>)hello["headers"], "X-WA-Id: ", v => (v[0] == '0' ? "1" : "0") + v.Substring(1));
            requests.Add(Expect(id, "401 sig"));

            // a server with a path of its own: the path signed must be BasePath() + path (signed without it: refused)
            var cloud = new GoldenCloud();
            string[] withoutBase;
            using (new ServerUrlEnv(null))
                withoutBase = ServerApi.SignedHeaders(cloud, "GET", "/v1/me", "", 1764950480000L);
            using (new ServerUrlEnv("https://x.test/api/"))
                requests.Add(Entry("changed: signed without the base URL's own path", "GET", ServerApi.BaseUrl() + "/v1/me", withoutBase, "",
                    cloud.PublicKeyPem(), "401 sig"));
        }

        static GDict Entry(string name, string method, string url, string[] headers, string body, string pk, string expect)
        {
            var e = new GDict();
            e["name"] = name;
            e["method"] = method;
            e["url"] = url;
            e["headers"] = new List<object>(headers ?? new string[0]);
            e["body"] = body ?? "";
            e["pk"] = pk;
            e["expect"] = expect;
            return e;
        }

        static GDict Copy(GDict e, string name)
        {
            var c = new GDict();
            foreach (string key in e.Keys())
                c[key] = e[key] is List<object> list ? new List<object>(list) : e[key];
            c["name"] = name;
            return c;
        }

        static GDict Expect(GDict e, string expect)
        {
            e["expect"] = expect;
            return e;
        }

        /// The header lines with the one that starts with `prefix` given a new value.
        static List<object> Changed(List<object> lines, string prefix, Func<string, string> value)
        {
            var list = new List<object>();
            bool found = false;
            foreach (object o in lines)
            {
                string line = (string)o;
                if (line.StartsWith(prefix, StringComparison.Ordinal))
                {
                    found = true;
                    line = prefix + value(line.Substring(prefix.Length));
                }
                list.Add(line);
            }
            Assert.That(found, Is.True, "a header " + prefix);
            return list;
        }

        static GDict Dict(params object[] kv)
        {
            var d = new GDict();
            for (int i = 0; i < kv.Length; i += 2)
                d[(string)kv[i]] = kv[i + 1];
            return d;
        }

        /// node's path, from the PATH (null: not there).
        internal static string NodeOnPath() => OnPath("node");

        /// The first program of this name on the PATH; null when there is none.
        internal static string OnPath(string program)
        {
            string exe = Environment.OSVersion.Platform == PlatformID.Win32NT ? program + ".exe" : program;
            foreach (string dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator))
            {
                if (dir.Length == 0)
                    continue;
                string candidate = Path.Combine(dir, exe);
                if (File.Exists(candidate))
                    return candidate;
            }
            return null;
        }

        /// node check_wa1.mjs <file>: its output (stdout, then stderr) and exit code; 60 s at most.
        static string RunNode(string node, string script, string file, out int exit)
        {
            var start = new ProcessStartInfo(node, "\"" + script + "\" \"" + file + "\"")
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
                WorkingDirectory = Path.GetDirectoryName(script),
            };
            using (Process p = Process.Start(start))
            {
                var stdout = p.StandardOutput.ReadToEndAsync();
                var stderr = p.StandardError.ReadToEndAsync();
                if (!p.WaitForExit(60000))
                {
                    p.Kill();
                    Assert.Fail("node check_wa1.mjs did not finish within 60 s");
                }
                p.WaitForExit();
                exit = p.ExitCode;
                return stdout.Result + stderr.Result;
            }
        }
    }
}
