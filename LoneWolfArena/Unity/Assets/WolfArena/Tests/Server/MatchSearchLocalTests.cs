// online lane, tests only: Assets/WolfArena/Tests/Server/MatchSearchLocalTests.cs, assembly WolfArena.Server.Tests.
// MatchSearch through the game's ServerApi against THE LOCAL MATCH STACK (Goldens/Match/local_match.mjs, which this test
// starts and stops: the real wa-api, every route as deployed, on node's sqlite in memory, and the match server's real
// Node host), over real HTTP on 127.0.0.1 (an IHttp on .NET's HttpClient here; the game's is UnityHttp): two phones,
// each with a key made for the run (an account made by ServerApi's own hello on its first 401), search for a 1 v 1 and
// are seated in the same room by wa-api's matchmaker, on the two sides, with the host's ws://127.0.0.1 url and a ticket
// wa-api signed (the host checks it: the TeamArenaNet scene's PlayMode test joins with one); Again gives the same seat
// with a fresh ticket; Leave gives the seat up, and a new search of the same phone is a new seat. WA1 as wa-api itself
// verifies it: every call the game signs is taken (a refused signature would be a 401 "sig", and the search would fail).
// Ignored where the server's code is not beside this Unity project (a Unity slot mirrors only the project) or node is
// not on the PATH: Tools/dotnet_test.sh runs it.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Core.Crypto;

namespace WolfArena.Server.Tests
{
    public class MatchSearchLocalTests
    {
        const int Proto = 1, Numbers = 2;             // MatchProtocol.Proto and Numbers (Net.Protocol's: not referenced here)
        const double WaitS = 20.0;

        Process stack;
        string stackErr = "";

        /// A phone's key made for the run (cloud.gd's identity: an RSA-2048 key, the id the first 32 hex of the SHA-256
        /// of its public PEM), signing as Cloud.sign_text does.
        sealed class RunCloud : ICloudLink
        {
            readonly CryptoKey key;
            readonly string pem;

            public RunCloud()
            {
                key = GCrypto.GenerateRsa(2048);
                pem = key.SaveToString(true);
                MyId = GStr.Left(GStr.Sha256Text(pem), 32);
            }

            public string MyId { get; }
            public bool HasIdentity() => true;
            public bool InMatchNow() => false;
            public void ProgressBack() { }
            public string PublicKeyPem() => pem;
            public string SignText(string text) => GStr.Base64(GCrypto.Sign(HashType.Sha256, GStr.Sha256Buffer(text), key));
            public string RoomTid => "";
            public string JoinState => "";
            public string JoiningCode() => "";
            public string RoomStartedCode() => "";
            public bool InSession() => false;
            public bool SessionMulti => false;
            public GDict Group => null;
        }

        /// The machine's clock (wa-api checks a request's time against its own).
        sealed class RealClock : IClock
        {
            readonly Stopwatch since = Stopwatch.StartNew();
            public long TicksMs => since.ElapsedMilliseconds;
            public long TicksUs => since.ElapsedTicks * 1000000L / Stopwatch.Frequency;
            public double UnixTime => (DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
            public long UnixMs => (long)(UnixTime * 1000.0);
        }

        /// HTTP on .NET's HttpClient (the game's UnityHttp's rules where they matter here: the header lines as given, the
        /// body's UTF-8 bytes, Result 0 for every answer, 2 for none); each answer goes to its done from Process, on the
        /// test's thread, as the game's from its frame loop.
        sealed class ThreadHttp : IHttp, IDisposable
        {
            readonly HttpClient client = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
            readonly ConcurrentQueue<KeyValuePair<Action<HttpResp>, HttpResp>> answered = new ConcurrentQueue<KeyValuePair<Action<HttpResp>, HttpResp>>();
            public readonly List<HttpReq> Sent = new List<HttpReq>();

