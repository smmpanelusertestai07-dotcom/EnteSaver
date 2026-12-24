using System;
using System.Collections.Generic;
using System.Text;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Server.Tests
{
    /// <summary>
    /// What the game says for the answers of the game's server that Godot's ERR_TEXT has no words for (ServerApi.Answers.cs,
    /// Tools/ported_from/gap_money.txt): each code its own line, an answer's own fields where they say more than its code
    /// (until when, which part), its own `msg` for a code this build does not know, and a phone whose date is wrong: 409
    /// "clock" is signed once more with the server's time. (Godot's own words for its own codes: ServerTextTests' goldens.)
    /// </summary>
    [Category("Golden")]
    public class ServerAnswersTests
    {
        const string TestServer = "http://127.0.0.1:47841";
        const long HOUR = 3600 * 1000;

        static GDict Dict(params object[] kv)
        {
            var d = new GDict();
            for (int i = 0; i + 1 < kv.Length; i += 2)
                d[(string)kv[i]] = kv[i + 1];
            return d;
        }

        /// Every answer of the paid rooms' calls has its words: none of them reads SERVER NOT REACHABLE.
        [Test]
        public void EveryAnswerOfAPaidRoomHasItsWords()
        {
            Assert.That(ServerApi.ErrText("kicked"), Is.EqualTo("THE HOST REMOVED YOU FROM THIS ROOM"));
            Assert.That(ServerApi.ErrText("match_off"), Is.EqualTo("THE MATCH SERVER IS OFF: NO FEE WAS TAKEN, TRY AGAIN IN A MINUTE"));
            Assert.That(ServerApi.ErrText("adult"), Is.EqualTo("PAID ROOMS, BUYING AND WITHDRAWING ARE FOR PLAYERS 18 OR OLDER"));
            Assert.That(ServerApi.ErrText("update"), Is.EqualTo("UPDATE THE GAME TO PLAY PAID ROOMS"));
            Assert.That(ServerApi.ErrText("name"), Is.EqualTo("THIS NAME IS NOT TAKEN: CHOOSE ANOTHER ONE"));
            Assert.That(ServerApi.ErrText("clock"), Is.EqualTo("THIS PHONE'S DATE AND TIME ARE WRONG: SET THEM TO AUTOMATIC, THEN TRY AGAIN"));
            Assert.That(ServerApi.ErrText("integrity"), Is.EqualTo("INSTALL THE GAME FROM ITS OFFICIAL PAGE: THIS COPY CANNOT PLAY ONLINE"));
            Assert.That(ServerApi.ErrText("banned"), Is.EqualTo("YOUR ACCOUNT CANNOT PLAY ONLINE MATCHES RIGHT NOW."), "(an answer that says no time)");
            foreach (string err in new[] { "kicked", "match_off", "adult", "update", "name", "clock", "integrity", "banned" })
                Assert.That(ServerApi.ERR_TEXT.ContainsKey(err), Is.False, "Godot's own list stays Godot's: " + err);
        }

        /// 403 "banned" {until (unix seconds, 0 for good), level, reason}: until when, in India's clock, or for good.
        [Test]
        public void ABanSaysUntilWhen()
        {
            Assert.That(ServerApi.ErrText("banned", Dict("until", 1766491200L, "level", 1L, "reason", "aim")),
                Is.EqualTo("YOUR ACCOUNT CANNOT PLAY ONLINE MATCHES UNTIL 23 DEC 2025  ·  17:30 IST."));
            Assert.That(ServerApi.ErrText("banned", Dict("until", 0L, "level", 3L, "reason", "cheat")),
                Is.EqualTo("YOUR ACCOUNT CANNOT PLAY ONLINE MATCHES ANY MORE."));
            Assert.That(ServerApi.ErrText("banned", Dict("until", "soon")), Is.EqualTo(ServerApi.ErrText("banned")), "(a time that is none)");
        }

        /// "off" and "slow" say which part they mean (`what`): a team size that is not offered is not PAID ROOMS ARE SWITCHED
        /// OFF, and the day's most paid rooms is not a passing TRY LATER. The part itself switched off reads as before.
        [Test]
        public void OffAndSlowSayWhichPart()
        {
            GDict size = Dict("what", "paid_size");
            Assert.That(ServerApi.ErrText("off", size), Is.EqualTo("THIS ROOM SIZE IS NOT OFFERED RIGHT NOW: PICK ANOTHER ONE"));
            Assert.That(ServerApi.SaysClosed("off", size), Is.False, "paid rooms are open");
            Assert.That(ServerApi.SaysClosed("off", Dict("what", "paid")), Is.True);
            Assert.That(ServerApi.SaysClosed("off", new GDict()), Is.True, "(an answer that names no part)");
            Assert.That(ServerApi.SaysClosed("maintenance", Dict("msg", "x")), Is.True);
            Assert.That(ServerApi.SaysClosed("busy", new GDict()), Is.False);
            Assert.That(ServerApi.ErrText("off", Dict("what", "paid")), Is.EqualTo(ServerApi.CLOSED_TEXT));
            Assert.That(ServerApi.ErrText("slow", Dict("what", "paid_rooms")), Is.EqualTo("TOO MANY PAID ROOMS TODAY: TRY AGAIN TOMORROW"));
            Assert.That(ServerApi.ErrText("slow", new GDict()), Is.EqualTo("TOO MANY REQUESTS, TRY LATER"));
        }

        /// A code this build does not know says what the server wrote for it (`msg`, one clean line in the page's capitals), else
        /// the old line; a code with words of its own keeps them; the server's 400 "name" says which name it is.
        [Test]
        public void AnUnknownCodeSaysTheServersOwnWords()
        {
            Assert.That(ServerApi.ErrText("weird", Dict("msg", " Come back\nafter the festival. ")), Is.EqualTo("COME BACK AFTER THE FESTIVAL."));
            Assert.That(ServerApi.ErrText("weird", Dict("msg", "")), Is.EqualTo(ServerApi.NO_ANSWER));
            Assert.That(ServerApi.ErrText("weird", Dict("msg", 5L)), Is.EqualTo(ServerApi.NO_ANSWER), "(no text)");
            Assert.That(ServerApi.ErrText("weird", new GDict()), Is.EqualTo(ServerApi.NO_ANSWER));
            Assert.That(ServerApi.ErrText("weird"), Is.EqualTo(ServerApi.NO_ANSWER));
            Assert.That(ServerApi.ErrText("net", Dict("msg", "odd")), Is.EqualTo(ServerApi.NO_ANSWER), "no answer is no answer");
            Assert.That(ServerApi.ErrText("full", Dict("msg", "odd")), Is.EqualTo("ROOM FULL"));
            Assert.That(ServerApi.ErrText("adult", Dict("msg", "odd")), Is.EqualTo(ServerApi.ErrText("adult")));
            Assert.That(ServerApi.ErrText("name", Dict("why", "reserved", "msg", "Names with \"staff\" are kept for the game's team. Choose another name.")),
                Is.EqualTo("NAMES WITH \"STAFF\" ARE KEPT FOR THE GAME'S TEAM. CHOOSE ANOTHER NAME."));
            Assert.That(GStr.Length(ServerApi.ErrText("weird", Dict("msg", new string('a', 900)))), Is.LessThanOrEqualTo((int)ServerApi.CFG_TEXT_MAX), "a page's length");
        }

        /// BUY COINS and WITHDRAW: the day's spending limit and the wait after RESTORE COINS have words of their own too.
        [Test]
        public void BuyAndWithdrawSayTheAnswersOwnReason()
        {
            Assert.That(ServerApi.BuyErrText("slow", Dict("why", "spend", "limit", 500L, "msg", "Your coin purchases have a limit of Rs 500 a day. Try again later.")),
                Is.EqualTo("YOUR COIN PURCHASES HAVE A LIMIT OF RS 500 A DAY. TRY AGAIN LATER."));
            Assert.That(ServerApi.BuyErrText("slow", new GDict()), Is.EqualTo("TOO MANY ORDERS TODAY"));
            Assert.That(ServerApi.BuyErrText("adult", Dict("what", "buy")), Is.EqualTo(ServerApi.ErrText("adult")));
            Assert.That(ServerApi.WithdrawErr("adult", Dict("what", "withdraw")), Is.EqualTo(ServerApi.ErrText("adult")));
            GDict wait = Dict("what", "withdraw", "why", "restored", "until", 1766491200000L);
            Assert.That(ServerApi.WithdrawErr("off", wait), Is.EqualTo("COINS WERE RESTORED ON THIS PHONE: WITHDRAWALS OPEN AGAIN 23 DEC 2025  ·  17:30 IST"));
            Assert.That(ServerApi.SaysClosed("off", wait), Is.False, "WITHDRAW is open for everybody else");
            Assert.That(ServerApi.WithdrawErr("off", Dict("what", "withdraw")), Is.EqualTo(ServerApi.CLOSED_TEXT));
        }

        /// The page that bought hears the refusal with its own fields (Buy), not the empty order of an answer that is none.
        [Test]
        public void ARefusedOrderBringsItsReason()
        {
            using var env = new ServerUrlEnv(TestServer);
            var http = new FakeHttp();
            var api = new ServerApi(http, new TestClock(), null, null, new TestLog()) { Cloud = new TestCloud() };
            var got = new List<ServerReply>();
            http.Answer(429, Dict("ok", false, "err", "slow", "why", "spend", "limit", 500L, "msg", "Your coin purchases have a limit of Rs 500 a day."));
            api.Buy("p100", got.Add);
            Assert.That(ServerApi.BuyErrText(got[0].Err, got[0].Data), Is.EqualTo("YOUR COIN PURCHASES HAVE A LIMIT OF RS 500 A DAY."));
            http.Answer(200, Dict("ok", true, "oid", "x"));
            api.Buy("p100", got.Add);
            Assert.That(got[1].Ok, Is.False);
            Assert.That(got[1].Err + got[1].Data.Count, Is.EqualTo("pay0"), "(no order in it)");
        }

        /// A refusal of this account alone (WITHDRAW's wait after RESTORE COINS: `why`) switches no part off for the page.
        [Test]
        public void ARefusalOfThisAccountSwitchesNothingOff()
        {
            using var env = new ServerUrlEnv(TestServer);
            var http = new FakeHttp();
            var api = new ServerApi(http, new TestClock(), null, null, new TestLog()) { Cloud = new TestCloud() };
            api.SetCfg(ServerApi.DefaultCfg());
            http.Answer(403, Dict("ok", false, "err", "off", "what", "withdraw", "why", "restored", "until", 1766491200000L));
            ServerReply got = default;
            api.Withdraw("name@bank", 100, r => got = r);
            Assert.That(got.Err, Is.EqualTo("off"));
            Assert.That(api.Feature("withdraw"), Is.True);
            Assert.That(api.ClosedWhy("withdraw"), Is.EqualTo(""));
            http.Answer(403, Dict("ok", false, "err", "off", "what", "paid_size"));
            api.Request("POST", "/v1/t/create", new GDict(), r => got = r);
            Assert.That(api.Feature("paid") && api.ClosedWhy("paid") == "", Is.True, "a size not offered: paid rooms stay open");
            Assert.That(api.ErrWhy(got.Err, "paid", got.Data), Is.EqualTo("THIS ROOM SIZE IS NOT OFFERED RIGHT NOW: PICK ANOTHER ONE"));
            Assert.That(api.CfgT, Is.LessThanOrEqualTo(ServerApi.CFG_NOW_S), "and the settings are asked again soon");
        }

        /// RESTORE COINS: only a code the server did not take is THAT CODE DID NOT WORK.
        [Test]
        public void RestoreCoinsBlamesTheCodeOnlyForTheCode()
        {
            using var env = new ServerUrlEnv(TestServer);
            var api = new ServerApi(new FakeHttp(), new TestClock(), null, null, new TestLog()) { Cloud = new TestCloud() };
            Assert.That(CoinsTexts.RestoreError(api, "clock"), Is.EqualTo(ServerApi.ErrText("clock")));
            Assert.That(CoinsTexts.RestoreError(api, "weird", Dict("msg", "Try again at noon.")), Is.EqualTo("TRY AGAIN AT NOON."));
            Assert.That(CoinsTexts.RestoreError(api, "code"), Is.EqualTo("CODE NOT FOUND"));
            Assert.That(CoinsTexts.RestoreError(api, "bad"), Is.EqualTo("THAT CODE DID NOT WORK"));
        }

        // ------------------------------------------------------------------ 409 "clock"

        /// The game's server as a signed call's time meets it: a time more than 12 hours past the later of its clock and the
        /// account's last one is 409 "clock" (never taken), one not above the last is 409 "ts" {last}; every answer says "now".
        sealed class TimeKeeper : IHttp
        {
            public long Now, Last;
            public bool AlwaysClock;
            public readonly List<string> Said = new List<string>();

            public void Send(HttpReq req, Action<HttpResp> done)
            {
                long ts = FakeHttp.LongHeader(req, "X-WA-Ts");
                GDict a;
                int code = 409;
                if (AlwaysClock || ts > Math.Max(Now, Last) + 12 * HOUR)
                    a = Dict("ok", false, "err", "clock");
                else if (ts <= Last)
                    a = Dict("ok", false, "err", "ts", "last", Last);
                else
                {
                    Last = ts;
                    code = 200;
                    a = Dict("ok", true, "coins", 5L);
                }
                a["now"] = Now;
                Said.Add(code == 200 ? "ok" : GV.Str(a["err"]));
                done(new HttpResp { Result = 0, Code = code, Body = new UTF8Encoding(false).GetBytes(GodotJson.Stringify(a)) });
            }
        }

        /// A phone whose date is 13 hours ahead gets in at the second try of its first call and at the first of every later
        /// one; its date set right in the same run: it plays on (a time not newer is one 409 "ts" more at most).
        [Test]
        public void AWrongDateIsSignedWithTheServersTimeOnceMore()
        {
            using var env = new ServerUrlEnv(TestServer);
            var keeper = new TimeKeeper { Now = 1766491200000L };
            var clock = new TestClock { UnixMs = keeper.Now + 13 * HOUR };
            var api = new ServerApi(keeper, clock, null, null, new TestLog()) { Cloud = new TestCloud() };
            var got = new List<string>();
            Action<ServerReply> into = r => got.Add(r.Ok ? "ok" : r.Err);
            api.Request("GET", "/v1/me", null, into);
            Assert.That(keeper.Said, Is.EqualTo(new[] { "clock", "ok" }), "the call goes once more with the server's time");
            Assert.That(got, Is.EqualTo(new[] { "ok" }), "and its caller hears that answer alone");
            Assert.That(keeper.Last, Is.InRange(keeper.Now, keeper.Now + 1000));
            keeper.Now += 5000;
            clock.UnixMs += 5000;
            api.Request("POST", "/v1/t/create", new GDict(), into);
            api.Request("GET", "/v1/me", null, into);
            Assert.That(keeper.Said, Is.EqualTo(new[] { "clock", "ok", "ok", "ok" }), "the later calls go with it at once");

            keeper.Now += 60000;
            clock.UnixMs = keeper.Now;                   // (AUTOMATIC DATE AND TIME switched on, the game still open)
            keeper.Said.Clear();
            api.Request("GET", "/v1/me", null, into);
            keeper.Now += 1000;
            clock.UnixMs += 1000;
            api.Request("GET", "/v1/me", null, into);
            Assert.That(keeper.Said, Has.None.EqualTo("clock"));
            Assert.That(keeper.Said.Count, Is.LessThanOrEqualTo(3));
            Assert.That(got, Is.EqualTo(new[] { "ok", "ok", "ok", "ok", "ok" }));
            Assert.That(keeper.Last, Is.InRange(keeper.Now - 2000, keeper.Now + 2000), "signed with the right time again");
        }

        /// A second 409 "clock" is the call's answer (never a loop): the page says that the phone's date is wrong.
        [Test]
        public void ASecondWrongDateIsTheAnswer()
        {
            using var env = new ServerUrlEnv(TestServer);
            var keeper = new TimeKeeper { Now = 1766491200000L, AlwaysClock = true };
            var api = new ServerApi(keeper, new TestClock { UnixMs = keeper.Now + 13 * HOUR }, null, null, new TestLog()) { Cloud = new TestCloud() };
            var got = new List<string>();
            api.Request("GET", "/v1/me", null, r => got.Add(r.Err));
            Assert.That(keeper.Said.Count, Is.EqualTo(2));
            Assert.That(got, Is.EqualTo(new[] { "clock" }));
            Assert.That(ServerApi.ErrText(got[0]), Does.Contain("DATE AND TIME ARE WRONG"));
        }

        /// The first hello refused for what the player can put right (his name, his phone's date): the COINS page says it in
        /// place of SERVER NOT REACHABLE, until a hello is answered.
        [Test]
        public void ARefusedHelloSaysWhyOnTheCoinsPage()
        {
            using var env = new ServerUrlEnv(TestServer);
            var http = new FakeHttp();
            var api = new ServerApi(http, new TestClock(), null, null, new TestLog()) { Cloud = new TestCloud() };
            http.Answer(400, Dict("ok", false, "err", "name", "why", "reserved", "msg", "Names with \"admin\" are kept for the game's team. Choose another name."));
            api.Hello();
            Assert.That(api.HelloOk, Is.False);
            Assert.That(CoinsTexts.OfflineNote(api), Is.EqualTo("NAMES WITH \"ADMIN\" ARE KEPT FOR THE GAME'S TEAM. CHOOSE ANOTHER NAME."));
            http.Answer(200, Dict("ok", true, "coins", 5L, "win_coins", 0L));
            api.OrdersChecked = true;
            api.Hello();
            Assert.That(api.HelloOk && CoinsTexts.OfflineNote(api) == "", Is.True);
            var off = new ServerApi(new FakeHttp(), new TestClock(), null, null, new TestLog()) { Cloud = new TestCloud() };
            off.Hello();
            Assert.That(CoinsTexts.OfflineNote(off), Does.StartWith(ServerApi.NO_ANSWER), "no answer stays no answer");
        }
    }
}
