using System.Collections.Generic;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Server.Tests
{
    /// <summary>Money whose answer was lost (not in Godot's tests: Tools/ported_from/gap_money.txt ASKED TWICE): one ID (op) for one
    /// confirmed withdrawal, however often it is sent; the coins a payment brought as its answer says them; a /cancel that goes out
    /// before the account does.</summary>
    public partial class ServerUnitTests
    {
        static GDict BodyOf(HttpReq r) => (GDict)GodotJson.ParseString(r.Body);

        static List<string> Ops(FakeHttp http)
        {
            var ops = new List<string>();
            foreach (HttpReq r in http.Sent)
            {
                if (FakeHttp.PathOf(r) == "/v1/withdraw")
                    ops.Add(GV.Str(BodyOf(r).Get("op", "")));
            }
            return ops;
        }

        [Test]
        public void AWithdrawalIsSentAgainWithItsOwnOpUntilItIsAnswered()
        {
            using var env = new ServerUrlEnv(TestServer);
            ServerApi api = Api();
            var said = new List<string>();
            void Ask(string upi = "name@bank", long n = 100) => api.Withdraw(upi, n, r => said.Add(r.Ok ? GV.Str(r.Data.Get("wid", "")) : r.Err));
            GDict taken = Dict("ok", true, "wid", "W1", "amount", 100L, "state", "requested", "note", "", "coins", 20L, "win_coins", 0L);
            Ask();                                       // (no answer at all)
            http.Answer(502, "<html>bad gateway</html>");
            Ask();
            http.Answer(500, Dict("ok", false, "err", "server"));
            Ask();
            http.Answer(200, taken);
            Ask();
            List<string> ops = Ops(http);
            Assert.That(ops.Count, Is.EqualTo(4));
            Assert.That(ops[0], Does.Match("^[A-Za-z0-9_-]{16,64}$"), "the ID as the server takes it");
            Assert.That(ops, Is.All.EqualTo(ops[0]), "the same confirmed request each time");
            Assert.That(said[3], Is.EqualTo("W1"), "and the request it made");
            Assert.That(BodyOf(http.Sent[0]).Get("upi"), Is.EqualTo("name@bank"));
            Assert.That(BodyOf(http.Sent[0]).Get("amount"), Is.EqualTo(100L));
            http.Answer(402, Dict("ok", false, "err", "win"));
            Ask();
            Ask();
            Ask("name@bank", 200);
            Ask("other@bank", 200);
            ops = Ops(http);
            Assert.That(new HashSet<string>(ops).Count, Is.EqualTo(4), "made, or another amount or UPI ID: another request");
            Assert.That(ops[4], Is.Not.EqualTo(ops[3]), "made: the next one is another");
            Assert.That(ops[5], Is.EqualTo(ops[4]), "refused: still the one that was confirmed");
        }

        /// <summary>SEND COINS (not in Godot either): as a withdrawal, a confirmed gift has one ID until the server says that it made it; the
        /// wallets are then those of its answer.</summary>
        [Test]
        public void AGiftIsSentAgainWithItsOwnOpUntilItIsMade()
        {
            using var env = new ServerUrlEnv(TestServer);
            ServerApi api = Api();
            string friend = new string('b', 32), other = new string('c', 32);
            var said = new List<string>();
            void Give(string to, long n) => api.Gift(to, n, r => said.Add(r.Ok ? "ok" : r.Err));
            Give(friend, 5);                              // (no answer at all)
            http.Answer(502, "<html>bad gateway</html>");
            Give(friend, 5);
            http.Answer(429, Dict("ok", false, "err", "cap", "left", 3L));
            Give(friend, 5);
            http.Answer(200, Dict("ok", true, "coins", 15L, "win_coins", 0L, "gift", Dict("to", friend, "name", "FINN", "amount", 5L)));
            Give(friend, 5);
            Assert.That(said[2], Is.EqualTo("cap"));
            Assert.That(said[3], Is.EqualTo("ok"));
            Assert.That(api.Coins, Is.EqualTo(15), "the wallet as the answer says it");
            Give(friend, 5);
            Give(friend, 1);
            Give(other, 5);
            var sent = new List<GDict>();
            foreach (HttpReq r in http.Sent)
            {
                if (FakeHttp.PathOf(r) == "/v1/gift")
                    sent.Add(BodyOf(r));
            }
            var ops = sent.ConvertAll(b => GV.Str(b.Get("op", "")));
            Assert.That(ops.Count, Is.EqualTo(7));
            Assert.That(ops[0], Does.Match("^[A-Za-z0-9_-]{16,64}$"), "the ID as the server takes it");
            Assert.That(ops.GetRange(0, 4), Is.All.EqualTo(ops[0]), "the same confirmed gift each time");
            Assert.That(new HashSet<string>(ops).Count, Is.EqualTo(4), "made, or another player or amount: another gift");
            Assert.That(sent[0].Get("to"), Is.EqualTo(friend));
            Assert.That(sent[0].Get("amount"), Is.EqualTo(5L));
        }

        /// <summary>A refusal does not say that the request whose answer was lost was never made: it stays that one until the server says it
        /// made it, also when another one was confirmed in between.</summary>
        [TestCase(503, "maintenance", "")]
        [TestCase(403, "off", "withdraw")]
        [TestCase(403, "adult", "")]
        [TestCase(429, "slow", "")]
        public void AWithdrawalWhoseAnswerWasLostStaysOneRequestThroughARefusal(int code, string err, string what)
        {
            using var env = new ServerUrlEnv(TestServer);
            ServerApi api = Api();
            var said = new List<string>();
            void Ask(long n = 100) => api.Withdraw("name@bank", n, r => said.Add(r.Ok ? GV.Str(r.Data.Get("wid", "")) : r.Err));
            GDict made = Dict("ok", true, "wid", "W1", "amount", 100L, "state", "requested", "note", "", "coins", 20L, "win_coins", 0L);
            Ask();                                       // (the server made it; its answer was lost)
            GDict no = Dict("ok", false, "err", err);
            if (what != "")
                no["what"] = what;
            http.Answer(code, no);
            Ask();
            Assert.That(said[1], Is.EqualTo(err));
            http.Answer(402, Dict("ok", false, "err", "win"));
            Ask(200);
            http.Answer(200, made);
            Ask();
            Assert.That(said[3], Is.EqualTo("W1"));
            Ask();
            List<string> ops = Ops(http);
            Assert.That(ops.Count, Is.EqualTo(5));
            Assert.That(ops[1], Is.EqualTo(ops[0]), "after no answer: the same request");
            Assert.That(ops[2], Is.Not.EqualTo(ops[0]), "another amount: another");
            Assert.That(ops[3], Is.EqualTo(ops[0]), "after a refusal, and after another amount: still the same");
            Assert.That(ops[4], Is.Not.EqualTo(ops[0]), "made: the next one is another");
        }

        [Test]
        public void TwoTapsWhileTheFirstIsOnItsWayAreOneWithdrawal()
        {
            using var env = new ServerUrlEnv(TestServer);
            ServerApi api = Api();
            http.Hold = true;
            api.Withdraw("name@bank", 100);
            api.Withdraw("name@bank", 100);
            GDict taken = Dict("ok", true, "wid", "W1", "amount", 100L, "state", "requested", "note", "", "coins", 20L, "win_coins", 0L);
            http.Answer(200, taken);
            http.Answer(200, taken);
            http.Release();
            List<string> ops = Ops(http);
            Assert.That(ops.Count, Is.EqualTo(2));
            Assert.That(ops[1], Is.EqualTo(ops[0]));
            api.Withdraw("name@bank", 100);
            Assert.That(Ops(http)[2], Is.Not.EqualTo(ops[0]), "a third one, after its answer, is a new request");
        }

        [Test]
        public void AWithdrawalWithoutAnAnswerReadsTheWalletsAgain_AndDeleteMyDataForgetsIt()
        {
            using var env = new ServerUrlEnv(TestServer);
            ServerApi api = Api();
            http.Answer(200, Dict("ok", true, "coins", 120L, "win_coins", 100L, "ledger", List()));
            api.FetchMe();
            http.Clear();
            http.Answer(0, "");
            http.Answer(200, Dict("ok", true, "coins", 20L, "win_coins", 0L, "ledger", List()));
            string err = null;
            api.Withdraw("name@bank", 100, r => err = r.Err);
            Assert.That(err, Is.EqualTo("net"));
            Assert.That(http.Sent.ConvertAll(FakeHttp.PathOf), Is.EqualTo(new[] { "/v1/withdraw", "/v1/me" }));
            Assert.That(api.WinCoins, Is.EqualTo(0), "the page shows that it went");
            string op = Ops(http)[0];
            api.Forget();
            api.Withdraw("name@bank", 100);
            Assert.That(Ops(http)[1], Is.Not.EqualTo(op), "the new account's own request");
        }

        [Test]
        public void APaymentSaysTheCoinsItsAnswerSays()
        {
            using var env = new ServerUrlEnv(TestServer);
            foreach ((object coins, long shownCoins) in new (object, long)[] { (120L, 120), (null, 100), ("x", 100), (-3L, 100) })
            {
                ServerApi api = Api();
                api.OrderPath = ORDER_TEST;
                api.KeepOrder(Dict("oid", OID, "coins", 100L, "inr", "100.00", "pack", "p100"));
                var added = new List<long>();
                api.CoinsAdded += added.Add;
                GDict answer = Dict("ok", true, "oid", OID, "state", "paid", "balance", 130L, "win_coins", 0L);
                if (coins != null)
                    answer["coins"] = coins;
                http.Answer(200, answer);
                api.CheckOrders();
                Assert.That(added, Is.EqualTo(new[] { shownCoins }), "the answer's coins: " + (coins ?? "not said"));
            }
        }

        /// DELETE MY DATA (UI: SettingsAccount) waits for a /cancel still under way: CallingOff.
        [Test]
        public void ACallOffIsUnderWayUntilItsAnswer()
        {
            using var env = new ServerUrlEnv(TestServer);
            ServerApi api = Api();
            Assert.That(api.CallingOff, Is.False);
            api.Paid = Dict("tid", "t1", "role", "host", "fee", 20L, "code", "123456", "size", 1L, "started", false);
            http.Hold = true;
            api.FetchTx();                               // (a call on its way: the /cancel waits its turn)
            api.DropPaid();
            Assert.That(api.CallingOff, Is.True);
            Assert.That(http.Sent.ConvertAll(FakeHttp.PathOf), Is.EqualTo(new[] { "/v1/tx" }));
            http.Answer(200, Dict("ok", true, "rows", List(), "orders", List()));
            http.Answer(200, Dict("ok", true, "coins", 40L));
            http.Release();
            Assert.That(http.Sent.ConvertAll(FakeHttp.PathOf), Is.EqualTo(new[] { "/v1/tx", "/v1/t/t1/cancel" }));
            Assert.That(api.CallingOff, Is.False);
            // forgotten with the account: the new one calls nothing off
            api.Paid = Dict("tid", "t2", "role", "host", "fee", 20L, "code", "123456", "size", 1L, "started", false);
            api.DropPaid();
            Assert.That(api.CallingOff, Is.True, "no answer: it goes again");
            api.Forget();
            Assert.That(api.CallingOff, Is.False);
            int sent = http.Sent.Count;
            for (int i = 0; i < 60; i++)
                api.Process(1.0);
            Assert.That(http.Sent.FindAll(r => FakeHttp.PathOf(r).Contains("/v1/t/")).Count, Is.EqualTo(2), "nothing of it after that");
            Assert.That(http.Sent.Count, Is.GreaterThanOrEqualTo(sent));
        }

        /// .. and one that still waits its turn goes before the call that ends the account (DeviceRestore's forget, signed beforehand),
        /// which goes before every other call waiting.
        [Test]
        public void ACallOffWaitingItsTurnGoesBeforeTheAccountsLastCall()
        {
            using var env = new ServerUrlEnv(TestServer);
            ServerApi api = Api();
            api.Paid = Dict("tid", "t1", "role", "host", "fee", 20L, "code", "123456", "size", 1L, "started", false);
            http.Hold = true;
            api.FetchTx();                               // (a call on its way)
            api.FetchMe();
            api.DropPaid();
            api.RequestSigned("/v1/restore/forget", new[] { "X-WA-Id: a", "X-WA-Ts: 1", "X-WA-Sig: b" }, null);
            http.Release();
            Assert.That(http.Sent.ConvertAll(FakeHttp.PathOf), Is.EqualTo(new[] { "/v1/tx", "/v1/t/t1/cancel", "/v1/restore/forget", "/v1/me" }));
        }
    }
}