            public void Send(HttpReq req, Action<HttpResp> done)
            {
                Sent.Add(req);
                var msg = new HttpRequestMessage(req.Method == "POST" ? HttpMethod.Post : HttpMethod.Get, req.Url);
                string type = null;
                foreach (string line in req.Headers)
                {
                    int colon = line.IndexOf(':');
                    string name = line.Substring(0, colon).Trim(), value = line.Substring(colon + 1).Trim();
                    if (string.Equals(name, "Content-Type", StringComparison.OrdinalIgnoreCase))
                        type = value;
                    else
                        msg.Headers.TryAddWithoutValidation(name, value);
                }
                if (req.Method == "POST")
                {
                    msg.Content = new ByteArrayContent(new System.Text.UTF8Encoding(false).GetBytes(req.Body ?? ""));
                    if (type != null)
                        msg.Content.Headers.ContentType = MediaTypeHeaderValue.Parse(type);
                }
                Task.Run(async () =>
                {
                    var resp = new HttpResp { Result = 2 };
                    try
                    {
                        using (HttpResponseMessage r = await client.SendAsync(msg).ConfigureAwait(false))
                            resp = new HttpResp { Result = 0, Code = (int)r.StatusCode, Body = await r.Content.ReadAsByteArrayAsync().ConfigureAwait(false) };
                    }
                    catch (Exception)
                    {
                        // no answer: Result 2 (RESULT_CANT_CONNECT), code 0
                    }
                    answered.Enqueue(new KeyValuePair<Action<HttpResp>, HttpResp>(done, resp));
                });
            }

            public void Process()
            {
                while (answered.TryDequeue(out KeyValuePair<Action<HttpResp>, HttpResp> a))
                    a.Key(a.Value);
            }

            public void Dispose() => client.Dispose();
        }

        sealed class Phone
        {
            public readonly RunCloud Cloud = new RunCloud();
            public ServerApi Api;
            public MatchSearch Search;
            public readonly List<MatchSeat> Seats = new List<MatchSeat>();
            public readonly List<string> Failures = new List<string>();
        }

