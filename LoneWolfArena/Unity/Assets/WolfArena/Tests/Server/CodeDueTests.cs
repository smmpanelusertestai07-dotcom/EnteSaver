// Assembly WolfArena.Server.Tests (engine-free, also under dotnet): when the recovery code's own page opens by itself
// (ServerApi.CodeDue.cs; Tools/ported_from/gap_doors.txt THE RECOVERY CODE COMES BY ITSELF): bought coins that came, a withdrawal that
// is about to be made, and what was answered before. The page itself and the ways to it: Tests/UI/Coins/DueRecoveryCodePageTests.cs.
using System;
using System.Text;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Server.Tests
{
    public class CodeDueTests
    {
        const string TestServer = "http://127.0.0.1:47849";
        const string KEPT = ServerApi.KEPT_PATH, CODE = "ABCD-EFGH-JKLM", OID = "o-1";

        /// <summary>A phone with its key made: the account `Id`.</summary>
        sealed class Phone : ICloudLink
        {
            public string Id = new string('a', 32);
            public string MyId => Id;
            public bool HasIdentity() => true;
            public bool InMatchNow() => false;
            public void ProgressBack() { }
            public string PublicKeyPem() => "";
            public string SignText(string text) => "c2ln";
            public string RoomTid => "";
            public string JoinState => "";
            public string JoiningCode() => "";
            public string RoomStartedCode() => "";
            public bool InSession() => false;
            public bool SessionMulti => false;
            public GDict Group => null;
        }

        ServerUrlEnv env;
        FakeHttp http;
        MemoryFiles files;
        TestClock clock;
        Phone phone;
        ServerApi api;

        [SetUp]
        public void Fresh()
        {
            env = new ServerUrlEnv(TestServer);
            http = new FakeHttp();
            files = new MemoryFiles();
            clock = new TestClock();
            phone = new Phone();
        }

        [TearDown]
        public void End() => env.Dispose();

        /// <summary>A start of the app on this phone; the server knows its account, which bought `bought` rupees of coins in all
        /// (null: it does not say). `code`: its hello brings this recovery code (a new account's).</summary>
        void Start(object bought, string code = "")
        {
            http.Clear();
            api = new ServerApi(http, clock, files, null, new TestLog()) { Cloud = phone, InTree = false, OrdersChecked = true };
            var hello = new GDict { ["ok"] = true, ["coins"] = 100L, ["win_coins"] = 0L, ["fresh"] = false, ["recovery"] = code };
            if (bought != null)
                hello["bought"] = bought;
            http.Answer(200, hello);
            api.Hello();
            Assert.That(api.HelloOk, Is.True);
        }

        /// <summary>A payment the player watched on its page: the order's state says paid, and what the account bought in all now.</summary>
        void Paid(long bought)
        {
            http.Answer(200, new GDict { ["ok"] = true, ["state"] = "paid", ["coins"] = 100L, ["balance"] = 200L, ["win_coins"] = 0L, ["bought"] = bought });
            string state = "";
            api.BuyState(OID, (ok, s, err) => state = s);
            Assert.That(state, Is.EqualTo("paid"));
        }

        string Due() => api.CodeDue(false) + " " + api.CodeDue(true);

        [Test]
        public void NothingWasBoughtNothingIsDue()
        {
            Start(null, CODE);
            Assert.That(api.CodeDue(false), Is.False, "the server does not say what was bought");
            Start(0L);
            Assert.That(api.KeptRecovery(phone.Id), Is.EqualTo(CODE));
            Assert.That(api.CodeDue(false), Is.False, "the welcome coins are no bought ones");
            clock.TicksMs += 60000;
            Assert.That(api.CodeWaits(), Is.False);
            Assert.That(files.Files.ContainsKey(KEPT), Is.False, "and nothing is written for it");
        }

        [Test]
        public void TheFirstBoughtCoinsMakeItDueUntilItIsAnsweredAndTheNextOnesAgain()
        {
            Start(0L, CODE);
            Paid(100L);
            Assert.That(api.CodeDue(false), Is.True, "the page of the payment asks once it was read");
            Start(100L);
            Assert.That(api.CodeDue(false), Is.True, "the app was closed before he saw it");
            api.CodeAnswered(false);
            Assert.That(api.CodeDue(false), Is.False, "LATER");
            Start(100L);
            Assert.That(api.CodeDue(false), Is.False, "nor at the next start");
            Assert.That(api.KeptRecovery(phone.Id), Is.EqualTo(CODE), "the code stays kept");
            Paid(300L);
            Assert.That(api.CodeDue(false), Is.True, "the next purchase");
            api.CodeAnswered(false);
            Start(300L);
            Assert.That(api.CodeDue(false), Is.False);
        }

        [Test]
        public void OverTheLobbyThePurchasesOwnWordsComeFirst()
        {
            Start(0L, CODE);
            clock.TicksMs = 500000;
            Paid(100L);
            Assert.That(api.CodeWaits(), Is.False);
            clock.TicksMs += ServerApi.CODE_AFTER_MS - 1;
            Assert.That(api.CodeWaits(), Is.False, "\"+N COINS ADDED\" stands there");
            clock.TicksMs += 1;
            Assert.That(api.CodeWaits(), Is.True);
            api.CodeAnswered(false);
            Assert.That(api.CodeWaits(), Is.False);
        }

        [Test]
        public void APaymentFoundPaidLaterStartsTheTimeAnew()
        {
            Start(0L, CODE);
            api.KeepOrder(new GDict { ["oid"] = OID, ["coins"] = 100L, ["inr"] = "100" });
            Assert.That(api.OpenOrders().Count, Is.EqualTo(1));
            clock.TicksMs = 700000;
            Start(100L);                                     // (the server had the payment before the app was started)
            clock.TicksMs += 3000;
            long added = 0;
            api.CoinsAdded += n => added = n;
            http.Answer(200, new GDict { ["ok"] = true, ["state"] = "paid", ["coins"] = 100L, ["balance"] = 200L, ["win_coins"] = 0L, ["bought"] = 100L });
            api.CheckOrders();
            Assert.That(added, Is.EqualTo(100), "the lobby says +100 COINS ADDED now");
            clock.TicksMs += ServerApi.CODE_AFTER_MS - 1;
            Assert.That(api.CodeWaits(), Is.False);
            clock.TicksMs += 1;
            Assert.That(api.CodeWaits(), Is.True);
        }

        [Test]
        public void WhoHasNoCodeHereIsOfferedANewOneOnce()
        {
            Start(0L, CODE);
            api.CodeWrittenDown();
            Assert.That(api.CodeDue(false), Is.False);
            Paid(100L);
            Assert.That(api.CodeDue(false), Is.True, "I SAVED IT was tapped before there was anything to lose: it may have been by mistake");
            api.CodeAnswered(false);
            Paid(300L);
            Assert.That(Due(), Is.EqualTo("False False"), "he has it, he said");
            Start(500L);
            Assert.That(Due(), Is.EqualTo("False False"));
        }

        [Test]
        public void ISavedItAfterAPurchaseEndsIt()
        {
            Start(0L, CODE);
            Paid(100L);
            api.CodeWrittenDown();                           // (ACCOUNT's own I SAVED IT, before the page came)
            Assert.That(Due(), Is.EqualTo("False False"));
            Start(100L);
            Assert.That(Due(), Is.EqualTo("False False"), "nor is he offered a new one");
        }

        [Test]
        public void BeforeTheFirstWithdrawalItComesOnce()
        {
            Start(0L, CODE);
            Assert.That(api.CodeDue(true), Is.True, "also for a player who bought nothing");
            api.CodeAnswered(true);
            Assert.That(api.CodeDue(true), Is.False);
            Start(0L);
            Assert.That(api.CodeDue(true), Is.False, "nor at the next start");
            Paid(100L);
            Assert.That(Due(), Is.EqualTo("True False"), "the next purchase has its own turn");
        }

        [Test]
        public void SeenBeforeAWithdrawalAPurchaseBeforeItIsAnsweredToo()
        {
            Start(0L, CODE);
            Paid(100L);
            api.CodeAnswered(false);
            Assert.That(api.CodeDue(true), Is.True, "LATER at the purchase leaves the withdrawal's");
            Start(200L);
            api.CodeAnswered(true);
            Assert.That(Due(), Is.EqualTo("False False"), "he has just seen it");
        }

        [Test]
        public void ANewCodeIsOfferedAtTheFirstWithdrawalOnlyWhenItWasNeverOfferedBefore()
        {
            Start(0L, CODE);
            api.CodeWrittenDown();
            Assert.That(api.CodeDue(true), Is.True);
            api.CodeAnswered(true);
            Assert.That(Due(), Is.EqualTo("False False"));
            Paid(100L);
            Assert.That(api.CodeDue(false), Is.False, "it was offered");
        }

        [Test]
        public void AnotherAccountOnThisPhoneStartsFromNothing()
        {
            Start(0L, CODE);
            Paid(100L);
            api.CodeAnswered(true);
            phone.Id = new string('b', 32);
            Start(100L, "MNPQ-RSTU-VWXY");
            Assert.That(Due(), Is.EqualTo("True True"));
            api.CodeAnswered(false);
            api.Forget();                                    // (DELETE MY DATA)
            Assert.That(files.Files.ContainsKey(KEPT), Is.False);
            Assert.That(api.CodeWaits(), Is.False, "what was bought is not known of the next account");
            Assert.That(api.CodeDue(false), Is.False);
        }

        [Test]
        public void AnAccountThatMovedOrIsBlockedHasNothingToSay()
        {
            Start(100L, CODE);
            http.Answer(403, new GDict { ["ok"] = false, ["err"] = "closed" });
            api.FetchMe();
            Assert.That(api.Closed, Is.True);
            clock.TicksMs += 60000;
            Assert.That(Due() + " " + api.CodeWaits(), Is.EqualTo("False False False"));
        }

        [Test]
        public void ANewCodeAskedForInItsPlaceIsShownInIt()
        {
            Start(100L);
            Assert.That(api.KeptRecovery(phone.Id), Is.EqualTo(""));
            Assert.That(api.CodeDue(false), Is.True);
            http.Answer(200, new GDict { ["ok"] = true, ["recovery"] = CODE });
            api.NewRecovery();
            Assert.That(api.KeptRecovery(phone.Id), Is.EqualTo(CODE));
            Assert.That(api.CodeDue(false), Is.True, "nothing was answered yet: the same page shows the code");
            api.CodeAnswered(false);
            Assert.That(api.CodeDue(false), Is.False);
        }

        /// A new code was asked for and its answer never came, so the one he wrote down may stop working: he is asked at each purchase
        /// until a new one is his.
        [Test]
        public void WhoseWrittenCodeMayBeNoGoodIsAskedAtEachPurchase()
        {
            Start(100L);
            api.NewRecovery();                               // (no answer comes)
            Assert.That(api.NewCodeLine(), Is.EqualTo(NewRecoveryCode.LINE_ASKED));
            Assert.That(Due(), Is.EqualTo("True True"));
            api.CodeAnswered(true);
            Assert.That(Due(), Is.EqualTo("False False"), "LATER");
            Paid(300L);
            Assert.That(Due(), Is.EqualTo("True False"));
            http.Answer(200, new GDict { ["ok"] = true, ["recovery"] = CODE });
            api.NewRecovery();
            api.CodeWrittenDown();
            Paid(500L);
            Assert.That(Due(), Is.EqualTo("False False"), "now he has a good one");
        }

        [Test]
        public void OnAServerWithoutNewCodesNoneIsOffered()
        {
            Start(100L);
            http.Answer(404, new GDict { ["ok"] = false, ["err"] = "route" });
            api.NewRecovery();
            Assert.That(api.NewCodeOff, Is.True);
            Assert.That(Due(), Is.EqualTo("False False"));
        }

        [Test]
        public void AFullPhoneRemembersTheAnswerForThisRun()
        {
            Start(100L, CODE);
            foreach (string end in new[] { "", ".tmp", ".bak" })
                files.FailWrite.Add(KEPT + end);
            api.CodeAnswered(true);
            Assert.That(Due(), Is.EqualTo("False False"), "it does not come again and again");
        }

        [Test]
        public void WhatIsKeptIsTheRupeesAndTheTwoMarksNeverTheCode()
        {
            Start(100L, CODE);
            api.CodeAnswered(true);
            string text = Encoding.UTF8.GetString(files.Files[KEPT]);
            var row = (GDict)GodotJson.ParseString(text);
            Assert.That(row.Keys(), Is.EquivalentTo(new[] { "id", "code_at", "code_out" }));
            Assert.That(GV.Int(row["code_at"]) + " " + row["code_out"], Is.EqualTo("100 True"));
            files.Put(KEPT, text.Replace("100", "\"many\""));
            Start(100L);
            Assert.That(api.CodeDue(false), Is.True, "a value that is no number is none");
        }

#if !UNITY_5_3_OR_NEWER
        /// (Under dotnet: Unity's Mono counts a thread's allocations otherwise.)
        [Test]
        public void TheLobbyAsksEveryFrameAndNothingIsAllocated()
        {
            Start(0L, CODE);
            Assert.That(Allocated(() => api.CodeWaits()), Is.EqualTo(0L), "nothing bought");
            Paid(100L);
            Assert.That(Allocated(() => api.CodeWaits()), Is.EqualTo(0L), "the purchase's own words stand there");
            clock.TicksMs += 60000;
            Assert.That(api.CodeWaits(), Is.True);
            Assert.That(Allocated(() => api.CodeWaits()), Is.EqualTo(0L), "due, and the lobby is not free");
        }

        static long Allocated(Action frame)
        {
            frame();
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 1000; i++)
                frame();
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }
#endif
    }
}
