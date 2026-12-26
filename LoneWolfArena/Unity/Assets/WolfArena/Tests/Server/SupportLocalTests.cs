// tests only: Assets/WolfArena/Tests/Server/SupportLocalTests.cs (WolfArena.Server.Tests; dotnet, and the Editor's EditMode).
// INBOX and SUPPORT (new in Unity, OWNER CHANGE 23 Dec) through the game's own ServerApi against THE SERVER'S OWN CODE
// (Goldens/Support/local_support.mjs, which each test starts and stops: the real wa-api, every route as deployed, and the real
// admin panel over one database, node's sqlite in memory), over real HTTP on 127.0.0.1: a question goes to the team with what
// it is about, the team answers and closes it in the panel, the lobby's count follows, the answer is read; every limit of the
// server has its words; both sides clean and count the words the same; a message of the INBOX is shown and read. Each phone
// has a key made for the run, its account is made by ServerApi's own hello. The rules without a server: NotesRulesTests,
// SupportRulesTests; the page: Tests/UI/InboxPageTests.
// Ignored where node is not on the PATH, or where the server's code (LoneWolfArena/server, with src/support.js) is neither
// beside this Unity project nor named by LW_SERVER_CODE (a Unity slot mirrors only the project: ServerCode).
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Core.Crypto;

namespace WolfArena.Server.Tests
{
    public class SupportLocalTests
    {
        const double WaitS = 40.0;                    // the stack's start, and one step (a few calls)

        Process stack;
        string stackErr = "", url = "";
        ServerUrlEnv env;
        ThreadHttp http;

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

        /// HTTP on the tests' own LoopbackHttp, as MatchSearchLocalTests has it: each answer goes to its done from Process, on the
        /// test's thread, as the game's from its frame loop.
        sealed class ThreadHttp : IHttp
        {
            static readonly TimeSpan AnswerWait = TimeSpan.FromSeconds(20);
            readonly ConcurrentQueue<(Action<HttpResp> done, HttpResp resp)> answered = new ConcurrentQueue<(Action<HttpResp>, HttpResp)>();

            public void Send(HttpReq req, Action<HttpResp> done)
            {
                string method = req.Method == "POST" ? "POST" : "GET", to = req.Url;
                byte[] body = method == "POST" ? new UTF8Encoding(false).GetBytes(req.Body ?? "") : null;
                string[] headers = (string[])req.Headers.Clone();
                Task.Run(() =>
                {
                    var resp = new HttpResp { Result = 2 };
                    try
                    {
                        LoopbackHttp.Answer r = LoopbackHttp.Send(method, to, headers, body, AnswerWait);
                        resp = new HttpResp { Result = 0, Code = r.Code, Headers = r.Headers.ToArray(), Body = r.Body };
                    }
                    catch (Exception)
                    {
                        // no answer: Result 2 (RESULT_CANT_CONNECT), code 0
                    }
                    answered.Enqueue((done, resp));
                });
            }

            public void Process()
            {
                while (answered.TryDequeue(out (Action<HttpResp> done, HttpResp resp) a))
                    a.done(a.resp);
            }
        }

        static string NodeOnPath()
        {
            string exe = Environment.OSVersion.Platform == PlatformID.Win32NT ? "node.exe" : "node";
            return (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator).Where(dir => dir.Length != 0)
                .Select(dir => Path.Combine(dir, exe)).FirstOrDefault(File.Exists);
        }

        // ------------------------------------------------------------------ the server's code, started

        [SetUp]
        public void StartStack()
        {
            string tree = ServerCode.Tree();
            if (tree == null || !File.Exists(Path.Combine(tree, "server", "src", "support.js")))
                Assert.Ignore("the server's code with SUPPORT (LoneWolfArena/server/src/support.js) is neither beside this Unity project nor named by "
                    + ServerCode.EnvName);
            string node = NodeOnPath(), script = Path.Combine(tree, "Unity", "Goldens", "Support", "local_support.mjs");
            if (node == null)
                Assert.Ignore("node is not on the PATH: the server's code did not run here");
            stack = Process.Start(new ProcessStartInfo(node, "--disable-warning=ExperimentalWarning \"" + script + "\"")
            {
                UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true,
                WorkingDirectory = Path.GetDirectoryName(script),
            });
            stackErr = "";
            Task<string> err = stack.StandardError.ReadToEndAsync(), line = stack.StandardOutput.ReadLineAsync();
            Assert.That(line.Wait(TimeSpan.FromSeconds(WaitS)), Is.True, "local_support.mjs listens within " + WaitS + " s");
            Match m = Regex.Match(line.Result ?? "", "^local_support: api (http://127\\.0\\.0\\.1:[0-9]+)$");
            if (!m.Success)
            {
                stack.StandardInput.Close();
                stack.WaitForExit(5000);
                Assert.Fail("local_support.mjs: " + line.Result + "\n" + (err.Wait(1000) ? err.Result : ""));
            }
            err.ContinueWith(t => stackErr = t.Result, TaskScheduler.Default);
            url = m.Groups[1].Value;
            env = new ServerUrlEnv(url);
            http = new ThreadHttp();
        }

