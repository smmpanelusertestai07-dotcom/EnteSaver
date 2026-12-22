// sp-e2e lane, tests only: Assets/WolfArena/Tests/Server/LocalMoneyTests.cs, assembly WolfArena.Server.Tests.
// G-11: the Unity client's money flows through the game's own ServerApi against THE GAME'S SERVER ON THIS MACHINE: wa-api
// exactly as deployed, under wrangler dev --local, with its D1 here (every migration of server/migrations, then
// Goldens/Money/seed.sql: money switched on, the welcome bonus, WITHDRAW's rule) and TranzUPI faked
// (Goldens/Money/local_money.mjs, started through local_money.sh), over real HTTP on 127.0.0.1 (.NET's HttpClient here; the
// game's is UnityHttp). BUY COINS and its payment (paid, failed, and one the phone did not watch, which the order checks
// find), a paid CUSTOM ROOM's fees, prize and refunds, WITHDRAW, a gift and TRANSACTIONS. Each phone has a key made for
// the run and its account is made by ServerApi's own hello. Nothing leaves the machine (the fake gateway refuses any
// other outbound call) and ServerConfig.LiveWrites stays false: 127.0.0.1 is a test server (ServerConfig.IsTestServer).
// No referee here (no match host: POST /v1/match/ticket would answer 503 "match_off"): the paid match is settled by the
// phones' votes (PhoneVotes, Godot's way), in a room made as the Godot game makes it (AsGodot: no "app"; a room of this
// game is the match server's to decide: Tests/UI/Search/LobbyTwoPhonesStackTests.cs plays one). The money screens stay
// hidden for players (W03): this drives ServerApi only.
// Runs only when LW_LOCAL_MONEY names the port to run the server on (a lane's own port), for example
//   LW_LOCAL_MONEY=47896 Tools/dotnet_test.sh "FullyQualifiedName~LocalMoneyTests"
// (wrangler takes about half a minute to start: the suite does not start it on its own). Ignored without it, where the
// server's code and its node_modules are not beside this Unity project (a Unity slot mirrors only the project), or where
// bash or node is not on the PATH.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Core.Crypto;

namespace WolfArena.Server.Tests
{
    public class LocalMoneyTests
    {
        const double WaitS = 60.0;                    // one step of a flow (a few calls; a vote's outcome reads RESULT_GAP_S apart)
        const double StartS = 240.0;                  // wrangler's start: the migrations, the seed, the Worker's build
        const long Bonus = 10;                        // seed.sql signup_bonus: a new account's DEPOSIT coins
        const long Fee = 10;
        const string Pay = "https://tranzupi.com/pay/";

        Process server;
        string stateDir;
        string apiUrl;
        readonly StringBuilder serverErr = new StringBuilder();
        ThreadHttp http;

        /// A phone: a key made for the run (cloud.gd's identity: an RSA-2048 key, the id the first 32 hex of the SHA-256 of
        /// its public PEM), signing as Cloud.sign_text does, and the room it is in as the relay's Cloud would say it
        /// (set by the test: the host's room tid, a player's join, the START that reached it, the members).
        sealed class Phone : ICloudLink
        {
            readonly CryptoKey key;
            readonly string pem;
            public ServerApi Api;

            public Phone()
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
            public string RoomTid { get; set; } = "";
            public string JoinState { get; set; } = "";
            public string JoinCode = "";
            public string StartedCode = "";
            public string JoiningCode() => JoinCode;
            public string RoomStartedCode() => StartedCode;
            public bool InSession() => false;
            public bool SessionMulti => false;
            public GDict Group { get; set; }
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

        /// HTTP on .NET's HttpClient (UnityHttp's rules where they matter here: the header lines as given, the body's UTF-8
        /// bytes, Result 0 for every answer, 2 for none); each answer goes to its done from Process, on the test's thread,
        /// as the game's from its frame loop.
        sealed class ThreadHttp : IHttp, IDisposable
        {
            public readonly HttpClient Client = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
            readonly ConcurrentQueue<KeyValuePair<Action<HttpResp>, HttpResp>> answered = new ConcurrentQueue<KeyValuePair<Action<HttpResp>, HttpResp>>();
            public readonly List<HttpReq> Sent = new List<HttpReq>();
            /// A call as it goes out (null: as the game made it).
            public Func<HttpReq, HttpReq> Edit;

