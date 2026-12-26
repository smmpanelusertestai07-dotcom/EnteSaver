// Assembly WolfArena.Server.Tests (engine-free, also under dotnet): a new phone the game's server makes no account for, and why
// (ServerApi.Account.cs OnHello; Tools/ported_from/gap_doors.txt NO ACCOUNT FOR THIS PHONE): 429 "accounts", many new players on its
// network today, and 403 "server_full". What it reads, what is still sent, when the game asks again by itself, and what an answer
// that makes the account opens. The pages: Tests/UI/Coins/NoAccountCoinsPagesTests.cs; the relay: CloudConnectionTests.
using System.Collections.Generic;
using System.Text.RegularExpressions;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Server.Tests
{
    public class NoAccountTests
    {
        const string TestServer = "http://127.0.0.1:47844";
        const string MANY = "MANY NEW PLAYERS ON THIS NETWORK TODAY: TRY AGAIN TOMORROW, OR WITH ANOTHER NETWORK";

        ServerUrlEnv env;
        FakeHttp http;
        TestClock clock;
        ServerApi api;
        bool shown;
        List<string> got;

        [SetUp]
        public void Fresh()
        {
            env = new ServerUrlEnv(TestServer);
            http = new FakeHttp();
            clock = new TestClock();
            api = new ServerApi(http, clock, new MemoryFiles(), null, new TestLog()) { Cloud = new TestCloud(), InTree = false, OrdersChecked = true };
            shown = true;
            api.ShownForTests = () => shown;
            api.SetCfg(ServerApi.DefaultCfg());
            api.CfgT = 1.0e9;                        // (its settings are not what is asked for here)
            got = new List<string>();
        }

        [TearDown]
        public void End() => env.Dispose();

        static GDict No(string err) => new GDict { ["ok"] = false, ["err"] = err };

        static GDict Yes() => new GDict { ["ok"] = true, ["coins"] = 7L, ["win_coins"] = 0L, ["fresh"] = false, ["recovery"] = "", ["daily"] = 0L };

        /// <summary>How many hellos went out so far.</summary>
        int Hellos() => http.Sent.FindAll(r => FakeHttp.PathOf(r) == ServerApi.HELLO_PATH).Count;

        /// <summary>`seconds` of the app's frames, one a second, the clock with them.</summary>
        void Run(double seconds)
        {
            for (double t = 0.0; t < seconds; t += 1.0)
            {
                clock.TicksMs += 1000;
                clock.UnixMs += 1000;
                api.Process(1.0);
            }
        }

        void Ask(string method, string path) => api.Request(method, path, method == "POST" ? new GDict() : null, r => got.Add((r.Ok ? "ok " : "no ") + r.Err));

        /// <summary>The first hello, refused with `err`.</summary>
        void Refused(int code, string err)
        {
            http.Answer(code, No(err));
            api.Process(0.1);
            Assert.That(Hellos(), Is.EqualTo(1), "the lobby is on the screen: hello first");
            Assert.That(http.Sent.Count, Is.EqualTo(1));
        }

        [Test]
        public void ManyNewPlayersOnOneNetworkIsSaidInItsOwnWords()
        {
            int told = 0;
            api.AccountChanged += () => told++;
            Assert.That(CoinsTexts.OfflineNote(api), Does.StartWith(ServerApi.NO_ANSWER), "before any answer");
            Refused(429, "accounts");
            Assert.That(CoinsTexts.OfflineNote(api), Is.EqualTo(MANY), "COINS: not SERVER NOT REACHABLE, which it is");
            Assert.That(ServerApi.ErrText("accounts"), Is.EqualTo(MANY), "a search, a room, RESTORE COINS: the same words");
            Assert.That(told, Is.EqualTo(1), "the page that is open says it at once");
            Assert.That(Regex.IsMatch(MANY + CoinsTexts.NoAccountTitle(api) + CoinsTexts.NoAccountNote(api), "[0-9]"), Is.False, "how many the server takes is nobody's business");
            Assert.That(api.Full, Is.False, "the server is not full, and no pill says FULL");
            Assert.That(api.WalletText(api.DepositCoins), Is.EqualTo("--"));
        }

        [Test]
        public void NothingThatNeedsAnAccountIsSentMeanwhile()
        {
            Refused(429, "accounts");
            Ask("GET", "/v1/me");
            Ask("POST", "/v1/match/ticket");
            Assert.That(got, Is.EqualTo(new[] { "no accounts", "no accounts" }), "answered at once, with the reason");
            Assert.That(http.Sent.Count, Is.EqualTo(1));
            http.Answer(200, new GDict { ["ok"] = true });
            api.FetchConfig();
            Assert.That(http.Sent.Count, Is.EqualTo(2), "the settings need no account");
        }

        /// <summary>START before the first hello was answered: the call that waited behind it is answered with the reason too.</summary>
        [Test]
        public void ACallThatWaitedForTheHelloIsAnsweredWithTheReason([Values("accounts", "server_full")] string err)
        {
            http.Answer(401, No("hello"));
            http.Answer(err == "accounts" ? 429 : 403, No(err));
            Ask("POST", "/v1/match/ticket");
            Assert.That(got, Is.EqualTo(new[] { "no " + err }));
            Assert.That(http.Sent.Count, Is.EqualTo(2), "the call, then the hello; not the call again");
        }

        [Test]
        public void ItIsAskedAgainEveryHalfAnHourWhileTheLobbyShows()
        {
            Refused(429, "accounts");
            Run(29 * 60);
            Assert.That(Hellos(), Is.EqualTo(1), "not every few seconds");
            ((IServerLink)api).Hello();
            Assert.That(Hellos(), Is.EqualTo(1), "nor when the friends' connection asks for it");
            http.Answer(429, No("accounts"));
            Run(2 * 60);
            Assert.That(Hellos(), Is.EqualTo(2));
            Run(28 * 60);
            Assert.That(Hellos(), Is.EqualTo(2), "refused again: half an hour again");
            Assert.That(CoinsTexts.OfflineNote(api), Is.EqualTo(MANY));
            shown = false;
            Run(60 * 60);
            Assert.That(Hellos(), Is.EqualTo(2), "not in a match");
        }

        /// <summary>Another network is the way out: the player who comes back to the app or to the lobby may have one now.</summary>
        [Test]
        public void ComingBackAsksSoonAndAtMostOnceAMinute()
        {
            Refused(429, "accounts");
            api.FocusChanged(false);
            Run(20);
            api.FocusChanged(true);
            Run(35);
            Assert.That(Hellos(), Is.EqualTo(1), "asked less than a minute ago");
            http.Answer(429, No("accounts"));
            Run(10);
            Assert.That(Hellos(), Is.EqualTo(2), "once the minute is over");
            Run(5 * 60);
            Assert.That(Hellos(), Is.EqualTo(2));
            http.Answer(429, No("accounts"));
            api.FocusChanged(false);
            Run(1);
            api.FocusChanged(true);
            Run(2);
            Assert.That(Hellos(), Is.EqualTo(3), "back in the app after that: within a second or two");
            shown = false;
            Run(5 * 60);
            shown = true;
            http.Answer(200, Yes());
            Run(2);
            Assert.That(Hellos(), Is.EqualTo(4), "back from a match: the same");
            Assert.That(api.HelloOk, Is.True);
        }

        [Test]
        public void WithoutAnAnswerItIsAskedAgainAsAFirstHelloIs()
        {
            Refused(429, "accounts");
            Run(31 * 60);
            Assert.That(Hellos(), Is.GreaterThan(1));
            int before = Hellos();                   // (no net: between two networks, say)
            Assert.That(CoinsTexts.OfflineNote(api), Is.EqualTo(MANY), "still what the server said last");
            Run(3 * (ServerApi.HELLO_RETRY_S + 1.0));
            Assert.That(Hellos(), Is.EqualTo(before + 3), "every HELLO_RETRY_S until it is answered");
        }

        [Test]
        public void AnAccountMadeAtLastOpensEverything()
        {
            Refused(429, "accounts");
            Assert.That(((IServerLink)api).Full, Is.True, "the relay takes only phones with an account: it is not asked");
            http.Answer(200, Yes());                 // (the hello ..
            http.Answer(200, Yes());                 // .. and the lobby's poll a second later)
            Run(ServerApi.CROWDED_RETRY_S + 2.0);
            Assert.That(api.HelloOk, Is.True);
            Assert.That(((IServerLink)api).Full, Is.False);
            Assert.That(api.Coins, Is.EqualTo(7));
            Assert.That(CoinsTexts.OfflineNote(api), Is.EqualTo(""));
            int sent = http.Sent.Count;
            http.Answer(200, Yes());
            Ask("GET", "/v1/me");
            Assert.That(http.Sent.Count, Is.EqualTo(sent + 1));
            Assert.That(got, Is.EqualTo(new[] { "ok " }));
        }

        [Test]
        public void AFullServerKeepsItsWordsAndIsAskedTheNextTimeTheGameStarts()
        {
            Refused(403, "server_full");
            Assert.That(api.Full && ((IServerLink)api).Full, Is.True);
            Assert.That(CoinsTexts.OfflineNote(api), Is.EqualTo(ServerApi.SERVER_FULL_TEXT));
            Ask("GET", "/v1/me");
            Assert.That(got, Is.EqualTo(new[] { "no server_full" }));
            Run(3 * 60 * 60);
            api.FocusChanged(false);
            Run(2);
            api.FocusChanged(true);
            Run(60);
            Assert.That(Hellos(), Is.EqualTo(1), "not again this run");
        }

        /// <summary>The reason can change from one question to the next.</summary>
        [Test]
        public void AServerThatIsFullByNowSaysSo()
        {
            Refused(429, "accounts");
            http.Answer(403, No("server_full"));
            Run(31 * 60);
            Assert.That(Hellos(), Is.EqualTo(2));
            Assert.That(api.Full, Is.True);
            Assert.That(CoinsTexts.OfflineNote(api), Is.EqualTo(ServerApi.SERVER_FULL_TEXT));
            Ask("GET", "/v1/me");
            Assert.That(got, Is.EqualTo(new[] { "no server_full" }));
        }

        [Test]
        public void DeleteMyDataForgetsIt()
        {
            Refused(429, "accounts");
            api.Forget();
            Assert.That(((IServerLink)api).Full, Is.False);
            http.Answer(200, Yes());
            Run(22);
            Assert.That(Hellos(), Is.EqualTo(2), "the new account asks as a new phone does");
            Assert.That(api.HelloOk, Is.True);
        }

        [Test]
        public void DeletingTheDataOfAPhoneWithoutAnAccountSaysNothingOfCoins()
        {
            Assert.That(DeleteMoneyNote.Now(api, "abc", true), Is.Not.EqualTo(""), "(an account the server has not said anything of yet)");
            Refused(429, "accounts");
            Assert.That(DeleteMoneyNote.Now(api, "abc", false), Is.EqualTo(""), "there are none on the server");
        }
    }
}