        [TearDown]
        public void StopStack()
        {
            env?.Dispose();
            env = null;
            if (stack == null)
                return;
            try
            {
                stack.StandardInput.Close();         // local_support.mjs stops when its stdin closes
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

        /// A new player's phone.
        ServerApi Phone() => new ServerApi(http, new RealClock(), new MemoryFiles(), null, new TestLog())
        {
            Cloud = new RunCloud(), RecoveryPath = "user://support_local_recovery.json", BonusPath = "user://support_local_bonus.json",
            ShownForTests = () => false, CfgT = 1.0e9, OrdersChecked = true, InTree = false,
        };

        // the game's frames, every 5 ms of real time, until `done`
        void Run(ServerApi api, Func<bool> done, string what)
        {
            var clock = Stopwatch.StartNew();
            double last = 0;
            while (!done())
            {
                Assert.That(clock.Elapsed.TotalSeconds, Is.LessThan(WaitS), what + "\n" + stackErr);
                Thread.Sleep(5);
                double now = clock.Elapsed.TotalSeconds;
                http.Process();
                api.Process(now - last);
                last = now;
            }
        }

        // one question of the game to the server, answered
        T Ask<T>(ServerApi api, Action<Action<T>> call, string what) where T : class
        {
            T got = null;
            call(a => got = a);
            Run(api, () => got != null, what);
            return got;
        }

        SupportList Questions(ServerApi api) => Ask<SupportList>(api, api.FetchSupport, "GET /v1/support");

        SupportSent Send(ServerApi api, long id, string topic, string about, string words, string device = "Test phone") =>
            Ask<SupportSent>(api, done => api.SendSupport(id, topic, about, words, device, done), "POST /v1/support/send");

        // calls that answer nothing: until none of them is out
        void Idle(ServerApi api, Action call, string what)
        {
            call();
            Run(api, () => !api.Busy && api.Queued == 0, what);
        }

        void Lobby(ServerApi api) => Idle(api, api.PollLobby, "GET /v1/lobby");

        // the team, in the panel (local_support.mjs' own calls)
        GDict Team(string call, GDict body) => Team(call, GodotJson.Stringify(body));

        GDict Team(string call, string body)
        {
            LoopbackHttp.Answer r = LoopbackHttp.Send("POST", url + "/local/" + call, new[] { "Content-Type: application/json" },
                new UTF8Encoding(false).GetBytes(body), TimeSpan.FromSeconds(WaitS));
            Assert.That(r.Code, Is.EqualTo(200), "/local/" + call + ": " + r.Text + "\n" + stackErr);
            return (GDict)GodotJson.ParseString(r.Text);
        }

        static GDict About(long id) => new GDict { ["id"] = id };

        static string[] Words(SupportTicket t) => t.Msgs.Select(m => m.Words).ToArray();

        // a text in JSON with every sign as its number (GodotJson writes the control signs as Godot does, which node does not read;
        // the game itself sends cleaned words only)
        static string Json(string text) =>
            "\"" + string.Concat(text.Select(c => "\\u" + ((int)c).ToString("x4", CultureInfo.InvariantCulture))) + "\"";

        // ------------------------------------------------------------------ the tests

        const string TYPED = " \u0928\u092E\u0938\u094D\u0924\u0947 \U0001F64F  my game\tstops.\r\n\r\n\r\nIt is <b>slow</b> \u2013 100% ";

        [Test]
        public void AQuestionReachesTheTeamAndItsAnswerComesBack()
        {
            ServerApi phone = Phone();
            Lobby(phone);
            Assert.That((phone.InboxUnread, phone.SupportUnread), Is.EqualTo((0, 0)), "both are switched on, nothing is new");
            SupportList list = Questions(phone);
            Assert.That(list.Ok, Is.True, list.Text);
            Assert.That(list.Tickets, Is.Empty);
            Assert.That((list.OpenMax, list.LeftToday, list.KeepDays), Is.EqualTo((2, 5, 90)));

            SupportSent sent = Send(phone, 0, "bug", "", TYPED, "A phone\nMODEL 5");
            Assert.That(sent.Ok, Is.True, sent.Err + " " + sent.Code);
            Assert.That(sent.LeftToday, Is.EqualTo(4));
            SupportTicket t = Questions(phone).Tickets.Single();
            Assert.That((t.Id, t.Topic, t.Ref, t.State, t.Unread), Is.EqualTo((sent.Id, "bug", "", SupportRules.OPEN, false)));
            Assert.That(Words(t), Is.EqualTo(new[] { SupportRules.CleanWords(TYPED) }), "as the game cleans them itself");
            Assert.That(t.Msgs[0].Mine, Is.True);
            Assert.That(Math.Abs(t.Msgs[0].At - DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()), Is.LessThan(5 * 60000L), "unix ms");

            GDict seen = Team("ticket", About(t.Id)), ticket = (GDict)seen.Get("ticket");
            Assert.That((GV.Str(ticket.Get("topic")), GV.Int(ticket.Get("ver")), GV.Str(ticket.Get("device"))), Is.EqualTo(("bug", phone.InstalledCode, "A phone MODEL 5")),
                "what goes along");
            Assert.That(GV.Str(((GDict)((List<object>)seen.Get("msgs"))[0]).Get("text")), Is.EqualTo(SupportRules.CleanWords(TYPED)));

            SupportSent again = Send(phone, 0, "bug", "", TYPED, "A phone\nMODEL 5");
            Assert.That((again.Ok, again.Id, again.LeftToday), Is.EqualTo((true, sent.Id, 4)), "sent again after a lost answer: no second message");

            string part = string.Concat(Enumerable.Repeat("words ", 44)).Trim(), answer = part + "\n\n" + part + "\n\n" + part;       // (789 characters)
            Team("answer", new GDict { ["id"] = t.Id, ["text"] = answer });
            Lobby(phone);
            Assert.That(phone.SupportUnread, Is.EqualTo(1), "the lobby says that an answer came");
            t = Questions(phone).Tickets.Single();
            Assert.That((t.State, t.Unread), Is.EqualTo((SupportRules.ANSWERED, true)));
            Assert.That(Words(t), Is.EqualTo(new[] { SupportRules.CleanWords(TYPED), answer }));
            Assert.That(t.Msgs[1].Mine, Is.False);
            Idle(phone, () => phone.ReadSupport(t.Id, t.LastAnswer), "POST /v1/support/read");
            Assert.That(phone.SupportUnread, Is.EqualTo(0));
            Assert.That(Questions(phone).Tickets.Single().Unread, Is.False);

            sent = Send(phone, t.Id, "bug", "", "It works now, thank you.");
            Assert.That((sent.Ok, sent.Id, sent.LeftToday), Is.EqualTo((true, t.Id, 3)), sent.Err);
            Assert.That(Questions(phone).Tickets.Single().State, Is.EqualTo(SupportRules.OPEN), "it waits for the team again");
            Team("answer", new GDict { ["id"] = t.Id, ["text"] = "Good to hear.", ["close"] = true });
            t = Questions(phone).Tickets.Single();
            Assert.That((t.State, t.Unread, t.Msgs.Count), Is.EqualTo((SupportRules.CLOSED, true, 4)), "answered and closed in one step");
            Assert.That(SupportRules.CanReply(t), Is.False);
            sent = Send(phone, t.Id, "bug", "", "One more thing about it.");
            Assert.That((sent.Ok, sent.Err, sent.Text), Is.EqualTo((false, "support_closed", SupportRules.CLOSED_TEXT)));
        }

        /// <summary>An answer that came while he read stays new: only what the page showed is read.</summary>
        [Test]
        public void AnAnswerThatCameWhileHeReadStaysNew()
        {
            ServerApi phone = Phone();
            long id = Send(phone, 0, "idea", "", "A map in the hills.").Id;
            Team("answer", new GDict { ["id"] = id, ["text"] = "The first answer." });
            SupportTicket shown = Questions(phone).Tickets.Single();
            Thread.Sleep(5);
            Team("answer", new GDict { ["id"] = id, ["text"] = "The second answer." });
            Idle(phone, () => phone.ReadSupport(id, shown.LastAnswer), "POST /v1/support/read");
            Assert.That(phone.SupportUnread, Is.EqualTo(1));
            Assert.That(Questions(phone).Tickets.Single().Unread, Is.True);
        }

        /// <summary>A payment: the order he picks from his own TRANSACTIONS goes with it, one that is not his does not.</summary>
        [Test]
        public void TheOrderItIsAboutGoesWithIt()
        {
            ServerApi phone = Phone(), other = Phone();
            ServerReply order = Ask<ServerReply>(phone, done => phone.Buy("p10", done), "POST /v1/buy");
            Assert.That(order.Ok, Is.True, order.Err);
            string oid = GV.Str(order.Data["oid"]);
            Team("paid", new GDict { ["oid"] = oid });
            string state = Ask<string>(phone, done => phone.BuyState(oid, (ok, s, err) => done(s)), "GET /v1/buy/<oid>");
            Assert.That(state, Is.EqualTo("paid"));

            Lobby(phone);
            Assert.That(phone.InboxUnread, Is.EqualTo(1), "the server's message that the coins are there");
            NotesAnswer notes = Ask<NotesAnswer>(phone, phone.FetchNotes, "GET /v1/notes");
            Assert.That(notes.Rows.Single().Title, Is.EqualTo("Coins added"));
            Assert.That(NotesRules.GoOf(notes.Rows[0].Go, out _), Is.EqualTo(NoteGo.Coins));

            Ask<string>(phone, done => phone.FetchTx((ok, err) => done(err)), "GET /v1/tx");
            SupportPick pick = SupportRules.PicksOf("payment", phone.Tx).Single();
            Assert.That(pick.Ref, Is.EqualTo(oid));
            long id = Send(phone, 0, "payment", pick.Ref, "The coins came twice.").Id;
            Assert.That(Questions(phone).Tickets.Single().Ref, Is.EqualTo(oid));
            Assert.That(Team("ticket", About(id)).Get("about"), Is.InstanceOf<GDict>(), "the panel shows the order");

            Assert.That(Send(other, 0, "payment", oid, "My coins did not come.").Ok, Is.True, "his words count all the same");
            Assert.That(Questions(other).Tickets.Single().Ref, Is.EqualTo(""));
        }

        [Test]
        public void EveryLimitOfTheServerHasItsWords()
        {
            ServerApi phone = Phone();
            long first = Send(phone, 0, "bug", "", "The first question.").Id;
            Assert.That(Send(phone, 0, "idea", "", "The second question.").Ok, Is.True);
            SupportSent no = Send(phone, 0, "other", "", "The third question.");
            Assert.That((no.Ok, no.Code, no.Err, no.Text), Is.EqualTo((false, 409, "support_open", SupportRules.OPEN_TEXT)), "two of his wait already");
            Assert.That(SupportRules.AskRefusal(Questions(phone)), Is.EqualTo(SupportRules.OPEN_TEXT), "and the page knows it before he types");
            for (int left = 2; left >= 0; left--)
                Assert.That(Send(phone, first, "bug", "", "More about it, " + left + " left.").LeftToday, Is.EqualTo(left));
            no = Send(phone, first, "bug", "", "One too many today.");
            Assert.That((no.Ok, no.Code, no.Err, no.Text), Is.EqualTo((false, 429, "support_day", SupportRules.DAY_TEXT)));
            Assert.That(SupportRules.ReplyRefusal(Questions(phone)), Is.EqualTo(SupportRules.DAY_TEXT));

            Team("set", new GDict { ["support"] = false });
            Lobby(phone);
            Assert.That(phone.SupportUnread, Is.EqualTo(-1), "switched off: the lobby does not speak of it");
            SupportList off = Questions(phone);
            Assert.That((off.Ok, off.Off, off.Text), Is.EqualTo((false, true, SupportRules.OFF_TEXT)));
            no = Send(phone, first, "bug", "", "Is anybody there?");
            Assert.That((no.Ok, no.Off, no.Text), Is.EqualTo((false, true, SupportRules.OFF_SENT)));
            Team("set", new GDict { ["notes"] = false });
            Lobby(phone);
            Assert.That(phone.InboxUnread, Is.EqualTo(-1));
            Assert.That(Ask<NotesAnswer>(phone, phone.FetchNotes, "GET /v1/notes").Off, Is.True);
        }

        /// <summary>The page counts and cleans what is typed as the server does it: what one takes the other does not refuse.</summary>
        [Test]
        public void BothSidesCleanTheWordsTheSame()
        {
            var typed = new List<string>
            {
                "", " ", "plain words", "  two  spaces \t and a tab ", "a\r\nb\rc\nd", "a\n\n\n\nb", "a \n \n \n b", "a\u2028b\u2029c\u0085d\vE\fF", TYPED,
                "\u0915\u094D\u200D\u0937 \u0C95\u0CCD\u200C\u0CB7", "\U0001F468\u200D\U0001F469\u200D\U0001F467 \u2764\uFE0F 1\uFE0F\u20E3 \u263A\uFE0E", "\U0001F1EE\U0001F1F3",
                "a\u200Bb\u200Ec\u200Fd\u202Ae\u202Ef\u2060g\uFEFFh\u00ADi", "a\u00A0b\u2003c\u3000d\u1680e", "x\u0000y\u0007z\u007F\u009F", "\uE000private\uF8FF",
                "a\u034Fb\u115Fc\u1160d\u3164e\uFFA0f\u17B4g\u180Eh\u180Bi", "a\uFE00b\uFE01c\uFFF9d\uFFFBe", "a\U000E0041b\U000E0101c\U0001D173d", "\u202Etxt.exe", "\n\nfirst\n\n",
                "\u200D\uFE0Fone \u200Ctwo\n\uFE0E three\u200D ", "a\u200D\uFE0F\u200D\u200C\uFE0Eb\u200C\u200Cc", "a \u200B\u200D\u200B\u200Db\n\u200D\nc", "\u2800a\u2800\u2800b \u2800",
                "\u200C\u200D\uFE0E\uFE0F\u200C\u200D", "\u2800 \u200D\u2800\n\u2800", new string('\uD83D', 1) + "\u200D\u200D\u200D", "\t\u200Dtab\u00A0\uFE0Fend",
            };
            List<object> server = (List<object>)Team("clean", "{\"words\":[" + string.Join(",", typed.Select(Json)) + "]}").Get("clean");
            Assert.That(server.Count, Is.EqualTo(typed.Count));
            for (int i = 0; i < typed.Count; i++)
                Assert.That(SupportRules.CleanWords(typed[i]), Is.EqualTo(server[i] as string), "text " + i + ": " + Uri.EscapeDataString(typed[i]));

            // the borders: 10 and 500 characters, an emoji is one
            ServerApi phone = Phone();
            string smile = "\U0001F642";
            Assert.That(Send(phone, 0, "idea", "", string.Concat(Enumerable.Repeat(smile, 10))).Ok, Is.True);
            Assert.That(Send(phone, 0, "bug", "", string.Concat(Enumerable.Repeat(smile, 500))).Ok, Is.True);
            Assert.That(Words(Questions(phone).Tickets[0]).Single(), Is.EqualTo(string.Concat(Enumerable.Repeat(smile, 500))));
        }

        [Test]
        public void AMessageToEverybodyIsShownAndRead_ANewerOneStaysNew()
        {
            ServerApi phone = Phone();
            Lobby(phone);
            Team("cast", new GDict { ["title"] = "Back online", ["body"] = "Online play is back." });
            Lobby(phone);
            Assert.That(phone.InboxUnread, Is.EqualTo(1));
            NotesAnswer notes = Ask<NotesAnswer>(phone, phone.FetchNotes, "GET /v1/notes");
            Assert.That((notes.Ok, notes.KeepDays), Is.EqualTo((true, 30)), notes.Text);
            NoteRow row = notes.Rows.Single();
            Assert.That((row.Title, row.Body, row.Read, NotesRules.GoOf(row.Go, out _)), Is.EqualTo(("Back online", "Online play is back.", false, NoteGo.None)));
            Thread.Sleep(5);
            Team("cast", new GDict { ["title"] = "New version", ["body"] = "Get it now.", ["go"] = "update" });
            Idle(phone, () => phone.ReadNotes(notes.N, notes.C), "POST /v1/notes/read");
            Assert.That(phone.InboxUnread, Is.EqualTo(1), "up to the newest one the page showed");
            notes = Ask<NotesAnswer>(phone, phone.FetchNotes, "GET /v1/notes");
            Assert.That(notes.Rows.Select(r => (r.Title, r.Read)), Is.EqualTo(new[] { ("New version", false), ("Back online", true) }));
            Assert.That(NotesRules.GoOf(notes.Rows[0].Go, out _), Is.EqualTo(NoteGo.Update));
            Idle(phone, () => phone.ReadNotes(notes.N, notes.C), "POST /v1/notes/read");
            Assert.That(phone.InboxUnread, Is.EqualTo(0));
        }
    }
}