            public void Send(HttpReq req, Action<HttpResp> done)
            {
                req = Edit != null ? Edit(req) : req;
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
                    msg.Content = new ByteArrayContent(new UTF8Encoding(false).GetBytes(req.Body ?? ""));
                    if (type != null)
                        msg.Content.Headers.ContentType = MediaTypeHeaderValue.Parse(type);
                }
                Task.Run(async () =>
                {
                    var resp = new HttpResp { Result = 2 };
                    try
                    {
                        using (HttpResponseMessage r = await Client.SendAsync(msg).ConfigureAwait(false))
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

            public void Dispose() => Client.Dispose();
        }

        // ------------------------------------------------------------------ the local server

        static string OnPath(string exe)
        {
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

        [OneTimeSetUp]
        public void StartServer()
        {
            string want = Environment.GetEnvironmentVariable("LW_LOCAL_MONEY") ?? "";
            if (!int.TryParse(want, NumberStyles.None, CultureInfo.InvariantCulture, out int port) || port < 1024 || port > 65535)
                Assert.Ignore("LW_LOCAL_MONEY names no port: the local money server (Goldens/Money/local_money.sh, wrangler dev "
                    + "--local) runs only when it does, e.g. LW_LOCAL_MONEY=47896 Tools/dotnet_test.sh \"FullyQualifiedName~LocalMoneyTests\"");
            string script = Path.Combine(Golden.Root(), "Money", "local_money.sh");
            string serverDir = Path.GetFullPath(Path.Combine(Golden.Root(), "..", "..", "server"));
            if (!File.Exists(Path.Combine(serverDir, "src", "index.js")) || !File.Exists(Path.Combine(serverDir, "node_modules", ".bin", "wrangler")))
                Assert.Ignore("the server's code and its node_modules (LoneWolfArena/server) are not beside this Unity project (a Unity "
                    + "slot mirrors only the project): Tools/dotnet_test.sh runs the local money server");
            string bash = OnPath("bash");
            if (bash == null || OnPath("node") == null)
                Assert.Ignore("bash or node is not on the PATH: the local money server did not run here");
            stateDir = Path.Combine(Path.GetTempPath(), "wa-local-money-" + Guid.NewGuid().ToString("N"));
            var start = new ProcessStartInfo(bash, "\"" + script + "\" " + port.ToString(CultureInfo.InvariantCulture) + " \"" + stateDir + "\"")
            {
                UseShellExecute = false,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
                WorkingDirectory = Path.GetDirectoryName(script),
            };
            server = Process.Start(start);
            server.ErrorDataReceived += (_, e) =>
            {
                if (e.Data != null)
                    lock (serverErr)
                        serverErr.AppendLine(e.Data);
            };
            server.BeginErrorReadLine();
            Task<string> line = server.StandardOutput.ReadLineAsync();
            bool came = line.Wait(TimeSpan.FromSeconds(StartS));
            string expect = "local_money: api http://127.0.0.1:" + port.ToString(CultureInfo.InvariantCulture);
            if (!came || line.Result != expect)
            {
                string said = came ? line.Result : "(nothing within " + StartS + " s)";
                StopServer();
                Assert.Fail("local_money.sh did not start: " + said + "\n" + ServerErr());
            }
            apiUrl = "http://127.0.0.1:" + port.ToString(CultureInfo.InvariantCulture);
        }

        string ServerErr()
        {
            lock (serverErr)
                return serverErr.ToString();
        }

        [OneTimeTearDown]
        public void StopServer()
        {
            if (server != null)
            {
                try
                {
                    server.StandardInput.Close();    // local_money.sh stops wrangler when its stdin closes
                    if (!server.WaitForExit(30000))
                        server.Kill();
                    server.WaitForExit();
                }
                finally
                {
                    server.Dispose();
                    server = null;
                }
            }
            if (stateDir != null && Directory.Exists(stateDir))
            {
                try
                {
                    Directory.Delete(stateDir, true);
                }
                catch (IOException)
                {
                    // (a file wrangler still held: the temp folder keeps it)
                }
                catch (UnauthorizedAccessException)
                {
                }
            }
            stateDir = null;
        }

        [SetUp]
        public void NewHttp() => http = new ThreadHttp();

        [TearDown]
        public void EndHttp()
        {
            http?.Dispose();
            http = null;
        }

        // ------------------------------------------------------------------ the phones

        Phone NewPhone(params Phone[] others)
        {
            var p = new Phone();
            p.Api = new ServerApi(http, new RealClock(), new MemoryFiles(), null, new TestLog())
            {
                Cloud = p, RecoveryPath = "user://local_money_recovery.json", BonusPath = "user://local_money_bonus.json",
            };
            p.Api.ShownForTests = () => false;
            p.Api.CfgT = 1.0e9;
            p.Api.OrdersChecked = true;
            p.Api.InTree = true;                     // (the frames run its timers: CheckOrders' gaps, a vote's outcome reads)
            p.Api.Hello();
            var all = new List<Phone>(others) { p };
            Run(all, () => p.Api.HelloOk, "the account made by hello");
            Assert.That(p.Api.Coins, Is.EqualTo(Bonus), "a new account's welcome bonus (seed.sql)");
            return p;
        }

        // the frames, every 10 ms of real time, until `done` or WaitS
        void Run(IList<Phone> phones, Func<bool> done, string what)
        {
            var clock = Stopwatch.StartNew();
            double last = 0;
            while (!done())
            {
                Assert.That(clock.Elapsed.TotalSeconds, Is.LessThan(WaitS), what + "\n" + ServerErr());
                Thread.Sleep(10);
                double now = clock.Elapsed.TotalSeconds;
                http.Process();
                foreach (Phone p in phones)
                    p.Api.Process(now - last);
                last = now;
            }
        }

        // one call's answer, the frames running meanwhile
        ServerReply Call(IList<Phone> phones, Action<Action<ServerReply>> call, string what)
        {
            ServerReply got = null;
            call(r => got = r);
            Run(phones, () => got != null, what);
            return got;
        }

        // the fake gateway's word on an order from now on (local_money.mjs POST /local/pay)
        void GatewaySays(string oid, string status)
        {
            string body = "{\"oid\":\"" + oid + "\",\"status\":\"" + status + "\"}";
            using (HttpResponseMessage r = http.Client.PostAsync(apiUrl + "/local/pay", new StringContent(body, Encoding.UTF8, "application/json")).Result)
                Assert.That((int)r.StatusCode, Is.EqualTo(200), "/local/pay " + status + ": " + r.Content.ReadAsStringAsync().Result);
        }

        // BUY COINS: the order (its QR shown), kept on this phone
        GDict Buy(IList<Phone> phones, Phone p, string pack, long coins, string inr)
        {
            ServerReply r = Call(phones, done => p.Api.Buy(pack, done), "/v1/buy " + pack);
            Assert.That(r.Ok, Is.True, "/v1/buy " + pack + ": " + r.Err + " " + r.Code);
            GDict o = r.Data;
            Assert.That(GV.Str(o["oid"]), Does.Match("^WA[0-9A-F]{24}$"));
            Assert.That((o["pack"], o["coins"], o["inr"]), Is.EqualTo(((object)pack, (object)coins, (object)inr)));
            Assert.That(GV.Str(o["qr_svg"]), Is.Not.Empty, "the payment page's QR");
            Assert.That(GV.Str(o["pay_url"]), Does.StartWith(Pay));
            Assert.That(Oids(p.Api.KeptOrders()), Does.Contain(GV.Str(o["oid"])), "kept on the phone (CHECK LAST PAYMENT)");
            return o;
        }

        // GET /v1/buy/<oid>: the order's state
        string State(IList<Phone> phones, Phone p, string oid)
        {
            string state = null;
            p.Api.BuyState(oid, (ok, s, err) =>
            {
                Assert.That(ok, Is.True, "/v1/buy/" + oid + ": " + err);
                state = s;
            });
            Run(phones, () => state != null, "/v1/buy/" + oid);
            return state;
        }

        // the order's state after the gateway's word on it, asked for as the PAY page does (every BUY_POLL_S while it is pending)
        string StateNow(IList<Phone> phones, Phone p, string oid)
        {
            string state = State(phones, p, oid);
            for (int i = 0; i < 3 && state == "pending"; i++)
            {
                var gap = Stopwatch.StartNew();
                Run(phones, () => gap.Elapsed.TotalSeconds >= ServerApi.BUY_POLL_S, "the PAY page's next look");
                state = State(phones, p, oid);
            }
            return state;
        }

        // a pack bought and paid, as the PAY page sees it
        void BuyPaid(IList<Phone> phones, Phone p, string pack, long coins, string inr)
        {
            long before = p.Api.Coins;
            string oid = GV.Str(Buy(phones, p, pack, coins, inr)["oid"]);
            Assert.That(State(phones, p, oid), Is.EqualTo("pending"), "nobody paid yet");
            GatewaySays(oid, "SUCCESS");
            Assert.That(StateNow(phones, p, oid), Is.EqualTo("paid"));
            Assert.That(p.Api.Coins, Is.EqualTo(before + coins), "the coins credited (the answer's balance)");
        }

        static List<string> Oids(List<object> orders)
        {
            var ids = new List<string>();
            foreach (object o in orders)
                ids.Add(GV.Str(((GDict)o)["oid"]));
            return ids;
        }

        // TRANSACTIONS (GET /v1/tx): the items, newest first
        List<object> Tx(IList<Phone> phones, Phone p)
        {
            string err = null;
            p.Api.FetchTx((ok, e) => err = ok ? "" : e);
            Run(phones, () => err != null, "/v1/tx");
            Assert.That(err, Is.Empty, "/v1/tx");
            return p.Api.Tx;
        }

        // the items' kinds and amounts, oldest first ("buy 10", "fee -10"), and the sums of the coin changes (orders
        // that brought no coins left out) and of their WINNING part
        static List<string> Moves(List<object> tx, out long coins, out long win)
        {
            var moves = new List<string>();
            coins = 0;
            win = 0;
            for (int i = tx.Count - 1; i >= 0; i--)
            {
                var e = (GDict)tx[i];
                if (GV.Truthy(e.Get("pending", false)))
                    continue;
                long d = GV.Int(e["d"]), w = GV.Int(e["w"]);
                coins += d;
                win += w;
                moves.Add(GV.Str(e["kind"]) + " " + d.ToString(CultureInfo.InvariantCulture));
            }
            return moves;
        }

        static string NewCode() => (100000 + new Random(Guid.NewGuid().GetHashCode()).Next(0, 900000)).ToString(CultureInfo.InvariantCulture);

        static GDict Member(Phone p, long team, long slot) => new GDict { ["id"] = p.MyId, ["team"] = team, ["slot"] = slot, ["name"] = "P" + slot.ToString(CultureInfo.InvariantCulture) };

        // the calls that make and join a paid room as the Godot game sends them: no "app", signed again by the phone they come from
        static HttpReq AsGodot(HttpReq req, IList<Phone> phones)
        {
            string path = new Uri(req.Url).AbsolutePath;
            if (path != "/v1/t/create" && !(path.StartsWith("/v1/t/", StringComparison.Ordinal) && path.EndsWith("/join", StringComparison.Ordinal)))
                return req;
            var body = (GDict)GodotJson.ParseString(req.Body);
            Assert.That(body.Erase("app"), Is.True, path + ": which game it comes from");
            foreach (Phone p in phones)
            {
                if (Array.IndexOf(req.Headers, "X-WA-Id: " + p.MyId) < 0)
                    continue;
                string text = GodotJson.Stringify(body);
                return new HttpReq { Method = req.Method, Url = req.Url, Body = text, TimeoutS = req.TimeoutS, Headers = ServerApi.SignedHeaders(p, req.Method, path, text, p.Api.LastTs()) };
            }
            Assert.Fail(path + ": no phone of the test signed it");
            return req;
        }

        // a paid CUSTOM ROOM made by `host` (fee, 1 v 1) and joined by `player` (its fee taken): the challenge's tid. asGodot: a room
        // of the Godot game, whose match the phones' votes decide
        string PaidRoom(IList<Phone> phones, Phone host, Phone player, long fee, out string code, bool asGodot = false)
        {
            http.Edit = asGodot ? r => AsGodot(r, phones) : (Func<HttpReq, HttpReq>)null;
            code = NewCode();
            string c = code;
            long hostCoins = host.Api.Coins, playerCoins = player.Api.Coins;
            var info = new GDict { ["code"] = c, ["name"] = "LOCAL PAID", ["size"] = 1L, ["fee"] = fee, ["rules"] = "", ["public"] = true, ["pw"] = false };
            // (the host's room carries the challenge from its answer on, as RoomsFlow.CreatePaid's OpenRoom: FollowPaid keeps it)
            ServerReply made = Call(phones, done => host.Api.CreateChallenge(info, r =>
            {
                if (r.Ok)
                    host.RoomTid = GV.Str(r.Data["tid"]);
                done(r);
            }), "/v1/t/create");
            Assert.That(made.Ok, Is.True, "/v1/t/create: " + made.Err + " " + made.Code);
            string tid = GV.Str(made.Data["tid"]);
            Assert.That(host.Api.Coins, Is.EqualTo(hostCoins), "the host's fee is taken at START, not at CREATE");
            var card = new GDict { ["tid"] = tid, ["fee"] = fee, ["code"] = c, ["host"] = host.MyId, ["size"] = 1L, ["name"] = "LOCAL PAID" };
            // (the player's join of the room follows the fee's answer, as RoomsFlow.PayEntry's JoinNow)
            ServerReply joined = Call(phones, done => player.Api.JoinChallenge(card, r =>
            {
                if (r.Ok)
                {
                    player.JoinCode = c;
                    player.JoinState = "in";
                }
                done(r);
            }), "/v1/t/<tid>/join");
            http.Edit = null;
            Assert.That(joined.Ok, Is.True, "/v1/t/<tid>/join: " + joined.Err + " " + joined.Code);
            Assert.That(player.Api.Coins, Is.EqualTo(playerCoins - fee), "the player's fee is taken at JOIN");
            return tid;
        }

        // ------------------------------------------------------------------ the tests

        [Test]
        public void BuyCoins_APaymentIsCredited_AFailedOneIsNot_AndOneThePhoneDidNotWatchIsFoundByTheOrderChecks()
        {
            using var env = new ServerUrlEnv(apiUrl);
            Phone a = NewPhone();
            var phones = new[] { a };

            // BUY COINS: the order, its QR, pending until the gateway says SUCCESS, then credited
            BuyPaid(phones, a, "p10", 10, "10.00");
            Assert.That(a.Api.Coins, Is.EqualTo(Bonus + 10));
            Assert.That(a.Api.WinCoins, Is.EqualTo(0), "bought coins are DEPOSIT, never WINNING");
            Run(phones, () => a.Api.Ledger.Count >= 2, "the COINS page's rows read again after the payment (FetchMe)");

            // a payment that failed: no coins, the order finished as failed
            string failed = GV.Str(Buy(phones, a, "p50", 50, "50.00")["oid"]);
            GatewaySays(failed, "FAILURE");
            Assert.That(StateNow(phones, a, failed), Is.EqualTo("failed"));
            Assert.That(a.Api.Coins, Is.EqualTo(Bonus + 10), "a failed payment brings nothing");

            // paid while the phone was not watching (BACK on the PAY page, the app closed): the order checks find it
            string left = GV.Str(Buy(phones, a, "p10", 10, "10.00")["oid"]);
            GatewaySays(left, "SUCCESS");
            Assert.That(Oids(a.Api.OpenOrders()), Is.EqualTo(new[] { left }), "the only order not finished on the phone");
            long added = -1, paidN = -1;
            a.Api.CoinsAdded += n => added = n;
            a.Api.CheckOrders(n => paidN = n);
            Run(phones, () => paidN >= 0, "CheckOrders");
            Assert.That((paidN, added), Is.EqualTo((1L, 10L)), "one order found paid: +10 COINS ADDED");
            Assert.That(a.Api.Coins, Is.EqualTo(Bonus + 20));
            Assert.That(a.Api.OpenOrders(), Is.Empty, "every kept order finished");

            // TRANSACTIONS: the bonus and both payments as rows, the failed order as an order that brought nothing
            List<object> tx = Tx(phones, a);
            Assert.That(Moves(tx, out long coins, out long win), Is.EqualTo(new[] { "bonus 10", "buy 10", "buy 10" }));
            Assert.That((coins, win), Is.EqualTo((a.Api.Coins, 0L)), "the rows add up to the wallets");
            GDict failedItem = null;
            foreach (object o in tx)
            {
                var e = (GDict)o;
                if (GV.Str(e["ref"]) == failed)
                    failedItem = e;
            }
            Assert.That(failedItem, Is.Not.Null, "the failed order listed");
            Assert.That((failedItem["state"], failedItem.Get("pending")), Is.EqualTo(((object)"failed", (object)true)));
            Assert.That(ServerApi.TxStatus("failed"), Is.Not.Empty, "a status the page shows");
            foreach (HttpReq r in http.Sent)
                Assert.That(r.Url, Does.StartWith(apiUrl + "/v1/"), "the game called nothing but the local wa-api");
        }

        [Test]
        public void APaidRoomsPrizeIsWithdrawn_AGiftAndTwoRefundsMoveTheCoins_AndBothLedgersAddUp()
        {
            using var env = new ServerUrlEnv(apiUrl);
            Phone a = NewPhone();
            Phone b = NewPhone(a);
            var phones = new[] { a, b };
            BuyPaid(phones, a, "p10", 10, "10.00");  // (Rs 10 bought: WITHDRAW's rule, and what a gift may send)
            BuyPaid(phones, b, "p10", 10, "10.00");

            // a paid CUSTOM ROOM, 1 v 1: B's fee at JOIN, A's at START, the pot both fees
            string tid = PaidRoom(phones, a, b, Fee, out string code, asGodot: true);
            var members = new List<object> { Member(a, 0, 0), Member(b, 1, 1) };
            a.Group = new GDict { ["members"] = members };
            b.Group = new GDict { ["members"] = members };
            ServerReply started = Call(phones, done => a.Api.StartChallenge(ServerApi.RosterFrom(members, 1), done), "/v1/t/<tid>/start");
            Assert.That(started.Ok, Is.True, "/v1/t/<tid>/start: " + started.Err + " " + started.Code);
            Assert.That((a.Api.Coins, b.Api.Coins), Is.EqualTo((Bonus + 10 - Fee, Bonus + 10 - Fee)), "both fees held");
            b.StartedCode = code;                    // (the room's START reached B: Cloud.room_started_code)
            a.Api.MatchStarting(a);
            b.Api.MatchStarting(b);
            Assert.That(a.Api.ResultDue() && b.Api.ResultDue(), Is.True, "both phones' match is the challenge's (G1)");

            // the phones' votes (PhoneVotes): BLUE (A) won; the prize is the pot, as DIAMONDS
            var linesA = new List<string>();
            var linesB = new List<string>();
            a.Api.ReportResult(ServerApi.WinTeam(true, false, false, 0), false, linesA.Add);
            b.Api.ReportResult(ServerApi.WinTeam(false, false, false, 1), false, linesB.Add);
            Run(phones, () => linesA.Count >= 2 && linesB.Count >= 2 && Last(linesA) != ServerApi.WAITING_LINE && Last(linesB) != ServerApi.WAITING_LINE,
                "both outcome lines");
            Assert.That(linesA[0], Is.EqualTo(ServerApi.WAITING_LINE));
            Assert.That(Last(linesA), Is.EqualTo(GStr.Format(ServerApi.WON_FMT, 2 * Fee)), string.Join(" | ", linesA));
            Assert.That(Last(linesB), Is.EqualTo("ENTRY LOST"), string.Join(" | ", linesB));
            // (the wallets as the lobby reads them again after the match: the first vote's answer said "not decided yet")
            Assert.That(Call(phones, done => a.Api.FetchMe(done), "A's /v1/me").Ok && Call(phones, done => b.Api.FetchMe(done), "B's /v1/me").Ok, Is.True);
            Assert.That((a.Api.Coins, a.Api.WinCoins), Is.EqualTo((Bonus + 10 - Fee + 2 * Fee, 2 * Fee)), "A: its deposit and the pot as DIAMONDS");
            Assert.That((b.Api.Coins, b.Api.WinCoins), Is.EqualTo((Bonus + 10 - Fee, 0L)), "B: its fee gone");

            // WITHDRAW 10 of the 20 DIAMONDS (seed.sql offers 10): the request waits for the owner; its diamonds are out
            ServerReply wd = Call(phones, done => a.Api.Withdraw("winner.local@upi", 10, done), "/v1/withdraw");
            Assert.That(wd.Ok, Is.True, "/v1/withdraw: " + wd.Err + " " + wd.Code);
            Assert.That(GV.Str(wd.Data["state"]), Is.EqualTo("requested"));
            Assert.That((a.Api.Coins, a.Api.WinCoins), Is.EqualTo((Bonus + 10 - Fee + Fee, Fee)));
            ServerReply tooMuch = Call(phones, done => a.Api.Withdraw("winner.local@upi", 100, done), "/v1/withdraw 100");
            Assert.That((tooMuch.Ok, tooMuch.Code, tooMuch.Err), Is.EqualTo((false, 402, "coins")), "not enough coins at all: nothing taken");
            Assert.That((a.Api.Coins, a.Api.WinCoins), Is.EqualTo((Bonus + 10 - Fee + Fee, Fee)));

            // a gift of 5 DEPOSIT coins from A to B (the spectator's SEND COINS: POST /v1/gift, signed by the game's queue)
            var gift = new GDict { ["to"] = b.MyId, ["amount"] = 5L, ["op"] = Guid.NewGuid().ToString("N") };
            ServerReply sent = Call(phones, done => a.Api.Request("POST", "/v1/gift", gift, done), "/v1/gift");
            Assert.That(sent.Ok, Is.True, "/v1/gift: " + sent.Err + " " + sent.Code);
            a.Api.TakeCoins(sent.Data);
            ServerReply bMe = Call(phones, done => b.Api.FetchMe(done), "B's /v1/me");
            Assert.That(bMe.Ok, Is.True);
            long aNow = Bonus + 10 - Fee + Fee - 5, bNow = Bonus + 10 - Fee + 5;
            Assert.That((a.Api.Coins, b.Api.Coins), Is.EqualTo((aNow, bNow)));

            // REFUNDS: B hosts a paid room and A joins it; A's join ends before START (the room left): A's fee back
            string second = PaidRoom(phones, b, a, 5, out _);
            Assert.That(a.Api.Coins, Is.EqualTo(aNow - 5));
            a.JoinState = "";                        // (FollowPaid: the join ended, DropPaid /leave)
            Run(phones, () => a.Api.Coins == aNow && a.Api.Paid.IsEmpty(), "A's fee back after its /leave");
            // .. and B calls its next room off (its room closed): every fee back, the host's own never taken
            ServerReply bClose = Call(phones, done => b.Api.DropPaid(() => done(new ServerReply { Ok = true })), "B's /cancel of " + second);
            Assert.That(bClose.Ok, Is.True);
            string third = PaidRoom(phones, b, a, 5, out _);
            Assert.That(a.Api.Coins, Is.EqualTo(aNow - 5));
            b.RoomTid = "";                          // (FollowPaid: the host's room is gone, DropPaid /cancel)
            Run(phones, () => b.Api.Paid.IsEmpty() && !b.Api.CallingOff, "B's /cancel of " + third);
            Call(phones, done => a.Api.FetchMe(done), "A's /v1/me");
            Assert.That((a.Api.Coins, b.Api.Coins), Is.EqualTo((aNow, bNow)), "every fee of the two rooms called off came back");

            // TRANSACTIONS: every move on both sides, adding up to the wallets
            List<object> txA = Tx(phones, a), txB = Tx(phones, b);
            Assert.That(Moves(txA, out long coinsA, out long winA), Is.EqualTo(new[]
            {
                "bonus 10", "buy 10", "fee -10", "prize 20", "withdraw -10", "gift -5", "fee -5", "refund 5", "fee -5", "refund 5",
            }));
            Assert.That((coinsA, winA), Is.EqualTo((a.Api.Coins, a.Api.WinCoins)), "A's rows add up to its wallets");
            Assert.That(Moves(txB, out long coinsB, out long winB), Is.EqualTo(new[] { "bonus 10", "buy 10", "fee -10", "gift 5" }));
            Assert.That((coinsB, winB), Is.EqualTo((b.Api.Coins, 0L)), "B's rows add up to its wallets");
            GDict request = null;
            foreach (object o in txA)
            {
                var e = (GDict)o;
                if (GV.Str(e["kind"]) == "withdraw")
                    request = (GDict)e["withdrawal"];
            }
            Assert.That(request, Is.Not.Null.And.Not.Empty, "the WITHDRAW row carries its request");
            Assert.That((GV.Str(request.Get("state", "")), GV.Str(request.Get("upi", ""))), Is.EqualTo(("requested", "winner.local@upi")));
            Assert.That(tid, Is.Not.Empty);
            foreach (HttpReq r in http.Sent)
                Assert.That(r.Url, Does.StartWith(apiUrl + "/v1/"), "the game called nothing but the local wa-api");
        }

        static string Last(List<string> lines) => lines.Count > 0 ? lines[lines.Count - 1] : "";
    }
}
