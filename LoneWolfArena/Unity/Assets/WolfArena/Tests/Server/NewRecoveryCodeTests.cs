using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Server.Tests
{
    /// <summary>
    /// GET A NEW CODE (ServerApi.NewRecovery and what follows it, NewRecoveryCode; not in Godot:
    /// Tools/ported_from/gap_keep.txt): a player who lost his recovery code gets a new one. The new one is on the disk
    /// before anybody sees it; its word (POST /v1/recovery/saved) goes once it was shown, again at every start until the
    /// server answers, and before another new one is asked for; an answer that never came, a full phone, a code that is not
    /// the newest and a server without these calls are each said as they are.
    /// </summary>
    public class NewRecoveryCodeTests
    {
        const string TestServer = "http://127.0.0.1:47841";
        const string REC = "user://server_recovery.json";
        const string NEW = "WXYZ-ABCD-EFGH", NEWER = "QRST-QRST-QRST";
        const long T0 = 1780000000000L;

        FakeHttp http;
        TestCloud cloud;
        TestClock clock;
        MemoryFiles files;
        ServerApi api;
        List<string> said;
        ServerUrlEnv env;

        [SetUp]
        public void Fresh()
        {
            StorageGate.ResetForTests();
            env = new ServerUrlEnv(TestServer);
            http = new FakeHttp();
            cloud = new TestCloud();
            clock = new TestClock { UnixMs = T0 };
            files = new MemoryFiles();
            said = new List<string>();
            Start();
        }

        [TearDown]
        public void Forget()
        {
            env.Dispose();
            StorageGate.ResetForTests();
        }

        /// The game's start on the same phone: its hello answered.
        void Start(bool hello = true)
        {
            api = new ServerApi(http, clock, files, null, new TestLog()) { Cloud = cloud, InTree = false, OrdersChecked = true };
            api.ShownForTests = () => true;
            api.CfgT = 1.0e9;
            http.Sent.Clear();
            if (!hello)
                return;
            http.Answers.Insert(0, new KeyValuePair<int, object>(200, new GDict { ["ok"] = true, ["coins"] = 200L, ["fresh"] = false, ["recovery"] = "", ["now"] = T0 }));
            api.Hello();
            Assert.That(api.HelloOk, Is.True);
        }

        static GDict Ok(string key, object value) => new GDict { ["ok"] = true, [key] = value, ["now"] = T0 };

        static GDict No(string err) => new GDict { ["ok"] = false, ["err"] = err, ["now"] = T0 };

        string Kept() => api.KeptRecovery(cloud.MyId, REC);

        string File_() => files.Exists(REC) ? files.ReadText(REC) : "";

        string[] Calls() => http.Sent.Select(FakeHttp.PathOf).Where(p => p.StartsWith("/v1/recovery", StringComparison.Ordinal)).ToArray();

        /// The code of the last word sent (the polls of the lobby go on between them).
        object LastWord() => ((GDict)GodotJson.ParseString(http.Sent.Last(r => FakeHttp.PathOf(r) == "/v1/recovery/saved").Body)).Get("code");

        void Ask() => api.NewRecovery(r => said.Add(r.Ok ? "ok" : r.Err));

        /// The code on the page (its next frame).
        void Show()
        {
            api.CodeShown();
            api.Process(0.0);
        }

        [Test]
        public void ANewCodeIsOnTheDiskBeforeItIsShownAndItsWordGoesOnceItWas()
        {
            Assert.That(api.OffersNewCode(), Is.True, "no code is kept: ACCOUNT offers a new one");
            Assert.That(api.NewCodeLine(), Is.EqualTo("Recovery code lost, or never written down? Get a new one here."));
            string atAnswer = null;
            http.Answer(200, Ok("recovery", NEW));
            api.NewRecovery(r =>
            {
                atAnswer = File_();
                said.Add(r.Ok ? "ok" : r.Err);
            });
            Assert.That(said, Is.EqualTo(new[] { "ok" }));
            Assert.That(atAnswer, Does.Contain(NEW), "on the disk before anybody is told");
            Assert.That(Kept(), Is.EqualTo(NEW));
            Assert.That(api.OffersNewCode(), Is.False);
            Assert.That(api.KeptCodeIsNew(), Is.True, "not the first one: other words under it");
            Assert.That(Calls(), Is.EqualTo(new[] { "/v1/recovery/new" }), "not a word before it was on the screen");
            Assert.That(http.Sent.Last().Method, Is.EqualTo("POST"));
            Assert.That(http.Sent.Last().Body, Is.EqualTo("{}"));

            http.Answer(200, Ok("saved", true));
            Show();
            Assert.That(Calls(), Is.EqualTo(new[] { "/v1/recovery/new", "/v1/recovery/saved" }));
            Assert.That(LastWord(), Is.EqualTo(NEW));
            Show();
            Assert.That(Calls().Length, Is.EqualTo(2), "once, however often the page is drawn");
            Assert.That(Kept(), Is.EqualTo(NEW), "it stays until I SAVED IT");
            Start();
            Show();
            Assert.That(Calls(), Is.Empty, "answered: nothing to say at the next start");
            Assert.That(Kept(), Is.EqualTo(NEW));
            Assert.That(api.KeptCodeIsNew(), Is.True);
            api.CodeWrittenDown();
            Assert.That(Kept(), Is.EqualTo(""));
            Assert.That(files.Exists(REC), Is.False, "I SAVED IT: nothing of it is left here");
        }

        [Test]
        public void ItsWordIsSaidAgainAtEveryStartUntilTheServerAnswers()
        {
            http.Answer(200, Ok("recovery", NEW));
            Ask();
            Show();                                                            // (no answer)
            Assert.That(Calls().Last(), Is.EqualTo("/v1/recovery/saved"));
            Start();                                                           // (none again)
            Assert.That(Calls(), Is.EqualTo(new[] { "/v1/recovery/saved" }), "the next start");
            api.CodeWrittenDown();
            Assert.That(Kept(), Is.EqualTo(""), "I SAVED IT: off the page ...");
            Start();
            Assert.That(Calls(), Is.EqualTo(new[] { "/v1/recovery/saved" }), "... and still owed to the server");
            Assert.That(LastWord(), Is.EqualTo(NEW));
            http.Answer(503, No("maintenance"));
            Start();
            Assert.That(Calls().Length, Is.EqualTo(1));
            http.Answer(200, Ok("saved", true));
            Start();
            Assert.That(Calls().Length, Is.EqualTo(1));
            Assert.That(files.Exists(REC), Is.False, "answered: nothing is left");
            Start();
            Assert.That(Calls(), Is.Empty);
        }

        [Test]
        public void ACodeNobodySawYetIsShownByTheNextStartBeforeItsWordGoes()
        {
            http.Answer(200, Ok("recovery", NEW));
            Ask();
            Start();                                                           // (the game was closed between the answer and the page)
            Assert.That(Kept(), Is.EqualTo(NEW), "ACCOUNT shows it");
            Assert.That(Calls(), Is.Empty, "the server is not told that it was seen");
            http.Answer(200, Ok("saved", true));
            Show();
            Assert.That(Calls(), Is.EqualTo(new[] { "/v1/recovery/saved" }));
        }

        [Test]
        public void TheLastOnesWordGoesBeforeAnotherNewOneIsAskedFor()
        {
            http.Answer(200, Ok("recovery", NEW));
            Ask();
            Show();
            api.CodeWrittenDown();
            Assert.That(api.OffersNewCode(), Is.True);
            http.Sent.Clear();
            Ask();
            Assert.That(Calls(), Is.EqualTo(new[] { "/v1/recovery/saved" }), "no answer to it: no other new code is asked for");
            Assert.That(said, Is.EqualTo(new[] { "ok", "net" }));
            Assert.That(api.NewCodeWhy("net"), Is.EqualTo("SERVER NOT REACHABLE"), "the code on paper is the newest: no word of 24 hours");
            http.Answer(200, Ok("saved", true));
            http.Answer(200, Ok("recovery", NEWER));
            http.Sent.Clear();
            Ask();
            Assert.That(Calls(), Is.EqualTo(new[] { "/v1/recovery/saved", "/v1/recovery/new" }));
            Assert.That(LastWord(), Is.EqualTo(NEW));
            Assert.That(Kept(), Is.EqualTo(NEWER));
        }

        [Test]
        public void ACodeThatIsNotTheNewestLeavesThePageWhichSaysSoAndOffersANewOne()
        {
            http.Answer(200, Ok("recovery", NEW));
            Ask();
            int told = 0;
            api.AccountChanged += () => told++;
            http.Answer(404, No("code"));
            Show();
            Assert.That(Kept(), Is.EqualTo(""), "it restores nothing");
            Assert.That(told, Is.EqualTo(1), "the page draws itself again");
            Assert.That(api.OffersNewCode(), Is.True);
            Assert.That(api.NewCodeLine(), Is.EqualTo("The last code shown here is not the newest any more: get a new one here."));
            Start();
            Assert.That(api.NewCodeLine(), Is.EqualTo(NewRecoveryCode.LINE_OLD), "over a restart too: he may have it on paper");
            Assert.That(Calls(), Is.Empty);
            http.Answer(503, No("maintenance"));
            Ask();
            Assert.That(api.NewCodeLine(), Is.EqualTo(NewRecoveryCode.LINE_OLD), "refused: nothing is changed");
            http.Answer(200, Ok("recovery", NEWER));
            Ask();
            Assert.That(Kept(), Is.EqualTo(NEWER));
            // the same answer when a next one is asked for first
            http.Answer(404, No("code"));
            http.Answer(200, Ok("recovery", NEW));
            Ask();
            Assert.That(Kept(), Is.EqualTo(NEW));
        }

        [Test]
        public void AnAnswerThatNeverCameIsRememberedAndNothingFalseIsSaid()
        {
            Ask();
            Assert.That(said, Is.EqualTo(new[] { "net" }));
            Assert.That(Kept(), Is.EqualTo(""));
            Assert.That(api.NewCodeWhy("net"), Is.EqualTo("SERVER NOT REACHABLE. TRY AGAIN SOON: THE CODE YOU WROTE DOWN BEFORE MAY STOP WORKING AFTER 24 HOURS."));
            Start();
            Assert.That(api.OffersNewCode(), Is.True);
            Assert.That(api.NewCodeLine(), Is.EqualTo("A new code was asked for, but no answer came: get it here. The code you wrote down before may stop working after 24 hours."));
            Assert.That(Calls(), Is.Empty, "no word of a code nobody has");
            http.Answer(200, Ok("nothing", 1L));
            Ask();
            Assert.That(said.Last(), Is.EqualTo("net"), "an answer without a code is none");
            Assert.That(api.NewCodeLine(), Is.EqualTo(NewRecoveryCode.LINE_ASKED));
            http.Answer(200, Ok("recovery", NEW));
            Ask();
            Assert.That(said.Last(), Is.EqualTo("ok"));
            Assert.That(Kept(), Is.EqualTo(NEW));
        }

        [Test]
        public void AServerWithoutTheseCallsIsNotAskedAgainInThisRun()
        {
            http.Answer(404, No("route"));
            Ask();
            Assert.That(said, Is.EqualTo(new[] { "route" }));
            Assert.That(api.NewCodeOff, Is.True);
            Assert.That(api.NewCodeLine(), Is.EqualTo("NEW RECOVERY CODES ARE NOT READY YET: TRY AGAIN LATER"));
            Assert.That(api.NewCodeWhy("route"), Is.EqualTo(NewRecoveryCode.LINE_OFF));
            Assert.That(files.Exists(REC), Is.False, "nothing was made: nothing is remembered");
            Start();
            Assert.That(api.NewCodeOff, Is.False, "the next start offers it again");
            Assert.That(api.NewCodeLine(), Is.EqualTo(NewRecoveryCode.LINE));
        }

        /// A server that had these calls and has them no more (an older one was put back): no button that could only fail, and
        /// the word it is owed waits for a later start.
        [Test]
        public void AServerThatHasLostTheseCallsIsNotAskedAgainEitherAndTheWordStaysOwed()
        {
            http.Answer(200, Ok("recovery", NEW));
            Ask();
            Show();                                                            // (no answer to its word)
            api.CodeWrittenDown();
            Assert.That(api.NewCodeOff, Is.False, "no answer is no missing call");
            int told = 0;
            api.AccountChanged += () => told++;
            http.Answer(404, No("route"));
            Ask();
            Assert.That(said.Last(), Is.EqualTo("route"));
            Assert.That(api.NewCodeOff, Is.True);
            Assert.That(told, Is.EqualTo(1), "the page draws itself again, with no button");
            Assert.That(api.NewCodeLine(), Is.EqualTo(NewRecoveryCode.LINE_OFF));
            Assert.That(api.NewCodeWhy("route"), Is.EqualTo(NewRecoveryCode.LINE_OFF));
            http.Answer(404, No("route"));
            Start();
            Assert.That(Calls(), Is.EqualTo(new[] { "/v1/recovery/saved" }), "the next start says it again ...");
            Assert.That(api.NewCodeOff, Is.True, "... and hears the same");
            http.Answer(200, Ok("saved", true));
            Start();
            Assert.That(LastWord(), Is.EqualTo(NEW));
            Assert.That(files.Exists(REC), Is.False, "answered: nothing is left");
            Assert.That(api.NewCodeOff, Is.False);
            Assert.That(api.NewCodeLine(), Is.EqualTo(NewRecoveryCode.LINE));
        }

        [Test]
        public void AFullPhoneAsksForNoCodeItCouldNotKeep()
        {
            files.FailWrite.Add(REC + ".tmp");
            Ask();
            Assert.That(said, Is.EqualTo(new[] { "noroom" }));
            Assert.That(Calls(), Is.Empty, "the server is not asked: the code he has stays as it is");
            Assert.That(api.NewCodeWhy("noroom"), Is.EqualTo("STORAGE IS FULL: FREE SOME SPACE, THEN TRY AGAIN. NO NEW CODE WAS MADE."));
            // full in the moment between the question and its answer
            files.FailWrite.Clear();
            http.Hold = true;
            Ask();
            files.FailWrite.Add(REC + ".tmp");
            http.Answer(200, Ok("recovery", NEW));
            http.Release();
            Assert.That(said.Last(), Is.EqualTo("notkept"));
            Assert.That(Kept(), Is.EqualTo(""), "a code that is not on the disk is never shown");
            Assert.That(api.NewCodeWhy("notkept"), Is.EqualTo("STORAGE IS FULL: FREE SOME SPACE, THEN TRY AGAIN. THE CODE YOU WROTE DOWN BEFORE WORKS FOR 24 HOURS."));
            Assert.That(api.NewCodeLine(), Is.EqualTo(NewRecoveryCode.LINE_ASKED));
            Show();
            Assert.That(Calls(), Is.EqualTo(new[] { "/v1/recovery/new" }), "no word for it");
        }

        [Test]
        public void DeleteMyDataWhileTheAnswerIsOnItsWayKeepsNothingOfTheOldAccount()
        {
            http.Hold = true;
            Ask();
            api.Forget();
            cloud.HasKey = false;
            http.Answer(200, Ok("recovery", NEW));
            http.Release();
            Assert.That(said, Is.EqualTo(new[] { "net" }));
            Assert.That(files.Files.Values.Any(b => System.Text.Encoding.UTF8.GetString(b).Contains(NEW)), Is.False);
            Assert.That(files.Exists(REC), Is.False);
        }

        [Test]
        public void TheFirstHellosCodeNeedsNoWordAndANewAccountsCodeEndsAnOldWord()
        {
            http.Answers.Clear();
            Start(false);
            http.Answer(200, new GDict { ["ok"] = true, ["coins"] = 10L, ["fresh"] = true, ["recovery"] = "ABCD-EFGH-JKLM", ["now"] = T0 });
            api.Hello();
            Show();
            Assert.That(Calls(), Is.Empty, "the account's first code: the server made it with the account");
            Assert.That(api.KeptCodeIsNew(), Is.False);
            Assert.That(Kept(), Is.EqualTo("ABCD-EFGH-JKLM"));
            // a word still owed when the server made the account anew (same player, new code)
            api.CodeWrittenDown();
            http.Answer(200, Ok("recovery", NEW));
            Ask();
            Show();
            api.CodeWrittenDown();
            Start(false);
            http.Answer(200, new GDict { ["ok"] = true, ["coins"] = 10L, ["fresh"] = true, ["recovery"] = "MNPQ-MNPQ-MNPQ", ["now"] = T0 });
            api.Hello();
            Assert.That(Kept(), Is.EqualTo("MNPQ-MNPQ-MNPQ"));
            Assert.That(Calls(), Is.Empty, "the old word is not sent for the new account's code");
        }

        [Test]
        public void NothingIsOfferedBeforeTheServerKnowsTheAccountOrWithoutAKey()
        {
            Start(false);
            Assert.That(api.OffersNewCode(), Is.False, "no hello in this run yet");
            Start();
            cloud.HasKey = false;
            Assert.That(api.OffersNewCode(), Is.False);
            Ask();
            Assert.That(said.Last(), Is.EqualTo("net"));
            Assert.That(Calls(), Is.Empty);
        }
    }
}