        static string NodeOnPath()
        {
            string exe = Environment.OSVersion.Platform == PlatformID.Win32NT ? "node.exe" : "node";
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

        /// The stack started (its wa-api's address), or the test ignored where it cannot run.
        string StartStack()
        {
            string script = Path.Combine(Golden.Root(), "Match", "local_match.mjs");
            string server = Path.GetFullPath(Path.Combine(Golden.Root(), "..", ".."));
            if (!File.Exists(Path.Combine(server, "server", "src", "index.js")) || !File.Exists(Path.Combine(server, "server", "match", "src", "node", "server.js")))
                Assert.Ignore("the server's code (LoneWolfArena/server) is not beside this Unity project (a Unity slot mirrors only the "
                    + "project): Tools/dotnet_test.sh runs the local match stack");
            string node = NodeOnPath();
            if (node == null)
                Assert.Ignore("node is not on the PATH: the local match stack did not run here");
            var start = new ProcessStartInfo(node, "--disable-warning=ExperimentalWarning \"" + script + "\"")
            {
                UseShellExecute = false,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
                WorkingDirectory = Path.GetDirectoryName(script),
            };
            stack = Process.Start(start);
            Task<string> err = stack.StandardError.ReadToEndAsync();
            Task<string> line = stack.StandardOutput.ReadLineAsync();
            Assert.That(line.Wait(TimeSpan.FromSeconds(WaitS)), Is.True, "local_match.mjs listens within " + WaitS + " s");
            Match m = Regex.Match(line.Result ?? "", "^local_match: api (http://127\\.0\\.0\\.1:[0-9]+) match http://127\\.0\\.0\\.1:([0-9]+)$");
            if (!m.Success)
            {
                stack.StandardInput.Close();
                stack.WaitForExit(5000);
                Assert.Fail("local_match.mjs: " + line.Result + "\n" + (err.Wait(1000) ? err.Result : ""));
            }
            err.ContinueWith(t => stackErr = t.Result, TaskScheduler.Default);
            return m.Groups[1].Value;
        }

        [TearDown]
        public void StopStack()
        {
            if (stack == null)
                return;
            try
            {
                stack.StandardInput.Close();         // local_match.mjs stops when its stdin closes
                if (!stack.WaitForExit(5000))
                    stack.Kill();
                stack.WaitForExit();
            }
            finally
            {
                stack.Dispose();
                stack = null;
            }
        }

        static ServerApi Api(IHttp http, ICloudLink cloud)
        {
            var api = new ServerApi(http, new RealClock(), new MemoryFiles(), null, new TestLog())
            {
                Cloud = cloud, RecoveryPath = "user://match_local_recovery.json", BonusPath = "user://match_local_bonus.json",
            };
            api.ShownForTests = () => false;
            api.CfgT = 1.0e9;
            api.OrdersChecked = true;
            api.InTree = false;
            return api;
        }

        // nothing out and nothing queued
        static bool Idle(ServerApi api) => !api.Busy && api.Queued == 0;

        // the frames, every 10 ms of real time, until `done` or WaitS
        static void Run(ThreadHttp http, Phone[] phones, Func<bool> done, string what)
        {
            var clock = Stopwatch.StartNew();
            double last = 0;
            while (!done())
            {
                Assert.That(clock.Elapsed.TotalSeconds, Is.LessThan(WaitS), what);
                Thread.Sleep(10);
                double now = clock.Elapsed.TotalSeconds;
                http.Process();
                foreach (Phone p in phones)
                {
                    p.Api.Process(now - last);
                    p.Search.Process(now - last);
                }
                last = now;
            }
        }

        [Test]
        public void TheGamesSearchSharesADuoRoomWithTheStacksOwnPhones()
        {
            // the TeamArenaNet scene's PlayMode test's way into a room: the player's search through ServerApi, the
            // room's three other seats through the stack's POST /local/seats
            string api = StartStack();
            using var env = new ServerUrlEnv(api);
            using var http = new ThreadHttp();
            using var web = new HttpClient { Timeout = TimeSpan.FromSeconds(WaitS + 10) };
            var phone = new Phone();
            phone.Api = Api(http, phone.Cloud);
            phone.Search = new MatchSearch(phone.Api);
            phone.Search.Seated += phone.Seats.Add;
            phone.Search.Failed += phone.Failures.Add;
            Task<string> others = web.PostAsync(api + "/local/seats", new StringContent("{\"mode\":2,\"n\":3}"))
                .ContinueWith(t => t.Result.Content.ReadAsStringAsync().Result, TaskScheduler.Default);
            phone.Search.Quick(2, Proto, Numbers);              // MatchMode.Duo: a room of four
            Run(http, new[] { phone }, () => (phone.Seats.Count > 0 || phone.Failures.Count > 0) && others.IsCompleted,
                "the four seated within " + WaitS + " s (" + phone.Search.State + ", " + phone.Search.Asks + " asks)\n" + stackErr);
            Assert.That(phone.Failures, Is.Empty, string.Join(", ", phone.Failures) + "\n" + stackErr);
            var answer = GodotJson.ParseString(others.Result) as GDict;
            Assert.That(answer?.Get("seats"), Is.InstanceOf<List<object>>(), others.Result + "\n" + stackErr);
            var seats = (List<object>)answer.Get("seats");
            Assert.That(seats, Has.Count.EqualTo(3));
            var slots = new List<long> { phone.Search.Seat.Slot };
            foreach (object o in seats)
            {
                var seat = (GDict)o;
                Assert.That(GV.Str(seat.Get("room")), Is.EqualTo(phone.Search.Seat.Room), "one room");
                slots.Add(GV.Int(seat.Get("slot")));
            }
            Assert.That(slots, Is.EquivalentTo(new long[] { 0, 1, 2, 3 }), "the four slots");
        }

        [Test]
        public void TwoPhonesAreSeatedInOneRoomOnTheLocalHostWithTicketsWaApiSigned()
        {
            string api = StartStack();
            using var env = new ServerUrlEnv(api);
            using var http = new ThreadHttp();
            var phones = new[] { new Phone(), new Phone() };
            foreach (Phone p in phones)
            {
                p.Api = Api(http, p.Cloud);
                p.Search = new MatchSearch(p.Api);
                p.Search.Seated += p.Seats.Add;
                p.Search.Failed += p.Failures.Add;
                p.Search.Quick(1, Proto, Numbers);              // MatchMode.Solo: a room of two
            }
            Run(http, phones, () => Array.TrueForAll(phones, p => p.Seats.Count > 0 || p.Failures.Count > 0),
                "both seated within " + WaitS + " s");
            foreach (Phone p in phones)
            {
                Assert.That(p.Failures, Is.Empty, "the search failed: " + string.Join(", ", p.Failures) + "\n" + stackErr);
                Assert.That(p.Seats, Has.Count.EqualTo(1), "Seated told once");
            }
            MatchSeat a = phones[0].Search.Seat, b = phones[1].Search.Seat;
            Assert.That(a.Room, Is.EqualTo(b.Room), "one room");
            Assert.That(a.Room, Does.StartWith("q-"), "a quick room");
            Assert.That(new[] { a.Team, b.Team }, Is.EquivalentTo(new[] { 0, 1 }), "the two sides");
            Assert.That(a.Slot, Is.Not.EqualTo(b.Slot));
            Assert.That((a.Mode, b.Mode), Is.EqualTo((1, 1)));
            Regex url = new Regex("^ws://127\\.0\\.0\\.1:[0-9]+/v1/match/" + Regex.Escape(a.Room) + "$");
            Assert.That(url.IsMatch(a.Url) && url.IsMatch(b.Url), Is.True, a.Url + " " + b.Url);
            Assert.That(a.Ticket, Is.Not.EqualTo(b.Ticket));
            Assert.That(a.ToString(), Does.Not.Contain(a.Ticket));
            foreach (HttpReq r in http.Sent)
                Assert.That(r.Url, Does.StartWith(api + "/v1/"), "nothing but the local wa-api");
            Assert.That(http.Sent.FindAll(r => r.Url.EndsWith("/v1/hello", StringComparison.Ordinal)), Has.Count.EqualTo(2),
                "each phone's account made by ServerApi's own hello (its first 401)");

            // a fresh ticket for the same seat (RECONNECT), then the seat given up: a new search is a new seat
            Phone one = phones[0];
            one.Search.Again();
            Run(http, phones, () => one.Seats.Count > 1 || one.Failures.Count > 0, "Again's seat");
            Assert.That(one.Failures, Is.Empty);
            MatchSeat again = one.Search.Seat;
            Assert.That((again.Room, again.Slot, again.Team, again.Url), Is.EqualTo((a.Room, a.Slot, a.Team, a.Url)), "the same seat");
            Assert.That(again.Ticket, Is.Not.EqualTo(a.Ticket), "a fresh ticket");
            int sent = http.Sent.Count;
            one.Search.Leave();
            Assert.That(one.Search.State, Is.EqualTo(MatchSearchState.Idle));
            Run(http, phones, () => http.Sent.Count > sent && Idle(one.Api), "{leave: true} sent");
            Assert.That(http.Sent[sent].Body, Is.EqualTo("{\"leave\":true}"));
            one.Search.Quick(1, Proto, Numbers);
            Run(http, phones, () => one.Search.State == MatchSearchState.Waiting || one.Search.State == MatchSearchState.Failed
                || one.Search.State == MatchSearchState.Seated, "the new search's answer");
            Assert.That(one.Search.State, Is.EqualTo(MatchSearchState.Waiting), "a new search waits for a new room (its old seat given up)");
            Assert.That(one.Search.Lobby.Get("wait"), Is.EqualTo(true));
            one.Search.Leave();
            phones[1].Search.Leave();
            Run(http, phones, () => Idle(phones[0].Api) && Idle(phones[1].Api), "the leaves sent");
        }
    }
}
